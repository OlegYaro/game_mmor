namespace ArtGen;

/// <summary>
/// Isometric diamond tile drawing (32x16 top face, side faces for raised tiles). Top faces are textured per kind
/// (grass blades, leaf litter, rock grain, sand) with no outline, so adjacent tiles of one kind read as one surface;
/// kind-to-kind borders are softened by <see cref="EdgeArt"/> overlays. Water is animated (<see cref="WaterFrames"/>).
/// </summary>
public static class TileArt
{
    /// <summary>Tile width in pixels.</summary>
    public const int TileWidth = 32;

    /// <summary>Tile top-face height in pixels.</summary>
    public const int TileHeight = 16;

    /// <summary>Pixels a tile is raised per height step.</summary>
    public const int HeightStep = 8;

    /// <summary>Highest height level.</summary>
    public const int MaxHeight = 3;

    /// <summary>The tile kinds in atlas order: id, base colour, whether raised variants exist.</summary>
    public static readonly IReadOnlyList<TileKind> Kinds =
    [
        new("meadow", Rgba.Hex(0x6FAE4E), true, null),
        new("forest", Rgba.Hex(0x3F7F45), true, null),
        new("mountain", Rgba.Hex(0x8C8C8A), true, null),
        new("wasteland", Rgba.Hex(0xC4A672), true, null),
        new("water", Rgba.Hex(0x2F6FB5), false, null),
        new("river", Rgba.Hex(0x4A88CC), true, Rgba.Hex(0x7A5C3E)),
    ];

    /// <summary>Variants per tile kind and height.</summary>
    public const int Variants = 6;

    /// <summary>Animation frames of a water surface (frame 0 is the table cell; frames 1.. follow it to the right).</summary>
    public const int WaterFrames = 4;

    /// <summary>Milliseconds one water frame is shown.</summary>
    public const int WaterFrameMs = 220;

    /// <summary>Animation frames of a meadow surface (blade tips sway by up to two pixels).</summary>
    public const int MeadowFrames = 3;

    /// <summary>Milliseconds one meadow frame is shown.</summary>
    public const int MeadowFrameMs = 400;

    /// <summary>Animation frames of a tile kind (1 for still kinds).</summary>
    public static int FramesOf(int kindIndex) => Kinds[kindIndex].Id switch { "water" => WaterFrames, "meadow" => MeadowFrames, _ => 1 };

    /// <summary>Milliseconds per frame of a tile kind (0 for still kinds).</summary>
    public static int FrameMsOf(int kindIndex) => Kinds[kindIndex].Id switch { "water" => WaterFrameMs, "meadow" => MeadowFrameMs, _ => 0 };

    /// <summary>Cell height of a tile at <paramref name="height"/>: the top diamond plus the side faces.</summary>
    public static int CellHeight(int height) => TileHeight + (HeightStep * height);

    /// <summary>Fixed integer hash (SplitMix-style finaliser); no System.Random anywhere.</summary>
    public static uint Hash(uint a, uint b, uint c)
    {
        ulong z = ((ulong)a << 40) ^ ((ulong)b << 20) ^ c ^ 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return (uint)((z ^ (z >> 31)) >> 16);
    }

    /// <summary>True when pixel (x, y) of a 32x16 cell lies inside the top-face diamond.</summary>
    public static bool InDiamond(int x, int y) => Math.Abs((2 * x) + 1 - TileWidth) + (2 * Math.Abs((2 * y) + 1 - TileHeight)) < TileWidth;

    /// <summary>Draws one tile (frame 0 of an animated kind) into a new canvas of TileWidth x CellHeight(height).</summary>
    public static Canvas Draw(int kindIndex, int height, int variant) => Draw(kindIndex, height, variant, 0);

    /// <summary>Draws one tile frame; <paramref name="frame"/> matters for water only.</summary>
    public static Canvas Draw(int kindIndex, int height, int variant, int frame)
    {
        TileKind kind = Kinds[kindIndex];
        Canvas cell = new(TileWidth, CellHeight(height));
        int raise = HeightStep * height;
        int hw = TileWidth / 2;
        int hh = TileHeight / 2;

        if (height > 0)
        {
            DrawSides(cell, kindIndex, kind, variant, raise, hw, hh);
        }

        for (int y = 0; y < TileHeight; y++)
        {
            for (int x = 0; x < TileWidth; x++)
            {
                if (!InDiamond(x, y))
                {
                    continue;
                }

                Rgba p = kind.Id switch
                {
                    "meadow" => Grass(x, y, variant, kind.Base, frame),
                    "forest" => ForestFloor(x, y, variant, kind.Base),
                    "mountain" => Rock(x, y, variant, kind.Base),
                    "wasteland" => Sand(x, y, variant, kind.Base),
                    _ => Water(x, y, variant, frame, kind.Base),
                };
                cell.Set(x, y, p);
            }
        }

        return cell;
    }

    /// <summary>Texture origin of a tile cell: the pixel that lands on the map cell's ground diamond centre.</summary>
    public static Pt Origin(int height) => new(TileWidth / 2, (TileHeight / 2) + (HeightStep * height));

