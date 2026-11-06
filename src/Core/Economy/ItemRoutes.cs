using Core.Buildings;
using Core.Content;

namespace Core.Economy;

/// <summary>
/// The fixed part of an item's "from / to" (the storage window's tooltip, 04_ui_design.md B3), read from the content: which
/// buildings make the item (a work's yield, a mine's ore, a recipe's output), which use it up (a recipe's input), whether
/// buildings cost it, whether it is eaten and which units shoot it. The live part is <see cref="EconomyTrend.Buckets"/>.
/// </summary>
/// <param name="MadeBy">Ids of the buildings that make the item, in content order.</param>
/// <param name="UsedBy">Ids of the workshops whose recipes take the item, in content order.</param>
/// <param name="Built">True when some building level costs the item.</param>
/// <param name="Edible">True when the item feeds residents.</param>
/// <param name="ShotBy">Ids of the units that use the item as ammunition, in content order.</param>
public sealed record ItemRoutes(
    IReadOnlyList<string> MadeBy,
    IReadOnlyList<string> UsedBy,
    bool Built,
    bool Edible,
    IReadOnlyList<string> ShotBy)
{
    /// <summary>The routes of <paramref name="item"/> in <paramref name="content"/>.</summary>
    public static ItemRoutes Of(ContentCatalog content, DefId item)
    {
        ArgumentNullException.ThrowIfNull(content);
        ItemDef def = content.Get<ItemDef>(item);
        var madeBy = new List<string>();
        var usedBy = new List<string>();
        bool built = false;
        bool mined = Mines.IsMineItem(content, item);
        foreach (BuildingDef building in content.Buildings)
        {
            foreach (BuildingLevelDef level in building.Levels)
            {
                built |= level.Cost.Any(c => string.Equals(c.Item, def.Id, StringComparison.Ordinal));
            }

            // The first level that works names the work (a later level only makes it faster).
            if (building.Levels.Select(l => l.Work).FirstOrDefault(w => w is not null) is { IsCraft: false } work
                && (work.IsMine ? mined : string.Equals(work.Item, def.Id, StringComparison.Ordinal)))
            {
                madeBy.Add(building.Id);
            }
        }

        foreach (RecipeDef recipe in content.Recipes)
        {
            AddOnce(madeBy, recipe.Output.Item == def.Id ? recipe.Building : null);
            AddOnce(usedBy, recipe.Inputs.Any(i => i.Item == def.Id) ? recipe.Building : null);
        }

        var shotBy = content.Units
            .Where(u => string.Equals(u.AmmoItem, def.Id, StringComparison.Ordinal))
            .Select(u => u.Id)
            .ToArray();
        return new ItemRoutes(madeBy, usedBy, built, def.FoodValue > 0, shotBy);
    }

    private static void AddOnce(List<string> list, string? id)
    {
        if (id is not null && !list.Contains(id, StringComparer.Ordinal))
        {
            list.Add(id);
        }
    }
}
