using Core.Buildings;
using Core.Fog;
using Core.Geometry;
using Core.Sim;
using Core.Tiles;
using Core.WorldGen;
using Godot;

namespace Game.World;

/// <summary>The layers of one 32×32 chunk (ADR 0010): flat ground, edge overlays, river ribbons, road overlays, y-sorted objects and decor. Cells use map coordinates.</summary>
public sealed class WorldChunk
{
    internal WorldChunk(TileMapLayer ground, TileMapLayer edges, RiverLayer river, TileMapLayer roads, TileMapLayer kerbs, TileMapLayer objects, TileMapLayer decor)
    {
        Ground = ground;
        Edges = edges;
        River = river;
        Roads = roads;
        Kerbs = kerbs;
        Objects = objects;
        Decor = decor;
    }

    /// <summary>The chunk shown, valid while <see cref="IsActive"/>.</summary>
    public ChunkCoord Coord { get; internal set; }

    /// <summary>Ground layer (no y-sort, one rendering quadrant per chunk).</summary>
    public TileMapLayer Ground { get; }

    /// <summary>
    /// Edge overlay layer: a stronger neighbouring ground kind spills over the shared edge of a tile (shore bands, soft
    /// biome borders); no y-sort, same z as the ground, drawn right after it. Built from the terrain alone.
    /// </summary>
    public TileMapLayer Edges { get; }

    /// <summary>
    /// River ribbons over the land of explored river tiles (<see cref="RiverLayer"/>); same z as the ground, drawn after the
    /// edges and before the roads. Rebuilt with the objects (fog version).
    /// </summary>
    public RiverLayer River { get; }

    /// <summary>
    /// Road overlay layer: trail and road diamonds over the ground of explored tiles (no y-sort, same z as the ground, drawn
    /// right after it). Cells use map coordinates.
    /// </summary>
    public TileMapLayer Roads { get; }

    /// <summary>
    /// Step 3a: kerb layer — the dark edge of the built roads (<see cref="RoadKerbs"/>) over <see cref="Roads"/> on each side where the
    /// street ends (no y-sort, same z as the ground, drawn right after the roads). Rebuilt with the objects, and together with
    /// <see cref="Roads"/> when a neighbouring chunk's tiles change (its roads decide the kerbs and the ruts along the shared border).
    /// </summary>
    public TileMapLayer Kerbs { get; }

    /// <summary>The neighbouring chunks' tile versions (summed) the kerbs were built for (<see cref="Kerbs"/>).</summary>
    internal long KerbNeighbours { get; set; }

    /// <summary>Objects layer (y-sorted under the shared objects root).</summary>
    public TileMapLayer Objects { get; }

    /// <summary>
    /// Decor layer (y-sorted under the shared objects root, like <see cref="Objects"/>): tufts, flowers, pebbles and the like
    /// on explored free tiles (<see cref="DecorRules"/>); rebuilt with the objects.
    /// </summary>
    public TileMapLayer Decor { get; }

    /// <summary>True while the chunk is shown; false while pooled.</summary>
    public bool IsActive { get; internal set; }

    /// <summary>Fog chunk version the objects layer was built for.</summary>
    internal long FogVersion { get; set; }

    /// <summary>Tile-change (resources, flora, roads, occupancy) chunk version the objects layer was built for.</summary>
    internal long TileVersion { get; set; }

    /// <summary>True when <see cref="Decor"/> was filled (false while the far zoom leaves it out, ADR 0031).</summary>
    public bool HasDecor { get; internal set; }
}

/// <summary>
/// Creates chunk layers around the camera and returns far ones to a pool (ADR 0010). Only reads the map and the fog:
/// ground cells come from the terrain, river ribbons (<see cref="RiverLayer"/>, animated only inside the view), objects (resources, points of interest, sites, the start marker) and decor appear only
/// on explored tiles and are rebuilt when the fog or the tile changes of their chunk change.
/// </summary>
public sealed class ChunkManager
{
    private const int GroundZBase = -1000;

    // The four edge neighbours in the order of the edge overlays' mask bits.
    private static readonly (int Dx, int Dy)[] _sides = [(-1, 0), (0, -1), (1, 0), (0, 1)];
    private const int VisibleMargin = 1;
    private const int KeepMargin = 2;

    private readonly Node2D _groundRoot;
    private readonly Node2D _objectsRoot;
    private readonly List<WorldChunk> _pool = [];
    private readonly Dictionary<ChunkCoord, WorldChunk> _active = [];
    private readonly Dictionary<ChunkCoord, List<(int X, int Y, WorldObject Object)>> _placed = [];
    private Simulation? _sim;
    private (int X, int Y) _marker;
    private readonly List<ChunkCoord> _wanted = [];
    private readonly List<ChunkCoord> _release = [];
    private readonly List<WorldChunk> _stale = [];
    private readonly byte[] _fogChunk = new byte[ChunkCoord.Size * ChunkCoord.Size];
    private readonly bool[] _taken = new bool[ChunkCoord.Size * ChunkCoord.Size];
    private readonly List<(int X, int Y, WorldObject Object)> _objects = [];
    private readonly List<(int X, int Y, WorldObject Object)> _decor = [];

    private WorldArt? _art;
    private GameWorld? _world;
    private bool[] _visible = [];
    private bool[] _needed = [];
    private bool[] _keep = [];
    private Rect2 _lastView;
    private int _chunksPerSide;
    private int _riverPhase;

