using Core.Buildings;
using Core.Content;
using Core.Factions;
using Core.Sim;

namespace Core.Raids;

/// <summary>Where the next raid on the player stands (<see cref="RaidForecast"/>).</summary>
public enum RaidOutlook : byte
{
    /// <summary>No faction gathers anger against the player now: peaceful difficulty, no raiding race left on the map, or every raiding faction is above the hostile line.</summary>
    Calm = 0,

    /// <summary>The grace period of a new game: no anger before <see cref="RaidForecast.GraceEndTick"/> or before the settlement has <see cref="FactionBalanceDef.GraceResidents"/> residents.</summary>
    Grace = 1,

    /// <summary>A raiding faction's anger grows; <see cref="RaidForecast.ArrivalTick"/> is the earliest arrival at today's pace.</summary>
    Brewing = 2,

    /// <summary>A raid (or a retaliation) is decided or planned and on its way; <see cref="RaidForecast.ArrivalTick"/> is when it comes.</summary>
    Coming = 3,

    /// <summary>A raid is on the player's map now.</summary>
    OnMap = 4,
}

/// <summary>
/// The strategic warning of the raids (wave 1a, critic K1, findings ONB-014, ONB-027): how soon the orcs come, from the same
/// rules that decide the raid (<see cref="RaidDecision"/>, <see cref="RaidParty"/>), so the game can say days ahead "the orcs
/// notice you: a raid in about N days" and not only the last 3 game hours. Read-only, computed on demand; never rolls a random
/// number and never changes the state.
/// </summary>
/// <param name="Outlook">Where the next raid stands.</param>
/// <param name="Faction">The faction of the earliest raid (0 when <see cref="RaidOutlook.Calm"/>).</param>
/// <param name="ArrivalTick">
/// When it comes: known for <see cref="RaidOutlook.Coming"/> (the party's arrival, or the earliest one for a raid only decided
/// later); for <see cref="RaidOutlook.Brewing"/> and <see cref="RaidOutlook.Grace"/> the earliest arrival if the anger keeps its
/// pace of this hour (wealth grows, so the real one is rarely later); −1 when it cannot be told (calm, too few residents, on the map).
/// </param>
/// <param name="GraceEndTick">The end of the grace period in ticks (<see cref="FactionTable.GraceUntilTick"/>, or the first raid's floor of a small settlement, <see cref="RaidDecision.FirstRaidTick"/>), or −1 after it.</param>
/// <param name="ResidentsNeeded">Residents still missing before any anger grows (<see cref="FactionBalanceDef.GraceResidents"/>), 0 when enough.</param>
/// <param name="AngerPermille">The anger of that faction against its threshold, 0–1000 (the threshold of the cycle, or the lowest it can roll).</param>
/// <param name="Engines">
/// Wave 4a (Б17): siege engines in the coming raid, by unit in unit order, once its warning is out (the herald tells the composition,
/// <see cref="PartyRecord.WarnTick"/>); empty before it and for any other outlook.
/// </param>
/// <param name="Gathering">Wave 4a (Б17): true while the coming raid still gathers at its camp (its fire burns there, <see cref="SettlementMaterializer.GatheringFirePermille"/>).</param>
public sealed record RaidForecast(RaidOutlook Outlook, byte Faction, long ArrivalTick, long GraceEndTick, int ResidentsNeeded, int AngerPermille,
    IReadOnlyList<PartyUnitCount>? Engines = null, bool Gathering = false)
{
    /// <summary>The engines of <see cref="Engines"/>, never null.</summary>
    public IReadOnlyList<PartyUnitCount> EngineList => Engines ?? [];

    /// <inheritdoc />
    public bool Equals(RaidForecast? other) =>
        other is not null && Outlook == other.Outlook && Faction == other.Faction && ArrivalTick == other.ArrivalTick && GraceEndTick == other.GraceEndTick
        && ResidentsNeeded == other.ResidentsNeeded && AngerPermille == other.AngerPermille && EngineList.SequenceEqual(other.EngineList) && Gathering == other.Gathering;

    /// <inheritdoc />
    public override int GetHashCode() => (((((int)Outlook * 31) + Faction) * 31) + (int)ArrivalTick) * 31 + (EngineList.Count * 2) + (Gathering ? 1 : 0);

    private const int Permille = 1000;

    /// <summary>Nothing to tell.</summary>
    public static RaidForecast Calm { get; } = new(RaidOutlook.Calm, 0, -1, -1, 0, 0);

    /// <summary>The forecast of <paramref name="sim"/> now.</summary>
    public static RaidForecast Of(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Factions.IsSetUp)
        {
            return Calm;
        }

        ContentCatalog content = sim.Content;
        RaidBalanceDef raids = content.Raids;
        if (Coming(sim, world) is { } coming)
        {
            return coming;
        }

        int interval = raids.DifficultyOf(sim.Difficulty).IntervalPermille;
        if (interval == 0)
        {
            return Calm;
        }

        long graceUntil = Math.Max(world.Factions.GraceUntilTick, RaidDecision.FirstRaidTick(sim, world));
        long graceEnd = sim.Tick < graceUntil ? graceUntil : -1;
        int residentsNeeded = Math.Max(0, content.Factions.GraceResidents - Construction.SettlementPopulation(sim));
        long wealth = -1;
        RaidForecast? best = null;
        foreach (FactionState state in world.Factions.States)
        {
            if (!FactionIds.IsAi(content, state.Faction) || !FactionIds.RaceOf(content, state.Faction).Raids || !HasSettlement(world, state.Faction))
            {
                continue;
            }

            int relation = RelationRules.Get(sim, FactionIds.Player, state.Faction);
            if (relation > content.Factions.HostileRelation)
            {
                continue;
            }

            if (wealth < 0)
            {
                wealth = RaidDecision.GoodsWealth(sim);
            }

            int threshold = ThresholdOf(raids, state);
            int angerPermille = (int)Math.Clamp((long)state.Anger * Permille / threshold, 0, Permille);
            long arrival = OrdinaryArrival(sim, world, state, relation, wealth);

            // Step 4, wave 4.3 (A2-28, AX66 (в)): the first raid's lesson comes at its hour nearest to the ordinary raid's arrival, a day after
            // its decision at the earliest.
            if (arrival >= 0 && FirstRaidLesson.Plans(content, world))
            {
                arrival = Math.Max(FirstRaidLesson.TargetArrival(sim, arrival), FirstRaidLesson.ArrivalAt(sim, sim.Tick + FirstRaidLesson.RumourTicks(sim)));
            }

            RaidOutlook outlook = graceEnd >= 0 || residentsNeeded > 0 ? RaidOutlook.Grace : RaidOutlook.Brewing;
            var candidate = new RaidForecast(outlook, state.Faction, arrival, graceEnd, residentsNeeded, angerPermille);
            if (best is null || Earlier(candidate, best))
            {
                best = candidate;
            }
        }

        return best ?? Calm;
    }

    // The anger threshold of the faction's cycle, or the lowest a roll gives before it is rolled.
    private static int ThresholdOf(RaidBalanceDef raids, FactionState state) => state.CycleThreshold != FactionTable.NoThreshold
        ? state.CycleThreshold
        : (int)Math.Max(1, (long)raids.AngerThreshold * (Permille - raids.ThresholdSpreadPermille) / Permille);

    /// <summary>
    /// When the ordinary raid of <paramref name="state"/>'s faction would arrive at relation <paramref name="relation"/> and goods wealth
    /// <paramref name="wealth"/>, as the decision would come: its anger grows in the first tick of every hour after this one once the grace and
    /// the cooldown are over; the party then gathers and marches at least as long as the warning lasts, and never comes sooner than the gap after
    /// the last raid. −1 when nothing grows (no raids on the difficulty, no anger gain, too few residents). Read only.
    /// </summary>
    internal static long OrdinaryArrival(Simulation sim, GameWorld world, FactionState state, int relation, long wealth)
    {
        ContentCatalog content = sim.Content;
        RaidBalanceDef raids = content.Raids;
        int interval = raids.DifficultyOf(sim.Difficulty).IntervalPermille;
        long gain = interval == 0 ? 0 : RaidDecision.AngerGain(content, relation, wealth, interval);
        if (gain <= 0 || Construction.SettlementPopulation(sim) < content.Factions.GraceResidents)
        {
            return -1;
        }

        long graceUntil = Math.Max(world.Factions.GraceUntilTick, RaidDecision.FirstRaidTick(sim, world));
        long lastEnd = FactionTable.Never;
        foreach (FactionState other in world.Factions.States)
        {
            lastEnd = Math.Max(lastEnd, other.LastRaidEndTick);
        }

        long from = Math.Max(sim.Tick + 1, Math.Max(graceUntil, state.CooldownUntilTick));
        long hours = Math.Max(1, (Math.Max(0, ThresholdOf(raids, state) - state.Anger) + gain - 1) / gain);
        long decision = RaidHourTick(sim, from, hours - 1);
        long arrival = decision + raids.GatherTicks + raids.WarningTicks;
        return lastEnd == FactionTable.Never ? arrival : Math.Max(arrival, lastEnd + raids.MinArrivalGapTicks);
    }

    // Wave 3: like HourTick, counting only the hours of days on which raids are decided (no winter); the hour lands on such a day.
    // Whole years are skipped at once (a year has the same raid days every time), so the walk is at most a year of days.
    private static long RaidHourTick(Simulation sim, long from, long after)
    {
        Calendar calendar = sim.Calendar;
        long tick = HourTick(calendar, from, 0);
        long left = after;
        int year = calendar.DaysPerYear;
        long raidDays = 0;
        for (int d = 0; d < year; d++)
        {
            raidDays += Economy.Seasons.OfDay(sim, d).Raids ? 1 : 0;
        }

        if (raidDays == 0)
        {
            return HourTick(calendar, from, after);
        }

        long perYear = raidDays * Calendar.HoursPerDay;
        if (left >= perYear)
        {
            long years = left / perYear;
            left -= years * perYear;
            tick += years * year * (long)calendar.TicksPerDay;
        }

        for (int guard = 0; guard <= (2 * year) + 2; guard++)
        {
            CalendarDate date = calendar.At(tick);
            if (!Economy.Seasons.OfDay(sim, date.Day).Raids)
            {
                tick = calendar.FirstTickOf(date.Day + 1, 0);
                continue;
            }

            long inDay = Calendar.HoursPerDay - date.Hour - 1;
            if (left <= inDay)
            {
                return HourTick(calendar, tick, left);
            }

            left -= inDay + 1;
            tick = calendar.FirstTickOf(date.Day + 1, 0);
        }

        return HourTick(calendar, from, after);
    }

    // The first tick of the hour that comes "after" hours past the first hour starting at or after tick "from".
    private static long HourTick(Calendar calendar, long from, long after)
    {
        CalendarDate date = calendar.At(from);
        long first = calendar.FirstTickOf(date.Day, date.Hour);
        if (first < from)
        {
            first = calendar.FirstTickOf(date.Day, date.Hour + 1);
        }

        CalendarDate start = calendar.At(first);
        long hour = (start.Day * Calendar.HoursPerDay) + start.Hour + after;
        return calendar.FirstTickOf(hour / Calendar.HoursPerDay, (int)(hour % Calendar.HoursPerDay));
    }

    // A raid already decided, planned or on the map (one at a time).
    private static RaidForecast? Coming(Simulation sim, GameWorld world)
    {
        RaidBalanceDef raids = sim.Content.Raids;
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target != Building.PlayerSettlement || party.State == PartyState.Returning)
            {
                continue;
            }

            return party.State switch
            {
                PartyState.Engaged or PartyState.Retreating => new RaidForecast(RaidOutlook.OnMap, party.Faction, -1, -1, 0, Permille),
                // A planned retaliation is decided at its tick and then gathers and marches like a raid.
                PartyState.Scheduled => new RaidForecast(RaidOutlook.Coming, party.Faction, party.DecisionTick + raids.GatherTicks + raids.WarningTicks, -1, 0, Permille),
                _ => new RaidForecast(RaidOutlook.Coming, party.Faction, party.ArriveTick, -1, 0, Permille,
                    sim.Tick >= party.WarnTick ? EnginesOf(sim.Content, party) : null, party.State == PartyState.Gathering),
            };
        }

        return null;
    }

    /// <summary>
    /// The sentinel's hint (wave 2b, plan §2.C «куда поставить стражников»): for the first announced raid on the player with the
    /// habit «weak wall» (<see cref="RaidHabit.WeakWall"/>) that has not arrived yet, the wall tile it would storm if it arrived now
    /// (<see cref="Siege.ISiegeHooks.WeakestWall"/>, the same rating the raid uses on arrival, so guards sent there move it), its
    /// arrival and the side of the wall; null without such a raid or without a wall. Read only: no roll, no state change. A hint
    /// for the player, never an order.
    /// </summary>
    public static RaidWeakSpot? WeakSpotOf(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return null;
        }

        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target != Building.PlayerSettlement || party.Habit != RaidHabit.WeakWall || party.EntryTile < 0
                || party.State is not (PartyState.Gathering or PartyState.Marching) || sim.Tick < party.WarnTick)
            {
                continue;
            }

            int tile = world.SiegeHooks.WeakestWall(sim, Building.PlayerSettlement, party.EntryTile);
            return tile < 0 ? null : new RaidWeakSpot(party.Id, tile, party.ArriveTick, RaidParty.DirectionFromCenter(sim, world, tile));
        }

        return null;
    }

    // The siege engines of a party's composition (wave 4a, Б17), in its order.
    private static List<PartyUnitCount> EnginesOf(ContentCatalog content, PartyRecord party) =>
        [.. party.Composition.Where(c => content.Get(c.Unit) is UnitDef { Engine: not null })];

    // The earlier of two forecasts: a known arrival before an unknown one, then the earlier tick, then the angrier faction.
    private static bool Earlier(RaidForecast a, RaidForecast b)
    {
        if ((a.ArrivalTick >= 0) != (b.ArrivalTick >= 0))
        {
            return a.ArrivalTick >= 0;
        }

        return a.ArrivalTick != b.ArrivalTick ? a.ArrivalTick < b.ArrivalTick : a.AngerPermille > b.AngerPermille;
    }

    // The faction has a settlement that is neither destroyed nor subjugated (like RaidDecision: without one it has nobody to raid with).
    private static bool HasSettlement(GameWorld world, byte faction)
    {
        foreach (SettlementRecord settlement in world.Factions.Settlements)
        {
            if (settlement.Faction == faction && settlement.State != SettlementState.Destroyed && !settlement.IsSubjugated)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>Where an announced «weak wall» raid would put its ladders (wave 2b, <see cref="RaidForecast.WeakSpotOf"/>).</summary>
/// <param name="PartyId">The raid's party.</param>
/// <param name="WallTile">The wall tile it would storm.</param>
/// <param name="ArriveTick">When the raid arrives.</param>
/// <param name="Direction">The side of the settlement the tile is on.</param>
public readonly record struct RaidWeakSpot(int PartyId, int WallTile, long ArriveTick, CompassDirection Direction);
