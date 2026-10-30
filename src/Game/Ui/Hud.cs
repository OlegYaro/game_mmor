using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Residents;
using Core.Sim;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// HUD (FR-UI-01): the top-left strip with the day and clock, the season, the speed buttons (pause, ×1, ×2, ×4), the days of
/// food, the gold and the residents with their places, and a line of key hints; difficulty and seed are in the tooltip of the
/// date. Under the strip <see cref="AlertColumn"/> stacks the raid panels (bell and alarm, the player's own raid) without fixed
/// coordinates. All text comes from translation keys (<c>locale/strings.csv</c>). F2 switches between Russian and English;
/// the choice is saved. The strip is rebuilt only when a shown value changed.
/// </summary>
public partial class Hud : Control
{
    private const int FramesPerRefresh = 6;

    private static readonly string[] _seasonKeys =
        ["ui.hud.season.spring", "ui.hud.season.summer", "ui.hud.season.autumn", "ui.hud.season.winter"];

    private static readonly GameSpeed[] _speeds = [GameSpeed.X1, GameSpeed.X2, GameSpeed.X4];

    private readonly Button[] _speedButtons = new Button[_speeds.Length + 1];
    private SimulationHost? _host;
    private VBoxContainer _column = null!;
    private Label _date = null!;
    private Label _season = null!;
    private Label _food = null!;
    private Label _gold = null!;
    private Label _people = null!;
    private Label _hints = null!;
    private Control _dateBox = null!;
    private string _shown = string.Empty;
    private int _frame;

    /// <summary>The column under the HUD strip where the raid panels stack (filled by the owner and <see cref="PlayerRaidPanel"/>).</summary>
    public VBoxContainer AlertColumn { get; private set; } = null!;

    /// <summary>The date line as shown (smoke tests read it).</summary>
    public string DateText => _date.Text;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Position = new Vector2(UiTheme.SpaceL, 12) };
        AddChild(_column);

        var strip = new PanelContainer { ThemeTypeVariation = UiTheme.HudPanel, MouseFilter = MouseFilterEnum.Stop, Name = "Strip" };
        _column.AddChild(strip);
        var rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 2);
        strip.AddChild(rows);
        var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        top.AddThemeConstantOverride("separation", UiTheme.SpaceL);
        rows.AddChild(top);

        var dateBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Stop };
        dateBox.AddThemeConstantOverride("separation", 0);
        _dateBox = dateBox;
        _date = UiTheme.Label(string.Empty);
        _date.AddThemeFontSizeOverride("font_size", 20);
        _season = UiTheme.Label(string.Empty, UiTheme.Muted);
        dateBox.AddChild(_date);
        dateBox.AddChild(_season);
        top.AddChild(dateBox);
        top.AddChild(new VSeparator());

        var speeds = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        speeds.AddThemeConstantOverride("separation", 4);
        for (int i = 0; i < _speedButtons.Length; i++)
        {
            int slot = i;
            var button = new Button
            {
                ToggleMode = true,
                FocusMode = FocusModeEnum.None,
                ThemeTypeVariation = UiTheme.TabButton,
                CustomMinimumSize = new Vector2(48, 36),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                Text = i == 0 ? "||" : string.Create(CultureInfo.InvariantCulture, $"×{(int)_speeds[i - 1]}"),
                TooltipText = i == 0 ? "ui.hud.pause_tooltip" : "ui.hud.speed_tooltip",
            };
            button.Pressed += () => OnSpeed(slot);
            _speedButtons[i] = button;
            speeds.AddChild(button);
        }

        top.AddChild(speeds);
        top.AddChild(new VSeparator());
        _food = Stat(top, "ui.hud.food_tooltip");
        _gold = Stat(top, "ui.hud.gold_tooltip");
        _people = Stat(top, "ui.hud.people_tooltip");

        _hints = UiTheme.Label("ui.hud.hints", UiTheme.Muted);
        rows.AddChild(_hints);

        AlertColumn = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Alerts" };
        AlertColumn.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        _column.AddChild(AlertColumn);
    }

    /// <summary>Connects the HUD to the simulation it displays.</summary>
    public void Bind(SimulationHost host)
    {
        _host = PlayerRaidPanel.Attach(AlertColumn, host); // M4 C6: the player's own raid
        _shown = string.Empty;
    }

    /// <summary>Bottom edge of the HUD strip and its alerts in the HUD's coordinates.</summary>
    public float Bottom => _column.Position.Y + _column.Size.Y;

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
        long days = sim.World is null ? -1 : FoodSupply.DaysLeft(sim);
        int gold = sim.Content.TryGetId("gold", out DefId goldId) ? Construction.CountAvailable(sim, goldId) : 0;
        int residents = sim.World?.Residents.Count ?? 0;
        int places = sim.World is null ? 0 : CountPlaces(sim);
        string key = string.Create(CultureInfo.InvariantCulture, $"{d.Day}|{d.Hour}|{d.Minute}|{season}|{days}|{gold}|{residents}|{places}|{TranslationServer.GetLocale()}");
        if (key == _shown)
        {
            return;
        }

        _shown = key;
        _date.Text = string.Create(CultureInfo.InvariantCulture, $"{Tr("ui.hud.day")} {d.Day + 1}   {d.Hour:D2}:{d.Minute:D2}");
        _season.Text = string.Create(CultureInfo.InvariantCulture, $"{season}, {Tr("ui.hud.day").ToLowerInvariant()} {d.DayOfSeason + 1}");
        string difficulty = Tr("ui.difficulty." + DifficultyNames.ToName(sim.Difficulty));
        _dateBox.TooltipText = string.Create(CultureInfo.InvariantCulture, $"{Tr("ui.hud.difficulty")}: {difficulty}\n{Tr("ui.hud.seed")}: {sim.Seed}");
        _food.Text = days < 0 ? Tr("ui.hud.food_none") : BuildingText.Format(this, "ui.hud.food", days);
        // Nobody to feed (days < 0) is no emergency: neutral colour (correctness audit, quick fix 9).
        _food.ThemeTypeVariation = days == 0 ? UiTheme.BadText : days > 0 && days < 3 ? UiTheme.WarnText : string.Empty;
        _food.AddThemeFontSizeOverride("font_size", UiTheme.FontNormal);
        _gold.Text = BuildingText.Format(this, "ui.hud.gold", gold);
        _people.Text = BuildingText.Format(this, "ui.hud.people", residents, places);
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

    // Residents with a home plus the free places in houses.
    private static int CountPlaces(Simulation sim)
    {
        int housed = 0;
        foreach (Resident r in sim.World!.Residents.Values)
        {
            housed += r.Home != Core.Entities.EntityId.None ? 1 : 0;
        }

        return housed + Housing.TotalFreePlaces(sim);
    }

    private static Label Stat(HBoxContainer row, string tooltip)
    {
        var label = new Label { MouseFilter = MouseFilterEnum.Stop, TooltipText = tooltip, VerticalAlignment = VerticalAlignment.Center, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        row.AddChild(label);
        return label;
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