    /// <summary>Top-face colour of a kind at a pixel, used by <see cref="EdgeArt"/> to continue the texture across a border.</summary>
    public static Rgba Surface(string kindId, int x, int y, int variant)
    {
        TileKind kind = Kinds.First(k => k.Id == kindId);
        return kindId switch
        {
            "meadow" => Grass(x, y, variant, kind.Base, 0),
            "forest" => ForestFloor(x, y, variant, kind.Base),
            "mountain" => Rock(x, y, variant, kind.Base),
            "wasteland" => Sand(x, y, variant, kind.Base),
            _ => Water(x, y, variant, 0, kind.Base),
        };
    }

    // Side faces of a raised block: two shaded planes with a soft 1 px rim; a few horizontal strata lines keep them from looking flat.
    private static void DrawSides(Canvas cell, int kindIndex, TileKind kind, int variant, int raise, int hw, int hh)
    {
        Rgba sideBase = kind.Side ?? kind.Base;
        Rgba left = sideBase.Scale(72);
        Rgba right = sideBase.Scale(54);
        Rgba edge = sideBase.Scale(40);
        cell.FillPolygon([new Pt(0, hh), new Pt(hw, TileHeight), new Pt(hw, TileHeight + raise), new Pt(0, hh + raise)], left);
        cell.FillPolygon([new Pt(TileWidth, hh), new Pt(hw, TileHeight), new Pt(hw, TileHeight + raise), new Pt(TileWidth, hh + raise)], right);
        for (int y = hh; y < TileHeight + raise; y++)
        {
            for (int x = 0; x < TileWidth; x++)
            {
                Rgba p = cell.Get(x, y);
                if (p.A == 0)
                {
                    continue;
                }

                uint h = Hash((uint)kindIndex + 40, (uint)variant, (uint)((y * TileWidth) + x));
                int band = (y + (x / 7)) % 5 == 0 ? -8 : 0;
                int grain = (int)(h % 7) - 3;
                cell.Set(x, y, p.Shift(band + grain));
            }
        }

        cell.Line(0, hh - 1, 0, hh - 1 + raise, edge);
        cell.Line(TileWidth - 1, hh - 1, TileWidth - 1, hh - 1 + raise, edge);
        cell.Line(0, hh - 1 + raise, hw - 1, TileHeight - 2 + raise, edge);
        cell.Line(hw, TileHeight - 2 + raise, TileWidth - 1, hh - 1 + raise, edge);
        cell.Line(hw - 1, TileHeight - 1, hw - 1, TileHeight - 2 + raise, edge);
    }

    // Per-variant tint of the meadow: some tiles a little warmer and yellower, some cooler, so the field is not one flat green.
    private static readonly (int R, int G, int B)[] MeadowTints = [(0, 0, 0), (7, 5, -4), (-5, 0, 5), (10, 7, -6), (-3, -2, 4), (4, 3, -2)];

    // Tip offset of a meadow blade per frame: 0, 2, 1 px to the right, so the loop never jumps by more than 2 px.
    private static readonly int[] MeadowSway = [0, 2, 1];

    // Meadow: three greens in soft patches, blades 3-4 px tall that lean with the frame (the root stays, the tip moves up to 2 px),
    // a darker root pixel under each blade, a rare flower. Patches and flowers stay put.
    private static Rgba Grass(int x, int y, int variant, Rgba baseColour, int frame)
    {
        uint h = Hash(1, (uint)variant, (uint)((y * TileWidth) + x));
        uint patch = Hash(2, (uint)variant, (uint)(((y / 3) * TileWidth) + (x / 4)));
        int tone = ((int)(patch % 3) - 1) * 7;
        (int tr, int tg, int tb) = MeadowTints[((variant % Variants) + Variants) % Variants];
        Rgba c = baseColour.Shift(tone + tr, tone + 2 + tg, (tone / 2) + tb);

        // Blade pixel k rows above its root at (rx, ry), shifted right by tip * k / (len - 1).
        for (int k = 0; k < 4; k++)
        {
            int ry = y + k;
            for (int dx = 0; dx <= 2; dx++)
            {
                int rx = x - dx;
                if (rx < 0 || ry >= TileHeight || !InDiamond(rx, ry))
                {
                    continue;
                }

                uint root = Hash(1, (uint)variant, (uint)((ry * TileWidth) + rx));
                if (root % 13 != 0)
                {
                    continue;
                }

                int len = 3 + (int)((root >> 12) % 2);
                if (k >= len || (MeadowSway[frame % MeadowFrames] * k / (len - 1)) != dx)
                {
                    continue;
                }

                // Darker at the root, lightest at the tip.
                return k == len - 1 ? c.Shift(22, 28, 10) : k == 0 ? c.Shift(2, 6, -2) : c.Shift(12, 18, 6);
            }
        }

        // A dark root shadow under each blade.
        if (y > 0 && InDiamond(x, y - 1) && Hash(1, (uint)variant, (uint)(((y - 1) * TileWidth) + x)) % 13 == 0)
        {
            return c.Shift(-12, -10, -8);
        }

        if (h % 97 == 5)
        {
            return (h & 0x100) != 0 ? Rgba.Hex(0xF2E27A) : Rgba.Hex(0xF4F1E8);
        }

        return c.Shift((int)((h >> 8) % 5) - 2);
    }

