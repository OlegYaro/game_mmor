using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Game.Sound;

namespace Game.Ui.Kit;

// The design tokens of the interface (iteration 2, В1, ADR 0032; UI v2 wave 1, docs/ui-redesign/v2/FINAL-SPEC.md):
// data/ui/theme.json, schema data/schema/ui_theme.schema.json (tools/schemagen.sh). Plain C# without Godot: SchemaGen compiles
// this file to write the schema and the tests read the data through it (contrast, scale, grid). Two interface styles share the
// layout (grid, sizes, windows, scale) and differ only in their colours, fonts and type sizes: «Хрусталь и золото» (crystal, the
// default) and «Пергамент и чернила» (parchment). Presentation, not content: the interface never changes the simulation, so the
// file is not in the content hash (like data/ui/cinema.json, ADR 0019). The code reads the tokens by name (Tok.TextMain,
// Tok.SpaceM); no colour, font size or spacing of the interface is written in the code.

/// <summary>An interface style (FINAL-SPEC §1): only colours, fonts and surfaces change between them.</summary>
public enum UiStyleId
{
    /// <summary>«Хрусталь и золото»: dark glass, gold hairlines (the default).</summary>
    Crystal = 0,

    /// <summary>«Пергамент и чернила»: paper cards, leather bars, wax seals.</summary>
    Parchment = 1,
}

/// <summary>«Меню стройки» (FINAL-SPEC §1, §5.9): the shelf at the bottom or the ring at the cursor.</summary>
public enum BuildMenuMode
{
    /// <summary>The shelf of categories and building tiles at the bottom (the default).</summary>
    Shelf = 0,

    /// <summary>The ring of categories where the mouse is.</summary>
    Ring = 1,
}

/// <summary>The ids of the styles and of the build menu modes as the settings file and the command line write them.</summary>
public static class UiPrefs
{
    /// <summary>Every style, in the order of the settings.</summary>
    public static IReadOnlyList<UiStyleId> Styles { get; } = [UiStyleId.Crystal, UiStyleId.Parchment];

    /// <summary>Every build menu mode, in the order of the settings.</summary>
    public static IReadOnlyList<BuildMenuMode> BuildMenuModes { get; } = [BuildMenuMode.Shelf, BuildMenuMode.Ring];

    /// <summary>The id of a style: <c>crystal</c> or <c>parchment</c>.</summary>
    public static string Id(UiStyleId style) => style == UiStyleId.Parchment ? "parchment" : "crystal";

    /// <summary>The id of a build menu mode: <c>shelf</c> or <c>ring</c>.</summary>
    public static string Id(BuildMenuMode mode) => mode == BuildMenuMode.Ring ? "ring" : "shelf";

    /// <summary>The style of <paramref name="id"/>, or <paramref name="fallback"/> for an empty or unknown id.</summary>
    public static UiStyleId StyleOr(string? id, UiStyleId fallback)
    {
        foreach (UiStyleId style in Styles)
        {
            if (string.Equals(Id(style), id?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return style;
            }
        }

        return fallback;
    }

    /// <summary>The build menu mode of <paramref name="id"/>, or <see cref="BuildMenuMode.Shelf"/> for an empty or unknown id.</summary>
    public static BuildMenuMode BuildMenuOr(string? id) =>
        string.Equals(id?.Trim(), Id(BuildMenuMode.Ring), StringComparison.OrdinalIgnoreCase) ? BuildMenuMode.Ring : BuildMenuMode.Shelf;
}

/// <summary>The font a type token is set in; each style maps every face to a file of its own (FINAL-SPEC §3).</summary>
public enum FontFace
{
    /// <summary>The interface and running text (Inter / Alegreya Sans).</summary>
    Sans = 0,

    /// <summary>Numbers, names, buttons (Inter 600 / Alegreya Sans Bold).</summary>
    SansBold = 1,

    /// <summary>Small capitals (Alegreya SC).</summary>
    Sc = 2,

    /// <summary>Small capital labels and section heads (Alegreya SC Bold).</summary>
    ScBold = 3,

    /// <summary>The «voice»: letters, the herald, the chronicle (Cormorant italic / EB Garamond).</summary>
    Letter = 4,

    /// <summary>Window and card titles, the logo (Alegreya SC Bold / Cormorant Bold).</summary>
    Title = 5,

