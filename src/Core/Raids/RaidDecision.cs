using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Factions;
using Core.Heroes;
using Core.Logging;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// The raid decision (FR-WAR-05, <c>docs/research/raid-decision.md</c>, ADR 0014; slice C3; model V1-C of wave 2, ADR 0022):
/// every game hour each evil faction gathers anger towards the player, and once it reaches the threshold of the cycle a raid
/// party sets out (<see cref="RaidParty"/>). Also the player's goods wealth (what calls the raids, V1-C: how often), the raid
/// points of a camp (how big), the habit, the grace period, the adaptation and the retaliation that a destroyed settlement
/// plans (e2).
/// </summary>
/// <remarks>
/// <para>In the first tick of an hour (after the settlements grew) a faction whose race raids gains no anger while the
/// difficulty has no raids (<see cref="RaidDifficultyDef.IntervalPermille"/> 0), during the grace period
/// (<see cref="IsInGrace"/>: before <see cref="FactionTable.GraceUntilTick"/>, below <see cref="FactionBalanceDef.GraceResidents"/>
/// residents, and before the first raid of a settlement below <see cref="FirstRaidDef.BelowResidents"/> residents until
/// <see cref="FirstRaidDef.MinDay"/>), during its cooldown, while a party of its own is out or while any retaliation is planned or
/// on its way, nor while it has no settlement left on the map (nobody to raid with). Above the hostile line its anger falls by
/// <see cref="RaidBalanceDef.AngerDecayPerHour"/>; at or below it the anger grows by <see cref="AngerGain"/>. The cycle's
/// threshold is rolled from the <c>factions</c> stream when the anger first grows in a cycle, so nothing is rolled in the
/// grace period or in peace. A faction at its threshold sets out only while no other party is on its way to the player
/// (one raid at a time); otherwise it waits with its anger. In a season without raids (<see cref="SeasonDef.Raids"/>, winter,
/// wave 3) nothing of this runs: the anger stands still and nobody sets out until the season ends.</para>
/// <para>The goods wealth is counted once per hour and only when a faction needs it. The player's soldiers, walls, gates and
/// towers count neither in the wealth nor in the raid's size (SIM-001, ECO-031): they fight the raid instead.</para>
/// </remarks>
public static class RaidDecision
{
    /// <summary>Log category of the raids.</summary>
    public const string LogCategory = "raids";

    private const int Permille = 1000;

    /// <summary>
    /// The hourly part (called by <see cref="FactionRules"/> in the first tick of every game hour, after the settlements
    /// grew): anger and the raid decision of every faction whose race raids, in faction order.
    /// </summary>
    internal static void RunHour(Simulation sim, GameWorld world)
    {
        ContentCatalog content = sim.Content;
        FactionTable table = world.Factions;
        WarReadiness.Hour(sim, world); // step 4, wave 4.4 (A3-01): a step of the readiness for war first reached is told
        int interval = content.Raids.DifficultyOf(sim.Difficulty).IntervalPermille;
        bool grace = IsInGrace(sim, world);
        bool retaliation = RetaliationPending(world);

        // Wave 3 (К15, V3 = A): in a season without raids the camps sit still: no anger grows, nobody sets out.
        bool quiet = !Economy.Seasons.RaidsAllowed(sim, sim.Tick);
        long wealth = -1;
        for (int i = 0; i < table.StatesList.Count; i++)
        {
            FactionState state = table.StatesList[i];
            if (!FactionIds.IsAi(content, state.Faction) || !FactionIds.RaceOf(content, state.Faction).Raids)
            {
                continue;
            }

            if (interval == 0 || retaliation || quiet || sim.Tick < state.CooldownUntilTick || HasPartyOut(world, state.Faction)
                || !HasSettlement(world, state.Faction))
            {
                continue;
            }

            if (grace)
            {
                // Step 4, wave 4.3 (AX66 (в)): the first raid's lesson is decided a day before the ordinary first raid would come, the grace
                // or not (the grace only holds the anger); the threshold the cycle will roll once the grace is over is looked at, and rolled
                // only when the lesson is decided (the same draw, in the same order before the raid's own).
                if (FirstRaidLesson.Plans(content, world) && RelationRules.Get(sim, FactionIds.Player, state.Faction) <= content.Factions.HostileRelation)
                {
                    wealth = wealth < 0 ? GoodsWealth(sim) : wealth;
                    TryLesson(sim, world, i, state, wealth);
                }

                continue;
            }

            int relation = RelationRules.Get(sim, FactionIds.Player, state.Faction);
            if (relation > content.Factions.HostileRelation)
            {
                if (state.Anger > 0)
                {
                    table.StatesList[i] = state with { Anger = Math.Max(0, state.Anger - content.Raids.AngerDecayPerHour) };
                }

                continue;
            }

            if (state.CycleThreshold == FactionTable.NoThreshold)
            {
                state = state with { CycleThreshold = RollThreshold(sim) };
            }

            if (wealth < 0)
            {
                wealth = GoodsWealth(sim);
            }

            // Iteration 2 (Б10, В8): while its wolf scout saw the player's army away, the camp's anger grows faster (the warning still comes a day ahead).
            long anger = state.Anger + (AngerGain(content, relation, wealth, interval) * Intel.AwayWeightPermille(sim, state.Faction) / Permille);
            state = state with { Anger = (int)Math.Min(int.MaxValue, anger) };
            table.StatesList[i] = state;
            if (state.Anger >= state.CycleThreshold && !RaidUnderway(world)
                && RaidParty.TryLaunch(sim, world, state.Faction, PartyKind.Raid, 0, 0, out _, out _, ladder: true)) // step 3b (A2-26): on the ladder of threats
            {
                table.StatesList[i] = state with { Anger = 0, CycleThreshold = FactionTable.NoThreshold };
            }
            else if (FirstRaidLesson.Plans(content, world))
            {
                TryLesson(sim, world, i, state, wealth); // step 4, wave 4.3 (AX66 (в)): a day before the ordinary first raid would come
            }
        }
    }

