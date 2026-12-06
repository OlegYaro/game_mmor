using System.Globalization;
using Core.Battle;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Battle;
using Game.Gameplay;
using Game.Sim;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Ui.Battle;

/// <summary>
/// The HUD of the battle mode (iteration 2, Б22, 04_ui_design §B13, 03_combat_design §17.2, §17.6), built of the Kit and shown instead of the
/// city's top bar. The battle strip on top: the kind and phase with its clock (before the fight the time until the raid arrives, at an assault's
/// approaches the time in the camp, in the fight the time since it began), the pace (pause, ×0,5, ×1, ×2 — ×4 comes with «Доверить командиру»),
/// the strength of both sides by the one formula as two bars and a word («перевес»), «Город: N» counting the city's news while the mode lasts
/// (its tooltip keeps the last ones), and in a defence «Ополчение: созвать N» with the price asked first, in a storm «Отступить» with its price
/// asked first (03 §17.2 «арьергард»), and «Доверить командиру» (UX-21: the whole battle to the commander and back). On the left the targets (the fortifications inside the theatre, how many are damaged and destroyed), the
/// deployment («В бой») or the approaches («Штурм!», «В город»), and the card of the second theatre (03 §17.2 «Два театра сразу»: «Орки идут
/// на город, будут через 2:40 — К обороне», or «Штурм: идёт, наших 18»). On the right the panel of the selected squad
/// (<see cref="SquadPanel"/>), at the bottom the squads strip (<see cref="BattleSquadBar"/>).
/// </summary>
public partial class BattleHud : Control
{
    /// <summary>Node name under the interface root.</summary>
    public const string NodeName = "BattleHud";

    private const int NewsKept = 6;

    private readonly List<string> _news = [];
    private SimulationHost? _host;
    private CommandMode? _mode;
    private BattleTheatre? _theatre;
    private StatusLine _phase = null!;
    private Segmented _speed = null!;
    private Label _ours = null!;
    private Bar _oursBar = null!;
    private Label _band = null!;
    private Label _theirs = null!;
    private Bar _theirsBar = null!;
    private Badge _cityNews = null!;
    private KitButton _militia = null!;
    private KitButton _retreat = null!;
    private StatusLine _forts = null!;
    private VBoxContainer _deploy = null!;
    private VBoxContainer _approach = null!;
    private VBoxContainer _other = null!;
    private StatusLine _otherLine = null!;
    private KitButton _toDefence = null!;
    private BattleQuestion _question = null!;
    private StatusLine _assembly = null!;
    private Bar _assemblyBar = null!;

    // UX-21: the combat event the fast run under the commander started after (DelegateRun.Stop reads the ones after it).
    private long _fastFrom;

    /// <summary>The player chose the pace (a button of the strip): the slow start ends.</summary>
    public event Action? PaceChosen;

    /// <summary>The player sent the mode back to the city in an assault's approaches («В город»).</summary>
    public event Action? LeaveRequested;

    /// <summary>The player gave the order of the storm or of the withdrawal (the slow start ends).</summary>
    public event Action? Ordered;

    /// <summary>The phase line as shown (smoke tests read it).</summary>
    public string PhaseText => _phase.Text;

    /// <summary>The line of the enemy as shown.</summary>
    public string TheirsText => _theirs.Text;

    /// <summary>The line of our side as shown.</summary>
    public string OursText => _ours.Text;

    /// <summary>The strength in words as shown («перевес»).</summary>
    public string BandText => _band.Text;

    /// <summary>How many news of the city came while the mode lasted.</summary>
    public int CityNews => _news.Count;

    /// <summary>True while the deployment's notice and «В бой» show.</summary>
    public bool DeployShown => _deploy.Visible;

    /// <summary>True while the approaches' notice, «Штурм!» and «В город» show.</summary>
    public bool ApproachShown => _approach.Visible;

    /// <summary>The card of the second theatre as shown (empty while there is none).</summary>
    public string OtherText => _other.Visible ? _otherLine.Text : string.Empty;

    /// <summary>The pace chosen on the strip (<see cref="DelegateRun.PaceOf"/>: <see cref="DelegateRun.FastPace"/> for the fast run).</summary>
    public int Pace => _speed.Selected;

