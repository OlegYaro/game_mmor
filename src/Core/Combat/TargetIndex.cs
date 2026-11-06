using Core.Entities;

namespace Core.Combat;

/// <summary>
/// Spatial index of the fighters on the map (ADR 0014 a, derived state): square buckets of
/// <see cref="Content.CombatBalanceDef.BucketTiles"/> tiles, rebuilt every tick in ascending entity order. It answers
/// "the nearest hostile fighter within r tiles" by the key (Chebyshev distance, entity index), so the answer does not
/// depend on the bucket layout or the order of insertion. Never saved or hashed; reuses its arrays from tick to tick.
/// </summary>
internal sealed class TargetIndex
{
    private const int NoEntry = -1;

    private readonly int _side;
    private readonly int _columns;
    private readonly int[] _heads;
    private readonly List<int> _touched = [];
    private EntityId[] _entities = new EntityId[64];
    private int[] _x = new int[64];
    private int[] _y = new int[64];
    private byte[] _factions = new byte[64];
    private int[] _next = new int[64];

    /// <summary>An empty index over a map of <paramref name="mapSize"/>² tiles with buckets of <paramref name="bucketTiles"/>².</summary>
    public TargetIndex(int mapSize, int bucketTiles)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(mapSize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bucketTiles);
        _side = bucketTiles;
        _columns = (mapSize + bucketTiles - 1) / bucketTiles;
        _heads = new int[_columns * _columns];
        Array.Fill(_heads, NoEntry);
        MapSize = mapSize;
        BucketTiles = bucketTiles;
    }

    /// <summary>Side of the map the index was made for.</summary>
    public int MapSize { get; }

    /// <summary>Side of a bucket in tiles.</summary>
    public int BucketTiles { get; }

    /// <summary>Number of fighters in the index.</summary>
    public int Count { get; private set; }

    /// <summary>Empties the index (only the buckets used since the last clear are reset).</summary>
    public void Clear()
    {
        foreach (int bucket in _touched)
        {
            _heads[bucket] = NoEntry;
        }

        _touched.Clear();
        Count = 0;
    }

    /// <summary>Adds a fighter standing on tile (<paramref name="x"/>, <paramref name="y"/>); tiles off the map are ignored.</summary>
    public void Add(EntityId entity, int x, int y, byte faction)
    {
        if ((uint)x >= (uint)MapSize || (uint)y >= (uint)MapSize)
        {
            return;
        }

        if (Count == _entities.Length)
        {
            int size = Count * 2;
            Array.Resize(ref _entities, size);
            Array.Resize(ref _x, size);
            Array.Resize(ref _y, size);
            Array.Resize(ref _factions, size);
            Array.Resize(ref _next, size);
        }

        int bucket = ((y / _side) * _columns) + (x / _side);
        int entry = Count++;
        (_entities[entry], _x[entry], _y[entry], _factions[entry]) = (entity, x, y, faction);
        if (_heads[bucket] == NoEntry)
        {
            _touched.Add(bucket);
        }

        _next[entry] = _heads[bucket];
        _heads[bucket] = entry;
    }

    /// <summary>
    /// The nearest fighter within <paramref name="radius"/> tiles (Chebyshev) of (<paramref name="x"/>, <paramref name="y"/>)
    /// whose faction's bit is set in <paramref name="factionMask"/> and that is still able to fight
    /// (<paramref name="combatants"/>: above 0 health, not down, not sheltered); ties go to the lower entity index.
    /// <see cref="EntityId.None"/> when there is none.
    /// </summary>
    public EntityId FindNearest(int x, int y, int radius, uint factionMask, ComponentStore<Combatant> combatants, out int distance)
    {
        AnyTarget any = default;
        return FindNearest(x, y, radius, factionMask, combatants, ref any, out distance);
    }

    /// <summary>
    /// <see cref="FindNearest(int, int, int, uint, ComponentStore{Combatant}, out int)"/> among the fighters <paramref name="filter"/>
    /// accepts (iteration 2, Б1, Б5: a target with a free place that can be reached); the filter is asked only about a fighter that
    /// would be the nearest so far, so it may be dear.
    /// </summary>
    public EntityId FindNearest<TFilter>(int x, int y, int radius, uint factionMask, ComponentStore<Combatant> combatants, ref TFilter filter, out int distance)
        where TFilter : struct, ITargetFilter
    {
        ArgumentNullException.ThrowIfNull(combatants);
        distance = int.MaxValue;
        EntityId best = EntityId.None;
        if (factionMask == 0 || Count == 0 || radius < 0)
        {
            return best;
        }

        int bx0 = Math.Max(0, (x - radius) / _side);
        int by0 = Math.Max(0, (y - radius) / _side);
        int bx1 = Math.Min(_columns - 1, Math.Max(0, x + radius) / _side);
        int by1 = Math.Min(_columns - 1, Math.Max(0, y + radius) / _side);
        for (int by = by0; by <= by1; by++)
        {
            for (int bx = bx0; bx <= bx1; bx++)
            {
                for (int e = _heads[(by * _columns) + bx]; e != NoEntry; e = _next[e])
                {
                    if ((factionMask & (1u << _factions[e])) == 0)
                    {
                        continue;
                    }

                    int d = Math.Max(Math.Abs(_x[e] - x), Math.Abs(_y[e] - y));
                    EntityId candidate = _entities[e];
                    if (d > radius || d > distance || (d == distance && candidate.Index > best.Index) || !CanFight(combatants, candidate)
                        || !filter.Accepts(candidate))
                    {
                        continue;
                    }

                    (best, distance) = (candidate, d);
                }
            }
        }

        return best;
    }

    /// <summary>True when <paramref name="entity"/> has a combatant above 0 health that is neither down nor sheltered.</summary>
    public static bool CanFight(ComponentStore<Combatant> combatants, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(combatants);
        return combatants.TryGet(entity, out Combatant c) && c.Hp > 0
            && (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) == 0;
    }

    // Every fighter will do.
    private struct AnyTarget : ITargetFilter
    {
        public readonly bool Accepts(EntityId candidate) => true;
    }
}

/// <summary>Which fighters a search of <see cref="TargetIndex"/> may return (iteration 2, Б1).</summary>
internal interface ITargetFilter
{
    /// <summary>True when <paramref name="candidate"/> may be the target.</summary>
    bool Accepts(EntityId candidate);
}
