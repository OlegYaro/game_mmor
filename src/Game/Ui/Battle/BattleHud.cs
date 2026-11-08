using System.Globalization;
using Core.Battle;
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
/// The HUD of the battle mode for a defence (iteration 2, Б22 part 1, 04_ui_design §B13, 03_combat_design §17.6), built of the Kit and
/// shown instead of the city's top bar. The battle strip on top: the kind and phase with its clock (before the fight the time until the
/// raid arrives, in the fight the time since it began), the speed (pause, ×1, ×2 — ×4 comes with «Доверить командиру»), our losses and
/// their fighters still standing as a bar, «Город: N» counting the city's news while the mode lasts (its tooltip keeps the last ones),
/// and in a defence «Ополчение: созвать N» with the price asked first. On the left the targets: the fortifications inside the theatre,
/// how many are damaged and destroyed. In the deployment paused by <c>data/ui/battle.json autoPauseDeploy</c> a notice says so, with
/// «В бой» to go on. No squads as entities yet (wave 3b): the squads are the city's badges and selection, as before.
/// </summary>
public partial class BattleHud : Control
{
    /// <summary>Node name under the interface root.</summary>
    public const string NodeName = "BattleHud";

    private const int NewsKept = 6;

    private readonly List<string> _news = [];
    private SimulationHost? _host;
    private StatusLine _phase = null!;
    private Segmented _speed = null!;
    private Label _ours = null!;
    private Label _theirs = null!;
    private Bar _theirsBar = null!;
    private Badge _cityNews = null!;
    private KitButton _militia = null!;
    private StatusLine _forts = null!;
    private VBoxContainer _deploy = null!;
    private ConfirmationDialog? _question;

    /// <summary>The phase line as shown (smoke tests read it).</summary>
    public string PhaseText => _phase.Text;

    /// <summary>The line of the enemy still standing as shown.</summary>
    public string TheirsText => _theirs.Text;

    /// <summary>How many news of the city came while the mode lasted.</summary>
    public int CityNews => _news.Count;

    /// <summary>True while the deployment's notice and «В бой» show.</summary>
    public bool DeployShown => _deploy.Visible;

    /// <summary>The «В бой» button (smoke tests press it).</summary>
    public KitButton StartButton { get; private set; } = null!;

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
        AddChild(root);

