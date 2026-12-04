using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// Caravans and trade (M5 slice C2, FR-ECO-07, FR-EXP-06), <c>data/balance/trade.json</c>: how often a caravan of a
/// trading race sets out for the player's center, how long it travels and stands there, what it sells and buys at which gold
/// prices and how much a deal moves the relation. Gold is the tax item (<see cref="Economy.FoodSupply.TaxItem"/>). Exactly one
/// definition; all numbers are provisional (proposals of the slice plan). Step 2 wave 2.4б (CUT-13): no specialists for hire
/// and no poaching; the blacksmith and the healer learn in their building (<see cref="Residents.Masters"/>).
/// </summary>
/// <param name="Id">Definition id (not <c>trade</c>: that is the relation reason's id).</param>
/// <param name="Provisional">True while the numbers are placeholders.</param>
/// <param name="Races">Races whose settlements send caravans (race ids; empty: no caravans come).</param>
/// <param name="MinRelation">A race sends caravans only while the player's relation with it is at least this.</param>
/// <param name="FirstCaravanDay">Game day the first caravan sets out.</param>
/// <param name="IntervalMinDays">Least days between two caravans setting out.</param>
/// <param name="IntervalMaxDays">Most days between two caravans setting out (uniform in ticks from the events stream).</param>
/// <param name="RetryTicks">When no caravan can set out (no center, alarm, raid, no source), the next try is this many ticks later.</param>
/// <param name="TravelTicksPerTile">Travel time per tile of straight distance from the source settlement to the center.</param>
/// <param name="StandTicks">How long a caravan stands at the storage before it leaves.</param>
/// <param name="TradeReason">Relation reason of a deal (<c>data/balance/relations.json</c>).</param>
/// <param name="BonusesPerDay">Most deals per game day that move the relation.</param>
/// <param name="MinBonusGold">A deal moves the relation only when it is worth at least this much gold.</param>
/// <param name="Levels">Purse and stock by the source settlement's level (index = level; higher levels use the last entry).</param>
/// <param name="Goods">What caravans sell and buy, with prices.</param>
/// <param name="MarketBuilding">Building of a human settlement's layout where the hero trades with the town (M5 slice C3); omitted: no town trades.</param>
/// <param name="MarketRadiusTiles">The hero trades with a town on the map while it stands within this many tiles (Chebyshev) of its market's footprint.</param>
/// <param name="Market">How a town's market remembers deals and prices move (wave 3, К11, V2 = A); omitted: fixed prices, full stock every day.</param>
public sealed record TradeBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    bool Provisional,
    [property: Description("Races whose settlements send caravans (race ids, provisional: the humans; empty: no caravans).")]
    IReadOnlyList<string> Races,
    [property: Range(FactionBalanceDef.RelationMin, FactionBalanceDef.RelationMax)]
    [property: Description("A race sends caravans only while the player's relation with it is at least this (provisional: neutral or better).")]
    int MinRelation,
    [property: Range(0, 1000)] [property: Description("Game day the first caravan sets out (provisional).")] int FirstCaravanDay,
    [property: Range(1, 1000)] [property: Description("Least days between two caravans (provisional).")] int IntervalMinDays,
    [property: Range(1, 1000)] [property: Description("Most days between two caravans (provisional).")] int IntervalMaxDays,
    [property: Range(1, 1000000)] [property: Description("Ticks until the next try when no caravan could set out (provisional).")] int RetryTicks,
    [property: Range(1, 1000)] [property: Description("Travel ticks per tile of straight distance (provisional).")] int TravelTicksPerTile,
    [property: Range(1, 1000000)] [property: Description("Ticks a caravan stands at the storage (provisional: one game day).")] int StandTicks,
    [property: RegularExpression(ContentId.Pattern)] string TradeReason,
    [property: Range(0, 100)] [property: Description("Most deals per game day that move the relation (provisional).")] int BonusesPerDay,
    [property: Range(0, 100000)] [property: Description("Least gold a deal must be worth to move the relation (provisional).")] int MinBonusGold,
    IReadOnlyList<TradeLevelDef> Levels,
    IReadOnlyList<TradeGoodDef> Goods,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Building of a human settlement's layout where the hero trades with the town (M5 slice C3); omitted: no town trades.")]
    string? MarketBuilding = null,
    [property: Range(1, 32)] [property: Description("The hero trades with a town while within this many tiles of its market (Chebyshev, provisional).")]
    int MarketRadiusTiles = 4,
    [property: Description("Wave 3 (К11, V2 = A): the market's memory (stock and purse come back a share a day), the price's move with each lot and the towns' cheap and wanted goods. Omitted: fixed prices, full stock every day.")]
    MarketDef? Market = null) : IContentDef
{
    /// <summary>The level entry of a source settlement at level <paramref name="level"/> (0-based): the last entry beyond the list.</summary>
    public TradeLevelDef LevelAt(int level) => Levels[Math.Clamp(level, 0, Levels.Count - 1)];

    /// <summary>The goods entry of <paramref name="item"/> (item id), or null when caravans do not trade it.</summary>
    public TradeGoodDef? GoodOf(string item)
    {
        foreach (TradeGoodDef good in Goods)
        {
            if (string.Equals(good.Item, item, StringComparison.Ordinal))
            {
                return good;
            }
        }

        return null;
    }

    /// <summary>Checks the intervals, the levels, the prices and that nothing is listed twice.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (IntervalMaxDays < IntervalMinDays)
        {
            yield return ("intervalMaxDays", "intervalMaxDays must not be below intervalMinDays.");
        }

        for (int i = 0; i < Races.Count; i++)
        {
            if (Races.Take(i).Contains(Races[i], StringComparer.Ordinal))
            {
                yield return ($"races[{i}]", $"Race '{Races[i]}' is listed twice.");
            }
        }

        if (Levels.Count == 0)
        {
            yield return ("levels", "At least one level entry is required.");
        }

        for (int i = 0; i < Goods.Count; i++)
        {
            TradeGoodDef good = Goods[i];
            if (Goods.Take(i).Any(g => string.Equals(g.Item, good.Item, StringComparison.Ordinal)))
            {
                yield return ($"goods[{i}].item", $"Item '{good.Item}' is listed twice.");
            }

            if (good.Sell > good.Buy)
            {
                yield return ($"goods[{i}].sell", $"'{good.Item}' would be sold dearer than bought: sell must not be above buy.");
            }

            // Wave 3 (К11): no deal round the markets pays: the dearest sale stays below the cheapest purchase.
            else if (Market is { } market && (long)good.Sell * market.MaxPricePermille >= (long)good.Buy * market.MinPricePermille)
            {
                yield return ($"goods[{i}].sell", $"'{good.Item}': sell × maxPricePermille must stay below buy × minPricePermille, or buying cheap and selling dear pays.");
            }

            if (good.MinLevel >= Math.Max(1, Levels.Count) && Levels.Count > 0)
            {
                yield return ($"goods[{i}].minLevel", $"'{good.Item}' needs level {good.MinLevel}, but there are only {Levels.Count} level entries.");
            }
        }

        if (Market is { } m)
        {
            if (m.MinPricePermille > 1000 || m.MaxPricePermille < 1000)
            {
                yield return ("market", "minPricePermille must be at most 1000 and maxPricePermille at least 1000.");
            }

            if (m.CheapGoods.Intersect(m.WantedGoods, StringComparer.Ordinal).Any())
            {
                yield return ("market.wantedGoods", "A good cannot be cheap and wanted: give the two lists different goods.");
            }
        }
    }
}

