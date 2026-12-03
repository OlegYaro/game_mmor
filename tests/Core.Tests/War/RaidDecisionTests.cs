using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The raid decision (slice C3, FR-WAR-05, <c>docs/research/raid-decision.md</c> "Как проверить"): anger by the table, no
/// growth above the hostile line, the grace period by day and by residents, the cooldown, the threshold's spread from the
/// <c>factions</c> stream only, raid points with their bounds, wealth, the retaliation window and the peaceful difficulty.
/// </summary>
public sealed class RaidDecisionTests
{
    private static ContentCatalog Data => SimTestData.Real;

    private static int Hour => Factions.FactionTestWorld.TicksPerHour;

    // Wave 2 (V1-C, ADR 0022): how often follows the goods wealth; (2000 + 30 × 200 + wealth × 1000 / 500) / interval.
    [Theory]
    [Trait("Req", "FR-WAR-05")]
    [InlineData(-80, 0, 1000, 8)]
    [InlineData(-80, 1000, 1000, 10)]
    [InlineData(-80, 1000, 750, 13)] // hard: −25 % interval, the fraction dropped once at the end
    [InlineData(-100, 0, 1000, 12)]
    [InlineData(-50, 0, 1000, 2)]
    [InlineData(-49, 100_000, 1000, 0)] // above the hostile line
    [InlineData(-80, 1000, 0, 0)] // peaceful
    public void AngerGrowsWithTheGoodsWealthAndTheDifficultysRhythm(int relation, long wealth, int interval, long gain) =>
        Assert.Equal(gain, RaidDecision.AngerGain(Data, relation, wealth, interval));

    // ECO-030, SIM-001: only finished goods and the treasury call the raids; raw goods, buildings, residents and soldiers do not.
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheGoodsWealthCountsTheFinishedGoodsAndTheTreasuryOnly()
    {
        (Simulation sim, EntityId storage) = NewTown(villagers: 3);
        long before = RaidDecision.GoodsWealth(sim);
        Assert.Equal((long)sim.World!.Treasury * Data.Raids.GoldWealthPermille / 1000, before); // berries and the buildings count nothing
        JobTestWorld.Fill(sim, storage, "wood", 50);
        JobTestWorld.Fill(sim, storage, "stone", 30);
        JobTestWorld.SpawnIdle(sim, "farmer");
        JobTestWorld.Spawn(sim, "guard");
        Assert.Equal(before, RaidDecision.GoodsWealth(sim));
        JobTestWorld.Fill(sim, storage, "lumber", 10);
        JobTestWorld.Fill(sim, storage, "sword", 2);
        Assert.Equal(before + (10 * Data.Raids.GoodsOf("lumber")!.Value) + (2 * Data.Raids.GoodsOf("sword")!.Value), RaidDecision.GoodsWealth(sim));
        sim.World.Treasury += 4000;
        Assert.Equal(before + 30 + 80 + 1000, RaidDecision.GoodsWealth(sim)); // 250 ‰ of the gold
    }

    // Wave 2 (V1-C): how big follows the camp: its level's raid points × the difficulty's size × the adaptation, at most 600 ‰ of
    // its garrison (К17) and the population cap (К7, × the size), at least the floor while those allow.
    [Theory]
    [Trait("Req", "FR-WAR-05")]
    [InlineData(0, 240, 10, Difficulty.Normal, 1000, false, 120)] // the camp's 120
    [InlineData(1, 480, 10, Difficulty.Normal, 1000, false, 150)] // a war camp on ten residents: the population cap (К7)
    [InlineData(1, 480, 20, Difficulty.Normal, 1000, false, 210)]
    [InlineData(1, 200, 20, Difficulty.Normal, 1000, false, 120)] // a weakened camp: 600 ‰ of its garrison (К17)
    [InlineData(0, 240, 10, Difficulty.Hard, 1000, false, 144)] // 156 by the size, 144 by the garrison
    [InlineData(2, 900, 50, Difficulty.Hard, 1000, false, 429)] // 330 × 1.3
    [InlineData(1, 480, 20, Difficulty.Normal, 1150, false, 241)] // adapted up
    [InlineData(1, 480, 20, Difficulty.Normal, 850, false, 178)] // adapted down
    [InlineData(0, 50, 10, Difficulty.Normal, 1000, false, 30)] // below the floor, the garrison binds
    [InlineData(0, 240, 0, Difficulty.Normal, 1000, false, 90)] // the smallest settlement's cap
    [InlineData(0, 0, 10, Difficulty.Normal, 1000, true, 180)] // a retaliation: × 1.5, its garrison does not bind
    [InlineData(2, 900, 50, Difficulty.Peaceful, 1000, false, 0)]
    public void RaidPointsComeFromTheCampWithinTheGarrisonAndThePopulationCap(int level, int garrison, int residents, Difficulty difficulty, int adapt,
        bool retaliation, int points)
    {
        RaceDef orc = FactionIds.RaceOf(Data, Orc);
        var camp = new SettlementRecord(2, Orc, 0, 0, level, garrison, 0, SettlementState.Strategic, FactionTable.Never, AssaultMode.None, FactionTable.Never);
        Assert.Equal(points, RaidDecision.RaidPoints(Data, orc, camp, residents, difficulty, adapt, retaliation));
    }

