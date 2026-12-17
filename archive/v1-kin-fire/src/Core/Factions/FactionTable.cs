using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Raids;
using Core.Trade;

namespace Core.Factions;

/// <summary>State of a faction settlement on the strategic layer (ADR 0014 a). Values are hashed; save names in <see cref="FactionNames"/>. Append only.</summary>
public enum SettlementState : byte
{
    /// <summary>Only numbers on the strategic layer.</summary>
    Strategic = 0,

    /// <summary>Materialized: its buildings and garrison stand on the map (slice C6).</summary>
    Active = 1,

    /// <summary>Plundered: sends no raid until <see cref="SettlementRecord.StateUntilTick"/>.</summary>
    Plundered = 2,

    /// <summary>Destroyed: stays a record (v1 may put a new camp on the site).</summary>
    Destroyed = 3,

    /// <summary>Subjugated: the camp's garrison has fallen and the player holds it; it pays tribute (wave 6).</summary>
    Subjugated = 4,
}

/// <summary>
/// What a faction settlement is (concept rework step 3b, wave 3б.8, A2-17): a camp of the generator's sites, or a raid's forward stand a clan pitched
/// on its war path (<see cref="Raids.StandRules"/>). Values are hashed; save names in <see cref="FactionNames.SettlementKinds"/>. Append only.
/// </summary>
public enum SettlementKind : byte
{
    /// <summary>A camp: the settlements of a new game and every settlement before wave 3б.8.</summary>
    Camp = 0,

    /// <summary>A forward stand of a camp's raids (<see cref="SettlementRecord.Owner"/> is its camp): three tents, a fire, a pile of loot, no wall.</summary>
    Stand = 1,
}

/// <summary>
/// What the player's assault on a faction settlement aims at (FR-WAR-09, 10). Append only. Step 4, wave 4.13 (A3-21): two outcomes — «Разорить»
/// (<see cref="Plunder"/>) and «Взять» (<see cref="Take"/>); the separate «сжечь» and «подчинить» are gone (the format was reset, ADR 0040).
/// </summary>
public enum AssaultMode : byte
{
    /// <summary>No assault.</summary>
    None = 0,

    /// <summary>
    /// «Разорить»: the loot once the garrison has fallen (the camp recovers); a camp still recovering from the last plunder is burnt — its hall is
    /// the target and the camp is destroyed (<see cref="Raids.PlunderRules.Burns"/>).
    /// </summary>
    Plunder = 1,

    /// <summary>«Взять»: hold the camp after the garrison has fallen; it becomes the player's (<see cref="Raids.TakeRules"/>).</summary>
    Take = 2,
}

/// <summary>Kind of a party (ADR 0014 a). Append only.</summary>
public enum PartyKind : byte
{
    /// <summary>An evil faction's raid on the player.</summary>
    Raid = 0,

    /// <summary>A faction's answer to a destroyed settlement (e2).</summary>
    Retaliation = 1,

    /// <summary>The player's own raid (slice C6).</summary>
    Player = 2,
}

/// <summary>Where a party is (ADR 0014 a). Append only.</summary>
public enum PartyState : byte
{
    /// <summary>Planned for a later tick (a retaliation).</summary>
    Scheduled = 0,

    /// <summary>Gathering in its settlement.</summary>
    Gathering = 1,

    /// <summary>Marching on the strategic layer.</summary>
    Marching = 2,

    /// <summary>On the map: its fighters are entities.</summary>
    Engaged = 3,

    /// <summary>On the map, retreating with its loot.</summary>
    Retreating = 4,

    /// <summary>Off the map, on its way home; the survivors' points return to the garrison at <see cref="PartyRecord.ReturnTick"/>.</summary>
    Returning = 5,
}

/// <summary>
/// The phase of the player's campaign (format v23, frame K-2; wave 5b-2: muster at the banner, march, field camp, assault,
/// withdrawal). Every party of wave 2 is <see cref="None"/>: the campaign is switched off by the data
/// (<c>data/balance/campaign.json enabled: false</c>). Append only.
/// </summary>
public enum CampaignPhase : byte
{
    /// <summary>No campaign: a raid of a faction, the player's raid of today.</summary>
    None = 0,

    /// <summary>Gathering at the banner.</summary>
    Muster = 1,

    /// <summary>On the way (the travel, then the last tiles on foot).</summary>
    March = 2,

    /// <summary>In the field camp before the target.</summary>
    Camp = 3,

    /// <summary>Storming.</summary>
    Assault = 4,

    /// <summary>Withdrawing home.</summary>
    Withdraw = 5,
}

/// <summary>
/// Why the player's campaign turns home (wave 5b-2, ADR 0029; a field with a natural default, format v24 without a bump):
/// <see cref="None"/> while it goes on. Append only; save names in <see cref="FactionNames.CampaignOutcomes"/>.
/// </summary>
public enum CampaignOutcome : byte
{
    /// <summary>It goes on.</summary>
    None = 0,

    /// <summary>The camp was plundered.</summary>
    Plundered = 1,

    /// <summary>The camp was burnt down (destroyed).</summary>
    Destroyed = 2,

    /// <summary>The player sounded the horn.</summary>
    Withdrew = 3,

    /// <summary>The horn sounded by itself: too many fell (the player may call it off).</summary>
    Losses = 4,

    /// <summary>The hero went down: the soldiers bring the campaign home.</summary>
    HeroDown = 5,

    /// <summary>The food ran out long enough ago.</summary>
    Hungry = 6,

    /// <summary>The storm got nowhere for a day (P-126).</summary>
    TimedOut = 7,

    /// <summary>Nobody of the campaign is left on the map.</summary>
    Beaten = 8,

    /// <summary>The camp is gone (destroyed by someone else, or missing).</summary>
    Gone = 9,

    /// <summary>The aim was to burn the camp, but it has no hall to strike.</summary>
    NoHall = 10,

    /// <summary>The squad held the camp after its garrison fell: it is subjugated and pays tribute (wave 6).</summary>
    Subjugated = 11,
}

/// <summary>Save names of the faction table's enums (snake_case, indexed by value, append only).</summary>
public static class FactionNames
{
    /// <summary>Names of <see cref="SettlementState"/>.</summary>
    public static IReadOnlyList<string> SettlementStates { get; } = ["strategic", "active", "plundered", "destroyed", "subjugated"];

    /// <summary>Names of <see cref="SettlementKind"/> (step 3b, wave 3б.8).</summary>
    public static IReadOnlyList<string> SettlementKinds { get; } = ["camp", "stand"];

    /// <summary>Names of <see cref="AssaultMode"/>.</summary>
    public static IReadOnlyList<string> AssaultModes { get; } = ["none", "plunder", "take"];

    /// <summary>Names of <see cref="PartyKind"/>.</summary>
    public static IReadOnlyList<string> PartyKinds { get; } = ["raid", "retaliation", "player"];

    /// <summary>Names of <see cref="PartyState"/>.</summary>
    public static IReadOnlyList<string> PartyStates { get; } = ["scheduled", "gathering", "marching", "engaged", "retreating", "returning"];

    /// <summary>Names of <see cref="CampaignPhase"/> (format v23).</summary>
    public static IReadOnlyList<string> CampaignPhases { get; } = ["none", "muster", "march", "camp", "assault", "withdraw"];

    /// <summary>
    /// Names of <see cref="CampaignOutcome"/> (format v24, wave 5b-2). The ones a raid of slice C6 ends with keep that raid's end
    /// reasons (<c>plundered</c>, <c>destroyed</c>, <c>timed_out</c>, <c>beaten</c>, <c>gone</c>, <c>no_hall</c>, <c>subjugated</c>).
    /// </summary>
    public static IReadOnlyList<string> CampaignOutcomes { get; } =
        ["none", "plundered", "destroyed", "withdrew", "losses", "hero_down", "hungry", "timed_out", "beaten", "gone", "no_hall", "subjugated"];
}

/// <summary>The campaign's part of the <c>factions</c> hash (wave 5b-2, format v24 without a bump).</summary>
internal static class FactionTableCampaign
{
    /// <summary>Opens the campaign's fields of the parties in the <c>factions</c> hash (never a list count), only while a campaign uses them.</summary>
    public const int HashMarker = -252;
}

/// <summary>The battle theatres' part of the <c>factions</c> hash (iteration 2, Б21, format v24 without a bump).</summary>
internal static class FactionTableBooked
{
    /// <summary>Opens the parties' <see cref="PartyRecord.Booked"/> flags in the <c>factions</c> hash (never a list count), only while one is set.</summary>
    public const int HashMarker = -381;
}

/// <summary>The parties' approach tiles in the <c>factions</c> hash (concept rework step 3b, VIS-25, format v105 without a bump).</summary>
internal static class FactionTableApproach
{
    /// <summary>Opens the parties' <see cref="PartyRecord.ApproachTile"/> in the <c>factions</c> hash (never a list count), only while one has one.</summary>
    public const int HashMarker = -297;
}

/// <summary>The parties' steps of the ladder of threats in the <c>factions</c> hash (concept rework step 3b, wave 3б.7, A2-26, format v105 without a bump).</summary>
internal static class FactionTableTier
{
    /// <summary>Opens the parties' <see cref="PartyRecord.Tier"/> in the <c>factions</c> hash (never a list count), only while one is on the ladder.</summary>
    public const int HashMarker = -299;
}