    /// <summary>Creates a manager that parents ground layers under <paramref name="groundRoot"/> and objects under <paramref name="objectsRoot"/>.</summary>
    public ChunkManager(Node2D groundRoot, Node2D objectsRoot)
    {
        _groundRoot = groundRoot;
        _objectsRoot = objectsRoot;
    }

    /// <summary>The art in use while bound.</summary>
    public WorldArt? Art => _art;

    /// <summary>Active chunks by coordinate.</summary>
    public IReadOnlyDictionary<ChunkCoord, WorldChunk> Active => _active;

    /// <summary>Chunks waiting in the pool.</summary>
    public int PooledCount => _pool.Count;

    /// <summary>Chunks wanted (visible plus margin) but not built yet.</summary>
    public int PendingCount { get; private set; }

    /// <summary>Active chunks whose objects and roads still wait for a rebuild after the last <see cref="Update"/>.</summary>
    public int StaleCount { get; private set; }

    /// <summary>Time the last <see cref="Update"/> took, in microseconds (statistics).</summary>
    public ulong LastUpdateUsec { get; private set; }

    /// <summary>Chunks built by the last <see cref="Update"/> (statistics).</summary>
    public int LastBuilds { get; private set; }

    /// <summary>Total chunk builds since binding (statistics).</summary>
    public long BuildCount { get; private set; }

    /// <summary>
    /// True at the far zoom (<see cref="WorldCamera.LodBelow"/> and wider, ADR 0031): the decor tufts, flowers and pebbles — a
    /// pixel or two there — are neither built nor drawn. Back to near, the chunks get their decor again within the per-frame
    /// budget, nearest first.
    /// </summary>
    public bool IsFar { get; private set; }

    /// <summary>Switches the far zoom's level of detail on or off (see <see cref="IsFar"/>).</summary>
    public void SetFar(bool far)
    {
        if (far == IsFar)
        {
            return;
        }

        IsFar = far;
        foreach (WorldChunk chunk in _active.Values.Concat(_pool))
        {
            chunk.Decor.Visible = chunk.IsActive && !far && chunk.HasDecor;
            chunk.Objects.Material = ObjectMaterial;
        }
    }

    // The wind bends crowns by a pixel or two: below a screen pixel at the far zoom, so the objects go without the shader there.
    private Material? ObjectMaterial => IsFar ? null : WorldArt.WindMaterial;

    /// <summary>Starts showing <paramref name="world"/>.</summary>
    public void Bind(GameWorld world, WorldArt art, Simulation? simulation = null)
    {
        Unbind();
        _world = world;
        _art = art;
        _sim = simulation;
        _chunksPerSide = ChunkCoord.CountPerSide(world.Size);
        int count = _chunksPerSide * _chunksPerSide;
        _visible = new bool[count];
        _needed = new bool[count];
        _keep = new bool[count];
        _lastView = default;

        WorldMap map = world.Map;
        _marker = MarkerTile();
        Place(_marker.X, _marker.Y, WorldObject.StartMarker);
        for (int i = 0; i < map.PointsOfInterest.Count; i++)
        {
            // Wave 4: a lair is a place of power of its kind (mine, quarry, grove, farmstead), each with its own art.
            PointOfInterest poi = map.PointsOfInterest[i];
            WorldObject sprite = poi.Kind == PoiKind.Lair && simulation is not null && Core.Loot.LairSites.IsLair(simulation, i)
                ? WorldArt.LairObjectOf(Core.Loot.LairSites.KindOf(simulation, i).Id)
                : WorldArt.ObjectOf(poi.Kind);
            Place(poi.X, poi.Y, sprite);
        }

        foreach (SettlementSite site in map.SettlementSites)
        {
            Place(site.X, site.Y, WorldObject.SettlementSite);
        }
    }

    /// <summary>Releases every chunk to the pool and forgets the world.</summary>
    public void Unbind()
    {
        foreach (WorldChunk chunk in _active.Values)
        {
            Deactivate(chunk);
        }

        _active.Clear();
        _placed.Clear();
        _world = null;
        _art = null;
        _sim = null;
        PendingCount = 0;
    }

    /// <summary>
    /// Brings the chunk set in line with the camera's world rectangle: releases chunks beyond the keep margin, then
    /// builds missing chunks (visible first, nearest first) until <paramref name="maxBuilds"/> or
    /// <paramref name="budgetUsec"/> is used up (at least one build per call when any is missing).
    /// </summary>
    public void Update(Rect2 view, int maxBuilds, ulong budgetUsec)
    {
        if (_world is null || _art is null)
        {
            return;
        }

        MoveMarker();
        ulong start = Time.GetTicksUsec();
        long builds = BuildCount;
        if (view != _lastView)
        {
            _lastView = view;
            ComputeSets(view);
            ReleaseFar();
        }

        // Stale chunks (new fog or tile version) share the per-frame budget with new builds and go first.
        int refreshed = RefreshStale(view, maxBuilds, budgetUsec);
        ulong spent = Time.GetTicksUsec() - start;
        BuildMissing(view, maxBuilds - refreshed, budgetUsec > spent ? budgetUsec - spent : 0);
        AnimateRivers();
        LastBuilds = (int)(BuildCount - builds);
        LastUpdateUsec = Time.GetTicksUsec() - start;
    }

