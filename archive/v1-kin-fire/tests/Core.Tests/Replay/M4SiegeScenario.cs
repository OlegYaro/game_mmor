using Core.Buildings;
using Core.Entities;
using Core.Replay;
using Core.Siege;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Replay;

/// <summary>
/// The slice C4 scenario (golden <c>scenario_m4_siege</c>, ADR 0014 С4 acceptance): on a new 64² game the hero receives
/// wood and stone, places a campfire, six residents are spawned, a town hall replaces the campfire (village), and a 9×9
/// palisade ring is built around the hall tile by tile (a 4-connected line, one <c>place_building</c> per tile) with a
/// wooden gate in the south side, stairs onto the wall and a wooden tower inside; two archers are spawned and put on the
/// tower (24.10.2026: a tower takes only archers, and they stand on it). Then four orc warriors and two orc archers are
/// spawned south of the gate (console <c>spawn</c>): the warriors stop in front of the gate and strike it, the archers
/// shoot at the wall; once the gate is struck, three guards are spawned (24.10.2026: nobody becomes a guard by hand). The
/// scenario runs until no orc is left or <see cref="FightTicks"/> after the spawn. The script
/// decides from the running simulation, at most one order per tick, only through commands (a replay holds nothing else).
/// </summary>
internal static class M4SiegeScenario
{
    /// <summary>Ticks the fight may last after the orcs appear.</summary>
    public const long FightTicks = 6000;

    /// <summary>The limit for the whole scenario.</summary>
    public const long TickBudget = 12_000;

    /// <summary>Ticks recorded after the end.</summary>
    public const long TailTicks = 20;

    /// <summary>Side of the palisade ring.</summary>
    public const int Side = 9;

    /// <summary>New-game parameters.</summary>
    public static NewGameOptions Options { get; } = new(0x4C4_0001, 64, Difficulty.Normal);

    /// <summary>Plays the script on a new game and records it.</summary>
    public static ReplayFile Record() => Record(Options);

