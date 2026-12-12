using System.Globalization;
using Core.Combat;
using Core.Entities;
using Game.Battle;
using Game.Gameplay;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Ui.Battle;

/// <summary>
/// The panel of the selected siege engine in the battle mode (wave 4a, 04_ui_design «машины в режиме боя», ADR 0035): its name and
/// strength, what it is doing (limbered, setting up, ready, reloading) as a bar with the share done, its target, and its crew against
/// the crew it needs. Read from Core through <see cref="EngineReadouts"/>; it gives no orders (the engine takes the squad panel's).
/// Hidden while no engine is selected.
/// </summary>
public partial class EnginePanel : KitPanel
{
    /// <summary>Node name under the battle HUD.</summary>
    public const string NodeName = "EnginePanel";

    private CommandMode? _mode;
    private Label _title = null!;
    private Bar _health = null!;
    private Label _state = null!;
    private Bar _progress = null!;
    private Label _target = null!;
    private StatusLine _crew = null!;
    private Label _range = null!;
    private WhyNotCard _why = null!;

    /// <summary>Step 4, wave 4.7 (UX-40): the card «почему не работает» of the engine, under its readouts.</summary>
    public WhyNotCard Why => _why;

    /// <summary>A fix link of the engine's card was pressed (the fix's key: <c>crew</c>, <c>stock</c>, <c>order</c>).</summary>
    public event Action<string>? FixRequested;

    /// <summary>A panel of the battle HUD.</summary>
    public EnginePanel()
        : base(NodeName, PanelKind.Hud)
    {
    }

    /// <summary>The title as shown («Катапульта · прочность 180/200»), or empty.</summary>
    public string TitleText => _title.Text;

    /// <summary>The state line as shown («собирается 40%»).</summary>
    public string StateText => _state.Text;

    /// <summary>The target line as shown.</summary>
    public string TargetText => _target.Text;

    /// <summary>The crew line as shown.</summary>
    public string CrewText => _crew.Text;

    public override void _Ready()
    {
        Name = NodeName;
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        var column = new VBoxContainer { Name = "Column", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        AddChild(column);
        column.AddChild(UiTheme.Label("ui.engine.panel", UiTheme.Muted));
        _title = UiTheme.Label(string.Empty, UiTheme.Strong);
        _title.Name = "Title";
        column.AddChild(_title);
        _health = new Bar("EngineHealth") { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddChild(_health);
        _state = UiTheme.Label(string.Empty, UiTheme.Muted);
        _state.Name = "State";
        column.AddChild(_state);
        _progress = new Bar("EngineProgress", BarKind.Warn) { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddChild(_progress);
        _target = UiTheme.Label(string.Empty, UiTheme.Muted);
        _target.Name = "Target";
        column.AddChild(_target);
        _crew = new StatusLine("EngineCrew", wrap: true) { CustomMinimumSize = new Vector2(Tok.CardWidth, 0) };
        column.AddChild(_crew);
        _range = UiTheme.Label(string.Empty, UiTheme.Muted);
        _range.Name = "Range";
        column.AddChild(_range);
        _why = new WhyNotCard("EngineWhy") { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _why.FixPressed += fix => FixRequested?.Invoke(fix);
        column.AddChild(_why);
    }

    /// <summary>Connects the panel to the army control whose selection it shows.</summary>
    public void Bind(CommandMode mode) => _mode = mode;

    /// <summary>Shows the first selected engine (called by the HUD a few times a second); hidden without one.</summary>
    public void Refresh(CoreSimulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        IReadOnlyList<EngineReadout> engines = _mode is null ? [] : EngineReadouts.Among(sim, _mode.Selected);
        Visible = engines.Count > 0;
        if (!Visible)
        {
            return;
        }

        EngineReadout e = engines[0];
        string more = engines.Count > 1 ? " +" + (engines.Count - 1).ToString(CultureInfo.InvariantCulture) : string.Empty;
        _title.Text = Tr("unit." + e.Unit.Id + ".name") + more + " · " + string.Format(CultureInfo.InvariantCulture, Tr("ui.engine.hp"), e.Hp, e.MaxHp);
        _health.Kind = e.Hp * 3 < e.MaxHp ? BarKind.Bad : e.Hp * 3 < e.MaxHp * 2 ? BarKind.Warn : BarKind.Good;
        _health.Set(e.Hp, e.MaxHp);
        int percent = e.ProgressPermille / 10;
        _state.Text = e.State switch
        {
            EngineState.Packed => Tr("ui.engine.state.packed"),
            EngineState.SettingUp => string.Format(CultureInfo.InvariantCulture, Tr("ui.engine.state.setting_up"), percent),
            EngineState.Reloading => string.Format(CultureInfo.InvariantCulture, Tr("ui.engine.state.reloading"), percent),
            _ => Tr(e.Shoots ? "ui.engine.state.ready" : "ui.engine.state.ready_melee"),
        };
        _progress.Visible = e.State is EngineState.SettingUp or EngineState.Reloading;
        _progress.Kind = e.State == EngineState.SettingUp ? BarKind.Neutral : BarKind.Warn;
        _progress.Set(e.ProgressPermille, 1000);
        _target.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.engine.target"), TargetName(sim, e.Target));
        _crew.Visible = e.CrewMin > 0;
        if (e.CrewMin > 0)
        {
            _crew.Set(e.ShortOfCrew ? StatusKind.Bad : StatusKind.Good, string.Format(CultureInfo.InvariantCulture, Tr("ui.engine.crew"), e.Crew, e.CrewMin));
            _crew.TooltipText = e.ShortOfCrew ? Tr("ui.engine.crew_missing") : string.Empty;
        }

        _range.Visible = e.Unit.MinRange > 0;
        _range.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.engine.min_range"), e.Unit.MinRange);
        _why.Show(Tr("ui.why.engine.title"), Core.Siege.Engines.EngineRules.Diagnose(sim, e.Entity));
    }

    /// <summary>What an engine's target is called: a fighter's unit, a building's name, or «Цели нет».</summary>
    public string TargetName(CoreSimulation sim, EntityId target)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (target == EntityId.None || sim.World is not { } world)
        {
            return Tr("ui.engine.no_target");
        }

        if (world.Combatants.TryGet(target, out Combatant c))
        {
            return Tr("unit." + sim.Content.Get(c.Unit).Id + ".name");
        }

        return world.Buildings.TryGet(target, out Core.Buildings.Building b)
            ? Tr("building." + Core.Buildings.Construction.DefOf(sim.Content, b).Id.Replace(':', '.') + ".name")
            : Tr("ui.engine.no_target");
    }
}
