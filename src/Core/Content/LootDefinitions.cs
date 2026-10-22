using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// Loot of the points of interest the hero can open (FR-WORLD-07, open question K1), <c>data/balance/loot.json</c>: how
/// close the hero must stand and one loot table per openable kind (chest, ruins; the lair is M4). The gold item is the
/// tax item (<see cref="Economy.FoodSupply.TaxItem"/>). Exactly one definition; all numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="OpenRange">Chebyshev distance in tiles from the hero's tile to the point within which it opens the point.</param>
/// <param name="Tables">One table per openable point of interest kind.</param>
public sealed record LootBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(0, 16)] [property: Description("Chebyshev distance in tiles from the hero to a chest or ruins within which the hero opens it (provisional).")]
    int OpenRange,
    [property: Description("One loot table per point of interest kind the hero can open (chest, ruins), each kind at most once.")]
    IReadOnlyList<LootTableDef> Tables) : IContentDef
{
    /// <summary>Pattern of the kinds that can have a loot table: the lair is fought, not opened (M4).</summary>
    public const string OpenablePoiPattern = "^(chest|ruins)$";

    /// <summary>The table of point of interest kind <paramref name="poi"/> (data name, e.g. <c>chest</c>), or null.</summary>
    public LootTableDef? TableOf(string poi)
    {
        foreach (LootTableDef table in Tables)
        {
            if (string.Equals(table.Poi, poi, StringComparison.Ordinal))
            {
                return table;
            }
        }

        return null;
    }

    /// <summary>Checks the ranges, the weights and that every kind has at most one table.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (Tables.Count == 0)
        {
            yield return ("tables", "At least one loot table is required.");
        }

        for (int i = 0; i < Tables.Count; i++)
        {
            LootTableDef table = Tables[i];
            if (Tables.Take(i).Any(t => t.Poi == table.Poi))
            {
                yield return ($"tables[{i}].poi", $"Point of interest kind '{table.Poi}' has two loot tables.");
            }

            if (table.GoldMax < table.GoldMin)
            {
                yield return ($"tables[{i}].goldMax", "goldMax must not be below goldMin.");
            }

            if (table.GoldMax == 0 && table.ItemChancePermille == 0)
            {
                yield return ($"tables[{i}].goldMax", $"The '{table.Poi}' table gives nothing: no gold and no item chance.");
            }

            if (table.ItemChancePermille > 0 && table.Items.Count == 0)
            {
                yield return ($"tables[{i}].items", $"The '{table.Poi}' table has an item chance but no items.");
            }

            for (int k = 0; k < table.Items.Count; k++)
            {
                if (table.Items[k].Max < table.Items[k].Min)
                {
                    yield return ($"tables[{i}].items[{k}].max", "max must not be below min.");
                }

                if (table.Items.Take(k).Any(e => e.Item == table.Items[k].Item))
                {
                    yield return ($"tables[{i}].items[{k}].item", $"Item '{table.Items[k].Item}' is listed twice in the '{table.Poi}' table.");
                }
            }
        }
    }
}

/// <summary>
/// What one point of interest kind holds: gold from <paramref name="GoldMin"/> to <paramref name="GoldMax"/> and, with a
/// chance of <paramref name="ItemChancePermille"/>, one entry of <paramref name="Items"/> picked by weight.
/// </summary>
/// <param name="Poi">Point of interest kind: <c>chest</c> or <c>ruins</c>.</param>
/// <param name="GoldMin">Least gold found (inclusive).</param>
/// <param name="GoldMax">Most gold found (inclusive).</param>
/// <param name="ItemChancePermille">Chance in thousandths that one item entry is found as well.</param>
/// <param name="Items">The item entries, picked by weight.</param>
public sealed record LootTableDef(
    [property: RegularExpression(LootBalanceDef.OpenablePoiPattern)] string Poi,
    [property: Range(0, 100000)] [property: Description("Least gold found (inclusive, provisional).")] int GoldMin,
    [property: Range(0, 100000)] [property: Description("Most gold found (inclusive, provisional).")] int GoldMax,
    [property: Range(0, 1000)] [property: Description("Chance in thousandths that one of the items is found as well (provisional).")] int ItemChancePermille,
    IReadOnlyList<LootItemDef> Items) : IContentSection;

/// <summary>One item entry of a loot table.</summary>
/// <param name="Item">Item definition id.</param>
/// <param name="Weight">Relative weight among the table's entries.</param>
/// <param name="Min">Least count found (inclusive).</param>
/// <param name="Max">Most count found (inclusive).</param>
public sealed record LootItemDef(
    [property: RegularExpression(ContentId.Pattern)] string Item,
    [property: Range(1, 1000)] int Weight,
    [property: Range(1, 1000)] int Min,
    [property: Range(1, 1000)] int Max) : IContentSection;

/// <summary>File envelope for <c>data/balance/loot.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record LootBalanceFile(
    IReadOnlyList<LootBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
