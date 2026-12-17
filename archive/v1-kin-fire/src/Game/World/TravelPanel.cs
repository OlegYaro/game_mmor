using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Residents;
using Core.Sim;
using Core.Travel;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.World;

/// <summary>
/// The travel part of the big map (M5 slice C5, FR-WORLD-16, FR-UI-11): the target picked by a click, the time the trip would
/// take (or why it cannot start) before the player confirms, the companions to pick (the residents near the hero; those who
/// follow the hero are ticked at first, at most the travel data's number) and the buttons "В путь", "Камера сюда" and "Сбросить".
/// It decides nothing itself: the time and the refusal come from <see cref="TravelRules.Plan"/>, "В путь" sends
/// <see cref="TravelCommand"/>.
/// </summary>
public partial class TravelPanel : PanelContainer
{
    /// <summary>Width of the panel in pixels.</summary>
    public const float Width = 300f;

    private const double RefreshSeconds = 0.25;

    private readonly List<(EntityId Entity, CheckBox Box)> _rows = [];
    private Label _target = null!;
    private Label _status = null!;
    private Label _companionsTitle = null!;
    private VBoxContainer _companions = null!;
    private Button _go = null!;
    private Button _camera = null!;
    private Button _clear = null!;
    private Button _cancel = null!;
    private bool _focused;
    private double _sinceRefresh;
    private TravelPlan _plan;

    /// <summary>The window the panel belongs to.</summary>
    public MapWindow? Window { get; set; }

    /// <summary>The picked target tile, or (-1, -1).</summary>
    public (int X, int Y) Target { get; private set; } = (-1, -1);

    /// <summary>True while a target is picked.</summary>
    public bool HasTarget => Target.X >= 0;

    /// <summary>The shown time or refusal text (smoke tests).</summary>
    public string StatusText => _status?.Text ?? string.Empty;

    /// <summary>The plan the panel shows now.</summary>
    public TravelPlan Plan => _plan;

    /// <summary>The residents listed as possible companions, in list order.</summary>
    public IReadOnlyList<EntityId> Listed => [.. _rows.Select(r => r.Entity)];

    /// <summary>The ticked companions, in list order.</summary>
    public IReadOnlyList<EntityId> Picked => [.. _rows.Where(r => r.Box.ButtonPressed).Select(r => r.Entity)];