/// <summary>The settlements' kinds in the <c>factions</c> hash (concept rework step 3b, wave 3б.8, A2-17, format v105 without a bump).</summary>
internal static class FactionTableStand
{
    /// <summary>
    /// Opens the settlements' <see cref="SettlementRecord.Kind"/>, <see cref="SettlementRecord.Owner"/> and <see cref="SettlementRecord.LeaveTick"/> in the
    /// <c>factions</c> hash (never a list count), only while a stand is in the table.
    /// </summary>
    public const int HashMarker = -294;
}

/// <summary>The captives' talk in the <c>factions</c> hash (concept rework step 3b, wave 3б.6, A2-20, format v105 without a bump).</summary>
internal static class FactionTableCaptiveTalk
{
    /// <summary>
    /// Opens the captives' <see cref="CaptiveRecord.Source"/>, <see cref="CaptiveRecord.Way"/> and <see cref="CaptiveRecord.AnswerTick"/> in the
    /// <c>factions</c> hash (never a list count), only while a captive has one.
    /// </summary>
    public const int HashMarker = -298;
}

/// <summary>The residents carried off in the <c>factions</c> hash (concept rework step 3b, wave 3б.11, A2-19, format v105 without a bump).</summary>
internal static class FactionTableAbducted
{
    /// <summary>
    /// Opens the captives' <see cref="CaptiveRecord.Resident"/>, <see cref="CaptiveRecord.Carrier"/> and <see cref="CaptiveRecord.Party"/> in the
    /// <c>factions</c> hash (never a list count), only while a resident is carried off.
    /// </summary>
    public const int HashMarker = -295;
}

/// <summary>The residents each raid seized in the <c>factions</c> hash (concept rework step 3b, wave 3б.11, A2-19, format v105 without a bump).</summary>
internal static class FactionTableSeized
{
    /// <summary>Opens the parties' <see cref="PartyRecord.Seized"/> in the <c>factions</c> hash (never a list count), only while a raid seized one.</summary>
    public const int HashMarker = -296;
}

/// <summary>The subjugation's part of the <c>factions</c> hash (wave 6, format v24 without a bump).</summary>
internal static class FactionTableSubjugation
{
    /// <summary>Opens the subjugation's fields of the settlements in the <c>factions</c> hash (never a list count), only while a camp is subjugated.</summary>
    public const int HashMarker = -260;
}

/// <summary>
/// The parts of the faction table that format v23 (wave 2, frame K-2, ADR 0022) added. They enter the <c>factions</c> hash only
/// when one of them differs from its default (<see cref="FactionTable.WriteState"/>), so a game that never uses them keeps the
/// hash of the formats before.
/// </summary>
internal static class FactionTableV23
{
    /// <summary>Opens the v23 part of the <c>factions</c> hash (never a list count).</summary>
    public const int HashMarker = -23;
}

/// <summary>The raid state of one AI faction (ADR 0014 a, <c>docs/research/raid-decision.md</c>; the adaptation and the tribute since format v23).</summary>
/// <param name="Faction">The faction (1..N).</param>
/// <param name="Anger">Anger gathered towards the player in this cycle.</param>
/// <param name="CycleThreshold">Anger at which this cycle's raid sets out; <see cref="FactionTable.NoThreshold"/> while not rolled yet.</param>
/// <param name="CooldownUntilTick">Anger does not grow before this tick.</param>
/// <param name="LastRaidEndTick">Tick the faction's last raid ended; -1 before the first.</param>
/// <param name="AdaptPermille">
/// The adaptation of the faction's raids (wave 2, К6, <see cref="RaidAdaptationDef"/>): their raid points times this, in
/// thousandths; 1000 for a faction that has not raided.
/// </param>
/// <remarks>
/// The frame of a tribute the player pays a faction (К16, <c>TributePerDay</c>/<c>TributeSinceTick</c>, always 0 and -1) was cut
/// on 03.12.2026 (step 2 wave 2.1); the income a taken camp pays the player is <see cref="Raids.TakeRules"/>.
/// </remarks>
public readonly record struct FactionState(byte Faction, int Anger, int CycleThreshold, long CooldownUntilTick, long LastRaidEndTick,
    int AdaptPermille = FactionState.NoAdaptation) : IStateHashable
{
    /// <summary>The adaptation of a faction that has not raided: its raids at their full points.</summary>
    public const int NoAdaptation = 1000;

    /// <summary>The state of a faction that has not raided yet: no anger, no threshold, no cooldown, no adaptation.</summary>
    public static FactionState Fresh(byte faction) => new(faction, 0, FactionTable.NoThreshold, 0, FactionTable.Never);

    /// <summary>True when the fields of format v23 have their defaults.</summary>
    internal bool HasV23Defaults => AdaptPermille == NoAdaptation;

    /// <summary>Writes the fields before format v23 in declaration order (the v23 ones: <see cref="WriteV23"/>).</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteByte(Faction);
        writer.WriteInt32(Anger);
        writer.WriteInt32(CycleThreshold);
        writer.WriteInt64(CooldownUntilTick);
        writer.WriteInt64(LastRaidEndTick);
    }

    /// <summary>Writes the fields of format v23 in declaration order.</summary>
    internal void WriteV23(StateWriter writer)
    {
        writer.WriteInt32(AdaptPermille);
    }
}

/// <summary>
/// One reason in the relation of a pair of factions (P-18, ADR 0014 a): its value at a tick follows from
/// <paramref name="Delta"/>, the age and the decay of <paramref name="Reason"/> (<see cref="RelationModifierDef"/>).
/// </summary>
/// <param name="Reason">The relation reason (<see cref="RelationModifierDef"/>).</param>
/// <param name="Param">What it is about: a resident's index, a settlement number, or 0.</param>
/// <param name="Delta">The shift when it was made.</param>
/// <param name="CreatedTick">Tick it was made.</param>
public readonly record struct RelationModifier(DefId Reason, int Param, int Delta, long CreatedTick) : IStateHashable
{
    /// <summary>Writes every field in declaration order.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Reason.Value);
        writer.WriteInt32(Param);
        writer.WriteInt32(Delta);
        writer.WriteInt64(CreatedTick);
    }
}

/// <summary>
/// The modifiers between factions <paramref name="A"/> and <paramref name="B"/> (<c>A &lt; B</c>), by creation tick, then
/// by the order they were added. The base (the race's start relation) is not a modifier. Immutable: a change replaces
/// the pair in the table.
/// </summary>
/// <param name="A">The lower faction.</param>
/// <param name="B">The higher faction.</param>
/// <param name="Modifiers">The modifiers, oldest first.</param>
public sealed record RelationPair(byte A, byte B, IReadOnlyList<RelationModifier> Modifiers) : IStateHashable
{
    /// <summary>Writes both factions, the number of modifiers, then each.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteByte(A);
        writer.WriteByte(B);
        writer.WriteInt32(Modifiers.Count);
        foreach (RelationModifier modifier in Modifiers)
        {
            modifier.WriteState(writer);
        }
    }

    /// <inheritdoc />
    public bool Equals(RelationPair? other) =>
        other is not null && A == other.A && B == other.B && Modifiers.SequenceEqual(other.Modifiers);

    /// <inheritdoc />
    public override int GetHashCode() => (((A * 31) + B) * 31) + Modifiers.Count;
}

