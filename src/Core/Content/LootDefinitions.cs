using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// Loot of the points of interest (FR-WORLD-07, open question K1), <c>data/balance/loot.json</c>: how close the hero must
/// stand, one loot table per openable kind (chest, ruins) and the guarded places of power (wave 4, Q9: the lairs,
/// <see cref="LairBalanceDef"/>). The gold item is the tax item (<see cref="Economy.FoodSupply.TaxItem"/>). Exactly one
/// definition; all numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="OpenRange">Chebyshev distance in tiles from the hero's tile to the point within which it opens the point.</param>
/// <param name="Tables">One table per openable point of interest kind.</param>
/// <param name="Lairs">The places of power (wave 4); null: a lair is an empty point, as before the wave.</param>
/// <param name="EngineBlueprints">Wave 4a (Б14): the blueprints of siege engines (ruins, camp trophies, a purchase from an ally); null: none.</param>
public sealed record LootBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(0, 16)] [property: Description("Chebyshev distance in tiles from the hero to a chest or ruins within which the hero opens it (provisional).")]
    int OpenRange,
    [property: Description("One loot table per point of interest kind the hero can open (chest, ruins), each kind at most once.")]
    IReadOnlyList<LootTableDef> Tables,
    [property: Description("Wave 4 (Q9, MOT-016): the guarded places of power on the lairs; absent: a lair stays an empty point.")]
    LairBalanceDef? Lairs = null,
    [property: Description("Wave 4a (Б14, 05_progression §9 п. 6): the blueprints of siege engines: where the hero finds them and what they cost to buy; omitted: none.")]
    IReadOnlyList<EngineBlueprintDef>? EngineBlueprints = null) : IContentDef
{
    /// <summary>The engine blueprints of the data, never null.</summary>
    [JsonIgnore]
    public IReadOnlyList<EngineBlueprintDef> EngineBlueprintList => EngineBlueprints ?? [];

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

        if (Lairs is not null)
        {
            foreach ((string path, string message) in Lairs.CheckConsistency())
            {
                yield return ($"lairs.{path}", message);
            }
        }

        for (int i = 0; i < EngineBlueprintList.Count; i++)
        {
            if (EngineBlueprintList.Take(i).Any(b => b.Unit == EngineBlueprintList[i].Unit))
            {
                yield return ($"engineBlueprints[{i}].unit", $"The blueprint of '{EngineBlueprintList[i].Unit}' is listed twice.");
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
/// <param name="GoldPerHundredTiles">
/// Wave 4 (ECO-029: the reward grows with the distance): gold added per 100 tiles (Chebyshev) from the settlement center (the
/// map's start without one), rounded down.
/// </param>
/// <param name="BlueprintChancePermille">
/// Wave 5a (AP11): chance in thousandths that the point also holds a blueprint: the first of <paramref name="Blueprints"/> the
/// chief does not know yet (none when it knows them all).
/// </param>
/// <param name="Blueprints">Gear ids whose blueprints the point may hold, in the order they are found.</param>
public sealed record LootTableDef(
    [property: RegularExpression(LootBalanceDef.OpenablePoiPattern)] string Poi,
    [property: Range(0, 100000)] [property: Description("Least gold found (inclusive, provisional).")] int GoldMin,
    [property: Range(0, 100000)] [property: Description("Most gold found (inclusive, provisional).")] int GoldMax,
    [property: Range(0, 1000)] [property: Description("Chance in thousandths that one of the items is found as well (provisional).")] int ItemChancePermille,
    IReadOnlyList<LootItemDef> Items,
    [property: Range(0, 10000)] [property: Description("Wave 4 (ECO-029): gold added per 100 tiles from the settlement center (provisional).")]
    int GoldPerHundredTiles = 0,
    [property: Range(0, 1000)] [property: Description("Wave 5a (AP11): chance in thousandths of a blueprint as well (provisional).")]
    int BlueprintChancePermille = 0,
    [property: Description("Wave 5a: gear ids whose blueprints the point may hold, the first one not known yet is found.")]
    IReadOnlyList<string>? Blueprints = null) : IContentSection;

/// <summary>
/// The blueprint of a siege engine (wave 4a, Б14; 05_progression §9 п. 6, 06_plan §5.2 «03 Q6»): it opens the engine
/// (<see cref="EngineDef.RequiresBlueprint"/>) once learnt. Three ways to get it: from the ruins (the hero finds it, one chance on
/// the ruins table), as a trophy of a camp that knows the engine (taken, not burnt), and bought once for gold from an ally.
/// </summary>
/// <param name="Unit">The engine's unit the blueprint opens.</param>
/// <param name="RuinsChancePermille">Chance in thousandths that ruins also hold it while it is not known yet (0: not from ruins).</param>
/// <param name="TrophyFromCamps">True: a camp that knows the engine's technology leaves the blueprint when the player takes it.</param>
/// <param name="BuyGold">Gold an ally's town sells it for, once (0: not for sale).</param>
/// <param name="BuyMinRelation">Least relation to the seller, -100..100, on the scale of the relations.</param>
public sealed record EngineBlueprintDef(
    [property: RegularExpression(ContentId.Pattern)] string Unit,
    [property: Range(0, 1000)] int RuinsChancePermille,
    bool TrophyFromCamps,
    [property: Range(0, 100000)] int BuyGold,
    [property: Range(-100, 100)] int BuyMinRelation) : IContentSection;

/// <summary>One item entry of a loot table.</summary>
/// <param name="Item">Item definition id, or (wave 5a) a gear id: the piece goes to the hero (count 1).</param>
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