    /// <summary>Short handwritten notes (Cormorant italic / Marck Script).</summary>
    Script = 6,
}

/// <summary>The file <c>data/ui/theme.json</c>.</summary>
/// <param name="DefaultStyle">The style of a player who never chose one.</param>
/// <param name="Styles">The colours, fonts and type sizes of each style.</param>
/// <param name="Space">The 4-pixel grid and the spacing scale (FINAL-SPEC §2).</param>
/// <param name="Size">Heights of controls, the HUD's fixed sizes and the icon steps (FINAL-SPEC §2, §5).</param>
/// <param name="Window">The three window widths S, M, L and their height limit.</param>
/// <param name="Scale">The interface scale of the settings and its «Auto» rule.</param>
/// <param name="List">When a long list draws only its visible rows (<c>KitList</c>).</param>
/// <param name="Menu">The geometry of the menu screens (FINAL-SPEC §5.9, UI v2 wave 7).</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record ThemeFile(
    UiStyleId DefaultStyle,
    ThemeStyles Styles,
    ThemeSpacing Space,
    ThemeSizes Size,
    ThemeWindows Window,
    ThemeScale Scale,
    ThemeList List,
    ThemeMenu Menu,
    [property: JsonPropertyName("$schema")] string? Schema = null)
{
    /// <summary>Folder of the file under <c>data/</c>: not content.</summary>
    public const string Folder = "ui";

    /// <summary>File name under <c>data/ui/</c>.</summary>
    public const string FileName = "theme.json";

    /// <summary>File name of the schema under <c>data/schema/</c>.</summary>
    public const string SchemaFileName = "ui_theme.schema.json";

    /// <summary>Pattern of a colour: <c>#rrggbb</c> or <c>#rrggbbaa</c> (alpha last, as Godot reads HTML colours).</summary>
    public const string ColorPattern = "^#[0-9a-f]{6}([0-9a-f]{2})?$";

    /// <summary>Pattern of a font file under <c>src/Game/</c> (<c>res://</c>).</summary>
    public const string FontPattern = "^art/fonts/[A-Za-z0-9_.-]+\\.(ttf|otf)$";

    /// <summary>The number of squad colours (squads 1 to 9).</summary>
    public const int SquadCount = 9;

    /// <summary>The tokens of <paramref name="style"/>.</summary>
    public StyleTokens Style(UiStyleId style) => style == UiStyleId.Parchment ? Styles.Parchment : Styles.Crystal;

    /// <summary>Reads and checks the file; throws <see cref="InvalidDataException"/> or a JSON exception when it is invalid.</summary>
    public static ThemeFile Parse(string json)
    {
        ThemeFile file = AudioJson.Read<ThemeFile>(json, FileName);
        int grid = file.Space.Grid;
        foreach ((string name, int value) in file.GridValues())
        {
            AudioJson.Require(value % grid == 0, $"theme: {name} = {value} is off the {grid}-pixel grid.");
        }

        ThemeSpacing s = file.Space;
        AudioJson.Require(s.Xs < s.S && s.S < s.M && s.M < s.L && s.L < s.Xl && s.Xl < s.Xxl, "theme: the spacing scale must rise from xs to xxl.");
        ThemeWindows w = file.Window;
        AudioJson.Require(w.S < w.M && w.M < w.L, "theme: the windows must widen from S to L.");
        ThemeSizes z = file.Size;
        AudioJson.Require(z.IconS < z.IconM && z.IconM < z.IconL && z.IconL < z.IconXl, "theme: the icon steps must rise from S to XL.");
        AudioJson.Require(new[] { z.IconS, z.IconM, z.IconL, z.IconXl }.All(i => i % z.IconS == 0), "theme: every icon step is a whole multiple of the 16-pixel art.");
        foreach (UiStyleId style in UiPrefs.Styles)
        {
            ThemeTypes t = file.Style(style).Type;
            string id = UiPrefs.Id(style);
            AudioJson.Require(t.Caption.Size <= t.Body.Size && t.Body.Size < t.Subtitle.Size && t.Subtitle.Size < t.Title.Size
                && t.Title.Size < t.Display.Size && t.Display.Size < t.Logo.Size && t.Logo.Size <= t.Cinema.Size,
                $"theme: the type scale of {id} must rise from caption to cinema.");
            AudioJson.Require(t.KeyCap.Size <= t.Label.Size && t.Label.Size <= t.Caption.Size, $"theme: the key caps and labels of {id} are the smallest text.");
            AudioJson.Require(file.Style(style).Colors.Squad.Count == SquadCount, $"theme: colors.squad of {id} needs {SquadCount} colours, one per squad.");
        }

        ThemeScale scale = file.Scale;
        for (int i = 0; i < scale.Percents.Count; i++)
        {
            AudioJson.Require(i == 0 || scale.Percents[i] > scale.Percents[i - 1], "theme: the scale steps must rise.");
        }

        AudioJson.Require(scale.Percents.Contains(100), "theme: the scale steps must hold 100.");
        AudioJson.Require(scale.Percents.Contains(scale.AutoPercent), $"theme: the «Auto» scale {scale.AutoPercent} is not one of the steps.");
        return file;
    }

    /// <summary>Every spacing, control height, icon size and window size: each lies on the grid.</summary>
    public IEnumerable<(string Name, int Value)> GridValues()
    {
        yield return ("space.xs", Space.Xs);
        yield return ("space.s", Space.S);
        yield return ("space.m", Space.M);
        yield return ("space.l", Space.L);
        yield return ("space.xl", Space.Xl);
        yield return ("space.xxl", Space.Xxl);
        yield return ("size.button", Size.Button);
        yield return ("size.buttonCompact", Size.ButtonCompact);
        yield return ("size.tab", Size.Tab);
        yield return ("size.row", Size.Row);
        yield return ("size.field", Size.Field);
        yield return ("size.iconS", Size.IconS);
        yield return ("size.iconM", Size.IconM);
        yield return ("size.iconL", Size.IconL);
        yield return ("size.iconXl", Size.IconXl);
        yield return ("size.card", Size.Card);
        yield return ("size.tooltip", Size.Tooltip);
        yield return ("size.topBar", Size.TopBar);
        yield return ("size.dock", Size.Dock);
        yield return ("size.dockButton", Size.DockButton);
        yield return ("size.hudButton", Size.HudButton);
        yield return ("size.slot", Size.Slot);
        yield return ("size.keyCap", Size.KeyCap);
        yield return ("size.keyCapLarge", Size.KeyCapLarge);
        yield return ("size.badge", Size.Badge);
        yield return ("size.settingRow", Size.SettingRow);
        yield return ("size.buildingCard", Size.BuildingCard);
        yield return ("size.portrait", Size.Portrait);
        yield return ("window.s", Window.S);
        yield return ("window.m", Window.M);
        yield return ("window.l", Window.L);
        yield return ("window.maxHeight", Window.MaxHeight);
        yield return ("window.edge", Window.Edge);
        yield return ("window.hub", Window.Hub);
        yield return ("window.hubMaxHeight", Window.HubMaxHeight);
        yield return ("menu.column", Menu.Column);
        yield return ("menu.columnLeft", Menu.ColumnLeft);
        yield return ("menu.columnTop", Menu.ColumnTop);
        yield return ("menu.newGameWidth", Menu.NewGameWidth);
        yield return ("menu.newGameHeight", Menu.NewGameHeight);
        yield return ("menu.newGameColumn", Menu.NewGameColumn);
        yield return ("menu.savesWidth", Menu.SavesWidth);
        yield return ("menu.savesHeight", Menu.SavesHeight);
        yield return ("menu.savesList", Menu.SavesList);
        yield return ("menu.settingsWidth", Menu.SettingsWidth);
        yield return ("menu.settingsHeight", Menu.SettingsHeight);
        yield return ("menu.settingsNav", Menu.SettingsNav);
        yield return ("menu.settingLabel", Menu.SettingLabel);
        yield return ("menu.pause", Menu.Pause);
        yield return ("menu.credits", Menu.Credits);
        yield return ("menu.loading", Menu.Loading);
        yield return ("menu.loadingTop", Menu.LoadingTop);
        yield return ("menu.lastSave", Menu.LastSave);
        yield return ("menu.previewWidth", Menu.PreviewWidth);
        yield return ("menu.previewHeight", Menu.PreviewHeight);
        yield return ("menu.previewShort", Menu.PreviewShort);
    }
}

