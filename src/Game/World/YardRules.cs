namespace Game.World;

/// <summary>Q17 (VIS-12): what stands in a yard tile beside a house.</summary>
public enum YardItem
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>A wattle fence running along the x axis of the map (beside a house's top or bottom side).</summary>
    FenceX = 1,

    /// <summary>A wattle fence running along the y axis (beside a house's left or right side).</summary>
    FenceY = 2,

    /// <summary>A garden bed.</summary>
    Bed = 3,

    /// <summary>A woodpile.</summary>
    Woodpile = 4,
}

/// <summary>
/// Q17 (VIS-12): the yards of the player's houses fill themselves — wattle fences, garden beds and woodpiles on the free tiles along a
/// house's sides, picked by a hash of the tile, so the same tile always shows the same thing and nothing is stored. Plain C# without
/// Godot (the tests link it), like <see cref="DecorRules"/>: only the look, it blocks nothing and Core does not know it.
/// </summary>
public static class YardRules
{
    /// <summary>Most yard items beside one house.</summary>
    public const int MaxPerHouse = 3;

    /// <summary>Art id of each item in the objects atlas (ArtGen's <c>DecorArt</c>), by <see cref="YardItem"/>; empty for none.</summary>
    public static string ArtIdOf(YardItem item) => item switch
    {
        YardItem.FenceX => "yard_fence_x",
        YardItem.FenceY => "yard_fence_y",
        YardItem.Bed => "yard_bed",
        YardItem.Woodpile => "yard_woodpile",
        _ => string.Empty,
    };

    /// <summary>Every art id the yards use.</summary>
    public static IReadOnlyList<string> ArtIds { get; } = [ArtIdOf(YardItem.FenceX), ArtIdOf(YardItem.FenceY), ArtIdOf(YardItem.Bed), ArtIdOf(YardItem.Woodpile)];

    /// <summary>
    /// The item tile (<paramref name="x"/>, <paramref name="y"/>) gets beside a house, of 100: a bed 14, a woodpile 10, a fence 22
    /// (along the house's side: <paramref name="besideLeftOrRight"/> runs it along y), nothing otherwise.
    /// </summary>
    public static YardItem RollAt(int x, int y, bool besideLeftOrRight)
    {
        uint roll = Hash(x, y) % 100;
        return roll switch
        {
            < 14 => YardItem.Bed,
            < 24 => YardItem.Woodpile,
            < 46 => besideLeftOrRight ? YardItem.FenceY : YardItem.FenceX,
            _ => YardItem.None,
        };
    }

    /// <summary>
    /// Plans the yards of <paramref name="houses"/> (footprints, in a stable order) into <paramref name="into"/>: the tiles along each
    /// side (not the corners) that <paramref name="free"/> allows, each at most once, at most <see cref="MaxPerHouse"/> per house.
    /// </summary>
    public static void Plan(IReadOnlyList<(int X, int Y, int Width, int Height)> houses, Func<int, int, bool> free, List<(int X, int Y, YardItem Item)> into)
    {
        ArgumentNullException.ThrowIfNull(houses);
        ArgumentNullException.ThrowIfNull(free);
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        var taken = new HashSet<(int, int)>();
        foreach ((int hx, int hy, int w, int h) in houses)
        {
            for (int x = hx; x < hx + w; x++)
            {
                for (int y = hy; y < hy + h; y++)
                {
                    taken.Add((x, y));
                }
            }
        }

        foreach ((int hx, int hy, int w, int h) in houses)
        {
            int count = 0;
            foreach ((int x, int y, bool side) in Ring(hx, hy, w, h))
            {
                if (count >= MaxPerHouse)
                {
                    break;
                }

                if (taken.Contains((x, y)) || !free(x, y) || RollAt(x, y, side) is not (not YardItem.None and var item))
                {
                    continue;
                }

                taken.Add((x, y));
                into.Add((x, y, item));
                count++;
            }
        }
    }

    // The tiles along the four sides of a footprint, without its corners: above, below, left, right; true for the left and right sides.
    private static IEnumerable<(int X, int Y, bool Side)> Ring(int x, int y, int w, int h)
    {
        for (int i = x; i < x + w; i++)
        {
            yield return (i, y - 1, false);
            yield return (i, y + h, false);
        }

        for (int j = y; j < y + h; j++)
        {
            yield return (x - 1, j, true);
            yield return (x + w, j, true);
        }
    }

    // A small integer hash of the tile (salted apart from the decor's), the same on every machine.
    private static uint Hash(int x, int y)
    {
        unchecked
        {
            uint h = ((uint)x * 0x9E3779B1u) ^ ((uint)y * 0x85EBCA77u) ^ 0x27D4EB2Fu;
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            return h;
        }
    }
}
