using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Sim;
using Core.Tests.Buildings;
using Core.Tests.Sim;
using Core.Trade;
using static Core.Tests.Trade.TownTestWorld;

namespace Core.Tests.Trade;

/// <summary>
/// The friend's perks (wave 6, plan «Замирить край» п. 5, <see cref="FriendPerks"/>): from the friend's line (relation 10) on, a human
/// town's market sells for the data's discount less and its specialists are poached for the poaching discount less; one point below
/// nothing changes; a caravan keeps its prices; what the player sells keeps its price, so buying and selling back never pays, at any stock.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class FriendPerksTests
{
    private static FriendPerksDef Perks => SimTestData.Real.Factions.FriendPerks;

    private static int FriendlyMin => SimTestData.Real.Factions.FriendlyMin;

    // Sets the relation with the humans to `relation` by a debug modifier.
    private static void SetRelation(Simulation sim, int relation)
    {
        Assert.True(sim.Content.TryGetId(sim.Content.Factions.DebugReason, out DefId debug));
        int now = TradeTestWorld.Relation(sim);
        if (now != relation)
        {
            Assert.True(RelationRules.Add(sim, FactionIds.Player, Human, debug, 0, relation - now));
        }

        Assert.Equal(relation, TradeTestWorld.Relation(sim));
    }

    // The town at its market with the relation at `relation`.
    private static (Simulation Sim, EntityId Storage, SettlementRecord Town) TownAt(int relation, int gold = 5000)
    {
        (Simulation sim, EntityId storage, SettlementRecord town) = NewTown(gold, level: 1);
        HeroAtMarket(sim, town);
        SetRelation(sim, relation);
        return (sim, storage, town);
    }

    // What `count` of `item` cost at the partner without the friend's discount (the market's price as the deal adds it up).
    private static int BasePrice(Simulation sim, string item, int count)
    {
        TradePartner partner = TradePartners.Current(sim)!;
        TradeGoodDef good = sim.Content.Trade.GoodOf(item)!;
        Assert.True(sim.Content.TryGetId(item, out DefId id));
        return MarketMemory.BuyGold(MarketMemory.BuyMilli(sim.Content.Trade, partner.Settlement, good, MarketMemory.NormalStock(sim, good, partner.Level),
            partner.StockOf(id), count));
    }

    [Fact]
    [Trait("Req", "FR-FAC-04")]
    [Trait("Req", "FR-ECO-07")]
    public void AFriendlyTownSellsForTheDiscountFromTheFriendsLineOnAndNotBelowIt()
    {
        Assert.Equal((10, 100), (FriendlyMin, Perks.MarketDiscountPermille));
        foreach ((int relation, int discount) in new[] { (FriendlyMin - 1, 0), (FriendlyMin, Perks.MarketDiscountPermille), (60, Perks.MarketDiscountPermille) })
        {
            (Simulation sim, _, SettlementRecord town) = TownAt(relation);
            TradePartner partner = Assert.IsType<TradePartner>(TradePartners.Current(sim));
            Assert.Equal((TradePartnerKind.Town, town.Id), (partner.Kind, partner.Settlement));
            Assert.Equal(discount, TradeRules.FriendDiscountPermille(sim, partner));
            Assert.Equal(relation >= FriendlyMin, FriendPerks.IsFriend(sim, Human));

            Assert.Equal(TradeRefusal.None, TradeRules.CheckBuy(sim, "bread", 10, out int price));
            int full = BasePrice(sim, "bread", 10);
            TradeGoodDef bread = sim.Content.Trade.GoodOf("bread")!;
            Assert.True(sim.Content.TryGetId("bread", out DefId breadId));
            long milli = MarketMemory.BuyMilli(sim.Content.Trade, town.Id, bread, MarketMemory.NormalStock(sim, bread, partner.Level), partner.StockOf(breadId), 10);
            Assert.Equal(MarketMemory.BuyGold(milli * (1000 - discount) / 1000), price);
            Assert.True(discount == 0 ? price == full : price < full, $"relation {relation}: {price} against {full}");

            // The window shows the discounted price of a lot and the discount itself; the sale price is the same at any relation.
            CaravanView view = Assert.IsType<CaravanView>(TradeView.Build(sim));
            Assert.Equal(discount, view.FriendDiscountPermille);
            Assert.Equal(price, view.Goods.Single(g => g.Item == "bread").BuyPrice);
        }

        (Simulation below, _, _) = TownAt(FriendlyMin - 1);
        (Simulation friend, _, _) = TownAt(FriendlyMin);
        Assert.Equal(TradeView.Build(below)!.Goods.Select(g => g.SellPrice), TradeView.Build(friend)!.Goods.Select(g => g.SellPrice));
        Assert.True(TradeRules.CheckSell(below, "wood", 10, out int sellBelow) is TradeRefusal.NoItems or TradeRefusal.None);
        Assert.True(TradeRules.CheckSell(friend, "wood", 10, out int sellFriend) is TradeRefusal.NoItems or TradeRefusal.None);
        Assert.Equal(sellBelow, sellFriend);
    }

    [Fact]
    [Trait("Req", "FR-FAC-04")]
    public void TheDealPaysTheDiscountedPriceAndAHostileTownGivesNone()
    {
        (Simulation sim, _, _) = TownAt(30);
        int before = TradeTestWorld.Gold(sim);
        Assert.Equal(TradeRefusal.None, TradeRules.CheckBuy(sim, "wood", 20, out int price));
        Assert.True(price < BasePrice(sim, "wood", 20));
        TradeEvent bought = Assert.Single(TradeTestWorld.Run(sim, new TradeBuyCommand("wood", 20)));
        Assert.Equal((TradeEventKind.Bought, price), (bought.Kind, bought.Gold));
        Assert.Equal(before - price, TradeTestWorld.Gold(sim));

        // Pure function of the relation: at the hostile line the town is no friend (and does not trade at all).
        SetRelation(sim, sim.Content.Factions.HostileRelation);
        Assert.False(FriendPerks.IsFriend(sim, Human));
        Assert.Equal(0, FriendPerks.MarketDiscountPermille(sim, Human));
        Assert.Equal(0, FriendPerks.PoachDiscountPermille(sim, Human));
        Assert.False(FriendPerks.IsFriend(sim, FactionIds.Player)); // the player is nobody's friend of itself
    }

    [Fact]
    [Trait("Req", "FR-FAC-04")]
    public void ACaravanOfAFriendlyTownKeepsItsPrices()
    {
        (Simulation sim, _, int village) = TradeTestWorld.NewTradeTown(gold: 2000);
        TradeTestWorld.ArriveNow(sim);
        Assert.True(FriendPerks.IsFriend(sim, Human)); // the humans' start relation of 20
        TradePartner partner = Assert.IsType<TradePartner>(TradePartners.Current(sim));
        Assert.Equal((TradePartnerKind.Caravan, village), (partner.Kind, partner.Settlement));
        Assert.Equal(0, TradeRules.FriendDiscountPermille(sim, partner));
        Assert.Equal(TradeRefusal.None, TradeRules.CheckBuy(sim, "wood", 10, out int price));
        Assert.Equal(BasePrice(sim, "wood", 10), price);
        Assert.Equal(0, Assert.IsType<CaravanView>(TradeView.Build(sim)).FriendDiscountPermille);
    }

    // Buying a lot and selling it back at once loses gold at a friendly town for every good the market buys, and so does buying the whole
    // stock out (the dearest units) and selling it all back; the data check guarantees it for any two towns and stocks (ContentCatalog).
    [Fact]
    [Trait("Req", "FR-FAC-04")]
    [Trait("Req", "FR-ECO-07")]
    public void BuyingAndSellingBackAtAFriendlyTownNeverPays()
    {
        (Simulation probe, _, _) = TownAt(FactionBalanceDef.RelationMax);
        string[] goods = [.. probe.Content.Trade.Goods.Where(g => g.Sell > 0 && TradeView.Build(probe)!.Goods.Single(v => v.Item == g.Item).Stock > 0).Select(g => g.Item)];
        Assert.NotEmpty(goods);
        foreach (string item in goods)
        {
            foreach (bool all in new[] { false, true })
            {
                (Simulation sim, _, _) = TownAt(FactionBalanceDef.RelationMax, gold: 100_000);
                TradeGoodDef good = sim.Content.Trade.GoodOf(item)!;
                int count = all ? TradeView.Build(sim)!.Goods.Single(v => v.Item == item).Stock : good.Lot;
                int before = TradeTestWorld.Gold(sim);
                Assert.Equal(TradeRefusal.None, TradeRules.CheckBuy(sim, item, count, out _));
                TradeTestWorld.Run(sim, new TradeBuyCommand(item, count));
                Assert.Equal(TradeRefusal.None, TradeRules.CheckSell(sim, item, count, out _));
                TradeTestWorld.Run(sim, new TradeSellCommand(item, count));
                Assert.True(TradeTestWorld.Gold(sim) < before, $"{item} x{count}: {before} -> {TradeTestWorld.Gold(sim)}");
            }
        }
    }

    [Fact]
    [Trait("Req", "FR-FAC-04")]
    [Trait("Req", "FR-NPC-14")]
    public void AFriendlyTownLetsItsSpecialistsBePoachedForLessFromTheFriendsLineOn()
    {
        Assert.Equal(250, Perks.PoachDiscountPermille);
        PoachingDef poaching = SimTestData.Real.Trade.Poaching!;
        TradeSpecialistDef healer = SimTestData.Real.Trade.SpecialistOf("healer")!;
        var village = new SettlementRecord(2, Human, 0, 0, 0, 0, 0, SettlementState.Active, FactionTable.Never, AssaultMode.None, FactionTable.Never);
        Assert.Equal(105, PoachRules.Price(poaching, healer, village, 0));
        Assert.Equal(78, PoachRules.Price(poaching, healer, village, 0, 250)); // 150 × 70 % × 75 %, rounded down once
        Assert.Equal(98, PoachRules.Price(poaching, healer, village, 1, 250)); // × 125 %

        (Simulation below, _, _) = PoachTests.PoachTown(level: 1);
        Assert.Equal(FriendlyMin - 1, TradeTestWorld.Relation(below));
        Assert.Equal(new PoachOffer("healer", 105, 3, TradeRefusal.None, 0), PoachRules.Offers(below).Single(o => o.Profession == "healer"));

        (Simulation friend, _, _) = PoachTests.PoachTown(level: 1, friend: true);
        SetRelation(friend, FriendlyMin);
        Assert.Equal(new PoachOffer("healer", 78, 3, TradeRefusal.None, 250), PoachRules.Offers(friend).Single(o => o.Profession == "healer"));
        int gold = TradeTestWorld.Gold(friend);
        TradeEvent poached = Assert.Single(TradeTestWorld.Run(friend, new PoachCommand("healer")));
        Assert.Equal((TradeEventKind.Poached, 78), (poached.Kind, poached.Gold));
        Assert.Equal(gold - 78, TradeTestWorld.Gold(friend));

        // The poaching cost 5 of the relation: below the friend's line the next one is at the full price again (× 125 % for the recent one).
        Assert.Equal(FriendlyMin - 5, TradeTestWorld.Relation(friend));
        Assert.Equal(new PoachOffer("healer", 131, 2, TradeRefusal.None, 0), PoachRules.Offers(friend).Single(o => o.Profession == "healer"));
    }
}
