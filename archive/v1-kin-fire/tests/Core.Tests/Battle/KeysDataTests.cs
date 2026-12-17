using System.Text.Json;
using System.Text.Json.Nodes;
using Core.Tests.Content;
using Game.Gameplay;
using Json.Schema;

namespace Core.Tests.Battle;

/// <summary>
/// The key table by input context (iteration 2, Б22, 04_ui_design «Горячие клавиши», 06_plan К3): data/ui/keys.json matches its schema,
/// stays out of the content, binds no key twice within one context and condition, keeps the city's core at eighteen keys with one meaning
/// each (step 2 wave 2.7), gives W, A, S and D to the chief in the city and to the camera in the battle (the owner's rule of 12.12.2026,
/// P-348), and gives the battle none of the city's keys (chronicle, build, the windows).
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
        Assert.Equal("chronicle", Keys.ActionOf(KeyContext.City, "C", selection: false));
        Assert.Null(Keys.ActionOf(KeyContext.Battle, "C", selection: false));
    }

    // Step 2 wave 2.6c (CUT-33, UX-25) and 2.7 (UX-03): one key per window, the one its dock button shows — K «Город», M «Мир», C «Летопись»;
    // the keys of single pages (J, P, H, and T, O, V before them) are gone, T stays «на стену» with a selection.
    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheCityHasOneKeyPerWindowAndNoKeyThatSaysWhatAnotherSays()
    {
        KeysFile keys = Keys;
        foreach (string key in new[] { "T", "O", "V", "J", "P", "H" })
        {
            Assert.Null(keys.ActionOf(KeyContext.City, key, selection: false));
        }

        IReadOnlySet<string> city = keys.ActionsOf(KeyContext.City);
        foreach (string gone in new[] { "trade", "factions", "army", "storage", "assignments", "residents", "hero" })
        {
            Assert.DoesNotContain(gone, city);
        }

        Assert.Equal("city", keys.ActionOf(KeyContext.City, "K", selection: false));
        Assert.Equal("world_map", keys.ActionOf(KeyContext.City, "M", selection: false));
        Assert.Equal("chronicle", keys.ActionOf(KeyContext.City, "C", selection: false));
        Assert.Equal("take_wall", keys.ActionOf(KeyContext.City, "T", selection: true));
    }

    // Step 2 wave 2.7 (UX-03, CUT-34, row 31 of the step 2 plan): the city's core is at most eighteen keys — the moving keys (the camera's
    // pan and zoom, and W, A, S, D that walk the chief since the owner's rule of 12.12.2026, the same four keys the camera had) and the
    // service keys (language, photo mode, console) left aside — and every key has one meaning: Esc is «back» (drop the selection, leave the
    // build mode, else the menu), every other key does one thing, whatever is selected.
    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheCityKeepsEighteenCoreKeysWithOneMeaningEach()
    {
        KeysFile keys = Keys;
        string[] camera = ["camera_up", "camera_left", "camera_down", "camera_right", "zoom_in", "zoom_out", "hero_up", "hero_left", "hero_down", "hero_right"];
        string[] service = ["language", "photo_mode", "console"];
        List<KeyBinding> city = [.. keys.Keys.Where(k => k.Context == KeyContext.City)];
        string[] core = [.. city.Where(k => !camera.Contains(k.Action) && !service.Contains(k.Action)).Select(k => k.Key).Distinct()];
        Assert.True(core.Length <= 18, $"{core.Length} core keys in the city: {string.Join(" ", core)}");

        // The moving keys left aside are the same ten as before the rule of 12.12.2026: W, A, S, D, the arrows, = and −.
        Assert.Equal(["A", "D", "Down", "Equal", "Left", "Minus", "Right", "S", "Up", "W"],
            city.Where(k => camera.Contains(k.Action)).Select(k => k.Key).Distinct().Order(StringComparer.Ordinal));
        Assert.All(city.Where(k => k.Key != "Escape").GroupBy(k => k.Key), g => Assert.Single(g.Select(k => k.Action).Distinct()));
        Assert.Equal(["deselect", "build_cancel", "pause_menu"], city.Where(k => k.Key == "Escape").Select(k => k.Action));

        // The keys the plan names as gone mean nothing in the city now: J, K-as-storage, O, V, Y, G, E, T without a selection, H without one,
        // R outside the build mode.
        foreach (string key in new[] { "J", "O", "V", "Y", "G", "E" })
        {
            Assert.Null(keys.ActionOf(KeyContext.City, key, selection: true));
            Assert.Null(keys.ActionOf(KeyContext.City, key, selection: false));
        }

        Assert.Null(keys.ActionOf(KeyContext.City, "R", selection: true));
        Assert.Null(keys.ActionOf(KeyContext.City, "R", selection: false));
        Assert.Equal("rotate", keys.ActionOf(KeyContext.City, "R", selection: false, build: true));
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

    // CTRL-009 and the peace of 30.10.2026; step 2 wave 2.7 (P-257): with a selection Esc drops it and H holds; release and follow are the
    // ring's; the digits are squads. The owner's rule of 12.12.2026 (P-348, refines P-257): in the city W, A, S and D walk the chief, with a
    // selection too, and the arrows pan the camera; F brings it back to him. In the battle they are the camera's (the next test).
    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheCityKeepsItsArmyKeysAndGivesWasdToTheChief()
    {
        KeysFile keys = Keys;
        Assert.Equal("deselect", keys.ActionOf(KeyContext.City, "Escape", selection: true));
        Assert.Equal("pause_menu", keys.ActionOf(KeyContext.City, "Escape", selection: false));
        Assert.Equal("build_cancel", keys.ActionOf(KeyContext.City, "Escape", selection: false, build: true));
        Assert.Equal("hold", keys.ActionOf(KeyContext.City, "H", selection: true));
        Assert.Equal("squad", keys.ActionOf(KeyContext.City, KeysFile.DigitKey, selection: false));
        foreach ((string wasd, string hero, string arrow, string camera) in new[]
        {
            ("W", "hero_up", "Up", "camera_up"), ("A", "hero_left", "Left", "camera_left"), ("S", "hero_down", "Down", "camera_down"),
            ("D", "hero_right", "Right", "camera_right"),
        })
        {
            Assert.Equal(hero, keys.ActionOf(KeyContext.City, wasd, selection: false));
            Assert.Equal(hero, keys.ActionOf(KeyContext.City, wasd, selection: true));
            Assert.Equal(hero, keys.ActionOf(KeyContext.City, wasd, selection: false, build: true));
            Assert.Equal(camera, keys.ActionOf(KeyContext.City, arrow, selection: false));
            Assert.Equal(camera, keys.ActionOf(KeyContext.City, arrow, selection: true));
            Assert.Equal(camera, keys.ActionOf(KeyContext.Battle, wasd, selection: false));
            Assert.Equal(camera, keys.ActionOf(KeyContext.Battle, wasd, selection: true));
        }

        // The chief's keys are W, A, S and D of the city alone, read by PlayerInput (not rebound: the camera's arrows stay their pair).
        Assert.All(keys.Keys.Where(k => k.Action.StartsWith("hero_", StringComparison.Ordinal)), k =>
        {
            Assert.Equal(KeyContext.City, k.Context);
            Assert.Equal("PlayerInput", k.Owner);
            Assert.True(k.Key is "W" or "A" or "S" or "D", k.Key);
        });
        Assert.Equal(4, keys.Keys.Count(k => k.Owner == "PlayerInput"));
        Assert.Equal("camera_hero", keys.ActionOf(KeyContext.City, "F", selection: false));
    }

    // 03_combat_design §17.6: in the battle the keys of the city are free; WASD is the camera, Tab the field view, the digits squads.
    [Fact]
    [Trait("Req", "FR-UI")]
    [Trait("Req", "FR-COMBAT")]
    public void TheBattleHasNoneOfTheCitysKeys()
    {
        KeysFile keys = Keys;
        IReadOnlySet<string> battle = keys.ActionsOf(KeyContext.Battle);
        foreach (string city in new[] { "chronicle", "build_menu", "rotate", "release", "follow", "camera_hero", "city", "world_map" })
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

    // Wave 3b (03_combat_design §17.6): with a selection Q attacks, X falls back, T takes the wall; without one they mean nothing. Step 2
    // wave 2.7 (UX-03): going round (E) and the tower (Y) are the ring's in the battle too. The world map (with the army since step 2 wave
    // 2.6b) opens with M in the city only.
    [Fact]
    [Trait("Req", "FR-UI")]
    [Trait("Req", "FR-COMBAT")]
    public void TheBattleGivesTheSquadOrdersTheirKeysAndTheCityOpensTheWorldWithM()
    {
        KeysFile keys = Keys;
        foreach ((string key, string action) in new[] { ("Q", "attack"), ("X", "retreat"), ("T", "take_wall"), ("Z", "order_ring") })
        {
            Assert.Equal(action, keys.ActionOf(KeyContext.Battle, key, selection: true));
            Assert.Null(keys.ActionOf(KeyContext.Battle, key, selection: false));

            // UI v2 wave 6 (FINAL-SPEC §5.7): the city takes the same keys for the same orders with a selection, none without one.
            Assert.Equal(action, keys.ActionOf(KeyContext.City, key, selection: true));
            Assert.Null(keys.ActionOf(KeyContext.City, key, selection: false));
        }

        foreach (string gone in new[] { "E", "Y" })
        {
            Assert.Null(keys.ActionOf(KeyContext.Battle, gone, selection: true));
        }

        Assert.DoesNotContain("flank", keys.ActionsOf(KeyContext.Battle));
        Assert.DoesNotContain("tower", keys.ActionsOf(KeyContext.Battle));
        Assert.Equal("world_map", keys.ActionOf(KeyContext.City, "M", selection: false));
        Assert.DoesNotContain("world_map", keys.ActionsOf(KeyContext.Battle));
    }

    private static string Changed(Action<JsonObject> change)
    {
        JsonObject root = JsonNode.Parse(File.ReadAllText(DataPath))!.AsObject();
        change(root["keys"]![0]!.AsObject());
        return root.ToJsonString();
    }
}
