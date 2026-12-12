using Core.Content;

namespace Game.Cinema;

/// <summary>A point of the scout's map in the unit square (x right, y down), the same scale on both axes.</summary>
public readonly record struct MapPoint(float X, float Y);

/// <summary>A loop of the way: a circle round the tiles the scout went round again, in the unit square; <see cref="Index"/> the step of the way that closed it.</summary>
public readonly record struct MapLoop(float X, float Y, float Radius, int Index);

/// <summary>
/// The scout's way for the scene «Лагерь найден» (VIS-31), laid in the unit square: <see cref="Way"/> the tiles he passed, oldest first, <see cref="Loops"/>
/// where he went round the same ground again, <see cref="Home"/> and <see cref="Camp"/>, <see cref="LostAt"/> the index in <see cref="Way"/> of the place
/// where an earlier scout lost the track (−1: none: «здесь потерял след»).
/// </summary>
public sealed record FoundMap(IReadOnlyList<MapPoint> Way, IReadOnlyList<MapLoop> Loops, MapPoint Home, MapPoint Camp, int LostAt);

/// <summary>What a camp's sketch draws: a kind of mark at a tile of the layout (offsets from the site's centre).</summary>
public enum SketchKind
{
    /// <summary>A piece of the palisade or wall.</summary>
    Wall = 0,

    /// <summary>A gate.</summary>
    Gate = 1,

    /// <summary>A tower.</summary>
    Tower = 2,

    /// <summary>A hut or a house.</summary>
    Hut = 3,

    /// <summary>The chief's hall.</summary>
    Hall = 4,

    /// <summary>A bonfire.</summary>
    Fire = 5,

    /// <summary>Anything else: a plain square.</summary>
    Other = 6,
}

/// <summary>A mark of the sketch at (<see cref="X"/>, <see cref="Y"/>) tiles from the site's centre.</summary>
public readonly record struct SketchMark(SketchKind Kind, int X, int Y);

/// <summary>
/// The sketch of a camp for the letter «Лагерь найден»: the layout of its template (<c>templates.json</c>), as marks and the links between neighbouring
/// pieces of wall, so the ink can run round the palisade in one stroke.
/// </summary>
public sealed record CampSketch(IReadOnlyList<SketchMark> Marks, IReadOnlyList<(int X1, int Y1, int X2, int Y2)> Links, int Half);

/// <summary>
/// Step 3b wave 3б.17 (VIS-31): the plain rules behind the scene «Лагерь найден»: the length of the scene, the scout's way on the map with its loops, and the
/// sketch of the camp. No Godot (tested); the numbers of timing are in <c>cinema.json scenes</c>.
/// </summary>
public static class FoundSceneRules
{
    /// <summary>[на глаз] Two tiles at most apart count as the same ground.</summary>
    public const int SameGroundTiles = 1;

    /// <summary>[на глаз] A way comes back to its own ground after this many steps at least to make a loop (fewer is the same walk).</summary>
    public const int LoopGapSteps = 6;

    /// <summary>[на глаз] The map's margin round the way, in tiles.</summary>
    public const int MarginTiles = 4;

    /// <summary>Real seconds of the scene when the map is shown (<see cref="CinemaScenes.FoundLength"/>).</summary>
    public static float Length(CinemaScenes scenes, float outSeconds) => scenes.FoundLength(outSeconds);

