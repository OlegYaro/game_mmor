using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Sim;
using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The outcome of the party (wave 5b, plan §2.K, ADR 0027): when the arc «Летопись в трёх актах» is played through or the party is lost, the game pauses under a
/// parchment card — the title, what happened and on which day, and the party in numbers (residents, buildings, treasury, the chief's
/// title, level and fame, the orc camps burnt, the milestones, the mode, the setbacks). A victory offers «Continue» (the game goes on:
/// the land is the player's); a defeat offers loading a save, the main menu, or staying to look at the map. A loaded game that is
/// lost shows the card again; a won one does not (the player chose to continue). The card only reads Core.
/// </summary>
public partial class PartyOutcomePanel : Control
{
    /// <summary>Node name of the panel.</summary>
    public const string NodeName = "PartyOutcomePanel";

    private SimulationHost? _host;
    private Simulation? _seen;
    private long _lastChief;
    private bool _wasPaused;
    private Label _title = null!;
    private Label _body = null!;
    private Label _stats = null!;
    private Button _continue = null!;
    private Button _load = null!;
    private Button _menu = null!;
    private Button _watch = null!;

    /// <summary>The player asked to load a save (the pause menu's load page opens).</summary>
    public event Action? LoadRequested;

    /// <summary>The player asked for the main menu.</summary>
    public event Action? MenuRequested;

    /// <summary>True while the card is shown.</summary>
    public bool IsOpen => Visible;

    /// <summary>The outcome shown: <see cref="PartyRules.Victory"/> or <see cref="PartyRules.Defeat"/>; empty while hidden.</summary>
    public string Shown { get; private set; } = string.Empty;

    /// <summary>The card's title, for the smoke test.</summary>
    public string TitleText => _title.Text;

    /// <summary>The card's text, for the smoke test.</summary>
    public string BodyText => _body.Text;

    /// <summary>The card's numbers, for the smoke test.</summary>
    public string StatsText => _stats.Text;

    /// <summary>The «Continue» button (visible after a victory), for the smoke test.</summary>
    public Button ContinueButton => _continue;

    public override void _Ready()
    {
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); // in the tree already: the offsets must follow the screen, not keep a zero rect
        ProcessMode = ProcessModeEnum.Always;
        MouseFilter = MouseFilterEnum.Stop;
        var shade = new Panel { ThemeTypeVariation = UiTheme.ScrimPanel, MouseFilter = MouseFilterEnum.Stop };
        shade.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(shade);