    /// <summary>UX-21: why the last fast run under the commander stopped (<see cref="DelegateRun.Stop"/>), or null.</summary>
    public string? LastFastStop { get; private set; }

    /// <summary>UX-21: picks a pace as the player would (smoke tests: <see cref="DelegateRun.FastPace"/> for the fast run).</summary>
    public void PressPace(int pace) => _speed.Press(pace);

    /// <summary>The «В бой» button (smoke tests press it).</summary>
    public KitButton StartButton { get; private set; } = null!;

    /// <summary>The «Штурм!» button of the approaches.</summary>
    public KitButton StormButton { get; private set; } = null!;

    /// <summary>The «В город» button of the approaches.</summary>
    public KitButton LeaveButton { get; private set; } = null!;

    /// <summary>«Отступить» of the storm.</summary>
    public KitButton RetreatButton => _retreat;

    /// <summary>«Доверить командиру» / «Взять командование» (UX-21, Б23): the whole battle to the commander and back; R does the same.</summary>
    public KitButton DelegateButton { get; private set; } = null!;

    /// <summary>«К обороне» on the card of the second theatre.</summary>
    public KitButton DefenceButton => _toDefence;

    /// <summary>The squads strip at the bottom.</summary>
    public BattleSquadBar Squads { get; private set; } = null!;

    /// <summary>The panel of the selected squad on the right.</summary>
    public SquadPanel Chosen { get; private set; } = null!;

    /// <summary>The panel of the selected siege engine on the right, above the squad's (wave 4a).</summary>
    public EnginePanel Engine { get; private set; } = null!;

    /// <summary>The bar of the engines' set-up at an assault's approaches, shown while any engine must be set up (wave 4a).</summary>
    public Bar AssemblyBar => _assemblyBar;

    /// <summary>The question the HUD asks now (the price of the militia or of the retreat; Q15: a card over the field), or null; smoke tests answer it.</summary>
    public BattleQuestion? LastQuestion => _question is { Asking: true } ? _question : null;

