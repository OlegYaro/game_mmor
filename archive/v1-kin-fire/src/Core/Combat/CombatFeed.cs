using Core.Entities;

namespace Core.Combat;

/// <summary>
/// What struck in a <see cref="CombatHit"/> (iteration 2, Б2, 03_combat_design §9). Presentation only; append only.
/// </summary>
public enum HitKind : byte
{
    /// <summary>A melee blow.</summary>
    Melee = 0,

    /// <summary>An arrow.</summary>
    Arrow = 1,

    /// <summary>A stone: dropped from a wall on a climber, or a catapult's shot.</summary>
    Stone = 2,

    /// <summary>A ballista's bolt.</summary>
    Bolt = 3,

    /// <summary>A ram's blow.</summary>
    Ram = 4,

    /// <summary>Boiling oil from a gate's cauldron.</summary>
    Oil = 5,

    /// <summary>A fall: off a ladder that went down, or a jump down from a wall.</summary>
    Fall = 6,

    /// <summary>A shot stopped by cover (a ram's roof, a mantlet): no damage.</summary>
    Covered = 7,
}

/// <summary>
/// One hit for the battle's view (iteration 2, Б2, 03_combat_design §9): a blow, a shot in flight or its landing. Presentation
/// only: <see cref="CombatFeed"/> is not saved and not hashed, so writing or reading it never changes the simulation. Fields a
/// hit does not use are <see cref="EntityId.None"/> or -1.
/// </summary>
/// <param name="Seq">Running number in the feed, from 1 (set by <see cref="CombatFeed.Write"/>).</param>
/// <param name="Tick">Tick it happened.</param>
/// <param name="Kind">What struck.</param>
/// <param name="Attacker">Who struck or shot.</param>
/// <param name="Target">The fighter struck, or <see cref="EntityId.None"/> for a building or a miss.</param>
/// <param name="Building">The building struck (a gate, a wall), or <see cref="EntityId.None"/>.</param>
/// <param name="Damage">Health taken (0 for a parried blow, a miss or a <see cref="HitKind.Covered"/> shot).</param>
/// <param name="RollMin">Least damage of the roll (for the view: a weak or a strong blow).</param>
/// <param name="RollMax">Most damage of the roll.</param>
/// <param name="Killed">True when the hit killed the target (or broke the building).</param>
/// <param name="FromTile">Tile index of the attacker when it struck, or -1.</param>
/// <param name="ToTile">Tile index struck, or -1.</param>
/// <param name="FlightTicks">Ticks a projectile flies from <paramref name="FromTile"/> to <paramref name="ToTile"/> (0 for a blow).</param>
public readonly record struct CombatHit(
    long Seq,
    long Tick,
    HitKind Kind,
    EntityId Attacker,
    EntityId Target,
    EntityId Building,
    short Damage,
    short RollMin,
    short RollMax,
    bool Killed,
    int FromTile,
    int ToTile,
    byte FlightTicks);

/// <summary>
/// The ring of the latest <see cref="Capacity"/> hits (iteration 2, Б2, 03_combat_design §9): a fight of 40 against 40 strikes up to
/// 80 times a tick, too many for <see cref="CombatEvent"/>. Core writes, the Game reads everything after the last
/// <see cref="CombatHit.Seq"/> it saw, so nothing is lost at ×4 as long as it reads at least once per <see cref="Capacity"/> hits.
/// Presentation only: not saved, not hashed; writing allocates nothing.
/// </summary>
public sealed class CombatFeed
{
    /// <summary>How many of the latest hits the ring keeps (a buffer size of the view, not a balance number).</summary>
    public const int Capacity = 2048;

    private readonly CombatHit[] _ring = new CombatHit[Capacity];
    private long _clearedThrough;

    /// <summary>The <see cref="CombatHit.Seq"/> of the latest hit written; 0 before the first.</summary>
    public long LastSeq { get; private set; }

    /// <summary>
    /// The <see cref="CombatHit.Seq"/> of the oldest hit still in the ring (<see cref="LastSeq"/> + 1 when it is empty); 1 before the
    /// ring has gone round.
    /// </summary>
    public long FirstSeq => Math.Max(Math.Max(1, LastSeq - Capacity + 1), _clearedThrough + 1);

    /// <summary>Writes <paramref name="hit"/> with the next <see cref="CombatHit.Seq"/> (its own is ignored), dropping the oldest beyond <see cref="Capacity"/>.</summary>
    /// <returns>The hit as stored.</returns>
    public CombatHit Write(in CombatHit hit)
    {
        LastSeq++;
        CombatHit stored = hit with { Seq = LastSeq };
        _ring[(int)((LastSeq - 1) % Capacity)] = stored;
        return stored;
    }

    /// <summary>
    /// Copies the hits after <paramref name="afterSeq"/> into <paramref name="into"/>, oldest first, as many as fit; hits that left
    /// the ring are skipped.
    /// </summary>
    /// <returns>How many were copied.</returns>
    public int ReadSince(long afterSeq, Span<CombatHit> into)
    {
        long from = Math.Max(afterSeq + 1, FirstSeq);
        int count = 0;
        for (long seq = from; seq <= LastSeq && count < into.Length; seq++)
        {
            into[count++] = _ring[(int)((seq - 1) % Capacity)];
        }

        return count;
    }

    /// <summary>
    /// Forgets every hit (a load): the numbers go on, so a reader that kept its last <see cref="CombatHit.Seq"/> sees only the hits
    /// written after this.
    /// </summary>
    public void Clear()
    {
        Array.Clear(_ring);
        _clearedThrough = LastSeq;
    }
}
