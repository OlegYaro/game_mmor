using Core.Buildings;
using Core.Content;
using Core.Factions;
using Core.Logging;
using Core.Pathfinding;
using Core.Residents;
using Core.Sim;
using Core.Travel;

namespace Core.Raids;

/// <summary>
/// The war paths of the camps and the way a raid comes along them (concept rework step 3b, WLD-11, VIS-25; <see cref="WarPathDef"/>,
/// <see cref="WarPaths"/>): where it enters the map, how long it marches, where its fighters appear and leave.
/// </summary>
/// <remarks>
/// <para><b>The path.</b> A camp's first raid plans its way over the coarse graph of the world travel (<see cref="TravelRoute"/>, cells of
/// <see cref="TravelBalanceDef.CellTiles"/>) from the camp to the meeting tile next to the town's center nearest to the camp, and the camp keeps
/// it (<see cref="PathOf"/>); every later raid of the camp walks the same path. The tiles are not written into the map: a war path is state, not
/// ground ([предложение], P-307).</para>
/// <para><b>The entry.</b> Walking the path from the camp, the first tile within <c>territory radius + </c><see cref="RaidBalanceDef.EntryMarginTiles"/>
/// of the center is where it crosses into the town's land (<see cref="TryCrossing"/>); the entry tile is the nearest tile to it that is passable and
/// reaches a meeting tile, as before (<see cref="RaidParty"/>). So a path that bends around a lake enters from the side, not on the line from the
/// center to the camp. Without a path (no route, no data) the raid comes along the straight line, as before.</para>
/// <para><b>The march</b> takes the octile length of the way (<see cref="Outward"/>: the entry, the crossing, the path back to the camp) times
/// <see cref="RaidBalanceDef.StrategicTicksPerTile"/>, slower in a slow season (<see cref="MarchTicks(Simulation, IReadOnlyList{int}, int)"/>);
/// the survivors walk the same way home.</para>
/// <para><b>The approach</b> (VIS-25, <see cref="ApproachOf"/>): the fighters appear <see cref="RaidBalanceDef.ApproachTiles"/> further out than the
/// entry along that way (at the arrival tick of old), walk in, and leave the map there.</para>
/// <para><b>Wear.</b> A raid decided on the path adds <see cref="WarPathDef.WearPerRaid"/>, every survivor home <see cref="WarPathDef.WearPerSurvivor"/>;
/// a path no raid walked for <see cref="WarPathDef.FadeDays"/> whole days is forgotten (checked every game hour, <see cref="FadeHour"/>). A worn path
/// (<see cref="WarPathDef.WornAt"/>) helps the scout who reads a mark on it (<see cref="IsOnWornPath"/>, <see cref="TrackingDef.WarPathBonusPermille"/>).</para>
/// <para>Integers only; ties by tile index; no random numbers.</para>
/// </remarks>
public static class WarPathRules
{
    private const int Permille = 1000;

    // TravelRoute.Length counts this much per straight tile.
    private const int LengthPerTile = 10;

    /// <summary>
    /// The path a raid of <paramref name="origin"/> walks now (see the class remarks): the camp's own while it still crosses into the land within
    /// <paramref name="reach"/> of the center of <paramref name="territory"/>, else a newly planned one (not kept yet: <see cref="OnRaid"/> keeps it);
    /// null without the data or a route.
    /// </summary>
    public static WarPath? PathOf(Simulation sim, GameWorld world, SettlementRecord origin, Territory territory, long reach)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        if (sim.Content.Raids.WarPaths is null)
        {
            return null;
        }

        if (world.Factions.WarPaths.TryGet(origin.Id, out WarPath kept) && TryCrossing(kept.Nodes, world.Size, territory, reach, out _, out _))
        {
            return kept;
        }

