using Core.Pathfinding;
using Core.Sim;

namespace Core.Travel;

/// <summary>
/// The route of a travel across the world map (M5 slice C5, ADR 0003 "length on the coarse graph"): an A* search over a graph
/// of map cells of <see cref="Content.TravelBalanceDef.CellTiles"/> tiles, not over tiles, so a way across a 2048² map is one
/// cheap query. All integers; ties are broken by the cell number, so the same map and tiles give the same route.
/// </summary>
/// <remarks>
/// <para><b>Nodes.</b> A cell is a node when it holds a tile of the start's connectivity component (<see cref="ConnectivityMap"/>
/// of the player's grid); its tile is the one of that component nearest to the cell's middle (squared distance, then row, then
/// column). The start's and the target's cells use the start and target tiles themselves.</para>
/// <para><b>Edges and cost.</b> Every node is joined to its eight neighbour nodes. An edge costs the octile distance between the
/// two tiles at the mean of their tile costs (<see cref="PassabilityGrid.TileCost"/>: trails and roads cheaper, rivers dearer;
/// <see cref="PathCosts.Straight"/> on plain ground), so walking plain ground costs <see cref="PathCosts.Straight"/> per tile.
/// The graph ignores water between two neighbour cells of the same component: the walk is abstract, and the time still grows
/// with the distance.</para>
/// <para><b>Length.</b> The share of the route a party has covered is measured by plain octile length (10 per straight tile,
/// 14 per diagonal one) between its tiles, independent of the tile costs, so the stop point of a saved travel does not move when
/// a road appears later.</para>
/// </remarks>
public static class TravelRoute
{
    private const int Unknown = -2;
    private const int NoTile = -1;

    /// <summary>
    /// Plans the route from tile <paramref name="start"/> to tile <paramref name="goal"/> (both in the same component) over
    /// cells of <paramref name="cellTiles"/> tiles. False when <paramref name="start"/> stands on no component or no route
    /// joins the two.
    /// </summary>
    /// <param name="world">The world.</param>
    /// <param name="start">Start tile index.</param>
    /// <param name="goal">Goal tile index.</param>
    /// <param name="cellTiles">Side of a cell in tiles.</param>
    /// <param name="route">The tiles of the route: <paramref name="start"/>, one per cell between, <paramref name="goal"/>.</param>
    /// <param name="cost">The route's cost (<see cref="PathCosts.Straight"/> per plain tile).</param>
    public static bool TryPlan(GameWorld world, int start, int goal, int cellTiles, out int[] route, out long cost)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentOutOfRangeException.ThrowIfLessThan(cellTiles, 1);
        Pathfinder pathfinder = world.Pathfinder;
        PassabilityGrid grid = pathfinder.Grid;
        int component = pathfinder.Connectivity.GetComponent(start);
        route = [];
        cost = 0;
        if (component == ConnectivityMap.NoComponent || pathfinder.Connectivity.GetComponent(goal) != component)
        {
            return false;
        }

        int size = world.Size;
        int perSide = (size + cellTiles - 1) / cellTiles;
        int startCell = CellOf(start, size, cellTiles, perSide);
        int goalCell = CellOf(goal, size, cellTiles, perSide);
        if (startCell == goalCell)
        {
            route = [start, goal];
            cost = SegmentCost(grid, size, start, goal);
            return true;
        }

        int cells = perSide * perSide;
        int[] tileOf = new int[cells];
        Array.Fill(tileOf, Unknown);
        tileOf[startCell] = start;
        tileOf[goalCell] = goal;
        long[] best = new long[cells];
        Array.Fill(best, long.MaxValue);
        int[] cameFrom = new int[cells];
        Array.Fill(cameFrom, NoTile);
        bool[] closed = new bool[cells];
        var open = new PriorityQueue<int, (long, int)>();
        int gx = goal % size;
        int gy = goal / size;
        int minStraight = grid.MinStraightCost;
        int minDiagonal = grid.MinDiagonalCost;
        best[startCell] = 0;
        open.Enqueue(startCell, (0, startCell));
        while (open.TryDequeue(out int cell, out _))
        {
            if (closed[cell])
            {
                continue;
            }

            closed[cell] = true;
            if (cell == goalCell)
            {
                break;
            }

            int cx = cell % perSide;
            int cy = cell / perSide;
            int from = tileOf[cell];
            for (int direction = 0; direction < PassabilityGrid.DirectionCount; direction++)
            {
                int nx = cx + PassabilityGrid.DirectionX(direction);
                int ny = cy + PassabilityGrid.DirectionY(direction);
                if ((uint)nx >= (uint)perSide || (uint)ny >= (uint)perSide)
                {
                    continue;
                }

                int next = (ny * perSide) + nx;
                if (closed[next])
                {
                    continue;
                }

                int to = TileOfCell(world, pathfinder.Connectivity, grid, tileOf, next, perSide, cellTiles, component);
                if (to < 0)
                {
                    continue;
                }

                long g = best[cell] + SegmentCost(grid, size, from, to);
                if (g >= best[next])
                {
                    continue;
                }

                best[next] = g;
                cameFrom[next] = cell;
                long h = PathCosts.Octile(gx - (to % size), gy - (to / size), minStraight, minDiagonal);
                open.Enqueue(next, (g + h, next));
            }
        }

