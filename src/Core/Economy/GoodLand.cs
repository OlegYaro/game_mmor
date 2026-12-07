using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Sim;

namespace Core.Economy;

/// <summary>
/// Step 3a, wave 3а.5 (A1-25 «Угодья: хорошая земля тянет город за стену»): a field whose land is mostly good land
/// (<see cref="WorldGen.WorldMap.IsGoodLand"/>, from the seed) gives more per cycle — <see cref="EconomyBalanceDef.GoodLandYieldPermille"/> of
/// its yield, rounded down — once at least <see cref="EconomyBalanceDef.GoodLandMinSharePermille"/> of its tiles are good land. Read-only; the
/// harvest of the farmers reads it (<see cref="Jobs.JobRules"/>).
/// </summary>
public static class GoodLand
{
    /// <summary>Good land tiles under the <paramref name="width"/> × <paramref name="height"/> footprint at (<paramref name="x"/>, <paramref name="y"/>) (tiles off the map count as not good).</summary>
    public static int TilesUnder(GameWorld world, int x, int y, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(world);
        int good = 0;
        for (int ty = y; ty < y + height; ty++)
        {
            for (int tx = x; tx < x + width; tx++)
            {
                good += (uint)tx < (uint)world.Size && (uint)ty < (uint)world.Size && world.Map.IsGoodLand(tx, ty) ? 1 : 0;
            }
        }

        return good;
    }

    /// <summary>True when the footprint at (<paramref name="x"/>, <paramref name="y"/>) has enough good land for a field's bonus.</summary>
    public static bool IsGood(ContentCatalog content, GameWorld world, int x, int y, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(content);
        long tiles = (long)width * height;
        return tiles > 0 && content.Economy.GoodLandYieldPermille > 1000
            && (long)TilesUnder(world, x, y, width, height) * 1000 >= tiles * content.Economy.GoodLandMinSharePermille;
    }

    /// <summary>The bonus in percent a field of <paramref name="def"/> at the footprint would get (0 on ordinary land or for anything else).</summary>
    public static int BonusPercent(ContentCatalog content, GameWorld world, BuildingDef def, int x, int y, int rotation)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(def);
        (int width, int height) = Construction.FootprintOf(def, rotation);
        return IsField(def) && IsGood(content, world, x, y, width, height) ? (content.Economy.GoodLandYieldPermille - 1000) / 10 : 0;
    }

    /// <summary>
    /// The yield of one cycle of field <paramref name="building"/> whose data give <paramref name="yield"/>: more on good land, never less.
    /// </summary>
    public static int FieldYield(Simulation sim, GameWorld world, EntityId building, int yield)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        if (!world.Buildings.TryGet(building, out Building b))
        {
            return yield;
        }

        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        return IsGood(sim.Content, world, b.X, b.Y, width, height) ? (int)Math.Max(yield, (long)yield * sim.Content.Economy.GoodLandYieldPermille / 1000) : yield;
    }

    /// <summary>True for a building whose first level is farmed (<see cref="JobTypes.Farm"/>).</summary>
    public static bool IsField(BuildingDef def)
    {
        ArgumentNullException.ThrowIfNull(def);
        return string.Equals(def.Levels[0].Work?.Job, JobTypes.Farm, StringComparison.Ordinal);
    }
}
