using Core.Battle;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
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

        // The owner's rule of 12.12.2026 (P-348): in peace W, A, S and D walk the chief, the camera does not pan with them.
        if (root.PlayerInput?.RefreshWasd() != true || view.Camera.WasdPanEnabled)
        {
            return $"battle mode: in peace W, A, S and D must walk the chief, not pan the camera (pan {view.Camera.WasdPanEnabled})";
        }

        return SmallRaid(host, root, card, storage, sim, world) ?? Threat(host, root, sim, world)
            ?? Deploy(host, root, mode, view.Camera, hud, intro, storage, trade, sim, world)
            ?? Result(host, root, card, storage, trade, view.Camera, sim, world) ?? ExpandSurvivesLoad(host, root);
    }

    // Review of 12.12.2026: «К бою» of the raid block expands a small raid into the battle mode, and a save taken in it loads with the mode open again
    // (the expansion names the theatre, not the simulation); the button is not offered again.
    private static string? ExpandSurvivesLoad(SimulationHost host, GameRoot root)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        if (root.RaidPanel is not { } panel)
        {
            return "battle mode: no raid block for «К бою» before a save";
        }

        host.Send(new DevTestRaidCommand(4, "auto", Ram: false));
        for (int i = 0; i < 2_000 && BattleRules.CityTheatre(world) is null; i++)
        {
            sim.Step();
        }

        RaidBattleButton button = panel.BattleButton;
        button.Refresh();
        root.UpdateBattleMode(0.016);
        string expand = TranslationServer.Translate("ui.battle.expand");
        if (BattleRules.CityTheatre(world) is not { Scale: BattleScale.Small } theatre || !button.Visible || TranslationServer.Translate(button.Text) != expand
            || root.InputState.BattleActive)
        {
            return $"battle mode: a test raid of 4 shows «К бою» {button.Visible} ('{button.Text}'), mode {root.InputState.Mode}";
        }

        button.Press();
        for (int i = 0; i < 20_000 && theatre.Phase == BattlePhase.Threat; i++)
        {
            sim.Step();
        }

        root.UpdateBattleMode(0.016);
        button.Refresh();
        if (!root.InputState.BattleActive || !ReferenceEquals(root.BattleTheatre, theatre) || button.Visible)
        {
            return $"battle mode: «К бою» did not expand the small raid at {theatre.Phase} (mode {root.InputState.Mode}, button {button.Visible})";
        }

        var slot = new Core.Save.SaveSlotId(Core.Save.SaveSlotKind.Manual, 1);
        if (host.SaveToSlot(slot) is { } saveError)
        {
            return "battle mode: the save in the expanded raid failed: " + saveError;
        }

        if (host.LoadSlot(slot) is { } loadError)
        {
            return "battle mode: the load of the expanded raid failed: " + loadError;
        }

        root.UpdateBattleMode(0.016);
        button.Refresh();
        if (ReferenceEquals(host.Simulation, sim) || !root.InputState.BattleActive || root.BattleTheatre is not { } loaded || loaded.Id != theatre.Id
            || !ReferenceEquals(loaded, BattleRules.CityTheatre(host.Simulation.World!)) || button.Visible)
        {
            return $"battle mode: after a load the expanded raid is not shown again (mode {root.InputState.Mode}, theatre {root.BattleTheatre?.Id}, button {button.Visible})";
        }

        root.LeaveBattle();
        GD.Print($"Smoke battle mode: «К бою» expanded a small raid at {theatre.Phase}, a save and a load kept the battle mode");
        return null;
    }

    // The orcs' raid forced by the console, stepped to its warning; null when it was not decided.
    private static PartyRecord? ForceToWarning(SimulationHost host, CoreSimulation sim, GameWorld world)
    {
        host.Send(new DevForceRaidCommand("orc", 60));
        sim.Step();
        if (world.Factions.Parties.FirstOrDefault(p => p.Kind == PartyKind.Raid && p.State != PartyState.Returning) is not { } party)
        {
            return null;
        }

        while (sim.Tick < party.WarnTick)
        {
            sim.Step();
        }

        return party;
    }

    // Step 4, wave 4.3 (CUT-20): a raid of a few is small — its deployment and fight leave the city open (the storage window stays, no battle mode), «К бою»
    // is offered all along; its end is one line in the raid block with «Подробнее», which opens the card «Итог боя» over the city.
    private static string? SmallRaid(SimulationHost host, GameRoot root, BattleResultCard card, StorageWindow storage, CoreSimulation sim, GameWorld world)
    {
        if (ForceToWarning(host, sim, world) is null || root.RaidPanel is not { } panel)
        {
            return "battle mode: the small raid was not decided (or no raid block)";
        }

        if (BattleRules.CityTheatre(world) is not { Scale: BattleScale.Small } theatre)
        {
            return $"battle mode: a raid of {world.Factions.Parties.Sum(p => RaidParty.CountOf(p.Composition))} is not small";
        }

        for (int i = 0; i < 40_000 && theatre.Phase != BattlePhase.Fight && !BattleModeRules.Ended(world, theatre); i++)
        {
            sim.Step();
            if (i % 200 == 0)
            {
                root.UpdateBattleMode(0.016);
                panel.BattleButton.Refresh();
                if (root.InputState.BattleActive || root.Hud.InBattle || !storage.Visible || !panel.BattleButton.Visible)
                {
                    return $"battle mode: the small raid at {theatre.Phase} opened the mode ({root.InputState.Mode}), hid the storage ({storage.Visible}) or «К бою» ({panel.BattleButton.Visible})";
                }
            }
        }

        string expand = TranslationServer.Translate("ui.battle.expand");
        if (theatre.Phase != BattlePhase.Fight || TranslationServer.Translate(panel.BattleButton.Text) != expand)
        {
            return $"battle mode: the small raid never fought ({theatre.Phase}) or the button reads '{panel.BattleButton.Text}'";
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
        sim.Step(3);
        root.UpdateBattleMode(0.016);
        panel.Refresh(0.1);
        string line = panel.SmallResultText;
        if (root.InputState.BattleActive || card.Visible || line.Length == 0 || line.Contains('{', StringComparison.Ordinal))
        {
            return $"battle mode: after the small raid the mode is {root.InputState.Mode}, the card {card.Visible}, the line '{line}'";
        }

        panel.PressDetails();
        if (!card.Visible || card.OutcomeText.Length == 0 || root.InputState.BattleActive || panel.SmallResultText.Length > 0)
        {
            return $"battle mode: «Подробнее» showed the card {card.Visible} ('{card.OutcomeText}'), mode {root.InputState.Mode}";
        }

        card.CityButton.EmitSignal(BaseButton.SignalName.Pressed);
        if (card.Visible || root.InputState.Mode != InputMode.Hero || !storage.Visible)
        {
            return "battle mode: «В город» did not close the small raid's card";
        }

        GD.Print($"Smoke battle mode: a small raid kept the city open, its result read '{line}', «Подробнее» opened the card '{card.OutcomeText}'");
        return null;
    }

    // The threat: the city's mode; «К бою» of the raid block (the raid of a few is small) shows, expands the raid and deploys it at once.
    private static string? Threat(SimulationHost host, GameRoot root, CoreSimulation sim, GameWorld world)
    {
        if (ForceToWarning(host, sim, world) is null || root.RaidPanel is not { } panel)
        {
            return "battle mode: the forced raid was not decided";
        }

        root.UpdateBattleMode(0.016);
        if (BattleRules.CityTheatre(world) is not { Phase: BattlePhase.Threat } || root.InputState.BattleActive)
        {
            return $"battle mode: at the warning the defence is {BattleRules.CityTheatre(world)?.Phase.ToString() ?? "none"}, the mode {root.InputState.Mode}";
        }

        RaidBattleButton button = panel.BattleButton;
        button.Refresh();
        if (!button.Visible)
        {
            return "battle mode: «К бою» does not show in the threat";
        }

        button.Press();
        sim.Step();
        button.Refresh();
        bool hidden = !button.Visible;
        return BattleRules.CityTheatre(world) is { Phase: BattlePhase.Deploy } && hidden ? null : "battle mode: «К бою» did not deploy (or stays shown)";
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

        // Wave 4.7 (A3-24): the newcomer is told the four gestures on screen and needs no key: the bottom zone says them and the big «В бой» is there.
        if (!hud.Group.GestureLine.Visible || hud.Group.GestureLine.Text.Length == 0 || !hud.StartButton.Visible)
        {
            return $"battle mode: the four gestures are not told ('{hud.Group.GestureLine.Text}') or «В бой» is hidden";
        }

        // In the battle W, A, S and D pan the camera and never walk the chief (P-348).
        if (camera.TheatreBounds is not { } bounds || bounds.Width < GameRoot.BattleView.MinBoundsTiles || !camera.WasdPanEnabled
            || root.PlayerInput?.RefreshWasd() != false || !camera.WasdPanEnabled)
        {
            return $"battle mode: the camera's bounds are {camera.TheatreBounds}, WASD pans {camera.WasdPanEnabled}, walk the chief {root.PlayerInput?.WasdSteersChief}";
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
        host.Send(UnitOrderCommand.Release(new UnitSelection(guards)));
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

        // Back in the city W, A, S and D are the chief's again while he is in the player's hands, the camera's while he still shelters (P-348).
        HeroActivity? activity = world.Heroes.TryGet(world.HeroEntity, out Hero chief) ? chief.Activity : null;
        bool steers = InputRules.WasdSteersChief(battle: false, activity);
        if (root.PlayerInput?.RefreshWasd() != steers || camera.WasdPanEnabled == steers)
        {
            return $"battle mode: back in the city the chief ({activity}) walks with W, A, S and D {root.PlayerInput?.WasdSteersChief}, the camera pans {camera.WasdPanEnabled}";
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

        // Step 4, wave 4.3 (CUT-20): the test raid of 4 is a small one — it opens no mode by itself even deployed; «К бою» on the card expands it.
        if (BattleRules.CityTheatre(world) is { } city && (city.Phase == BattlePhase.Threat || BattleModeRules.IsSmall(city)))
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
