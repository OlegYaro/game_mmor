using Core.Content;
using Core.Logging;
using Core.Sim;
using Core.WorldGen;

namespace Core.Factions;

/// <summary>
/// The factions on the strategic layer (ADR 0014 a, в; FR-FAC-01…04, 09). Slice C1: the table is set up at a new game and
/// after loading a table that is not set up (settlements from the generated sites, no anger, no modifiers, the grace
/// period), and the hourly part runs in the first tick of every game hour: spent relation modifiers are dropped, settlements
/// grow by the day, garrisons regrow and treasuries fill up to their cap. Slice C3 adds anger and the raid decision to the
/// hourly part (<see cref="Raids.RaidDecision"/>) and the parties' events in every tick (<see cref="Raids.RaidParty"/>);
/// C6 materializes the settlements. The raid part rolls from the <c>factions</c> stream; the rest rolls nothing.
/// </summary>
public static class FactionRules
{
    private const string Category = "factions";
    private const int Permille = 1000;

    /// <summary>
    /// The <c>factions</c> system (<see cref="FactionSystem"/>): nothing without a world or before the table is set up; the
    /// hourly part in the first tick of every game hour.
    /// </summary>
    internal static void Update(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Factions.IsSetUp)
        {
            return;
        }

        CalendarDate now = sim.Now;
        if (sim.Calendar.FirstTickOf(now.Day, now.Hour) == sim.Tick)
        {
            RunHour(sim, world, now);
            Raids.RaidDecision.RunHour(sim, world);
        }

        if (world.Factions.PartiesList.Count > 0)
        {
            Raids.RaidParty.UpdateStrategic(sim, world);
        }

