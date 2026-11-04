using Core.Buildings;
using Core.Content;
using Core.Factions;
using Core.Sim;

namespace Core.Trade;

/// <summary>
/// A town's market with a memory (wave 3, К11, V2 = A, ECO-009, ECO-011, SIM-019; <see cref="MarketDef"/>). One stock and
/// purse per town, in its <see cref="MarketRecord"/> (format v23 unchanged: the record's day is now the day of its last
/// deal, and the numbers between that day and today follow from it). The caravans a town sends sell and buy from the same
/// stock and purse (<see cref="TradePartners"/>).
/// </summary>
/// <remarks>
/// <para><b>Normal.</b> A good is offered at a source of level L while its <see cref="TradeGoodDef.MinLevel"/> ≤ L and the
/// player's era reaches its <see cref="TradeGoodDef.MinEra"/>; its normal stock is then <c>stock × the level's stock
/// permille</c>, else 0. The normal purse is the level's.</para>
/// <para><b>Memory.</b> What the player buys leaves the stock, what the player sells joins it (and leaves the purse); a
/// purchase pays into the purse. Each new day the stock of every good and the purse move back to the normal by
/// <see cref="MarketDef.RestorePermillePerDay"/> of it (of the good's first-level stock when larger, so a surplus of a good
/// with no normal stock wears off too), rounded up. Goods with no normal and no surplus leave the record.</para>
/// <para><b>Price.</b> Of each unit, by the stock before it moves: the data's price per lot × (1000 + step × (normal −
/// stock) / lot) / 1000 × the town's cheap or wanted factor, held within the bounds. A deal adds up its units in thousandths
/// of gold; a purchase is rounded up, a sale down. Without <see cref="TradeBalanceDef.Market"/> the price is the data's.</para>
/// <para><b>Cheap and wanted.</b> Town n has the <see cref="MarketDef.CheapCount"/> goods of <see cref="MarketDef.CheapGoods"/>
/// from index <c>n mod count</c> on (wrapping), and the wanted ones of <see cref="MarketDef.WantedGoods"/> from
/// <c>(n × 7 + 3) mod count</c>; a caravan has its source town's. No random numbers.</para>
/// </remarks>
public static class MarketMemory
{
    private const int Permille = 1000;

    /// <summary>True when <paramref name="good"/> is offered for sale at a source of <paramref name="level"/> now (see the class remarks).</summary>
    public static bool Offered(Simulation sim, TradeGoodDef good, int level)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(good);
        if (good.MinLevel > level)
        {
            return false;
        }

