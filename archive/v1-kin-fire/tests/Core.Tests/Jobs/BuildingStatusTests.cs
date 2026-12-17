using Core.Content;
using Core.Entities;
using Core.Jobs;
using Core.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Jobs;

/// <summary>
/// Wave 1b (plan §2.B п. 6, UI-016): the status line of a building in the inspector — "Standing: no workers", the stock limit,
/// "Waiting: no wood", no order, a full storage; nothing for a working building or for anything that is no building.
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class BuildingStatusTests
{
    [Fact]
    [Trait("Req", "FR-UI-01")]
    public void AFieldSaysNoWorkersThenItsLimitAndAWorkedFieldSaysNothing()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId field = Build(sim, "field");
        Assert.Equal(new BuildingStatus(BuildingStatusKind.NoWorkers), BuildingStatuses.Of(sim, field));

        // A farmer assigned: nothing to say.
        Spawn(sim, Laborer);
        Assert.Equal(Core.Buildings.BuildResult.Ok, Order(sim, new AssignWorkerCommand(field, 1)).Result);
        Assert.Equal(default, BuildingStatuses.Of(sim, field));

        // The food at its limit: the field rests and names the limit.
        sim.Enqueue(new SetStockLimitCommand("food", 0));
        sim.Step();
        BuildingStatus resting = BuildingStatuses.Of(sim, field);
        Assert.Equal(BuildingStatusKind.LimitReached, resting.Kind);
        Assert.Equal(sim.Content.Labor.LimitIndexOf("food"), resting.Limit);
    }

    [Fact]
    [Trait("Req", "FR-UI-01")]
    public void AWorkshopSaysItsHoldThenTheMissingInputThenNoWorkers()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        // Step 2 wave 2.3в: a new workshop works by the hold of its product at once (it waits for wood); «держать 0» switches it off
        // and the status names the product's limit.
        Assert.Equal(new BuildingStatus(BuildingStatusKind.WaitsForInput, "wood"), BuildingStatuses.Of(sim, sawmill));
        sim.Enqueue(new SetStockLimitCommand("lumber", 0));
        sim.Step();
        Assert.Equal(new BuildingStatus(BuildingStatusKind.LimitReached, "lumber", Limit: sim.Content.Labor.LimitIndexOf("lumber")), BuildingStatuses.Of(sim, sawmill));

        sim.Enqueue(new SetStockLimitCommand("lumber", 5));
        sim.Step();
        int wood = Core.Buildings.Construction.CountAvailable(sim, Item(sim, "wood"));
        if (wood > 0)
        {
            ref Core.Heroes.Inventory stock = ref sim.World!.Inventories.Get(storage);
            stock = stock.Remove(Item(sim, "wood"), wood, out _);
        }

        Assert.Equal(new BuildingStatus(BuildingStatusKind.WaitsForInput, "wood"), BuildingStatuses.Of(sim, sawmill));

        Fill(sim, storage, "wood", 100);
        Assert.Equal(new BuildingStatus(BuildingStatusKind.NoWorkers), BuildingStatuses.Of(sim, sawmill));
    }

    [Fact]
    [Trait("Req", "FR-UI-01")]
    public void AFullStorageSaysSoAndNothingElseHasAStatus()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        Assert.Equal(default, BuildingStatuses.Of(sim, storage));
        Fill(sim, storage, "stone", RoomLeft(sim, storage) - 1);
        Assert.Equal(default, BuildingStatuses.Of(sim, storage)); // one unit of room left
        Fill(sim, storage, "stone", 1);
        Assert.Equal(new BuildingStatus(BuildingStatusKind.StorageFull), BuildingStatuses.Of(sim, storage)); // its capacity in units

        // A house has no work; an unknown entity has no status.
        Assert.Equal(default, BuildingStatuses.Of(sim, Build(sim, "house")));
        Assert.Equal(default, BuildingStatuses.Of(sim, new EntityId(999, 1)));
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-ECO-01")]
    public void AWorkshopPausesAtTheProductsHoldAndGoesOnBelowIt()
    {
        // Wave 1b (CTRL-022), step 2 wave 2.3в: "hold 10 lumber" — the sawmill stops making lumber once 10 are stored (a load in
        // hands is finished and delivered), says so, and starts again when the stock falls below the hold, nobody ordering anything.
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        Fill(sim, storage, "wood", 400);
        sim.Enqueue(new SetStockLimitCommand("lumber", 10));
        Spawn(sim, Laborer);
        sim.Step();
        Assert.Equal(Core.Buildings.BuildResult.Ok, Order(sim, new AssignWorkerCommand(sawmill, 1)).Result);
        DefId lumber = Item(sim, "lumber");
        StepUntil(sim, () => Core.Buildings.Construction.CountAvailable(sim, lumber) >= 10, 30_000);
        sim.Step(6000);
        int stored = Core.Buildings.Construction.CountAvailable(sim, lumber);
        Assert.InRange(stored, 10, 10 + sim.Content.Economy.CarryCapacity);
        Assert.Equal(BuildingStatusKind.LimitReached, BuildingStatuses.Of(sim, sawmill).Kind);

        ref Core.Heroes.Inventory stock = ref sim.World!.Inventories.Get(storage);
        stock = stock.Remove(lumber, stored, out _);
        StepUntil(sim, () => Core.Buildings.Construction.CountAvailable(sim, lumber) > 0, 30_000);
    }
}
