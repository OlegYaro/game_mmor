using Core.Buildings;
using Core.Determinism;
using Core.Factions;
using Core.Raids;
using Core.Sim;

namespace Game.World;

/// <summary>
/// The trail a raid left in the town (step 3b wave 3б.3, A2-12): the tiles inside the territory the retreating raiders walked over
/// (<see cref="RaidTrail.TownTiles"/>), ordered from deep in the town out to where they left it.
/// </summary>
/// <param name="Source">The camp the raid came from.</param>
/// <param name="Points">The tiles in walking order: the first is deepest in the town, the last (<see cref="EndX"/>, <see cref="EndY"/>) the one nearest the way out.</param>
/// <param name="EndX">Column of the last tile.</param>
/// <param name="EndY">Row of the last tile.</param>
/// <param name="DirX">X of the unit vector, in tile units, the raiders walked off along at the end of the stretch.</param>
/// <param name="DirY">Y of the same vector.</param>
/// <param name="Side">The side of the town the raiders left towards (the eight winds, north towards row 0).</param>
/// <param name="Strength">1 for a fresh trail, falling to 0 over <see cref="RaidTrailRules.FadeHours"/> game hours (then it is gone).</param>
/// <param name="LaidTick">The tick the raid turned to retreat.</param>
public readonly record struct TownTrail(
    int Source,
    IReadOnlyList<(int X, int Y)> Points,
    int EndX,
    int EndY,
    float DirX,
    float DirY,
    CompassDirection Side,
    float Strength,
    long LaidTick);

/// <summary>One footprint of the town trail, in tile units; the unit vector (<see cref="DirX"/>, <see cref="DirY"/>) is the way the foot points.</summary>
public readonly record struct TrailPrint(float X, float Y, float DirX, float DirY, bool Left);

/// <summary>
/// Step 3b wave 3б.3 (A2-12): what the town shows of the way the last raid left by, only the view. Core keeps the tiles the retreating
/// raiders walked over (<see cref="RaidTrail.TownTiles"/>, 64 at most, every few tiles); this reads them back, orders them from the heart of the
/// town to the way out, lays footprints along them and says which side they lead to («Следы уходят на северо-восток»). The trail fades over
/// <see cref="FadeHours"/> game hours. Godot-free, so it is tested; the prints are fixed by the seed, so a reload shows the same trail.
/// </summary>
public static class RaidTrailRules
{
    /// <summary>[на глаз] Game hours the trail stays in the town; it fades the whole time (decision 9 of the plan: two days).</summary>
    public const int FadeHours = 48;

    /// <summary>[на глаз] Two consecutive tiles of the trail this far apart or nearer (Chebyshev, tiles) are joined by a line of prints.</summary>
    public const int LinkTiles = 9;

    /// <summary>[на глаз] One stride along the trail, in tiles.</summary>
    public const float StrideTiles = 0.6f;

    /// <summary>[на глаз] How far a foot falls to the side of the line, in tiles.</summary>
    public const float FootSideTiles = 0.16f;

    /// <summary>[на глаз] How far a print may wander off its place, in tiles.</summary>
    public const float WanderTiles = 0.1f;

    /// <summary>[на глаз] Prints of a lone tile with nothing near it: a few steps heading for the way out.</summary>
    public const int StubPrints = 4;

    private const ulong PrintSalt = 0x7A11_B00F_0000_0003UL;

    /// <summary>
    /// The town trail of the last raid at the tick of <paramref name="sim"/>, or null: no raid retreated through the town, the trail
    /// kept no tile (everybody fell where they stood) or it has faded.
    /// </summary>
    public static TownTrail? Of(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || Construction.GetTerritory(sim) is not { } home)
        {
            return null;
        }

        RaidTrail? newest = null;
        foreach (RaidTrail trail in world.Factions.Trails.All)
        {
            if (trail.Leg == TrailLeg.Retreat && trail.TownTileList.Count > 0 && (newest is null || trail.Id > newest.Id))
            {
                newest = trail;
            }
        }

        if (newest is null)
        {
            return null;
        }

        long ticksPerHour = Math.Max(1L, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        return Build(newest.TownTileList, world.Size, home.CenterX, home.CenterY, ExitTileOf(world, newest), newest.Source, newest.LaidTick, sim.Tick, ticksPerHour);
    }

    /// <summary>
    /// The town trail of <paramref name="tiles"/> (indexes on a map of <paramref name="size"/> tiles a side) for a town centred on
    /// (<paramref name="homeX"/>, <paramref name="homeY"/>), the raiders leaving by tile <paramref name="exit"/> (negative: unknown, the way
    /// out is then the side the farthest tile lies on); null for no tile or a faded trail.
    /// </summary>
    public static TownTrail? Build(IReadOnlyList<int> tiles, int size, int homeX, int homeY, int exit, int source, long laidTick, long now, long ticksPerHour)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        float strength = StrengthAt(laidTick, now, ticksPerHour);
        if (tiles.Count == 0 || size <= 0 || strength <= 0f)
        {
            return null;
        }

        bool known = exit >= 0 && exit < size * size;
        (int ex, int ey) = known ? (exit % size, exit / size) : (homeX, homeY);
        var points = new List<(int X, int Y)>(tiles.Count);
        foreach (int tile in tiles)
        {
            points.Add((tile % size, tile / size));
        }