/// <summary>
/// A faction settlement (ADR 0014 a, question A10): a record with a fixed number, on the strategic layer until it is
/// materialized. Number 1 is the player's settlement (<see cref="Buildings.Building.Settlement"/>) and has no record.
/// </summary>
/// <param name="Id">Settlement number, from 2, in the order (faction, squared distance to the start, y, x).</param>
/// <param name="Faction">Owning AI faction.</param>
/// <param name="X">Column of the site's center.</param>
/// <param name="Y">Row of the site's center.</param>
/// <param name="Level">Index (0-based) of the level in the race's <see cref="RaceDef.SettlementLevels"/>; saves name the level by its id.</param>
/// <param name="Garrison">Garrison in raid points.</param>
/// <param name="Treasury">Gold in the treasury.</param>
/// <param name="State">Strategic, active, plundered, destroyed or subjugated.</param>
/// <param name="StateUntilTick">End of a timed state (plundered); -1 otherwise.</param>
/// <param name="AssaultMode">What the player's assault aims at.</param>
/// <param name="PlunderEndTick">Tick the running plunder ends; -1 when none runs.</param>
/// <param name="Might">
/// Might gathered from events (format v23, wave 2, 03_plan §D п. 5): successful raids, captures, tribute
/// (<see cref="CampGrowthDef"/>); the settlement reaches a level once its might reaches the level's
/// <see cref="SettlementLevelDef.Might"/>, before the level's day. 0 for a settlement without such events.
/// </param>
/// <param name="SubjugatedSinceTick">
/// Tick the player took it (wave 6 «subjugated»; step 4, wave 4.13: «taken», <see cref="Raids.TakeRules"/> — the internal name stayed);
/// <see cref="FactionTable.Never"/> while it is free. A taken settlement is <see cref="SettlementState.Subjugated"/> off the map and
/// <see cref="SettlementState.Active"/> on it, as a plundered one keeps its <see cref="StateUntilTick"/> on the map.
/// </param>
/// <param name="TributePaid">Gold its daily income brought the player's treasury since it was taken (wave 6: tribute); 0 while it is free.</param>
/// <param name="Kind">
/// Concept rework step 3b, wave 3б.8 (A2-17, a v105 field with a natural default): a camp, or a raid's forward stand (<see cref="Raids.StandRules"/>).
/// A stand that was left is <see cref="SettlementState.Destroyed"/> and keeps its kind: an abandoned stand, a place of the search.
/// </param>
/// <param name="Owner">Step 3b, wave 3б.8: the camp a stand belongs to (its raids, its clan, its might); 0 for a camp.</param>
/// <param name="LeaveTick">
/// Step 3b, wave 3б.8: the tick a stand is left unless a raid sets out from it before (<see cref="Content.StandDef.StandLeaveDays"/> after its last
/// raid); <see cref="FactionTable.Never"/> for a camp, and (wave 3б.9) for a stand the player plundered or burnt (<see cref="Raids.StandRules.IsTaken"/>).
/// </param>
public readonly record struct SettlementRecord(
    int Id,
    byte Faction,
    int X,
    int Y,
    int Level,
    int Garrison,
    int Treasury,
    SettlementState State,
    long StateUntilTick,
    AssaultMode AssaultMode,
    long PlunderEndTick,
    int Might = 0,
    long SubjugatedSinceTick = FactionTable.Never,
    int TributePaid = 0,
    SettlementKind Kind = SettlementKind.Camp,
    int Owner = 0,
    long LeaveTick = FactionTable.Never) : IStateHashable
{
    /// <summary>True when the fields of format v23 have their defaults.</summary>
    internal bool HasV23Defaults => Might == 0;

    /// <summary>True for a raid's forward stand (step 3b, wave 3б.8), standing or left.</summary>
    public bool IsStand => Kind == SettlementKind.Stand;

    /// <summary>True when the stand's fields of wave 3б.8 have their defaults: a camp (they are written and hashed only otherwise).</summary>
    internal bool HasStandDefaults => Kind == SettlementKind.Camp && Owner == 0 && LeaveTick == FactionTable.Never;

    /// <summary>Writes the stand's fields of wave 3б.8 in declaration order (the kind as one byte).</summary>
    internal void WriteStand(StateWriter writer)
    {
        writer.WriteByte((byte)Kind);
        writer.WriteInt32(Owner);
        writer.WriteInt64(LeaveTick);
    }

    /// <summary>True while the player holds the settlement subjugated (wave 6): on the map or off it.</summary>
    public bool IsSubjugated => SubjugatedSinceTick != FactionTable.Never;

    /// <summary>True when the subjugation's fields of wave 6 have their defaults (they are written and hashed only otherwise).</summary>
    internal bool HasSubjugationDefaults => SubjugatedSinceTick == FactionTable.Never && TributePaid == 0;

    /// <summary>Writes the subjugation's fields of wave 6 in declaration order.</summary>
    internal void WriteSubjugation(StateWriter writer)
    {
        writer.WriteInt64(SubjugatedSinceTick);
        writer.WriteInt32(TributePaid);
    }

    /// <summary>Writes the fields of format v23 in declaration order.</summary>
    internal void WriteV23(StateWriter writer)
    {
        writer.WriteInt32(Might);
    }

    /// <summary>Writes the fields before format v23 in declaration order, enums as one byte (the v23 ones: <see cref="WriteV23"/>).</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Id);
        writer.WriteByte(Faction);
        writer.WriteInt32(X);
        writer.WriteInt32(Y);
        writer.WriteInt32(Level);
        writer.WriteInt32(Garrison);
        writer.WriteInt32(Treasury);
        writer.WriteByte((byte)State);
        writer.WriteInt64(StateUntilTick);
        writer.WriteByte((byte)AssaultMode);
        writer.WriteInt64(PlunderEndTick);
    }
}

/// <summary>How many fighters of one unit a party has.</summary>
/// <param name="Unit">The unit (<see cref="UnitDef"/>).</param>
/// <param name="Count">Fighters, above 0.</param>
public readonly record struct PartyUnitCount(DefId Unit, int Count) : IStateHashable
{
    /// <summary>Writes the unit and the count.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Unit.Value);
        writer.WriteInt32(Count);
    }
}

