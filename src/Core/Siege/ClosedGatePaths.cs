using System.Runtime.CompilerServices;
using Core.Entities;
using Core.Pathfinding;
using Core.Sim;

namespace Core.Siege;

/// <summary>
/// The path searches of <see cref="GateMode.Closed"/> (iteration 2, Б5, 03_combat_design §7.3, ADR 0033): per side, a twin of the
/// side's grid on which every whole gate of the other side is blocked, with a connectivity map of its own, so a walker that may not
/// use such a gate learns in two array reads that there is no way without it instead of flooding the map. Derived state, never
/// saved or hashed, built on first use.
/// </summary>
/// <remarks>
/// <para>Keeping in step: the twin's map follows the player's pathfinder (every tile change and raise told to it is told to the
/// twin, <see cref="Pathfinder.NotifyTileChanged"/>), and on every use the gate tiles are compared with the last use: a gate that
/// broke, stood again or was built, moved or removed marks its tiles. A gate open to the player by the relations
/// (<see cref="SiegeHooks.IsOpenTo"/>) still counts as shut here: the closed mode is a mode of the fight, never of a walk to a
/// friendly market.</para>
/// <para>The A* node arrays are shared with the player's pathfinder: one search runs at a time.</para>
/// </remarks>
internal static class ClosedGatePaths
{
    private static readonly ConditionalWeakTable<GameWorld, State> _states = [];

    /// <summary>
    /// The closed-gate path search of <paramref name="side"/> on <paramref name="world"/>, in step with the gates now. While the map
    /// has no gate tile the twin would block nothing more, so this is the side's own search: no twin is built (its connectivity map
    /// is a full pass over the map, NFR-02: the tick a raid of 40 arrives at a town without walls) and the ways are the same.
    /// </summary>
    public static Pathfinder For(GameWorld world, PathSide side)
    {
        Pathfinder player = world.PathfinderFor(PathSide.Player); // also brings the wall layer in step
        if (world.Walls.LayerRaw.GateTiles == 0)
        {
            return world.PathfinderFor(side);
        }

        State state = _states.GetValue(world, w => new State(w));
        if (!ReferenceEquals(state.Leader, player))
        {
            state = new State(world);
            _states.AddOrUpdate(world, state);
        }

        state.Sync();
        return side == PathSide.Player ? state.Player : state.Ai;
    }

    private sealed class State
    {
        private readonly GameWorld _world;
        private long _rebuilds = -1;
        private int[] _gates = [];
        private bool[] _whole = [];

        public State(GameWorld world)
        {
            _world = world;
            Leader = world.PathfinderFor(PathSide.Player);
            Pathfinder ai = world.PathfinderFor(PathSide.Ai);
            Player = new Pathfinder(new PassabilityGrid(Leader.Grid, new ShutGates(Leader.Grid.Blocker, world, PathSide.Player)), Leader, follows: true);
            Ai = new Pathfinder(new PassabilityGrid(ai.Grid, new ShutGates(ai.Grid.Blocker, world, PathSide.Ai)), Leader, follows: true);
        }

        public Pathfinder Leader { get; }

        public Pathfinder Player { get; }

        public Pathfinder Ai { get; }

        // Marks the tiles of every gate that changed since the last use (wholeness, or the layer rebuilt).
        public void Sync()
        {
            SiegeHooks hooks = _world.Walls;
            if (hooks.Rebuilds != _rebuilds)
            {
                Mark(_gates);
                _gates = [.. hooks.LayerRaw.Tiles.Where(t => t.Value.Kind == WallTileKind.Gate).Select(t => t.Key)];
                _whole = new bool[_gates.Length];
                for (int i = 0; i < _gates.Length; i++)
                {
                    _whole[i] = IsWhole(_gates[i]);
                }

                Mark(_gates);
                _rebuilds = hooks.Rebuilds;
                return;
            }

            for (int i = 0; i < _gates.Length; i++)
            {
                bool whole = IsWhole(_gates[i]);
                if (whole != _whole[i])
                {
                    _whole[i] = whole;
                    Mark(_gates[i]);
                }
            }
        }

        private bool IsWhole(int tile) => _world.Walls.LayerRaw.TryGetGate(tile, out EntityId gate, out _) && _world.Walls.IsWhole(gate);

        private void Mark(int[] tiles)
        {
            foreach (int tile in tiles)
            {
                Mark(tile);
            }
        }

        private void Mark(int tile)
        {
            int x = tile % _world.Size;
            int y = tile / _world.Size;
            Player.Connectivity.Invalidate(x, y);
            Ai.Connectivity.Invalidate(x, y);
        }
    }

    // The blocker of a side's closed grid: the side's own, plus every whole gate of the other side.
    private sealed class ShutGates(ITileBlocker inner, GameWorld world, PathSide side) : ITileBlocker
    {
        public bool IsBlocked(int x, int y)
        {
            if (inner.IsBlocked(x, y))
            {
                return true;
            }

            WallLayer layer = world.Walls.LayerRaw;
            return layer.GateTiles != 0 && layer.TryGetGate((y * world.Size) + x, out EntityId gate, out PathSide gateSide) && gateSide != side
                && world.Walls.IsWhole(gate);
        }
    }
}
