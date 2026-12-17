using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Sim;
using Core.Siege;
using Game.Sim;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;
using Piece = Game.Gameplay.UiShots.Piece;

namespace Game.Gameplay;

/// <summary>
/// The interactive dev scenario <c>tools/run.sh -- --autostart --dev-siege</c>: after a new game starts it puts a developed, fortified
/// town into the world (a closed ring of level-2 stone walls with a gate and corner towers, houses, storage, barracks, a siege workshop,
/// fields, a campfire), fills the stores, spawns residents, guards and archers, and launches an orc test raid with catapults at the
/// gate, at once or after <c>--dev-siege-delay=N</c> seconds of real time. Unlike <see cref="UiShots"/> the game keeps running and the UI stays: nothing is paused, hidden or quit. A dev shortcut: the
/// buildings are put in finished (no era, no cost, no builders), through the helpers of the review shots.
/// </summary>
public partial class DevSiegeScenario : Node
{
    private const int WarmupFrames = 10;
    private const string RaidCommand = "raidtest 12 auto ram catapult=2";

    // Priority of the interior cells, the ones nearest to the gate first.
    private static readonly string[] _interior =
    [
        "barracks", "storage", "campfire", "siege_workshop", "house", "house", "smelter", "forge", "field", "wheat_field", "sawmill", "house",
        "house", "bakery", "mill", "house", "market", "stonecutter", "house", "house", "house", "house", "house", "house", "house",
        "house", "house", "house", "house",
    ];

    private GameRoot _root = null!;
    private SimulationHost _host = null!;

    /// <summary>Starts the scenario a few frames from now.</summary>
    public void Start(GameRoot root, SimulationHost host)
    {
        _root = root;
        _host = host;
        // A statement lambda: `() => _ = RunAsync()` would return the Task, which Godot cannot convert to a Variant.
        Callable.From(() => { _ = RunAsync(); }).CallDeferred();
    }

