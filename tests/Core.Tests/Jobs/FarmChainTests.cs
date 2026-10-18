using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Jobs;

/// <summary>
/// The farm chains of M3b (FR-ECO-02, ADR 0009): a wheat field is farmed like a vegetable field and the mill grinds its
/// wheat from the storage; a pasture yields wool every cycle and a hide every third cycle, which waits at the pasture
/// (one item type per load) until a worker with empty hands carries it to a storage on its own trip.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class FarmChainTests
{
    // A resident of `profession` that does nothing but `only`.
    private static EntityId SpawnOnly(Simulation sim, string profession, JobKind only)
    {
        EntityId resident = Spawn(sim, profession);
        foreach (JobKind kind in JobKinds.WorkTypes)
        {
            sim.Enqueue(new SetWorkPriorityCommand(resident, JobKinds.NameOf(kind), kind == only ? 1 : 0));
        }

        sim.Step();
        return resident;
    }

    private static WorkBonus BonusOf(Simulation sim, EntityId building) => sim.World!.WorkBonuses.Get(building);

    // Items held minus the ledger's inflow and outflow, per item: constant while every move is counted (the tests put
    // items straight into storages, so it is not 0).
    private static long[] Drift(Simulation sim)
    {
        long[] held = BotSimulation.Census(sim);
        EconomyLedger ledger = sim.World!.Ledger;
        for (int value = 1; value < held.Length; value++)
        {
            held[value] -= ledger.Inflow(new DefId(value)) - ledger.Outflow(new DefId(value));
        }

        return held;
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void AWheatFieldIsFarmedLikeAFieldAndTheMillGrindsItsWheatIntoFlourAndTheBakeryBakesBread()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId field = Build(sim, "wheat_field");
        EntityId mill = Build(sim, "mill");
        EntityId bakery = Build(sim, "bakery");
        WorkDef work = Construction.LevelOf(sim.Content, sim.World!.Buildings.Get(field)).Work!;
        Assert.Equal(new WorkDef("farm", 2, 900, "wheat", 4), work);
        Assert.False(sim.World.WorkBonuses.Has(field)); // no bonus, no component
        long[] drift = Drift(sim);

        EntityId farmer = SpawnOnly(sim, "farmer", JobKind.Farm);
        StepUntil(sim, () => JobOf(sim, farmer) is { Kind: JobKind.Farm, CarryCount: 4 }, 40_000);
        Assert.Equal((field, Item(sim, "wheat")), (JobOf(sim, farmer).Building, JobOf(sim, farmer).CarryItem));
        StepUntil(sim, () => Stored(sim, storage, "wheat") == sim.Content.Economy.CarryCapacity, 40_000);

        EntityId miller = SpawnOnly(sim, "craftsman", JobKind.Craft);
        sim.Enqueue(new SetWorkshopOrderCommand(mill, 2));
        sim.Enqueue(new SetWorkshopOrderCommand(bakery, 1));
        sim.Step();
        StepUntil(sim, () => Stored(sim, storage, "bread") == 2, 40_000);
        Assert.Equal(2L, sim.World.Ledger.Get(LedgerFlow.Produced, Item(sim, "flour")));
        Assert.Equal(4L, sim.World.Ledger.Get(LedgerFlow.Consumed, Item(sim, "wheat")));
        Assert.Equal(1L, sim.World.Ledger.Get(LedgerFlow.Consumed, Item(sim, "flour")));
        StepUntil(sim, () => Stored(sim, storage, "flour") == 1);
        Assert.Equal(JobKind.Craft, JobKinds.WorkTypes.Single(k => sim.World.Residents.Get(miller).Priorities.Get(k) == 1));
        Assert.Equal(drift, Drift(sim));
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-NPC-06")]
    public void APastureYieldsWoolEveryCycleAndAHideEveryThirdThatWaitsUntilEmptyHandsCarryItAway()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId pasture = Build(sim, "pasture");
        WorkDef work = Construction.LevelOf(sim.Content, sim.World!.Buildings.Get(pasture)).Work!;
        Assert.Equal(("farm", 1, 1200, "wool", 2), (work.Job, work.Slots, work.CycleTicks!.Value, work.Item!, work.Yield!.Value));
        Assert.Equal(new WorkBonusDef("hide", 1, 3), work.Bonus);
        Assert.Equal(new WorkBonus(0, 0), BonusOf(sim, pasture)); // created with the building
        long[] drift = Drift(sim);
        EntityId farmer = SpawnOnly(sim, "farmer", JobKind.Farm);

        // Two cycles: wool in the load, the cycles counted at the pasture.
        StepUntil(sim, () => JobOf(sim, farmer).CarryCount == 4, 40_000);
        Assert.Equal(new WorkBonus(2, 0), BonusOf(sim, pasture));
        StepUntil(sim, () => JobOf(sim, farmer).CarryCount == 6, 40_000);
        Assert.Equal(new WorkBonus(0, 1), BonusOf(sim, pasture)); // the third brings a hide; it waits at the pasture
        Assert.Equal(Item(sim, "wool"), JobOf(sim, farmer).CarryItem);
        Assert.Equal(1L, sim.World.Ledger.Get(LedgerFlow.Harvested, Item(sim, "hide")));

        // Ten cycles fill the load (20 wool): three hides wait, the wool is delivered.
        StepUntil(sim, () => JobOf(sim, farmer).Kind == JobKind.Deliver, 40_000);
        Assert.Equal((Item(sim, "wool"), 20), (JobOf(sim, farmer).CarryItem, JobOf(sim, farmer).CarryCount));
        Assert.Equal(new WorkBonus(1, 3), BonusOf(sim, pasture));
        StepUntil(sim, () => Stored(sim, storage, "wool") == 20, 40_000);

        // Back with empty hands: the hides first, on a trip of their own, then the wool again.
        StepUntil(sim, () => JobOf(sim, farmer).CarryItem == Item(sim, "hide"), 40_000);
        Assert.Equal((JobKind.Deliver, 3), (JobOf(sim, farmer).Kind, JobOf(sim, farmer).CarryCount));
        Assert.Equal(new WorkBonus(1, 0), BonusOf(sim, pasture));
        StepUntil(sim, () => Stored(sim, storage, "hide") == 3, 40_000);
        StepUntil(sim, () => JobOf(sim, farmer) is { Kind: JobKind.Farm, Phase: JobPhase.Working }, 40_000);
        Assert.Equal(0, JobOf(sim, farmer).CarryCount);
        Assert.Equal(drift, Drift(sim)); // waiting hides are counted as held
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-NPC-06")]
    public void AFieldWhoseItemNoStorageTakesDoesNotKeepTheFarmerFromAnotherField()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId field = Build(sim, "field");
        EntityId pasture = Build(sim, "pasture", minDistance: 6);
        sim.Enqueue(new SetStorageFilterCommand(storage, ItemCategories.BitOf("resource"))); // wool, not vegetables
        sim.Step();
        EntityId farmer = SpawnOnly(sim, "farmer", JobKind.Farm);

        StepUntil(sim, () => JobOf(sim, farmer).Kind == JobKind.Farm);
        Assert.Equal(pasture, JobOf(sim, farmer).Building);

        // Vegetables allowed again: the nearer field wins the next look.
        sim.Enqueue(new SetStorageFilterCommand(storage, ItemCategories.AllMask));
        StepUntil(sim, () => JobOf(sim, farmer) is { Kind: JobKind.Farm } j && j.Building == field, 60_000);
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void AtMostOneStackOfTheBonusWaitsAndADemolitionSendsItToTheStorages()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId pasture = Build(sim, "pasture");
        int stack = sim.Content.Get<ItemDef>(Item(sim, "hide")).StackSize;
        sim.World!.WorkBonuses.Get(pasture) = new WorkBonus(2, stack - 1); // set straight into the component
        long[] drift = Drift(sim);
        EntityId farmer = SpawnOnly(sim, "farmer", JobKind.Farm);

        // The farmer came with empty hands: the waiting hides go first.
        StepUntil(sim, () => JobOf(sim, farmer).CarryItem == Item(sim, "hide"), 40_000);
        Assert.Equal((sim.Content.Economy.CarryCapacity, stack - 1 - sim.Content.Economy.CarryCapacity),
            (JobOf(sim, farmer).CarryCount, BonusOf(sim, pasture).Waiting));
        Assert.Equal(drift, Drift(sim));

        // Back at the cycles with wool in the load (no more pick-ups until it is delivered), a full stack waits: the bonus
        // of the third cycle is not made, the wool is.
        StepUntil(sim, () => JobOf(sim, farmer) is { Kind: JobKind.Farm, Phase: JobPhase.Working, CarryCount: > 0 }, 60_000);
        sim.World.WorkBonuses.Get(pasture) = new WorkBonus(2, stack);
        drift = Drift(sim);
        int wool = JobOf(sim, farmer).CarryCount;
        StepUntil(sim, () => JobOf(sim, farmer).CarryCount == wool + 2, 40_000);
        Assert.Equal(new WorkBonus(0, stack), BonusOf(sim, pasture));
        Assert.Equal(drift, Drift(sim));

        // Demolished: the waiting hides go to the storage with the refund (the farmer keeps its wool and delivers it).
        sim.World.WorkBonuses.Get(pasture) = new WorkBonus(1, 5);
        drift = Drift(sim);
        int hides = Stored(sim, storage, "hide");
        Assert.Equal(BuildResult.Ok, Order(sim, new DemolishBuildingCommand(pasture)).Result);
        Assert.Equal(hides + 5, Stored(sim, storage, "hide"));
        Assert.False(sim.World.WorkBonuses.Has(pasture));
        Assert.Equal(drift, Drift(sim));
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void WithoutRoomForTheBonusTheWorkerGoesStraightToTheCyclesAndTakesTheBonusOnceThereIsRoom()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId pasture = Build(sim, "pasture");
        Fill(sim, storage, "stone", 50 * 19); // 19 of 20 stacks
        Fill(sim, storage, "wool", 99);       // the last one: room for one wool, none for a hide
        sim.World!.WorkBonuses.Get(pasture) = new WorkBonus(0, 2);
        EntityId farmer = SpawnOnly(sim, "farmer", JobKind.Farm);

        StepUntil(sim, () => JobOf(sim, farmer) is { Kind: JobKind.Farm, Phase: JobPhase.Working }, 40_000);
        Assert.Equal(0, JobOf(sim, farmer).CarryCount);
        Assert.Equal(new WorkBonus(0, 2), BonusOf(sim, pasture)); // the hides wait

        // A second storage: the wool goes there, and the farmer, back with empty hands, takes the hides.
        EntityId second = Build(sim, "storage");
        StepUntil(sim, () => StoredEverywhere(sim, "hide") > 0, 60_000);
        Assert.Equal(5, Stored(sim, second, "hide")); // the two waiting and one of every third of the ten cycles
        Assert.Equal(0, BonusOf(sim, pasture).Waiting);
    }
}
