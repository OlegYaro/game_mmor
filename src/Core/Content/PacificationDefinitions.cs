using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// Captives of a repelled raid (wave 6, plan «pacify_realm»), <c>data/balance/captives.json</c>: a share of the fallen raiders is
/// taken captive instead of dying; the player ransoms them, sets them free for the faction's goodwill or lets them go after
/// <see cref="HoldDays"/>. Exactly one definition; all numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Provisional">True while the numbers are placeholders.</param>
/// <param name="TakeShareStartPermille">Share of the fallen raiders taken captive after a repelled raid, in thousandths.</param>
/// <param name="MaxCaptives">Most captives held at once.</param>
/// <param name="HoldDays">Days a captive is held; then it is released without any bonus.</param>
/// <param name="RansomGoldPerUnit">Gold the faction pays for a captive unit.</param>
/// <param name="ReleasedReason">Relation reason of a captive set free by the player.</param>
/// <param name="RansomedReason">Relation reason of a captive ransomed.</param>
public sealed record CaptivesBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    bool Provisional,
    [property: Range(0, 1000)] int TakeShareStartPermille,
    [property: Range(1, 64)] int MaxCaptives,
    [property: Range(1, 1000)] int HoldDays,
    [property: Range(0, 100000)] int RansomGoldPerUnit,
    [property: RegularExpression(ContentId.Pattern)] string ReleasedReason,
    [property: RegularExpression(ContentId.Pattern)] string RansomedReason) : IContentDef;

/// <summary>
/// The orders a friendly faction gives (wave 6), <c>data/balance/orders.json</c>: every <see cref="IntervalDaysMin"/> to
/// <see cref="IntervalDaysMax"/> days a faction whose relation is at least <see cref="MinRelation"/> asks for goods or for a
/// lair cleared, within <see cref="DurationDays"/>. Exactly one definition; all numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Provisional">True while the numbers are placeholders.</param>
/// <param name="IntervalDaysMin">Fewest days between two orders.</param>
/// <param name="IntervalDaysMax">Most days between two orders.</param>
/// <param name="DurationDays">Days an order stays open.</param>
/// <param name="MinRelation">Lowest relation of a faction that gives orders.</param>
/// <param name="Goods">Goods an order may ask for, with the amount range.</param>
/// <param name="ClearLair">The order to clear a lair.</param>
/// <param name="Rewards">What a done order pays besides the relation.</param>
/// <param name="DoneReason">Relation reason of a done order.</param>
/// <param name="FailedReason">Relation reason of an order that ran out.</param>
public sealed record OrdersBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    bool Provisional,
    [property: Range(1, 1000)] int IntervalDaysMin,
    [property: Range(1, 1000)] int IntervalDaysMax,
    [property: Range(1, 1000)] int DurationDays,
    [property: Range(-100, 100)] int MinRelation,
    [property: Description("Goods an order may ask for (item and the amount range).")] IReadOnlyList<OrderGoodDef> Goods,
    [property: Description("The order to clear a lair near the faction.")] OrderClearLairDef ClearLair,
    [property: Description("Gold and glory of a done order.")] OrderRewardsDef Rewards,
    [property: RegularExpression(ContentId.Pattern)] string DoneReason,
    [property: RegularExpression(ContentId.Pattern)] string FailedReason) : IContentDef
{
    /// <summary>Checks the ranges, that the goods are distinct and that a set without goods still offers the lair order.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (IntervalDaysMax < IntervalDaysMin)
        {
            yield return ("intervalDaysMax", "intervalDaysMax must not be below intervalDaysMin.");
        }

        if (Goods.Count == 0 && ClearLair.ChancePermille != 1000)
        {
            yield return ("goods", "Without goods every order is a lair order: clearLair.chancePermille must be 1000.");
        }

        for (int i = 0; i < Goods.Count; i++)
        {
            if (Goods[i].Max < Goods[i].Min)
            {
                yield return ($"goods[{i}].max", "max must not be below min.");
            }

            if (Goods.Take(i).Any(g => string.Equals(g.Item, Goods[i].Item, StringComparison.Ordinal)))
            {
                yield return ($"goods[{i}].item", $"Duplicate good '{Goods[i].Item}'.");
            }
        }
    }
}

/// <summary>One good an order may ask for.</summary>
/// <param name="Item">Item definition id (not the currency).</param>
/// <param name="Min">Least amount.</param>
/// <param name="Max">Most amount.</param>
public sealed record OrderGoodDef(
    [property: RegularExpression(ContentId.Pattern)] string Item,
    [property: Range(1, 100000)] int Min,
    [property: Range(1, 100000)] int Max) : IContentSection;

/// <summary>The order to clear a lair.</summary>
/// <param name="ChancePermille">Chance that an order is a lair order, in thousandths; the rest ask for goods.</param>
/// <param name="RadiusTiles">A lair within this many tiles of the faction's settlement may be named.</param>
public sealed record OrderClearLairDef(
    [property: Range(0, 1000)] int ChancePermille,
    [property: Range(1, 4096)] int RadiusTiles) : IContentSection;

/// <summary>What a done order pays.</summary>
/// <param name="GoldPerItem">Gold per item of a goods order.</param>
/// <param name="ClearLairGold">Gold of a lair order.</param>
/// <param name="Glory">Chief fame of a done order.</param>
public sealed record OrderRewardsDef(
    [property: Range(0, 100000)] int GoldPerItem,
    [property: Range(0, 100000)] int ClearLairGold,
    [property: Range(0, 100000)] int Glory) : IContentSection;

/// <summary>File envelope for <c>data/balance/captives.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record CaptivesBalanceFile(
    IReadOnlyList<CaptivesBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>File envelope for <c>data/balance/orders.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record OrdersBalanceFile(
    IReadOnlyList<OrdersBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
