using Core.Battle;
using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Sim;

namespace Core.Raids;

/// <summary>Flags of what an observer saw being prepared at a settlement (<see cref="IntelRecord.PrepFlags"/>). Append only.</summary>
public static class IntelFlags
{
    /// <summary>A war party of the settlement was gathering.</summary>
    public const int Gathering = 1;

    /// <summary>The settlement's army was away (a raid of a camp out, or the player's campaign out of town).</summary>
    public const int ArmyAway = 2;
}

/// <summary>
/// What faction <paramref name="Observer"/> knows of settlement <paramref name="Settlement"/> (iteration 2, Б10, 03_combat_design §4.4):
/// the garrison it saw, the fortifications, the engines and what was being prepared. Nobody reads the true numbers behind it: the player
/// sees a camp in the sight of the hero, a fighter or a tower (<see cref="Intel.Tick"/>) and follows a repelled raid's track to its camp;
/// a camp learns of the player's town only from what its raid fought (<see cref="Intel.OnBattleClosed"/>) and from its wolf scout watching
/// the town (<see cref="Intel.Tick"/>). An unseen garrison ages: its range widens by <see cref="RaidIntelDef.AgePermillePerDay"/> a day.
/// </summary>
/// <param name="Observer">The faction that knows (<see cref="FactionIds.Player"/> for the player).</param>
/// <param name="Settlement">The settlement it knows of (<see cref="Building.PlayerSettlement"/>: the player's town).</param>
/// <param name="SeenTick">Tick the garrison was last seen.</param>
/// <param name="GarrisonLow">Fighters seen, low end of the range; -1 while the garrison was never seen.</param>
/// <param name="GarrisonHigh">High end of the range (the same as the low end when counted); -1 while never seen.</param>
/// <param name="Shooters">Shooters among the fighters seen (a camp learns only of the archers that showed themselves to its raid).</param>
/// <param name="GateLevel">Level of the gate seen; 0 without a gate.</param>
/// <param name="WallLevel">Level of the walls seen; 0 without walls.</param>
/// <param name="Towers">Towers seen.</param>
/// <param name="Cauldron">True when a cauldron was seen over the gate.</param>
/// <param name="EnginesSeen">Siege engines seen, by unit, in unit order without repeats.</param>
/// <param name="PrepFlags"><see cref="IntelFlags"/> at the last look.</param>
/// <param name="WatchedTick">Tick of the last look (a scout's look refreshes the flags, not the garrison); -1 without one.</param>
/// <param name="Looks">
/// Concept rework step 4, wave 4.15 (A3-04): the player's looks at the camp (<see cref="IntelState.Look"/>: a sight after
/// <see cref="CampaignStagesDef.LookGapHours"/> unseen, a scout's report, a raid followed home); the camp's mock-up grows with them
/// (<see cref="CampaignPlanRules.MockupOf"/>). 0 without the stages in the data. Hashed apart, after <see cref="IntelState.LooksMarker"/>.
/// </param>
public sealed record IntelRecord(byte Observer, int Settlement, long SeenTick, int GarrisonLow, int GarrisonHigh, int Shooters, byte GateLevel, byte WallLevel,
    byte Towers, bool Cauldron, IReadOnlyList<DefId> EnginesSeen, int PrepFlags, long WatchedTick, int Looks = 0) : IStateHashable
{
    /// <summary>True when the army was away at the last look.</summary>
    public bool ArmyAway => (PrepFlags & IntelFlags.ArmyAway) != 0;

    /// <summary>True once the garrison was seen.</summary>
    public bool GarrisonKnown => GarrisonLow >= 0;

    /// <summary>Writes every field in declaration order, the engines with their count first.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteByte(Observer);
        writer.WriteInt32(Settlement);
        writer.WriteInt64(SeenTick);
        writer.WriteInt32(GarrisonLow);
        writer.WriteInt32(GarrisonHigh);
        writer.WriteInt32(Shooters);
        writer.WriteByte(GateLevel);
        writer.WriteByte(WallLevel);
        writer.WriteByte(Towers);
        writer.WriteBool(Cauldron);
        writer.WriteInt32(EnginesSeen.Count);
        foreach (DefId engine in EnginesSeen)
        {
            writer.WriteInt32(engine.Value);
        }

        writer.WriteInt32(PrepFlags);
        writer.WriteInt64(WatchedTick);
    }

    /// <inheritdoc />
    public bool Equals(IntelRecord? other) =>
        other is not null && Observer == other.Observer && Settlement == other.Settlement && SeenTick == other.SeenTick && GarrisonLow == other.GarrisonLow
        && GarrisonHigh == other.GarrisonHigh && Shooters == other.Shooters && GateLevel == other.GateLevel && WallLevel == other.WallLevel
        && Towers == other.Towers && Cauldron == other.Cauldron && EnginesSeen.SequenceEqual(other.EnginesSeen) && PrepFlags == other.PrepFlags
        && WatchedTick == other.WatchedTick && Looks == other.Looks;

    /// <inheritdoc />
    public override int GetHashCode() => (((Observer * 31) + Settlement) * 31) + (int)SeenTick;
}

