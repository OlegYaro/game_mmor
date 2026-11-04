using Core.Content;
using Core.Sim;
using Core.Trade;
using Core.Tests.Sim;

namespace Core.Tests.Trade;

/// <summary>
/// The market with a memory (wave 3, К11, V2 = A; <see cref="MarketMemory"/>): prices from the stock against the normal, a tenth
/// per lot within ×0.5…×2, the towns' cheap and wanted goods, a quarter a day back to the normal, swords and bows only from the
/// town on, and no round trip that pays.
/// </summary>
public sealed class MarketMemoryTests
{
    private static TradeBalanceDef Trade => SimTestData.Real.Trade;

    private static TradeGoodDef Good(string item) => Trade.GoodOf(item)!;

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void EachLotAwayFromTheNormalMovesThePriceATenthWithinTheBounds()
    {
        TradeGoodDef wood = Good("wood");
        Assert.Equal(1000, MarketMemory.PricePermille(Trade, 0, wood, 60, 60));
        Assert.Equal(1100, MarketMemory.PricePermille(Trade, 0, wood, 60, 50)); // a lot short: dearer
        Assert.Equal(900, MarketMemory.PricePermille(Trade, 0, wood, 60, 70)); // a lot over: cheaper
        Assert.Equal(1050, MarketMemory.PricePermille(Trade, 0, wood, 60, 55)); // half a lot
        Assert.Equal(1600, MarketMemory.PricePermille(Trade, 0, wood, 60, 0));
        Assert.Equal(500, MarketMemory.PricePermille(Trade, 0, wood, 60, 600)); // the floor
        Assert.Equal(2000, MarketMemory.PricePermille(Trade, 0, Good("sword"), 12, 0)); // a sword is a lot: 12 short is the ceiling

        // Ten wood at the normal stock: 2.8 × (1.00 + … + 1.09) = 29.26 → 30 to pay; sold: 0.4 × (1.00 + … + 0.91) = 3.82 → 3.
        Assert.Equal(29260, MarketMemory.BuyMilli(Trade, 0, wood, 60, 60, 10));
        Assert.Equal(30, MarketMemory.BuyGold(29260));
        Assert.Equal(3820, MarketMemory.SellMilli(Trade, 0, wood, 60, 60, 10));
        Assert.Equal(3, MarketMemory.SellGold(3820));
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void EachTownHasItsCheapAndWantedGoodsWithoutRandomNumbers()
    {
        MarketDef market = Trade.Market!;
        for (int town = 1; town <= 12; town++)
        {
            IReadOnlyList<string> cheap = MarketMemory.CheapOf(Trade, town);
            IReadOnlyList<string> wanted = MarketMemory.WantedOf(Trade, town);
            Assert.Equal((market.CheapCount, market.WantedCount), (cheap.Count, wanted.Count));
            Assert.Empty(cheap.Intersect(wanted));
            Assert.All(cheap, item => Assert.Equal(market.CheapPermille, MarketMemory.RegionalPermille(Trade, town, item)));
            Assert.All(wanted, item => Assert.Equal(market.WantedPermille, MarketMemory.RegionalPermille(Trade, town, item)));
            Assert.Equal(cheap, MarketMemory.CheapOf(Trade, town)); // the same every time
        }

        // Town 2 has wheat and vegetables cheap and wants flour and bread; a caravan without a town has neither.
        Assert.Equal(["wheat", "vegetable"], MarketMemory.CheapOf(Trade, 2));
        Assert.Equal(["flour", "bread"], MarketMemory.WantedOf(Trade, 2));
        Assert.Equal(800, MarketMemory.PricePermille(Trade, 2, Good("wheat"), 60, 60));
        Assert.Equal(1250, MarketMemory.PricePermille(Trade, 2, Good("bread"), 30, 30));
        Assert.Equal(1000, MarketMemory.RegionalPermille(Trade, 0, "wheat"));
        Assert.Empty(MarketMemory.CheapOf(Trade, 0));
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void NoRoundTripPaysAnywhere()
    {
        // К11: the dearest sale (wanted, short, ceiling) stays below the cheapest purchase (cheap, glutted, floor) of every good.
        MarketDef market = Trade.Market!;
        foreach (TradeGoodDef good in Trade.Goods)
        {
            long dearestSale = (long)good.Sell * market.MaxPricePermille;
            long cheapestBuy = (long)good.Buy * market.MinPricePermille;
            Assert.True(dearestSale < cheapestBuy, good.Item);

            // Buying a lot and selling it straight back loses at any stock.
            for (int stock = good.Lot; stock <= 4 * good.Stock; stock += good.Lot)
            {
                long buy = MarketMemory.BuyMilli(Trade, 2, good, good.Stock, stock, good.Lot);
                long sell = MarketMemory.SellMilli(Trade, 2, good, good.Stock, stock - good.Lot, good.Lot);
                Assert.True(sell < buy, $"{good.Item} at {stock}");
            }
        }
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void TheStockAndThePurseComeBackAQuarterOfTheNormalADay()
    {
        Simulation sim = Jobs.JobTestWorld.NewSettlement().Sim;
        Assert.True(sim.Content.TryGetId("wood", out DefId wood));
        Assert.True(sim.Content.TryGetId("sword", out DefId sword));
        Assert.True(sim.Content.TryGetId("ore", out DefId ore));
        (int normalPurse, IReadOnlyList<CaravanGoods> normal) = MarketMemory.Normal(sim, 0);
        Assert.Equal(Trade.LevelAt(0).Purse, normalPurse);
        Assert.DoesNotContain(normal, g => g.Item == sword); // a village carries none

        // Sold out of wood, 30 ore over the normal 12, two swords the player sold (no normal stock), the purse spent.
        CaravanGoods[] remembered = [new(wood, 0), new(ore, 42), new(sword, 2)];
        (int purse1, IReadOnlyList<CaravanGoods> day1) = MarketMemory.Restore(sim, 0, 0, remembered, 1);
        Assert.Equal(15, Count(day1, wood)); // a quarter of 60
        Assert.Equal(39, Count(day1, ore)); // a quarter of 12 back down: 3
        Assert.Equal(1, Count(day1, sword)); // a surplus without a normal wears off by a quarter of the first-level stock (3): 1
        Assert.Equal(normalPurse / 4, purse1);

        (int purse4, IReadOnlyList<CaravanGoods> day4) = MarketMemory.Restore(sim, 0, 0, remembered, 4);
        Assert.Equal(60, Count(day4, wood));
        Assert.Equal(normalPurse, purse4);
        Assert.Equal(-1, Count(day4, sword)); // gone from the record
        (int same, IReadOnlyList<CaravanGoods> today) = MarketMemory.Restore(sim, 0, 77, remembered, 0);
        Assert.Equal((77, 0), (same, Count(today, wood)));

        // A purse fat from the player's purchases comes down a quarter of the normal a day.
        (int fat, _) = MarketMemory.Restore(sim, 0, normalPurse * 2, remembered, 1);
        Assert.Equal(normalPurse * 2 - (normalPurse / 4), fat);
    }

    [Fact]
    [Trait("Req", "FR-ECO-07")]
    public void SwordsBowsAndIngotsWaitForTheTown()
    {
        Simulation sim = Jobs.JobTestWorld.NewSettlement().Sim;
        Assert.False(MarketMemory.Offered(sim, Good("sword"), 2));
        Assert.Equal(0, MarketMemory.NormalStock(sim, Good("sword"), 2));
        Assert.True(MarketMemory.Offered(sim, Good("ore"), 1)); // ore only from the human towns (level 1 and up)
        Assert.False(MarketMemory.Offered(sim, Good("ore"), 0));
        Assert.True(sim.Content.TryGetId("town", out DefId town));
        sim.World!.ReachedEra = town;
        Assert.True(MarketMemory.Offered(sim, Good("sword"), 2));
        Assert.False(MarketMemory.Offered(sim, Good("sword"), 0)); // and a source of a level that makes them
        Assert.Equal(Good("sword").Stock * Trade.LevelAt(2).StockPermille / 1000, MarketMemory.NormalStock(sim, Good("sword"), 2));
    }

    private static int Count(IReadOnlyList<CaravanGoods> goods, DefId item) =>
        goods.Any(g => g.Item == item) ? goods.Single(g => g.Item == item).Count : -1;
}
