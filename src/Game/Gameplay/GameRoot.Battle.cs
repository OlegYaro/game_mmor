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
    }

    // The first-raid hint of the phase the theatre is in (once per game, kept in user://hints.cfg); each phase asks once.
    private void ShowBattleHint(BattlePhase phase)
    {
        HintPhase? hint = phase switch
        {
            BattlePhase.Threat => HintPhase.Threat,
            BattlePhase.Deploy => HintPhase.Deploy,
            BattlePhase.Fight => HintPhase.Battle,
            BattlePhase.Result => HintPhase.Result,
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

        if (_battleTheatre is not { } theatre)
        {
            if (!host.IsTravelling && BattleModeRules.Shown(world) is { } shown)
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

        _battleRefresh -= delta;
        if (_battleRefresh <= 0)
        {
            _battleRefresh = BattleRefreshSeconds;
            _battleHud?.Refresh(sim, theatre);
            ShowBattleHint(theatre.Phase);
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
        if (theatre.Phase == BattlePhase.Deploy && BattleView.AutoPauseDeploy)
        {
            host.Scheduler.IsPaused = true;
        }

        _battleRefresh = 0;
        _battleHud?.Open(host);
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
        _battleResult.Open(sim, theatre, result);
        ShowBattleHint(BattlePhase.Result);
    }

    /// <summary>Ends the battle mode at once (the result card's buttons, its timer, a load): the city's input, windows and camera come back.</summary>
    public void LeaveBattle()
    {
        if (_battleTheatre is null && !InputState.BattleActive)
        {
            return;
        }

        _battleTheatre = null;
        _battleSim = null;
        _hintPhase = null;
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
            GetNode("Ui/Root/ResidentsWindow"), GetNode("Ui/Root/StorageWindow"), GetNode("Ui/Root/FactionsWindow"), GetNode("Ui/Root/TradeWindow"),
            GetNode("Ui/Root/HeroWindow"), GetNode("Ui/Root/ProductionWindow"), GetNode("Ui/Root/BuildMenu"), GetNode("Ui/Root/InspectorPanel"), BuildMode,
        ];
        if (Director?.Book is { } book)
        {
            nodes.Add(book);
        }

        foreach (Node? node in new Node?[] { _outpostFull, _playerInput, _residentPicker })
        {
            if (node is not null)
            {
                nodes.Add(node);
            }
        }

        return nodes;
    }

    // «Набег! Орки с направления: север»: the attacking faction and the side its raid enters from.
    private string IntroTitle(CoreSimulation sim, GameWorld world, BattleTheatre theatre)
    {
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

        return new BattleViewFile(12, 40, 0.6f, 0.4f, true, false, true, 0.5f, 4, 10f, 12_000);
    }
}
