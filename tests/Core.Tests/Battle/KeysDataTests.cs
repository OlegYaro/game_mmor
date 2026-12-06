using System.Text.Json;
using System.Text.Json.Nodes;
using Core.Tests.Content;
using Game.Gameplay;
using Json.Schema;

namespace Core.Tests.Battle;

/// <summary>
/// The key table by input context (iteration 2, Б22, 04_ui_design «Горячие клавиши», 06_plan К3): data/ui/keys.json matches its schema,
/// stays out of the content, binds no key twice within one context and condition, keeps the city's army keys as they were before the
/// battle mode, and gives the battle none of the city's keys (trade, chronicle, build, the hero, the windows).
/// </summary>
public sealed class KeysDataTests
{
    private static string DataPath => Path.Combine(TestPaths.Data, KeysFile.Folder, KeysFile.FileName);

    private static KeysFile Keys => KeysFile.Parse(File.ReadAllText(DataPath));

    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheTableMatchesItsSchemaAndStaysOutOfTheContent()
    {
        JsonSchema schema = JsonSchema.Build(JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "schema", KeysFile.SchemaFileName))).RootElement);
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(DataPath));
        Assert.True(schema.Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid);
        Assert.DoesNotContain(TestPaths.LoadDataSource().GetFiles(), f => f.Path == KeysFile.Folder + "/" + KeysFile.FileName);
    }

    [Fact]
    [Trait("Req", "FR-UI")]
    public void NoKeyIsBoundTwiceWithinOneContextAndTheParserRefusesADuplicate()
    {
        Assert.Empty(Keys.Duplicates());
        JsonObject root = JsonNode.Parse(File.ReadAllText(DataPath))!.AsObject();
        JsonArray keys = root["keys"]!.AsArray();
        keys.Add(new JsonObject { ["context"] = "battle", ["key"] = "H", ["when"] = "selection", ["action"] = "chronicle", ["owner"] = "HubKeys" });
        InvalidDataException error = Assert.Throws<InvalidDataException>(() => KeysFile.Parse(root.ToJsonString()));
        Assert.Contains("Battle H Selection", error.Message, StringComparison.Ordinal);

        // One key in two contexts is the point of the contexts.
        Assert.Equal("chronicle", Keys.ActionOf(KeyContext.City, "H", selection: false));
        Assert.Null(Keys.ActionOf(KeyContext.Battle, "H", selection: false));
    }

    // Step 2 wave 2.6c (CUT-33, UX-25): one key per window — T (the trade, on «Склад» like K), O and V (the embassies and the army, in «Мир»
    // like M) are gone from the city without a selection; T stays the ring's «на стену» with one.
    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheCityHasNoKeyThatSaysWhatAnotherSays()
    {
        KeysFile keys = Keys;
        foreach (string key in new[] { "T", "O", "V" })
        {
            Assert.Null(keys.ActionOf(KeyContext.City, key, selection: false));
        }

        IReadOnlySet<string> city = keys.ActionsOf(KeyContext.City);
        foreach (string gone in new[] { "trade", "factions", "army" })
        {
            Assert.DoesNotContain(gone, city);
        }

        Assert.Equal("storage", keys.ActionOf(KeyContext.City, "K", selection: false));
        Assert.Equal("world_map", keys.ActionOf(KeyContext.City, "M", selection: false));
        Assert.Equal("take_wall", keys.ActionOf(KeyContext.City, "T", selection: true));
    }

    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheParserRefusesAnUnknownContextConditionOrField()
    {
        Assert.ThrowsAny<Exception>(() => KeysFile.Parse(Changed(k => k["context"] = "town")));
        Assert.ThrowsAny<Exception>(() => KeysFile.Parse(Changed(k => k["when"] = "sometimes")));
        Assert.ThrowsAny<Exception>(() => KeysFile.Parse(Changed(k => k["key"] = "h")));
        Assert.ThrowsAny<Exception>(() => KeysFile.Parse(Changed(k => k["modifier"] = "ctrl")));
    }

    // CTRL-009, CTRL-011 and the peace of 30.10.2026: with a selection Esc drops it, H holds, R releases, G follows; without one H is the
    // chronicle's and R the build mode's; the digits are squads.
    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheCityKeepsItsArmyKeysAsBeforeTheBattleMode()
    {
        KeysFile keys = Keys;
        Assert.Equal("deselect", keys.ActionOf(KeyContext.City, "Escape", selection: true));
        Assert.Equal("pause_menu", keys.ActionOf(KeyContext.City, "Escape", selection: false));
        Assert.Equal("build_cancel", keys.ActionOf(KeyContext.City, "Escape", selection: false, build: true));
        Assert.Equal("hold", keys.ActionOf(KeyContext.City, "H", selection: true));
        Assert.Equal("chronicle", keys.ActionOf(KeyContext.City, "H", selection: false));
        Assert.Equal("release", keys.ActionOf(KeyContext.City, "R", selection: true));
        Assert.Equal("rotate", keys.ActionOf(KeyContext.City, "R", selection: false, build: true));
        Assert.Null(keys.ActionOf(KeyContext.City, "R", selection: false));
        Assert.Equal("follow", keys.ActionOf(KeyContext.City, "G", selection: true));
        Assert.Null(keys.ActionOf(KeyContext.City, "G", selection: false));
        Assert.Equal("squad", keys.ActionOf(KeyContext.City, KeysFile.DigitKey, selection: false));
        Assert.Equal("hero_up", keys.ActionOf(KeyContext.City, "W", selection: false));
    }

    // 03_combat_design §17.6: in the battle the keys of the city are free; WASD is the camera, Tab the field view, the digits squads.
    [Fact]
    [Trait("Req", "FR-UI")]
    [Trait("Req", "FR-COMBAT")]
    public void TheBattleHasNoneOfTheCitysKeys()
    {
        KeysFile keys = Keys;
        IReadOnlySet<string> battle = keys.ActionsOf(KeyContext.Battle);
        foreach (string city in new[] { "chronicle", "build_menu", "rotate", "release", "follow", "camera_hero", "hero_up", "hero_left", "hero_down", "hero_right",
            "residents", "assignments", "storage", "hero", "world_map" })
        {
            Assert.DoesNotContain(city, battle);
        }

        Assert.Equal("camera_up", keys.ActionOf(KeyContext.Battle, "W", selection: false));
        Assert.Equal("field_view", keys.ActionOf(KeyContext.Battle, "Tab", selection: false));
        Assert.Equal("hold", keys.ActionOf(KeyContext.Battle, "H", selection: true));
        Assert.Null(keys.ActionOf(KeyContext.Battle, "H", selection: false));
        Assert.Equal("delegate", keys.ActionOf(KeyContext.Battle, "R", selection: true));
        Assert.Equal("delegate", keys.ActionOf(KeyContext.Battle, "R", selection: false));
        Assert.Null(keys.ActionOf(KeyContext.Battle, "F", selection: false));
        Assert.Equal("squad", keys.ActionOf(KeyContext.Battle, KeysFile.DigitKey, selection: false));
        Assert.All(keys.Keys.Where(k => k.Context == KeyContext.Battle && k.Owner.EndsWith("CommandContext", StringComparison.Ordinal)),
            k => Assert.Equal("BattleCommandContext", k.Owner));
    }

    // Wave 3b (03_combat_design §17.6): with a selection Q attacks, X falls back, E goes round, T takes the wall; without one they mean nothing.
    // The world map (with the army since step 2 wave 2.6b) opens with M in the city only.
    [Fact]
    [Trait("Req", "FR-UI")]
    [Trait("Req", "FR-COMBAT")]
    public void TheBattleGivesTheSquadOrdersTheirKeysAndTheCityOpensTheWorldWithM()
    {
        KeysFile keys = Keys;
        foreach ((string key, string action) in new[] { ("Q", "attack"), ("X", "retreat"), ("E", "flank"), ("T", "take_wall") })
        {
            Assert.Equal(action, keys.ActionOf(KeyContext.Battle, key, selection: true));
            Assert.Null(keys.ActionOf(KeyContext.Battle, key, selection: false));
        }

        Assert.Equal("world_map", keys.ActionOf(KeyContext.City, "M", selection: false));
        Assert.DoesNotContain("world_map", keys.ActionsOf(KeyContext.Battle));

        // UI v2 wave 6 (FINAL-SPEC §5.7, the ring of orders): with a selection the city takes Q, X, T and Y as the ring's orders too; without
        // one they mean nothing (step 2 wave 2.6c: T no longer opens the trade).
        foreach ((string key, string action) in new[] { ("Q", "attack"), ("X", "retreat"), ("T", "take_wall"), ("Y", "tower"), ("Z", "order_ring") })
        {
            Assert.Equal(action, keys.ActionOf(KeyContext.City, key, selection: true));
        }

        Assert.Null(keys.ActionOf(KeyContext.City, "T", selection: false));
        Assert.Null(keys.ActionOf(KeyContext.City, "Q", selection: false));
        Assert.Null(keys.ActionOf(KeyContext.City, "Y", selection: false));
        Assert.Equal("tower", keys.ActionOf(KeyContext.Battle, "Y", selection: true));
    }

    private static string Changed(Action<JsonObject> change)
    {
        JsonObject root = JsonNode.Parse(File.ReadAllText(DataPath))!.AsObject();
        change(root["keys"]![0]!.AsObject());
        return root.ToJsonString();
    }
}