    /// <summary>Builds every wanted chunk for <paramref name="view"/> now, without a budget (smoke test, benchmark start).</summary>
    public void BuildAll(Rect2 view)
    {
        _lastView = default;
        Update(view, int.MaxValue, ulong.MaxValue);
    }

    /// <summary>Number of decor cells a chunk must show for the current fog and tile changes (smoke test).</summary>
    public int ExpectedDecorCount(ChunkCoord coord)
    {
        if (_world is null)
        {
            return 0;
        }

        CollectObjects(coord);
        CollectDecor(coord);
        return _decor.Count;
    }

    /// <summary>Number of object cells a chunk must show for the current fog (smoke test).</summary>
    public int ExpectedObjectCount(ChunkCoord coord)
    {
        if (_world is null)
        {
            return 0;
        }

        CollectObjects(coord);
        return _objects.Count;
    }

    // Moves the river flow on by one phase every RiverLayer.PhaseMs, redrawing only the chunks inside the view.
    private void AnimateRivers()
    {
        int phase = RiverLayer.PhaseAt(Time.GetTicksMsec());
        if (phase == _riverPhase)
        {
            return;
        }

        _riverPhase = phase;
        foreach (WorldChunk chunk in _active.Values)
        {
            if (_visible[(chunk.Coord.Y * _chunksPerSide) + chunk.Coord.X])
            {
                chunk.River.SetPhase(phase);
            }
        }
    }

    // The settlement marker stands in the middle of the settlement center (campfire, then town hall) and at the start
    // point while there is none.
    private (int X, int Y) MarkerTile() =>
        (_sim is not null ? Construction.CenterTile(_sim) : null) ?? (_world!.Map.Start.X, _world.Map.Start.Y);

    // Follows the center: when it appears or is replaced, moves the marker and marks the chunks it leaves and enters stale.
    private void MoveMarker()
    {
        (int X, int Y) target = MarkerTile();
        if (target == _marker)
        {
            return;
        }

        ChunkCoord from = ChunkCoord.OfTile(_marker.X, _marker.Y);
        if (_placed.TryGetValue(from, out List<(int X, int Y, WorldObject Object)>? list))
        {
            list.Remove((_marker.X, _marker.Y, WorldObject.StartMarker));
        }

        _marker = target;
        Place(target.X, target.Y, WorldObject.StartMarker);
        foreach (ChunkCoord coord in (ReadOnlySpan<ChunkCoord>)[from, ChunkCoord.OfTile(target.X, target.Y)])
        {
            if (_active.TryGetValue(coord, out WorldChunk? chunk))
            {
                chunk.TileVersion = -1; // not a real version: the chunk counts as stale and is rebuilt
            }
        }
    }

    private void Place(int x, int y, WorldObject obj)
    {
        ChunkCoord coord = ChunkCoord.OfTile(x, y);
        if (!_placed.TryGetValue(coord, out List<(int, int, WorldObject)>? list))
        {
            list = [];
            _placed[coord] = list;
        }

        list.Add((x, y, obj));
    }

    private void ComputeSets(Rect2 view)
    {
        Array.Clear(_visible);
        Array.Clear(_needed);
        Array.Clear(_keep);
        int n = _chunksPerSide;
        int span = ChunkCoord.Size;

        // Candidate range: tile bounding box of the view's corners (ground picks ignore heights, so pad by a chunk).
        (int x0, int y0, int x1, int y1) = TileBounds(view);
        int cx0 = Math.Clamp(Math.Min(x0, x1) / span - 1, 0, n - 1);
        int cx1 = Math.Clamp(Math.Max(x0, x1) / span + 1, 0, n - 1);
        int cy0 = Math.Clamp(Math.Min(y0, y1) / span - 1, 0, n - 1);
        int cy1 = Math.Clamp(Math.Max(y0, y1) / span + 1, 0, n - 1);
        for (int cy = cy0; cy <= cy1; cy++)
        {
            for (int cx = cx0; cx <= cx1; cx++)
            {
                if (ChunkRect(cx, cy).Intersects(view))
                {
                    _visible[(cy * n) + cx] = true;
                }
            }
        }

        Dilate(_visible, _needed, VisibleMargin);
        Dilate(_visible, _keep, KeepMargin);
    }

    private void Dilate(bool[] source, bool[] target, int radius)
    {
        int n = _chunksPerSide;
        for (int cy = 0; cy < n; cy++)
        {
            for (int cx = 0; cx < n; cx++)
            {
                if (!source[(cy * n) + cx])
                {
                    continue;
                }

                for (int y = Math.Max(cy - radius, 0); y <= Math.Min(cy + radius, n - 1); y++)
                {
                    for (int x = Math.Max(cx - radius, 0); x <= Math.Min(cx + radius, n - 1); x++)
                    {
                        target[(y * n) + x] = true;
                    }
                }
            }
        }
    }

    private static (int X0, int Y0, int X1, int Y1) TileBounds(Rect2 view)
    {
        int minX = int.MaxValue;
        int minY = int.MaxValue;
        int maxX = int.MinValue;
        int maxY = int.MinValue;
        foreach (Vector2 corner in new[] { view.Position, view.Position + new Vector2(view.Size.X, 0), view.End, view.Position + new Vector2(0, view.Size.Y) })
        {
            (int x, int y) = IsoProjection.TileAtPixel((int)Math.Floor(corner.X), (int)Math.Floor(corner.Y));
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }

        return (Math.Max(minX, 0), Math.Max(minY, 0), Math.Max(maxX, 0), Math.Max(maxY, 0));
    }

