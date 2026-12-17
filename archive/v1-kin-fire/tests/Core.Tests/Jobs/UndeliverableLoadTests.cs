using Core.Buildings;
using Core.DevConsole;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Logging;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;
using ConsoleType = Core.DevConsole.DevConsole;

namespace Core.Tests.Jobs;

/// <summary>
/// A load or a work that finds no room (FR-ECO-01, FR-NPC-06; step 2 wave 2.3г: the storages hold their capacity in units, no
/// filters, no yards): the resident keeps its load in its hands and its one idle explanation (<see cref="JobBoard.IdleReasonOf"/>,
/// the <c>jobs</c> console command) says the storages are full; a trade whose work has no room says the same with empty hands.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class UndeliverableLoadTests
{
    private static ConsoleType Console(Simulation sim) =>
        new(new DevConsoleContext(new SimulationHolder(sim), new TickScheduler(10), new SimLog(), SimTestData.Real, Path.GetTempPath()));

    private static void Free(Simulation sim, EntityId storage, string item, int count)
    {
        ref Inventory stock = ref sim.World!.Inventories.Get(storage);
        stock = stock.Remove(Item(sim, item), count, out int removed);
        Assert.Equal(count, removed);
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-06")]
    public void AResidentWhoseLoadFindsNoRoomKeepsItAndSaysTheStoragesAreFull()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId lumberjack = Spawn(sim, "lumberjack");
        SetPriorities(sim, lumberjack, (JobKind.Chop, 1));
        StepUntil(sim, () => JobOf(sim, lumberjack).Phase == JobPhase.Working);
        Assert.Equal(default, JobBoard.IdleReasonOf(sim, lumberjack)); // working
        FillUp(sim, storage, "stone");

        // The full load has nowhere to go: the resident stands idle with it and says why.
        StepUntil(sim, () => JobOf(sim, lumberjack) is { Kind: JobKind.None, IsCarrying: true });
        Assert.Equal(new IdleReason(IdleCause.StoragesFull, JobKind.None), JobBoard.IdleReasonOf(sim, lumberjack));
        Assert.Contains(Console(sim).Execute("jobs").Lines,
            l => l.Contains(": no job, nowhere to put the load: the storages are full (looks again at tick ", StringComparison.Ordinal));
        sim.Step(sim.Content.Economy.IdleThinkMaxIntervalTicks + 1);
        Assert.Equal(sim.Content.Economy.CarryCapacity, Carried(sim, "wood")); // it keeps looking, nothing is lost

        // Room again: the reason clears and the load goes in.
        Free(sim, storage, "stone", 50);
        Assert.Equal(default, JobBoard.IdleReasonOf(sim, lumberjack));
        StepUntil(sim, () => Stored(sim, storage, "wood") > 0);
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    public void WithoutAnyStorageALoadWaitsInTheHandsAndOnlyAResidentWithALoadSaysSo()
    {
        (Simulation sim, _) = NewSettlement(storage: false);
        EntityId resident = SpawnIdle(sim, "builder");
        ref ResidentJob load = ref sim.World!.Jobs.Get(resident);
        load = load with { CarryItem = Item(sim, "wood"), CarryCount = 3, NextThinkTick = sim.Tick + 1 };
        sim.Step(20);
        Assert.True(JobOf(sim, resident).IsCarrying);
        Assert.Equal(new IdleReason(IdleCause.StoragesFull, JobKind.None), JobBoard.IdleReasonOf(sim, resident));

        // Not a resident: no reason.
        Assert.Equal(default, JobBoard.IdleReasonOf(sim, sim.World.HeroEntity));
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-06")]
    public void AnIdleResidentWithEmptyHandsWhoseWorkHasNoRoomSaysNoRoomInsteadOfWaitingForWork()
    {
        // The only storage is full of boards; there is a field. A lumberjack and a farmer stand idle with empty hands: wood and
        // vegetables have no room, and nothing else they would do either.
        (Simulation sim, EntityId storage) = NewSettlement();
        Build(sim, "field");
        FillUp(sim, storage, "lumber"); // not food: the food stays short of its limit (wave 1b)
        EntityId lumberjack = Spawn(sim, "lumberjack");
        EntityId farmer = Spawn(sim, "farmer");
        sim.Step(20);
        foreach (EntityId resident in new[] { lumberjack, farmer })
        {
            Assert.Equal(JobKind.None, JobOf(sim, resident).Kind);
            Assert.False(JobOf(sim, resident).IsCarrying);
            Assert.Equal(new IdleReason(IdleCause.StoragesFull, JobKind.None), JobBoard.IdleReasonOf(sim, resident));
        }

        Assert.Equal(2, Console(sim).Execute("jobs").Lines.Count(l => l.Contains(": no job, no room in the storages for its work (looks again at tick ", StringComparison.Ordinal)));

        // A laborer and a miner without a mine name their own reasons even then: no hands work, no mine.
        EntityId laborer = Spawn(sim, Laborer);
        EntityId miner = Spawn(sim, "miner");
        sim.Step(20);
        Assert.Equal(IdleCause.NoHandsWork, JobBoard.IdleReasonOf(sim, laborer).Cause);
        Assert.Equal(new IdleReason(IdleCause.NoWorkplace, JobKind.Mine), JobBoard.IdleReasonOf(sim, miner));

        // Room again: the reasons clear and the lumberjack goes chopping.
        Free(sim, storage, "lumber", 50);
        Assert.Equal(default, JobBoard.IdleReasonOf(sim, lumberjack));
        Assert.Equal(default, JobBoard.IdleReasonOf(sim, farmer));
        StepUntil(sim, () => JobOf(sim, lumberjack).Kind == JobKind.Chop, limit: sim.Content.Economy.IdleThinkMaxIntervalTicks + 10);
        Assert.Equal(default, JobBoard.IdleReasonOf(sim, lumberjack)); // working

        // Without any storage the lumberjack's work has no room either.
        (Simulation empty, _) = NewSettlement(storage: false);
        EntityId alone = Spawn(empty, "lumberjack");
        empty.Step(20);
        Assert.Equal(IdleCause.StoragesFull, JobBoard.IdleReasonOf(empty, alone).Cause);
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-06")]
    public void AnAssignedMinerAndACraftsmanCountByTheirBuildingsItems()
    {
        // A mine on the vein and a sawmill below the hold of its boards; the storage is full of wood. The miner (assigned by "+")
        // counts by ore, the craftsman by the sawmill's lumber: both have no room.
        (Simulation sim, EntityId storage, EntityId mine) = MineJobTests.NewMine();
        EntityId sawmill = Build(sim, "sawmill");
        sim.Enqueue(new SetStockLimitCommand("lumber", 5));
        sim.Step();
        FillUp(sim, storage, "wood");
        EntityId miner = Spawn(sim, "builder");
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(mine, 1)).Result);
        EntityId craftsman = Spawn(sim, "builder");
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(sawmill, 1)).Result);
        sim.Step(20);
        Assert.Equal(IdleCause.StoragesFull, JobBoard.IdleReasonOf(sim, miner).Cause);
        Assert.Equal(IdleCause.StoragesFull, JobBoard.IdleReasonOf(sim, craftsman).Cause);

        // At «держать 0» the sawmill yields nothing: the craftsman's reason is the limit, not the room.
        sim.Enqueue(new SetStockLimitCommand("lumber", 0));
        sim.Step();
        Assert.Equal(IdleCause.LimitReached, JobBoard.IdleReasonOf(sim, craftsman).Cause);
    }
}
