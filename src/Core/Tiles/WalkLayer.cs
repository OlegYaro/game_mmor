using Core.Content;
using Core.Determinism;
using Core.Pathfinding;
using Core.WorldGen;

namespace Core.Tiles;

/// <summary>
/// The walk layer of <see cref="TileChanges"/> (FR-WORLD-15, docs/research/roads-from-paths.md): per tile a walk counter
/// that grows by <see cref="RoadsBalanceDef.StepIncrement"/> with every step onto the tile and fades by 1 every
/// <see cref="RoadsBalanceDef.DecayEveryTicks"/>, and the tile's class (plain, trail, road) with hysteresis.
/// </summary>
/// <remarks>
/// <para><b>Lazy fading.</b> A tile stores the counter right after its last step and the tick of that step; the counter at
/// tick <c>t</c> is <c>max(0, counter − (t − tick) / decay)</c>, integer division. Nothing walks the map: reading a tile
/// computes it, a step writes it.</para>
/// <para><b>Class.</b> A step first lets the class fall to what the faded counter still keeps (a road below
/// <see cref="RoadsBalanceDef.RoadKeepThreshold"/> becomes a trail, a trail below
/// <see cref="RoadsBalanceDef.TrailKeepThreshold"/> plain ground), then adds the increment and raises the class at
/// <see cref="RoadsBalanceDef.TrailThreshold"/> and <see cref="RoadsBalanceDef.RoadThreshold"/>. Between two steps the
/// counter only falls, so the class only falls, and the tick of the next fall is known at the step:
/// <c>tick + (counter − keep + 1) × decay</c>. Those ticks wait in a sorted set and fall due in
/// <see cref="AdvanceTo"/> at the start of each tick, so the stored class is always the class of the current tick,
/// whoever reads it and whenever. The set is derived state: a load rebuilds it.</para>
/// <para><b>State.</b> Saves and the hash hold, in chunk order, the tiles whose counter is above 0 now: counter after the
/// last step, its tick and the current class. Tiles that faded to 0 are behaviourally equal to untouched ones; the daily
/// <see cref="Compact"/> drops them from memory, which changes neither the hash nor the behaviour.</para>
/// <para><b>Rivers.</b> A river tile (<see cref="TileFeatures.River"/>) is waded: entering it costs
/// <see cref="RoadsBalanceDef.RiverWadePermille"/> / 1000 of plain ground, in path cost and in step duration. Walks on it
/// are not counted, so no trail or road ever forms on a river. The river tiles are fixed by the terrain; while the map
/// has one, the costs are not uniform. A river is never cheaper than plain ground (the permille is at least 1000), so
/// <see cref="MinCost"/> and <see cref="CheapArea"/> ignore rivers and the A* heuristic stays admissible.</para>
/// <para><b>Built roads</b> (step 3a, A1-18, <see cref="Buildings.BuiltRoads"/>): a tile may also carry a road the player built (a trail,
/// a road or a paved road). It neither fades nor counts walks; the tile's class — what paths cost, steps take and the counts tell — is
/// the better of its trodden and its built class. The walks keep their own class for the hysteresis, the saves and the hash, so a game
/// without a built road hashes and plays as before. Built tiles are saved and hashed apart (<see cref="WriteBuilt"/>, <see cref="CaptureBuilt"/>).</para>
/// </remarks>
internal sealed class WalkLayer
{
    private readonly RoadsBalanceDef _roads;
    private readonly int _size;
    private readonly int _chunksPerSide;
    private readonly Chunk?[] _chunks;
    private readonly SortedSet<(long Due, int Tile)> _falls = [];
    private readonly Action<int> _touch;

    // Terrain features per tile (only the river bit is read), whether any tile is a river, and the river's cost and step permille.
    private readonly TileFeatures[] _features;
    private readonly bool _hasRivers;
    private readonly int _riverCost;
    private readonly int _riverPermille;

    // Trails and roads per chunk, and the chunk-aligned rectangle around every chunk that has one (derived, rebuilt lazily).
    private readonly int[] _cheapPerChunk;
    private TileArea _cheapArea = TileArea.None;
    private bool _cheapAreaDirty;

