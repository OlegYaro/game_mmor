using Core.Buildings;
using Core.Content;
using Core.Factions;
using Core.Sim;

namespace Core.Trade;

/// <summary>One kind of goods as the trade window shows it.</summary>
/// <param name="Item">Item id.</param>
/// <param name="BuyPrice">Gold the player pays for one.</param>
/// <param name="SellPrice">Gold the player gets for one (0: the caravan does not buy it).</param>
/// <param name="Carried">True when the caravan carries it (it may be sold out).</param>
/// <param name="Stock">How many the caravan has for sale (0 when it carries none).</param>
/// <param name="Owned">How many the player has (backpack and storages).</param>
public sealed record TradeGoodView(string Item, int BuyPrice, int SellPrice, bool Carried, int Stock, int Owned);

/// <summary>A specialist the caravan brings, as the trade window shows it.</summary>
/// <param name="Profession">Profession id.</param>
/// <param name="Price">Gold the hire costs (with the caravan's markup).</param>
public sealed record TradeSpecialistView(string Profession, int Price);

/// <summary>The standing caravan as the trade window and the console show it (read only).</summary>
/// <param name="Id">Caravan number.</param>
/// <param name="Faction">Its faction.</param>
/// <param name="RaceId">The faction's race id.</param>
/// <param name="Source">Settlement it comes from (0: none).</param>
/// <param name="X">Column where it stands.</param>
/// <param name="Y">Row where it stands.</param>
/// <param name="TicksLeft">Ticks until it leaves.</param>
/// <param name="Purse">Gold it has left to buy with.</param>
/// <param name="Gold">Gold the player can spend.</param>
/// <param name="Goods">Every kind of goods of the trade data, in data order.</param>
/// <param name="Specialists">Its specialists, in order.</param>
public sealed record CaravanView(int Id, byte Faction, string RaceId, int Source, int X, int Y, long TicksLeft, int Purse, int Gold,
    IReadOnlyList<TradeGoodView> Goods, IReadOnlyList<TradeSpecialistView> Specialists);

/// <summary>Builds <see cref="CaravanView"/> (M5 slice C2): what the trade window shows. No state of its own.</summary>
public static class TradeView
{
    /// <summary>The standing caravan, or null when none stands at the storage (or there is no world).</summary>
    public static CaravanView? Build(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || CaravanRules.Standing(world) is not { } caravan)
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

            bool carried = caravan.Goods.Any(g => g.Item == item);
            goods.Add(new TradeGoodView(good.Item, good.Buy, good.Sell, carried, caravan.StockOf(item), Construction.CountAvailable(sim, item)));
        }

        var specialists = new List<TradeSpecialistView>(caravan.Specialists.Count);
        foreach (DefId profession in caravan.Specialists)
        {
            string id = sim.Content.Get(profession).Id;
            specialists.Add(new TradeSpecialistView(id, trade.SpecialistOf(id) is { } def ? trade.HirePrice(def) : 0));
        }

        int size = world.Size;
        return new CaravanView(caravan.Id, caravan.Faction, FactionIds.RaceOf(sim.Content, caravan.Faction).Id, caravan.Source, caravan.Tile % size,
            caravan.Tile / size, Math.Max(0, caravan.LeaveTick - sim.Tick), caravan.Purse, TradeRules.GoldOf(sim), goods, specialists);
    }
}
