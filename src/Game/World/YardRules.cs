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

    /// <summary>Long logs waiting for the saw (beside a sawmill).</summary>
    Logs = 18,

    /// <summary>A sawhorse with a log on it (beside a sawmill).</summary>
    Sawhorse = 19,

    /// <summary>A scarecrow (beside a field).</summary>
    Scarecrow = 20,

    /// <summary>A balk with boundary stones along the x axis (beside a field's top or bottom side).</summary>
    BalkX = 21,

    /// <summary>A balk with boundary stones along the y axis (beside a field's left or right side).</summary>
    BalkY = 22,

    /// <summary>Sheaves of wheat in a stook (beside a field).</summary>
    Sheaves = 23,

    /// <summary>Wooden crates (beside a storage, a mill, a bakery, a market, a stonecutter or a mine).</summary>
    Crates = 24,

    /// <summary>A handcart with hay (beside a storage or a stonecutter; a middling house).</summary>
    Cart = 25,

    /// <summary>Burlap sacks (beside a storage, a mill, a bakery or a market).</summary>
    Sacks = 26,

    /// <summary>Dressed stone blocks (beside a stonecutter or a mine).</summary>
    Stones = 27,

    /// <summary>Hens pecking grain (a middling yard).</summary>
    Hens = 28,

    /// <summary>A mud puddle with a plank across (a poor yard).</summary>
    Mud = 29,

    /// <summary>A well sweep (a rich yard).</summary>
    Sweep = 30,
}

/// <summary>
/// Step 3a (A1-20): whose yard it is — the idea's list «у дома забор, грядка, бочка; у лесопилки брёвна и козлы; у поля пугало и межа; у склада
/// ящики и телега».
/// </summary>
public enum YardKind
{
    /// <summary>A house: the yard follows the prosperity (<see cref="YardTier"/>).</summary>
    House = 0,

    /// <summary>A sawmill: logs, a sawhorse, a woodpile, a chopping block.</summary>
    Lumber = 1,

    /// <summary>A field: a balk, a scarecrow, sheaves, a haystack.</summary>
    Field = 2,

    /// <summary>A storage, a mill, a bakery or a market: crates, sacks, a handcart, a barrel.</summary>
    Goods = 3,

    /// <summary>A stonecutter or a mine: dressed stone, crates, a handcart.</summary>
    Stone = 4,
}

/// <summary>How well off a yard is (step 3a, A1-20): the poor one has a wattle fence and a few things of the trade, the rich one pickets and a garden.</summary>
public enum YardTier
{
    /// <summary>A poor yard: at most <see cref="YardRules.MaxPoor"/> things, a wattle fence, a trough, hay, a block, a woodpile, mud.</summary>
    Poor = 0,

    /// <summary>A middling yard: a fence, beds, barrels, a hen house, a laundry line, hens, a handcart.</summary>
    Modest = 1,

    /// <summary>A rich yard: pickets, flowers, a well with a bucket, a woodshed, bees, a bench, a well sweep.</summary>
    Rich = 2,
}