    // Step 4, wave 4.3 (A2-28, AX66 (в)): the first raid's lesson is decided in the hour that lets it arrive, a day later, at its hour nearest to the
    // ordinary first raid's arrival (RaidForecast.OrdinaryArrival): the raids' calendar stays where it was. The cycle ends as with a raid decided.
    private static void TryLesson(Simulation sim, GameWorld world, int index, FactionState state, long wealth)
    {
        int relation = RelationRules.Get(sim, FactionIds.Player, state.Faction);
        bool unrolled = state.CycleThreshold == FactionTable.NoThreshold;
        FactionState seen = unrolled ? state with { CycleThreshold = PeekThreshold(sim) } : state;
        if (RaidUnderway(world) || !FirstRaidLesson.DueNow(sim, RaidForecast.OrdinaryArrival(sim, world, seen, relation, wealth)))
        {
            return;
        }

        if (unrolled)
        {
            RollThreshold(sim); // the cycle's draw, as the grace's end would take it
        }

        world.Factions.StatesList[index] = RaidParty.TryLaunch(sim, world, state.Faction, PartyKind.Raid, 0, 0, out _, out _, ladder: true, lessonOnly: true)
            ? state with { Anger = 0, CycleThreshold = FactionTable.NoThreshold }
            : seen;
    }

    /// <summary>
    /// Anger gained in one hour at <paramref name="relation"/> with goods wealth <paramref name="wealth"/> on a difficulty whose
    /// raids come every <paramref name="intervalPermille"/> thousandths of the normal time: <c>(base × 1000 + (hostile −
    /// relation) × relationAngerPermille + wealth × 1000 / wealthPerAnger) / interval</c>, the fraction dropped once at the end;
    /// 0 above the hostile line and on a difficulty without raids (interval 0).
    /// </summary>
    public static long AngerGain(ContentCatalog content, int relation, long wealth, int intervalPermille)
    {
        ArgumentNullException.ThrowIfNull(content);
        RaidBalanceDef raids = content.Raids;
        int below = content.Factions.HostileRelation - relation;
        if (below < 0 || intervalPermille <= 0)
        {
            return 0;
        }

        long milli = ((long)raids.BaseAngerPerHour * Permille) + ((long)below * raids.RelationAngerPermille)
            + (Math.Max(0, wealth) * Permille / raids.WealthPerAnger);
        return milli / intervalPermille;
    }

    /// <summary>
    /// The player's goods wealth (V1-C, 03_plan §C, ECO-030): every finished good in the storages of the settlement by its value
    /// (<see cref="RaidBalanceDef.Goods"/> with <see cref="RaidGoodsDef.Finished"/>), plus <see cref="RaidBalanceDef.GoldWealthPermille"/>
    /// of the treasury. Raw goods, the buildings, the residents, the soldiers, walls, gates and towers do not count. 0 without a world.
    /// </summary>
    public static long GoodsWealth(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        ContentCatalog content = sim.Content;
        RaidBalanceDef raids = content.Raids;
        long wealth = (long)world.Treasury * raids.GoldWealthPermille / Permille;
        ReadOnlySpan<Entities.EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (buildings[i].Settlement != Building.PlayerSettlement || !Construction.IsStorage(Construction.DefOf(content, buildings[i]))
                || !world.Inventories.TryGet(owners[i], out Inventory stock))
            {
                continue;
            }

            foreach (ItemSlot slot in stock.Backpack)
            {
                if (!slot.IsEmpty && raids.GoodsOf(content.Get(slot.Item).Id) is { Finished: true } goods)
                {
                    wealth += (long)slot.Count * goods.Value;
                }
            }
        }