    // Screen bounding box of a chunk's diamond including the highest blocks.
    private Rect2 ChunkRect(int cx, int cy)
    {
        int x0 = cx * ChunkCoord.Size;
        int y0 = cy * ChunkCoord.Size;
        int last = ChunkCoord.Size - 1;
        float left = IsoProjection.TileCenter(x0, y0 + last).Px - IsoProjection.HalfWidth;
        float right = IsoProjection.TileCenter(x0 + last, y0).Px + IsoProjection.HalfWidth;
        float top = IsoProjection.TileCenter(x0, y0, TerrainMap.MaxHeight).Py - IsoProjection.HalfHeight;
        float bottom = IsoProjection.TileCenter(x0 + last, y0 + last).Py + IsoProjection.HalfHeight;

        // Objects stick up above their tile (the art table gives how far above the ground centre).
        int rise = Math.Max(_art?.ObjectRise ?? 0, IsoProjection.TileHeight);
        return new Rect2(left, top - rise, right - left, bottom - top + rise);
    }

    private void ReleaseFar()
    {
        _release.Clear();
        foreach (KeyValuePair<ChunkCoord, WorldChunk> pair in _active)
        {
            if (!_keep[(pair.Key.Y * _chunksPerSide) + pair.Key.X])
            {
                _release.Add(pair.Key);
            }
        }

        foreach (ChunkCoord coord in _release)
        {
            Deactivate(_active[coord]);
            _active.Remove(coord);
        }
    }

    private void BuildMissing(Rect2 view, int maxBuilds, ulong budgetUsec)
    {
        _wanted.Clear();
        int n = _chunksPerSide;
        for (int i = 0; i < _needed.Length; i++)
        {
            var coord = new ChunkCoord(i % n, i / n);
            if (_needed[i] && !_active.ContainsKey(coord))
            {
                _wanted.Add(coord);
            }
        }

        PendingCount = _wanted.Count;
        if (_wanted.Count == 0)
        {
            return;
        }

        Vector2 centre = view.GetCenter();
        _wanted.Sort((a, b) =>
        {
            bool va = _visible[(a.Y * n) + a.X];
            bool vb = _visible[(b.Y * n) + b.X];
            if (va != vb)
            {
                return va ? -1 : 1;
            }

            return ChunkRect(a.X, a.Y).GetCenter().DistanceSquaredTo(centre).CompareTo(ChunkRect(b.X, b.Y).GetCenter().DistanceSquaredTo(centre));
        });

        ulong start = Time.GetTicksUsec();
        int built = 0;
        foreach (ChunkCoord coord in _wanted)
        {
            if (built >= maxBuilds || (built > 0 && Time.GetTicksUsec() - start >= budgetUsec))
            {
                break;
            }

            Build(coord);
            built++;
        }

        PendingCount = _wanted.Count - built;
    }

    private void Build(ChunkCoord coord)
    {
        WorldChunk chunk = Rent();
        chunk.Coord = coord;
        chunk.IsActive = true;
        _active[coord] = chunk;
        BuildCount++;

        GameWorld world = _world!;
        WorldArt art = _art!;
        TerrainMap terrain = world.Map.Terrain;
        ReadOnlySpan<byte> heights = terrain.Heights;
        ReadOnlySpan<Biome> biomes = terrain.Biomes;
        ReadOnlySpan<TileFeatures> features = terrain.Features;
        int size = world.Size;
        int x0 = coord.X * ChunkCoord.Size;
        int y0 = coord.Y * ChunkCoord.Size;
        TileMapLayer ground = chunk.Ground;
        for (int y = y0; y < y0 + ChunkCoord.Size; y++)
        {
            int row = y * size;
            for (int x = x0; x < x0 + ChunkCoord.Size; x++)
            {
                int i = row + x;
                (int source, Vector2I coords) = art.GroundCell(biomes[i], features[i], heights[i], WorldArt.VariantOf(x, y));
                ground.SetCell(new Vector2I(x, y), source, coords);
            }
        }

        // Back-to-front chunk order for overlapping raised blocks: deeper (larger cx + cy) chunks draw later.
        ground.ZIndex = GroundZBase + coord.X + coord.Y;
        ground.Visible = true;
        BuildEdges(chunk);
        chunk.Edges.ZIndex = ground.ZIndex;
        chunk.Edges.Visible = true;
        chunk.River.ZIndex = ground.ZIndex;
        chunk.River.SetPhase(_riverPhase);
        chunk.River.Visible = true;
        BuildObjects(chunk);
        chunk.Roads.ZIndex = ground.ZIndex;
        chunk.Roads.Visible = true;
        chunk.Kerbs.ZIndex = ground.ZIndex;
        chunk.Kerbs.Visible = true;
        chunk.Objects.Visible = true;
        chunk.Decor.Visible = chunk.HasDecor;
    }

