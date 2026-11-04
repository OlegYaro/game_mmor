using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Loot;
using Core.Sim;
using Core.Tests.Buildings;
using Core.WorldGen;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Economy;

/// <summary>
/// Nothing but the outpost's miners puts anything into an outpost's stock (P-120, audit C-5, 30.10.2026): the items that come
/// into the storages without a walk (<see cref="Storages.DeliverToStorages"/>: the daily tax, the loot that does not fit the
/// backpack, the plunder, the refund and the stock of a demolished building, the load of a resident who leaves) go to the main
/// storages only. The settlement has a first main storage, the outpost and a second main storage in this entity order; the
/// first one refuses the item, so the outpost comes before the second in the storages' order.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class OutpostStockDeliveryTests
{
    // The settlement, its first main storage (refusing `category`), the outpost and a second main storage built after the outpost.
    private static (Simulation Sim, EntityId First, EntityId Outpost, EntityId Second) NewSettlement(string category)
    {
        (Simulation sim, EntityId first) = OutpostTests.NewSettlement();
        EntityId outpost = OutpostTests.PlaceOutpost(sim);
        StepUntilActive(sim, outpost);
        EntityId second = Build(sim, "storage");
        Assert.True(first.Index < outpost.Index && outpost.Index < second.Index, "the outpost must come between the main storages");
        sim.Enqueue(new SetStorageFilterCommand(first, ItemCategories.AllMask & ~ItemCategories.BitOf(category)));
        sim.Step();
        return (sim, first, outpost, second);
    }

    private static int Total(Simulation sim, EntityId storage) => Storages.TotalStored(sim.World!, storage);

    // Wave 3 (ECO-010): the outpost's ore is for its convoy, not for sale: the trade counts and takes the main storages only.
    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-ECO-07")]
    public void TheTradeNeverSellsTheOutpostsStock()
    {
        (Simulation sim, EntityId first, EntityId outpost, EntityId second) = NewSettlement(ItemCategories.Currency);
        Core.Tests.Jobs.JobTestWorld.Fill(sim, outpost, "ore", 20);
        Core.Tests.Jobs.JobTestWorld.Fill(sim, second, "ore", 5);
        DefId ore = Item(sim, "ore");
        Assert.Equal(25, Construction.CountAvailable(sim, ore)); // a building may still be paid from it
        Assert.Equal(5, Core.Trade.TradeRules.CountTradable(sim, ore));
        Core.Tests.Trade.TradeTestWorld.ArriveNow(sim);
        Assert.Equal(Core.Trade.TradeRefusal.NoItems, Core.Trade.TradeRules.CheckSell(sim, "ore", 6, out _));
        Assert.Equal(Core.Trade.TradeRefusal.None, Core.Trade.TradeRules.CheckSell(sim, "ore", 5, out _));
        sim.Enqueue(new Core.Sim.TradeSellCommand("ore", 5));
        sim.Step();
        Assert.Equal((20, 0), (Core.Tests.Jobs.JobTestWorld.Stored(sim, outpost, "ore"), Core.Tests.Jobs.JobTestWorld.Stored(sim, second, "ore")));
        _ = first;
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-ECO-01")]
    public void DeliverToStoragesSkipsTheOutpost()
    {
        (Simulation sim, _, EntityId outpost, EntityId second) = NewSettlement("material");
        DefId lumber = Item(sim, "lumber");

        Assert.Equal(30, Storages.DeliverToStorages(sim, lumber, 30));
        Assert.Equal(0, Total(sim, outpost));
        Assert.Equal(30, Stored(sim, second, "lumber"));

        // With no main storage taking it, nothing goes in, not even into the outpost's free stacks; gold never goes into a
        // storage at all (wave 1b, the treasury).
        sim.Enqueue(new SetStorageFilterCommand(second, ItemCategories.BitOf(ItemCategories.Food)));
        sim.Step();
        Assert.Equal(0, Storages.DeliverToStorages(sim, lumber, 30));
        Assert.Equal(0, Storages.DeliverToStorages(sim, Item(sim, FoodSupply.TaxItem), 30));
        Assert.Equal(0, Total(sim, outpost));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-ECO-06")]
    public void TheTaxGoesToTheTreasuryNeverToTheOutpost()
    {
        (Simulation sim, EntityId first, EntityId outpost, EntityId second) = NewSettlement(ItemCategories.Currency);
        for (int i = 0; i < 3; i++)
        {
            SpawnIdle(sim, "blacksmith");
        }

        Fill(sim, first, "vegetable", 100);
        int tax = FoodSupply.TaxPerDay(sim);
        Assert.True(tax > 0);
        StepToDay(sim, sim.Calendar.At(sim.Tick).Day + 1);
        Assert.Equal(0, Total(sim, outpost));
        Assert.Equal(tax, sim.World!.Treasury);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-BUILD-05")]
    public void TheRefundAndTheStockOfADemolishedBuildingGoToTheMainStorages()
    {
        (Simulation sim, _, EntityId outpost, EntityId second) = NewSettlement("resource");
        EntityId third = Build(sim, "storage");
        Fill(sim, third, "ore", 20);
        int before = Total(sim, second);

        Assert.Equal(BuildResult.Ok, Order(sim, new DemolishBuildingCommand(third)).Result);
        Assert.Equal(0, Total(sim, outpost));
        Assert.Equal(20, Stored(sim, second, "ore"));
        Assert.True(Total(sim, second) > before + 20, "the refund of the demolished storage went to the main storage");
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-NPC-08")]
    public void TheLoadOfAResidentWhoLeavesGoesToTheMainStorages()
    {
        (Simulation sim, _, EntityId outpost, EntityId second) = NewSettlement("resource");
        EntityId resident = SpawnIdle(sim, "farmer");
        GameWorld world = sim.World!;
        world.Jobs.Get(resident) = world.Jobs.Get(resident) with { CarryItem = Item(sim, "ore"), CarryCount = 7 };

        Assert.Equal(0, JobRules.CancelForLeaving(sim, world, resident));
        Assert.Equal(0, Total(sim, outpost));
        Assert.Equal(7, Stored(sim, second, "ore"));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-WORLD-07")]
    public void LootThatDoesNotFitTheBackpackGoesToTheMainStoragesAndTheGoldToTheTreasury()
    {
        // The loot tests' map (it has chests and ruins): the same order of storages, the outpost near the ruins.
        Simulation sim = Loot.LootTestWorld.NewGame();
        GameWorld world = sim.World!;
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        Build(sim, "campfire");
        EntityId first = Build(sim, "storage");
        Assert.True(sim.Content.TryGetId("village", out DefId village));
        world.ReachedEra = village;
        PointOfInterest point = Loot.LootTestWorld.First(PoiKind.Ruins);
        GiveCost(sim, "outpost", 1);
        (int ox, int oy) = FindSpot(sim, "outpost", minDistance: 3, near: (point.X, point.Y));
        EntityId outpost = Place(sim, "outpost", ox, oy, give: false);
        StepUntilActive(sim, outpost);
        EntityId second = Build(sim, "storage");
        Assert.True(first.Index < outpost.Index && outpost.Index < second.Index);
        sim.Enqueue(new SetStorageFilterCommand(first, ItemCategories.AllMask & ~ItemCategories.BitOf(ItemCategories.Currency)));
        sim.Step();
        Loot.LootTestWorld.PlaceHeroNear(sim, point.X, point.Y, 1);
        DefId stone = Item(sim, "stone");
        ref Inventory backpack = ref world.Inventories.Get(world.HeroEntity);
        backpack = backpack.Add(stone, int.MaxValue / 2, sim.Content.Get<ItemDef>(stone).StackSize, out _);
        int goldBefore = world.Treasury;

        sim.Enqueue(new OpenPointOfInterestCommand(point.X, point.Y));
        sim.Step();
        Assert.Contains(world.EconomyEvents, e => e.Kind == EconomyEventKind.Found);
        int found = world.EconomyEvents.Where(e => e.Kind == EconomyEventKind.Found && e.Item == FoodSupply.TaxItem).Sum(e => e.Amount - e.Lost);
        Assert.True(found > 0, "the ruins gave gold");
        Assert.Equal(goldBefore + found, world.Treasury);
        Assert.Equal(0, Total(sim, outpost));
    }
}
