using System.Globalization;
using Core.Battle;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Battle;
using Game.Sim;
using Game.Ui;
using Game.Ui.Battle;
using Game.Ui.Hints;
using Game.Ui.Kit;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// The battle mode of the running game (iteration 2, Б22 part 1, owner's decision 05.11.2026 OD-E01, 03_combat_design §17.2–§17.6,
/// 04_ui_design §B13): the mode follows the battle theatre of Core and changes only the input, the HUD and the camera.
/// </summary>
/// <remarks>
/// <para><b>Enter.</b> Once the city's defence reaches its deployment (by the time or by «К обороне») — also right after a load in the
/// middle of a battle — the input goes to <see cref="InputMode.Battle"/>; the build mode ends, the selected building and resident are
/// dropped, the HUD hides the city's bar, windows and panels and switches off the hero's, the residents' and the build mode's input
/// (<see cref="Hud.EnterBattle"/>); the camera keeps to the theatre's bounds, WASD pans it and it glides to the theatre's centre in
/// <c>data/ui/battle.json enterCameraSeconds</c>; ×4 drops to ×2; the deployment opens paused with <c>autoPauseDeploy</c>; the battle's
/// HUD shows and the intro plays <c>introSeconds</c>.</para>
/// <para><b>Leave.</b> When the theatre reaches its result (or leaves the list between two frames) the HUD gives way to the card
/// «Итог боя»; «В город», «Ответный поход» or <c>resultAutoCloseSeconds</c> end the mode at once: the input is the city's again, the
/// windows and panels come back as they were and the camera glides back to where it was. Without a result (a new game, a load) the mode
/// ends without the card.</para>
/// </remarks>
public partial class GameRoot
{
    private const double BattleRefreshSeconds = 0.1;

    private static BattleViewFile? _battleView;

    private BattleHud? _battleHud;
    private BattleIntro? _battleIntro;
    private BattleResultCard? _battleResult;
    private BattleTheatre? _battleTheatre;
    private CoreSimulation? _battleSim;
    private double _resultSeconds;
    private double _battleRefresh;
    private bool _wasdBeforeBattle;
    private HintBanner? _battleHints;
    private HintPhase? _hintPhase;
    private BattlePhase? _shownPhase;
    private bool _slowStart;
    private int _dismissedTheatre = BattleSetup.None;

    // Step 4, wave 4.3 (CUT-20): the small raids the player expanded with «К бою» (by seed, id and opening tick, so a load of the same raid keeps it
    // and another theatre or game never gets it), the small raid watched for its result while the city stays open, and that result for «Подробнее».
    private readonly SmallRaidExpansion _expansion = new();
    private readonly SmallRaidWatch _smallWatch = new();
    private (CoreSimulation Sim, BattleTheatre Theatre, BattleResult Result)? _smallResult;

    /// <summary>The battle mode's view data (<c>data/ui/battle.json</c>), read once.</summary>
    public static BattleViewFile BattleView => _battleView ??= LoadBattleView();

    /// <summary>The battle mode's HUD; null before <see cref="_Ready"/>.</summary>
    public BattleHud? BattleHud => _battleHud;

    /// <summary>The battle mode's intro; null before <see cref="_Ready"/>.</summary>
    public BattleIntro? BattleIntro => _battleIntro;

    /// <summary>The card «Итог боя»; null before <see cref="_Ready"/>.</summary>
    public BattleResultCard? BattleResult => _battleResult;

    /// <summary>The theatre the battle mode shows, or null in the city.</summary>
    public BattleTheatre? BattleTheatre => _battleTheatre;

