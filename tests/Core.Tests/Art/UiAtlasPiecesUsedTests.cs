using System.Text.RegularExpressions;
using Core.Tests.Content;
using Game.Ui;

namespace Core.Tests.Art;

/// <summary>
/// Every piece of the interface atlas the game names in its code exists in <see cref="UiAtlasLayout"/> (night check 01.12.2026): the
/// chronicle's mark <c>mark_hammer</c> (a siege engine built, a hut razed) had no piece, and <see cref="UiAtlasLayout.Get"/> threw when
/// «Вести» or «Летопись» showed such an entry — the game closed with the crash dialog. The ids are found by their prefixes
/// (<c>mark_</c>, <c>seal_</c>, <c>cursor_</c>) and by the literal of every <c>UiTheme.Piece("…")</c>.
/// </summary>
public sealed partial class UiAtlasPiecesUsedTests
{
    [GeneratedRegex(@"""((?:mark|seal|cursor)_[a-z0-9_]+)""")]
    private static partial Regex PrefixedId();

    [GeneratedRegex(@"UiTheme\.Piece\(\s*""([a-z0-9_]+)""\s*\)")]
    private static partial Regex PieceCall();

    [Fact]
    public void EveryAtlasPieceTheGameNamesIsInTheLayout()
    {
        string game = Path.Combine(TestPaths.Root, "src", "Game");
        var named = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(game, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(TestPaths.Root, file);
            if (relative.Contains(Path.DirectorySeparatorChar + ".godot" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                || file.EndsWith("UiAtlasLayout.cs", StringComparison.Ordinal))
            {
                continue;
            }

            string text = File.ReadAllText(file);
            foreach (Match match in PrefixedId().Matches(text).Concat(PieceCall().Matches(text)))
            {
                named.TryAdd(match.Groups[1].Value, relative);
            }
        }

        Assert.Contains("mark_hammer", named.Keys);
        HashSet<string> pieces = [.. UiAtlasLayout.Pieces.Select(p => p.Id)];
        string[] missing = [.. named.Where(n => !pieces.Contains(n.Key)).Select(n => $"{n.Key} ({n.Value})")];
        Assert.True(missing.Length == 0, "Atlas pieces named in the code but missing in UiAtlasLayout: " + string.Join(", ", missing));
    }
}
