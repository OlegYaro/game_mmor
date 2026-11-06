using Core.Tests.Content;
using Game.Ui.Kit;

namespace Core.Tests.Ui;

/// <summary>
/// The contrast of the theme's text (iteration 2, В1, 04_ui_design.md §A2, docs/research/ui-style.md §4 and §10 p. 6), on the
/// token values and without Godot: every text colour at least 4.5:1 on the panels and the insets (rows, fields), disabled text at
/// least 3:1; ink on parchment and dark text on gold at least 4.5:1. A see-through surface is laid over both a black and a white
/// world first, so a light map under a panel cannot sink the text.
/// </summary>
public sealed class UiThemeContrastTests
{
    private const double MainText = 4.5;
    private const double DisabledText = 3.0;

    private static readonly Rgba _black = new(0, 0, 0, 255);
    private static readonly Rgba _white = new(255, 255, 255, 255);

    private static ThemeFile Data { get; } = ThemeFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, ThemeFile.Folder, ThemeFile.FileName)));

    // Every colour the theme sets text in on wood: main, muted, the states, the gold of titles, the relations.
    private static IEnumerable<(string Name, string Hex)> TextOnWood()
    {
        ThemeColors c = Data.Colors;
        yield return ("text.main", c.Text.Main);
        yield return ("text.muted", c.Text.Muted);
        yield return ("state.good", c.State.Good);
        yield return ("state.warn", c.State.Warn);
        yield return ("state.bad", c.State.Bad);
        yield return ("state.info", c.State.Info);
        yield return ("accent.goldLight", c.Accent.GoldLight);
        yield return ("rel.friend", c.Rel.Friend);
        yield return ("rel.neutral", c.Rel.Neutral);
        yield return ("rel.hostile", c.Rel.Hostile);
    }

    private static IEnumerable<(string Name, string Hex)> Wood()
    {
        yield return ("surface.panel", Data.Colors.Surface.Panel);
        yield return ("surface.inset", Data.Colors.Surface.Inset);
    }

    private static double Worst(string text, string surface) =>
        Math.Min(ContrastMath.TextOn(Rgba.Parse(text), Rgba.Parse(surface), _black), ContrastMath.TextOn(Rgba.Parse(text), Rgba.Parse(surface), _white));

    [Fact]
    [Trait("Req", "FR-UI-06")]
    public void EveryTextColourReadsAtLeast4And5To1OnThePanelsAndTheInsets()
    {
        foreach ((string surfaceName, string surface) in Wood())
        {
            foreach ((string name, string text) in TextOnWood())
            {
                double ratio = Worst(text, surface);
                Assert.True(ratio >= MainText, $"{name} on {surfaceName}: {ratio:F2}:1 < {MainText}:1");
            }
        }
    }

    [Fact]
    [Trait("Req", "FR-UI-06")]
    public void DisabledTextReadsAtLeast3To1AndStaysBelowMutedText()
    {
        foreach ((string surfaceName, string surface) in Wood())
        {
            double disabled = Worst(Data.Colors.Text.Disabled, surface);
            Assert.True(disabled >= DisabledText, $"text.disabled on {surfaceName}: {disabled:F2}:1 < {DisabledText}:1");
            // Disabled must look less than a caption, or the player cannot tell it from working text.
            Assert.True(disabled < Worst(Data.Colors.Text.Muted, surface), $"text.disabled is as strong as text.muted on {surfaceName}");
        }
    }

    [Fact]
    public void TheHudStripKeepsItsTextReadableOverAnyWorld()
    {
        foreach (string text in new[] { Data.Colors.Text.Main, Data.Colors.Text.Muted })
        {
            double ratio = Worst(text, Data.Colors.Surface.Hud);
            Assert.True(ratio >= MainText, $"{text} on surface.hud: {ratio:F2}:1");
        }
    }

    [Fact]
    public void InkOnParchmentAndDarkTextOnGoldRead()
    {
        ThemeColors c = Data.Colors;
        Assert.True(Worst(c.Text.Paper, c.Surface.Paper) >= MainText);
        Assert.True(Worst(c.Text.PaperTitle, c.Surface.Paper) >= MainText);
        Assert.True(Worst(c.Accent.OnGold, c.Accent.Gold) >= MainText);
        // Light text on gold is what ui-style.md §4 ruled out (2.1:1): the gold button carries dark text.
        Assert.True(Worst(c.Text.Main, c.Accent.Gold) < MainText);
    }

    [Fact]
    public void TheRatioIsTheOneOfWcag()
    {
        Assert.Equal(21.0, ContrastMath.Ratio(_white, _black), 3);
        Assert.Equal(1.0, ContrastMath.Ratio(_white, _white), 3);
        // #767676 on white is the well-known 4.54:1.
        Assert.Equal(4.54, ContrastMath.Ratio(new Rgba(0x76, 0x76, 0x76, 255), _white), 2);
        // The design's figure: text.main on surface.panel ≈ 12.7:1 (04_ui_design.md §A2).
        Assert.InRange(ContrastMath.TextOn(Rgba.Parse(Data.Colors.Text.Main), Rgba.Parse(Data.Colors.Surface.Panel), _black), 12.0, 14.0);
    }
}
