using Core.Battle;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Battle;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Game.Ui.Battle;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// Iteration 2 smoke of the battle mode for a defence (Б22 part 1, 03_combat_design §17.2–§17.6, 04_ui_design §B13): on a 512² map a
/// campfire, three guards and six farmers; the console forces an orc raid. In its threat the game stays in the city and «К обороне»
/// shows; pressed, the deployment opens the battle mode — the input is the battle's, the storage window that was open is hidden and
/// switched off with the city's bar, the intro names the raid, the HUD shows the deployment paused, the camera keeps to the theatre.
/// The keys of the city do not work there (T, B and C through the viewport; R and G of the army control), the battle's do (H holds,
/// Esc drops the selection, Tab the field view). Every raider killed, the card «Итог боя» shows; «В город» brings the city back at
/// once (the mode, the window, the bar, the camera), and T opens the trade again. Returns null when everything passed, otherwise the
/// reason.
/// </summary>
public static class BattleModeSmoke
{
    private const int MapSize = 512;
    private const string Folder = "user://smoke_battle_mode";

    // Long enough for the HUD's own refresh (0.1 s).
    private const double BattleRefresh = 0.2;

    /// <summary>Runs the checks with nodes parented under <paramref name="owner"/> (freed before returning).</summary>
    public static string? Check(Node owner, ulong seed)
    {
        string dir = ProjectSettings.GlobalizePath(Folder);
        if (System.IO.Directory.Exists(dir))
        {
            System.IO.Directory.Delete(dir, recursive: true);
        }

        var host = new SimulationHost();
        owner.AddChild(host);
        host.SetProcess(false);
        host.SetProcessUnhandledInput(false);
        GameRoot? root = null;
        try
        {
            if (!host.Initialize(dir))
            {
                return "battle mode: host did not initialize";
            }

            string? startError = host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal));
            if (startError is not null)
            {
                return "battle mode: new game did not start " + startError;
            }