/// <summary>
/// One intel record in the save block: the engines by their content id; the looks (step 4, wave 4.15, a v105 field with a natural default) only when
/// there are some (a file without them reads as none).
/// </summary>
public sealed record IntelRecordDto(int Observer, int Settlement, long SeenTick, int GarrisonLow, int GarrisonHigh, int Shooters, int GateLevel, int WallLevel,
    int Towers, bool Cauldron, IReadOnlyList<string> EnginesSeen, int PrepFlags, long WatchedTick,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? Looks = null);

/// <summary>
/// The intel of a game (iteration 2, Б10): every <see cref="IntelRecord"/>, by observer then settlement. Part of the <c>factions</c> hash
/// after the table's other blocks, only once a record exists (<see cref="FactionTable.WriteState"/>), and saved as its own block
/// (<see cref="Write"/>, <see cref="Read"/>): a tail block of format v25 with the natural default «nothing known».
/// </summary>
public sealed class IntelState : IStateHashable
{
    /// <summary>Marks the block in the <c>factions</c> hash.</summary>
    public const int HashMarker = -390;

    /// <summary>
    /// Concept rework step 4, wave 4.15 (A3-04): marks the records' looks in the hash, after the records, only once a record has one (a game without the
    /// stages in the data hashes as before).
    /// </summary>
    public const int LooksMarker = -518;

    private readonly List<IntelRecord> _records = [];

    /// <summary>The records, by observer then settlement.</summary>
    public IReadOnlyList<IntelRecord> Records => _records;

    /// <summary>True while nobody knows anything: the state of every game before the intel.</summary>
    public bool IsDefault => _records.Count == 0;

    /// <summary>What <paramref name="observer"/> knows of <paramref name="settlement"/>, or false.</summary>
    public bool TryGet(int observer, int settlement, out IntelRecord record)
    {
        int at = IndexOf(observer, settlement);
        record = at >= 0 ? _records[at] : null!;
        return at >= 0;
    }

    /// <summary>Writes <see cref="HashMarker"/>, the count and every record; nothing while <see cref="IsDefault"/>.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (IsDefault)
        {
            return;
        }

        writer.WriteInt32(HashMarker);
        writer.WriteInt32(_records.Count);
        foreach (IntelRecord record in _records)
        {
            record.WriteState(writer);
        }

