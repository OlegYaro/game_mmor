namespace Game.World;

/// <summary>Q17 (VIS-12), step 3a (A1-20): what stands in a yard tile beside a house.</summary>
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

    /// <summary>A trough of water (a poor yard).</summary>
    Trough = 5,

    /// <summary>A haystack (a poor yard).</summary>
    Haystack = 6,

    /// <summary>A chopping block with an axe (a poor yard).</summary>
    Block = 7,

    /// <summary>A barrel (a middling yard).</summary>
    Barrel = 8,

    /// <summary>A hen house (a middling yard).</summary>
    Coop = 9,

    /// <summary>A laundry line along the x axis (a middling yard).</summary>
    Laundry = 10,

    /// <summary>A picket fence running along the x axis (a rich yard).</summary>
    PicketX = 11,

    /// <summary>A picket fence running along the y axis (a rich yard).</summary>
    PicketY = 12,

    /// <summary>A flower bed (a rich yard).</summary>
    Flowers = 13,

    /// <summary>A well with a bucket (a rich yard).</summary>
    Well = 14,

    /// <summary>A woodshed (a rich yard).</summary>
    Shed = 15,

    /// <summary>A beehive (a rich yard).</summary>
    Beehive = 16,

    /// <summary>A bench along the x axis (a rich yard).</summary>
    Bench = 17,
}

/// <summary>How well off a yard is (step 3a, A1-20): the poor one has a wattle fence and a few things of the trade, the rich one pickets and a garden.</summary>
public enum YardTier
{
    /// <summary>A poor yard: at most <see cref="YardRules.MaxPoor"/> things, a wattle fence, a trough, hay, a block, a woodpile.</summary>
    Poor = 0,

    /// <summary>A middling yard: a fence, beds, barrels, a hen house, a laundry line.</summary>
    Modest = 1,

    /// <summary>A rich yard: pickets, flowers, a well with a bucket, a woodshed, bees, a bench.</summary>
    Rich = 2,
}

/// <summary>
/// Q17 (VIS-12), step 3a (A1-20): the yards of the player's houses fill themselves — fences, beds, woodpiles and the like on the free tiles
/// along a house's sides, picked by a hash of the tile and by how well off the house is (the town's prosperity, a little different from house to
/// house by a hash of its place), so the same tile and the same prosperity always show the same thing and nothing is stored. A poor yard is
/// small and plain, a rich one is full and tidy. Plain C# without Godot (the tests link it), like <see cref="DecorRules"/>: only the look,
/// it blocks nothing and Core does not know it.
/// </summary>
public static class YardRules
{
    /// <summary>Most yard items beside one house, of any tier.</summary>
    public const int MaxPerHouse = 3;

    /// <summary>Most yard items beside a house in a poor yard.</summary>
    public const int MaxPoor = 2;

    /// <summary>Prosperity (thousandths of its highest) from which a yard is middling; the town hall's second level asks for 450.</summary>
    public const int ModestFrom = 300;

    /// <summary>Prosperity (thousandths of its highest) from which a yard is rich; the town hall's third level asks for 650.</summary>
    public const int RichFrom = 600;

    /// <summary>How far (thousandths) the prosperity must move from the one a yard was last planned with before the plan changes (no flicker at a threshold).</summary>
    public const int Hysteresis = 30;

    /// <summary>How far (thousandths) a house's own hash moves its prosperity either way, so that the yards of a town are not all alike.</summary>
    public const int HouseSpread = 60;

    /// <summary>Art id of each item in the objects atlas (ArtGen's <c>DecorArt</c>), by <see cref="YardItem"/>; empty for none.</summary>
    public static string ArtIdOf(YardItem item) => item switch
    {
        YardItem.FenceX => "yard_fence_x",
        YardItem.FenceY => "yard_fence_y",
        YardItem.Bed => "yard_bed",
        YardItem.Woodpile => "yard_woodpile",
        YardItem.Trough => "yard_trough",
        YardItem.Haystack => "yard_haystack",
        YardItem.Block => "yard_block",
        YardItem.Barrel => "yard_barrel",
        YardItem.Coop => "yard_coop",
        YardItem.Laundry => "yard_laundry",
        YardItem.PicketX => "yard_picket_x",
        YardItem.PicketY => "yard_picket_y",
        YardItem.Flowers => "yard_flowers",
        YardItem.Well => "yard_well",
        YardItem.Shed => "yard_shed",
        YardItem.Beehive => "yard_beehive",
        YardItem.Bench => "yard_bench",
        _ => string.Empty,
    };

    /// <summary>Every art id the yards use.</summary>
    public static IReadOnlyList<string> ArtIds { get; } = [.. Enum.GetValues<YardItem>().Where(i => i != YardItem.None).Select(ArtIdOf)];

