namespace ArtGen;

/// <summary>
/// Road overlays: 32x16 diamonds drawn on top of the ground tile of a map cell (atlas <c>tiles</c>, kind <c>overlay</c>).
/// <para>
/// Ids are <c>trail_v0..3</c>, <c>road_v0..3</c>, <c>ore_vein_v0..3</c> (no coal veins since 24.10.2026) and <c>paved_v0..3</c> (step 3a:
/// the paved road the player builds); the variant is a shape variation (pick it by a coordinate hash).
/// Every cell is 32x16 with origin (16, 8), the centre of the top face, and <c>height</c> 0. The renderer puts the origin on
/// the ground centre of the cell and lifts it exactly like the ground tile: 8 px up per height step (the same alternative
/// tile / texture-origin shift the ground uses). The art covers only the inside of the diamond and keeps a transparent rim,
/// so the ground edge and the neighbouring tiles stay visible. A road tile is nearly opaque over its whole top face, so
/// adjacent road tiles read as one continuous surface; a trail is a half-transparent worn patch that lets the ground show through.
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

    // Worn earth: a dense core and ragged half-transparent patches around it; the variant shifts the ragged edge.
    private static Rgba Trail(int m, uint h, int variant)
    {
        Rgba earth = Rgba.Hex(0x9A7B52);
        int reach = 20 + (int)(h % 7) + (variant % 2);
        if (m > reach)
        {
            return default;
        }

        if (m <= 12)
        {
            return (h >> 5) % 5 == 0 ? earth.Scale(82) with { A = 200 } : earth with { A = 190 };
        }

        return (h >> 3) % 3 == 0 ? default : earth.Scale(90) with { A = 110 };
    }

    // Step 3a (A1-18): a paved road the player builds — opaque grey setts on the diamond grid (stones of 6 px along both diagonals with
    // dark joints, each stone its own shade), a darker kerb on the rim; the transparent rim is 1 px wide like the road's.
    private static Rgba Paved(int m, int x, int y, int variant)
    {
        Rgba sett = Rgba.Hex(0xA39E92);
        if (m > 30)
        {
            return default;
        }

        if (m > 27)
        {
            return sett.Scale(66);
        }

        // Diagonal coordinates of the tile's grid (2:1), shifted per variant so neighbouring tiles do not repeat.
        int u = x + (2 * y) + (variant * 2);
        int v = x - (2 * y) + 64 + (variant * 3);
        if (u % 6 == 0 || v % 6 == 0)
        {
            return sett.Scale(62);
        }

        uint stone = TileArt.Hash(29, (uint)(u / 6), (uint)(v / 6));
        Rgba shade = sett.Shift((int)(stone % 13) - 6);
        return (u % 6 == 1 || v % 6 == 1) ? shade.Shift(14) : shade;
    }

    // Packed road: opaque light surface, darker rim, pebbles and worn streaks; the transparent rim is 1 px wide.
    private static Rgba Road(int m, uint h)
    {
        Rgba packed = Rgba.Hex(0xCBB88C);
        if (m > 30)
        {
            return default;
        }

        if (m > 27)
        {
            return packed.Scale(72);
        }

        return (h % 11) switch
        {
            0 => packed.Scale(80),
            1 => packed.Shift(18),
            2 => Rgba.Hex(0x8E9094),
            _ => packed,
        };
    }
}