    // Forest floor: a darker green base, moss patches (coarse noise, yellow-green), brown leaf litter and a few dark dots.
    private static Rgba ForestFloor(int x, int y, int variant, Rgba baseColour)
    {
        uint h = Hash(3, (uint)variant, (uint)((y * TileWidth) + x));
        uint patch = Hash(4, (uint)variant, (uint)(((y / 2) * TileWidth) + (x / 3)));
        uint moss = Hash(9, (uint)variant, (uint)(((y / 3) * TileWidth) + ((x + (y % 2)) / 5)));
        int tone = ((int)(patch % 3) - 1) * 6;
        Rgba c = baseColour.Shift(tone - 12, tone - 10, tone - 10);
        if (moss % 5 == 0)
        {
            c = c.Shift(12, 18, -2);
        }

        return (h % 17) switch
        {
            0 or 1 => Rgba.Hex(0x6B5A3A).Shift((int)(h >> 8) % 11 - 5),
            2 or 3 => c.Shift(8, 14, 2),
            4 => Rgba.Hex(0x1E3A24),
            5 => c.Shift(-12, -10, -8),
            _ => c.Shift((int)((h >> 8) % 5) - 2),
        };
    }

    // Mountain: grey rock grain with cracks and a few pale and dark chips.
    private static Rgba Rock(int x, int y, int variant, Rgba baseColour)
    {
        uint h = Hash(5, (uint)variant, (uint)((y * TileWidth) + x));
        uint crack = Hash(6, (uint)variant, (uint)((((y + x / 5) / 4) * TileWidth) + ((x - y / 2) / 6)));
        Rgba c = baseColour.Shift((int)((h >> 8) % 9) - 4);
        if (crack % 5 == 0 && (x + y) % 7 == 0)
        {
            return c.Shift(-26);
        }

        return (h % 17) switch
        {
            0 => c.Shift(18),
            1 => c.Shift(-16),
            _ => c,
        };
    }

    // Per-variant tint of the sand: warm (redder) and cool (greyer) shades.
    private static readonly (int R, int G, int B)[] SandTints = [(0, 0, 0), (5, 2, -4), (-4, -3, 1), (3, 0, -3), (-2, -2, 2), (6, 4, -1)];

    // Wasteland: tinted sand with soft wind ripples (a dark trough line with a lit crest above it, gently wavy; the ripple
    // direction alternates by variant), some grain and a few pebbles.
    private static Rgba Sand(int x, int y, int variant, Rgba baseColour)
    {
        uint h = Hash(7, (uint)variant, (uint)((y * TileWidth) + x));
        (int tr, int tg, int tb) = SandTints[((variant % Variants) + Variants) % Variants];
        int wave = (int)(Hash(10, (uint)variant, (uint)(x / 4)) % 2);
        int along = variant % 2 == 0 ? x + (2 * y) : (2 * y) - x + TileWidth;
        int phase = (along + wave + (variant * 3)) % 8;
        int ripple = phase == 0 ? -8 : phase == 1 ? 5 : 0;
        Rgba c = baseColour.Shift(tr + ripple, tg + ripple, tb + ripple).Shift((int)((h >> 8) % 5) - 2);
        return (h % 29) switch
        {
            0 => c.Shift(-20, -18, -14),
            1 => c.Shift(14, 12, 6),
            _ => c,
        };
    }

    // Water: depth-shaded blue with drifting lighter wave crests; the frame moves the crests across the face.
    private static Rgba Water(int x, int y, int variant, int frame, Rgba baseColour)
    {
        uint h = Hash(8, (uint)variant, (uint)((y * TileWidth) + x));
        int depth = (int)((h >> 8) % 5) - 2;
        Rgba c = baseColour.Shift(depth - 2, depth, depth + 4);
        // Diagonal crests travelling down-right, two per tile, shifted by the frame so adjacent tiles keep in phase.
        int phase = (x - (2 * y) + (frame * 2) + (variant * 5)) % 14;
        if (phase < 0)
        {
            phase += 14;
        }

        if (phase == 0 && h % 3 != 0)
        {
            return c.Shift(26, 30, 34);
        }

        if (phase == 1 && h % 4 == 0)
        {
            return c.Shift(14, 18, 20);
        }

        if (phase == 7 && h % 5 == 0)
        {
            return c.Shift(-10, -10, -6);
        }

        return c;
    }
}

/// <summary>One tile kind.</summary>
/// <param name="Id">Content id.</param>
/// <param name="Base">Top-face colour of variant 0.</param>
/// <param name="Raisable">Whether heights 1-3 exist (water is flat).</param>
/// <param name="Side">Base colour of the side faces of raised tiles; null means the top colour.</param>
public sealed record TileKind(string Id, Rgba Base, bool Raisable, Rgba? Side);
