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
        var trade = root.GetNode<TradeWindow>("Ui/Root/TradeWindow");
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
        TradeWindow trade, CoreSimulation sim, GameWorld world)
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

        // The keys of the city through the viewport: the trade (T), the build menu (B), the hero (C) stay closed.
        Viewport viewport = root.GetViewport();
        var buildMenu = root.GetNode<Control>("Ui/Root/BuildMenu");
        foreach (Key key in new[] { Key.T, Key.B, Key.C })
        {
            viewport.PushInput(new InputEventKey { Pressed = true, PhysicalKeycode = key, Keycode = key });
            viewport.PushInput(new InputEventKey { Pressed = false, PhysicalKeycode = key, Keycode = key });
        }

        if (trade.IsOpen || buildMenu.Visible || root.GetNode<HeroWindow>("Ui/Root/HeroWindow").IsOpen)
        {
            return "battle mode: a key of the city opened its window in the battle";
        }

        // The army control: H holds (the battle's key), R and G (the city's) do nothing, Esc drops the selection, Tab the field view.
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
            return "battle mode: H did not hold, or R or G of the city worked in the battle";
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
    private static string? Result(SimulationHost host, GameRoot root, BattleResultCard card, StorageWindow storage, TradeWindow trade, World.WorldCamera camera,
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
        viewport.PushInput(new InputEventKey { Pressed = true, PhysicalKeycode = Key.T, Keycode = Key.T });
        viewport.PushInput(new InputEventKey { Pressed = false, PhysicalKeycode = Key.T, Keycode = Key.T });
        bool opened = trade.IsOpen;
        trade.Close();
        if (!opened)
        {
            return "battle mode: T does not open the trade in the city after the battle";
        }

        GD.Print($"Smoke battle mode: threat in the city, «К обороне» deployed, the mode hid the city and its keys, H held, the card read '{outcome}', back in {back} ms");
        return null;
    }

    private static void Press(CommandMode mode, Key key) =>
        mode._UnhandledInput(new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = true });
}