    // Straight path cost and step duration (permille) per RoadClass value.
    private readonly int[] _costs;
    private readonly int[] _permille;

    public WalkLayer(RoadsBalanceDef roads, TerrainMap terrain, Action<int> touch)
    {
        _roads = roads;
        _size = terrain.Size;
        _features = terrain.FeatureArray;
        _hasRivers = Array.Exists(_features, f => (f & TileFeatures.River) != 0);
        _riverPermille = roads.RiverWadePermille;
        _riverCost = Math.Clamp((int)((long)PathCosts.Straight * roads.RiverWadePermille / PermilleBase), PathCosts.Straight, PathCosts.MaxTileCost);
        _chunksPerSide = ChunkCoord.CountPerSide(_size);
        _chunks = new Chunk?[_chunksPerSide * _chunksPerSide];
        _cheapPerChunk = new int[_chunks.Length];
        _touch = touch;
        _permille = [PermilleBase, roads.TrailCostPermille, roads.RoadCostPermille, roads.PavedCostPermille];
        _costs = [.. _permille.Select(p => Math.Max(PathCosts.MinTileCost, PathCosts.Straight * p / PermilleBase))];
    }

    /// <summary>Thousandths: costs and step durations are given relative to plain ground (1000).</summary>
    public const int PermilleBase = 1000;

    // log2 of the chunk side (32) and the mask of a local coordinate.
    private const int ChunkShift = 5;
    private const int ChunkMaskBits = ChunkCoord.Size - 1;

    /// <summary>The tick the layer reads at (the simulation's last executed tick).</summary>
    public long Tick { get; private set; }

    /// <summary>Tiles that are trails now.</summary>
    public int Trails { get; private set; }

    /// <summary>Tiles that are roads now.</summary>
    public int Roads { get; private set; }

    /// <summary>Tiles that are paved roads now (step 3a: only built).</summary>
    public int Paved { get; private set; }

    /// <summary>Tiles with a road the player built (step 3a, A1-18).</summary>
    public int BuiltTiles { get; private set; }

    /// <summary>Tiles kept in memory (walked and not compacted yet, including faded ones).</summary>
    public int Entries { get; private set; }

    /// <summary>
    /// Lower bound of <see cref="Cost"/> over all tiles now: the cost of the cheapest class that exists (a paved road, a road, a trail),
    /// else plain ground.
    /// </summary>
    public int MinCost => _costs[Paved > 0 ? (int)RoadClass.Paved : Roads > 0 ? (int)RoadClass.Road : Trails > 0 ? (int)RoadClass.Trail : (int)RoadClass.None];

    /// <summary>True while no tile is a trail or a road and the map has no river (every tile costs plain ground).</summary>
    public bool IsUniform => !_hasRivers && NoTrails;

    // True while no tile is a trail, a road or a paved road.
    private bool NoTrails => Trails == 0 && Roads == 0 && Paved == 0;

    /// <summary>
    /// The rectangle of whole chunks around every chunk with a trail or a road (<see cref="ITileCost.CheapArea"/>):
    /// every tile outside it is plain ground. Rebuilt from the per-chunk counts only after a chunk got its first or lost
    /// its last trail or road.
    /// </summary>
    public TileArea CheapArea
    {
        get
        {
            if (_cheapAreaDirty)
            {
                int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
                for (int i = 0; i < _cheapPerChunk.Length; i++)
                {
                    if (_cheapPerChunk[i] > 0)
                    {
                        (int cx, int cy) = (i % _chunksPerSide, i / _chunksPerSide);
                        (minX, minY, maxX, maxY) = (Math.Min(minX, cx), Math.Min(minY, cy), Math.Max(maxX, cx), Math.Max(maxY, cy));
                    }
                }

                _cheapArea = minX > maxX
                    ? TileArea.None
                    : new TileArea(minX * ChunkCoord.Size, minY * ChunkCoord.Size, ((maxX + 1) * ChunkCoord.Size) - 1, ((maxY + 1) * ChunkCoord.Size) - 1);
                _cheapAreaDirty = false;
            }

            return _cheapArea;
        }
    }

