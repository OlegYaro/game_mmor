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

/// <summary>What the player's assault on a faction settlement aims at (FR-WAR-09, 10). Append only.</summary>
public enum AssaultMode : byte
{
    /// <summary>No assault.</summary>
    None = 0,

    /// <summary>Take the loot once the garrison has fallen.</summary>
    Plunder = 1,

    /// <summary>Destroy the camp's hall.</summary>
    Destroy = 2,

    /// <summary>Hold the camp after the garrison has fallen, to subjugate it (wave 6).</summary>
    Subjugate = 3,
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

    /// <summary>Names of <see cref="AssaultMode"/>.</summary>
    public static IReadOnlyList<string> AssaultModes { get; } = ["none", "plunder", "destroy", "subjugate"];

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
/// <param name="TributePerDay">Gold the player pays the faction every day (wave 6, К16; frame K-2: always 0 today).</param>
/// <param name="TributeSinceTick">Tick the player began to pay the tribute; -1 while no tribute is paid (frame K-2).</param>
public readonly record struct FactionState(byte Faction, int Anger, int CycleThreshold, long CooldownUntilTick, long LastRaidEndTick,
    int AdaptPermille = FactionState.NoAdaptation, int TributePerDay = 0, long TributeSinceTick = FactionTable.Never) : IStateHashable
{
    /// <summary>The adaptation of a faction that has not raided: its raids at their full points.</summary>
    public const int NoAdaptation = 1000;

    /// <summary>The state of a faction that has not raided yet: no anger, no threshold, no cooldown, no adaptation, no tribute.</summary>
    public static FactionState Fresh(byte faction) => new(faction, 0, FactionTable.NoThreshold, 0, FactionTable.Never);

    /// <summary>True when the fields of format v23 have their defaults.</summary>
    internal bool HasV23Defaults => AdaptPermille == NoAdaptation && TributePerDay == 0 && TributeSinceTick == FactionTable.Never;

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
        writer.WriteInt32(TributePerDay);
        writer.WriteInt64(TributeSinceTick);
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
/// <param name="RazedUntilTick">
/// Its huts are razed until this tick (format v23, frame K-2, wave 5b-2 «разорение хижин»: the garrison regrows slower); -1
/// while they stand (always today: the campaign is switched off by the data).
/// </param>
/// <param name="SubjugatedSinceTick">
/// Tick the player subjugated it (wave 6, <see cref="Raids.SubjugationRules"/>; a field with a natural default, format v24 without a
/// bump); <see cref="FactionTable.Never"/> while it is free. A subjugated settlement is <see cref="SettlementState.Subjugated"/> off the
/// map and <see cref="SettlementState.Active"/> on it, as a plundered one keeps its <see cref="StateUntilTick"/> on the map.
/// </param>
/// <param name="TributePaid">Gold its tribute brought the player's treasury since it was subjugated (wave 6); 0 while it is free.</param>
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
    long RazedUntilTick = FactionTable.Never,
    long SubjugatedSinceTick = FactionTable.Never,
    int TributePaid = 0) : IStateHashable
{
    /// <summary>True when the fields of format v23 have their defaults.</summary>
    internal bool HasV23Defaults => Might == 0 && RazedUntilTick == FactionTable.Never;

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
        writer.WriteInt64(RazedUntilTick);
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
/// <param name="StacksTaken">Stacks its raiders carried off the map (format v23; the camp grows by them when the survivors are home).</param>
/// <param name="Fallen">Its fighters killed on the map, by unit in unit order (format v23; the trophies and the report read it); null reads as empty.</param>
/// <param name="Phase">The phase of the player's campaign (format v23, frame K-2, wave 5b-2); <see cref="CampaignPhase.None"/> today.</param>
/// <param name="PhaseTick">Tick the phase began; -1 without a campaign (frame K-2).</param>
/// <param name="CampTile">Tile of the campaign's field camp; -1 without one (frame K-2).</param>
/// <param name="Supplies">Food and goods the campaign carries, in item order (frame K-2; empty today); null reads as empty.</param>
/// <param name="Wagon">The campaign's wagon (frame K-2; v1: the wagon is a later decision); <see cref="EntityId.None"/> without one.</param>
/// <param name="Outcome">Why the player's campaign turns home (wave 5b-2, a field with a natural default); <see cref="CampaignOutcome.None"/> while it goes on.</param>
/// <param name="FoodTaken">Food units the campaign took from the storages when it set out (wave 5b-2; the report tells what was eaten).</param>
/// <param name="HutsRazed">Huts of the camp the campaign razed (wave 5b-2).</param>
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
    int HutsRazed = 0,
    int Slain = 0,
    bool AutoRetreatOff = false,
    long HungryTick = FactionTable.Never,
    bool Booked = false,
    AssaultRecord? Assault = null) : IStateHashable
{
    /// <summary>The campaign's supplies, never null.</summary>
    public IReadOnlyList<CaravanGoods> SupplyList => Supplies ?? [];

    /// <summary>True while the record is the player's campaign (wave 5b-2), not a raid of slice C6 or a faction's.</summary>
    public bool IsCampaign => Kind == PartyKind.Player && Phase != CampaignPhase.None;

    /// <summary>True when the campaign's fields of wave 5b-2 have their defaults (they are written and hashed only otherwise).</summary>
    internal bool HasCampaignDefaults => Outcome == CampaignOutcome.None && FoodTaken == 0 && HutsRazed == 0 && Slain == 0 && !AutoRetreatOff
        && HungryTick == FactionTable.Never;

    /// <summary>Writes the campaign's fields of wave 5b-2 in declaration order (the outcome as one byte).</summary>
    internal void WriteCampaign(StateWriter writer)
    {
        writer.WriteByte((byte)Outcome);
        writer.WriteInt32(FoodTaken);
        writer.WriteInt32(HutsRazed);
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
        && Outcome == other.Outcome && FoodTaken == other.FoodTaken && HutsRazed == other.HutsRazed && Slain == other.Slain
        && AutoRetreatOff == other.AutoRetreatOff && HungryTick == other.HungryTick && Booked == other.Booked
        && Equals(Assault, other.Assault);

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
public readonly record struct CaptiveRecord(int Id, byte Holder, byte Origin, int Settlement, DefId Unit, long TakenTick) : IStateHashable
{
    /// <summary>Writes every field in declaration order.</summary>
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
/// <param name="Markets">What the towns' markets had after the last deal, in settlement order (M5 slice C3, format v19; empty before; wave 3: a memory read with the days since).</param>
/// <param name="Specialists">The specialists of the settlements that lost some, in settlement order (M5 slice C4, format v20; empty before).</param>
/// <param name="Travel">The player's travelling party, or null (M5 slice C5, format v21; null before).</param>
/// <param name="Captives">The captives in number order (format v23, frame K-2; empty before; wave 6 fills it).</param>
/// <param name="NextCaptiveId">Number of the next captive (format v23).</param>
/// <param name="Orders">
/// The orders of the factions that have given one, in faction order (wave 6, <see cref="OrderRules"/>; format v24 without a bump: empty
/// before and in a game in which none was given).
/// </param>
/// <param name="AllyHelps">
/// The help of the allied factions that have sent some, in faction order (wave 6, <see cref="Raids.AllyHelpRules"/>; format v24 without a
/// bump: empty before and in a game that never reached an alliance).
/// </param>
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
    IReadOnlyList<MarketRecord>? Markets = null,
    IReadOnlyList<SpecialistRecord>? Specialists = null,
    Travel.TravelRecord? Travel = null,
    IReadOnlyList<CaptiveRecord>? Captives = null,
    int NextCaptiveId = FactionTable.FirstCaptiveId,
    IReadOnlyList<NeighbourOrder>? Orders = null,
    IReadOnlyList<AllyHelp>? AllyHelps = null,
    LastRaidRecord? LastRaid = null)
{
    /// <summary>The allies' help, never null.</summary>
    internal IReadOnlyList<AllyHelp> AllyHelpList => AllyHelps ?? [];

    /// <summary>The orders, never null.</summary>
    internal IReadOnlyList<NeighbourOrder> OrderList => Orders ?? [];

    /// <summary>The caravans, never null.</summary>
    internal IReadOnlyList<CaravanRecord> CaravanList => Caravans ?? [];

    /// <summary>The captives, never null.</summary>
    internal IReadOnlyList<CaptiveRecord> CaptiveList => Captives ?? [];

    /// <summary>The towns' markets, never null.</summary>
    internal IReadOnlyList<MarketRecord> MarketList => Markets ?? [];

    /// <summary>The settlements' specialists, never null.</summary>
    internal IReadOnlyList<SpecialistRecord> SpecialistList => Specialists ?? [];

    /// <inheritdoc />
    public bool Equals(FactionTableState? other) =>
        other is not null && GraceUntilTick == other.GraceUntilTick && NextPartyId == other.NextPartyId && States.SequenceEqual(other.States)
        && Relations.SequenceEqual(other.Relations) && Settlements.SequenceEqual(other.Settlements) && Parties.SequenceEqual(other.Parties)
        && CaravanList.SequenceEqual(other.CaravanList) && NextCaravanId == other.NextCaravanId && NextCaravanTick == other.NextCaravanTick
        && TradeBonusDay == other.TradeBonusDay && TradeBonusCount == other.TradeBonusCount && MarketList.SequenceEqual(other.MarketList)
        && SpecialistList.SequenceEqual(other.SpecialistList) && Equals(Travel, other.Travel) && CaptiveList.SequenceEqual(other.CaptiveList)
        && NextCaptiveId == other.NextCaptiveId && OrderList.SequenceEqual(other.OrderList) && AllyHelpList.SequenceEqual(other.AllyHelpList)
        && Equals(LastRaid, other.LastRaid);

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
    internal readonly List<MarketRecord> MarketsList = [];
    internal readonly List<SpecialistRecord> SpecialistsList = [];
    internal readonly List<CaptiveRecord> CaptivesList = [];
    internal readonly List<NeighbourOrder> OrdersList = [];
    internal readonly List<AllyHelp> AllyHelpsList = [];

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
    /// What the towns' markets had after the player's last deal there or with their caravans, in settlement order (M5 slice C3,
    /// <see cref="TownMarkets"/>; wave 3: a memory that comes back to the normal a share a day, <see cref="MarketMemory"/>): a town
    /// without a record has its full stock.
    /// </summary>
    public IReadOnlyList<MarketRecord> Markets => MarketsList;

    /// <summary>
    /// The specialists of the settlements that lost some or were poached from lately, in settlement order (M5 slice C4,
    /// <see cref="SettlementSpecialists"/>): a settlement without a record has its full stock at its level.
    /// </summary>
    public IReadOnlyList<SpecialistRecord> Specialists => SpecialistsList;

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
    /// The orders of the factions that have given one, in faction order (wave 6, <see cref="OrderRules"/>): the open order of each and
    /// the clock of its next one. A faction without a record has given none yet.
    /// </summary>
    public IReadOnlyList<NeighbourOrder> Orders => OrdersList;

    /// <summary>
    /// The help of the allied factions that have sent some, in faction order (wave 6, <see cref="Raids.AllyHelpRules"/>): the help that is out
    /// and the tick the last one was sent. A faction without a record has never sent help.
    /// </summary>
    public IReadOnlyList<AllyHelp> AllyHelps => AllyHelpsList;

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
    /// The shares of the subjugated camps that are not held (iteration 2, Б20, <see cref="Raids.SubjugationRules"/>); saved as its own block
    /// (<see cref="Raids.TributeHoldState.Write"/>), not in <see cref="CaptureState"/>.
    /// </summary>
    public Raids.TributeHoldState TributeHolds { get; } = new();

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

    /// <summary>Snapshot for saving.</summary>
    public FactionTableState CaptureState() =>
        new(GraceUntilTick, StatesList.ToArray(), RelationsList.ToArray(), SettlementsList.ToArray(), PartiesList.ToArray(), NextPartyId,
            CaravansList.ToArray(), NextCaravanId, NextCaravanTick, TradeBonusDay, TradeBonusCount, MarketsList.ToArray(), SpecialistsList.ToArray(),
            Travel, CaptivesList.ToArray(), NextCaptiveId, OrdersList.ToArray(), AllyHelpsList.ToArray(), LastRaid);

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
        MarketsList.Clear();
        MarketsList.AddRange(state.MarketList);
        SpecialistsList.Clear();
        SpecialistsList.AddRange(state.SpecialistList);
        Travel = state.Travel;
        CaptivesList.Clear();
        CaptivesList.AddRange(state.CaptiveList);
        NextCaptiveId = state.NextCaptiveId;
        OrdersList.Clear();
        OrdersList.AddRange(state.OrderList);
        AllyHelpsList.Clear();
        AllyHelpsList.AddRange(state.AllyHelpList);
        LastRaid = state.LastRaid;
    }

    /// <summary>
    /// Writes the grace tick, the next party number, then each list with its count first; then (format v18) the next caravan's
    /// number and tick, the trade bonus day and count, and the caravans; then (format v19) the towns' markets; then (format v20)
    /// the settlements' specialists; then (format v21) whether the player's party travels and, if so, its record; then, only when
    /// a field of format v23 differs from its default (wave 2, frame K-2), <see cref="FactionTableV23.HashMarker"/>, the v23
    /// fields of every faction state, settlement and party in their order, the captives with their count first and the next
    /// captive's number; then, only while a campaign uses them, <see cref="FactionTableCampaign.HashMarker"/> and the campaign's fields of
    /// every party; then, only while a settlement's subjugation fields differ from their defaults (wave 6),
    /// <see cref="FactionTableSubjugation.HashMarker"/> and those fields of every settlement; then, only once a faction has given an order
    /// (wave 6), <see cref="FactionTableOrders.HashMarker"/> and the orders with their count first; then, only once an ally has sent help
    /// (wave 6), <see cref="FactionTableAllyHelp.HashMarker"/> and the allies' help with its count first; then, only once a raid on the player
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
        WriteList(writer, MarketsList);
        WriteList(writer, SpecialistsList);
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

        // Wave 6: the neighbours' orders, only once one was given (a game without one hashes as before).
        if (OrdersList.Count > 0)
        {
            writer.WriteInt32(FactionTableOrders.HashMarker);
            WriteList(writer, OrdersList);
        }

        // Wave 6: the allies' help, only once one was sent (a game that never reached an alliance hashes as before).
        if (AllyHelpsList.Count > 0)
        {
            writer.WriteInt32(FactionTableAllyHelp.HashMarker);
            WriteList(writer, AllyHelpsList);
        }

        // Iteration 2 И4: the last raid, only once one has ended (a game without one hashes as before).
        if (LastRaid is not null)
        {
            writer.WriteInt32(FactionTableLastRaid.HashMarker);
            LastRaid.WriteState(writer);
        }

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

        // Iteration 2 (Б10, Б20): the intel and the unheld tribute, each only once it exists (a game without them hashes as before).
        Intel.WriteState(writer);
        TributeHolds.WriteState(writer);
        CampGrowth.WriteState(writer); // wave 4a (Г6, Б16): only once a settlement grows by points
        Horde.WriteState(writer); // wave 4b (Г7): only once a Horde was declared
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
                || s.AdaptPermille < 1 || s.AdaptPermille > 10_000 || s.TributePerDay < 0 || s.TributeSinceTick < Never)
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
                && s.Might >= 0 && s.RazedUntilTick >= Never && IsValidSubjugation(s);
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
                || p.Composition.Any(c => c.Count <= 0 || c.Unit.Value < 1 || c.Unit.Value > content.Count || content.Get(c.Unit) is not UnitDef)
                || !IsValidV23(p, content, mapSize))
            {
                return $"party {p?.Id} is invalid or out of order";
            }

