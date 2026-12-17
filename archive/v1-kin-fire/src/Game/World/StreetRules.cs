namespace Game.World;

/// <summary>What a pen holds.</summary>
public enum PenKind
{
    /// <summary>Sheep.</summary>
    Sheep = 0,

    /// <summary>A pig and its kin.</summary>
    Pig = 1,
}

/// <summary>
/// Q21 (VIS-16, «улица живёт»): where the street life of a town goes — children playing in front of some houses, the dog at the
/// storage, a pen of sheep or pigs beside some fields — and how a barrow or a cart picks its way along the trails and roads. Picked by
/// hashes of the tiles, so the same town always looks the same and nothing is stored. Plain C# without Godot (the tests link it),
/// like <see cref="YardRules"/>: only the look, it blocks nothing and Core does not know it.
/// </summary>
public static class StreetRules
{
    /// <summary>One house in this many has children playing in front of it.</summary>
    public const int PlayRarity = 3;

    /// <summary>One field in this many has a pen beside it.</summary>
    public const int PenRarity = 2;

    /// <summary>One lane tile in this many may start a barrow or a cart.</summary>
    public const int LaneRarity = 5;

    /// <summary>Of this many turns at a crossing, all but one keep straight on when they can.</summary>
    public const int StraightOdds = 4;

    /// <summary>Most children's games in sight (two children each).</summary>
    public const int MaxPlaySpots = 3;

    /// <summary>Children in one game.</summary>
    public const int ChildrenPerSpot = 2;

    /// <summary>Most dogs in sight (one per storage).</summary>
    public const int MaxDogs = 2;

    /// <summary>Most pens in sight.</summary>
    public const int MaxPens = 3;

    /// <summary>Most barrows in sight.</summary>
    public const int MaxBarrows = 3;

    /// <summary>Most carts in sight.</summary>
    public const int MaxCarts = 2;

    /// <summary>
    /// The tile in front of a house (<paramref name="x"/>, <paramref name="y"/>, <paramref name="width"/> × <paramref name="height"/>)
    /// where its children play, or null when the house has none (one in <see cref="PlayRarity"/>) or no front tile is free.
    /// </summary>
    public static (int X, int Y)? PlaySpot(int x, int y, int width, int height, Func<int, int, bool> free)
    {
        ArgumentNullException.ThrowIfNull(free);
        return Hash(x, y, 31) % PlayRarity != 0 ? null : FrontTile(x, y, width, height, free, 32);
    }

    /// <summary>The tile in front of a storage where its dog lives, or null when none is free.</summary>
    public static (int X, int Y)? DogSpot(int x, int y, int width, int height, Func<int, int, bool> free)
    {
        ArgumentNullException.ThrowIfNull(free);
        return FrontTile(x, y, width, height, free, 33);
    }

    /// <summary>
    /// The top tile of a 2×2 pen beside a field (<paramref name="x"/>, <paramref name="y"/>, <paramref name="width"/> ×
    /// <paramref name="height"/>) and what it holds, or null when the field has none (one in <see cref="PenRarity"/>) or no side has
    /// four free tiles. The sides are tried in an order picked by the field's hash.
    /// </summary>
    public static (int X, int Y, PenKind Kind)? PenSite(int x, int y, int width, int height, Func<int, int, bool> free)
    {
        ArgumentNullException.ThrowIfNull(free);
        uint hash = Hash(x, y, 34);
        if (hash % PenRarity != 0)
        {
            return null;
        }

        (int X, int Y)[] sides = [(x + width, y), (x, y + height), (x - StreetAtlasLayout.PenTiles, y), (x, y - StreetAtlasLayout.PenTiles)];
        int first = (int)((hash >> 4) % (uint)sides.Length);
        PenKind kind = (hash >> 8) % 3 == 0 ? PenKind.Pig : PenKind.Sheep;
        for (int k = 0; k < sides.Length; k++)
        {
            (int px, int py) = sides[(first + k) % sides.Length];
            if (free(px, py) && free(px + 1, py) && free(px, py + 1) && free(px + 1, py + 1))
            {
                return (px, py, kind);
            }
        }

        return null;
    }

