using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Pathfinding;
using Core.Sim;
using Core.Tiles;
using Core.WorldGen;

namespace Core.Jobs;

/// <summary>
/// Target search of the job board (ADR 0009): no map cache, every look is a ring search around the resident, nearest
/// ring first, limited to the territory plus a margin and to a tile budget per tick. Unreachable targets are cut by the
/// connectivity map before any path search (ADR 0003).
/// </summary>
internal static class JobSearch
{
    /// <summary>
    /// Tiles the job searches of one tick may check (NFR-02): an engine budget like the path node limit, not a balance
    /// number. A search started under the budget runs to its end; residents whose turn comes after the budget is spent
    /// look in the next tick.
    /// </summary>
    public const int TilesPerTick = 32_768;

    /// <summary>
    /// The nearest tile with a node of <paramref name="kind"/> that <paramref name="holder"/> can work (a planted or
    /// regrown tree counts, a stump does not): inside the territory disc grown by <paramref name="margin"/>, with stock
    /// left, not reserved, not banned for the holder, not watched by a hostile fighter (<see cref="JobDanger"/>, step 1, AX23), and with a
    /// neighbour in the holder's connectivity component. Rings by Chebyshev distance from
    /// (<paramref name="x"/>, <paramref name="y"/>); inside a ring the lowest tile index wins. -1 when there is none.
    /// </summary>
    /// <param name="checkedTiles">Incremented by every tile looked at.</param>
    public static int FindNode(Simulation sim, GameWorld world, EntityId holder, ResourceKind kind, int x, int y, Territory territory, int margin,
        int component, ref int checkedTiles)
    {
        int radius = territory.Radius + margin;
        var area = new Territory(territory.CenterX, territory.CenterY, radius);
        int size = world.Size;
        int minX = Math.Max(0, territory.CenterX - radius);
        int maxX = Math.Min(size - 1, territory.CenterX + radius);
        int minY = Math.Max(0, territory.CenterY - radius);
        int maxY = Math.Min(size - 1, territory.CenterY + radius);
        int maxRing = Math.Max(Math.Max(x - minX, maxX - x), Math.Max(y - minY, maxY - y));
        ReadOnlySpan<ResourceKind> kinds = world.Map.ResourceKinds;
        bool grownTrees = kind == ResourceKind.Tree && world.Tiles.FloraTiles > 0;
        var danger = new JobDanger(sim, world, minX, minY, maxX, maxY);
        for (int ring = 0; ring <= maxRing; ring++)
        {
            // Row by row, left to right: the first hit of a ring has the lowest index.
            for (int ty = y - ring; ty <= y + ring; ty++)
            {
                if (ty < minY || ty > maxY)
                {
                    continue;
                }

                bool edgeRow = ty == y - ring || ty == y + ring;
                int step = edgeRow || ring == 0 ? 1 : 2 * ring;
                for (int tx = x - ring; tx <= x + ring; tx += step)
                {
                    if (tx < minX || tx > maxX)
                    {
                        continue;
                    }

                    checkedTiles++;
                    int index = (ty * size) + tx;
                    if ((kinds[index] == kind || (grownTrees && world.Tiles.GetFlora(tx, ty) == FloraState.Tree)) && area.Contains(tx, ty)
                        && world.Tiles.GetEffectiveResource(tx, ty) == kind && world.Tiles.GetEffectiveAmount(tx, ty) > 0
                        && !world.Reservations.IsReserved(ReservationTarget.OfTile(index))
                        && !world.Reservations.IsBanned(holder, ReservationTarget.OfTile(index), sim.Tick)
                        && CanApproach(world.Pathfinder, component, tx, ty) && !danger.Watches(tx, ty))
                    {
                        return index;
                    }
                }
            }
        }

        return -1;
    }