    /// <summary>Class of tile (<paramref name="x"/>, <paramref name="y"/>) (on the map) now.</summary>
    public RoadClass ClassAt(int x, int y) => NoTrails || _chunks[ChunkOf(x, y)] is not { } chunk
        ? RoadClass.None
        : (RoadClass)chunk.Classes[ChunkMask.LocalIndex(x, y)];

    /// <summary>Straight path cost of entering the tile (on the map) now; the path search's hot path, so shifts instead of divisions.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Cost(int x, int y)
    {
        if (_hasRivers && (_features[(y * _size) + x] & TileFeatures.River) != 0)
        {
            return _riverCost;
        }

        Chunk? chunk = _chunks[((y >> ChunkShift) * _chunksPerSide) + (x >> ChunkShift)];
        return chunk is null ? PathCosts.Straight : _costs[chunk.Classes[((y & ChunkMaskBits) << ChunkShift) | (x & ChunkMaskBits)]];
    }

    /// <summary>Duration of a step onto the tile in thousandths of a step on plain ground (a river's wade permille on a river).</summary>
    public int StepPermille(int x, int y) => IsRiver(x, y) ? _riverPermille : _permille[(int)ClassAt(x, y)];

    /// <summary>True when a river flows over the tile (on the map).</summary>
    public bool IsRiver(int x, int y) => _hasRivers && (_features[(y * _size) + x] & TileFeatures.River) != 0;

    /// <summary>Walk counter of the tile now (faded).</summary>
    public int CounterAt(int x, int y)
    {
        if (_chunks[ChunkOf(x, y)] is not { } chunk)
        {
            return 0;
        }

        int local = ChunkMask.LocalIndex(x, y);
        return ChunkMask.IsSet(chunk.Mask, local) ? Faded(chunk.Counters[local], chunk.Ticks[local], Tick) : 0;
    }

    /// <summary>The road the player built on the tile (step 3a), <see cref="RoadClass.None"/> without one.</summary>
    public RoadClass BuiltAt(int x, int y) =>
        BuiltTiles == 0 || _chunks[ChunkOf(x, y)] is not { } chunk ? RoadClass.None : (RoadClass)chunk.Built[ChunkMask.LocalIndex(x, y)];

    /// <summary>
    /// Builds a road of class <paramref name="kind"/> on the tile, or takes the built road away with <see cref="RoadClass.None"/> (step 3a);
    /// the tile's class becomes the better of its trodden and its built class. True when the built class changed; a change of the tile's
    /// class marks its chunk changed.
    /// </summary>
    public bool SetBuilt(int x, int y, RoadClass kind)
    {
        int chunkIndex = ChunkOf(x, y);
        Chunk? chunk = _chunks[chunkIndex];
        if (chunk is null && kind == RoadClass.None)
        {
            return false;
        }

        chunk ??= _chunks[chunkIndex] = new Chunk();
        int local = ChunkMask.LocalIndex(x, y);
        var before = (RoadClass)chunk.Built[local];
        if (before == kind)
        {
            return false;
        }

        int change = (kind == RoadClass.None ? 0 : 1) - (before == RoadClass.None ? 0 : 1);
        chunk.BuiltCount += change;
        BuiltTiles += change;
        chunk.Built[local] = (byte)kind;
        if (Refresh(chunk, chunkIndex, local))
        {
            _touch(chunkIndex);
        }

        if (chunk.Count == 0 && chunk.BuiltCount == 0)
        {
            _chunks[chunkIndex] = null;
        }

        return true;
    }

    /// <summary>
    /// Moves the layer's clock to <paramref name="tick"/> (not backwards) and lets every class fall whose fall tick has
    /// come; each fall marks its chunk changed.
    /// </summary>
    public void AdvanceTo(long tick)
    {
        Tick = tick;
        while (_falls.Count > 0 && _falls.Min.Due <= tick)
        {
            (long Due, int Tile) due = _falls.Min;
            _falls.Remove(due);
            int tile = due.Tile;
            int x = tile % _size;
            int y = tile / _size;
            int chunkIndex = ChunkOf(x, y);
            Chunk chunk = _chunks[chunkIndex]!;
            int local = ChunkMask.LocalIndex(x, y);
            var before = (RoadClass)chunk.Walked[local];
            RoadClass after = Fall(before, Faded(chunk.Counters[local], chunk.Ticks[local], tick));
            SetWalked(chunk, chunkIndex, local, after);
            _touch(chunkIndex);
            AddFall(chunk, local, tile);
        }
    }

