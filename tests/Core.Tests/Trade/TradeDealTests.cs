using Core.Content;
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

/// <summary>
/// Buying and selling at the caravan (M5 slice C2, FR-ECO-07, FR-FAC-04; step 2 wave 2.4б, CUT-12: one command, +n buys and −n sells,
/// at constant prices per ten): gold, goods, refusals, the friend's discount, the trade modifier. The humans start at relation 20, a
/// friend from 10 on (wave 6), so their caravan sells 10 % cheaper.
/// </summary>
public sealed class TradeDealTests
{
    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void BuyingTakesTheGoldAndPutsTheGoodsIntoTheStorage()
    {
        (Simulation sim, EntityId storage, _) = NewTradeTown(gold: 500);
        CaravanRecord before = ArriveNow(sim);

        List<TradeEvent> events = Run(sim, new TradeCommand("wood", 10));

        // 28 gold per ten less the friend's 10 % = 25.2, rounded up to 26.
        TradeEvent done = Assert.Single(events);
        Assert.Equal((TradeEventKind.Bought, "wood", 10, 26), (done.Kind, done.Item, done.Count, done.Gold));
        Assert.Equal(474, JobTestWorld.Stored(sim, storage, "gold"));
        Assert.Equal(10, JobTestWorld.Stored(sim, storage, "wood"));
        Assert.Equal(before, Caravan(sim)); // no purse, no stock: the caravan does not change
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void ThePriceIsConstantDealAfterDeal()
    {
        (Simulation sim, _, _) = NewTradeTown(gold: 1000);
        ArriveNow(sim);

        int[] paid = [.. Enumerable.Range(0, 3).Select(_ => Assert.Single(Run(sim, new TradeCommand("stone", 10))).Gold)];
        Assert.Equal([36, 36, 36], paid); // 40 per ten less 10 %, every time
        Assert.Equal(TradeRefusal.None, TradeRules.Check(sim, "stone", 30, out int thirty));
        Assert.Equal(108, thirty);
        Assert.Equal(TradeRefusal.None, TradeRules.Check(sim, "stone", 1, out int one));
        Assert.Equal(4, one); // 3.6 rounded up once per deal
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

        Run(sim, new TradeCommand("stone", 10)); // 36 gold

        Assert.Equal(79, sim.World!.Treasury);
        Assert.Equal(10, JobTestWorld.Stored(sim, storage, "stone"));
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void SellingTakesTheGoodsAndPutsTheGoldIntoTheTreasury()
    {
        (Simulation sim, EntityId storage, _) = NewTradeTown(gold: 0);
        JobTestWorld.Fill(sim, storage, "lumber", 30);
        CaravanRecord before = ArriveNow(sim);

        List<TradeEvent> events = Run(sim, new TradeCommand("lumber", -30));

        // 13 gold per ten (P-270), never discounted: 39; the event counts the items sold.
        TradeEvent done = Assert.Single(events);
        Assert.Equal((TradeEventKind.Sold, "lumber", 30, 39), (done.Kind, done.Item, done.Count, done.Gold));
        Assert.Equal(0, JobTestWorld.Stored(sim, storage, "lumber"));
        Assert.Equal(39, Gold(sim));
        Assert.Equal(before, Caravan(sim));
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void ASaleHasNoPurseLimit()
    {
        (Simulation sim, EntityId storage, _) = NewTradeTown(gold: 0);
        JobTestWorld.Fill(sim, storage, "lumber", 200);
        ArriveNow(sim);

        TradeEvent done = Assert.Single(Run(sim, new TradeCommand("lumber", -200)));

        Assert.Equal((TradeEventKind.Sold, 260), (done.Kind, done.Gold)); // 20 × 13: the caravan buys any count the player has
        Assert.Equal(260, Gold(sim));
    }

    [Theory]
    [Trait("Req", "FR-ECO-07")]
    [InlineData("wood", 0, TradeRefusal.BadCount)]
    [InlineData("wood", 10001, TradeRefusal.BadCount)]
    [InlineData("wood", -10001, TradeRefusal.BadCount)]
    [InlineData("wood", int.MinValue, TradeRefusal.BadCount)]
    [InlineData("gold", 1, TradeRefusal.NotTraded)]
    [InlineData("gold", -1, TradeRefusal.NotTraded)]
    [InlineData("no_such_item", 1, TradeRefusal.NotTraded)]
    [InlineData("ingot", 1, TradeRefusal.NotYet)] // the town era
    [InlineData("sword", 1, TradeRefusal.NotYet)]
    [InlineData("ore", 1, TradeRefusal.NotYet)] // the village era (P-269)
    [InlineData("bread", 10, TradeRefusal.NoGold)] // 162 gold, 100 there
    [InlineData("stone", -5, TradeRefusal.NoItems)]
    public void ARefusedDealChangesNothing(string item, int count, TradeRefusal expected)
    {
        (Simulation sim, EntityId storage, _) = NewTradeTown(gold: 100);
        JobTestWorld.Fill(sim, storage, "sword", 9);
        CaravanRecord caravan = ArriveNow(sim);
        Assert.Equal("camp", Core.Buildings.Construction.CurrentEra(sim).Id);
        FactionTableState table = sim.World!.Factions.CaptureState();
        int gold = Gold(sim);

        TradeEvent refused = Assert.Single(Run(sim, new TradeCommand(item, count)));

        Assert.Equal((TradeEventKind.Refused, TradeRefusals.NameOf(expected), item, count), (refused.Kind, refused.Reason, refused.Item, refused.Count));
        Assert.Equal(gold, Gold(sim));
        Assert.Equal(9, JobTestWorld.Stored(sim, storage, "sword"));
        Assert.Equal(caravan, Caravan(sim));
        Assert.Equal(table, sim.World.Factions.CaptureState());
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void GoodsOfALaterEraAreOfferedOnceTheSettlementReachesIt()
    {
        (Simulation sim, EntityId storage, _) = NewTradeTown(gold: 1000);
        ArriveNow(sim);
        Assert.Equal(TradeRefusal.NotYet, TradeRules.Check(sim, "ore", 1, out _));
        JobTestWorld.Fill(sim, storage, "sword", 2);
        Assert.Equal(TradeRefusal.None, TradeRules.Check(sim, "sword", -2, out int sale)); // bought from the player in any era
        Assert.Equal(21, sale); // 105 per ten

        sim.World!.ReachedEra = Id(sim, "village");
        Assert.Equal(TradeRefusal.None, TradeRules.Check(sim, "ore", 10, out int ore));
        Assert.Equal(162, ore); // 180 per ten less 10 %
        Assert.Equal(TradeRefusal.NotYet, TradeRules.Check(sim, "sword", 1, out _));

        sim.World.ReachedEra = Id(sim, "town");
        TradeEvent bought = Assert.Single(Run(sim, new TradeCommand("sword", 1)));
        Assert.Equal((TradeEventKind.Bought, 135), (bought.Kind, bought.Gold)); // 1500 per ten: 150 less 10 %
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void NoCaravanNoDealAndAFullStorageTakesNothing()
    {
        (Simulation sim, EntityId storage, _) = NewTradeTown(gold: 100);
        Assert.Equal(TradeRefusals.NameOf(TradeRefusal.NoCaravan), Assert.Single(Run(sim, new TradeCommand("wood", 1))).Reason);
        Assert.Equal(TradeRefusals.NameOf(TradeRefusal.NoCaravan), Assert.Single(Run(sim, new TradeCommand("wood", -1))).Reason);

        // The storage full of stone (step 2 wave 2.3г: its capacity in units): no room for wood.
        JobTestWorld.FillUp(sim, storage, "stone");
        ArriveNow(sim);
        Assert.Equal(TradeRefusal.NoRoom, TradeRules.Check(sim, "wood", 1, out int total));
        Assert.Equal(3, total); // 2.52 rounded up
        Assert.Equal(TradeRefusals.NameOf(TradeRefusal.NoRoom), Assert.Single(Run(sim, new TradeCommand("wood", 1))).Reason);
        Assert.Equal(100, Gold(sim));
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

        Run(sim, new TradeCommand("wood", 10)); // 26 gold: too small
        Assert.Equal(20, Relation(sim));
        Run(sim, new TradeCommand("wood", 20)); // 51 gold
        Assert.Equal(21, Relation(sim));
        RelationPart part = Assert.Single(RelationRules.Breakdown(sim, FactionIds.Player, Human));
        Assert.Equal(("trade", village, 1), (part.Reason, part.Param, part.Delta));
        Run(sim, new TradeCommand("stone", 10)); // the second of the day moves nothing
        Assert.Equal(21, Relation(sim));
        Assert.Equal(TradeData.BonusesPerDay, sim.World!.Factions.TradeBonusCount);

        // The next day counts afresh; a sale counts like a purchase.
        ResidentTestWorld.StepTo(sim, sim.Calendar.FirstTickOf(sim.Now.Day + 1, 0));
        ArriveNow(sim);
        Run(sim, new TradeCommand("stone", -10)); // 3 gold: too small
        Assert.Equal(21, Relation(sim));
        Run(sim, new TradeCommand("wheat", 10)); // 54 gold
        Assert.Equal(22, Relation(sim));
        Assert.Equal((sim.Now.Day, 1), (sim.World.Factions.TradeBonusDay, sim.World.Factions.TradeBonusCount));
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void TheViewShowsTheConstantPricesPerTenAndWhatThePlayerHas()
    {
        (Simulation sim, EntityId storage, int village) = NewTradeTown(gold: 300);
        JobTestWorld.Fill(sim, storage, "lumber", 7);
        Assert.Null(TradeView.Build(sim));
        ArriveNow(sim);

        CaravanView view = Assert.IsType<CaravanView>(TradeView.Build(sim));

        Assert.Equal(("human", village, 300, (long)TradeData.StandTicks, 100), (view.RaceId, view.Source, view.Gold, view.TicksLeft, view.FriendDiscountPermille));
        Assert.Equal(TradeData.Goods.Select(g => g.Item), view.Goods.Select(g => g.Item));
        TradeGoodView lumber = view.Goods.Single(g => g.Item == "lumber");
        Assert.Equal((171, 13, 7, false), (lumber.BuyPrice, lumber.SellPrice, lumber.Owned, lumber.NotYet)); // 190 less 10 %, 13
        Assert.Equal((true, true), (view.Goods.Single(g => g.Item == "sword").NotYet, view.Goods.Single(g => g.Item == "ore").NotYet));
        Assert.Equal(TradeBalanceDef.PriceCount, 10);
    }
}