    // The battle mode's HUD, intro and result card under the interface root: the card over the windows, under the pause menu.
    private void AddBattleUi(UiRoot ui, Node pauseMenu)
    {
        _battleHud = new BattleHud { Name = Ui.Battle.BattleHud.NodeName };
        ui.AddChild(_battleHud);
        _battleIntro = new BattleIntro { Name = Ui.Battle.BattleIntro.NodeName };
        ui.AddChild(_battleIntro);
        _battleResult = new BattleResultCard { Name = BattleResultCard.NodeName };
        ui.AddChild(_battleResult);
        ui.MoveChild(_battleResult, pauseMenu.GetIndex());
        _battleResult.CityRequested += LeaveBattle;
        _battleHints = new HintBanner { Name = "BattleHints" };
        ui.AddChild(_battleHints);
        ui.MoveChild(_battleHints, _battleResult.GetIndex());
        // Wave 3b (Б22 part 2): a pace chosen ends the slow start, an order too; «В город» of the approaches sends the mode back.
        _battleHud.PaceChosen += () => _slowStart = false;
        _battleHud.Ordered += EndSlowStart;
        _battleHud.LeaveRequested += LeaveToCity;
        _battleHud.DefenceExpandRequested += ExpandSmallRaid; // step 4, wave 4.3: «К бою» of a small defence on the storm's card
    }

    // The army control's side of the battle mode: the squad orders read the shown theatre; an order ends the slow start, a pace key too.
    private void BindBattleOrders(CommandMode mode)
    {
        mode.Theatre = () => _battleTheatre;
        mode.OrderSent -= EndSlowStart;
        mode.OrderSent += EndSlowStart;
        mode.PaceSet -= OnPaceKey;
        mode.PaceSet += OnPaceKey;
    }

    private void OnPaceKey() => _slowStart = false;

    // The first order of the fight (03 §17.3, data/ui/battle.json slowStart): the world runs at full time again.
    private void EndSlowStart()
    {
        if (_slowStart && _host is not null)
        {
            _slowStart = false;
            _host.TimeScalePermille = SimulationHost.FullTimeScale;
        }
    }

    /// <summary>
    /// «В город» of an assault's approaches (03 §17.15 Q4): the mode goes back to the city while the army waits in its camp; it opens again
    /// with the storm, or by «К войску» of the «Войско» window.
    /// </summary>
    public void LeaveToCity()
    {
        if (_battleTheatre is not { } theatre || !BattleModeRules.MayLeave(theatre))
        {
            return;
        }

        _dismissedTheatre = theatre.Id;
        if (_host is { IsRunning: true } host)
        {
            host.Scheduler.IsPaused = false;
        }

        LeaveBattle();
    }

    /// <summary>«К войску» of the «Войско» window: the assault sent back to the city opens the mode again.</summary>
    public void ResumeBattle() => _dismissedTheatre = BattleSetup.None;

    /// <summary>Step 4, wave 4.3 (CUT-20): the small theatre expanded with «К бою» in <paramref name="sim"/>, or <see cref="BattleSetup.None"/>.</summary>
    public int ExpandedTheatre(CoreSimulation? sim) => _expansion.Of(sim);

    /// <summary>
    /// «К бою» of a small raid (step 4, wave 4.3, CUT-20; smoke tests call it): the battle mode opens with it once it deploys (at once in its fight) —
    /// a switch of the game only, Core runs the same. It outlives a load of a save of the same game taken in that raid (<see cref="SmallRaidExpansion"/>).
    /// </summary>
    public void ExpandSmallRaid(int theatre)
    {
        if (_host is { IsRunning: true } host)
        {
            _expansion.Expand(host.Simulation, theatre);
        }
    }

    /// <summary>The small raid's result as one line, or null (smoke tests and the review shots read it).</summary>
    public BattleResult? SmallResult => _smallResult?.Result;

    /// <summary>«Подробнее» of a small raid's result (smoke tests call it): the card «Итог боя» opens over the city; «В город» closes it.</summary>
    public void OpenSmallResult()
    {
        if (_smallResult is not { } shown || _battleResult is null || _host is not { IsRunning: true } host || !ReferenceEquals(host.Simulation, shown.Sim))
        {
            return;
        }

        _resultSeconds = 0;
        _battleResult.Open(shown.Sim, shown.Theatre, shown.Result);
    }