    /// <summary>The "В путь" button.</summary>
    public Button GoButton => _go;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(Width, 0);
        MouseFilter = MouseFilterEnum.Stop;
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        AddChild(column);
        column.AddChild(UiTheme.Label("ui.map.travel.title", UiTheme.Title));
        _target = UiTheme.Label("ui.map.travel.pick", UiTheme.Muted);
        _target.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_target);
        _status = UiTheme.Label(string.Empty);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_status);
        _companionsTitle = UiTheme.Label(string.Empty, UiTheme.Muted);
        column.AddChild(_companionsTitle);
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _companions = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(_companions);
        column.AddChild(scroll);
        var buttons = new HFlowContainer();
        buttons.AddThemeConstantOverride("h_separation", UiTheme.SpaceS);
        _go = new Button { Text = "ui.map.travel.go", ThemeTypeVariation = UiTheme.AccentButton, FocusMode = FocusModeEnum.None };
        _go.Pressed += Go;
        _camera = new Button { Text = "ui.map.travel.camera", FocusMode = FocusModeEnum.None };
        _camera.Pressed += () => Window?.CenterCameraOnTarget();
        _clear = new Button { Text = "ui.map.travel.clear", FocusMode = FocusModeEnum.None };
        _clear.Pressed += Clear;
        buttons.AddChild(_go);
        buttons.AddChild(_camera);
        buttons.AddChild(_clear);

        // Step 4 wave 4.9 (A3-17, UX-28): «Отменить» of the trip on the way (it was on the screen «В пути»).
        _cancel = new Button { Text = "ui.travel.cancel", FocusMode = FocusModeEnum.None, Visible = false };
        _cancel.Pressed += CancelTravel;
        buttons.AddChild(_cancel);
        column.AddChild(buttons);
        Show(null);
    }

    public override void _Process(double delta)
    {
        _sinceRefresh += delta;
        if (_sinceRefresh >= RefreshSeconds && (HasTarget || OnTheWay))
        {
            Refresh();
        }
    }

    /// <summary>True while the hero's party is on its way (the panel shows the trip's progress and «Отменить» in place of the plan).</summary>
    public bool OnTheWay => Window?.Simulation?.World?.Factions.Travel is not null;

    /// <summary>The «Отменить» button of the trip on the way (step 4 wave 4.9).</summary>
    public Button CancelButton => _cancel;

    private void CancelTravel()
    {
        if (OnTheWay)
        {
            Window?.Send(new TravelCancelCommand());
        }
    }

    /// <summary>
    /// Picks (<paramref name="x"/>, <paramref name="y"/>) as the target: lists the companions anew (followers of the hero ticked,
    /// up to the limit) and shows the time or the refusal.
    /// </summary>
    public void Pick(int x, int y)
    {
        Target = (x, y);
        FillCompanions();
        Refresh();
    }

    /// <summary>Forgets the target.</summary>
    public void Clear()
    {
        Target = (-1, -1);
        _plan = default;
        Show(null);
        Window?.Redraw();
    }

    /// <summary>Recomputes the plan of the picked target and companions and shows it.</summary>
    public void Refresh()
    {
        _sinceRefresh = 0;
        if (Window?.Simulation is { World: { } world } travelling && world.Factions.Travel is { } travel)
        {
            ShowTrip(travelling, travel);
            Window.Redraw();
            return;
        }

        _focused = false;
        _cancel.Visible = false;
        _go.Visible = true;
        _camera.Visible = true;
        _clear.Visible = true;
        if (Window?.Simulation is not { World: not null } sim || !HasTarget)
        {
            Show(null);
            return;
        }

        _plan = TravelRules.Plan(sim, Target.X, Target.Y, Picked);
        Show(sim);
        Window?.Redraw();
    }

    // Sends the travel. Step 4 wave 4.9 (A3-17, UX-28): the map stays open and shows the trip as a banner on its route; the time runs by the
    // speeds (×8 when the travel sets out) and every message stops it. No screen «В пути».
    private void Go()
    {
        Refresh();
        if (!HasTarget || !_plan.CanStart || Window is null)
        {
            return;
        }

        Window.Send(new TravelCommand(Target.X, Target.Y, new UnitSelection(Picked)));
        Window.Redraw();
    }

    // The trip on its way: the target, the share gone and the time left in place of the plan; «Отменить» only.
    private void ShowTrip(CoreSimulation sim, TravelRecord travel)
    {
        int size = sim.World!.Size;

        // The map shows the whole route when the trip sets out (once), so the banner is seen going.
        if (!_focused)
        {
            _focused = true;
            Window?.FocusOn([(travel.StartTile % size, travel.StartTile / size), (travel.TargetTile % size, travel.TargetTile / size)]);
        }

        long whole = Math.Max(1, travel.ArriveTick - travel.StartTick);
        long gone = Math.Clamp(sim.Tick - travel.StartTick, 0, whole);
        (long hours, long minutes) = GameTime(sim, whole - gone);
        _target.Text = BuildingText.Format(this, "ui.travel.target", travel.TargetTile % size, travel.TargetTile / size, travel.Members.Count - 1);
        _status.Text = BuildingText.Format(this, "ui.map.travel.on_way", gone * 100 / whole, hours, minutes);
        _status.ThemeTypeVariation = string.Empty;
        _companionsTitle.Visible = false;
        _companions.GetParent<Control>().Visible = false;
        _go.Visible = false;
        _camera.Visible = false;
        _clear.Visible = false;
        _cancel.Visible = true;
    }

    private void FillCompanions()
    {
        foreach ((_, CheckBox box) in _rows)
        {
            box.QueueFree();
        }

        _rows.Clear();
        if (Window?.Simulation is not { World: { } world } sim)
        {
            return;
        }

        IReadOnlyList<string> names = sim.Content.Names.Count > 0 ? sim.Content.Names[0].Names : [];
        foreach (NameListDef list in sim.Content.Names)
        {
            names = list.Id == "human_names" ? list.Names : names;
        }

        int ticked = 0;
        int limit = sim.Content.Travel.MaxCompanions;
        foreach (EntityId entity in TravelRules.Candidates(sim))
        {
            string name;
            string profession;
            if (world.Residents.TryGet(entity, out Resident resident))
            {
                name = resident.Name >= 0 && resident.Name < names.Count ? names[resident.Name] : entity.ToString();
                profession = Tr("profession." + sim.Content.Get(resident.Profession).Id + ".name");
            }
            else
            {
                // Wave 5b-1: a siege engine of the player travels with the hero too (07_critic_siege С30).
                name = Tr("unit." + sim.Content.Get(world.Combatants.Get(entity).Unit).Id + ".name");
                profession = Tr("ui.map.travel.engine");
            }

            bool follows = world.CombatOrders.TryGet(entity, out CombatOrder order) && order.Kind == CombatOrderKind.Follow;
            var box = new CheckBox { Text = $"{name} — {profession}", FocusMode = FocusModeEnum.None, ButtonPressed = follows && ticked < limit };
            ticked += box.ButtonPressed ? 1 : 0;
            box.Toggled += _ => Refresh();
            _companions.AddChild(box);
            _rows.Add((entity, box));
        }
    }

    private void Show(CoreSimulation? sim)
    {
        bool target = HasTarget && sim is not null;
        _target.Text = target ? BuildingText.Format(this, "ui.map.travel.target", Target.X, Target.Y) : Tr("ui.map.travel.pick");
        _companionsTitle.Visible = target;
        _companions.GetParent<Control>().Visible = target;
        _go.Disabled = !target || !_plan.CanStart;
        _camera.Disabled = !target;
        _clear.Disabled = !target;
        if (!target)
        {
            _status.Text = string.Empty;
            return;
        }

        int limit = sim!.Content.Travel.MaxCompanions;
        _companionsTitle.Text = _rows.Count == 0 ? Tr("ui.map.travel.none") : BuildingText.Format(this, "ui.map.travel.companions", Picked.Count, limit);
        if (_plan.CanStart)
        {
            (long hours, long minutes) = GameTime(sim, _plan.Ticks);
            _status.Text = BuildingText.Format(this, "ui.map.travel.eta", hours, minutes);
            _status.ThemeTypeVariation = string.Empty;
        }
        else
        {
            _status.Text = Tr("event.travel.refused." + TravelRefusals.NameOf(_plan.Refusal));
            _status.ThemeTypeVariation = UiTheme.Muted;
        }
    }

    /// <summary>Whole game hours and the minutes over them of <paramref name="ticks"/> (the calendar's day of 24 hours).</summary>
    public static (long Hours, long Minutes) GameTime(CoreSimulation sim, long ticks)
    {
        ArgumentNullException.ThrowIfNull(sim);
        long minutes = (ticks * 24 * 60) / Math.Max(1, sim.Calendar.TicksPerDay);
        return (minutes / 60, minutes % 60);
    }
}