/// <summary>
/// The geometry of the menu screens (FINAL-SPEC §5.9, UI v2 wave 7), in pixels of the 1920×1080 layout. A window larger than the
/// canvas (1280×720 at «Auto» is 1536×864) is cut to the canvas less <c>window.edge</c> on each side; its body scrolls.
/// </summary>
/// <param name="Column">Width of the main menu's column.</param>
/// <param name="ColumnLeft">The column's distance from the left edge.</param>
/// <param name="ColumnTop">Space above the emblem in the column.</param>
/// <param name="NewGameWidth">Width of the new game window.</param>
/// <param name="NewGameHeight">Height of the new game window.</param>
/// <param name="NewGameColumn">Width of each of its first two columns.</param>
/// <param name="SavesWidth">Width of the saves window.</param>
/// <param name="SavesHeight">Height of the saves window.</param>
/// <param name="SavesList">Width of its list of slots.</param>
/// <param name="SettingsWidth">Width of the settings window.</param>
/// <param name="SettingsHeight">Height of the settings window.</param>
/// <param name="SettingsNav">Width of its column of tabs.</param>
/// <param name="SettingLabel">Width of the name of a setting in its row.</param>
/// <param name="Pause">Width of the pause window.</param>
/// <param name="Credits">Width of the credits window.</param>
/// <param name="Loading">Width of the loading panel and of its tip.</param>
/// <param name="LoadingTop">The emblem's distance from the top on the loading screen.</param>
/// <param name="LastSave">Width of the main menu's card of the newest save.</param>
/// <param name="PreviewWidth">Width of a picture of a choice in the settings (style, build menu).</param>
/// <param name="PreviewHeight">Height of the picture of an interface style.</param>
/// <param name="PreviewShort">Height of the picture of a build menu.</param>
public sealed record ThemeMenu(
    [property: Range(240, 960)] int Column,
    [property: Range(0, 480)] int ColumnLeft,
    [property: Range(0, 480)] int ColumnTop,
    [property: Range(480, 1920)] int NewGameWidth,
    [property: Range(320, 1080)] int NewGameHeight,
    [property: Range(240, 960)] int NewGameColumn,
    [property: Range(480, 1920)] int SavesWidth,
    [property: Range(320, 1080)] int SavesHeight,
    [property: Range(240, 960)] int SavesList,
    [property: Range(480, 1920)] int SettingsWidth,
    [property: Range(320, 1080)] int SettingsHeight,
    [property: Range(120, 480)] int SettingsNav,
    [property: Range(120, 480)] int SettingLabel,
    [property: Range(240, 960)] int Pause,
    [property: Range(240, 1600)] int Credits,
    [property: Range(240, 1600)] int Loading,
    [property: Range(0, 720)] int LoadingTop,
    [property: Range(240, 960)] int LastSave,
    [property: Range(160, 640)] int PreviewWidth,
    [property: Range(64, 480)] int PreviewHeight,
    [property: Range(64, 480)] int PreviewShort);

