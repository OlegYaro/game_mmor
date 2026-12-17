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

    /// <summary>Large: pickers of a few columns.</summary>
    L = 2,

    /// <summary>
    /// A big window (UI v2 wave 5; step 2 wave 2.6b: the pages of «Город», «Мир», «Летопись»): from the dock's right to the screen's edge, from under
    /// the top bar down; the map stays visible round it.
    /// </summary>
    Hub = 3,
}

/// <summary>
/// The design tokens of <c>data/ui/theme.json</c> (ADR 0032), read once. The layout tokens are shared; the colours, fonts and type
/// sizes of every panel are those of «Хрусталь» (ADR 0041: one interface style), and «Пергамент» is only the paper — letters, the
/// chronicle, the world map (<see cref="Paper"/>, <see cref="UiTheme.Paper"/>). The file ships with the game and the tests check it,
/// so a missing or broken file is a bug: it throws with the reason instead of falling back to a look nobody designed.
/// </summary>
public static class ThemeConfig
{
    private static ThemeFile? _shared;
    private static UiStyleId _style = UiStyleId.Crystal;

    /// <summary>The tokens.</summary>
    public static ThemeFile Shared => _shared ??= Load();

    /// <summary>
    /// The colours, fonts and type scale <see cref="Tok"/> reads: «Хрусталь», the tokens of every panel; the paper's only while
    /// <see cref="UiTheme"/> builds the paper's theme.
    /// </summary>
    public static StyleTokens Active => Shared.Style(_style);

    /// <summary>The colours, fonts and type scale of the paper (letters, the chronicle, the world map): «Пергамент».</summary>
    public static StyleTokens Paper => Shared.Style(UiStyleId.Parchment);

    /// <summary>Points <see cref="Active"/> at <paramref name="style"/> (only <see cref="UiTheme"/> calls it, while it builds a theme).</summary>
    internal static void Select(UiStyleId style) => _style = style;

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
/// The tokens by name, as Godot values (iteration 2, В1; UI v2 wave 1): colours and type of «Хрусталь», the grid, control and icon
/// sizes, the windows, and the few colours of the paper drawn outside a theme (<see cref="PaperSheet"/>). This and
/// <see cref="UiTheme"/> are the only places that turn a token into a colour; every panel asks for a token or a theme variation (the
/// style ban, <c>Architecture/UiStyleBanTests</c>).
/// </summary>
public static class Tok
{
    private static readonly Dictionary<string, Color> _colors = [];

    private static ThemeFile D => ThemeConfig.Shared;

    private static ThemeColors C => ThemeConfig.Active.Colors;

    private static ThemeTypes T => ThemeConfig.Active.Type;

    /// <summary>The palette of the building card's pixel scenes of the active style (hex values; <see cref="Of"/> turns one into a colour).</summary>
    public static SceneColors Scene => C.Scene;

    /// <summary>Background of windows and panels (top of the gradient).</summary>
    public static Color SurfacePanel => Of(C.Surface.Panel);

    /// <summary>The bottom of the panel gradient.</summary>
    public static Color SurfacePanelEnd => Of(C.Surface.PanelEnd);

    /// <summary>The HUD over the world (the top bar's background).</summary>
    public static Color SurfaceHud => Of(C.Hud.Bg);

    /// <summary>Buttons, tiles and cards on a panel.</summary>
    public static Color SurfaceRaised => Of(C.Surface.Raised);

    /// <summary>Insets, list rows, fields.</summary>
    public static Color SurfaceInset => Of(C.Surface.Inset);

    /// <summary>A row or a card under the pointer.</summary>
    public static Color SurfaceHover => Of(C.Surface.Hover);

    /// <summary>The fill of the chosen row, tab or card.</summary>
    public static Color SurfaceChosen => Of(C.Surface.Chosen);

    /// <summary>Letters, tooltips, the chronicle.</summary>
    public static Color SurfacePaper => Of(C.Surface.Paper);

    /// <summary>The hairline of frames and separators.</summary>
    public static Color LineHair => Of(C.Line.Hair);

    /// <summary>Borders of buttons, fields and tiles.</summary>
    public static Color LineStrong => Of(C.Line.Strong);

    /// <summary>The outline of icons and frames, shadows.</summary>
    public static Color LineDark => Of(C.Line.Dark);

    /// <summary>Main text.</summary>
    public static Color TextMain => Of(C.Text.Main);

    /// <summary>Captions and group headers.</summary>
    public static Color TextMuted => Of(C.Text.Muted);