/// <summary>What a caravan from a settlement of one level carries.</summary>
/// <param name="Purse">Gold the caravan has to buy the player's goods with.</param>
/// <param name="StockPermille">The goods' stock is multiplied by this, in thousandths.</param>
public sealed record TradeLevelDef(
    [property: Range(0, 1000000)] [property: Description("Gold the caravan has to buy the player's goods with (provisional).")] int Purse,
    [property: Range(0, 100000)] [property: Description("Stock multiplier in thousandths (provisional).")] int StockPermille) : IContentSection;

/// <summary>
/// One kind of goods: the player buys at <paramref name="Buy"/> and sells at <paramref name="Sell"/> gold per
/// <paramref name="Lot"/> items at the normal price (wave 3: prices come from the work an item takes, buying ×2–3 and selling
/// ×0.3–0.4 of it, <c>tools/analysis/economy_calc.py</c>; the market moves them, <see cref="MarketDef"/>).
/// </summary>
/// <param name="Item">Item definition id (not the currency).</param>
/// <param name="Buy">Gold the player pays for a lot.</param>
/// <param name="Sell">Gold the player gets for a lot (0: the caravan does not buy it).</param>
/// <param name="Stock">How many a caravan of the first level carries (times the level's stock multiplier).</param>
/// <param name="MinLevel">Least source settlement level (0-based) whose caravans carry it; they buy it at any level.</param>
/// <param name="Lot">Items the prices are for (bulk goods are priced per ten); the market moves the price per lot.</param>
/// <param name="MinEra">Least era of the player's settlement in which it is offered (wave 3: no swords and bows before the town); omitted: any.</param>
public sealed record TradeGoodDef(
    [property: RegularExpression(ContentId.Pattern)] string Item,
    [property: Range(1, 100000)] [property: Description("Gold the player pays for a lot (provisional).")] int Buy,
    [property: Range(0, 100000)] [property: Description("Gold the player gets for a lot; 0 when caravans do not buy it (provisional).")] int Sell,
    [property: Range(0, 100000)] [property: Description("Stock of a first-level caravan (provisional).")] int Stock,
    [property: Range(0, 16)] [property: Description("Least source level (0-based) whose caravans carry it (provisional).")] int MinLevel,
    [property: Range(1, 1000)] [property: Description("Items the prices are for (wave 3: bulk goods per ten). Default 1.")] int Lot = 1,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Least era of the player's settlement in which it is offered for sale (wave 3); it is bought from the player in any era. Omitted: any era.")]
    string? MinEra = null) : IContentSection;