    private void WireSmallRaid(RaidPanel panel)
    {
        panel.DetailsRequested -= OpenSmallResult;
        panel.DetailsRequested += OpenSmallResult;
        if (panel.IsNodeReady())
        {
            panel.BattleButton.ExpandedSource = () => ExpandedTheatre(_host?.Simulation);
            panel.BattleButton.ExpandRequested -= ExpandSmallRaid;
            panel.BattleButton.ExpandRequested += ExpandSmallRaid;
        }
    }

    // Step 4, wave 4.3 (CUT-20): the city's small defence the mode does not show is watched to its end; its result is told as one line in the raid
    // block with «Подробнее». An expanded one is the mode's, which shows its own card.
    private void WatchSmallRaid(CoreSimulation sim)
    {
        if (_smallWatch.Step(sim, _battleTheatre) is { } ended)
        {
            TellSmallResult(sim, ended.Theatre, ended.Result);
        }
    }

    private void TellSmallResult(CoreSimulation sim, BattleTheatre theatre, BattleResult result)
    {
        _smallResult = (sim, theatre, result);
        (string outcome, int ours, int theirs, int fled, int loads) = BattleModeRules.SmallSummary(theatre, result);
        _raidPanel?.ShowSmallResult(string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.small_result"), Tr(outcome), theirs, fled, ours, loads));
    }

    // The first-raid hint of the phase the theatre is in (once per game, kept in user://hints.cfg); each phase asks once. Wave 3b: the
    // assault's approaches and storm have their own (В16 for the storm).
    private void ShowBattleHint(BattlePhase phase, BattleKind kind)
    {
        HintPhase? hint = phase switch
        {
            BattlePhase.Threat => HintPhase.Threat,
            BattlePhase.Deploy => HintPhase.Deploy,
            BattlePhase.Fight => HintPhase.Battle,
            // Step 4 wave 4.1 (AX48 (б)): «посмотрите, куда ушли налётчики» only when they left a trail in the town to look at.
            BattlePhase.Result when kind == BattleKind.Defense && _host?.Simulation is { } sim && RaidTrailRules.HasTownTrail(sim) => HintPhase.Result,
            BattlePhase.Approach => HintPhase.Approach,
            BattlePhase.Assault => HintPhase.Storm,
            _ => null,
        };
        if (hint is { } value && value != _hintPhase)
        {
            _hintPhase = value;
            _battleHints?.ShowFor(value);
        }
    }

    /// <summary>
    /// One frame of the battle mode (from <c>_Process</c>; smoke tests call it after stepping the simulation): enters the mode when the
    /// city's defence deploys, refreshes the HUD, shows the result card, ends the mode after it.
    /// </summary>
    public void UpdateBattleMode(double delta)
    {
        if (_host is not { IsRunning: true } host || host.Simulation.World is not { } world)
        {
            LeaveBattle();
            return;
        }

        CoreSimulation sim = host.Simulation;
        if (_battleTheatre is not null && !ReferenceEquals(_battleSim, sim))
        {
            LeaveBattle(); // a load or a new game: its own theatre, if any, opens the mode again below
        }

        WatchSmallRaid(sim);
        int expanded = ExpandedTheatre(sim);
        if (_battleTheatre is not { } theatre)
        {
            // No guard for the hero's travel (step 4 wave 4.9 removed the screen «В пути», ADR 0043): Core never lets a shown theatre and a travel be at
            // once — the city's defence opens at the raid's warning, and the travel system stops the trip in that very tick (TravelRules.ThreatAtHome);
            // an assault needs the player's campaign, which a travel refuses and which refuses a travel.
            if (BattleModeRules.Shown(world, _dismissedTheatre, expanded) is { } shown)
            {
                EnterBattle(host, shown);
            }

            return;
        }

        if (_battleResult is { Visible: true })
        {
            _resultSeconds += delta;
            if (_resultSeconds >= BattleView.ResultAutoCloseSeconds)
            {
                LeaveBattle();
            }

            return;
        }

        if (BattleModeRules.Ended(world, theatre))
        {
            ShowBattleResult(sim, theatre);
            return;
        }

        // Two theatres (03 §17.2): the city's defence deployed while the assault was shown — the mode goes to the city; the assault's own
        // commander fights on, its card stays on top of the defence's HUD.
        if (theatre.Kind == BattleKind.Assault && BattleModeRules.Shown(world, _dismissedTheatre, expanded) is { Kind: BattleKind.Defense } defence)
        {
            LeaveBattle();
            EnterBattle(host, defence);
            return;
        }

        if (theatre.Phase != _shownPhase)
        {
            OnBattlePhase(host, theatre);
        }

        _battleRefresh -= delta;
        if (_battleRefresh <= 0)
        {
            _battleRefresh = BattleRefreshSeconds;
            _battleHud?.Refresh(sim, theatre);
        }
    }

    // The shown theatre entered a phase: its hint; the fight (a defence's battle, an assault's storm) starts at the slow start's pace until the
    // first order or pace the player gives (data/ui/battle.json slowStart, slowStartScale; the simulation never sees it).
    private void OnBattlePhase(SimulationHost host, BattleTheatre theatre)
    {
        _shownPhase = theatre.Phase;
        ShowBattleHint(theatre.Phase, theatre.Kind);
        if (theatre.Phase is BattlePhase.Fight or BattlePhase.Assault && BattleView.SlowStart && host.TimeScalePermille == SimulationHost.FullTimeScale)
        {
            _slowStart = true;
            host.TimeScalePermille = (int)(BattleView.SlowStartScale * SimulationHost.FullTimeScale);
        }
        else if (theatre.Phase == BattlePhase.Withdraw)
        {
            EndSlowStart();
        }
    }

    private void EnterBattle(SimulationHost host, BattleTheatre theatre)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        _battleTheatre = theatre;
        _battleSim = sim;
        if (_minimapView is { IsExpanded: true } map)
        {
            map.ToggleExpanded();
        }

        InputState.Mode = InputMode.Battle;
        BuildMode.Cancel();
        Selection.Clear();
        ResidentSelection.Clear();
        Hud.EnterBattle(CityUi());
        if (_worldView is not null)
        {
            WorldCamera camera = _worldView.Camera;
            _wasdBeforeBattle = camera.WasdPanEnabled;
            camera.WasdPanEnabled = true;
            camera.Release();
            camera.EnterTheatre(BattleModeRules.CameraBounds(theatre.Setup, world.Size, BattleView.MarginTiles, BattleView.MinBoundsTiles), BattleView.EnterCameraSeconds);
        }

        host.Scheduler.TrySetSpeed(InputRules.Cap(host.Scheduler.Speed, InputRules.BattleSpeeds));
        // The deployment of a defence and the approaches of an assault open paused (03 §4.5, §17.2: «автопауза расстановки», a setting).
        if (theatre.Phase is BattlePhase.Deploy or BattlePhase.Approach && BattleView.AutoPauseDeploy)
        {
            host.Scheduler.IsPaused = true;
        }

        _battleRefresh = 0;
        _shownPhase = null;
        _battleHud?.Open(host, _commandMode);
        OnBattlePhase(host, theatre);
        _battleHud?.Refresh(sim, theatre);
        _battleIntro?.Play(IntroTitle(sim, world, theatre), theatre.Phase, BattleView.IntroSeconds);
    }