    /// <summary>Plays the script on a new game with <paramref name="options"/> and records it.</summary>
    public static ReplayFile Record(NewGameOptions options)
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, options);
        var recorder = new ReplayRecorder(sim);
        var script = new Script(sim);
        long doneTick = -1;
        while (doneTick < 0 || sim.Tick < doneTick + TailTicks)
        {
            if (script.Next() is { } command)
            {
                recorder.Enqueue(command);
            }

            sim.Step();
            if (doneTick < 0 && script.Done)
            {
                doneTick = sim.Tick;
            }

            if (sim.Tick > TickBudget)
            {
                throw new InvalidOperationException($"The M4 siege scenario did not finish within {TickBudget} ticks (stuck at {script.Stage}).");
            }
        }

        return recorder.ToReplay();
    }

    /// <summary>The first building of type <paramref name="id"/> (any state), or <see cref="EntityId.None"/>.</summary>
    public static EntityId Find(Simulation sim, string id) => M2Scenario.Find(sim, id);

    private sealed class Script(Simulation sim)
    {
        private readonly Queue<ISimCommand> _orders = [];
        private int _stage;
        private long _spawnTick = -1;
        private (int X, int Y) _hall;

        public string Stage { get; private set; } = "start";

        public bool Done { get; private set; }

        private GameWorld World => sim.World!;

        public ISimCommand? Next()
        {
            if (_orders.Count > 0)
            {
                return _orders.Dequeue();
            }

            switch (_stage)
            {
                case 0:
                    Stage = "give";
                    _orders.Enqueue(new GiveItemCommand("wood", 400));
                    _orders.Enqueue(new GiveItemCommand("stone", 40));
                    _stage++;
                    return _orders.Dequeue();
                case 1:
                    Stage = "campfire";
                    (int fx, int fy) = FindSpot(sim, "campfire", minDistance: 2);
                    _stage++;
                    return new PlaceBuildingCommand("campfire", fx, fy);
                case 2:
                    if (!AllActive())
                    {
                        return null;
                    }

                    Stage = "residents";
                    for (int i = 0; i < 6; i++)
                    {
                        _orders.Enqueue(new SpawnResidentCommand("farmer"));
                    }

                    _stage++;
                    return _orders.Dequeue();
                case 3 when Core.Heroes.ChiefRules.Level(sim) < 2:
                    Stage = "fame";
                    return new DevFameCommand(sim.Content.Chief.LevelFame[1]); // wave 5a: the town hall needs the chief's fame
                case 3:
                    Stage = "town hall";
                    _hall = HallSpot();
                    _stage++;
                    return new PlaceBuildingCommand("town_hall", _hall.X, _hall.Y);
                case 4:
                    if (!AllActive())
                    {
                        return null;
                    }

                    Stage = "palisade";
                    QueueRing();
                    _stage++;
                    return _orders.Dequeue();
                case 5:
                    if (!AllActive())
                    {
                        return null;
                    }

                    // 24.10.2026 (P-65): a tower takes only archers, who come from a barracks II; two are spawned for it.
                    Stage = "tower garrison";
                    EntityId tower = Find(sim, "tower");
                    _orders.Enqueue(new SpawnResidentCommand("archer"));
                    _orders.Enqueue(new SpawnResidentCommand("archer"));
                    _orders.Enqueue(new AssignWorkerCommand(tower, 1));
                    _orders.Enqueue(new AssignWorkerCommand(tower, 1));
                    _stage++;
                    return _orders.Dequeue();
                case 6:
                    Stage = "orcs";
                    (int gx, int gy) = GateTile();
                    _orders.Enqueue(new DevSpawnUnitCommand("orc_warrior", "orc", gx, gy + 5));
                    _orders.Enqueue(new DevSpawnUnitCommand("orc_warrior", "orc", gx + 1, gy + 5));
                    _orders.Enqueue(new DevSpawnUnitCommand("orc_warrior", "orc", gx - 1, gy + 6));
                    _orders.Enqueue(new DevSpawnUnitCommand("orc_warrior", "orc", gx + 2, gy + 6));
                    _orders.Enqueue(new DevSpawnUnitCommand("orc_archer", "orc", gx, gy + 7));
                    _orders.Enqueue(new DevSpawnUnitCommand("orc_archer", "orc", gx + 1, gy + 7));
                    _spawnTick = sim.Tick;
                    _stage++;
                    return _orders.Dequeue();
                case 7:
                    EntityId gate = Find(sim, "gate");
                    if (World.Durabilities.TryGet(gate, out Durability d) && d.Hp >= Fortifications.MaxHp(sim, gate) && !Over())
                    {
                        return null;
                    }

                    // 24.10.2026 (P-64): nobody becomes a guard by hand any more; three are spawned (no barracks here).
                    Stage = "guards";
                    for (int i = 0; i < 3; i++)
                    {
                        _orders.Enqueue(new SpawnResidentCommand("guard"));
                    }

                    _stage++;
                    return _orders.Count > 0 ? _orders.Dequeue() : null;
                default:
                    Stage = "fight";
                    Done = Over();
                    return null;
            }
        }

        private bool Over() => _spawnTick >= 0 && (sim.Tick - _spawnTick >= FightTicks
            || (sim.Tick - _spawnTick > 20 && !World.Combatants.Values.ToArray().Any(c => c.Faction != Core.Factions.FactionIds.Player && c.Hp > 0)));

        private bool AllActive() => World.Buildings.Values.ToArray().All(b => b.State == BuildingState.Active);

        // The gate's west tile: the middle of the south side of the ring around the hall.
        private (int X, int Y) GateTile() => (_hall.X, _hall.Y + 5);

        // A town hall spot whose 9×9 ring around it is free ground (no water, river, node or building but the campfire),
        // explored, and whose gate and tower stand on level ground; nearest to the campfire first.
        private (int X, int Y) HallSpot()
        {
            Building campfire = World.Buildings.Get(Construction.FindCenter(sim));
            for (int ring = 0; ring < World.Size; ring++)
            {
                for (int y = campfire.Y - ring; y <= campfire.Y + ring; y++)
                {
                    for (int x = campfire.X - ring; x <= campfire.X + ring; x++)
                    {
                        if (Math.Max(Math.Abs(x - campfire.X), Math.Abs(y - campfire.Y)) == ring
                            && Construction.CheckPlacement(sim, "town_hall", x, y, 0).IsOk && RingIsFree(x, y))
                        {
                            return (x, y);
                        }
                    }
                }
            }

            throw new InvalidOperationException("No town hall spot with a free ring around it.");
        }

        private bool RingIsFree(int hx, int hy)
        {
            int x0 = hx - 3;
            int y0 = hy - 3;
            if (x0 < 1 || y0 < 1 || x0 + Side + 12 >= World.Size || y0 + Side + 12 >= World.Size)
            {
                return false;
            }

            foreach ((int x, int y) in RingTiles(hx, hy).Append((hx - 2, hy - 2)).Concat(TowerTiles(hx, hy)))
            {
                EntityId occupant = World.Tiles.GetOccupant(x, y);
                if (World.Map.Terrain.IsWater(x, y) || World.Map.Terrain.IsRiver(x, y) || World.Tiles.GetEffectiveResource(x, y) != Core.WorldGen.ResourceKind.None
                    || (occupant != EntityId.None && occupant != Construction.FindCenter(sim)) || World.Fog.GetState(x, y) == Core.Fog.FogState.Unknown)
                {
                    return false;
                }
            }

            int gateHeight = World.Map.Terrain.GetHeight(hx, hy + 5);
            return World.Map.Terrain.GetHeight(hx + 1, hy + 5) == gateHeight
                && TowerTiles(hx, hy).All(t => World.Map.Terrain.GetHeight(t.X, t.Y) == World.Map.Terrain.GetHeight(hx - 2, hy + 3));
        }

        // The ring around the 3×3 hall at (hx, hy): side 9, the hall's center in the middle; a 4-connected line, clockwise from
        // the north-west corner.
        private static IEnumerable<(int X, int Y)> RingTiles(int hx, int hy)
        {
            int x0 = hx - 3;
            int y0 = hy - 3;
            int x1 = x0 + Side - 1;
            int y1 = y0 + Side - 1;
            for (int x = x0; x <= x1; x++)
            {
                yield return (x, y0);
            }

            for (int y = y0 + 1; y <= y1; y++)
            {
                yield return (x1, y);
            }

            for (int x = x1 - 1; x >= x0; x--)
            {
                yield return (x, y1);
            }

            for (int y = y1 - 1; y > y0; y--)
            {
                yield return (x0, y);
            }
        }

        private static IEnumerable<(int X, int Y)> TowerTiles(int hx, int hy) => [(hx - 2, hy + 3), (hx - 1, hy + 3), (hx - 2, hy + 4), (hx - 1, hy + 4)];

        // Walls on the ring but the gate's two tiles, then the gate, the stairs and the tower inside next to the south wall.
        private void QueueRing()
        {
            (int gx, int gy) = GateTile();
            foreach ((int x, int y) in RingTiles(_hall.X, _hall.Y))
            {
                if (y != gy || (x != gx && x != gx + 1))
                {
                    _orders.Enqueue(new PlaceBuildingCommand("wall", x, y));
                }
            }

            _orders.Enqueue(new PlaceBuildingCommand("gate", gx, gy));
            _orders.Enqueue(new PlaceBuildingCommand("wall_stairs", _hall.X - 2, _hall.Y - 2));
            _orders.Enqueue(new PlaceBuildingCommand("tower", _hall.X - 2, _hall.Y + 3));
        }
    }
}