        // Step 4, wave 4.15 (A3-04): the looks, only once a record has one.
        if (_records.Exists(r => r.Looks != 0))
        {
            writer.WriteInt32(LooksMarker);
            foreach (IntelRecord record in _records)
            {
                writer.WriteInt32(record.Looks);
            }
        }
    }

    /// <summary>The save block, or null while <see cref="IsDefault"/> (the file then has none).</summary>
    public IReadOnlyList<IntelRecordDto>? Write(ContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return IsDefault ? null : [.. _records.Select(r => new IntelRecordDto(r.Observer, r.Settlement, r.SeenTick, r.GarrisonLow, r.GarrisonHigh, r.Shooters,
            r.GateLevel, r.WallLevel, r.Towers, r.Cauldron, [.. r.EnginesSeen.Select(e => content.Get(e).Id)], r.PrepFlags, r.WatchedTick, r.Looks > 0 ? r.Looks : null))];
    }

    /// <summary>
    /// Loads the save block <paramref name="dto"/> into the intel of <paramref name="sim"/>, after its world (the faction table) is restored;
    /// null for none. Refused, with the intel left empty, when a record names an unknown faction, a settlement not in the table, an
    /// unknown engine, ticks in the future, a range out of order, or comes out of order.
    /// </summary>
    /// <returns>The first problem, or null when it was loaded.</returns>
    public static string? Read(Simulation sim, IReadOnlyList<IntelRecordDto>? dto)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return dto is null ? null : "intel in a simulation without a world";
        }

        IntelState state = world.Factions.Intel;
        state._records.Clear();
        if (dto is null)
        {
            return null;
        }

        var loaded = new List<IntelRecord>(dto.Count);
        foreach (IntelRecordDto r in dto)
        {
            if (r is null || r.Observer < 0 || r.Observer >= FactionIds.Count(sim.Content)
                || (r.Settlement != Building.PlayerSettlement && !StrategicSettlements.TryGet(world, r.Settlement, out _)))
            {
                return $"intel of faction {r?.Observer} on settlement {r?.Settlement}: unknown faction or settlement";
            }

            if (r.SeenTick > sim.Tick || r.WatchedTick > sim.Tick || r.GarrisonLow < -1 || r.GarrisonHigh < r.GarrisonLow || (r.GarrisonLow < 0) != (r.GarrisonHigh < 0)
                || r.Shooters < 0 || r.GateLevel is < 0 or > byte.MaxValue || r.WallLevel is < 0 or > byte.MaxValue || r.Towers is < 0 or > byte.MaxValue
                || r.Looks is < 1)
            {
                return $"intel of faction {r.Observer} on settlement {r.Settlement}: ticks or numbers out of range";
            }

            var engines = new List<DefId>();
            foreach (string id in r.EnginesSeen ?? [])
            {
                if (!sim.Content.TryGetId(id, out DefId engine) || sim.Content.Get(engine) is not UnitDef || (engines.Count > 0 && engine.Value <= engines[^1].Value))
                {
                    return $"intel of faction {r.Observer} on settlement {r.Settlement}: unknown or repeated engine '{id}'";
                }

                engines.Add(engine);
            }

            var record = new IntelRecord((byte)r.Observer, r.Settlement, r.SeenTick, r.GarrisonLow, r.GarrisonHigh, r.Shooters, (byte)r.GateLevel, (byte)r.WallLevel,
                (byte)r.Towers, r.Cauldron, engines, r.PrepFlags, r.WatchedTick, r.Looks ?? 0);
            if (loaded.Count > 0 && Compare(loaded[^1], record) >= 0)
            {
                return $"intel of faction {r.Observer} on settlement {r.Settlement}: out of order";
            }

            loaded.Add(record);
        }

        state._records.AddRange(loaded);
        return null;
    }

    /// <summary>Puts <paramref name="record"/> in its place, replacing what its observer knew of its settlement.</summary>
    internal void Set(IntelRecord record)
    {
        int at = IndexOf(record.Observer, record.Settlement);
        if (at >= 0)
        {
            _records[at] = record;
            return;
        }

        int insert = _records.FindIndex(r => Compare(r, record) > 0);
        _records.Insert(insert < 0 ? _records.Count : insert, record);
    }

    /// <summary>
    /// Concept rework step 4, wave 4.15 (A3-04): <paramref name="record"/>, a look of the player at a camp, takes its place with the looks counted — one
    /// more than before when <paramref name="newLook"/> or when the camp was unseen for <see cref="CampaignStagesDef.LookGapHours"/>, else as many as
    /// before (at least one). Without the stages in the data the record is put as it is (no looks counted).
    /// </summary>
    internal void Look(Simulation sim, IntelRecord record, bool newLook)
    {
        if (sim.Content.Campaign.Stages is not { } stages)
        {
            Set(record);
            return;
        }

        long gap = (long)stages.LookGapHours * (sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        int looks = !TryGet(record.Observer, record.Settlement, out IntelRecord before) ? 1
            : newLook || record.SeenTick - before.SeenTick > gap ? before.Looks + 1
            : Math.Max(1, before.Looks);
        Set(record with { Looks = looks });
    }

    private static int Compare(IntelRecord a, IntelRecord b) => a.Observer != b.Observer ? a.Observer.CompareTo(b.Observer) : a.Settlement.CompareTo(b.Settlement);

    private int IndexOf(int observer, int settlement) => _records.FindIndex(r => r.Observer == observer && r.Settlement == settlement);
}