/// <summary>The two styles.</summary>
/// <param name="Crystal">«Хрусталь и золото».</param>
/// <param name="Parchment">«Пергамент и чернила».</param>
public sealed record ThemeStyles(StyleTokens Crystal, StyleTokens Parchment);

/// <summary>What one style sets: colours, fonts and the type scale (the layout is shared).</summary>
/// <param name="Colors">The palette (FINAL-SPEC §4).</param>
/// <param name="Fonts">The font of each face.</param>
/// <param name="Type">The type scale (FINAL-SPEC §3).</param>
public sealed record StyleTokens(ThemeColors Colors, ThemeFonts Fonts, ThemeTypes Type)
{
    /// <summary>The font of <paramref name="face"/>.</summary>
    public ThemeFont FontOf(FontFace face) => face switch
    {
        FontFace.Sans => Fonts.Sans,
        FontFace.SansBold => Fonts.SansBold,
        FontFace.Sc => Fonts.Sc,
        FontFace.ScBold => Fonts.ScBold,
        FontFace.Title => Fonts.Title,
        FontFace.Script => Fonts.Script,
        _ => Fonts.Letter,
    };

    /// <summary>The file of <paramref name="face"/>.</summary>
    public string FontFile(FontFace face) => FontOf(face).File;
}

/// <summary>The palette of a style.</summary>
/// <param name="Surface">Backgrounds of windows, rows and sheets.</param>
/// <param name="Line">Frames and separators.</param>
/// <param name="Text">Text colours on the windows.</param>
/// <param name="Accent">Gold, «chosen» and the main action.</param>
/// <param name="State">Good, warning, bad, information (always with a sign or a word).</param>
/// <param name="Rel">Relations of factions.</param>
/// <param name="Group">The fill of the icons of the top bar's groups.</param>
/// <param name="Squad">The colours of squads 1 to 9 (the banners of the UI atlas, ArtGen draws them from the same values).</param>
/// <param name="Side">Sides of a battle.</param>
/// <param name="Hud">The top bar, the dock and the HUD over the world (<c>--hud-*</c>, FINAL-SPEC §4.1).</param>
/// <param name="Scrim">The darkening under a modal window (<c>--m-pause-scrim</c>).</param>
/// <param name="Scene">The palette of the building card's pixel scenes (<c>--sc-*</c>, UI v2 wave 4).</param>
public sealed record ThemeColors(
    SurfaceColors Surface,
    LineColors Line,
    TextColors Text,
    AccentColors Accent,
    StateColors State,
    RelationColors Rel,
    GroupColors Group,
    [property: MinLength(ThemeFile.SquadCount), ItemPattern(ThemeFile.ColorPattern)] IReadOnlyList<string> Squad,
    SideColors Side,
    HudColors Hud,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Scrim,
    SceneColors Scene);

