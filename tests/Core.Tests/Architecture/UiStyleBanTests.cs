using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Core.Tests.Content;

namespace Core.Tests.Architecture;

/// <summary>
/// «Nothing without a component» (iteration 2, В1, 04_ui_design.md §A8, ADR 0032): in <c>src/Game/Ui</c>, <c>src/Game/Menu</c>
/// and <c>src/Game/World/MapWindow.cs</c> no one-off styles — no <c>AddTheme*Override</c>, no <c>new StyleBox…</c>, no
/// <c>new Color(</c> or <c>Color.FromHtml(</c>, no <c>CustomMinimumSize</c> of literal numbers; the theme and its tokens
/// (<c>UiTheme.cs</c>, <c>Kit/Tok.cs</c>) are where styles are made. The panels the next waves rebuild are listed in
/// <c>UiStyleBan.allow.txt</c> with their count and the reason; the list only shrinks: a file under its allowance has to lower it
/// (or leave the list), a new file or a higher count fails. The Kit and the panels already rebuilt are never on the list.
/// </summary>
public sealed partial class UiStyleBanTests
{
    // The style sources: the theme built from the tokens, and the token reader.
    private static readonly string[] _sources = ["src/Game/Ui/UiTheme.cs", "src/Game/Ui/Kit/Tok.cs"];

    // Rebuilt on the Kit in wave 2 (2-A, 2-D, 2-E): they must stay clean.
    private static readonly string[] _rebuilt =
    [
        "src/Game/Ui/Hud.cs", "src/Game/Ui/ToggleWindow.cs", "src/Game/Ui/SettingsPanel.cs", "src/Game/Ui/UiKit.cs",
        "src/Game/Ui/InspectorPanel.Work.cs", "src/Game/Ui/InspectorPanel.cs", "src/Game/Ui/WorkshopUi.cs",
        "src/Game/Ui/StorageWindow.cs", "src/Game/Ui/StockLimitList.cs", "src/Game/Ui/StockHoldCell.cs", "src/Game/Ui/StockRow.cs",

        // UI v2 wave 7: the menus.
        "src/Game/Ui/NewGamePanel.cs", "src/Game/Ui/SlotListPanel.cs", "src/Game/Ui/CreditsPanel.cs", "src/Game/Ui/TravelScreen.cs",
        "src/Game/Ui/ResourceIcon.cs", "src/Game/Ui/DevConsolePanel.cs", "src/Game/Menu/MenuKit.cs", "src/Game/Menu/MainMenu.cs",
        "src/Game/Menu/PauseMenu.cs", "src/Game/Menu/LoadingScreen.cs", "src/Game/Menu/BuildMenuPreview.cs",

        // UI v2 wave 8: the last one-off styles left the list.
        "src/Game/Ui/FloatingText.cs", "src/Game/Ui/LetterCard.cs", "src/Game/Ui/RaidPanel.cs",
    ];

    private static string AllowPath => Path.Combine(TestPaths.Root, "tests", "Core.Tests", "Architecture", "UiStyleBan.allow.txt");

    [GeneratedRegex(@"\bAddTheme\w+Override\s*\(|\bnew\s+StyleBox\w*\b|\bnew\s+Color\s*\(|\bColor\.FromHtml\s*\(")]
    private static partial Regex Banned();

    [GeneratedRegex(@"CustomMinimumSize\s*=\s*new\s+Vector2I?\s*\(([^()]*)\)")]
    private static partial Regex MinimumSize();

    [GeneratedRegex(@"^-?\d+(\.\d+)?[fFdDmM]?$")]
    private static partial Regex Number();

    [Fact]
    [Trait("Req", "FR-UI-06")]
    public void NoPanelMakesStylesOfItsOwnBeyondItsShrinkingAllowance()
    {
        Dictionary<string, (int Count, string Reason)> allowed = ReadAllowance();
        var problems = new StringBuilder();
        var suggestion = new StringBuilder();
        foreach (string file in ScannedFiles())
        {
            (int count, string sample) = Count(file);
            if (count > 0)
            {
                suggestion.Append(file).Append('|').Append(count).Append('|').AppendLine(allowed.TryGetValue(file, out var a) ? a.Reason : "?");
            }

            if (!allowed.TryGetValue(file, out (int Count, string Reason) allowance))
            {
                if (count > 0)
                {
                    problems.AppendLine(CultureInfo.InvariantCulture, $"{file}: {count} one-off styles, not on the list (first: {sample}). Use a theme variation, a token or a Kit component.");
                }

                continue;
            }

            if (count > allowance.Count)
            {
                problems.AppendLine(CultureInfo.InvariantCulture, $"{file}: {count} one-off styles, the list allows {allowance.Count} (first: {sample}).");
            }
            else if (count < allowance.Count)
            {
                problems.AppendLine(CultureInfo.InvariantCulture, $"{file}: {count} one-off styles, the list still allows {allowance.Count}: lower it to {count}{(count == 0 ? " (remove the line)." : ".")}");
            }
        }

        foreach (string file in allowed.Keys.Where(f => !File.Exists(Path.Combine(TestPaths.Root, f))))
        {
            problems.AppendLine(CultureInfo.InvariantCulture, $"{file}: on the list but gone; remove the line.");
        }

        Assert.True(problems.Length == 0, problems + "\nCounts now (path|count|reason):\n" + suggestion);
    }

