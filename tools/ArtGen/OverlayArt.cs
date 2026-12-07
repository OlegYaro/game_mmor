namespace ArtGen;

/// <summary>
/// Road overlays: 32x16 diamonds drawn on top of the ground tile of a map cell (atlas <c>tiles</c>, kind <c>overlay</c>).
/// <para>
/// Ids are <c>trail_v0..3</c>, <c>road_v0..3</c>, <c>ore_vein_v0..3</c> (no coal veins since 24.10.2026) and <c>paved_v0..3</c> (step 3a:
/// the paved road the player builds); the variant is a shape variation (pick it by a coordinate hash).
/// Every cell is 32x16 with origin (16, 8), the centre of the top face, and <c>height</c> 0. The renderer puts the origin on
/// the ground centre of the cell and lifts it exactly like the ground tile: 8 px up per height step (the same alternative
/// tile / texture-origin shift the ground uses). A road and a paved road are opaque over the whole diamond, so adjacent tiles
/// read as one continuous surface without a seam; a trail is a worn patch with a ragged edge that reaches the rim and lets
/// the ground show through. Step 3a: the edge of a road the player built is a separate kerb cell (<c>kerb_m1..15</c>, a dark
/// line along the masked edges) that the game lays over the tile where the street ends.
/// Ore veins are bold ragged copper-orange streaks that leave most of the ground texture
/// visible, so they look like seams inside the mountain earth rather than separate objects.
/// </para>
/// </summary>
public static class OverlayArt
{
    /// <summary>Overlay kinds in atlas order.</summary>
    public static readonly IReadOnlyList<string> Kinds = ["trail", "road", "ore_vein", "paved"];

    /// <summary>Shape variants per kind.</summary>
    public const int Variants = 4;

    /// <summary>Cell width.</summary>
    public const int Width = 32;

    /// <summary>Cell height.</summary>
    public const int Height = 16;

    /// <summary>Origin: the centre of the diamond.</summary>
    public static readonly Pt Origin = new(16, 8);

    /// <summary>Cell id, e.g. <c>road_v2</c>.</summary>
    public static string CellId(string kind, int variant) => $"{kind}_v{variant}";

