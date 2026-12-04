using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Sim;
using Core.Tests.Buildings;
using Game.World;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Economy;

/// <summary>
/// Step 2 wave 2.3г: the goods of a storage on the map are heaps by the share of its capacity in units it holds (no full stack
/// per tile any more): none when empty, one per quarter begun, all four when full; the biggest piles first.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class StorageHeapsTests
{
    [Theory]
    [InlineData(0, 2000, 0)]
    [InlineData(1, 2000, 1)]
    [InlineData(500, 2000, 1)]
    [InlineData(501, 2000, 2)]
    [InlineData(1500, 2000, 3)]
    [InlineData(1501, 2000, 4)]
    [InlineData(2000, 2000, 4)]
    [InlineData(2500, 2000, 4)]
    [InlineData(10, 0, 0)]
    public void OneHeapPerQuarterOfTheCapacityBegun(int used, int capacity, int heaps) =>
        Assert.Equal(heaps, StorageHeaps.CountOf(used, capacity));

    [Fact]
    public void TheHeapsStandInSymmetricPairsInFrontOfTheFootprint()
    {
        for (int i = 0; i < StorageHeaps.Slots; i += 2)
        {
            (int dx, int dy) = StorageHeaps.OffsetOf(i);
            Assert.Equal((-dx, dy), StorageHeaps.OffsetOf(i + 1));
            Assert.True(dy < 0 && dx != 0);
        }
    }

    [Fact]
    public void TheHeapsShowTheBiggestPilesFirstAndStartOverWhenGoodsAreFewerThanHeaps()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        ref Inventory stock = ref sim.World!.Inventories.Get(storage);
        stock = Inventory.Create(0, 0);
        Assert.Empty(StorageHeaps.GoodsOf(sim, storage));

        int capacity = Storages.CapacityOf(sim.Content, sim.World.Buildings.Get(storage));
        Fill(sim, storage, "stone", capacity / 10);
        Fill(sim, storage, "wood", capacity / 2);
        Assert.Equal(["wood", "stone", "wood"], StorageHeaps.GoodsOf(sim, storage)); // 60 % begun into the third quarter

        FillUp(sim, storage, "berries"); // 40 % berries: the second biggest pile
        Assert.Equal(["wood", "berries", "stone", "wood"], StorageHeaps.GoodsOf(sim, storage));
        Assert.Empty(StorageHeaps.GoodsOf(sim, new EntityId(999, 1)));
    }
}