/// <summary>
/// Intel without cheats in both directions (iteration 2, Б10, 03_combat_design §4.4, §16 п. 11, 06_plan В8). See <see cref="IntelRecord"/>.
/// </summary>
/// <remarks>
/// <para><b>The player</b> (<see cref="Tick"/>, every tick): a camp whose center lies in sight now (the fog's «visible»: the hero, a fighter,
/// a tower) is counted — its garrison on the map, its shooters and engines, its gate, walls, towers and cauldron by its layout, whether its
/// war party gathers or is out. A raid repelled or retreated (<see cref="OnBattleClosed"/>) is followed to its camp: the player learns the
/// camp's garrison after the raid (its points read as fighters of its level).</para>
/// <para><b>A camp</b> learns of the player's town only from its own raids (<see cref="OnBattleClosed"/>: the defenders that fought it, the
/// shooters among them, the gate and walls it stood before) and from its wolf scout (<see cref="Tick"/>, the first tick of every hour, while
/// the faction's anger is at least <see cref="RaidIntelDef.ScoutAngerPermille"/> of its threshold): the scout sees whether the army is away
/// on a campaign. While the scout saw it away within the last hour, the faction's anger grows <see cref="RaidIntelDef.AwayRaidWeightPermille"/>
/// as fast (<see cref="AwayWeightPermille"/>, <see cref="RaidDecision"/>); the player is still warned a day ahead (С19).</para>
/// <para>Integers only, nothing rolls.</para>
/// </remarks>
public static class Intel
{
    private const int Permille = 1000;

    /// <summary>
    /// The intel's part of every tick (wired by the simulation after the <c>factions</c> system): the player counts the camps in sight; in the
    /// first tick of every hour the wolf scouts look at the town. Nothing without a world or before the faction table is set up.
    /// </summary>
    public static void Tick(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Factions.IsSetUp)
        {
            return;
        }

        foreach (SettlementRecord camp in world.Factions.Settlements)
        {
            if (camp.State == SettlementState.Active && world.Fog.GetState(camp.X, camp.Y) == FogState.Visible)
            {
                ObserveCamp(sim, world, camp);
            }
        }

