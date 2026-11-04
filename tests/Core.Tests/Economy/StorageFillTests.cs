using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Sim;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Economy;

/// <summary>
/// How full the main storages are (wave 1a, UI-006): <see cref="StorageFill.Capture"/> counts the stacks in use against the
/// stacks of every available storage of the player, so the top bar can show "stacks X of Y" with a colour by threshold.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class StorageFillTests
{
    [Fact]
    [Trait("Req", "FR-ECO-01")]
    public void TheFillCountsTheStacksInUseAgainstEveryStackOfTheStorage()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        Inventory stock = sim.World!.Inventories.Get(storage);
        int before = stock.UsedStacks;

        StorageFill fill = StorageFill.Capture(sim);

        StorageStacks only = Assert.Single(fill.Storages);
        Assert.Equal(storage, only.Storage);
        Assert.Equal(stock.Backpack.Count, fill.Capacity);
        Assert.Equal(before, fill.Used);
        Assert.Equal(before * 1000 / stock.Backpack.Count, fill.Permille);

        // Twenty swords (a stack holds ten) take two stacks more.
        Assert.Equal(0, Stored(sim, storage, "sword"));
        Fill(sim, storage, "sword", 2 * sim.Content.Get<Core.Content.ItemDef>(Item(sim, "sword")).StackSize);
        StorageFill after = StorageFill.Capture(sim);
        Assert.Equal(fill.Used + 2, after.Used);
        Assert.True(after.Used > fill.Used);
        Assert.Equal(sim.World.Inventories.Get(storage).UsedStacks, after.Used);
        Assert.Equal(0, after.FullStorages);
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    public void AStorageWithEveryStackInUseIsFullAndCounts1000Permille()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        int stacks = sim.World!.Inventories.Get(storage).Backpack.Count;
        Fill(sim, storage, "wood", Storages.RoomFor(sim, storage, Item(sim, "wood")));

        StorageFill fill = StorageFill.Capture(sim);

        Assert.Equal(stacks, fill.Used);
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