    // The card «Итог боя» in place of the HUD; without a result (it never closed by itself) the mode ends at once.
    private void ShowBattleResult(CoreSimulation sim, BattleTheatre theatre)
    {
        if (BattleRules.ResultOf(sim, theatre) is not { } result || _battleResult is null)
        {
            LeaveBattle();
            return;
        }

        _battleHud?.Close();
        _battleIntro?.Skip();
        _resultSeconds = 0;
        EndSlowStart();
        _battleResult.Open(sim, theatre, result);
        ShowBattleHint(BattlePhase.Result, theatre.Kind);
    }

    /// <summary>Ends the battle mode at once (the result card's buttons, its timer, a load): the city's input, windows and camera come back.</summary>
    public void LeaveBattle()
    {
        if (_battleTheatre is null && !InputState.BattleActive)
        {
            // Step 4, wave 4.3: the card of a small raid opened by «Подробнее» over the city closes with «В город».
            if (_battleResult is { Visible: true })
            {
                _battleResult.Visible = false;
            }

            return;
        }

        _battleTheatre = null;
        _battleSim = null;
        _hintPhase = null;
        _shownPhase = null;
        _slowStart = false;
        if (_host is not null)
        {
            _host.TimeScalePermille = SimulationHost.FullTimeScale;
        }
        _battleHints?.Clear();
        _battleHud?.Close();
        _battleIntro?.Skip();
        if (_battleResult is not null)
        {
            _battleResult.Visible = false;
        }

        if (InputState.Mode == InputMode.Battle)
        {
            InputState.Mode = InputMode.Hero;
        }

        Hud.LeaveBattle();
        if (_worldView is not null)
        {
            _worldView.Camera.WasdPanEnabled = _wasdBeforeBattle;
            _worldView.Camera.LeaveTheatre(BattleView.EnterCameraSeconds);
        }
    }