/// <summary>
/// The palette of the pixel scenes of the building card (<c>shared/scenes.css</c> <c>--sc-*</c>, CONTROLS §5): the base tones; the
/// shades (dark wood, lit stone, hair, roof…) are mixed from them in code as the mockups do.
/// </summary>
/// <param name="BgTop">The wall or sky at the top.</param>
/// <param name="BgBottom">The wall at the bottom.</param>
/// <param name="Floor">Floor boards, dirt.</param>
/// <param name="Wood">Wood.</param>
/// <param name="WoodDark">Dark wood, beams.</param>
/// <param name="Iron">Iron.</param>
/// <param name="IronLight">Polished iron, highlights.</param>
/// <param name="Stone">Stone.</param>
/// <param name="Ember">Fire, embers.</param>
/// <param name="Glow">Light of fire and sun.</param>
/// <param name="Skin">Skin.</param>
/// <param name="Cloth">Clothes.</param>
/// <param name="Cloth2">Aprons, second clothes.</param>
/// <param name="Accent">Gold, banners, small accents.</param>
/// <param name="Line">The outline.</param>
/// <param name="Leaf">Grass and leaves.</param>
/// <param name="Sky">The sky at the top.</param>
/// <param name="Night">The night sky.</param>
public sealed record SceneColors(
    [property: RegularExpression(ThemeFile.ColorPattern)] string BgTop,
    [property: RegularExpression(ThemeFile.ColorPattern)] string BgBottom,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Floor,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Wood,
    [property: RegularExpression(ThemeFile.ColorPattern)] string WoodDark,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Iron,
    [property: RegularExpression(ThemeFile.ColorPattern)] string IronLight,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Stone,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Ember,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Glow,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Skin,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Cloth,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Cloth2,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Accent,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Line,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Leaf,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Sky,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Night);

/// <summary>Backgrounds (FINAL-SPEC §4.2).</summary>
/// <param name="Panel">Windows and panels, top of their gradient (glass / paper).</param>
/// <param name="PanelEnd">The bottom of the panel's gradient.</param>
/// <param name="Raised">Buttons, tiles and cards on a panel.</param>
/// <param name="Inset">Wells: list rows, fields, segment tracks.</param>
/// <param name="Hover">A row, tile or card under the pointer.</param>
/// <param name="Chosen">The fill of the chosen row, tab or card.</param>
/// <param name="Paper">Letters, tooltips, the chronicle.</param>
public sealed record SurfaceColors(
    [property: RegularExpression(ThemeFile.ColorPattern)] string Panel,
    [property: RegularExpression(ThemeFile.ColorPattern)] string PanelEnd,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Raised,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Inset,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Hover,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Chosen,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Paper);

/// <summary>Frames and separators.</summary>
/// <param name="Hair">The hairline of panels and dividers.</param>
/// <param name="Strong">Borders of buttons, fields and tiles.</param>
/// <param name="Dark">Outlines, shadows and the outline of text over the world.</param>
public sealed record LineColors(
    [property: RegularExpression(ThemeFile.ColorPattern)] string Hair,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Strong,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Dark);

/// <summary>Text colours on the windows.</summary>
/// <param name="Main">Main text (at least 4.5:1 on the panels).</param>
/// <param name="Muted">Captions, group headers (at least 4.5:1).</param>
/// <param name="Disabled">Only what cannot be used now (at least 3:1).</param>
/// <param name="Title">Titles of windows, sections and cards.</param>
/// <param name="Link">Hover and links (gold / blue).</param>
/// <param name="OnChosen">Text on the chosen tab or segment (gold on a gold tint / light on the blue fill).</param>
/// <param name="Paper">Text on a sheet (tooltips, letters).</param>
/// <param name="PaperTitle">Titles and signatures on a sheet.</param>
public sealed record TextColors(
    [property: RegularExpression(ThemeFile.ColorPattern)] string Main,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Muted,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Disabled,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Title,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Link,
    [property: RegularExpression(ThemeFile.ColorPattern)] string OnChosen,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Paper,
    [property: RegularExpression(ThemeFile.ColorPattern)] string PaperTitle);

/// <summary>Gold and the main action.</summary>
/// <param name="Gold">Gold of rules, corners and badges.</param>
/// <param name="GoldLight">The light of gold (highlights, the top of a gold fill).</param>
/// <param name="GoldDark">The shade of gold.</param>
/// <param name="OnGold">Text on gold.</param>
/// <param name="Chosen">The ring of the chosen thing (gold / blue).</param>
/// <param name="Primary">The fill of the main button (gold / wax).</param>
/// <param name="OnPrimary">Text on the main button.</param>
public sealed record AccentColors(
    [property: RegularExpression(ThemeFile.ColorPattern)] string Gold,
    [property: RegularExpression(ThemeFile.ColorPattern)] string GoldLight,
    [property: RegularExpression(ThemeFile.ColorPattern)] string GoldDark,
    [property: RegularExpression(ThemeFile.ColorPattern)] string OnGold,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Chosen,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Primary,
    [property: RegularExpression(ThemeFile.ColorPattern)] string OnPrimary);