        // A parchment card (04_ui_design: letters, the chronicle and the outcome stand on paper); the actions under the numbers:
        // one Primary — «Продолжить» after a victory, «Загрузить сохранение» after a defeat.
        var card = new KitPanel("OutcomeCard", PanelKind.Parchment);
        VBoxContainer column = UiKit.Column(12);
        column.CustomMinimumSize = new Vector2(Tok.WindowWidth(WindowClass.M) * 3 / 4, 0);
        _title = UiTheme.Label(string.Empty, UiTheme.PaperTitleText, HorizontalAlignment.Center);
        _title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_title);
        _body = UiTheme.Label(string.Empty, UiTheme.PaperText, HorizontalAlignment.Center);
        _body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_body);
        column.AddChild(new HSeparator());
        _stats = UiTheme.Label(string.Empty, UiTheme.PaperText);
        _stats.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_stats);
        column.AddChild(new HSeparator());
        _continue = new KitButton("OutcomeContinue", ButtonKind.Primary, "ui.outcome.continue") { TooltipText = "ui.outcome.continue_tip" };
        _continue.Pressed += Close;
        column.AddChild(_continue);
        _load = new KitButton("OutcomeLoad", ButtonKind.Primary, "ui.outcome.load");
        _load.Pressed += () =>
        {
            Close();
            LoadRequested?.Invoke();
        };
        column.AddChild(_load);
        _watch = new KitButton("OutcomeWatch", ButtonKind.Secondary, "ui.outcome.watch");
        _watch.Pressed += Close;
        column.AddChild(_watch);
        _menu = new KitButton("OutcomeMenu", ButtonKind.Secondary, "ui.outcome.menu");
        _menu.Pressed += () =>
        {
            Close();
            MenuRequested?.Invoke();
        };
        column.AddChild(_menu);
        card.AddChild(column);
        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        center.AddChild(card);
        AddChild(center);
    }

    /// <summary>Connects the card to the simulation it watches.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        _seen = null;
    }

    public override void _Process(double delta) => Refresh();

    /// <summary>One look at the simulation (smoke tests call it): a new game or a load, then the chief's new events.</summary>
    public void Refresh()
    {
        if (_host is not { IsRunning: true } host || host.Simulation.World is not { } world)
        {
            return;
        }

        Simulation sim = host.Simulation;
        if (!ReferenceEquals(sim, _seen))
        {
            _seen = sim;
            _lastChief = world.LastChiefEventSequence;
            if (Visible)
            {
                Close();
            }

            // A lost game stays lost after a load: the card comes back; a won one went on by the player's choice.
            if (world.Chief.Outcome == PartyRules.Defeat)
            {
                Open(sim, PartyRules.Defeat, string.Empty);
            }

            return;
        }

        foreach (ChiefEvent e in world.ChiefEvents)
        {
            if (e.Sequence <= _lastChief)
            {
                continue;
            }

            if (e.Kind == ChiefEventKind.Victory)
            {
                Open(sim, PartyRules.Victory, e.Name);
            }
            else if (e.Kind == ChiefEventKind.Defeat)
            {
                Open(sim, PartyRules.Defeat, e.Reason);
            }
        }

        _lastChief = world.LastChiefEventSequence;
    }

    /// <summary>Closes the card and gives the game back its pause state from before.</summary>
    public void Close()
    {
        if (!Visible)
        {
            return;
        }

        Visible = false;
        Shown = string.Empty;
        if (_host is not null)
        {
            _host.InputBlocked = false;
            _host.Scheduler.IsPaused = _wasPaused;
        }
    }

    // Shows the card of `outcome` (`detail`: the last act played, or why the party was lost; empty after a load).
    private void Open(Simulation sim, string outcome, string detail)
    {
        GameWorld world = sim.World!;
        ChiefState chief = world.Chief;
        long day = (Math.Max(0, chief.OutcomeTick) / sim.Calendar.TicksPerDay) + 1;
        IReadOnlyList<ArcStep> arc = PartyRules.Arc(sim);
        bool won = outcome == PartyRules.Victory;
        _title.Text = Tr(won ? "ui.outcome.victory.title" : "ui.outcome.defeat.title");
        string reason = detail is PartyRules.RuinReason or PartyRules.FallenReason or PartyRules.HeroReason ? detail : "other";
        _body.Text = won
            ? BuildingText.Format(this, "ui.outcome.victory.body", Tr("arc.title"), day)
            : BuildingText.Format(this, "ui.outcome.defeat." + reason, day);

        int buildings = 0;
        foreach (Building b in world.Buildings.Values)
        {
            buildings += b.Settlement == Building.PlayerSettlement ? 1 : 0;
        }

        string side = sim.Content.Chief.Arc.SelectMany(a => a.Milestones).FirstOrDefault(m => m.Side is not null)?.Side ?? "evil";
        _stats.Text = BuildingText.Format(this, "ui.outcome.stats", Construction.SettlementPopulation(sim), buildings, world.Treasury,
            Tr("title.ruler." + ChiefRules.Title(sim).Id), ChiefRules.Level(sim), chief.Fame, PartyRules.CampsDestroyed(sim, side),
            PartyRules.Camps(sim, side), chief.Milestone, arc.Count, Tr("party.mode." + PartyRules.Mode(sim).Id + ".name"), chief.Setbacks);
        _continue.Visible = won;
        _load.Visible = !won;
        _watch.Visible = !won;
        _menu.Visible = !won;
        Shown = outcome;
        if (!Visible && _host is not null)
        {
            _wasPaused = _host.Scheduler.IsPaused;
            _host.Scheduler.IsPaused = true;
            _host.InputBlocked = true;
        }

        Visible = true;
    }
}
