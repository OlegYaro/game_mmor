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

    /// <summary>A raid retreated (<see cref="FactionEvent.Total"/>: loads carried off).</summary>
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

    // 21–26 were the neighbours' orders and the allies' help (wave 6), cut in step 2, wave 2.4a: free.

    /// <summary>
    /// A step on the track of the last raid (concept rework step 1, decision Р5, <see cref="Scouting"/>): <see cref="FactionEvent.Settlement"/> is
    /// the raid's camp, <see cref="FactionEvent.Reason"/> the step (<see cref="Scouting.TrackSetOut"/>, <see cref="Scouting.TrackLostTrail"/>,
    /// <see cref="Scouting.TrackFound"/>, <see cref="Scouting.TrackScoutLost"/>, <see cref="Scouting.TrackNothing"/>,
    /// <see cref="Scouting.TrackCooling"/>, <see cref="Scouting.TrackHunters"/>), <see cref="FactionEvent.Shift"/> 1 for a lodge's scout and 0 for a
    /// resident on his own or nobody, <see cref="FactionEvent.Total"/> the scout's name index (-1 for none), <see cref="FactionEvent.Direction"/>
    /// where the raid came from, <see cref="FactionEvent.AtTick"/> the tick the scout is back (set out, lost trail) or the hunters' word (cooling).
    /// </summary>
    RaidTrack = 27,

    /// <summary>
    /// A clue joined the investigation of a raid (concept rework step 3b, A2-03, <see cref="SearchRules"/>): <see cref="FactionEvent.Reason"/> is
    /// its kind (<see cref="InvestigationNames.Kinds"/>), <see cref="FactionEvent.Shift"/> the investigation's number, <see cref="FactionEvent.Total"/>
    /// its level now (0–4), <see cref="FactionEvent.Direction"/> where a sector clue points (else north).
    /// </summary>
    ClueFound = 28,

    /// <summary>
    /// The investigation of a raid closed (step 3b, A2-03, <see cref="SearchRules"/>): <see cref="FactionEvent.Reason"/> why
    /// (<see cref="SearchRules.ClosedFound"/>, <see cref="SearchRules.ClosedHunters"/>, <see cref="SearchRules.ClosedKnown"/>,
    /// <see cref="SearchRules.ClosedGone"/>, <see cref="SearchRules.ClosedSuperseded"/>), <see cref="FactionEvent.Settlement"/> the raid's camp once
    /// it is found (else 0), <see cref="FactionEvent.Shift"/> the investigation's number, <see cref="FactionEvent.Total"/> its level,
    /// <see cref="FactionEvent.AtTick"/> the tick it opened.
    /// </summary>
    InvestigationClosed = 29,

    /// <summary>
    /// A captive answered (step 3b, wave 3б.6, A2-20, <see cref="Interrogation"/>): <see cref="FactionEvent.Settlement"/> the camp it came from,
    /// <see cref="FactionEvent.Reason"/> how it was asked (<see cref="CaptiveOrderNames.Ways"/>), <see cref="FactionEvent.Shift"/> the game hours of the
    /// raiders' march it named (0: it said nothing of the way, its camp is gone), <see cref="FactionEvent.Total"/> the fighters it named (−1: it did not
    /// say), <see cref="FactionEvent.AtTick"/> the captive's number.
    /// </summary>
    CaptiveAnswered = 30,

    /// <summary>
    /// A camp pitched a forward stand for its raids (step 3b, wave 3б.8, A2-17, <see cref="StandRules"/>): <see cref="FactionEvent.Settlement"/> the
    /// stand, <see cref="FactionEvent.Shift"/> its camp, <see cref="FactionEvent.Total"/> its garrison, <see cref="FactionEvent.Direction"/> where it
    /// stands from the town's center.
    /// </summary>
    StandPitched = 31,

    /// <summary>
    /// A stand was left (step 3b, wave 3б.8, <see cref="StandRules"/>): <see cref="FactionEvent.Settlement"/> the stand, <see cref="FactionEvent.Shift"/>
    /// its camp, <see cref="FactionEvent.Reason"/> why (<see cref="StandRules.LeftIdle"/>, <see cref="StandRules.LeftCampGone"/>).
    /// </summary>
    StandLeft = 32,

    /// <summary>
    /// The player's campaign (or raid) plundered or burnt a stand (step 3b, wave 3б.9, A2-17, <see cref="StandRules.OnTaken"/>): it is left for good.
    /// <see cref="FactionEvent.Settlement"/> the stand, <see cref="FactionEvent.Shift"/> its camp, <see cref="FactionEvent.Reason"/> how
    /// (<see cref="PlunderRules.Plundered"/>, <see cref="PlunderRules.Destroyed"/>), <see cref="FactionEvent.Total"/> the clan's days of peace,
    /// <see cref="FactionEvent.AtTick"/> the tick its raids may come again.
    /// </summary>
    StandTaken = 33,

    /// <summary>
    /// A raid carried a resident of the player off (step 3b, wave 3б.11, A2-19, <see cref="AbductionRules"/>): <see cref="FactionEvent.Reason"/>
    /// <see cref="AbductionRules.Seized"/> (a raider seized him on the map) or <see cref="AbductionRules.TakenAway"/> (the raid left with him),
    /// <see cref="FactionEvent.Settlement"/> where he is taken (the raid's source), <see cref="FactionEvent.Shift"/> the record's number,
    /// <see cref="FactionEvent.Total"/> his name index (−1: none).
    /// </summary>
    ResidentAbducted = 34,

    /// <summary>
    /// A resident carried off is back (wave 3б.11, <see cref="AbductionRules"/>): <see cref="FactionEvent.Reason"/> <see cref="AbductionRules.Rescued"/>
    /// (his carrier fell, or the raid was broken) or <see cref="AbductionRules.Returned"/> (the player took the place that held him),
    /// <see cref="FactionEvent.Settlement"/> where he was held, <see cref="FactionEvent.Shift"/> the whole days he was away, <see cref="FactionEvent.Total"/>
    /// his name index (−1: none), <see cref="FactionEvent.AtTick"/> the tick he was seized.
    /// </summary>
    ResidentFreed = 35,

    /// <summary>
    /// The player took back the loads a camp or stand held (step 3b, wave 3б.13, A2-18, <see cref="LootRules.OnHolderTaken"/>): <see cref="FactionEvent.Settlement"/>
    /// the holder, <see cref="FactionEvent.Shift"/> the loads, <see cref="FactionEvent.Total"/> the items and coins that came into the storages and treasury
    /// (the bonus counted).
    /// </summary>
    LootRecovered = 36,

    /// <summary>
    /// A scout watching a camp or stand saw a raid gather there (step 3b, wave 3б.13, A2-24, <see cref="CampWatch"/>): <see cref="FactionEvent.Settlement"/>
    /// the place it sets out from, <see cref="FactionEvent.Shift"/> the raid's number, <see cref="FactionEvent.Total"/> its fighters,
    /// <see cref="FactionEvent.Direction"/> the side it will come from, <see cref="FactionEvent.AtTick"/> the tick it arrives, <see cref="FactionEvent.Tier"/>
    /// its step of the ladder.
    /// </summary>
    RaidWatched = 37,

    /// <summary>
    /// A raid of a clan whose camp or stand the player found is told <see cref="SearchRewardsDef.KnownWarnBonusTicks"/> before its warning (step 3b,
    /// wave 3б.13, A2-24, <see cref="CampWatch.Foresee"/>; the alarm still at the warning): the fields as <see cref="RaidWatched"/>.
    /// </summary>
    RaidForeseen = 38,

    /// <summary>
    /// The player's readiness for war first reached a step of the data (step 4, wave 4.4, A3-01, <see cref="WarReadiness.Hour"/>): <see cref="FactionEvent.Faction"/>
    /// the first faction that raids (the letter speaks of it), <see cref="FactionEvent.Reason"/> the step's id, <see cref="FactionEvent.Shift"/> its number
    /// from 1, <see cref="FactionEvent.Total"/> the readiness.
    /// </summary>
    WarReadinessStep = 39,

    /// <summary>
    /// Step 4, wave 4.13 (A3-21, <see cref="Raids.TakeRules"/>): the faction of a camp the player took plans its retaliation to win it back:
    /// <see cref="FactionEvent.Settlement"/> the camp, <see cref="FactionEvent.AtTick"/> the tick the retaliation is decided.
    /// </summary>
    RetakePlanned = 40,

    /// <summary>
    /// Step 4, wave 4.13: the retaliation for a taken camp was not repelled — the camp is its faction's again: <see cref="FactionEvent.Settlement"/> the
    /// camp, <see cref="FactionEvent.Total"/> the income it paid while taken.
    /// </summary>
    CampRetaken = 41,

    /// <summary>Step 4, wave 4.13: the retaliation for a taken camp was repelled — the camp stays the player's: <see cref="FactionEvent.Settlement"/> the camp.</summary>
    RetakeRepelled = 42,

    /// <summary>
    /// Step 4, wave 4.18 (A3-30, <see cref="Raids.CaptiveRules.Apprentice"/>): the player made a captive of the faction a master: <see cref="FactionEvent.Reason"/>
    /// the technology it teaches, <see cref="FactionEvent.Total"/> the captive's number.
    /// </summary>
    CaptiveApprenticed = 43,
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
/// <param name="Tier">
/// Concept rework step 3b, wave 3б.7 (A2-26): the id of the raid's step of the ladder of threats (<see cref="RaidTiers"/>) for
/// <see cref="FactionEventKind.RaidWarning"/> and <see cref="FactionEventKind.RaidArrived"/>; empty off the ladder and for other kinds.
/// </param>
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
    long AtTick,
    string Tier = "");