/// <summary>
/// The memory of a town's market (wave 3, К11, V2 = A, ECO-009, SIM-019; <see cref="Trade.MarketMemory"/>). A town and the
/// caravans it sends share one stock and purse: what the player buys is gone and what the player sells stays there; both
/// come back to the normal amount by <paramref name="RestorePermillePerDay"/> of the normal a day (not at once). The price
/// of an item moves with its stock: each lot below the normal makes it <paramref name="StepPermille"/> dearer, each lot above
/// it that much cheaper, times the town's cheap or wanted factor, held within <paramref name="MinPricePermille"/> and
/// <paramref name="MaxPricePermille"/>.
/// </summary>
/// <param name="RestorePermillePerDay">Share of the normal stock and purse that comes back a day.</param>
/// <param name="StepPermille">Price change per lot away from the normal stock, in thousandths.</param>
/// <param name="MinPricePermille">Lowest price, in thousandths of the normal.</param>
/// <param name="MaxPricePermille">Highest price, in thousandths of the normal.</param>
/// <param name="CheapPermille">Price factor of a town's cheap goods.</param>
/// <param name="WantedPermille">Price factor of a town's wanted goods.</param>
/// <param name="CheapGoods">Goods a town may have cheap; each town picks <paramref name="CheapCount"/> by its number.</param>
/// <param name="WantedGoods">Goods a town may want; each town picks <paramref name="WantedCount"/> by its number.</param>
/// <param name="CheapCount">Cheap goods per town.</param>
/// <param name="WantedCount">Wanted goods per town.</param>
public sealed record MarketDef(
    [property: Range(1, 1000)] [property: Description("Share of the normal stock and purse that comes back a day, in thousandths (К11: 250).")] int RestorePermillePerDay,
    [property: Range(0, 1000)] [property: Description("Price change per lot away from the normal stock, in thousandths (К11: 100).")] int StepPermille,
    [property: Range(1, 1000)] [property: Description("Lowest price in thousandths of the normal (К11: 500).")] int MinPricePermille,
    [property: Range(1000, 100000)] [property: Description("Highest price in thousandths of the normal (К11: 2000).")] int MaxPricePermille,
    [property: Range(1, 1000)] [property: Description("Price factor of a town's cheap goods, in thousandths (provisional).")] int CheapPermille,
    [property: Range(1000, 10000)] [property: Description("Price factor of a town's wanted goods, in thousandths (provisional).")] int WantedPermille,
    [property: Description("Goods a town may have cheap (each town picks cheapCount of them by its number).")] IReadOnlyList<string> CheapGoods,
    [property: Description("Goods a town may want (each town picks wantedCount of them by its number).")] IReadOnlyList<string> WantedGoods,
    [property: Range(0, 8)] [property: Description("Cheap goods per town.")] int CheapCount = 1,
    [property: Range(0, 8)] [property: Description("Wanted goods per town.")] int WantedCount = 1) : IContentSection;

/// <summary>File envelope for <c>data/balance/trade.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record TradeBalanceFile(
    IReadOnlyList<TradeBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