    [Fact]
    public void TheKitAndTheRebuiltPanelsAreNeverOnTheListAndEveryLineHasAReason()
    {
        Dictionary<string, (int Count, string Reason)> allowed = ReadAllowance();
        Assert.DoesNotContain(allowed.Keys, f => f.StartsWith("src/Game/Ui/Kit/", StringComparison.Ordinal));
        Assert.All(_rebuilt, f => Assert.DoesNotContain(f, allowed.Keys));
        Assert.All(_sources, f => Assert.DoesNotContain(f, allowed.Keys));
        Assert.All(allowed, a => Assert.True(a.Value.Reason.Length >= 10, $"{a.Key}: the reason is missing"));
        Assert.All(_rebuilt.Concat(Directory.EnumerateFiles(Path.Combine(TestPaths.Root, "src", "Game", "Ui", "Kit"), "*.cs").Select(Relative)), f =>
        {
            if (!_sources.Contains(f))
            {
                Assert.Equal(0, Count(f).Count);
            }
        });
    }

    [Fact]
    public void TheRulesCatchEveryKindOfOneOffStyleAndLetTokensThrough()
    {
        Assert.Equal(1, CountText("label.AddThemeFontSizeOverride(\"font_size\", 20);"));
        Assert.Equal(1, CountText("var box = new StyleBoxFlat { BgColor = c };"));
        Assert.Equal(1, CountText("Color c = new Color(0.04f, 0.06f, 0.09f);"));
        Assert.Equal(1, CountText("Color c = Color.FromHtml(\"#202b37\");"));
        Assert.Equal(1, CountText("var b = new Button { CustomMinimumSize = new Vector2(40, 36) };"));
        Assert.Equal(1, CountText("b.CustomMinimumSize = new Vector2(0, 40);"));
        Assert.Equal(0, CountText("b.CustomMinimumSize = new Vector2(0, Tok.RowHeight);"));
        Assert.Equal(0, CountText("b.CustomMinimumSize = new Vector2(Tok.ButtonHeight + Tok.SpaceS, Tok.RowHeight);"));
        Assert.Equal(0, CountText("// label.AddThemeFontSizeOverride(\"font_size\", 20);"));
        Assert.Equal(0, CountText("label.ThemeTypeVariation = UiTheme.Muted;"));
    }

    // The scanned sources, repo-relative with forward slashes, the style sources left out.
    private static IEnumerable<string> ScannedFiles()
    {
        string game = Path.Combine(TestPaths.Root, "src", "Game");
        IEnumerable<string> files = Directory.EnumerateFiles(Path.Combine(game, "Ui"), "*.cs", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(game, "Menu"), "*.cs", SearchOption.AllDirectories))
            .Append(Path.Combine(game, "World", "MapWindow.cs"));
        return files.Select(Relative).Where(f => !_sources.Contains(f)).Order(StringComparer.Ordinal);
    }

    private static string Relative(string path) => Path.GetRelativePath(TestPaths.Root, path).Replace('\\', '/');

    private static (int Count, string Sample) Count(string file)
    {
        int count = 0;
        string sample = string.Empty;
        int number = 0;
        foreach (string line in File.ReadLines(Path.Combine(TestPaths.Root, file)))
        {
            number++;
            int here = CountText(line);
            if (here > 0 && sample.Length == 0)
            {
                sample = $"line {number}: {line.Trim()}";
            }

            count += here;
        }

        return (count, sample);
    }

    // The one-off styles on one line of source (comments do not count).
    private static int CountText(string line)
    {
        string code = line.TrimStart();
        if (code.StartsWith("//", StringComparison.Ordinal))
        {
            return 0;
        }

        int count = Banned().Count(code);
        foreach (Match m in MinimumSize().Matches(code))
        {
            if (m.Groups[1].Value.Split(',').Select(a => a.Trim()).Any(a => Number().IsMatch(a) && double.Parse(a.TrimEnd('f', 'F', 'd', 'D', 'm', 'M'), System.Globalization.CultureInfo.InvariantCulture) != 0))
            {
                count++;
            }
        }

        return count;
    }

    // path|count|reason per line; # starts a comment.
    private static Dictionary<string, (int Count, string Reason)> ReadAllowance()
    {
        var allowed = new Dictionary<string, (int, string)>(StringComparer.Ordinal);
        foreach (string raw in File.ReadLines(AllowPath))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            string[] parts = line.Split('|', 3);
            Assert.True(parts.Length == 3, $"UiStyleBan.allow.txt: '{line}' is not path|count|reason");
            Assert.True(allowed.TryAdd(parts[0].Trim(), (int.Parse(parts[1].Trim(), System.Globalization.CultureInfo.InvariantCulture), parts[2].Trim())), $"{parts[0]} is listed twice");
        }

        return allowed;
    }
}
