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
/// The farm chain of M3b (FR-ECO-02, ADR 0009): a wheat field is farmed like a vegetable field, the mill grinds its wheat
/// from the storage and the bakery bakes the flour (the pasture and its bonus left the MVP on 22.10.2026, P-42).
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
            SetPriority(sim, resident, kind, kind == only ? 1 : 0);
        }

        sim.Step();
        return resident;
    }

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
        Build(sim, "mill");
        Build(sim, "bakery");
        WorkDef work = Construction.LevelOf(sim.Content, sim.World!.Buildings.Get(field)).Work!;
        Assert.Equal(new WorkDef("farm", 2, 900, "wheat", 4), work);
        long[] drift = Drift(sim);

        EntityId farmer = SpawnOnly(sim, "farmer", JobKind.Farm);
        StepUntil(sim, () => JobOf(sim, farmer) is { Kind: JobKind.Farm, CarryCount: 4 }, 40_000);
        Assert.Equal((field, Item(sim, "wheat")), (JobOf(sim, farmer).Building, JobOf(sim, farmer).CarryItem));
        StepUntil(sim, () => Stored(sim, storage, "wheat") == sim.Content.Economy.CarryCapacity / work.Yield!.Value * work.Yield.Value, 40_000); // a full load of whole cycles

        // Step 2 wave 2.3в: no orders; the mill keeps the hold of flour (2 here) and the bakery bakes while the food is short of its
        // hold, the miller running both.
        EntityId miller = SpawnOnly(sim, "craftsman", JobKind.Craft);
        sim.Enqueue(new SetStockLimitCommand("flour", 2));
        sim.Step();
        StepUntil(sim, () => Stored(sim, storage, "bread") >= 2, 40_000);
        EconomyLedger ledger = sim.World.Ledger;
        long flour = ledger.Get(LedgerFlow.Produced, Item(sim, "flour"));
        Assert.True(flour >= 1, $"flour {flour}");
        Assert.Equal(2 * flour, ledger.Get(LedgerFlow.Consumed, Item(sim, "wheat")));
        Assert.Equal(ledger.Get(LedgerFlow.Produced, Item(sim, "bread")), 2 * ledger.Get(LedgerFlow.Consumed, Item(sim, "flour")));
        Assert.InRange(Stored(sim, storage, "flour"), 0, 2 + sim.Content.Economy.CarryCapacity); // never far above its hold
        Assert.Equal(JobKind.Craft, JobKinds.WorkTypes.Single(k => sim.World.Residents.Get(miller).Priorities.Get(k) == 1));
        Assert.Equal(drift, Drift(sim));
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-NPC-06")]
    public void AFieldWhoseItemNoStorageTakesDoesNotKeepTheFarmerFromAnotherField()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId wheat = Build(sim, "wheat_field");
        EntityId field = Build(sim, "field", minDistance: 12);
        sim.Enqueue(new SetStorageFilterCommand(storage, ItemCategories.BitOf("food"))); // vegetables, not wheat
        sim.Step();
        EntityId farmer = SpawnOnly(sim, "farmer", JobKind.Farm);

        StepUntil(sim, () => JobOf(sim, farmer).Kind == JobKind.Farm);
        Assert.Equal(field, JobOf(sim, farmer).Building);

        // Wheat allowed again: the nearer wheat field (with the shorter cycle, 27.10.2026) wins the next look once the
        // vegetables are handed in.
        sim.Enqueue(new SetStorageFilterCommand(storage, ItemCategories.AllMask));
        StepUntil(sim, () => JobOf(sim, farmer) is { Kind: JobKind.Farm } j && j.Building == wheat, 60_000);
    }
}
