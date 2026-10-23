using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Geometry;
using Core.Heroes;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// Command mode of the smoke test (M4, slice C5, FR-WAR-02, FR-WAR-14, FR-UI-11): three guards stand in a new game. Tab
/// switches to command mode and back; a box selects the guards, the panel lists them; a right click on the ground, given while
/// the game is paused, waits in the queue as a marker and sends the guards walking when the game runs; H and R hold and
/// release them; a group is stored with Ctrl+1 and recalled with 1; ringing the alarm switches to command mode with the hero
/// in the shelter, ending it switches back. The input goes through the mode's own <c>_UnhandledInput</c> with synthesized
/// events. Returns null when everything passed, otherwise the reason.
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

        // Tab: hero mode to command mode and back.
        Press(mode, Key.Tab);
        panel.Refresh();
        if (mode.Mode != InputMode.Command || !panel.BodyShown || !root.InputState.CommandModeActive)
        {
            return $"command: Tab did not open command mode ({mode.Mode})";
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
        if (panel.RowCount != mode.Selected.Count)
        {
            return $"command: the panel lists {panel.RowCount} rows for {mode.Selected.Count} selected";
        }

        // Clicking a single guard selects only it; Shift adds the next one.
        Vector2 first = mode.ScreenOf(guards[0]);
        Click(mode, first, MouseButton.Left, shift: false);
        if (mode.Selected.Count != 1)
        {
            return $"command: a click on a guard selected {mode.Selected.Count} fighters";
        }

        Click(mode, mode.ScreenOf(guards[1]), MouseButton.Left, shift: true);
        if (mode.Selected.Count < 2)
        {
            return "command: Shift did not add a guard";
        }

        // Group: Ctrl+1 stores, an empty click clears, 1 recalls.
        int stored = mode.Selected.Count;
        Press(mode, Key.Key1, ctrl: true);
        mode.ClearSelection();
        Press(mode, Key.Key1);
        if (mode.Selected.Count != stored)
        {
            return $"command: group 1 recalled {mode.Selected.Count} fighters, stored {stored}";
        }

        // All three guards, then a right click on the ground while the game is paused.
        Drag(mode, min - new Vector2(30, 30), max + new Vector2(30, 30), shift: false);
        host.Scheduler.IsPaused = true;
        if (!FindGroundTarget(sim, view, start, out int tx, out int ty, out Vector2 targetScreen))
        {
            return "command: no ground tile to click on";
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

        // Tab back, then the alarm: command mode opens by itself and the hero sits in the shelter.
        Press(mode, Key.Tab);
        if (mode.Mode != InputMode.Hero || mode.Selected.Count != 0)
        {
            return "command: leaving command mode kept the selection";
        }

        host.Send(new SetAlarmCommand(true));
        sim.Step();
        mode._Process(0);
        if (mode.Mode != InputMode.Command)
        {
            return "command: the alarm did not open command mode";
        }

        sim.Step(3);
        if (!AlarmRules.IsHeroSheltered(world, world.HeroEntity))
        {
            return "command: the hero is not in the shelter in command mode";
        }

        host.Send(new SetAlarmCommand(false));
        sim.Step();
        mode._Process(0);
        if (mode.Mode != InputMode.Hero)
        {
            return "command: the end of the alarm did not close command mode";
        }

        GD.Print("Smoke command: Tab, box, click, group, order on pause, walk, hold, release, alarm OK");
        return null;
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