    public override void _Ready()
    {
        Name = NodeName;
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var root = new VBoxContainer { Name = "Column", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.LooseColumn };
        root.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        root.OffsetLeft = Tok.SpaceL;
        root.OffsetTop = Tok.SpaceS;
        root.OffsetRight = -Tok.SpaceL;
        root.OffsetBottom = -Tok.SpaceS;
        AddChild(root);
        root.AddChild(Strip());

        var middle = new HBoxContainer { Name = "Middle", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        root.AddChild(middle);
        middle.AddChild(LeftColumn());
        var field = new Control { Name = "Field", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        middle.AddChild(field);
        _question = new BattleQuestion();
        field.AddChild(_question);
        var right = new VBoxContainer { Name = "Right", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkBegin, ThemeTypeVariation = UiTheme.TightColumn };
        middle.AddChild(right);
        Engine = new EnginePanel { SizeFlagsVertical = SizeFlags.ShrinkBegin, CustomMinimumSize = new Vector2(Tok.CardWidth, 0) };
        right.AddChild(Engine);
        Chosen = new SquadPanel { SizeFlagsVertical = SizeFlags.ShrinkBegin, CustomMinimumSize = new Vector2(Tok.CardWidth, 0) };
        right.AddChild(Chosen);

        var bottom = new HBoxContainer { Name = "Bottom", MouseFilter = MouseFilterEnum.Ignore };
        root.AddChild(bottom);
        Squads = new BattleSquadBar { SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        bottom.AddChild(Squads);
    }

    // The battle strip: phase and clock, pace, the sides, the city's news, the militia or the retreat.
    private KitPanel Strip()
    {
        var strip = new KitPanel("BattleStrip", PanelKind.Hud) { MouseFilter = MouseFilterEnum.Stop };
        var top = new HBoxContainer { Name = "Top", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        strip.AddChild(top);
        // Wide enough for «НАБЕГ · Расстановка 0:42» in both languages (the line cuts with an ellipsis otherwise).
        _phase = new StatusLine("BattlePhase") { CustomMinimumSize = new Vector2(Tok.WindowWidth(WindowClass.S) * 2 / 3, 0) };
        top.AddChild(_phase);
        top.AddChild(new VSeparator());
        // UX-21: the fifth pace, the fast run of a battle handed to the commander (DelegateRun), open only while it is delegated.
        _speed = new Segmented("BattleSpeed", ["||", "×½", "×1", "×2", DelegateRun.Label(GameRoot.BattleView.DelegateMaxSpeed)]) { TooltipText = "ui.battle.speed_tip" };
        _speed.SetDisabled(DelegateRun.FastPace, DelegateRun.ShutKey);
        _speed.Chosen += OnSpeed;
        top.AddChild(_speed);
        top.AddChild(new VSeparator());
        _ours = UiTheme.Label(string.Empty, UiTheme.Strong);
        _ours.Name = "Ours";
        top.AddChild(_ours);
        _oursBar = new Bar("OursBar", BarKind.Good) { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        top.AddChild(_oursBar);
        _band = UiTheme.Label(string.Empty, UiTheme.Strong);
        _band.Name = "Band";
        top.AddChild(_band);
        _theirs = UiTheme.Label(string.Empty, UiTheme.Strong);
        _theirs.Name = "Theirs";
        top.AddChild(_theirs);
        _theirsBar = new Bar("TheirsBar", BarKind.Bad) { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        top.AddChild(_theirsBar);
        _cityNews = new Badge("CityNews", BadgeKind.Count) { MouseFilter = MouseFilterEnum.Stop };
        top.AddChild(_cityNews);
        _militia = new KitButton("BattleMilitia", ButtonKind.Secondary) { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _militia.Pressed += PressMilitia;
        top.AddChild(_militia);
        _retreat = new KitButton("BattleRetreat", ButtonKind.Danger, "ui.battle.retreat") { SizeFlagsVertical = SizeFlags.ShrinkCenter, TooltipText = "ui.battle.retreat_tip" };
        _retreat.Pressed += PressRetreat;
        top.AddChild(_retreat);
        DelegateButton = new KitButton("BattleDelegate", ButtonKind.Secondary, "ui.battle2.delegate") { SizeFlagsVertical = SizeFlags.ShrinkCenter, TooltipText = "ui.battle2.delegate_tip" };
        DelegateButton.Pressed += PressDelegate;
        top.AddChild(DelegateButton);
        return strip;
    }

    // The targets, the deployment or the approaches, the second theatre.
    private VBoxContainer LeftColumn()
    {
        var left = new VBoxContainer { Name = "Left", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ShrinkBegin, ThemeTypeVariation = UiTheme.TightColumn };
        var targets = new KitPanel("BattleTargets", PanelKind.Hud) { MouseFilter = MouseFilterEnum.Stop };
        left.AddChild(targets);
        var targetColumn = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        targets.AddChild(targetColumn);
        targetColumn.AddChild(UiTheme.Label("ui.battle.targets", UiTheme.Strong));
        _forts = new StatusLine("BattleForts", wrap: true) { CustomMinimumSize = new Vector2(Tok.CardWidth, 0) };
        targetColumn.AddChild(_forts);

        _deploy = new VBoxContainer { Name = "Deploy", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, Visible = false };
        left.AddChild(_deploy);
        _deploy.AddChild(new Notice("DeployNotice", NoticeLevel.Important, Tr("ui.battle.deploy_notice")));
        // Q15 (audit BAT-02): «В бой» is the main button of the deployment, as wide as the card above it.
        StartButton = new KitButton("BattleStart", ButtonKind.Primary, "ui.battle.start") { SizeFlagsHorizontal = SizeFlags.Fill, CustomMinimumSize = new Vector2(Tok.CardWidth, Tok.ButtonHeight) };
        StartButton.Pressed += () =>
        {
            if (_host is { IsRunning: true } host)
            {
                host.Scheduler.IsPaused = false;
            }
        };
        _deploy.AddChild(StartButton);

        // Wave 3b (Б22 part 2): the approaches of an assault — the storm is the player's button, «В город» sends the mode back (Q4).
        _approach = new VBoxContainer { Name = "Approach", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, Visible = false };
        left.AddChild(_approach);
        _approach.AddChild(new Notice("ApproachNotice", NoticeLevel.Important, Tr("ui.battle.approach_notice")) { TooltipText = "ui.battle.approach_tip" });
        var approachRow = new HBoxContainer { Name = "Buttons", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        _approach.AddChild(approachRow);
        _assembly = new StatusLine("BattleAssembly") { TooltipText = "ui.battle.assembly_tip" };
        _approach.AddChild(_assembly);
        _assemblyBar = new Bar("BattleAssemblyBar", BarKind.Warn) { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _approach.AddChild(_assemblyBar);
        StormButton = new KitButton("BattleStorm", ButtonKind.Primary, "ui.campaign.storm") { TooltipText = "ui.campaign.storm.tip" };
        StormButton.Pressed += PressStorm;
        approachRow.AddChild(StormButton);
        LeaveButton = new KitButton("BattleLeave", ButtonKind.Ghost, "ui.battle.to_city") { TooltipText = "ui.battle.to_city_tip" };
        LeaveButton.Pressed += () => LeaveRequested?.Invoke();
        approachRow.AddChild(LeaveButton);
        approachRow.AddChild(StormButton.ReasonLine);

        _other = new VBoxContainer { Name = "Other", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, Visible = false };
        left.AddChild(_other);
        var otherPanel = new KitPanel("BattleOther", PanelKind.Alert) { MouseFilter = MouseFilterEnum.Stop };
        _other.AddChild(otherPanel);
        var otherColumn = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        otherPanel.AddChild(otherColumn);
        _otherLine = new StatusLine("BattleOtherLine", wrap: true) { CustomMinimumSize = new Vector2(Tok.CardWidth, 0) };
        otherColumn.AddChild(_otherLine);
        _toDefence = new KitButton("BattleToDefence", ButtonKind.Primary, "ui.battle.prepare") { SizeFlagsHorizontal = SizeFlags.ShrinkBegin, TooltipText = "ui.battle.prepare_tooltip" };
        _toDefence.Pressed += PressDefence;
        otherColumn.AddChild(_toDefence);
        return left;
    }

    /// <summary>Shows the HUD for the host's battle, connects the squads to the army control and starts counting the city's news.</summary>
    public void Open(SimulationHost host, CommandMode? mode = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        Close();
        _host = host;
        _mode = mode;
        _news.Clear();
        _cityNews.TooltipText = string.Empty;
        host.Toast += OnToast;
        if (mode is not null)
        {
            Squads.Bind(mode);
            Chosen.Bind(mode);
            Engine.Bind(mode);
        }

        Visible = true;
    }

    /// <summary>Hides the HUD and stops counting the news.</summary>
    public void Close()
    {
        if (_host is not null)
        {
            _host.Toast -= OnToast;
        }

        _question?.Drop();
        _host = null;
        _mode = null;
        _theatre = null;
        Visible = false;
    }

    public override void _ExitTree() => Close();

    /// <summary>Shows what <paramref name="theatre"/> is now (called by the mode a few times a second).</summary>
    public void Refresh(CoreSimulation sim, BattleTheatre theatre)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(theatre);
        if (sim.World is not { } world)
        {
            return;
        }

        _theatre = theatre;
        PartyRecord? record = world.Factions.Parties.FirstOrDefault(p => p.Id == theatre.Setup.Party);
        long arrive = record?.ArriveTick ?? sim.Tick;
        long minutes = BattleModeRules.ClockMinutes(theatre, sim.Tick, arrive, sim.Calendar.TicksPerDay);
        string clock = string.Create(CultureInfo.InvariantCulture, $"{minutes / 60}:{minutes % 60:D2}");
        bool fighting = theatre.Phase is BattlePhase.Fight or BattlePhase.Assault;
        _phase.Set(fighting ? StatusKind.Bad : StatusKind.Warn,
            Tr("ui.battle.kind." + BattleNames.Kinds[(int)theatre.Kind]) + " · " + Tr(BattleModeRules.PhaseKey(theatre.Phase)) + " " + clock);

        SimulationHost host = _host ?? throw new InvalidOperationException("The battle HUD is not open.");
        TickScheduler scheduler = host.Scheduler;
        // UX-21: the fast run under the commander stops on what the player must see (a new phase, a broken squad, the chief down...).
        if (DelegateRun.Stop(sim, theatre, scheduler.Speed, _fastFrom) is { } stop)
        {
            scheduler.TrySetSpeed(GameSpeed.X1);
            scheduler.IsPaused = stop != BattleDelegation.ClosedStop;
            LastFastStop = stop;
            _speed.TooltipText = Tr(DelegateRun.StopKeyPrefix + stop);
        }

        _speed.SetDisabled(DelegateRun.FastPace, DelegateRun.Allowed(theatre) ? null : Tr(DelegateRun.ShutKey));
        _speed.Select(DelegateRun.PaceOf(scheduler.IsPaused, scheduler.Speed, host.TimeScalePermille < SimulationHost.FullTimeScale));
        bool assault = theatre.Kind == BattleKind.Assault;
        RefreshSides(sim, theatre, record);
        _cityNews.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.city_news"), _news.Count);
        RefreshForts(world, theatre);

        _militia.Visible = !assault;
        if (!assault)
        {
            RefreshMilitia(sim, world);
        }

        _retreat.Visible = assault && theatre.Phase == BattlePhase.Assault;
        if (_retreat.Visible)
        {
            if (CampaignRules.WhyNotOrder(sim, CampaignRules.WithdrawOrder, -1) is { } refused)
            {
                _retreat.Disable(Tr("ui.campaign.refused." + refused));
            }
            else
            {
                _retreat.Enable();
            }
        }

        DelegateButton.Text = Tr(BattleDelegate.ButtonKey(theatre));
        _deploy.Visible = theatre.Kind == BattleKind.Defense && theatre.Phase == BattlePhase.Deploy && scheduler.IsPaused;
        _approach.Visible = assault && theatre.Phase == BattlePhase.Approach;
        if (_approach.Visible)
        {
            if (CampaignRules.WhyNotOrder(sim, CampaignRules.AssaultOrder, -1) is { } why)
            {
                StormButton.Disable(Tr("ui.campaign.refused." + why));
            }
            else
            {
                StormButton.Enable();
            }
        }

        RefreshOther(sim, world, theatre);
        Squads.Refresh(sim, theatre);
        Chosen.Refresh(sim, theatre);
        Engine.Refresh(sim);
        RefreshAssembly(sim, world, theatre);
    }

    // The set-up of the engines among the squads of the theatre: «Сборка машин: 1 из 2» with the mean progress, at the approaches of an assault.
    private void RefreshAssembly(CoreSimulation sim, GameWorld world, BattleTheatre theatre)
    {
        EngineAssembly assembly = EngineReadouts.AssemblyOf(EngineReadouts.Among(sim, BattleOrders.SquadsIn(world, theatre).SelectMany(s => s.Members)));
        bool shown = theatre.Kind == BattleKind.Assault && theatre.Phase == BattlePhase.Approach && assembly.Total > 0;
        _assembly.Visible = shown;
        if (!shown)
        {
            return;
        }

        _assembly.Set(assembly.Ready == assembly.Total ? StatusKind.Good : StatusKind.Warn,
            string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.assembly"), assembly.Ready, assembly.Total));
        _assemblyBar.Kind = assembly.Ready == assembly.Total ? BarKind.Good : BarKind.Warn;
        _assemblyBar.Set(assembly.ProgressPermille, 1000);
    }

    // The sides: a defence counts our losses and the raid's fighters still standing; an assault our fighters and the garrison; both the
    // strength by the one formula as two bars and a word.
    private void RefreshSides(CoreSimulation sim, BattleTheatre theatre, PartyRecord? record)
    {
        (long ours, long theirs) = BattleOrders.Sides(sim, theatre);
        long scale = Math.Max(1, Math.Max(ours, theirs));
        _oursBar.Set(ours, scale);
        _theirsBar.Set(theirs, scale);
        _band.Text = Tr("ui.campaign.band." + CampaignText.BandName(BattleOrders.BandOf(sim.Content, ours, theirs)));
        if (theatre.Kind == BattleKind.Assault)
        {
            int fighters = sim.World is { } world ? BattleOrders.SquadsIn(world, theatre).Sum(s => BattleOrders.Alive(sim, s)) : 0;
            _ours.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.ours_assault"), fighters, ours);
            _theirs.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.theirs_assault"), theirs);
            return;
        }

        BattlePartyView party = theatre.Party;
        // Before the raid enters the map its force is the messenger's count.
        int total = party.InitialCount > 0 ? party.InitialCount : record?.Composition.Sum(c => c.Count) ?? 0;
        int left = party.InitialCount > 0 ? BattleModeRules.AttackersLeft(party) : total;
        _ours.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.ours"), party.ResidentsLost);
        _theirs.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.theirs"), left, total);
    }

    private void RefreshForts(GameWorld world, BattleTheatre theatre)
    {
        int damaged = 0;
        int destroyed = 0;
        for (int i = 0; i < theatre.Setup.Fortifications.Count; i++)
        {
            Core.Entities.EntityId f = theatre.Setup.Fortifications[i];
            if (!world.Buildings.Has(f))
            {
                destroyed++;
            }
            else if (world.Durabilities.TryGet(f, out Core.Siege.Durability d) && d.Hp < theatre.FortificationHp[i])
            {
                damaged++;
            }
        }

        _forts.Set(destroyed > 0 ? StatusKind.Bad : damaged > 0 ? StatusKind.Warn : StatusKind.Good,
            string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.forts"), theatre.Setup.Fortifications.Count, damaged, destroyed));
    }

    // The second theatre (03 §17.2): a defence of the city in its threat while an assault is shown, with «К обороне»; an assault going on
    // while the city's defence is shown, with how many of ours fight there.
    private void RefreshOther(CoreSimulation sim, GameWorld world, BattleTheatre theatre)
    {
        BattleTheatre? other = BattleModeRules.Other(world, theatre);
        _other.Visible = other is not null;
        if (other is null)
        {
            return;
        }

        if (other.Kind == BattleKind.Defense)
        {
            PartyRecord? raid = world.Factions.Parties.FirstOrDefault(p => p.Id == other.Setup.Party);
            long minutes = BattleModeRules.ClockMinutes(other, sim.Tick, raid?.ArriveTick ?? sim.Tick, sim.Calendar.TicksPerDay);
            string faction = Tr("faction." + FactionIds.NameOf(sim.Content, other.Setup.AttackerFaction) + ".name");
            _otherLine.Set(StatusKind.Bad, string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.other.defence"), faction,
                string.Create(CultureInfo.InvariantCulture, $"{minutes / 60}:{minutes % 60:D2}")));
            _toDefence.Visible = other.Phase == BattlePhase.Threat;
            return;
        }

        string camp = Tr("faction." + FactionIds.NameOf(sim.Content, other.Setup.DefenderFaction) + ".name");
        int ours = BattleOrders.SquadsIn(world, other).Sum(s => BattleOrders.Alive(sim, s));
        _otherLine.Set(StatusKind.Info, string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.other.assault"), camp, Tr(BattleModeRules.PhaseKey(other.Phase)), ours));
        _toDefence.Visible = false;
    }

    // «Ополчение: созвать N» before the call (the price is asked), «распустить N» while it stands (at once), as in the raid block.
    private void RefreshMilitia(CoreSimulation sim, GameWorld world)
    {
        if (world.Combat.Militia is { } militia)
        {
            _militia.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.militia_dismiss"), militia.Members.Count);
            _militia.Enable();
            return;
        }

        MilitiaQuote quote = AlarmRules.QuoteMilitia(sim);
        _militia.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.militia_call"), quote.Count);
        if (quote.Refusal is null)
        {
            _militia.Enable();
        }
        else
        {
            _militia.Disable(Tr("ui.raid.militia_too_few"));
        }
    }

    /// <summary>Presses the militia button: a standing militia goes home at once; otherwise the question with the price opens.</summary>
    public void PressMilitia()
    {
        if (_host is not { IsRunning: true } host || host.Simulation.World is not { } world)
        {
            return;
        }

        if (world.Combat.Militia is not null)
        {
            host.Send(new CallMilitiaCommand(false));
            return;
        }

        MilitiaQuote quote = AlarmRules.QuoteMilitia(host.Simulation);
        if (quote.Refusal is not null)
        {
            return;
        }

        Ask(RaidPanel.PriceText(host.Simulation, quote, k => Tr(k)), Tr("ui.battle2.confirm.militia"), ButtonKind.Primary, () => _host?.Send(new CallMilitiaCommand(true)));
    }

    /// <summary>«Штурм!» of the approaches: the campaign's storm (<see cref="CampaignRules.AssaultOrder"/>); the pause of the approaches lifts.</summary>
    public void PressStorm()
    {
        if (_host is not { IsRunning: true } host || CampaignRules.WhyNotOrder(host.Simulation, CampaignRules.AssaultOrder, -1) is not null)
        {
            return;
        }

        host.Send(new CampaignOrderCommand(CampaignRules.AssaultOrder));
        host.Scheduler.IsPaused = false;
        Ordered?.Invoke();
    }

    /// <summary>
    /// «Отступить» of the storm (03 §17.2): asks first with its price — the rear guard in melee now and the morale every squad loses — then
    /// sounds the horn (<see cref="CampaignRules.WithdrawOrder"/>).
    /// </summary>
    public void PressRetreat()
    {
        if (_host is not { IsRunning: true } host || _theatre is not { } theatre || CampaignRules.WhyNotOrder(host.Simulation, CampaignRules.WithdrawOrder, -1) is not null)
        {
            return;
        }

        string price = string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.retreat_question"), BattleOrders.RearGuard(host.Simulation, theatre),
            host.Simulation.Content.Combat.SquadRules.RetreatMoralePenalty);
        Ask(price, Tr("ui.battle.retreat"), ButtonKind.Danger, () =>
        {
            _host?.Send(new CampaignOrderCommand(CampaignRules.WithdrawOrder));
            Ordered?.Invoke();
        });
    }

    /// <summary>«Доверить командиру» / «Взять командование»: the whole battle goes to the commander or comes back (UX-21, Б23).</summary>
    public void PressDelegate()
    {
        if (_host is not { IsRunning: true } host || _theatre is not { } theatre)
        {
            return;
        }

        if (_mode is not null)
        {
            _mode.ToggleBattleDelegation(theatre);
            return;
        }

        host.Send(BattleDelegate.Toggle(theatre));
    }

    /// <summary>«К обороне» on the card of the second theatre: the city's defence deploys now and the mode goes to it.</summary>
    public void PressDefence()
    {
        if (_host is { IsRunning: true } host)
        {
            host.Send(new PrepareBattleCommand());
        }
    }

    // Q15 (R4 П6): the question is a card of the Kit over the field, not the system dialog; the action is named on its button.
    private void Ask(string question, string yesText, ButtonKind yesKind, Action yes) => _question.Ask(question, yesText, yesKind, yes);

    private void OnSpeed(int index)
    {
        if (_host is not { IsRunning: true } host)
        {
            return;
        }

        PaceChosen?.Invoke();
        if (index == InputRules.BattlePause)
        {
            host.Scheduler.IsPaused = true;
            return;
        }

        _speed.TooltipText = Tr("ui.battle.speed_tip");
        if (index == DelegateRun.FastPace)
        {
            // UX-21: the fast run under the commander, watched from the newest combat event on (DelegateRun.Stop).
            if (!DelegateRun.Allowed(_theatre))
            {
                return;
            }

            _fastFrom = host.Simulation.World?.LastCombatEventSequence ?? 0;
            host.Scheduler.IsPaused = false;
            host.Scheduler.TrySetSpeed(DelegateRun.FastSpeed(GameRoot.BattleView.DelegateMaxSpeed));
            host.TimeScalePermille = SimulationHost.FullTimeScale;
            return;
        }

        (_, GameSpeed speed, bool half) = InputRules.BattlePace(index);
        host.Scheduler.IsPaused = false;
        host.Scheduler.TrySetSpeed(speed);
        host.TimeScalePermille = half ? SimulationHost.FullTimeScale / 2 : SimulationHost.FullTimeScale;
    }

    // A news of the city while the mode lasts: counted in «Город: N», the last ones kept in its tooltip.
    private void OnToast(string text)
    {
        _news.Add(Tr(text));
        _cityNews.TooltipText = Tr("ui.battle.city_news_tooltip") + "\n" + string.Join("\n", _news.TakeLast(NewsKept));
    }
}