/// <summary>
/// A party (ADR 0014 a): numbers and ticks on the strategic layer; on the map its fighters are entities with a
/// <see cref="Combat.PartyMember"/> naming <paramref name="Id"/>. Immutable: a change replaces the record in the table.
/// </summary>
/// <param name="Id">Party number, from 1.</param>
/// <param name="Faction">Its faction (0 for the player's own raid).</param>
/// <param name="Kind">Raid, retaliation or the player's.</param>
/// <param name="Source">Settlement it comes from.</param>
/// <param name="Target">Settlement it goes to (1: the player's).</param>
/// <param name="Points">Raid points.</param>
/// <param name="Composition">Fighters by unit, in unit id order.</param>
/// <param name="State">Where it is.</param>
/// <param name="DecisionTick">Tick the raid was decided.</param>
/// <param name="DepartTick">Tick it leaves its settlement.</param>
/// <param name="ArriveTick">Tick it arrives at the entry tile.</param>
/// <param name="WarnTick">Tick the player is warned.</param>
/// <param name="EntryTile">Tile index where it enters the map; -1 before it is chosen.</param>
/// <param name="InitialCount">Fighters that entered the map (the retreat counts against it).</param>
/// <param name="ReturnTick">Tick the survivors are home again; -1 before it leaves the map.</param>
/// <param name="Habit">How it storms (format v23, wave 2, <see cref="RaidHabit"/>): chosen by seed when decided, announced in the warning.</param>
/// <param name="AssaultTile">
/// The wall tile its ladders aim at, chosen when it arrives (format v23; the habit «weak wall»), so the plan holds while the
/// defenders move; -1 without one.
/// </param>
/// <param name="SoldiersLost">Soldiers of the player it killed while on the map (format v23; the adaptation reads it).</param>
/// <param name="ResidentsLost">Residents of the player it killed while on the map, soldiers included (format v23).</param>
/// <param name="GoldTaken">Gold of the player's treasury its raiders took (format v23, К5; the cap is a share of the treasury it found).</param>
/// <param name="StacksTaken">
/// Loads its raiders carried off the map, one per thief that carried goods off (format v23; step 2 wave 2.3г: a load is at
/// most <see cref="Content.RaidBalanceDef.LootPerFighter"/> items; the camp grows by them when the survivors are home).
/// </param>
/// <param name="Fallen">Its fighters killed on the map, by unit in unit order (format v23; the trophies and the report read it); null reads as empty.</param>
/// <param name="Phase">The phase of the player's campaign (format v23, frame K-2, wave 5b-2); <see cref="CampaignPhase.None"/> today.</param>
/// <param name="PhaseTick">Tick the phase began; -1 without a campaign (frame K-2).</param>
/// <param name="CampTile">Tile of the campaign's field camp; -1 without one (frame K-2).</param>
/// <param name="Supplies">Food and goods the campaign carries, in item order (frame K-2; empty today); null reads as empty.</param>
/// <param name="Wagon">The campaign's wagon (frame K-2; v1: the wagon is a later decision); <see cref="EntityId.None"/> without one.</param>
/// <param name="Outcome">Why the player's campaign turns home (wave 5b-2, a field with a natural default); <see cref="CampaignOutcome.None"/> while it goes on.</param>
/// <param name="FoodTaken">Food units the campaign took from the storages when it set out (wave 5b-2; the report tells what was eaten).</param>
/// <param name="Slain">Fighters of the target's faction the campaign's war killed while it was out (wave 5b-2).</param>
/// <param name="AutoRetreatOff">True once the player called off the horn that sounded by itself: it does not sound again in this campaign (wave 5b-2).</param>
/// <param name="HungryTick">Tick the campaign's food ran out; <see cref="FactionTable.Never"/> while it has food (wave 5b-2).</param>
/// <param name="Booked">
/// True once a battle theatre followed the raid to its end (iteration 2, Б21, a v24 field with a natural default): its result booked the
/// camp's might, the adaptation, the fame and the last raid, so the raid's own end and its homecoming do not book them again.
/// </param>
/// <param name="Assault">
/// What the commander of its assault decided (iteration 2, Б4, a v24 field with a natural default); null before its first look and for a
/// party that storms no fortification.
/// </param>
/// <param name="ApproachTile">
/// Concept rework step 3b (VIS-25, a v105 field with a natural default): where a raid on the player's town appears on the map and leaves it — a
/// tile of the way it came, <see cref="Content.RaidBalanceDef.ApproachTiles"/> further out than <paramref name="EntryTile"/>, chosen when it is
/// decided; -1: at the entry tile (the console's test raid, the Horde, the player's own raids).
/// </param>
/// <param name="Tier">
/// Concept rework step 3b, wave 3б.7 (A2-26, a v105 field with a natural default): the step of the ladder of threats a raid the camps decided is on
/// (<see cref="Raids.RaidTiers"/>, from 1 in the order of <c>raids.json tiers</c>); 0: not on the ladder (a retaliation, the Horde, the console's
/// raids, the player's own).
/// </param>
/// <param name="Seized">
/// Concept rework step 3b, wave 3б.11 (A2-19, a v105 field with a natural default): how many residents the raid seized on the map, the ones taken back
/// by killing their carrier too (<see cref="Raids.AbductionRules"/>: it seizes no more than <see cref="Content.AbductionDef.AbductPerRaid"/>).
/// </param>
/// <param name="Train">
/// Concept rework step 4, wave 4.10 (A3-19, a v105 field with a natural default): the wagon train of the player's campaign (<see cref="Raids.WagonRules"/>);
/// null without one (a campaign called without a size, every party of a faction). <paramref name="Wagon"/> stays unused.
/// </param>
/// <param name="Siege">
/// Concept rework step 4, wave 4.11 (A3-05, a v105 field with a natural default): the days of the siege of the player's campaign
/// (<see cref="Raids.SiegeDayRules"/>), from its first order of a day on; null without one.
/// </param>
public sealed record PartyRecord(
    int Id,
    byte Faction,
    PartyKind Kind,
    int Source,
    int Target,
    int Points,
    IReadOnlyList<PartyUnitCount> Composition,
    PartyState State,
    long DecisionTick,
    long DepartTick,
    long ArriveTick,
    long WarnTick,
    int EntryTile,
    int InitialCount,
    long ReturnTick,
    RaidHabit Habit = RaidHabit.None,
    int AssaultTile = -1,
    int SoldiersLost = 0,
    int ResidentsLost = 0,
    int GoldTaken = 0,
    int StacksTaken = 0,
    IReadOnlyList<PartyUnitCount>? Fallen = null,
    CampaignPhase Phase = CampaignPhase.None,
    long PhaseTick = FactionTable.Never,
    int CampTile = -1,
    IReadOnlyList<CaravanGoods>? Supplies = null,
    EntityId Wagon = default,
    CampaignOutcome Outcome = CampaignOutcome.None,
    int FoodTaken = 0,
    int Slain = 0,
    bool AutoRetreatOff = false,
    long HungryTick = FactionTable.Never,
    bool Booked = false,
    AssaultRecord? Assault = null,
    int ApproachTile = -1,
    int Tier = 0,
    int Seized = 0,
    Raids.WagonTrain? Train = null,
    Raids.SiegeDays? Siege = null,
    Raids.SiegePlatform? Platform = null,
    Raids.CampaignPlan? Plan = null) : IStateHashable
{
    /// <summary>The campaign's supplies, never null.</summary>
    public IReadOnlyList<CaravanGoods> SupplyList => Supplies ?? [];

    /// <summary>True while the record is the player's campaign (wave 5b-2), not a raid of slice C6 or a faction's.</summary>
    public bool IsCampaign => Kind == PartyKind.Player && Phase != CampaignPhase.None;

    /// <summary>True when the campaign's fields of wave 5b-2 have their defaults (they are written and hashed only otherwise).</summary>
    internal bool HasCampaignDefaults => Outcome == CampaignOutcome.None && FoodTaken == 0 && Slain == 0 && !AutoRetreatOff
        && HungryTick == FactionTable.Never;

    /// <summary>Writes the campaign's fields of wave 5b-2 in declaration order (the outcome as one byte).</summary>
    internal void WriteCampaign(StateWriter writer)
    {
        writer.WriteByte((byte)Outcome);
        writer.WriteInt32(FoodTaken);
        writer.WriteInt32(Slain);
        writer.WriteBool(AutoRetreatOff);
        writer.WriteInt64(HungryTick);
    }

    /// <summary>The fighters killed on the map, never null.</summary>
    public IReadOnlyList<PartyUnitCount> FallenList => Fallen ?? [];

    /// <summary>True when the fields of format v23 have their defaults.</summary>
    internal bool HasV23Defaults => Habit == RaidHabit.None && AssaultTile == -1 && SoldiersLost == 0 && ResidentsLost == 0 && GoldTaken == 0
        && StacksTaken == 0 && FallenList.Count == 0 && Phase == CampaignPhase.None && PhaseTick == FactionTable.Never && CampTile == -1 && SupplyList.Count == 0 && Wagon == EntityId.None;

    /// <summary>Writes the fields of format v23 in declaration order (enums as one byte, the supplies with their count first).</summary>
    internal void WriteV23(StateWriter writer)
    {
        writer.WriteByte((byte)Habit);
        writer.WriteInt32(AssaultTile);
        writer.WriteInt32(SoldiersLost);
        writer.WriteInt32(ResidentsLost);
        writer.WriteInt32(GoldTaken);
        writer.WriteInt32(StacksTaken);
        writer.WriteInt32(FallenList.Count);
        foreach (PartyUnitCount fallen in FallenList)
        {
            fallen.WriteState(writer);
        }

        writer.WriteByte((byte)Phase);
        writer.WriteInt64(PhaseTick);
        writer.WriteInt32(CampTile);
        writer.WriteInt32(SupplyList.Count);
        foreach (CaravanGoods supply in SupplyList)
        {
            supply.WriteState(writer);
        }

        Wagon.WriteState(writer);
    }

    /// <summary>Writes the fields before format v23 in declaration order, enums as one byte, the composition with its count first (the v23 ones: <see cref="WriteV23"/>).</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Id);
        writer.WriteByte(Faction);
        writer.WriteByte((byte)Kind);
        writer.WriteInt32(Source);
        writer.WriteInt32(Target);
        writer.WriteInt32(Points);
        writer.WriteInt32(Composition.Count);
        foreach (PartyUnitCount entry in Composition)
        {
            entry.WriteState(writer);
        }

        writer.WriteByte((byte)State);
        writer.WriteInt64(DecisionTick);
        writer.WriteInt64(DepartTick);
        writer.WriteInt64(ArriveTick);
        writer.WriteInt64(WarnTick);
        writer.WriteInt32(EntryTile);
        writer.WriteInt32(InitialCount);
        writer.WriteInt64(ReturnTick);
    }

    /// <inheritdoc />
    public bool Equals(PartyRecord? other) =>
        other is not null && Id == other.Id && Faction == other.Faction && Kind == other.Kind && Source == other.Source && Target == other.Target
        && Points == other.Points && Composition.SequenceEqual(other.Composition) && State == other.State && DecisionTick == other.DecisionTick
        && DepartTick == other.DepartTick && ArriveTick == other.ArriveTick && WarnTick == other.WarnTick && EntryTile == other.EntryTile
        && InitialCount == other.InitialCount && ReturnTick == other.ReturnTick && Habit == other.Habit && AssaultTile == other.AssaultTile
        && SoldiersLost == other.SoldiersLost && ResidentsLost == other.ResidentsLost && GoldTaken == other.GoldTaken && StacksTaken == other.StacksTaken
        && FallenList.SequenceEqual(other.FallenList) && Phase == other.Phase
        && PhaseTick == other.PhaseTick && CampTile == other.CampTile && SupplyList.SequenceEqual(other.SupplyList) && Wagon == other.Wagon
        && Outcome == other.Outcome && FoodTaken == other.FoodTaken && Slain == other.Slain
        && AutoRetreatOff == other.AutoRetreatOff && HungryTick == other.HungryTick && Booked == other.Booked
        && Equals(Assault, other.Assault) && ApproachTile == other.ApproachTile && Tier == other.Tier && Seized == other.Seized
        && Equals(Train, other.Train) && Equals(Siege, other.Siege) && Equals(Platform, other.Platform) && Equals(Plan, other.Plan);

    /// <inheritdoc />
    public override int GetHashCode() => (((Id * 31) + Faction) * 31) + (int)State;
}

/// <summary>
/// A captive (format v23, frame K-2; wave 6 «пленные», К18: never a resident). Wave 6 takes them from a repelled raid, held by the
/// player, and lets them go (<see cref="Raids.CaptiveRules"/>); no rule makes an AI faction hold one.
/// </summary>
/// <param name="Id">Captive number, from <see cref="FactionTable.FirstCaptiveId"/>.</param>
/// <param name="Holder">The faction that holds the captive (0: the player).</param>
/// <param name="Origin">The faction the captive belongs to.</param>
/// <param name="Settlement">Where the captive is held (1: the player's settlement).</param>
/// <param name="Unit">The captive's unit (<see cref="UnitDef"/>).</param>
/// <param name="TakenTick">Tick the captive was taken.</param>
/// <param name="Source">Step 3b, wave 3б.6 (A2-20): the camp the captive's raid came from (0: unknown, a captive taken before).</param>
/// <param name="Way">Step 3b, wave 3б.6: how the captive was asked (<see cref="Raids.InterrogationWay.None"/>: not yet; one captive, one interrogation).</param>
/// <param name="AnswerTick">
/// Step 3b, wave 3б.6: the tick the captive answers while it was asked and has not answered yet; <see cref="FactionTable.Never"/> otherwise (not
/// asked, or answered).
/// </param>
/// <param name="Resident">
/// Step 3b, wave 3б.11 (A2-19): the player's resident an AI faction carried off (<see cref="Raids.AbductionRules"/>; <see cref="EntityId.None"/>: a captive
/// raider). Such a record is held by the raid's faction (<paramref name="Holder"/>) at the raid's source (<paramref name="Settlement"/>, a camp or a stand)
/// and belongs to the player (<paramref name="Origin"/>); the resident stays an entity of the world, off the map.
/// </param>
/// <param name="Carrier">Wave 3б.11: the raider carrying the resident off on the map; <see cref="EntityId.None"/> once he is off the map.</param>
/// <param name="Party">Wave 3б.11: the raid that carried the resident off (0 for a captive raider).</param>
public readonly record struct CaptiveRecord(int Id, byte Holder, byte Origin, int Settlement, DefId Unit, long TakenTick, int Source = 0,
    Raids.InterrogationWay Way = Raids.InterrogationWay.None, long AnswerTick = FactionTable.Never, EntityId Resident = default, EntityId Carrier = default,
    int Party = 0) : IStateHashable
{
    /// <summary>True when the fields of wave 3б.6 hold their defaults (no source, never asked): such a captive hashes as before.</summary>
    public bool HasTalkDefaults => Source == 0 && Way == Raids.InterrogationWay.None && AnswerTick == FactionTable.Never;

    /// <summary>Step 3b, wave 3б.11: true for a resident of the player carried off by a raid (<see cref="Resident"/> set).</summary>
    public bool IsAbducted => Resident != EntityId.None;

    /// <summary>Wave 3б.11: writes the resident, the carrier and the raid (under <see cref="FactionTableAbducted.HashMarker"/>).</summary>
    public void WriteAbducted(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Resident.WriteState(writer);
        Carrier.WriteState(writer);
        writer.WriteInt32(Party);
    }

    /// <summary>True while the captive was asked and its answer is still to come.</summary>
    public bool Answering => Way != Raids.InterrogationWay.None && AnswerTick != FactionTable.Never;

    /// <summary>Writes the fields of format v23 in declaration order (the fields of wave 3б.6 go under <see cref="FactionTableCaptiveTalk.HashMarker"/>).</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Id);
        writer.WriteByte(Holder);
        writer.WriteByte(Origin);
        writer.WriteInt32(Settlement);
        writer.WriteInt32(Unit.Value);
        writer.WriteInt64(TakenTick);
    }

    /// <summary>Writes the fields of wave 3б.6: the source, the way as one byte and the answer's tick.</summary>
    public void WriteTalk(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Source);
        writer.WriteByte((byte)Way);
        writer.WriteInt64(AnswerTick);
    }
}

