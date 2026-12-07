using Core.Entities;
using Core.Fog;
using Core.Jobs;
using Core.Logging;
using Core.Sim;
using Core.WorldGen;

namespace Core.Buildings;

/// <summary>
/// Step 3a «Ставь прямо на лес» (A1-16): the trees, rocks and berry bushes the residents clear. They are the nodes under a site waiting to
/// start (<see cref="Blueprints"/>: a building placed on the forest) and the tiles a clearing order marked
/// (<see cref="ClearAreaCommand"/>, <see cref="GameWorld.ClearOrders"/>).
/// </summary>
/// <remarks>
/// <para>The clearing is the ordinary gathering (<see cref="JobKind.Chop"/>, <see cref="JobKind.Quarry"/>, <see cref="JobKind.Forage"/>):
/// the lumberjacks, stonemasons and foragers take it before their other nodes, and anybody doing hands work takes it before helping at a
/// site; one resident per node (the node's reservation). It goes on whatever the stock limit says, the wood and the stone go to the
/// storages as usual. A node under a site is worked from the site's edge (its footprint is occupied); a node gives at most
/// <see cref="Content.ConstructionBalanceDef.ClearingYieldMax"/> (the rest of a big rock is gone, so a rock does not hold a site for
/// days). A felled tree under a site leaves no stump; a tile a clearing order emptied becomes cleared land
/// (<see cref="Tiles.FloraState.Cleared"/>) where no sapling goes for <see cref="Content.RegrowthBalanceDef.ClearedDays"/>.</para>
/// <para>Ore veins are never cleared: a building that is no mine still may not stand on one.</para>
/// </remarks>
public static class Clearing
{
    /// <summary>
    /// The longest side of the area one clearing order looks at (an engine bound of the scan, like the job search's tile budget, not a
    /// balance number): a larger area is cut to it from its top-left corner.
    /// </summary>
    public const int MaxAreaSide = 64;

    /// <summary>True for a node kind the residents clear (a tree, a rock, a berry bush: a kind with a gathering job); never a vein.</summary>
    public static bool IsClearable(ResourceKind kind) => JobKinds.GatherJobFor(kind) != JobKind.None;

    /// <summary>The clearable nodes on the <paramref name="width"/> × <paramref name="height"/> area at (<paramref name="x"/>, <paramref name="y"/>), cut to the map.</summary>
    public static int CountUnder(GameWorld world, int x, int y, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(world);
        int count = 0;
        for (int ty = Math.Max(0, y); ty < Math.Min(world.Size, y + height); ty++)
        {
            for (int tx = Math.Max(0, x); tx < Math.Min(world.Size, x + width); tx++)
            {
                count += IsClearable(world.Tiles.GetEffectiveResource(tx, ty)) ? 1 : 0;
            }
        }

        return count;
    }

