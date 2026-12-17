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

    /// <summary>
    /// Step 3a, wave 3а.5 (A1-26 «Посад»): the land the player's standing fortifications close in together with the settlement center, or null
    /// when they close nothing in (no center, no wall, or a way out). A 4-connected walk from the center's footprint that never steps onto water,
    /// a river or a tile of a wall, tower or gate of the player that is built (a site under construction does not close anything; a gate counts
    /// as shut) and never leaves the box one tile around the standing fortifications (nothing outside it can be closed in): the tiles it reaches
    /// are inside; reaching the box's edge (or the map's) means there is no ring. Land closed in by nature alone (an island, a valley) is no ring
    /// either: the same walk across the fortifications must reach land the first one did not. Read-only, worked out from the state on every call
    /// (never saved).
    /// </summary>
    public static WalledArea? Walled(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || FortificationBox(sim, world) is not { } box)
        {
            return null;
        }

        EntityId center = Construction.FindCenter(sim);
        if (center == EntityId.None)
        {
            return null;
        }

        Building c = world.Buildings.Get(center);
        (int cw, int ch) = Construction.FootprintOf(Construction.DefOf(sim.Content, c), c.Rotation);
        if (c.X <= box.Left || c.Y <= box.Top || c.X + cw - 1 >= box.Right || c.Y + ch - 1 >= box.Bottom)
        {
            return null; // the center is not even within the fortifications' box
        }

        (int left, int top) = (box.Left, box.Top);
        bool[]? inside = Flood(sim, world, box, c.X, c.Y, cw, ch, walls: true);
        if (inside is null)
        {
            return null; // a way out of the box: the walls close nothing in
        }

        // Land closed by nature (an island, a valley) is no ring: the walls must keep some of it out.
        bool[]? natural = Flood(sim, world, box, c.X, c.Y, cw, ch, walls: false);
        if (natural is not null)
        {
            bool keptOut = false;
            for (int i = 0; i < natural.Length && !keptOut; i++)
            {
                keptOut = natural[i] && !inside[i] && !IsStandingFortification(sim, world, left + (i % box.Width), top + (i / box.Width));
            }

            if (!keptOut)
            {
                return null;
            }
        }

        return new WalledArea(left, top, box.Width, inside);
    }

    // The 4-connected walk of Walled from the center's footprint over dry land (and, with `walls`, not over the standing fortifications) within
    // the box: the tiles reached, or null when it reaches the box's edge.
    private static bool[]? Flood(Simulation sim, GameWorld world, Box box, int cx, int cy, int cw, int ch, bool walls)
    {
        var inside = new bool[box.Width * box.Height];
        var stack = new Stack<(int X, int Y)>();
        for (int y = cy; y < cy + ch; y++)
        {
            for (int x = cx; x < cx + cw; x++)
            {
                inside[((y - box.Top) * box.Width) + (x - box.Left)] = true;
                stack.Push((x, y));
            }
        }

        while (stack.Count > 0)
        {
            (int x, int y) = stack.Pop();
            if (x == box.Left || y == box.Top || x == box.Right || y == box.Bottom)
            {
                return null;
            }

            for (int d = 0; d < 4; d++)
            {
                int nx = x + (d == 0 ? 1 : d == 2 ? -1 : 0);
                int ny = y + (d == 1 ? 1 : d == 3 ? -1 : 0);
                int index = ((ny - box.Top) * box.Width) + (nx - box.Left);
                if (inside[index] || world.Map.Terrain.IsWater(nx, ny) || world.Map.Terrain.IsRiver(nx, ny)
                    || (walls && IsStandingFortification(sim, world, nx, ny)))
                {
                    continue;
                }

                inside[index] = true;
                stack.Push((nx, ny));
            }
        }

        return inside;
    }

    /// <summary>
    /// Step 3a, wave 3а.5 (A1-26): true when <paramref name="building"/> stands in the «посад» — the player's settlement has a walled area
    /// (<paramref name="area"/> of <see cref="Walled"/>) and the building's middle tile lies outside it. A fortification is never in the posad
    /// (it is the ring), nor a building of another settlement.
    /// </summary>
    public static bool InPosad(Simulation sim, WalledArea? area, Building building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (area is null || building.Settlement != Building.PlayerSettlement)
        {
            return false;
        }

        BuildingDef def = Construction.DefOf(sim.Content, building);
        if (def.Levels[0].Defense is not null)
        {
            return false;
        }

        (int width, int height) = Construction.FootprintOf(def, building.Rotation);
        return !area.Contains(building.X + ((width - 1) / 2), building.Y + ((height - 1) / 2));
    }

    // A built (not under construction) wall, tower or gate of the player on the tile.
    private static bool IsStandingFortification(Simulation sim, GameWorld world, int x, int y)
    {
        EntityId owner = world.Tiles.GetOccupant(x, y);
        return owner != EntityId.None && world.Buildings.TryGet(owner, out Building b) && b.Settlement == Building.PlayerSettlement
            && b.State != BuildingState.Constructing && Construction.DefOf(sim.Content, b).Levels[0].Defense?.Kind is "wall" or "tower" or "gate";
    }

    // The box one tile around the player's built walls, towers and gates (clipped to the map), or null when there is no wall or tower.
    private static Box? FortificationBox(Simulation sim, GameWorld world)
    {
        (int left, int top, int right, int bottom) = (int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
        bool walls = false;
        foreach (Building b in world.Buildings.Values)
        {
            if (b.Settlement != Building.PlayerSettlement || b.State == BuildingState.Constructing)
            {
                continue;
            }

            BuildingDef def = Construction.DefOf(sim.Content, b);
            if (def.Levels[0].Defense?.Kind is not ("wall" or "tower" or "gate"))
            {
                continue;
            }

            walls |= def.Levels[0].Defense?.Kind is "wall" or "tower";
            (int width, int height) = Construction.FootprintOf(def, b.Rotation);
            (left, top) = (Math.Min(left, b.X), Math.Min(top, b.Y));
            (right, bottom) = (Math.Max(right, b.X + width - 1), Math.Max(bottom, b.Y + height - 1));
        }

        return walls
            ? new Box(Math.Max(0, left - 1), Math.Max(0, top - 1), Math.Min(world.Size - 1, right + 1), Math.Min(world.Size - 1, bottom + 1))
            : null;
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

    // The box of Walled: tiles from (Left, Top) to (Right, Bottom), both included.
    private readonly record struct Box(int Left, int Top, int Right, int Bottom)
    {
        public int Width => Right - Left + 1;

        public int Height => Bottom - Top + 1;
    }
}

/// <summary>
/// Step 3a, wave 3а.5 (A1-26): the land closed in by the player's walls together with the settlement center (<see cref="Enclosure.Walled"/>);
/// everything of the settlement outside it is the «посад».
/// </summary>
public sealed class WalledArea
{
    private readonly int _left;
    private readonly int _top;
    private readonly int _width;
    private readonly bool[] _inside;

    internal WalledArea(int left, int top, int width, bool[] inside)
    {
        (_left, _top, _width, _inside) = (left, top, width, inside);
        Tiles = inside.Count(t => t);
    }

    /// <summary>Tiles inside the walls.</summary>
    public int Tiles { get; }

    /// <summary>True when tile (<paramref name="x"/>, <paramref name="y"/>) lies inside the walls (a wall's own tile does not).</summary>
    public bool Contains(int x, int y)
    {
        int dx = x - _left;
        int dy = y - _top;
        return dx >= 0 && dy >= 0 && dx < _width && ((long)dy * _width) + dx < _inside.Length && _inside[(dy * _width) + dx];
    }
}
