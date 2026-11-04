using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Save;
using Core.Sim;
using Core.Tests.Buildings;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Jobs;

/// <summary>
/// The outpost's convoy (28.10.2026, ADR 0014 «Аванпост: вывоз»): the garrison and the miners of the outpost carry its stock
/// together once it holds a full load for each of them; they gather at the outpost, wait for each other (at most
/// <see cref="EconomyBalanceDef.ConvoyWaitTicks"/>), leave in one tick and deliver to the main storage; nobody else takes
/// anything from the outpost's stock, and without soldiers there is no convoy.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class OutpostConvoyTests
{
    // An outpost with `soldiers` guards in its garrison and `miners` miners in the crew of the mine on its land; the ore is
    // not mined (the stock limit of ore is 0), so the outpost's stock is what the test puts there.
    private static (Simulation Sim, EntityId Storage, EntityId Outpost, EntityId[] Members) NewConvoy(int soldiers = 3, int miners = 2)
    {
        (Simulation sim, EntityId storage, EntityId outpost, EntityId mine) = OutpostTests.NewOutpostMine();
        GameWorld world = sim.World!;
        sim.Enqueue(new SetStockLimitCommand("ore", 0));
        sim.Enqueue(new SetStockLimitCommand("food", 0)); // no berries as hands work (wave 1b): idle members wait for the convoy
        sim.Step();
        var members = new List<EntityId>();
        if (soldiers > 0)
        {
            (_, EntityId[] guards) = OutpostHaulTests.BarracksWithGuards(sim, soldiers);
            foreach (EntityId _ in guards)
            {
                Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(outpost, 1)).Result);
            }

            Assert.Equal(guards, WorkCrews.Of(world, outpost));
            members.AddRange(guards);
        }

        for (int i = 0; i < miners; i++)
        {
            JobTestWorld.SpawnIdle(sim, "miner");
        }

        for (int i = 0; i < miners; i++)
        {
            Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(mine, 1)).Result);
        }

        members.AddRange(WorkCrews.Of(world, mine));
        Assert.Equal(miners, WorkCrews.Of(world, mine).Count);
        Assert.All(WorkCrews.Of(world, mine), m => Assert.Equal(outpost, Outposts.HomeOf(sim, world, m, out _)));
        sim.Step(200);
        return (sim, storage, outpost, members.ToArray());
    }

    private static bool Hauls(Simulation sim, EntityId member, EntityId outpost, JobPhase phase) =>
        JobTestWorld.JobOf(sim, member) is { Kind: JobKind.Haul } job && job.Building == outpost && job.Phase == phase;

    private static bool Hauls(Simulation sim, EntityId member) => JobTestWorld.JobOf(sim, member).Kind == JobKind.Haul;

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-NPC-09")]
    public void TheConvoyGathersOnlyForAFullLoadPerMemberWaitsAtTheOutpostAndLeavesInOneTick()
    {
        (Simulation sim, EntityId storage, EntityId outpost, EntityId[] members) = NewConvoy();
        int load = sim.Content.Economy.CarryCapacity;
        Assert.Equal(5, members.Length);

        // Four loads for five members: nobody goes.
        JobTestWorld.Fill(sim, outpost, "ore", 4 * load);
        sim.Step(300);
        Assert.DoesNotContain(members, m => Hauls(sim, m));
        Assert.Equal(4 * load, JobTestWorld.Stored(sim, outpost, "ore"));

        // The fifth load: all five take a haul, walk to the outpost, take a load each and wait there for each other.
        JobTestWorld.Fill(sim, outpost, "ore", load);
        JobTestWorld.StepUntil(sim, () => members.All(m => Hauls(sim, m)), 100);
        JobTestWorld.StepUntil(sim, () => members.All(m => Hauls(sim, m, outpost, JobPhase.Waiting)), 1000);
        Assert.All(members, m => Assert.Equal(load, JobTestWorld.JobOf(sim, m).CarryCount));
        Assert.All(members, m => Assert.True(OutpostTests.DistanceToFootprint(sim, outpost, m) <= JobRules.WorkRange));
        Assert.All(members, m => Assert.Equal(Core.Residents.ResidentState.Working, sim.World!.Residents.Get(m).State));
        Assert.Equal(0, JobTestWorld.Stored(sim, outpost, "ore"));

        // Nobody is expected any more: they all leave in the next tick, for the main storage.
        sim.Step();
        Assert.All(members, m => Assert.True(Hauls(sim, m, outpost, JobPhase.ToStorage)));
        Assert.All(members, m => Assert.Equal(storage, JobTestWorld.JobOf(sim, m).Storage));
        JobTestWorld.StepUntil(sim, () => !members.Any(m => Hauls(sim, m)), 3000);
        Assert.Equal(5 * load, JobTestWorld.Stored(sim, storage, "ore"));
        Assert.Equal(0, JobTestWorld.Stored(sim, outpost, "ore"));

        // The soldiers drill at the outpost again.
        JobTestWorld.StepUntil(sim, () => members.Take(3).All(g => JobBoard.DutyOf(sim, g) == SoldierDuty.Drill), 2000);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-NPC-09")]
    public void MinersLeaveTheMineForTheConvoyDeliverTheirOreFirstAndGoBackAfterwards()
    {
        (Simulation sim, EntityId storage, EntityId outpost, EntityId[] members) = NewConvoy();
        int load = sim.Content.Economy.CarryCapacity;
        EntityId[] miners = members.Skip(3).ToArray();
        sim.Enqueue(new SetStockLimitCommand("ore", -1));
        JobTestWorld.StepUntil(sim, () => miners.All(m => JobTestWorld.JobOf(sim, m) is { Kind: JobKind.Mine, CarryCount: > 0 }), 8000);

        // The convoy calls: the miners leave the mine with their ore, deliver it to the outpost, then join.
        JobTestWorld.Fill(sim, outpost, "ore", 5 * load);
        JobTestWorld.StepUntil(sim, () => members.All(m => Hauls(sim, m)), 300);
        Assert.All(miners, m => Assert.Equal(outpost, JobTestWorld.JobOf(sim, m).Building));
        JobTestWorld.StepUntil(sim, () => !members.Any(m => Hauls(sim, m)), 3000);
        Assert.Equal(5 * load, JobTestWorld.Stored(sim, storage, "ore"));
        Assert.True(JobTestWorld.Stored(sim, outpost, "ore") > 0, "the miners delivered their own ore to the outpost first");

        // Back to the mine.
        JobTestWorld.StepUntil(sim, () => miners.All(m => JobTestWorld.JobOf(sim, m).Kind == JobKind.Mine), 1000);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-NPC-09")]
    public void AMinerOfTheConvoyDeliversToTheMainStorageNotBackToTheOutpost()
    {
        (Simulation sim, EntityId storage, EntityId outpost, EntityId[] members) = NewConvoy(soldiers: 1, miners: 1);
        EntityId miner = members[1];
        int load = sim.Content.Economy.CarryCapacity;
        JobTestWorld.Fill(sim, outpost, "ore", 2 * load);

        // The miner carries its load to the main storage (an outpost's resident otherwise delivers on the outpost's land only).
        JobTestWorld.StepUntil(sim, () => Hauls(sim, miner, outpost, JobPhase.ToStorage), 1000);
        Assert.Equal(storage, JobTestWorld.JobOf(sim, miner).Storage);
        JobTestWorld.StepUntil(sim, () => !Hauls(sim, miner), 2000);
        Assert.Equal(0, JobTestWorld.JobOf(sim, miner).CarryCount);
        Assert.Equal(2 * load, JobTestWorld.Stored(sim, storage, "ore"));
        Assert.Equal(0, JobTestWorld.Stored(sim, outpost, "ore"));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-ECO-01")]
    public void AHaulWhoseStorageStopsTakingTheLoadGoesOnToAnotherMainStorage()
    {
        (Simulation sim, EntityId storage, EntityId outpost, EntityId[] members) = NewConvoy(soldiers: 1, miners: 1);
        EntityId miner = members[1];
        EntityId second = Build(sim, "storage");
        int load = sim.Content.Economy.CarryCapacity;
        JobTestWorld.Fill(sim, outpost, "ore", 2 * load);
        JobTestWorld.StepUntil(sim, () => Hauls(sim, miner, outpost, JobPhase.ToStorage), 1000);
        EntityId first = JobTestWorld.JobOf(sim, miner).Storage;
        EntityId other = first == storage ? second : storage;

        // Its storage takes no resources any more: the miner carries the ore on to the other main storage, not to the outpost.
        sim.Enqueue(new SetStorageFilterCommand(first, ItemCategories.BitOf("food")));
        sim.Step();
        Assert.True(Hauls(sim, miner, outpost, JobPhase.ToStorage));
        Assert.Equal(other, JobTestWorld.JobOf(sim, miner).Storage);
        JobTestWorld.StepUntil(sim, () => !Hauls(sim, miner), 2000);
        Assert.Equal(0, JobTestWorld.JobOf(sim, miner).CarryCount);
        Assert.True(JobTestWorld.Stored(sim, other, "ore") >= load);
        Assert.Equal(0, JobTestWorld.Stored(sim, outpost, "ore"));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-NPC-09")]
    public void TheWaitEndsAfterConvoyWaitTicksAndTheConvoyLeavesWithoutTheLateMember()
    {
        (Simulation sim, EntityId storage, EntityId outpost, EntityId[] members) = NewConvoy();
        GameWorld world = sim.World!;
        int load = sim.Content.Economy.CarryCapacity;

        // The second miner holds berries that no main storage takes (they take resources only; since 29.10.2026 a miner
        // delivers anything but ore to the main storages): it stands with them and cannot join, but a load waits for it.
        EntityId late = members[4];
        sim.Enqueue(new SetStorageFilterCommand(storage, ItemCategories.BitOf("resource")));
        sim.Enqueue(new SetStorageFilterCommand(outpost, ItemCategories.BitOf("resource")));
        sim.Step();
        ref ResidentJob lateJob = ref world.Jobs.Get(late);
        Assert.Equal(JobKind.None, lateJob.Kind);
        lateJob = lateJob with { CarryItem = JobTestWorld.Item(sim, "berries"), CarryCount = 5 };

        JobTestWorld.Fill(sim, outpost, "ore", 5 * load);
        EntityId[] convoy = members.Take(4).ToArray();
        JobTestWorld.StepUntil(sim, () => convoy.Any(m => Hauls(sim, m, outpost, JobPhase.Waiting)), 1000);
        long firstWait = sim.Tick;
        JobTestWorld.StepUntil(sim, () => convoy.Any(m => Hauls(sim, m, outpost, JobPhase.ToStorage)), 1000);

        // The four leave together when the first one's wait is over; the late member stays with its berries.
        Assert.Equal(firstWait + sim.Content.Economy.ConvoyWaitTicks, sim.Tick);
        Assert.All(convoy, m => Assert.True(Hauls(sim, m, outpost, JobPhase.ToStorage)));
        Assert.Equal((JobKind.None, 5), (JobTestWorld.JobOf(sim, late).Kind, JobTestWorld.JobOf(sim, late).CarryCount));
        JobTestWorld.StepUntil(sim, () => !convoy.Any(m => Hauls(sim, m)), 3000);
        Assert.Equal(4 * load, JobTestWorld.Stored(sim, storage, "ore"));
        Assert.Equal(load, JobTestWorld.Stored(sim, outpost, "ore"));

        // One load for five members: no new convoy.
        sim.Step(300);
        Assert.DoesNotContain(members, m => Hauls(sim, m));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    public void WithoutSoldiersThereIsNoConvoy()
    {
        (Simulation sim, _, EntityId outpost, EntityId[] miners) = NewConvoy(soldiers: 0, miners: 2);
        int load = sim.Content.Economy.CarryCapacity;
        JobTestWorld.Fill(sim, outpost, "ore", 10 * load);
        sim.Step(600);
        Assert.DoesNotContain(miners, m => Hauls(sim, m));
        Assert.Equal(10 * load, JobTestWorld.Stored(sim, outpost, "ore"));

        // Wave 4 (SIM-009): the rule is on the building.
        Assert.Equal(BuildingStatusKind.OutpostNoEscort, BuildingStatuses.Of(sim, outpost).Kind);
        Assert.Equal(EntityId.None, JobRules.BarracksEscortOf(sim, sim.World!, outpost));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-NPC-09")]
    public void WithoutAGarrisonOneSoldierOfABarracksEscortsTheConvoyAndCarriesALoad()
    {
        (Simulation sim, EntityId storage, EntityId outpost, EntityId[] miners) = NewConvoy(soldiers: 0, miners: 2);
        GameWorld world = sim.World!;
        (EntityId barracks, EntityId[] guards) = OutpostHaulTests.BarracksWithGuards(sim, 2);
        sim.Step(100);
        Assert.Empty(WorkCrews.Of(world, outpost));
        Assert.Equal(guards[0], JobRules.BarracksEscortOf(sim, world, outpost));
        Assert.Equal(BuildingStatusKind.OutpostBarracksEscort, BuildingStatuses.Of(sim, outpost).Kind);

        int load = sim.Content.Economy.CarryCapacity;
        JobTestWorld.Fill(sim, outpost, "ore", 3 * load);
        Core.Tests.Heroes.HeroTestWorld.StepUntil(sim, () => miners.All(m => Hauls(sim, m)) && Hauls(sim, guards[0]), 600);
        Assert.False(Hauls(sim, guards[1])); // one escort, the other keeps drilling
        Assert.Equal(outpost, JobTestWorld.JobOf(sim, guards[0]).Building);
        Core.Tests.Heroes.HeroTestWorld.StepUntil(sim, () => JobTestWorld.Stored(sim, storage, "ore") == 3 * load, 6000);
        Assert.Equal(0, JobTestWorld.Stored(sim, outpost, "ore"));
        Assert.Equal(barracks, world.Residents.Get(guards[0]).HomeBarracks);

        // Back at its barracks it drills again; a soldier posted at the outpost ends the escort.
        Core.Tests.Heroes.HeroTestWorld.StepUntil(sim, () => !Hauls(sim, guards[0]), 3000);
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(outpost, 1)).Result);
        Assert.Equal(EntityId.None, JobRules.BarracksEscortOf(sim, world, outpost));
        Assert.NotEqual(BuildingStatusKind.OutpostNoEscort, BuildingStatuses.Of(sim, outpost).Kind);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-WAR-01")]
    public void AnOrdinaryResidentIsHiredIntoTheOutpostThroughABarracksWithRoom()
    {
        (Simulation sim, _, EntityId outpost, _) = NewConvoy(soldiers: 0, miners: 0);
        GameWorld world = sim.World!;
        EntityId farmer = JobTestWorld.SpawnIdle(sim, "farmer");

        // Without a barracks the post refuses; "+" never takes an ordinary resident.
        Assert.Equal(BuildResult.NoBarracksPlace, JobBoard.RecruitCheck(sim, outpost, farmer, "guard"));
        Assert.Contains(JobBoard.RecruitCandidates(sim, outpost), c => c.Resident == farmer);
        Assert.Equal(BuildResult.NoSoldier, Order(sim, new AssignWorkerCommand(outpost, 1)).Result);

        EntityId barracks = Build(sim, "barracks");
        Assert.Equal(BuildResult.NoWeapon, JobBoard.RecruitCheck(sim, outpost, farmer, "guard"));
        War.CombatTestWorld.Arm(sim, 1);
        Assert.Equal(BuildResult.Ok, JobBoard.RecruitCheck(sim, outpost, farmer, "guard"));
        Assert.Equal(BuildResult.Ok, Order(sim, new RecruitSoldierCommand(outpost, farmer, "guard")).Result);
        Assert.Equal([farmer], WorkCrews.Of(world, outpost));
        Assert.Equal("guard", sim.Content.Get(world.Residents.Get(farmer).Profession).Id);
        Assert.Equal(barracks, world.Residents.Get(farmer).HomeBarracks);
        Assert.Equal(1, JobBoard.GarrisonCount(sim, barracks)); // the barracks keeps its place
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-ECO-02")]
    public void ASmelterTakesNoOreFromTheOutpostOnlyFromTheMainStorage()
    {
        (Simulation sim, EntityId storage, EntityId outpost, _) = OutpostTests.NewOutpostMine();
        GameWorld world = sim.World!;
        EntityId smelter = Build(sim, "smelter");
        JobTestWorld.Spawn(sim, "craftsman");
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(smelter, 1)).Result);
        EntityId smith = Assert.Single(WorkCrews.Of(world, smelter));
        JobTestWorld.Fill(sim, storage, "wood", 10);
        JobTestWorld.Fill(sim, outpost, "ore", 20);
        sim.Enqueue(new SetWorkshopOrderCommand(smelter, 1));

        // Ore only in the outpost: the smelter's worker never fetches it.
        for (int i = 0; i < 600; i++)
        {
            sim.Step();
            ResidentJob job = JobTestWorld.JobOf(sim, smith);
            Assert.False(job.Phase == JobPhase.ToSource && job.Storage == outpost, "the smelter fetches ore from the outpost");
        }

        Assert.Equal(20, JobTestWorld.Stored(sim, outpost, "ore"));

        // Ore in the main storage: it is fetched from there and smelted.
        JobTestWorld.Fill(sim, storage, "ore", 2);
        JobTestWorld.StepUntil(sim, () => JobTestWorld.StoredEverywhere(sim, "ingot") >= 1, 6000);
        Assert.Equal(20, JobTestWorld.Stored(sim, outpost, "ore"));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-BUILD-10")]
    public void AConvoySavedWhileItGathersLoadsAndRunsOnInStep()
    {
        (Simulation sim, EntityId storage, EntityId outpost, EntityId[] members) = NewConvoy();
        int load = sim.Content.Economy.CarryCapacity;
        JobTestWorld.Fill(sim, outpost, "ore", 5 * load);

        // Saved while the members walk to the outpost (the stock and the room reserved), and again while they wait there with
        // their loads; each twin runs on in step with the original until the ore is stored.
        var twins = new List<Simulation>();
        foreach (JobPhase phase in new[] { JobPhase.ToSource, JobPhase.Waiting })
        {
            while (!members.Any(m => Hauls(sim, m, outpost, phase)))
            {
                StepAll(sim, twins);
                Assert.True(sim.Tick < 5000, $"no member reached {phase}");
            }

            byte[] bytes = SaveGame.ToBytes(sim);
            SaveLoadResult loaded = SaveGame.Read(bytes, OutpostTests.Content);
            Assert.True(loaded.Succeeded, loaded.Error?.Message);
            Simulation twin = loaded.Simulation!;
            Assert.Equal(bytes, SaveGame.ToBytes(twin));
            Assert.Equal(sim.ComputeHashes().Entries, twin.ComputeHashes().Entries);
            Assert.Contains(members, m => twin.World!.Jobs.Get(m) is { Kind: JobKind.Haul } j && j.Phase == phase);
            twins.Add(twin);
        }

        while (JobTestWorld.Stored(sim, storage, "ore") < 5 * load)
        {
            StepAll(sim, twins);
            Assert.True(sim.Tick < 8000, "the ore never reached the storage");
        }

        static void StepAll(Simulation sim, List<Simulation> twins)
        {
            sim.Step();
            foreach (Simulation twin in twins)
            {
                twin.Step();
                Assert.Equal(sim.ComputeHashes().Entries, twin.ComputeHashes().Entries);
            }
        }
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void ABrokenWaitingHaulIsRefusedOnLoad()
    {
        (Simulation sim, _, EntityId outpost, EntityId[] members) = NewConvoy(soldiers: 1, miners: 1);
        int load = sim.Content.Economy.CarryCapacity;
        JobTestWorld.Fill(sim, outpost, "ore", 2 * load);
        JobTestWorld.StepUntil(sim, () => Hauls(sim, members[0], outpost, JobPhase.Waiting), 1000);
        GameWorld world = sim.World!;
        foreach ((string what, Func<ResidentJob, ResidentJob> brk) in new (string, Func<ResidentJob, ResidentJob>)[]
        {
            ("waiting with empty hands", j => j with { CarryItem = default, CarryCount = 0 }),
            ("waiting without ticks left", j => j with { WorkLeft = 0 }),
        })
        {
            ResidentJob before = world.Jobs.Get(members[0]);
            world.Jobs.Get(members[0]) = brk(before);
            SaveLoadResult result = SaveGame.Read(SaveGame.ToBytes(sim), OutpostTests.Content);
            Assert.False(result.Succeeded, what);
            Assert.Equal(SaveErrorKind.InvalidState, result.Error!.Kind);
            world.Jobs.Get(members[0]) = before;
        }

        Assert.True(SaveGame.Read(SaveGame.ToBytes(sim), OutpostTests.Content).Succeeded);
    }
}
