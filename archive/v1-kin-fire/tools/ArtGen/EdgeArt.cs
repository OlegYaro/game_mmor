namespace ArtGen;

/// <summary>
/// Border overlays that soften the line between two ground kinds (atlas <c>tiles</c>, kind <c>overlay</c>).
/// <para>
/// A ground tile whose edge neighbour is a "stronger" kind (water over mountain over forest over wasteland over meadow)
/// gets an overlay that continues the neighbour's texture a few pixels into this tile along the shared edge, with a
/// ragged dithered inner border. Ids are <c>edge_{kind}_m{mask}_v{variant}</c>: mask bit 0 = upper-left edge (x−1, y),
/// bit 1 = upper-right (x, y−1), bit 2 = lower-right (x+1, y), bit 3 = lower-left (x, y+1). Water uses a wet sandy
/// shore band instead of its own texture. Cells are 32x16 with origin (16, 8) and are lifted by the renderer like the
/// ground tile they lie on (one alternative per height step).
/// </para>
/// </summary>
public static class EdgeArt
{
    /// <summary>Kinds that can spill over a neighbour, in atlas order.</summary>
    public static readonly IReadOnlyList<string> Kinds = ["meadow", "forest", "mountain", "wasteland", "water"];

    /// <summary>Shape variants per kind and mask.</summary>
    public const int Variants = 2;

    /// <summary>Number of edge masks (1..15; 0 means no overlay).</summary>
    public const int Masks = 16;

    /// <summary>Cell width.</summary>
    public const int Width = TileArt.TileWidth;

    /// <summary>Cell height.</summary>
    public const int Height = TileArt.TileHeight;

    /// <summary>Origin: the centre of the diamond.</summary>
    public static readonly Pt Origin = new(16, 8);

    /// <summary>Cell id, e.g. <c>edge_forest_m5_v1</c>.</summary>
    public static string CellId(string kind, int mask, int variant) => $"edge_{kind}_m{mask}_v{variant}";

    /// <summary>Draws one overlay cell.</summary>
    public static Canvas Draw(string kind, int mask, int variant)
    {
        if (mask is <= 0 or >= Masks)
        {
            throw new ArgumentOutOfRangeException(nameof(mask));
        }

        int kindIndex = -1;
        for (int i = 0; i < Kinds.Count; i++)
        {
            if (Kinds[i] == kind)
            {
                kindIndex = i;
            }
        }

        if (kindIndex < 0)
        {
            throw new ArgumentException("Unknown edge kind " + kind, nameof(kind));
        }

        bool shore = kind == "water";
        Canvas c = new(Width, Height);
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                if (!TileArt.InDiamond(x, y))
                {
                    continue;
                }

                // Distance (in half-pixel units) from each of the four edges of the diamond; 0 on the rim, 32 at the opposite rim.
                int px = (2 * x) + 1 - Width;   // −31..31, left to right
                int py = (2 * y) + 1 - Height;  // −15..15, top to bottom
                int upperLeft = Width - (-px - (2 * py));   // small near the upper-left edge
                int upperRight = Width - (px - (2 * py));
                int lowerRight = Width - (px + (2 * py));
                int lowerLeft = Width - (-px + (2 * py));
                int nearest = int.MaxValue;
                if ((mask & 1) != 0) nearest = Math.Min(nearest, upperLeft);
                if ((mask & 2) != 0) nearest = Math.Min(nearest, upperRight);
                if ((mask & 4) != 0) nearest = Math.Min(nearest, lowerRight);
                if ((mask & 8) != 0) nearest = Math.Min(nearest, lowerLeft);

                uint h = TileArt.Hash((uint)(kindIndex + 60), (uint)((mask * 4) + variant), (uint)((y * Width) + x));
                // Band depth in the same half-pixel units: around 14 (7 px) with a ragged edge of ±4.
                int reach = 11 + (int)(h % 8) + (variant * 2);
                if (nearest > reach + 4)
                {
                    continue;
                }

                Rgba p;
                if (shore)
                {
                    p = Shore(nearest, h);
                }
                else
                {
                    p = TileArt.Surface(kind, x, y, variant + 1);
                }

                // Fade the inner part of the band: a dither so the texture mixes rather than cuts.
                if (nearest > reach)
                {
                    if ((h >> 6) % 3 != 0)
                    {
                        continue;
                    }
                }
                else if (nearest > reach - 4 && (h >> 6) % 4 == 0)
                {
                    continue;
                }

                c.Set(x, y, p);
            }
        }

        return c;
    }

    // Wet sand near the waterline and a thin pale foam line right on the rim.
    private static Rgba Shore(int nearest, uint h)
    {
        if (nearest <= 2)
        {
            return (h >> 9) % 3 == 0 ? Rgba.Hex(0xDCEBF2) : Rgba.Hex(0xBFD8E6);
        }

        Rgba sand = Rgba.Hex(0xB9A77A);
        int tone = (int)((h >> 12) % 7) - 3;
        return nearest <= 6 ? sand.Shift(tone - 6, tone - 8, tone - 10) : sand.Shift(tone);
    }
}