        // From deep in the town to the way out: farthest from the exit first (the exit unknown: nearest to the heart of the town first).
        // The tile index (row, then column) breaks a tie, so the order never depends on the sort.
        points.Sort((a, b) =>
        {
            long da = DistanceSquared(a, ex, ey);
            long db = DistanceSquared(b, ex, ey);
            int order = known ? db.CompareTo(da) : da.CompareTo(db);
            return order != 0 ? order : a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X);
        });
        (int endX, int endY) = points[^1];
        (float dx, float dy) = known ? (ex - endX, ey - endY) : (endX - homeX, endY - homeY);
        float length = MathF.Sqrt((dx * dx) + (dy * dy));
        if (length < 0.5f)
        {
            // At the exit itself (or no exit): away from the heart of the town.
            (dx, dy) = (endX - homeX, endY - homeY);
            length = MathF.Sqrt((dx * dx) + (dy * dy));
        }

        (float ux, float uy) = length < 1e-3f ? (0f, -1f) : (dx / length, dy / length);
        (long sx, long sy) = known ? (ex - homeX, ey - homeY) : (endX - homeX, endY - homeY);
        return new TownTrail(source, points, endX, endY, ux, uy, RaidParty.DirectionOf(sx, sy), strength, laidTick);
    }

    /// <summary>
    /// Step 4 wave 4.1 (AX48 (б)): the last raid left a trail in the town to look at (<see cref="Of"/> is not null); a raid beaten to the
    /// last man leaves none, and the result's hint «посмотрите, куда ушли налётчики» is then not shown.
    /// </summary>
    public static bool HasTownTrail(Simulation sim) => Of(sim) is not null;

    /// <summary>
    /// Step 4 wave 4.1 (AX48 (в)): the index in <see cref="TownTrail.Points"/> of the tile the trail's sign stands at — the last one in
    /// walking order the player has explored (<paramref name="explored"/> of column and row), so the sign never floats over the fog; -1
    /// when none of them is explored (then there is no sign).
    /// </summary>
    public static int SignIndex(in TownTrail trail, Func<int, int, bool> explored)
    {
        ArgumentNullException.ThrowIfNull(explored);
        for (int i = (trail.Points?.Count ?? 0) - 1; i >= 0; i--)
        {
            if (explored(trail.Points![i].X, trail.Points[i].Y))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>1 at <paramref name="laidTick"/>, falling evenly to 0 after <see cref="FadeHours"/> game hours; 0 for a trail from the future (a load).</summary>
    public static float StrengthAt(long laidTick, long now, long ticksPerHour)
    {
        long age = now - laidTick;
        long fade = FadeHours * Math.Max(1L, ticksPerHour);
        return age < 0 || age >= fade ? 0f : 1f - ((float)age / fade);
    }

    /// <summary>
    /// The footprints of <paramref name="trail"/>, from the deepest tile out, the same for the same <paramref name="seed"/>: a line of prints
    /// between every two tiles that lie within <see cref="LinkTiles"/>, a short stub from a tile with no neighbour in reach, and the stride of
    /// the last tile out towards the way out.
    /// </summary>
    public static List<TrailPrint> PrintsOf(in TownTrail trail, ulong seed)
    {
        var prints = new List<TrailPrint>(trail.Points.Count * 8);
        ulong key = SplitMix64.Mix(seed ^ PrintSalt ^ (ulong)trail.LaidTick);
        int n = 0;
        for (int i = 0; i < trail.Points.Count; i++)
        {
            (int ax, int ay) = trail.Points[i];
            bool last = i == trail.Points.Count - 1;
            (float dx, float dy) = last ? (trail.DirX, trail.DirY) : (trail.Points[i + 1].X - ax, trail.Points[i + 1].Y - ay);
            float length = MathF.Sqrt((dx * dx) + (dy * dy));
            bool linked = !last && Math.Max(Math.Abs(dx), Math.Abs(dy)) <= LinkTiles && length > 0.01f;
            (float ux, float uy) = length < 1e-3f ? (trail.DirX, trail.DirY) : (dx / length, dy / length);
            int count = linked ? Math.Max(2, (int)(length / StrideTiles)) : StubPrints;
            for (int s = 0; s < count; s++)
            {
                ulong r = SplitMix64.Mix(key + (ulong)n);
                bool left = n % 2 == 0;
                float along = s * StrideTiles;
                float side = (left ? -FootSideTiles : FootSideTiles) + Wander(r);
                float slip = Wander(r >> 16);
                prints.Add(new TrailPrint(
                    ax + (ux * (along + slip)) - (uy * side),
                    ay + (uy * (along + slip)) + (ux * side),
                    ux,
                    uy,
                    left));
                n++;
            }
        }

        return prints;
    }

    /// <summary>The key of the words of a side («север», «северо-восток», …), shared with the raid's warning.</summary>
    public static string SideKey(CompassDirection side) => side switch
    {
        CompassDirection.North => "direction.north",
        CompassDirection.NorthEast => "direction.north_east",
        CompassDirection.East => "direction.east",
        CompassDirection.SouthEast => "direction.south_east",
        CompassDirection.South => "direction.south",
        CompassDirection.SouthWest => "direction.south_west",
        CompassDirection.West => "direction.west",
        _ => "direction.north_west",
    };

    // The tile the raiders left the town by: where its party walked off (the live record), the first mark of the way back, the last raid's entry.
    private static int ExitTileOf(GameWorld world, RaidTrail trail)
    {
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Id == trail.Party && party.EntryTile >= 0)
            {
                return party.EntryTile;
            }
        }

        if (trail.Marks.Count > 0)
        {
            return trail.Marks[0].Tile;
        }

        return world.Factions.LastRaid is { } last && last.Source == trail.Source ? last.EntryTile : -1;
    }

    private static long DistanceSquared((int X, int Y) a, int x, int y)
    {
        long dx = a.X - x;
        long dy = a.Y - y;
        return (dx * dx) + (dy * dy);
    }

    // A wander of ±WanderTiles from 16 bits of r.
    private static float Wander(ulong r) => (((r & 0xFFFF) / 65535f) - 0.5f) * 2f * WanderTiles;
}