        var strip = new KitPanel("BattleStrip", PanelKind.Hud) { MouseFilter = MouseFilterEnum.Stop };
        root.AddChild(strip);
        var top = new HBoxContainer { Name = "Top", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        strip.AddChild(top);
        // Wide enough for «НАБЕГ · Расстановка 0:42» in both languages (the line cuts with an ellipsis otherwise).
        _phase = new StatusLine("BattlePhase") { CustomMinimumSize = new Vector2(Tok.WindowWidth(WindowClass.S) * 2 / 3, 0) };
        top.AddChild(_phase);
        top.AddChild(new VSeparator());
        _speed = new Segmented("BattleSpeed", ["||", "×1", "×2"]);
        _speed.Chosen += OnSpeed;
        top.AddChild(_speed);
        top.AddChild(new VSeparator());
        _ours = UiTheme.Label(string.Empty, UiTheme.Strong);
        _ours.Name = "Ours";
        top.AddChild(_ours);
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

        var left = new VBoxContainer { Name = "Left", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ShrinkBegin, ThemeTypeVariation = UiTheme.TightColumn };
        root.AddChild(left);
        var targets = new KitPanel("BattleTargets", PanelKind.Hud) { MouseFilter = MouseFilterEnum.Stop };
        left.AddChild(targets);
        var targetColumn = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        targets.AddChild(targetColumn);
        targetColumn.AddChild(UiTheme.Label("ui.battle.targets", UiTheme.Heading));
        _forts = new StatusLine("BattleForts", wrap: true) { CustomMinimumSize = new Vector2(Tok.CardWidth, 0) };
        targetColumn.AddChild(_forts);

        _deploy = new VBoxContainer { Name = "Deploy", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, Visible = false };
        left.AddChild(_deploy);
        _deploy.AddChild(new Notice("DeployNotice", NoticeLevel.Important, Tr("ui.battle.deploy_notice")));
        StartButton = new KitButton("BattleStart", ButtonKind.Primary, "ui.battle.start") { SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        StartButton.Pressed += () =>
        {
            if (_host is { IsRunning: true } host)
            {
                host.Scheduler.IsPaused = false;
            }
        };
        _deploy.AddChild(StartButton);
    }

    /// <summary>Shows the HUD for the host's battle and starts counting the city's news.</summary>
    public void Open(SimulationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        Close();
        _host = host;
        _news.Clear();
        _cityNews.TooltipText = string.Empty;
        host.Toast += OnToast;
        Visible = true;
    }

    /// <summary>Hides the HUD and stops counting the news.</summary>
    public void Close()
    {
        if (_host is not null)
        {
            _host.Toast -= OnToast;
        }

        if (_question is not null && IsInstanceValid(_question))
        {
            _question.QueueFree();
        }

        _question = null;
        _host = null;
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

        Core.Factions.PartyRecord? record = world.Factions.Parties.FirstOrDefault(p => p.Id == theatre.Setup.Party);
        long arrive = record?.ArriveTick ?? sim.Tick;
        long minutes = BattleModeRules.ClockMinutes(theatre, sim.Tick, arrive, sim.Calendar.TicksPerDay);
        string clock = string.Create(CultureInfo.InvariantCulture, $"{minutes / 60}:{minutes % 60:D2}");
        _phase.Set(theatre.Phase == BattlePhase.Fight ? StatusKind.Bad : StatusKind.Warn,
            Tr("ui.battle.kind." + BattleNames.Kinds[(int)theatre.Kind]) + " · " + Tr(BattleModeRules.PhaseKey(theatre.Phase)) + " " + clock);

        TickScheduler scheduler = (_host ?? throw new InvalidOperationException("The battle HUD is not open.")).Scheduler;
        _speed.Select(scheduler.IsPaused ? 0 : scheduler.Speed == GameSpeed.X1 ? 1 : 2);

        BattlePartyView party = theatre.Party;
        // Before the raid enters the map its force is the messenger's count.
        int total = party.InitialCount > 0 ? party.InitialCount : record?.Composition.Sum(c => c.Count) ?? 0;
        int left = party.InitialCount > 0 ? BattleModeRules.AttackersLeft(party) : total;
        _ours.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.ours"), party.ResidentsLost);
        _theirs.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.theirs"), left, total);
        _theirsBar.Set(left, Math.Max(1, total));
        _cityNews.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.city_news"), _news.Count);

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

        RefreshMilitia(sim, world);
        _deploy.Visible = theatre.Phase == BattlePhase.Deploy && scheduler.IsPaused;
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

        if (_question is not null && IsInstanceValid(_question))
        {
            _question.QueueFree();
        }

        _question = UiKit.AskText(this, RaidPanel.PriceText(host.Simulation, quote, k => Tr(k)), () => _host?.Send(new CallMilitiaCommand(true)));
    }

    private void OnSpeed(int index)
    {
        if (_host is not { IsRunning: true } host)
        {
            return;
        }

        if (index == 0)
        {
            host.Scheduler.IsPaused = true;
            return;
        }

        host.Scheduler.IsPaused = false;
        host.Scheduler.TrySetSpeed(InputRules.BattleSpeeds[index - 1]);
    }

    // A news of the city while the mode lasts: counted in «Город: N», the last ones kept in its tooltip.
    private void OnToast(string text)
    {
        _news.Add(Tr(text));
        _cityNews.TooltipText = Tr("ui.battle.city_news_tooltip") + "\n" + string.Join("\n", _news.TakeLast(NewsKept));
    }
}
