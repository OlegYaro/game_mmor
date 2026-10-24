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
/// Command mode of the smoke test (M4, slice C5, FR-WAR-02, FR-WAR-14, FR-UI-11; reworked controls 24.10.2026): three guards
/// stand in a new game. Tab switches to command mode and back (without an alarm the hero stays out); a box selects the guards,
/// the panel lists them as cards; a click on a guard (feet or head) selects it, Shift adds and takes out; "all guards" and
/// "all fighters" take every guard; the "save as group" button and Ctrl+digit store groups (a guard saved into squad 2 leaves
/// squad 1), the digits recall them, a click on a squad member selects its squad and Alt+click only it, the squad badges by the
/// minimap select and (right button) disband, Ctrl+digit with nobody selected disbands; a right
/// click on the ground, given while the game is paused, waits in the queue as a marker (the hint at the cursor said "go here")
/// and sends the guards walking when the game runs; the "move" button plus a left click gives the same order, the right button
/// drops the armed button; H and R hold and release; G (the panel's button) puts the guards into the hero's squad and they keep
/// up with the walking hero; on a tower joined by a wall with stairs the raised deck and wall top are picked where they are
/// drawn, a right click on the tower sends each guard to its own deck tile and they get there, a right click on a barracks sends
/// them back to duty; ringing the alarm switches to command mode with the hero in the shelter, G still works then and
/// says the guards gather at the shelter; ending it switches back. The input goes through the mode's own
/// <c>_UnhandledInput</c> with synthesized events. Returns null when everything passed, otherwise the reason.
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
        if (root.CommandMode is not { View: { } view } mode || root.CommandPanel is not { } panel || root.CommandOverlay is null)
        {
            return "command: the command mode, its panel or its overlay is missing";
        }

        var toasts = new List<string>();
        host.Toast += toasts.Add;
        try
        {
            return RunChecks(host, root, mode, panel, view, toasts);
        }
        finally
        {
            host.Toast -= toasts.Add;
        }
    }

    private static string? RunChecks(SimulationHost host, GameRoot root, CommandMode mode, CommandPanel panel, WorldView view, List<string> toasts)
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
        panel.Refresh();
        if (mode.Mode != InputMode.Hero || panel.BodyShown || mode.Squad.Count != 0)
        {
            return $"command: the game does not start in hero mode ({mode.Mode}, squad {mode.Squad.Count})";
        }

        // Tab: hero mode to command mode and back. Without an alarm the hero stays out of the shelter.
        Press(mode, Key.Tab);
        panel.Refresh();
        if (mode.Mode != InputMode.Command || !panel.BodyShown || !root.InputState.CommandModeActive)
        {
            return $"command: Tab did not open command mode ({mode.Mode})";
        }

        sim.Step(2);
        if (AlarmRules.IsHeroSheltered(world, world.HeroEntity))
        {
            return "command: command mode without an alarm sent the hero to the shelter";
        }

        if (!panel.NoneShown)
        {
            return "command: with nobody selected the panel must say what to click";
        }

        Press(mode, Key.Tab);
        panel.Refresh();
        if (mode.Mode != InputMode.Hero || panel.BodyShown)
        {
            return "command: a second Tab did not return to hero mode";
        }

        Press(mode, Key.Tab);
        if (mode.Squad.Count < Guards)
        {
            return $"command: the squad has {mode.Squad.Count} fighters, expected at least {Guards}";
        }

        // A box over the guards (the hero, if it is in the box, is selected as well).
        var guards = mode.Squad.Where(m => m.Role != SquadRole.Hero).ToList();
        Vector2 min = new(float.MaxValue, float.MaxValue);
        Vector2 max = new(float.MinValue, float.MinValue);
        foreach (SquadMember g in guards)
        {
            Vector2 at = mode.ScreenOf(g);
            min = new Vector2(Math.Min(min.X, at.X), Math.Min(min.Y, at.Y));
            max = new Vector2(Math.Max(max.X, at.X), Math.Max(max.Y, at.Y));
        }

        Drag(mode, min - new Vector2(30, 30), max + new Vector2(30, 30), shift: false);
        foreach (SquadMember g in guards)
        {
            if (!mode.Selected.Contains(g.Entity))
            {
                return "command: the box missed a guard";
            }
        }

        panel.Refresh();
        if (panel.RowCount != mode.Selected.Count || panel.NoneShown)
        {
            return $"command: the panel lists {panel.RowCount} cards for {mode.Selected.Count} selected";
        }

        // A click on a guard selects only it (its feet or its head: the whole body takes the click); Shift adds the next one
        // and Shift on a selected one takes it out again.
        string? click = CheckClicks(mode, guards);
        if (click is not null)
        {
            return click;
        }

        // Quick selection: "all guards" and "all fighters" take every guard, never the hero.
        mode.ClearSelection();
        panel.Refresh();
        panel.AllGuardsButton.EmitSignal(BaseButton.SignalName.Pressed);
        if (mode.Selected.Count != guards.Count || mode.Selected.Contains(world.HeroEntity))
        {
            return $"command: All guards selected {mode.Selected.Count} of {guards.Count}";
        }

        mode.ClearSelection();
        panel.AllFightersButton.EmitSignal(BaseButton.SignalName.Pressed);
        if (mode.Selected.Count != guards.Count)
        {
            return $"command: All fighters selected {mode.Selected.Count} of {guards.Count}";
        }

        // Groups: the panel's button stores the selection as group 1 and shows a button for it; 1 recalls it; Ctrl+2 stores
        // one guard as group 2.
        string? groups = CheckGroups(mode, panel, guards) ?? CheckSquads(root, mode, sim, guards);
        if (groups is not null)
        {
            return groups;
        }

        // All three guards, then a right click on the ground while the game is paused: the hint at the cursor says so.
        mode.SelectFiltered(SquadFilter.Guards);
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
        Click(mode, targetScreen, MouseButton.Right, shift: false);
        CommandMoveCommand? move = sim.PendingCommands.Skip(pendingBefore).Select(p => p.Command).OfType<CommandMoveCommand>().FirstOrDefault();
        if (move is null || move.Units.Count != mode.Selected.Count)
        {
            return $"command: the right click queued {(move is null ? "no move" : move.Units.Count + " fighters")}";
        }

        var ghosts = new List<OrderGhost>();
        mode.CollectGhosts(ghosts);
        if (ghosts.Count(g => g.Pending && g.Kind == CombatOrderKind.Move) != mode.Selected.Count)
        {
            return $"command: {ghosts.Count} order markers, expected {mode.Selected.Count} pending moves";
        }

        if (mode.LastOrder.Kind != CombatOrderKind.Move)
        {
            return "command: the right click did not flash the order";
        }

        // The game runs on: the guards walk to the goal and the markers turn from waiting into carried orders.
        host.Scheduler.IsPaused = false;
        long before = Distance(sim, mode.Selected, move.X, move.Y);
        sim.Step(WalkTicks);
        mode.Refresh();
        long after = Distance(sim, mode.Selected, move.X, move.Y);
        if (after >= before)
        {
            return $"command: the guards did not come closer to ({tx}, {ty}): {before} -> {after}";
        }

        mode.CollectGhosts(ghosts);
        if (ghosts.Any(g => g.Pending) || !ghosts.Any(g => g.Kind == CombatOrderKind.Move))
        {
            return "command: the order markers did not turn into carried orders";
        }

        // The "move" button, then a left click on the ground: the same order; the button lets go after it.
        string? tool = CheckMoveButton(mode, panel, sim, targetScreen);
        if (tool is not null)
        {
            return tool;
        }

        // H holds, R releases.
        Press(mode, Key.H);
        sim.Step();
        mode.Refresh();
        if (mode.Squad.Any(m => mode.Selected.Contains(m.Entity) && (!m.HasOrder || m.Order.Kind != CombatOrderKind.Hold)))
        {
            return "command: H did not hold the selected guards";
        }

        Press(mode, Key.R);
        sim.Step();
        mode.Refresh();
        if (mode.Squad.Any(m => mode.Selected.Contains(m.Entity) && m.HasOrder))
        {
            return "command: R did not release the selected guards";
        }

        // The hero's squad: G sends the selected guards after the hero (the hero in the selection is left out); in hero mode
        // the hero walks and they keep close.
        string? follow = CheckFollow(host, mode, panel, sim, world, start) ?? CheckTower(mode, sim, world, view);
        if (follow is not null)
        {
            return follow;
        }

        // Tab back, then the alarm: command mode opens by itself and the hero sits in the shelter; G still works then.
        Press(mode, Key.Tab);
        if (mode.Mode != InputMode.Hero || mode.Selected.Count != 0)
        {
            return "command: leaving command mode kept the selection";
        }

        return CheckAlarm(host, mode, sim, world, guards.Count, toasts);
    }

    private static string? CheckClicks(CommandMode mode, List<SquadMember> guards)
    {
        // Guards may stand on one tile: the one drawn in front takes the click, so the expected fighter is asked from the picker.
        Vector2 feet = mode.WorldToScreen(mode.FeetOf(guards[0]));
        EntityId first = mode.PickFighter(feet);
        Click(mode, feet, MouseButton.Left, shift: false);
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

    private static string? CheckGroups(CommandMode mode, CommandPanel panel, List<SquadMember> guards)
    {
        panel.SaveGroupButton.EmitSignal(BaseButton.SignalName.Pressed);
        panel.Refresh();
        if (mode.GroupSize(1) != guards.Count || panel.GroupButtonCount != 1)
        {
            return $"command: the save button stored {mode.GroupSize(1)} fighters, {panel.GroupButtonCount} group buttons";
        }

        // Ctrl+2 with one guard: it leaves squad 1 (a fighter is in one squad only).
        mode.SetSelection([guards[0].Entity], add: false);
        Press(mode, Key.Key2, ctrl: true);
        if (mode.GroupOf(guards[0].Entity) != 2 || mode.GroupSize(1) != guards.Count - 1)
        {
            return $"command: Ctrl+2 left the guard in squad {mode.GroupOf(guards[0].Entity)}, squad 1 has {mode.GroupSize(1)}";
        }

        mode.ClearSelection();
        Press(mode, Key.Key1);
        if (mode.Selected.Count != guards.Count - 1 || mode.Selected.Contains(guards[0].Entity))
        {
            return $"command: group 1 recalled {mode.Selected.Count} fighters, expected {guards.Count - 1}";
        }

        Press(mode, Key.Key2);
        panel.Refresh();
        if (mode.Selected.Count != 1 || mode.Selected[0] != guards[0].Entity || panel.GroupButtonCount != 2)
        {
            return $"command: group 2 recalled {mode.Selected.Count} fighters, {panel.GroupButtonCount} group buttons";
        }

        // 25.10.2026: the squads live in Core (set_squad), so they are in the save; after a tick Core holds the same two.
        CoreSimulation sim = mode.Simulation!;
        sim.Step();
        mode.SyncGroups(force: true);
        if (Squads.Of(sim).Count != 2 || Squads.Members(sim, 2) is not [var only] || only != guards[0].Entity || mode.GroupSize(1) != guards.Count - 1)
        {
            return $"command: Core holds {Squads.Of(sim).Count} squads after Ctrl+1 and Ctrl+2 ({string.Join(" ", Squads.Of(sim).Select(s => $"{s.Number}:{s.Units.Count}"))})";
        }

        return null;
    }

    // Squads by clicks (24.10.2026): a click on a member selects its squad, Alt+click only it; the badges by the minimap select
    // and (right button) disband; Ctrl+digit with nobody selected disbands. Squads 1 (two guards) and 2 (one) exist on entry.
    private static string? CheckSquads(GameRoot root, CommandMode mode, CoreSimulation sim, List<SquadMember> guards)
    {
        if (root.SquadStrip is not { } strip)
        {
            return "command: the squad strip is missing";
        }

        // A guard of squad 1 that the picker returns at its feet (guards may stand on one tile).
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
        Click(mode, feet, MouseButton.Left, shift: false);
        if (mode.Selected.Count != mode.GroupSize(1) || mode.Selected.Any(e => mode.GroupOf(e) != 1))
        {
            return $"command: a click on a squad member selected {mode.Selected.Count}, squad 1 has {mode.GroupSize(1)}";
        }

        if (mode.HintAt(feet) != "ui.command.hint.fighter_squad" || !mode.HintText("ui.command.hint.fighter_squad").Contains('1', StringComparison.Ordinal))
        {
            return $"command: the hint over a squad member is {mode.HintAt(feet)}";
        }

        AltClick(mode, feet);
        if (mode.Selected.Count != 1 || mode.Selected[0] != member)
        {
            return $"command: Alt+click on a squad member selected {mode.Selected.Count} fighters";
        }

        // The strip: one badge per squad; a click selects the squad, the right button disbands it.
        strip.Refresh();
        if (!strip.Visible || strip.BadgeCount != 2 || strip.BadgeOf(1) is not { } one || strip.BadgeOf(2) is not { } two)
        {
            return $"command: the squad strip shows {strip.BadgeCount} badges (visible {strip.Visible}), expected 2";
        }

        mode.ClearSelection();
        one.EmitSignal(BaseButton.SignalName.Pressed);
        if (mode.Selected.Count != mode.GroupSize(1) || mode.Selected.Count == 0)
        {
            return $"command: the badge of squad 1 selected {mode.Selected.Count} fighters";
        }

        int pending = sim.PendingCommands.Count;
        two.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true });
        strip.Refresh();
        if (mode.GroupSize(2) != 0 || strip.BadgeCount != 1 || !OnlySquadCommands(sim, pending, 2))
        {
            return $"command: the right button on badge 2 left {mode.GroupSize(2)} fighters, {strip.BadgeCount} badges";
        }

        // Ctrl+1 with nobody selected disbands squad 1 (only clear_squad is sent, no order).
        mode.ClearSelection();
        Press(mode, Key.Key1, ctrl: true);
        strip.Refresh();
        if (mode.GroupSize(1) != 0 || strip.Visible || !OnlySquadCommands(sim, pending, 1) || guards.Any(g => mode.GroupOf(g.Entity) != 0))
        {
            return $"command: Ctrl+1 with nobody selected left squad 1 with {mode.GroupSize(1)} (strip visible {strip.Visible})";
        }

        return null;
    }

    // True when the commands queued since `pending` are squad commands only, the last one clearing squad `number`.
    private static bool OnlySquadCommands(CoreSimulation sim, int pending, int number)
    {
        List<ISimCommand> sent = [.. sim.PendingCommands.Skip(pending).Select(p => p.Command)];
        return sent.Count > 0 && sent.All(c => c is ClearSquadCommand or SetSquadCommand) && sent[^1] is ClearSquadCommand clear && clear.Number == number;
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
        mode.SelectFiltered(SquadFilter.Guards);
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
            || sim.PendingCommands.Skip(before).Any(p => p.Command is CommandMoveCommand))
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
        if (sim.PendingCommands.Skip(before).Select(p => p.Command).OfType<CommandReleaseCommand>().FirstOrDefault() is not { } release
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

    private static string? CheckMoveButton(CommandMode mode, CommandPanel panel, CoreSimulation sim, Vector2 ground)
    {
        panel.Refresh();
        panel.MoveButton.EmitSignal(BaseButton.SignalName.Pressed);
        if (mode.Tool != CommandTool.Move || mode.HintAt(ground) != "ui.command.hint.tool_move")
        {
            return $"command: the move button did not arm the move ({mode.Tool})";
        }

        int pendingBefore = sim.PendingCommands.Count;
        Click(mode, ground, MouseButton.Left, shift: false);
        if (!sim.PendingCommands.Skip(pendingBefore).Any(p => p.Command is CommandMoveCommand) || mode.Tool != CommandTool.Select || mode.Selected.Count == 0)
        {
            return $"command: a left click with the move button gave no move or kept the button ({mode.Tool}, {mode.Selected.Count} selected)";
        }

        // The right button lets an armed button go without an order.
        panel.MoveButton.EmitSignal(BaseButton.SignalName.Pressed);
        pendingBefore = sim.PendingCommands.Count;
        Click(mode, ground, MouseButton.Right, shift: false);
        if (mode.Tool != CommandTool.Select || sim.PendingCommands.Count != pendingBefore)
        {
            return "command: the right button did not drop the armed move button";
        }

        sim.Step();
        return null;
    }

    private static string? CheckFollow(SimulationHost host, CommandMode mode, CommandPanel panel, CoreSimulation sim, GameWorld world, Core.WorldGen.StartPoint start)
    {
        mode.Refresh();
        mode.SetSelection(mode.Squad.Select(m => m.Entity), add: false);
        if (!mode.Selected.Contains(world.HeroEntity))
        {
            return "command: the hero out of the shelter must be in the squad";
        }

        panel.Refresh();
        panel.FollowButton.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step();
        mode.Refresh();
        int followers = mode.HeroSquadCount;
        var guards = mode.Squad.Where(m => m.Role != SquadRole.Hero).Select(m => m.Entity).ToList();
        if (followers != guards.Count || world.CombatOrders.Has(world.HeroEntity))
        {
            return $"command: G gave {followers} of {guards.Count} guards the follow order";
        }

        panel.Refresh();
        if (!panel.StatusText.Contains(followers.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            return "command: the panel does not show how many follow the hero: " + panel.StatusText;
        }

        // Back to the hero: it walks away, the squad keeps up.
        Press(mode, Key.Tab);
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

        Press(mode, Key.Tab);
        mode.Refresh();
        mode.SelectFiltered(SquadFilter.HeroSquad);
        if (mode.Selected.Count != guards.Count)
        {
            return $"command: the hero's squad button selected {mode.Selected.Count} of {guards.Count}";
        }

        Press(mode, Key.R);
        sim.Step();
        return null;
    }

    private static string? CheckAlarm(SimulationHost host, CommandMode mode, CoreSimulation sim, GameWorld world, int guards, List<string> toasts)
    {
        host.Send(new SetAlarmCommand(true));
        sim.Step();
        mode._Process(0);
        if (mode.Mode != InputMode.Command)
        {
            return "command: the alarm did not open command mode";
        }

        StepUntil(sim, () => world.Heroes.Get(world.HeroEntity).Activity == HeroActivity.Sheltered, 400);
        if (!AlarmRules.IsHeroSheltered(world, world.HeroEntity))
        {
            return "command: the hero is not in the shelter in command mode";
        }

        mode.Refresh();
        mode.SelectFiltered(SquadFilter.Guards);
        toasts.Clear();
        Press(mode, Key.G);
        sim.Step();
        mode._Process(0);
        mode.Refresh();
        if (mode.HeroSquadCount != guards)
        {
            return $"command: G with the hero in the shelter gave {mode.HeroSquadCount} of {guards} guards the follow order";
        }

        if (!toasts.Contains("ui.command.note.hero_sheltered"))
        {
            return "command: G with the hero in the shelter did not say where the guards go (" + string.Join(", ", toasts) + ")";
        }

        host.Send(new SetAlarmCommand(false));
        sim.Step();
        mode._Process(0);
        if (mode.Mode != InputMode.Hero)
        {
            return "command: the end of the alarm did not close command mode";
        }

        GD.Print("Smoke command: Tab, box, click, Shift toggle, all guards, groups, squads by click and badges, disband, order on pause, move button, hold, release, hero squad, tower post, back to duty, follow in shelter, alarm OK");
        return null;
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

    private static void Press(CommandMode mode, Key key, bool ctrl = false) =>
        mode._UnhandledInput(new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = true, CtrlPressed = ctrl });

    private static void AltClick(CommandMode mode, Vector2 at)
    {
        mode._UnhandledInput(new InputEventMouseButton { Position = at, ButtonIndex = MouseButton.Left, Pressed = true, AltPressed = true });
        mode._UnhandledInput(new InputEventMouseButton { Position = at, ButtonIndex = MouseButton.Left, Pressed = false, AltPressed = true });
    }

    private static void Click(CommandMode mode, Vector2 at, MouseButton button, bool shift)
    {
        mode._UnhandledInput(new InputEventMouseButton { Position = at, ButtonIndex = button, Pressed = true, ShiftPressed = shift });
        mode._UnhandledInput(new InputEventMouseButton { Position = at, ButtonIndex = button, Pressed = false, ShiftPressed = shift });
    }

    private static void Drag(CommandMode mode, Vector2 from, Vector2 to, bool shift)
    {
        mode._UnhandledInput(new InputEventMouseButton { Position = from, ButtonIndex = MouseButton.Left, Pressed = true, ShiftPressed = shift });
        mode._UnhandledInput(new InputEventMouseMotion { Position = (from + to) / 2 });
        mode._UnhandledInput(new InputEventMouseMotion { Position = to });
        mode._UnhandledInput(new InputEventMouseButton { Position = to, ButtonIndex = MouseButton.Left, Pressed = false, ShiftPressed = shift });
    }
}