            previousId = p.Id;
        }

        return CheckCaravans(state, content, mapSize) ?? CheckMarkets(state, content) ?? CheckSpecialists(state, content) ?? CheckTravel(state, mapSize)
            ?? CheckCaptives(state, content) ?? CheckOrders(state, content) ?? CheckAllyHelps(state, content, mapSize) ?? CheckLastRaid(state, content, mapSize);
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

    // The allies' help (wave 6): one record per AI faction at most, in faction order, sent at a tick; out, it names a settlement of its faction
    // in the table and a party against the player, and comes onto the map at a tile of it, not before it was sent; only one on the map
    // (here or leaving) has guards, each once, and no more of them on the map and fallen than came; at home it keeps nothing but the tick. That a guard is a living fighter is checked with the
    // combatants (Raids.AllyHelpRules.CheckOnLoad).
    private static string? CheckAllyHelps(FactionTableState state, ContentCatalog content, int mapSize)
    {
        int previous = 0;
        var seen = new HashSet<EntityId>();
        foreach (AllyHelp h in state.AllyHelpList)
        {
            bool fields = h.State switch
            {
                AllyHelpState.Home => h.Settlement == 0 && h.Raid == 0 && h.ArriveTick == Never && h.EntryTile == -1 && h.Sent == 0 && h.Fallen == 0
                    && h.Guards.Count == 0,
                AllyHelpState.Coming or AllyHelpState.Here or AllyHelpState.Leaving =>
                    state.Settlements.Any(s => s.Id == h.Settlement && s.Faction == h.Faction) && h.Raid >= FirstPartyId && h.ArriveTick >= h.SentTick
                    && h.EntryTile >= 0 && h.EntryTile < (long)mapSize * mapSize && h.Fallen >= 0
                    && (h.State == AllyHelpState.Coming ? h.Guards.Count == 0 && h.Sent == 0 && h.Fallen == 0 : h.Guards.Count + (long)h.Fallen <= h.Sent),
                _ => false,
            };
            bool guards = h.Guards.All(g => g != EntityId.None && seen.Add(g));
            if (!FactionIds.IsAi(content, h.Faction) || h.Faction <= previous || h.SentTick < 0 || !fields || !guards)
            {
                return $"ally help {h} is invalid or out of order";
            }

            previous = h.Faction;
        }

        return null;
    }

    // The orders (wave 6): one record per AI faction at most, in faction order, numbered from 1, issued at a tick; an open one names a
    // settlement of the table and runs out after it was given; a goods order an item and an amount, a lair order a point; a closed one
    // nothing but its number and tick.
    private static string? CheckOrders(FactionTableState state, ContentCatalog content)
    {
        int previous = 0;
        foreach (NeighbourOrder o in state.OrderList)
        {
            bool fields = o.Kind switch
            {
                NeighbourOrderKind.None => o.Settlement == 0 && o.Item.Value == 0 && o.Amount == 0 && o.Point == -1 && o.DueTick == Never,
                NeighbourOrderKind.Goods => o.Item.Value >= 1 && o.Item.Value <= content.Count && content.Get(o.Item) is ItemDef && o.Amount > 0
                    && o.Point == -1,
                NeighbourOrderKind.ClearLair => o.Item.Value == 0 && o.Amount == 0 && o.Point >= 0,
                _ => false,
            };
            bool open = o.Kind == NeighbourOrderKind.None
                || (o.DueTick > o.IssuedTick && state.Settlements.Any(s => s.Id == o.Settlement && s.Faction == o.Faction));
            if (!FactionIds.IsAi(content, o.Faction) || o.Faction <= previous || o.Number < 1 || o.IssuedTick < 0 || !fields || !open)
            {
                return $"order {o} is invalid or out of order";
            }

            previous = o.Faction;
        }

        return null;
    }

    // The subjugation of a settlement (wave 6): a tick or Never, the tribute not negative and only while subjugated; a subjugated one is
    // on the map (active) or off it (subjugated) and aims at nothing; the subjugated state only while subjugated.
    private static bool IsValidSubjugation(SettlementRecord s) =>
        s.SubjugatedSinceTick >= Never && s.TributePaid >= 0 && (s.IsSubjugated || s.TributePaid == 0)
        && (s.State == SettlementState.Subjugated ? s.IsSubjugated : !s.IsSubjugated || s.State == SettlementState.Active)
        && (!s.IsSubjugated || (s.AssaultMode == AssaultMode.None && s.PlunderEndTick == Never && s.StateUntilTick == Never));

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
            && Enum.IsDefined(p.Outcome) && p.FoodTaken >= 0 && p.HutsRazed >= 0 && p.Slain >= 0 && p.HungryTick >= Never
            && (p.IsCampaign || p.HasCampaignDefaults);
    }

    // The captives (format v23): numbered below the next number in order, held by a valid faction (0: the player), of a valid
    // faction, of a unit, taken at a tick.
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
                && c.Unit.Value <= content.Count && content.Get(c.Unit) is UnitDef;
            if (!ok)
            {
                return $"captive {c.Id} is invalid or out of order";
            }

            previous = c.Id;
        }

        return null;
    }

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

    // The settlements' specialists (format v20): one per settlement of the table at most, in settlement order; each profession
    // once, nothing negative; poaching ticks in order and not below 0.
    private static string? CheckSpecialists(FactionTableState state, ContentCatalog content)
    {
        int previous = FirstSettlementId - 1;
        foreach (SpecialistRecord r in state.SpecialistList)
        {
            bool ok = r is not null && r.Settlement > previous && state.Settlements.Any(s => s.Id == r.Settlement) && r.RefillTick >= Never
                && r.Counts.All(c => c.Count >= 0 && c.Profession.Value >= 1 && c.Profession.Value <= content.Count && content.Get(c.Profession) is ProfessionDef)
                && r.Counts.Select(c => c.Profession).Distinct().Count() == r.Counts.Count
                && r.PoachTicks.All(t => t >= 0) && r.PoachTicks.Zip(r.PoachTicks.Skip(1)).All(p => p.First <= p.Second);
            if (!ok)
            {
                return $"specialists of settlement {r?.Settlement} are invalid or out of order";
            }

            previous = r!.Settlement;
        }

        return null;
    }

    // The towns' markets (format v19): one per settlement of the table at most, in settlement order, on a day that has
    // begun; goods of items, specialists of professions, nothing negative.
    private static string? CheckMarkets(FactionTableState state, ContentCatalog content)
    {
        int previous = FirstSettlementId - 1;
        foreach (MarketRecord m in state.MarketList)
        {
            bool ok = m is not null && m.Settlement > previous && state.Settlements.Any(s => s.Id == m.Settlement) && m.Day >= 0 && m.Purse >= 0
                && m.Goods.All(g => g.Count >= 0 && g.Item.Value >= 1 && g.Item.Value <= content.Count && content.Get(g.Item) is ItemDef)
                && m.Specialists.All(p => p.Value >= 1 && p.Value <= content.Count && content.Get(p) is ProfessionDef);
            if (!ok)
            {
                return $"market of settlement {m?.Settlement} is invalid or out of order";
            }

            previous = m!.Settlement;
        }

        return null;
    }

    // The caravans (format v18): numbered below the next number in order, of an AI faction, standing ones on a tile of the map
    // with a leave tick, coming ones on none; goods of items, specialists of professions, nothing negative.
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
                && c.Level >= 0 && Enum.IsDefined(c.State) && c.Purse >= 0 && c.DepartTick >= 0 && c.ArriveTick >= c.DepartTick
                && (standing
                    ? c.Tile >= 0 && c.Tile < mapSize * mapSize && c.LeaveTick >= c.ArriveTick
                    : c.Tile == -1 && c.LeaveTick == Never)
                && c.Goods.All(g => g.Count >= 0 && g.Item.Value >= 1 && g.Item.Value <= content.Count && content.Get(g.Item) is ItemDef)
                && c.Specialists.All(p => p.Value >= 1 && p.Value <= content.Count && content.Get(p) is ProfessionDef);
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