    /// <summary>The tier of a yard whose house is worth <paramref name="permille"/> thousandths of the highest prosperity.</summary>
    public static YardTier TierOf(int permille) => permille >= RichFrom ? YardTier.Rich : permille >= ModestFrom ? YardTier.Modest : YardTier.Poor;

    /// <summary>Most yard items beside one house of <paramref name="tier"/>: <see cref="MaxPoor"/> when poor, <see cref="MaxPerHouse"/> otherwise.</summary>
    public static int MaxOf(YardTier tier) => tier == YardTier.Poor ? MaxPoor : MaxPerHouse;

    /// <summary>The prosperity (thousandths) a plan is made with: <paramref name="previous"/> while <paramref name="current"/> is within <see cref="Hysteresis"/> of it.</summary>
    public static int Settle(int previous, int current) => previous >= 0 && Math.Abs(current - previous) < Hysteresis ? previous : current;

    /// <summary>
    /// The prosperity (thousandths) of the house whose footprint starts at (<paramref name="hx"/>, <paramref name="hy"/>) when the town's is
    /// <paramref name="permille"/>: moved up or down by at most <see cref="HouseSpread"/> by a hash of its place, kept in 0..1000.
    /// </summary>
    public static int HouseWorth(int permille, int hx, int hy) => Math.Clamp(permille + (int)(Hash(hx, hy, 0x5BD1E995u) % ((2 * HouseSpread) + 1)) - HouseSpread, 0, 1000);

    /// <summary>
    /// The item tile (<paramref name="x"/>, <paramref name="y"/>) gets beside a house of <paramref name="tier"/>, of 100 (nothing for the rest):
    /// poor — a wattle fence 30, a woodpile 8, a trough, hay and a block 6 each; middling — a fence 18, a bed 12, a woodpile, a barrel 8 each, a
    /// hen house 6, a laundry line 6, hay 4; rich — pickets 24, flowers 14, a well 6, a woodshed 8, bees 5, a bench 5, a bed 6. A fence runs along the
    /// house's side (<paramref name="besideLeftOrRight"/> runs it along y); a laundry line and a bench stand only along x (beside the top and the
    /// bottom side), on the other sides they become a bed and flowers.
    /// </summary>
    public static YardItem RollAt(int x, int y, bool besideLeftOrRight, YardTier tier)
    {
        uint roll = Hash(x, y, 0x27D4EB2Fu) % 100;
        return tier switch
        {
            YardTier.Poor => roll switch
            {
                < 30 => besideLeftOrRight ? YardItem.FenceY : YardItem.FenceX,
                < 38 => YardItem.Woodpile,
                < 44 => YardItem.Trough,
                < 50 => YardItem.Haystack,
                < 56 => YardItem.Block,
                _ => YardItem.None,
            },
            YardTier.Modest => roll switch
            {
                < 18 => besideLeftOrRight ? YardItem.FenceY : YardItem.FenceX,
                < 30 => YardItem.Bed,
                < 38 => YardItem.Woodpile,
                < 46 => YardItem.Barrel,
                < 52 => YardItem.Coop,
                < 58 => besideLeftOrRight ? YardItem.Bed : YardItem.Laundry,
                < 62 => YardItem.Haystack,
                _ => YardItem.None,
            },
            _ => roll switch
            {
                < 24 => besideLeftOrRight ? YardItem.PicketY : YardItem.PicketX,
                < 38 => YardItem.Flowers,
                < 44 => YardItem.Well,
                < 52 => YardItem.Shed,
                < 57 => YardItem.Beehive,
                < 62 => besideLeftOrRight ? YardItem.Flowers : YardItem.Bench,
                < 68 => YardItem.Bed,
                _ => YardItem.None,
            },
        };
    }

    /// <summary>
    /// Plans the yards of <paramref name="houses"/> (footprints, in a stable order) into <paramref name="into"/>: the tiles along each
    /// side (not the corners) that <paramref name="free"/> allows, each at most once, at most <see cref="MaxOf"/> per house; how well off a
    /// house's yard is follows <paramref name="permille"/>, the town's prosperity in thousandths (<see cref="HouseWorth"/>).
    /// </summary>
    public static void Plan(IReadOnlyList<(int X, int Y, int Width, int Height)> houses, Func<int, int, bool> free, int permille, List<(int X, int Y, YardItem Item)> into)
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
            YardTier tier = TierOf(HouseWorth(permille, hx, hy));
            int most = MaxOf(tier);
            int count = 0;
            foreach ((int x, int y, bool side) in Ring(hx, hy, w, h))
            {
                if (count >= most)
                {
                    break;
                }

                if (taken.Contains((x, y)) || !free(x, y) || RollAt(x, y, side, tier) is not (not YardItem.None and var item))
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
    private static uint Hash(int x, int y, uint salt)
    {
        unchecked
        {
            uint h = ((uint)x * 0x9E3779B1u) ^ ((uint)y * 0x85EBCA77u) ^ salt;
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            return h;
        }
    }
}
