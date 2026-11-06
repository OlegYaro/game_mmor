using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Game.Sound;

namespace Game.Ui.Kit;

// The design tokens of the interface (iteration 2, В1, ADR 0032): data/ui/theme.json, schema data/schema/ui_theme.schema.json
// (tools/schemagen.sh). Plain C# without Godot: SchemaGen compiles this file to write the schema and the tests read the data
// through it (contrast, scale, grid). Presentation, not content: the interface never changes the simulation, so the file is not
// in the content hash (like data/ui/cinema.json, ADR 0019). The code reads the tokens by name (Tok.TextMain, Tok.SpaceM); no
// colour, font size or spacing of the interface is written in the code.

/// <summary>The font file a type token is set in.</summary>
public enum FontFace
{
    /// <summary>Alegreya Sans Regular: running text, captions.</summary>
    Sans = 0,

    /// <summary>Alegreya Sans Bold: numbers, names, buttons.</summary>
    SansBold = 1,

    /// <summary>Alegreya SC Regular: small capitals.</summary>
    Sc = 2,

    /// <summary>Alegreya SC Bold: titles of windows, sections and cards.</summary>
    ScBold = 3,

    /// <summary>Kurale: letters, the herald and the chronicle (owner's question 1 of 04_ui_design.md §D4, variant b).</summary>
    Letter = 4,
}

/// <summary>The file <c>data/ui/theme.json</c>.</summary>
/// <param name="Colors">The palette (04_ui_design.md §A2).</param>
/// <param name="Fonts">The font files of each face.</param>
/// <param name="Type">The type scale (§A3).</param>
/// <param name="Space">The 4-pixel grid and the spacing scale (§A4).</param>
/// <param name="Size">Heights of controls and sizes of icons (§A4).</param>
/// <param name="Window">The three window widths S, M, L and their height limit (§A4).</param>
/// <param name="Scale">The interface scale of the settings and its «Auto» rule (§A5).</param>
/// <param name="List">When a long list draws only its visible rows (§A6, <c>KitList</c>).</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record ThemeFile(
    ThemeColors Colors,
    ThemeFonts Fonts,
    ThemeTypes Type,
    ThemeSpacing Space,
    ThemeSizes Size,
    ThemeWindows Window,
    ThemeScale Scale,
    ThemeList List,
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

    /// <summary>The file of <paramref name="face"/>.</summary>
    public string FontFile(FontFace face) => face switch
    {
        FontFace.Sans => Fonts.Sans,
        FontFace.SansBold => Fonts.SansBold,
        FontFace.Sc => Fonts.Sc,
        FontFace.ScBold => Fonts.ScBold,
        _ => Fonts.Letter,
    };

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
        ThemeTypes t = file.Type;
        AudioJson.Require(t.Caption.Size <= t.Body.Size && t.Body.Size < t.Subtitle.Size && t.Subtitle.Size < t.Title.Size
            && t.Title.Size < t.Display.Size && t.Display.Size < t.Cinema.Size, "theme: the type scale must rise from caption to cinema.");
        ThemeScale scale = file.Scale;
        for (int i = 0; i < scale.Percents.Count; i++)
        {
            AudioJson.Require(i == 0 || scale.Percents[i] > scale.Percents[i - 1], "theme: the scale steps must rise.");
        }

        AudioJson.Require(scale.Percents.Contains(100), "theme: the scale steps must hold 100.");
        AudioJson.Require(scale.Percents.Contains(scale.AutoPercent), $"theme: the «Auto» scale {scale.AutoPercent} is not one of the steps.");
        AudioJson.Require(file.Colors.Squad.Count == SquadCount, $"theme: colors.squad needs {SquadCount} colours, one per squad.");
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
        yield return ("window.s", Window.S);
        yield return ("window.m", Window.M);
        yield return ("window.l", Window.L);
        yield return ("window.maxHeight", Window.MaxHeight);
        yield return ("window.edge", Window.Edge);
    }
}

/// <summary>The palette.</summary>
/// <param name="Surface">Backgrounds.</param>
/// <param name="Line">Frames and separators.</param>
/// <param name="Text">Text colours.</param>
/// <param name="Accent">Gold: only «chosen» and «the main action».</param>
/// <param name="State">Good, warning, bad, information (always with a sign or a word).</param>
/// <param name="Rel">Relations of factions.</param>
/// <param name="Group">The fill of the icons of the top bar's groups.</param>
/// <param name="Squad">The colours of squads 1 to 9 (the banners of the UI atlas, ArtGen draws them from the same values).</param>
/// <param name="Side">Sides of a battle.</param>
/// <param name="Scrim">The darkening under a modal window.</param>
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
    [property: RegularExpression(ThemeFile.ColorPattern)] string Scrim);

/// <summary>Backgrounds.</summary>
/// <param name="Panel">Windows and panels.</param>
/// <param name="Hud">The HUD over the world.</param>
/// <param name="Inset">Insets, list rows, fields.</param>
/// <param name="Hover">A row or a card under the pointer.</param>
/// <param name="Paper">Letters, tooltips, the chronicle.</param>
public sealed record SurfaceColors(
    [property: RegularExpression(ThemeFile.ColorPattern)] string Panel,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Hud,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Inset,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Hover,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Paper);

/// <summary>Frames and separators.</summary>
/// <param name="Brass">Frames, separators.</param>
/// <param name="Dark">The outline of icons and frames.</param>
public sealed record LineColors(
    [property: RegularExpression(ThemeFile.ColorPattern)] string Brass,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Dark);

