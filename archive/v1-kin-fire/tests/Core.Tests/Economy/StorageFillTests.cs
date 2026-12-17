using Core.Economy;
using Core.Entities;
using Core.Sim;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Economy;

/// <summary>
/// How full the main storages are (wave 1a, UI-006; step 2 wave 2.3г: in units): <see cref="StorageFill.Capture"/> counts the
/// items held against the capacity in units of every available storage of the player, so the top bar can show "storage N of
/// M" with a colour by threshold.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class StorageFillTests
{
    [Fact]
    [Trait("Req", "FR-ECO-01")]
    public void TheFillCountsTheItemsHeldAgainstTheCapacityInUnits()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        int before = Storages.TotalStored(sim.World!, storage);
        int capacity = Storages.CapacityOf(sim.Content, sim.World!.Buildings.Get(storage));

        StorageFill fill = StorageFill.Capture(sim);

        StorageUnits only = Assert.Single(fill.Storages);
        Assert.Equal((storage, before, capacity), (only.Storage, only.Used, only.Capacity));
        Assert.Equal(4000, fill.Capacity); // the storage I holds 4000 items (buildings.json)
        Assert.Equal(before, fill.Used);
        Assert.Equal(before * 1000 / capacity, fill.Permille);

        // Twenty swords count twenty units, whatever their stack size.
        Assert.Equal(0, Stored(sim, storage, "sword"));
        Fill(sim, storage, "sword", 20);
        StorageFill after = StorageFill.Capture(sim);
        Assert.Equal(fill.Used + 20, after.Used);
        Assert.Equal(0, after.FullStorages);
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    public void AStorageHoldingItsCapacityIsFullAndCounts1000Permille()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        FillUp(sim, storage, "wood");

        StorageFill fill = StorageFill.Capture(sim);

        Assert.Equal(fill.Capacity, fill.Used);
        Assert.Equal(1000, fill.Permille);
        Assert.Equal(1, fill.FullStorages);
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    public void WithoutAStorageThereIsNothingToFill()
    {
        (Simulation sim, _) = NewSettlement(storage: false);

        StorageFill fill = StorageFill.Capture(sim);

        Assert.Equal(0, fill.Capacity);
        Assert.Equal(0, fill.Permille);
        Assert.Empty(fill.Storages);
    }
}