/// <summary>States.</summary>
/// <param name="Good">Enough, rising, ready.</param>
/// <param name="Warn">Low, near the limit.</param>
/// <param name="Bad">None, stopped, danger: the player has to act.</param>
/// <param name="Info">Neutral «for your information».</param>
public sealed record StateColors(
    [property: RegularExpression(ThemeFile.ColorPattern)] string Good,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Warn,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Bad,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Info);

/// <summary>Relations.</summary>
/// <param name="Friend">Friendly.</param>
/// <param name="Neutral">Neutral.</param>
/// <param name="Hostile">Hostile.</param>
public sealed record RelationColors(
    [property: RegularExpression(ThemeFile.ColorPattern)] string Friend,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Neutral,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Hostile);

/// <summary>The fill of the group icons of the top bar (<c>Core.Content.ItemUiGroups</c>, plus residents and storage).</summary>
/// <param name="Food">Food.</param>
/// <param name="Wood">Wood.</param>
/// <param name="Stone">Stone (a warm grey, so it does not merge with metal).</param>
/// <param name="Metal">Metal.</param>
/// <param name="Weapon">Weapons.</param>
/// <param name="Money">Gold.</param>
/// <param name="People">Residents.</param>
/// <param name="Storage">Storage cells.</param>
public sealed record GroupColors(
    [property: RegularExpression(ThemeFile.ColorPattern)] string Food,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Wood,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Stone,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Metal,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Weapon,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Money,
    [property: RegularExpression(ThemeFile.ColorPattern)] string People,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Storage);

/// <summary>Sides of a battle.</summary>
/// <param name="Enemy">Enemies on the field and the minimap.</param>
public sealed record SideColors([property: RegularExpression(ThemeFile.ColorPattern)] string Enemy);

/// <summary>The top bar, the dock and the HUD over the world (the same names in both styles, FINAL-SPEC §4.1).</summary>
/// <param name="Bg">The bar's background, top of its gradient (glass / tooled leather).</param>
/// <param name="BgEnd">The bottom of the bar's gradient.</param>
/// <param name="Edge">The bottom edge of the bar and the frame of the dock.</param>
/// <param name="Line">Separators inside the bar.</param>
/// <param name="LineStrong">The ring of a hovered button.</param>
/// <param name="Text">Text on the bar.</param>
/// <param name="Muted">Captions and trends on the bar.</param>
/// <param name="Accent">The ring and stripe of the active hub.</param>
/// <param name="AccentLight">The top of the accent fill (the chosen speed).</param>
/// <param name="AccentInk">Text on the accent fill.</param>
/// <param name="AccentTint">The tint of the chosen button and of «enough».</param>
/// <param name="Good">Rising.</param>
/// <param name="Warn">Attention.</param>
/// <param name="Bad">Falling, missing.</param>
/// <param name="Well">The track of the speed segments.</param>
/// <param name="Hover">A button under the pointer.</param>
/// <param name="Button">A button at rest.</param>
/// <param name="KeyBg">The key cap's face.</param>
/// <param name="KeyLine">The key cap's rim.</param>
/// <param name="KeyText">The key cap's letter.</param>
/// <param name="Badge">An attention badge.</param>
/// <param name="BadgeText">Text on <paramref name="Badge"/>.</param>
/// <param name="BadgeRing">The ring round a badge.</param>
/// <param name="BadgeInfo">An information badge («17 ч»).</param>
/// <param name="BadgeInfoText">Text on <paramref name="BadgeInfo"/>.</param>
public sealed record HudColors(
    [property: RegularExpression(ThemeFile.ColorPattern)] string Bg,
    [property: RegularExpression(ThemeFile.ColorPattern)] string BgEnd,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Edge,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Line,
    [property: RegularExpression(ThemeFile.ColorPattern)] string LineStrong,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Text,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Muted,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Accent,
    [property: RegularExpression(ThemeFile.ColorPattern)] string AccentLight,
    [property: RegularExpression(ThemeFile.ColorPattern)] string AccentInk,
    [property: RegularExpression(ThemeFile.ColorPattern)] string AccentTint,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Good,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Warn,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Bad,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Well,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Hover,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Button,
    [property: RegularExpression(ThemeFile.ColorPattern)] string KeyBg,
    [property: RegularExpression(ThemeFile.ColorPattern)] string KeyLine,
    [property: RegularExpression(ThemeFile.ColorPattern)] string KeyText,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Badge,
    [property: RegularExpression(ThemeFile.ColorPattern)] string BadgeText,
    [property: RegularExpression(ThemeFile.ColorPattern)] string BadgeRing,
    [property: RegularExpression(ThemeFile.ColorPattern)] string BadgeInfo,
    [property: RegularExpression(ThemeFile.ColorPattern)] string BadgeInfoText);