    // The city's windows and panels and the input that belongs to the city (the hero, the residents' cards, the build mode): hidden and
    // switched off while the battle mode lasts (03_combat_design §17.3 «Что в бою закрыто»).
    private List<Node> CityUi()
    {
        List<Node> nodes =
        [
            GetNode("Ui/Root/ResidentsWindow"), GetNode("Ui/Root/StorageWindow"),
            GetNode("Ui/Root/HeroWindow"), GetNode("Ui/Root/AssignmentsPanel"), GetNode("Ui/Root/BuildMenu"), GetNode("Ui/Root/InspectorPanel"), BuildMode,
        ];
        // Wave 3b: the city's squad badges and selection line give way to the battle's strip and squad panel; «Войско» is the city's window.
        foreach (Node? node in new Node?[] { _playerInput, _residentPicker, _selectionBar, _squadStrip, _army, _factions, _hubKeys })
        {
            if (node is not null)
            {
                nodes.Add(node);
            }
        }

        return nodes;
    }

    // «Набег! Орки с направления: север»: the attacking faction and the side its raid enters from; «Штурм! Лагерь: орки» for an assault.
    private string IntroTitle(CoreSimulation sim, GameWorld world, BattleTheatre theatre)
    {
        if (theatre.Kind == BattleKind.Assault)
        {
            return string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.intro_assault"), Tr("faction." + FactionIds.NameOf(sim.Content, theatre.Setup.DefenderFaction) + ".name"));
        }

        string faction = Tr("faction." + FactionIds.NameOf(sim.Content, theatre.Setup.AttackerFaction) + ".name");
        string side = Tr(BattleModeRules.DirectionKey(RaidParty.DirectionFromCenter(sim, world, theatre.Setup.EntryTile)));
        return string.Format(CultureInfo.InvariantCulture, Tr("ui.battle.intro"), faction, side);
    }

    private static BattleViewFile LoadBattleView()
    {
        string path = $"{GodotContentSource.ResolveDataRoot()}/{BattleViewFile.Folder}/{BattleViewFile.FileName}";
        string text = Godot.FileAccess.GetFileAsString(path);
        try
        {
            if (text.Length > 0)
            {
                return BattleViewFile.Parse(text);
            }

            GD.PushError($"Battle mode: cannot read {path}; the mode runs on its design numbers.");
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException)
        {
            GD.PushError($"Battle mode: {path} is invalid ({e.Message}); the mode runs on its design numbers.");
        }

        return new BattleViewFile(12, 40, 0.6f, 0.4f, true, false, true, 0.5f, 4, 10f, 12_000, 600, 300, 2f);
    }
}