    /// <summary>Only what cannot be used now.</summary>
    public static Color TextDisabled => Of(C.Text.Disabled);

    /// <summary>Titles of windows, sections and cards.</summary>
    public static Color TextTitle => Of(C.Text.Title);

    /// <summary>The chosen tab, hover, links.</summary>
    public static Color TextLink => Of(C.Text.Link);

    /// <summary>Text on the chosen tab or segment.</summary>
    public static Color TextOnChosen => Of(C.Text.OnChosen);

    /// <summary>Text on a sheet.</summary>
    public static Color TextPaper => Of(C.Text.Paper);

    /// <summary>Titles and signatures on a sheet.</summary>
    public static Color TextPaperTitle => Of(C.Text.PaperTitle);

    /// <summary>The paper of «Пергамент» (ADR 0041) where the map draws it without a theme: the plates of its names.</summary>
    public static Color PaperSheet => Of(ThemeConfig.Paper.Colors.Surface.Paper);

    /// <summary>Ink on <see cref="PaperSheet"/>.</summary>
    public static Color PaperInk => Of(ThemeConfig.Paper.Colors.Text.Paper);

    /// <summary>The hairline round <see cref="PaperSheet"/>.</summary>
    public static Color PaperLine => Of(ThemeConfig.Paper.Colors.Line.Hair);

    /// <summary>Gold of rules, corners and badges.</summary>
    public static Color AccentGold => Of(C.Accent.Gold);

    /// <summary>The light of gold.</summary>
    public static Color AccentGoldLight => Of(C.Accent.GoldLight);

    /// <summary>The shade of gold.</summary>
    public static Color AccentGoldDark => Of(C.Accent.GoldDark);

    /// <summary>Text on gold.</summary>
    public static Color AccentOnGold => Of(C.Accent.OnGold);

    /// <summary>The ring of the chosen thing (gold in «Хрусталь», blue in «Пергамент»).</summary>
    public static Color AccentChosen => Of(C.Accent.Chosen);

    /// <summary>The fill of the main button (gold / wax).</summary>
    public static Color AccentPrimary => Of(C.Accent.Primary);

    /// <summary>Text on the main button.</summary>
    public static Color AccentOnPrimary => Of(C.Accent.OnPrimary);

    /// <summary>Enough, rising, ready.</summary>
    public static Color StateGood => Of(C.State.Good);

    /// <summary>Low, near the limit.</summary>
    public static Color StateWarn => Of(C.State.Warn);

    /// <summary>None, stopped, danger.</summary>
    public static Color StateBad => Of(C.State.Bad);

    /// <summary>Neutral information.</summary>
    public static Color StateInfo => Of(C.State.Info);

    /// <summary>A friendly faction.</summary>
    public static Color RelFriend => Of(C.Rel.Friend);

    /// <summary>A neutral faction.</summary>
    public static Color RelNeutral => Of(C.Rel.Neutral);

    /// <summary>A hostile faction.</summary>
    public static Color RelHostile => Of(C.Rel.Hostile);

    /// <summary>Enemies on the field and the minimap.</summary>
    public static Color SideEnemy => Of(C.Side.Enemy);

    /// <summary>The darkening under a modal window.</summary>
    public static Color Scrim => Of(C.Scrim);

    /// <summary>Text on the HUD (the top bar, the dock, labels over the world).</summary>
    public static Color HudText => Of(C.Hud.Text);

    /// <summary>Captions on the HUD.</summary>
    public static Color HudMuted => Of(C.Hud.Muted);

    /// <summary>The accent of the HUD (the active hub).</summary>
    public static Color HudAccent => Of(C.Hud.Accent);

    /// <summary>Rising, on the HUD.</summary>
    public static Color HudGood => Of(C.Hud.Good);

    /// <summary>Attention, on the HUD.</summary>
    public static Color HudWarn => Of(C.Hud.Warn);

    /// <summary>Falling or missing, on the HUD.</summary>
    public static Color HudBad => Of(C.Hud.Bad);

    /// <summary>The colour of squad <paramref name="number"/> (1 to 9).</summary>
    public static Color Squad(int number) => Of(C.Squad[Math.Clamp(number, 1, ThemeFile.SquadCount) - 1]);

    /// <summary>
    /// The fill of a top bar group's icon (<c>Core.Content.ItemUiGroups</c>, plus <c>residents</c> and <c>storage</c>); text muted
    /// for an unknown group.
    /// </summary>
    public static Color Group(string? group) => group switch
    {
        "food" => Of(C.Group.Food),
        "wood" => Of(C.Group.Wood),
        "stone" => Of(C.Group.Stone),
        "metal" => Of(C.Group.Metal),
        "weapon" => Of(C.Group.Weapon),
        "money" => Of(C.Group.Money),
        "residents" or "people" => Of(C.Group.People),
        "storage" => Of(C.Group.Storage),
        _ => TextMuted,
    };