        return wealth;
    }

    /// <summary>
    /// Raid points of a party of <paramref name="race"/> from <paramref name="source"/> against a settlement of
    /// <paramref name="residents"/> residents (V1-C: the size comes from the camp): the raid points of the source's level times
    /// the difficulty's size and <paramref name="adaptPermille"/>, at most the population cap (К7, times the difficulty's size)
    /// and at most <see cref="RaidBalanceDef.MaxGarrisonSharePermille"/> of the source's garrison (К17), at least
    /// <see cref="RaidBalanceDef.MinPoints"/> while those limits allow it. A retaliation has the points and the cap times
    /// <see cref="RaidBalanceDef.RetaliationPermille"/> and is not held by the garrison (the settlement is gone). 0 on a
    /// difficulty without raids.
    /// </summary>
    public static int RaidPoints(ContentCatalog content, RaceDef race, SettlementRecord source, int residents, Difficulty difficulty, int adaptPermille,
        bool retaliation)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(race);
        RaidBalanceDef raids = content.Raids;
        int size = raids.DifficultyOf(difficulty).SizePermille;
        SettlementLevelDef level = race.SettlementLevels[Math.Clamp(source.Level, 0, race.SettlementLevels.Count - 1)];
        long points = (long)level.RaidPoints * size / Permille * Math.Max(0, adaptPermille) / Permille;
        long limit = (long)raids.PopulationCap(residents) * size / Permille;
        if (retaliation)
        {
            points = points * raids.RetaliationPermille / Permille;
            limit = limit * raids.RetaliationPermille / Permille;
        }
        else
        {
            limit = Math.Min(limit, (long)source.Garrison * raids.MaxGarrisonSharePermille / Permille);
        }

        long floor = Math.Min(raids.MinPoints, limit);
        return (int)Math.Clamp(points, Math.Max(0, floor), Math.Max(0, limit));
    }

    /// <summary>
    /// The least garrison a settlement sends a raid with: <see cref="RaidBalanceDef.MinSourceGarrison"/> or
    /// <see cref="RaidBalanceDef.MinSourceGarrisonPermille"/> of its level's garrison, whichever is more (a settlement that just
    /// sent a raid rests until its garrison regrows).
    /// </summary>
    public static int MinSourceGarrison(ContentCatalog content, SettlementRecord settlement)
    {
        ArgumentNullException.ThrowIfNull(content);
        RaidBalanceDef raids = content.Raids;
        long byLevel = (long)StrategicSettlements.LevelOf(content, settlement).Garrison * raids.MinSourceGarrisonPermille / Permille;
        return (int)Math.Max(raids.MinSourceGarrison, byLevel);
    }

    /// <summary>
    /// The adaptation after a raid of <paramref name="party"/> ended (К6, <see cref="RaidAdaptationDef"/>): the new multiplier of
    /// the faction's raids and the extra rest. A raid the player broke (its fallen reached the retreat line) adds
    /// <see cref="RaidAdaptationDef.StepUpPermille"/>; one the player fought (killed <see cref="RaidAdaptationDef.FoughtPermille"/>
    /// of it or lost a soldier) but did not break takes off <see cref="RaidAdaptationDef.StepDownPermille"/> and rests
    /// <see cref="RaidAdaptationDef.ReliefTicks"/> longer; a raid let in without a fight changes nothing.
    /// </summary>
    public static (int AdaptPermille, long ExtraRest) Adapt(ContentCatalog content, int adaptPermille, PartyRecord party)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(party);
        RaidAdaptationDef adaptation = content.Raids.Adaptation;
        int fallen = RaidParty.CountOf(party.FallenList);
        if (party.InitialCount <= 0)
        {
            return (adaptPermille, 0);
        }

        bool broken = (long)fallen * Permille >= (long)party.InitialCount * (Permille - content.Raids.RetreatAtPermille);
        bool fought = (long)fallen * Permille >= (long)party.InitialCount * adaptation.FoughtPermille || party.SoldiersLost > 0;
        if (broken)
        {
            return (Math.Min(adaptation.MaxPermille, adaptPermille + adaptation.StepUpPermille), 0);
        }

        return fought ? (Math.Max(adaptation.MinPermille, adaptPermille - adaptation.StepDownPermille), adaptation.ReliefTicks) : (adaptPermille, 0);
    }

    /// <summary>
    /// True during the grace period (FR-WAR-05): before <see cref="FactionTable.GraceUntilTick"/> (day 10 of a new game), while
    /// the settlement has fewer than <see cref="FactionBalanceDef.GraceResidents"/> residents, or before <see cref="FirstRaidTick"/>
    /// (wave 2: a small settlement waits for its first raid until day 14). Always true before the table is set up.
    /// </summary>
    public static bool IsInGrace(Simulation sim, GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        return !world.Factions.IsSetUp || sim.Tick < world.Factions.GraceUntilTick
            || Construction.SettlementPopulation(sim) < sim.Content.Factions.GraceResidents || sim.Tick < FirstRaidTick(sim, world);
    }

    /// <summary>
    /// The first raid's floor (03_plan §C п. 6): the first tick of day <see cref="FirstRaidDef.MinDay"/> while no raid has come yet
    /// (none ended, none on its way) and the settlement has fewer than <see cref="FirstRaidDef.BelowResidents"/> residents; 0
    /// otherwise.
    /// </summary>
    public static long FirstRaidTick(Simulation sim, GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        FirstRaidDef first = sim.Content.Raids.FirstRaid;
        if (Construction.SettlementPopulation(sim) >= first.BelowResidents || world.Factions.States.Any(s => s.LastRaidEndTick != FactionTable.Never)
            || world.Factions.Parties.Any(p => p.Target == Building.PlayerSettlement))
        {
            return 0;
        }

        return first.MinDay * sim.Calendar.TicksPerDay;
    }

    /// <summary>A raid on the player ended within the last <paramref name="days"/> game days (wave 3: the wanderers' fear, AO14).</summary>
    public static bool RaidEndedWithin(Simulation sim, int days)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return false;
        }

        long lastEnd = FactionTable.Never;
        foreach (FactionState state in world.Factions.States)
        {
            lastEnd = Math.Max(lastEnd, state.LastRaidEndTick);
        }

        return lastEnd != FactionTable.Never && sim.Tick - lastEnd < (long)days * sim.Calendar.TicksPerDay;
    }

    /// <summary>
    /// True when no raid or retaliation was on the map for <paramref name="days"/> game days (none so far, or the last one
    /// ended that long ago) and none is on the map now: the newcomers' "days without raids" (FR-NPC-01, E2).
    /// </summary>
    public static bool RaidFreeFor(Simulation sim, int days)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return true;
        }

        long lastEnd = FactionTable.Never;
        foreach (FactionState state in world.Factions.States)
        {
            lastEnd = Math.Max(lastEnd, state.LastRaidEndTick);
        }

        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target == Building.PlayerSettlement && party.State is PartyState.Engaged or PartyState.Retreating)
            {
                return false;
            }
        }

        return lastEnd == FactionTable.Never || sim.Tick - lastEnd >= (long)days * sim.Calendar.TicksPerDay;
    }

    /// <summary>
    /// A faction settlement of <paramref name="faction"/> (<paramref name="settlement"/>) was destroyed (slice C6): its
    /// retaliation is planned for a tick 3–7 days ahead (<see cref="RaidBalanceDef.RetaliationMinDays"/>,
    /// <see cref="RaidBalanceDef.RetaliationMaxDays"/>; uniform in ticks from the <c>factions</c> stream) as a
    /// <see cref="PartyState.Scheduled"/> party; at that tick it is decided like a raid with
    /// <see cref="RaidBalanceDef.RetaliationPermille"/> strength and cap. From now on until it ends no other raid gathers.
    /// False (nothing planned, nothing rolled) on the peaceful difficulty, for a faction whose race does not retaliate, or
    /// without a world.
    /// </summary>
    public static bool ScheduleRetaliation(Simulation sim, byte faction, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Factions.IsSetUp || !FactionIds.IsAi(sim.Content, faction)
            || !FactionIds.RaceOf(sim.Content, faction).Retaliates || sim.Content.Raids.DifficultyOf(sim.Difficulty).IntervalPermille == 0)
        {
            return false;
        }

        RaidBalanceDef raids = sim.Content.Raids;
        long ticksPerDay = sim.Calendar.TicksPerDay;
        long min = raids.RetaliationMinDays * ticksPerDay;
        long span = ((raids.RetaliationMaxDays - raids.RetaliationMinDays) * ticksPerDay) + 1;
        long delay = min + (long)(sim.Rng[RngStreamId.Factions].NextUInt64() % (ulong)span);
        FactionTable table = world.Factions;
        int id = table.NextPartyId;
        table.NextPartyId = id + 1;
        table.PartiesList.Add(new PartyRecord(id, faction, PartyKind.Retaliation, settlement, Building.PlayerSettlement, 0, [], PartyState.Scheduled,
            sim.Tick + delay, FactionTable.Never, FactionTable.Never, FactionTable.Never, -1, 0, FactionTable.Never));
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "{faction} plans a retaliation for settlement {settlement} at tick {tick}",
            LogField.Of("faction", FactionIds.NameOf(sim.Content, faction)), LogField.Of("settlement", settlement), LogField.Of("tick", sim.Tick + delay));
        return true;
    }

    /// <summary>
    /// Step 4, wave 4.13 (A3-21): the player took <paramref name="settlement"/> of <paramref name="faction"/> (<see cref="TakeRules"/>): the clan comes to
    /// win it back — a <see cref="PartyKind.Retaliation"/> named after the taken camp, decided <see cref="TakeDef.RetakeMinDays"/>..<see cref="TakeDef.RetakeMaxDays"/>
    /// days ahead (a hash roll, <see cref="TakeRules.RetakeDelay"/>: no stream draw) and from then on a retaliation like any other. Its end decides
    /// the camp (<see cref="TakeRules.OnRetaliationEnd"/>). The decision tick, or <see cref="FactionTable.Never"/> (nothing planned) on the
    /// peaceful difficulty, for a faction whose race does not retaliate, or without a world.
    /// </summary>
    public static long ScheduleRetake(Simulation sim, byte faction, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Factions.IsSetUp || !FactionIds.IsAi(sim.Content, faction)
            || !FactionIds.RaceOf(sim.Content, faction).Retaliates || sim.Content.Raids.DifficultyOf(sim.Difficulty).IntervalPermille == 0)
        {
            return FactionTable.Never;
        }

        long tick = sim.Tick + TakeRules.RetakeDelay(sim, settlement, sim.Tick);
        FactionTable table = world.Factions;
        int id = table.NextPartyId;
        table.NextPartyId = id + 1;
        table.PartiesList.Add(new PartyRecord(id, faction, PartyKind.Retaliation, settlement, Building.PlayerSettlement, 0, [], PartyState.Scheduled,
            tick, FactionTable.Never, FactionTable.Never, FactionTable.Never, -1, 0, FactionTable.Never));
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "{faction} plans to win settlement {settlement} back at tick {tick}",
            LogField.Of("faction", FactionIds.NameOf(sim.Content, faction)), LogField.Of("settlement", settlement), LogField.Of("tick", tick));
        return tick;
    }

    /// <summary>True while any party is on its way to the player or on the player's map (not yet home): one raid at a time.</summary>
    public static bool RaidUnderway(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target == Building.PlayerSettlement && party.State != PartyState.Returning)
            {
                return true;
            }
        }

        return false;
    }

    // A retaliation is planned or on its way (e2: no other raid until it ends).
    private static bool RetaliationPending(GameWorld world)
    {
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Kind == PartyKind.Retaliation && party.Target == Building.PlayerSettlement && party.State != PartyState.Returning)
            {
                return true;
            }
        }

        return false;
    }

    // The faction has a settlement that is neither destroyed nor subjugated (wave 6): a race without one on this map has nobody to raid with.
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

    // A party of the faction is gathering, marching or on the map.
    private static bool HasPartyOut(GameWorld world, byte faction)
    {
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Faction == faction && party.Target == Building.PlayerSettlement && party.State != PartyState.Returning)
            {
                return true;
            }
        }

        return false;
    }

    // The threshold of a new cycle: angerThreshold × (1000 + r) / 1000, r uniform in ±thresholdSpreadPermille.
    private static int RollThreshold(Simulation sim) => RollThreshold(sim, sim.Rng[RngStreamId.Factions]);

    // The threshold the next roll will give, the stream untouched (step 4, wave 4.3: the lesson looks ahead in the grace).
    private static int PeekThreshold(Simulation sim) => RollThreshold(sim, new Xoshiro256StarStar(sim.Rng[RngStreamId.Factions].GetState()));

    private static int RollThreshold(Simulation sim, Xoshiro256StarStar rng)
    {
        RaidBalanceDef raids = sim.Content.Raids;
        int spread = raids.ThresholdSpreadPermille;
        int r = rng.NextInt((2 * spread) + 1) - spread;
        return (int)Math.Max(1, (long)raids.AngerThreshold * (Permille + r) / Permille);
    }
}