/// <summary>
/// Saved form of the <see cref="FactionTable"/> (ADR 0014 a, format v10). <see cref="FactionTable.Empty"/> is the table
/// of a new game before the factions are set up and of every save from before v10.
/// </summary>
/// <param name="GraceUntilTick">End of the grace period; <see cref="FactionTable.NotSetUp"/> while the table is not set up.</param>
/// <param name="States">One per AI faction that has one, in faction order.</param>
/// <param name="Relations">Pairs in (a, b) order.</param>
/// <param name="Settlements">Faction settlements in number order.</param>
/// <param name="Parties">Parties in number order.</param>
/// <param name="NextPartyId">Number of the next party.</param>
/// <param name="Caravans">Caravans in number order (M5 slice C2, format v18; empty before).</param>
/// <param name="NextCaravanId">Number of the next caravan.</param>
/// <param name="NextCaravanTick">Tick the next caravan sets out; <see cref="FactionTable.Never"/>: on the first caravan day of the trade data.</param>
/// <param name="TradeBonusDay">Game day of <paramref name="TradeBonusCount"/>; <see cref="FactionTable.Never"/> before the first deal.</param>
/// <param name="TradeBonusCount">Deals that moved the relation on <paramref name="TradeBonusDay"/>.</param>
/// <param name="Travel">The player's travelling party, or null (M5 slice C5, format v21; null before).</param>
/// <param name="Captives">The captives in number order (format v23, frame K-2; empty before; wave 6 fills it).</param>
/// <param name="NextCaptiveId">Number of the next captive (format v23).</param>
/// <param name="LastRaid">
/// The last raid on the player that ended on the map (iteration 2 И4; format v24 without a bump: null before and in a game in which none
/// ended).
/// </param>
public sealed record FactionTableState(
    long GraceUntilTick,
    IReadOnlyList<FactionState> States,
    IReadOnlyList<RelationPair> Relations,
    IReadOnlyList<SettlementRecord> Settlements,
    IReadOnlyList<PartyRecord> Parties,
    int NextPartyId,
    IReadOnlyList<CaravanRecord>? Caravans = null,
    int NextCaravanId = FactionTable.FirstCaravanId,
    long NextCaravanTick = FactionTable.Never,
    long TradeBonusDay = FactionTable.Never,
    int TradeBonusCount = 0,
    Travel.TravelRecord? Travel = null,
    IReadOnlyList<CaptiveRecord>? Captives = null,
    int NextCaptiveId = FactionTable.FirstCaptiveId,
    LastRaidRecord? LastRaid = null)
{
    /// <summary>The caravans, never null.</summary>
    internal IReadOnlyList<CaravanRecord> CaravanList => Caravans ?? [];

    /// <summary>The captives, never null.</summary>
    internal IReadOnlyList<CaptiveRecord> CaptiveList => Captives ?? [];

    /// <inheritdoc />
    public bool Equals(FactionTableState? other) =>
        other is not null && GraceUntilTick == other.GraceUntilTick && NextPartyId == other.NextPartyId && States.SequenceEqual(other.States)
        && Relations.SequenceEqual(other.Relations) && Settlements.SequenceEqual(other.Settlements) && Parties.SequenceEqual(other.Parties)
        && CaravanList.SequenceEqual(other.CaravanList) && NextCaravanId == other.NextCaravanId && NextCaravanTick == other.NextCaravanTick
        && TradeBonusDay == other.TradeBonusDay && TradeBonusCount == other.TradeBonusCount
        && Equals(Travel, other.Travel) && CaptiveList.SequenceEqual(other.CaptiveList)
        && NextCaptiveId == other.NextCaptiveId && Equals(LastRaid, other.LastRaid);

    /// <inheritdoc />
    public override int GetHashCode() => (((NextPartyId * 31) + Settlements.Count) * 31) + Parties.Count;
}

/// <summary>
/// The factions' table (ADR 0014 a, hash subsystem <see cref="Sim.Simulation.FactionsHashName"/>): grace period, raid
/// state per AI faction, relations, faction settlements and parties. Saved whole (format v10). The rules that fill and
/// run it are <see cref="FactionRules"/> (slice C1) and the raid rules (C3, C6); this class only holds the data.
/// </summary>
public sealed class FactionTable : IStateHashable
{
    /// <summary><see cref="GraceUntilTick"/> of a table that is not set up yet (new game in C0, saves from before v10).</summary>
    public const long NotSetUp = -1;

    /// <summary><see cref="FactionState.CycleThreshold"/> before the cycle's threshold is rolled.</summary>
    public const int NoThreshold = -1;

    /// <summary>A tick that has not happened.</summary>
    public const long Never = -1;

    /// <summary>Number of the first faction settlement (1 is the player's).</summary>
    public const int FirstSettlementId = 2;

    /// <summary>Number of the first party.</summary>
    public const int FirstPartyId = 1;

    /// <summary>Number of the first caravan.</summary>
    public const int FirstCaravanId = 1;

    /// <summary>Number of the first captive (format v23).</summary>
    public const int FirstCaptiveId = 1;

    internal readonly List<FactionState> StatesList = [];
    internal readonly List<RelationPair> RelationsList = [];
    internal readonly List<SettlementRecord> SettlementsList = [];
    internal readonly List<PartyRecord> PartiesList = [];
    internal readonly List<CaravanRecord> CaravansList = [];
    internal readonly List<CaptiveRecord> CaptivesList = [];

    /// <summary>The table of a new game before the factions are set up, and of every save from before format v10.</summary>
    public static FactionTableState Empty { get; } = new(NotSetUp, [], [], [], [], FirstPartyId);

    /// <summary>End of the grace period (no raids before it); <see cref="NotSetUp"/> while the table is not set up.</summary>
    public long GraceUntilTick { get; internal set; } = NotSetUp;

    /// <summary>True once the factions are set up (<see cref="GraceUntilTick"/> is not <see cref="NotSetUp"/>).</summary>
    public bool IsSetUp => GraceUntilTick != NotSetUp;

    /// <summary>Raid state per AI faction, in faction order.</summary>
    public IReadOnlyList<FactionState> States => StatesList;

    /// <summary>Relation modifiers per pair of factions, in (a, b) order.</summary>
    public IReadOnlyList<RelationPair> Relations => RelationsList;

    /// <summary>Faction settlements in number order (from <see cref="FirstSettlementId"/>).</summary>
    public IReadOnlyList<SettlementRecord> Settlements => SettlementsList;

    /// <summary>Parties in number order.</summary>
    public IReadOnlyList<PartyRecord> Parties => PartiesList;

    /// <summary>Number the next party gets.</summary>
    public int NextPartyId { get; internal set; } = FirstPartyId;

    /// <summary>Caravans in number order (M5 slice C2; at most one at a time today, <see cref="CaravanRules"/>).</summary>
    public IReadOnlyList<CaravanRecord> Caravans => CaravansList;

    /// <summary>Number the next caravan gets.</summary>
    public int NextCaravanId { get; internal set; } = FirstCaravanId;

    /// <summary>Tick the next caravan sets out; <see cref="Never"/> until the first one: then the first caravan day of the trade data counts.</summary>
    public long NextCaravanTick { get; internal set; } = Never;

    /// <summary>Game day the deals of <see cref="TradeBonusCount"/> were made; <see cref="Never"/> before the first.</summary>
    public long TradeBonusDay { get; internal set; } = Never;

    /// <summary>Deals that moved the relation on <see cref="TradeBonusDay"/> (at most <see cref="TradeBalanceDef.BonusesPerDay"/>).</summary>
    public int TradeBonusCount { get; internal set; }

    /// <summary>
    /// The player's travelling party across the world map (M5 slice C5, <see cref="Travel.TravelRules"/>), or null when nobody
    /// travels.
    /// </summary>
    public Travel.TravelRecord? Travel { get; internal set; }

    /// <summary>The captives in number order (format v23, frame K-2; wave 6 takes them from repelled raids, <see cref="Raids.CaptiveRules"/>).</summary>
    public IReadOnlyList<CaptiveRecord> Captives => CaptivesList;

    /// <summary>Number the next captive gets (format v23).</summary>
    public int NextCaptiveId { get; internal set; } = FirstCaptiveId;

    /// <summary>
    /// The last raid on the player that ended on the map, or null before the first (iteration 2 И4, <see cref="Raids.RaidTactics"/> writes it):
    /// the source camp a retaliation aims at.
    /// </summary>
    public LastRaidRecord? LastRaid { get; internal set; }

    /// <summary>
    /// What each faction knows of the others' settlements (iteration 2, Б10, <see cref="Raids.Intel"/>); saved as its own block
    /// (<see cref="Raids.IntelState.Write"/>), not in <see cref="CaptureState"/>.
    /// </summary>
    public Raids.IntelState Intel { get; } = new();

