using Core.Content;
using Core.Entities;
using Core.Pathfinding;
using Core.Sim;

namespace Core.Buildings;

/// <summary>
/// The walling-in check (wave 1b, SIM-017): a wall or a tower may not be placed
/// where it would close the settlement's center, or the hero, off from the land outside the territory. Read-only; part of
/// <see cref="Construction.CheckPlacement"/> (<see cref="BuildResult.SealsCenter"/>).
/// </summary>
/// <remarks>
/// <para>A walk is a step the path grid allows (<see cref="PassabilityGrid.CanStep"/>: heights, raised walls, gates and
/// stairs as they are), never onto a tile of the new footprint. The center is "open" when such walks from the tiles around
/// its footprint reach a tile beyond <see cref="Content.ConstructionBalanceDef.EnclosureRadius"/>, the territory or two tiles
/// short of the map's edge, whichever is nearest (Chebyshev distance from the footprint), or the map's edge. The placement is refused only when the center is open now and would not be with it (an island or a valley
/// closed by nature refuses nothing).</para>
/// <para>Cheap first: a footprint whose surrounding ring has at most one run of blocked tiles (water, occupied or not
/// walkable) cannot close a new loop, so the search runs only when the new piece joins two separate obstacles. The search
/// is a depth-first walk that tries the step away from the center first, so on open land it reaches the edge of the
/// territory in about its radius of steps.</para>
/// </remarks>
public static class Enclosure
{
    /// <summary>True when a fortification of <paramref name="def"/> on the footprint would wall the center in.</summary>
    public static bool SealsCenter(Simulation sim, BuildingDef def, int x, int y, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(def);
        // Walls and towers close a ring; a gate is a passage and stairs lead up onto the wall, so neither can wall anybody in.
        if (sim.World is not { } world || !def.Levels.Any(l => l.Defense is { Kind: "wall" or "tower" }))
        {
            return false;
        }

        EntityId center = Construction.FindCenter(sim);
        if (center == EntityId.None || !JoinsTwoObstacles(world, x, y, width, height))
        {
            return false;
        }

        Building c = world.Buildings.Get(center);
        (int cw, int ch) = Construction.FootprintOf(Construction.DefOf(sim.Content, c), c.Rotation);
        var footprint = new Rect(x, y, width, height);
        if (Seals(sim, world, new Rect(c.X, c.Y, cw, ch), fromTile: false, footprint))
        {
            return true;
        }

        // The hero must not be walled into a pocket either (it gathers and leads; a sheltered or travelling hero is off the grid).
        return world.HeroEntity != EntityId.None && sim.Positions.TryGet(world.HeroEntity, out Entities.Position hero)
            && world.Heroes.TryGet(world.HeroEntity, out Heroes.Hero h) && h.Activity is not (Heroes.HeroActivity.Sheltered or Heroes.HeroActivity.Travelling)
            && world.Pathfinder.Grid.Contains(hero.TileX, hero.TileY) && !footprint.Contains(hero.TileX, hero.TileY)
            && Seals(sim, world, new Rect(hero.TileX, hero.TileY, 1, 1), fromTile: true, footprint);
    }

    // True when walks from around `origin` reach the outside now and would not with the footprint (see the class remarks). The
    // outside: past the territory, past the data's cap, or the last tiles before the map's edge (a small map).
    private static bool Seals(Simulation sim, GameWorld world, Rect origin, bool fromTile, Rect footprint)
    {
        int size = world.Pathfinder.Grid.Size;
        int edge = Math.Min(Math.Min(origin.X, origin.Y), Math.Min(size - origin.X - origin.Width, size - origin.Y - origin.Height)) - 2;
        int radius = Math.Max(1, Math.Min(Math.Min(Construction.CurrentEra(sim).TerritoryRadius, sim.Content.Construction.EnclosureRadius), edge));
        return IsOpen(world, origin, fromTile, radius, footprint) && !IsOpen(world, origin, fromTile, radius, footprint, withFootprint: true);
    }