    private async Task RunAsync()
    {
        try
        {
            for (int i = 0; i < WarmupFrames; i++)
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }

            if (!Setup())
            {
                return;
            }

            int delay = GameSettings.DevSiegeDelaySeconds;
            if (delay > 0)
            {
                GD.Print($"DEV_SIEGE: the raid starts in {delay} s");
                await ToSignal(GetTree().CreateTimer(delay), SceneTreeTimer.SignalName.Timeout);
            }

            LaunchRaid();
        }
        catch (Exception e)
        {
            GD.PushError($"DEV_SIEGE failed: {e}");
        }
    }

    private bool Setup()
    {
        if (_host.Simulation is not { World: { } world } sim)
        {
            GD.PushError("DEV_SIEGE: no running simulation");
            return false;
        }

        _host.Send(new RevealAllCommand());
        sim.Step();

        // The biggest ring that finds flat ground, then a smaller one.
        Piece[]? pieces = null;
        Rect2I area = default;
        Dictionary<Piece, EntityId> ids = [];
        int gateX = 0, gateY = 0, towerCount = 0;
        foreach ((int w, int h) in new[] { (34, 26), (24, 20) })
        {
            Piece[] candidate = Town(w, h);
            if (UiShots.TryPutGroup(sim, candidate, [], out area, out ids))
            {
                pieces = candidate;
                gateX = (w / 2) - 1;
                gateY = h - 1;
                break;
            }
        }

        if (pieces is null)
        {
            GD.PushError("DEV_SIEGE: no flat place for the town");
            return false;
        }

        foreach ((Piece piece, EntityId id) in ids)
        {
            if (piece.Id is "wall" or "gate" or "tower")
            {
                Fortifications.EnsureDurability(sim, id);
            }
        }

        // Plenty of everything for building, feeding and arming.
        foreach ((string item, int count) in new[] { ("wood", 400), ("lumber", 200), ("stone", 400), ("ingot", 100), ("food", 300) })
        {
            _host.Send(new GiveItemCommand(item, count));
        }

        for (int i = 0; i < 20; i++)
        {
            _host.Send(new SpawnResidentCommand(string.Empty));
        }

        for (int i = 0; i < 8; i++)
        {
            _host.Send(new SpawnResidentCommand("guard"));
        }

        for (int i = 0; i < 6; i++)
        {
            _host.Send(new SpawnResidentCommand("archer"));
        }

        EntityId hero = world.HeroEntity;
        sim.Positions.Get(hero) = CoreSimulation.TileCenter(area.Position.X + gateX, area.Position.Y + gateY - 3);
        world.Movers.Get(hero) = Core.Heroes.Mover.Idle;
        sim.Step(10);

        // Garrisons: the spawned guards join the barracks, the archers the towers (as the bots recruit); the archers stand on the
        // towers, four guards on the wall by the gate.
        List<EntityId> towers = [.. ids.Where(p => p.Key.Id == "tower").Select(p => p.Value)];
        towerCount = towers.Count;
        var stationed = new HashSet<EntityId>();
        foreach (EntityId barracks in ids.Where(p => p.Key.Id == "barracks").Select(p => p.Value))
        {
            UiShots.FillGarrison(_host, barracks, 8, stationed);
        }

        foreach (EntityId tower in towers)
        {
            UiShots.FillGarrison(_host, tower, 2, stationed);
        }

        List<EntityId> guards = UnitsOf(sim, "unit_guard");
        List<EntityId> archers = UnitsOf(sim, "unit_archer");
        for (int i = 0; i < archers.Count && towers.Count > 0; i++)
        {
            _host.Send(new CommandStationCommand(new UnitSelection([archers[i]]), towers[i % towers.Count]));
        }

        Piece gatePiece = ids.First(p => p.Key.Id == "gate").Key;
        List<EntityId> gateWalls = [.. new[] { gatePiece.X - 2, gatePiece.X - 1, gatePiece.X + 2, gatePiece.X + 3 }
            .Select(x => ids.FirstOrDefault(p => p.Key.Id == "wall" && p.Key.Y == gatePiece.Y && p.Key.X == x).Value)];
        for (int i = 0; i < guards.Count && i < gateWalls.Count; i++)
        {
            if (gateWalls[i] != EntityId.None)
            {
                _host.Send(new CommandStationCommand(new UnitSelection([guards[i]]), gateWalls[i]));
            }
        }

        sim.Step(5);

        // No other scene or raid letter takes the camera away; the scheduler keeps running.
        if (_root.Director is { } director)
        {
            director.Enabled = false;
        }

        EntityId gate = ids.First(p => p.Key.Id == "gate").Value;
        Building g = world.Buildings.Get(gate);
        if (UiShots.FindView(_root) is { } view)
        {
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(g.X, g.Y);
        }

        GD.Print($"DEV_SIEGE built {ids.Count} pieces in {area} (gate {g.X},{g.Y}, {towerCount} towers, {world.Residents.Count} residents, "
            + $"{guards.Count} guards, {archers.Count} archers)");
        return true;
    }

    // Sends the orc test raid at the gate.
    private void LaunchRaid()
    {
        Core.DevConsole.ConsoleResult console = _host.Console.Execute(RaidCommand);
        string result = (console.Success ? "ok: " : "failed: ") + string.Join(" | ", console.Lines);
        GD.Print($"DEV_SIEGE '{RaidCommand}' -> {result}");
    }

    // The player's units of one combat unit definition (spawned as residents by the profession of the same name).
    private static List<EntityId> UnitsOf(CoreSimulation sim, string unitId)
    {
        GameWorld world = sim.World!;
        return [.. world.Residents.Entities.ToArray().Where(e => world.Combatants.TryGet(e, out Combatant c) && sim.Content.Get(c.Unit).Id == unitId)];
    }

    // The town: a closed ring of stone walls (level 2) w x h with towers in the corners, a gate in the south side, stairs up to the
    // walls from inside, and the buildings in a grid either side of the lane from the gate (cells of four tiles, one-tile alleys).
    private static Piece[] Town(int w, int h)
    {
        var pieces = new List<Piece>
        {
            new("tower", 0, 0, Level: 2), new("tower", w - 2, 0, Level: 2), new("tower", 0, h - 2, Level: 2), new("tower", w - 2, h - 2, Level: 2),
        };
        int gateX = (w / 2) - 1;
        for (int x = 2; x < w - 2; x++)
        {
            pieces.Add(new("wall", x, 0, Level: 2));
            if (x < gateX || x > gateX + 1)
            {
                pieces.Add(new("wall", x, h - 1, Level: 2));
            }
        }

        pieces.Add(new("gate", gateX, h - 1, Level: 2));
        for (int y = 2; y < h - 2; y++)
        {
            pieces.Add(new("wall", 0, y, Level: 2));
            pieces.Add(new("wall", w - 1, y, Level: 2));
        }

        // Stairs up to the walls from inside: the sides, the north side and beside the gate.
        foreach ((int x, int y) in new[] { (1, 4), (w - 2, 4), (1, h - 5), (w - 2, h - 5), (8, 1), (w - 9, 1), (gateX - 2, h - 2), (gateX + 3, h - 2) })
        {
            pieces.Add(new("wall_stairs", x, y));
        }

        var cells = new List<(int X, int Y)>();
        for (int y = h - 7; y >= 3; y -= 4)
        {
            for (int x = gateX - 5; x >= 3; x -= 4)
            {
                cells.Add((x, y));
            }

            for (int x = gateX + 4; x + 2 <= w - 3; x += 4)
            {
                cells.Add((x, y));
            }
        }

        for (int i = 0; i < cells.Count && i < _interior.Length; i++)
        {
            pieces.Add(new(_interior[i], cells[i].X, cells[i].Y));
        }

        return [.. pieces];
    }
}