        return good.MinEra is not { } era || !sim.Content.TryGet(era, out EraDef min) || Construction.CurrentEra(sim).Order >= min.Order;
    }

    /// <summary>The normal stock of <paramref name="good"/> at a source of <paramref name="level"/> (0 when not offered).</summary>
    public static int NormalStock(Simulation sim, TradeGoodDef good, int level)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(good);
        return Offered(sim, good, level) ? (int)((long)good.Stock * sim.Content.Trade.LevelAt(level).StockPermille / Permille) : 0;
    }

    /// <summary>The stock and purse of a fresh market of <paramref name="level"/>: every offered good at its normal stock.</summary>
    public static (int Purse, IReadOnlyList<CaravanGoods> Goods) Normal(Simulation sim, int level)
    {
        ArgumentNullException.ThrowIfNull(sim);
        TradeBalanceDef trade = sim.Content.Trade;
        var goods = new List<CaravanGoods>(trade.Goods.Count);
        foreach (TradeGoodDef good in trade.Goods)
        {
            if (Offered(sim, good, level) && sim.Content.TryGetId(good.Item, out DefId item))
            {
                goods.Add(new CaravanGoods(item, NormalStock(sim, good, level)));
            }
        }

        return (trade.LevelAt(level).Purse, goods);
    }

    /// <summary>
    /// <paramref name="goods"/> and <paramref name="purse"/> of a market of <paramref name="level"/> remembered from
    /// <paramref name="days"/> days ago, moved back towards the normal (see the class remarks). Goods in the order of the trade data.
    /// </summary>
    public static (int Purse, IReadOnlyList<CaravanGoods> Goods) Restore(Simulation sim, int level, int purse, IReadOnlyList<CaravanGoods> goods, long days)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(goods);
        TradeBalanceDef trade = sim.Content.Trade;
        int restore = trade.Market?.RestorePermillePerDay ?? Permille;
        long span = Math.Max(0, days);
        var restored = new List<CaravanGoods>(trade.Goods.Count);
        foreach (TradeGoodDef good in trade.Goods)
        {
            if (!sim.Content.TryGetId(good.Item, out DefId item))
            {
                continue;
            }

            int normal = NormalStock(sim, good, level);
            int now = normal;
            bool remembered = false;
            foreach (CaravanGoods g in goods)
            {
                if (g.Item == item)
                {
                    now = g.Count;
                    remembered = true;
                    break;
                }
            }

            if (remembered && span > 0)
            {
                long step = ((long)Math.Max(normal, good.Stock) * restore + Permille - 1) / Permille;
                now = (int)Toward(now, normal, Math.Max(1, step) * span);
            }

            if (normal > 0 || now > 0)
            {
                restored.Add(new CaravanGoods(item, now));
            }
        }

        int normalPurse = trade.LevelAt(level).Purse;
        long purseStep = ((long)normalPurse * restore + Permille - 1) / Permille;
        int newPurse = span == 0 ? purse : (int)Toward(purse, normalPurse, Math.Max(1, purseStep) * span);
        return (newPurse, restored);
    }

    /// <summary>
    /// The town's cheap or wanted factor of <paramref name="item"/>, in thousandths (1000 for other goods, a caravan without a
    /// source, or without market data).
    /// </summary>
    public static int RegionalPermille(TradeBalanceDef trade, int settlement, string item)
    {
        ArgumentNullException.ThrowIfNull(trade);
        if (trade.Market is not { } market || settlement <= 0 || item is null)
        {
            return Permille;
        }

        if (Picks(market.CheapGoods, market.CheapCount, settlement).Contains(item, StringComparer.Ordinal))
        {
            return market.CheapPermille;
        }

        return Picks(market.WantedGoods, market.WantedCount, (settlement * 7) + 3).Contains(item, StringComparer.Ordinal) ? market.WantedPermille : Permille;
    }

    /// <summary>The cheap goods of town <paramref name="settlement"/> (see the class remarks).</summary>
    public static IReadOnlyList<string> CheapOf(TradeBalanceDef trade, int settlement)
    {
        ArgumentNullException.ThrowIfNull(trade);
        return trade.Market is { } market && settlement > 0 ? Picks(market.CheapGoods, market.CheapCount, settlement) : [];
    }

    /// <summary>The wanted goods of town <paramref name="settlement"/> (see the class remarks).</summary>
    public static IReadOnlyList<string> WantedOf(TradeBalanceDef trade, int settlement)
    {
        ArgumentNullException.ThrowIfNull(trade);
        return trade.Market is { } market && settlement > 0 ? Picks(market.WantedGoods, market.WantedCount, (settlement * 7) + 3) : [];
    }

    /// <summary>
    /// The price factor of <paramref name="good"/> at <paramref name="stock"/> against <paramref name="normal"/> in town
    /// <paramref name="settlement"/>, in thousandths (see the class remarks).
    /// </summary>
    public static int PricePermille(TradeBalanceDef trade, int settlement, TradeGoodDef good, int normal, int stock)
    {
        ArgumentNullException.ThrowIfNull(trade);
        ArgumentNullException.ThrowIfNull(good);
        if (trade.Market is not { } market)
        {
            return Permille;
        }

        long saturation = Permille + ((long)market.StepPermille * (normal - stock) / good.Lot);
        long factor = saturation * RegionalPermille(trade, settlement, good.Item) / Permille;
        return (int)Math.Clamp(factor, market.MinPricePermille, market.MaxPricePermille);
    }

    /// <summary>Gold, in thousandths, of buying <paramref name="count"/> of <paramref name="good"/> at <paramref name="stock"/>.</summary>
    public static long BuyMilli(TradeBalanceDef trade, int settlement, TradeGoodDef good, int normal, int stock, int count)
    {
        ArgumentNullException.ThrowIfNull(good);
        long total = 0;
        int ceiling = trade.Market?.MaxPricePermille ?? int.MaxValue;
        for (int i = 0; i < count; i++)
        {
            int price = PricePermille(trade, settlement, good, normal, stock - i);
            long unit = (long)good.Buy * price / good.Lot;
            if (price >= ceiling)
            {
                // The price only rises as the stock falls: at the ceiling every further unit costs the same.
                return total + (unit * (count - i));
            }

            total += unit;
        }

        return total;
    }

    /// <summary>Gold, in thousandths, of selling <paramref name="count"/> of <paramref name="good"/> at <paramref name="stock"/>.</summary>
    public static long SellMilli(TradeBalanceDef trade, int settlement, TradeGoodDef good, int normal, int stock, int count)
    {
        ArgumentNullException.ThrowIfNull(good);
        long total = 0;
        int floor = trade.Market?.MinPricePermille ?? 0;
        for (int i = 0; i < count; i++)
        {
            int price = PricePermille(trade, settlement, good, normal, stock + i);
            long unit = (long)good.Sell * price / good.Lot;
            if (price <= floor)
            {
                // The price only falls as the stock grows: at the floor every further unit brings the same.
                return total + (unit * (count - i));
            }

            total += unit;
        }

        return total;
    }

    /// <summary>Whole gold of a purchase worth <paramref name="milli"/> thousandths (rounded up).</summary>
    public static int BuyGold(long milli) => (int)Math.Min(int.MaxValue, (milli + Permille - 1) / Permille);

    /// <summary>Whole gold of a sale worth <paramref name="milli"/> thousandths (rounded down).</summary>
    public static int SellGold(long milli) => (int)Math.Min(int.MaxValue, milli / Permille);

    // `count` names of `pool` from index `start mod pool.Count` on, wrapping, without repeats.
    private static string[] Picks(IReadOnlyList<string> pool, int count, int start)
    {
        if (pool.Count == 0 || count <= 0)
        {
            return [];
        }

        int n = Math.Min(count, pool.Count);
        var picked = new string[n];
        int from = ((start % pool.Count) + pool.Count) % pool.Count;
        for (int i = 0; i < n; i++)
        {
            picked[i] = pool[(from + i) % pool.Count];
        }

        return picked;
    }

    // `value` moved towards `target` by at most `step`.
    private static long Toward(long value, long target, long step) =>
        value < target ? Math.Min(target, value + step) : Math.Max(target, value - step);
}
