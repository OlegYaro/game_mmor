using Core.Entities;
using Core.Heroes;
using Core.Pathfinding;
using Core.Sim;
using Core.Siege;

namespace Core.Combat;

/// <summary>
/// The player's fighters on the tops of its walls and towers (25.10.2026, owner's decisions «пост держится», «приказ на
/// башню»). A tower's deck and the top of a wall are two steps above the ground and are walked onto only over stairs; a
/// fighter the player sends up there (<see cref="CommandOrders.Station"/>, <see cref="CommandOrders.Move"/>) that cannot walk
/// there walks to the foot of its tile instead and is put on top on arrival, as a tower's archer is (P-65). Released, a
/// fighter on such a top is put down at its foot. Integers only, no rolls.
/// </summary>
internal static class Posts
{
    /// <summary>True when tile index <paramref name="tile"/> is the top of a wall or a tower of the player's side.</summary>
    public static bool IsPlayerTop(GameWorld world, int tile)
    {
        WallTile entry = world.Walls.Layer.At(tile);
        return entry.Kind is WallTileKind.Wall or WallTileKind.Tower && entry.Side == PathSide.Player && entry.Raise > 0;
    }

    /// <summary>
    /// Plans the walk of <paramref name="entity"/> to its post <paramref name="tile"/>: the tile itself when it can walk
    /// there, else (a top of the player's walls) the foot of the tile it can walk to, nearest to it (an idle mover when it
    /// stands there already). False when neither can be reached.
    /// </summary>
    public static bool TryPlanTo(Simulation sim, GameWorld world, EntityId entity, int tile, out Mover planned)
    {
        if (AgentMovement.TryPlan(sim, world, entity, tile, 0, sprint: false, out planned))
        {
            return true;
        }

        planned = Mover.Idle;
        if (!IsPlayerTop(world, tile))
        {
            return false;
        }

        int foot = FootOf(sim, world, entity, tile, reachable: true);
        if (foot < 0)
        {
            return false;
        }

        Position p = sim.Positions.Get(entity);
        return (p.TileY * world.Size) + p.TileX == foot || AgentMovement.TryPlan(sim, world, entity, foot, 0, sprint: false, out planned);
    }

    /// <summary>True when <paramref name="entity"/> can get onto <paramref name="tile"/> (walking, or up from its foot).</summary>
    public static bool CanReach(Simulation sim, GameWorld world, EntityId entity, int from, int tile)
    {
        Pathfinder pathfinder = world.PathfinderFor(AgentMovement.SideOf(world, entity));
        return (world.Pathfinder.Grid.IsPassable(tile) && pathfinder.IsReachable(from, tile))
            || (IsPlayerTop(world, tile) && FootOf(sim, world, entity, tile, reachable: true) >= 0);
    }

    /// <summary>
    /// A fighter that stopped on the ground next to its post <paramref name="tile"/> on a top of the player's walls is put on
    /// it (its mover stops). False when it is not next to such a tile, or stands on a raised tile already.
    /// </summary>
    public static bool TryClimb(Simulation sim, GameWorld world, EntityId entity, int ownTile, int tile)
    {
        int size = world.Size;
        if (tile == ownTile || !IsPlayerTop(world, tile) || world.SiegeHooks.RaiseAt(ownTile) > 0
            || AgentMovement.Distance(ownTile % size, ownTile / size, tile % size, tile / size) > 1)
        {
            return false;
        }

        world.Movers.Get(entity) = Mover.Idle;
        sim.Positions.Get(entity) = Simulation.TileCenter(tile % size, tile / size);
        return true;
    }

    /// <summary>
    /// Puts <paramref name="entity"/>, standing on a top of the player's walls or towers, down at the nearest passable ground
    /// tile next to it (squared distance, ties to the lower index). False when it stands elsewhere or no tile is free.
    /// </summary>
    public static bool StepDown(Simulation sim, GameWorld world, EntityId entity)
    {
        if (!sim.Positions.TryGet(entity, out Position p) || !world.Pathfinder.Grid.Contains(p.TileX, p.TileY))
        {
            return false;
        }

        int own = (p.TileY * world.Size) + p.TileX;
        int foot = IsPlayerTop(world, own) ? FootOf(sim, world, entity, own, reachable: false) : -1;
        if (foot < 0)
        {
            return false;
        }

        world.Movers.Get(entity) = Mover.Idle;
        sim.Positions.Get(entity) = Simulation.TileCenter(foot % world.Size, foot / world.Size);
        return true;
    }

    // The passable ground tile next to `tile` (8 neighbours, raise 0) nearest to `entity` (Chebyshev, ties to the lower
    // index), one it can walk to when `reachable`; -1 for none.
    private static int FootOf(Simulation sim, GameWorld world, EntityId entity, int tile, bool reachable)
    {
        PassabilityGrid grid = world.Pathfinder.Grid;
        Pathfinder pathfinder = world.PathfinderFor(AgentMovement.SideOf(world, entity));
        Position p = sim.Positions.Get(entity);
        int from = reachable ? StandingTile(grid, p.TileX, p.TileY) : -1;
        if (reachable && from < 0)
        {
            return -1;
        }

        int size = world.Size;
        int best = -1;
        int bestDistance = int.MaxValue;
        for (int direction = 0; direction < 8; direction++)
        {
            int x = (tile % size) + PassabilityGrid.DirectionX(direction);
            int y = (tile / size) + PassabilityGrid.DirectionY(direction);
            if (!grid.Contains(x, y) || !grid.IsPassable(x, y) || world.SiegeHooks.RaiseAt(grid.Index(x, y)) > 0)
            {
                continue;
            }

            int index = grid.Index(x, y);
            int distance = AgentMovement.Distance(p.TileX, p.TileY, x, y);
            if ((distance < bestDistance || (distance == bestDistance && index < best)) && (!reachable || pathfinder.IsReachable(from, index)))
            {
                (best, bestDistance) = (index, distance);
            }
        }

        return best;
    }

    /// <summary>The tile when passable, else its first passable neighbour (a fighter in a doorway); -1 for none.</summary>
    public static int StandingTile(PassabilityGrid grid, int x, int y)
    {
        if (grid.IsPassable(x, y))
        {
            return grid.Index(x, y);
        }

        for (int direction = 0; direction < 8; direction++)
        {
            int nx = x + PassabilityGrid.DirectionX(direction);
            int ny = y + PassabilityGrid.DirectionY(direction);
            if (grid.IsPassable(nx, ny))
            {
                return grid.Index(nx, ny);
            }
        }

        return -1;
    }
}