    /// <summary>
    /// The growth and technologies of the settlements that grow by points (wave 4a, Г6, Б16, <see cref="Factions.CampGrowth"/>); saved as its
    /// own block (<see cref="CampGrowthState.Write"/>), not in <see cref="CaptureState"/>.
    /// </summary>
    public CampGrowthState CampGrowth { get; } = new();

    /// <summary>
    /// The Great Horde (wave 4b, Г7, <see cref="HordeRules"/>); saved as its own block (<see cref="HordeState.Write"/>), not in
    /// <see cref="CaptureState"/>.
    /// </summary>
    public HordeState Horde { get; } = new();

    /// <summary>
    /// The raids' trails on the world map (concept rework step 3b, A2-01, <see cref="Raids.TrailRules"/>); saved as its own block
    /// (<see cref="Raids.RaidTrails.Write"/>), not in <see cref="CaptureState"/>.
    /// </summary>
    public Raids.RaidTrails Trails { get; } = new();

    /// <summary>
    /// The camps' war paths (concept rework step 3b, WLD-11, <see cref="Raids.WarPathRules"/>); saved as its own block
    /// (<see cref="Raids.WarPaths.Write"/>), not in <see cref="CaptureState"/>.
    /// </summary>
    public Raids.WarPaths WarPaths { get; } = new();

    /// <summary>
    /// The loads the raids carried off and their camps hold (concept rework step 3b, wave 3б.13, A2-18, <see cref="Raids.LootRules"/>); saved as its own
    /// block (<see cref="Raids.LootHeld.Write"/>), not in <see cref="CaptureState"/>.
    /// </summary>
    public Raids.LootHeld LootHeld { get; } = new();

    /// <summary>
    /// The steps of the player's readiness for war already told (concept rework step 4, wave 4.4, A3-01, <see cref="Raids.WarReadiness"/>); saved as its own
    /// block (<see cref="Raids.WarReadinessState.Write"/>), not in <see cref="CaptureState"/>.
    /// </summary>
    public Raids.WarReadinessState Readiness { get; } = new();

    /// <summary>
    /// The halls of the strongholds' chiefs (concept rework step 4, wave 4.14, A3-33, <see cref="ChiefHallRules"/>); saved as its own block
    /// (<see cref="ChiefHallState.Write"/>), not in <see cref="CaptureState"/>.
    /// </summary>
    public ChiefHallState ChiefHalls { get; } = new();

    /// <summary>Snapshot for saving.</summary>
    public FactionTableState CaptureState() =>
        new(GraceUntilTick, StatesList.ToArray(), RelationsList.ToArray(), SettlementsList.ToArray(), PartiesList.ToArray(), NextPartyId,
            CaravansList.ToArray(), NextCaravanId, NextCaravanTick, TradeBonusDay, TradeBonusCount, Travel, CaptivesList.ToArray(), NextCaptiveId, LastRaid);

    /// <summary>Replaces the whole table with <paramref name="state"/> (checked by the caller).</summary>
    internal void Load(FactionTableState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        GraceUntilTick = state.GraceUntilTick;
        NextPartyId = state.NextPartyId;
        StatesList.Clear();
        StatesList.AddRange(state.States);
        RelationsList.Clear();
        RelationsList.AddRange(state.Relations);
        SettlementsList.Clear();
        SettlementsList.AddRange(state.Settlements);
        PartiesList.Clear();
        PartiesList.AddRange(state.Parties);
        CaravansList.Clear();
        CaravansList.AddRange(state.CaravanList);
        NextCaravanId = state.NextCaravanId;
        NextCaravanTick = state.NextCaravanTick;
        TradeBonusDay = state.TradeBonusDay;
        TradeBonusCount = state.TradeBonusCount;
        Travel = state.Travel;
        CaptivesList.Clear();
        CaptivesList.AddRange(state.CaptiveList);
        NextCaptiveId = state.NextCaptiveId;
        LastRaid = state.LastRaid;
    }

    /// <summary>
    /// Writes the grace tick, the next party number, then each list with its count first; then (format v18) the next caravan's
    /// number and tick, the trade bonus day and count, and the caravans; then (format v21) whether the player's party travels and, if so, its record; then, only when
    /// a field of format v23 differs from its default (wave 2, frame K-2), <see cref="FactionTableV23.HashMarker"/>, the v23
    /// fields of every faction state, settlement and party in their order, the captives with their count first and the next
    /// captive's number; then, only while a campaign uses them, <see cref="FactionTableCampaign.HashMarker"/> and the campaign's fields of
    /// every party; then, only while a settlement's subjugation fields differ from their defaults (wave 6),
    /// <see cref="FactionTableSubjugation.HashMarker"/> and those fields of every settlement; then, only once a raid on the player
    /// has ended (iteration 2 И4), <see cref="FactionTableLastRaid.HashMarker"/> and the last raid. A game that never used them keeps the
    /// hash of the formats before.
    /// </summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt64(GraceUntilTick);
        writer.WriteInt32(NextPartyId);
        WriteList(writer, StatesList);
        WriteList(writer, RelationsList);
        WriteList(writer, SettlementsList);
        WriteList(writer, PartiesList);
        writer.WriteInt32(NextCaravanId);
        writer.WriteInt64(NextCaravanTick);
        writer.WriteInt64(TradeBonusDay);
        writer.WriteInt32(TradeBonusCount);
        WriteList(writer, CaravansList);
        writer.WriteBool(Travel is not null);
        Travel?.WriteState(writer);
        if (HasV23State())
        {
            writer.WriteInt32(FactionTableV23.HashMarker);
            StatesList.ForEach(s => s.WriteV23(writer));
            SettlementsList.ForEach(s => s.WriteV23(writer));
            PartiesList.ForEach(p => p.WriteV23(writer));
            WriteList(writer, CaptivesList);
            writer.WriteInt32(NextCaptiveId);
        }

        // Wave 5b-2: the campaign's fields, only while a campaign uses them (a game without one hashes as before).
        if (PartiesList.Exists(p => !p.HasCampaignDefaults))
        {
            writer.WriteInt32(FactionTableCampaign.HashMarker);
            PartiesList.ForEach(p => p.WriteCampaign(writer));
        }

        // Wave 6: the subjugation's fields, only while a camp is subjugated or was paying (a game without one hashes as before).
        if (SettlementsList.Exists(s => !s.HasSubjugationDefaults))
        {
            writer.WriteInt32(FactionTableSubjugation.HashMarker);
            SettlementsList.ForEach(s => s.WriteSubjugation(writer));
        }

        // Iteration 2 И4: the last raid, only once one has ended (a game without one hashes as before).
        if (LastRaid is not null)
        {
            writer.WriteInt32(FactionTableLastRaid.HashMarker);
            LastRaid.WriteState(writer);
        }

        // Step 3b (A2-01): the raids' trails, only once one was laid (a game without one hashes as before).
        Trails.WriteState(writer);

        // Step 3b (WLD-11, VIS-25): the camps' war paths, only once one exists, and the parties' approach tiles, only while one has one.
        WarPaths.WriteState(writer);
        if (PartiesList.Exists(p => p.ApproachTile >= 0))
        {
            writer.WriteInt32(FactionTableApproach.HashMarker);
            PartiesList.ForEach(p => writer.WriteInt32(p.ApproachTile));
        }

        // Step 3b, wave 3б.7 (A2-26): the parties' steps of the ladder, only while one is on it (a game without hashes as before).
        if (PartiesList.Exists(p => p.Tier != 0))
        {
            writer.WriteInt32(FactionTableTier.HashMarker);
            PartiesList.ForEach(p => writer.WriteInt32(p.Tier));
        }

        // Step 3b, wave 3б.8 (A2-17): the settlements' kinds, only while a stand is in the table (a game without one hashes as before).
        if (SettlementsList.Exists(s => !s.HasStandDefaults))
        {
            writer.WriteInt32(FactionTableStand.HashMarker);
            SettlementsList.ForEach(s => s.WriteStand(writer));
        }

        // Step 3b, wave 3б.6 (A2-20): the captives' source and interrogation, only while a captive has one (a game without hashes as before).
        if (CaptivesList.Exists(c => !c.HasTalkDefaults))
        {
            writer.WriteInt32(FactionTableCaptiveTalk.HashMarker);
            CaptivesList.ForEach(c => c.WriteTalk(writer));
        }

        // Step 3b, wave 3б.11 (A2-19): the residents carried off, only while one is (a game without hashes as before).
        if (CaptivesList.Exists(c => c.IsAbducted))
        {
            writer.WriteInt32(FactionTableAbducted.HashMarker);
            CaptivesList.ForEach(c => c.WriteAbducted(writer));
        }

        // Step 3b, wave 3б.11 (A2-19): how many residents each raid seized, only while one did.
        if (PartiesList.Exists(p => p.Seized != 0))
        {
            writer.WriteInt32(FactionTableSeized.HashMarker);
            PartiesList.ForEach(p => writer.WriteInt32(p.Seized));
        }

        // Step 3b, wave 3б.13 (A2-18): the loads the raids carried off, only while one is held (a game without hashes as before).
        LootHeld.WriteState(writer);

        // Iteration 2 (Б21): the raids whose end a battle theatre booked, only while one is (a game without theatres hashes as before).
        if (PartiesList.Exists(p => p.Booked))
        {
            writer.WriteInt32(FactionTableBooked.HashMarker);
            PartiesList.ForEach(p => writer.WriteBool(p.Booked));
        }

