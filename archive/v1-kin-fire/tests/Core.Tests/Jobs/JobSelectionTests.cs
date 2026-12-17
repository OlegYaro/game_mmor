using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Core.WorldGen;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Jobs;

/// <summary>
/// Choosing a job (FR-NPC-06, ADR 0009, dual utility): priority tiers strictly, the type order inside a tier, the nearest
/// target, skill and food in the work speed, priorities and professions by command, determinism.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class JobSelectionTests
{
    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void ANewResidentTakesItsProfessionsJobAtOnceAndItsPrioritiesComeFromTheProfession()
    {
        (Simulation sim, _) = NewSettlement();

        EntityId lumberjack = Spawn(sim, "lumberjack");

        Resident resident = sim.World!.Residents.Get(lumberjack);
        Assert.Equal(WorkPriorities.ProfessionDefault, resident.Priorities.Get(JobKind.Chop));
        Assert.Equal(WorkPriorities.ProfessionDefault, resident.Priorities.Get(JobKind.Plant));
        Assert.Equal(WorkPriorities.OtherWorkDefault, resident.Priorities.Get(JobKind.Forage)); // other work at the lowest tier
        Assert.Equal(0, resident.Priorities.Get(JobKind.Farm)); // fields are for farmers only (27.10.2026)
        Assert.Equal(0, resident.Priorities.Get(JobKind.Deliver)); // delivering one's own load has no priority
        ResidentJob job = JobOf(sim, lumberjack);
        Assert.Equal(JobKind.Chop, job.Kind);
        Assert.Equal(JobPhase.ToTarget, job.Phase);
        Assert.Equal(ResidentState.Walking, resident.State);
        Assert.True(sim.World.Movers.Get(lumberjack).IsMoving);
        Assert.Equal([new Reservation(ReservationTarget.OfTile(job.TargetTile), lumberjack, default, 1)], sim.World.Reservations.Reservations);
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void TheNearestNodeWinsRingByRingThenTheLowerTileIndexAndTwoResidentsNeverShareOne()
    {
        (Simulation sim, _) = NewSettlement();
        int spawnTile = Arrivals.MeetingTiles(sim)[0];
        (int X, int Y) from = (spawnTile % sim.World!.Size, spawnTile / sim.World.Size);
        List<int> trees = NodesByRing(sim, ResourceKind.Tree, from);

        EntityId first = Spawn(sim, "lumberjack");
        EntityId second = Spawn(sim, "lumberjack");

        Assert.Equal(trees[0], JobOf(sim, first).TargetTile);
        Assert.Equal(trees[1], JobOf(sim, second).TargetTile); // the nearest is reserved
        Assert.Equal(2, sim.World.Reservations.Reservations.Count(r => r.Target.Layer == ReservationLayer.Tile));

        // Many more lumberjacks: every running gathering job holds a node of its own.
        for (int i = 0; i < 6; i++)
        {
            Spawn(sim, "lumberjack");
        }

        sim.Step(300);
        int[] targets = sim.World.Jobs.Values.ToArray().Where(j => j.Kind == JobKind.Chop).Select(j => j.TargetTile).ToArray();
        Assert.Equal(targets.Length, targets.Distinct().Count());
        Assert.Equal(targets.Order(), sim.World.Reservations.Reservations.Where(r => r.Target.Layer == ReservationLayer.Tile).Select(r => r.Target.Index).Order());
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void TiersAreStrictAndInsideATierTheTypeOrderDecides()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId field = Build(sim, "field");

        // A farmer has farm and forage at 1: the field comes first in the type order.
        EntityId farmer = Spawn(sim, "farmer");
        Assert.Equal(JobKind.Farm, JobOf(sim, farmer).Kind);
        Assert.Equal(field, JobOf(sim, farmer).Building);

        // Forage at 1, farm at 2: the tier wins over the type order (only farmers work fields, 27.10.2026).
        EntityId second = Spawn(sim, "farmer");
        ForbidAllWork(sim, second); // it took the second slot of the field at once
        SetPriorities(sim, second, (JobKind.Farm, 2), (JobKind.Forage, 1));
        StepUntil(sim, () => JobOf(sim, second).Kind != JobKind.None);
        Assert.Equal(JobKind.Forage, JobOf(sim, second).Kind);

        // A job type at tier 4 alone is still taken when nothing ranks higher.
        EntityId third = Spawn(sim, "farmer");
        ForbidAllWork(sim, third);
        SetPriorities(sim, third, (JobKind.Farm, 4));
        StepUntil(sim, () => JobOf(sim, third).Kind != JobKind.None);
        Assert.Equal(JobKind.Farm, JobOf(sim, third).Kind);
        Assert.Equal(2, sim.World!.Reservations.HolderCount(ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, field)));

        // The field has two slots: a fourth farmer forages instead.
        EntityId fourth = Spawn(sim, "farmer");
        Assert.Equal(JobKind.Forage, JobOf(sim, fourth).Kind);
    }

    [Fact]
    [Trait("Req", "FR-NPC-05")]
    [Trait("Req", "FR-NPC-06")]
    public void AFarmerWithoutAFieldForagesAndFarmsOnceAFieldIsBuilt()
    {
        (Simulation sim, EntityId storage) = NewSettlement();

        // No field: the farmer's other own job type (forage, the same tier) has work.
        EntityId farmer = Spawn(sim, "farmer");
        Assert.Equal(JobKind.Forage, JobOf(sim, farmer).Kind);
        StepUntil(sim, () => Stored(sim, storage, "berries") > 0);

        // A field: as soon as the current job is over, the field comes first in the type order.
        EntityId field = Build(sim, "field");
        StepUntil(sim, () => JobOf(sim, farmer).Kind == JobKind.Farm && JobOf(sim, farmer).Building == field);
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void AResidentWithItsOwnWorkAvailableNeverTakesForeignWork()
    {
        (Simulation sim, _) = NewSettlement();
        Build(sim, "field"); // free farm slots all the time
        EntityId lumberjack = Spawn(sim, "lumberjack");
        var kinds = new HashSet<JobKind>();
        for (int i = 0; i < 4000; i++)
        {
            kinds.Add(JobOf(sim, lumberjack).Kind);
            sim.Step();
        }

        // Chopping, carrying its own load, and between two jobs nothing for a tick.
        Assert.Contains(JobKind.Chop, kinds);
        Assert.DoesNotContain(JobKind.Farm, kinds);
        Assert.DoesNotContain(JobKind.Forage, kinds);
        Assert.DoesNotContain(JobKind.Quarry, kinds);
        Assert.Equal(0, sim.World!.Residents.Get(lumberjack).Priorities.Get(JobKind.Farm)); // fields are for farmers only
    }

    /// <summary>
    /// 27.10.2026 (owner's decision): fields are worked by farmers only. A lumberjack with nothing else to do stays off a free
    /// field, and even a field priority written into its component (a save of an older build) gives it no field job; a farmer
    /// takes the field at once.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void OnlyFarmersWorkFieldsEvenWhenNobodyElseHasWork()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId field = Build(sim, "field");
        EntityId lumberjack = Spawn(sim, "lumberjack");
        ForbidAllWork(sim, lumberjack);
        Assert.Equal(0, WorkPriorities.ForProfession(sim.Content.Get<ProfessionDef>(sim.World!.Residents.Get(lumberjack).Profession)).Get(JobKind.Farm));

        SetPriorities(sim, lumberjack, (JobKind.Farm, 1));
        for (int i = 0; i < 2000; i++)
        {
            sim.Step();
            Assert.NotEqual(JobKind.Farm, JobOf(sim, lumberjack).Kind); // hands work at most (wave 1b): berries while food is short
        }

        Assert.Equal(0, sim.World.Reservations.HolderCount(ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, field)));
        EntityId farmer = Spawn(sim, "farmer");
        Assert.Equal((JobKind.Farm, field), (JobOf(sim, farmer).Kind, JobOf(sim, farmer).Building));
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void PriorityZeroMeansNeverAndAHigherOneTakesEffectAtTheNextLook()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId lumberjack = Spawn(sim, "lumberjack");
        Assert.Equal(JobKind.Chop, JobOf(sim, lumberjack).Kind);
        SetPriorities(sim, lumberjack, (JobKind.Chop, 1)); // no planting either

        SetPriority(sim, lumberjack, JobKind.Chop, 0);
        sim.Step();

        Assert.Equal(0, sim.World!.Residents.Get(lumberjack).Priorities.Get(JobKind.Chop));
        Assert.Equal(JobKind.None, JobOf(sim, lumberjack).Kind);
        Assert.Empty(sim.World.Reservations.Reservations);
        sim.Step(100);
        Assert.Equal(JobKind.None, JobOf(sim, lumberjack).Kind);

        // Another priority does not interrupt; a higher one takes effect at the next look.
        SetPriority(sim, lumberjack, JobKind.Chop, 3);
        StepUntil(sim, () => JobOf(sim, lumberjack).Kind == JobKind.Chop);
        SetPriority(sim, lumberjack, JobKind.Forage, 1);
        sim.Step();
        Assert.Equal(JobKind.Chop, JobOf(sim, lumberjack).Kind); // the running job is not pushed out
    }

    /// <summary>
    /// Step 2 wave 2.3в: the automatic food priority that replaced the preset «Сначала еда». While the settlement goes hungry (the
    /// last meal could not feed everybody) a gathering trade's resident picks berries before its own work; a craftsman keeps to
    /// its trade; fed again, the lumberjack chops again.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-ECO-10")]
    public void WhileTheSettlementGoesHungryAGatheringTradePicksBerriesFirst()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId lumberjack = Spawn(sim, "lumberjack");
        Assert.Equal(JobKind.Chop, JobOf(sim, lumberjack).Kind);
        EntityId craftsman = Spawn(sim, "craftsman");
        Assert.False(Core.Economy.FoodSupply.IsHungry(sim));

        sim.World!.DaysWithoutFood = 1;
        Assert.True(Core.Economy.FoodSupply.IsHungry(sim));
        JobRules.HoldForCombat(sim, sim.World, lumberjack, sim.Tick); // the chop ends; the next look decides
        StepUntil(sim, () => JobOf(sim, lumberjack).Kind != JobKind.None);
        Assert.Equal(JobKind.Forage, JobOf(sim, lumberjack).Kind);
        sim.Step(200);
        Assert.NotEqual(JobKind.Forage, JobOf(sim, craftsman).Kind);

        sim.World.DaysWithoutFood = 0;
        StepUntil(sim, () => JobOf(sim, lumberjack).Kind == JobKind.Chop, limit: 20_000);
    }

    /// <summary>
    /// Step 2 wave 2.3в: no order sets a profession; pinning a resident to a workplace (<see cref="AssignResidentCommand"/>) gives
    /// it the workplace's trade with that trade's priorities, ends its running job and says so in a resident event.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-NPC-02")]
    [Trait("Req", "FR-NPC-06")]
    public void APinToAnotherTradesWorkplaceResetsThePrioritiesAndEndsTheJob()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId field = Build(sim, "field");
        EntityId resident = Spawn(sim, "lumberjack");
        Assert.Equal(JobKind.Chop, JobOf(sim, resident).Kind);
        SetPriority(sim, resident, JobKind.Forage, 2);

        Assert.Equal(Core.Buildings.BuildResult.Ok, Order(sim, new AssignResidentCommand(field, resident)).Result);

        Resident r = sim.World!.Residents.Get(resident);
        Assert.Equal("farmer", sim.Content.Get(r.Profession).Id);
        Assert.Equal(WorkPriorities.ForProfession(sim.Content.Get<ProfessionDef>(r.Profession)), r.Priorities);
        Assert.NotEqual(JobKind.Chop, JobOf(sim, resident).Kind);
        Assert.Contains(sim.World.ResidentEvents, e => e.Kind == ResidentEventKind.ProfessionChanged && e.Resident == resident && e.Profession == "farmer");
        StepUntil(sim, () => JobOf(sim, resident) is { Kind: JobKind.Farm } job && job.Building == field);
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-ECO-10")]
    public void SkillSpeedsWorkUpAndAShortageSlowsItDown()
    {
        (Simulation sim, _) = NewSettlement();
        EconomyBalanceDef economy = sim.Content.Economy;
        EntityId resident = Spawn(sim, "lumberjack");
        int mining = SkillNames.All.ToList().IndexOf("mining");
        ref Resident r = ref sim.World!.Residents.Get(resident);
        int[] skills = r.Skills.ToArray();
        skills[mining] = 20;
        r = r with { Skills = SkillSet.From(skills) };
        Resident skilled = r;

        Assert.Equal(mining, JobKinds.SkillOf(sim.Content, JobKind.Chop));
        Assert.Equal(1000 + (20 * economy.SkillSpeedPermillePerPoint), JobBoard.WorkSpeedPermille(sim, skilled, JobKind.Chop));
        Assert.Equal(1000, JobBoard.WorkSpeedPermille(sim, skilled, JobKind.Deliver)); // no profession lists it: no skill
        Assert.True(JobBoard.Weight(sim, skilled, JobKind.Chop, 10, 50) < JobBoard.Weight(sim, skilled with { Skills = default }, JobKind.Chop, 10, 50));
        Assert.True(JobBoard.Weight(sim, skilled, JobKind.Chop, 9, 50) < JobBoard.Weight(sim, skilled, JobKind.Chop, 10, 50));

        sim.World.DaysWithoutFood = 1;
        Assert.Equal((1000 + (20 * economy.SkillSpeedPermillePerPoint)) * economy.ShortageSlowdownPermille / 1000,
            JobBoard.WorkSpeedPermille(sim, skilled, JobKind.Chop));
        sim.World.DaysWithoutFood = 0;

        // The first action of the skilled lumberjack takes ceil(work / speed) ticks, the work being the hero's ticks.
        StepUntil(sim, () => JobOf(sim, resident).Phase == JobPhase.Working);
        int ticks = StepUntil(sim, () => JobOf(sim, resident).CarryCount > 0);
        GatherDef tree = sim.Content.Hero.Gathering.Single(g => g.Source == "tree");
        int speed = JobBoard.WorkSpeedPermille(sim, skilled, JobKind.Chop);
        long work = (long)tree.TicksPerAction * 1000;
        Assert.Equal((work + speed - 1) / speed, ticks);
    }

    [Theory]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-ECO-10")]
    [InlineData(200)]
    [InlineData(250)]
    [InlineData(1000)]
    public void AResidentGathersExactlyTheHerosRateTimesThePermille(int permille)
    {
        ContentCatalog content = permille == 200 ? Quiet : Residents.ResidentTestWorld.WithEconomy(json => Residents.ResidentTestWorld.NoArrivals(json)
            .Replace("\"residentGatherYieldPermille\": 200", $"\"residentGatherYieldPermille\": {permille}", StringComparison.Ordinal));
        Assert.Equal(permille, content.Economy.ResidentGatherYieldPermille);
        (Simulation sim, _) = NewSettlement(content);
        EntityId resident = Spawn(sim, "lumberjack");
        ref Resident r = ref sim.World!.Residents.Get(resident);
        r = r with { Skills = default };
        GatherDef tree = sim.Content.Hero.Gathering.Single(g => g.Source == "tree");
        GatherDef bush = sim.Content.Hero.Gathering.Single(g => g.Source == "berry_bush");

        // Wave 3 (ECO-018): one action brings the hero's yield × permille / 1000 rounded down (at least 1) and takes the hero's
        // ticks scaled so the rate is exact: 5 wood × 200 ‰ = 1 in the hero's 80 ticks, × 250 ‰ = 1.25, so 1 in 64 ticks, × 1000 ‰
        // = 5 in 80; a berry (1 × 200 ‰ = 0.2) takes five of the hero's actions.
        int yield = Math.Max(1, tree.YieldPerAction * permille / 1000);
        int expectedTicks = (int)((long)tree.TicksPerAction * yield * 1000 / (tree.YieldPerAction * permille));
        Assert.Equal(yield, JobBoard.ResidentGatherYield(sim, tree.YieldPerAction));
        Assert.Equal(expectedTicks, JobBoard.ResidentGatherTicks(sim, tree));
        Assert.Equal(permille == 1000 ? tree.YieldPerAction : 1, yield);
        Assert.Equal(1, JobBoard.ResidentGatherYield(sim, 1));
        Assert.Equal(1, bush.YieldPerAction);
        Assert.Equal(bush.TicksPerAction * 1000 / permille, JobBoard.ResidentGatherTicks(sim, bush)); // 300 ticks a berry at 200 ‰

        // An unskilled resident works at base speed: one chop takes exactly those ticks.
        StepUntil(sim, () => JobOf(sim, resident).Phase == JobPhase.Working);
        Assert.Equal(JobKind.Chop, JobOf(sim, resident).Kind);
        int ticks = StepUntil(sim, () => JobOf(sim, resident).CarryCount > 0);
        Assert.Equal(expectedTicks, ticks);
        Assert.Equal(yield, JobOf(sim, resident).CarryCount);

        // The next action starts at once with the same ticks again.
        Assert.Equal(JobPhase.Working, JobOf(sim, resident).Phase);
        Assert.Equal(expectedTicks * 1000, JobOf(sim, resident).WorkLeft);

        // The job weight counts the hero's ticks as the work part, like any other job.
        Resident unskilled = sim.World.Residents.Get(resident);
        Assert.Equal((long)tree.TicksPerAction * 1000, JobBoard.Weight(sim, unskilled, JobKind.Chop, 0, tree.TicksPerAction));
        Assert.Equal((long)tree.TicksPerAction * 1000, JobBoard.Weight(sim, unskilled, JobKind.Farm, 0, tree.TicksPerAction));
    }

    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-NPC-06")]
    public void TwoRunsOfTheSameSettlementGiveIdenticalHashesEveryTick()
    {
        Simulation[] runs = [Run(), Run()];
        for (int tick = 0; tick < 2000; tick++)
        {
            runs[0].Step();
            runs[1].Step();
            Assert.Null(runs[0].ComputeHashes().FindFirstMismatch(runs[1].ComputeHashes()));
        }

        Assert.NotEmpty(runs[0].World!.Reservations.Reservations);

        static Simulation Run()
        {
            (Simulation sim, _) = NewSettlement();
            Build(sim, "field");
            foreach (string profession in new[] { "lumberjack", "farmer", "stonemason", "lumberjack", "farmer" })
            {
                Spawn(sim, profession);
            }

            return sim;
        }
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "NFR-02")]
    public void AResidentWithoutWorkLooksLessOftenUntilWorkTurnsUp()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId smith = SpawnIdle(sim, "blacksmith"); // every priority 0: nothing to find
        EconomyBalanceDef economy = sim.Content.Economy;
        var waits = new List<(int Looks, long Wait)>();
        while (waits.Count < 9)
        {
            int looks = JobOf(sim, smith).IdleLooks;
            StepUntil(sim, () => JobOf(sim, smith).IdleLooks != looks, limit: 5000);
            waits.Add((JobOf(sim, smith).IdleLooks, JobOf(sim, smith).NextThinkTick - sim.Tick));
        }

        // Each look that finds nothing doubles the wait, up to the cap.
        Assert.Equal([.. Enumerable.Range(waits[0].Looks, 9)], waits.Select(w => w.Looks));
        Assert.All(waits, w => Assert.Equal(Math.Min((long)economy.ThinkIntervalTicks << (w.Looks - 1), economy.IdleThinkMaxIntervalTicks), w.Wait));
        Assert.Equal(economy.IdleThinkMaxIntervalTicks, waits[^1].Wait);

        // Work turns up: at the next look it takes the job and the count starts over.
        SetPriorities(sim, smith, (JobKind.Chop, 1));
        StepUntil(sim, () => JobOf(sim, smith).Kind == JobKind.Chop, limit: economy.IdleThinkMaxIntervalTicks + 1);
        Assert.Equal(0, JobOf(sim, smith).IdleLooks);
    }
}
