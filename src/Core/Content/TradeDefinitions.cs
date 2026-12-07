using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// Caravans and trade (M5 slice C2, FR-ECO-07, FR-EXP-06), <c>data/balance/trade.json</c>: how often a caravan of a
/// trading race sets out for the player's center, how long it travels and stands there, what it sells and buys at which gold
/// prices and how much a deal moves the relation. Gold is the tax item (<see cref="Economy.FoodSupply.TaxItem"/>). Exactly one
/// definition; all numbers are provisional (proposals of the slice plan). Step 2 wave 2.4б (CUT-13): no specialists for hire
/// and no poaching; the blacksmith and the healer learn in their building (<see cref="Residents.Masters"/>). Step 2 wave 2.4б
/// (CUT-12): only the caravan trades, at constant prices per ten items, without a purse, a stock, a market memory or a town market.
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
/// <param name="Goods">What caravans sell and buy, with prices.</param>
/// <param name="StandBuilding">
/// Step 3a (A1-19): the caravan stands by the player's finished building of this type nearest to the center (the market) instead of the
/// storage (<see cref="Trade.CaravanRules.StandTile"/>); the trade itself is the same. Null: the storage only.
/// </param>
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
    IReadOnlyList<TradeGoodDef> Goods,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Step 3a (A1-19): the caravan stands by the player's finished building of this type nearest to the center (the market) instead of the storage; the trade is the same. Omitted: the storage only.")]
    string? StandBuilding = null) : IContentDef
{
    /// <summary>Items every price is for (step 2 wave 2.4б, CUT-12: all goods are priced per ten).</summary>
    public const int PriceCount = 10;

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

    /// <summary>Checks the intervals, the prices and that nothing is listed twice.</summary>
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
        }
    }
}

/// <summary>
/// One kind of goods at a constant price (step 2 wave 2.4б, CUT-12): the player buys at <paramref name="Buy"/> and sells at
/// <paramref name="Sell"/> gold per ten items (<see cref="TradeBalanceDef.PriceCount"/>; the prices come from the work an item
/// takes, buying ×2–3 and selling ×0.3–0.4 of it, <c>tools/analysis/economy_calc.py</c>).
/// </summary>
/// <param name="Item">Item definition id (not the currency).</param>
/// <param name="Buy">Gold the player pays for ten.</param>
/// <param name="Sell">Gold the player gets for ten (0: the caravan does not buy it).</param>
/// <param name="MinEra">Least era of the player's settlement in which it is offered (wave 3: no swords and bows before the town); omitted: any.</param>
public sealed record TradeGoodDef(
    [property: RegularExpression(ContentId.Pattern)] string Item,
    [property: Range(1, 100000)] [property: Description("Gold the player pays for ten (provisional).")] int Buy,
    [property: Range(0, 100000)] [property: Description("Gold the player gets for ten; 0 when caravans do not buy it (provisional).")] int Sell,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Least era of the player's settlement in which it is offered for sale (wave 3); it is bought from the player in any era. Omitted: any era.")]
    string? MinEra = null) : IContentSection;

/// <summary>File envelope for <c>data/balance/trade.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record TradeBalanceFile(
    IReadOnlyList<TradeBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
