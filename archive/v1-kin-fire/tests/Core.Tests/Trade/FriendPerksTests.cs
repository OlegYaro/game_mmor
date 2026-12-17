using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Sim;
using Core.Tests.Buildings;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using Core.Trade;
using static Core.Tests.Trade.TradeTestWorld;

namespace Core.Tests.Trade;

/// <summary>
/// The friend's perks (wave 6, plan «Замирить край» п. 5, <see cref="FriendPerks"/>; step 2 wave 2.4б, CUT-12: the caravan is the only
/// trade partner): from the friend's line (relation 10) on, a friendly faction's caravan sells for the data's discount less; one point
/// below, or hostile, nothing changes; what the player sells keeps its price, so buying and selling back never pays.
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
        int now = Relation(sim);
        if (now != relation)
        {
            Assert.True(RelationRules.Add(sim, FactionIds.Player, Human, debug, 0, relation - now));
        }

        Assert.Equal(relation, Relation(sim));
    }

    // The human caravan standing at the storage with the relation at `relation`.
    private static (Simulation Sim, EntityId Storage, CaravanRecord Caravan) CaravanAt(int relation, int gold = 5000)
    {
        (Simulation sim, EntityId storage, _) = NewTradeTown(gold);
        CaravanRecord caravan = ArriveNow(sim);
        Assert.Equal(Human, caravan.Faction);
        SetRelation(sim, relation);
        return (sim, storage, caravan);
    }

    // What `count` of `item` cost less `discount` thousandths: the price per ten times the count, rounded up once.
    private static int Expected(Simulation sim, string item, int count, int discount)
    {
        long milli = (long)sim.Content.Trade.GoodOf(item)!.Buy * count * 1000 / TradeBalanceDef.PriceCount;
        return (int)(((milli * (1000 - discount) / 1000) + 999) / 1000);
    }

    [Fact]
    [Trait("Req", "FR-FAC-04")]
    [Trait("Req", "FR-ECO-07")]
    public void AFriendsCaravanSellsForTheDiscountFromTheFriendsLineOnAndNotBelowIt()
    {
        Assert.Equal((10, 100), (FriendlyMin, Perks.MarketDiscountPermille));
        foreach ((int relation, int discount) in new[] { (FriendlyMin - 1, 0), (FriendlyMin, Perks.MarketDiscountPermille), (60, Perks.MarketDiscountPermille) })
        {
            (Simulation sim, _, CaravanRecord caravan) = CaravanAt(relation);
            Assert.Equal(discount, TradeRules.FriendDiscountPermille(sim, caravan));
            Assert.Equal(relation >= FriendlyMin, FriendPerks.IsFriend(sim, Human));

            Assert.Equal(TradeRefusal.None, TradeRules.Check(sim, "bread", 10, out int price));
            Assert.Equal(Expected(sim, "bread", 10, discount), price);
            Assert.Equal(discount == 0 ? 180 : 162, price);

            // The window shows the discounted price of ten and the discount itself.
            CaravanView view = Assert.IsType<CaravanView>(TradeView.Build(sim));
            Assert.Equal(discount, view.FriendDiscountPermille);
            Assert.Equal(price, view.Goods.Single(g => g.Item == "bread").BuyPrice);
        }

        // What the player sells keeps its price at any relation.
        (Simulation below, EntityId belowStorage, _) = CaravanAt(FriendlyMin - 1);
        (Simulation friend, EntityId friendStorage, _) = CaravanAt(FriendlyMin);
        Assert.Equal(TradeView.Build(below)!.Goods.Select(g => g.SellPrice), TradeView.Build(friend)!.Goods.Select(g => g.SellPrice));
        JobTestWorld.Fill(below, belowStorage, "wood", 30);
        JobTestWorld.Fill(friend, friendStorage, "wood", 30);
        Assert.Equal(TradeRefusal.None, TradeRules.Check(below, "wood", -30, out int sellBelow));
        Assert.Equal(TradeRefusal.None, TradeRules.Check(friend, "wood", -30, out int sellFriend));
        Assert.Equal((6, 6), (sellBelow, sellFriend)); // 2 per ten (P-270)
    }

    [Fact]
    [Trait("Req", "FR-FAC-04")]
    public void TheDealPaysTheDiscountedPriceAndAHostileFactionGivesNone()
    {
        (Simulation sim, _, CaravanRecord caravan) = CaravanAt(30);
        int before = Gold(sim);
        Assert.Equal(TradeRefusal.None, TradeRules.Check(sim, "wood", 20, out int price));
        Assert.Equal(51, price); // 56 less 10 % = 50.4, rounded up
        Assert.True(price < Expected(sim, "wood", 20, 0));
        TradeEvent bought = Assert.Single(Run(sim, new TradeCommand("wood", 20)));
        Assert.Equal((TradeEventKind.Bought, price), (bought.Kind, bought.Gold));
        Assert.Equal(before - price, Gold(sim));

        // Pure function of the relation: at the hostile line the humans are no friend and their caravan gives no discount.
        SetRelation(sim, sim.Content.Factions.HostileRelation);
        Assert.False(FriendPerks.IsFriend(sim, Human));
        Assert.Equal(0, FriendPerks.MarketDiscountPermille(sim, Human));
        Assert.Equal(0, TradeRules.FriendDiscountPermille(sim, caravan));
        Assert.False(FriendPerks.IsFriend(sim, FactionIds.Player)); // the player is nobody's friend of itself
    }

    // Buying and selling back at once loses gold at a friend's caravan for every good it buys back, at any count; the data check
    // guarantees it for every good (ContentCatalog).
    [Fact]
    [Trait("Req", "FR-FAC-04")]
    [Trait("Req", "FR-ECO-07")]
    public void BuyingAndSellingBackAtAFriendsCaravanNeverPays()
    {
        (Simulation sim, _, _) = CaravanAt(FactionBalanceDef.RelationMax, gold: 100_000);
        sim.World!.ReachedEra = Id(sim, "town"); // every good on offer
        string[] goods = [.. sim.Content.Trade.Goods.Where(g => g.Sell > 0).Select(g => g.Item)];
        Assert.NotEmpty(goods);
        foreach (string item in goods)
        {
            foreach (int count in new[] { 1, TradeBalanceDef.PriceCount, 37 })
            {
                int before = Gold(sim);
                Assert.Equal(TradeEventKind.Bought, Assert.Single(Run(sim, new TradeCommand(item, count))).Kind);
                Assert.Equal(TradeEventKind.Sold, Assert.Single(Run(sim, new TradeCommand(item, -count))).Kind);
                Assert.True(Gold(sim) < before, $"{item} x{count}: {before} -> {Gold(sim)}");
            }
        }
    }
}
