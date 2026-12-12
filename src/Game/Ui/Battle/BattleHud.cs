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
    private readonly TrainStripes _train = new();
    private Label _stretchers = null!;
    private Label _band = null!;
    private Label _stages = null!;
    private Label _theirs = null!;
    private Bar _theirsBar = null!;
    private Badge _cityNews = null!;
    private KitButton _militia = null!;
    private KitButton _retreat = null!;
    private KitButton _duel = null!;
    private StatusLine _chiefLine = null!;
    private StatusLine _forts = null!;
    private VBoxContainer _deploy = null!;
    private VBoxContainer _approach = null!;
    private VBoxContainer _other = null!;
    private StatusLine _otherLine = null!;
    private KitButton _toDefence = null!;
    private BattleQuestion _question = null!;
    private StatusLine _assembly = null!;
    private Bar _assemblyBar = null!;
    private StatusLine _siegeLine = null!;
    private HBoxContainer _siegeRow = null!;
    private readonly Dictionary<string, KitButton> _siegeButtons = new(StringComparer.Ordinal);
    private StatusLine _platformLine = null!;
    private HBoxContainer _platformRow = null!;
    private readonly Dictionary<string, KitButton> _platformButtons = new(StringComparer.Ordinal);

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

    /// <summary>Step 4, wave 4.14 (A3-33): «Поединок» of the storm of a stronghold whose chief stands in his hall.</summary>
    public KitButton DuelButton => _duel;

    /// <summary>Step 4, wave 4.14: the line of the stronghold's chief as shown («Вождь твердыни: 240 из 365 · сплотил гарнизон»).</summary>
    public string ChiefText => _chiefLine.Visible ? _chiefLine.Text : string.Empty;

    /// <summary>Step 4, wave 4.11 (A3-05): the line of the siege day as shown («День осады 1 из 7 · гарнизон 16, −5 % в сутки · мораль 800»).</summary>
    public string SiegeText => _siegeLine.Visible ? _siegeLine.Text : string.Empty;

    /// <summary>Step 4, wave 4.11: the buttons of «Приказ дня» by order (<c>bombard</c>, <c>blockade</c>, <c>mine</c>, <c>parley</c>).</summary>
    public IReadOnlyDictionary<string, KitButton> SiegeButtons => _siegeButtons;

    /// <summary>Step 4, wave 4.12 (A3-09): the line of the siege platform as shown («Площадка: Требушет — стадия 2 из 4, у места 4»).</summary>
    public string PlatformText => _platformLine.Visible ? _platformLine.Text : string.Empty;

    /// <summary>Step 4, wave 4.12: the buttons of «Площадка» by engine unit.</summary>
    public IReadOnlyDictionary<string, KitButton> PlatformButtons => _platformButtons;

    /// <summary>«Доверить командиру» / «Взять командование» (UX-21, Б23): the whole battle to the commander and back; R does the same.</summary>
    public KitButton DelegateButton { get; private set; } = null!;

    /// <summary>«К обороне» on the card of the second theatre.</summary>
    public KitButton DefenceButton => _toDefence;

    /// <summary>The squads strip at the bottom.</summary>
    public BattleSquadBar Squads { get; private set; } = null!;

    /// <summary>The card of the selected regiment on the right (wave 4.7: it took the squad panel's place).</summary>
    public SquadCard Chosen { get; private set; } = null!;

    /// <summary>The card of the selected siege engine on the right, in place of the regiment's (wave 4a; wave 4.7: with its «почему не работает»).</summary>
    public EnginePanel Engine { get; private set; } = null!;

    /// <summary>The group panel at the bottom: the orders, «Знак!» and the buttons of the battle (wave 4.7, UX-23).</summary>
    public BattleGroupPanel Group { get; private set; } = null!;

    /// <summary>
    /// The advisor of a paused battle (wave 4.7, A3-24): one or two lines of what holds the army up, from the engines' diagnoses and the
    /// regiments waiting for the sign; hidden while the battle runs.
    /// </summary>
    public WhyNotCard Advice { get; private set; } = null!;

    /// <summary>The lines the advisor shows now (smoke tests).</summary>
    public IReadOnlyList<AdviceLine> AdviceLines { get; private set; } = [];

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

        // Wave 4.7 (UX-23): four zones — the strip on top (phase, clock, pace, forces); the regiments on the left; the field; on the right the
        // card of the selected and the news; the group panel at the bottom with the big button («В бой», «Штурм!»).
        var middle = new HBoxContainer { Name = "Middle", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        root.AddChild(middle);
        Squads = new BattleSquadBar { SizeFlagsHorizontal = SizeFlags.ShrinkBegin, SizeFlagsVertical = SizeFlags.ShrinkBegin };
        middle.AddChild(Squads);
        var field = new Control { Name = "Field", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        middle.AddChild(field);
        _question = new BattleQuestion();
        field.AddChild(_question);
        middle.AddChild(RightColumn());

        var bottom = new HBoxContainer { Name = "Bottom", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.LooseRow };
        root.AddChild(bottom);
        bottom.AddChild(BigButtons());
        Group = new BattleGroupPanel { SizeFlagsHorizontal = SizeFlags.ShrinkBegin, SizeFlagsVertical = SizeFlags.ShrinkEnd };
        bottom.AddChild(Group);
        Group.Extra.AddChild(_militia);
        Group.Extra.AddChild(_retreat);
        Group.Extra.AddChild(_duel);
        Group.Extra.AddChild(DelegateButton);
    }

    // The right zone: the card of the selected (an engine's or a regiment's), the advisor of a pause, the news with the targets and the second theatre.
    private VBoxContainer RightColumn()
    {
        var right = new VBoxContainer { Name = "Right", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkBegin, ThemeTypeVariation = UiTheme.TightColumn };
        Engine = new EnginePanel { SizeFlagsVertical = SizeFlags.ShrinkBegin, CustomMinimumSize = new Vector2(Tok.CardWidth, 0) };
        right.AddChild(Engine);
        Chosen = new SquadCard { SizeFlagsVertical = SizeFlags.ShrinkBegin, CustomMinimumSize = new Vector2(Tok.CardWidth, 0) };
        right.AddChild(Chosen);
        Advice = new WhyNotCard("BattleAdvice", PanelKind.Hud) { SizeFlagsVertical = SizeFlags.ShrinkBegin, CustomMinimumSize = new Vector2(Tok.CardWidth, 0) };
        right.AddChild(Advice);
        right.AddChild(News());
        right.AddChild(OtherCard());
        return right;
    }

    // The battle strip: phase and clock, pace, the sides, the city's news, the militia or the retreat.
    private KitPanel Strip()
    {
        var strip = new KitPanel("BattleStrip", PanelKind.Hud) { MouseFilter = MouseFilterEnum.Stop };
        var rows = new VBoxContainer { Name = "Rows", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        strip.AddChild(rows);
        var top = new HBoxContainer { Name = "Top", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        rows.AddChild(top);

        // Step 4, wave 4.15 (A3-04): the campaign's stages under the strip in a storm (the goal of the stage now in its tooltip).
        _stages = UiTheme.Label(string.Empty, UiTheme.Strong);
        _stages.Name = "Stages";
        _stages.MouseFilter = MouseFilterEnum.Pass;
        _stages.Visible = false;
        rows.AddChild(_stages);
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
        top.AddChild(_train); // step 4, wave 4.10 (A3-19): the train's food and stock
        _stretchers = UiTheme.Label(string.Empty, UiTheme.Muted); // step 4, wave 4.17 (A3-29): the wounded in the wagons
        _stretchers.Name = "Stretchers";
        _stretchers.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _stretchers.TooltipText = "ui.battle.stretchers_tip";
        _stretchers.MouseFilter = MouseFilterEnum.Stop;
        _stretchers.Visible = false;
        top.AddChild(_stretchers);
        _band =UiTheme.Label(string.Empty, UiTheme.Strong);
        _band.Name = "Band";
        top.AddChild(_band);
        _theirs = UiTheme.Label(string.Empty, UiTheme.Strong);
        _theirs.Name = "Theirs";
        top.AddChild(_theirs);
        _theirsBar = new Bar("TheirsBar", BarKind.Bad) { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        top.AddChild(_theirsBar);
        // Wave 4.7 (UX-23): the city's news went to «Вести» on the right, the militia, the retreat and the commander to the group panel below.
        _cityNews = new Badge("CityNews", BadgeKind.Count) { MouseFilter = MouseFilterEnum.Stop };
        _militia = new KitButton("BattleMilitia", ButtonKind.Secondary) { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _militia.Pressed += PressMilitia;
        _retreat = new KitButton("BattleRetreat", ButtonKind.Danger, "ui.battle.retreat") { SizeFlagsVertical = SizeFlags.ShrinkCenter, TooltipText = "ui.battle.retreat_tip" };
        _retreat.Pressed += PressRetreat;
        _duel = new KitButton("BattleDuel", ButtonKind.Primary, "ui.chief_hall.duel") { SizeFlagsVertical = SizeFlags.ShrinkCenter, TooltipText = "ui.chief_hall.duel.tip", Visible = false };
        _duel.Pressed += PressDuel;
        DelegateButton = new KitButton("BattleDelegate", ButtonKind.Secondary, "ui.battle2.delegate") { SizeFlagsVertical = SizeFlags.ShrinkCenter, TooltipText = "ui.battle2.delegate_tip" };
        DelegateButton.Pressed += PressDelegate;
        return strip;
    }

    // «Вести» of the right zone: the targets (the fortifications inside the theatre) and the count of the city's news while the mode lasts.
    private KitPanel News()
    {
        var news = new KitPanel("BattleTargets", PanelKind.Hud) { MouseFilter = MouseFilterEnum.Stop, CustomMinimumSize = new Vector2(Tok.CardWidth, 0) };
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        news.AddChild(column);
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        column.AddChild(head);
        var title = UiTheme.Label("ui.battle.news", UiTheme.Strong);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(title);
        head.AddChild(_cityNews);
        column.AddChild(UiTheme.Label("ui.battle.targets", UiTheme.Muted));
        _forts = new StatusLine("BattleForts", wrap: true) { CustomMinimumSize = new Vector2(Tok.CardWidth - Tok.SpaceXl, 0) };
        column.AddChild(_forts);
        _chiefLine = new StatusLine("ChiefHallLine", wrap: true) { CustomMinimumSize = new Vector2(Tok.CardWidth - Tok.SpaceXl, 0), Visible = false };
        column.AddChild(_chiefLine);
        return news;
    }

    // The deployment's «В бой» and the approaches' «Штурм!»: the big button of the bottom zone.
    private VBoxContainer BigButtons()
    {
        var left = new VBoxContainer { Name = "Primary", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ShrinkBegin, SizeFlagsVertical = SizeFlags.ShrinkEnd, ThemeTypeVariation = UiTheme.TightColumn };
        _deploy = new VBoxContainer { Name = "Deploy", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, Visible = false };
        left.AddChild(_deploy);
        _deploy.AddChild(new Notice("DeployNotice", NoticeLevel.Important, Tr("ui.battle.deploy_notice")));
        // Q15 (audit BAT-02): «В бой» is the main button of the deployment, as wide as the card above it.
        StartButton = new KitButton("BattleStart", ButtonKind.Primary, "ui.battle.start") { SizeFlagsHorizontal = SizeFlags.Fill, CustomMinimumSize = new Vector2(Tok.CardWidth, Tok.ButtonHeight * 1.5f) };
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
        StormButton = new KitButton("BattleStorm", ButtonKind.Primary, "ui.campaign.storm") { TooltipText = "ui.campaign.storm.tip", CustomMinimumSize = new Vector2(Tok.CardWidth * 0.6f, Tok.ButtonHeight * 1.5f) };
        StormButton.Pressed += PressStorm;
        approachRow.AddChild(StormButton);
        LeaveButton = new KitButton("BattleLeave", ButtonKind.Ghost, "ui.battle.to_city") { TooltipText = "ui.battle.to_city_tip" };
        LeaveButton.Pressed += () => LeaveRequested?.Invoke();
        approachRow.AddChild(LeaveButton);
        approachRow.AddChild(StormButton.ReasonLine);

        // Step 4, wave 4.11 (A3-05): «Приказ дня» of the field camp — one click a siege day, the garrison's line above it.
        _siegeLine = new StatusLine("SiegeDayLine", wrap: true) { TooltipText = "ui.siege.line_tip", CustomMinimumSize = new Vector2(Tok.CardWidth, 0) };
        _approach.AddChild(_siegeLine);
        _siegeRow = new HBoxContainer { Name = "SiegeOrders", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        _approach.AddChild(_siegeRow);
        foreach (string order in SiegeDayRules.Names.Skip(1))
        {
            var button = new KitButton("Siege_" + order, ButtonKind.Secondary, "ui.siege.order." + order) { TooltipText = "ui.siege.order." + order + ".tip" };
            button.Pressed += () => PressSiegeOrder(order);
            _siegeButtons[order] = button;
            _siegeRow.AddChild(button);
        }

        // Step 4, wave 4.12 (A3-09): «Площадка» of the field camp — a button per engine of the siege platform, the works' line above them.
        _platformLine = new StatusLine("PlatformLine", wrap: true) { TooltipText = "ui.platform.line_tip", CustomMinimumSize = new Vector2(Tok.CardWidth, 0) };
        _approach.AddChild(_platformLine);
        _platformRow = new HBoxContainer { Name = "PlatformOrders", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        _approach.AddChild(_platformRow); // its buttons come with the content (RefreshPlatform)

        return left;
    }

    // The card of the second theatre (03 §17.2), under the news.
    private VBoxContainer OtherCard()
    {
        _other = new VBoxContainer { Name = "Other", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, Visible = false };
        var otherPanel = new KitPanel("BattleOther", PanelKind.Alert) { MouseFilter = MouseFilterEnum.Stop };
        _other.AddChild(otherPanel);
        var otherColumn = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        otherPanel.AddChild(otherColumn);
        _otherLine = new StatusLine("BattleOtherLine", wrap: true) { CustomMinimumSize = new Vector2(Tok.CardWidth, 0) };
        otherColumn.AddChild(_otherLine);
        _toDefence = new KitButton("BattleToDefence", ButtonKind.Primary, "ui.battle.prepare") { SizeFlagsHorizontal = SizeFlags.ShrinkBegin, TooltipText = "ui.battle.prepare_tooltip" };
        _toDefence.Pressed += PressDefence;
        otherColumn.AddChild(_toDefence);
        return _other;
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
            Group.Bind(mode);
            Engine.FixRequested -= OnFix;
            Engine.FixRequested += OnFix;
            Advice.FixPressed -= OnFix;
            Advice.FixPressed += OnFix;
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

        _speed.SetDisabled(DelegateRun.FastPace, DelegateRun.Allowed(theatre) || SiegeDayRun.Running(sim) ? null : Tr(DelegateRun.ShutKey));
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

        RefreshChiefHall(sim, record, assault && theatre.Phase == BattlePhase.Assault);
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

        RefreshSiege(sim);
        RefreshPlatform(sim);
        RefreshOther(sim, world, theatre);
        Squads.Refresh(sim, theatre);
        Engine.Refresh(sim);
        Chosen.Refresh(sim, theatre, Engine.Visible);
        Group.Refresh(sim, theatre);
        RefreshAdvice(sim, world, theatre, scheduler.IsPaused);
        RefreshAssembly(sim, world, theatre);
    }

    // Wave 4.7 (A3-24): on a pause the advisor lights one or two things that hold the army up — the first problem of an engine's diagnosis
    // (a catapult without stones or crew) and the regiments that wait for the sign.
    private void RefreshAdvice(CoreSimulation sim, GameWorld world, BattleTheatre theatre, bool paused)
    {
        if (!paused)
        {
            AdviceLines = [];
            Advice.Show(string.Empty, []);
            return;
        }

        IEnumerable<(string Subject, IReadOnlyList<Core.Sim.DiagnosisItem> Items)> engines = EngineReadouts
            .Among(sim, BattleOrders.SquadsIn(world, theatre).SelectMany(s => s.Members))
            .Select(e => ("unit." + e.Unit.Id + ".name", Core.Siege.Engines.EngineRules.Diagnose(sim, e.Entity)));
        AdviceLines = BattleAdvice.Pick(engines, _mode?.AwaitingCount ?? 0);
        // The card prints the conditions' words with who is stuck in front of them.
        Advice.Show(Tr("ui.advice.title"), [.. AdviceLines.Select(l => l.Item)], onlyProblems: false,
            [.. AdviceLines.Select(l => WhyText.Sign(l.Item.State) + " " + l.Text(k => Tr(k)))]);
    }

    // A fix link of a card: what the player can do about it here is said in a toast (the cards of the buildings do more themselves).
    private void OnFix(string fix) => _host?.ShowToast(Tr("ui.why.hint." + fix));

    // Step 4, wave 4.11 (A3-05): the siege day of the field camp — its line («День осады 1 из 7 · гарнизон 16, −5 % в сутки · мораль 800 ·
    // до утра 6 ч») and «Приказ дня»: the order given today is marked, the others say why not.
    private void RefreshSiege(CoreSimulation sim)
    {
        SiegeView? view = _approach.Visible ? SiegeDayRules.Of(sim) : null;
        _siegeLine.Visible = view is not null;
        _siegeRow.Visible = view is not null;
        if (view is null)
        {
            return;
        }

        long hours = view.TicksToNextDay * Core.Sim.Calendar.HoursPerDay / Math.Max(1, sim.Calendar.TicksPerDay);
        string order = view.Order == SiegeOrder.None ? Tr("ui.siege.no_order") : Tr("ui.siege.order." + SiegeDayRules.NameOf(view.Order));
        string text = string.Format(CultureInfo.InvariantCulture, Tr("ui.siege.line"), view.Day + 1, view.MaxDays, view.Garrison, view.Morale, order, hours,
            view.BlockadePermille / 10);
        if (view.Mine > 0)
        {
            text += string.Format(CultureInfo.InvariantCulture, Tr("ui.siege.mine"), view.Mine, view.MineDays);
        }

        _siegeLine.Set(view.Morale < 500 ? StatusKind.Good : StatusKind.Warn, text);
        foreach ((string name, KitButton button) in _siegeButtons)
        {
            if (CampaignRules.WhyNotOrder(sim, name, -1) is { } why)
            {
                button.Disable(Tr(why == SiegeDayRules.OrderedToday && SiegeDayRules.NameOf(view.Order) == name ? "ui.siege.today" : "ui.campaign.refused." + why));
            }
            else
            {
                button.Enable();
            }
        }
    }

    // Step 4, wave 4.12 (A3-09): a button of «Площадка» per engine of the siege platform (the data's), made once the content is known.
    private void MakePlatformButtons(CoreSimulation sim)
    {
        if (_platformButtons.Count > 0 || sim.Content.Siege.Platform is not { } platform)
        {
            return;
        }

        foreach (string unit in platform.Engines.Select(e => e.Unit))
        {
            var button = new KitButton("Platform_" + unit, ButtonKind.Secondary, "ui.platform.build." + unit) { TooltipText = "ui.platform.build." + unit + ".tip" };
            button.Pressed += () => PressPlatform(unit);
            _platformButtons[unit] = button;
            _platformRow.AddChild(button);
        }
    }

    // Step 4, wave 4.12 (A3-09): the platform of the field camp — its works' line («Площадка: требушет, стадия 2 из 4, строят 4») and a button per
    // engine; a button says why not when it cannot be built.
    private void RefreshPlatform(CoreSimulation sim)
    {
        MakePlatformButtons(sim);
        bool camp = _approach.Visible && sim.Content.Siege.Platform is not null && sim.World is { } world && CampaignRules.TryGet(world, out PartyRecord party)
            && party.Phase == CampaignPhase.Camp;
        IReadOnlyList<PlatformSiteView> sites = camp ? SiegePlatformRules.Sites(sim) : [];
        _platformRow.Visible = camp;
        _platformLine.Visible = camp && sites.Count > 0;
        if (!camp)
        {
            return;
        }

        if (sites.Count > 0)
        {
            string works = string.Join(", ", sites.Select(s => s.Built
                ? string.Format(CultureInfo.InvariantCulture, Tr("ui.platform.built"), Tr("unit." + s.Unit + ".name"))
                : string.Format(CultureInfo.InvariantCulture, Tr("ui.platform.work"), Tr("unit." + s.Unit + ".name"), s.Stage + 1, SiegePlatformRules.Stages, s.Builders)));
            _platformLine.Set(sites.All(s => s.Built) ? StatusKind.Good : StatusKind.Warn, Tr("ui.platform.title") + ": " + works);
        }

        foreach ((string unit, KitButton button) in _platformButtons)
        {
            if (SiegePlatformRules.WhyNot(sim, unit, SiegePlatformRules.SiteFor(sim, unit)) is { } why)
            {
                button.Disable(Tr("ui.platform.refused." + why));
            }
            else
            {
                button.Enable();
            }
        }
    }

    /// <summary>Step 4, wave 4.12 (A3-09): a button of «Площадка» — the engine is built on the site the card offers (<see cref="SiegePlatformRules.SiteFor"/>).</summary>
    public void PressPlatform(string unit)
    {
        if (_host is not { IsRunning: true } host)
        {
            return;
        }

        int site = SiegePlatformRules.SiteFor(host.Simulation, unit);
        if (SiegePlatformRules.WhyNot(host.Simulation, unit, site) is not null)
        {
            return;
        }

        host.Send(new BuildEngineCommand(Core.Entities.EntityId.None, unit, site));
        Ordered?.Invoke();
    }

    // Step 4, wave 4.14 (A3-33): the stronghold chief's line in «Вести» (his health, the rally, the flight, or his fate) and «Поединок» in the storm
    // while he stands in his hall (greyed out with the reason, the chance on it).
    private void RefreshChiefHall(CoreSimulation sim, PartyRecord? record, bool storm)
    {
        ChiefHallView? view = record is { } party && sim.World is { } world && StrategicSettlements.TryGet(world, party.Target, out SettlementRecord target)
            && ChiefHallRules.IsChiefLevel(sim.Content, target) ? ChiefHallRules.View(sim, party.Target) : null;
        _chiefLine.Visible = view is not null && (view.Value.Chief != Core.Entities.EntityId.None || view.Value.Fate != ChiefFate.None);
        _duel.Visible = storm && view is { } shown && shown.Chief != Core.Entities.EntityId.None && shown.Duel == ChiefDuel.None;
        if (view is not { } v)
        {
            return;
        }

        if (v.Fate != ChiefFate.None)
        {
            _chiefLine.Set(v.Fate == ChiefFate.Fled ? StatusKind.Warn : StatusKind.Good, Tr("ui.chief_hall.fate." + ChiefHallState.FateNames[(int)v.Fate]));
        }
        else if (v.Chief != Core.Entities.EntityId.None)
        {
            string tail = v.Fleeing ? Tr("ui.chief_hall.fleeing") : v.Rallied ? Tr("ui.chief_hall.rallied") : string.Empty;
            _chiefLine.Set(v.Fleeing ? StatusKind.Warn : StatusKind.Bad, string.Format(CultureInfo.InvariantCulture, Tr("ui.chief_hall.line"), v.Hp, v.MaxHp,
                tail.Length > 0 ? " " + tail : string.Empty));
        }

        if (!_duel.Visible)
        {
            return;
        }

        if (CampaignRules.WhyNotOrder(sim, ChiefHallRules.DuelOrder, -1) is { } refused)
        {
            _duel.Text = Tr("ui.chief_hall.duel");
            _duel.Disable(Tr("ui.campaign.refused." + refused));
        }
        else
        {
            _duel.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.chief_hall.duel.chance"), v.Chance / 10);
            _duel.Enable();
        }
    }

    /// <summary>Step 4, wave 4.14 (A3-33): «Поединок» — the player's chief calls the stronghold's out (the campaign's order <c>duel</c>).</summary>
    public void PressDuel()
    {
        if (_host is not { IsRunning: true } host || CampaignRules.WhyNotOrder(host.Simulation, ChiefHallRules.DuelOrder, -1) is not null)
        {
            return;
        }

        host.Send(new CampaignOrderCommand(ChiefHallRules.DuelOrder));
        Ordered?.Invoke();
    }

    /// <summary>
    /// Step 4, wave 4.11 (A3-05): a button of «Приказ дня» — the order of the siege day (<see cref="SiegeDayRules"/>); the day then runs at ×8
    /// (<see cref="SiegeDayRun"/>) until a sortie or its end.
    /// </summary>
    public void PressSiegeOrder(string order)
    {
        if (_host is not { IsRunning: true } host || CampaignRules.WhyNotOrder(host.Simulation, order, -1) is not null)
        {
            return;
        }

        host.Send(new CampaignOrderCommand(order));
        Ordered?.Invoke();
        if (string.Equals(order, "parley", StringComparison.Ordinal))
        {
            return; // the envoys come back at once
        }

        _fastFrom = host.Simulation.World?.LastCombatEventSequence ?? 0;
        host.Scheduler.IsPaused = false;
        host.Scheduler.TrySetSpeed(SiegeDayRun.Speed);
        host.TimeScalePermille = SimulationHost.FullTimeScale;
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
        _train.Set(theatre.Kind == BattleKind.Assault ? WagonRules.StripesOf(sim) : null, CampaignText.Stripes(sim, key => Tr(key)));
        int places = theatre.Kind == BattleKind.Assault && record is { } campaign ? Core.Army.WoundedRules.WagonPlaces(sim, campaign.Id) : 0;
        _stretchers.Visible = places > 0;
        if (places > 0)
        {
            _stretchers.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture, Tr("ui.battle.stretchers"), Core.Army.WoundedRules.InWagon(sim, record!.Id), places);
        }

        RefreshStages(sim, theatre);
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

    // Step 4, wave 4.15 (A3-04): the stages of the campaign storming, shown only in its storm.
    private void RefreshStages(CoreSimulation sim, BattleTheatre theatre)
    {
        bool shown = theatre.Kind == BattleKind.Assault && sim.World is { } world && CampaignRules.TryGet(world, out PartyRecord party) && party.Plan is not null;
        _stages.Visible = shown;
        if (!shown || !CampaignRules.TryGet(sim.World!, out PartyRecord campaign))
        {
            return;
        }

        Func<string, string> tr = key => Tr(key);
        string text = Tr("ui.stage.title") + ": " + CampaignText.StageStrip(sim, campaign.Target, campaign.Plan, tr);
        if (_stages.Text != text)
        {
            _stages.Text = text;
        }

        _stages.TooltipText = CampaignText.StageGoal(sim, campaign.Target, campaign.Plan, tr) + "\n\n" + Tr("ui.stage.tip");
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
            // Step 4, wave 4.3 (CUT-20): a small defence the storm keeps in the corner can be taken to with «К бою» until it is over.
            bool small = BattleModeRules.IsSmall(other);
            _toDefence.Visible = other.Phase == BattlePhase.Threat || (small && other.Phase is BattlePhase.Deploy or BattlePhase.Fight);
            string key = small ? "ui.battle.expand" : "ui.battle.prepare";
            if (_toDefence.Text != key)
            {
                _toDefence.Text = key;
                _toDefence.TooltipText = small ? "ui.battle.expand_tooltip" : "ui.battle.prepare_tooltip";
            }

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
    /// <remarks>Step 4, wave 4.3 (CUT-20): a small defence is expanded first (<see cref="DefenceExpandRequested"/>), so the mode goes to it.</remarks>
    public void PressDefence()
    {
        if (_host is not { IsRunning: true } host || host.Simulation.World is not { } world)
        {
            return;
        }

        if (BattleRules.CityTheatre(world) is { } city && BattleModeRules.IsSmall(city))
        {
            DefenceExpandRequested?.Invoke(city.Id);
        }

        if (BattleRules.CityTheatre(world) is { Phase: BattlePhase.Threat })
        {
            host.Send(new PrepareBattleCommand());
        }
    }

    /// <summary>Step 4, wave 4.3 (CUT-20): «К бою» on the card of a small defence — the id of its theatre (the game expands it).</summary>
    public event Action<int>? DefenceExpandRequested;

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
            bool siegeDay = SiegeDayRun.Running(host.Simulation); // step 4, wave 4.11: the day of an order runs at ×8
            if (!DelegateRun.Allowed(_theatre) && !siegeDay)
            {
                return;
            }

            _fastFrom = host.Simulation.World?.LastCombatEventSequence ?? 0;
            host.Scheduler.IsPaused = false;
            host.Scheduler.TrySetSpeed(siegeDay ? SiegeDayRun.Speed : DelegateRun.FastSpeed(GameRoot.BattleView.DelegateMaxSpeed));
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
