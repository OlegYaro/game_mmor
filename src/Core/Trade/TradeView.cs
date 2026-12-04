using Core.Content;
using Core.Factions;
using Core.Sim;

namespace Core.Trade;

/// <summary>One kind of goods as the trade window shows it (step 2 wave 2.4б, CUT-12: constant prices per ten items).</summary>
/// <param name="Item">Item id.</param>
/// <param name="BuyPrice">Gold the player pays for ten now (wave 6: less the friend's discount; wave 5a: the trader's talent).</param>
/// <param name="SellPrice">Gold the player gets for ten now (0: the caravan does not buy it).</param>
/// <param name="Owned">How many the player can sell (backpack and main storages; no outpost).</param>
/// <param name="NotYet">True when it is not offered before a later era of the player's settlement.</param>
public sealed record TradeGoodView(string Item, int BuyPrice, int SellPrice, int Owned, bool NotYet = false);

/// <summary>The standing caravan as the trade window and the console show it (read only).</summary>
/// <param name="Id">Caravan number.</param>
/// <param name="Faction">Its faction.</param>
/// <param name="RaceId">The faction's race id.</param>
/// <param name="Source">Settlement the caravan comes from (0: none).</param>
/// <param name="X">Column where it stands.</param>
/// <param name="Y">Row where it stands.</param>
/// <param name="TicksLeft">Ticks until the caravan leaves.</param>
/// <param name="Gold">Gold the player can spend.</param>
/// <param name="Goods">Every kind of goods of the trade data, in data order.</param>
/// <param name="FriendDiscountPermille">
/// Wave 6: the friend's discount already taken off every <see cref="TradeGoodView.BuyPrice"/>, in thousandths (a friendly faction's
/// caravan; 0 otherwise), so the window can tell why the prices are lower.
/// </param>
public sealed record CaravanView(int Id, byte Faction, string RaceId, int Source, int X, int Y, long TicksLeft, int Gold,
    IReadOnlyList<TradeGoodView> Goods, int FriendDiscountPermille = 0);

/// <summary>When the next caravan comes, or why none does (shown when there is no partner).</summary>
/// <param name="Coming">True when a caravan is on its way (<paramref name="Tick"/> is its arrival).</param>
/// <param name="Tick">Arrival tick of the coming caravan, or the tick of the next departure (not before now).</param>
/// <param name="Why">Why none would set out now (<see cref="CaravanRules.WhyNoCaravan"/>), or empty.</param>
public sealed record TradeOutlook(bool Coming, long Tick, string Why);

/// <summary>Builds <see cref="CaravanView"/> (M5 slice C2): what the trade window shows. No state of its own.</summary>
public static class TradeView
{
    /// <summary>The standing caravan (<see cref="TradeRules.Partner"/>), or null when there is none (or no world).</summary>
    public static CaravanView? Build(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || TradeRules.Partner(sim) is not { } caravan)
        {
            return null;
        }

        TradeBalanceDef trade = sim.Content.Trade;
        var goods = new List<TradeGoodView>(trade.Goods.Count);
        foreach (TradeGoodDef good in trade.Goods)
        {
            if (!sim.Content.TryGetId(good.Item, out DefId item))
            {
                continue;
            }

            goods.Add(new TradeGoodView(good.Item, TradeRules.BuyPrice(sim, caravan, good, TradeBalanceDef.PriceCount),
                good.Sell > 0 ? TradeRules.SellPrice(sim, good, TradeBalanceDef.PriceCount) : 0, TradeRules.CountTradable(sim, item),
                !TradeRules.Offered(sim, good)));
        }

        int size = world.Size;
        return new CaravanView(caravan.Id, caravan.Faction, FactionIds.RaceOf(sim.Content, caravan.Faction).Id, caravan.Source, caravan.Tile % size,
            caravan.Tile / size, Math.Max(0, caravan.LeaveTick - sim.Tick), TradeRules.GoldOf(sim), goods, TradeRules.FriendDiscountPermille(sim, caravan));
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