    /// <summary>Animals in the pen at (<paramref name="x"/>, <paramref name="y"/>): two or three.</summary>
    public static int HerdOf(int x, int y) => 2 + (int)(Hash(x, y, 35) % 2);

    /// <summary>True when lane tile (<paramref name="x"/>, <paramref name="y"/>) may start a barrow or a cart (one in <see cref="LaneRarity"/>).</summary>
    public static bool IsLaneStart(int x, int y) => Hash(x, y, 36) % LaneRarity == 0;

    /// <summary>Q23 (VIS-36): the creak of a cart's axle (<c>data/audio/sounds.json</c>).</summary>
    public const string CartCreakSound = "cart_creak";

    /// <summary>Q23: the snort of the cart's horse.</summary>
    public const string HorseSnortSound = "horse_snort";

    /// <summary>[на глаз] A cart creaks on one tile in this many, its horse snorts on one in <see cref="SnortRarity"/>.</summary>
    public const int CreakRarity = 3;

    /// <summary>[на глаз] See <see cref="CreakRarity"/>.</summary>
    public const int SnortRarity = 7;

    /// <summary>What a cart says as it rolls onto its next tile, by <paramref name="roll"/>: a snort, a creak or nothing.</summary>
    public static string? CartSound(uint roll) =>
        roll % SnortRarity == 0 ? HorseSnortSound : (roll / SnortRarity) % CreakRarity == 0 ? CartCreakSound : null;

    /// <summary>
    /// The next tile of a barrow or a cart on tile (<paramref name="x"/>, <paramref name="y"/>) that came from
    /// (<paramref name="fromX"/>, <paramref name="fromY"/>): one of the four neighbours that <paramref name="lane"/> allows, never back
    /// unless the lane ends there; straight on when it can, but for one turn in <see cref="StraightOdds"/> picked by
    /// <paramref name="roll"/>; null when no neighbour is a lane.
    /// </summary>
    public static (int X, int Y)? NextLane(int x, int y, int fromX, int fromY, Func<int, int, bool> lane, uint roll)
    {
        ArgumentNullException.ThrowIfNull(lane);
        int dx = x - fromX, dy = y - fromY;
        Span<(int X, int Y)> options = stackalloc (int, int)[4];
        int count = 0;
        bool straight = false;
        foreach ((int sx, int sy) in new[] { (1, 0), (0, 1), (-1, 0), (0, -1) })
        {
            int nx = x + sx, ny = y + sy;
            if ((nx == fromX && ny == fromY) || !lane(nx, ny))
            {
                continue;
            }

            straight |= sx == dx && sy == dy;
            options[count++] = (nx, ny);
        }

        if (count == 0)
        {
            return lane(fromX, fromY) && (fromX != x || fromY != y) ? (fromX, fromY) : null;
        }

        return straight && (dx != 0 || dy != 0) && roll % StraightOdds != 0 ? (x + dx, y + dy) : options[(int)((roll >> 3) % (uint)count)];
    }

    /// <summary>A small integer hash of a tile with a salt, the same on every machine.</summary>
    public static uint Hash(int x, int y, uint salt)
    {
        unchecked
        {
            uint h = ((uint)x * 0x9E3779B1u) ^ ((uint)y * 0x85EBCA77u) ^ (salt * 0xC2B2AE3Du);
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            h *= 0x297A2D39u;
            h ^= h >> 15;
            return h;
        }
    }

    // A free tile along the front of a footprint (the row below it and the column right of it, which face the camera), the first in
    // an order picked by the hash; null when none is free.
    private static (int X, int Y)? FrontTile(int x, int y, int width, int height, Func<int, int, bool> free, uint salt)
    {
        int count = width + height;
        int first = (int)(Hash(x, y, salt) % (uint)Math.Max(1, count));
        for (int k = 0; k < count; k++)
        {
            int i = (first + k) % count;
            (int tx, int ty) = i < width ? (x + i, y + height) : (x + width, y + (i - width));
            if (free(tx, ty))
            {
                return (tx, ty);
            }
        }

        return null;
    }
}