    private void BuildObjects(WorldChunk chunk)
    {
        TileMapLayer layer = chunk.Objects;
        layer.Clear();
        chunk.FogVersion = _world!.Fog.GetChunkVersion(chunk.Coord.X, chunk.Coord.Y);
        chunk.TileVersion = _world.Tiles.GetChunkVersion(chunk.Coord.X, chunk.Coord.Y);
        WorldArt art = _art!;
        ReadOnlySpan<byte> heights = _world.Map.Terrain.Heights;
        int size = _world.Size;
        TerrainMap terrain = _world.Map.Terrain;
        CollectObjects(chunk.Coord);
        chunk.River.Rebuild(_world, art, chunk.Coord, _fogChunk);
        foreach ((int x, int y, WorldObject obj) in _objects)
        {
            // Trees and rocks get their species or art variant and a small jitter (presentation only, from the coordinates).
            (Vector2I coords, int alternative) = art.ObjectCell(obj, terrain.GetBiome(x, y), x, y, heights[(y * size) + x]);
            layer.SetCell(new Vector2I(x, y), WorldArt.ObjectSource, coords, alternative);
        }

        BuildRoads(chunk);
        BuildKerbs(chunk);
        BuildDecor(chunk);
    }

    // Decor cells on explored free tiles (none at the far zoom). CollectObjects has just filled _fogChunk and _taken for this chunk.
    private void BuildDecor(WorldChunk chunk)
    {
        TileMapLayer layer = chunk.Decor;
        layer.Clear();
        chunk.HasDecor = !IsFar;
        layer.Visible = chunk.HasDecor && chunk.IsActive;
        if (IsFar)
        {
            return;
        }

        WorldArt art = _art!;
        ReadOnlySpan<byte> heights = _world!.Map.Terrain.Heights;
        int size = _world.Size;
        CollectDecor(chunk.Coord);
        foreach ((int x, int y, WorldObject obj) in _decor)
        {
            layer.SetCell(new Vector2I(x, y), WorldArt.ObjectSource, art.ObjectTile(obj), heights[(y * size) + x]);
        }
    }

    // Fills _decor for the chunk whose fog and objects CollectObjects has just gathered: explored dry land without an object
    // (node, flora, special), a building or a road.
    private void CollectDecor(ChunkCoord coord)
    {
        _decor.Clear();
        GameWorld world = _world!;
        TerrainMap terrain = world.Map.Terrain;
        TileChanges tiles = world.Tiles;
        bool anyRoad = tiles.HasRoads;
        bool anyOccupied = tiles.OccupiedTiles != 0;
        int x0 = coord.X * ChunkCoord.Size;
        int y0 = coord.Y * ChunkCoord.Size;
        for (int ly = 0; ly < ChunkCoord.Size; ly++)
        {
            for (int lx = 0; lx < ChunkCoord.Size; lx++)
            {
                int local = (ly * ChunkCoord.Size) + lx;
                int x = x0 + lx;
                int y = y0 + ly;
                if (_fogChunk[local] == (byte)FogState.Unknown || _taken[local]
                    || (terrain.GetFeatures(x, y) & (TileFeatures.Water | TileFeatures.River)) != 0
                    || (anyOccupied && tiles.IsOccupied(x, y))
                    || (anyRoad && tiles.GetRoadClass(x, y) != RoadClass.None)
                    || WorldNames.IsVein(tiles.GetEffectiveResource(x, y))
                    || DecorRules.DecorAt(terrain.GetBiome(x, y), x, y) is not { } decor)
                {
                    continue;
                }

                _decor.Add((x, y, decor));
            }
        }
    }

    // Trail and road overlays on explored tiles, lifted like the ground tile they lie on. CollectObjects has just filled
    // _fogChunk for this chunk.
    // One overlay per tile: the strongest edge neighbour (same visual height, higher rank) spills over every edge it or an
    // equally strong neighbour shares with the tile. Neighbours across the chunk border are read from the map.
    private void BuildEdges(WorldChunk chunk)
    {
        TileMapLayer layer = chunk.Edges;
        layer.Clear();
        WorldArt art = _art!;
        TerrainMap terrain = _world!.Map.Terrain;
        int size = _world.Size;
        int x0 = chunk.Coord.X * ChunkCoord.Size;
        int y0 = chunk.Coord.Y * ChunkCoord.Size;
        ReadOnlySpan<(int Dx, int Dy)> edges = [(-1, 0), (0, -1), (1, 0), (0, 1)];
        for (int y = y0; y < y0 + ChunkCoord.Size; y++)
        {
            for (int x = x0; x < x0 + ChunkCoord.Size; x++)
            {
                Biome biome = terrain.GetBiome(x, y);
                TileFeatures features = terrain.GetFeatures(x, y);
                int height = art.VisualHeight(biome, features, terrain.GetHeight(x, y));
                int ownRank = WorldArt.EdgeRankOf(biome, features);
                int bestRank = ownRank;
                int bestKind = -1;
                for (int e = 0; e < 4; e++)
                {
                    int nx = x + edges[e].Dx;
                    int ny = y + edges[e].Dy;
                    if ((uint)nx >= (uint)size || (uint)ny >= (uint)size)
                    {
                        continue;
                    }

                    Biome nb = terrain.GetBiome(nx, ny);
                    TileFeatures nf = terrain.GetFeatures(nx, ny);
                    if (art.VisualHeight(nb, nf, terrain.GetHeight(nx, ny)) != height)
                    {
                        continue;
                    }

                    int rank = WorldArt.EdgeRankOf(nb, nf);
                    if (rank > bestRank)
                    {
                        bestRank = rank;
                        bestKind = WorldArt.EdgeKindOf(nb, nf);
                    }
                }

                if (bestKind < 0)
                {
                    continue;
                }

                int mask = 0;
                for (int e = 0; e < 4; e++)
                {
                    int nx = x + edges[e].Dx;
                    int ny = y + edges[e].Dy;
                    if ((uint)nx >= (uint)size || (uint)ny >= (uint)size)
                    {
                        continue;
                    }

                    Biome nb = terrain.GetBiome(nx, ny);
                    TileFeatures nf = terrain.GetFeatures(nx, ny);
                    if (art.VisualHeight(nb, nf, terrain.GetHeight(nx, ny)) == height && WorldArt.EdgeRankOf(nb, nf) == bestRank)
                    {
                        mask |= 1 << e;
                    }
                }

                layer.SetCell(new Vector2I(x, y), WorldArt.GroundSource, art.EdgeTile(bestKind, mask, WorldArt.EdgeVariantOf(x, y)), height);
            }
        }
    }

