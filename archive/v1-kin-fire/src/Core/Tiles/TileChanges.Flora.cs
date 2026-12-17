using Core.Content;
using Core.Determinism;
using Core.WorldGen;

namespace Core.Tiles;

/// <summary>Flora of <see cref="TileChanges"/>: stumps, saplings and grown trees (FR-WORLD-04, gdd-issues B4, P-70).</summary>
/// <remarks>
/// <para><b>Felling.</b> A tree whose stock runs out leaves a stump stamped with the tick it was felled
/// (<see cref="TakeResource"/>). <b>Stumps disappear</b> (24.10.2026, format v12; they grew back into trees before):
/// exactly <see cref="RegrowthBalanceDef.StumpDays"/> days after the felling the stump is gone and the tile is free land
/// (<see cref="RemoveOldStumps"/>, called every tick). The stumps wait in a queue in felling order (the tick only grows,
/// so the queue stays sorted); the queue is not state: it is rebuilt from the flora on load, and an entry whose tile no
/// longer holds that stump (a building cleared it) is skipped.</para>
/// <para><b>Planting.</b> A sapling goes on a free tile (<see cref="CanPlant"/>), stamped with the tick it was planted.
/// <b>Growing</b> happens once a game day, at its first tick, in one pass over the tiles with flora
/// (<see cref="GrowFlora"/>), never per tick and never on reading a tile: a sapling becomes a young tree
/// (<see cref="FloraState.Young"/>, the same planting tick) once half of <see cref="RegrowthBalanceDef.SaplingGrowDays"/>
/// have passed and a tree once all of them have. The pass first decides every tile against the state before the pass
/// and only then applies the changes, so the result depends only on the saved state and the tick (ADR 0005).</para>
/// <para><b>Which tree.</b> On a tile whose generated node is a tree, the tree comes back as the map's tree with its
/// generated stock (the tile is unchanged again). Elsewhere a grown tree is flora with a stock between the world's
/// <see cref="TreeParams.StockMin"/> and <see cref="TreeParams.StockMax"/> from a hash of the seed and the tile, so it is
/// the same whatever happened before.</para>
/// </remarks>
public sealed partial class TileChanges
{
    // Salt of the grown-tree stock hash, so it differs from the generator's per-tile values.
    private const ulong GrownStockSalt = 0x7EE5_70C4_0000_0004UL;

    // Stumps in felling order (chunk, local index, felling tick): derived from the flora, not saved, not hashed.
    private readonly Queue<(int Chunk, int Local, long Tick)> _stumps = new();

    // Step 3a (A1-16): cleared land in clearing order, like the stumps (derived from the flora, not saved, not hashed).
    private readonly Queue<(int Chunk, int Local, long Tick)> _cleared = new();

    /// <summary>Number of tiles with flora (stumps, saplings, young and grown trees).</summary>
    public int FloraTiles => _flora.Count;

    /// <summary>Flora of tile (<paramref name="x"/>, <paramref name="y"/>): a stump, a sapling, a young tree, a tree grown off the map's trees, or none.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The tile is outside the map.</exception>
    public FloraState GetFlora(int x, int y) => _flora.StateAt(ChunkIndex(x, y), LocalIndex(x, y));

    /// <summary>Tick the tile took its flora state (felled, planted, grown; a young tree keeps its planting tick); -1 without flora.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The tile is outside the map.</exception>
    public long GetFloraTick(int x, int y)
    {
        int chunkIndex = ChunkIndex(x, y);
        int local = LocalIndex(x, y);
        return _flora.StateAt(chunkIndex, local) == FloraState.None ? -1 : _flora[chunkIndex]!.Ticks[local];
    }

    /// <summary>True when tile (<paramref name="x"/>, <paramref name="y"/>) holds a sapling in either stage (<see cref="FloraState.Sapling"/>, <see cref="FloraState.Young"/>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The tile is outside the map.</exception>
    public bool IsSapling(int x, int y) => GetFlora(x, y) is FloraState.Sapling or FloraState.Young;