    /// <summary>A walker stepped onto tile (<paramref name="x"/>, <paramref name="y"/>) at <see cref="Tick"/>; a river tile counts no walks.</summary>
    public void Step(int x, int y)
    {
        if (IsRiver(x, y))
        {
            return;
        }

        int chunkIndex = ChunkOf(x, y);
        Chunk chunk = _chunks[chunkIndex] ??= new Chunk();
        int local = ChunkMask.LocalIndex(x, y);
        int tile = (y * _size) + x;
        if (!ChunkMask.IsSet(chunk.Mask, local))
        {
            ChunkMask.Set(chunk.Mask, local);
            chunk.Count++;
            Entries++;
        }

        var before = (RoadClass)chunk.Walked[local];
        if (before != RoadClass.None)
        {
            _falls.Remove((FallTick(chunk.Counters[local], chunk.Ticks[local], before), tile));
        }

        int faded = Faded(chunk.Counters[local], chunk.Ticks[local], Tick);
        int counter = Math.Min(_roads.MaxCounter, faded + _roads.StepIncrement);
        RoadClass after = Fall(before, faded);
        if (counter >= _roads.RoadThreshold)
        {
            after = RoadClass.Road;
        }
        else if (counter >= _roads.TrailThreshold && after == RoadClass.None)
        {
            after = RoadClass.Trail;
        }

        chunk.Counters[local] = (byte)counter;
        chunk.Ticks[local] = Tick;
        if (SetWalked(chunk, chunkIndex, local, after))
        {
            _touch(chunkIndex);
        }

        AddFall(chunk, local, tile);
    }

    /// <summary>Drops the tiles whose counter faded to 0 (plain ground again) and the chunks left empty.</summary>
    public void Compact()
    {
        for (int i = 0; i < _chunks.Length; i++)
        {
            if (_chunks[i] is not { } chunk)
            {
                continue;
            }

            for (int w = 0; w < ChunkMask.Words; w++)
            {
                ulong word = chunk.Mask[w];
                while (word != 0)
                {
                    int local = (w << 6) + System.Numerics.BitOperations.TrailingZeroCount(word);
                    word &= word - 1;
                    if (chunk.Walked[local] == (byte)RoadClass.None && Faded(chunk.Counters[local], chunk.Ticks[local], Tick) == 0)
                    {
                        ChunkMask.Clear(chunk.Mask, local);
                        chunk.Counters[local] = 0;
                        chunk.Ticks[local] = 0;
                        chunk.Count--;
                        Entries--;
                    }
                }
            }

            if (chunk.Count == 0 && chunk.BuiltCount == 0)
            {
                _chunks[i] = null;
            }
        }
    }

    /// <summary>Writes the number of chunks with a live tile, then per chunk its index, the live mask and per tile counter, tick and class.</summary>
    public void Write(StateWriter writer)
    {
        var live = new List<(int Index, ulong[] Mask)>();
        for (int i = 0; i < _chunks.Length; i++)
        {
            if (LiveMask(i) is { } mask)
            {
                live.Add((i, mask));
            }
        }

        writer.WriteInt32(live.Count);
        foreach ((int index, ulong[] mask) in live)
        {
            Chunk chunk = _chunks[index]!;
            writer.WriteInt32(index);
            ChunkMask.Write(writer, mask);
            ChunkMask.ForEachSet(mask, local =>
            {
                writer.WriteInt32(chunk.Counters[local]);
                writer.WriteInt64(chunk.Ticks[local]);
                writer.WriteByte(chunk.Walked[local]);
            });
        }
    }