    // Trail, road and ore vein overlays (a road wins a tile shared with a vein). Veins follow the effective resource
    // layer, so a mined-out tile loses its streaks (ADR 0010).
    private void BuildRoads(WorldChunk chunk)
    {
        TileMapLayer layer = chunk.Roads;
        layer.Clear();
        TileChanges tiles = _world!.Tiles;
        FogOfWar fog = _world.Fog;
        WorldArt art = _art!;
        TerrainMap terrain = _world.Map.Terrain;
        int x0 = chunk.Coord.X * ChunkCoord.Size;
        int y0 = chunk.Coord.Y * ChunkCoord.Size;
        for (int ly = 0; ly < ChunkCoord.Size; ly++)
        {
            for (int lx = 0; lx < ChunkCoord.Size; lx++)
            {
                int x = x0 + lx;
                int y = y0 + ly;
                if (fog.GetState(x, y) == FogState.Unknown)
                {
                    continue;
                }

                // Step 3a: a packed road running straight shows its wheel ruts along the street (RoadKerbs.RunOf).
                int variant = WorldArt.OverlayVariantOf(x, y);
                RoadClass road = tiles.HasRoads ? tiles.GetRoadClass(x, y) : RoadClass.None;
                Vector2I? overlay = road == RoadClass.None ? null
                    : art.RoadTile(road, road == RoadClass.Road ? RoadKerbs.RunOf(ShownRoad(x - 1, y), ShownRoad(x, y - 1), ShownRoad(x + 1, y), ShownRoad(x, y + 1)) : RoadRun.None, variant);
                overlay ??= art.VeinTile(tiles.GetEffectiveResource(x, y), variant);
                if (overlay is not { } cell)
                {
                    continue;
                }

                int height = art.VisualHeight(terrain.GetBiome(x, y), terrain.GetFeatures(x, y), terrain.GetHeight(x, y));
                layer.SetCell(new Vector2I(x, y), WorldArt.GroundSource, cell, height);
            }
        }
    }

    // Step 3a: the kerbs of the chunk's road tiles (RoadKerbs): a dark line on each side whose neighbour is a lesser road, none or
    // unexplored; neighbours across the chunk border are read from the map. Remembers the neighbouring chunks' tile versions, so the
    // kerbs along the border follow a road laid next door (RefreshStale).
    private void BuildKerbs(WorldChunk chunk)
    {
        TileMapLayer layer = chunk.Kerbs;
        layer.Clear();
        chunk.KerbNeighbours = NeighbourTileVersions(chunk.Coord);
        GameWorld world = _world!;
        TileChanges tiles = world.Tiles;
        if (!tiles.HasRoads)
        {
            return;
        }

        WorldArt art = _art!;
        TerrainMap terrain = world.Map.Terrain;
        int x0 = chunk.Coord.X * ChunkCoord.Size;
        int y0 = chunk.Coord.Y * ChunkCoord.Size;
        for (int y = y0; y < y0 + ChunkCoord.Size; y++)
        {
            for (int x = x0; x < x0 + ChunkCoord.Size; x++)
            {
                RoadClass own = ShownRoad(x, y);
                if (own == RoadClass.None)
                {
                    continue;
                }

                int mask = RoadKerbs.MaskOf(own, tiles.GetBuiltRoad(x, y) != RoadClass.None, ShownRoad(x - 1, y), ShownRoad(x, y - 1), ShownRoad(x + 1, y), ShownRoad(x, y + 1));
                if (art.KerbTile(mask) is { } cell)
                {
                    layer.SetCell(new Vector2I(x, y), WorldArt.GroundSource, cell, art.VisualHeight(terrain.GetBiome(x, y), terrain.GetFeatures(x, y), terrain.GetHeight(x, y)));
                }
            }
        }
    }

    // The road class drawn on a tile: none off the map or on an unexplored tile.
    private RoadClass ShownRoad(int x, int y)
    {
        GameWorld world = _world!;
        return (uint)x >= (uint)world.Size || (uint)y >= (uint)world.Size || world.Fog.GetState(x, y) == FogState.Unknown
            ? RoadClass.None
            : world.Tiles.GetRoadClass(x, y);
    }