    // К6: the adaptation never rewards giving up — a raid let in without a fight changes nothing.
    [Theory]
    [Trait("Req", "FR-WAR-05")]
    [InlineData(10, 5, 0, 1000, 1050, 0)] // broken (half fell): up
    [InlineData(10, 10, 3, 1150, 1150, 0)] // beaten, at the top
    [InlineData(10, 3, 0, 1000, 950, 9000)] // fought (a quarter fell) and lost: down, a day's relief
    [InlineData(10, 0, 1, 1000, 950, 9000)] // a soldier fell: fought
    [InlineData(10, 2, 0, 1000, 1000, 0)] // hid: nothing changes
    [InlineData(10, 0, 0, 850, 850, 0)]
    [InlineData(10, 4, 0, 850, 850, 9000)] // at the bottom
    [InlineData(0, 0, 0, 1000, 1000, 0)] // nobody came
    public void TheAdaptationAnswersTheFightNotTheSurrender(int came, int fell, int soldiersLost, int adapt, int expected, long rest)
    {
        DefId warrior = Id("orc_warrior");
        var party = new PartyRecord(1, Orc, PartyKind.Raid, 2, 1, 300, [], PartyState.Retreating, 0, 0, 0, 0, 0, came, FactionTable.Never,
            SoldiersLost: soldiersLost, ResidentsLost: soldiersLost, Fallen: fell > 0 ? [new PartyUnitCount(warrior, fell)] : []);
        Assert.Equal((expected, rest), RaidDecision.Adapt(Data, adapt, party));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void ARaidCarriesTheCampsPointsOutOfItsGarrisonWithTheHabitOfItsCampsPersonality()
    {
        (Simulation sim, _) = NewTown(villagers: 6, garrison: 240);
        int expected = RaidDecision.RaidPoints(Data, FactionIds.RaceOf(Data, Orc), sim.World!.Factions.Settlements[0], 6, Difficulty.Normal, 1000, false);
        Assert.Equal(120, expected);
        PartyRecord party = ForceRaid(sim);
        Assert.InRange(party.Points, expected - 29, expected); // the cheapest unit of the camp is 30 points
        Assert.Equal(240 - party.Points, sim.World.Factions.Settlements[0].Garrison);

        // Iteration 2 (Б4, 03 §7.5): no coin for the raid — the habit is the old name of its camp's personality, the same for every raid
        // of the camp (a personality without an old habit announces none).
        Core.Content.AssaultPersonalityDef personality = Core.Siege.Assault.AssaultCommander.PersonalityOf(sim, party.Source);
        RaidHabit named = RaidHabits.TryParse(personality.Habit, out RaidHabit h) ? h : RaidHabit.None;
        Assert.Equal(named, party.Habit);
        for (int draw = 0; draw < 5; draw++)
        {
            sim.Rng[RngStreamId.Factions].NextUInt64();
        }

        sim.World.Factions.PartiesList.Clear();
        Assert.Equal(named, ForceRaid(sim).Habit);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void ASourceSendsNoRaidBelowHalfItsLevelsGarrison()
    {
        (Simulation sim, _) = NewTown(villagers: 3, garrison: 240);
        SettlementRecord camp = sim.World!.Factions.Settlements[0];
        Assert.Equal(500, Data.Raids.MinSourceGarrisonPermille);
        Assert.Equal(120, RaidDecision.MinSourceGarrison(Data, camp));
        Assert.Equal(450, RaidDecision.MinSourceGarrison(Data, camp with { Level = 2 }));
        Assert.Equal(60, Data.Raids.MinSourceGarrison); // the absolute floor; half the level's garrison binds at every level

        sim.World.Factions.SettlementsList[0] = camp with { Garrison = 119 };
        Assert.False(RaidParty.TryLaunch(sim, sim.World, Orc, PartyKind.Raid, 0, 0, out _, out string? reason));
        Assert.Contains("garrison", reason, StringComparison.Ordinal);
        sim.World.Factions.SettlementsList[0] = camp with { Garrison = 120 };
        Assert.True(RaidParty.TryLaunch(sim, sim.World, Orc, PartyKind.Raid, 0, 0, out _, out _));
    }

    // 03_plan §C п. 6: a settlement of fewer than five residents gets its first raid not before day 14 (after it, the usual grace).
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void ASmallSettlementGetsItsFirstRaidNotBeforeDayFourteen()
    {
        (Simulation sim, _) = NewTown(villagers: 4, content: Data);
        GameWorld world = sim.World!;
        EndGrace(sim);
        Assert.Equal(14L * sim.Calendar.TicksPerDay, RaidDecision.FirstRaidTick(sim, world));
        Assert.True(RaidDecision.IsInGrace(sim, world));
        StepHours(sim, 3);
        Assert.Equal(0, OrcState(sim).Anger);

        JobTestWorld.SpawnIdle(sim, "farmer"); // the fifth resident: the usual grace (over) rules
        Assert.Equal(0, RaidDecision.FirstRaidTick(sim, world));
        Assert.False(RaidDecision.IsInGrace(sim, world));
        StepHours(sim, 1);
        Assert.True(OrcState(sim).Anger > 0);

        // After a first raid ended the floor is gone even for a small settlement.
        (Simulation small, _) = NewTown(villagers: 3, content: Data);
        EndGrace(small);
        int orc = small.World!.Factions.StatesList.FindIndex(st => st.Faction == Orc);
        small.World.Factions.StatesList[orc] = small.World.Factions.StatesList[orc] with { LastRaidEndTick = 1 };
        Assert.Equal(0, RaidDecision.FirstRaidTick(small, small.World));
        Assert.False(RaidDecision.IsInGrace(small, small.World));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void NoAngerInTheGracePeriodByDayOrByResidents()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        GameWorld world = sim.World!;
        Assert.True(RaidDecision.IsInGrace(sim, world)); // day 0 < 10
        Factions.FactionTestWorld.StepTo(sim, sim.Calendar.FirstTickOf(1, 0) + 1);
        Assert.Equal(0, OrcState(sim).Anger);
        Assert.Equal(FactionTable.NoThreshold, OrcState(sim).CycleThreshold);

        // Past day 10 with two residents: still grace.
        (Simulation few, _) = NewTown(villagers: 2);
        EndGrace(few);
        Assert.True(RaidDecision.IsInGrace(few, few.World!));
        StepHours(few, 3);
        Assert.Equal(0, OrcState(few).Anger);

        // The third resident ends it: the next hour rolls the threshold and gains anger.
        JobTestWorld.SpawnIdle(few, "farmer");
        Assert.False(RaidDecision.IsInGrace(few, few.World!));
        StepHours(few, 1);
        Assert.True(OrcState(few).Anger > 0);
        Assert.NotEqual(FactionTable.NoThreshold, OrcState(few).CycleThreshold);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "NFR-04")]
    public void AFactionWithoutASettlementOnTheMapGathersNoAngerAndRollsNothing()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        for (int i = 0; i < 3; i++)
        {
            JobTestWorld.SpawnIdle(sim, "farmer");
        }

        Assert.Empty(sim.World!.Factions.Settlements);
        EndGrace(sim);
        Xoshiro256State before = sim.Rng[RngStreamId.Factions].GetState();
        StepHours(sim, 5);
        Assert.Equal(0, OrcState(sim).Anger);
        Assert.Equal(before, sim.Rng[RngStreamId.Factions].GetState());
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheGraceOfANewGameEndsOnDayTen()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        Assert.Equal(10L * sim.Calendar.TicksPerDay, sim.World!.Factions.GraceUntilTick);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void AngerGrowsEveryHourByTheFormulaAndNotAboveTheHostileLine()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        EndGrace(sim);
        StepHours(sim, 1);
        int first = OrcState(sim).Anger;
        long expected = RaidDecision.AngerGain(Data, -80, RaidDecision.GoodsWealth(sim), 1000);
        Assert.Equal(expected, first);
        StepHours(sim, 1);
        Assert.Equal(2 * expected, OrcState(sim).Anger);

        // Raised to −49 (above the hostile line): no growth, the anger falls by 5 an hour.
        sim.Enqueue(new DevRelationCommand("orc", 31));
        StepHours(sim, 1);
        Assert.Equal((2 * expected) - Data.Raids.AngerDecayPerHour, OrcState(sim).Anger);
        StepHours(sim, 2);
        Assert.Equal(Math.Max(0, (2 * expected) - (3 * Data.Raids.AngerDecayPerHour)), OrcState(sim).Anger);
        Assert.True(Factions.FactionTestWorld.Data.Factions.HostileRelation < RelationRules.Get(sim, FactionIds.Player, Orc));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "NFR-04")]
    public void TheThresholdIsRolledOncePerCycleFromTheFactionsStreamOnly()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        EndGrace(sim);
        Xoshiro256State[] before = sim.Rng.GetStates();
        StepHours(sim, 1);
        int threshold = OrcState(sim).CycleThreshold;
        Assert.InRange(threshold, 800, 1200);

        // Only the factions stream moved; it moved exactly one draw.
        Xoshiro256State[] after = sim.Rng.GetStates();
        foreach (RngStreamId id in Enum.GetValues<RngStreamId>().Where(i => i != RngStreamId.Factions))
        {
            Assert.Equal(before[(int)id], after[(int)id]);
        }

        var replay = new Xoshiro256StarStar(before[(int)RngStreamId.Factions]);
        replay.NextInt((2 * Data.Raids.ThresholdSpreadPermille) + 1);
        Assert.Equal(replay.GetState(), after[(int)RngStreamId.Factions]);

        StepHours(sim, 3);
        Assert.Equal(threshold, OrcState(sim).CycleThreshold);
        Assert.Equal(replay.GetState(), sim.Rng[RngStreamId.Factions].GetState());
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void AtTheThresholdTheRaidIsDecidedAndTheAngerStartsOver()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        EndGrace(sim);
        StepHours(sim, 1);
        List<FactionState> states = sim.World!.Factions.StatesList;
        int index = states.FindIndex(s => s.Faction == Orc);
        states[index] = states[index] with { Anger = states[index].CycleThreshold - 1 };
        StepHours(sim, 1);

        PartyRecord party = Party(sim);
        Assert.Equal((PartyKind.Raid, PartyState.Gathering, Orc), (party.Kind, party.State, party.Faction));
        Assert.Equal(sim.Calendar.FirstTickOf(sim.Now.Day, sim.Now.Hour), party.DecisionTick);
        Assert.Equal((0, FactionTable.NoThreshold), (OrcState(sim).Anger, OrcState(sim).CycleThreshold));

        // While its party is out the faction gains no anger.
        StepHours(sim, 2);
        Assert.Equal(0, OrcState(sim).Anger);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void AfterARaidTheFactionCoolsDownForThreeDays()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        EndGrace(sim);
        Assert.Equal(3L * sim.Calendar.TicksPerDay, Data.Raids.CooldownTicks); // 27.10.2026: raids not every half hour
        Assert.Equal(2L * sim.Calendar.TicksPerDay, Data.Raids.MinArrivalGapTicks);
        PartyRecord party = ForceRaid(sim, 30);
        StepUntil(sim, PartyState.Engaged);
        foreach (EntityId member in Members(sim, party))
        {
            sim.Enqueue(new DevKillCommand(member));
        }

        StepUntil(sim, null);
        long ended = OrcState(sim).LastRaidEndTick;
        Assert.Equal(ended + Data.Raids.CooldownTicks, OrcState(sim).CooldownUntilTick); // beaten: no extra rest (К6)
        Factions.FactionTestWorld.StepTo(sim, ended + Data.Raids.CooldownTicks - 1);
        Assert.Equal(0, OrcState(sim).Anger);
        Assert.Equal(FactionTable.NoThreshold, OrcState(sim).CycleThreshold);
        StepHours(sim, 2);
        Assert.True(OrcState(sim).Anger > 0);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void OnThePeacefulDifficultyNoAngerAndNoRollAtAll()
    {
        (Simulation normal, _) = NewTown(villagers: 3);
        Simulation sim = Simulation.Restore(Data, normal.CaptureState() with { Difficulty = Difficulty.Peaceful });
        AddCampIfMissing(sim);
        EndGrace(sim);
        Xoshiro256State before = sim.Rng[RngStreamId.Factions].GetState();
        StepHours(sim, 30);
        Assert.Equal(0, OrcState(sim).Anger);
        Assert.Equal(before, sim.Rng[RngStreamId.Factions].GetState());
        Assert.Empty(sim.World!.Factions.Parties);
        Assert.False(RaidDecision.ScheduleRetaliation(sim, Orc, 2));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-FAC-04")]
    public void ARetaliationComesThreeToSevenDaysLaterAndBlocksTheRaids()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        EndGrace(sim);
        int camp = sim.World!.Factions.Settlements[0].Id;
        Assert.True(RaidDecision.ScheduleRetaliation(sim, Orc, camp));
        PartyRecord planned = Party(sim);
        long day = sim.Calendar.TicksPerDay;
        Assert.Equal((PartyKind.Retaliation, PartyState.Scheduled), (planned.Kind, planned.State));
        Assert.InRange(planned.DecisionTick - sim.Tick, 3 * day, 7 * day);

        // No raid while it is planned: no anger, even at the threshold.
        StepHours(sim, 5);
        Assert.Equal(0, OrcState(sim).Anger);
        Assert.True(RaidDecision.RaidUnderway(sim.World));

        // At its tick it is decided with half again the strength, then it warns and arrives like a raid.
        Factions.FactionTestWorld.StepTo(sim, planned.DecisionTick);
        PartyRecord decided = Party(sim);
        Assert.Equal((planned.Id, PartyState.Gathering, camp), (decided.Id, decided.State, decided.Source));
        SettlementRecord source = sim.World.Factions.Settlements.First(s => s.Id == camp);
        int raw = RaidDecision.RaidPoints(Data, FactionIds.RaceOf(Data, Orc), source, Core.Buildings.Construction.SettlementPopulation(sim), Difficulty.Normal,
            1000, retaliation: true);
        Assert.True(decided.Points <= raw && decided.Points > raw - 60, $"{decided.Points} vs {raw}");
        StepUntil(sim, PartyState.Engaged);
        Assert.Contains(sim.World.FactionEvents, e => e.Kind == FactionEventKind.RetaliationWarning);
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    [Trait("Req", "FR-WAR-05")]
    public void NewcomersCountTheDaysWithoutRaids()
    {
        (Simulation sim, _) = NewTown(villagers: 3, content: Data);
        Assert.True(RaidDecision.RaidFreeFor(sim, 3));
        PartyRecord party = ForceRaid(sim, 30);
        StepUntil(sim, PartyState.Engaged);
        Assert.False(RaidDecision.RaidFreeFor(sim, 3));
        Assert.False(Arrivals.ComputeOdds(sim).Quiet); // step 2, wave 2.3a: the quiet reason fails, nobody comes
        Assert.Equal(0, Arrivals.ComputeOdds(sim).ChancePermille);
        foreach (EntityId member in Members(sim, party))
        {
            sim.Enqueue(new DevKillCommand(member));
        }

        StepUntil(sim, null);

        // Step 2, wave 2.3b (P-261): the quiet reason holds as soon as the raid is off the map (arrivalQuietDays 0, no lost morning).
        Assert.Equal(0, Data.Economy.ArrivalQuietDays);
        Assert.True(Arrivals.ComputeOdds(sim).Quiet);

        // Counting the days still works for a longer quiet.
        long ended = OrcState(sim).LastRaidEndTick;
        int days = 2;
        Factions.FactionTestWorld.StepTo(sim, ended + ((long)days * sim.Calendar.TicksPerDay) - 1);
        Assert.False(RaidDecision.RaidFreeFor(sim, days));
        sim.Step();
        Assert.True(RaidDecision.RaidFreeFor(sim, days));
    }

    private static FactionState OrcState(Simulation sim) => sim.World!.Factions.States.First(s => s.Faction == Orc);

    private static void StepHours(Simulation sim, int hours)
    {
        long next = ((sim.Tick / Hour) + hours) * Hour;
        Factions.FactionTestWorld.StepTo(sim, next);
    }

    private static void AddCampIfMissing(Simulation sim)
    {
        if (sim.World!.Factions.Settlements.Count == 0)
        {
            AddCamp(sim, Orc);
        }
    }
}