        // Iteration 2 (Б4): the commanders' decisions, only while a party has one (a game without an assault on walls hashes as before).
        if (PartiesList.Exists(p => p.Assault is not null))
        {
            writer.WriteInt32(FactionTableAssault.HashMarker);
            foreach (PartyRecord party in PartiesList)
            {
                writer.WriteBool(party.Assault is not null);
                party.Assault?.WriteState(writer);
            }
        }

        // Iteration 2 (Б10): the intel, only once it exists (a game without it hashes as before). Step 4, wave 4.13 (A3-21): the unheld tribute
        // (marker −391) is gone with the hold — a taken camp pays in full.
        Intel.WriteState(writer);
        CampGrowth.WriteState(writer); // wave 4a (Г6, Б16): only once a settlement grows by points
        Horde.WriteState(writer); // wave 4b (Г7): only once a Horde was declared
        Readiness.WriteState(writer); // step 4, wave 4.4 (A3-01): only once a step of the readiness was told
        ChiefHalls.WriteState(writer); // step 4, wave 4.14 (A3-33): only once something happened in a chief's hall

        // Step 4, wave 4.10 (A3-19): the campaign's wagon train, only while a party has one (a game without hashes as before).
        if (PartiesList.Exists(p => p.Train is not null))
        {
            writer.WriteInt32(Raids.WagonTrain.HashMarker);
            foreach (PartyRecord party in PartiesList)
            {
                writer.WriteBool(party.Train is not null);
                party.Train?.WriteState(writer);
            }
        }

        // Step 4, wave 4.11 (A3-05): the campaign's days of the siege, only while a party has them (a game without hashes as before).
        if (PartiesList.Exists(p => p.Siege is not null))
        {
            writer.WriteInt32(Raids.SiegeDays.HashMarker);
            foreach (PartyRecord party in PartiesList)
            {
                writer.WriteBool(party.Siege is not null);
                party.Siege?.WriteState(writer);
            }
        }

        // Step 4, wave 4.12 (A3-09): the campaign's siege platform, only while a party has one (a game without hashes as before).
        if (PartiesList.Exists(p => p.Platform is not null))
        {
            writer.WriteInt32(Raids.SiegePlatform.HashMarker);
            foreach (PartyRecord party in PartiesList)
            {
                writer.WriteBool(party.Platform is not null);
                party.Platform?.WriteState(writer);
            }
        }

