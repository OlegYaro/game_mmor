using Core.Buildings;
using Core.Content;
using Core.DevConsole;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Logging;
using Core.Sim;
using Core.Tests.Sim;
using Core.WorldGen;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;
using ConsoleType = Core.DevConsole.DevConsole;

namespace Core.Tests.Jobs;

/// <summary>
/// A load no storage takes (FR-ECO-01, FR-NPC-06): the resident that holds it says why it stands idle
/// (<see cref="JobBoard.LoadRefusal"/>, the <c>jobs</c> console command), and the player is warned once per game day per
/// item when a resident or the hero holds an item every storage refuses (<see cref="EconomyEventKind.ItemRefused"/>,
/// <see cref="EconomyEventKind.StoragesFull"/>).
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class UndeliverableLoadTests
{
    private static int Food => ItemCategories.BitOf(ItemCategories.Food);

    private static EconomyEvent[] Warnings(Simulation sim) =>
        [.. sim.World!.EconomyEvents.Where(e => e.Kind is EconomyEventKind.ItemRefused or EconomyEventKind.StoragesFull)];

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-06")]
    public void AResidentWhoseLoadNoFilterAllowsSaysSoAndThePlayerIsWarnedOncePerDay()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId lumberjack = Spawn(sim, "lumberjack");
        SetPriorities(sim, lumberjack, (JobKind.Chop, 1));
        StepUntil(sim, () => JobOf(sim, lumberjack).Phase == JobPhase.Working);
        Assert.Equal(StorageRefusal.None, JobBoard.LoadRefusal(sim, lumberjack)); // working
        sim.Enqueue(new SetStorageFilterCommand(storage, Food));
        sim.Step();
        Assert.Equal(StorageRefusal.Filtered, Storages.RefusalOf(sim, Item(sim, "wood")));
        Assert.Empty(Warnings(sim)); // nobody holds wood yet

        // The full load has nowhere to go: the resident stands idle with it and says why; one warning.
        StepUntil(sim, () => JobOf(sim, lumberjack).Kind == JobKind.None && JobOf(sim, lumberjack).IsCarrying);
        Assert.Equal(StorageRefusal.Filtered, JobBoard.LoadRefusal(sim, lumberjack));
        EconomyEvent first = Assert.Single(Warnings(sim));
        Assert.Equal((EconomyEventKind.ItemRefused, "wood", sim.Content.Economy.CarryCapacity, 0), (first.Kind, first.Item, first.Amount, first.Lost));
        Assert.Contains(sim.Log.GetEvents(), e => e.Tick == first.Tick && e.Level == LogLevel.Warning && e.Category == EconomyRules.LogCategory);

        var console = new ConsoleType(new DevConsoleContext(new SimulationHolder(sim), new TickScheduler(10), new SimLog(), SimTestData.Real, Path.GetTempPath()));
        Assert.Contains(console.Execute("jobs").Lines,
            l => l.Contains(": no job, nowhere to put the load: no storage filter allows it (looks again at tick ", StringComparison.Ordinal));

        // It keeps looking, but the warning comes again only on the next day.
        long day = sim.Calendar.At(first.Tick).Day;
        StepUntil(sim, () => Warnings(sim).Length == 2, limit: sim.Calendar.TicksPerDay + sim.Content.Economy.IdleThinkMaxIntervalTicks + 1);
        EconomyEvent second = Warnings(sim)[1];
        Assert.Equal(day + 1, sim.Calendar.At(second.Tick).Day);
        Assert.Equal((EconomyEventKind.ItemRefused, "wood"), (second.Kind, second.Item));

        // The filter allows wood again: the status clears and the load goes in.
        sim.Enqueue(new SetStorageFilterCommand(storage, ItemCategories.AllMask));
        sim.Step();
        Assert.Equal(StorageRefusal.None, JobBoard.LoadRefusal(sim, lumberjack));
        StepUntil(sim, () => Stored(sim, storage, "wood") > 0);
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    public void AFullStorageTakesTheLoadIntoItsYardAndOnlyAFilterOrNoStorageKeepItInTheHands()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId resident = SpawnIdle(sim, "builder");
        DefId wood = Item(sim, "wood");
        Fill(sim, storage, "stone", 50 * 19);
        Fill(sim, storage, "berries", 100);
        Assert.Equal(StorageRefusal.Full, Storages.RefusalOf(sim, wood));

        // A load of wood (as if a job had ended): every stack is full, so it carries the load to the storage's yard (wave 1b,
        // ECO-053), where it waits; nobody is warned about it.
        ref ResidentJob job = ref sim.World!.Jobs.Get(resident);
        job = job with { CarryItem = wood, CarryCount = 3, NextThinkTick = sim.Tick + 1 };
        sim.Step();
        Assert.Equal(StorageRefusal.None, JobBoard.LoadRefusal(sim, resident));
        Assert.Equal((JobKind.Deliver, storage), (JobOf(sim, resident).Kind, JobOf(sim, resident).Storage));
        StepUntil(sim, () => !JobOf(sim, resident).IsCarrying);
        Assert.Equal(3, sim.World.YardCount(storage, wood));
        Assert.Empty(Warnings(sim));

        // A filter that refuses wood everywhere: the load stays with the resident and the player is warned.
        ref ResidentJob again = ref sim.World.Jobs.Get(resident);
        sim.Enqueue(new SetStorageFilterCommand(storage, ItemCategories.BitOf(ItemCategories.Food)));
        sim.Step();
        again = ref sim.World.Jobs.Get(resident);
        again = again with { CarryItem = wood, CarryCount = 3, NextThinkTick = sim.Tick + 1 };
        sim.Step();
        Assert.Equal(StorageRefusal.Filtered, JobBoard.LoadRefusal(sim, resident));
        EconomyEvent refused = Assert.Single(Warnings(sim));
        Assert.Equal((EconomyEventKind.ItemRefused, "wood", 3), (refused.Kind, refused.Item, refused.Amount));

        // Without any storage the status says so, but nobody is warned (the hero gathers before the first storage).
        (Simulation empty, _) = NewSettlement(storage: false);
        EntityId other = SpawnIdle(empty, "builder");
        Assert.Equal(StorageRefusal.NoStorage, Storages.RefusalOf(empty, wood));
        ref ResidentJob load = ref empty.World!.Jobs.Get(other);
        load = load with { CarryItem = wood, CarryCount = 3, NextThinkTick = empty.Tick + 1 };
        empty.Step(20);
        Assert.Equal(StorageRefusal.NoStorage, JobBoard.LoadRefusal(empty, other));
        Assert.Empty(Warnings(empty));
        Assert.True(JobOf(empty, other).IsCarrying);

        // Not a resident, or nothing carried: no refusal.
        Assert.Equal(StorageRefusal.None, JobBoard.LoadRefusal(empty, empty.World.HeroEntity));
        Assert.Equal(StorageRefusal.None, JobBoard.LoadRefusal(sim, Spawn(sim, "farmer")));
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-06")]
    public void AnIdleResidentWithEmptyHandsWhoseWorkHasNoRoomSaysNoRoomInsteadOfWaitingForWork()
    {
        // The only storage is full (stone and boards take all 20 stacks); there is a field. A lumberjack and a farmer
        // stand idle with empty hands: wood and vegetables have no room, and nothing else they would do either.
        (Simulation sim, EntityId storage) = NewSettlement();
        Build(sim, "field");
        Fill(sim, storage, "stone", 50 * 19);
        Fill(sim, storage, "lumber", 100); // not food: the food stays short of its limit (wave 1b)
        EntityId lumberjack = Spawn(sim, "lumberjack");
        EntityId farmer = Spawn(sim, "farmer");
        sim.Step(20);
        foreach (EntityId resident in new[] { lumberjack, farmer })
        {
            Assert.Equal(JobKind.None, JobOf(sim, resident).Kind);
            Assert.False(JobOf(sim, resident).IsCarrying);
            Assert.Equal(StorageRefusal.None, JobBoard.LoadRefusal(sim, resident));
            Assert.Equal(StorageRefusal.Full, JobBoard.IdleRefusal(sim, resident));
        }

        var console = new ConsoleType(new DevConsoleContext(new SimulationHolder(sim), new TickScheduler(10), new SimLog(), SimTestData.Real, Path.GetTempPath()));
        Assert.Equal(2, console.Execute("jobs").Lines.Count(l => l.Contains(": no job, no room in the storages for its work (looks again at tick ", StringComparison.Ordinal)));

        // Room for wood again: the lumberjack's status clears and it goes chopping; the farmer still has no room.
        ref Inventory stock = ref sim.World!.Inventories.Get(storage);
        stock = stock.Remove(Item(sim, "stone"), 50, out _);
        Assert.Equal(StorageRefusal.None, JobBoard.IdleRefusal(sim, lumberjack));
        Assert.Equal(StorageRefusal.None, JobBoard.IdleRefusal(sim, farmer)); // one free stack takes vegetables too
        StepUntil(sim, () => JobOf(sim, lumberjack).Kind == JobKind.Chop, limit: sim.Content.Economy.IdleThinkMaxIntervalTicks + 10);
        Assert.Equal(StorageRefusal.None, JobBoard.IdleRefusal(sim, lumberjack)); // working

        // A filter that refuses everything, and no storage at all, are told apart; a miner without a mine and a resident whose
        // own work yields nothing (a builder) only wait for work.
        (Simulation filtered, EntityId only) = NewSettlement();
        filtered.Enqueue(new SetStorageFilterCommand(only, 0));
        filtered.Step();
        EntityId refused = Spawn(filtered, "lumberjack");
        EntityId noMine = Spawn(filtered, "miner");
        EntityId builder = Spawn(filtered, "builder");
        filtered.Step(20);
        Assert.Equal(StorageRefusal.Filtered, JobBoard.IdleRefusal(filtered, refused));
        Assert.Equal(StorageRefusal.None, JobBoard.IdleRefusal(filtered, noMine));
        Assert.Equal(StorageRefusal.None, JobBoard.IdleRefusal(filtered, builder));
        (Simulation empty, _) = NewSettlement(storage: false);
        EntityId alone = Spawn(empty, "lumberjack");
        empty.Step(20);
        Assert.Equal(StorageRefusal.NoStorage, JobBoard.IdleRefusal(empty, alone));
        Assert.Equal(StorageRefusal.None, JobBoard.IdleRefusal(empty, empty.World!.HeroEntity));
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-06")]
    public void AnAssignedMinerAndACraftsmanCountByTheirBuildingsItems()
    {
        // A mine on the vein and a sawmill below the hold of its boards; the storage is full. The miner (assigned by "+") counts by
        // ore, the craftsman by the sawmill's lumber: both have no room.
        (Simulation sim, EntityId storage, EntityId mine) = MineJobTests.NewMine();
        EntityId sawmill = Build(sim, "sawmill");
        sim.Enqueue(new SetStockLimitCommand("lumber", 5));
        sim.Step();
        Fill(sim, storage, "wood", 100 * 19);
        Fill(sim, storage, "berries", 100);
        EntityId miner = Spawn(sim, "builder");
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(mine, 1)).Result);
        EntityId craftsman = Spawn(sim, "builder");
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(sawmill, 1)).Result);
        sim.Step(20);
        Assert.Equal(StorageRefusal.Full, JobBoard.IdleRefusal(sim, miner));
        Assert.Equal(StorageRefusal.Full, JobBoard.IdleRefusal(sim, craftsman));

        // At «держать 0» the sawmill yields nothing: the craftsman only waits for work.
        sim.Enqueue(new SetStockLimitCommand("lumber", 0));
        sim.Step();
        Assert.Equal(StorageRefusal.None, JobBoard.IdleRefusal(sim, craftsman));
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-HERO-02")]
    public void TheHeroGatheringAnItemNoStorageTakesWarnsTheSameWay()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        sim.Enqueue(new SetStorageFilterCommand(storage, Food));
        sim.Step();
        (int x, int y) = Heroes.HeroTestWorld.NearestNode(sim, ResourceKind.Tree);
        sim.Enqueue(new GatherCommand(x, y));
        DefId wood = Item(sim, "wood");
        int before = Heroes.HeroTestWorld.InventoryOf(sim).Count(wood);
        StepUntil(sim, () => Heroes.HeroTestWorld.InventoryOf(sim).Count(wood) > before);

        EconomyEvent warning = Assert.Single(Warnings(sim));
        Assert.Equal((EconomyEventKind.ItemRefused, "wood", Heroes.HeroTestWorld.InventoryOf(sim).Count(wood)), (warning.Kind, warning.Item, warning.Amount));
        int actions = Heroes.HeroTestWorld.InventoryOf(sim).Count(wood);
        sim.Step(3 * sim.Content.Hero.ActionTicksOf(sim.Content.Hero.Gathering.Single(g => g.Source == "tree")));
        Assert.True(Heroes.HeroTestWorld.InventoryOf(sim).Count(wood) > actions); // more actions, same day: no new warning
        Assert.Single(Warnings(sim));

        // Without a storage the hero gathers in peace.
        (Simulation early, _) = NewSettlement(storage: false);
        (x, y) = Heroes.HeroTestWorld.NearestNode(early, ResourceKind.Tree);
        early.Enqueue(new GatherCommand(x, y));
        before = Heroes.HeroTestWorld.InventoryOf(early).Count(wood);
        StepUntil(early, () => Heroes.HeroTestWorld.InventoryOf(early).Count(wood) > before);
        Assert.Empty(Warnings(early));
    }
}
