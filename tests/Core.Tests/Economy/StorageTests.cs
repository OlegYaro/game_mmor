using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Economy;

/// <summary>
/// The storage (FR-ECO-01): the hero hands the backpack in as far as there is room, room counts the loads on their way, a
/// refund that finds no room goes to the backpack. Step 2 wave 2.3г: the room is the capacity in units, whatever the item.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class StorageTests
{
    [Fact]
    [Trait("Req", "FR-ECO-01")]
    public void TheHeroHandsTheBackpackInAsFarAsThereIsRoomAndTheRestStays()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        Give(sim, "wood", 30);
        Give(sim, "berries", 10);
        Fill(sim, storage, "stone", RoomLeft(sim, storage) - 25);

        sim.Enqueue(new DepositHeroItemsCommand(storage));
        sim.Step();

        // The backpack goes in slot order: 25 wood fill the room, 5 wood and the berries stay.
        Assert.Equal(25, Stored(sim, storage, "wood"));
        Assert.Equal(0, Stored(sim, storage, "berries"));
        Assert.Equal(5, BackpackCount(sim, "wood"));
        Assert.Equal(10, BackpackCount(sim, "berries"));
        EconomyEvent deposit = sim.World!.EconomyEvents.Single(e => e.Kind == EconomyEventKind.HeroDeposit);
        Assert.Equal((25, 15), (deposit.Amount, deposit.Lost));

        ref Inventory stock = ref sim.World.Inventories.Get(storage);
        stock = stock.Remove(Item(sim, "stone"), 100, out _);
        sim.Enqueue(new DepositHeroItemsCommand(storage));
        sim.Step();
        Assert.Equal((30, 10), (Stored(sim, storage, "wood"), Stored(sim, storage, "berries")));
        Assert.Equal(0, Heroes.HeroTestWorld.InventoryOf(sim).UsedStacks);
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    public void TheHeroMustStandNextToAnAvailableStorage()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        Give(sim, "wood", 30);
        Building building = BuildingOf(sim, storage);
        (int hx, int hy) = Heroes.HeroTestWorld.HeroTile(sim);
        (int x, int y) = FindTile(sim, (tx, ty) => sim.World!.Pathfinder.Grid.IsPassable(tx, ty) && sim.World.Pathfinder.IsReachable(hx, hy, tx, ty)
            && sim.World.Fog.GetState(tx, ty) != Core.Fog.FogState.Unknown
            && Storages.DistanceSquared(sim.Content, building, tx, ty) > 25 && Storages.DistanceSquared(sim.Content, building, tx, ty) < 100);
        sim.Enqueue(new MoveHeroCommand(x, y));
        sim.Step();
        StepUntil(sim, () => !Heroes.HeroTestWorld.MoverOf(sim).IsMoving);

        sim.Enqueue(new DepositHeroItemsCommand(storage));
        sim.Enqueue(new DepositHeroItemsCommand(Construction.FindCenter(sim)));
        sim.Enqueue(new DepositHeroItemsCommand(new EntityId(50, 1)));
        sim.Step();

        Assert.Equal(30, BackpackCount(sim, "wood"));
        Assert.Empty(sim.World!.EconomyEvents);
        Assert.Equal(3, sim.Log.GetEvents().Count(e => e.Tick == sim.Tick && e.Category == "economy" && e.Level == Core.Logging.LogLevel.Warning));
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-07")]
    public void RoomCountsTheLoadsOnTheirWay()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        DefId wood = Item(sim, "wood");
        DefId stone = Item(sim, "stone");
        int capacity = Storages.CapacityOf(sim.Content, sim.World!.Buildings.Get(storage));
        Assert.Equal(capacity - Storages.TotalStored(sim.World, storage), Storages.RoomFor(sim, storage, wood));

        int held = Storages.TotalStored(sim.World, storage) + 150;
        Fill(sim, storage, "wood", 150);
        ReservationTarget room = ReservationTarget.OfBuilding(ReservationLayer.Storage, storage);
        Assert.True(sim.World.Reservations.TryReserveAll(new EntityId(40, 1), [new ReservationRequest(room, stone, 60, 1000)]));

        // The room is shared by every item: the capacity less the stock and the 60 stone on their way.
        Assert.Equal(capacity - held - 60, Storages.RoomFor(sim, storage, wood));
        Assert.Equal(capacity - held - 60, Storages.RoomFor(sim, storage, stone));
        Assert.Equal(storage, Storages.FindNearest(sim, 0, 0, wood, EntityId.None, out int found));
        Assert.Equal(Storages.RoomFor(sim, storage, wood), found);

        // Other goods leave room for 150 once the stone has arrived.
        Fill(sim, storage, "berries", capacity - held - 60 - 150);
        Assert.Equal(150, Storages.RoomFor(sim, storage, wood));

        // A deposit does not wait for the loads on their way: it fills the capacity (the 60 included), and what does not fit
        // stays out.
        Assert.Equal(210, Storages.Deposit(sim, storage, wood, 1000));
        Assert.Equal(360, Stored(sim, storage, "wood"));
        Assert.Equal(0, Storages.Deposit(sim, storage, wood, 1));
        Assert.Equal(0, Storages.RoomFor(sim, storage, wood));

        // A banned storage is skipped; a storage that is not built has no room.
        sim.World.Reservations.Ban(new EntityId(41, 1), room, sim.Tick + 100);
        Assert.Equal(EntityId.None, Storages.FindNearest(sim, 0, 0, wood, new EntityId(41, 1), out _));
        Assert.Equal(0, Storages.RoomFor(sim, Construction.FindCenter(sim), wood));
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    public void OneItemCanFillTheWholeStorageOnOnePile()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        DefId stone = Item(sim, "stone");
        int room = RoomLeft(sim, storage);

        // No per-item cap and no stacks: stone alone may take all the room, far beyond its stack size, on one pile.
        Assert.True(room > sim.Content.Get<ItemDef>(stone).StackSize);
        Assert.Equal(room, Storages.RoomFor(sim, storage, stone));
        Assert.Equal(room, Storages.Deposit(sim, storage, stone, room + 7));
        Assert.Equal(room, Stored(sim, storage, "stone"));
        Assert.Single(sim.World!.Inventories.Get(storage).Backpack, s => s.Item == stone);
        Assert.Equal(0, Storages.RoomFor(sim, storage, stone));
        Assert.Equal(0, Storages.RoomFor(sim, storage, Item(sim, "berries")));
        Assert.Equal(EntityId.None, Storages.FindNearest(sim, 0, 0, stone, EntityId.None, out _));
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-BUILD-12")]
    public void ARefundThatFindsNoRoomGoesToTheBackpack()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId house = Build(sim, "house");
        FillUp(sim, storage, "stone");
        int before = BackpackCount(sim, "wood");

        Order(sim, new DemolishBuildingCommand(house));

        Assert.Equal(0, Stored(sim, storage, "wood"));
        Assert.True(BackpackCount(sim, "wood") > before);
    }
}