        return TryPlan(sim, world, origin, out int[] nodes) && TryCrossing(nodes, world.Size, territory, reach, out _, out _)
            ? new WarPath(origin.Id, nodes, 0, sim.Tick)
            : null;
    }

    /// <summary>
    /// Plans the way of camp <paramref name="origin"/> to the town (see the class remarks): from the camp's tile (or the nearest tile of the goal's
    /// component within a travel cell) to the meeting tile next to the center nearest to the camp (squared distance, then tile index). False without
    /// a center, a tile to start from or a route.
    /// </summary>
    public static bool TryPlan(Simulation sim, GameWorld world, SettlementRecord origin, out int[] nodes)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        nodes = [];
        int size = world.Size;
        int camp = (origin.Y * size) + origin.X;
        ConnectivityMap connectivity = world.Pathfinder.Connectivity;
        int goal = -1;
        long best = long.MaxValue;
        foreach (int tile in Arrivals.MeetingTiles(sim))
        {
            long d = Squared((tile % size) - origin.X, (tile / size) - origin.Y);
            if (connectivity.GetComponent(tile) != ConnectivityMap.NoComponent && (d < best || (d == best && tile < goal)))
            {
                (goal, best) = (tile, d);
            }
        }

        if (goal < 0)
        {
            return false;
        }

        int component = connectivity.GetComponent(goal);
        int cell = Math.Max(1, sim.Content.Travel.CellTiles);
        int start = camp;
        if (connectivity.GetComponent(camp) != component)
        {
            List<int> near = TravelRoute.FreeTilesAround(world, camp, component, 1, cell);
            if (near.Count == 0)
            {
                return false;
            }

            start = near[0];
        }

        if (!TravelRoute.TryPlan(world, start, goal, cell, out int[] route, out _) || route.Length < 2)
        {
            return false;
        }

        nodes = route;
        return true;
    }

    /// <summary>
    /// Where the way <paramref name="nodes"/> (from the camp's end) first comes within <paramref name="reach"/> tiles (Euclidean) of the center of
    /// <paramref name="territory"/>: <paramref name="crossing"/> is that tile (on the segment that enters, a tile at a time), <paramref name="inside"/>
    /// the index of the first node within reach. False when the way never comes that close.
    /// </summary>
    public static bool TryCrossing(IReadOnlyList<int> nodes, int size, Territory territory, long reach, out int crossing, out int inside)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        long most = reach * reach;
        for (int i = 0; i < nodes.Count; i++)
        {
            if (Squared((nodes[i] % size) - territory.CenterX, (nodes[i] / size) - territory.CenterY) > most)
            {
                continue;
            }

            inside = i;
            crossing = nodes[i];
            if (i == 0)
            {
                return true;
            }

            (int ax, int ay, int bx, int by) = (nodes[i - 1] % size, nodes[i - 1] / size, nodes[i] % size, nodes[i] / size);
            int steps = Math.Max(1, Math.Max(Math.Abs(bx - ax), Math.Abs(by - ay)));
            for (int step = 1; step <= steps; step++)
            {
                int x = ax + (int)((long)(bx - ax) * step / steps);
                int y = ay + (int)((long)(by - ay) * step / steps);
                if (Squared(x - territory.CenterX, y - territory.CenterY) <= most)
                {
                    crossing = (y * size) + x;
                    return true;
                }
            }

            return true;
        }

        crossing = -1;
        inside = -1;
        return false;
    }

    /// <summary>
    /// The way of a raid between the town and its camp, from the town's end: <paramref name="entry"/>, <paramref name="crossing"/>, the nodes of the
    /// path before <paramref name="inside"/> back to the camp's end, and <paramref name="campTile"/>; a tile twice in a row once.
    /// </summary>
    public static List<int> Outward(IReadOnlyList<int> nodes, int inside, int crossing, int entry, int campTile)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        var way = new List<int>(inside + 3) { entry };
        Append(way, crossing);
        for (int i = Math.Min(inside, nodes.Count) - 1; i >= 0; i--)
        {
            Append(way, nodes[i]);
        }

        Append(way, campTile);
        return way;
    }

    /// <summary>
    /// The way of a raid of camp <paramref name="source"/> that entered at <paramref name="entry"/> along the camp's war path (<see cref="Outward"/>),
    /// or null without a path, a territory or a camp, or when the path does not cross into the land.
    /// </summary>
    public static List<int>? OutwardOf(Simulation sim, GameWorld world, int source, int entry)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        if (entry < 0 || !world.Factions.WarPaths.TryGet(source, out WarPath path) || Construction.GetTerritory(sim) is not { } territory
            || !StrategicSettlements.TryGet(world, source, out SettlementRecord camp)
            || !TryCrossing(path.Nodes, world.Size, territory, territory.Radius + (long)sim.Content.Raids.EntryMarginTiles, out int crossing, out int inside))
        {
            return null;
        }

        return Outward(path.Nodes, inside, crossing, entry, (camp.Y * world.Size) + camp.X);
    }

    /// <summary>
    /// Ticks of the march along <paramref name="way"/>: its octile length (<see cref="TravelRoute.Length"/>) times
    /// <see cref="RaidBalanceDef.StrategicTicksPerTile"/>, slower in a slow season (<see cref="SeasonDef.TravelPermille"/>).
    /// </summary>
    public static long MarchTicks(Simulation sim, IReadOnlyList<int> way, int size)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(way);
        return TravelRoute.Length(way, size) * sim.Content.Raids.StrategicTicksPerTile * Permille
            / ((long)LengthPerTile * Math.Max(1, Economy.Seasons.TravelPermille(sim)));
    }

    /// <summary>
    /// Ticks a raid of camp <paramref name="source"/> that entered at <paramref name="entry"/> marches between the two: along the camp's war path
    /// (<see cref="OutwardOf"/>), else the straight line (<see cref="RaidParty.TravelTicks"/>).
    /// </summary>
    public static long MarchTicks(Simulation sim, GameWorld world, int source, int entry)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        return OutwardOf(sim, world, source, entry) is { } way ? MarchTicks(sim, way, world.Size) : RaidParty.TravelTicks(sim, world, source, entry);
    }

    /// <summary>
    /// Where the fighters of a raid that enters at <paramref name="entry"/> along <paramref name="way"/> (from the town's end) appear and leave (see the
    /// class remarks): the tile of the way <see cref="RaidBalanceDef.ApproachTiles"/> further out (the camp's end when the way is shorter) — or, when
    /// that tile is impassable or cut off from the entry in the raiders' path search, the next tile of the way towards the entry that is not. -1
    /// (at the entry) without approach tiles, without a way, or when no tile of it short of the entry will do.
    /// </summary>
    public static int ApproachOf(Simulation sim, GameWorld world, IReadOnlyList<int> way, int entry)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(way);
        int tiles = sim.Content.Raids.ApproachTiles;
        long whole = way.Count < 2 ? 0 : TravelRoute.Length(way, world.Size);
        if (tiles <= 0 || entry < 0 || whole <= 0)
        {
            return -1;
        }

        Pathfinder ai = world.PathfinderFor(PathSide.Ai);
        int tried = -1;
        for (long back = tiles; back >= 1; back--)
        {
            int tile = TravelRoute.TileAt(way, world.Size, back * LengthPerTile, whole);
            if (tile == tried || tile == entry)
            {
                continue;
            }

            tried = tile;
            if (ai.Grid.IsPassable(tile) && ai.IsReachable(entry, tile))
            {
                return tile;
            }
        }

        return -1;
    }

    /// <summary>True when <paramref name="path"/> is worn: <see cref="WarPathDef.WornAt"/> or more.</summary>
    public static bool IsWorn(WarPathDef rules, WarPath path)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(path);
        return path.Wear >= rules.WornAt;
    }

    /// <summary>
    /// True when <paramref name="tile"/> lies on the worn war path of camp <paramref name="source"/>: within half a travel cell (Chebyshev) of one
    /// of its tiles — where a trail laid along it puts its marks.
    /// </summary>
    public static bool IsOnWornPath(Simulation sim, GameWorld world, int source, int tile)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        if (sim.Content.Raids.WarPaths is not { } rules || tile < 0 || !world.Factions.WarPaths.TryGet(source, out WarPath path) || !IsWorn(rules, path))
        {
            return false;
        }

        int size = world.Size;
        int near = Math.Max(1, sim.Content.Travel.CellTiles / 2);
        foreach (int node in path.Nodes)
        {
            if (Math.Max(Math.Abs((node % size) - (tile % size)), Math.Abs((node / size) - (tile / size))) <= near)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A raid of the path's camp is decided now along <paramref name="path"/>: the camp keeps it, worn by <see cref="WarPathDef.WearPerRaid"/>.</summary>
    internal static void OnRaid(Simulation sim, GameWorld world, WarPath path)
    {
        if (sim.Content.Raids.WarPaths is not { } rules)
        {
            return;
        }

        bool fresh = !world.Factions.WarPaths.TryGet(path.Source, out WarPath kept) || !ReferenceEquals(kept, path);
        world.Factions.WarPaths.Set(path with { Wear = Worn(path.Wear, rules.WearPerRaid), LastUsedTick = sim.Tick });
        if (fresh)
        {
            sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "Camp {camp} treads a war path of {tiles} tiles to the town",
                LogField.Of("camp", path.Source), LogField.Of("tiles", path.Nodes.Count));
        }
    }

    /// <summary>The <paramref name="survivors"/> of a raid of camp <paramref name="source"/> are home: its path wears by <see cref="WarPathDef.WearPerSurvivor"/> each.</summary>
    internal static void OnHome(Simulation sim, GameWorld world, int source, int survivors)
    {
        if (sim.Content.Raids.WarPaths is { } rules && world.Factions.WarPaths.TryGet(source, out WarPath path))
        {
            world.Factions.WarPaths.Set(path with { Wear = Worn(path.Wear, (long)rules.WearPerSurvivor * Math.Max(0, survivors)), LastUsedTick = sim.Tick });
        }
    }

    /// <summary>The hourly part (from <see cref="FactionRules"/>): the paths no raid walked for <see cref="WarPathDef.FadeDays"/> whole days are forgotten.</summary>
    internal static void FadeHour(Simulation sim, GameWorld world)
    {
        if (sim.Content.Raids.WarPaths is not { } rules || world.Factions.WarPaths.IsDefault)
        {
            return;
        }

        long fade = (long)rules.FadeDays * sim.Calendar.TicksPerDay;
        int gone = world.Factions.WarPaths.RemoveWhere(p => sim.Tick - p.LastUsedTick >= fade);
        if (gone > 0)
        {
            sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "{count} war paths fade: no raid walked them for {days} days",
                LogField.Of("count", gone), LogField.Of("days", rules.FadeDays));
        }
    }

    private static int Worn(int wear, long more) => (int)Math.Min(int.MaxValue, wear + Math.Max(0, more));

    private static void Append(List<int> way, int tile)
    {
        if (tile >= 0 && way[^1] != tile)
        {
            way.Add(tile);
        }
    }

    private static long Squared(long dx, long dy) => (dx * dx) + (dy * dy);
}
