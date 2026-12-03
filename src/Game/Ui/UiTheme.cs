using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The look of every menu and panel, built in code from the design tokens of <c>data/ui/theme.json</c> (<see cref="Tok"/>,
/// ADR 0032) in the interface style the player chose (UI v2 wave 1, docs/ui-redesign/v2/FINAL-SPEC.md): «Хрусталь и золото»
/// (dark glass, gold hairlines, the default) or «Пергамент и чернила» (paper with leather corners, a leather bar, wax buttons).
/// Frames are 9-slice pieces of the style's ArtGen atlas <c>art/atlas_ui_&lt;style&gt;.png</c>; fonts and type sizes come from the
/// style's tokens. Two themes exist at a time and never change identity: <see cref="Shared"/> for windows, menus and sheets, and
/// <see cref="Hud"/> for the bar over the world (light text on glass or leather in both styles; the windows of «Пергамент» carry
/// dark ink). A style switch (<see cref="Use"/>) refills both in place, so every control under them follows at once and nothing
/// has to be reassigned; <see cref="StyleChanged"/> tells the panels that keep a colour of their own to redraw or rebuild. The
/// theme reaches a layer only through its <see cref="UiRoot"/> (themes do not cross a <see cref="CanvasLayer"/>). Variations are
/// named by the constants below; a control picks one with <see cref="Control.ThemeTypeVariation"/>; the Kit components
/// (<c>Ui/Kit</c>) pick theirs themselves. This file and <see cref="Tok"/> are the only places where styles are made (the style
/// ban, <c>Architecture/UiStyleBanTests</c>).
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

    /// <summary>Label variation: big menu headings and the titles of cards (type.display).</summary>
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

    /// <summary>Label variation: text on a sheet (tooltips of the Kit).</summary>
    public const string PaperText = "PaperLabel";

    /// <summary>Label variation: a title on a sheet.</summary>
    public const string PaperTitleText = "PaperTitleLabel";

    /// <summary>Label variation: the text of a badge (a count, a key, «!»).</summary>
    public const string BadgeText = "BadgeLabel";

    /// <summary>Label variation: the header of a list column.</summary>
    public const string ListHeader = "ListHeaderLabel";

    /// <summary>Label variation: a small capital label, «Сейчас · деревня», the head of a menu section (type.label).</summary>
    public const string CapsLabel = "CapsLabel";

    /// <summary>Label variation: the letter of a key cap (type.keyCap; inside <see cref="KeyCapPanel"/>).</summary>
    public const string KeyCapText = "KeyCapLabel";

    /// <summary>Label variation: timers and big numbers (type.accent, table figures).</summary>
    public const string AccentNumbers = "AccentNumbersLabel";

    /// <summary>PanelContainer variation: the frame of a window (bigger corners than a panel: ticks 28 / leather corners 36).</summary>
    public const string WindowPanel = "WindowPanel";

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

    /// <summary>PanelContainer variation: a key cap (FINAL-SPEC §5.4).</summary>
    public const string KeyCapPanel = "KeyCapPanel";

    /// <summary>PanelContainer variation: a tile of the menus (a choice card, FINAL-SPEC §5.8).</summary>
    public const string TilePanel = "TilePanel";

    /// <summary>VBoxContainer variation: lines that belong together without a gap (a date over its season).</summary>
    public const string TightColumn = "TightColumn";

    /// <summary>VBoxContainer variation: a menu column with space.m between its rows.</summary>
    public const string LooseColumn = "LooseColumn";

    /// <summary>HBoxContainer variation: a row of joined buttons (speeds, segments) with space.xs between them.</summary>
    public const string TightRow = "TightRow";

    /// <summary>Panel variation: the darkening under a modal window.</summary>
    public const string ScrimPanel = "ScrimPanel";

    /// <summary>Button variation: the main action (gold glass / red wax).</summary>
    public const string AccentButton = "AccentButton";

    /// <summary>Button variation of the trade button while a caravan stands (gold, not the blue of "Build"; it also pulses).</summary>
    public const string CaravanButton = "CaravanButton";

    /// <summary>Button variation: a destructive action (red border and text).</summary>
    public const string DangerButton = "DangerButton";

    /// <summary>Button variation: a category tab or a segment (toggle; the pressed tab wears the chosen look).</summary>
    public const string TabButton = "TabButton";

    /// <summary>Button variation: a building card (toggle; the chosen card has the chosen ring).</summary>
    public const string CardButton = "CardButton";

    /// <summary>Button variation: a flat icon-like button (the window close cross).</summary>
    public const string FlatButton = "FlatButton";

    /// <summary>Button variation: a text link (Kit Ghost).</summary>
    public const string GhostButton = "GhostButton";

    /// <summary>Button variation: a square icon button with a key badge (Kit Icon).</summary>
    public const string IconButton = "IconButton";

    /// <summary>Button variation: a compact button (steppers, rows).</summary>
    public const string CompactButton = "CompactButton";

    /// <summary>Button variation: a hub button of the dock (toggle; the active hub wears the accent tint and ring, FINAL-SPEC §5.2).</summary>
    public const string DockButton = "DockButton";

    /// <summary>PanelContainer variation: the resource strip of the top bar.</summary>
    public const string ResourcePanel = "ResourcePanel";

    /// <summary>PanelContainer variation: one slot of the resource strip.</summary>
    public const string ResourceSlot = "ResourceSlot";

    /// <summary>PanelContainer variation: a slot that runs low (the warning diamond in its corner; the icon also gets a "!" badge).</summary>
    public const string ResourceSlotLow = "ResourceSlotLow";

    /// <summary>PanelContainer variation: a slot with nothing left (the hatch and a red ring; the icon also gets a "!" badge).</summary>
    public const string ResourceSlotNone = "ResourceSlotNone";

    /// <summary>Narrowest resource slot (icon, number, trend mark), so the strip does not jump while numbers change.</summary>
    public const int SlotMinWidth = 112;

    /// <summary>ProgressBar variation: red fill (health running low).</summary>
    public const string BadBar = "BadBar";

    /// <summary>ProgressBar variation: amber fill.</summary>
    public const string WarnBar = "WarnBar";

    /// <summary>ProgressBar variation: a neutral gold fill (the strength of a squad).</summary>
    public const string NeutralBar = "NeutralBar";

    /// <summary>Label variation: the text of a letter or a chronicle page (letter font, ink on the sheet).</summary>
    public const string LetterText = "LetterLabel";

    /// <summary>RichTextLabel variation: the text of a letter (letter font, ink on the sheet; the drop cap is BBCode).</summary>
    public const string LetterRich = "LetterRichLabel";

    /// <summary>Label variation: the title of a letter or a chronicle page.</summary>
    public const string LetterTitle = "LetterTitleLabel";

    /// <summary>Label variation: the signature under a letter, the date of a chronicle entry.</summary>
    public const string Signature = "SignatureLabel";

    /// <summary>Label variation: the big title of a scene (the era, the first dawn), light with a dark outline over the world.</summary>
    public const string CinemaTitle = "CinemaTitleLabel";

    /// <summary>Label variation: the line under a scene title.</summary>
    public const string CinemaSubtitle = "CinemaSubtitleLabel";

    /// <summary>Label variation: the herald's line (letter font on its note).</summary>
    public const string HeraldText = "HeraldLabel";

    /// <summary>Label variation: short numbers (countdowns), table figures with a dark outline.</summary>
    public const string NumbersText = "NumbersLabel";

    /// <summary>Label variation: the gains rising over the hero's head (gold with a dark outline, over the world).</summary>
    public const string WorldPopupText = "WorldPopupLabel";

    /// <summary>Label variation: the raid banner's countdown (accent size in the bad colour).</summary>
    public const string CountdownText = "CountdownLabel";

    /// <summary>Label variation: the alarm's word on the alarm panel.</summary>
    public const string AlarmText = "AlarmLabel";

    /// <summary>Label variation: a caps label in the title colour (gold on the HUD), the task ribbon's «СЕЙЧАС · ЛАГЕРЬ».</summary>
    public const string CapsGold = "CapsGoldLabel";

    /// <summary>VBoxContainer variation: lines 4 px apart (the raid block).</summary>
    public const string SnugColumn = "SnugColumn";

    /// <summary>HBoxContainer variation: items 12 px apart (a letter's seal and title).</summary>
    public const string LooseRow = "LooseRow";

    /// <summary>PanelContainer variation: a sheet (chronicle pages, Kit tooltips).</summary>
    public const string ParchmentPanel = "ParchmentPanel";

    /// <summary>PanelContainer variation: a letter (a sheet with a double rule).</summary>
    public const string LetterPanel = "LetterPanel";

    /// <summary>PanelContainer variation: the herald's strip.</summary>
    public const string HeraldPanel = "HeraldPanel";

    private static readonly Dictionary<UiStyleId, (Theme Main, Theme Hud)> _built = [];
    private static readonly Dictionary<UiStyleId, (Texture2D Texture, Image Image)?> _atlases = [];
    private static readonly Dictionary<(UiStyleId Style, FontFace Face, bool Tabular, int Spacing), Font?> _fonts = [];
    private static Theme? _shared;
    private static Theme? _hud;
    private static bool _following;

    /// <summary>Raised after <see cref="Use"/> switched the style: the themes are refilled, the cursors changed.</summary>
    public static event Action? StyleChanged;

    /// <summary>The style in use.</summary>
    public static UiStyleId Style => ThemeConfig.Style;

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

    /// <summary>Height of a resource slot (size.slot).</summary>
    public static int SlotHeight => Tok.SlotHeight;

    /// <summary>Side of a resource icon in the strip (size.iconM: the 16-pixel art ×2).</summary>
    public static int ResourceIconSize => Tok.IconM;

    /// <summary>Corner radius of flat boxes.</summary>
    public static int Radius => Tok.Grid - 1;

    /// <summary>Panel background.</summary>
    public static Color PanelBg => Tok.SurfacePanel;

    /// <summary>HUD strip background.</summary>
    public static Color HudBg => Tok.SurfaceHud;

    /// <summary>Second surface: buttons, insets.</summary>
    public static Color Panel2 => Tok.SurfaceInset;

    /// <summary>Second surface under the pointer.</summary>
    public static Color Panel2Hover => Tok.SurfaceHover;

    /// <summary>Thin borders and separators.</summary>
    public static Color Line => Tok.LineHair;

    /// <summary>Main text on the windows.</summary>
    public static Color Ink => Tok.TextMain;

    /// <summary>Secondary text on the windows.</summary>
    public static Color Mute => Tok.TextMuted;

    /// <summary>Accent (gold).</summary>
    public static Color Accent => Tok.AccentGold;

    /// <summary>Light accent (hover, links, highlights).</summary>
    public static Color AccentLight => Tok.TextLink;

    /// <summary>Good / available.</summary>
    public static Color Good => Tok.StateGood;

    /// <summary>Warning.</summary>
    public static Color Warn => Tok.StateWarn;

    /// <summary>Bad / missing / not possible.</summary>
    public static Color Bad => Tok.StateBad;

    /// <summary>Selection (chosen card, focused row): gold in «Хрусталь», blue in «Пергамент».</summary>
    public static Color Selection => Tok.AccentChosen;

    /// <summary>The sheet of letters, tooltips and the chronicle.</summary>
    public static Color Paper => Tok.SurfacePaper;

    /// <summary>Ink on <see cref="Paper"/>.</summary>
    public static Color PaperInk => Tok.TextPaper;

    /// <summary>Titles and signatures on <see cref="Paper"/>.</summary>
    public static Color PaperTitle => Tok.TextPaperTitle;

    /// <summary>Text on an accent (gold) fill.</summary>
    public static Color AccentInk => Tok.AccentOnGold;

    /// <summary>The tint of a locked card: half as bright (04_ui_design.md §A6, «затемнение 50 %»).</summary>
    public static Color LockedTint => Colors.White.Darkened(0.5f);

    /// <summary>The theme of windows, menus and sheets, in the style in use (its identity never changes).</summary>
    public static Theme Shared
    {
        get
        {
            Ensure();
            return _shared!;
        }
    }

    /// <summary>The theme of the bar and the plates over the world, in the style in use (its identity never changes).</summary>
    public static Theme Hud
    {
        get
        {
            Ensure();
            return _hud!;
        }
    }

    /// <summary>
    /// The interface atlas of the style in use (frames, cursors, seals, marks) at layout size: the ×4 drawing with its mipmaps,
    /// reported at half its pixel size (<see cref="UiAtlasLayout.Density"/>), so a frame keeps its size on screen and stays sharp
    /// at every scale. Null when the file is missing.
    /// </summary>
    public static Texture2D? Atlas => AtlasOf(Style)?.Texture;

    /// <summary>
    /// Switches the interface to <paramref name="style"/>: the tokens, both themes (refilled in place), the fonts and the cursors;
    /// then raises <see cref="StyleChanged"/>. Nothing happens when the style is already in use.
    /// </summary>
    public static void Use(UiStyleId style)
    {
        if (!Enum.IsDefined(style) || (style == Style && _shared is not null))
        {
            ThemeConfig.Select(Enum.IsDefined(style) ? style : Style);
            return;
        }

        ThemeConfig.Select(style);
        if (_shared is not null)
        {
            Fill();
        }

        ApplyCursors();
        StyleChanged?.Invoke();
    }

    /// <summary>
    /// Takes the style of this run — <c>--ui-theme=</c> (<see cref="GameSettings.UiThemeOverride"/>), else the player's setting
    /// (<see cref="UserSettings.UiTheme"/>) — and follows the setting from then on: a choice in the settings switches the open
    /// interface at once.
    /// </summary>
    public static void FollowSettings()
    {
        Use(GameSettings.UiThemeOverride ?? UserSettings.UiTheme);
        if (!_following)
        {
            _following = true;
            UserSettings.UiThemeChanged += () => Use(UserSettings.UiTheme);
        }
    }

    /// <summary>The font of a face of the style in use (with table figures when <paramref name="tabular"/>), or null when its file is missing.</summary>
    public static Font? FontOf(FontFace face, bool tabular = false) => FontFor(Style, face, tabular, 0);

    /// <summary>The font of a type token of the style in use.</summary>
    public static Font? FontOf(TypeToken token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return FontFor(Style, token.Face, token.Tabular, token.Spacing);
    }

    /// <summary>A picture of the interface atlas of the style in use (a seal, a margin mark, the horn), or null without the atlas.</summary>
    public static AtlasTexture? Piece(string id) => PieceOf(Style, id);

    /// <summary>The pointer and the hand over buttons of the style in use (no-op headless or without the atlas).</summary>
    public static void ApplyCursors()
    {
        if (DisplayServer.GetName() == "headless" || AtlasOf(Style) is not { } atlas)
        {
            return;
        }

        foreach ((string id, Input.CursorShape shape) in new[] { ("cursor_arrow", Input.CursorShape.Arrow), ("cursor_hand", Input.CursorShape.PointingHand) })
        {
            UiPiece p = UiAtlasLayout.Get(id);
            Image cursor = atlas.Image.GetRegion(new Rect2I(p.X, p.Y, p.Width, p.Height));
            // The ×4 drawing back at the layout size (nearest: exactly the art pixels).
            cursor.Resize(p.Width / UiAtlasLayout.Density, p.Height / UiAtlasLayout.Density, Image.Interpolation.Nearest);
            Input.SetCustomMouseCursor(ImageTexture.CreateFromImage(cursor), shape, Vector2.Zero);
        }
    }

    /// <summary>
    /// Gives back the cursors and drops the cached themes, atlases and fonts (when the game quits: a texture still held after the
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
        _hud = null;
        _built.Clear();
        _atlases.Clear();
        _fonts.Clear();
    }

    /// <summary>A flat box; a negative radius or padding takes the token default (radius 3; space.m and space.s).</summary>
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

    // Both themes exist from the first ask and are filled with the style in use.
    private static void Ensure()
    {
        if (_shared is not null && _hud is not null)
        {
            return;
        }

        _shared = new Theme();
        _hud = new Theme();
        Fill();
    }

    // Refills both themes with the built themes of the style in use (one change notice each: the controls under them follow).
    private static void Fill()
    {
        (Theme main, Theme hud) = BuiltFor(Style);
        Refill(_shared!, main);
        Refill(_hud!, hud);
    }

    private static void Refill(Theme target, Theme source)
    {
        target.Clear();
        target.MergeWith(source);
        target.DefaultFont = source.DefaultFont;
        target.DefaultFontSize = source.DefaultFontSize;
    }

    private static (Theme Main, Theme Hud) BuiltFor(UiStyleId style)
    {
        if (!_built.TryGetValue(style, out (Theme Main, Theme Hud) pair))
        {
            Texture2D atlas = AtlasOf(style)?.Texture
                ?? throw new InvalidDataException($"The interface atlas {UiAtlasLayout.ResourcePath(UiPrefs.Id(style))} is missing (tools/artgen.sh ui).");
            pair = (Build(style, atlas, hud: false), Build(style, atlas, hud: true));
            _built[style] = pair;
        }

        return pair;
    }

    private static AtlasTexture? PieceOf(UiStyleId style, string id) =>
        AtlasOf(style) is { } atlas ? new AtlasTexture { Atlas = atlas.Texture, Region = Region(UiAtlasLayout.Get(id)) } : null;

    // The atlas image of a style (its pixels or, in the headless dummy renderer that keeps none, a blank one of the same size:
    // nothing is drawn there, only the layout counts) with mipmaps, as a texture reported at layout size.
    private static (Texture2D Texture, Image Image)? AtlasOf(UiStyleId style)
    {
        if (_atlases.TryGetValue(style, out (Texture2D Texture, Image Image)? cached))
        {
            return cached;
        }

        string path = "res://" + UiAtlasLayout.ResourcePath(UiPrefs.Id(style));
        (Texture2D, Image)? loaded = null;
        if (ResourceLoader.Exists(path))
        {
            Image? image = GD.Load<Texture2D>(path).GetImage();
            if (image is null || image.IsEmpty())
            {
                image = Image.CreateEmpty(UiAtlasLayout.Width, UiAtlasLayout.Height, false, Image.Format.Rgba8);
            }

            if (!image.HasMipmaps())
            {
                image.GenerateMipmaps();
            }

            ImageTexture texture = ImageTexture.CreateFromImage(image);
            texture.SetSizeOverride(new Vector2I(image.GetWidth() / UiAtlasLayout.Density, image.GetHeight() / UiAtlasLayout.Density));
            loaded = (texture, image);
        }

        _atlases[style] = loaded;
        return loaded;
    }

    // A face of a style as a variation of its file: the weight of a variable font, a slant for an upright file read as italic,
    // table figures, letter spacing; a glyph the face lacks comes from the style's body font.
    private static Font? FontFor(UiStyleId style, FontFace face, bool tabular, int spacing)
    {
        if (_fonts.TryGetValue((style, face, tabular, spacing), out Font? cached))
        {
            return cached;
        }

        ThemeFont spec = ThemeConfig.Shared.Style(style).FontOf(face);
        string path = "res://" + spec.File;
        Font? font = null;
        if (ResourceLoader.Exists(path))
        {
            var variation = new FontVariation { BaseFont = GD.Load<FontFile>(path) };
            TextServer text = TextServerManager.GetPrimaryInterface();
            if (spec.Weight > 0)
            {
                variation.VariationOpentype = new Godot.Collections.Dictionary { [text.NameToTag("wght")] = spec.Weight };
            }

            if (spec.Italic)
            {
                // A slant of about 11° (the outline space of the text server: x' = x + 0.2 y).
                variation.VariationTransform = new Transform2D(1f, 0.2f, 0f, 1f, 0f, 0f);
            }

            if (tabular)
            {
                // Table figures and lining figures (OpenType tnum and lnum): numbers line up in columns.
                variation.OpentypeFeatures = new Godot.Collections.Dictionary { [text.NameToTag("tnum")] = 1, [text.NameToTag("lnum")] = 1 };
            }

            if (spacing > 0)
            {
                variation.SpacingGlyph = spacing;
            }

            if ((face != FontFace.Sans || tabular || spacing > 0) && FontFor(style, FontFace.Sans, false, 0) is { } body)
            {
                variation.Fallbacks = [body];
            }

            font = variation;
        }

        _fonts[(style, face, tabular, spacing)] = font;
        return font;
    }

    // A piece's place in layout pixels.
    private static Rect2 Region(UiPiece p) =>
        new(p.X / UiAtlasLayout.Density, p.Y / UiAtlasLayout.Density, p.Width / UiAtlasLayout.Density, p.Height / UiAtlasLayout.Density);

    // The text colours a theme sets: the windows' (ink on paper in «Пергамент») or the HUD's (light on glass or leather).
    private sealed record Inks(Color Text, Color Muted, Color Disabled, Color Title, Color Link, Color OnChosen, Color Good, Color Warn, Color Bad, Color Info, Color Shadow);

    private static Inks InksOf(UiStyleId style, bool hud)
    {
        if (hud)
        {
            return new Inks(Tok.HudText, Tok.HudMuted, new Color(Tok.HudMuted, 0.7f), Tok.Of(ThemeConfig.Active.Colors.Hud.AccentLight),
                Tok.Of(ThemeConfig.Active.Colors.Hud.AccentLight), Tok.Of(ThemeConfig.Active.Colors.Hud.AccentInk), Tok.HudGood, Tok.HudWarn,
                Tok.HudBad, Tok.HudText, new Color(Tok.LineDark, 0.55f));
        }

        // Dark ink on paper casts no shadow; light text on glass keeps a soft one.
        Color shadow = style == UiStyleId.Parchment ? Colors.Transparent : new Color(Tok.LineDark, 0.55f);
        return new Inks(Tok.TextMain, Tok.TextMuted, Tok.TextDisabled, Tok.TextTitle, Tok.TextLink, Tok.TextOnChosen, Tok.StateGood,
            Tok.StateWarn, Tok.StateBad, Tok.StateInfo, shadow);
    }

    // One theme of a style: the windows' (hud false) or the bar's over the world (hud true). The tokens are already switched to
    // the style (ThemeConfig.Select) when this runs.
    private static Theme Build(UiStyleId style, Texture2D atlas, bool hud)
    {
        UiStyleId previous = ThemeConfig.Style;
        ThemeConfig.Select(style);
        try
        {
            return BuildIn(style, atlas, hud);
        }
        finally
        {
            ThemeConfig.Select(previous);
        }
    }

    private static Theme BuildIn(UiStyleId style, Texture2D atlas, bool hud)
    {
        int s = Tok.SpaceS;
        int m = Tok.SpaceM;
        int l = Tok.SpaceL;
        int xs = Tok.SpaceXs;
        Inks ink = InksOf(style, hud);
        var theme = new Theme { DefaultFontSize = Tok.Body.Size };
        if (FontFor(style, Tok.Body) is { } body)
        {
            theme.DefaultFont = body;
        }

        string panel = hud ? "hud_panel" : "panel";
        string inset = hud ? "hud_inset" : "inset";

        // Labels.
        theme.SetColor("font_color", "Label", ink.Text);
        theme.SetColor("font_shadow_color", "Label", ink.Shadow);
        theme.SetConstant("shadow_offset_x", "Label", 0);
        theme.SetConstant("shadow_offset_y", "Label", 1);
        LabelStyle(theme, style, Muted, Tok.Caption, ink.Muted);
        LabelStyle(theme, style, Small, Tok.Caption, ink.Text);
        LabelStyle(theme, style, Title, Tok.Subtitle, ink.Title);
        LabelStyle(theme, style, WindowTitle, Tok.Title, ink.Title);
        LabelStyle(theme, style, Heading, Tok.Display, ink.Title);
        LabelStyle(theme, style, Strong, Tok.Strong, ink.Text);
        LabelStyle(theme, style, BadText, Tok.Caption, ink.Bad);
        LabelStyle(theme, style, GoodText, Tok.Caption, ink.Good);
        LabelStyle(theme, style, WarnText, Tok.Caption, ink.Warn);
        LabelStyle(theme, style, InfoText, Tok.Caption, ink.Info);
        LabelStyle(theme, style, DisabledText, Tok.Caption, ink.Disabled);
        LabelStyle(theme, style, ListHeader, Tok.Label, ink.Muted);
        LabelStyle(theme, style, CapsLabel, Tok.Label, hud ? ink.Muted : ink.Title);
        LabelStyle(theme, style, AccentNumbers, Tok.Accent, ink.Text);
        LabelStyle(theme, style, BadgeText, Tok.KeyCap, AccentInk);
        theme.SetColor("font_shadow_color", BadgeText, Colors.Transparent);
        LabelStyle(theme, style, KeyCapText, Tok.KeyCap, Tok.Of(ThemeConfig.Active.Colors.Hud.KeyText));
        theme.SetColor("font_shadow_color", KeyCapText, Colors.Transparent);
        LabelStyle(theme, style, PaperText, Tok.Caption, PaperInk);
        theme.SetColor("font_shadow_color", PaperText, Colors.Transparent);
        LabelStyle(theme, style, PaperTitleText, Tok.Subtitle, PaperTitle);
        theme.SetColor("font_shadow_color", PaperTitleText, Colors.Transparent);
        theme.SetColor("default_color", "RichTextLabel", ink.Text);

        // Panels.
        theme.SetStylebox("panel", "PanelContainer", Tex(atlas, panel, m + 2, m + 2));
        theme.SetStylebox("panel", "Panel", Tex(atlas, panel, 0, 0));
        Variation(theme, WindowPanel, "PanelContainer");
        theme.SetStylebox("panel", WindowPanel, Tex(atlas, hud ? panel : "window", Tok.SpaceXl, Tok.SpaceXl - xs));
        Variation(theme, HudPanel, "PanelContainer");
        theme.SetStylebox("panel", HudPanel, Tex(atlas, "hud_strip", s, xs, tile: true, bottom: xs + 2));
        Variation(theme, AlertPanel, "PanelContainer");
        theme.SetStylebox("panel", AlertPanel, Tex(atlas, panel, m, s));
        Variation(theme, InsetPanel, "PanelContainer");
        theme.SetStylebox("panel", InsetPanel, Tex(atlas, inset, m, s));
        Variation(theme, ToastPanel, "PanelContainer");
        theme.SetStylebox("panel", ToastPanel, Tex(atlas, hud ? "hud_panel" : "toast", l, s));
        Variation(theme, AlarmPanel, "PanelContainer");
        theme.SetStylebox("panel", AlarmPanel, Tex(atlas, hud ? "hud_alarm" : "alarm_panel", l, s));
        Variation(theme, ResourcePanel, "PanelContainer");
        theme.SetStylebox("panel", ResourcePanel, Tex(atlas, "hud_strip", s, xs, tile: true, bottom: xs + 2));
        Variation(theme, ResourceSlot, "PanelContainer");
        theme.SetStylebox("panel", ResourceSlot, Tex(atlas, "slot", xs, 0));
        Variation(theme, ResourceSlotLow, "PanelContainer");
        theme.SetStylebox("panel", ResourceSlotLow, Tex(atlas, "slot_low", xs, 0));
        Variation(theme, ResourceSlotNone, "PanelContainer");
        theme.SetStylebox("panel", ResourceSlotNone, Tex(atlas, "slot_none", xs, 0));
        Variation(theme, ParchmentPanel, "PanelContainer");
        theme.SetStylebox("panel", ParchmentPanel, Tex(atlas, "parchment", Tok.SpaceXl, l + xs));
        Variation(theme, LetterPanel, "PanelContainer");
        theme.SetStylebox("panel", LetterPanel, Tex(atlas, "letter", Tok.SpaceXxl + s, Tok.SpaceXxl + xs));
        Variation(theme, HeraldPanel, "PanelContainer");
        theme.SetStylebox("panel", HeraldPanel, Tex(atlas, hud ? "hud_panel" : "toast", l + xs, s));
        Variation(theme, TilePanel, "PanelContainer");
        theme.SetStylebox("panel", TilePanel, Tex(atlas, "tile", m, m));
        Variation(theme, KeyCapPanel, "PanelContainer");
        theme.SetStylebox("panel", KeyCapPanel, Tex(atlas, "keycap", xs - 1, 0));
        Color rowLine = hud ? Tok.Of(ThemeConfig.Active.Colors.Hud.LineStrong) : Tok.LineStrong;
        Variation(theme, RowPanel, "PanelContainer");
        theme.SetStylebox("panel", RowPanel, Box(hud ? Tok.Of(ThemeConfig.Active.Colors.Hud.Button) : Tok.SurfaceRaised, Colors.Transparent, 0, Radius, s, xs));
        Variation(theme, RowHoverPanel, "PanelContainer");
        theme.SetStylebox("panel", RowHoverPanel, Box(hud ? Tok.Of(ThemeConfig.Active.Colors.Hud.Hover) : Tok.SurfaceHover, rowLine, 1, Radius, s, xs));
        Variation(theme, RowChosenPanel, "PanelContainer");
        theme.SetStylebox("panel", RowChosenPanel, Box(hud ? Tok.Of(ThemeConfig.Active.Colors.Hud.AccentTint) : Tok.SurfaceChosen, hud ? Tok.HudAccent : Tok.AccentChosen, 1, Radius, s, xs));
        Badge(theme, atlas, BadgePanel, style == UiStyleId.Parchment ? Tok.Of(ThemeConfig.Active.Colors.Hud.BadgeInfo) : Tok.AccentGold);
        Badge(theme, atlas, BadgeBadPanel, style == UiStyleId.Parchment ? Tok.Of(ThemeConfig.Active.Colors.Hud.Badge) : Tok.StateBad);
        Badge(theme, atlas, BadgeMutedPanel, Tok.Of(ThemeConfig.Active.Colors.Hud.BadgeInfo).Darkened(0.35f));
        Variation(theme, ScrimPanel, "Panel");
        theme.SetStylebox("panel", ScrimPanel, Box(Tok.Scrim, Colors.Transparent, 0, 0, 0, 0));

        Buttons(theme, style, atlas, ink, hud);

        // Pop-up menus, dialogs, tooltips (a sheet).
        theme.SetStylebox("panel", "PopupMenu", Tex(atlas, panel, s, s));
        theme.SetStylebox("hover", "PopupMenu", Tex(atlas, hud ? "hud_button_hover" : "tab_hover", xs + 2, 2));
        theme.SetColor("font_color", "PopupMenu", ink.Text);
        theme.SetColor("font_hover_color", "PopupMenu", ink.Link);
        theme.SetStylebox("panel", "PopupPanel", Tex(atlas, panel, m, m));
        theme.SetStylebox("panel", "AcceptDialog", Tex(atlas, panel, Tok.SpaceXl, Tok.SpaceXl));
        theme.SetStylebox("embedded_border", "Window", Tex(atlas, panel, 0, 0));
        theme.SetColor("title_color", "Window", ink.Title);
        if (FontFor(style, Tok.Subtitle) is { } title)
        {
            theme.SetFont("title_font", "Window", title);
        }

        theme.SetStylebox("panel", "TooltipPanel", Tex(atlas, "scroll", Tok.SpaceXl + 2, m));
        theme.SetColor("font_color", "TooltipLabel", PaperInk);
        theme.SetColor("font_shadow_color", "TooltipLabel", Colors.Transparent);
        theme.SetFontSize("font_size", "TooltipLabel", Tok.Caption.Size);

        // Text input.
        theme.SetStylebox("normal", "LineEdit", Tex(atlas, "field", m - 2, xs + 2));
        theme.SetStylebox("focus", "LineEdit", Box(Colors.Transparent, ink.Link, 1, Radius, s, xs + 2));
        theme.SetColor("font_color", "LineEdit", ink.Text);
        SetFont(theme, style, "LineEdit", Tok.Strong);

        // Bars.
        theme.SetStylebox("background", "ProgressBar", Tex(atlas, "bar_bg", 0, 0));
        theme.SetStylebox("fill", "ProgressBar", Tex(atlas, "bar_good", 0, 0));
        theme.SetColor("font_color", "ProgressBar", ink.Text);
        theme.SetFontSize("font_size", "ProgressBar", Tok.Caption.Size);
        Variation(theme, BadBar, "ProgressBar");
        theme.SetStylebox("fill", BadBar, Tex(atlas, "bar_bad", 0, 0));
        Variation(theme, WarnBar, "ProgressBar");
        theme.SetStylebox("fill", WarnBar, Tex(atlas, "bar_warn", 0, 0));
        Variation(theme, NeutralBar, "ProgressBar");
        theme.SetStylebox("fill", NeutralBar, Box(Tok.AccentGold, Tok.AccentGoldDark, 1, Radius, 0, 0));

        // Sliders: a sunken track with the accent.
        theme.SetStylebox("slider", "HSlider", Tex(atlas, "bar_bg", 0, xs));
        theme.SetStylebox("grabber_area", "HSlider", Box(Tok.AccentGold, Colors.Transparent, 0, Radius, 0, xs));
        theme.SetStylebox("grabber_area_highlight", "HSlider", Box(Tok.AccentGoldLight, Colors.Transparent, 0, Radius, 0, xs));

        // Tabs (TabContainer / TabBar), in case a panel uses them.
        theme.SetStylebox("tab_selected", "TabContainer", Tex(atlas, "tab_pressed", m, xs + 2));
        theme.SetStylebox("tab_unselected", "TabContainer", Tex(atlas, "tab", m, xs + 2));
        theme.SetStylebox("tab_hovered", "TabContainer", Tex(atlas, "tab_hover", m, xs + 2));
        theme.SetStylebox("panel", "TabContainer", Tex(atlas, panel, m, m));

        // Scroll bars: slim.
        foreach (string bar in new[] { "VScrollBar", "HScrollBar" })
        {
            theme.SetStylebox("scroll", bar, Box(new Color(Tok.LineDark, 0.15f), Colors.Transparent, 0, Radius, xs, xs));
            theme.SetStylebox("grabber", bar, Box(hud ? rowLine : Tok.LineStrong, Colors.Transparent, 0, Radius, xs, xs));
            theme.SetStylebox("grabber_highlight", bar, Box(Tok.AccentGold, Colors.Transparent, 0, Radius, xs, xs));
            theme.SetStylebox("grabber_pressed", bar, Box(Tok.AccentGoldLight, Colors.Transparent, 0, Radius, xs, xs));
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
        theme.SetStylebox("separator", "HSeparator", Tex(atlas, "divider", 0, 0));
        theme.SetConstant("separation", "HSeparator", s + 2);
        theme.SetStylebox("separator", "VSeparator", Box(hud ? Tok.Of(ThemeConfig.Active.Colors.Hud.Line) : Tok.LineHair, Colors.Transparent, 0, 0, 0, 0));
        theme.SetConstant("separation", "VSeparator", s + 1);
        CinemaLabels(theme, style, ink);
        return theme;
    }

    // The buttons: the HUD's on the bar, the windows' elsewhere; gold / wax for the main action in both.
    private static void Buttons(Theme theme, UiStyleId style, Texture2D atlas, Inks ink, bool hud)
    {
        int s = Tok.SpaceS;
        int xs = Tok.SpaceXs;
        (string rest, string hover, string pressed, string disabled) = hud
            ? ("hud_button", "hud_button_hover", "hud_button_on", "hud_button")
            : ("button", "button_hover", "button_pressed", "button_disabled");
        TexButton(theme, "Button", atlas, rest, hover, pressed, disabled);
        theme.SetColor("font_color", "Button", ink.Text);
        theme.SetColor("font_hover_color", "Button", ink.Link);
        theme.SetColor("font_pressed_color", "Button", hud ? ink.OnChosen : ink.Link);
        theme.SetColor("font_hover_pressed_color", "Button", hud ? ink.OnChosen : ink.Link);
        theme.SetColor("font_focus_color", "Button", ink.Text);
        theme.SetColor("font_disabled_color", "Button", ink.Disabled);
        theme.SetConstant("h_separation", "Button", s);
        SetFont(theme, style, "Button", hud ? Tok.Strong : Tok.ButtonText);

        foreach (string gold in new[] { AccentButton, CaravanButton })
        {
            Variation(theme, gold, "Button");
            TexButton(theme, gold, atlas, "button_gold", "button_gold_hover", "button_gold_pressed", "button_disabled");
            foreach (string state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" })
            {
                theme.SetColor(state, gold, Tok.AccentOnPrimary);
            }

            theme.SetColor("font_shadow_color", gold, Colors.Transparent);
        }

        Variation(theme, DangerButton, "Button");
        TexButton(theme, DangerButton, atlas, "button_danger", "button_danger_hover", hud ? "hud_button_on" : "button_pressed", "button_disabled");
        theme.SetColor("font_color", DangerButton, ink.Bad);
        theme.SetColor("font_hover_color", DangerButton, ink.Bad);

        Variation(theme, TabButton, "Button");
        TexButton(theme, TabButton, atlas, hud ? "hud_button" : "tab", hud ? "hud_button_hover" : "tab_hover", hud ? "hud_button_on" : "tab_pressed", hud ? "hud_button" : "tab");
        theme.SetColor("font_color", TabButton, ink.Muted);
        theme.SetColor("font_hover_color", TabButton, ink.Text);
        theme.SetColor("font_pressed_color", TabButton, ink.OnChosen);
        theme.SetColor("font_hover_pressed_color", TabButton, ink.OnChosen);

        Variation(theme, CardButton, "Button");
        theme.SetStylebox("normal", CardButton, Tex(atlas, "card", s, s));
        theme.SetStylebox("hover", CardButton, Tex(atlas, "card_hover", s, s));
        theme.SetStylebox("pressed", CardButton, Tex(atlas, "card_chosen", s, s));
        theme.SetStylebox("hover_pressed", CardButton, Tex(atlas, "card_chosen", s, s));
        theme.SetStylebox("disabled", CardButton, Faded(Tex(atlas, "card", s, s)));
        theme.SetStylebox("focus", CardButton, new StyleBoxEmpty());

        Variation(theme, DockButton, "Button");
        TexButton(theme, DockButton, atlas, "dock_button", "dock_button_hover", "dock_button_on", "dock_button", xs - 1);
        theme.SetConstant("icon_max_width", DockButton, Tok.IconM);

        Variation(theme, FlatButton, "Button");
        theme.SetStylebox("normal", FlatButton, Box(Colors.Transparent, Colors.Transparent, 0, 2, s, 2));
        theme.SetStylebox("hover", FlatButton, Tex(atlas, hud ? "hud_button_hover" : "tab_hover", s, 2));
        theme.SetStylebox("pressed", FlatButton, Tex(atlas, hud ? "hud_button_on" : "tab_pressed", s, 2));
        theme.SetColor("font_color", FlatButton, ink.Muted);

        Variation(theme, GhostButton, "Button");
        foreach (string state in new[] { "normal", "hover", "pressed", "disabled", "focus" })
        {
            theme.SetStylebox(state, GhostButton, new StyleBoxEmpty());
        }

        theme.SetColor("font_color", GhostButton, ink.Link);
        theme.SetColor("font_hover_color", GhostButton, ink.Text);
        theme.SetColor("font_disabled_color", GhostButton, ink.Disabled);
        SetFont(theme, style, GhostButton, Tok.Body);

        Variation(theme, IconButton, "Button");
        TexButton(theme, IconButton, atlas, rest, hover, pressed, disabled, xs);
        theme.SetConstant("icon_max_width", IconButton, Tok.IconM);

        Variation(theme, CompactButton, "Button");
        TexButton(theme, CompactButton, atlas, rest, hover, pressed, disabled, s);
        SetFont(theme, style, CompactButton, Tok.Strong);

        foreach (string type in new[] { "MenuButton", "OptionButton" })
        {
            TexButton(theme, type, atlas, rest, hover, pressed, disabled);
            theme.SetColor("font_color", type, ink.Text);
            theme.SetColor("font_hover_color", type, ink.Link);
            theme.SetColor("font_disabled_color", type, ink.Disabled);
            SetFont(theme, style, type, Tok.Body);
        }

        foreach (string type in new[] { "CheckBox", "CheckButton" })
        {
            theme.SetColor("font_color", type, ink.Text);
            theme.SetColor("font_pressed_color", type, ink.Text);
            theme.SetColor("font_hover_color", type, ink.Link);
            theme.SetColor("font_hover_pressed_color", type, ink.Link);
            theme.SetStylebox("normal", type, new StyleBoxEmpty());
            theme.SetStylebox("hover", type, new StyleBoxEmpty());
            theme.SetStylebox("pressed", type, new StyleBoxEmpty());
            theme.SetStylebox("hover_pressed", type, new StyleBoxEmpty());
            theme.SetStylebox("focus", type, new StyleBoxEmpty());
            theme.SetConstant("h_separation", type, s);
        }

        theme.SetIcon("checked", "CheckBox", PieceIn(atlas, "check_on"));
        theme.SetIcon("unchecked", "CheckBox", PieceIn(atlas, "check_off"));
        theme.SetIcon("checked", "CheckButton", PieceIn(atlas, "toggle_on"));
        theme.SetIcon("unchecked", "CheckButton", PieceIn(atlas, "toggle_off"));
    }

    // The label variations of letters, the herald, the chronicle and the scene titles.
    private static void CinemaLabels(Theme theme, UiStyleId style, Inks ink)
    {
        LabelStyle(theme, style, LetterText, Tok.Letter, PaperInk);
        theme.SetColor("font_shadow_color", LetterText, Colors.Transparent);
        Variation(theme, LetterRich, "RichTextLabel");
        theme.SetColor("default_color", LetterRich, PaperInk);
        theme.SetFontSize("normal_font_size", LetterRich, Tok.Letter.Size);
        theme.SetConstant("line_separation", LetterRich, Tok.SpaceXs);
        if (FontFor(style, Tok.Letter) is { } letter)
        {
            theme.SetFont("normal_font", LetterRich, letter);
        }

        LabelStyle(theme, style, LetterTitle, Tok.Title, PaperTitle);
        theme.SetColor("font_shadow_color", LetterTitle, Colors.Transparent);
        LabelStyle(theme, style, Signature, Tok.Caption, PaperTitle);
        SetFont(theme, style, Signature, Tok.Letter);
        theme.SetColor("font_shadow_color", Signature, Colors.Transparent);

        // Over the world: the HUD's light text with a dark outline, in both styles.
        LabelStyle(theme, style, CinemaTitle, Tok.Cinema, Tok.HudText);
        theme.SetColor("font_outline_color", CinemaTitle, new Color(Tok.LineDark, 0.95f));
        theme.SetConstant("outline_size", CinemaTitle, Tok.SpaceS + 2);
        LabelStyle(theme, style, CinemaSubtitle, Tok.Subtitle, Tok.HudText);
        SetFont(theme, style, CinemaSubtitle, Tok.Letter);
        theme.SetColor("font_outline_color", CinemaSubtitle, new Color(Tok.LineDark, 0.9f));
        theme.SetConstant("outline_size", CinemaSubtitle, Tok.SpaceXs + 2);
        // The herald's line in the voice face at the body size plus two: Cormorant and EB Garamond run smaller than the sans (wave 7).
        LabelStyle(theme, style, HeraldText, Tok.Letter, ink.Text);
        theme.SetFontSize("font_size", HeraldText, Tok.Body.Size + 2);
        LabelStyle(theme, style, NumbersText, Tok.Accent, Tok.HudText);
        theme.SetColor("font_outline_color", NumbersText, new Color(Tok.LineDark, 0.9f));
        theme.SetConstant("outline_size", NumbersText, Tok.SpaceXs + 2);

        // UI v2 wave 8: the last one-off styles as variations. The gains over the hero's head: the HUD's gold over a dark
        // outline (drawn at twice the size and scaled down by FloatingText, so the caption size stays sharp at the 2x zoom).
        LabelStyle(theme, style, WorldPopupText, Tok.Caption, Tok.Of(ThemeConfig.Active.Colors.Hud.AccentLight));
        theme.SetColor("font_outline_color", WorldPopupText, new Color(Tok.LineDark, 0.95f));
        theme.SetConstant("outline_size", WorldPopupText, Tok.SpaceXs);
        theme.SetColor("font_shadow_color", WorldPopupText, Colors.Transparent);

        // The raid banner's countdown (FINAL-SPEC §5.3: «через 2:56», 20 / 650 in the bad colour) and the alarm's word.
        LabelStyle(theme, style, CountdownText, Tok.Accent, ink.Bad);
        LabelStyle(theme, style, AlarmText, Tok.Subtitle, ink.Text);

        // The task ribbon's caps label in gold (FINAL-SPEC §5.3, the mockups' «СЕЙЧАС · ЛАГЕРЬ»).
        LabelStyle(theme, style, CapsGold, Tok.Label, ink.Title);
        Variation(theme, SnugColumn, "VBoxContainer");
        theme.SetConstant("separation", SnugColumn, Tok.SpaceXs);
        Variation(theme, LooseRow, "HBoxContainer");
        theme.SetConstant("separation", LooseRow, Tok.SpaceM);
    }

    // A badge: the white pill of the atlas tinted with the style box's modulate.
    private static void Badge(Theme theme, Texture2D atlas, string name, Color tint)
    {
        Variation(theme, name, "PanelContainer");
        StyleBoxTexture box = Tex(atlas, "badge", Tok.SpaceXs + 1, 0);
        box.ModulateColor = tint;
        theme.SetStylebox("panel", name, box);
    }

    // A label variation: the token's size and font in a colour.
    private static void LabelStyle(Theme theme, UiStyleId style, string name, TypeToken token, Color color)
    {
        Variation(theme, name, "Label");
        theme.SetFontSize("font_size", name, token.Size);
        theme.SetColor("font_color", name, color);
        SetFont(theme, style, name, token);
    }

    // Sets the font of a type token on a theme type when its file is there.
    private static void SetFont(Theme theme, UiStyleId style, string type, TypeToken token)
    {
        if (FontFor(style, token) is { } font)
        {
            theme.SetFont("font", type, font);
            theme.SetFontSize("font_size", type, token.Size);
        }
    }

    private static Font? FontFor(UiStyleId style, TypeToken token) => FontFor(style, token.Face, token.Tabular, token.Spacing);

    private static AtlasTexture PieceIn(Texture2D atlas, string id) => new() { Atlas = atlas, Region = Region(UiAtlasLayout.Get(id)) };

    // A 9-slice frame cut from the atlas (layout pixels): the piece's margins keep the corners, the content margins pad the text.
    // A fine frame (a style's glass or paper) stretches its middle, so its gradient stays one; a pixel frame repeats it whole.
    // `tile` repeats the middle exactly across (the leather seam of the bar keeps its rhythm); `bottom` overrides the bottom padding.
    private static StyleBoxTexture Tex(Texture2D atlas, string id, int padX, int padY, bool tile = false, int bottom = -1)
    {
        UiPiece p = UiAtlasLayout.Get(id);
        int d = UiAtlasLayout.Density;
        StyleBoxTexture.AxisStretchMode across = tile ? StyleBoxTexture.AxisStretchMode.Tile
            : p.Fine ? StyleBoxTexture.AxisStretchMode.Stretch : StyleBoxTexture.AxisStretchMode.TileFit;
        return new StyleBoxTexture
        {
            Texture = atlas,
            RegionRect = Region(p),
            TextureMarginLeft = p.Left / d,
            TextureMarginTop = p.Top / d,
            TextureMarginRight = p.Right / d,
            TextureMarginBottom = p.Bottom / d,
            AxisStretchHorizontal = across,
            AxisStretchVertical = p.Fine ? StyleBoxTexture.AxisStretchMode.Stretch : StyleBoxTexture.AxisStretchMode.TileFit,
            ContentMarginLeft = padX,
            ContentMarginRight = padX,
            ContentMarginTop = padY,
            ContentMarginBottom = bottom >= 0 ? bottom : padY,
        };
    }

    // The same frame, see-through (disabled cards).
    private static StyleBoxTexture Faded(StyleBoxTexture box)
    {
        box.ModulateColor = new Color(1, 1, 1, 0.55f);
        return box;
    }

    private static void TexButton(Theme theme, string type, Texture2D atlas, string normal, string hover, string pressed, string disabled, int padX = -1)
    {
        int x = padX < 0 ? Tok.SpaceM + 2 : padX;
        int y = Tok.SpaceXs + 1;
        theme.SetStylebox("normal", type, Tex(atlas, normal, x, y));
        theme.SetStylebox("hover", type, Tex(atlas, hover, x, y));
        theme.SetStylebox("pressed", type, Tex(atlas, pressed, x, y));
        theme.SetStylebox("hover_pressed", type, Tex(atlas, pressed, x, y));
        StyleBoxTexture off = Tex(atlas, disabled, x, y);
        if (disabled == normal)
        {
            off.ModulateColor = new Color(1, 1, 1, 0.55f);
        }

        theme.SetStylebox("disabled", type, off);
        theme.SetStylebox("focus", type, new StyleBoxEmpty());
    }

    private static void Variation(Theme theme, string name, string baseType) => theme.SetTypeVariation(name, baseType);
}