        SettlementMaterializer.Update(sim, world); // slice C6: camps come onto the map and leave it
    }

    /// <summary>
    /// Called once by <see cref="Simulation.CreateNewGame(ContentCatalog, NewGameOptions, Logging.SimLog?)"/> after the hero
    /// exists: sets the table up with the grace period of <see cref="FactionBalanceDef.GraceDays"/> days.
    /// </summary>
    internal static void InitializeNewGame(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is { } world)
        {
            SetUp(sim, world, (long)sim.Content.Factions.GraceDays * sim.Calendar.TicksPerDay);
        }
    }

    /// <summary>
    /// Called by <see cref="Simulation.Restore"/> after every part of a game is loaded: a table that is not set up (saves from
    /// before v10 and from C0 builds) is set up as at a new game, with a grace period up to
    /// <c>max(graceDays, load tick + loadGraceDays)</c> (ADR 0014 е). A set-up table stays as it is.
    /// </summary>
    internal static void AfterLoad(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || world.Factions.IsSetUp)
        {
            return;
        }

        FactionBalanceDef balance = sim.Content.Factions;
        long ticksPerDay = sim.Calendar.TicksPerDay;
        SetUp(sim, world, Math.Max(balance.GraceDays * ticksPerDay, sim.Tick + (balance.LoadGraceDays * ticksPerDay)));
    }

    /// <summary>
    /// True when factions <paramref name="a"/> and <paramref name="b"/> fight each other: different factions whose relation
    /// (<see cref="RelationRules.Get"/>) is at or below <see cref="FactionBalanceDef.HostileRelation"/>, or one of which has a
    /// party on the map (engaged or retreating) against the other.
    /// </summary>
    public static bool IsHostile(Simulation sim, int a, int b)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return a != b && (RelationRules.Get(sim, a, b) <= sim.Content.Factions.HostileRelation || FightGoingOn(sim, a, b));
    }

    /// <summary>
    /// The settlements of a new table: per AI faction, the <see cref="RaceDef.MaxSettlements"/> sites of its race nearest to
    /// <paramref name="start"/> (key: squared distance, row, column), numbered from <see cref="FactionTable.FirstSettlementId"/>
    /// in the order (faction, squared distance, row, column); each at the level of <paramref name="day"/> with a full garrison
    /// and an empty treasury. Sites of factions without a race are left out.
    /// </summary>
    internal static List<SettlementRecord> PlaceSettlements(ContentCatalog content, IReadOnlyList<SettlementSite> sites, StartPoint start, long day)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(sites);
        var settlements = new List<SettlementRecord>();
        var candidates = new List<(long Distance, int Y, int X)>();
        for (int faction = FactionIds.Player + 1; faction < FactionIds.Count(content); faction++)
        {
            RaceDef race = FactionIds.RaceOf(content, faction);
            candidates.Clear();
            foreach (SettlementSite site in sites)
            {
                if (WorldNames.Factions.Contains(site.Faction) && string.Equals(WorldNames.ToName(site.Faction), race.Id, StringComparison.Ordinal))
                {
                    long dx = site.X - start.X;
                    long dy = site.Y - start.Y;
                    candidates.Add(((dx * dx) + (dy * dy), site.Y, site.X));
                }
            }

            candidates.Sort();
            int level = LevelOfDay(race, day);
            foreach ((_, int y, int x) in candidates.Take(race.MaxSettlements))
            {
                int id = FactionTable.FirstSettlementId + settlements.Count;
                settlements.Add(new SettlementRecord(id, (byte)faction, x, y, level, race.SettlementLevels[level].Garrison, 0, SettlementState.Strategic,
                    FactionTable.Never, AssaultMode.None, FactionTable.Never));
            }
        }

        return settlements;
    }

    /// <summary>Index of the last level of <paramref name="race"/> whose <see cref="SettlementLevelDef.FromDay"/> is at most <paramref name="day"/>.</summary>
    public static int LevelOfDay(RaceDef race, long day)
    {
        ArgumentNullException.ThrowIfNull(race);
        int level = 0;
        for (int i = 1; i < race.SettlementLevels.Count; i++)
        {
            if (race.SettlementLevels[i].FromDay <= day)
            {
                level = i;
            }
        }

        return level;
    }

    /// <summary>
    /// What a daily amount of <paramref name="perDayPermille"/> thousandths credits in the hour that ends after
    /// <paramref name="hours"/> game hours (from 1): the whole amounts of the running total, so 24 hours credit exactly the
    /// daily amount when it is whole and nothing is lost to rounding.
    /// </summary>
    public static long HourlyCredit(long perDayPermille, long hours)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(perDayPermille);
        ArgumentOutOfRangeException.ThrowIfLessThan(hours, 1);
        const long Scale = (long)Calendar.HoursPerDay * Permille;
        return (perDayPermille * hours / Scale) - (perDayPermille * (hours - 1) / Scale);
    }

    private static void SetUp(Simulation sim, GameWorld world, long graceUntilTick)
    {
        ContentCatalog content = sim.Content;
        FactionTable table = world.Factions;
        table.GraceUntilTick = graceUntilTick;
        table.NextPartyId = FactionTable.FirstPartyId;
        table.StatesList.Clear();
        for (int faction = FactionIds.Player + 1; faction < FactionIds.Count(content); faction++)
        {
            table.StatesList.Add(FactionState.Fresh((byte)faction));
        }

        table.RelationsList.Clear();
        table.RelationsList.AddRange(RelationRules.FreshPairs(content));
        table.SettlementsList.Clear();
        table.SettlementsList.AddRange(PlaceSettlements(content, world.Map.SettlementSites, world.Map.Start, sim.Now.Day));
        table.PartiesList.Clear();

        for (int faction = FactionIds.Player + 1; faction < FactionIds.Count(content); faction++)
        {
            RaceDef race = FactionIds.RaceOf(content, faction);
            int count = table.SettlementsList.Count(s => s.Faction == faction);
            if (count == 0 && race.Raids)
            {
                sim.Log.Write(sim.Tick, LogLevel.Warning, Category, "No settlement site of {race} on this map: it sends no raids",
                    LogField.Of("race", race.Id));
            }
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, Category, "Factions set up: {settlements} settlements, grace until tick {grace}",
            LogField.Of("settlements", table.SettlementsList.Count), LogField.Of("grace", graceUntilTick));
    }

    private static void RunHour(Simulation sim, GameWorld world, CalendarDate now)
    {
        FactionTable table = world.Factions;
        RelationRules.DropSpent(sim, table);

        long hours = (now.Day * Calendar.HoursPerDay) + now.Hour;
        int capDays = sim.Content.Factions.TreasuryCapDays;
        List<SettlementRecord> settlements = table.SettlementsList;
        for (int i = 0; i < settlements.Count; i++)
        {
            SettlementRecord s = settlements[i];
            if (s.State == SettlementState.Destroyed)
            {
                continue;
            }

            RaceDef race = FactionIds.RaceOf(sim.Content, s.Faction);
            int level = Math.Max(s.Level, LevelOfDay(race, now.Day));
            SettlementLevelDef def = race.SettlementLevels[level];
            int garrison = s.Garrison;
            if (s.State != SettlementState.Active && garrison < def.Garrison)
            {
                long credit = HourlyCredit((long)def.Garrison * def.GarrisonRegenPermillePerDay, hours);
                garrison = (int)Math.Min(def.Garrison, garrison + credit);
            }

            long treasuryCap = (long)def.TreasuryPerDay * capDays;
            int treasury = s.Treasury;
            if (treasury < treasuryCap)
            {
                treasury = (int)Math.Min(treasuryCap, treasury + HourlyCredit((long)def.TreasuryPerDay * Permille, hours));
            }

            SettlementState state = s.State;
            long until = s.StateUntilTick;
            if (state == SettlementState.Plundered && until != FactionTable.Never && sim.Tick >= until)
            {
                state = SettlementState.Strategic;
                until = FactionTable.Never;
            }

            SettlementRecord next = s with { Level = level, Garrison = garrison, Treasury = treasury, State = state, StateUntilTick = until };
            if (next != s)
            {
                settlements[i] = next;
                if (level > s.Level)
                {
                    FactionEvents.SettlementGrew(sim, world, next, s.Level);
                }
            }
        }
    }

    // True when a party of one side is on the map (engaged or retreating) against the other.
    private static bool FightGoingOn(Simulation sim, int a, int b)
    {
        if (sim.World is not { } world)
        {
            return false;
        }

        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.State is not (PartyState.Engaged or PartyState.Retreating))
            {
                continue;
            }

            int defender = party.Target == Buildings.Building.PlayerSettlement ? FactionIds.Player
                : StrategicSettlements.TryGet(world, party.Target, out SettlementRecord target) ? target.Faction : -1;
            if ((party.Faction == a && defender == b) || (party.Faction == b && defender == a))
            {
                return true;
            }
        }

        return false;
    }
}
