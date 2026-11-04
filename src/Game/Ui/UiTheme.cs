using Game.Cinema;
using Godot;

namespace Game.Ui;

/// <summary>
/// The one look of every menu and panel, built in code (no .tres). Two directions (ADR 0019), chosen by the data
/// (<c>data/ui/cinema.json</c>, <c>defaults.direction</c>): <see cref="UiDirection.Parchment"/> (direction A of
/// <c>docs/research/ui-style.md</c>: walnut panels with brass rims, a tapestry top bar, parchment letters and scroll tooltips cut
/// as 9-slice frames from the ArtGen atlas <c>art/atlas_ui.png</c>, the book fonts of the data with Cyrillic, plate-glove
/// cursors) and <see cref="UiDirection.Classic"/> (the palette of <c>docs/mockups/ui-mockups.html</c>: dark translucent rounded
/// panels, accent blue, the system font). Both share the variation names, the font scale that stays readable at 1280×720
/// (the 1920×1080 design space shrinks to two thirds there) and the spacing scale. <see cref="ApplyTo"/> gives the theme to the
/// top controls of a canvas layer (themes do not cross a <see cref="CanvasLayer"/>). Variations are named by the constants
/// below; a control picks one with <see cref="Control.ThemeTypeVariation"/>. The colours are the active direction's.
/// </summary>
public static class UiTheme
{
    /// <summary>Small text: secondary lines, hints, table headers.</summary>
    public const int FontSmall = 16;

    /// <summary>Normal text (the theme default).</summary>
    public const int FontNormal = 18;

    /// <summary>Titles of panels and windows.</summary>
    public const int FontTitle = 24;

    /// <summary>Big headings (pause and main menu).</summary>
    public const int FontHeading = 32;

    /// <summary>Spacing: tight.</summary>
    public const int SpaceS = 8;

    /// <summary>Spacing: normal (panel padding).</summary>
    public const int SpaceM = 12;

    /// <summary>Spacing: wide (gap to the screen edge).</summary>
    public const int SpaceL = 16;

    /// <summary>Corner radius of panels.</summary>
    public const int Radius = 8;

    /// <summary>Label variation: small muted text.</summary>
    public const string Muted = "MutedLabel";

    /// <summary>Label variation: small text in the normal colour.</summary>
    public const string Small = "SmallLabel";

    /// <summary>Label variation: panel and window titles.</summary>
    public const string Title = "TitleLabel";

    /// <summary>Label variation: big menu headings.</summary>
    public const string Heading = "HeadingLabel";

    /// <summary>Label variation: red text (a reason something is not possible).</summary>
    public const string BadText = "BadLabel";

    /// <summary>Label variation: green text.</summary>
    public const string GoodText = "GoodLabel";

    /// <summary>Label variation: amber text (warnings).</summary>
    public const string WarnText = "WarnLabel";

    /// <summary>PanelContainer variation: the lighter translucent strip of the HUD.</summary>
    public const string HudPanel = "HudPanel";

    /// <summary>PanelContainer variation: a block of the alert column under the top bar (the raid, the player's own raid).</summary>
    public const string AlertPanel = "AlertPanel";

    /// <summary>PanelContainer variation: an inset block inside a panel.</summary>
    public const string InsetPanel = "InsetPanel";

    /// <summary>PanelContainer variation: a toast.</summary>
    public const string ToastPanel = "ToastPanel";

    /// <summary>PanelContainer variation: a red alarm block.</summary>
    public const string AlarmPanel = "AlarmPanel";

    /// <summary>Button variation: the main action (accent fill).</summary>
    public const string AccentButton = "AccentButton";

    /// <summary>Button variation of the trade button while a caravan stands (gold, not the blue of "Build"; it also pulses).</summary>
    public const string CaravanButton = "CaravanButton";

    /// <summary>Button variation: a destructive action (red border and text).</summary>
    public const string DangerButton = "DangerButton";

    /// <summary>Button variation: a category tab (toggle; the pressed tab is filled with the accent).</summary>
    public const string TabButton = "TabButton";

    /// <summary>Button variation: a building card (toggle; the chosen card has the yellow selection border).</summary>
    public const string CardButton = "CardButton";

    /// <summary>Button variation: a flat icon-like button (the window close cross).</summary>
    public const string FlatButton = "FlatButton";

    /// <summary>PanelContainer variation: the resource strip of the top bar (less see-through than the HUD strip, for contrast on a light map).</summary>
    public const string ResourcePanel = "ResourcePanel";

    /// <summary>PanelContainer variation: one slot of the resource strip.</summary>
    public const string ResourceSlot = "ResourceSlot";

    /// <summary>PanelContainer variation: a slot that runs low (amber border; the icon also gets a "!" badge).</summary>
    public const string ResourceSlotLow = "ResourceSlotLow";

    /// <summary>PanelContainer variation: a slot with nothing left (red, thicker border; the icon also gets a "!" badge).</summary>
    public const string ResourceSlotNone = "ResourceSlotNone";

    /// <summary>Narrowest resource slot (icon, number, trend mark), so the strip does not jump while numbers change.</summary>
    public const int SlotMinWidth = 112;

    /// <summary>Height of a resource slot.</summary>
    public const int SlotHeight = 38;

    /// <summary>Side of a resource icon in the strip.</summary>
    public const int ResourceIconSize = 28;

    /// <summary>ProgressBar variation: red fill (health running low).</summary>
    public const string BadBar = "BadBar";

    /// <summary>ProgressBar variation: amber fill.</summary>
    public const string WarnBar = "WarnBar";

    /// <summary>Panel background.</summary>
    public static Color PanelBg => Palette.PanelBg;

    /// <summary>HUD strip background (lighter, more see-through).</summary>
    public static Color HudBg => Palette.HudBg;

    /// <summary>Second surface: buttons, insets.</summary>
    public static Color Panel2 => Palette.Panel2;

    /// <summary>Second surface under the pointer.</summary>
    public static Color Panel2Hover => Palette.Panel2Hover;

    /// <summary>Thin borders and separators.</summary>
    public static Color Line => Palette.Line;

    /// <summary>Main text.</summary>
    public static Color Ink => Palette.Ink;

    /// <summary>Secondary text.</summary>
    public static Color Mute => Palette.Mute;

    /// <summary>Accent (selected tab, main button).</summary>
    public static Color Accent => Palette.Accent;

    /// <summary>Light accent (hover border, links, highlights on dark).</summary>
    public static Color AccentLight => Palette.AccentLight;

