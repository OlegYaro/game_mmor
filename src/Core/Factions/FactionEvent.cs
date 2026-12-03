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

    /// <summary>
    /// The garrison has fallen and the player's squad holds the camp to subjugate it (wave 6): <see cref="FactionEvent.AtTick"/> is the
    /// tick the hold ends.
    /// </summary>
    SubjugationStarted = 13,

    /// <summary>
    /// The player subjugated a faction settlement (wave 6): <see cref="FactionEvent.Reason"/> is the relation reason,
    /// <see cref="FactionEvent.Shift"/> its shift, <see cref="FactionEvent.Total"/> the tribute it pays a day.
    /// </summary>
    CampSubjugated = 14,

    /// <summary>
    /// The subjugated settlements of a faction paid the day's tribute (wave 6, one event a day and faction):
    /// <see cref="FactionEvent.Shift"/> the gold, <see cref="FactionEvent.Total"/> the settlements that paid;
    /// <see cref="FactionEvent.Settlement"/> the one that paid when only one did, else 0.
    /// </summary>
    TributePaid = 15,

    /// <summary>
    /// The player released a subjugated settlement (wave 6): it is free again and pays no more; <see cref="FactionEvent.Total"/> is the
    /// gold it paid while subjugated.
    /// </summary>
    CampReleased = 16,

    /// <summary>
    /// The player took captives from a repelled raid of the faction (wave 6, К18, <see cref="CaptiveRules"/>): <see cref="FactionEvent.Settlement"/>
    /// is the raid's camp, <see cref="FactionEvent.Shift"/> the captives taken, <see cref="FactionEvent.Total"/> the captives the player holds now.
    /// </summary>
    CaptivesTaken = 17,

    /// <summary>
    /// The player set a captive of the faction free (wave 6): <see cref="FactionEvent.Reason"/> is the relation reason,
    /// <see cref="FactionEvent.Shift"/> its shift, <see cref="FactionEvent.Total"/> the captive's number.
    /// </summary>
    CaptiveReleased = 18,

    /// <summary>
    /// The faction ransomed a captive (wave 6): <see cref="FactionEvent.Settlement"/> is the settlement that paid, <see cref="FactionEvent.Reason"/>
    /// the relation reason, <see cref="FactionEvent.Shift"/> its shift, <see cref="FactionEvent.Total"/> the gold the player got.
    /// </summary>
    CaptiveRansomed = 19,

    /// <summary>
    /// A captive of the faction was let go after its days, without any bonus (wave 6): <see cref="FactionEvent.Shift"/> is the days it was
    /// held, <see cref="FactionEvent.Total"/> its number.
    /// </summary>
    CaptiveLetGo = 20,

    /// <summary>
    /// The faction gave the player an order (wave 6, <see cref="OrderRules"/>): <see cref="FactionEvent.Settlement"/> is the giver,
    /// <see cref="FactionEvent.Reason"/> the order's kind (<see cref="OrderNames.Kinds"/>), <see cref="FactionEvent.Shift"/> the amount of a
    /// goods order (0 for a lair), <see cref="FactionEvent.Total"/> the order's number, <see cref="FactionEvent.AtTick"/> its deadline.
    /// </summary>
    OrderGiven = 21,

    /// <summary>
    /// The player did the faction's order (wave 6): <see cref="FactionEvent.Settlement"/> is the giver, <see cref="FactionEvent.Reason"/>
    /// the relation reason, <see cref="FactionEvent.Shift"/> its shift, <see cref="FactionEvent.Total"/> the gold paid.
    /// </summary>
    OrderDone = 22,

    /// <summary>
    /// The faction's order ran out undone (wave 6): <see cref="FactionEvent.Settlement"/> is the giver, <see cref="FactionEvent.Reason"/> the
    /// relation reason, <see cref="FactionEvent.Shift"/> its shift, <see cref="FactionEvent.Total"/> the order's number.
    /// </summary>
    OrderFailed = 23,

    /// <summary>
    /// An ally sends guards against an announced raid (wave 6, <see cref="AllyHelpRules"/>): <see cref="FactionEvent.Settlement"/> is the town,
    /// <see cref="FactionEvent.Shift"/> the guards, <see cref="FactionEvent.Total"/> the raid's party, <see cref="FactionEvent.Direction"/> where
    /// they come from, <see cref="FactionEvent.AtTick"/> when they arrive.
    /// </summary>
    AllyHelpSent = 24,

    /// <summary>
    /// The ally's guards came onto the map (wave 6): <see cref="FactionEvent.Settlement"/> is the town, <see cref="FactionEvent.Shift"/> the guards,
    /// <see cref="FactionEvent.Total"/> the raid's party, <see cref="FactionEvent.Direction"/> where they came from.
    /// </summary>
    AllyArrived = 25,

    /// <summary>
    /// The ally's guards are gone (wave 6): <see cref="FactionEvent.Reason"/> is why (<see cref="AllyHelpRules.WentHome"/> after the raid,
    /// <see cref="AllyHelpRules.TurnedBack"/> on the way), <see cref="FactionEvent.Shift"/> the guards that went home, <see cref="FactionEvent.Total"/>
    /// those that fell.
    /// </summary>
    AllyLeft = 26,

    /// <summary>
    /// A step on the track of the last raid (concept rework step 1, decision Р5, <see cref="Scouting"/>): <see cref="FactionEvent.Settlement"/> is
    /// the raid's camp, <see cref="FactionEvent.Reason"/> the step (<see cref="Scouting.TrackSetOut"/>, <see cref="Scouting.TrackLostTrail"/>,
    /// <see cref="Scouting.TrackFound"/>, <see cref="Scouting.TrackScoutLost"/>, <see cref="Scouting.TrackNothing"/>,
    /// <see cref="Scouting.TrackCooling"/>, <see cref="Scouting.TrackHunters"/>), <see cref="FactionEvent.Shift"/> 1 for a lodge's scout and 0 for a
    /// resident on his own or nobody, <see cref="FactionEvent.Total"/> the scout's name index (-1 for none), <see cref="FactionEvent.Direction"/>
    /// where the raid came from, <see cref="FactionEvent.AtTick"/> the tick the scout is back (set out, lost trail) or the hunters' word (cooling).
    /// </summary>
    RaidTrack = 27,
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