        CalendarDate now = sim.Now;
        if (sim.Calendar.FirstTickOf(now.Day, now.Hour) == sim.Tick)
        {
            WolfScouts(sim, world);
        }
    }

    /// <summary>
    /// A battle theatre closed (wired at the end of <see cref="BattleOutcomeRules.Apply"/>): after a defence the raiding faction knows the
    /// defenders that fought it and the town's fortifications; the player learns the raid's camp on its track (<see cref="Scouting"/>), at once
    /// only with easy scouting. An assault teaches nothing new: the player saw the camp while there.
    /// </summary>
    public static void OnBattleClosed(Simulation sim, BattleTheatre theatre)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(theatre);
        if (sim.World is not { } world || theatre.Kind != BattleKind.Defense || !FactionIds.IsAi(sim.Content, theatre.Setup.AttackerFaction))
        {
            return;
        }

        // What the raid saw: the defenders that came into the fight (never the archers that did not show themselves), the town's walls.
        var seen = new HashSet<EntityId>();
        int shooters = 0;
        foreach (BattleLedgerLine line in theatre.Ledger.Lines)
        {
            if (line.Kind == BattleLedgerKind.Joined && line.Side == BattleSide.Defender && seen.Add(line.Subject) && line.Item.Value > 0
                && sim.Content.Get(line.Item) is UnitDef { IsRanged: true })
            {
                shooters++;
            }
        }

        var faction = (byte)theatre.Setup.AttackerFaction;
        (byte gate, byte wall, byte towers, bool cauldron) = TownFortifications(sim, world);
        world.Factions.Intel.TryGet(faction, Building.PlayerSettlement, out IntelRecord? before);
        world.Factions.Intel.Set(new IntelRecord(faction, Building.PlayerSettlement, sim.Tick, seen.Count, seen.Count, shooters, gate, wall, towers, cauldron, [],
            CampaignRules.IsOut(world) ? IntelFlags.ArmyAway : 0, before?.WatchedTick ?? FactionTable.Never));

        // Concept rework step 1 (Р5): the player learns the camp on its track (Scouting), so its record is no longer written here: a known camp
        // would close the goal «Разведайте лагерь» by itself. Only a party with easy scouting (A2-38) still learns the camp's garrison after
        // the raid, told as fighters of its level.
        if (Scouting.EasyScouting(sim) && StrategicSettlements.TryGet(world, theatre.Party.Source, out SettlementRecord source)
            && SettlementMaterializer.TemplateOf(sim.Content, source) is { } template)
        {
            int count = FightersOfPoints(sim.Content, source, source.Garrison);
            (byte g, byte w, byte t) = CampaignEstimate.LayoutOf(sim.Content, template);
            world.Factions.Intel.Look(sim, new IntelRecord(FactionIds.Player, source.Id, sim.Tick, count, count, 0, g, w, t, template.GateCauldrons, [],
                PrepOf(world, source), sim.Tick), newLook: true); // step 4, wave 4.15: a raid followed home is a look
        }
    }

    /// <summary>
    /// The garrison range <paramref name="record"/> tells now: as seen, widened by <see cref="RaidIntelDef.AgePermillePerDay"/> on each side
    /// for every day since (in ticks, rounded outwards); (-1, -1) while the garrison was never seen.
    /// </summary>
    public static (int Low, int High) GarrisonNow(Simulation sim, IntelRecord record)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(record);
        if (!record.GarrisonKnown)
        {
            return (-1, -1);
        }

        int perDay = sim.Content.Raids.Intel?.AgePermillePerDay ?? 0;
        long widen = Math.Min(Permille, Math.Max(0, sim.Tick - record.SeenTick) * perDay / Math.Max(1, sim.Calendar.TicksPerDay));
        int low = (int)((long)record.GarrisonLow * (Permille - widen) / Permille);
        int high = (int)((((long)record.GarrisonHigh * (Permille + widen)) + Permille - 1) / Permille);
        return (low, high);
    }

    /// <summary>
    /// How fast the anger of <paramref name="faction"/> grows now, in thousandths: <see cref="RaidIntelDef.AwayRaidWeightPermille"/> while its
    /// wolf scout saw the player's army away within the last game hour, else 1000.
    /// </summary>
    public static int AwayWeightPermille(Simulation sim, int faction)
    {
        ArgumentNullException.ThrowIfNull(sim);
        long hour = Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        return sim.Content.Raids.Intel is { } rules && sim.World is { } world && world.Factions.Intel.TryGet(faction, Building.PlayerSettlement, out IntelRecord record)
            && record.ArmyAway && record.WatchedTick >= 0 && sim.Tick - record.WatchedTick <= hour
            ? rules.AwayRaidWeightPermille
            : Permille;
    }

    // The player counts a camp in sight.
    private static void ObserveCamp(Simulation sim, GameWorld world, SettlementRecord camp)
    {
        if (CountCamp(sim, world, camp) is { } record)
        {
            world.Factions.Intel.Look(sim, record, newLook: false); // step 4, wave 4.15: a new look after a while unseen
        }
    }

    /// <summary>
    /// What the player sees of a camp on the map now: its garrison on the map, its shooters and engines, its layout, what it prepares; null
    /// for a camp without a layout. Also the look of a scout (wave 4b, <see cref="Scouting"/>).
    /// </summary>
    internal static IntelRecord? CountCamp(Simulation sim, GameWorld world, SettlementRecord camp)
    {
        if (SettlementMaterializer.TemplateOf(sim.Content, camp) is not { } template)
        {
            return null;
        }

        int count = 0;
        int shooters = 0;
        var engines = new SortedSet<int>();
        foreach (EntityId fighter in SettlementMaterializer.GarrisonOf(sim, world, camp))
        {
            UnitDef unit = sim.Content.Get<UnitDef>(world.Combatants.Get(fighter).Unit);
            if (unit.Engine is not null)
            {
                engines.Add(world.Combatants.Get(fighter).Unit.Value);
                continue;
            }

            count++;
            shooters += unit.IsRanged ? 1 : 0;
        }

        (byte gate, byte wall, byte towers) = CampaignEstimate.LayoutOf(sim.Content, template);
        return new IntelRecord(FactionIds.Player, camp.Id, sim.Tick, count, count, shooters, gate, wall, towers, template.GateCauldrons,
            [.. engines.Select(e => new DefId(e))], PrepOf(world, camp), sim.Tick);
    }

    // The wolf scouts: a raiding faction whose anger is high enough looks at the town once an hour and sees whether its army is away.
    private static void WolfScouts(Simulation sim, GameWorld world)
    {
        if (sim.Content.Raids.Intel is not { } rules)
        {
            return;
        }

        bool away = CampaignRules.IsOut(world);
        foreach (FactionState state in world.Factions.States)
        {
            if (!FactionIds.IsAi(sim.Content, state.Faction) || !FactionIds.RaceOf(sim.Content, state.Faction).Raids || !HasCamp(world, state.Faction))
            {
                continue;
            }

            int threshold = state.CycleThreshold == FactionTable.NoThreshold ? sim.Content.Raids.AngerThreshold : state.CycleThreshold;
            if (state.Anger <= 0 || (long)state.Anger * Permille < (long)threshold * rules.ScoutAngerPermille)
            {
                continue;
            }

            IntelRecord record = world.Factions.Intel.TryGet(state.Faction, Building.PlayerSettlement, out IntelRecord known) ? known
                : new IntelRecord(state.Faction, Building.PlayerSettlement, FactionTable.Never, -1, -1, 0, 0, 0, 0, false, [], 0, FactionTable.Never);
            world.Factions.Intel.Set(record with { PrepFlags = away ? record.PrepFlags | IntelFlags.ArmyAway : record.PrepFlags & ~IntelFlags.ArmyAway, WatchedTick = sim.Tick });
        }
    }

    // What a camp prepares: its war party gathering, or out.
    internal static int PrepOf(GameWorld world, SettlementRecord camp)
    {
        int flags = 0;
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Source != camp.Id || party.Kind == PartyKind.Player)
            {
                continue;
            }

            flags |= party.State == PartyState.Gathering ? IntelFlags.Gathering
                : party.State is PartyState.Marching or PartyState.Engaged or PartyState.Retreating ? IntelFlags.ArmyAway : 0;
        }

        return flags;
    }

    // The player's gate, walls and towers as a raid sees them: the highest level of each kind of defence of the town, the towers counted.
    internal static (byte Gate, byte Wall, byte Towers, bool Cauldron) TownFortifications(Simulation sim, GameWorld world)
    {
        int gate = 0;
        int wall = 0;
        int towers = 0;
        bool cauldron = false;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building b = buildings[i];
            if (b.Settlement != Building.PlayerSettlement || b.State == BuildingState.Constructing || Construction.LevelOf(sim.Content, b).Defense is not { } defense)
            {
                continue;
            }

            gate = defense.Kind == "gate" ? Math.Max(gate, b.Level) : gate;
            wall = defense.Kind == "wall" ? Math.Max(wall, b.Level) : wall;
            towers += defense.Kind == "tower" ? 1 : 0;
            cauldron |= defense.Kind == "gate" && Siege.SiegeWorks.TryGetCauldron(world, owners[i], out _);
        }

        return ((byte)Math.Min(byte.MaxValue, gate), (byte)Math.Min(byte.MaxValue, wall), (byte)Math.Min(byte.MaxValue, towers), cauldron);
    }

    // Garrison points read as fighters of the camp's level (the mean raid points of the units it fields).
    internal static int FightersOfPoints(ContentCatalog content, SettlementRecord camp, long points)
    {
        RaceDef race = FactionIds.RaceOf(content, camp.Faction);
        long sum = 0;
        int units = 0;
        foreach (ArmyEntryDef entry in race.Army)
        {
            if (entry.MinLevel <= camp.Level + 1 && content.TryGetId(entry.Unit, out DefId unit) && content.Get(unit) is UnitDef { Power: > 0, StructuresOnly: false, Engine: null } def)
            {
                sum += def.Power;
                units++;
            }
        }

        long mean = units == 0 ? 1 : Math.Max(1, sum / units);
        return (int)Math.Min(int.MaxValue, Math.Max(0, points) / mean);
    }

    private static bool HasCamp(GameWorld world, byte faction)
    {
        foreach (SettlementRecord s in world.Factions.Settlements)
        {
            if (s.Faction == faction && s.State != SettlementState.Destroyed && !s.IsSubjugated)
            {
                return true;
            }
        }

        return false;
    }
}