    /// <summary>
    /// The tile where <paramref name="holder"/> plants the sapling it owes for the tree it felled on tile
    /// <paramref name="felledTile"/> (FR-WORLD-04, P-70): within <see cref="RegrowthBalanceDef.PlantRadius"/> of it and
    /// inside the territory disc; on meadow or forest; a free tile (<see cref="Tiles.TileChanges.CanPlant"/>: no node, no
    /// vein, no flora, a stump included, no building) without a trail or a road; passable, not reserved, not banned for
    /// the holder and approachable from its connectivity component; with no building on the eight tiles around it (so
    /// entrances and plots next to buildings stay free); and at least <see cref="RegrowthBalanceDef.PlantMinTreeDistance"/>
    /// (Chebyshev) from every tree, sapling and reserved tile (another planter's tile or a node being gathered). Step 1 of the
    /// concept rework (A1-17, cut plots): only on forest land (<see cref="IsForestLand"/>: the forest's edge or, since wave 3,
    /// the ground where a map tree was felled) and at least
    /// <see cref="RegrowthBalanceDef.PlantBuildingDistance"/> (Chebyshev) from every building's footprint, so land cleared next
    /// to the houses and the roads does not grow over again. Rings by Chebyshev distance from the felled tile, inside a ring the
    /// lowest tile index. Since wave 3 a tree felled on the cleared land, with no such tile within the plant radius, still owes
    /// its sapling to the nearest fitting tile within <see cref="RegrowthBalanceDef.PlantFarRadius"/>: the cleared land stays
    /// clear and the forest keeps its trees. A tile a hostile fighter watches (<see cref="JobDanger"/>, AX23) is skipped. -1 when there is
    /// none (the planter keeps its debt for a later felled tree).
    /// </summary>
    /// <remarks>
    /// Decision of 24.10.2026 (P-70): planting next to stumps only when nothing was left to fell (M3a wave 3) never
    /// happened in play, as a lumberjack always had a tree to fell. Planting is now owed per felled tree and goes near it,
    /// which bounds it by the felling as the stumps did, and keeps the cost of a search to the small disc.
    /// </remarks>
    /// <param name="checkedTiles">Incremented by every tile looked at.</param>
    public static int FindPlantTile(Simulation sim, GameWorld world, EntityId holder, int felledTile, Territory territory, int component,
        ref int checkedTiles)
    {
        RegrowthBalanceDef regrowth = sim.Content.Regrowth;
        PassabilityGrid grid = world.Pathfinder.Grid;
        int x = grid.XOf(felledTile);
        int y = grid.YOf(felledTile);
        int spacing = regrowth.PlantMinTreeDistance - 1;
        TerrainMap terrain = world.Map.Terrain;
        int reach = Math.Max(regrowth.PlantRadius, regrowth.PlantFarRadius);
        List<(int X0, int Y0, int X1, int Y1)> near = BuildingsNear(sim, world, x, y, reach + regrowth.PlantBuildingDistance);
        var danger = new JobDanger(sim, world, x - reach, y - reach, x + reach, y + reach);
        for (int ring = 0; ring <= reach; ring++)
        {
            // Row by row, left to right: the first hit of a ring has the lowest index.
            for (int ty = y - ring; ty <= y + ring; ty++)
            {
                bool edgeRow = ty == y - ring || ty == y + ring;
                int step = edgeRow || ring == 0 ? 1 : 2 * ring;
                for (int tx = x - ring; tx <= x + ring; tx += step)
                {
                    checkedTiles++;
                    if (!grid.Contains(tx, ty) || !territory.Contains(tx, ty) || terrain.GetBiome(tx, ty) is not (Biome.Meadow or Biome.Forest))
                    {
                        continue;
                    }

                    int index = grid.Index(tx, ty);
                    if (world.Tiles.CanPlant(tx, ty) && world.Tiles.GetRoadClass(tx, ty) == RoadClass.None && grid.IsPassable(tx, ty)
                        && !world.Reservations.IsReserved(ReservationTarget.OfTile(index))
                        && !world.Reservations.IsBanned(holder, ReservationTarget.OfTile(index), sim.Tick)
                        && !world.Tiles.HasTreeWithin(tx, ty, spacing) && !ReservedWithin(world, tx, ty, spacing)
                        && CanApproach(world.Pathfinder, component, tx, ty) && !NextToBuilding(world, tx, ty)
                        && FarFrom(near, tx, ty, regrowth.PlantBuildingDistance)
                        && IsForestLand(world, regrowth, tx, ty) && !danger.Watches(tx, ty))
                    {
                        return index;
                    }
                }
            }
        }

        return -1;
    }

    /// <summary>
    /// True when a sapling on (<paramref name="x"/>, <paramref name="y"/>) belongs to a forest (A1-17): the forest's edge, at least
    /// <see cref="RegrowthBalanceDef.PlantEdgeTrees"/> trees or saplings within <see cref="RegrowthBalanceDef.PlantEdgeRadius"/>
    /// (<see cref="Tiles.TileChanges.CountForestWithin"/>), or, with
    /// <see cref="RegrowthBalanceDef.PlantOnForestGround"/>, forest ground: the map's own tree stood there and was felled. A
    /// meadow far from the trees takes none, while a forest felled to the last tree still grows back where it stood.
    /// </summary>
    public static bool IsForestLand(GameWorld world, RegrowthBalanceDef regrowth, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(regrowth);
        return (regrowth.PlantOnForestGround && world.Map.GetResource(x, y) == ResourceKind.Tree)
            || world.Tiles.CountForestWithin(x, y, regrowth.PlantEdgeRadius, regrowth.PlantEdgeTrees) >= regrowth.PlantEdgeTrees;
    }