    /// <summary>Good / available.</summary>
    public static Color Good => Palette.Good;

    /// <summary>Warning.</summary>
    public static Color Warn => Palette.Warn;

    /// <summary>Bad / missing / not possible.</summary>
    public static Color Bad => Palette.Bad;

    /// <summary>Selection (chosen card, focused row).</summary>
    public static Color Selection => Palette.Selection;

    /// <summary>Parchment of letters, tooltips and the chronicle (classic: the panel colour).</summary>
    public static Color Paper => Palette.Paper;

    /// <summary>Ink on <see cref="Paper"/>.</summary>
    public static Color PaperInk => Palette.PaperInk;

    /// <summary>Titles and signatures on <see cref="Paper"/>.</summary>
    public static Color PaperTitle => Palette.PaperTitle;

    /// <summary>Text on an accent (gold) button.</summary>
    public static Color AccentInk => Palette.AccentInk;

    /// <summary>Label variation: the text of a letter or a chronicle page (letter font, ink on parchment).</summary>
    public const string LetterText = "LetterLabel";

    /// <summary>RichTextLabel variation: the text of a letter (letter font, ink on parchment; the drop cap is BBCode).</summary>
    public const string LetterRich = "LetterRichLabel";

    /// <summary>Label variation: the title of a letter or a chronicle page.</summary>
    public const string LetterTitle = "LetterTitleLabel";

    /// <summary>Label variation: the signature under a letter, the date of a chronicle entry.</summary>
    public const string Signature = "SignatureLabel";

    /// <summary>Label variation: the big title of a scene (the era, the first dawn), light with a dark outline over the world.</summary>
    public const string CinemaTitle = "CinemaTitleLabel";

    /// <summary>Label variation: the line under a scene title.</summary>
    public const string CinemaSubtitle = "CinemaSubtitleLabel";

    /// <summary>Label variation: the herald's line (letter font on the dark strip).</summary>
    public const string HeraldText = "HeraldLabel";

    /// <summary>Label variation: short numbers in the pixel font (countdowns).</summary>
    public const string NumbersText = "NumbersLabel";

    /// <summary>PanelContainer variation: a parchment sheet (chronicle pages).</summary>
    public const string ParchmentPanel = "ParchmentPanel";

    /// <summary>PanelContainer variation: a letter (parchment with an ink rule).</summary>
    public const string LetterPanel = "LetterPanel";

    /// <summary>PanelContainer variation: the herald's strip.</summary>
    public const string HeraldPanel = "HeraldPanel";

    /// <summary>Font size of a scene title.</summary>
    public const int FontCinema = 56;

    /// <summary>Font size of the text of letters and the chronicle.</summary>
    public const int FontLetter = 21;

    private const string AtlasPath = "res://" + UiAtlasLayout.ResourcePath;

    // Extra pixels of the parchment look's font sizes (see BuildParchment).
    private const int BookBump = 2;

    private static Theme? _shared;
    private static PaletteSet? _palette;
    private static Texture2D? _atlas;
    private static readonly Dictionary<FontRole, Font> _fonts = [];

    /// <summary>The theme (built once).</summary>
    public static Theme Shared => _shared ??= Palette.Direction == UiDirection.Parchment && Atlas is { } atlas ? BuildParchment(atlas) : BuildClassic();

    /// <summary>The look in use: the data's direction, or classic when the data or the atlas is missing.</summary>
    public static UiDirection Direction => Palette.Direction;

    /// <summary>The interface atlas (frames, cursors, seals, marks), or null when it is missing.</summary>
    public static Texture2D? Atlas => _atlas ??= ResourceLoader.Exists(AtlasPath) ? GD.Load<Texture2D>(AtlasPath) : null;

    /// <summary>The font of a role from the data, or null (classic look, a missing file): the theme's default font is used then.</summary>
    public static Font? FontOf(FontRole role)
    {
        if (Palette.Direction != UiDirection.Parchment)
        {
            return null;
        }

        if (_fonts.TryGetValue(role, out Font? cached))
        {
            return cached;
        }

        if (CinemaConfig.Shared?.FontOf(role) is not { } setting || !ResourceLoader.Exists("res://" + setting.File))
        {
            return null;
        }

        FontFile font = GD.Load<FontFile>("res://" + setting.File);
        if (setting.Pixel)
        {
            font.Antialiasing = TextServer.FontAntialiasing.None;
            font.Hinting = TextServer.Hinting.None;
            font.SubpixelPositioning = TextServer.SubpixelPositioning.Disabled;
        }

        // A glyph the font lacks (Pixelify Sans has no Cyrillic О and П) comes from the body font.
        if (role != FontRole.Body && FontOf(FontRole.Body) is FontFile body)
        {
            font.Fallbacks = [body];
        }

        _fonts[role] = font;
        return font;
    }

    /// <summary>A picture of the interface atlas (a seal, a margin mark, the horn), or null without the atlas.</summary>
    public static AtlasTexture? Piece(string id)
    {
        if (Atlas is not { } atlas)
        {
            return null;
        }

        UiPiece p = UiAtlasLayout.Get(id);
        return new AtlasTexture { Atlas = atlas, Region = new Rect2(p.X, p.Y, p.Width, p.Height) };
    }

    /// <summary>
    /// The plate-glove pointer and the gold hand over buttons (parchment look only; no-op in the classic look, headless or
    /// without the atlas).
    /// </summary>
    public static void ApplyCursors()
    {
        if (Palette.Direction != UiDirection.Parchment || Atlas is not { } atlas || DisplayServer.GetName() == "headless")
        {
            return;
        }

        Image image = atlas.GetImage();
        foreach ((string id, Input.CursorShape shape) in new[] { ("cursor_gauntlet", Input.CursorShape.Arrow), ("cursor_hand", Input.CursorShape.PointingHand) })
        {
            UiPiece p = UiAtlasLayout.Get(id);
            Image cursor = image.GetRegion(new Rect2I(p.X, p.Y, p.Width, p.Height));
            Input.SetCustomMouseCursor(ImageTexture.CreateFromImage(cursor), shape, Vector2.Zero);
        }
    }

    /// <summary>
    /// Gives back the cursors and drops the cached theme, atlas and fonts (when the game quits: a texture still held after the
    /// rendering server has stopped is reported as a leak).
    /// </summary>
    public static void Release()
    {
        if (DisplayServer.GetName() != "headless")
        {
            Input.SetCustomMouseCursor(null, Input.CursorShape.Arrow);
            Input.SetCustomMouseCursor(null, Input.CursorShape.PointingHand);
        }

        _shared = null;
        _atlas = null;
        _fonts.Clear();
    }