    // True when the ring around the footprint has at least two separate runs of blocked tiles.
    private static bool JoinsTwoObstacles(GameWorld world, int x, int y, int width, int height)
    {
        PassabilityGrid grid = world.Pathfinder.Grid;
        var ring = new List<bool>();
        for (int i = x - 1; i <= x + width; i++)
        {
            ring.Add(Blocked(world, grid, i, y - 1));
        }

        for (int j = y; j <= y + height; j++)
        {
            ring.Add(Blocked(world, grid, x + width, j));
        }

        for (int i = x + width - 1; i >= x - 1; i--)
        {
            ring.Add(Blocked(world, grid, i, y + height));
        }

        for (int j = y + height - 1; j >= y; j--)
        {
            ring.Add(Blocked(world, grid, x - 1, j));
        }

        int runs = 0;
        for (int i = 0; i < ring.Count; i++)
        {
            runs += ring[i] && !ring[(i + ring.Count - 1) % ring.Count] ? 1 : 0;
        }

        return runs >= 2;
    }

    // Off the map, water, or a building's tile (a gate is passable for its side, but it is no gap of a new loop either way).
    private static bool Blocked(GameWorld world, PassabilityGrid grid, int x, int y) =>
        !grid.Contains(x, y) || !grid.IsPassable(x, y) || world.Tiles.GetOccupant(x, y) != EntityId.None;

    // Depth-first walk from the tiles around `origin` (the center's footprint, or the hero's tile and its neighbours).
    private static bool IsOpen(GameWorld world, Rect origin, bool fromTile, int radius, Rect footprint, bool withFootprint = false)
    {
        PassabilityGrid grid = world.Pathfinder.Grid;
        int size = grid.Size;
        int cx = origin.X + (origin.Width / 2);
        int cy = origin.Y + (origin.Height / 2);
        (int ox, int oy, int cw, int ch) = (origin.X, origin.Y, origin.Width, origin.Height);
        var seen = new HashSet<int>();
        var stack = new Stack<int>();

        // A unit's tile is walked from itself; a building's footprint from the passable tiles around it.
        if (fromTile)
        {
            seen.Add(grid.Index(ox, oy));
            stack.Push(grid.Index(ox, oy));
        }
        else
        {
            for (int j = oy - 1; j <= oy + ch; j++)
            {
                for (int i = ox - 1; i <= ox + cw; i++)
                {
                    bool ring = i == ox - 1 || i == ox + cw || j == oy - 1 || j == oy + ch;
                    if (ring && grid.IsPassable(i, j) && !(withFootprint && footprint.Contains(i, j)) && seen.Add(grid.Index(i, j)))
                    {
                        stack.Push(grid.Index(i, j));
                    }
                }
            }
        }

        Span<int> order = stackalloc int[PassabilityGrid.DirectionCount];
        while (stack.Count > 0)
        {
            int tile = stack.Pop();
            int tx = tile % size;
            int ty = tile / size;
            int dx = Math.Max(Math.Max(ox - tx, 0), tx - (ox + cw - 1));
            int dy = Math.Max(Math.Max(oy - ty, 0), ty - (oy + ch - 1));
            if (Math.Max(dx, dy) > radius || tx == 0 || ty == 0 || tx == size - 1 || ty == size - 1)
            {
                return true;
            }

            // Push the inward steps first, so the outward ones are popped (tried) first.
            for (int d = 0; d < order.Length; d++)
            {
                order[d] = d;
            }

            int outX = Math.Sign(tx - cx);
            int outY = Math.Sign(ty - cy);
            Sort(order, outX, outY);
            foreach (int d in order)
            {
                int nx = tx + PassabilityGrid.DirectionX(d);
                int ny = ty + PassabilityGrid.DirectionY(d);
                if (!grid.CanStep(tx, ty, d) || (withFootprint && footprint.Contains(nx, ny)) || !seen.Add(grid.Index(nx, ny)))
                {
                    continue;
                }

                stack.Push(grid.Index(nx, ny));
            }
        }

        return false;
    }

    // Insertion sort of the directions by ascending outward score (ties keep the direction order): stable, no allocation.
    private static void Sort(Span<int> order, int outX, int outY)
    {
        for (int i = 1; i < order.Length; i++)
        {
            int d = order[i];
            int s = Score(d, outX, outY);
            int j = i - 1;
            while (j >= 0 && Score(order[j], outX, outY) > s)
            {
                order[j + 1] = order[j];
                j--;
            }

            order[j + 1] = d;
        }
    }

    private static int Score(int d, int outX, int outY) => (PassabilityGrid.DirectionX(d) * outX) + (PassabilityGrid.DirectionY(d) * outY);

    private readonly record struct Rect(int X, int Y, int Width, int Height)
    {
        public bool Contains(int x, int y) => x >= X && y >= Y && x < X + Width && y < Y + Height;
    }
}