/// <summary>Text colours.</summary>
/// <param name="Main">Main text (at least 4.5:1 on the panels).</param>
/// <param name="Muted">Captions, group headers (at least 4.5:1).</param>
/// <param name="Disabled">Only what cannot be used now (at least 3:1).</param>
/// <param name="Paper">Text on parchment.</param>
/// <param name="PaperTitle">Titles and signatures on parchment.</param>
public sealed record TextColors(
    [property: RegularExpression(ThemeFile.ColorPattern)] string Main,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Muted,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Disabled,
    [property: RegularExpression(ThemeFile.ColorPattern)] string Paper,
    [property: RegularExpression(ThemeFile.ColorPattern)] string PaperTitle);

/// <summary>Gold.</summary>
/// <param name="Gold">The main button, the chosen tab.</param>
/// <param name="GoldLight">Titles, hover, focus.</param>
/// <param name="OnGold">Text on gold.</param>
public sealed record AccentColors(
    [property: RegularExpression(ThemeFile.ColorPattern)] string Gold,
    [property: RegularExpression(ThemeFile.ColorPattern)] string GoldLight,
    [property: RegularExpression(ThemeFile.ColorPattern)] string OnGold);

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

/// <summary>The font files.</summary>
/// <param name="Sans">Alegreya Sans Regular.</param>
/// <param name="SansBold">Alegreya Sans Bold.</param>
/// <param name="Sc">Alegreya SC Regular.</param>
/// <param name="ScBold">Alegreya SC Bold.</param>
/// <param name="Letter">Kurale (letters).</param>
public sealed record ThemeFonts(
    [property: RegularExpression(ThemeFile.FontPattern)] string Sans,
    [property: RegularExpression(ThemeFile.FontPattern)] string SansBold,
    [property: RegularExpression(ThemeFile.FontPattern)] string Sc,
    [property: RegularExpression(ThemeFile.FontPattern)] string ScBold,
    [property: RegularExpression(ThemeFile.FontPattern)] string Letter);

/// <summary>One step of the type scale.</summary>
/// <param name="Size">Font size in pixels of the 1920×1080 layout.</param>
/// <param name="Face">The font.</param>
/// <param name="Tabular">Table figures (OpenType <c>tnum</c> and <c>lnum</c>), so numbers line up in columns.</param>
public sealed record TypeToken([property: Range(8, 96)] int Size, FontFace Face, bool Tabular);

/// <summary>The type scale: no other sizes exist.</summary>
/// <param name="Caption">Captions, secondary lines, tooltips.</param>
/// <param name="Body">Main text, list rows.</param>
/// <param name="Strong">Numbers, names, buttons.</param>
/// <param name="Subtitle">Titles of sections and cards.</param>
/// <param name="Title">Titles of windows.</param>
/// <param name="Display">The main menu, the outcome of the party.</param>
/// <param name="Cinema">The titles of scenes.</param>
/// <param name="Letter">Letters, the herald and the chronicle.</param>
public sealed record ThemeTypes(
    TypeToken Caption,
    TypeToken Body,
    TypeToken Strong,
    TypeToken Subtitle,
    TypeToken Title,
    TypeToken Display,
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

/// <summary>Heights of controls and sizes of icons.</summary>
/// <param name="Button">A button.</param>
/// <param name="ButtonCompact">A compact button (steppers, rows).</param>
/// <param name="Tab">A tab.</param>
/// <param name="Row">A list row.</param>
/// <param name="Field">A text field.</param>
/// <param name="IconS">Icons in text and prices.</param>
/// <param name="IconM">Icons in rows and the top bar.</param>
/// <param name="IconL">Icons on tabs and window buttons.</param>
/// <param name="IconXl">The building art in a card and a window head.</param>
/// <param name="Card">Width of a building card.</param>
/// <param name="Tooltip">Widest tooltip.</param>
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
    [property: Range(160, 960)] int Tooltip);

/// <summary>The three window widths; no window has a size of its own.</summary>
/// <param name="S">Small (pickers, confirmations).</param>
/// <param name="M">Middle (trade, outcome of a battle).</param>
/// <param name="L">Large (storage, residents, production, hero).</param>
/// <param name="MaxHeight">Highest window.</param>
/// <param name="Edge">Space kept free between a window and the screen edge.</param>
public sealed record ThemeWindows(
    [property: Range(240, 1600)] int S,
    [property: Range(240, 1600)] int M,
    [property: Range(240, 1600)] int L,
    [property: Range(240, 1080)] int MaxHeight,
    [property: Range(0, 96)] int Edge);

/// <summary>The interface scale.</summary>
/// <param name="Percents">The steps the settings offer, rising (100 is one of them).</param>
/// <param name="AutoPercent">The step «Auto» takes on a low window.</param>
/// <param name="AutoMaxHeight">«Auto» takes <paramref name="AutoPercent"/> while the window is at most this many pixels high, else 100.</param>
/// <param name="MinTextPixels">No text is smaller than this many screen pixels at «Auto» (the smoke checks it).</param>
public sealed record ThemeScale(
    [property: MinLength(1)] IReadOnlyList<int> Percents,
    [property: Range(50, 400)] int AutoPercent,
    [property: Range(240, 4320)] int AutoMaxHeight,
    [property: Range(8, 32)] int MinTextPixels);

/// <summary>Long lists.</summary>
/// <param name="VirtualizeFrom">From this many rows a list builds only the rows in view plus <paramref name="Overscan"/>.</param>
/// <param name="Overscan">Rows built above and below the view.</param>
public sealed record ThemeList([property: Range(1, 1000)] int VirtualizeFrom, [property: Range(0, 100)] int Overscan);
