using System.Text;
using System.Text.Json.Nodes;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Save;
using Core.Sim;
using Core.Tests.Buildings;
using Core.Tests.Sim;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Economy;

/// <summary>
/// Step 2 wave 2.3г (FR-ECO-01): a storage holds its capacity in units whatever the item ("the storage I holds 4000"), its
/// stock is one pile per item; room counts the loads on their way; a raider takes one load of at most
/// <see cref="RaidBalanceDef.LootPerFighter"/> items; a loaded stock is checked against all of it.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class StorageUnitsTests
{
    private static ContentCatalog Content => SimTestData.Real;

    private static Building Of(string id, int level, BuildingState state)
    {
        Assert.True(Content.TryGetId(id, out DefId def));
        return new Building(def, level, state, state == BuildingState.Active ? 0 : 1, 0, 0, 0, Building.NoTarget, Building.NoTarget, Building.NoTarget,
            Building.PlayerSettlement);
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    public void TheCapacityComesFromTheDataPerLevelTheUpgradingStorageKeepsThePreviousOne()
    {
        Assert.Equal([4000, 8000, 16000], Enumerable.Range(1, 3).Select(level => Storages.CapacityOf(Content, Of("storage", level, BuildingState.Active))));
        Assert.Equal(500, Storages.CapacityOf(Content, Of("outpost", 1, BuildingState.Active)));

        // While it grows to level II it still holds level I's 4000; while it is built it holds nothing; a house stores nothing.
        Assert.Equal(4000, Storages.CapacityOf(Content, Of("storage", 2, BuildingState.Upgrading)));
        Assert.Equal(8000, Storages.CapacityOf(Content, Of("storage", 3, BuildingState.Upgrading)));
        Assert.Equal(0, Storages.CapacityOf(Content, Of("storage", 1, BuildingState.Constructing)));
        Assert.Equal(0, Storages.CapacityOf(Content, Of("house", 1, BuildingState.Active)));
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-07")]
    public void RoomIsTheCapacityLessTheStockAndTheReservedLoads()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        DefId wood = Item(sim, "wood");
        FillUp(sim, storage, "stone");
        Assert.Equal(0, Storages.RoomFor(sim, storage, wood));
        ref Inventory stock = ref sim.World!.Inventories.Get(storage);
        stock = stock.Remove(Item(sim, "stone"), 100, out _);
        Assert.Equal(100, Storages.RoomFor(sim, storage, wood));

        // Two loads on their way take 30 of the 100, whatever their item.
        ReservationTarget into = ReservationTarget.OfBuilding(ReservationLayer.Storage, storage);
        Assert.True(sim.World.Reservations.TryReserveAll(new EntityId(40, 1), [new ReservationRequest(into, wood, 10, 1000)]));
        Assert.True(sim.World.Reservations.TryReserveAll(new EntityId(41, 1), [new ReservationRequest(into, Item(sim, "berries"), 20, 1000)]));
        Assert.Equal(70, Storages.RoomFor(sim, storage, Item(sim, "ore")));
        Assert.True(Storages.HasRoom(sim, StorageScope.Main));

        // Gold has no room in a storage at all (wave 1b, the treasury).
        Assert.Equal(0, Storages.RoomFor(sim, storage, Item(sim, FoodSupply.TaxItem)));
        Assert.False(Storages.Accepts(sim, storage, Item(sim, FoodSupply.TaxItem)));
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    public void ADepositIsClampedToTheCapacityAndKeepsOnePilePerItem()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        DefId wood = Item(sim, "wood");
        int room = RoomLeft(sim, storage);

        Assert.Equal(150, Storages.Deposit(sim, storage, wood, 150));
        Assert.Equal(250, Storages.Deposit(sim, storage, wood, 250)); // more than a stack of 100: still one pile
        Assert.Single(sim.World!.Inventories.Get(storage).Backpack, s => s.Item == wood);
        Assert.Equal(400, Stored(sim, storage, "wood"));

        Assert.Equal(room - 400, Storages.Deposit(sim, storage, Item(sim, "stone"), room)); // clamped to what is left
        Assert.True(Storages.IsFull(sim, storage));
        Assert.Equal(0, Storages.Deposit(sim, storage, wood, 1));
        Assert.Equal(0, Storages.Deposit(sim, storage, Item(sim, FoodSupply.TaxItem), 5));
        Assert.Equal(Storages.CapacityOf(sim.Content, sim.World.Buildings.Get(storage)), Storages.TotalStored(sim.World, storage));
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    public void IsFullAndHasRoomAnswerPerStorageAndPerScope()
    {
        (Simulation sim, EntityId storage, EntityId outpost, _) = OutpostTests.NewOutpostMine();
        GameWorld world = sim.World!;
        Building at = world.Buildings.Get(outpost);
        BuildingDef def = Construction.DefOf(sim.Content, at);
        StorageScope land = StorageScope.In(Outposts.DiscAt(def, at.X, at.Y, at.Rotation, Outposts.RadiusOf(def, at)), Construction.GetTerritory(sim));
        Assert.True(Storages.HasRoom(sim, land));
        Assert.False(Storages.IsFull(sim, outpost));

        // The outpost's 500 are full: its land has no room, the main storages still have.
        FillUp(sim, outpost, "ore");
        Assert.True(Storages.IsFull(sim, outpost));
        Assert.False(Storages.HasRoom(sim, land));
        Assert.True(Storages.HasRoom(sim, StorageScope.Main));
        Assert.True(Storages.HasRoom(sim, StorageScope.Any));

        // The main storage full too: no room anywhere. A building that is no storage is never full.
        FillUp(sim, storage, "stone");
        Assert.False(Storages.HasRoom(sim, StorageScope.Main));
        Assert.False(Storages.HasRoom(sim, StorageScope.Any));
        Assert.False(Storages.IsFull(sim, Construction.FindCenter(sim)));
        Assert.False(Storages.IsFull(sim, new EntityId(999, 1)));
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    public void AddPileAddsToTheItemsPileElseTheFirstEmptySlotElseANewSlot()
    {
        DefId wood = new(1);
        DefId stone = new(2);
        DefId berries = new(3);
        Inventory stock = Inventory.Create(0, 0).AddPile(wood, 5);
        Assert.Equal([new ItemSlot(wood, 5)], stock.Backpack);

        stock = stock.AddPile(wood, 700).AddPile(stone, 3); // a pile has no stack size; a new item appends a slot
        Assert.Equal([new ItemSlot(wood, 705), new ItemSlot(stone, 3)], stock.Backpack);

        stock = stock.Remove(wood, 705, out _).AddPile(berries, 4); // the emptied first slot is taken again
        Assert.Equal([new ItemSlot(berries, 4), new ItemSlot(stone, 3)], stock.Backpack);
        Assert.Equal(stock, stock.AddPile(stone, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => stock.AddPile(stone, -1));
        Assert.Throws<ArgumentException>(() => stock.AddPile(default, 1));
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-WAR-05")]
    public void ARaiderTakesOneLoadOfTheGoodWhoseCappedLoadIsWorthTheMost()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        int load = sim.Content.Raids.LootPerFighter;
        Assert.Equal(50, load);

        // 1000 boards (worth 3 each) and 40 ingots (worth 10): all the boards are worth more (3000 > 400), but one raider carries
        // only 50 of them (150 < 400), so the first takes the ingots.
        Fill(sim, storage, "lumber", 1000);
        Fill(sim, storage, "ingot", 40);
        var city = new CityPort(sim);
        EntityId first = sim.Entities.Create();
        Assert.True(city.TryTakeLoot(first, storage, out ItemSlot taken));
        Assert.Equal((Item(sim, "ingot"), 40), (taken.Item, taken.Count));
        Assert.Equal(0, Stored(sim, storage, "ingot"));

        // The next one takes a load of boards, never more than its load, into its one pack slot.
        EntityId second = sim.Entities.Create();
        Assert.True(city.TryTakeLoot(second, storage, out taken));
        Assert.Equal((Item(sim, "lumber"), load), (taken.Item, taken.Count));
        Assert.Equal(1000 - load, Stored(sim, storage, "lumber"));
        Inventory pack = sim.World!.Inventories.Get(second);
        Assert.Equal([new ItemSlot(Item(sim, "lumber"), load)], pack.Backpack);

        // A raider with a full pack takes nothing more.
        Assert.False(city.TryTakeLoot(second, storage, out _));
        Assert.Equal(1000 - load, Stored(sim, storage, "lumber"));
    }

    [Theory]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-01")]
    [InlineData("over capacity")]
    [InlineData("two piles of one item")]
    [InlineData("gold in a storage")]
    [InlineData("stock of a house")]
    public void ALoadedStockIsCheckedInUnits(string damage)
    {
        (Simulation sim, EntityId storage, EntityId house) = Settlement();
        byte[] bytes = Edit(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), body =>
        {
            JsonArray inventories = body["components"]!["inventory"]!.AsArray();
            JsonObject stock = inventories.Single(i => (int)i!["index"]! == storage.Index)!.AsObject();
            switch (damage)
            {
                case "over capacity":
                    stock["backpack"]![0]!["count"] = 4001;
                    break;
                case "two piles of one item":
                    stock["backpackSize"] = 2;
                    stock["backpack"]!.AsArray().Add(new JsonObject { ["slot"] = 1, ["item"] = "wood", ["count"] = 5 });
                    break;
                case "gold in a storage":
                    stock["backpack"]![0]!["item"] = "gold";
                    break;
                case "stock of a house":
                    JsonObject copy = stock.DeepClone().AsObject();
                    copy["index"] = house.Index;
                    copy["generation"] = house.Generation;
                    inventories.Add(copy);
                    JsonNode[] sorted = [.. inventories.OrderBy(n => (int)n!["index"]!).Select(n => n!.DeepClone())];
                    inventories.Clear();
                    foreach (JsonNode node in sorted)
                    {
                        inventories.Add(node);
                    }

                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(damage));
            }
        });

        SaveLoadResult loaded = SaveGame.Read(bytes, Quiet);

        Assert.False(loaded.Succeeded, damage);
        Assert.Equal(SaveErrorKind.InvalidState, loaded.Error!.Kind);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-01")]
    public void APileFarAboveItsStackSizeLoadsAndSavesTheSame()
    {
        (Simulation sim, EntityId storage, _) = Settlement();
        Assert.True(Stored(sim, storage, "wood") > sim.Content.Get<ItemDef>(Item(sim, "wood")).StackSize);

        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, Quiet);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.Equal(bytes, SaveGame.ToBytes(loaded.Simulation!));
        Assert.Equal(Stored(sim, storage, "wood"), Stored(loaded.Simulation!, storage, "wood"));
    }

    // A settlement with a storage holding one pile of 1500 wood and a house.
    private static (Simulation Sim, EntityId Storage, EntityId House) Settlement()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId house = BuildingTestWorld.Build(sim, "house");
        Fill(sim, storage, "wood", 1500 - Stored(sim, storage, "wood"));
        return (sim, storage, house);
    }

    private static byte[] Edit(byte[] indented, Action<JsonObject> edit)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject body = JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
        edit(body);
        return [.. indented.AsSpan(0, newline + 1), .. Encoding.UTF8.GetBytes(body.ToJsonString())];
    }
}
