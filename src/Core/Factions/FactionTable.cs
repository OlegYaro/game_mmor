using Core.Content;
using Core.Determinism;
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

/// <summary>Save names of the faction table's enums (snake_case, indexed by value, append only).</summary>
public static class FactionNames
{
    /// <summary>Names of <see cref="SettlementState"/>.</summary>
    public static IReadOnlyList<string> SettlementStates { get; } = ["strategic", "active", "plundered", "destroyed"];

    /// <summary>Names of <see cref="AssaultMode"/>.</summary>
    public static IReadOnlyList<string> AssaultModes { get; } = ["none", "plunder", "destroy"];

    /// <summary>Names of <see cref="PartyKind"/>.</summary>
    public static IReadOnlyList<string> PartyKinds { get; } = ["raid", "retaliation", "player"];

    /// <summary>Names of <see cref="PartyState"/>.</summary>
    public static IReadOnlyList<string> PartyStates { get; } = ["scheduled", "gathering", "marching", "engaged", "retreating", "returning"];
}

/// <summary>The raid state of one AI faction (ADR 0014 a, <c>docs/research/raid-decision.md</c>).</summary>
/// <param name="Faction">The faction (1..N).</param>
/// <param name="Anger">Anger gathered towards the player in this cycle.</param>
/// <param name="CycleThreshold">Anger at which this cycle's raid sets out; <see cref="FactionTable.NoThreshold"/> while not rolled yet.</param>
/// <param name="CooldownUntilTick">Anger does not grow before this tick.</param>
/// <param name="LastRaidEndTick">Tick the faction's last raid ended; -1 before the first.</param>
public readonly record struct FactionState(byte Faction, int Anger, int CycleThreshold, long CooldownUntilTick, long LastRaidEndTick) : IStateHashable
{
    /// <summary>The state of a faction that has not raided yet: no anger, no threshold, no cooldown.</summary>
    public static FactionState Fresh(byte faction) => new(faction, 0, FactionTable.NoThreshold, 0, FactionTable.Never);

    /// <summary>Writes every field in declaration order.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteByte(Faction);
        writer.WriteInt32(Anger);
        writer.WriteInt32(CycleThreshold);
        writer.WriteInt64(CooldownUntilTick);
        writer.WriteInt64(LastRaidEndTick);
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
/// <param name="State">Strategic, active, plundered or destroyed.</param>
/// <param name="StateUntilTick">End of a timed state (plundered); -1 otherwise.</param>
/// <param name="AssaultMode">What the player's assault aims at.</param>
/// <param name="PlunderEndTick">Tick the running plunder ends; -1 when none runs.</param>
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
    long PlunderEndTick) : IStateHashable
{
    /// <summary>Writes every field in declaration order (enums as one byte).</summary>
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
    long ReturnTick) : IStateHashable
{
    /// <summary>Writes every field in declaration order (enums as one byte, the composition with its count first).</summary>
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
        && InitialCount == other.InitialCount && ReturnTick == other.ReturnTick;

    /// <inheritdoc />
    public override int GetHashCode() => (((Id * 31) + Faction) * 31) + (int)State;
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
/// <param name="Markets">What the towns' markets have left today, in settlement order (M5 slice C3, format v19; empty before).</param>
/// <param name="Specialists">The specialists of the settlements that lost some, in settlement order (M5 slice C4, format v20; empty before).</param>
/// <param name="Travel">The player's travelling party, or null (M5 slice C5, format v21; null before).</param>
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
    Travel.TravelRecord? Travel = null)
{
    /// <summary>The caravans, never null.</summary>
    internal IReadOnlyList<CaravanRecord> CaravanList => Caravans ?? [];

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
        && SpecialistList.SequenceEqual(other.SpecialistList) && Equals(Travel, other.Travel);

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

    internal readonly List<FactionState> StatesList = [];
    internal readonly List<RelationPair> RelationsList = [];
    internal readonly List<SettlementRecord> SettlementsList = [];
    internal readonly List<PartyRecord> PartiesList = [];
    internal readonly List<CaravanRecord> CaravansList = [];
    internal readonly List<MarketRecord> MarketsList = [];
    internal readonly List<SpecialistRecord> SpecialistsList = [];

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
    /// What the towns' markets have left on the day the player last traded there, in settlement order (M5 slice C3,
    /// <see cref="TownMarkets"/>): a town without a record, or with one of an earlier day, has its full stock.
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

    /// <summary>Snapshot for saving.</summary>
    public FactionTableState CaptureState() =>
        new(GraceUntilTick, StatesList.ToArray(), RelationsList.ToArray(), SettlementsList.ToArray(), PartiesList.ToArray(), NextPartyId,
            CaravansList.ToArray(), NextCaravanId, NextCaravanTick, TradeBonusDay, TradeBonusCount, MarketsList.ToArray(), SpecialistsList.ToArray(),
            Travel);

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
    }

    /// <summary>
    /// Writes the grace tick, the next party number, then each list with its count first; then (format v18) the next caravan's
    /// number and tick, the trade bonus day and count, and the caravans; then (format v19) the towns' markets; then (format v20)
    /// the settlements' specialists; then (format v21) whether the player's party travels and, if so, its record.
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
    }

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
            if (!FactionIds.IsAi(content, s.Faction) || s.Faction <= previous || s.Anger < 0 || s.CycleThreshold < NoThreshold)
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
                && Enum.IsDefined(s.State) && Enum.IsDefined(s.AssaultMode) && s.StateUntilTick >= Never && s.PlunderEndTick >= Never;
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
                || p.Composition.Any(c => c.Count <= 0 || c.Unit.Value < 1 || c.Unit.Value > content.Count || content.Get(c.Unit) is not UnitDef))
            {
                return $"party {p?.Id} is invalid or out of order";
            }

            previousId = p.Id;
        }

        return CheckCaravans(state, content, mapSize) ?? CheckMarkets(state, content) ?? CheckSpecialists(state, content) ?? CheckTravel(state, mapSize);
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
