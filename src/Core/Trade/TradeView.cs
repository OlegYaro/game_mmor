using Core.Buildings;
using Core.Content;
using Core.Factions;
using Core.Sim;

namespace Core.Trade;

/// <summary>One kind of goods as the trade window shows it.</summary>
/// <param name="Item">Item id.</param>
/// <param name="BuyPrice">Gold the player pays for one lot now (wave 3: the market's price; wave 6: less the friend's discount).</param>
/// <param name="SellPrice">Gold the player gets for one lot now (0: the caravan does not buy it).</param>
/// <param name="Carried">True when the caravan carries it (it may be sold out).</param>
/// <param name="Stock">How many the caravan has for sale (0 when it carries none).</param>
/// <param name="Owned">How many the player can sell (backpack and main storages; no outpost).</param>
/// <param name="Lot">Items the prices are for (bulk goods per ten).</param>
/// <param name="PricePermille">Today's price against the normal, in thousandths (the market's stock and the town's mark).</param>
/// <param name="Regional">-1 cheap in this town, +1 wanted, 0 neither.</param>
/// <param name="NotYet">True when it is not offered before a later era of the player's settlement.</param>
/// <param name="Normal">The normal stock the market comes back to.</param>
public sealed record TradeGoodView(string Item, int BuyPrice, int SellPrice, bool Carried, int Stock, int Owned, int Lot = 1, int PricePermille = 1000,
    int Regional = 0, bool NotYet = false, int Normal = 0);

/// <summary>A specialist the caravan brings, as the trade window shows it.</summary>
/// <param name="Profession">Profession id.</param>
/// <param name="Price">Gold the hire costs (with the caravan's markup).</param>
public sealed record TradeSpecialistView(string Profession, int Price);

/// <summary>The partner of a deal (the standing caravan or a town's market) as the trade window and the console show it (read only).</summary>
/// <param name="Id">Caravan number; 0 for a town.</param>
/// <param name="Faction">Its faction.</param>
/// <param name="RaceId">The faction's race id.</param>
/// <param name="Source">Settlement the caravan comes from (0: none), or the town.</param>
/// <param name="X">Column where it stands (next to the market for a town).</param>
/// <param name="Y">Row where it stands.</param>
/// <param name="TicksLeft">Ticks until the caravan leaves, or until the town's market is full again.</param>
/// <param name="Purse">Gold it has left to buy with.</param>
/// <param name="Gold">Gold the player can spend.</param>
/// <param name="Goods">Every kind of goods of the trade data, in data order.</param>
/// <param name="Specialists">Its specialists, in order.</param>
/// <param name="Kind">Caravan or town (M5 slice C3).</param>
/// <param name="Closed">Why the town does not trade now; <see cref="TradeRefusal.None"/> when it does.</param>
/// <param name="FriendDiscountPermille">
/// Wave 6: the friend's discount already taken off every <see cref="TradeGoodView.BuyPrice"/>, in thousandths (a friendly town's market;
/// 0 otherwise), so the window can tell why the prices are lower.
/// </param>
public sealed record CaravanView(int Id, byte Faction, string RaceId, int Source, int X, int Y, long TicksLeft, int Purse, int Gold,
    IReadOnlyList<TradeGoodView> Goods, IReadOnlyList<TradeSpecialistView> Specialists, TradePartnerKind Kind = TradePartnerKind.Caravan,
    TradeRefusal Closed = TradeRefusal.None, int FriendDiscountPermille = 0);

/// <summary>When the next caravan comes, or why none does (shown when there is no partner).</summary>
/// <param name="Coming">True when a caravan is on its way (<paramref name="Tick"/> is its arrival).</param>
/// <param name="Tick">Arrival tick of the coming caravan, or the tick of the next departure (not before now).</param>
/// <param name="Why">Why none would set out now (<see cref="CaravanRules.WhyNoCaravan"/>), or empty.</param>
public sealed record TradeOutlook(bool Coming, long Tick, string Why);

/// <summary>Builds <see cref="CaravanView"/> (M5 slices C2, C3): what the trade window shows. No state of its own.</summary>
public static class TradeView
{
    /// <summary>The partner (<see cref="TradePartners.Current"/>), or null when there is none (or no world).</summary>
    public static CaravanView? Build(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || TradePartners.Current(sim) is not { } caravan)
        {
            return null;
        }

        TradeBalanceDef trade = sim.Content.Trade;
        int discount = TradeRules.FriendDiscountPermille(sim, caravan);
        var goods = new List<TradeGoodView>(trade.Goods.Count);
        foreach (TradeGoodDef good in trade.Goods)
        {
            if (!sim.Content.TryGetId(good.Item, out DefId item))
            {
                continue;
            }

            // Wave 3 (К11): today's price of one lot at the market's stock, its factor and the town's cheap or wanted mark.
            bool offered = MarketMemory.Offered(sim, good, caravan.Level);
            bool carried = offered && caravan.Goods.Any(g => g.Item == item);
            int normal = MarketMemory.NormalStock(sim, good, caravan.Level);
            int stock = caravan.StockOf(item);
            int regional = MarketMemory.RegionalPermille(trade, caravan.Settlement, good.Item);
            int lotBuy = MarketMemory.BuyGold(FriendPerks.Discounted(MarketMemory.BuyMilli(trade, caravan.Settlement, good, normal, stock, good.Lot), discount));
            int lotSell = MarketMemory.SellGold(MarketMemory.SellMilli(trade, caravan.Settlement, good, normal, stock, good.Lot));
            goods.Add(new TradeGoodView(good.Item, lotBuy, good.Sell > 0 ? Math.Max(1, lotSell) : 0, carried, offered ? stock : 0, TradeRules.CountTradable(sim, item), good.Lot,
                MarketMemory.PricePermille(trade, caravan.Settlement, good, normal, stock), Math.Sign(regional - 1000),
                good.MinLevel <= caravan.Level && !offered, normal));
        }

        var specialists = new List<TradeSpecialistView>(caravan.Specialists.Count);
        foreach (DefId profession in caravan.Specialists)
        {
            string id = sim.Content.Get(profession).Id;
            specialists.Add(new TradeSpecialistView(id, trade.SpecialistOf(id) is { } def ? caravan.HirePrice(trade, def) : 0));
        }

        int size = world.Size;
        return new CaravanView(caravan.CaravanId, caravan.Faction, FactionIds.RaceOf(sim.Content, caravan.Faction).Id, caravan.Settlement, caravan.Tile % size,
            caravan.Tile / size, caravan.TicksLeft, caravan.Purse, TradeRules.GoldOf(sim), goods, specialists, caravan.Kind, caravan.Closed, discount);
    }

    /// <summary>The caravan outlook: the arrival of the one on its way, else the next departure and what stands in its way.</summary>
    public static TradeOutlook Outlook(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is { } world)
        {
            foreach (CaravanRecord caravan in world.Factions.Caravans)
            {
                if (caravan.State == CaravanState.Coming)
                {
                    return new TradeOutlook(true, Math.Max(sim.Tick, caravan.ArriveTick), string.Empty);
                }
            }
        }

        string why = CaravanRules.WhyNoCaravan(sim, out _);
        return new TradeOutlook(false, Math.Max(sim.Tick, CaravanRules.NextDepartureTick(sim)), why);
    }
}
