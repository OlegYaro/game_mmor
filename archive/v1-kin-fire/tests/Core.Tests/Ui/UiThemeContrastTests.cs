using Core.Tests.Content;
using Game.Ui.Kit;

namespace Core.Tests.Ui;

/// <summary>
/// The contrast of the theme's text in both styles — «Хрусталь» of the panels and «Пергамент» of the paper, whose sheets carry text
/// and buttons of their own (iteration 2, В1; UI v2 wave 1, FINAL-SPEC §4; ADR 0041) — on the token values
/// and without Godot: every text colour of the windows at least 4.5:1 on the panel (both ends of its gradient) and on an inset laid
/// over it, disabled text at least 3:1 and weaker than captions; the HUD's text on the bar; ink on the sheets, text on gold, on the
/// main button, on the chosen fill, on key caps and badges. A see-through surface is laid over both a black and a white world
/// first, so a light map under a panel cannot sink the text.
/// </summary>
public sealed class UiThemeContrastTests
{
    private const double MainText = 4.5;
    private const double DisabledText = 3.0;

    private static readonly Rgba _black = new(0, 0, 0, 255);
    private static readonly Rgba _white = new(255, 255, 255, 255);

    private static ThemeFile Data { get; } = ThemeFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, ThemeFile.Folder, ThemeFile.FileName)));

    public static TheoryData<UiStyleId> Styles() => [.. ThemeFile.AllStyles];

    private static ThemeColors C(UiStyleId style) => Data.Style(style).Colors;

    // Every colour the theme sets text in on the windows: main, muted, titles, links, the states, the relations.
    private static IEnumerable<(string Name, string Hex)> TextOnPanels(ThemeColors c)
    {
        yield return ("text.main", c.Text.Main);
        yield return ("text.muted", c.Text.Muted);
        yield return ("text.title", c.Text.Title);
        yield return ("text.link", c.Text.Link);
        yield return ("state.good", c.State.Good);
        yield return ("state.warn", c.State.Warn);
        yield return ("state.bad", c.State.Bad);
        yield return ("state.info", c.State.Info);
        yield return ("rel.friend", c.Rel.Friend);
        yield return ("rel.neutral", c.Rel.Neutral);
        yield return ("rel.hostile", c.Rel.Hostile);
    }

    // The grounds text lies on in a window, each over a black and a white world: both ends of the panel, an inset on each.
    private static IEnumerable<(string Name, Rgba Ground)> Grounds(ThemeColors c)
    {
        foreach (Rgba world in new[] { _black, _white })
        {
            foreach ((string name, string hex) in new[] { ("surface.panel", c.Surface.Panel), ("surface.panelEnd", c.Surface.PanelEnd) })
            {
                Rgba panel = Rgba.Parse(hex).Over(world);
                yield return (name, panel);
                yield return ("surface.inset on " + name, Rgba.Parse(c.Surface.Inset).Over(panel));
                yield return ("surface.raised on " + name, Rgba.Parse(c.Surface.Raised).Over(panel));
            }
        }
    }

    private static double On(string text, Rgba ground) => ContrastMath.Ratio(Rgba.Parse(text).Over(ground), ground);

    private static double Worst(string text, string surface) =>
        Math.Min(ContrastMath.TextOn(Rgba.Parse(text), Rgba.Parse(surface), _black), ContrastMath.TextOn(Rgba.Parse(text), Rgba.Parse(surface), _white));

    [Theory]
    [MemberData(nameof(Styles))]
    [Trait("Req", "FR-UI-06")]
    public void EveryTextColourReadsAtLeast4And5To1OnThePanelsAndTheInsets(UiStyleId style)
    {
        ThemeColors c = C(style);
        foreach ((string groundName, Rgba ground) in Grounds(c))
        {
            foreach ((string name, string text) in TextOnPanels(c))
            {
                double ratio = On(text, ground);
                Assert.True(ratio >= MainText, $"{style}: {name} on {groundName}: {ratio:F2}:1 < {MainText}:1");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Styles))]
    [Trait("Req", "FR-UI-06")]
    public void DisabledTextReadsAtLeast3To1AndStaysBelowMutedText(UiStyleId style)
    {
        ThemeColors c = C(style);
        foreach ((string groundName, Rgba ground) in Grounds(c))
        {
            double disabled = On(c.Text.Disabled, ground);
            Assert.True(disabled >= DisabledText, $"{style}: text.disabled on {groundName}: {disabled:F2}:1 < {DisabledText}:1");
            // Disabled must look less than a caption, or the player cannot tell it from working text.
            Assert.True(disabled < On(c.Text.Muted, ground), $"{style}: text.disabled is as strong as text.muted on {groundName}");
        }
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void TheHudKeepsItsTextReadableOverAnyWorld(UiStyleId style)
    {
        HudColors h = C(style).Hud;
        foreach (string surface in new[] { h.Bg, h.BgEnd })
        {
            foreach ((string name, string text) in new[] { ("hud.text", h.Text), ("hud.muted", h.Muted), ("hud.good", h.Good), ("hud.warn", h.Warn), ("hud.bad", h.Bad), ("hud.accentLight", h.AccentLight) })
            {
                double ratio = Worst(text, surface);
                Assert.True(ratio >= MainText, $"{style}: {name} on {surface}: {ratio:F2}:1");
            }
        }

        Assert.True(Worst(h.AccentInk, h.AccentLight) >= MainText, $"{style}: hud.accentInk on the accent fill");
        Assert.True(Worst(h.AccentInk, h.Accent) >= MainText, $"{style}: hud.accentInk on the accent");
        Assert.True(ContrastMath.TextOn(Rgba.Parse(h.KeyText), Rgba.Parse(h.KeyBg), Rgba.Parse(h.Bg).Over(_black)) >= MainText, $"{style}: the key cap");
        Assert.True(Worst(h.BadgeInfoText, h.BadgeInfo) >= MainText, $"{style}: the information badge");
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void InkOnTheSheetsAndTextOnGoldOnTheMainButtonAndOnTheChosenFillRead(UiStyleId style)
    {
        ThemeColors c = C(style);
        Assert.True(Worst(c.Text.Paper, c.Surface.Paper) >= MainText, $"{style}: text.paper");
        Assert.True(Worst(c.Text.PaperTitle, c.Surface.Paper) >= MainText, $"{style}: text.paperTitle");
        Assert.True(Worst(c.Accent.OnGold, c.Accent.Gold) >= MainText, $"{style}: accent.onGold");
        Assert.True(Worst(c.Accent.OnPrimary, c.Accent.Primary) >= MainText, $"{style}: accent.onPrimary");

        // The chosen tab: gold text on a gold tint over the glass (crystal), light text on the blue fill (parchment).
        Rgba panel = Rgba.Parse(c.Surface.Panel).Over(_white);
        Rgba chosen = style == UiStyleId.Parchment ? Rgba.Parse(c.Accent.Chosen) : Rgba.Parse(c.Surface.Chosen).Over(panel);
        Assert.True(On(c.Text.OnChosen, chosen) >= MainText, $"{style}: text.onChosen {On(c.Text.OnChosen, chosen):F2}:1");
    }

    [Fact]
    public void TheStylesAreDarkGlassAndLightPaper()
    {
        // FINAL-SPEC §4.2: crystal sets light text on dark glass, parchment dark ink on paper; both keep a dark bar over the world.
        double Lum(string hex) => ContrastMath.Luminance(Rgba.Parse(hex).Over(_black));
        ThemeColors crystal = C(UiStyleId.Crystal);
        ThemeColors parchment = C(UiStyleId.Parchment);
        Assert.True(Lum(crystal.Surface.Panel) < 0.05 && Lum(crystal.Text.Main) > 0.8);
        Assert.True(Lum(parchment.Surface.Panel) > 0.7 && Lum(parchment.Text.Main) < 0.05);
        Assert.All(new[] { crystal.Hud.Bg, parchment.Hud.Bg }, bg => Assert.True(Lum(bg) < 0.05));
        // Light text on gold is what ui-style.md §4 ruled out: the gold button carries dark text.
        Assert.True(Worst(crystal.Text.Main, crystal.Accent.Gold) < MainText);
    }

    [Fact]
    public void TheRatioIsTheOneOfWcag()
    {
        Assert.Equal(21.0, ContrastMath.Ratio(_white, _black), 3);
        Assert.Equal(1.0, ContrastMath.Ratio(_white, _white), 3);
        // #767676 on white is the well-known 4.54:1.
        Assert.Equal(4.54, ContrastMath.Ratio(new Rgba(0x76, 0x76, 0x76, 255), _white), 2);
        // Crystal's text on its glass over the dark world: about 15:1.
        ThemeColors c = C(UiStyleId.Crystal);
        Assert.InRange(ContrastMath.TextOn(Rgba.Parse(c.Text.Main), Rgba.Parse(c.Surface.Panel), _black), 13.0, 18.0);
    }
}