    /// <summary>
    /// Step 3a: writes the built roads, only when there is one (so a game without them hashes as before): a tag, the number of chunks with
    /// a built road, then per chunk its index, the mask and per tile the built class.
    /// </summary>
    public void WriteBuilt(StateWriter writer)
    {
        if (BuiltTiles == 0)
        {
            return;
        }

        writer.WriteString("built_roads");
        List<int> chunks = [.. Enumerable.Range(0, _chunks.Length).Where(i => _chunks[i] is { BuiltCount: > 0 })];
        writer.WriteInt32(chunks.Count);
        foreach (int index in chunks)
        {
            Chunk chunk = _chunks[index]!;
            ulong[] mask = chunk.BuiltMask();
            writer.WriteInt32(index);
            ChunkMask.Write(writer, mask);
            ChunkMask.ForEachSet(mask, local => writer.WriteByte(chunk.Built[local]));
        }
    }

    /// <summary>Step 3a: the built roads for saving, in chunk order.</summary>
    public List<RoadChunkState> CaptureBuilt()
    {
        var chunks = new List<RoadChunkState>();
        for (int i = 0; i < _chunks.Length; i++)
        {
            if (_chunks[i] is not { BuiltCount: > 0 } chunk)
            {
                continue;
            }

            ulong[] mask = chunk.BuiltMask();
            var classes = new List<RoadClass>();
            ChunkMask.ForEachSet(mask, local => classes.Add((RoadClass)chunk.Built[local]));
            chunks.Add(new RoadChunkState(i % _chunksPerSide, i / _chunksPerSide, mask, classes));
        }

        return chunks;
    }

    /// <summary>
    /// Step 3a: adds the saved built roads (after <see cref="Load"/>): chunks in strictly ascending order, a trail, a road or a paved road
    /// per tile, no tile on water or a river.
    /// </summary>
    /// <exception cref="ArgumentException">A chunk is inconsistent; the caller clears the layer.</exception>
    public void LoadBuilt(IReadOnlyList<RoadChunkState> chunks)
    {
        int previous = -1;
        foreach (RoadChunkState? saved in chunks)
        {
            ArgumentNullException.ThrowIfNull(saved, nameof(chunks));
            ArgumentNullException.ThrowIfNull(saved.Classes, nameof(chunks));
            int chunkIndex = ChunkMask.Validate(saved.ChunkX, saved.ChunkY, saved.Mask, saved.Classes.Count, _chunksPerSide, ref previous);
            Chunk chunk = _chunks[chunkIndex] ??= new Chunk();
            int next = 0;
            ChunkMask.ForEachSet(saved.Mask.ToArray(), local =>
            {
                RoadClass kind = saved.Classes[next++];
                int x = (saved.ChunkX * ChunkCoord.Size) + (local % ChunkCoord.Size);
                int y = (saved.ChunkY * ChunkCoord.Size) + (local / ChunkCoord.Size);
                if (kind is not (RoadClass.Trail or RoadClass.Road or RoadClass.Paved)
                    || (_features[(y * _size) + x] & (TileFeatures.Water | TileFeatures.River)) != 0)
                {
                    throw new ArgumentException($"Built road chunk ({saved.ChunkX}, {saved.ChunkY}) tile {local}: class {kind} is no road on dry land.", nameof(chunks));
                }

                chunk.Built[local] = (byte)kind;
                chunk.BuiltCount++;
                BuiltTiles++;
                Refresh(chunk, chunkIndex, local);
            });
        }
    }

    /// <summary>The live tiles (counter above 0 now) for saving, in chunk order.</summary>
    public List<WalkChunkState> Capture()
    {
        var chunks = new List<WalkChunkState>();
        for (int i = 0; i < _chunks.Length; i++)
        {
            if (LiveMask(i) is not { } mask)
            {
                continue;
            }

            Chunk chunk = _chunks[i]!;
            var counters = new List<int>();
            var ticks = new List<long>();
            var classes = new List<RoadClass>();
            ChunkMask.ForEachSet(mask, local =>
            {
                counters.Add(chunk.Counters[local]);
                ticks.Add(chunk.Ticks[local]);
                classes.Add((RoadClass)chunk.Walked[local]);
            });
            chunks.Add(new WalkChunkState(i % _chunksPerSide, i / _chunksPerSide, mask, counters, ticks, classes));
        }

        return chunks;
    }