    // The sum of the tile versions of the four edge neighbours of a chunk (those on the map).
    private long NeighbourTileVersions(ChunkCoord coord)
    {
        TileChanges tiles = _world!.Tiles;
        long sum = 0;
        foreach ((int dx, int dy) in _sides)
        {
            int cx = coord.X + dx;
            int cy = coord.Y + dy;
            if ((uint)cx < (uint)_chunksPerSide && (uint)cy < (uint)_chunksPerSide)
            {
                sum += tiles.GetChunkVersion(cx, cy);
            }
        }

        return sum;
    }

    /// <summary>Number of vein streak cells a chunk must show on tiles without a road (smoke test).</summary>
    public int ExpectedVeinCount(ChunkCoord coord)
    {
        if (_world is null)
        {
            return 0;
        }

        CollectObjects(coord);
        int count = 0;
        for (int ly = 0; ly < ChunkCoord.Size; ly++)
        {
            for (int lx = 0; lx < ChunkCoord.Size; lx++)
            {
                int x = (coord.X * ChunkCoord.Size) + lx;
                int y = (coord.Y * ChunkCoord.Size) + ly;
                if (_fogChunk[(ly * ChunkCoord.Size) + lx] != (byte)FogState.Unknown
                    && _world.Tiles.GetRoadClass(x, y) == RoadClass.None
                    && WorldNames.IsVein(_world.Tiles.GetEffectiveResource(x, y)))
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>Number of road overlay cells a chunk must show for the current fog and roads (smoke test).</summary>
    public int ExpectedRoadCount(ChunkCoord coord)
    {
        if (_world is null)
        {
            return 0;
        }

        CollectObjects(coord);
        int count = 0;
        for (int ly = 0; ly < ChunkCoord.Size; ly++)
        {
            for (int lx = 0; lx < ChunkCoord.Size; lx++)
            {
                if (_fogChunk[(ly * ChunkCoord.Size) + lx] != (byte)FogState.Unknown
                    && _world.Tiles.GetRoadClass((coord.X * ChunkCoord.Size) + lx, (coord.Y * ChunkCoord.Size) + ly) != RoadClass.None)
                {
                    count++;
                }
            }
        }

        return count;
    }

    // Fills _objects with one object per explored tile of the chunk: specials (start, points, sites; lower
    // WorldObject value wins a shared tile) take precedence over resources.
    private void CollectObjects(ChunkCoord coord)
    {
        _objects.Clear();
        Array.Clear(_taken);
        GameWorld world = _world!;
        FogOfWar fog = world.Fog;
        int x0 = coord.X * ChunkCoord.Size;
        int y0 = coord.Y * ChunkCoord.Size;
        fog.CopyStates(coord, _fogChunk);
        if (_placed.TryGetValue(coord, out List<(int X, int Y, WorldObject Object)>? specials))
        {
            foreach ((int x, int y, WorldObject obj) in specials.OrderBy(s => s.Object))
            {
                int local = ((y - y0) * ChunkCoord.Size) + (x - x0);
                if (_fogChunk[local] != (byte)FogState.Unknown && !_taken[local])
                {
                    _taken[local] = true;

                    // An opened chest or ruins (K1): opening it moved the chunk's tile version on, so the chunk is rebuilt.
                    _objects.Add((x, y, world.Pois.IsOpenedAt(x, y) ? WorldArt.OpenedObjectOf(obj) : obj));
                }
            }
        }

        // Effective resources: gathered nodes are gone from the map (Core owns the stock, FR-WORLD-14).
        TileChanges tiles = world.Tiles;
        for (int ly = 0; ly < ChunkCoord.Size; ly++)
        {
            for (int lx = 0; lx < ChunkCoord.Size; lx++)
            {
                int local = (ly * ChunkCoord.Size) + lx;
                if (_fogChunk[local] == (byte)FogState.Unknown || _taken[local])
                {
                    continue;
                }

                // Flora first: a stump or a sapling in either stage is no node (a grown tree is a Tree resource below).
                WorldObject? obj = tiles.FloraTiles == 0 ? null : tiles.GetFlora(x0 + lx, y0 + ly) switch
                {
                    FloraState.Stump => WorldObject.Stump,
                    FloraState.Sapling => WorldObject.Sapling,
                    FloraState.Young => WorldObject.SaplingYoung,
                    _ => null,
                };
                obj ??= WorldArt.ObjectOf(tiles.GetEffectiveResource(x0 + lx, y0 + ly));
                if (obj is not null)
                {
                    _taken[local] = true;
                    _objects.Add((x0 + lx, y0 + ly, obj.Value));
                }
            }
        }
    }

    // Rebuilds the objects and roads of chunks whose fog or tile version moved on, nearest to the view centre first
    // (ties by coordinate, so the order is stable), until the build count or the time budget is used up. At least one
    // chunk is rebuilt per call when any is stale. Returns the number rebuilt; the rest stays stale for the next frames.
    private int RefreshStale(Rect2 view, int maxBuilds, ulong budgetUsec)
    {
        FogOfWar fog = _world!.Fog;
        TileChanges tiles = _world.Tiles;
        _stale.Clear();
        foreach (WorldChunk chunk in _active.Values)
        {
            if (fog.GetChunkVersion(chunk.Coord.X, chunk.Coord.Y) != chunk.FogVersion
                || tiles.GetChunkVersion(chunk.Coord.X, chunk.Coord.Y) != chunk.TileVersion
                || (!IsFar && !chunk.HasDecor))
            {
                _stale.Add(chunk);
            }
            else if (tiles.HasRoads && NeighbourTileVersions(chunk.Coord) != chunk.KerbNeighbours)
            {
                // Step 3a: a road laid next door changes the kerbs and the ruts along the shared border; only the road layers are rebuilt.
                BuildRoads(chunk);
                BuildKerbs(chunk);
            }
        }

        StaleCount = _stale.Count;
        if (_stale.Count == 0)
        {
            return 0;
        }

        if (_stale.Count > 1)
        {
            Vector2 centre = view.GetCenter();
            _stale.Sort((a, b) =>
            {
                int byDistance = ChunkRect(a.Coord.X, a.Coord.Y).GetCenter().DistanceSquaredTo(centre)
                    .CompareTo(ChunkRect(b.Coord.X, b.Coord.Y).GetCenter().DistanceSquaredTo(centre));
                if (byDistance != 0)
                {
                    return byDistance;
                }

                int byY = a.Coord.Y.CompareTo(b.Coord.Y);
                return byY != 0 ? byY : a.Coord.X.CompareTo(b.Coord.X);
            });
        }

        ulong start = Time.GetTicksUsec();
        int rebuilt = 0;
        foreach (WorldChunk chunk in _stale)
        {
            if (rebuilt >= maxBuilds || (rebuilt > 0 && Time.GetTicksUsec() - start >= budgetUsec))
            {
                break;
            }

            if (fog.GetChunkVersion(chunk.Coord.X, chunk.Coord.Y) == chunk.FogVersion && tiles.GetChunkVersion(chunk.Coord.X, chunk.Coord.Y) == chunk.TileVersion)
            {
                // Only the decor the far zoom left out.
                CollectObjects(chunk.Coord);
                BuildDecor(chunk);
            }
            else
            {
                BuildObjects(chunk);
            }

            rebuilt++;
        }

        StaleCount = _stale.Count - rebuilt;
        return rebuilt;
    }

    private WorldChunk Rent()
    {
        if (_pool.Count > 0)
        {
            WorldChunk pooled = _pool[^1];
            _pool.RemoveAt(_pool.Count - 1);
            return pooled;
        }

        TileSet tileSet = _art!.TileSet;
        var ground = new TileMapLayer
        {
            Name = $"Ground{_groundRoot.GetChildCount()}",
            TileSet = tileSet,
            YSortEnabled = false,
            RenderingQuadrantSize = ChunkCoord.Size,
            CollisionEnabled = false,
            NavigationEnabled = false,
            OcclusionEnabled = false,
        };
        var edges = new TileMapLayer
        {
            Name = $"Edges{_groundRoot.GetChildCount()}",
            TileSet = tileSet,
            YSortEnabled = false,
            RenderingQuadrantSize = ChunkCoord.Size,
            CollisionEnabled = false,
            NavigationEnabled = false,
            OcclusionEnabled = false,
        };
        var river = new RiverLayer { Name = $"River{_groundRoot.GetChildCount()}" };
        var roads = new TileMapLayer
        {
            Name = $"Roads{_groundRoot.GetChildCount()}",
            TileSet = tileSet,
            YSortEnabled = false,
            RenderingQuadrantSize = ChunkCoord.Size,
            CollisionEnabled = false,
            NavigationEnabled = false,
            OcclusionEnabled = false,
        };
        // Crowns, bushes and grass bend in the wind (ADR 0016); the material's mask keeps the other objects still.
        var kerbs = new TileMapLayer
        {
            Name = $"Kerbs{_groundRoot.GetChildCount()}",
            TileSet = tileSet,
            YSortEnabled = false,
            RenderingQuadrantSize = ChunkCoord.Size,
            CollisionEnabled = false,
            NavigationEnabled = false,
            OcclusionEnabled = false,
        };
        var objects = new TileMapLayer
        {
            Name = $"Objects{_groundRoot.GetChildCount()}",
            TileSet = tileSet,
            YSortEnabled = true,
            CollisionEnabled = false,
            NavigationEnabled = false,
            OcclusionEnabled = false,
            Material = ObjectMaterial,
        };
        var decor = new TileMapLayer
        {
            Name = $"Decor{_groundRoot.GetChildCount()}",
            TileSet = tileSet,
            YSortEnabled = true,
            CollisionEnabled = false,
            NavigationEnabled = false,
            OcclusionEnabled = false,
            Material = WorldArt.WindMaterial,
        };
        _groundRoot.AddChild(ground);
        _groundRoot.AddChild(edges);
        _groundRoot.AddChild(river);
        _groundRoot.AddChild(roads);
        _groundRoot.AddChild(kerbs);
        _objectsRoot.AddChild(objects);
        _objectsRoot.AddChild(decor);
        return new WorldChunk(ground, edges, river, roads, kerbs, objects, decor);
    }

    private void Deactivate(WorldChunk chunk)
    {
        chunk.Ground.Clear();
        chunk.Edges.Clear();
        chunk.River.Clear();
        chunk.Roads.Clear();
        chunk.Kerbs.Clear();
        chunk.Objects.Clear();
        chunk.Decor.Clear();
        chunk.Ground.Visible = false;
        chunk.Edges.Visible = false;
        chunk.River.Visible = false;
        chunk.Roads.Visible = false;
        chunk.Kerbs.Visible = false;
        chunk.Objects.Visible = false;
        chunk.Decor.Visible = false;
        chunk.IsActive = false;
        _pool.Add(chunk);
    }
}
