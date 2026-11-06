using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The one look of every menu and panel, built in code from the design tokens of <c>data/ui/theme.json</c> (<see cref="Tok"/>,
/// ADR 0032): direction A of <c>docs/research/ui-style.md</c> (ADR 0019) — walnut panels with brass rims, a tapestry top bar,
/// parchment letters and scroll tooltips cut as 9-slice frames from the ArtGen atlas <c>art/atlas_ui.png</c>, Alegreya SC and
/// Alegreya Sans with Cyrillic, Kurale for letters, plate-glove cursors. The old flat «Classic» direction is gone (owner's
/// question 7 of 04_ui_design.md §D4, variant a). The theme reaches a layer only through its <see cref="UiRoot"/> (themes do not
/// cross a <see cref="CanvasLayer"/>). Variations are named by the constants below; a control picks one with
/// <see cref="Control.ThemeTypeVariation"/>; the Kit components (<c>Ui/Kit</c>) pick theirs themselves. This file and
/// <see cref="Tok"/> are the only places where styles are made (the style ban, <c>Architecture/UiStyleBanTests</c>).
/// </summary>
public static class UiTheme
{
    /// <summary>Label variation: small muted text (type.caption, text.muted).</summary>
    public const string Muted = "MutedLabel";

    /// <summary>Label variation: small text in the normal colour (type.caption).</summary>
    public const string Small = "SmallLabel";

    /// <summary>Label variation: titles of panels, sections and cards (type.subtitle).</summary>
    public const string Title = "TitleLabel";

    /// <summary>Label variation: the title of a window (type.title).</summary>
    public const string WindowTitle = "WindowTitleLabel";

    /// <summary>Label variation: big menu headings (type.display).</summary>
    public const string Heading = "HeadingLabel";

    /// <summary>Label variation: numbers, names (type.strong, table figures).</summary>
    public const string Strong = "StrongLabel";

    /// <summary>Label variation: red text (a reason something is not possible).</summary>
    public const string BadText = "BadLabel";

    /// <summary>Label variation: green text.</summary>
    public const string GoodText = "GoodLabel";

    /// <summary>Label variation: amber text (warnings).</summary>
    public const string WarnText = "WarnLabel";

    /// <summary>Label variation: neutral information (state.info).</summary>
    public const string InfoText = "InfoLabel";

    /// <summary>Label variation: something that cannot be used now (text.disabled, at least 3:1).</summary>
    public const string DisabledText = "DisabledLabel";

    /// <summary>Label variation: text on parchment (tooltips of the Kit).</summary>
    public const string PaperText = "PaperLabel";

    /// <summary>Label variation: a title on parchment.</summary>
    public const string PaperTitleText = "PaperTitleLabel";

    /// <summary>Label variation: the text of a badge (a count, a key, «!»).</summary>
    public const string BadgeText = "BadgeLabel";

    /// <summary>Label variation: the header of a list column.</summary>
    public const string ListHeader = "ListHeaderLabel";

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

    /// <summary>PanelContainer variation: a list row.</summary>
    public const string RowPanel = "RowPanel";

    /// <summary>PanelContainer variation: a list row under the pointer.</summary>
    public const string RowHoverPanel = "RowHoverPanel";

    /// <summary>PanelContainer variation: the chosen list row.</summary>
    public const string RowChosenPanel = "RowChosenPanel";

    /// <summary>PanelContainer variation: a gold badge (a count, a key).</summary>
    public const string BadgePanel = "BadgePanel";

    /// <summary>PanelContainer variation: a red badge («!», nothing left).</summary>
    public const string BadgeBadPanel = "BadgeBadPanel";

    /// <summary>PanelContainer variation: a quiet badge (a lock, a muted count).</summary>
    public const string BadgeMutedPanel = "BadgeMutedPanel";

    /// <summary>VBoxContainer variation: lines that belong together without a gap (a date over its season).</summary>
    public const string TightColumn = "TightColumn";

    /// <summary>VBoxContainer variation: a menu column with space.m between its rows.</summary>
    public const string LooseColumn = "LooseColumn";

    /// <summary>HBoxContainer variation: a row of joined buttons (speeds, segments) with space.xs between them.</summary>
    public const string TightRow = "TightRow";

    /// <summary>Panel variation: the darkening under a modal window.</summary>
    public const string ScrimPanel = "ScrimPanel";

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

    /// <summary>Button variation: a text link (Kit Ghost).</summary>
    public const string GhostButton = "GhostButton";

    /// <summary>Button variation: a square icon button with a key badge (Kit Icon).</summary>
    public const string IconButton = "IconButton";

    /// <summary>Button variation: a compact button (steppers, rows).</summary>
    public const string CompactButton = "CompactButton";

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

    /// <summary>ProgressBar variation: a neutral brass fill (the strength of a squad).</summary>
    public const string NeutralBar = "NeutralBar";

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

    /// <summary>Label variation: short numbers (countdowns), table figures with a dark outline.</summary>
    public const string NumbersText = "NumbersLabel";

    /// <summary>PanelContainer variation: a parchment sheet (chronicle pages, Kit tooltips).</summary>
    public const string ParchmentPanel = "ParchmentPanel";

    /// <summary>PanelContainer variation: a letter (parchment with an ink rule).</summary>
    public const string LetterPanel = "LetterPanel";

    /// <summary>PanelContainer variation: the herald's strip.</summary>
    public const string HeraldPanel = "HeraldPanel";

    private const string AtlasPath = "res://" + UiAtlasLayout.ResourcePath;

    private static Theme? _shared;
    private static Texture2D? _atlas;
    private static Image? _atlasImage;
    private static readonly Dictionary<(FontFace Face, bool Tabular), Font> _fonts = [];

    /// <summary>Small text: secondary lines, hints, table headers (type.caption).</summary>
    public static int FontSmall => Tok.Caption.Size;

    /// <summary>Normal text, the theme default (type.body).</summary>
    public static int FontNormal => Tok.Body.Size;

    /// <summary>Titles of panels and sections (type.subtitle).</summary>
    public static int FontTitle => Tok.Subtitle.Size;

    /// <summary>Big headings: pause and main menu (type.display).</summary>
    public static int FontHeading => Tok.Display.Size;

    /// <summary>Font size of a scene title (type.cinema).</summary>
    public static int FontCinema => Tok.Cinema.Size;

    /// <summary>Font size of the text of letters and the chronicle (type.letter).</summary>
    public static int FontLetter => Tok.Letter.Size;

    // The three spacing constants stay compile-time numbers for the older panels that build constants of their layout from them
    // (BuildMenu.EdgeLeft, InspectorPanel.BottomClear). They mirror space.s/m/l of the tokens: UiThemeDataTests fails when the
    // data and these part, and they go when those panels are rebuilt from the Kit (waves 2–5).

    /// <summary>Spacing: tight (mirror of space.s).</summary>
    public const int SpaceS = 8;

    /// <summary>Spacing: normal, panel padding (mirror of space.m).</summary>
    public const int SpaceM = 12;

    /// <summary>Spacing: wide, gap to the screen edge (mirror of space.l).</summary>
    public const int SpaceL = 16;

    /// <summary>Corner radius of flat boxes (one grid step).</summary>
    public static int Radius => Tok.Grid;

    /// <summary>Panel background.</summary>
    public static Color PanelBg => Tok.SurfacePanel;

    /// <summary>HUD strip background (more see-through).</summary>
    public static Color HudBg => Tok.SurfaceHud;

    /// <summary>Second surface: buttons, insets.</summary>
    public static Color Panel2 => Tok.SurfaceInset;

    /// <summary>Second surface under the pointer.</summary>
    public static Color Panel2Hover => Tok.SurfaceHover;

    /// <summary>Thin borders and separators.</summary>
    public static Color Line => Tok.LineBrass;

    /// <summary>Main text.</summary>
    public static Color Ink => Tok.TextMain;

    /// <summary>Secondary text.</summary>
    public static Color Mute => Tok.TextMuted;

    /// <summary>Accent (selected tab, main button).</summary>
    public static Color Accent => Tok.AccentGold;

    /// <summary>Light accent (hover border, links, highlights on dark).</summary>
    public static Color AccentLight => Tok.AccentGoldLight;

    /// <summary>Good / available.</summary>
    public static Color Good => Tok.StateGood;

    /// <summary>Warning.</summary>
    public static Color Warn => Tok.StateWarn;

    /// <summary>Bad / missing / not possible.</summary>
    public static Color Bad => Tok.StateBad;

    /// <summary>Selection (chosen card, focused row): gold means «chosen» (04_ui_design.md §A2, rule 1).</summary>
    public static Color Selection => Tok.AccentGoldLight;

    /// <summary>Parchment of letters, tooltips and the chronicle.</summary>
    public static Color Paper => Tok.SurfacePaper;

    /// <summary>Ink on <see cref="Paper"/>.</summary>
    public static Color PaperInk => Tok.TextPaper;

    /// <summary>Titles and signatures on <see cref="Paper"/>.</summary>
    public static Color PaperTitle => Tok.TextPaperTitle;

    /// <summary>Text on an accent (gold) button.</summary>
    public static Color AccentInk => Tok.AccentOnGold;

    /// <summary>The tint of a locked card: half as bright (04_ui_design.md §A6, «затемнение 50 %»).</summary>
    public static Color LockedTint => Colors.White.Darkened(0.5f);

    /// <summary>The theme (built once).</summary>
    public static Theme Shared => _shared ??= Build(Atlas ?? throw new InvalidDataException($"The interface atlas {AtlasPath} is missing (tools/artgen.sh ui)."));

    /// <summary>
    /// The interface atlas (frames, cursors, seals, marks) at layout size: the ×4 drawing with its mipmaps, reported at half its
    /// pixel size (<see cref="UiAtlasLayout.Density"/>), so a frame keeps its size on screen and stays sharp at every scale.
    /// Null when the file is missing.
    /// </summary>
    public static Texture2D? Atlas => _atlas ??= LoadAtlas();

    /// <summary>The font of a face of the tokens (with table figures when <paramref name="tabular"/>), or null when its file is missing.</summary>
    public static Font? FontOf(FontFace face, bool tabular = false)
    {
        if (_fonts.TryGetValue((face, tabular), out Font? cached))
        {
            return cached;
        }

        string path = "res://" + ThemeConfig.Shared.FontFile(face);
        if (!ResourceLoader.Exists(path))
        {
            return null;
        }

        Font font;
        if (tabular)
        {
            if (FontOf(face) is not { } plain)
            {
                return null;
            }

            // Table figures and lining figures (OpenType tnum and lnum): numbers line up in columns.
            TextServer text = TextServerManager.GetPrimaryInterface();
            font = new FontVariation
            {
                BaseFont = plain,
                OpentypeFeatures = new Godot.Collections.Dictionary { [text.NameToTag("tnum")] = 1, [text.NameToTag("lnum")] = 1 },
            };
        }
        else
        {
            var file = GD.Load<FontFile>(path);
            // A glyph a face lacks comes from the body font.
            if (face != FontFace.Sans && FontOf(FontFace.Sans) is FontFile body)
            {
                file.Fallbacks = [body];
            }

            font = file;
        }

        _fonts[(face, tabular)] = font;
        return font;
    }

    /// <summary>The font of a type token.</summary>
    public static Font? FontOf(TypeToken token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return FontOf(token.Face, token.Tabular);
    }

    /// <summary>A picture of the interface atlas (a seal, a margin mark, the horn), or null without the atlas.</summary>
    public static AtlasTexture? Piece(string id) =>
        Atlas is { } atlas ? new AtlasTexture { Atlas = atlas, Region = Region(UiAtlasLayout.Get(id)) } : null;

    /// <summary>The plate-glove pointer and the gold hand over buttons (no-op headless or without the atlas).</summary>
    public static void ApplyCursors()
    {
        if (Atlas is null || _atlasImage is not { } image || DisplayServer.GetName() == "headless")
        {
            return;
        }

        foreach ((string id, Input.CursorShape shape) in new[] { ("cursor_gauntlet", Input.CursorShape.Arrow), ("cursor_hand", Input.CursorShape.PointingHand) })
        {
            UiPiece p = UiAtlasLayout.Get(id);
            Image cursor = image.GetRegion(new Rect2I(p.X, p.Y, p.Width, p.Height));
            // The ×4 drawing back at the layout size (nearest: exactly the art pixels of before).
            cursor.Resize(p.Width / UiAtlasLayout.Density, p.Height / UiAtlasLayout.Density, Image.Interpolation.Nearest);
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
        _atlasImage = null;
        _fonts.Clear();
    }

    /// <summary>A flat box; a negative radius or padding takes the token default (grid step; space.m and space.s).</summary>
    public static StyleBoxFlat Box(Color bg, Color border, int borderWidth = 1, int radius = -1, int padX = -1, int padY = -1)
    {
        var box = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            AntiAliasing = true,
        };
        box.SetBorderWidthAll(borderWidth);
        box.SetCornerRadiusAll(radius < 0 ? Radius : radius);
        box.ContentMarginLeft = padX < 0 ? SpaceM : padX;
        box.ContentMarginRight = padX < 0 ? SpaceM : padX;
        box.ContentMarginTop = padY < 0 ? SpaceS : padY;
        box.ContentMarginBottom = padY < 0 ? SpaceS : padY;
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

    /// <summary>Colour of an item category (the dot in front of resource names, until the icons of 2-B replace it).</summary>
    public static Color CategoryColor(string? category) => category switch
    {
        "food" => Tok.Group("food"),
        "currency" => Tok.Group("money"),
        "material" => Tok.Group("metal"),
        _ => Tok.Group("wood"),
    };

    /// <summary>
    /// Colour of a top bar group (<c>Core.Content.ItemUiGroups</c>, plus <c>residents</c>): the fill of its icon. Each icon also
    /// has its own shape (<see cref="ResourceIcon"/>), so colour is never the only sign.
    /// </summary>
    public static Color GroupColor(string? group) => Tok.Group(group);

    // The atlas image (its pixels or, in the headless dummy renderer that keeps none, a blank one of the same size: nothing is
    // drawn there, only the layout counts) with mipmaps, as a texture reported at layout size.
    private static Texture2D? LoadAtlas()
    {
        if (!ResourceLoader.Exists(AtlasPath))
        {
            return null;
        }

        Image? image = GD.Load<Texture2D>(AtlasPath).GetImage();
        if (image is null || image.IsEmpty())
        {
            image = Image.CreateEmpty(UiAtlasLayout.Width, UiAtlasLayout.Height, false, Image.Format.Rgba8);
        }

        if (!image.HasMipmaps())
        {
            image.GenerateMipmaps();
        }

        _atlasImage = image;
        ImageTexture texture = ImageTexture.CreateFromImage(image);
        texture.SetSizeOverride(new Vector2I(image.GetWidth() / UiAtlasLayout.Density, image.GetHeight() / UiAtlasLayout.Density));
        return texture;
    }

    // A piece's place in layout pixels.
    private static Rect2 Region(UiPiece p) =>
        new(p.X / UiAtlasLayout.Density, p.Y / UiAtlasLayout.Density, p.Width / UiAtlasLayout.Density, p.Height / UiAtlasLayout.Density);

    // Light text on wood, dark ink on parchment; a gold button carries dark text (light text on gold is 2.1:1, ui-style.md §4).
    private static Theme Build(Texture2D atlas)
    {
        int s = Tok.SpaceS;
        int m = Tok.SpaceM;
        int l = Tok.SpaceL;
        int xs = Tok.SpaceXs;
        var theme = new Theme { DefaultFontSize = Tok.Body.Size };
        if (FontOf(Tok.Body) is { } body)
        {
            theme.DefaultFont = body;
        }

        // Labels.
        theme.SetColor("font_color", "Label", Ink);
        theme.SetColor("font_shadow_color", "Label", new Color(Tok.LineDark, 0.55f));
        theme.SetConstant("shadow_offset_x", "Label", 0);
        theme.SetConstant("shadow_offset_y", "Label", 1);
        LabelStyle(theme, Muted, Tok.Caption, Mute);
        LabelStyle(theme, Small, Tok.Caption, Ink);
        LabelStyle(theme, Title, Tok.Subtitle, AccentLight);
        LabelStyle(theme, WindowTitle, Tok.Title, AccentLight);
        LabelStyle(theme, Heading, Tok.Display, AccentLight);
        LabelStyle(theme, Strong, Tok.Strong, Ink);
        LabelStyle(theme, BadText, Tok.Caption, Bad);
        LabelStyle(theme, GoodText, Tok.Caption, Good);
        LabelStyle(theme, WarnText, Tok.Caption, Warn);
        LabelStyle(theme, InfoText, Tok.Caption, Tok.StateInfo);
        LabelStyle(theme, DisabledText, Tok.Caption, Tok.TextDisabled);
        LabelStyle(theme, ListHeader, Tok.Caption, Mute);
        LabelStyle(theme, BadgeText, Tok.Caption, AccentInk);
        theme.SetColor("font_shadow_color", BadgeText, Colors.Transparent);
        LabelStyle(theme, PaperText, Tok.Caption, PaperInk);
        theme.SetColor("font_shadow_color", PaperText, Colors.Transparent);
        LabelStyle(theme, PaperTitleText, Tok.Subtitle, PaperTitle);
        theme.SetColor("font_shadow_color", PaperTitleText, Colors.Transparent);
        theme.SetColor("default_color", "RichTextLabel", Ink);

        // Panels.
        theme.SetStylebox("panel", "PanelContainer", Tex(atlas, "wood_panel", m + 2, m + 2));
        theme.SetStylebox("panel", "Panel", Tex(atlas, "wood_panel", 0, 0));
        Variation(theme, HudPanel, "PanelContainer");
        theme.SetStylebox("panel", HudPanel, Tex(atlas, "hud_strip", l, xs + 2, tile: true, bottom: l + 2));
        Variation(theme, AlertPanel, "PanelContainer");
        theme.SetStylebox("panel", AlertPanel, Tex(atlas, "wood_panel", m + 2, s));
        Variation(theme, InsetPanel, "PanelContainer");
        theme.SetStylebox("panel", InsetPanel, Tex(atlas, "wood_inset", m, s));
        Variation(theme, ToastPanel, "PanelContainer");
        theme.SetStylebox("panel", ToastPanel, Tex(atlas, "toast", l + 6, s + 2));
        Variation(theme, AlarmPanel, "PanelContainer");
        theme.SetStylebox("panel", AlarmPanel, Tex(atlas, "alarm_panel", l, s));
        Variation(theme, ResourcePanel, "PanelContainer");
        theme.SetStylebox("panel", ResourcePanel, Tex(atlas, "hud_strip", m, xs + 2, tile: true, bottom: l + 2));
        Variation(theme, ResourceSlot, "PanelContainer");
        theme.SetStylebox("panel", ResourceSlot, Tex(atlas, "slot", xs + 2, 2));
        Variation(theme, ResourceSlotLow, "PanelContainer");
        theme.SetStylebox("panel", ResourceSlotLow, Tex(atlas, "slot_low", xs + 2, 2));
        Variation(theme, ResourceSlotNone, "PanelContainer");
        theme.SetStylebox("panel", ResourceSlotNone, Tex(atlas, "slot_none", xs + 2, 2));
        Variation(theme, ParchmentPanel, "PanelContainer");
        theme.SetStylebox("panel", ParchmentPanel, Tex(atlas, "parchment", Tok.SpaceXl, l + xs));
        Variation(theme, LetterPanel, "PanelContainer");
        theme.SetStylebox("panel", LetterPanel, Tex(atlas, "letter", Tok.SpaceXxl + s, Tok.SpaceXxl + xs));
        Variation(theme, HeraldPanel, "PanelContainer");
        theme.SetStylebox("panel", HeraldPanel, Tex(atlas, "toast", l + 6, s));
        Variation(theme, RowPanel, "PanelContainer");
        theme.SetStylebox("panel", RowPanel, Box(new Color(Panel2, 0.6f), Colors.Transparent, 0, 2, s, xs));
        Variation(theme, RowHoverPanel, "PanelContainer");
        theme.SetStylebox("panel", RowHoverPanel, Box(Panel2Hover, Line, 1, 2, s, xs));
        Variation(theme, RowChosenPanel, "PanelContainer");
        theme.SetStylebox("panel", RowChosenPanel, Box(Panel2Hover, AccentLight, 1, 2, s, xs));
        Variation(theme, BadgePanel, "PanelContainer");
        theme.SetStylebox("panel", BadgePanel, Box(Accent, Tok.LineDark, 1, xs, xs, 0));
        Variation(theme, BadgeBadPanel, "PanelContainer");
        theme.SetStylebox("panel", BadgeBadPanel, Box(Bad, Tok.LineDark, 1, xs, xs, 0));
        Variation(theme, BadgeMutedPanel, "PanelContainer");
        theme.SetStylebox("panel", BadgeMutedPanel, Box(Panel2, Line, 1, xs, xs, 0));
        Variation(theme, ScrimPanel, "Panel");
        theme.SetStylebox("panel", ScrimPanel, Box(Tok.Scrim, Colors.Transparent, 0, 0, 0, 0));

        // Buttons.
        TexButton(theme, "Button", atlas, "button", "button_hover", "button_pressed", "button_disabled");
        theme.SetColor("font_color", "Button", Ink);
        theme.SetColor("font_hover_color", "Button", AccentLight);
        theme.SetColor("font_pressed_color", "Button", AccentLight);
        theme.SetColor("font_hover_pressed_color", "Button", AccentLight);
        theme.SetColor("font_focus_color", "Button", Ink);
        theme.SetColor("font_disabled_color", "Button", Tok.TextDisabled);
        theme.SetConstant("h_separation", "Button", s);
        SetFont(theme, "Button", Tok.Strong);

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
        theme.SetStylebox("hover_pressed", TabButton, Tex(atlas, "tab_pressed", m, xs + 2));
        theme.SetColor("font_color", TabButton, Mute);
        theme.SetColor("font_pressed_color", TabButton, AccentLight);
        theme.SetColor("font_hover_pressed_color", TabButton, AccentLight);

        Variation(theme, CardButton, "Button");
        theme.SetStylebox("normal", CardButton, Tex(atlas, "card", s, s));
        theme.SetStylebox("hover", CardButton, Tex(atlas, "card_hover", s, s));
        theme.SetStylebox("pressed", CardButton, Tex(atlas, "card_chosen", s, s));
        theme.SetStylebox("hover_pressed", CardButton, Tex(atlas, "card_chosen", s, s));
        theme.SetStylebox("disabled", CardButton, Faded(Tex(atlas, "card", s, s)));
        theme.SetStylebox("focus", CardButton, new StyleBoxEmpty());

        Variation(theme, FlatButton, "Button");
        theme.SetStylebox("normal", FlatButton, Box(Colors.Transparent, Colors.Transparent, 0, 2, s, 2));
        theme.SetStylebox("hover", FlatButton, Tex(atlas, "wood_inset", s, 2));
        theme.SetStylebox("pressed", FlatButton, Tex(atlas, "button_pressed", s, 2));
        theme.SetColor("font_color", FlatButton, Mute);

        Variation(theme, GhostButton, "Button");
        theme.SetStylebox("normal", GhostButton, new StyleBoxEmpty());
        theme.SetStylebox("hover", GhostButton, new StyleBoxEmpty());
        theme.SetStylebox("pressed", GhostButton, new StyleBoxEmpty());
        theme.SetStylebox("disabled", GhostButton, new StyleBoxEmpty());
        theme.SetStylebox("focus", GhostButton, new StyleBoxEmpty());
        theme.SetColor("font_color", GhostButton, AccentLight);
        theme.SetColor("font_hover_color", GhostButton, Ink);
        theme.SetColor("font_disabled_color", GhostButton, Tok.TextDisabled);
        SetFont(theme, GhostButton, Tok.Body);

        Variation(theme, IconButton, "Button");
        TexButton(theme, IconButton, atlas, "button", "button_hover", "button_pressed", "button_disabled", xs);
        theme.SetConstant("icon_max_width", IconButton, Tok.IconM);

        Variation(theme, CompactButton, "Button");
        TexButton(theme, CompactButton, atlas, "button", "button_hover", "button_pressed", "button_disabled", s);

        foreach (string type in new[] { "MenuButton", "OptionButton" })
        {
            TexButton(theme, type, atlas, "button", "button_hover", "button_pressed", "button_disabled");
            theme.SetColor("font_color", type, Ink);
            theme.SetColor("font_hover_color", type, AccentLight);
            theme.SetColor("font_disabled_color", type, Tok.TextDisabled);
        }

        theme.SetColor("font_color", "CheckBox", Ink);
        theme.SetColor("font_pressed_color", "CheckBox", Ink);
        theme.SetColor("font_hover_color", "CheckBox", AccentLight);

        // Pop-up menus, dialogs, tooltips (a scroll with dark ink).
        theme.SetStylebox("panel", "PopupMenu", Tex(atlas, "wood_panel", s, s));
        theme.SetStylebox("hover", "PopupMenu", Tex(atlas, "button_hover", xs + 2, 2));
        theme.SetColor("font_color", "PopupMenu", Ink);
        theme.SetColor("font_hover_color", "PopupMenu", AccentLight);
        theme.SetStylebox("panel", "PopupPanel", Tex(atlas, "wood_panel", m, m));
        theme.SetStylebox("panel", "AcceptDialog", Tex(atlas, "wood_panel", Tok.SpaceXl, Tok.SpaceXl));
        theme.SetStylebox("embedded_border", "Window", Tex(atlas, "wood_panel", 0, 0));
        theme.SetColor("title_color", "Window", AccentLight);
        if (FontOf(Tok.Subtitle) is { } title)
        {
            theme.SetFont("title_font", "Window", title);
        }

        theme.SetStylebox("panel", "TooltipPanel", Tex(atlas, "scroll", Tok.SpaceXl + 2, m));
        theme.SetColor("font_color", "TooltipLabel", PaperInk);
        theme.SetColor("font_shadow_color", "TooltipLabel", Colors.Transparent);
        theme.SetFontSize("font_size", "TooltipLabel", Tok.Caption.Size);

        // Text input.
        theme.SetStylebox("normal", "LineEdit", Tex(atlas, "field", m - 2, xs + 2));
        theme.SetStylebox("focus", "LineEdit", Box(Colors.Transparent, AccentLight, 1, 2, s, xs + 2));
        theme.SetColor("font_color", "LineEdit", Ink);
        SetFont(theme, "LineEdit", Tok.Strong);

        // Bars.
        theme.SetStylebox("background", "ProgressBar", Tex(atlas, "bar_bg", 0, 0));
        theme.SetStylebox("fill", "ProgressBar", Tex(atlas, "bar_good", 0, 0));
        theme.SetColor("font_color", "ProgressBar", Ink);
        theme.SetFontSize("font_size", "ProgressBar", Tok.Caption.Size);
        Variation(theme, BadBar, "ProgressBar");
        theme.SetStylebox("fill", BadBar, Tex(atlas, "bar_bad", 0, 0));
        Variation(theme, WarnBar, "ProgressBar");
        theme.SetStylebox("fill", WarnBar, Tex(atlas, "bar_warn", 0, 0));
        Variation(theme, NeutralBar, "ProgressBar");
        theme.SetStylebox("fill", NeutralBar, Box(Line, Tok.LineDark, 1, 2, 0, 0));

        // Sliders: a sunken brass groove.
        theme.SetStylebox("slider", "HSlider", Tex(atlas, "bar_bg", 0, xs));
        theme.SetStylebox("grabber_area", "HSlider", Tex(atlas, "bar_warn", 0, xs));
        theme.SetStylebox("grabber_area_highlight", "HSlider", Tex(atlas, "bar_warn", 0, xs));

        // Tabs (TabContainer / TabBar), in case a panel uses them.
        theme.SetStylebox("tab_selected", "TabContainer", Tex(atlas, "tab_pressed", m, xs + 2));
        theme.SetStylebox("tab_unselected", "TabContainer", Tex(atlas, "tab", m, xs + 2));
        theme.SetStylebox("tab_hovered", "TabContainer", Tex(atlas, "button_hover", m, xs + 2));
        theme.SetStylebox("panel", "TabContainer", Tex(atlas, "wood_panel", m, m));

        // Scroll bars: slim brass.
        foreach (string bar in new[] { "VScrollBar", "HScrollBar" })
        {
            theme.SetStylebox("scroll", bar, Box(new Color(Tok.LineDark, 0.3f), Colors.Transparent, 0, 2, xs, xs));
            theme.SetStylebox("grabber", bar, Box(Line, Line.Darkened(0.4f), 1, 2, xs, xs));
            theme.SetStylebox("grabber_highlight", bar, Box(Accent, Accent.Darkened(0.4f), 1, 2, xs, xs));
            theme.SetStylebox("grabber_pressed", bar, Box(AccentLight, Accent, 1, 2, xs, xs));
        }

        // Separators and containers.
        theme.SetConstant("separation", "VBoxContainer", s);
        theme.SetConstant("separation", "HBoxContainer", s);
        Variation(theme, TightColumn, "VBoxContainer");
        theme.SetConstant("separation", TightColumn, 0);
        Variation(theme, LooseColumn, "VBoxContainer");
        theme.SetConstant("separation", LooseColumn, m);
        Variation(theme, TightRow, "HBoxContainer");
        theme.SetConstant("separation", TightRow, xs);
        theme.SetConstant("h_separation", "GridContainer", m);
        theme.SetConstant("v_separation", "GridContainer", xs + 2);
        theme.SetConstant("h_separation", "HFlowContainer", s);
        theme.SetConstant("v_separation", "HFlowContainer", s);
        theme.SetStylebox("separator", "HSeparator", Tex(atlas, "divider", 0, 0, tile: true));
        theme.SetConstant("separation", "HSeparator", s + 2);
        theme.SetStylebox("separator", "VSeparator", Box(Line, Line, 0, 0, 0, 0));
        CinemaLabels(theme);
        return theme;
    }

    // The label variations of letters, the herald, the chronicle and the scene titles.
    private static void CinemaLabels(Theme theme)
    {
        LabelStyle(theme, LetterText, Tok.Letter, PaperInk);
        theme.SetColor("font_shadow_color", LetterText, Colors.Transparent);
        Variation(theme, LetterRich, "RichTextLabel");
        theme.SetColor("default_color", LetterRich, PaperInk);
        theme.SetFontSize("normal_font_size", LetterRich, Tok.Letter.Size);
        theme.SetConstant("line_separation", LetterRich, Tok.SpaceXs);
        if (FontOf(Tok.Letter) is { } letter)
        {
            theme.SetFont("normal_font", LetterRich, letter);
        }

        LabelStyle(theme, LetterTitle, Tok.Title, PaperTitle);
        theme.SetColor("font_shadow_color", LetterTitle, Colors.Transparent);
        LabelStyle(theme, Signature, Tok.Caption, PaperTitle);
        SetFont(theme, Signature, Tok.Letter);
        theme.SetColor("font_shadow_color", Signature, Colors.Transparent);
        LabelStyle(theme, CinemaTitle, Tok.Cinema, Paper.Lightened(0.35f));
        theme.SetColor("font_outline_color", CinemaTitle, new Color(Tok.LineDark, 0.95f));
        theme.SetConstant("outline_size", CinemaTitle, Tok.SpaceS + 2);
        LabelStyle(theme, CinemaSubtitle, Tok.Subtitle, Paper);
        SetFont(theme, CinemaSubtitle, Tok.Letter);
        theme.SetColor("font_outline_color", CinemaSubtitle, new Color(Tok.LineDark, 0.9f));
        theme.SetConstant("outline_size", CinemaSubtitle, Tok.SpaceXs + 2);
        LabelStyle(theme, HeraldText, Tok.Body, Ink);
        SetFont(theme, HeraldText, Tok.Letter);
        LabelStyle(theme, NumbersText, Tok.Subtitle, Ink);
        SetFont(theme, NumbersText, Tok.Strong);
        theme.SetColor("font_outline_color", NumbersText, new Color(Tok.LineDark, 0.9f));
        theme.SetConstant("outline_size", NumbersText, Tok.SpaceXs + 2);
    }

    // A label variation: the token's size and font in a colour.
    private static void LabelStyle(Theme theme, string name, TypeToken token, Color color)
    {
        Variation(theme, name, "Label");
        theme.SetFontSize("font_size", name, token.Size);
        theme.SetColor("font_color", name, color);
        SetFont(theme, name, token);
    }

    // Sets the font of a type token on a theme type when its file is there.
    private static void SetFont(Theme theme, string type, TypeToken token)
    {
        if (FontOf(token) is { } font)
        {
            theme.SetFont("font", type, font);
        }
    }

    // A 9-slice frame cut from the atlas (layout pixels): the piece's margins keep the corners, the content margins pad the text.
    // The edges and the middle repeat whole (fitted); `tile` repeats them exactly, cut at the end (the tapestry's diamonds keep
    // their spacing); `bottom` overrides the bottom padding (the tapestry's band and fringe stay under the text).
    private static StyleBoxTexture Tex(Texture2D atlas, string id, int padX, int padY, bool tile = false, int bottom = -1)
    {
        UiPiece p = UiAtlasLayout.Get(id);
        int d = UiAtlasLayout.Density;
        var box = new StyleBoxTexture
        {
            Texture = atlas,
            RegionRect = Region(p),
            TextureMarginLeft = p.Left / d,
            TextureMarginTop = p.Top / d,
            TextureMarginRight = p.Right / d,
            TextureMarginBottom = p.Bottom / d,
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

    private static void TexButton(Theme theme, string type, Texture2D atlas, string normal, string hover, string pressed, string disabled, int padX = -1)
    {
        int x = padX < 0 ? Tok.SpaceM : padX;
        int y = Tok.SpaceXs + 2;
        theme.SetStylebox("normal", type, Tex(atlas, normal, x, y));
        theme.SetStylebox("hover", type, Tex(atlas, hover, x, y));
        theme.SetStylebox("pressed", type, Tex(atlas, pressed, x, y));
        theme.SetStylebox("hover_pressed", type, Tex(atlas, pressed, x, y));
        theme.SetStylebox("disabled", type, Tex(atlas, disabled, x, y));
        theme.SetStylebox("focus", type, new StyleBoxEmpty());
    }

    private static void Variation(Theme theme, string name, string baseType) => theme.SetTypeVariation(name, baseType);
}