    // The palette of the data's direction; classic without data or without the atlas.
    private static PaletteSet Palette => _palette ??= CinemaConfig.Shared?.Defaults.Direction == UiDirection.Parchment && Atlas is not null
        ? PaletteSet.ParchmentSet
        : PaletteSet.ClassicSet;

    /// <summary>Gives the theme to every control directly under <paramref name="layer"/> (a canvas layer stops theme inheritance).</summary>
    public static void ApplyTo(Node layer)
    {
        ArgumentNullException.ThrowIfNull(layer);
        foreach (Node child in layer.GetChildren())
        {
            if (child is Control control)
            {
                control.Theme = Shared;
            }
        }
    }

    /// <summary>A flat rounded box.</summary>
    public static StyleBoxFlat Box(Color bg, Color border, int borderWidth = 1, int radius = Radius, int padX = SpaceM, int padY = SpaceS)
    {
        var box = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            AntiAliasing = true,
        };
        box.SetBorderWidthAll(borderWidth);
        box.SetCornerRadiusAll(radius);
        box.ContentMarginLeft = padX;
        box.ContentMarginRight = padX;
        box.ContentMarginTop = padY;
        box.ContentMarginBottom = padY;
        return box;
    }

    /// <summary>A label with the translation key or text <paramref name="text"/> and a variation (null: normal text).</summary>
    public static Label Label(string text, string? variation = null, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var label = new Label { Text = text, HorizontalAlignment = align, MouseFilter = Control.MouseFilterEnum.Ignore };
        if (variation is not null)
        {
            label.ThemeTypeVariation = variation;
        }

        return label;
    }

    /// <summary>A small coloured dot (an item's category colour, a marker in a legend).</summary>
    public static Panel Dot(Color color, int size = 10)
    {
        var dot = new Panel { CustomMinimumSize = new Vector2(size, size), MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        dot.AddThemeStyleboxOverride("panel", Box(color, color.Darkened(0.5f), 1, size / 2, 0, 0));
        return dot;
    }

    /// <summary>Colour of an item category (the dot in front of resource names; there are no item icons yet).</summary>
    public static Color CategoryColor(string? category) => category switch
    {
        "food" => Color.FromHtml("#7cc46a"),
        "currency" => Color.FromHtml("#f2c94c"),
        "material" => Color.FromHtml("#8fb4d8"),
        _ => Color.FromHtml("#b68a5a"),
    };

    /// <summary>
    /// Colour of a top bar group (<c>Core.Content.ItemUiGroups</c>, plus <c>residents</c>): the fill of its icon. Each icon also
    /// has its own shape (<see cref="ResourceIcon"/>), so colour is never the only sign.
    /// </summary>
    public static Color GroupColor(string? group) => group switch
    {
        "food" => Color.FromHtml("#7cc46a"),
        "wood" => Color.FromHtml("#b68a5a"),
        "stone" => Color.FromHtml("#a3adb8"),
        "metal" => Color.FromHtml("#8fb4d8"),
        "weapon" => Color.FromHtml("#d5dbe2"),
        "money" => Color.FromHtml("#f2c94c"),
        "residents" => Color.FromHtml("#e3b48a"),
        "storage" => Color.FromHtml("#c9a26b"),
        _ => Mute,
    };

    private static Theme BuildClassic()
    {
        var theme = new Theme { DefaultFontSize = FontNormal };

        // Labels.
        theme.SetColor("font_color", "Label", Ink);
        theme.SetColor("font_shadow_color", "Label", new Color(0, 0, 0, 0));
        Variation(theme, Muted, "Label");
        theme.SetColor("font_color", Muted, Mute);
        theme.SetFontSize("font_size", Muted, FontSmall);
        Variation(theme, Small, "Label");
        theme.SetFontSize("font_size", Small, FontSmall);
        Variation(theme, Title, "Label");
        theme.SetFontSize("font_size", Title, FontTitle);
        Variation(theme, Heading, "Label");
        theme.SetFontSize("font_size", Heading, FontHeading);
        Variation(theme, BadText, "Label");
        theme.SetColor("font_color", BadText, Bad);
        theme.SetFontSize("font_size", BadText, FontSmall);
        Variation(theme, GoodText, "Label");
        theme.SetColor("font_color", GoodText, Good);
        theme.SetFontSize("font_size", GoodText, FontSmall);
        Variation(theme, WarnText, "Label");
        theme.SetColor("font_color", WarnText, Warn);
        theme.SetFontSize("font_size", WarnText, FontSmall);
        theme.SetColor("default_color", "RichTextLabel", Ink);

        // Panels.
        StyleBoxFlat panel = Box(PanelBg, Line, 1, Radius, SpaceM, SpaceM);
        panel.ShadowColor = new Color(0, 0, 0, 0.35f);
        panel.ShadowSize = 6;
        theme.SetStylebox("panel", "PanelContainer", panel);
        theme.SetStylebox("panel", "Panel", Box(PanelBg, Line, 1, Radius, 0, 0));
        Variation(theme, HudPanel, "PanelContainer");
        theme.SetStylebox("panel", HudPanel, Box(HudBg, new Color(Line, 0.8f), 1, Radius, SpaceM, 6));
        Variation(theme, AlertPanel, "PanelContainer");
        theme.SetStylebox("panel", AlertPanel, Box(HudBg, new Color(Line, 0.8f), 1, Radius, SpaceM, 6));
        Variation(theme, InsetPanel, "PanelContainer");
        theme.SetStylebox("panel", InsetPanel, Box(Panel2, Line, 1, 6, SpaceM, SpaceS));
        Variation(theme, ToastPanel, "PanelContainer");
        StyleBoxFlat toast = Box(new Color(0.07f, 0.1f, 0.14f, 0.95f), Line, 1, Radius, SpaceL, SpaceS);
        toast.BorderWidthLeft = 4;
        toast.BorderColor = AccentLight;
        theme.SetStylebox("panel", ToastPanel, toast);
        Variation(theme, AlarmPanel, "PanelContainer");
        theme.SetStylebox("panel", AlarmPanel, Box(new Color(Bad.Darkened(0.45f), 0.92f), Bad, 2, Radius, SpaceM, 6));
        Variation(theme, ResourcePanel, "PanelContainer");
        theme.SetStylebox("panel", ResourcePanel, Box(new Color(HudBg, 0.92f), new Color(Line, 0.8f), 1, Radius, SpaceS, 6));
        Variation(theme, ResourceSlot, "PanelContainer");
        theme.SetStylebox("panel", ResourceSlot, Box(new Color(Panel2, 0.55f), new Color(Line, 0.55f), 1, 6, 6, 2));
        Variation(theme, ResourceSlotLow, "PanelContainer");
        theme.SetStylebox("panel", ResourceSlotLow, Box(new Color(Warn.Darkened(0.75f), 0.85f), Warn, 1, 6, 6, 2));
        Variation(theme, ResourceSlotNone, "PanelContainer");
        theme.SetStylebox("panel", ResourceSlotNone, Box(new Color(Bad.Darkened(0.7f), 0.85f), Bad, 2, 6, 6, 2));

        // Buttons.
        ButtonStyles(theme, "Button", Panel2, Panel2Hover, Accent, Line, AccentLight);
        theme.SetColor("font_color", "Button", Ink);
        theme.SetColor("font_hover_color", "Button", Colors.White);
        theme.SetColor("font_pressed_color", "Button", Colors.White);
        theme.SetColor("font_hover_pressed_color", "Button", Colors.White);
        theme.SetColor("font_focus_color", "Button", Ink);
        theme.SetColor("font_disabled_color", "Button", new Color(Mute, 0.7f));
        theme.SetConstant("h_separation", "Button", SpaceS);

        Variation(theme, AccentButton, "Button");
        ButtonStyles(theme, AccentButton, Accent, Accent.Lightened(0.12f), Accent.Darkened(0.2f), Accent, AccentLight);
        Variation(theme, CaravanButton, "Button");
        ButtonStyles(theme, CaravanButton, Warn.Darkened(0.55f), Warn.Darkened(0.4f), Warn.Darkened(0.65f), Warn, Warn.Lightened(0.2f));
        theme.SetColor("font_color", CaravanButton, Colors.White);
        Variation(theme, DangerButton, "Button");
        ButtonStyles(theme, DangerButton, Panel2, new Color(Bad.Darkened(0.6f), 1f), Bad.Darkened(0.3f), Bad.Darkened(0.2f), Bad);
        theme.SetColor("font_color", DangerButton, Bad);
        theme.SetColor("font_hover_color", DangerButton, Bad.Lightened(0.2f));

        Variation(theme, TabButton, "Button");
        ButtonStyles(theme, TabButton, new Color(Panel2, 0.6f), Panel2Hover, Accent, new Color(Line, 0.6f), AccentLight);
        theme.SetStylebox("hover_pressed", TabButton, Box(Accent.Lightened(0.08f), AccentLight, 1, 6, SpaceM, 6));
        theme.SetColor("font_color", TabButton, Mute);
        theme.SetColor("font_pressed_color", TabButton, Colors.White);

        Variation(theme, CardButton, "Button");
        StyleBoxFlat card = Box(new Color(0.098f, 0.129f, 0.165f, 0.98f), Line, 1, Radius, SpaceS, SpaceS);
        StyleBoxFlat cardHover = Box(Color.FromHtml("#202b37"), AccentLight, 1, Radius, SpaceS, SpaceS);
        StyleBoxFlat cardChosen = Box(Color.FromHtml("#202b37"), Selection, 2, Radius, SpaceS, SpaceS);
        StyleBoxFlat cardDisabled = Box(new Color(0.08f, 0.1f, 0.13f, 0.95f), new Color(Line, 0.6f), 1, Radius, SpaceS, SpaceS);
        theme.SetStylebox("normal", CardButton, card);
        theme.SetStylebox("hover", CardButton, cardHover);
        theme.SetStylebox("pressed", CardButton, cardChosen);
        theme.SetStylebox("hover_pressed", CardButton, cardChosen);
        theme.SetStylebox("disabled", CardButton, cardDisabled);
        theme.SetStylebox("focus", CardButton, new StyleBoxEmpty());

        Variation(theme, FlatButton, "Button");
        theme.SetStylebox("normal", FlatButton, Box(new Color(0, 0, 0, 0), new Color(0, 0, 0, 0), 0, 6, SpaceS, 2));
        theme.SetStylebox("hover", FlatButton, Box(Panel2Hover, Line, 1, 6, SpaceS, 2));
        theme.SetStylebox("pressed", FlatButton, Box(Accent, Accent, 1, 6, SpaceS, 2));
        theme.SetColor("font_color", FlatButton, Mute);

        // Menu buttons, option buttons and check boxes share the button look.
        foreach (string type in new[] { "MenuButton", "OptionButton" })
        {
            ButtonStyles(theme, type, Panel2, Panel2Hover, Accent, Line, AccentLight);
            theme.SetColor("font_color", type, Ink);
            theme.SetColor("font_disabled_color", type, Mute);
        }

        theme.SetColor("font_color", "CheckBox", Ink);
        theme.SetColor("font_pressed_color", "CheckBox", Ink);
        theme.SetColor("font_hover_color", "CheckBox", Colors.White);

        // Pop-up menus, dialogs, tooltips.
        theme.SetStylebox("panel", "PopupMenu", Box(PanelBg, Line, 1, 6, 4, 4));
        theme.SetStylebox("hover", "PopupMenu", Box(Accent, Accent, 0, 4, 4, 2));
        theme.SetColor("font_color", "PopupMenu", Ink);
        theme.SetColor("font_hover_color", "PopupMenu", Colors.White);
        theme.SetStylebox("panel", "PopupPanel", Box(PanelBg, Line, 1, 6, SpaceS, SpaceS));
        theme.SetStylebox("panel", "AcceptDialog", Box(PanelBg, Line, 0, 0, SpaceL, SpaceL));
        theme.SetStylebox("embedded_border", "Window", Box(PanelBg, Line, 1, Radius, 0, 0));
        theme.SetColor("title_color", "Window", Ink);
        theme.SetStylebox("panel", "TooltipPanel", Box(new Color(0.04f, 0.06f, 0.09f, 0.97f), Line, 1, 6, SpaceM, SpaceS));
        theme.SetColor("font_color", "TooltipLabel", Ink);
        theme.SetFontSize("font_size", "TooltipLabel", FontSmall);

        // Text input.
        theme.SetStylebox("normal", "LineEdit", Box(Panel2, Line, 1, 6, SpaceS, 6));
        theme.SetStylebox("focus", "LineEdit", Box(new Color(0, 0, 0, 0), AccentLight, 1, 6, SpaceS, 6));
        theme.SetColor("font_color", "LineEdit", Ink);

        // Bars.
        theme.SetStylebox("background", "ProgressBar", Box(new Color(0, 0, 0, 0.45f), Line, 1, 4, 0, 0));
        theme.SetStylebox("fill", "ProgressBar", Box(Good, Good, 0, 4, 0, 0));
        theme.SetColor("font_color", "ProgressBar", Ink);
        theme.SetFontSize("font_size", "ProgressBar", FontSmall - 2);
        Variation(theme, BadBar, "ProgressBar");
        theme.SetStylebox("fill", BadBar, Box(Bad, Bad, 0, 4, 0, 0));
        Variation(theme, WarnBar, "ProgressBar");
        theme.SetStylebox("fill", WarnBar, Box(Warn, Warn, 0, 4, 0, 0));

        // Tabs (TabContainer / TabBar), in case a panel uses them.
        theme.SetStylebox("tab_selected", "TabContainer", Box(Accent, Accent, 0, 6, SpaceM, 6));
        theme.SetStylebox("tab_unselected", "TabContainer", Box(Panel2, Line, 1, 6, SpaceM, 6));
        theme.SetStylebox("tab_hovered", "TabContainer", Box(Panel2Hover, AccentLight, 1, 6, SpaceM, 6));
        theme.SetStylebox("panel", "TabContainer", Box(PanelBg, Line, 1, Radius, SpaceM, SpaceM));

        // Scroll bars: slim.
        foreach (string bar in new[] { "VScrollBar", "HScrollBar" })
        {
            theme.SetStylebox("scroll", bar, Box(new Color(0, 0, 0, 0.25f), new Color(0, 0, 0, 0), 0, 4, 4, 4));
            theme.SetStylebox("grabber", bar, Box(Line, Line, 0, 4, 4, 4));
            theme.SetStylebox("grabber_highlight", bar, Box(Mute, Mute, 0, 4, 4, 4));
            theme.SetStylebox("grabber_pressed", bar, Box(AccentLight, AccentLight, 0, 4, 4, 4));
        }

        // Separators and containers.
        theme.SetConstant("separation", "VBoxContainer", SpaceS);
        theme.SetConstant("separation", "HBoxContainer", SpaceS);
        theme.SetConstant("h_separation", "GridContainer", SpaceM);
        theme.SetConstant("v_separation", "GridContainer", 6);
        theme.SetConstant("h_separation", "HFlowContainer", SpaceS);
        theme.SetConstant("v_separation", "HFlowContainer", SpaceS);
        theme.SetStylebox("separator", "HSeparator", Box(Line, Line, 0, 0, 0, 0));
        theme.SetConstant("separation", "HSeparator", 6);

        // The cinema's panels (ADR 0019) in the flat look.
        Variation(theme, ParchmentPanel, "PanelContainer");
        theme.SetStylebox("panel", ParchmentPanel, Box(PanelBg, Line, 1, Radius, SpaceL, SpaceM));
        Variation(theme, LetterPanel, "PanelContainer");
        theme.SetStylebox("panel", LetterPanel, Box(PanelBg, AccentLight, 2, Radius, SpaceL + 8, SpaceL));
        Variation(theme, HeraldPanel, "PanelContainer");
        theme.SetStylebox("panel", HeraldPanel, theme.GetStylebox("panel", ToastPanel));
        CinemaLabels(theme);
        return theme;
    }

    // Direction A (ADR 0019): walnut and brass frames from the atlas, parchment for letters and tooltips, the data's fonts.
    // Light text on wood, dark ink on parchment; a gold button carries dark text (light text on gold is 2.1:1, ui-style.md §4).
    private static Theme BuildParchment(Texture2D atlas)
    {
        // The book fonts have a smaller eye than the system font: two pixels more keep the same reading size
        // (docs/research/ui-style.md §10: 18/20/26/34 in the design space).
        var theme = new Theme { DefaultFontSize = FontNormal + BookBump };
        if (FontOf(FontRole.Body) is { } body)
        {
            theme.DefaultFont = body;
        }

        // Labels.
        theme.SetColor("font_color", "Label", Ink);
        theme.SetColor("font_shadow_color", "Label", new Color(0, 0, 0, 0.55f));
        theme.SetConstant("shadow_offset_x", "Label", 0);
        theme.SetConstant("shadow_offset_y", "Label", 1);
        Variation(theme, Muted, "Label");
        theme.SetColor("font_color", Muted, Mute);
        theme.SetFontSize("font_size", Muted, FontSmall + BookBump);
        Variation(theme, Small, "Label");
        theme.SetFontSize("font_size", Small, FontSmall + BookBump);
        Variation(theme, Title, "Label");
        theme.SetFontSize("font_size", Title, FontTitle + BookBump);
        theme.SetColor("font_color", Title, AccentLight);
        SetFont(theme, Title, FontRole.Title);
        Variation(theme, Heading, "Label");
        theme.SetFontSize("font_size", Heading, FontHeading + BookBump);
        theme.SetColor("font_color", Heading, AccentLight);
        SetFont(theme, Heading, FontRole.Heading);
        Variation(theme, BadText, "Label");
        theme.SetColor("font_color", BadText, Bad);
        theme.SetFontSize("font_size", BadText, FontSmall + BookBump);
        Variation(theme, GoodText, "Label");
        theme.SetColor("font_color", GoodText, Good);
        theme.SetFontSize("font_size", GoodText, FontSmall + BookBump);
        Variation(theme, WarnText, "Label");
        theme.SetColor("font_color", WarnText, Warn);
        theme.SetFontSize("font_size", WarnText, FontSmall + BookBump);
        theme.SetColor("default_color", "RichTextLabel", Ink);

        // Panels.
        theme.SetStylebox("panel", "PanelContainer", Tex(atlas, "wood_panel", SpaceM + 2, SpaceM + 2));
        theme.SetStylebox("panel", "Panel", Tex(atlas, "wood_panel", 0, 0));
        Variation(theme, HudPanel, "PanelContainer");
        theme.SetStylebox("panel", HudPanel, Tex(atlas, "hud_strip", SpaceM + 4, 6, tile: true, bottom: 18));
        Variation(theme, AlertPanel, "PanelContainer");
        theme.SetStylebox("panel", AlertPanel, Tex(atlas, "wood_panel", SpaceM + 2, 8));
        Variation(theme, InsetPanel, "PanelContainer");
        theme.SetStylebox("panel", InsetPanel, Tex(atlas, "wood_inset", SpaceM, SpaceS));
        Variation(theme, ToastPanel, "PanelContainer");
        theme.SetStylebox("panel", ToastPanel, Tex(atlas, "toast", SpaceL + 6, SpaceS + 2));
        Variation(theme, AlarmPanel, "PanelContainer");
        theme.SetStylebox("panel", AlarmPanel, Tex(atlas, "alarm_panel", SpaceM + 4, 8));
        Variation(theme, ResourcePanel, "PanelContainer");
        theme.SetStylebox("panel", ResourcePanel, Tex(atlas, "hud_strip", SpaceS + 4, 6, tile: true, bottom: 18));
        Variation(theme, ResourceSlot, "PanelContainer");
        theme.SetStylebox("panel", ResourceSlot, Tex(atlas, "slot", 6, 2));
        Variation(theme, ResourceSlotLow, "PanelContainer");
        theme.SetStylebox("panel", ResourceSlotLow, Tex(atlas, "slot_low", 6, 2));
        Variation(theme, ResourceSlotNone, "PanelContainer");
        theme.SetStylebox("panel", ResourceSlotNone, Tex(atlas, "slot_none", 6, 2));
        Variation(theme, ParchmentPanel, "PanelContainer");
        theme.SetStylebox("panel", ParchmentPanel, Tex(atlas, "parchment", SpaceL + 8, SpaceL + 4));
        Variation(theme, LetterPanel, "PanelContainer");
        theme.SetStylebox("panel", LetterPanel, Tex(atlas, "letter", 40, 36));
        Variation(theme, HeraldPanel, "PanelContainer");
        theme.SetStylebox("panel", HeraldPanel, Tex(atlas, "toast", SpaceL + 6, SpaceS));

        // Buttons.
        TexButton(theme, "Button", atlas, "button", "button_hover", "button_pressed", "button_disabled");
        theme.SetColor("font_color", "Button", Ink);
        theme.SetColor("font_hover_color", "Button", AccentLight);
        theme.SetColor("font_pressed_color", "Button", AccentLight);
        theme.SetColor("font_hover_pressed_color", "Button", AccentLight);
        theme.SetColor("font_focus_color", "Button", Ink);
        theme.SetColor("font_disabled_color", "Button", new Color(Mute, 0.7f));
        theme.SetConstant("h_separation", "Button", SpaceS);
        SetFont(theme, "Button", FontRole.BodyBold);

        foreach (string gold in new[] { AccentButton, CaravanButton })
        {
            Variation(theme, gold, "Button");
            TexButton(theme, gold, atlas, "button_gold", "button_gold_hover", "button_gold_pressed", "button_disabled");
            theme.SetColor("font_color", gold, AccentInk);
            theme.SetColor("font_hover_color", gold, AccentInk);
            theme.SetColor("font_pressed_color", gold, AccentInk);
            theme.SetColor("font_hover_pressed_color", gold, AccentInk);
            theme.SetColor("font_focus_color", gold, AccentInk);
        }

        Variation(theme, DangerButton, "Button");
        TexButton(theme, DangerButton, atlas, "button_danger", "button_danger_hover", "button_pressed", "button_disabled");
        theme.SetColor("font_color", DangerButton, Bad);
        theme.SetColor("font_hover_color", DangerButton, Bad.Lightened(0.2f));

        Variation(theme, TabButton, "Button");
        TexButton(theme, TabButton, atlas, "tab", "button_hover", "tab_pressed", "button_disabled");
        theme.SetStylebox("hover_pressed", TabButton, Tex(atlas, "tab_pressed", SpaceM, 6));
        theme.SetColor("font_color", TabButton, Mute);
        theme.SetColor("font_pressed_color", TabButton, AccentLight);
        theme.SetColor("font_hover_pressed_color", TabButton, AccentLight);

        Variation(theme, CardButton, "Button");
        theme.SetStylebox("normal", CardButton, Tex(atlas, "card", SpaceS, SpaceS));
        theme.SetStylebox("hover", CardButton, Tex(atlas, "card_hover", SpaceS, SpaceS));
        theme.SetStylebox("pressed", CardButton, Tex(atlas, "card_chosen", SpaceS, SpaceS));
        theme.SetStylebox("hover_pressed", CardButton, Tex(atlas, "card_chosen", SpaceS, SpaceS));
        theme.SetStylebox("disabled", CardButton, Faded(Tex(atlas, "card", SpaceS, SpaceS)));
        theme.SetStylebox("focus", CardButton, new StyleBoxEmpty());

        Variation(theme, FlatButton, "Button");
        theme.SetStylebox("normal", FlatButton, Box(new Color(0, 0, 0, 0), new Color(0, 0, 0, 0), 0, 2, SpaceS, 2));
        theme.SetStylebox("hover", FlatButton, Tex(atlas, "wood_inset", SpaceS, 2));
        theme.SetStylebox("pressed", FlatButton, Tex(atlas, "button_pressed", SpaceS, 2));
        theme.SetColor("font_color", FlatButton, Mute);

        foreach (string type in new[] { "MenuButton", "OptionButton" })
        {
            TexButton(theme, type, atlas, "button", "button_hover", "button_pressed", "button_disabled");
            theme.SetColor("font_color", type, Ink);
            theme.SetColor("font_hover_color", type, AccentLight);
            theme.SetColor("font_disabled_color", type, Mute);
        }

        theme.SetColor("font_color", "CheckBox", Ink);
        theme.SetColor("font_pressed_color", "CheckBox", Ink);
        theme.SetColor("font_hover_color", "CheckBox", AccentLight);

        // Pop-up menus, dialogs, tooltips (a scroll with dark ink).
        theme.SetStylebox("panel", "PopupMenu", Tex(atlas, "wood_panel", 8, 8));
        theme.SetStylebox("hover", "PopupMenu", Tex(atlas, "button_hover", 6, 2));
        theme.SetColor("font_color", "PopupMenu", Ink);
        theme.SetColor("font_hover_color", "PopupMenu", AccentLight);
        theme.SetStylebox("panel", "PopupPanel", Tex(atlas, "wood_panel", SpaceS + 4, SpaceS + 4));
        theme.SetStylebox("panel", "AcceptDialog", Tex(atlas, "wood_panel", SpaceL + 4, SpaceL + 4));
        theme.SetStylebox("embedded_border", "Window", Tex(atlas, "wood_panel", 0, 0));
        theme.SetColor("title_color", "Window", AccentLight);
        if (FontOf(FontRole.Title) is { } title)
        {
            theme.SetFont("title_font", "Window", title);
        }

        theme.SetStylebox("panel", "TooltipPanel", Tex(atlas, "scroll", 26, 12));
        theme.SetColor("font_color", "TooltipLabel", PaperInk);
        theme.SetColor("font_shadow_color", "TooltipLabel", new Color(0, 0, 0, 0));
        theme.SetFontSize("font_size", "TooltipLabel", FontSmall + BookBump);

        // Text input.
        theme.SetStylebox("normal", "LineEdit", Tex(atlas, "field", SpaceS + 2, 6));
        theme.SetStylebox("focus", "LineEdit", Box(new Color(0, 0, 0, 0), AccentLight, 1, 2, SpaceS, 6));
        theme.SetColor("font_color", "LineEdit", Ink);

        // Bars.
        theme.SetStylebox("background", "ProgressBar", Tex(atlas, "bar_bg", 0, 0));
        theme.SetStylebox("fill", "ProgressBar", Tex(atlas, "bar_good", 0, 0));
        theme.SetColor("font_color", "ProgressBar", Ink);
        theme.SetFontSize("font_size", "ProgressBar", FontSmall - 2 + BookBump);
        Variation(theme, BadBar, "ProgressBar");
        theme.SetStylebox("fill", BadBar, Tex(atlas, "bar_bad", 0, 0));
        Variation(theme, WarnBar, "ProgressBar");
        theme.SetStylebox("fill", WarnBar, Tex(atlas, "bar_warn", 0, 0));

        // Sliders: a sunken brass groove.
        theme.SetStylebox("slider", "HSlider", Tex(atlas, "bar_bg", 0, 4));
        theme.SetStylebox("grabber_area", "HSlider", Tex(atlas, "bar_warn", 0, 4));
        theme.SetStylebox("grabber_area_highlight", "HSlider", Tex(atlas, "bar_warn", 0, 4));

        // Tabs (TabContainer / TabBar), in case a panel uses them.
        theme.SetStylebox("tab_selected", "TabContainer", Tex(atlas, "tab_pressed", SpaceM, 6));
        theme.SetStylebox("tab_unselected", "TabContainer", Tex(atlas, "tab", SpaceM, 6));
        theme.SetStylebox("tab_hovered", "TabContainer", Tex(atlas, "button_hover", SpaceM, 6));
        theme.SetStylebox("panel", "TabContainer", Tex(atlas, "wood_panel", SpaceM, SpaceM));

        // Scroll bars: slim brass.
        foreach (string bar in new[] { "VScrollBar", "HScrollBar" })
        {
            theme.SetStylebox("scroll", bar, Box(new Color(0, 0, 0, 0.3f), new Color(0, 0, 0, 0), 0, 2, 4, 4));
            theme.SetStylebox("grabber", bar, Box(Line, Line.Darkened(0.4f), 1, 2, 4, 4));
            theme.SetStylebox("grabber_highlight", bar, Box(Accent, Accent.Darkened(0.4f), 1, 2, 4, 4));
            theme.SetStylebox("grabber_pressed", bar, Box(AccentLight, Accent, 1, 2, 4, 4));
        }

        // Separators and containers.
        theme.SetConstant("separation", "VBoxContainer", SpaceS);
        theme.SetConstant("separation", "HBoxContainer", SpaceS);
        theme.SetConstant("h_separation", "GridContainer", SpaceM);
        theme.SetConstant("v_separation", "GridContainer", 6);
        theme.SetConstant("h_separation", "HFlowContainer", SpaceS);
        theme.SetConstant("v_separation", "HFlowContainer", SpaceS);
        var divider = Tex(atlas, "divider", 0, 0, tile: true);
        theme.SetStylebox("separator", "HSeparator", divider);
        theme.SetConstant("separation", "HSeparator", 10);
        theme.SetStylebox("separator", "VSeparator", Box(Line, Line, 0, 0, 0, 0));
        CinemaLabels(theme);
        return theme;
    }

    // The label variations of letters, the herald, the chronicle and the scene titles (both looks).
    private static void CinemaLabels(Theme theme)
    {
        Variation(theme, LetterText, "Label");
        theme.SetColor("font_color", LetterText, PaperInk);
        theme.SetColor("font_shadow_color", LetterText, new Color(0, 0, 0, 0));
        theme.SetFontSize("font_size", LetterText, FontLetter);
        SetFont(theme, LetterText, FontRole.Letter);
        Variation(theme, LetterRich, "RichTextLabel");
        theme.SetColor("default_color", LetterRich, PaperInk);
        theme.SetFontSize("normal_font_size", LetterRich, FontLetter);
        theme.SetConstant("line_separation", LetterRich, 4);
        if (FontOf(FontRole.Letter) is { } letter)
        {
            theme.SetFont("normal_font", LetterRich, letter);
        }

        Variation(theme, LetterTitle, "Label");
        theme.SetColor("font_color", LetterTitle, PaperTitle);
        theme.SetColor("font_shadow_color", LetterTitle, new Color(0, 0, 0, 0));
        theme.SetFontSize("font_size", LetterTitle, FontTitle + 4);
        SetFont(theme, LetterTitle, FontRole.Heading);
        Variation(theme, Signature, "Label");
        theme.SetColor("font_color", Signature, PaperTitle);
        theme.SetColor("font_shadow_color", Signature, new Color(0, 0, 0, 0));
        theme.SetFontSize("font_size", Signature, FontSmall + 1);
        SetFont(theme, Signature, FontRole.Letter);
        Variation(theme, CinemaTitle, "Label");
        theme.SetColor("font_color", CinemaTitle, Palette.Direction == UiDirection.Parchment ? Paper.Lightened(0.35f) : Ink);
        theme.SetColor("font_outline_color", CinemaTitle, new Color(0.06f, 0.04f, 0.02f, 0.95f));
        theme.SetConstant("outline_size", CinemaTitle, 10);
        theme.SetFontSize("font_size", CinemaTitle, FontCinema);
        SetFont(theme, CinemaTitle, FontRole.Heading);
        Variation(theme, CinemaSubtitle, "Label");
        theme.SetColor("font_color", CinemaSubtitle, Palette.Direction == UiDirection.Parchment ? Paper : Mute);
        theme.SetColor("font_outline_color", CinemaSubtitle, new Color(0.06f, 0.04f, 0.02f, 0.9f));
        theme.SetConstant("outline_size", CinemaSubtitle, 6);
        theme.SetFontSize("font_size", CinemaSubtitle, FontTitle + 2);
        SetFont(theme, CinemaSubtitle, FontRole.Letter);
        Variation(theme, HeraldText, "Label");
        theme.SetColor("font_color", HeraldText, Ink);
        theme.SetFontSize("font_size", HeraldText, FontNormal + 2);
        SetFont(theme, HeraldText, FontRole.Letter);
        Variation(theme, NumbersText, "Label");
        theme.SetColor("font_color", NumbersText, Ink);
        theme.SetFontSize("font_size", NumbersText, FontTitle);
        SetFont(theme, NumbersText, FontRole.Numbers);
    }

    // Sets the font of a role on a theme type when the data has it.
    private static void SetFont(Theme theme, string type, FontRole role)
    {
        if (FontOf(role) is { } font)
        {
            theme.SetFont("font", type, font);
        }
    }

    // A 9-slice frame cut from the atlas: the piece's margins keep the corners, the content margins pad the text. The edges
    // and the middle repeat whole (fitted); `tile` repeats them exactly, cut at the end (the tapestry's diamonds keep their
    // spacing); `bottom` overrides the bottom padding (the tapestry's band and fringe stay under the text).
    private static StyleBoxTexture Tex(Texture2D atlas, string id, int padX, int padY, bool tile = false, int bottom = -1)
    {
        UiPiece p = UiAtlasLayout.Get(id);
        var box = new StyleBoxTexture
        {
            Texture = atlas,
            RegionRect = new Rect2(p.X, p.Y, p.Width, p.Height),
            TextureMarginLeft = p.Left,
            TextureMarginTop = p.Top,
            TextureMarginRight = p.Right,
            TextureMarginBottom = p.Bottom,
            // Tiled, not stretched: the grain of the wood and the fibres of the parchment keep their pixel size on a big window.
            AxisStretchHorizontal = tile ? StyleBoxTexture.AxisStretchMode.Tile : StyleBoxTexture.AxisStretchMode.TileFit,
            AxisStretchVertical = StyleBoxTexture.AxisStretchMode.TileFit,
            ContentMarginLeft = padX,
            ContentMarginRight = padX,
            ContentMarginTop = padY,
            ContentMarginBottom = bottom >= 0 ? bottom : padY,
        };
        return box;
    }

    // The same frame, see-through (disabled cards).
    private static StyleBoxTexture Faded(StyleBoxTexture box)
    {
        box.ModulateColor = new Color(1, 1, 1, 0.55f);
        return box;
    }

    private static void TexButton(Theme theme, string type, Texture2D atlas, string normal, string hover, string pressed, string disabled)
    {
        theme.SetStylebox("normal", type, Tex(atlas, normal, SpaceM, 6));
        theme.SetStylebox("hover", type, Tex(atlas, hover, SpaceM, 6));
        theme.SetStylebox("pressed", type, Tex(atlas, pressed, SpaceM, 6));
        theme.SetStylebox("hover_pressed", type, Tex(atlas, pressed, SpaceM, 6));
        theme.SetStylebox("disabled", type, Tex(atlas, disabled, SpaceM, 6));
        theme.SetStylebox("focus", type, new StyleBoxEmpty());
    }

    private static void Variation(Theme theme, string name, string baseType) => theme.SetTypeVariation(name, baseType);

    private static void ButtonStyles(Theme theme, string type, Color normal, Color hover, Color pressed, Color border, Color hoverBorder)
    {
        theme.SetStylebox("normal", type, Box(normal, border, 1, 6, SpaceM, 6));
        theme.SetStylebox("hover", type, Box(hover, hoverBorder, 1, 6, SpaceM, 6));
        theme.SetStylebox("pressed", type, Box(pressed, pressed.Lightened(0.15f), 1, 6, SpaceM, 6));
        theme.SetStylebox("hover_pressed", type, Box(pressed.Lightened(0.06f), hoverBorder, 1, 6, SpaceM, 6));
        theme.SetStylebox("disabled", type, Box(new Color(normal, normal.A * 0.55f), new Color(border, 0.4f), 1, 6, SpaceM, 6));
        theme.SetStylebox("focus", type, new StyleBoxEmpty());
    }
}