    /// <summary>
    /// Fills the empty layer from saved chunks read at <see cref="Tick"/>: counters 1..max, ticks 0..now, a counter that
    /// has not faded to 0, and a class the faded counter keeps and the last step's counter implies.
    /// </summary>
    /// <exception cref="ArgumentException">A chunk is inconsistent; the caller clears the layer.</exception>
    public void Load(IReadOnlyList<WalkChunkState> chunks)
    {
        int previous = -1;
        foreach (WalkChunkState? saved in chunks)
        {
            ArgumentNullException.ThrowIfNull(saved, nameof(chunks));
            int values = saved.Counters.Count;
            if (saved.Ticks.Count != values || saved.Classes.Count != values)
            {
                throw new ArgumentException($"Walk chunk ({saved.ChunkX}, {saved.ChunkY}) has different numbers of counters, ticks and classes.", nameof(chunks));
            }

            int chunkIndex = ChunkMask.Validate(saved.ChunkX, saved.ChunkY, saved.Mask, values, _chunksPerSide, ref previous);
            var chunk = new Chunk();
            saved.Mask.ToArray().CopyTo(chunk.Mask, 0);
            int next = 0;
            ChunkMask.ForEachSet(chunk.Mask, local =>
            {
                int counter = saved.Counters[next];
                long tick = saved.Ticks[next];
                RoadClass kind = saved.Classes[next++];
                CheckSaved(saved, local, counter, tick, kind);
                chunk.Counters[local] = (byte)counter;
                chunk.Ticks[local] = tick;
                SetWalked(chunk, chunkIndex, local, kind);
            });
            chunk.Count = values;
            _chunks[chunkIndex] = chunk;
            Entries += values;
            ChunkMask.ForEachSet(chunk.Mask, local => AddFall(chunk, local,
                (((saved.ChunkY * ChunkCoord.Size) + (local / ChunkCoord.Size)) * _size) + (saved.ChunkX * ChunkCoord.Size) + (local % ChunkCoord.Size)));
        }
    }

    /// <summary>Forgets everything (a failed load); the clock stays.</summary>
    public void Clear()
    {
        Array.Clear(_chunks);
        Array.Clear(_cheapPerChunk);
        _cheapAreaDirty = true;
        _falls.Clear();
        Trails = 0;
        Roads = 0;
        Paved = 0;
        BuiltTiles = 0;
        Entries = 0;
    }

    private void CheckSaved(WalkChunkState saved, int local, int counter, long tick, RoadClass kind)
    {
        int faded = counter >= 1 && counter <= _roads.MaxCounter && tick >= 0 && tick <= Tick ? Faded(counter, tick, Tick) : 0;
        bool classOk = (kind is RoadClass.None or RoadClass.Trail or RoadClass.Road) && Fall(kind, faded) == kind
            && (counter < _roads.RoadThreshold || kind == Fall(RoadClass.Road, faded))
            && (counter < _roads.TrailThreshold || kind >= Fall(RoadClass.Trail, faded));
        if (faded == 0 || !classOk)
        {
            throw new ArgumentException(
                $"Walk chunk ({saved.ChunkX}, {saved.ChunkY}) tile {local}: counter {counter} at tick {tick} with class {kind} is not a live walk at tick {Tick}.",
                nameof(saved));
        }
    }

    // The mask of the chunk's tiles whose counter is above 0 now; null when there is none.
    private ulong[]? LiveMask(int chunkIndex)
    {
        if (_chunks[chunkIndex] is not { } chunk)
        {
            return null;
        }

        var mask = (ulong[])chunk.Mask.Clone();
        bool any = false;
        for (int local = 0; local < ChunkMask.TilesPerChunk; local++)
        {
            if (ChunkMask.IsSet(mask, local))
            {
                if (Faded(chunk.Counters[local], chunk.Ticks[local], Tick) > 0)
                {
                    any = true;
                }
                else
                {
                    ChunkMask.Clear(mask, local);
                }
            }
        }

        return any ? mask : null;
    }