    // The footprints (inclusive corners) of the buildings within `reach` (Chebyshev, footprint to tile) of (x, y), in store order.
    private static List<(int X0, int Y0, int X1, int Y1)> BuildingsNear(Simulation sim, GameWorld world, int x, int y, int reach)
    {
        var near = new List<(int, int, int, int)>();
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building b = buildings[i];
            (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
            var rect = (b.X, b.Y, b.X + width - 1, b.Y + height - 1);
            if (DistanceTo(rect, x, y) <= reach)
            {
                near.Add(rect);
            }
        }

        return near;
    }

    // True when (x, y) is at least `distance` (Chebyshev) from every footprint of `near`; always for a distance of 0.
    private static bool FarFrom(List<(int X0, int Y0, int X1, int Y1)> near, int x, int y, int distance)
    {
        foreach ((int, int, int, int) rect in near)
        {
            if (DistanceTo(rect, x, y) < distance)
            {
                return false;
            }
        }

        return true;
    }

    // Chebyshev distance from (x, y) to the nearest tile of the footprint (0 on it).
    private static int DistanceTo((int X0, int Y0, int X1, int Y1) rect, int x, int y) =>
        Math.Max(Math.Max(rect.X0 - x, x - rect.X1), Math.Max(Math.Max(rect.Y0 - y, y - rect.Y1), 0));

    // A tile within `radius` (Chebyshev) of (x, y), the tile itself aside, is reserved: a planter's tile or a node being gathered.
    private static bool ReservedWithin(GameWorld world, int x, int y, int radius)
    {
        for (int ny = Math.Max(0, y - radius); ny <= Math.Min(world.Size - 1, y + radius); ny++)
        {
            for (int nx = Math.Max(0, x - radius); nx <= Math.Min(world.Size - 1, x + radius); nx++)
            {
                if ((nx != x || ny != y) && world.Reservations.IsReserved(ReservationTarget.OfTile((ny * world.Size) + nx)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// The footprint tile of <paramref name="building"/> a resident at (<paramref name="x"/>, <paramref name="y"/>) in
    /// <paramref name="component"/> works next to: among the tiles with a neighbour in the component, the nearest
    /// (squared distance, ties to the lower index); -1 when none can be approached.
    /// </summary>
    /// <remarks>
    /// Step 3a (A1-18): the residents do not come by the building's entrance (<see cref="Entrances"/>). It was tried — a building a built
    /// road touches approached at its door tile — and measured: the full gauge's design bot lost its bound of the gap between milestones
    /// (13.3 days against 8.2) and the quick one a repelled raid, for a walk round the house nobody asked for. The entrance stays what the
    /// ghost snaps to (AX33).
    /// </remarks>
    public static int ApproachTile(ContentCatalog content, GameWorld world, Building building, int x, int y, int component)
    {
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(content, building), building.Rotation);
        int best = -1;
        long bestDistance = long.MaxValue;
        for (int ty = building.Y; ty < building.Y + height; ty++)
        {
            for (int tx = building.X; tx < building.X + width; tx++)
            {
                long dx = tx - x;
                long dy = ty - y;
                long distance = (dx * dx) + (dy * dy);
                if (distance < bestDistance && CanApproach(world.Pathfinder, component, tx, ty))
                {
                    best = (ty * world.Size) + tx;
                    bestDistance = distance;
                }
            }
        }

        return best;
    }

    // A building occupies one of the eight tiles around the tile.
    private static bool NextToBuilding(GameWorld world, int x, int y)
    {
        for (int d = 0; d < PassabilityGrid.DirectionCount; d++)
        {
            int nx = x + PassabilityGrid.DirectionX(d);
            int ny = y + PassabilityGrid.DirectionY(d);
            if ((uint)nx < (uint)world.Size && (uint)ny < (uint)world.Size && world.Tiles.IsOccupied(nx, ny))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when a neighbour of (<paramref name="x"/>, <paramref name="y"/>) belongs to <paramref name="component"/>.</summary>
    public static bool CanApproach(Pathfinder pathfinder, int component, int x, int y)
    {
        PassabilityGrid grid = pathfinder.Grid;
        for (int d = 0; d < PassabilityGrid.DirectionCount; d++)
        {
            int nx = x + PassabilityGrid.DirectionX(d);
            int ny = y + PassabilityGrid.DirectionY(d);
            if (grid.Contains(nx, ny) && pathfinder.Connectivity.GetComponent(grid.Index(nx, ny)) == component)
            {
                return true;
            }
        }

        return false;
    }
}
