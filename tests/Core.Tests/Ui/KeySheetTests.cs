using Core.Tests.Content;
using Game.Gameplay;
using Game.Ui;

namespace Core.Tests.Ui;

// Q13 (UX-05, UX-06): the key sheet under F1 and the cursor's verb.
public sealed class KeySheetTests
{
    private static KeysFile Keys => KeysFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, KeysFile.Folder, KeysFile.FileName)));

    [Fact]
    public void WithoutASelectionTheCityShowsNoOrdersAndEscapeIsTheMenu()
    {
        IReadOnlyList<KeySheetRow> rows = KeySheet.Rows(Keys, KeyContext.City, selection: false, build: false);

        Assert.DoesNotContain(rows, r => r.Action is "hold" or "attack" or "deselect" or "rotate");
        Assert.Contains(rows, r => r.Action == "pause_menu" && r.Keys.SequenceEqual(["Esc"]));
        Assert.Contains(rows, r => r.Action == "chronicle" && r.Keys.SequenceEqual(["H"]));
        Assert.Contains(rows, r => r.Action == "squad" && r.Keys.SequenceEqual(["1–9"]));
        Assert.Contains(rows, r => r.Action == "slower" && r.Keys.SequenceEqual(["["]));
    }

    [Fact]
    public void WithASelectionTheOrdersComeFirstAndTakeTheirKeys()
    {
        IReadOnlyList<KeySheetRow> rows = KeySheet.Rows(Keys, KeyContext.City, selection: true, build: false);

        Assert.Equal("deselect", rows[0].Action);
        Assert.Contains(rows, r => r.Action == "hold" && r.Keys.SequenceEqual(["H"]));
        Assert.DoesNotContain(rows, r => r.Action is "chronicle" or "pause_menu");
    }

    [Fact]
    public void TheBuildModeShowsItsKeysAndEveryKeyIsShownOnce()
    {
        IReadOnlyList<KeySheetRow> rows = KeySheet.Rows(Keys, KeyContext.City, selection: false, build: true);

        Assert.Contains(rows, r => r.Action == "rotate" && r.Keys.SequenceEqual(["R"]));
        Assert.Contains(rows, r => r.Action == "build_cancel" && r.Keys.SequenceEqual(["Esc"]));
        List<string> caps = [.. rows.SelectMany(r => r.Keys)];
        Assert.Equal(caps.Count, caps.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void KeysOfOneActionShareARow()
    {
        IReadOnlyList<KeySheetRow> battle = KeySheet.Rows(Keys, KeyContext.Battle, selection: false, build: false);
        Assert.Contains(battle, r => r.Action == "camera_up" && r.Keys.SequenceEqual(["W", "↑"]));
        Assert.Single(battle, r => r.Action == "camera_up");

        IReadOnlyList<KeySheetRow> map = KeySheet.Rows(Keys, KeyContext.Map, selection: false, build: false);
        Assert.Contains(map, r => r.Action == "world_map" && r.Keys.SequenceEqual(["M", "Esc"]));
        Assert.Contains(map, r => r.Action == "zoom_reset" && r.Keys.SequenceEqual(["0"]));
    }

    [Fact]
    public void EveryActionAndContextHasItsWordsInBothLanguages()
    {
        Dictionary<string, string[]> strings = File.ReadLines(Path.Combine(TestPaths.Locale, "strings.csv"))
            .Where(l => l.StartsWith("ui.fx.keys.", StringComparison.Ordinal))
            .Select(l => l.Split(','))
            .ToDictionary(p => p[0], p => p);

        foreach (string action in Keys.Keys.Select(k => k.Action).Distinct())
        {
            Assert.True(strings.TryGetValue(KeySheet.ActionPrefix + action, out string[]? row), action);
            Assert.True(row!.Length == 3 && row[1].Length > 0 && row[2].Length > 0, action);
        }

        foreach (KeyContext context in Enum.GetValues<KeyContext>())
        {
            Assert.True(strings.ContainsKey("ui.fx.keys.title." + context.ToString().ToLowerInvariant()), context.ToString());
        }
    }

    [Fact]
    public void TheCursorSaysWhatAClickDoes()
    {
        Assert.Equal(CursorVerb.Plain, CursorVerbs.Of(null, selection: false));
        Assert.Equal(CursorVerb.Forbidden, CursorVerbs.Of(null, selection: true));
        Assert.Equal(CursorVerb.Select, CursorVerbs.Of("ui.command.hint.fighter", selection: false));
        Assert.Equal(CursorVerb.Move, CursorVerbs.Of("ui.command.hint.move_building", selection: true));
        Assert.Equal(CursorVerb.Attack, CursorVerbs.Of("ui.command.hint.sortie", selection: true));
        Assert.Equal(CursorVerb.Attack, CursorVerbs.Of("ui.command.hint.breach", selection: true));
        Assert.Equal(CursorVerb.Join, CursorVerbs.Of("ui.command.hint.wall", selection: true));
        Assert.Equal(CursorVerb.Climb, CursorVerbs.Of("ui.command.hint.ladder", selection: true));
        Assert.Equal(CursorVerb.Forbidden, CursorVerbs.Of("ui.command.hint.tower_full", selection: true));
        Assert.Equal(CursorVerb.Forbidden, CursorVerbs.Of("ui.command.hint.raze_refused", selection: true));
        Assert.Equal(CursorVerb.Plain, CursorVerbs.Of("ui.command.hint.unknown", selection: true));
    }
}