/// <summary>
/// Q17 (VIS-12), step 3a (A1-20): the yards of the player's houses fill themselves — fences, beds, woodpiles and the like on the free tiles
/// along a house's sides, picked by a hash of the tile and by how well off the house is (the town's prosperity, a little different from house to
/// house by a hash of its place), so the same tile and the same prosperity always show the same thing and nothing is stored. A poor yard is
/// small and plain, a rich one is full and tidy. Step 3a (A1-20, the rest of the idea): the workshops, the fields and the storages have yards
/// of their own things (<see cref="YardKind"/>), thirty items in all. Plain C# without Godot (the tests link it), like <see cref="DecorRules"/>:
/// only the look, it blocks nothing and Core does not know it.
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
        YardItem.Logs => "yard_logs",
        YardItem.Sawhorse => "yard_sawhorse",
        YardItem.Scarecrow => "yard_scarecrow",
        YardItem.BalkX => "yard_balk_x",
        YardItem.BalkY => "yard_balk_y",
        YardItem.Sheaves => "yard_sheaves",
        YardItem.Crates => "yard_crates",
        YardItem.Cart => "yard_cart",
        YardItem.Sacks => "yard_sacks",
        YardItem.Stones => "yard_stones",
        YardItem.Hens => "yard_hens",
        YardItem.Mud => "yard_mud",
        YardItem.Sweep => "yard_sweep",
        _ => string.Empty,
    };

    /// <summary>Most yard items beside a building that is not a house (a workshop, a storage): the work yard is small.</summary>
    public const int MaxWorkYard = 2;

    /// <summary>Most yard items beside a field (its ring is long).</summary>
    public const int MaxField = 3;

    /// <summary>
    /// Whose yard a building of type <paramref name="buildingId"/> and category <paramref name="category"/> has, or null when it has none
    /// (the town hall, the walls, the military and the luxury buildings stand on their own).
    /// </summary>
    public static YardKind? KindOf(string buildingId, string category) => buildingId switch
    {
        "sawmill" => YardKind.Lumber,
        "field" or "wheat_field" => YardKind.Field,
        "storage" or "mill" or "bakery" or "market" => YardKind.Goods,
        "stonecutter" or "mine" => YardKind.Stone,
        _ => category == "housing" ? YardKind.House : null,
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
    /// poor — a wattle fence 26, a woodpile 8, a trough, hay and a block 6 each, mud 8; middling — a fence 16, a bed 11, a woodpile 7, a barrel 7,
    /// a hen house 5, a laundry line 6, hay 3, hens 6, a handcart 4; rich — pickets 22, flowers 12, a well 5, a woodshed 7, bees 5, a bench 5, a bed
    /// 6, a well sweep 5. A fence runs along the house's side (<paramref name="besideLeftOrRight"/> runs it along y); a laundry line and a bench
    /// stand only along x (beside the top and the bottom side), on the other sides they become a bed and flowers.
    /// </summary>
    public static YardItem RollAt(int x, int y, bool besideLeftOrRight, YardTier tier)
    {
        uint roll = Hash(x, y, 0x27D4EB2Fu) % 100;
        return tier switch
        {
            YardTier.Poor => roll switch
            {
                < 26 => besideLeftOrRight ? YardItem.FenceY : YardItem.FenceX,
                < 34 => YardItem.Woodpile,
                < 40 => YardItem.Trough,
                < 46 => YardItem.Haystack,
                < 52 => YardItem.Block,
                < 60 => YardItem.Mud,
                _ => YardItem.None,
            },
            YardTier.Modest => roll switch
            {
                < 16 => besideLeftOrRight ? YardItem.FenceY : YardItem.FenceX,
                < 27 => YardItem.Bed,
                < 34 => YardItem.Woodpile,
                < 41 => YardItem.Barrel,
                < 46 => YardItem.Coop,
                < 52 => besideLeftOrRight ? YardItem.Bed : YardItem.Laundry,
                < 55 => YardItem.Haystack,
                < 61 => YardItem.Hens,
                < 65 => YardItem.Cart,
                _ => YardItem.None,
            },
            _ => roll switch
            {
                < 22 => besideLeftOrRight ? YardItem.PicketY : YardItem.PicketX,
                < 34 => YardItem.Flowers,
                < 39 => YardItem.Well,
                < 46 => YardItem.Shed,
                < 51 => YardItem.Beehive,
                < 56 => besideLeftOrRight ? YardItem.Flowers : YardItem.Bench,
                < 62 => YardItem.Bed,
                < 67 => YardItem.Sweep,
                _ => YardItem.None,
            },
        };
    }

    /// <summary>
    /// The item tile (<paramref name="x"/>, <paramref name="y"/>) gets beside a building of <paramref name="kind"/>: a house as
    /// <see cref="RollAt(int, int, bool, YardTier)"/>; the others, whatever the prosperity, of 100 — a sawmill: logs 22, a sawhorse 16, a
    /// woodpile 12, a chopping block 8; a field: a balk 24 (along the side, like a fence), a scarecrow 14, sheaves 14, hay 6; a storage, a mill,
    /// a bakery or a market: crates 20, sacks 14, a handcart 10, a barrel 10; a stonecutter or a mine: stone 28, crates 12, a handcart 8.
    /// </summary>
    public static YardItem RollAt(int x, int y, bool besideLeftOrRight, YardTier tier, YardKind kind)
    {
        if (kind == YardKind.House)
        {
            return RollAt(x, y, besideLeftOrRight, tier);
        }

        uint roll = Hash(x, y, 0x165667B1u) % 100;
        return kind switch
        {
            YardKind.Lumber => roll switch
            {
                < 22 => YardItem.Logs,
                < 38 => YardItem.Sawhorse,
                < 50 => YardItem.Woodpile,
                < 58 => YardItem.Block,
                _ => YardItem.None,
            },
            YardKind.Field => roll switch
            {
                < 24 => besideLeftOrRight ? YardItem.BalkY : YardItem.BalkX,
                < 38 => YardItem.Scarecrow,
                < 52 => YardItem.Sheaves,
                < 58 => YardItem.Haystack,
                _ => YardItem.None,
            },
            YardKind.Goods => roll switch
            {
                < 20 => YardItem.Crates,
                < 34 => YardItem.Sacks,
                < 44 => YardItem.Cart,
                < 54 => YardItem.Barrel,
                _ => YardItem.None,
            },
            _ => roll switch
            {
                < 28 => YardItem.Stones,
                < 40 => YardItem.Crates,
                < 48 => YardItem.Cart,
                _ => YardItem.None,
            },
        };
    }

    /// <summary>Most yard items beside a building of <paramref name="kind"/> whose house tier is <paramref name="tier"/>.</summary>
    public static int MaxOf(YardKind kind, YardTier tier) => kind switch
    {
        YardKind.House => MaxOf(tier),
        YardKind.Field => MaxField,
        _ => MaxWorkYard,
    };

    /// <summary>
    /// Plans the yards of <paramref name="houses"/> (footprints, in a stable order) into <paramref name="into"/>: the tiles along each
    /// side (not the corners) that <paramref name="free"/> allows, each at most once, at most <see cref="MaxOf(YardTier)"/> per house; how well off a
    /// house's yard is follows <paramref name="permille"/>, the town's prosperity in thousandths (<see cref="HouseWorth"/>).
    /// </summary>
    public static void Plan(IReadOnlyList<(int X, int Y, int Width, int Height)> houses, Func<int, int, bool> free, int permille, List<(int X, int Y, YardItem Item)> into)
    {
        ArgumentNullException.ThrowIfNull(houses);
        Plan([.. houses.Select(h => (h.X, h.Y, h.Width, h.Height, YardKind.House))], free, permille, into);
    }

    /// <summary>
    /// Plans the yards of <paramref name="sites"/> (footprints with whose yard it is, in a stable order) into <paramref name="into"/>: the
    /// tiles along each side (not the corners) that <paramref name="free"/> allows, each at most once and never on another site, at most
    /// <see cref="MaxOf(YardKind, YardTier)"/> per site; a house's yard follows <paramref name="permille"/> (<see cref="HouseWorth"/>), the
    /// others have their own things whatever the prosperity.
    /// </summary>
    public static void Plan(IReadOnlyList<(int X, int Y, int Width, int Height, YardKind Kind)> sites, Func<int, int, bool> free, int permille, List<(int X, int Y, YardItem Item)> into)
    {
        ArgumentNullException.ThrowIfNull(sites);
        ArgumentNullException.ThrowIfNull(free);
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        var taken = new HashSet<(int, int)>();
        foreach ((int hx, int hy, int w, int h, YardKind _) in sites)
        {
            for (int x = hx; x < hx + w; x++)
            {
                for (int y = hy; y < hy + h; y++)
                {
                    taken.Add((x, y));
                }
            }
        }

        foreach ((int hx, int hy, int w, int h, YardKind kind) in sites)
        {
            YardTier tier = TierOf(HouseWorth(permille, hx, hy));
            int most = MaxOf(kind, tier);
            int count = 0;
            foreach ((int x, int y, bool side) in Ring(hx, hy, w, h))
            {
                if (count >= most)
                {
                    break;
                }

                if (taken.Contains((x, y)) || !free(x, y) || RollAt(x, y, side, tier, kind) is not (not YardItem.None and var item))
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
