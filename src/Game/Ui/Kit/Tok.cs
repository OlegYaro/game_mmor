using Game.Sim;
using Godot;

namespace Game.Ui.Kit;

/// <summary>The three window widths (04_ui_design.md §A4); no window has a size of its own.</summary>
public enum WindowClass
{
    /// <summary>Small: pickers, confirmations.</summary>
    S = 0,

    /// <summary>Middle: trade, the outcome of a battle.</summary>
    M = 1,

    /// <summary>Large: storage, residents, production, the hero.</summary>
    L = 2,
}

/// <summary>
/// The design tokens of <c>data/ui/theme.json</c> (ADR 0032), read once. The file ships with the game and the tests check it, so a
/// missing or broken file is a bug: it throws with the reason instead of falling back to a look nobody designed.
/// </summary>
public static class ThemeConfig
{
    private static ThemeFile? _shared;

    /// <summary>The tokens.</summary>
    public static ThemeFile Shared => _shared ??= Load();

    // The file from the data folder (the root data/ in a dev run, res://data in an export).
    private static ThemeFile Load()
    {
        string path = $"{GodotContentSource.ResolveDataRoot()}/{ThemeFile.Folder}/{ThemeFile.FileName}";
        string text = Godot.FileAccess.GetFileAsString(path);
        if (text.Length == 0)
        {
            throw new InvalidDataException($"The interface tokens {path} cannot be read.");
        }

        return ThemeFile.Parse(text);
    }
}

/// <summary>
/// The tokens by name, as Godot values (iteration 2, В1): colours, the type scale, the grid, control and icon sizes, the windows.
/// This and <see cref="UiTheme"/> are the only places that turn a token into a colour; every panel asks for a token or a theme
/// variation (the style ban, <c>Architecture/UiStyleBanTests</c>).
/// </summary>
public static class Tok
{
    private static readonly Dictionary<string, Color> _colors = [];

    private static ThemeFile D => ThemeConfig.Shared;

    /// <summary>Background of windows and panels.</summary>
    public static Color SurfacePanel => Of(D.Colors.Surface.Panel);

    /// <summary>The HUD over the world.</summary>
    public static Color SurfaceHud => Of(D.Colors.Surface.Hud);

    /// <summary>Insets, list rows, fields.</summary>
    public static Color SurfaceInset => Of(D.Colors.Surface.Inset);

    /// <summary>A row or a card under the pointer.</summary>
    public static Color SurfaceHover => Of(D.Colors.Surface.Hover);

    /// <summary>Letters, tooltips, the chronicle.</summary>
    public static Color SurfacePaper => Of(D.Colors.Surface.Paper);

    /// <summary>Frames and separators.</summary>
    public static Color LineBrass => Of(D.Colors.Line.Brass);

    /// <summary>The outline of icons and frames.</summary>
    public static Color LineDark => Of(D.Colors.Line.Dark);

    /// <summary>Main text.</summary>
    public static Color TextMain => Of(D.Colors.Text.Main);

    /// <summary>Captions and group headers.</summary>
    public static Color TextMuted => Of(D.Colors.Text.Muted);

    /// <summary>Only what cannot be used now.</summary>
    public static Color TextDisabled => Of(D.Colors.Text.Disabled);

    /// <summary>Text on parchment.</summary>
    public static Color TextPaper => Of(D.Colors.Text.Paper);

    /// <summary>Titles and signatures on parchment.</summary>
    public static Color TextPaperTitle => Of(D.Colors.Text.PaperTitle);

    /// <summary>The main button, the chosen tab.</summary>
    public static Color AccentGold => Of(D.Colors.Accent.Gold);

    /// <summary>Titles, hover, focus.</summary>
    public static Color AccentGoldLight => Of(D.Colors.Accent.GoldLight);

    /// <summary>Text on gold.</summary>
    public static Color AccentOnGold => Of(D.Colors.Accent.OnGold);

    /// <summary>Enough, rising, ready.</summary>
    public static Color StateGood => Of(D.Colors.State.Good);

    /// <summary>Low, near the limit.</summary>
    public static Color StateWarn => Of(D.Colors.State.Warn);

    /// <summary>None, stopped, danger.</summary>
    public static Color StateBad => Of(D.Colors.State.Bad);

    /// <summary>Neutral information.</summary>
    public static Color StateInfo => Of(D.Colors.State.Info);

    /// <summary>A friendly faction.</summary>
    public static Color RelFriend => Of(D.Colors.Rel.Friend);

    /// <summary>A neutral faction.</summary>
    public static Color RelNeutral => Of(D.Colors.Rel.Neutral);

    /// <summary>A hostile faction.</summary>
    public static Color RelHostile => Of(D.Colors.Rel.Hostile);

    /// <summary>Enemies on the field and the minimap.</summary>
    public static Color SideEnemy => Of(D.Colors.Side.Enemy);

    /// <summary>The darkening under a modal window.</summary>
    public static Color Scrim => Of(D.Colors.Scrim);

    /// <summary>The colour of squad <paramref name="number"/> (1 to 9).</summary>
    public static Color Squad(int number) => Of(D.Colors.Squad[Math.Clamp(number, 1, ThemeFile.SquadCount) - 1]);