        // Step 4, wave 4.15 (A3-04): the campaign's stages, only while a party has them (a game without hashes as before).
        if (PartiesList.Exists(p => p.Plan is not null))
        {
            writer.WriteInt32(Raids.CampaignPlan.HashMarker);
            foreach (PartyRecord party in PartiesList)
            {
                writer.WriteBool(party.Plan is not null);
                party.Plan?.WriteState(writer);
            }
        }
    }

    // True when a field of format v23 differs from its default.
    private bool HasV23State() =>
        CaptivesList.Count > 0 || NextCaptiveId != FirstCaptiveId || StatesList.Exists(s => !s.HasV23Defaults)
        || SettlementsList.Exists(s => !s.HasV23Defaults) || PartiesList.Exists(p => !p.HasV23Defaults);

    /// <summary>
    /// Checks <paramref name="state"/> against the content and a map of <paramref name="mapSize"/>² tiles; the first
    /// problem, or null when it is consistent.
    /// </summary>
    internal static string? Check(FactionTableState state, ContentCatalog content, int mapSize)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(content);
        if (state.GraceUntilTick < NotSetUp || state.NextPartyId < FirstPartyId)
        {
            return $"grace tick {state.GraceUntilTick} or next party {state.NextPartyId} is out of range";
        }

        int previous = 0;
        foreach (FactionState s in state.States)
        {
            if (!FactionIds.IsAi(content, s.Faction) || s.Faction <= previous || s.Anger < 0 || s.CycleThreshold < NoThreshold
                || s.AdaptPermille < 1 || s.AdaptPermille > 10_000)
            {
                return $"faction state {s} is invalid or out of order";
            }

            previous = s.Faction;
        }

        (int A, int B) previousPair = (-1, -1);
        foreach (RelationPair pair in state.Relations)
        {
            if (pair is null || !FactionIds.IsValid(content, pair.A) || !FactionIds.IsValid(content, pair.B) || pair.A >= pair.B
                || ((int)pair.A, (int)pair.B).CompareTo(previousPair) <= 0 || pair.Modifiers.Count > content.Factions.MaxModifiersPerPair)
            {
                return $"relation pair {pair?.A}-{pair?.B} is invalid, out of order or has too many modifiers";
            }

            previousPair = (pair.A, pair.B);
            long created = long.MinValue;
            foreach (RelationModifier modifier in pair.Modifiers)
            {
                if (modifier.Reason.Value < 1 || modifier.Reason.Value > content.Count || content.Get(modifier.Reason) is not RelationModifierDef
                    || modifier.CreatedTick < created)
                {
                    return $"relation modifier {modifier} of {pair.A}-{pair.B} is invalid or out of order";
                }

                created = modifier.CreatedTick;
            }
        }

        int previousId = FirstSettlementId - 1;
        foreach (SettlementRecord s in state.Settlements)
        {
            bool ok = s.Id > previousId && FactionIds.IsAi(content, s.Faction) && s.X >= 0 && s.Y >= 0 && s.X < mapSize && s.Y < mapSize
                && s.Level >= 0 && s.Level < FactionIds.RaceOf(content, s.Faction).SettlementLevels.Count && s.Garrison >= 0 && s.Treasury >= 0
                && Enum.IsDefined(s.State) && Enum.IsDefined(s.AssaultMode) && s.StateUntilTick >= Never && s.PlunderEndTick >= Never
                && s.Might >= 0 && IsValidSubjugation(s) && IsValidStand(state, s);
            if (!ok)
            {
                return $"settlement {s} is invalid or out of order";
            }

            previousId = s.Id;
        }

        previousId = FirstPartyId - 1;
        foreach (PartyRecord p in state.Parties)
        {
            if (p is null || p.Id <= previousId || p.Id >= state.NextPartyId || !FactionIds.IsValid(content, p.Faction) || !Enum.IsDefined(p.Kind)
                || !Enum.IsDefined(p.State) || p.Points < 0 || p.InitialCount < 0 || p.EntryTile < -1 || p.EntryTile >= mapSize * mapSize
                || p.ApproachTile < -1 || p.ApproachTile >= (long)mapSize * mapSize || p.Tier < 0 || p.Tier > content.Raids.TierList.Count
                || p.Seized < 0 || (p.Seized > 0 && p.Kind == PartyKind.Player) || !IsValidTrain(p, content) || !IsValidSiege(p)
                || !IsValidPlatform(p, content, mapSize) || !IsValidPlan(p)
                || p.Composition.Any(c => c.Count <= 0 || c.Unit.Value < 1 || c.Unit.Value > content.Count || content.Get(c.Unit) is not UnitDef)
                || !IsValidV23(p, content, mapSize))
            {
                return $"party {p?.Id} is invalid or out of order";
            }

            previousId = p.Id;
        }

        return CheckCaravans(state, content, mapSize) ??CheckTravel(state, mapSize)
            ?? CheckCaptives(state, content) ?? CheckLastRaid(state, content, mapSize);
    }

    // The last raid (iteration 2 И4): of an AI faction, from a settlement of the table, onto a tile of the map, ended at a tick, a known
    // outcome, no negative fallen or fled.
    private static string? CheckLastRaid(FactionTableState state, ContentCatalog content, int mapSize)
    {
        if (state.LastRaid is not { } r)
        {
            return null;
        }

        bool ok = FactionIds.IsAi(content, r.Faction) && state.Settlements.Any(s => s.Id == r.Source) && r.EntryTile >= 0
            && r.EntryTile < (long)mapSize * mapSize && r.EndTick >= 0 && Enum.IsDefined(r.Outcome) && r.Fallen >= 0 && r.Fled >= 0;
        return ok ? null : $"last raid {r} is invalid";
    }

    // The kind of a settlement (step 3b, wave 3б.8): a camp has no owner and no leave tick; a stand belongs to a camp of its faction that comes
    // before it in the table, is never subjugated, and has a leave tick — but one the player took (wave 3б.9, destroyed), which has none.
    private static bool IsValidStand(FactionTableState state, SettlementRecord s) =>
        Enum.IsDefined(s.Kind) && (s.IsStand
            ? (s.LeaveTick >= 0 || (s.LeaveTick == Never && s.State == SettlementState.Destroyed)) && !s.IsSubjugated && state.Settlements.Any(c => c.Id == s.Owner && c.Id < s.Id && !c.IsStand && c.Faction == s.Faction)
            : s.Owner == 0 && s.LeaveTick == Never);

    // The subjugation of a settlement (wave 6): a tick or Never, the tribute not negative and only while subjugated; a subjugated one is
    // on the map (active) or off it (subjugated) and aims at nothing; the subjugated state only while subjugated.
    private static bool IsValidSubjugation(SettlementRecord s) =>
        s.SubjugatedSinceTick >= Never && s.TributePaid >= 0 && (s.IsSubjugated || s.TributePaid == 0)
        && (s.State == SettlementState.Subjugated ? s.IsSubjugated : !s.IsSubjugated || s.State == SettlementState.Active)
        && (!s.IsSubjugated || (s.AssaultMode == AssaultMode.None && s.PlunderEndTick == Never && s.StateUntilTick == Never));

    // Step 4, wave 4.10 (A3-19): a train only on the player's campaign, of a size the data has, nothing negative, no more wagons in the field camp
    // than it has, none before it set out.
    private static bool IsValidTrain(PartyRecord p, ContentCatalog content) =>
        p.Train is not { } t
        || (p.IsCampaign && content.Campaign.Wagon?.SizeOf((int)t.Size) is not null && t.Wagons >= 0 && t.Hp >= 0 && t.FoodDays >= 0 && t.SiegeStock >= 0
            && t.Nights >= 0 && t.Deserted >= 0 && t.Lost >= 0 && t.CartList.Count <= t.Wagons && (p.Phase != CampaignPhase.Muster || t.Wagons == 0)
            && t.CartList.Distinct().Count() == t.CartList.Count && t.CartList.All(c => c != EntityId.None));

    // Step 4, wave 4.11 (A3-05): a siege only on the player's campaign that set out, a known order, nothing negative, the morale in thousandths.
    private static bool IsValidSiege(PartyRecord p) =>
        p.Siege is not { } s
        || (p.IsCampaign && p.Phase != CampaignPhase.Muster && Enum.IsDefined(s.Order) && s.OrderDay >= 0 && s.Mine >= 0 && s.Morale >= 0 && s.Morale <= 1000
            && s.Garrison >= 0 && s.Starved >= 0 && s.Spotted >= 0 && s.Days >= 0);

    // Step 4, wave 4.12 (A3-09): a platform only on the player's campaign that set out; every work of an engine the platform builds, on the map, its
    // progress within its time (a finished one at it), a goal on the map or -1, bridges only on a finished one, none twice.
    private static bool IsValidPlatform(PartyRecord p, ContentCatalog content, int mapSize) =>
        p.Platform is not { } platform
        || (p.IsCampaign && p.Phase != CampaignPhase.Muster && platform.Ruined >= 0 && platform.Works.All(w => w is not null
            && w.Unit.Value >= 1 && w.Unit.Value <= content.Count && content.Siege.Platform?.EngineOf(content.Get(w.Unit).Id) is { } engine
            && w.Tile >= 0 && w.Tile < mapSize * mapSize && w.Progress >= 0 && w.Progress <= engine.BuildTicks && (!w.IsBuilt || w.Progress == engine.BuildTicks)
            && w.Goal >= -1 && w.Goal < mapSize * mapSize && (w.IsBuilt || w.BridgeList.Count == 0) && w.BridgeList.Distinct().Count() == w.BridgeList.Count
            && w.BridgeList.All(b => b != EntityId.None)));

    // Step 4, wave 4.15 (A3-04): a plan only on the player's campaign, a known stage, the stages met and missed apart and only of real stages, the fame
    // not negative.
    private static bool IsValidPlan(PartyRecord p)
    {
        const int Stages = (1 << (int)Raids.CampaignStage.Scouting) | (1 << (int)Raids.CampaignStage.Preparation) | (1 << (int)Raids.CampaignStage.Siege)
            | (1 << (int)Raids.CampaignStage.Storm) | (1 << (int)Raids.CampaignStage.Hall);
        return p.Plan is not { } plan
            || (p.IsCampaign && Enum.IsDefined(plan.Stage) && plan.Stage != Raids.CampaignStage.None && (plan.Met & plan.Missed) == 0
                && (plan.Met & ~Stages) == 0 && (plan.Missed & ~Stages) == 0 && plan.Glory >= 0);
    }

    // The fields of format v23 of a party: a known habit and phase, tiles on the map or -1, nothing negative, the supplies of
    // items in item order without an empty count.
    private static bool IsValidV23(PartyRecord p, ContentCatalog content, int mapSize)
    {
        int tiles = mapSize * mapSize;
        int previous = 0;
        foreach (CaravanGoods supply in p.SupplyList)
        {
            if (supply.Count <= 0 || supply.Item.Value <= previous || supply.Item.Value > content.Count || content.Get(supply.Item) is not ItemDef)
            {
                return false;
            }

            previous = supply.Item.Value;
        }

        return Enum.IsDefined(p.Habit) && Enum.IsDefined(p.Phase) && p.AssaultTile >= -1 && p.AssaultTile < tiles && p.CampTile >= -1 && p.CampTile < tiles
            && p.SoldiersLost >= 0 && p.ResidentsLost >= p.SoldiersLost && p.GoldTaken >= 0 && p.StacksTaken >= 0 && p.PhaseTick >= Never
            && p.FallenList.All(f => f.Count > 0 && f.Unit.Value >= 1 && f.Unit.Value <= content.Count && content.Get(f.Unit) is UnitDef)
            && p.FallenList.Zip(p.FallenList.Skip(1)).All(z => z.First.Unit.Value < z.Second.Unit.Value)
            && (p.Phase == CampaignPhase.None) == (p.PhaseTick == Never)
            && Enum.IsDefined(p.Outcome) && p.FoodTaken >= 0 && p.Slain >= 0 && p.HungryTick >= Never
            && (p.IsCampaign || p.HasCampaignDefaults);
    }

    // The captives (format v23): numbered below the next number in order, held by a valid faction (0: the player), of a valid
    // faction, of a unit, taken at a tick; wave 3б.6: a source of 0 or a number, a known way, an answer to come only once asked, after it was taken.
    private static string? CheckCaptives(FactionTableState state, ContentCatalog content)
    {
        if (state.NextCaptiveId < FirstCaptiveId)
        {
            return $"next captive {state.NextCaptiveId} is out of range";
        }

        int previous = FirstCaptiveId - 1;
        foreach (CaptiveRecord c in state.CaptiveList)
        {
            bool ok = c.Id > previous && c.Id < state.NextCaptiveId && FactionIds.IsValid(content, c.Holder) && FactionIds.IsValid(content, c.Origin)
                && c.Holder != c.Origin && c.Settlement >= Buildings.Building.PlayerSettlement && c.TakenTick >= 0 && c.Unit.Value >= 1
                && c.Unit.Value <= content.Count && content.Get(c.Unit) is UnitDef
                && c.Source >= 0 && Enum.IsDefined(c.Way) && (c.AnswerTick == Never || (c.Way != Raids.InterrogationWay.None && c.AnswerTick > c.TakenTick))
                && IsValidAbducted(state, c);
            if (!ok)
            {
                return $"captive {c.Id} is invalid or out of order";
            }

            previous = c.Id;
        }

        return null;
    }

    // A resident carried off (step 3b, wave 3б.11): the player's, held by an AI faction at a settlement of the table, never asked, by a raid's number;
    // a captive raider has no carrier and no raid. The entities themselves are checked against the world by AbductionRules.CheckOnLoad.
    private static bool IsValidAbducted(FactionTableState state, CaptiveRecord c) =>
        c.IsAbducted
            ? c.Origin == FactionIds.Player && c.Holder != FactionIds.Player && c.Source == 0 && c.Way == Raids.InterrogationWay.None && c.Party >= FirstPartyId
                && c.Party < state.NextPartyId && c.Resident.Index >= 0 && c.Resident.Generation > 0 && (c.Carrier == EntityId.None || c.Carrier.Generation > 0)
                && state.Settlements.Any(s => s.Id == c.Settlement && s.Faction == c.Holder)
            : c.Carrier == EntityId.None && c.Party == 0;

    // The travelling party (format v21): set out at a tick of its own, arrives later; tiles on the map; at least the hero, each
    // member once; a route from the start tile to the target tile. The members themselves are checked against the entities by
    // TravelRules.CheckMembers.
    private static string? CheckTravel(FactionTableState state, int mapSize)
    {
        if (state.Travel is not { } t)
        {
            return null;
        }

        int tiles = mapSize * mapSize;
        bool ok = t.Members is not null && t.Route is not null && t.StartTick >= 0 && t.ArriveTick > t.StartTick && t.StartTile >= 0 && t.StartTile < tiles
            && t.TargetTile >= 0 && t.TargetTile < tiles && t.Members.Count >= 1 && t.Members.Distinct().Count() == t.Members.Count
            && t.Route.Count >= 2 && t.Route[0] == t.StartTile && t.Route[^1] == t.TargetTile && t.Route.All(r => r >= 0 && r < tiles);
        return ok ? null : $"travel {t} is invalid";
    }

    // The caravans (format v18): numbered below the next number in order, of an AI faction, standing ones on a tile of the map
    // with a leave tick, coming ones on none.
    private static string? CheckCaravans(FactionTableState state, ContentCatalog content, int mapSize)
    {
        if (state.NextCaravanId < FirstCaravanId || state.NextCaravanTick < Never || state.TradeBonusDay < Never || state.TradeBonusCount < 0)
        {
            return $"next caravan {state.NextCaravanId} at {state.NextCaravanTick} or trade bonus {state.TradeBonusCount} on day {state.TradeBonusDay} is out of range";
        }

        int previousId = FirstCaravanId - 1;
        foreach (CaravanRecord c in state.CaravanList)
        {
            bool standing = c is { State: CaravanState.Standing };
            bool ok = c is not null && c.Id > previousId && c.Id < state.NextCaravanId && FactionIds.IsAi(content, c.Faction) && c.Source >= 0
                && Enum.IsDefined(c.State) && c.DepartTick >= 0 && c.ArriveTick >= c.DepartTick
                && (standing
                    ? c.Tile >= 0 && c.Tile < mapSize * mapSize && c.LeaveTick >= c.ArriveTick
                    : c.Tile == -1 && c.LeaveTick == Never);
            if (!ok)
            {
                return $"caravan {c?.Id} is invalid or out of order";
            }

            previousId = c!.Id;
        }

        return null;
    }

    private static void WriteList<T>(StateWriter writer, List<T> items)
        where T : IStateHashable
    {
        writer.WriteInt32(items.Count);
        foreach (T item in items)
        {
            item.WriteState(writer);
        }
    }
}