/// <summary>One font: a file and, for a variable or upright file, the weight and a slant.</summary>
/// <param name="File">The file under <c>src/Game/</c>.</param>
/// <param name="Weight">The <c>wght</c> axis of a variable font (100–900); 0 keeps the file's own weight.</param>
/// <param name="Italic">Slanted (the file has no italic of its own).</param>
public sealed record ThemeFont(
    [property: RegularExpression(ThemeFile.FontPattern)] string File,
    [property: Range(0, 900)] int Weight,
    bool Italic);

/// <summary>The fonts of a style.</summary>
/// <param name="Sans">The interface and running text.</param>
/// <param name="SansBold">Numbers, names, buttons.</param>
/// <param name="Sc">Small capitals.</param>
/// <param name="ScBold">Small capital labels.</param>
/// <param name="Title">Window and card titles, the logo.</param>
/// <param name="Letter">Letters, the herald and the chronicle.</param>
/// <param name="Script">Short handwritten notes.</param>
public sealed record ThemeFonts(
    ThemeFont Sans,
    ThemeFont SansBold,
    ThemeFont Sc,
    ThemeFont ScBold,
    ThemeFont Title,
    ThemeFont Letter,
    ThemeFont Script);

/// <summary>One step of the type scale.</summary>
/// <param name="Size">Font size in pixels of the 1920×1080 layout.</param>
/// <param name="Face">The font.</param>
/// <param name="Tabular">Table figures (OpenType <c>tnum</c> and <c>lnum</c>), so numbers line up in columns.</param>
/// <param name="Spacing">Extra pixels between letters (the 0.12 em of the small capital labels).</param>
public sealed record TypeToken([property: Range(8, 96)] int Size, FontFace Face, bool Tabular, [property: Range(0, 8)] int Spacing);

/// <summary>The type scale (FINAL-SPEC §3): no other sizes exist.</summary>
/// <param name="Caption">Secondary text: trends, HUD captions, news, subtitles, tile descriptions (14).</param>
/// <param name="Body">HUD numbers, the main text of menus and settings rows (16).</param>
/// <param name="Strong">Numbers and names, table figures (16 / 600).</param>
/// <param name="Button">Buttons of windows, the body of the building card (18).</param>
/// <param name="Label">Small capital labels: «Сейчас · деревня», section heads (13 / 700).</param>
/// <param name="KeyCap">The letter on a key cap (12 / 600): the only text under 13.</param>
/// <param name="Accent">Timers and big numbers (22).</param>
/// <param name="Subtitle">Titles of sections and panels.</param>
/// <param name="Title">Titles of windows (28 / 34).</param>
/// <param name="Display">Titles of cards (32 / 36).</param>
/// <param name="Logo">The logo of the main menu (56).</param>
/// <param name="Cinema">The titles of scenes and the loading screen (64).</param>
/// <param name="Letter">Letters, the herald and the chronicle.</param>
public sealed record ThemeTypes(
    TypeToken Caption,
    TypeToken Body,
    TypeToken Strong,
    TypeToken Button,
    TypeToken Label,
    TypeToken KeyCap,
    TypeToken Accent,
    TypeToken Subtitle,
    TypeToken Title,
    TypeToken Display,
    TypeToken Logo,
    TypeToken Cinema,
    TypeToken Letter);

/// <summary>The grid and the spacing scale: inside a component s or m, between sections l or xl.</summary>
/// <param name="Grid">Every spacing and size is a multiple of this.</param>
/// <param name="Xs">4.</param>
/// <param name="S">8.</param>
/// <param name="M">12.</param>
/// <param name="L">16.</param>
/// <param name="Xl">24.</param>
/// <param name="Xxl">32.</param>
public sealed record ThemeSpacing(
    [property: Range(1, 16)] int Grid,
    [property: Range(0, 64)] int Xs,
    [property: Range(0, 64)] int S,
    [property: Range(0, 64)] int M,
    [property: Range(0, 64)] int L,
    [property: Range(0, 64)] int Xl,
    [property: Range(0, 64)] int Xxl);