    /// <summary>
    /// The fill of a top bar group's icon (<c>Core.Content.ItemUiGroups</c>, plus <c>residents</c> and <c>storage</c>); text muted
    /// for an unknown group.
    /// </summary>
    public static Color Group(string? group) => group switch
    {
        "food" => Of(D.Colors.Group.Food),
        "wood" => Of(D.Colors.Group.Wood),
        "stone" => Of(D.Colors.Group.Stone),
        "metal" => Of(D.Colors.Group.Metal),
        "weapon" => Of(D.Colors.Group.Weapon),
        "money" => Of(D.Colors.Group.Money),
        "residents" or "people" => Of(D.Colors.Group.People),
        "storage" => Of(D.Colors.Group.Storage),
        _ => TextMuted,
    };

    /// <summary>Captions, secondary lines, tooltips.</summary>
    public static TypeToken Caption => D.Type.Caption;

    /// <summary>Main text, list rows.</summary>
    public static TypeToken Body => D.Type.Body;

    /// <summary>Numbers, names, buttons.</summary>
    public static TypeToken Strong => D.Type.Strong;

    /// <summary>Titles of sections and cards.</summary>
    public static TypeToken Subtitle => D.Type.Subtitle;

    /// <summary>Titles of windows.</summary>
    public static TypeToken Title => D.Type.Title;

    /// <summary>The main menu, the outcome of the party.</summary>
    public static TypeToken Display => D.Type.Display;

    /// <summary>Scene titles.</summary>
    public static TypeToken Cinema => D.Type.Cinema;

    /// <summary>Letters, the herald, the chronicle.</summary>
    public static TypeToken Letter => D.Type.Letter;

    /// <summary>The grid step.</summary>
    public static int Grid => D.Space.Grid;

    /// <summary>Spacing 4.</summary>
    public static int SpaceXs => D.Space.Xs;

    /// <summary>Spacing 8.</summary>
    public static int SpaceS => D.Space.S;

    /// <summary>Spacing 12.</summary>
    public static int SpaceM => D.Space.M;

    /// <summary>Spacing 16.</summary>
    public static int SpaceL => D.Space.L;

    /// <summary>Spacing 24.</summary>
    public static int SpaceXl => D.Space.Xl;

    /// <summary>Spacing 32.</summary>
    public static int SpaceXxl => D.Space.Xxl;

    /// <summary>Height of a button.</summary>
    public static int ButtonHeight => D.Size.Button;

    /// <summary>Height of a compact button.</summary>
    public static int ButtonCompactHeight => D.Size.ButtonCompact;

    /// <summary>Height of a tab.</summary>
    public static int TabHeight => D.Size.Tab;

    /// <summary>Height of a list row.</summary>
    public static int RowHeight => D.Size.Row;

    /// <summary>Height of a text field.</summary>
    public static int FieldHeight => D.Size.Field;

    /// <summary>Icon in text and prices.</summary>
    public static int IconS => D.Size.IconS;

    /// <summary>Icon in rows and the top bar.</summary>
    public static int IconM => D.Size.IconM;

    /// <summary>Icon on tabs and window buttons.</summary>
    public static int IconL => D.Size.IconL;

    /// <summary>The building art of a card and a window head.</summary>
    public static int IconXl => D.Size.IconXl;

    /// <summary>Width of a building card.</summary>
    public static int CardWidth => D.Size.Card;

    /// <summary>Widest tooltip.</summary>
    public static int TooltipWidth => D.Size.Tooltip;

    /// <summary>Highest window.</summary>
    public static int WindowMaxHeight => D.Window.MaxHeight;

    /// <summary>Space between a window and the screen edge.</summary>
    public static int WindowEdge => D.Window.Edge;

    /// <summary>From this many rows a list builds only the visible ones.</summary>
    public static ThemeList List => D.List;

    /// <summary>The width of a window class.</summary>
    public static int WindowWidth(WindowClass size) => size switch
    {
        WindowClass.S => D.Window.S,
        WindowClass.M => D.Window.M,
        _ => D.Window.L,
    };

    /// <summary>A colour token's value (cached).</summary>
    public static Color Of(string hex)
    {
        if (!_colors.TryGetValue(hex, out Color color))
        {
            color = Color.FromHtml(hex);
            _colors[hex] = color;
        }

        return color;
    }
}

/// <summary>
/// The interface scale in use (iteration 2, В1, 04_ui_design.md §A5): the player's setting (<see cref="UserSettings.UiScale"/>) and,
/// for «Авто», the window's height; <see cref="UiScaleMath"/> does the arithmetic. Every <see cref="UiRoot"/> follows it.
/// </summary>
public static class UiScale
{
    private static bool _hooked;

    /// <summary>The step in use, in percent.</summary>
    public static int Percent { get; private set; } = 100;

    /// <summary>Raised when <see cref="Percent"/> changed.</summary>
    public static event Action? Changed;

    /// <summary>Recomputes the step (a new setting, a resized window); raises <see cref="Changed"/> when it moved.</summary>
    public static void Refresh()
    {
        if (!_hooked)
        {
            _hooked = true;
            UserSettings.UiScaleChanged += Refresh;
        }

        int percent = UiScaleMath.Percent(UserSettings.UiScale, WindowHeight(), ThemeConfig.Shared.Scale);
        if (percent != Percent)
        {
            Percent = percent;
            Changed?.Invoke();
        }
    }

    // The height of the game window in screen pixels; 0 without a window (headless: «Auto» then keeps 100 %).
    private static int WindowHeight() => DisplayServer.GetName() == "headless" ? 0 : DisplayServer.WindowGetSize().Y;
}
