using System.Globalization;
using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Heroes;
using Core.Raids;
using Core.Sim;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// The army control of the smoke test (M4, slice C5, FR-WAR-02, FR-WAR-14, FR-UI-11; reworked 30.10.2026 without a command
/// mode, variant B of <c>docs/research/command-ux.md</c>): three guards stand in a new game. There is no command panel, tip or
/// mode; a box selects the guards at once and the small selection bar says how many (it is far narrower than the old
/// 1240-pixel panel); a click on a guard (feet or head) selects it, Shift adds and takes out, a double click takes all; a left
/// click on the ground only drops the selection and walks nobody, a left click on the chief selects him alone, his right click
/// walks him, Esc lets him go (step 2 wave 2.7, P-257); W held walks the chief and brings the camera back to him, let go he stops,
/// the camera does not pan with W, A, S and D then (the owner's rule of 12.12.2026, P-348); Ctrl+digit and Cmd+digit store squads (a
/// guard saved into squad 2 leaves squad 1), the digit recalls one, Shift+digit adds a squad to the selection without forming
/// one, a digit without a squad leaves the selection alone; a click on a squad member selects its squad, Alt+click only it,
/// Ctrl+click toggles its squad; the squad badges by the minimap show without any mode, a click selects, Ctrl/Shift+click
/// adds or takes out a squad (the right click with Ctrl that macOS makes of Ctrl+click too), the plain right click asks and
/// disbands only when confirmed, Ctrl+digit with nobody selected disbands; a right click on the ground, given while the game
/// is paused, waits in the queue as a marker (the hint at the cursor said "go here") and sends the guards walking when the
/// game runs; H holds and the bar's release icon releases; the right click without a selection is the chief's, on the chief
/// with a selection it sends the guards after him; G and R give no order in the city any more, «За вождём» of the ring puts the
/// guards into the chief's squad and they keep up with him; on a tower joined by a wall with stairs the raised deck and wall top
/// are picked where they are drawn, a right click on the tower sends each guard to its own deck tile and they get there, a right
/// click on a barracks sends them back to duty; Esc drops the selection; ringing the alarm puts the chief in the shelter (the
/// camera takes W, A, S and D), his right click then says so and sends nothing, «За вождём» still works and says the guards
/// gather at the shelter, ending the alarm brings him out and gives him W, A, S and D back; a right click on an orc
/// attacks it. The input goes through the mode's own <c>_UnhandledInput</c> with synthesized events. Returns null when
/// everything passed, otherwise the reason.
/// </summary>
public static class CommandSmoke
{
    private const int MapSize = 64;
    private const string Folder = "user://smoke_command";
    private const int BuildTicks = 130;
    private const int Guards = 3;
    private const int WalkTicks = 40;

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
                return "command: host did not initialize";
            }

            string? startError = host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal));
            if (startError is not null)
            {
                return "command: new game did not start " + startError;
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
        if (root.CommandMode is not { View: { } view } mode || root.SelectionBar is not { } bar || root.CommandOverlay is null || root.SquadStrip is null)
        {
            return "command: the army control, its selection bar, overlay or squad strip is missing";
        }

        var toasts = new List<string>();
        host.Toast += toasts.Add;
        try
        {
            return RunChecks(host, root, mode, bar, view, toasts);
        }
        finally
        {
            host.Toast -= toasts.Add;
        }
    }

    private static string? RunChecks(SimulationHost host, GameRoot root, CommandMode mode, SelectionBar bar, WorldView view, List<string> toasts)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        host.Send(new RevealAllCommand());
        host.Send(new GiveItemCommand("wood", 5));
        sim.Step();
        var start = world.Map.Start;
        bool placed = false;
        for (int ring = 2; ring < MapSize && !placed; ring++)
        {
            for (int x = start.X - ring; x <= start.X + ring && !placed; x++)
            {
                if (Construction.CheckPlacement(sim, "campfire", x, start.Y + ring, 0).IsOk)
                {
                    host.Send(new PlaceBuildingCommand("campfire", x, start.Y + ring));
                    placed = true;
                }
            }
        }

        sim.Step(BuildTicks);
        for (int i = 0; i < Guards; i++)
        {
            host.Send(new SpawnResidentCommand("guard"));
        }

        sim.Step(3);
        view.Camera.CenterOnTile(start.X, start.Y);
        mode._Process(0);
        bar.Refresh();

        // No command mode any more (30.10.2026): no panel, no tip, no Tab button; the game starts with nobody selected.
        Node ui = root.GetNode("Ui");
        if (ui.GetNodeOrNull("CommandPanel") is not null || ui.GetNodeOrNull("CommandTip") is not null || bar.Shown || mode.HasSelection)
        {
            return $"command: the game must start without a command panel and selection (bar {bar.Shown}, selected {mode.Selected.Count}, chief {mode.ChiefSelected})";
        }

        // The owner's rule of 12.12.2026 (P-348): outside the battle W, A, S and D walk the chief in the player's hands, not the camera;
        // the arrows still pan it.
        string? wasd = CheckWasdWalksTheChief(host, root, view, sim, world);
        if (wasd is not null)
        {
            return wasd;
        }

        mode.Refresh();
        if (mode.Squad.Count < Guards || mode.Squad.Any(m => m.Role == SquadRole.Hero))
        {
            return $"command: the squad has {mode.Squad.Count} fighters (the hero must not be one), expected {Guards} guards";
        }

        // A box over the guards selects them right away, without any mode; the small bar shows how many.
        List<SquadMember> guards = [.. mode.Squad];
        Vector2 min = new(float.MaxValue, float.MaxValue);
        Vector2 max = new(float.MinValue, float.MinValue);
        foreach (SquadMember g in guards)
        {
            Vector2 at = mode.ScreenOf(g);
            min = new Vector2(Math.Min(min.X, at.X), Math.Min(min.Y, at.Y));
            max = new Vector2(Math.Max(max.X, at.X), Math.Max(max.Y, at.Y));
        }

        int pending = sim.PendingCommands.Count;
        Drag(mode, min - new Vector2(30, 30), max + new Vector2(30, 30));
        if (guards.Any(g => !mode.Selected.Contains(g.Entity)) || sim.PendingCommands.Count != pending)
        {
            return "command: the box missed a guard or sent a command (the hero must not walk on a box)";
        }

        bar.Refresh();
        if (!bar.Shown || !bar.Text.Contains(Guards.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            || bar.GetCombinedMinimumSize().X > SelectionBar.MaxWidth)
        {
            return $"command: the selection bar shows '{bar.Text}' ({bar.Shown}), {bar.GetCombinedMinimumSize().X} px wide (at most {SelectionBar.MaxWidth})";
        }

        string? step = CheckClicks(mode, guards)
            ?? CheckGroundClicks(mode, sim, view, start)
            ?? CheckGroups(mode, guards)
            ?? CheckSquads(root, mode, sim, guards);
        if (step is not null)
        {
            return step;
        }

        // All three guards, then a right click on the ground while the game is paused: the hint at the cursor says so.
        mode.SetSelection(guards.Select(g => g.Entity), add: false);
        host.Scheduler.IsPaused = true;
        if (!FindGroundTarget(sim, view, start, out int tx, out int ty, out Vector2 targetScreen))
        {
            return "command: no ground tile to click on";
        }

        if (mode.HintAt(targetScreen) is not ("ui.command.hint.move" or "ui.command.hint.move_building"))
        {
            return $"command: the hint over the ground with fighters selected is {mode.HintAt(targetScreen)}";
        }

        int pendingBefore = sim.PendingCommands.Count;
        Click(mode, targetScreen, MouseButton.Right);
        List<ISimCommand> sent = [.. sim.PendingCommands.Skip(pendingBefore).Select(p => p.Command)];
        if (sent is not [UnitOrderCommand { Order: UnitOrder.Move } move] || move.Units.Count != mode.Selected.Count)
        {
            return $"command: the right click queued {string.Join(", ", sent.Select(c => c.Kind))} (expected one move of {mode.Selected.Count})";
        }

        var ghosts = new List<OrderGhost>();
        mode.CollectGhosts(ghosts);
        if (ghosts.Count(g => g.Pending && g.Kind == CombatOrderKind.Move) != mode.Selected.Count || mode.LastOrder.Kind != CombatOrderKind.Move)
        {
            return $"command: {ghosts.Count} order markers, expected {mode.Selected.Count} pending moves and a flash";
        }

        // The game runs on: the guards walk to the goal and the markers turn from waiting into carried orders.
        host.Scheduler.IsPaused = false;
        long before = Distance(sim, mode.Selected, move.Tile % sim.World!.Size, move.Tile / sim.World.Size);
        sim.Step(WalkTicks);
        mode.Refresh();
        long after = Distance(sim, mode.Selected, move.Tile % sim.World.Size, move.Tile / sim.World.Size);
        if (after >= before)
        {
            return $"command: the guards did not come closer to ({tx}, {ty}): {before} -> {after}";
        }

        mode.CollectGhosts(ghosts);
        if (ghosts.Any(g => g.Pending) || !ghosts.Any(g => g.Kind == CombatOrderKind.Move))
        {
            return "command: the order markers did not turn into carried orders";
        }

        // H holds, R releases (the bar's icons do the same).
        Press(mode, Key.H);
        sim.Step();
        mode.Refresh();
        if (mode.Squad.Any(m => mode.Selected.Contains(m.Entity) && (!m.HasOrder || m.Order.Kind != CombatOrderKind.Hold)))
        {
            return "command: H did not hold the selected guards";
        }

        bar.Refresh();
        bar.ReleaseButton.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step();
        mode.Refresh();
        if (mode.Squad.Any(m => mode.Selected.Contains(m.Entity) && m.HasOrder))
        {
            return "command: the release icon did not release the selected guards";
        }

        step = CheckHeroRightClick(root, mode, sim, world, view, start) ?? CheckFollow(host, mode, sim, world, start) ?? CheckTower(mode, sim, world, view);
        if (step is not null)
        {
            return step;
        }

        // Esc drops the selection.
        Press(mode, Key.Escape);
        if (mode.Selected.Count != 0)
        {
            return "command: Esc did not drop the selection";
        }

        return CheckAlarm(host, root, mode, bar, sim, world, guards.Count, toasts) ?? CheckAttack(host, root, mode, sim, world);
    }

    private static string? CheckClicks(CommandMode mode, List<SquadMember> guards)
    {
        // Guards may stand on one tile: the one drawn in front takes the click, so the expected fighter is asked from the picker.
        Vector2 feet = mode.WorldToScreen(mode.FeetOf(guards[0]));
        EntityId first = mode.PickFighter(feet);
        Click(mode, feet, MouseButton.Left);
        if (first == EntityId.None || mode.Selected.Count != 1 || mode.Selected[0] != first)
        {
            return $"command: a click on a guard's feet selected {mode.Selected.Count} fighters";
        }

        foreach (SquadMember g in guards)
        {
            Vector2 head = mode.WorldToScreen(mode.FeetOf(g) + new Vector2(0, -CommandMode.BodyHeight + 3));
            EntityId second = mode.PickFighter(head);
            if (second == EntityId.None || second == first)
            {
                continue;
            }

            Click(mode, head, MouseButton.Left, shift: true);
            if (mode.Selected.Count != 2 || !mode.Selected.Contains(second))
            {
                return "command: Shift+click on a guard's head did not add it";
            }

            Click(mode, head, MouseButton.Left, shift: true);
            if (mode.Selected.Count != 1 || mode.Selected.Contains(second))
            {
                return "command: Shift+click on a selected guard did not take it out";
            }

            break;
        }

        string? hint = mode.HintAt(feet);
        if (hint is not ("ui.command.hint.fighter_selected" or "ui.command.hint.fighter"))
        {
            return $"command: the hint over a guard is {hint}";
        }

        // A double click takes every guard on screen.
        mode._UnhandledInput(new InputEventMouseButton { Position = feet, ButtonIndex = MouseButton.Left, Pressed = true, DoubleClick = true });
        mode._UnhandledInput(new InputEventMouseButton { Position = feet, ButtonIndex = MouseButton.Left, Pressed = false });
        if (mode.Selected.Count != guards.Count)
        {
            return $"command: a double click on a guard selected {mode.Selected.Count} of {guards.Count} guards";
        }

        return null;
    }

    // Step 2 wave 2.7 (P-257): the left button only selects. A left click on the ground drops the selection and sends nothing, with a
    // selection or without one; a left click on the chief selects him (the fighters are let go), the hint over him says so, his right
    // click on the ground walks him there, Esc lets him go.
    private static string? CheckGroundClicks(CommandMode mode, CoreSimulation sim, WorldView view, Core.WorldGen.StartPoint start)
    {
        if (!FindGroundTarget(sim, view, start, out _, out _, out Vector2 ground) || mode.PickFighter(ground) != EntityId.None)
        {
            return "command: no free ground to click on";
        }

        int pending = sim.PendingCommands.Count;
        Click(mode, ground, MouseButton.Left);
        if (mode.Selected.Count != 0 || sim.PendingCommands.Count != pending)
        {
            return $"command: a left click on the ground with a selection kept {mode.Selected.Count} selected or sent a command";
        }

        Click(mode, ground, MouseButton.Left);
        if (sim.PendingCommands.Count != pending)
        {
            return "command: a left click on the ground without a selection sent " + string.Join(", ", sim.PendingCommands.Skip(pending).Select(p => p.Command.Kind));
        }

        if (mode.DrawnFeet?.Invoke(sim.World!.HeroEntity) is not { } feet)
        {
            return "command: the chief is not drawn";
        }

        Vector2 chief = mode.WorldToScreen(feet + new Vector2(0, -12));
        if (mode.PickFighter(chief) != EntityId.None)
        {
            GD.Print("Smoke command: a guard stands in front of the chief; selecting him by a click is not checked");
            mode.SelectChief();
        }
        else
        {
            if (mode.HintAt(chief) != "ui.command.hint.chief")
            {
                return $"command: the hint over the chief is {mode.HintAt(chief)}";
            }

            mode.SetSelection(mode.Squad.Select(m => m.Entity), add: false);
            Click(mode, chief, MouseButton.Left);
        }

        if (!mode.ChiefSelected || mode.Selected.Count != 0 || sim.PendingCommands.Count != pending)
        {
            return $"command: a left click on the chief must select him alone (chief {mode.ChiefSelected}, fighters {mode.Selected.Count})";
        }

        if (mode.HintAt(ground) is not ("ui.command.hint.chief_move" or "ui.command.hint.chief_gather" or "ui.command.hint.chief_open"))
        {
            return $"command: the hint over the ground with the chief selected is {mode.HintAt(ground)}";
        }

        Click(mode, ground, MouseButton.Right);
        if (!sim.PendingCommands.Skip(pending).Any(p => IsHeroClick(p.Command)) || !mode.ChiefSelected)
        {
            return "command: a right click on the ground with the chief selected did not send him";
        }

        Press(mode, Key.Escape);
        if (mode.ChiefSelected)
        {
            return "command: Esc did not let the chief go";
        }

        sim.Step();
        sim.Enqueue(new StopHeroCommand());
        sim.Step();
        return null;
    }

    // What a hero click sends: a walk, or gathering or opening what stands there.
    private static bool IsHeroClick(ISimCommand command) => command is MoveHeroCommand or GatherCommand or OpenPointOfInterestCommand;

    private static string? CheckGroups(CommandMode mode, List<SquadMember> guards)
    {
        // Ctrl+1 stores all guards as squad 1; Cmd+2 (macOS) one guard as squad 2: it leaves squad 1 (one squad per fighter).
        CoreSimulation sim = mode.Simulation!;
        mode.SetSelection(guards.Select(g => g.Entity), add: false);
        Press(mode, Key.Key1, ctrl: true);
        mode.SetSelection([guards[0].Entity], add: false);
        Press(mode, Key.Key2, meta: true);
        if (mode.GroupOf(guards[0].Entity) != 2 || mode.GroupSize(1) != guards.Count - 1)
        {
            return $"command: Cmd+2 left the guard in squad {mode.GroupOf(guards[0].Entity)}, squad 1 has {mode.GroupSize(1)}";
        }

        mode.ClearSelection();
        Press(mode, Key.Key1);
        if (mode.Selected.Count != guards.Count - 1 || mode.Selected.Contains(guards[0].Entity))
        {
            return $"command: squad 1 recalled {mode.Selected.Count} fighters, expected {guards.Count - 1}";
        }

        // Shift+2 adds squad 2 to the selection: all three, and no squad is formed or changed.
        int pending = sim.PendingCommands.Count;
        Press(mode, Key.Key2, shift: true);
        if (mode.Selected.Count != guards.Count || sim.PendingCommands.Count != pending || mode.GroupSize(1) != guards.Count - 1 || mode.GroupSize(2) != 1)
        {
            return $"command: Shift+2 selected {mode.Selected.Count} of {guards.Count} or changed the squads";
        }

        Press(mode, Key.Key2);
        if (mode.Selected.Count != 1 || mode.Selected[0] != guards[0].Entity)
        {
            return $"command: squad 2 recalled {mode.Selected.Count} fighters";
        }

        // A digit without a squad only says how to make one (wave 1a: the digits are squads only): the selection stays.
        Press(mode, Key.Key5);
        if (mode.Selected.Count != 1)
        {
            return "command: a digit without a squad changed the selection";
        }

        // 25.10.2026: the squads live in Core (set_squad), so they are in the save; after a tick Core holds the same two.
        sim.Step();
        mode.SyncGroups(force: true);
        if (Squads.Of(sim).Count != 2 || Squads.Members(sim, 2) is not [var only] || only != guards[0].Entity || mode.GroupSize(1) != guards.Count - 1)
        {
            return $"command: Core holds {Squads.Of(sim).Count} squads after Ctrl+1 and Cmd+2 ({string.Join(" ", Squads.Of(sim).Select(s => $"{s.Number}:{s.Members.Count}"))})";
        }

        return null;
    }

    // Squads by clicks: a click on a member selects its squad, Alt+click only it; the badges by the minimap show without any
    // mode, a click selects, Ctrl/Cmd/Shift+click adds or takes out a squad without forming one (the right click with Ctrl, as
    // macOS sends Ctrl+click, too), the plain right click asks before it disbands; Ctrl+digit with nobody selected disbands.
    // Squads 1 (two guards) and 2 (one) exist on entry.
    private static string? CheckSquads(GameRoot root, CommandMode mode, CoreSimulation sim, List<SquadMember> guards)
    {
        SquadStrip strip = root.SquadStrip!;
        mode.Refresh();
        Vector2 feet = default;
        EntityId member = EntityId.None;
        foreach (SquadMember g in mode.Squad.Where(m => mode.GroupOf(m.Entity) == 1))
        {
            Vector2 at = mode.WorldToScreen(mode.FeetOf(g));
            if (mode.PickFighter(at) is var picked && mode.GroupOf(picked) == 1)
            {
                feet = at;
                member = picked;
                break;
            }
        }

        if (member == EntityId.None)
        {
            return "command: no member of squad 1 can be clicked";
        }

        mode.ClearSelection();
        Click(mode, feet, MouseButton.Left);
        if (mode.Selected.Count != mode.GroupSize(1) || mode.Selected.Any(e => mode.GroupOf(e) != 1))
        {
            return $"command: a click on a squad member selected {mode.Selected.Count}, squad 1 has {mode.GroupSize(1)}";
        }

        if (mode.HintAt(feet) != "ui.command.hint.fighter_squad" || !mode.HintText("ui.command.hint.fighter_squad").Contains('1', StringComparison.Ordinal))
        {
            return $"command: the hint over a squad member is {mode.HintAt(feet)}";
        }

        Click(mode, feet, MouseButton.Left, alt: true);
        if (mode.Selected.Count != 1 || mode.Selected[0] != member)
        {
            return $"command: Alt+click on a squad member selected {mode.Selected.Count} fighters";
        }

        // Ctrl+click on a member: its whole squad joins (it was partly selected), a second one takes the squad out.
        Click(mode, feet, MouseButton.Left, ctrl: true);
        if (mode.Selected.Count != mode.GroupSize(1))
        {
            return $"command: Ctrl+click on a squad member selected {mode.Selected.Count}, squad 1 has {mode.GroupSize(1)}";
        }

        Click(mode, feet, MouseButton.Left, ctrl: true);
        if (mode.Selected.Count != 0)
        {
            return $"command: a second Ctrl+click on a squad member left {mode.Selected.Count} selected";
        }

        strip.Refresh();
        if (!strip.Visible || strip.BadgeCount != 2 || strip.BadgeOf(1) is not { } one || strip.BadgeOf(2) is null)
        {
            return $"command: the squad strip shows {strip.BadgeCount} badges (visible {strip.Visible}), expected 2 without any mode";
        }

        int pending = sim.PendingCommands.Count;
        one.EmitSignal(BaseButton.SignalName.Pressed);
        if (mode.Selected.Count != mode.GroupSize(1) || mode.Selected.Count == 0)
        {
            return $"command: the badge of squad 1 selected {mode.Selected.Count} fighters";
        }

        // Ctrl+click on badge 2 adds squad 2: everyone, no new squad (no squad command at all).
        BadgeClick(strip, 2, MouseButton.Left, ctrl: true);
        strip.Refresh();
        if (mode.Selected.Count != guards.Count || sim.PendingCommands.Count != pending || mode.GroupPresence(1) != SquadPresence.Full
            || mode.GroupPresence(2) != SquadPresence.Full || strip.BadgeCount != 2)
        {
            return $"command: Ctrl+click on badge 2 selected {mode.Selected.Count} of {guards.Count} (pending {sim.PendingCommands.Count - pending}, badges {strip.BadgeCount})";
        }

        // macOS: Ctrl+click arrives as a right click with Ctrl held; on a badge it takes the squad out again, it never disbands.
        BadgeClick(strip, 2, MouseButton.Right, ctrl: true);
        if (mode.Selected.Count != mode.GroupSize(1) || mode.GroupSize(2) != 1 || strip.DisbandAsked != 0 || sim.PendingCommands.Count != pending)
        {
            return $"command: Ctrl+right click on badge 2 left {mode.Selected.Count} selected, squad 2 has {mode.GroupSize(2)}";
        }

        BadgeClick(strip, 2, MouseButton.Left, shift: true);
        if (mode.Selected.Count != guards.Count)
        {
            return $"command: Shift+click on badge 2 selected {mode.Selected.Count} of {guards.Count}";
        }

        // The plain right click only asks; the squad goes when the question is answered.
        BadgeClick(strip, 2, MouseButton.Right);
        if (strip.DisbandAsked != 2 || mode.GroupSize(2) != 1 || sim.PendingCommands.Count != pending)
        {
            return $"command: the right click on badge 2 did not just ask (asked {strip.DisbandAsked}, squad 2 has {mode.GroupSize(2)})";
        }

        // A rebuild of the banners while the question is open (in a fight the squads' health changes every few ticks; here the
        // locale, also in the signature) leaves the question alone and does not count it as a banner (night check 01.12.2026).
        string locale = TranslationServer.GetLocale();
        TranslationServer.SetLocale(locale.StartsWith("ru", StringComparison.Ordinal) ? "en" : "ru");
        strip.Refresh();
        TranslationServer.SetLocale(locale);
        strip.Refresh();
        int questions = strip.GetChildren().OfType<ConfirmationDialog>().Count(d => !d.IsQueuedForDeletion());
        if (questions != 1 || strip.DisbandAsked != 2 || strip.BadgeCount != 2)
        {
            return $"command: rebuilding the banners closed the disband question ({questions} open, asked {strip.DisbandAsked}, {strip.BadgeCount} banners)";
        }

        strip.ConfirmDisband();
        strip.Refresh();
        if (mode.GroupSize(2) != 0 || strip.BadgeCount != 1 || !OnlySquadCommands(sim, pending, 2))
        {
            return $"command: confirming left squad 2 with {mode.GroupSize(2)} fighters, {strip.BadgeCount} badges";
        }

        // Wave 1a (CTRL-009): Ctrl+1 with nobody selected disbands nothing and sends nothing; the badge's confirmed right click does.
        mode.ClearSelection();
        int before = mode.GroupSize(1);
        int queued = sim.PendingCommands.Count;
        Press(mode, Key.Key1, ctrl: true);
        if (before == 0 || mode.GroupSize(1) != before || sim.PendingCommands.Count != queued)
        {
            return $"command: Ctrl+1 with nobody selected changed squad 1 ({before} -> {mode.GroupSize(1)}) or sent a command";
        }

        mode.DisbandGroup(1);
        strip.Refresh();
        if (mode.GroupSize(1) != 0 || strip.Visible || !OnlySquadCommands(sim, pending, 1) || guards.Any(g => mode.GroupOf(g.Entity) != 0))
        {
            return $"command: disbanding left squad 1 with {mode.GroupSize(1)} (strip visible {strip.Visible})";
        }

        return null;
    }

    // Without any selection the right click is the chief's too (one click to send him, as before step 2); with fighters selected a
    // right click on the chief sends them after him.
    private static string? CheckHeroRightClick(GameRoot root, CommandMode mode, CoreSimulation sim, GameWorld world, WorldView view, Core.WorldGen.StartPoint start)
    {
        if (root.PlayerInput is null || !FindGroundTarget(sim, view, start, out _, out _, out Vector2 ground))
        {
            return "command: no hero input or no ground to click on";
        }

        mode.ClearSelection();
        int pending = sim.PendingCommands.Count;
        Click(mode, ground, MouseButton.Right);
        if (!sim.PendingCommands.Skip(pending).Any(p => IsHeroClick(p.Command)) || mode.HasSelection)
        {
            return "command: a right click without a selection did not send the chief";
        }

        sim.Enqueue(new StopHeroCommand());
        sim.Step(2);

        // The hero is drawn where it stands; a right click there with the guards selected: follow it.
        mode.Refresh();
        mode.SetSelection(mode.Squad.Select(m => m.Entity), add: false);
        if (mode.DrawnFeet?.Invoke(world.HeroEntity) is not { } feet)
        {
            return "command: the hero is not drawn";
        }

        Vector2 at = mode.WorldToScreen(feet + new Vector2(0, -12));
        if (mode.PickFighter(at) != EntityId.None)
        {
            GD.Print("Smoke command: a guard stands in front of the hero; the right click on the hero is not checked");
            return null;
        }

        if (!mode.IsHeroAt(at) || mode.HintAt(at) != "ui.command.hint.follow")
        {
            return $"command: the hint over the hero is {mode.HintAt(at)}";
        }

        pending = sim.PendingCommands.Count;
        Click(mode, at, MouseButton.Right);
        if (sim.PendingCommands.Skip(pending).Select(p => p.Command).OfType<UnitOrderCommand>().FirstOrDefault(c => c.Order == UnitOrder.Follow) is not { } follow
            || follow.Units.Count != mode.Selected.Count)
        {
            return "command: a right click on the hero did not send the guards after it";
        }

        sim.Step();
        mode.Release();
        sim.Step();
        return null;
    }

    // Step 2 wave 2.7 (UX-03): G and R mean nothing in the city any more; «За вождём» of the ring puts the guards into the chief's squad and
    // they keep up with him; «Вернуть к делам» lets them go.
    private static string? CheckFollow(SimulationHost host, CommandMode mode, CoreSimulation sim, GameWorld world, Core.WorldGen.StartPoint start)
    {
        mode.Refresh();
        mode.SetSelection(mode.Squad.Select(m => m.Entity), add: false);
        int pending = sim.PendingCommands.Count;
        Press(mode, Key.G);
        Press(mode, Key.R);
        if (sim.PendingCommands.Count != pending)
        {
            return "command: G or R still give an order in the city: " + string.Join(", ", sim.PendingCommands.Skip(pending).Select(p => p.Command.Kind));
        }

        mode.RunOrder(Game.Battle.RingOrders.Follow);
        sim.Step();
        mode.Refresh();
        int followers = mode.HeroSquadCount;
        var guards = mode.Squad.Select(m => m.Entity).ToList();
        if (followers != guards.Count || world.CombatOrders.Has(world.HeroEntity))
        {
            return $"command: «За вождём» gave {followers} of {guards.Count} guards the follow order";
        }

        // The hero walks away, the squad keeps up.
        (int gx, int gy) = FarTile(sim, start, 7);
        host.Send(new MoveHeroCommand(gx, gy));
        sim.Step();
        StepUntil(sim, () => !world.Movers.Get(world.HeroEntity).IsMoving, 400);
        sim.Step(40);
        StepUntil(sim, () => guards.All(g => !world.Movers.Get(g).IsMoving), 400);
        Position hero = sim.Positions.Get(world.HeroEntity);
        int keep = sim.Content.Combat.FollowTiles + 1;
        foreach (EntityId g in guards)
        {
            Position p = sim.Positions.Get(g);
            if (Math.Max(Math.Abs(p.TileX - hero.TileX), Math.Abs(p.TileY - hero.TileY)) > keep)
            {
                return $"command: a follower stands at {p.TileX},{p.TileY}, the hero at {hero.TileX},{hero.TileY}";
            }
        }

        mode.Release();
        sim.Step();
        return null;
    }

    // The owner's rule of 12.12.2026 (P-348): in the city W, A, S and D are the chief's — the camera does not pan with them, the arrows do;
    // W held walks him up the screen (a MoveHeroCommand up to SteerLookahead tiles towards (−1,−1)) and brings the camera that
    // looked elsewhere back to him; let go, he stops (StopHeroCommand). The key goes through Godot's Input, as a real press does.
    private static string? CheckWasdWalksTheChief(SimulationHost host, GameRoot root, WorldView view, CoreSimulation sim, GameWorld world)
    {
        if (root.PlayerInput is not { } player)
        {
            return "command: the chief's input is missing";
        }

        if (!player.RefreshWasd() || view.Camera.WasdPanEnabled || !view.Camera.KeyPanEnabled)
        {
            return $"command: in the city W, A, S and D must walk the chief, not pan the camera (chief {player.WasdSteersChief}, pan {view.Camera.WasdPanEnabled}, arrows {view.Camera.KeyPanEnabled})";
        }

        Position before = sim.Positions.Get(world.HeroEntity);
        view.Camera.Release();
        int pending = sim.PendingCommands.Count;
        Press(Key.W, pressed: true);
        try
        {
            player._Process(PlayerInput.SteerInterval);
            MoveHeroCommand? move = sim.PendingCommands.Skip(pending).Select(p => p.Command).OfType<MoveHeroCommand>().FirstOrDefault();
            // Up the screen is (−1,−1) in tiles; a blocked diagonal slides along one axis.
            if (move is null || move.X > before.TileX || move.Y > before.TileY || (move.X == before.TileX && move.Y == before.TileY)
                || before.TileX - move.X > PlayerInput.SteerLookahead || before.TileY - move.Y > PlayerInput.SteerLookahead || move.Sprint)
            {
                return $"command: W held sent {(move is null ? "no walk" : $"a walk to {move.X},{move.Y} (sprint {move.Sprint})")}, the chief at {before.TileX},{before.TileY}";
            }

            if (!view.Camera.IsFollowing)
            {
                return "command: the chief walked by W did not bring the camera back to him";
            }
        }
        finally
        {
            Press(Key.W, pressed: false);
        }

        pending = sim.PendingCommands.Count;
        player._Process(PlayerInput.SteerInterval);
        if (!sim.PendingCommands.Skip(pending).Any(p => p.Command is StopHeroCommand))
        {
            return "command: W let go did not stop the chief";
        }

        sim.Step(3);
        return null;
    }

    // A key pressed or let go through Godot's Input (Input.IsPhysicalKeyPressed sees it at once).
    private static void Press(Key key, bool pressed)
    {
        Input.ParseInputEvent(new InputEventKey { Pressed = pressed, PhysicalKeycode = key, Keycode = key });
        Input.FlushBufferedEvents();
    }

    // The alarm puts the chief in the shelter; W, A, S and D are the camera's then (he is out of the player's hands), his right click there
    // says he shelters and sends nothing; «За вождём» still works and says the guards gather at the shelter; the end of the alarm lets his
    // click walk again and gives him W, A, S and D back.
    private static string? CheckAlarm(SimulationHost host, GameRoot root, CommandMode mode, SelectionBar bar, CoreSimulation sim, GameWorld world, int guards, List<string> toasts)
    {
        host.Send(new SetAlarmCommand(true));
        sim.Step();
        StepUntil(sim, () => world.Heroes.Get(world.HeroEntity).Activity == HeroActivity.Sheltered, 400);
        mode._Process(0);
        bar.Refresh();
        bool steers = root.PlayerInput?.RefreshWasd() ?? true;
        if (!AlarmRules.IsHeroSheltered(world, world.HeroEntity) || !bar.Shown || !bar.ShelterButton.Visible || root.View is not { } view || steers
            || !view.Camera.WasdPanEnabled)
        {
            return $"command: with the alarm the chief must sit in the shelter with the shelter button shown and W, A, S and D on the camera (bar {bar.Shown}, chief's keys {steers})";
        }

        mode.ClearSelection();
        toasts.Clear();
        int pending = sim.PendingCommands.Count;
        if (!FindGroundTarget(sim, view, world.Map.Start, out _, out _, out Vector2 ground))
        {
            return "command: no ground to click on in the alarm";
        }

        Click(mode, ground, MouseButton.Right);
        if (sim.PendingCommands.Count != pending || !toasts.Contains("ui.hint.chief_sheltered"))
        {
            return "command: the chief's right click in the shelter must say so and send nothing (" + string.Join(", ", toasts) + ")";
        }

        mode.Refresh();
        mode.SetSelection(mode.Squad.Select(m => m.Entity), add: false);
        toasts.Clear();
        mode.RunOrder(Game.Battle.RingOrders.Follow);
        sim.Step();
        mode._Process(0);
        mode.Refresh();
        if (mode.HeroSquadCount != guards)
        {
            return $"command: «За вождём» with the chief in the shelter gave {mode.HeroSquadCount} of {guards} guards the follow order";
        }

        if (!toasts.Contains("ui.command.note.hero_sheltered"))
        {
            return "command: «За вождём» with the chief in the shelter did not say where the guards go (" + string.Join(", ", toasts) + ")";
        }

        host.Send(new SetAlarmCommand(false));
        sim.Step(3);
        mode._Process(0);
        if (AlarmRules.IsHeroSheltered(world, world.HeroEntity))
        {
            return "command: the end of the alarm did not bring the chief out of the shelter";
        }

        if (root.PlayerInput?.RefreshWasd() != true || view.Camera.WasdPanEnabled)
        {
            return "command: out of the shelter the chief did not get W, A, S and D back from the camera";
        }

        mode.Release();
        sim.Step();
        return null;
    }

    // A right click on an enemy attacks it (an orc put by the guards, drawn by the combat layer).
    private static string? CheckAttack(SimulationHost host, GameRoot root, CommandMode mode, CoreSimulation sim, GameWorld world)
    {
        if (root.CombatLayer is not { } layer)
        {
            return "command: the combat layer is missing";
        }

        mode.Refresh();
        SquadMember guard = mode.Squad[0];
        EntityId enemy = EntityId.None;
        foreach ((int dx, int dy) in new[] { (4, 0), (0, 4), (-4, 0), (0, -4), (3, 3) })
        {
            int before = world.Combatants.Count;
            host.Send(new DevSpawnUnitCommand("orc_warrior", string.Empty, guard.Position.TileX + dx, guard.Position.TileY + dy));
            sim.Step();
            if (world.Combatants.Count > before)
            {
                enemy = world.Combatants.Entities.ToArray().FirstOrDefault(e => !world.Residents.Has(e) && !world.Heroes.Has(e));
                break;
            }
        }

        layer.Sync();
        if (enemy == EntityId.None || !mode.TryEnemyFeet(enemy, out Vector2 feet))
        {
            return "command: no orc to attack (none put or not drawn)";
        }

        mode.View!.Camera.CenterOnWorld(feet);
        Vector2 at = mode.WorldToScreen(feet + new Vector2(0, -8));
        mode.Refresh();
        mode.SetSelection(mode.Squad.Select(m => m.Entity), add: false);
        if (mode.PickFighter(at) != EntityId.None)
        {
            GD.Print("Smoke command: a guard stands in front of the orc; the attack click is not checked");
            return Done();
        }

        if (mode.HintAt(at) != "ui.command.hint.attack")
        {
            return $"command: the hint over the orc is {mode.HintAt(at)}";
        }

        int pending = sim.PendingCommands.Count;
        Click(mode, at, MouseButton.Right);
        if (sim.PendingCommands.Skip(pending).Select(p => p.Command).OfType<UnitOrderCommand>().FirstOrDefault(c => c.Order == UnitOrder.Attack) is not { } attack
            || attack.Target != enemy || attack.Units.Count != mode.Selected.Count)
        {
            return "command: the right click on the orc did not send an attack on it";
        }

        return Done();
    }

    private static string? Done()
    {
        GD.Print("Smoke command: no mode, box, click, Shift/Ctrl/Alt, ground click selects only, chief selected and sent by the right click, WASD walk the chief (camera in the shelter), squads (Ctrl/Cmd+digit, digit, Shift+digit), badges (Ctrl/Shift+click adds, Ctrl+right click on macOS, disband asks), order on pause, hold, release, right click chief, follow from the ring, tower post, back to duty, Esc, alarm shelter, attack OK");
        return null;
    }

    // True when the commands queued since `pending` are squad commands only, the last one clearing squad `number`.
    private static bool OnlySquadCommands(CoreSimulation sim, int pending, int number)
    {
        List<ISimCommand> sent = [.. sim.PendingCommands.Skip(pending).Select(p => p.Command)];
        return sent.Count > 0 && sent.All(c => c is SetSquadCommand) && sent[^1] is SetSquadCommand { Units.Count: 0 } clear && clear.Number == number;
    }

    // A tower joined by a wall with stairs, and a barracks (24.10.2026): the raised top of the tower and the wall is picked
    // where it is drawn; a right click on the tower sends each guard to its own tower tile and they stand on it after walking;
    // a right click on the barracks sends them back to duty.
    private static string? CheckTower(CommandMode mode, CoreSimulation sim, GameWorld world, WorldView view)
    {
        if (!UiShots.TryPutGroup(sim, UiShots.TowerPost, [], out Rect2I area, out Dictionary<UiShots.Piece, EntityId> ids)
            || !ids.TryGetValue(UiShots.TowerPost[0], out EntityId towerId) || !ids.TryGetValue(UiShots.TowerPost[^1], out EntityId barracksId)
            || !world.Buildings.TryGet(towerId, out Building tower) || !world.Buildings.TryGet(barracksId, out Building barracks)
            || view.Chunks.Art is not { } art)
        {
            return "command: no flat place for the tower post";
        }

        sim.Step();
        var deck = new HashSet<(int, int)> { (tower.X, tower.Y), (tower.X + 1, tower.Y), (tower.X, tower.Y + 1), (tower.X + 1, tower.Y + 1) };
        if (world.Walls.Layer.At(((tower.Y + 1) * world.Size) + tower.X + 1).Kind != Core.Siege.WallTileKind.Tower)
        {
            return "command: the tower put for the check is not in the wall layer";
        }

        // The front tile of the deck and a wall top are picked where they are drawn; the flat picker lands further back.
        view.Camera.CenterOnTile(tower.X + 2, tower.Y + 2);
        Vector2 deckScreen = TopScreen(view, art, world, tower.X + 1, tower.Y + 1);
        if (!WorldPicker.TryPickStandTile(view, deckScreen, out int dx, out int dy) || (dx, dy) != (tower.X + 1, tower.Y + 1))
        {
            return $"command: the raised pick on the tower deck gave {dx},{dy}, expected {tower.X + 1},{tower.Y + 1}";
        }

        if (WorldPicker.TryPickTile(view, deckScreen, out int fx, out int fy) && (fx, fy) == (dx, dy))
        {
            return "command: the flat picker already hits the deck (the check does not test the raise)";
        }

        Vector2 wallScreen = TopScreen(view, art, world, area.Position.X + 3, area.Position.Y);
        if (!WorldPicker.TryPickStandTile(view, wallScreen, out int wx, out int wy) || (wx, wy) != (area.Position.X + 3, area.Position.Y))
        {
            return $"command: the raised pick on the wall top gave {wx},{wy}";
        }

        // Three guards, a right click on the tower: one station order (25.10.2026, Core), each guard onto its own tower tile.
        mode.Refresh();
        mode.SetSelection(mode.Squad.Select(m => m.Entity), add: false);
        List<EntityId> guards = [.. mode.Selected];
        string? hint = mode.HintAt(deckScreen);
        string expected = string.Create(CultureInfo.InvariantCulture, $"{guards.Count}/{guards.Count}");
        if (hint != "ui.command.hint.tower" || !mode.HintText(hint).Contains(expected, StringComparison.Ordinal))
        {
            return $"command: the hint over the tower is {hint} ({(hint is null ? string.Empty : mode.HintText(hint))})";
        }

        if (mode.HintAt(wallScreen) != "ui.command.hint.wall")
        {
            return $"command: the hint over the wall is {mode.HintAt(wallScreen)}";
        }

        int before = sim.PendingCommands.Count;
        Click(mode, deckScreen, MouseButton.Right, shift: false);
        List<CommandStationCommand> stations = [.. sim.PendingCommands.Skip(before).Select(p => p.Command).OfType<CommandStationCommand>()];
        if (stations is not [var station] || station.Building != towerId || station.Units.Count != guards.Count
            || sim.PendingCommands.Skip(before).Any(p => p.Command is UnitOrderCommand { Order: UnitOrder.Move }))
        {
            return $"command: the right click on the tower queued {stations.Count} station orders";
        }

        sim.Step();
        StepUntil(sim, () => guards.All(g => !world.Movers.Get(g).IsMoving && world.CombatOrders.TryGet(g, out CombatOrder o) && o.Kind == CombatOrderKind.Hold), 900);
        var stand = guards.Select(g => sim.Positions.Get(g)).Select(p => (p.TileX, p.TileY)).ToList();
        if (stand.Any(t => !deck.Contains(t)) || stand.Distinct().Count() != guards.Count)
        {
            return "command: the guards did not get onto the tower: " + string.Join(" ", stand.Select(t => $"{t.TileX},{t.TileY}"));
        }

        // The posts outlast the alarm (25.10.2026): the bell on and off, they stand where they stood.
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step(3);
        sim.Enqueue(new SetAlarmCommand(false));
        sim.Step(3);
        if (!guards.Select(g => sim.Positions.Get(g)).Select(p => (p.TileX, p.TileY)).SequenceEqual(stand) || !guards.All(world.CombatOrders.Has))
        {
            return "command: the posts on the tower did not outlast the alarm";
        }

        // A right click on the barracks: back to duty (the orders are dropped).
        mode.Refresh();
        mode.SetSelection(guards, add: false);
        Vector2 barracksScreen = TopScreen(view, art, world, barracks.X + 1, barracks.Y + 1);
        if (mode.HintAt(barracksScreen) != "ui.command.hint.barracks")
        {
            return $"command: the hint over the barracks is {mode.HintAt(barracksScreen)}";
        }

        before = sim.PendingCommands.Count;
        Click(mode, barracksScreen, MouseButton.Right, shift: false);
        if (sim.PendingCommands.Skip(before).Select(p => p.Command).OfType<UnitOrderCommand>().FirstOrDefault(c => c.Order == UnitOrder.Release) is not { } release
            || release.Units.Count != guards.Count)
        {
            return "command: the right click on the barracks did not send the guards back to duty";
        }

        sim.Step();
        if (guards.Any(world.CombatOrders.Has))
        {
            return "command: after the right click on the barracks a guard still has an order";
        }

        GD.Print($"Smoke command: tower post at {tower.X},{tower.Y}, guards on " + string.Join(" ", stand.Select(t => $"{t.TileX},{t.TileY}")));
        return null;
    }

    // Viewport point of the drawn top of a tile (its ground height and the fortification raise).
    private static Vector2 TopScreen(WorldView view, WorldArt art, GameWorld world, int x, int y)
    {
        (int px, int py) = Core.Geometry.IsoProjection.TileCenter(x, y);
        return view.Camera.WorldToScreen(new Vector2(px, py - WorldPicker.StandLift(world, art, x, y)));
    }

    // A passable tile `distance` tiles from the start (Chebyshev) on one of the eight directions.
    private static (int X, int Y) FarTile(CoreSimulation sim, Core.WorldGen.StartPoint start, int distance)
    {
        GameWorld world = sim.World!;
        for (int d = distance; d > 1; d--)
        {
            foreach ((int dx, int dy) in new[] { (1, 0), (0, 1), (-1, 0), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) })
            {
                int x = start.X + (dx * d);
                int y = start.Y + (dy * d);
                if (world.Pathfinder.Grid.IsPassable(x, y))
                {
                    return (x, y);
                }
            }
        }

        return (start.X, start.Y);
    }

    private static void StepUntil(CoreSimulation sim, Func<bool> done, int limit)
    {
        for (int i = 0; i < limit && !done(); i++)
        {
            sim.Step();
        }
    }

    // Sum of tile distances (Chebyshev) of the fighters from the goal.
    private static long Distance(CoreSimulation sim, IReadOnlyList<EntityId> fighters, int x, int y)
    {
        long sum = 0;
        foreach (EntityId f in fighters)
        {
            if (sim.Positions.TryGet(f, out Position p))
            {
                sum += Math.Max(Math.Abs(p.TileX - x), Math.Abs(p.TileY - y));
            }
        }

        return sum;
    }

    // A passable tile at least six tiles from the start that the picker returns for a point on screen (found by sampling the screen).
    private static bool FindGroundTarget(CoreSimulation sim, WorldView view, Core.WorldGen.StartPoint start, out int tx, out int ty, out Vector2 screen)
    {
        GameWorld world = sim.World!;
        Vector2 size = view.GetViewportRect().Size;
        for (float y = 60; y < size.Y - 60; y += 20)
        {
            for (float x = 60; x < size.X - 60; x += 20)
            {
                var at = new Vector2(x, y);
                if (WorldPicker.TryPickTile(view, at, out int px, out int py) && world.Pathfinder.Grid.IsPassable(px, py)
                    && Math.Max(Math.Abs(px - start.X), Math.Abs(py - start.Y)) >= 6)
                {
                    tx = px;
                    ty = py;
                    screen = at;
                    return true;
                }
            }
        }

        tx = ty = 0;
        screen = default;
        return false;
    }

    private static void Press(CommandMode mode, Key key, bool ctrl = false, bool shift = false, bool meta = false) =>
        mode._UnhandledInput(new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = true, CtrlPressed = ctrl, ShiftPressed = shift, MetaPressed = meta });

    private static void Click(CommandMode mode, Vector2 at, MouseButton button, bool shift = false, bool ctrl = false, bool alt = false)
    {
        mode._UnhandledInput(new InputEventMouseButton { Position = at, ButtonIndex = button, Pressed = true, ShiftPressed = shift, CtrlPressed = ctrl, AltPressed = alt });
        mode._UnhandledInput(new InputEventMouseButton { Position = at, ButtonIndex = button, Pressed = false, ShiftPressed = shift, CtrlPressed = ctrl, AltPressed = alt });
    }

    private static void Drag(CommandMode mode, Vector2 from, Vector2 to)
    {
        mode._UnhandledInput(new InputEventMouseButton { Position = from, ButtonIndex = MouseButton.Left, Pressed = true });
        mode._UnhandledInput(new InputEventMouseMotion { Position = (from + to) / 2 });
        mode._UnhandledInput(new InputEventMouseMotion { Position = to });
        mode._UnhandledInput(new InputEventMouseButton { Position = to, ButtonIndex = MouseButton.Left, Pressed = false });
    }

    // A press on the badge of squad `number` as the button's gui input sees it (the plain left click is the button's Pressed).
    private static void BadgeClick(SquadStrip strip, int number, MouseButton button, bool ctrl = false, bool shift = false) =>
        strip.BadgeOf(number)?.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton { ButtonIndex = button, Pressed = true, CtrlPressed = ctrl, ShiftPressed = shift });
}
