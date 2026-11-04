using Core.Raids;

namespace Core.Factions;

/// <summary>What a <see cref="FactionEvent"/> reports (ADR 0014 г). Presentation only; append only.</summary>
public enum FactionEventKind : byte
{
    /// <summary>A relation changed: <see cref="FactionEvent.Reason"/>, <see cref="FactionEvent.Shift"/>, <see cref="FactionEvent.Total"/>.</summary>
    RelationChanged = 0,

    /// <summary>
    /// A faction settlement grew: <see cref="FactionEvent.Reason"/> is the new level id, <see cref="FactionEvent.Shift"/> the
    /// levels gained, <see cref="FactionEvent.Total"/> the level number (from 1).
    /// </summary>
    SettlementGrew = 1,

    /// <summary>A raid is coming: <see cref="FactionEvent.Direction"/> and <see cref="FactionEvent.AtTick"/> (arrival).</summary>
    RaidWarning = 2,

    /// <summary>A raid entered the map.</summary>
    RaidArrived = 3,

    /// <summary>A raid retreated (<see cref="FactionEvent.Total"/>: stacks carried off).</summary>
    RaidRetreated = 4,

    /// <summary>A raid was beaten.</summary>
    RaidDefeated = 5,

    /// <summary>The player plundered a faction settlement.</summary>
    SettlementPlundered = 6,

    /// <summary>The player destroyed a faction settlement.</summary>
    SettlementDestroyed = 7,

    /// <summary>A retaliation is coming (like <see cref="RaidWarning"/>; its plan is not shown).</summary>
    RetaliationWarning = 8,

    /// <summary>
    /// The player's own raid set out or changed its aim (slice C6): <see cref="FactionEvent.Reason"/> is the mode
    /// (<c>plunder</c>, <c>destroy</c>), <see cref="FactionEvent.Total"/> the fighters with the hero.
    /// </summary>
    PlayerRaidStarted = 9,

    /// <summary>The garrison has fallen and the plunder runs (slice C6): <see cref="FactionEvent.AtTick"/> is the tick it ends.</summary>
    PlunderStarted = 10,

    /// <summary>
    /// The player's own raid ended (slice C6): <see cref="FactionEvent.Reason"/> is why (<c>plundered</c>, <c>destroyed</c>,
    /// <c>called_off</c>, <c>beaten</c>, <c>gone</c>).
    /// </summary>
    PlayerRaidEnded = 11,

    /// <summary>
    /// The player broke a raid (wave 2: its fallen reached the retreat line, whether it was beaten or fled):
    /// <see cref="FactionEvent.Shift"/> its fallen, <see cref="FactionEvent.Total"/> the trophies it left (К18). The hook of the
    /// glory of wave 5 (no scale yet).
    /// </summary>
    RaidRepelled = 12,
}

/// <summary>
/// A faction event for the game's messages (ADR 0014 г; <see cref="Sim.GameWorld.FactionEvents"/>). Presentation only: not
/// saved, not hashed, the latest 64 kept. Fields a kind does not use are 0, empty or <see cref="CompassDirection.North"/>.
/// </summary>
/// <param name="Sequence">Running number, from 1.</param>
/// <param name="Tick">Tick it happened.</param>
/// <param name="Kind">What happened.</param>
/// <param name="Faction">The faction it is about.</param>
/// <param name="Settlement">The settlement it is about, or 0.</param>
/// <param name="Reason">Relation reason id (relation changes), or empty.</param>
/// <param name="Shift">Change of the relation, or another count of the kind.</param>
/// <param name="Total">The relation after the change, or another total of the kind.</param>
/// <param name="Direction">Where a raid comes from.</param>
/// <param name="AtTick">Tick a raid arrives, or 0.</param>
public sealed record FactionEvent(
    long Sequence,
    long Tick,
    FactionEventKind Kind,
    byte Faction,
    int Settlement,
    string Reason,
    int Shift,
    int Total,
    CompassDirection Direction,
    long AtTick);
