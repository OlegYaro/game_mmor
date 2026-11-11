using System.Globalization;
using Core.Content;
using Core.Economy;
using Core.Sim;
using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// HUD (FR-UI-01): builds the <see cref="TopBar"/> across the top edge — on its left the clock strip (day and clock, season,
/// the speed buttons pause, ×1, ×2, ×4, and a "?" whose tooltip lists the keys; difficulty and seed are in the tooltip of
/// the date), in the middle the <see cref="ResourceBar"/> (food, gold and residents live there since 30.10.2026, not here),
/// on the right the <see cref="WindowButtons"/>. Under the bar on the left <see cref="AlertColumn"/> stacks the goals and the raid
/// block (bell and alarm) and follows the bar's height. All text comes from translation keys
/// (<c>locale/strings.csv</c>). F2 switches between Russian and English; the choice is saved. The clock is rebuilt only when
/// a shown value changed. In the battle mode (iteration 2, Б22) the HUD hides the city's bar and windows and brings them back after
/// the result (<see cref="EnterBattle"/>, <see cref="LeaveBattle"/>).
/// </summary>
public partial class Hud : Control
{
    private const int FramesPerRefresh = 6;

    private static readonly string[] _seasonKeys =
        ["ui.hud.season.spring", "ui.hud.season.summer", "ui.hud.season.autumn", "ui.hud.season.winter"];

    private static readonly GameSpeed[] _speeds = [GameSpeed.X1, GameSpeed.X2, GameSpeed.X4];

    private readonly Button[] _speedButtons = new Button[_speeds.Length + 1];
    // Iteration 2 (Б22): the city's windows and panels hidden by the battle mode, with how they were.
    private readonly List<(Node Node, bool Visible, ProcessModeEnum Mode)> _cityUi = [];
    private SimulationHost? _host;
    private Label _date = null!;
    private Label _season = null!;
    private Control _dateBox = null!;
    private string _shown = string.Empty;
    private int _frame;

    /// <summary>The column under the top bar where the goals and the raid block stack (filled by the owner).</summary>
    public VBoxContainer AlertColumn { get; private set; } = null!;

    /// <summary>The goals panel at the top of the alert column (wave 1a); null before <see cref="Bind"/>.</summary>
    public GoalPanel? Goals { get; private set; }

    /// <summary>The top bar (clock, resources, window buttons).</summary>
    public TopBar Bar { get; private set; } = null!;

    /// <summary>The resource strip in the middle of the top bar.</summary>
    public ResourceBar Resources => Bar.Resources;

    /// <summary>The window buttons on the right of the top bar.</summary>
    public WindowButtons Buttons => Bar.Buttons;

    /// <summary>The date line as shown (smoke tests read it).</summary>
    public string DateText => _date.Text;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var strip = new PanelContainer { ThemeTypeVariation = UiTheme.HudPanel, MouseFilter = MouseFilterEnum.Stop, Name = "Strip" };
        var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        strip.AddChild(top);

