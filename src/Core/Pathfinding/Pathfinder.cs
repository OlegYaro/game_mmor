namespace Core.Pathfinding;

/// <summary>
/// Path search over one map (ADR 0003, FR-HERO-01): the passability rules, the connectivity map and an A* instance
/// whose node arrays are reused by every search. Single-threaded; one instance per map.
/// </summary>
/// <remarks>
/// Every search first checks the connectivity map, so an unreachable goal costs two array reads instead of a flood of
/// the map. Paths are written into a caller-owned <see cref="List{T}"/> of tile indices (start first), so a warmed-up
/// caller allocates nothing per search.
/// </remarks>
public sealed class Pathfinder
{
    private readonly AStarSearch _search;
    private readonly List<int> _scratch = [];

    /// <summary>Creates the pathfinder; the connectivity map is built on the first query.</summary>
    public Pathfinder(PassabilityGrid grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        Grid = grid;
        Connectivity = new ConnectivityMap(grid);
        _search = new AStarSearch(grid);
    }

    /// <summary>
    /// A pathfinder over <paramref name="grid"/>, a twin of <paramref name="shared"/>'s grid (same masks, another cost layer:
    /// the other path side, ADR 0014 b). It shares the connectivity map and the A* node arrays with <paramref name="shared"/>,
    /// so a raise or a blocked tile told to either is seen by both.
    /// </summary>
    internal Pathfinder(PassabilityGrid grid, Pathfinder shared)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(shared);
        Grid = grid;
        Connectivity = shared.Connectivity;
        _search = shared._search;
    }

    /// <summary>
    /// A pathfinder over <paramref name="grid"/>, a twin of <paramref name="leader"/>'s grid with more tiles blocked (iteration 2,
    /// Б5: <see cref="GateMode.Closed"/>): it has a connectivity map of its own, which <paramref name="leader"/> invalidates with
    /// its own (<see cref="NotifyTileChanged"/>, <see cref="SetRaise"/>), and shares the A* node arrays with it.
    /// </summary>
    internal Pathfinder(PassabilityGrid grid, Pathfinder leader, bool follows)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(leader);
        Grid = grid;
        Connectivity = new ConnectivityMap(grid);
        _search = leader._search;
        if (follows)
        {
            (leader._followers ??= []).Add(Connectivity);
        }
    }

    // Connectivity maps of twins with more blocked tiles (Б5): a change told to this pathfinder is told to them too.
    private List<ConnectivityMap>? _followers;

    // The one-way links the jumps down add between components (Б5), for the component pass and the rule they were built for.
    private DropLinks? _dropLinks;

    /// <summary>The movement rules.</summary>
    public PassabilityGrid Grid { get; }

    /// <summary>The connected components of the map.</summary>
    public ConnectivityMap Connectivity { get; }

    /// <summary>Bytes held by the A* node arrays and heap (0 before the first search).</summary>
    public long SearchMemoryBytes => _search.MemoryBytes;

    /// <summary>
    /// Tells the pathfinder that the passability or height of tile (<paramref name="x"/>, <paramref name="y"/>)
    /// changed (a building, a wall, a removed one). Cost-only changes (roads) need no call.
    /// </summary>
    public void NotifyTileChanged(int x, int y)
    {
        Connectivity.Invalidate(x, y);
        if (_followers is not null)
        {
            foreach (ConnectivityMap follower in _followers)
            {
                follower.Invalidate(x, y);
            }
        }
    }

    /// <summary>
    /// Sets the raise of tile (<paramref name="x"/>, <paramref name="y"/>) (<see cref="PassabilityGrid.SetRaise"/>) and,
    /// when it changed, marks the cells of the tile and its eight neighbours for a connectivity rebuild. False when the
    /// tile already had that raise.
    /// </summary>
    public bool SetRaise(int x, int y, int steps)
    {
        if (!Grid.SetRaise(x, y, steps))
        {
            return false;
        }

        for (int ty = y - 1; ty <= y + 1; ty++)
        {
            for (int tx = x - 1; tx <= x + 1; tx++)
            {
                if (Grid.Contains(tx, ty))
                {
                    NotifyTileChanged(tx, ty);
                }
            }
        }

        return true;
    }

    /// <summary>True when both tiles are passable and connected.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A tile is outside the map.</exception>
    public bool IsReachable(int from, int to) => Connectivity.AreConnected(from, to);

    /// <summary>True when both tiles are passable and connected.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A tile is outside the map.</exception>
    public bool IsReachable(int fromX, int fromY, int toX, int toY) =>
        Connectivity.AreConnected(Grid.Index(fromX, fromY), Grid.Index(toX, toY));

    /// <summary>
    /// Cheapest path from <paramref name="start"/> to <paramref name="goal"/> (tile indices), written into
    /// <paramref name="path"/> (cleared first). <see cref="PathStatus.Blocked"/> when either tile is impassable,
    /// <see cref="PathStatus.Unreachable"/> when they are not connected (no search), <see cref="PathStatus.Partial"/>
    /// when the search used up <paramref name="nodeLimit"/> expanded nodes.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A tile is outside the map or the limit is outside 1..<see cref="PathfinderConfig.MaxNodeLimit"/>.</exception>
    public PathResult FindPath(int start, int goal, List<int> path, int nodeLimit) => FindPath(start, goal, path, nodeLimit, DropRule.None);

    /// <summary>
    /// <see cref="FindPath(int, int, List{int}, int)"/> that may also jump down off raised tiles by <paramref name="drops"/>
    /// (iteration 2, Б5): the goal counts as reachable when its component is the start's or one the jumps lead to.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A tile is outside the map or the limit is outside 1..<see cref="PathfinderConfig.MaxNodeLimit"/>.</exception>
    public PathResult FindPath(int start, int goal, List<int> path, int nodeLimit, in DropRule drops)
    {
        ArgumentNullException.ThrowIfNull(path);
        CheckTile(start, nameof(start));
        CheckTile(goal, nameof(goal));
        PathfinderConfig.ValidateNodeLimit(nodeLimit);
        path.Clear();
        int startComponent = Connectivity.GetComponent(start);
        int goalComponent = Connectivity.GetComponent(goal);
        if (startComponent == ConnectivityMap.NoComponent || goalComponent == ConnectivityMap.NoComponent)
        {
            return PathResult.Fail(PathStatus.Blocked);
        }

        if (!Leads(startComponent, goalComponent, drops))
        {
            return PathResult.Fail(PathStatus.Unreachable);
        }

        _search.Use(Grid);
        return _search.Search(start, goal, PathGoalKind.Tile, nodeLimit, path, drops);
    }

    /// <summary>
    /// Cheapest path from <paramref name="start"/> to the nearest reachable tile among the eight around
    /// <paramref name="target"/> (the target itself may be impassable: a tree, a rock, a building). When the start
    /// already is such a tile, the path is just the start. <see cref="PathStatus.Blocked"/> when the start is
    /// impassable or no neighbour of the target is passable and connected to the start.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A tile is outside the map or the limit is outside 1..<see cref="PathfinderConfig.MaxNodeLimit"/>.</exception>
    public PathResult FindPathToAdjacent(int start, int target, List<int> path, int nodeLimit) => FindPathToAdjacent(start, target, path, nodeLimit, DropRule.None);

    /// <summary><see cref="FindPathToAdjacent(int, int, List{int}, int)"/> that may also jump down by <paramref name="drops"/> (iteration 2, Б5).</summary>
    /// <exception cref="ArgumentOutOfRangeException">A tile is outside the map or the limit is outside 1..<see cref="PathfinderConfig.MaxNodeLimit"/>.</exception>
    public PathResult FindPathToAdjacent(int start, int target, List<int> path, int nodeLimit, in DropRule drops)
    {
        ArgumentNullException.ThrowIfNull(path);
        CheckTile(start, nameof(start));
        CheckTile(target, nameof(target));
        PathfinderConfig.ValidateNodeLimit(nodeLimit);
        path.Clear();
        int startComponent = Connectivity.GetComponent(start);
        if (startComponent == ConnectivityMap.NoComponent || !HasReachableNeighbour(startComponent, target, drops))
        {
            return PathResult.Fail(PathStatus.Blocked);
        }

        _search.Use(Grid);
        return _search.Search(start, target, PathGoalKind.Adjacent, nodeLimit, path, drops);
    }

    /// <summary>
    /// True when a walker on tile <paramref name="from"/> can get to tile <paramref name="to"/> (both passable), jumping down by
    /// <paramref name="drops"/> where it must (iteration 2, Б5).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A tile is outside the map.</exception>
    public bool IsReachable(int from, int to, in DropRule drops)
    {
        int a = Connectivity.GetComponent(from);
        int b = Connectivity.GetComponent(to);
        return a != ConnectivityMap.NoComponent && b != ConnectivityMap.NoComponent && Leads(a, b, drops);
    }

    /// <summary>True when a walker on tile <paramref name="from"/> can get next to tile <paramref name="target"/> (one of its eight neighbours), by <paramref name="drops"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A tile is outside the map.</exception>
    public bool CanReachNextTo(int from, int target, in DropRule drops)
    {
        CheckTile(target, nameof(target));
        int component = Connectivity.GetComponent(from);
        return component != ConnectivityMap.NoComponent && HasReachableNeighbour(component, target, drops);
    }

    // True when component `from` leads to component `to`: the same, or reached by the one-way jumps of `drops`.
    private bool Leads(int from, int to, in DropRule drops)
    {
        if (from == to)
        {
            return true;
        }

        if (!drops.Enabled || Grid.RaisedTiles == 0)
        {
            return false;
        }

        Connectivity.Rebuild();
        if (_dropLinks is null || !_dropLinks.IsFor(Connectivity.ComponentPasses, drops))
        {
            _dropLinks = DropLinks.Build(this, drops);
        }

        return _dropLinks.Leads(from, to);
    }

    /// <summary>
    /// Runs the search a request asks for (<see cref="FindPath"/> or <see cref="FindPathToAdjacent"/>).
    /// </summary>
    public PathResult Find(int start, int goal, PathGoalKind kind, List<int> path, int nodeLimit) =>
        kind == PathGoalKind.Adjacent ? FindPathToAdjacent(start, goal, path, nodeLimit) : FindPath(start, goal, path, nodeLimit);

    /// <summary>
    /// The tile next to <paramref name="target"/> that a walker at <paramref name="start"/> reaches most cheaply
    /// (see <see cref="FindPathToAdjacent"/>); false when there is none or the limit ran out first.
    /// </summary>
    public bool TryFindApproachTile(int start, int target, int nodeLimit, out int tile)
    {
        PathResult result = FindPathToAdjacent(start, target, _scratch, nodeLimit);
        tile = result.Status == PathStatus.Found ? result.EndTile : -1;
        return result.Status == PathStatus.Found;
    }

    private bool HasReachableNeighbour(int component, int target, in DropRule drops)
    {
        int x = Grid.XOf(target);
        int y = Grid.YOf(target);
        for (int d = 0; d < PassabilityGrid.DirectionCount; d++)
        {
            int nx = x + PassabilityGrid.DirectionX(d);
            int ny = y + PassabilityGrid.DirectionY(d);
            if (!Grid.Contains(nx, ny))
            {
                continue;
            }

            int neighbour = Connectivity.GetComponent(Grid.Index(nx, ny));
            if (neighbour != ConnectivityMap.NoComponent && Leads(component, neighbour, drops))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The one-way links between components that the jumps down of one <see cref="DropRule"/> add (iteration 2, Б5): from the
    /// component of a raised tile to the component of every tile it may jump onto. Built from the raised tiles only (the walls),
    /// so a few hundred links at most; the components each one leads to are found by a breadth-first walk and kept.
    /// </summary>
    private sealed class DropLinks
    {
        private readonly Dictionary<int, List<int>> _links = [];
        private readonly Dictionary<int, HashSet<int>> _reached = [];
        private readonly long _passes;
        private readonly DropRule _rule;

        private DropLinks(long passes, DropRule rule)
        {
            _passes = passes;
            _rule = rule;
        }

        public bool IsFor(long passes, in DropRule rule) => passes == _passes && rule == _rule;

        public static DropLinks Build(Pathfinder pathfinder, in DropRule rule)
        {
            PassabilityGrid grid = pathfinder.Grid;
            ConnectivityMap connectivity = pathfinder.Connectivity;
            var links = new DropLinks(connectivity.ComponentPasses, rule);
            foreach (int tile in grid.RaisedTileIndices())
            {
                int x = grid.XOf(tile);
                int y = grid.YOf(tile);
                int mask = grid.DropMaskAt(tile, x, y, rule);
                if (mask == 0)
                {
                    continue;
                }

                int from = connectivity.GetComponent(tile);
                for (int d = 0; d < 4; d++)
                {
                    if ((mask & (1 << d)) == 0)
                    {
                        continue;
                    }

                    int to = connectivity.GetComponent(grid.Index(x + PassabilityGrid.DirectionX(d), y + PassabilityGrid.DirectionY(d)));
                    if (from == ConnectivityMap.NoComponent || to == ConnectivityMap.NoComponent || from == to)
                    {
                        continue;
                    }

                    if (!links._links.TryGetValue(from, out List<int>? targets))
                    {
                        links._links[from] = targets = [];
                    }

                    if (!targets.Contains(to))
                    {
                        targets.Add(to);
                    }
                }
            }

            return links;
        }

        public bool Leads(int from, int to)
        {
            if (!_reached.TryGetValue(from, out HashSet<int>? reached))
            {
                reached = [from];
                var queue = new Queue<int>();
                queue.Enqueue(from);
                while (queue.Count > 0)
                {
                    if (_links.TryGetValue(queue.Dequeue(), out List<int>? targets))
                    {
                        foreach (int next in targets)
                        {
                            if (reached.Add(next))
                            {
                                queue.Enqueue(next);
                            }
                        }
                    }
                }

                _reached[from] = reached;
            }

            return reached.Contains(to);
        }
    }

    private void CheckTile(int index, string name)
    {
        if (!Grid.ContainsIndex(index))
        {
            throw new ArgumentOutOfRangeException(name, index, $"Tile index outside the {Grid.Size}x{Grid.Size} map.");
        }
    }
}
