using Core.Content;
using Core.DevConsole;
using Core.Economy;
using Core.Entities;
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
    public void FullStoragesAndNoStorageAreToldApartAndOnlyTheFirstWarns()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId resident = SpawnIdle(sim, "builder");
        DefId wood = Item(sim, "wood");
        Fill(sim, storage, "stone", 50 * 19);
        Fill(sim, storage, "berries", 100);
        Assert.Equal(StorageRefusal.Full, Storages.RefusalOf(sim, wood));

        // A load of wood (as if a job had ended): the resident looks at once and finds every storage full.
        ref ResidentJob job = ref sim.World!.Jobs.Get(resident);
        job = job with { CarryItem = wood, CarryCount = 3, NextThinkTick = sim.Tick + 1 };
        sim.Step();
        Assert.Equal(StorageRefusal.Full, JobBoard.LoadRefusal(sim, resident));
        EconomyEvent full = Assert.Single(Warnings(sim));
        Assert.Equal((EconomyEventKind.StoragesFull, "wood", 3), (full.Kind, full.Item, full.Amount));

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
        sim.Step(3 * sim.Content.Hero.Gathering.Single(g => g.Source == "tree").TicksPerAction);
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
