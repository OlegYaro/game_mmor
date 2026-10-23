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

    // raid-decision.md, table "Примеры" (normal difficulty).
    [Theory]
    [Trait("Req", "FR-WAR-05")]
    [InlineData(-80, 1700, 9)]
    [InlineData(-80, 6000, 14)]
    [InlineData(-100, 1700, 13)]
    [InlineData(-55, 1700, 4)]
    [InlineData(-50, 0, 2)]
    [InlineData(-49, 100_000, 0)]
    [InlineData(20, 1700, 0)]
    public void AngerGrowsByTheTableOfTheResearch(int relation, long wealth, long gain) =>
        Assert.Equal(gain, RaidDecision.AngerGain(Data, relation, wealth, Data.Raids.NormalPermille));

    [Theory]
    [Trait("Req", "FR-WAR-05")]
    [InlineData(1000, 9)]
    [InlineData(1500, 14)] // 9.7 × 1.5 = 14.55: the fraction is dropped once, at the end
    [InlineData(0, 0)]
    public void TheDifficultyScalesTheAnger(int permille, long gain) =>
        Assert.Equal(gain, RaidDecision.AngerGain(Data, -80, 1700, permille));

    [Theory]
    [Trait("Req", "FR-WAR-05")]
    [InlineData(0, 0, 10, 60)] // the floor
    [InlineData(0, 0, 0, 30)] // the floor is never above the day's cap (30 + 5 × 0)
    [InlineData(1000, 3, 30, 145)] // 100 + 45, under the cap of 30 + 5 × 30 = 180
    [InlineData(2900, 12, 12, 90)] // 290 + 180 = 470, capped at 30 + 5 × 12
    [InlineData(6000, 30, 40, 230)] // 600 + 450 = 1050, capped at 30 + 5 × 40
    [InlineData(100_000, 100, 300, 1500)] // the cap's top
    public void RaidPointsHaveAFloorAndACapGrowingWithTheDay(long wealth, int residents, int day, int points) =>
        Assert.Equal(points, RaidDecision.RaidPoints(Data, wealth, residents, day, Data.Raids.NormalPermille, retaliation: false));

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void ARetaliationIsHalfAgainAsStrongAndSoIsItsCap()
    {
        Assert.Equal(90, RaidDecision.RaidPoints(Data, 6000, 30, 12, 1000, retaliation: false));
        Assert.Equal(135, RaidDecision.RaidPoints(Data, 6000, 30, 12, 1000, retaliation: true));
        Assert.Equal(1500 * 3 / 2, RaidDecision.RaidPoints(Data, 1_000_000, 100, 300, 1000, retaliation: true));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void WealthCountsTheStoragesTheBuildingsAndTheResidents()
    {
        (Simulation sim, EntityId storage) = NewTown(villagers: 3);
        long before = RaidDecision.Wealth(sim);
        JobTestWorld.Fill(sim, storage, "wood", 10);
        Assert.Equal(before + (10 * Data.Raids.WealthWeights.Resource), RaidDecision.Wealth(sim));
        JobTestWorld.SpawnIdle(sim, "farmer");
        Assert.Equal(before + 10 + Data.Raids.WealthPerResident, RaidDecision.Wealth(sim));

        // The campfire and the storage: their paid costs by weight, plus the food of the town and three residents.
        long buildings = 0;
        foreach (string id in new[] { "campfire", "storage" })
        {
            foreach (ItemAmountDef cost in Data.Get<BuildingDef>(Id(id)).Levels[0].Cost)
            {
                buildings += cost.Count * (Data.Get<ItemDef>(Id(cost.Item)).Category == "material" ? Data.Raids.WealthWeights.Material : 1);
            }
        }

        long food = JobTestWorld.Stored(sim, storage, "berries") * Data.Raids.WealthWeights.Food;
        Assert.Equal(buildings + food + (3 * Data.Raids.WealthPerResident), before);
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
        long expected = RaidDecision.AngerGain(Data, -80, RaidDecision.Wealth(sim), 1000);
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
    public void AfterARaidTheFactionCoolsDownForTwoDays()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        EndGrace(sim);
        PartyRecord party = ForceRaid(sim, 30);
        StepUntil(sim, PartyState.Engaged);
        foreach (EntityId member in Members(sim, party))
        {
            sim.Enqueue(new DevKillCommand(member));
        }

        StepUntil(sim, null);
        long ended = OrcState(sim).LastRaidEndTick;
        Assert.Equal(ended + Data.Raids.CooldownTicks, OrcState(sim).CooldownUntilTick);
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
        int raw = RaidDecision.RaidPoints(Data, RaidDecision.Wealth(sim), sim.World.Residents.Count, sim.Now.Day, 1000, retaliation: true,
            RaidDecision.GarrisonPermille(sim)); // a town without soldiers draws a stronger one (24.10.2026, P-67)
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
        Assert.Equal(0, Arrivals.ComputeOdds(sim).NoRaidPoints);
        foreach (EntityId member in Members(sim, party))
        {
            sim.Enqueue(new DevKillCommand(member));
        }

        StepUntil(sim, null);
        long ended = OrcState(sim).LastRaidEndTick;
        int days = Data.Economy.ArrivalNoRaidDays;
        Factions.FactionTestWorld.StepTo(sim, ended + ((long)days * sim.Calendar.TicksPerDay) - 1);
        Assert.False(RaidDecision.RaidFreeFor(sim, days));
        sim.Step();
        Assert.True(RaidDecision.RaidFreeFor(sim, days));
        Assert.Equal(Data.Economy.ArrivalNoRaidPoints, Arrivals.ComputeOdds(sim).NoRaidPoints);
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
