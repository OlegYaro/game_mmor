using Core.Buildings;
using Core.Content;
using Core.Logging;
using Core.Raids;
using Core.Sim;

namespace Core.Factions;

/// <summary>Why a faction settlement gathered might (<see cref="CampGrowth"/>). Presentation and log only; append only.</summary>
public enum CampGrowthReason : byte
{
    /// <summary>Its raid came home with loot or killed residents of the player.</summary>
    Raid = 0,

    /// <summary>It took captives (wave 6).</summary>
    Capture = 1,

    /// <summary>The player paid it tribute (wave 6, К16: the orcs grow rich on it).</summary>
    Tribute = 2,
}

/// <summary>
/// The growth of a faction settlement (wave 2, ADR 0022; rewritten in wave 4a, Г6, Б16, 05_progression §4.2, 03_combat_design §8.1).
/// </summary>
/// <remarks>
/// <para><b>Might.</b> A successful raid (loads carried home, residents killed), captives and tribute add might
/// (<see cref="SettlementRecord.Might"/>, <see cref="CampGrowthDef"/>). A camp the player beats back gathers nothing.</para>
/// <para><b>Races without points</b> (<see cref="GrowsByPoints"/> false, the humans): the settlement reaches a level once its might
/// reaches the level's <see cref="SettlementLevelDef.Might"/>, even before the level's day (<see cref="FactionRules.LevelOf(RaceDef, SettlementRecord, long)"/>).</para>
/// <para><b>Races that grow by points</b> (the orcs, wave 4a): every settlement that is neither destroyed nor subjugated gets, in each hourly
/// part of the factions, its share of the day's <see cref="RaceDef.GrowthPermille"/> and <see cref="RaceDef.CraftPermille"/> thousandths
/// of its level's <see cref="SettlementLevelDef.TreasuryPerDay"/> as growth and craft points (<see cref="FactionRules.HourlyCredit"/>,
/// so a day credits exactly its amount); might adds as many growth points, at most <see cref="RaceDef.MightGrowthCapPerDay"/> a day
/// (крит. М10). The level is the highest of the one it has, the calendar's (<see cref="SettlementLevelDef.FromDay"/>, at most one level above
/// the player's readiness for war, <see cref="Raids.WarReadiness.CalendarCap"/>) and the last level whose <see cref="SettlementLevelDef.GrowthPoints"/>
/// it has and whose <see cref="SettlementLevelDef.MinReadiness"/> the player's readiness reached (<see cref="LevelOfPoints"/>; step 4, wave 4.4,
/// A3-01: in the place of the floor day). Technologies of the order with a player's era or readiness (<see cref="TechOrderDef.MinPlayerEra"/>,
/// <see cref="TechOrderDef.MinReadiness"/>) wait for them. A plundered settlement loses half its growth and craft points once per plunder. A settlement first seen
/// (a new game, or a save without the block, <see cref="CampGrowthState"/>) starts with the growth points of the level it has.</para>
/// <para><b>Technologies</b> (<see cref="Research"/>): with its craft points the settlement learns the technologies of its race's
/// <see cref="RaceDef.TechOrder"/> one by one: of those its level opens, whose requirements it knows and whose condition holds, it saves
/// for the one of the highest weight (1000, times each <see cref="TechWeightDef.Permille"/> whose signal its faction's intel of the
/// player's town shows, <see cref="SignalHolds"/>; ties go to the order), and learns it once the points reach its cost. Only what the
/// faction saw counts: no hidden knowledge. A subjugated settlement learns nothing.</para>
/// <para>Integers only, nothing rolls.</para>
/// </remarks>
public static class CampGrowth
{
    /// <summary>Signal: a gate of at least level N seen at the player's town (<c>gate_stage_N</c>).</summary>
    public const string GateSignal = "gate_stage";

    /// <summary>Signal: at least N shooters seen defending the player's town (<c>archers_on_wall_N</c>).</summary>
    public const string ArchersSignal = "archers_on_wall";

