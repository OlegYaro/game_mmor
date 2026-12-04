using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Residents;
using Core.Save;
using Core.Sim;
using Core.Tests.Buildings;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Jobs;

/// <summary>
/// The outpost's stock and its haul (27.10.2026, ADR 0014 «Аванпост: вывоз»): the outpost's miners deliver to the outpost
/// only and wait when it is full (the "outpost full" event once per filling), the outpost's garrison carries the stock to
/// the main storage (a convoy of one guard here, which leaves as soon as it has its load: <see cref="OutpostConvoyTests"/>),
/// the alarm interrupts a haul, and a haul survives a save.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class OutpostHaulTests
{
    // A barracks near the center with `guards` swordsmen recruited by choice (a sword each), the recruits returned.
    internal static (EntityId Barracks, EntityId[] Guards) BarracksWithGuards(Simulation sim, int guards)
    {
        EntityId barracks = Build(sim, "barracks");
        War.CombatTestWorld.Arm(sim, guards);
        var recruits = new EntityId[guards];
        for (int i = 0; i < guards; i++)
        {
            recruits[i] = JobTestWorld.SpawnIdle(sim, "farmer");
            Assert.Equal(BuildResult.Ok, Order(sim, new RecruitSoldierCommand(barracks, recruits[i], "guard")).Result);
        }

        return (barracks, recruits);
    }

    private static int OutpostFullEvents(GameWorld world, EntityId outpost) =>
        world.EconomyEvents.Count(e => e.Kind == EconomyEventKind.OutpostFull && e.Building == outpost);

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-ECO-01")]
    public void TheOutpostMinerWaitsWhenTheOutpostIsFullAndTheEventComesOncePerFilling()
    {
        (Simulation sim, EntityId storage, EntityId outpost, _) = OutpostTests.NewOutpostMine();
        GameWorld world = sim.World!;
        int capacity = Storages.CapacityOf(sim.Content, world.Buildings.Get(outpost));
        Assert.Equal(500, capacity); // 500 items whatever the item (step 2 wave 2.3г, buildings.json)
        JobTestWorld.Fill(sim, outpost, "ore", capacity);
        sim.Enqueue(new SetStockLimitCommand("ore", -1)); // the outpost's 500 ore would reach the ore limit (wave 1b)
        EntityId miner = MineJobTests.SpawnMiner(sim);

        // The outpost reports once that it is full; the miner (sent from the center, where every storage counts) mines its
        // load, then takes no ore to the far storage: it waits for the haulers next to the outpost with the load in hand.
        sim.Step(2);
        Assert.Equal(1, OutpostFullEvents(world, outpost));
        Assert.True(world.IsOutpostReportedFull(outpost));
        JobTestWorld.StepUntil(sim, () => JobTestWorld.JobOf(sim, miner) is { Kind: JobKind.None, CarryCount: > 0 }, 8000);
        sim.Step(1500);
        Assert.Equal(0, JobTestWorld.Stored(sim, storage, "ore"));
        Assert.Equal(capacity, JobTestWorld.Stored(sim, outpost, "ore"));
        Assert.Equal(JobKind.None, JobTestWorld.JobOf(sim, miner).Kind);
        Assert.Equal(IdleCause.OutpostFull, JobBoard.IdleReasonOf(sim, miner).Cause);
        Assert.Equal(1, OutpostFullEvents(world, outpost));
        EconomyEvent full = world.EconomyEvents.Single(e => e.Kind == EconomyEventKind.OutpostFull);
        Assert.Equal((capacity, capacity), (full.Amount, full.Lost)); // stored of capacity, in units
        Assert.True(OutpostTests.DistanceToFootprint(sim, outpost, miner) <= 3, "the miner waits next to the outpost");

        // A second miner standing at the outpost takes no mine job at all: nothing it digs could be stored.
        EntityId second = JobTestWorld.SpawnIdle(sim, "miner");
        sim.Positions.Get(second) = sim.Positions.Get(miner);
        world.Movers.Get(second) = Mover.Idle;
        JobTestWorld.SetPriority(sim, second, JobKind.Mine, 1);
        sim.Enqueue(new SetStockLimitCommand("food", 0)); // no berries as hands work (wave 1b), so it stands idle
        sim.Step(100);
        Assert.Equal(JobKind.None, JobTestWorld.JobOf(sim, second).Kind);
        Assert.Equal(new IdleReason(IdleCause.OutpostFull, JobKind.None), JobBoard.IdleReasonOf(sim, second));

        // Taking one load out gives room, but no second event: that comes only after the outpost was emptied.
        ref Inventory stock = ref world.Inventories.Get(outpost);
        stock = stock.Remove(JobTestWorld.Item(sim, "ore"), sim.Content.Economy.CarryCapacity, out _);
        sim.Step(2);
        Assert.Equal(1, OutpostFullEvents(world, outpost));
        JobTestWorld.Fill(sim, outpost, "ore", sim.Content.Economy.CarryCapacity);
        sim.Step(2);
        Assert.Equal(1, OutpostFullEvents(world, outpost));

        // Emptied, it arms the event again; full again, it reports again.
        stock = ref world.Inventories.Get(outpost);
        stock = stock.Remove(JobTestWorld.Item(sim, "ore"), capacity, out int taken);
        Assert.Equal(capacity, taken);
        sim.Step(2);
        Assert.False(world.IsOutpostReportedFull(outpost));
        JobTestWorld.Fill(sim, outpost, "ore", capacity);
        sim.Step(2);
        Assert.Equal(2, OutpostFullEvents(world, outpost));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-NPC-09")]
    public void TheOutpostGarrisonHaulsTheOreToTheMainStorageAndDrillsWhenNothingIsLeft()
    {
        (Simulation sim, EntityId storage, EntityId outpost, _) = OutpostTests.NewOutpostMine();
        GameWorld world = sim.World!;
        (EntityId barracks, EntityId[] guards) = BarracksWithGuards(sim, 1);
        EntityId guard = guards[0];
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(outpost, 1)).Result);
        Assert.Equal([guard], WorkCrews.Of(world, outpost));
        Assert.Equal(barracks, world.Residents.Get(guard).HomeBarracks);

        // Two loads of ore in the outpost: the guard carries both to the main storage, then it drills at the outpost.
        int load = sim.Content.Economy.CarryCapacity;
        JobTestWorld.Fill(sim, outpost, "ore", 2 * load);
        JobTestWorld.StepUntil(sim, () => JobBoard.DutyOf(sim, guard) == SoldierDuty.Haul, 500);
        Assert.Equal(JobKind.Haul, JobTestWorld.JobOf(sim, guard).Kind);
        JobTestWorld.StepUntil(sim, () => JobTestWorld.Stored(sim, outpost, "ore") == 0 && JobTestWorld.JobOf(sim, guard).CarryCount == 0, 6000);
        Assert.Equal(2 * load, JobTestWorld.Stored(sim, storage, "ore"));
        Assert.Empty(world.Reservations.HeldBy(guard));
        JobTestWorld.StepUntil(sim, () => JobBoard.DutyOf(sim, guard) == SoldierDuty.Drill, 3000);
        Assert.Equal(outpost, JobTestWorld.JobOf(sim, guard).Building);

        // Less than a load is left: the garrison keeps drilling.
        JobTestWorld.Fill(sim, outpost, "ore", load - 1);
        sim.Step(300);
        Assert.Equal(load - 1, JobTestWorld.Stored(sim, outpost, "ore"));
        Assert.NotEqual(SoldierDuty.Haul, JobBoard.DutyOf(sim, guard));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-NPC-09")]
    public void TheAlarmInterruptsTheGarrisonsHaulAndItsEndLetsItHaulOn()
    {
        (Simulation sim, EntityId storage, EntityId outpost, _) = OutpostTests.NewOutpostMine();
        GameWorld world = sim.World!;
        (_, EntityId[] guards) = BarracksWithGuards(sim, 1);
        EntityId guard = guards[0];
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(outpost, 1)).Result);
        int load = sim.Content.Economy.CarryCapacity;
        JobTestWorld.Fill(sim, outpost, "ore", 3 * load);
        JobTestWorld.StepUntil(sim, () => JobBoard.DutyOf(sim, guard) == SoldierDuty.Haul, 500);

        // The alarm takes it off the haul (a load stays in hand); its end lets it haul on until every full load is stored.
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step(3);
        Assert.Equal((ResidentState.Defending, JobKind.None), (world.Residents.Get(guard).State, JobTestWorld.JobOf(sim, guard).Kind));
        sim.Enqueue(new SetAlarmCommand(false));
        sim.Step(3);
        JobTestWorld.StepUntil(sim, () => JobTestWorld.Stored(sim, storage, "ore") == 3 * load, 12_000);
        Assert.Equal(0, JobTestWorld.Stored(sim, outpost, "ore"));
        Assert.Equal([guard], WorkCrews.Of(world, outpost));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-BUILD-10")]
    public void AHaulSurvivesASaveAndLoadAndStaysDeterministic()
    {
        (Simulation sim, EntityId storage, EntityId outpost, _) = OutpostTests.NewOutpostMine();
        GameWorld world = sim.World!;
        (_, EntityId[] guards) = BarracksWithGuards(sim, 1);
        EntityId guard = guards[0];
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(outpost, 1)).Result);
        int load = sim.Content.Economy.CarryCapacity;
        JobTestWorld.Fill(sim, outpost, "ore", 6 * load);

        // Saved on the way to the outpost (both reservations held) and on the way back (the load in hand); the twin runs on
        // in step with the original (a trip is short here: the outpost stands a few tiles from the center).
        foreach (JobPhase phase in new[] { JobPhase.ToSource, JobPhase.ToStorage })
        {
            JobTestWorld.StepUntil(sim, () => JobTestWorld.JobOf(sim, guard) is { Kind: JobKind.Haul } j && j.Phase == phase, 4000);
            byte[] bytes = SaveGame.ToBytes(sim);
            SaveLoadResult loaded = SaveGame.Read(bytes, OutpostTests.Content);
            Assert.True(loaded.Succeeded, loaded.Error?.Message);
            Simulation twin = loaded.Simulation!;
            Assert.Equal(bytes, SaveGame.ToBytes(twin));
            Assert.Equal(sim.ComputeHashes().Entries, twin.ComputeHashes().Entries);
            Assert.Equal((outpost, phase), (twin.World!.Jobs.Get(guard).Building, twin.World.Jobs.Get(guard).Phase));
            for (int i = 0; i < 60; i++)
            {
                sim.Step();
                twin.Step();
                Assert.Equal(sim.ComputeHashes().Entries, twin.ComputeHashes().Entries);
            }
        }

        JobTestWorld.StepUntil(sim, () => JobTestWorld.Stored(sim, storage, "ore") == 6 * load, 8000);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void ABrokenHomeIsRefusedOnLoad()
    {
        (Simulation sim, EntityId storage, EntityId outpost, _) = OutpostTests.NewOutpostMine();
        GameWorld world = sim.World!;
        (EntityId barracks, EntityId[] guards) = BarracksWithGuards(sim, 1);
        EntityId farmer = JobTestWorld.SpawnIdle(sim, "farmer");
        Assert.True(SaveGame.Read(SaveGame.ToBytes(sim), OutpostTests.Content).Succeeded);

        foreach ((string what, Action<GameWorld> brk) in new (string, Action<GameWorld>)[]
        {
            ("a home that is a storage", w => Set(w, guards[0], r => r with { HomeBarracks = storage })),
            ("a home that is an outpost", w => Set(w, guards[0], r => r with { HomeBarracks = outpost })),
            ("a farmer with a home barracks", w => Set(w, farmer, r => r with { HomeBarracks = barracks })),
        })
        {
            Resident before = world.Residents.Get(guards[0]);
            Resident farmerBefore = world.Residents.Get(farmer);
            brk(world);
            SaveLoadResult result = SaveGame.Read(SaveGame.ToBytes(sim), OutpostTests.Content);
            Assert.False(result.Succeeded, what);
            Assert.Equal(SaveErrorKind.InvalidState, result.Error!.Kind);
            world.Residents.Get(guards[0]) = before;
            world.Residents.Get(farmer) = farmerBefore;
        }

        static void Set(GameWorld world, EntityId resident, Func<Resident, Resident> edit)
        {
            ref Resident r = ref world.Residents.Get(resident);
            r = edit(r);
        }
    }
}