/// <summary>The colours of one look (ADR 0019); contrasts of direction A from <c>docs/research/ui-style.md</c> §4.</summary>
internal sealed record PaletteSet(
    UiDirection Direction,
    Color PanelBg,
    Color HudBg,
    Color Panel2,
    Color Panel2Hover,
    Color Line,
    Color Ink,
    Color Mute,
    Color Accent,
    Color AccentLight,
    Color Good,
    Color Warn,
    Color Bad,
    Color Selection,
    Color Paper,
    Color PaperInk,
    Color PaperTitle,
    Color AccentInk)
{
    /// <summary>The flat dark-blue look of the mock-ups.</summary>
    public static PaletteSet ClassicSet { get; } = new(
        UiDirection.Classic,
        new Color(0.063f, 0.086f, 0.118f, 0.93f),
        new Color(0.055f, 0.078f, 0.11f, 0.82f),
        Color.FromHtml("#212b36"),
        Color.FromHtml("#2b3846"),
        Color.FromHtml("#3a4858"),
        Color.FromHtml("#e3e9ef"),
        Color.FromHtml("#a6b3c0"),
        Color.FromHtml("#2f6aa8"),
        Color.FromHtml("#6aa5e0"),
        Color.FromHtml("#5cc07a"),
        Color.FromHtml("#e0aa42"),
        Color.FromHtml("#ef7567"),
        Color.FromHtml("#e6b422"),
        new Color(0.063f, 0.086f, 0.118f, 0.96f),
        Color.FromHtml("#e3e9ef"),
        Color.FromHtml("#6aa5e0"),
        Colors.White);

    /// <summary>Direction A: walnut, brass, gold, light parchment text; parchment sheets with brown ink.</summary>
    public static PaletteSet ParchmentSet { get; } = new(
        UiDirection.Parchment,
        new Color(Color.FromHtml("#2a1d14"), 0.97f),
        new Color(Color.FromHtml("#2a1d14"), 0.9f),
        Color.FromHtml("#3a2a1c"),
        Color.FromHtml("#4a3423"),
        Color.FromHtml("#7a5a34"),
        Color.FromHtml("#f0e2c0"),
        Color.FromHtml("#bfa87e"),
        Color.FromHtml("#c8963a"),
        Color.FromHtml("#e8c070"),
        Color.FromHtml("#8fbf5a"),
        Color.FromHtml("#e3a83a"),
        Color.FromHtml("#e8806a"),
        Color.FromHtml("#f2c94c"),
        Color.FromHtml("#d9c59a"),
        Color.FromHtml("#2b1d10"),
        Color.FromHtml("#5a3a1a"),
        Color.FromHtml("#1b130c"));
}
