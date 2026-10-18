using Core.Content;
using Core.Sim;
using Core.WorldGen;

namespace Core.Buildings;

/// <summary>
/// Mines on ore and coal veins (M3b, P-21, ADR 0009): read-only rules for the placement check, the mine job
/// (<see cref="Jobs.JobKind.Mine"/>), the console and the game. A mine is a building whose work is the <c>mine</c> job.
/// </summary>
/// <remarks>
/// <para>Placement: at least one tile of the footprint must be a vein tile with stock left; vein tiles are no obstacle
/// for a mine, every other tile follows the usual rules (no other node, flat, inside the territory). One vein tile is
/// enough: veins are small ragged discs, and asking for most of the footprint would refuse the edge of a vein for no
/// gain; a mine over more vein tiles simply holds more stock.</para>
/// <para>Stock: a mine works only the vein tiles under its footprint. A cycle takes from the first vein tile with stock in
/// row-major order, then from the next ones of the same kind, so the stock goes down tile by tile. The stocks live in
/// the tile changes (<see cref="Tiles.TileChanges.TakeResource"/>), which the save already holds, like a gathered node.
/// A tile at 0 is no vein tile any more; a mine without stock gets no workers.</para>
/// <para>Item: the vein kind's name (<see cref="WorldNames.VeinName"/>), i.e. <c>ore</c> or <c>coal</c>. Veins lie
/// far apart (<c>minSpacing</c>; the veins guaranteed near the start keep <c>guarantee.minSpacing</c>, more than two vein
/// radii plus a mine), so a footprint holds one kind; if it held two, the first kind in row-major order would be mined out
/// first.</para>
/// </remarks>
public static class Mines
{
    /// <summary>True for a building type whose work is the mine job.</summary>
    public static bool IsMine(BuildingDef def)
    {
        ArgumentNullException.ThrowIfNull(def);
        return def.Levels.Count > 0 && def.Levels[0].Work is { IsMine: true };
    }

    /// <summary>The item a mine takes from a vein of <paramref name="vein"/> (<c>ore</c> or <c>coal</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">Not a vein kind.</exception>
    /// <exception cref="InvalidOperationException">The item is not in the content (the content check makes sure it is).</exception>
    public static DefId ItemOf(ContentCatalog content, ResourceKind vein)
    {
        ArgumentNullException.ThrowIfNull(content);
        string name = WorldNames.VeinName(vein);
        return content.TryGetId(name, out DefId item) ? item : throw new InvalidOperationException($"Item '{name}' is not in the content.");
    }

    /// <summary>True when one of the items a mine can yield is <paramref name="item"/>.</summary>
    public static bool IsMineItem(ContentCatalog content, DefId item)
    {
        ArgumentNullException.ThrowIfNull(content);
        foreach (ResourceKind vein in WorldNames.VeinKinds)
        {
            if (content.TryGetId(WorldNames.VeinName(vein), out DefId id) && id == item)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when the <paramref name="width"/> × <paramref name="height"/> area at (<paramref name="x"/>, <paramref name="y"/>) holds a vein tile with stock.</summary>
    public static bool HasVein(GameWorld world, int x, int y, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(world);
        return FirstVein(world, x, y, width, height) != ResourceKind.None;
    }

    /// <summary>
    /// The vein a mine <paramref name="building"/> works now: the kind of the first vein tile with stock under its
    /// footprint (row-major) and the stock of that kind under the whole footprint; <see cref="ResourceKind.None"/> and 0
    /// when the vein under it is empty.
    /// </summary>
    public static (ResourceKind Kind, int Stock) VeinUnder(ContentCatalog content, GameWorld world, Building building)
    {
        ArgumentNullException.ThrowIfNull(world);
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(content, building), building.Rotation);
        ResourceKind kind = FirstVein(world, building.X, building.Y, width, height);
        if (kind == ResourceKind.None)
        {
            return (ResourceKind.None, 0);
        }

        long stock = 0;
        for (int ty = building.Y; ty < building.Y + height; ty++)
        {
            for (int tx = building.X; tx < building.X + width; tx++)
            {
                stock += world.Tiles.GetEffectiveResource(tx, ty) == kind ? world.Tiles.GetEffectiveAmount(tx, ty) : 0;
            }
        }

        return (kind, (int)Math.Min(int.MaxValue, stock));
    }

    /// <summary>
    /// Takes up to <paramref name="amount"/> of the vein <paramref name="kind"/> under mine <paramref name="building"/>,
    /// tile by tile in row-major order; returns how many were taken.
    /// </summary>
    internal static int Take(ContentCatalog content, GameWorld world, Building building, ResourceKind kind, int amount)
    {
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(content, building), building.Rotation);
        int taken = 0;
        for (int ty = building.Y; ty < building.Y + height && taken < amount; ty++)
        {
            for (int tx = building.X; tx < building.X + width && taken < amount; tx++)
            {
                if (world.Tiles.GetEffectiveResource(tx, ty) == kind)
                {
                    taken += world.Tiles.TakeResource(tx, ty, amount - taken);
                }
            }
        }

        return taken;
    }

    // The kind of the first vein tile with stock in the area (row-major), or None.
    private static ResourceKind FirstVein(GameWorld world, int x, int y, int width, int height)
    {
        for (int ty = y; ty < y + height; ty++)
        {
            for (int tx = x; tx < x + width; tx++)
            {
                ResourceKind kind = world.Tiles.GetEffectiveResource(tx, ty);
                if (WorldNames.IsVein(kind))
                {
                    return kind;
                }
            }
        }

        return ResourceKind.None;
    }
}