    /// <summary>Draws one overlay cell.</summary>
    public static Canvas Draw(string kind, int variant)
    {
        if (kind is "ore_vein")
        {
            return Vein(variant);
        }

        int kindIndex = kind switch { "trail" => 0, "road" => 1, "paved" => 2, _ => throw new ArgumentException("Unknown overlay " + kind, nameof(kind)) };
        Canvas c = new(Width, Height);
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                // Diamond metric: 32 on the rim, 0 in the centre.
                int m = Math.Abs((2 * x) + 1 - Width) + (2 * Math.Abs((2 * y) + 1 - Height));
                uint h = TileArt.Hash((uint)(kindIndex + 11), (uint)variant, (uint)((y * Width) + x));
                Rgba p = kindIndex switch
                {
                    0 => Trail(m, h, variant),
                    1 => Road(m, h),
                    _ => Paved(m, x, y, variant),
                };
                if (p.A != 0)
                {
                    c.Set(x, y, p);
                }
            }
        }

        return c;
    }

    // Seams: a few jagged streaks across the top face with a bright edge pixel, plus scattered flecks near them.
    private static Canvas Vein(int variant)
    {
        Canvas c = new(Width, Height);
        Rgba body = Rgba.Hex(0xE06A1A);
        Rgba edge = Rgba.Hex(0xFFB45A);
        uint seed = (uint)(31 + (variant * 7));
        int streaks = 3 + (variant % 2);
        for (int s = 0; s < streaks; s++)
        {
            (int x, int y) = PointInside(seed, (uint)(s * 4));
            // Seams follow one of the four isometric diagonals (2:1 slope) with a jittered step, so they read as cracks in the ground.
            uint dir = TileArt.Hash(seed, (uint)s, 90);
            int sx = (dir & 1) == 0 ? 1 : -1;
            int sy = (dir & 2) == 0 ? 1 : -1;
            int length = 6 + (int)((dir >> 2) % 4);
            for (int seg = 0; seg < length; seg++)
            {
                uint h = TileArt.Hash(seed, (uint)s, (uint)(100 + seg));
                int nx = x + (sx * (2 + (int)(h % 2)));
                int ny = y + (((h >> 3) % 4) == 0 ? 0 : sy) + (((h >> 5) % 5) == 0 ? -sy : 0);
                if (!Inside(nx, ny))
                {
                    break;
                }

                Line(c, x, y, nx, ny, body, edge);
                x = nx;
                y = ny;
                if ((h >> 8) % 6 == 0)
                {
                    // A short side branch.
                    int bx = x + (sx * 2);
                    int by = y - sy;
                    if (Inside(bx, by))
                    {
                        Line(c, x, y, bx, by, body, edge);
                    }
                }
            }
        }

        // Flecks: single pixels, deterministic per variant.
        for (int i = 0; i < 7; i++)
        {
            (int fx, int fy) = PointInside(seed + 5, (uint)(i * 3));
            c.Set(fx, fy, i % 3 == 0 ? edge : body);
            if (i % 2 == 0 && Inside(fx + 1, fy))
            {
                c.Set(fx + 1, fy, body);
            }
        }

        return c;
    }

    // Inside the diamond with a margin from the rim (metric 32 on the rim).
    private static bool Inside(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height && Metric(x, y) <= 26;

    private static int Metric(int x, int y) => Math.Abs((2 * x) + 1 - Width) + (2 * Math.Abs((2 * y) + 1 - Height));

    private static (int X, int Y) PointInside(uint seed, uint salt)
    {
        for (uint attempt = 0; attempt < 64; attempt++)
        {
            uint h = TileArt.Hash(seed, salt, attempt);
            int x = 4 + (int)(h % 24);
            int y = 2 + (int)((h >> 8) % 12);
            if (Inside(x, y))
            {
                return (x, y);
            }
        }

        return (Width / 2, Height / 2);
    }

    private static void Line(Canvas c, int x0, int y0, int x1, int y1, Rgba body, Rgba edge)
    {
        int steps = Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0));
        for (int i = 0; i <= steps; i++)
        {
            int x = x0 + ((x1 - x0) * i / Math.Max(steps, 1));
            int y = y0 + ((y1 - y0) * i / Math.Max(steps, 1));
            if (Inside(x, y))
            {
                c.Set(x, y, body);
            }

            if (Inside(x + 1, y))
            {
                c.Set(x + 1, y, body);
            }

            if (Inside(x, y + 1))
            {
                c.Set(x, y + 1, body);
            }

            if (Inside(x, y - 1) && c.Get(x, y - 1).A == 0)
            {
                c.Set(x, y - 1, edge);
            }
        }
    }

    // Worn earth: a dense core and a ragged edge that reaches the rim of the diamond, so that a line of trail tiles reads as one path and
    // not as a row of separate patches (step 3a: the built trail was a dotted line, the patches stopped 3–6 px short of the rim). The
    // variant shifts the ragged edge. Darker than the stone and the steppe, lighter than the grass and the forest.
    private static Rgba Trail(int m, uint h, int variant)
    {
        Rgba earth = Rgba.Hex(0x8F6C45);
        if (m >= Width)
        {
            return default;
        }

        if (m <= 18)
        {
            return (h >> 5) % 5 == 0 ? earth.Scale(84) with { A = 225 } : earth with { A = 215 };
        }

        if (m <= 25 + (int)(h % 4) + (variant % 2))
        {
            return (h >> 3) % 6 == 0 ? earth.Scale(90) with { A = 150 } : earth.Scale(96) with { A = 200 };
        }

        return (h >> 3) % 2 == 0 ? default : earth.Scale(92) with { A = 140 };
    }

    // Step 3a (A1-18): a paved road the player builds — opaque light setts on the diamond grid (stones of 6 px along both diagonals with
    // dark joints, each stone its own shade) over the whole diamond, so that neighbouring tiles join without a seam; the setts are warm and
    // lighter than the mountain's stone and the joints dark, so the pattern reads on any ground and in the winter's pale light. The edge of
    // the street is the kerb (<see cref="Kerb"/>), drawn only where the street ends.
    private static Rgba Paved(int m, int x, int y, int variant)
    {
        Rgba sett = Rgba.Hex(0xCFC4AC);
        if (m >= Width)
        {
            return default;
        }

        // Diagonal coordinates of the tile's grid (2:1). A neighbouring tile is 32 units further along one of them, so with stones of 8
        // units the joints run on across the tile edges; the variant changes only the shades of the stones.
        int u = x + (2 * y);
        int v = x - (2 * y) + 64;
        if (u % 8 == 0 || v % 8 == 0)
        {
            return Rgba.Hex(0x5E5446);
        }

        uint stone = TileArt.Hash((uint)(29 + variant), (uint)(u / 8), (uint)(v / 8));
        Rgba shade = sett.Shift((int)(stone % 17) - 8);
        return (u % 8 == 1 || v % 8 == 1) ? shade.Shift(16) : (u % 8 == 7 || v % 8 == 7) ? shade.Scale(86) : shade;
    }

    // Packed road: an opaque surface of light packed gravel over the whole diamond (neighbouring tiles join without a seam), grey pebbles
    // and worn streaks, paler and greyer than the steppe's sand; its edge is the kerb, drawn only where the road ends.
    private static Rgba Road(int m, uint h)
    {
        Rgba packed = Rgba.Hex(0xD3C4A2);
        if (m >= Width)
        {
            return default;
        }

        return (h % 9) switch
        {
            0 => packed.Scale(82),
            1 => packed.Shift(14),
            2 => Rgba.Hex(0x8E9094),
            3 => packed.Scale(90),
            _ => packed,
        };
    }

    /// <summary>Road cell id with wheel ruts (step 3a), e.g. <c>road_x_v2</c>: <paramref name="alongX"/> along the map's x axis, else along y.</summary>
    public static string RutCellId(bool alongX, int variant) => $"road_{(alongX ? "x" : "y")}_v{variant}";

    /// <summary>
    /// Step 3a: a straight piece of the packed road with two wheel ruts along it (<paramref name="alongX"/>: along the map's x axis, down to
    /// the right on the screen; else along y), the same surface as <c>road_v</c> around them. The ruts lie on the same diagonal lines in
    /// every tile, so they run on along a street; the game uses these cells where a road runs straight, the plain one at crossings and ends.
    /// </summary>
    public static Canvas RoadRuts(bool alongX, int variant)
    {
        Canvas c = new(Width, Height);
        Rgba rut = Rgba.Hex(0x8F7A5A);
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int m = Math.Abs((2 * x) + 1 - Width) + (2 * Math.Abs((2 * y) + 1 - Height));
                if (m >= Width)
                {
                    continue;
                }

                // Distance across the road from its middle line: along x the middle keeps x − 2y, along y it keeps x + 2y.
                int across = alongX ? Math.Abs(x - (2 * y)) : Math.Abs(x + (2 * y) - 32);
                uint h = TileArt.Hash(12, (uint)variant, (uint)((y * Width) + x));
                Rgba p = across is 6 or 7 ? ((h % 5) == 0 ? rut.Shift(14) : rut)
                    : across is 5 or 8 ? Road(m, h).Scale(88)
                    : Road(m, h);
                c.Set(x, y, p);
            }
        }

        return c;
    }

    /// <summary>Number of kerb masks (1..15; 0 means no kerb).</summary>
    public const int KerbMasks = 16;

    /// <summary>Kerb cell id, e.g. <c>kerb_m5</c> (step 3a).</summary>
    public static string KerbId(int mask) => $"kerb_m{mask}";

    /// <summary>
    /// Step 3a: the kerb of a road the player built — a dark line along the edges of the tile in <paramref name="mask"/> (bits as the edge
    /// overlays: 1 upper-left (x−1, y), 2 upper-right (x, y−1), 4 lower-right (x+1, y), 8 lower-left (x, y+1)) and a soft shade inside it.
    /// The game draws it over a road tile on each side where the neighbour is a lesser road or none, so a street has an outline on grass,
    /// stone, sand and snow alike, while the tiles inside it join without a line.
    /// </summary>
    public static Canvas Kerb(int mask)
    {
        if (mask is <= 0 or >= KerbMasks)
        {
            throw new ArgumentOutOfRangeException(nameof(mask));
        }

        Canvas c = new(Width, Height);
        Rgba line = new(38, 28, 20, 215);
        Rgba shade = new(38, 28, 20, 90);
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                if (!TileArt.InDiamond(x, y))
                {
                    continue;
                }

                // Distance from each edge in the half-pixel units of EdgeArt: 0 on the rim; one pixel down is 4, one across is 2.
                int px = (2 * x) + 1 - Width;
                int py = (2 * y) + 1 - Height;
                int nearest = int.MaxValue;
                if ((mask & 1) != 0) nearest = Math.Min(nearest, Width - (-px - (2 * py)));
                if ((mask & 2) != 0) nearest = Math.Min(nearest, Width - (px - (2 * py)));
                if ((mask & 4) != 0) nearest = Math.Min(nearest, Width - (px + (2 * py)));
                if ((mask & 8) != 0) nearest = Math.Min(nearest, Width - (-px + (2 * py)));
                if (nearest < 6)
                {
                    c.Set(x, y, line);
                }
                else if (nearest < 11)
                {
                    c.Set(x, y, shade);
                }
            }
        }

        return c;
    }
}