    // Sets the trodden class of a tile and refreshes its class; true when the tile's class changed.
    private bool SetWalked(Chunk chunk, int chunkIndex, int local, RoadClass walked)
    {
        chunk.Walked[local] = (byte)walked;
        return Refresh(chunk, chunkIndex, local);
    }

    // The tile's class becomes the better of its trodden and its built class, with the counts and the cheap area; true when it changed.
    private bool Refresh(Chunk chunk, int chunkIndex, int local)
    {
        var before = (RoadClass)chunk.Classes[local];
        var after = (RoadClass)Math.Max(chunk.Walked[local], chunk.Built[local]);
        if (after == before)
        {
            return false;
        }

        Trails += (after == RoadClass.Trail ? 1 : 0) - (before == RoadClass.Trail ? 1 : 0);
        Roads += (after == RoadClass.Road ? 1 : 0) - (before == RoadClass.Road ? 1 : 0);
        Paved += (after == RoadClass.Paved ? 1 : 0) - (before == RoadClass.Paved ? 1 : 0);
        int cheap = (after == RoadClass.None ? 0 : 1) - (before == RoadClass.None ? 0 : 1);
        if (cheap != 0)
        {
            _cheapPerChunk[chunkIndex] += cheap;
            _cheapAreaDirty |= _cheapPerChunk[chunkIndex] == (cheap > 0 ? 1 : 0);
        }

        chunk.Classes[local] = (byte)after;
        return true;
    }

    private void AddFall(Chunk chunk, int local, int tile)
    {
        var kind = (RoadClass)chunk.Walked[local];
        if (kind != RoadClass.None)
        {
            _falls.Add((FallTick(chunk.Counters[local], chunk.Ticks[local], kind), tile));
        }
    }

    // The tick at which a tile of `kind` whose counter was `counter` at `tick` falls to a lower class.
    private long FallTick(int counter, long tick, RoadClass kind)
    {
        int keep = kind == RoadClass.Road ? _roads.RoadKeepThreshold : _roads.TrailKeepThreshold;
        return tick + ((long)(counter - keep + 1) * _roads.DecayEveryTicks);
    }

    // The class a tile of `kind` keeps with `counter`: a road below the road keep threshold is a trail, a trail below the trail keep threshold plain ground.
    private RoadClass Fall(RoadClass kind, int counter)
    {
        if (kind == RoadClass.Road && counter < _roads.RoadKeepThreshold)
        {
            kind = RoadClass.Trail;
        }

        return kind == RoadClass.Trail && counter < _roads.TrailKeepThreshold ? RoadClass.None : kind;
    }

    private int Faded(int counter, long since, long now) => (int)Math.Max(0, counter - ((now - since) / _roads.DecayEveryTicks));

    private int ChunkOf(int x, int y) => ((y / ChunkCoord.Size) * _chunksPerSide) + (x / ChunkCoord.Size);

    /// <summary>
    /// One chunk: the mask of the walked tiles and per tile the counter after the last step, its tick and the trodden class; per tile
    /// the built road (step 3a) and the tile's class, the better of the two (what paths read).
    /// </summary>
    private sealed class Chunk
    {
        public ulong[] Mask { get; } = new ulong[ChunkMask.Words];

        public byte[] Counters { get; } = new byte[ChunkMask.TilesPerChunk];

        public long[] Ticks { get; } = new long[ChunkMask.TilesPerChunk];

        public byte[] Walked { get; } = new byte[ChunkMask.TilesPerChunk];

        public byte[] Built { get; } = new byte[ChunkMask.TilesPerChunk];

        public byte[] Classes { get; } = new byte[ChunkMask.TilesPerChunk];

        public int Count { get; set; }

        public int BuiltCount { get; set; }

        public ulong[] BuiltMask()
        {
            var mask = new ulong[ChunkMask.Words];
            for (int local = 0; local < Built.Length; local++)
            {
                if (Built[local] != 0)
                {
                    ChunkMask.Set(mask, local);
                }
            }

            return mask;
        }
    }
}