        if (best[goalCell] == long.MaxValue)
        {
            return false;
        }

        var tiles = new List<int>();
        for (int cell = goalCell; cell != NoTile; cell = cameFrom[cell])
        {
            tiles.Add(tileOf[cell]);
        }

        tiles.Reverse();
        route = [.. tiles];
        cost = best[goalCell];
        return true;
    }

    /// <summary>Plain octile length of the route (10 per straight tile, 14 per diagonal one).</summary>
    public static long Length(IReadOnlyList<int> route, int size)
    {
        ArgumentNullException.ThrowIfNull(route);
        long length = 0;
        for (int i = 1; i < route.Count; i++)
        {
            length += Length(route[i - 1], route[i], size);
        }

        return length;
    }

    /// <summary>
    /// The tile of the route at <paramref name="part"/>/<paramref name="whole"/> of its plain length (0: the start, 1 or more: the
    /// end), interpolated between the route's tiles with integer division.
    /// </summary>
    public static int TileAt(IReadOnlyList<int> route, int size, long part, long whole)
    {
        ArgumentNullException.ThrowIfNull(route);
        if (route.Count == 0)
        {
            return NoTile;
        }

        if (whole <= 0 || part >= whole)
        {
            return route[^1];
        }

        if (part <= 0)
        {
            return route[0];
        }

        long total = Length(route, size);
        long reached = total * part / whole;
        long walked = 0;
        for (int i = 1; i < route.Count; i++)
        {
            long segment = Length(route[i - 1], route[i], size);
            if (walked + segment > reached && segment > 0)
            {
                long into = reached - walked;
                int ax = route[i - 1] % size;
                int ay = route[i - 1] / size;
                int bx = route[i] % size;
                int by = route[i] / size;
                int x = ax + (int)((bx - ax) * into / segment);
                int y = ay + (int)((by - ay) * into / segment);
                return (y * size) + x;
            }

            walked += segment;
        }

        return route[^1];
    }

    /// <summary>
    /// Up to <paramref name="count"/> distinct passable tiles of <paramref name="component"/> around <paramref name="center"/>,
    /// nearest first: rings of Chebyshev radius 0 to <paramref name="radius"/>, each row by row and column by column. The list is
    /// shorter when there are not enough.
    /// </summary>
    public static List<int> FreeTilesAround(GameWorld world, int center, int component, int count, int radius)
    {
        ArgumentNullException.ThrowIfNull(world);
        Pathfinder pathfinder = world.Pathfinder;
        PassabilityGrid grid = pathfinder.Grid;
        int size = world.Size;
        int x0 = center % size;
        int y0 = center / size;
        var found = new List<int>(count);
        for (int r = 0; r <= radius && found.Count < count; r++)
        {
            for (int y = y0 - r; y <= y0 + r && found.Count < count; y++)
            {
                for (int x = x0 - r; x <= x0 + r && found.Count < count; x++)
                {
                    if (Math.Max(Math.Abs(x - x0), Math.Abs(y - y0)) != r || !grid.IsPassable(x, y))
                    {
                        continue;
                    }

                    int tile = (y * size) + x;
                    if (pathfinder.Connectivity.GetComponent(tile) == component)
                    {
                        found.Add(tile);
                    }
                }
            }
        }

        return found;
    }

    private static long Length(int a, int b, int size) =>
        PathCosts.Octile((b % size) - (a % size), (b / size) - (a / size), PathCosts.Straight, PathCosts.DiagonalBase);

    private static long SegmentCost(PassabilityGrid grid, int size, int a, int b)
    {
        int ax = a % size;
        int ay = a / size;
        int bx = b % size;
        int by = b / size;
        int straight = (grid.TileCost(ax, ay) + grid.TileCost(bx, by) + 1) / 2;
        return PathCosts.Octile(bx - ax, by - ay, straight, PathCosts.Diagonal(straight));
    }

    private static int CellOf(int tile, int size, int cellTiles, int perSide) => ((tile / size / cellTiles) * perSide) + (tile % size / cellTiles);

    // The cell's tile of the component nearest to the cell's middle, found on first use; -1 when the cell has none.
    private static int TileOfCell(GameWorld world, ConnectivityMap connectivity, PassabilityGrid grid, int[] tileOf, int cell, int perSide, int cellTiles,
        int component)
    {
        if (tileOf[cell] != Unknown)
        {
            return tileOf[cell];
        }

        int size = world.Size;
        int left = cell % perSide * cellTiles;
        int top = cell / perSide * cellTiles;
        int right = Math.Min(size, left + cellTiles);
        int bottom = Math.Min(size, top + cellTiles);
        int mx = (left + right) / 2;
        int my = (top + bottom) / 2;
        int bestTile = NoTile;
        long bestDistance = long.MaxValue;
        for (int y = top; y < bottom; y++)
        {
            for (int x = left; x < right; x++)
            {
                long d = ((long)(x - mx) * (x - mx)) + ((long)(y - my) * (y - my));
                if (d >= bestDistance || !grid.IsPassable(x, y))
                {
                    continue;
                }

                int tile = (y * size) + x;
                if (connectivity.GetComponent(tile) == component)
                {
                    bestTile = tile;
                    bestDistance = d;
                }
            }
        }

        tileOf[cell] = bestTile;
        return bestTile;
    }
}