    /// <summary>Secondary text: captions, trends, tooltips (14).</summary>
    public static TypeToken Caption => T.Caption;

    /// <summary>Main text, list rows, HUD numbers (16).</summary>
    public static TypeToken Body => T.Body;

    /// <summary>Numbers and names in table figures (16 / 600).</summary>
    public static TypeToken Strong => T.Strong;

    /// <summary>Buttons of windows, the body of a card (18).</summary>
    public static TypeToken ButtonText => T.Button;

    /// <summary>Small capital labels and section heads (13 / 700).</summary>
    public static TypeToken Label => T.Label;

    /// <summary>The letter on a key cap (12).</summary>
    public static TypeToken KeyCap => T.KeyCap;

    /// <summary>Timers and big numbers.</summary>
    public static TypeToken Accent => T.Accent;

    /// <summary>Titles of sections and panels.</summary>
    public static TypeToken Subtitle => T.Subtitle;

    /// <summary>Titles of windows.</summary>
    public static TypeToken Title => T.Title;

    /// <summary>Titles of cards, big menu headings.</summary>
    public static TypeToken Display => T.Display;

    /// <summary>The logo of the main menu.</summary>
    public static TypeToken Logo => T.Logo;

    /// <summary>Scene titles.</summary>
    public static TypeToken Cinema => T.Cinema;

    /// <summary>Letters, the herald, the chronicle.</summary>
    public static TypeToken Letter => T.Letter;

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

    /// <summary>Icon in text and prices (16).</summary>
    public static int IconS => D.Size.IconS;

    /// <summary>Icon in rows, the top bar and the dock (32).</summary>
    public static int IconM => D.Size.IconM;

    /// <summary>Icon of medals and wells (48).</summary>
    public static int IconL => D.Size.IconL;

    /// <summary>The building art of a card and a window head (64).</summary>
    public static int IconXl => D.Size.IconXl;

    /// <summary>Width of a building tile.</summary>
    public static int CardWidth => D.Size.Card;

    /// <summary>Widest tooltip.</summary>
    public static int TooltipWidth => D.Size.Tooltip;

    /// <summary>Height of the top bar.</summary>
    public static int TopBarHeight => D.Size.TopBar;

    /// <summary>Width of the dock of hubs.</summary>
    public static int DockWidth => D.Size.Dock;

    /// <summary>Width of a hub button.</summary>
    public static int DockButtonWidth => D.Size.DockButton;

    /// <summary>Height of a top bar button, the side of its square buttons.</summary>
    public static int HudButton => D.Size.HudButton;

    /// <summary>Height of a resource slot of the top bar.</summary>
    public static int SlotHeight => D.Size.Slot;

    /// <summary>Side of a key cap.</summary>
    public static int KeyCapSize => D.Size.KeyCap;

    /// <summary>Side of a large key cap.</summary>
    public static int KeyCapLargeSize => D.Size.KeyCapLarge;

    /// <summary>Height of a badge.</summary>
    public static int BadgeHeight => D.Size.Badge;

    /// <summary>Height of a row of the settings.</summary>
    public static int SettingRowHeight => D.Size.SettingRow;

    /// <summary>Width of the building card.</summary>
    public static int BuildingCardWidth => D.Size.BuildingCard;

    /// <summary>A portrait.</summary>
    public static int Portrait => D.Size.Portrait;

    /// <summary>Highest window.</summary>
    public static int WindowMaxHeight => D.Window.MaxHeight;

    /// <summary>Space between a window and the screen edge.</summary>
    public static int WindowEdge => D.Window.Edge;

    /// <summary>Highest hub window (UI v2 wave 5).</summary>
    public static int HubMaxHeight => D.Window.HubMaxHeight;

    /// <summary>From this many rows a list builds only the visible ones.</summary>
    public static ThemeList List => D.List;

    /// <summary>The geometry of the menu screens (UI v2 wave 7).</summary>
    public static ThemeMenu Menu => D.Menu;

    /// <summary>The width of a window class.</summary>
    public static int WindowWidth(WindowClass size) => size switch
    {
        WindowClass.S => D.Window.S,
        WindowClass.M => D.Window.M,
        WindowClass.Hub => D.Window.Hub,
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
