using Core.Entities;
using Core.Factions;
using Core.Residents;
using Core.Sim;
using Core.Tests.Buildings;
using Core.Tests.Jobs;
using Core.Tests.Residents;
using Core.Trade;
using static Core.Tests.Trade.TradeTestWorld;

namespace Core.Tests.Trade;

/// <summary>Buying, selling and hiring at the caravan (M5 slice C2, FR-ECO-07, FR-NPC-14, FR-FAC-04): gold, goods, refusals, the trade modifier.</summary>
public sealed class TradeDealTests
{
    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void BuyingTakesTheGoldAndPutsTheGoodsIntoTheStorage()
    {
        (Simulation sim, EntityId storage, _) = NewTradeTown(gold: 500);
        CaravanRecord before = ArriveNow(sim);
        int stock = before.StockOf(Id(sim, "wood"));

        List<TradeEvent> events = Run(sim, new TradeBuyCommand("wood", 10));

        // Wave 3 (К11): 28 gold a lot of ten at the normal stock, each unit a tenth of a lot dearer than the one before (+1 % of
        // the price): 2.8 × (1.00 + 1.01 + … + 1.09) = 29.26, rounded up to 30.
        TradeEvent done = Assert.Single(events);
        Assert.Equal((TradeEventKind.Bought, "wood", 10, 30), (done.Kind, done.Item, done.Count, done.Gold));
        Assert.Equal(470, JobTestWorld.Stored(sim, storage, "gold"));
        Assert.Equal(10, JobTestWorld.Stored(sim, storage, "wood"));
        CaravanRecord after = Caravan(sim);
        Assert.Equal((stock - 10, before.Purse + 30), (after.StockOf(Id(sim, "wood")), after.Purse));
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void TheTreasuryPaysAndTheGoodsGoIntoTheStorage()
    {
        // Wave 1b (ECO-012): gold lives in the treasury; a found or given coin goes there too.
        (Simulation sim, EntityId storage, _) = NewTradeTown(gold: 100);
        sim.Enqueue(new GiveItemCommand("gold", 15));
        sim.Step();
        ArriveNow(sim);
        Assert.Equal(115, Gold(sim));
        Assert.Equal(0, BuildingTestWorld.BackpackCount(sim, "gold"));

        Run(sim, new TradeBuyCommand("stone", 10)); // 4 × 10.45 = 41.8, so 42 gold (wave 3)

        Assert.Equal(73, sim.World!.Treasury);
        Assert.Equal(10, JobTestWorld.Stored(sim, storage, "stone"));
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void SellingTakesTheGoodsAndPutsTheGoldIntoTheStorage()
    {
        (Simulation sim, EntityId storage, _) = NewTradeTown(gold: 0);
        JobTestWorld.Fill(sim, storage, "lumber", 30);
        CaravanRecord before = ArriveNow(sim);

        List<TradeEvent> events = Run(sim, new TradeSellCommand("lumber", 30));

        // Wave 3 (К11): 26 gold a lot of ten, each unit sold a tenth of a lot cheaper (−1 %): 2.6 × (1.00 + 0.99 + … + 0.71) =
        // 66.69, rounded down to 66; the boards stay at the market (its stock grows, its price falls).
        TradeEvent done = Assert.Single(events);
        Assert.Equal((TradeEventKind.Sold, "lumber", 30, 66), (done.Kind, done.Item, done.Count, done.Gold));
        Assert.Equal(0, JobTestWorld.Stored(sim, storage, "lumber"));
        Assert.Equal(66, JobTestWorld.Stored(sim, storage, "gold"));
        Assert.Equal(before.Purse - 66, Caravan(sim).Purse);
        Assert.Equal(before.StockOf(Id(sim, "lumber")) + 30, Caravan(sim).StockOf(Id(sim, "lumber")));
    }

    [Theory]
    [Trait("Req", "FR-ECO-07")]
    [InlineData("buy", "wood", 0, TradeRefusal.BadCount)]
    [InlineData("buy", "wood", 10001, TradeRefusal.BadCount)]
    [InlineData("buy", "gold", 1, TradeRefusal.NotTraded)]
    [InlineData("buy", "no_such_item", 1, TradeRefusal.NotTraded)]
    [InlineData("buy", "ingot", 1, TradeRefusal.NoStock)] // a village's caravan carries no ingots
    [InlineData("buy", "wood", 61, TradeRefusal.NoStock)]
    [InlineData("buy", "sword", 1, TradeRefusal.NoStock)]
    [InlineData("buy", "bread", 21, TradeRefusal.NoGold)] // over 500 gold (wanted in this town, dearer with each loaf), 100 there
    [InlineData("sell", "stone", 5, TradeRefusal.NoItems)]
    [InlineData("sell", "wheat", 0, TradeRefusal.BadCount)]
    [InlineData("sell", "gold", 1, TradeRefusal.NotTraded)]
    [InlineData("sell", "lumber", 200, TradeRefusal.CaravanNoGold)] // 293 gold, the purse holds 200
    public void ARefusedDealChangesNothing(string verb, string item, int count, TradeRefusal expected)
    {
        (Simulation sim, EntityId storage, _) = NewTradeTown(gold: 100);
        JobTestWorld.Fill(sim, storage, "sword", 9);
        JobTestWorld.Fill(sim, storage, "lumber", 200);
        CaravanRecord caravan = ArriveNow(sim);
        Core.Factions.FactionTableState table = sim.World!.Factions.CaptureState();
        int gold = Gold(sim);

        ISimCommand command = verb == "buy" ? new TradeBuyCommand(item, count) : new TradeSellCommand(item, count);
        TradeEvent refused = Assert.Single(Run(sim, command));

        Assert.Equal((TradeEventKind.Refused, TradeRefusals.NameOf(expected), item, count), (refused.Kind, refused.Reason, refused.Item, refused.Count));
        Assert.Equal(gold, Gold(sim));
        Assert.Equal(9, JobTestWorld.Stored(sim, storage, "sword"));
        Assert.Equal(caravan, Caravan(sim));
        Assert.Equal(table, sim.World.Factions.CaptureState());
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void NoCaravanNoDealAndAFullStorageTakesNothing()
    {
        (Simulation sim, EntityId storage, _) = NewTradeTown(gold: 100);
        Assert.Equal(TradeRefusals.NameOf(TradeRefusal.NoCaravan), Assert.Single(Run(sim, new TradeBuyCommand("wood", 1))).Reason);
        Assert.Equal(TradeRefusals.NameOf(TradeRefusal.NoCaravan), Assert.Single(Run(sim, new TradeSellCommand("wood", 1))).Reason);
        Assert.Equal(TradeRefusals.NameOf(TradeRefusal.NoCaravan), Assert.Single(Run(sim, new HireSpecialistCommand("healer"))).Reason);

        // Every stack of the storage full of stone (the gold stack stays): no room for wood.
        ref Core.Heroes.Inventory stock = ref sim.World!.Inventories.Get(storage);
        int free = stock.SpaceFor(Id(sim, "stone"), sim.Content.Get<Core.Content.ItemDef>(Id(sim, "stone")).StackSize);
        JobTestWorld.Fill(sim, storage, "stone", free);
        ArriveNow(sim);
        Assert.Equal(TradeRefusal.NoRoom, TradeRules.CheckBuy(sim, "wood", 1, out int total));
        Assert.Equal(3, total); // 2.8 rounded up (wave 3)
        Assert.Equal(TradeRefusals.NameOf(TradeRefusal.NoRoom), Assert.Single(Run(sim, new TradeBuyCommand("wood", 1))).Reason);
        Assert.Equal(100, Gold(sim));
    }

    // Wave 2, BUG-1: hiring at a caravan checks the places in the houses, as poaching in a town does (PoachRules): no homeless
    // specialist who counts in the population and the era.
    [Fact]
    [Trait("Req", "FR-NPC-14")]
    public void HiringAtACaravanNeedsAFreePlaceInTheHouses()
    {
        (Simulation sim, _, _) = NewTradeTown(gold: 500);
        ArriveNow(sim);
        WithSpecialists(sim, "healer");
        Assert.Equal(TradeRefusal.NoHousing, TradeRules.CheckHire(sim, "healer", out _));
        TradeEvent refused = Assert.Single(Run(sim, new HireSpecialistCommand("healer")));
        Assert.Equal((TradeEventKind.Refused, TradeRefusals.Names[(int)TradeRefusal.NoHousing]), (refused.Kind, refused.Reason));

        BuildingTestWorld.Build(sim, "house");
        Assert.Equal(TradeRefusal.None, TradeRules.CheckHire(sim, "healer", out _));
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    public void AHiredSpecialistBecomesAResidentAndLeavesTheCaravan()
    {
        (Simulation sim, EntityId storage, _) = NewTradeTown(gold: 500);
        BuildingTestWorld.Build(sim, "house"); // a place for the specialist (wave 2, BUG-1)
        ArriveNow(sim);
        CaravanRecord caravan = WithSpecialists(sim, "healer", "blacksmith");
        int price = TradeData.HirePrice(TradeData.SpecialistOf("healer")!);
        Assert.Equal(180, price); // 150 + 20 %

        List<TradeEvent> events = Run(sim, new HireSpecialistCommand("healer"));

        TradeEvent hired = Assert.Single(events);
        Assert.Equal((TradeEventKind.Hired, "healer", price), (hired.Kind, hired.Item, hired.Gold));
        Assert.Equal(500 - price, JobTestWorld.Stored(sim, storage, "gold"));
        Assert.Equal([Id(sim, "blacksmith")], Caravan(sim).Specialists);
        Assert.Equal(caravan.Purse + price, Caravan(sim).Purse);
        ResidentEvent arrived = sim.World!.ResidentEvents[^1];
        Assert.Equal((ResidentEventKind.Arrived, "healer"), (arrived.Kind, arrived.Profession));
        Assert.Equal(Id(sim, "healer"), sim.World.Residents.Get(arrived.Resident).Profession);
        Assert.True(Core.Buildings.Construction.HasResidentOf(sim, "healer"));

        // It walks in from the caravan to the center.
        Assert.Equal((caravan.Tile % sim.World.Size, caravan.Tile / sim.World.Size), (arrived.X, arrived.Y));
        JobTestWorld.StepUntil(sim, () => sim.World.Residents.Get(arrived.Resident).State != ResidentState.Arriving);
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    public void HiringIsRefusedWithoutTheSpecialistTheGoldOrAPlace()
    {
        (Simulation sim, _, _) = NewTradeTown(gold: 100);
        ArriveNow(sim);
        WithSpecialists(sim, "healer");

        Assert.Equal(TradeRefusals.NameOf(TradeRefusal.NoSpecialist), Assert.Single(Run(sim, new HireSpecialistCommand("blacksmith"))).Reason);
        Assert.Equal(TradeRefusals.NameOf(TradeRefusal.NoSpecialist), Assert.Single(Run(sim, new HireSpecialistCommand("farmer"))).Reason);
        Assert.Equal(TradeRefusals.NameOf(TradeRefusal.NoGold), Assert.Single(Run(sim, new HireSpecialistCommand("healer"))).Reason);
        Assert.Equal([Id(sim, "healer")], Caravan(sim).Specialists);

        Core.Content.ContentCatalog full = ResidentTestWorld.WithEconomy(json => json.Replace("\"maxResidents\": 100", "\"maxResidents\": 1", StringComparison.Ordinal));
        (Simulation crowded, EntityId store) = JobTestWorld.NewSettlement(full);
        War.RaidTestWorld.AddCamp(crowded, Human);
        JobTestWorld.Fill(crowded, store, "gold", 500);
        JobTestWorld.Spawn(crowded, "farmer");
        ArriveNow(crowded);
        WithSpecialists(crowded, "healer");
        Assert.Equal(TradeRefusals.NameOf(TradeRefusal.PopulationCap), Assert.Single(Run(crowded, new HireSpecialistCommand("healer"))).Reason);
    }

    [Fact]
    [Trait("Req", "FR-FAC-04")]
    [Trait("Req", "FR-ECO-07")]
    public void ADealWorthEnoughBringsTheTradeModifierOnceADay()
    {
        // Wave 3 (К11): the trade's pull on the relation has a daily bound: one deal of 30 gold or more a day.
        (Simulation sim, _, int village) = NewTradeTown(gold: 1000);
        ArriveNow(sim);
        Assert.Equal(20, Relation(sim));
        Assert.Equal((1, 30), (TradeData.BonusesPerDay, TradeData.MinBonusGold));

        Run(sim, new TradeBuyCommand("wood", 5)); // 15 gold: too small
        Assert.Equal(20, Relation(sim));
        Run(sim, new TradeBuyCommand("wood", 10)); // 31 gold: the stock is five short, so dearer
        Assert.Equal(21, Relation(sim));
        RelationPart part = Assert.Single(RelationRules.Breakdown(sim, FactionIds.Player, Human));
        Assert.Equal(("trade", village, 1), (part.Reason, part.Param, part.Delta));
        Run(sim, new TradeBuyCommand("stone", 10)); // the second of the day moves nothing
        Assert.Equal(21, Relation(sim));
        Assert.Equal(TradeData.BonusesPerDay, sim.World!.Factions.TradeBonusCount);

        // The next day counts afresh.
        ResidentTestWorld.StepTo(sim, sim.Calendar.FirstTickOf(sim.Now.Day + 1, 0));
        ArriveNow(sim);
        Run(sim, new TradeBuyCommand("wheat", 10)); // cheap in this town, still 51 gold
        Assert.Equal(22, Relation(sim));
        Assert.Equal((sim.Now.Day, 1), (sim.World.Factions.TradeBonusDay, sim.World.Factions.TradeBonusCount));
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void TheViewShowsPricesStockAndWhatThePlayerHas()
    {
        (Simulation sim, EntityId storage, int village) = NewTradeTown(gold: 300);
        JobTestWorld.Fill(sim, storage, "lumber", 7);
        Assert.Null(TradeView.Build(sim));
        ArriveNow(sim);
        WithSpecialists(sim, "blacksmith");

        CaravanView view = Assert.IsType<CaravanView>(TradeView.Build(sim));

        Assert.Equal(("human", village, 300, TradeData.Levels[0].Purse, (long)TradeData.StandTicks), (view.RaceId, view.Source, view.Gold, view.Purse, view.TicksLeft));
        Assert.Equal(TradeData.Goods.Select(g => g.Item), view.Goods.Select(g => g.Item));
        TradeGoodView lumber = view.Goods.Single(g => g.Item == "lumber");
        // Wave 3: the price of a lot of ten at today's stock (190 × 1.045 and 26 × 0.955), the normal stock and the town's marks.
        Assert.Equal((199, 24, true, 40, 7, 10), (lumber.BuyPrice, lumber.SellPrice, lumber.Carried, lumber.Stock, lumber.Owned, lumber.Lot));
        Assert.Equal((1000, 0, 40, false), (lumber.PricePermille, lumber.Regional, lumber.Normal, lumber.NotYet));
        Assert.Equal((-1, 1), (view.Goods.Single(g => g.Item == "wheat").Regional, view.Goods.Single(g => g.Item == "bread").Regional));
        TradeGoodView sword = view.Goods.Single(g => g.Item == "sword");
        Assert.Equal((false, 0, false), (sword.Carried, sword.Stock, sword.NotYet)); // a village carries none (its level), not the era
        Assert.Equal([new TradeSpecialistView("blacksmith", 240)], view.Specialists);
    }
}
