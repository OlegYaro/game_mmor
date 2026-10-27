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
/// the main storage, the player sends barracks guards that haul until the outpost is empty and go back, the alarm
/// interrupts a haul, and a haul survives a save.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class OutpostHaulTests
{
    // A barracks near the center with `guards` swordsmen recruited by choice (a sword each), the recruits returned.
    private static (EntityId Barracks, EntityId[] Guards) BarracksWithGuards(Simulation sim, int guards)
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
        int capacity = world.Inventories.Get(outpost).Backpack.Count * sim.Content.Get<ItemDef>(JobTestWorld.Item(sim, "ore")).StackSize;
        Assert.Equal(500, capacity); // 10 stacks of 50 (27.10.2026)
        JobTestWorld.Fill(sim, outpost, "ore", capacity);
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
        Assert.Equal(StorageRefusal.OutpostFull, JobBoard.LoadRefusal(sim, miner));
        Assert.Equal(1, OutpostFullEvents(world, outpost));
        Assert.True(OutpostTests.DistanceToFootprint(sim, outpost, miner) <= 3, "the miner waits next to the outpost");

        // A second miner standing at the outpost takes no mine job at all: nothing it digs could be stored.
        EntityId second = JobTestWorld.SpawnIdle(sim, "miner");
        sim.Positions.Get(second) = sim.Positions.Get(miner);
        world.Movers.Get(second) = Mover.Idle;
        sim.Enqueue(new SetWorkPriorityCommand(second, JobKinds.NameOf(JobKind.Mine), 1));
        sim.Step(100);
        Assert.Equal(JobKind.None, JobTestWorld.JobOf(sim, second).Kind);
        Assert.Equal(StorageRefusal.OutpostFull, JobBoard.IdleRefusal(sim, second));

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

        // Less than a load is left to the garrison: it keeps drilling (a sent hauler would take it).
        JobTestWorld.Fill(sim, outpost, "ore", load - 1);
        sim.Step(300);
        Assert.Equal(load - 1, JobTestWorld.Stored(sim, outpost, "ore"));
        Assert.NotEqual(SoldierDuty.Haul, JobBoard.DutyOf(sim, guard));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-NPC-09")]
    public void SentGuardsHaulUntilTheOutpostIsEmptyThenGoBackToTheBarracksAndTheAlarmInterruptsThem()
    {
        (Simulation sim, EntityId storage, EntityId outpost, _) = OutpostTests.NewOutpostMine();
        GameWorld world = sim.World!;
        (EntityId barracks, EntityId[] guards) = BarracksWithGuards(sim, 2);
        int load = sim.Content.Economy.CarryCapacity;
        JobTestWorld.Fill(sim, outpost, "ore", (3 * load) + 5);

        // Not an outpost, nobody asked, too many asked: refused, capped, sent.
        Assert.Equal(BuildResult.NotAWorkplace, Order(sim, new SendHaulersCommand(barracks, 1)).Result);
        Assert.Equal(2, JobBoard.HaulerCandidateCount(sim, outpost));
        Assert.Equal(BuildResult.Ok, Order(sim, new SendHaulersCommand(outpost, 5)).Result);
        Assert.All(guards, g => Assert.Equal(outpost, world.Residents.Get(g).HomeBarracks == barracks ? world.Residents.Get(g).HaulFor : EntityId.None));
        Assert.Equal(guards, WorkCrews.Of(world, barracks)); // they stay in the barracks' crew while away
        Assert.Equal(0, JobBoard.HaulerCandidateCount(sim, outpost));
        Assert.Equal(BuildResult.NoSoldier, Order(sim, new SendHaulersCommand(outpost, 1)).Result);
        JobTestWorld.StepUntil(sim, () => guards.All(g => JobBoard.DutyOf(sim, g) == SoldierDuty.Haul), 500);

        // The alarm takes them off the haul (the load stays in hand); its end lets them haul on.
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step(3);
        Assert.All(guards, g => Assert.Equal((ResidentState.Defending, JobKind.None), (world.Residents.Get(g).State, JobTestWorld.JobOf(sim, g).Kind)));
        Assert.All(guards, g => Assert.Equal(outpost, world.Residents.Get(g).HaulFor));
        sim.Enqueue(new SetAlarmCommand(false));
        sim.Step(3);

        // Everything, the last partial load too, reaches the main storage; the guards drop the assignment and drill at home.
        JobTestWorld.StepUntil(sim, () => JobTestWorld.Stored(sim, outpost, "ore") == 0 && guards.All(g => world.Residents.Get(g).HaulFor == EntityId.None), 12_000);
        Assert.Equal((3 * load) + 5, JobTestWorld.Stored(sim, storage, "ore"));
        Assert.Equal(guards, WorkCrews.Of(world, barracks));
        JobTestWorld.StepUntil(sim, () => guards.All(g => JobBoard.DutyOf(sim, g) is SoldierDuty.Drill or SoldierDuty.Patrol), 4000);
        Assert.All(guards, g => Assert.Equal(barracks, JobTestWorld.JobOf(sim, g).Building));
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
        int load = sim.Content.Economy.CarryCapacity;
        JobTestWorld.Fill(sim, outpost, "ore", 6 * load);
        Assert.Equal(BuildResult.Ok, Order(sim, new SendHaulersCommand(outpost, 1)).Result);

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
            Assert.Equal((outpost, phase), (twin.World!.Residents.Get(guard).HaulFor, twin.World.Jobs.Get(guard).Phase));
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
    public void ABrokenHomeOrHaulIsRefusedOnLoad()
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
            ("a haul for a storage", w => Set(w, guards[0], r => r with { HaulFor = storage })),
            ("a farmer sent to haul", w => Set(w, farmer, r => r with { HaulFor = outpost })),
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