    /// <summary>
    /// True when a sapling may be planted on tile (<paramref name="x"/>, <paramref name="y"/>): land without water or a
    /// river, not a vein tile, no node (<see cref="GetEffectiveResource"/>), no flora (a stump included) and no building.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The tile is outside the map.</exception>
    public bool CanPlant(int x, int y) =>
        GetEffectiveResource(x, y) == ResourceKind.None && GetFlora(x, y) == FloraState.None && !IsOccupied(x, y)
        && !_map.Terrain.IsWater(x, y) && !_map.Terrain.IsRiver(x, y) && !WorldNames.IsVein(_map.GetResource(x, y));

    /// <summary>
    /// True when a living tree (a map tree with stock left or a grown one) or a sapling in either stage stands within
    /// <paramref name="radius"/> (Chebyshev) of tile (<paramref name="x"/>, <paramref name="y"/>), the tile itself aside.
    /// </summary>
    public bool HasTreeWithin(int x, int y, int radius)
    {
        CheckTile(x, y);
        for (int ny = Math.Max(0, y - radius); ny <= Math.Min(Size - 1, y + radius); ny++)
        {
            for (int nx = Math.Max(0, x - radius); nx <= Math.Min(Size - 1, x + radius); nx++)
            {
                if ((nx != x || ny != y) && (GetEffectiveResource(nx, ny) == ResourceKind.Tree || IsSapling(nx, ny)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// The forest within <paramref name="radius"/> (Chebyshev) of (<paramref name="x"/>, <paramref name="y"/>), the tile itself
    /// aside: grown trees (a node or a regrown tree with wood left) and, since wave 3 of step 1, saplings in either stage, so a
    /// replanted grove is a forest too; counted up to <paramref name="enough"/> (the count stops there; 0 counts nothing). Step 1
    /// of the concept rework (A1-17): the forest's edge for a sapling.
    /// </summary>
    public int CountForestWithin(int x, int y, int radius, int enough)
    {
        CheckTile(x, y);
        int count = 0;
        for (int ny = Math.Max(0, y - radius); ny <= Math.Min(Size - 1, y + radius) && count < enough; ny++)
        {
            for (int nx = Math.Max(0, x - radius); nx <= Math.Min(Size - 1, x + radius) && count < enough; nx++)
            {
                count += (nx != x || ny != y) && (GetEffectiveResource(nx, ny) == ResourceKind.Tree || IsSapling(nx, ny)) ? 1 : 0;
            }
        }

        return count;
    }

    /// <summary>Adds the index (<c>y * Size + x</c>) of every tile whose flora is <paramref name="state"/> to <paramref name="tiles"/>, in chunk order.</summary>
    internal void CollectFlora(FloraState state, List<int> tiles)
    {
        for (int chunkIndex = 0; chunkIndex < _flora.ChunkCount && _flora.Count > 0; chunkIndex++)
        {
            if (_flora[chunkIndex] is not { } chunk)
            {
                continue;
            }

            for (int local = 0; local < TilesPerChunk; local++)
            {
                if (IsSet(chunk.Mask, local) && chunk.States[local] == (byte)state)
                {
                    (int x, int y) = TileOf(chunkIndex, local);
                    tiles.Add((y * Size) + x);
                }
            }
        }
    }

    /// <summary>Plants a sapling on tile (<paramref name="x"/>, <paramref name="y"/>) at <see cref="Tick"/>; false (and no change) when <see cref="CanPlant"/> is false.</summary>
    internal bool Plant(int x, int y)
    {
        if (!CanPlant(x, y))
        {
            return false;
        }

        int chunkIndex = ChunkIndex(x, y);
        _flora.Set(chunkIndex, LocalIndex(x, y), FloraState.Sapling, Tick, 0);
        Touch(chunkIndex);
        return true;
    }

    /// <summary>
    /// Removes the sapling or young tree on tile (<paramref name="x"/>, <paramref name="y"/>): a faction settlement clears the
    /// land under its buildings (slice 1d). False (and no change) when there is none.
    /// </summary>
    internal bool ClearSapling(int x, int y)
    {
        if (!IsSapling(x, y))
        {
            return false;
        }

        int chunkIndex = ChunkIndex(x, y);
        _flora.Remove(chunkIndex, LocalIndex(x, y));
        Touch(chunkIndex);
        return true;
    }

    /// <summary>
    /// Removes every stump felled at least <paramref name="stumpTicks"/> ago (see the remarks); the tiles become free land.
    /// Called every tick; costs nothing while the oldest stump is younger.
    /// </summary>
    /// <returns>How many stumps disappeared.</returns>
    internal int RemoveOldStumps(long stumpTicks)
    {
        int removed = 0;
        while (_stumps.Count > 0 && Tick - _stumps.Peek().Tick >= stumpTicks)
        {
            (int chunkIndex, int local, long tick) = _stumps.Dequeue();
            if (_flora.StateAt(chunkIndex, local) == FloraState.Stump && _flora[chunkIndex]!.Ticks[local] == tick)
            {
                _flora.Remove(chunkIndex, local);
                Touch(chunkIndex);
                removed++;
            }
        }

        return removed;
    }

    /// <summary>
    /// Step 3a (A1-16): marks tile (<paramref name="x"/>, <paramref name="y"/>) as cleared land at <see cref="Tick"/>
    /// (<see cref="FloraState.Cleared"/>, replacing a stump): a free tile whose node is gone. False (and no change) when the tile is
    /// occupied, still holds a node, or has a sapling or a tree.
    /// </summary>
    internal bool MarkCleared(int x, int y)
    {
        int chunkIndex = ChunkIndex(x, y);
        int local = LocalIndex(x, y);
        FloraState flora = _flora.StateAt(chunkIndex, local);
        if (IsOccupied(x, y) || GetEffectiveResource(x, y) != ResourceKind.None || flora is not (FloraState.None or FloraState.Stump or FloraState.Cleared))
        {
            return false;
        }

        _flora.Set(chunkIndex, local, FloraState.Cleared, Tick, 0);
        _cleared.Enqueue((chunkIndex, local, Tick));
        Touch(chunkIndex);
        return true;
    }

    /// <summary>
    /// Step 3a (A1-16): removes every cleared-land mark made at least <paramref name="clearedTicks"/> ago; the tiles become free
    /// land (saplings may go there again). Called every tick like <see cref="RemoveOldStumps"/>.
    /// </summary>
    /// <returns>How many marks disappeared.</returns>
    internal int RemoveOldClearings(long clearedTicks)
    {
        int removed = 0;
        while (_cleared.Count > 0 && Tick - _cleared.Peek().Tick >= clearedTicks)
        {
            (int chunkIndex, int local, long tick) = _cleared.Dequeue();
            if (_flora.StateAt(chunkIndex, local) == FloraState.Cleared && _flora[chunkIndex]!.Ticks[local] == tick)
            {
                _flora.Remove(chunkIndex, local);
                Touch(chunkIndex);
                removed++;
            }
        }

        return removed;
    }

    /// <summary>
    /// The daily growth pass (see the remarks): saplings past half their days become young trees, young trees and
    /// saplings past all of them become trees. Called at the first tick of a game day; <paramref name="ticksPerDay"/>
    /// converts the days of <paramref name="regrowth"/> to ticks.
    /// </summary>
    /// <returns>How many tiles became trees.</returns>
    internal int GrowFlora(RegrowthBalanceDef regrowth, TreeParams trees, int ticksPerDay)
    {
        ArgumentNullException.ThrowIfNull(regrowth);
        ArgumentNullException.ThrowIfNull(trees);
        if (_flora.Count == 0)
        {
            return 0;
        }

        long growTicks = (long)regrowth.SaplingGrowDays * ticksPerDay;
        var grown = new List<(int Chunk, int Local)>();
        var young = new List<(int Chunk, int Local)>();
        for (int chunkIndex = 0; chunkIndex < _flora.ChunkCount; chunkIndex++)
        {
            if (_flora[chunkIndex] is not { } chunk)
            {
                continue;
            }

            for (int local = 0; local < TilesPerChunk; local++)
            {
                var state = (FloraState)chunk.States[local];
                if (!IsSet(chunk.Mask, local) || state is not (FloraState.Sapling or FloraState.Young))
                {
                    continue;
                }

                long age = Tick - chunk.Ticks[local];
                if (age >= growTicks)
                {
                    grown.Add((chunkIndex, local));
                }
                else if (state == FloraState.Sapling && 2 * age >= growTicks)
                {
                    young.Add((chunkIndex, local));
                }
            }
        }

        foreach ((int chunkIndex, int local) in young)
        {
            _flora.Set(chunkIndex, local, FloraState.Young, _flora[chunkIndex]!.Ticks[local], 0);
            Touch(chunkIndex);
        }

        foreach ((int chunkIndex, int local) in grown)
        {
            GrowTree(chunkIndex, local, trees);
        }

        return grown.Count;
    }

    // A tree is felled: its tile gets a stump stamped with this tick, queued to disappear.
    private void SetStump(int chunkIndex, int local)
    {
        _flora.Set(chunkIndex, local, FloraState.Stump, Tick, 0);
        _stumps.Enqueue((chunkIndex, local, Tick));
    }

    // Rebuilds the stump and the cleared-land queues from the flora (after a load): by tick, then chunk, then local index.
    private void RebuildStumpQueue()
    {
        Rebuild(_stumps, FloraState.Stump);
        Rebuild(_cleared, FloraState.Cleared);
    }

    private void Rebuild(Queue<(int Chunk, int Local, long Tick)> queue, FloraState state)
    {
        queue.Clear();
        var marks = new List<(int Chunk, int Local, long Tick)>();
        for (int chunkIndex = 0; chunkIndex < _flora.ChunkCount && _flora.Count > 0; chunkIndex++)
        {
            if (_flora[chunkIndex] is not { } chunk)
            {
                continue;
            }

            for (int local = 0; local < TilesPerChunk; local++)
            {
                if (IsSet(chunk.Mask, local) && chunk.States[local] == (byte)state)
                {
                    marks.Add((chunkIndex, local, chunk.Ticks[local]));
                }
            }
        }

        // The list is built in chunk and local order, so a stable sort by tick keeps that order among equal ticks.
        foreach ((int Chunk, int Local, long Tick) mark in marks.OrderBy(s => s.Tick))
        {
            queue.Enqueue(mark);
        }
    }

    // A grown tree gives wood like any other; at 0 it leaves a stump, or nothing under a site being cleared (step 3a, A1-16).
    private int TakeFromGrownTree(int chunkIndex, int local, int amount)
    {
        FloraLayer.Chunk chunk = _flora[chunkIndex]!;
        int stock = chunk.Stocks[local];
        int taken = Math.Min(stock, amount);
        if (taken == 0)
        {
            return 0;
        }

        (int x, int y) = TileOf(chunkIndex, local);
        if (stock == taken && IsOccupied(x, y))
        {
            _flora.Remove(chunkIndex, local);
        }
        else if (stock == taken)
        {
            SetStump(chunkIndex, local);
        }
        else
        {
            _flora.Set(chunkIndex, local, FloraState.Tree, chunk.Ticks[local], stock - taken);
        }

        Touch(chunkIndex);
        return taken;
    }

    // The sapling becomes a tree: the map's own tree where the map has one, a grown tree elsewhere.
    private void GrowTree(int chunkIndex, int local, TreeParams trees)
    {
        (int x, int y) = TileOf(chunkIndex, local);
        if (_map.GetResource(x, y) == ResourceKind.Tree)
        {
            _flora.Remove(chunkIndex, local);
            ResetResource(chunkIndex, local);
        }
        else
        {
            _flora.Set(chunkIndex, local, FloraState.Tree, Tick, GrownStock(x, y, trees));
        }

        Touch(chunkIndex);
    }

    // Removes the resource layer's change of a tile: the map's node and stock are back.
    private void ResetResource(int chunkIndex, int local)
    {
        if (_resources[chunkIndex] is not { } chunk || !IsSet(chunk.Mask, local))
        {
            return;
        }

        ChunkMask.Clear(chunk.Mask, local);
        chunk.Amounts[local] = 0;
        ChangedResourceTiles--;
        if (ChunkMask.Count(chunk.Mask) == 0)
        {
            _resources[chunkIndex] = null;
        }
    }

    // Stock of a tree grown at (x, y): StockMin..StockMax from a hash of the seed and the tile.
    private int GrownStock(int x, int y, TreeParams trees)
    {
        ulong hash = SplitMix64.Mix(_map.Seed ^ GrownStockSalt ^ SplitMix64.Mix(((ulong)(uint)((y * Size) + x) + 1) * SplitMix64.Gamma));
        int span = trees.StockMax - trees.StockMin + 1;
        return trees.StockMin + (int)(hash % (ulong)span);
    }

    private (int X, int Y) TileOf(int chunkIndex, int local) =>
        (((chunkIndex % ChunksPerSide) * ChunkCoord.Size) + (local % ChunkCoord.Size), ((chunkIndex / ChunksPerSide) * ChunkCoord.Size) + (local / ChunkCoord.Size));

    private void WriteFlora(StateWriter writer)
    {
        int chunks = 0;
        for (int i = 0; i < _flora.ChunkCount; i++)
        {
            chunks += _flora[i] is null ? 0 : 1;
        }

        writer.WriteInt32(chunks);
        for (int i = 0; i < _flora.ChunkCount; i++)
        {
            if (_flora[i] is { } chunk)
            {
                writer.WriteInt32(i);
                WriteMask(writer, chunk.Mask);
                ForEachSet(chunk.Mask, local =>
                {
                    writer.WriteByte(chunk.States[local]);
                    writer.WriteInt64(chunk.Ticks[local]);
                    writer.WriteInt32(chunk.Stocks[local]);
                });
            }
        }
    }

    private List<FloraChunkState> CaptureFlora()
    {
        var chunks = new List<FloraChunkState>();
        for (int i = 0; i < _flora.ChunkCount; i++)
        {
            if (_flora[i] is not { } chunk)
            {
                continue;
            }

            var states = new List<FloraState>();
            var ticks = new List<long>();
            var stocks = new List<int>();
            ForEachSet(chunk.Mask, local =>
            {
                states.Add((FloraState)chunk.States[local]);
                ticks.Add(chunk.Ticks[local]);
                stocks.Add(chunk.Stocks[local]);
            });
            chunks.Add(new FloraChunkState(i % ChunksPerSide, i / ChunksPerSide, (ulong[])chunk.Mask.Clone(), states, ticks, stocks));
        }

        return chunks;
    }

    /// <summary>
    /// Loads saved flora after the resources and the occupancy: a stump, a sapling, a young tree, a tree or cleared land, stamped
    /// no later than <see cref="Tick"/>, on land that is not occupied (a grown tree may stand under a site that is cleared first,
    /// step 3a) and whose map node is absent or used up; a stump, a sapling or cleared land has no stock, a grown tree 1..65535 and
    /// only where the map has no tree (there the map's tree grows back). A stump older than the stump days (the data changed)
    /// disappears in the next tick. The stump and cleared-land queues are rebuilt.
    /// </summary>
    private void LoadFlora(IReadOnlyList<FloraChunkState> chunks)
    {
        int previous = -1;
        foreach (FloraChunkState? saved in chunks)
        {
            ArgumentNullException.ThrowIfNull(saved, nameof(chunks));
            int values = saved.States.Count;
            if (saved.Ticks.Count != values || saved.Stocks.Count != values)
            {
                throw new ArgumentException($"Flora chunk ({saved.ChunkX}, {saved.ChunkY}) has different numbers of states, ticks and stocks.", nameof(chunks));
            }

            int chunkIndex = ChunkMask.Validate(saved.ChunkX, saved.ChunkY, saved.Mask, values, ChunksPerSide, ref previous);
            int next = 0;
            ForEachSet(saved.Mask.ToArray(), local =>
            {
                FloraState state = saved.States[next];
                long tick = saved.Ticks[next];
                int stock = saved.Stocks[next++];
                (int x, int y) = TileOf(chunkIndex, local);
                bool stockOk = state == FloraState.Tree ? stock is >= 1 and <= ushort.MaxValue && _map.GetResource(x, y) != ResourceKind.Tree : stock == 0;
                bool placeOk = (state == FloraState.Tree || !IsOccupied(x, y)) && !_map.Terrain.IsWater(x, y) && !_map.Terrain.IsRiver(x, y)
                    && (_map.GetResource(x, y) == ResourceKind.None || MapNodeAmount(x, y) == 0);
                if (state is not (FloraState.Stump or FloraState.Sapling or FloraState.Tree or FloraState.Young or FloraState.Cleared) || tick < 0 || tick > Tick
                    || !stockOk || !placeOk)
                {
                    throw new ArgumentException($"Tile {x},{y}: flora {state} from tick {tick} with stock {stock} is not valid there at tick {Tick}.", nameof(chunks));
                }

                _flora.Set(chunkIndex, local, state, tick, stock);
            });
        }

        RebuildStumpQueue();
    }
}