    /// <summary>
    /// The way <paramref name="path"/> (tiles of a square map of side <paramref name="size"/>) from <paramref name="home"/> to <paramref name="camp"/> in the unit
    /// square; null for a way of no tiles. <paramref name="lostBefore"/>: an earlier scout lost the track — the first tile is where, and the map says so.
    /// </summary>
    public static FoundMap? Layout(IReadOnlyList<int> path, int home, int camp, int size, bool lostBefore)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.Count == 0 || size <= 0)
        {
            return null;
        }

        int minX = home % size, maxX = minX, minY = home / size, maxY = minY;
        foreach (int tile in path.Append(camp))
        {
            minX = Math.Min(minX, tile % size);
            maxX = Math.Max(maxX, tile % size);
            minY = Math.Min(minY, tile / size);
            maxY = Math.Max(maxY, tile / size);
        }

        minX -= MarginTiles;
        minY -= MarginTiles;
        maxX += MarginTiles;
        maxY += MarginTiles;
        float span = Math.Max(maxX - minX, maxY - minY);
        float offsetX = ((span - (maxX - minX)) / 2f) - minX;
        float offsetY = ((span - (maxY - minY)) / 2f) - minY;
        MapPoint At(int tile) => new((((tile % size) + 0.5f) + offsetX) / span, (((tile / size) + 0.5f) + offsetY) / span);
        MapPoint[] way = [.. path.Select(At)];
        var loops = new List<MapLoop>();
        for (int i = LoopGapSteps; i < path.Count; i++)
        {
            int back = -1;
            for (int j = 0; j <= i - LoopGapSteps; j++)
            {
                if (Math.Abs((path[i] % size) - (path[j] % size)) <= SameGroundTiles && Math.Abs((path[i] / size) - (path[j] / size)) <= SameGroundTiles)
                {
                    back = j;
                    break;
                }
            }

            if (back < 0)
            {
                continue;
            }

            // The circle round the tiles of the round (from the first visit to now).
            int lx = path[back] % size, hx = lx, ly = path[back] / size, hy = ly;
            for (int k = back; k <= i; k++)
            {
                lx = Math.Min(lx, path[k] % size);
                hx = Math.Max(hx, path[k] % size);
                ly = Math.Min(ly, path[k] / size);
                hy = Math.Max(hy, path[k] / size);
            }

            float cx = (((lx + hx) / 2f) + 0.5f + offsetX) / span;
            float cy = (((ly + hy) / 2f) + 0.5f + offsetY) / span;
            float radius = (Math.Max(hx - lx, hy - ly) + 2f) / 2f / span;
            loops.Add(new MapLoop(cx, cy, radius, i));
            i += LoopGapSteps; // one circle for the round, not one for each step of it
        }

        return new FoundMap(way, loops, At(home), At(camp), lostBefore ? 0 : -1);
    }

    /// <summary>The sketch of <paramref name="template"/>: its buildings as marks, the walls linked to their neighbours; empty without buildings.</summary>
    public static CampSketch SketchOf(SettlementTemplateDef template)
    {
        ArgumentNullException.ThrowIfNull(template);
        var marks = new List<SketchMark>(template.Buildings.Count);
        var walls = new HashSet<(int, int)>();
        foreach (TemplateBuildingDef b in template.Buildings)
        {
            SketchKind kind = KindOf(b.Building);
            marks.Add(new SketchMark(kind, b.Dx, b.Dy));
            if (kind is SketchKind.Wall)
            {
                walls.Add((b.Dx, b.Dy));
            }
        }

        var links = new List<(int, int, int, int)>();
        foreach ((int x, int y) in walls.OrderBy(w => w.Item2).ThenBy(w => w.Item1))
        {
            if (walls.Contains((x + 1, y)))
            {
                links.Add((x, y, x + 1, y));
            }

            if (walls.Contains((x, y + 1)))
            {
                links.Add((x, y, x, y + 1));
            }
        }

        return new CampSketch(marks, links, SettlementTemplateDef.HalfLayout);
    }

    /// <summary>The kind of mark of a building of a camp layout, by its id.</summary>
    public static SketchKind KindOf(string building) => building switch
    {
        "wall" or "wall_stairs" => SketchKind.Wall,
        "gate" => SketchKind.Gate,
        "tower" => SketchKind.Tower,
        "orc_hall" or "human_hall" => SketchKind.Hall,
        "orc_bonfire" => SketchKind.Fire,
        _ when building.EndsWith("hut", StringComparison.Ordinal) || building == "house" => SketchKind.Hut,
        _ => SketchKind.Other,
    };
}
