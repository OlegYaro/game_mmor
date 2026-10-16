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

    /// <summary>Animation frames of a meadow surface (blades sway by one pixel).</summary>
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

    // Meadow: three greens in soft patches, short lighter blades, a rare flower.
    // The frame moves the blade layer by (0,0), (1,0), (1,1) pixels; patches and flowers stay put.
    private static Rgba Grass(int x, int y, int variant, Rgba baseColour, int frame)
    {
        uint h = Hash(1, (uint)variant, (uint)((y * TileWidth) + x));
        int bx = x - (frame >= 1 ? 1 : 0);
        int by = y - (frame >= 2 ? 1 : 0);
        uint blade = bx >= 0 && by >= 0 && bx < TileWidth && by < TileHeight ? Hash(1, (uint)variant, (uint)((by * TileWidth) + bx)) : 1;
        uint patch = Hash(2, (uint)variant, (uint)(((y / 3) * TileWidth) + (x / 4)));
        int tone = ((int)(patch % 3) - 1) * 7;
        Rgba c = baseColour.Shift(tone, tone + 2, tone / 2);
        if (blade % 9 == 0)
        {
            // A blade: a lighter pixel with a darker root below it.
            return c.Shift(16, 22, 8);
        }

        if (blade % 9 == 1 && y + 1 < TileHeight && InDiamond(x, y + 1))
        {
            return c.Shift(-10, -8, -6);
        }

        if (h % 97 == 5)
        {
            return (h & 0x100) != 0 ? Rgba.Hex(0xF2E27A) : Rgba.Hex(0xF4F1E8);
        }

        return c.Shift((int)((h >> 8) % 5) - 2);
    }

    // Forest floor: darker green with leaf litter and moss patches.
    private static Rgba ForestFloor(int x, int y, int variant, Rgba baseColour)
    {
        uint h = Hash(3, (uint)variant, (uint)((y * TileWidth) + x));
        uint patch = Hash(4, (uint)variant, (uint)(((y / 2) * TileWidth) + (x / 3)));
        int tone = ((int)(patch % 3) - 1) * 6;
        Rgba c = baseColour.Shift(tone - 2, tone, tone - 4);
        return (h % 13) switch
        {
            0 => Rgba.Hex(0x6B5A3A).Shift((int)(h >> 8) % 11 - 5),
            1 => c.Shift(10, 16, 4),
            2 => c.Shift(-12, -10, -8),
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

    // Wasteland: sand with faint ripples and pebbles.
    private static Rgba Sand(int x, int y, int variant, Rgba baseColour)
    {
        uint h = Hash(7, (uint)variant, (uint)((y * TileWidth) + x));
        int ripple = ((x + (2 * y) + (variant * 3)) % 9) < 2 ? -7 : 0;
        Rgba c = baseColour.Shift(ripple + (int)((h >> 8) % 5) - 2);
        return (h % 23) switch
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