/// <summary>Heights of controls, sizes of icons and the fixed sizes of the HUD (FINAL-SPEC §2, §5).</summary>
/// <param name="Button">A button of a window (the 40×40 target).</param>
/// <param name="ButtonCompact">A compact button (steppers, rows).</param>
/// <param name="Tab">A tab (the vertical tabs of the menus are 44).</param>
/// <param name="Row">A list row.</param>
/// <param name="Field">A text field.</param>
/// <param name="IconS">Icons in text and prices (the 16-pixel art ×1).</param>
/// <param name="IconM">Icons in rows, the top bar and the dock (×2).</param>
/// <param name="IconL">Icons of medals and wells (×3).</param>
/// <param name="IconXl">The building art in a card and a window head (×4).</param>
/// <param name="Card">Width of a building tile.</param>
/// <param name="Tooltip">Widest tooltip.</param>
/// <param name="TopBar">Height of the top bar (§5.1).</param>
/// <param name="Dock">Width of the dock of hubs (§5.2).</param>
/// <param name="DockButton">Width of a hub button (its height is <paramref name="Button"/>).</param>
/// <param name="HudButton">Height of a button on the top bar, the side of its square buttons (the 28×28 target).</param>
/// <param name="Slot">Height of a resource slot of the top bar.</param>
/// <param name="KeyCap">Side of a key cap.</param>
/// <param name="KeyCapLarge">Side of a large key cap.</param>
/// <param name="Badge">Height of a badge and a counter pill.</param>
/// <param name="SettingRow">Height of a row of the settings.</param>
/// <param name="BuildingCard">Width of the building card (§5.5).</param>
/// <param name="Portrait">A portrait (the 24-pixel art ×2).</param>
public sealed record ThemeSizes(
    [property: Range(16, 96)] int Button,
    [property: Range(16, 96)] int ButtonCompact,
    [property: Range(16, 96)] int Tab,
    [property: Range(16, 96)] int Row,
    [property: Range(16, 96)] int Field,
    [property: Range(8, 128)] int IconS,
    [property: Range(8, 128)] int IconM,
    [property: Range(8, 128)] int IconL,
    [property: Range(8, 128)] int IconXl,
    [property: Range(64, 480)] int Card,
    [property: Range(160, 960)] int Tooltip,
    [property: Range(24, 96)] int TopBar,
    [property: Range(24, 128)] int Dock,
    [property: Range(24, 128)] int DockButton,
    [property: Range(16, 64)] int HudButton,
    [property: Range(16, 64)] int Slot,
    [property: Range(8, 32)] int KeyCap,
    [property: Range(8, 32)] int KeyCapLarge,
    [property: Range(8, 32)] int Badge,
    [property: Range(24, 96)] int SettingRow,
    [property: Range(240, 960)] int BuildingCard,
    [property: Range(24, 128)] int Portrait);

/// <summary>The three window widths; no window has a size of its own.</summary>
/// <param name="S">Small (pickers, confirmations).</param>
/// <param name="M">Middle (trade, outcome of a battle).</param>
/// <param name="L">Large (storage, residents, production, hero).</param>
/// <param name="MaxHeight">Highest window.</param>
/// <param name="Edge">Space kept free between a window and the screen edge.</param>
/// <param name="Hub">Widest hub window (UI v2 wave 5: «Люди», «Склад и торговля», «Мир и войско», «Вождь»), from the dock to the right edge.</param>
/// <param name="HubMaxHeight">Highest hub window, from under the top bar.</param>
public sealed record ThemeWindows(
    [property: Range(240, 1600)] int S,
    [property: Range(240, 1600)] int M,
    [property: Range(240, 1600)] int L,
    [property: Range(240, 1080)] int MaxHeight,
    [property: Range(0, 96)] int Edge,
    [property: Range(240, 2400)] int Hub,
    [property: Range(240, 1080)] int HubMaxHeight);

/// <summary>The interface scale.</summary>
/// <param name="Percents">The steps the settings offer, rising (100 is one of them).</param>
/// <param name="AutoPercent">The step «Auto» takes on a low window.</param>
/// <param name="AutoMaxHeight">«Auto» takes <paramref name="AutoPercent"/> while the window is at most this many pixels high, else 100.</param>
/// <param name="MinTextPixels">No caption is smaller than this many screen pixels at «Auto».</param>
public sealed record ThemeScale(
    [property: MinLength(1)] IReadOnlyList<int> Percents,
    [property: Range(50, 400)] int AutoPercent,
    [property: Range(240, 4320)] int AutoMaxHeight,
    [property: Range(8, 32)] int MinTextPixels);

/// <summary>Long lists.</summary>
/// <param name="VirtualizeFrom">From this many rows a list builds only the rows in view plus <paramref name="Overscan"/>.</param>
/// <param name="Overscan">Rows built above and below the view.</param>
public sealed record ThemeList([property: Range(1, 1000)] int VirtualizeFrom, [property: Range(0, 100)] int Overscan);
