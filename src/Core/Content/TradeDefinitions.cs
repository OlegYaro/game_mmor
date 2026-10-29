using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// Caravans and trade (M5 slice C2, FR-ECO-07, FR-EXP-06, FR-NPC-14), <c>data/balance/trade.json</c>: how often a caravan of a
/// trading race sets out for the player's center, how long it travels and stands there, what it sells and buys at which gold
/// prices, how many specialists it brings for hire and how much a deal moves the relation. Gold is the tax item
/// (<see cref="Economy.FoodSupply.TaxItem"/>). Exactly one definition; all numbers are provisional (proposals of
/// <c>docs/research/specialists-poaching.md</c> and of the slice plan).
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
/// <param name="SpecialistMarkupPercent">A specialist costs its price plus this share at a caravan.</param>
/// <param name="TradeReason">Relation reason of a deal (<c>data/balance/relations.json</c>).</param>
/// <param name="BonusesPerDay">Most deals per game day that move the relation.</param>
/// <param name="MinBonusGold">A deal moves the relation only when it is worth at least this much gold.</param>
/// <param name="Levels">Purse, stock and specialists by the source settlement's level (index = level; higher levels use the last entry).</param>
/// <param name="Goods">What caravans sell and buy, with prices.</param>
/// <param name="Specialists">The specialists a caravan may bring, with their price before the markup.</param>
/// <param name="MarketBuilding">Building of a human settlement's layout where the hero trades with the town (M5 slice C3); omitted: no town trades.</param>
/// <param name="MarketRadiusTiles">The hero trades with a town on the map while it stands within this many tiles (Chebyshev) of its market's footprint.</param>
/// <param name="TownSpecialistMarkupPercent">A specialist costs its price plus this share at a town's market (a caravan adds <paramref name="SpecialistMarkupPercent"/>).</param>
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
    [property: Range(0, 1000)] [property: Description("Markup of a specialist at a caravan in percent (provisional: 20).")] int SpecialistMarkupPercent,
    [property: RegularExpression(ContentId.Pattern)] string TradeReason,
    [property: Range(0, 100)] [property: Description("Most deals per game day that move the relation (provisional).")] int BonusesPerDay,
    [property: Range(0, 100000)] [property: Description("Least gold a deal must be worth to move the relation (provisional).")] int MinBonusGold,
    IReadOnlyList<TradeLevelDef> Levels,
    IReadOnlyList<TradeGoodDef> Goods,
    IReadOnlyList<TradeSpecialistDef> Specialists,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Building of a human settlement's layout where the hero trades with the town (M5 slice C3); omitted: no town trades.")]
    string? MarketBuilding = null,
    [property: Range(1, 32)] [property: Description("The hero trades with a town while within this many tiles of its market (Chebyshev, provisional).")]
    int MarketRadiusTiles = 4,
    [property: Range(0, 1000)] [property: Description("Markup of a specialist at a town's market in percent (provisional: none).")]
    int TownSpecialistMarkupPercent = 0) : IContentDef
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

    /// <summary>The specialist entry of <paramref name="profession"/>, or null.</summary>
    public TradeSpecialistDef? SpecialistOf(string profession)
    {
        foreach (TradeSpecialistDef specialist in Specialists)
        {
            if (string.Equals(specialist.Profession, profession, StringComparison.Ordinal))
            {
                return specialist;
            }
        }

        return null;
    }

    /// <summary>What hiring <paramref name="specialist"/> at a caravan costs: its price plus the markup, rounded down.</summary>
    public int HirePrice(TradeSpecialistDef specialist)
    {
        ArgumentNullException.ThrowIfNull(specialist);
        return (int)((long)specialist.Price * (100 + SpecialistMarkupPercent) / 100);
    }

    /// <summary>What hiring <paramref name="specialist"/> at a town's market costs: its price plus the town's markup, rounded down.</summary>
    public int TownHirePrice(TradeSpecialistDef specialist)
    {
        ArgumentNullException.ThrowIfNull(specialist);
        return (int)((long)specialist.Price * (100 + TownSpecialistMarkupPercent) / 100);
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

            if (good.MinLevel >= Math.Max(1, Levels.Count) && Levels.Count > 0)
            {
                yield return ($"goods[{i}].minLevel", $"'{good.Item}' needs level {good.MinLevel}, but there are only {Levels.Count} level entries.");
            }
        }

        for (int i = 0; i < Specialists.Count; i++)
        {
            if (Specialists.Take(i).Any(s => string.Equals(s.Profession, Specialists[i].Profession, StringComparison.Ordinal)))
            {
                yield return ($"specialists[{i}].profession", $"Profession '{Specialists[i].Profession}' is listed twice.");
            }
        }

        if (Specialists.Count == 0 && Levels.Any(l => l.MaxSpecialists > 0))
        {
            yield return ("specialists", "A level brings specialists, but no specialist is listed.");
        }
    }
}

/// <summary>What a caravan from a settlement of one level carries.</summary>
/// <param name="Purse">Gold the caravan has to buy the player's goods with.</param>
/// <param name="StockPermille">The goods' stock is multiplied by this, in thousandths.</param>
/// <param name="MaxSpecialists">Most specialists it brings (uniform from 0 to this, events stream).</param>
public sealed record TradeLevelDef(
    [property: Range(0, 1000000)] [property: Description("Gold the caravan has to buy the player's goods with (provisional).")] int Purse,
    [property: Range(0, 100000)] [property: Description("Stock multiplier in thousandths (provisional).")] int StockPermille,
    [property: Range(0, 8)] [property: Description("Most specialists the caravan brings: 0 to this, uniform (provisional: 0-2).")] int MaxSpecialists) : IContentSection;

/// <summary>One kind of goods: the player buys at <paramref name="Buy"/> and sells at <paramref name="Sell"/> gold apiece.</summary>
/// <param name="Item">Item definition id (not the currency).</param>
/// <param name="Buy">Gold the player pays for one.</param>
/// <param name="Sell">Gold the player gets for one (0: the caravan does not buy it).</param>
/// <param name="Stock">How many a caravan of the first level carries (times the level's stock multiplier).</param>
/// <param name="MinLevel">Least source settlement level (0-based) whose caravans carry it; they buy it at any level.</param>
public sealed record TradeGoodDef(
    [property: RegularExpression(ContentId.Pattern)] string Item,
    [property: Range(1, 100000)] [property: Description("Gold the player pays for one (provisional).")] int Buy,
    [property: Range(0, 100000)] [property: Description("Gold the player gets for one; 0 when caravans do not buy it (provisional).")] int Sell,
    [property: Range(0, 100000)] [property: Description("Stock of a first-level caravan (provisional).")] int Stock,
    [property: Range(0, 16)] [property: Description("Least source level (0-based) whose caravans carry it (provisional).")] int MinLevel) : IContentSection;

/// <summary>A specialist a caravan may bring.</summary>
/// <param name="Profession">Profession id (a profession of kind <c>specialist</c>).</param>
/// <param name="Price">Price before the caravan's markup.</param>
public sealed record TradeSpecialistDef(
    [property: RegularExpression(ContentId.Pattern)] string Profession,
    [property: Range(1, 1000000)] [property: Description("Price before the markup (research: healer 150, blacksmith 200, armorer 250; provisional).")] int Price) : IContentSection;

/// <summary>File envelope for <c>data/balance/trade.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record TradeBalanceFile(
    IReadOnlyList<TradeBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