    /// <summary>Signal: stone walls seen at the player's town (walls above their first, wooden level).</summary>
    public const string StoneWallsSignal = "stone_walls";

    /// <summary>Signal: the player's army seen away in the field (<see cref="IntelRecord.ArmyAway"/>).</summary>
    public const string FieldSignal = "soldiers_in_field";

    /// <summary>Condition of a technology: fire is switched on (<see cref="SiegeBalanceDef.FireEnabled"/>).</summary>
    public const string FireNeed = "fire";

    private const int Permille = 1000;

    // The first level of the walls is the wooden palisade; every level above it is of stone (buildings.json wall).
    private const int FirstStoneWallLevel = 2;

    /// <summary>
    /// Adds <paramref name="might"/> to settlement <paramref name="settlement"/> (nothing for 0 or less, a missing, destroyed or
    /// subjugated settlement); for a race that grows by points it also adds as many growth points, up to the day's cap. The level follows
    /// in the next hourly part of the factions. True when it was added.
    /// </summary>
    public static bool Add(Simulation sim, GameWorld world, int settlement, long might, CampGrowthReason reason)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        if (might <= 0)
        {
            return false;
        }

        settlement = StrategicSettlements.HomeOf(world, settlement); // step 3b, wave 3б.8: a stand's raids grow its camp
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        for (int i = 0; i < settlements.Count; i++)
        {
            SettlementRecord s = settlements[i];
            if (s.Id != settlement || s.State == SettlementState.Destroyed || s.IsSubjugated)
            {
                continue; // wave 6: a subjugated camp gathers no might
            }

            settlements[i] = s with { Might = (int)Math.Min(int.MaxValue, s.Might + might) };
            int growth = AddMightGrowth(sim, world, s, might);
            sim.Log.Write(sim.Tick, LogLevel.Info, "factions", "Settlement {settlement} gathers {might} might ({reason}): {total}, {growth} growth points",
                LogField.Of("settlement", settlement), LogField.Of("might", might), LogField.Of("reason", reason.ToString()),
                LogField.Of("total", settlements[i].Might), LogField.Of("growth", growth));
            return true;
        }