    /// <summary>True when a clearing order marked tile <paramref name="tile"/> (<c>y * size + x</c>).</summary>
    public static bool IsOrdered(GameWorld world, int tile)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.ClearOrderList.Count != 0 && world.ClearOrderList.BinarySearch(tile) >= 0;
    }

    /// <summary>
    /// True when the node on (<paramref name="x"/>, <paramref name="y"/>) is to be cleared: a clearing order marked it, or it lies under a
    /// site waiting to start. Its gathering goes on whatever the stock limit says.
    /// </summary>
    public static bool IsWanted(GameWorld world, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (IsOrdered(world, (y * world.Size) + x))
        {
            return true;
        }

        if (world.BlueprintList.Count == 0)
        {
            return false;
        }

        EntityId occupant = world.Tiles.GetOccupant(x, y);
        return occupant != EntityId.None && Blueprints.IsWaiting(world, occupant);
    }

    /// <summary>
    /// The tiles a clearing order over the area would mark now (the game's preview, the order itself): inside the map, the area cut to
    /// <see cref="MaxAreaSide"/>, explored, inside the territory, off the land of a faction settlement, with no building, holding a
    /// clearable node and not marked yet; ascending. The limit of the orders is not applied here.
    /// </summary>
    public static IReadOnlyList<int> Markable(Simulation sim, int x, int y, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return [];
        }

        var tiles = new List<int>();
        foreach ((int tx, int ty) in Area(world, x, y, width, height))
        {
            if (world.Fog.GetState(tx, ty) != FogState.Unknown && !world.Tiles.IsOccupied(tx, ty) && IsClearable(world.Tiles.GetEffectiveResource(tx, ty))
                && !IsOrdered(world, (ty * world.Size) + tx) && Construction.IsInTerritory(sim, tx, ty, 1, 1) && !Construction.IsForeignSite(sim, tx, ty))
            {
                tiles.Add((ty * world.Size) + tx);
            }
        }

        return tiles;
    }

    /// <summary>
    /// Executes <see cref="ClearAreaCommand"/>: marks the tiles <see cref="Markable"/> finds, while fewer than
    /// <see cref="Content.ConstructionBalanceDef.ClearOrderLimit"/> are marked (the rest of the area is left); with
    /// <paramref name="cancel"/> the marks inside the area go instead. A building event tells how many tiles it marked or unmarked
    /// (<see cref="BuildingEvent.Upgraded"/>); <see cref="BuildResult.NothingToClear"/> when none.
    /// </summary>
    internal static void OrderArea(Simulation sim, int x, int y, int width, int height, bool cancel)
    {
        if (sim.World is not { } world)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, BuildingRules.LogCategory, "{kind} ignored: the simulation has no world",
                LogField.Of("kind", ClearAreaCommand.KindName));
            return;
        }

        int changed = 0;
        if (cancel)
        {
            foreach ((int tx, int ty) in Area(world, x, y, width, height))
            {
                int index = world.ClearOrderList.BinarySearch((ty * world.Size) + tx);
                if (index >= 0)
                {
                    world.ClearOrderList.RemoveAt(index);
                    changed++;
                }
            }
        }
        else
        {
            int room = sim.Content.Construction.ClearOrderLimit - world.ClearOrderList.Count;
            foreach (int tile in Markable(sim, x, y, width, height))
            {
                if (changed >= room)
                {
                    break;
                }

                world.ClearOrderList.Insert(~world.ClearOrderList.BinarySearch(tile), tile);
                changed++;
            }
        }

        BuildResult result = changed > 0 ? BuildResult.Ok : BuildResult.NothingToClear;
        world.AddBuildingEvent(sim.Tick, ClearAreaCommand.KindName, result, EntityId.None, string.Empty, x, y, [], upgraded: changed);
        sim.Log.Write(sim.Tick, LogLevel.Info, BuildingRules.LogCategory, "{command} {width}x{height} at {x},{y}: {result}, {count} tiles {what}",
            LogField.Of("command", ClearAreaCommand.KindName), LogField.Of("width", width), LogField.Of("height", height), LogField.Of("x", x), LogField.Of("y", y),
            LogField.Of("result", Construction.NameOf(result)), LogField.Of("count", changed), LogField.Of("what", cancel ? "unmarked" : "marked"));
    }

    /// <summary>
    /// The orders' tick (the construction system): a marked tile whose node is gone becomes cleared land and leaves the orders; one a
    /// building now stands on leaves them too (the site clears it).
    /// </summary>
    internal static void Update(GameWorld world)
    {
        List<int> orders = world.ClearOrderList;
        for (int i = 0; i < orders.Count; i++)
        {
            int x = orders[i] % world.Size;
            int y = orders[i] / world.Size;
            if (world.Tiles.IsOccupied(x, y))
            {
                orders.RemoveAt(i--);
            }
            else if (!IsClearable(world.Tiles.GetEffectiveResource(x, y)))
            {
                world.Tiles.MarkCleared(x, y);
                orders.RemoveAt(i--);
            }
        }
    }

    /// <summary>
    /// A waiting site was cancelled (<see cref="BuildingRules.OrderCancel"/>): every tile of its former footprint whose map node the
    /// residents cleared becomes cleared land.
    /// </summary>
    internal static void MarkSite(GameWorld world, int x, int y, int width, int height)
    {
        for (int ty = y; ty < y + height; ty++)
        {
            for (int tx = x; tx < x + width; tx++)
            {
                if (IsClearable(world.Map.GetResource(tx, ty)))
                {
                    world.Tiles.MarkCleared(tx, ty);
                }
            }
        }
    }

    /// <summary>Loads the saved orders: tiles of the map, strictly ascending.</summary>
    /// <exception cref="ArgumentException">An order is out of the map or out of order.</exception>
    internal static void Restore(Simulation sim, WorldState state)
    {
        GameWorld world = sim.World!;
        int previous = -1;
        foreach (int tile in state.ClearOrders ?? [])
        {
            if (tile <= previous || tile >= world.Size * world.Size)
            {
                throw new ArgumentException($"Clearing order of tile {tile} is out of the map or out of order.", nameof(state));
            }

            world.ClearOrderList.Add(tile);
            previous = tile;
        }
    }

    // The tiles of the area cut to the map and to MaxAreaSide, row by row.
    private static IEnumerable<(int X, int Y)> Area(GameWorld world, int x, int y, int width, int height)
    {
        int x1 = Math.Min(world.Size, x + Math.Min(width, MaxAreaSide));
        int y1 = Math.Min(world.Size, y + Math.Min(height, MaxAreaSide));
        for (int ty = Math.Max(0, y); ty < y1; ty++)
        {
            for (int tx = Math.Max(0, x); tx < x1; tx++)
            {
                yield return (tx, ty);
            }
        }
    }
}