            root = GD.Load<PackedScene>("res://Gameplay/GameRoot.tscn").Instantiate<GameRoot>();
            owner.AddChild(root);
            root.Bind(host);
            return Run(host, root);
        }
        finally
        {
            root?.QueueFree();
            host.QueueFree();
            if (System.IO.Directory.Exists(dir))
            {
                System.IO.Directory.Delete(dir, recursive: true);
            }
        }
    }

    private static string? Run(SimulationHost host, GameRoot root)
    {
        if (root.CommandMode is not { View: { } view } mode || root.BattleHud is not { } hud || root.BattleIntro is not { } intro || root.BattleResult is not { } card)
        {
            return "battle mode: the army control, the view or the battle's HUD, intro or card is missing";
        }

        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        host.Send(new RevealAllCommand());
        sim.Step();
        if (!BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
        {
            return "battle mode: no room for the campfire";
        }

        BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
        for (int i = 0; i < 3; i++)
        {
            host.Send(new SpawnResidentCommand("guard"));
        }

        for (int i = 0; i < 6; i++)
        {
            host.Send(new SpawnResidentCommand("farmer"));
        }

        sim.Step(3);
        var storage = root.GetNode<StorageWindow>("Ui/Root/StorageWindow");
        TradePane trade = storage.Trade;
        storage.Open();
        root.UpdateBattleMode(0.016);
        if (root.InputState.Mode != InputMode.Hero || root.Hud.InBattle)
        {
            return "battle mode: the city in peace is not the city's mode";
        }

        return Threat(host, root, sim, world) ?? Deploy(host, root, mode, view.Camera, hud, intro, storage, trade, sim, world)
            ?? Result(host, root, card, storage, trade, view.Camera, sim, world);
    }

    // The threat: the city's mode; «К обороне» shows and deploys at once.
    private static string? Threat(SimulationHost host, GameRoot root, CoreSimulation sim, GameWorld world)
    {
        host.Send(new DevForceRaidCommand("orc", 60));
        sim.Step();
        if (world.Factions.Parties.FirstOrDefault(p => p.Kind == PartyKind.Raid) is not { } party)
        {
            return "battle mode: the forced raid was not decided";
        }

        while (sim.Tick < party.WarnTick)
        {
            sim.Step();
        }

        root.UpdateBattleMode(0.016);
        if (BattleRules.CityTheatre(world) is not { Phase: BattlePhase.Threat } || root.InputState.BattleActive)
        {
            return $"battle mode: at the warning the defence is {BattleRules.CityTheatre(world)?.Phase.ToString() ?? "none"}, the mode {root.InputState.Mode}";
        }

        var button = new RaidBattleButton { HostSource = () => host };
        root.Hud.AlertColumn.AddChild(button);
        button.Refresh();
        if (!button.Visible)
        {
            return "battle mode: «К обороне» does not show in the threat";
        }

        button.Press();
        sim.Step();
        button.Refresh();
        bool hidden = !button.Visible;
        button.QueueFree();
        return BattleRules.CityTheatre(world) is { Phase: BattlePhase.Deploy } && hidden ? null : "battle mode: «К обороне» did not deploy (or stays shown)";
    }

    // The deployment: the mode, the hidden city, the intro, the HUD, the camera, the keys of the city off and the battle's on.
    private static string? Deploy(SimulationHost host, GameRoot root, CommandMode mode, World.WorldCamera camera, BattleHud hud, BattleIntro intro, StorageWindow storage,
        TradePane trade, CoreSimulation sim, GameWorld world)
    {
        root.UpdateBattleMode(0.016);
        if (!root.InputState.BattleActive || root.BattleTheatre is null || !root.Hud.InBattle)
        {
            return $"battle mode: the deployment did not open the mode ({root.InputState.Mode})";
        }

        if (storage.Visible || storage.CanProcess() || root.Hud.Bar.Visible || root.BuildMode.CanProcess() || root.PlayerInput?.CanProcess() != false)
        {
            return "battle mode: the city's window, bar or input stays in the battle";
        }

        string faction = TranslationServer.Translate("faction.orc.name");
        if (!intro.Visible || !intro.TitleText.Contains(faction, StringComparison.Ordinal) || intro.Current != BattlePhase.Deploy)
        {
            return $"battle mode: the intro reads '{intro.TitleText}' at {intro.Current}";
        }

        string deploy = TranslationServer.Translate(BattleModeRules.PhaseKey(BattlePhase.Deploy));
        if (!hud.Visible || !hud.PhaseText.Contains(deploy, StringComparison.Ordinal) || !host.Scheduler.IsPaused || !hud.DeployShown)
        {
            return $"battle mode: the HUD reads '{hud.PhaseText}', paused {host.Scheduler.IsPaused}, deploy notice {hud.DeployShown}";
        }

        if (camera.TheatreBounds is not { } bounds || bounds.Width < GameRoot.BattleView.MinBoundsTiles || !camera.WasdPanEnabled)
        {
            return $"battle mode: the camera's bounds are {camera.TheatreBounds}, WASD pans {camera.WasdPanEnabled}";
        }

        // The keys of the city through the viewport: «Город» with the trade (K), the build menu (B), «Летопись» (C) stay closed.
        Viewport viewport = root.GetViewport();
        var buildMenu = root.GetNode<Control>("Ui/Root/BuildMenu");
        foreach (Key key in new[] { Key.K, Key.B, Key.C })
        {
            viewport.PushInput(new InputEventKey { Pressed = true, PhysicalKeycode = key, Keycode = key });
            viewport.PushInput(new InputEventKey { Pressed = false, PhysicalKeycode = key, Keycode = key });
        }

        if (trade.IsOpen || buildMenu.Visible || root.GetNode<HeroWindow>("Ui/Root/HeroWindow").IsOpen)
        {
            return "battle mode: a key of the city opened its window in the battle";
        }

        // The army control: H holds (the battle's key), R (the battle's «Доверить командиру») and G (no key anywhere since step 2 wave 2.7)
        // leave the hold alone, Esc drops the selection, Tab the field view.
        mode._Process(0);
        List<EntityId> guards = [.. mode.Squad.Where(m => m.Role == Core.Combat.SquadRole.Melee).Select(m => m.Entity)];
        if (guards.Count == 0)
        {
            return "battle mode: no guards to command";
        }

        mode.SetSelection(guards, add: false);
        Press(mode, Key.H);
        sim.Step();
        Press(mode, Key.R);
        Press(mode, Key.G);
        sim.Step();
        mode.Refresh();
        if (mode.Squad.Any(m => mode.Selected.Contains(m.Entity) && (!m.HasOrder || m.Order.Kind != Core.Combat.CombatOrderKind.Hold)))
        {
            return "battle mode: H did not hold, or R or G undid the hold in the battle";
        }

        Press(mode, Key.Escape);
        Press(mode, Key.Tab);
        if (mode.Selected.Count != 0 || !camera.FieldView)
        {
            return $"battle mode: Esc left {mode.Selected.Count} selected, field view {camera.FieldView}";
        }

        Press(mode, Key.Tab);
        host.Send(new CommandReleaseCommand(new UnitSelection(guards)));
        intro._Process(GameRoot.BattleView.IntroSeconds + 0.1);
        if (intro.Visible)
        {
            return "battle mode: the intro stays after its time";
        }

        hud.StartButton.EmitSignal(BaseButton.SignalName.Pressed);
        return host.Scheduler.IsPaused ? "battle mode: «В бой» left the game paused" : null;
    }

    // The fight to its end, the card, «В город»: the city's mode, window, bar and camera at once; the city's keys work again.
    private static string? Result(SimulationHost host, GameRoot root, BattleResultCard card, StorageWindow storage, TradePane trade, World.WorldCamera camera,
        CoreSimulation sim, GameWorld world)
    {
        BattleTheatre theatre = root.BattleTheatre!;
        for (int i = 0; i < 40_000 && theatre.Phase != BattlePhase.Fight && !BattleModeRules.Ended(world, theatre); i++)
        {
            sim.Step();
        }

        root.UpdateBattleMode(0.016);
        if (theatre.Phase != BattlePhase.Fight || !root.InputState.BattleActive)
        {
            return $"battle mode: the raid never fought ({theatre.Phase}), mode {root.InputState.Mode}";
        }

        foreach (EntityId member in RaidTactics.MembersOf(world, theatre.Setup.Party))
        {
            host.Send(new DevKillCommand(member));
        }

        for (int i = 0; i < 2_000 && !BattleModeRules.Ended(world, theatre); i++)
        {
            sim.Step();
        }

        root.UpdateBattleMode(0.016);
        if (!card.Visible || card.OutcomeText.Length == 0 || !root.InputState.BattleActive || root.BattleHud!.Visible)
        {
            return $"battle mode: after the last raider the card shows {card.Visible} ('{card.OutcomeText}'), mode {root.InputState.Mode}";
        }

        root.UpdateBattleMode(GameRoot.BattleView.ResultAutoCloseSeconds / 2);
        if (!card.Visible)
        {
            return "battle mode: the card went before its time";
        }

        string outcome = card.OutcomeText;
        ulong pressed = Time.GetTicksMsec();
        card.CityButton.EmitSignal(BaseButton.SignalName.Pressed);
        root.UpdateBattleMode(0.016);
        ulong back = Time.GetTicksMsec() - pressed;
        if (root.InputState.Mode != InputMode.Hero || root.Hud.InBattle || card.Visible || back > 1000)
        {
            return $"battle mode: «В город» left the mode {root.InputState.Mode} after {back} ms";
        }

        if (!storage.Visible || !storage.CanProcess() || !root.Hud.Bar.Visible || !root.BuildMode.CanProcess() || camera.TheatreBounds is not null)
        {
            return "battle mode: the city's window, bar, input or camera did not come back";
        }

        storage.Close();
        Viewport viewport = root.GetViewport();
        viewport.PushInput(new InputEventKey { Pressed = true, PhysicalKeycode = Key.K, Keycode = Key.K });
        viewport.PushInput(new InputEventKey { Pressed = false, PhysicalKeycode = Key.K, Keycode = Key.K });
        bool opened = trade.IsOpen;
        trade.Close();
        if (!opened)
        {
            return "battle mode: K does not open «Город» with the trade in the city after the battle";
        }

        GD.Print($"Smoke battle mode: threat in the city, «К обороне» deployed, the mode hid the city and its keys, H held, the card read '{outcome}', back in {back} ms");
        return null;
    }

    private static void Press(CommandMode mode, Key key) =>
        mode._UnhandledInput(new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = true });

    /// <summary>
    /// Wave 3b (Б22 part 2): the battle mode of an assault and of two theatres at once, with nodes parented under <paramref name="owner"/>. The
    /// town of <see cref="PacifyScenario"/> calls a campaign; its field camp opens the mode at the approaches — paused, the city hidden, the
    /// squads strip filled, «Штурм!» and «В город»; «В город» sends it back and it stays there; «К войску» opens it again; «Штурм!» starts the
    /// storm at the slow start ×0,5, and the first squad order (X) brings full time back and reaches Core as a squad order. A raid on the city
    /// during the storm shows the card of the second theatre with «К обороне»; pressed, the mode goes to the city's defence and the card tells
    /// the storm. Returns null when everything passed, otherwise the reason.
    /// </summary>
    public static string? CheckAssault(Node owner, ulong seed)
    {
        var host = new SimulationHost();
        owner.AddChild(host);
        host.SetProcess(false);
        host.SetProcessUnhandledInput(false);
        GameRoot? root = null;
        try
        {
            if (!host.Initialize(ProjectSettings.GlobalizePath("user://smoke_battle_assault")))
            {
                return "battle assault: host did not initialize";
            }

            if (host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal)) is { } error)
            {
                return "battle assault: new game did not start " + error;
            }

            root = GD.Load<PackedScene>("res://Gameplay/GameRoot.tscn").Instantiate<GameRoot>();
            owner.AddChild(root);
            root.Bind(host);
            return Approach(host, root) ?? Storm(host, root) ?? TwoTheatres(host, root);
        }
        finally
        {
            root?.QueueFree();
            host.QueueFree();
        }
    }

    // The approaches: the mode, paused, the city hidden, the squads, «Штурм!»; «В город» and «К войску».
    private static string? Approach(SimulationHost host, GameRoot root)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        if (PacifyScenario.BuildTown(host) is not null || PacifyScenario.NearestOrcCamp(sim) is not { } camp)
        {
            return "battle assault: no town or no camp";
        }

        host.Send(new CampaignSetCommand(camp.Id, FactionNames.AssaultModes[(int)AssaultMode.Plunder], new UnitSelection([])));
        if (!PacifyScenario.StepUntil(sim, () => CampaignRules.TryGet(world, out PartyRecord p) && p.Phase == CampaignPhase.Camp, 15000))
        {
            return "battle assault: the campaign did not pitch its camp";
        }

        root.UpdateBattleMode(0.016);
        if (root.BattleTheatre is not { Kind: BattleKind.Assault, Phase: BattlePhase.Approach } || !root.InputState.BattleActive || !root.Hud.InBattle
            || root.BattleHud is not { ApproachShown: true } hud || !host.Scheduler.IsPaused)
        {
            return $"battle assault: the field camp did not open the mode at its approaches, paused ({root.BattleTheatre?.Kind} {root.BattleTheatre?.Phase}, {root.InputState.Mode}, paused {host.Scheduler.IsPaused})";
        }

        root.UpdateBattleMode(BattleRefresh);
        string approach = TranslationServer.Translate(BattleModeRules.PhaseKey(BattlePhase.Approach));
        if (!hud.PhaseText.Contains(approach, StringComparison.Ordinal) || hud.Squads.Shown.Count == 0 || hud.OursText.Contains('{', StringComparison.Ordinal)
            || hud.BandText.Length == 0 || root.Army!.CanProcess())
        {
            return $"battle assault: the HUD reads '{hud.PhaseText}' / '{hud.OursText}' / '{hud.BandText}', squads {hud.Squads.Shown.Count}, «Войско» on {root.Army!.CanProcess()}";
        }

        hud.LeaveButton.EmitSignal(BaseButton.SignalName.Pressed);
        root.UpdateBattleMode(0.016);
        if (root.InputState.BattleActive || root.BattleTheatre is not null)
        {
            return "battle assault: «В город» did not send the mode back at the approaches";
        }

        root.Army.Open();
        root.Army.Refresh();
        if (KitIds.Find<KitButton>(root, "ArmyResume") is not { Visible: true } resume)
        {
            return "battle assault: «Войско» offers no «К войску» while the army waits at the camp";
        }

        resume.EmitSignal(BaseButton.SignalName.Pressed);
        root.UpdateBattleMode(0.016);
        return root.BattleTheatre is { Kind: BattleKind.Assault } && root.InputState.BattleActive ? null : "battle assault: «К войску» did not open the mode again";
    }

    // The storm: «Штурм!», the slow start ×0,5 until the first order; X falls the selected squad back through Core.
    private static string? Storm(SimulationHost host, GameRoot root)
    {
        CoreSimulation sim = host.Simulation;
        BattleTheatre theatre = root.BattleTheatre!;
        BattleHud hud = root.BattleHud!;
        CommandMode mode = root.CommandMode!;
        hud.StormButton.EmitSignal(BaseButton.SignalName.Pressed);
        PacifyScenario.StepUntil(sim, () => theatre.Phase == BattlePhase.Assault, 300);
        root.UpdateBattleMode(BattleRefresh);
        int slow = (int)(GameRoot.BattleView.SlowStartScale * SimulationHost.FullTimeScale);
        if (theatre.Phase != BattlePhase.Assault || host.Scheduler.IsPaused || (GameRoot.BattleView.SlowStart && host.TimeScalePermille != slow)
            || hud.Pace != (GameRoot.BattleView.SlowStart ? InputRules.BattleHalf : InputRules.BattleHalf + 1))
        {
            return $"battle assault: «Штурм!» left the theatre at {theatre.Phase}, paused {host.Scheduler.IsPaused}, time {host.TimeScalePermille}‰, pace {hud.Pace}";
        }

        if (BattleOrders.SquadsIn(sim.World!, theatre).FirstOrDefault(s => !s.IsRouting) is not { } squad)
        {
            return "battle assault: no squad of ours in the storm";
        }

        mode._Process(0);
        mode.SetSelection(squad.Members, add: false);
        root.UpdateBattleMode(BattleRefresh);
        if (!hud.Chosen.Visible || hud.Chosen.TitleText.Length == 0)
        {
            return "battle assault: the panel of the selected squad does not show";
        }

        Press(mode, Key.X);
        bool ordered = sim.PendingCommands.Any(p => p.Command is SquadOrderCommand { Order: Core.Combat.SquadOrderKind.Retreat } o && o.Squad == squad.Id);
        if (!ordered || host.TimeScalePermille != SimulationHost.FullTimeScale)
        {
            return $"battle assault: X sent no squad order ({ordered}) or the slow start stays ({host.TimeScalePermille}‰)";
        }

        sim.Step(2);
        mode.ClearSelection();
        return null;
    }

    // Two theatres: a raid on the city during the storm — the card with «К обороне», then the defence shown with the storm's card.
    private static string? TwoTheatres(SimulationHost host, GameRoot root)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        BattleHud hud = root.BattleHud!;
        host.Send(new DevTestRaidCommand(4, "auto", Ram: false)); // the camp on the map sends no raid of its own
        sim.Step();
        if (!world.Factions.Parties.Any(p => p.Kind == PartyKind.Raid))
        {
            return "battle assault: the test raid was not decided";
        }

        PacifyScenario.StepUntil(sim, () => BattleRules.CityTheatre(world) is not null, 20000);
        if (BattleRules.CityTheatre(world) is { Phase: BattlePhase.Threat })
        {
            // A warning longer than the deployment's lead: the storm stays shown with the card of the city and «К обороне».
            root.UpdateBattleMode(BattleRefresh);
            if (root.BattleTheatre?.Kind != BattleKind.Assault || hud.OtherText.Length == 0 || !hud.DefenceButton.Visible)
            {
                return $"battle assault: a raid on the city in its threat shows '{hud.OtherText}' (shown {root.BattleTheatre?.Kind})";
            }

            hud.DefenceButton.EmitSignal(BaseButton.SignalName.Pressed);
            sim.Step();
        }

        root.UpdateBattleMode(0.016);
        root.UpdateBattleMode(BattleRefresh);
        if (root.BattleTheatre?.Kind != BattleKind.Defense || BattleRules.AssaultTheatre(world) is null || hud.OtherText.Length == 0)
        {
            return $"battle assault: «К обороне» did not bring the defence with the storm's card (shown {root.BattleTheatre?.Kind}, card '{hud.OtherText}')";
        }

        GD.Print($"Smoke battle assault: approaches paused, «В город» and «К войску», the storm at ×0,5 until X, two theatres: '{hud.OtherText}'");
        root.LeaveBattle();
        return null;
    }
}