        return false;
    }

    /// <summary>Captives taken by settlement <paramref name="settlement"/> (wave 6): <see cref="CampGrowthDef.PerCapture"/> each.</summary>
    public static bool AddCaptives(Simulation sim, GameWorld world, int settlement, int captives)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return Add(sim, world, settlement, (long)Math.Max(0, captives) * sim.Content.Raids.CampGrowth.PerCapture, CampGrowthReason.Capture);
    }

    /// <summary>
    /// Tribute of <paramref name="gold"/> paid to settlement <paramref name="settlement"/> (wave 6, К16): one might per
    /// <see cref="CampGrowthDef.TributeGoldPerMight"/> gold, the rest dropped.
    /// </summary>
    public static bool AddTribute(Simulation sim, GameWorld world, int settlement, int gold)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return Add(sim, world, settlement, Math.Max(0, gold) / sim.Content.Raids.CampGrowth.TributeGoldPerMight, CampGrowthReason.Tribute);
    }

    /// <summary>Index of the last level of <paramref name="race"/> whose <see cref="SettlementLevelDef.Might"/> is at most <paramref name="might"/>.</summary>
    public static int LevelOfMight(RaceDef race, long might)
    {
        ArgumentNullException.ThrowIfNull(race);
        int level = 0;
        for (int i = 1; i < race.SettlementLevels.Count; i++)
        {
            if (race.SettlementLevels[i].Might <= might)
            {
                level = i;
            }
        }

        return level;
    }

    /// <summary>True when the settlements of <paramref name="race"/> grow by points (wave 4a, Г6): it has a growth or craft share.</summary>
    public static bool GrowsByPoints(RaceDef race)
    {
        ArgumentNullException.ThrowIfNull(race);
        return race.CampBudgetPermille > 0 && (race.GrowthPermille > 0 || race.CraftPermille > 0);
    }

    /// <summary>
    /// Index of the last level of <paramref name="race"/> that <paramref name="points"/> growth points reach at the player's readiness for war
    /// <paramref name="readiness"/> (step 4, wave 4.4, A3-01: it took the place of the floor day): its <see cref="SettlementLevelDef.GrowthPoints"/> are
    /// set and at most the points, and its <see cref="SettlementLevelDef.MinReadiness"/> has come.
    /// </summary>
    public static int LevelOfPoints(RaceDef race, long points, int readiness)
    {
        ArgumentNullException.ThrowIfNull(race);
        int level = 0;
        for (int i = 1; i < race.SettlementLevels.Count; i++)
        {
            SettlementLevelDef def = race.SettlementLevels[i];
            if (def.GrowthPoints > 0 && def.GrowthPoints <= points && def.MinReadiness <= readiness)
            {
                level = i;
            }
        }

        return level;
    }

    /// <summary>
    /// True when settlement <paramref name="settlement"/> (−1: none, by its level only) of <paramref name="race"/> at level index
    /// <paramref name="level"/> knows <paramref name="technology"/>: its race and level do (<see cref="RaceDef.Knows"/>), or it has learned it.
    /// </summary>
    public static bool Knows(Simulation sim, int settlement, RaceDef race, int level, string technology)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(race);
        if (race.Knows(level, technology))
        {
            return true;
        }

        if (sim.World is not { } world || !world.Factions.CampGrowth.TryGet(StrategicSettlements.HomeOf(world, settlement), out CampGrowthRecord record))
        {
            return false;
        }

        IReadOnlyList<TechOrderDef> order = race.TechOrderList;
        for (int i = 0; i < order.Count; i++)
        {
            if (string.Equals(order[i].Id, technology, StringComparison.Ordinal) && record.KnowsIndex(i))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The technology settlement <paramref name="settlement"/> saves its craft points for now (see the class remarks), or null when it learns
    /// nothing (subjugated, destroyed, a race without points, nothing left its level opens).
    /// </summary>
    public static TechOrderDef? TargetOf(Simulation sim, SettlementRecord settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        RaceDef race = FactionIds.RaceOf(sim.Content, settlement.Faction);
        if (sim.World is not { } world || settlement.State == SettlementState.Destroyed || settlement.IsSubjugated || !GrowsByPoints(race))
        {
            return null;
        }

        world.Factions.CampGrowth.TryGet(settlement.Id, out CampGrowthRecord? record);
        world.Factions.Intel.TryGet(settlement.Faction, Building.PlayerSettlement, out IntelRecord? intel);
        int at = Target(sim, race, settlement, record?.Known ?? 0, intel, Construction.CurrentEra(sim).Order, WarReadiness.Of(sim));
        return at < 0 ? null : race.TechOrderList[at];
    }

    /// <summary>
    /// True when <paramref name="signal"/> holds in <paramref name="intel"/> (what a faction saw of the player's town; null: nothing):
    /// <c>gate_stage_N</c> a gate of level N or more, <c>archers_on_wall_N</c> N shooters or more, <c>stone_walls</c> walls above the
    /// wooden level, <c>soldiers_in_field</c> the army away. An unknown signal never holds.
    /// </summary>
    public static bool SignalHolds(string signal, IntelRecord? intel)
    {
        ArgumentNullException.ThrowIfNull(signal);
        if (intel is null)
        {
            return false;
        }

        if (string.Equals(signal, StoneWallsSignal, StringComparison.Ordinal))
        {
            return intel.WallLevel >= FirstStoneWallLevel;
        }

        if (string.Equals(signal, FieldSignal, StringComparison.Ordinal))
        {
            return intel.ArmyAway;
        }

        return Threshold(signal, GateSignal) is { } gate ? intel.GateLevel >= gate
            : Threshold(signal, ArchersSignal) is { } archers && intel.Shooters >= archers;
    }

    /// <summary>True when <paramref name="signal"/> is one <see cref="SignalHolds"/> reads.</summary>
    public static bool IsKnownSignal(string signal)
    {
        ArgumentNullException.ThrowIfNull(signal);
        return string.Equals(signal, StoneWallsSignal, StringComparison.Ordinal) || string.Equals(signal, FieldSignal, StringComparison.Ordinal)
            || Threshold(signal, GateSignal) is not null || Threshold(signal, ArchersSignal) is not null;
    }

    /// <summary>
    /// The hourly credit of settlement <paramref name="s"/> of <paramref name="race"/> (wired in the hourly part of the factions, before its
    /// level): a plunder not yet paid for halves its points, then the hour's share of its growth and craft points is added. Returns its growth
    /// points, or −1 for a race that does not grow by points.
    /// </summary>
    internal static int CreditHour(Simulation sim, GameWorld world, SettlementRecord s, RaceDef race, long hours)
    {
        if (!GrowsByPoints(race))
        {
            return -1;
        }

        CampGrowthRecord record = RecordOf(world, race, s);
        int growth = record.Growth;
        int craft = record.Craft;
        long mark = record.PlunderMark;
        if (s.State == SettlementState.Plundered && mark != s.StateUntilTick)
        {
            growth /= 2; // 05_progression §4.2: a plundered camp loses half its points, once per plunder
            craft /= 2;
            mark = s.StateUntilTick;
            sim.Log.Write(sim.Tick, LogLevel.Info, "factions", "Settlement {settlement} is plundered: growth {growth}, craft {craft}",
                LogField.Of("settlement", s.Id), LogField.Of("growth", growth), LogField.Of("craft", craft));
        }

        long treasury = race.SettlementLevels[s.Level].TreasuryPerDay;
        growth = (int)Math.Min(int.MaxValue, growth + FactionRules.HourlyCredit(treasury * race.GrowthPermille, hours));
        craft = (int)Math.Min(int.MaxValue, craft + FactionRules.HourlyCredit(treasury * race.CraftPermille, hours));
        world.Factions.CampGrowth.Set(record with { Growth = growth, Craft = craft, PlunderMark = mark });
        return growth;
    }

    /// <summary>
    /// The hour's research of settlement <paramref name="s"/> of <paramref name="race"/> (wired in the hourly part of the factions, after its
    /// level): it learns the technology it saves for once its craft points reach the cost; only one the player's era of order
    /// <paramref name="era"/> and readiness for war <paramref name="readiness"/> allow (step 4, wave 4.4, <see cref="WarReadiness.Allows(ContentCatalog,
    /// TechOrderDef, int, int)"/>). True when it learned one.
    /// </summary>
    internal static bool Research(Simulation sim, GameWorld world, SettlementRecord s, RaceDef race, int era, int readiness)
    {
        if (!GrowsByPoints(race) || s.State == SettlementState.Destroyed || s.IsSubjugated || !world.Factions.CampGrowth.TryGet(s.Id, out CampGrowthRecord record))
        {
            return false;
        }

        world.Factions.Intel.TryGet(s.Faction, Building.PlayerSettlement, out IntelRecord? intel);
        int at = Target(sim, race, s, record.Known, intel, era, readiness);
        if (at < 0 || record.Craft < race.TechOrderList[at].Cost)
        {
            return false;
        }

        TechOrderDef tech = race.TechOrderList[at];
        world.Factions.CampGrowth.Set(record with { Craft = record.Craft - tech.Cost, Known = record.Known | (1UL << at) });
        sim.Log.Write(sim.Tick, LogLevel.Info, "factions", "Settlement {settlement} learns {technology} for {cost} craft points",
            LogField.Of("settlement", s.Id), LogField.Of("technology", tech.Id), LogField.Of("cost", tech.Cost));
        return true;
    }

    // The record of a settlement, or a fresh one with the growth points of the level it has (a new game, a save without the block).
    private static CampGrowthRecord RecordOf(GameWorld world, RaceDef race, SettlementRecord s) =>
        world.Factions.CampGrowth.TryGet(s.Id, out CampGrowthRecord record) ? record
            : new CampGrowthRecord(s.Id, race.SettlementLevels[s.Level].GrowthPoints, 0, 0, FactionTable.Never, 0, FactionTable.Never);

    // Might's growth points, up to the day's cap (0: no cap); returns those added.
    private static int AddMightGrowth(Simulation sim, GameWorld world, SettlementRecord s, long might)
    {
        RaceDef race = FactionIds.RaceOf(sim.Content, s.Faction);
        if (!GrowsByPoints(race))
        {
            return 0;
        }

        CampGrowthRecord record = RecordOf(world, race, s);
        long day = sim.Now.Day;
        int today = record.MightDay == day ? record.MightToday : 0;
        long room = race.MightGrowthCapPerDay > 0 ? Math.Max(0, race.MightGrowthCapPerDay - today) : int.MaxValue;
        int add = (int)Math.Min(might, room);
        world.Factions.CampGrowth.Set(record with
        {
            Growth = (int)Math.Min(int.MaxValue, (long)record.Growth + add),
            MightDay = day,
            MightToday = (int)Math.Min(int.MaxValue, (long)today + add),
        });
        return add;
    }

    // The index of the technology of the highest weight a settlement may learn now (step 4, wave 4.4: the player's era and readiness allow it), or −1.
    private static int Target(Simulation sim, RaceDef race, SettlementRecord s, ulong known, IntelRecord? intel, int era, int readiness)
    {
        IReadOnlyList<TechOrderDef> order = race.TechOrderList;
        int best = -1;
        long bestWeight = 0;
        for (int i = 0; i < order.Count && i < CampGrowthState.MaxTechnologies; i++)
        {
            TechOrderDef tech = order[i];
            if ((known & (1UL << i)) != 0 || tech.MinLevel > s.Level + 1 || !NeedHolds(sim, tech.Needs) || race.Knows(s.Level, tech.Id)
                || !WarReadiness.Allows(sim.Content, tech, era, readiness) || !RequirementsKnown(race, s.Level, order, known, tech))
            {
                continue;
            }

            long weight = Permille;
            foreach (TechWeightDef w in tech.Weights ?? [])
            {
                weight = SignalHolds(w.Signal, intel) ? weight * w.Permille / Permille : weight;
            }

            if (best < 0 || weight > bestWeight)
            {
                (best, bestWeight) = (i, weight);
            }
        }

        return best;
    }

    private static bool RequirementsKnown(RaceDef race, int level, IReadOnlyList<TechOrderDef> order, ulong known, TechOrderDef tech)
    {
        foreach (string required in tech.Requires)
        {
            bool has = race.Knows(level, required);
            for (int j = 0; j < order.Count && j < CampGrowthState.MaxTechnologies && !has; j++)
            {
                has = string.Equals(order[j].Id, required, StringComparison.Ordinal) && (known & (1UL << j)) != 0;
            }

            if (!has)
            {
                return false;
            }
        }

        return true;
    }

    private static bool NeedHolds(Simulation sim, string? need) =>
        need is null || (string.Equals(need, FireNeed, StringComparison.Ordinal) && sim.Content.Siege.FireEnabled);

    // N of "<prefix>_N", or null.
    private static int? Threshold(string signal, string prefix) =>
        signal.Length > prefix.Length + 1 && signal.StartsWith(prefix, StringComparison.Ordinal) && signal[prefix.Length] == '_'
            && int.TryParse(signal.AsSpan(prefix.Length + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n)
            ? n
            : null;
}