        var dateBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Stop, ThemeTypeVariation = UiTheme.TightColumn, Name = "Date" };
        _dateBox = dateBox;
        // The date in table figures (type.strong): the clock does not shake as the minutes change.
        _date = UiTheme.Label(string.Empty, UiTheme.Strong);
        _season = UiTheme.Label(string.Empty, UiTheme.Muted);
        dateBox.AddChild(_date);
        dateBox.AddChild(_season);
        top.AddChild(dateBox);
        top.AddChild(new VSeparator());

        var speeds = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow, Name = "Speeds" };
        for (int i = 0; i < _speedButtons.Length; i++)
        {
            int slot = i;
            var button = new Button
            {
                Name = i == 0 ? "Pause" : string.Create(CultureInfo.InvariantCulture, $"Speed{(int)_speeds[i - 1]}"),
                ToggleMode = true,
                FocusMode = FocusModeEnum.None,
                ThemeTypeVariation = UiTheme.TabButton,
                CustomMinimumSize = new Vector2(Tok.ButtonHeight + Tok.SpaceS, Tok.RowHeight),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                Text = i == 0 ? "||" : string.Create(CultureInfo.InvariantCulture, $"×{(int)_speeds[i - 1]}"),
                TooltipText = i == 0 ? "ui.hud.pause_tooltip" : "ui.hud.speed_tooltip",
            };
            button.Pressed += () => OnSpeed(slot);
            _speedButtons[i] = button;
            speeds.AddChild(button);
        }

        top.AddChild(speeds);
        // The key hints used to be a 900-pixel line under the strip; now they are the tooltip of "?".
        var hints = new Button
        {
            Text = "?",
            FocusMode = FocusModeEnum.None,
            ThemeTypeVariation = UiTheme.FlatButton,
            CustomMinimumSize = new Vector2(Tok.ButtonCompactHeight, Tok.RowHeight),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            TooltipText = "ui.hud.hints",
            Name = "Hints",
        };
        top.AddChild(hints);

        Bar = new TopBar();
        AddChild(Bar);
        Bar.Fill(strip, new ResourceBar(), new WindowButtons());

        AlertColumn = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Alerts" };
        AddChild(AlertColumn);
        Bar.Resized += PlaceAlerts;
        PlaceAlerts();
    }

    /// <summary>Connects the HUD and its top bar to the simulation it displays.</summary>
    public void Bind(SimulationHost host)
    {
        // Iteration 2 (wave 3b, 04_ui_design §B6 п. 7): the panel «Свой набег» is gone from the column; the «Войско» window and the target
        // card of the world map took its place.
        _host = host;
        Goals = GoalPanel.Attach(AlertColumn, host); // wave 1a: the goals panel heads the column
        Resources.Bind(host);
        _shown = string.Empty;
    }

    /// <summary>True between <see cref="EnterBattle"/> and <see cref="LeaveBattle"/>.</summary>
    public bool InBattle { get; private set; }

    /// <summary>
    /// The battle mode opens (iteration 2, Б22, 04_ui_design §B13 «Убрано в бою»): the top bar and the alert column hide (the battle's
    /// strip takes their place; the raid block keeps its toasts), and every one of <paramref name="cityUi"/> — the city's windows and
    /// panels — is remembered as it is, hidden and switched off, so its keys do not work either. Once only: a second call while in the
    /// battle changes nothing.
    /// </summary>
    public void EnterBattle(IEnumerable<Node> cityUi)
    {
        ArgumentNullException.ThrowIfNull(cityUi);
        if (InBattle)
        {
            return;
        }

        InBattle = true;
        Bar.Visible = false;
        AlertColumn.Visible = false;
        foreach (Node node in cityUi)
        {
            _cityUi.Add((node, node is CanvasItem item && item.Visible, node.ProcessMode));
            if (node is CanvasItem shown)
            {
                shown.Visible = false;
            }

            node.ProcessMode = ProcessModeEnum.Disabled;
        }
    }

    /// <summary>The battle mode ends: the top bar, the alerts and the remembered windows and panels come back as they were.</summary>
    public void LeaveBattle()
    {
        foreach ((Node node, bool visible, ProcessModeEnum mode) in _cityUi)
        {
            if (!IsInstanceValid(node))
            {
                continue;
            }

            node.ProcessMode = mode;
            if (node is CanvasItem item)
            {
                item.Visible = visible;
            }
        }

        _cityUi.Clear();
        InBattle = false;
        Bar.Visible = true;
        AlertColumn.Visible = true;
        _shown = string.Empty;
    }

    /// <summary>Bottom edge of the top bar and the alerts under it in the HUD's coordinates.</summary>
    public float Bottom => Math.Max(Bar.Bottom, AlertColumn.Position.Y + AlertColumn.Size.Y);

    // The alert column starts under the bar, whatever its height.
    private void PlaceAlerts() => AlertColumn.Position = new Vector2(UiTheme.SpaceL, Bar.Bottom + UiTheme.SpaceS);

    public override void _Process(double delta)
    {
        if (_host is not { IsRunning: true } || ++_frame % FramesPerRefresh != 0)
        {
            return;
        }

        Simulation sim = _host.Simulation;
        CalendarDate d = sim.Now;
        TickScheduler scheduler = _host.Scheduler;
        for (int i = 0; i < _speedButtons.Length; i++)
        {
            bool on = i == 0 ? scheduler.IsPaused : !scheduler.IsPaused && scheduler.Speed == _speeds[i - 1];
            _speedButtons[i].SetPressedNoSignal(on);
        }

        string season = d.Season < _seasonKeys.Length
            ? Tr(_seasonKeys[d.Season])
            : string.Create(CultureInfo.InvariantCulture, $"#{d.Season + 1}");
        bool cold = Seasons.IsCold(sim);
        string key = string.Create(CultureInfo.InvariantCulture, $"{d.Day}|{d.Hour}|{d.Minute}|{season}|{cold}|{TranslationServer.GetLocale()}");
        if (key == _shown)
        {
            return;
        }

        _shown = key;
        _date.Text = string.Create(CultureInfo.InvariantCulture, $"{Tr("ui.hud.day")} {d.Day + 1}   {d.Hour:D2}:{d.Minute:D2}");
        _season.Text = string.Create(CultureInfo.InvariantCulture, $"{season}, {Tr("ui.hud.day").ToLowerInvariant()} {d.DayOfSeason + 1}")
            + (cold ? " · " + Tr("ui.hud.cold") : string.Empty);
        _season.ThemeTypeVariation = cold ? UiTheme.BadText : Seasons.IsWinter(sim) ? UiTheme.WarnText : UiTheme.Muted;
        string difficulty = Tr("ui.difficulty." + DifficultyNames.ToName(sim.Difficulty));
        _dateBox.TooltipText = SeasonTooltip(sim) + "\n\n"
            + string.Create(CultureInfo.InvariantCulture, $"{Tr("ui.hud.difficulty")}: {difficulty}\n{Tr("ui.hud.seed")}: {sim.Seed}");
    }

    // Wave 3 (CON-012): what the season does, in words (true to the rules), and how far the winter is.
    private string SeasonTooltip(Simulation sim)
    {
        SeasonDef now = Seasons.Current(sim);
        var tip = new System.Text.StringBuilder();
        int left = Seasons.DaysLeft(sim);
        tip.Append(BuildingText.Format(this, "ui.hud.season.left", left));
        if (now.Winter)
        {
            DailyBalance balance = DailyBalance.Of(sim);
            tip.Append('\n').Append(BuildingText.Format(this, "ui.hud.winter.rules", balance.Firewood, now.SpoilPermille / 10,
                1000 * 100 / Math.Max(1, now.TravelPermille) - 100));
            if (Seasons.IsCold(sim))
            {
                tip.Append('\n').Append(Tr("ui.hud.winter.cold"));
            }
        }
        else
        {
            int toWinter = Seasons.DaysUntilWinter(sim);
            if (toWinter > 0)
            {
                DailyBalance balance = DailyBalance.Of(sim);
                tip.Append('\n').Append(BuildingText.Format(this, "ui.hud.winter.coming", toWinter, balance.Firewood * sim.Content.Time.DaysPerSeason,
                    FoodSupply.DailyNeed(sim) * sim.Content.Time.DaysPerSeason));
            }
        }

        return tip.ToString();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.F2 })
        {
            UserSettings.ToggleLanguage();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged)
        {
            _shown = string.Empty;
        }
    }

    private void OnSpeed(int slot)
    {
        if (_host is not { IsRunning: true })
        {
            return;
        }

        if (slot == 0)
        {
            _host.Scheduler.TogglePause();
        }
        else
        {
            _host.Scheduler.IsPaused = false;
            _host.Scheduler.TrySetSpeed(_speeds[slot - 1]);
        }

        _shown = string.Empty;
        _frame = FramesPerRefresh - 1;
    }
}
