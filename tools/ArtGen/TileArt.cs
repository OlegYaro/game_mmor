namespace ArtGen;

/// <summary>
/// Isometric diamond tile drawing (32x16 top face, side faces for raised tiles). Top faces are textured per kind
/// (grass blades, leaf litter, rock grain, sand) with no outline, so adjacent tiles of one kind read as one surface;
/// kind-to-kind borders are softened by <see cref="EdgeArt"/> overlays. Water is animated (<see cref="WaterFrames"/>).
/// Rivers have no tiles: the game draws them as ribbons over the land of their bank biome (<c>Game.World.RiverLayer</c>).
/// <para>
/// Each land kind has <see cref="Variants"/> variants. A variant is the kind's base texture plus a small feature set picked
/// by the variant index (<see cref="FeaturesOf"/>): a third of them are plain, the rest carry one or two features (a
/// darker or lighter patch, clover, flowers, a bare spot, pebbles, roots, moss, cracks, lichen, cracked clay...). The
/// side faces of raised tiles differ by variant too: soil layers with roots under a grass lip, stone courses, sand layers.
/// </para>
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
        new("meadow", Rgba.Hex(0x6FAE4E), true),
        new("forest", Rgba.Hex(0x3F7F45), true),
        new("mountain", Rgba.Hex(0x8C8C8A), true),
        new("wasteland", Rgba.Hex(0xC4A672), true),
        new("water", Rgba.Hex(0x2F6FB5), false),
    ];

    /// <summary>Variants per tile kind and height (the renderer picks one by a coordinate hash).</summary>
    public const int Variants = 12;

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

    /// <summary>Draws one tile frame; <paramref name="frame"/> matters for meadow and water only.</summary>
    public static Canvas Draw(int kindIndex, int height, int variant, int frame)
    {
        TileKind kind = Kinds[kindIndex];
        Canvas cell = new(TileWidth, CellHeight(height));
        int raise = HeightStep * height;
        if (height > 0)
        {
            DrawSides(cell, kindIndex, kind, Wrap(variant), raise);
        }

        for (int y = 0; y < TileHeight; y++)
        {
            for (int x = 0; x < TileWidth; x++)
            {
                if (InDiamond(x, y))
                {
                    cell.Set(x, y, Top(kindIndex, x, y, Wrap(variant), frame));
                }
            }
        }

        return cell;
    }

    /// <summary>Texture origin of a tile cell: the pixel that lands on the map cell's ground diamond centre.</summary>
    public static Pt Origin(int height) => new(TileWidth / 2, (TileHeight / 2) + (HeightStep * height));

    /// <summary>Top-face colour of a kind at a pixel (frame 0), used by <see cref="EdgeArt"/> to continue the texture across a border.</summary>
    public static Rgba Surface(string kindId, int x, int y, int variant)
    {
        int kindIndex = -1;
        for (int i = 0; i < Kinds.Count; i++)
        {
            if (Kinds[i].Id == kindId)
            {
                kindIndex = i;
            }
        }

        return kindIndex < 0 ? throw new ArgumentException("Unknown tile kind " + kindId, nameof(kindId)) : Top(kindIndex, x, y, Wrap(variant), 0);
    }

    /// <summary>Names of the features of a variant (empty for a plain one), for documentation and tests.</summary>
    public static IReadOnlyList<string> FeaturesOf(string kindId, int variant)
    {
        int kindIndex = Kinds.Select((k, i) => (k, i)).First(p => p.k.Id == kindId).i;
        (Feature a, Feature b) = FeatureTable[kindIndex][Wrap(variant)];
        return new[] { a, b }.Where(f => f != Feature.Plain).Select(f => f.ToString()).ToArray();
    }

    private static int Wrap(int variant) => ((variant % Variants) + Variants) % Variants;

    private static Rgba Top(int kindIndex, int x, int y, int variant, int frame)
    {
        Rgba baseColour = Kinds[kindIndex].Base;
        return Kinds[kindIndex].Id switch
        {
            "meadow" => Grass(x, y, variant, baseColour, frame),
            "forest" => ForestFloor(x, y, variant, baseColour),
            "mountain" => Rock(x, y, variant, baseColour),
            "wasteland" => Sand(x, y, variant, baseColour),
            _ => Water(x, y, variant, frame, baseColour),
        };
    }

    // ---- Features -------------------------------------------------------------------------------------------------

    private enum Feature
    {
        Plain,
        LightPatch,
        DarkPatch,
        Clover,
        Flowers,
        YellowFlowers,
        BareDirt,
        Pebbles,
        TallGrass,
        LitterLight,
        LitterDense,
        Roots,
        Moss,
        Twig,
        Fern,
        Needles,
        CrackA,
        CrackB,
        Lichen,
        Scree,
        Vein,
        Slabs,
        Weathered,
        RipplesSparse,
        RipplesDense,
        RipplesCross,
        Clay,
        DryGrass,
        Stones,
        Salt,
        Gravel,
    }

    private const Feature P = Feature.Plain;

    // Features per kind (atlas order) and variant. Variants 0, 4, 7 and 10 are plain; EdgeArt borrows variants 1 and 2,
    // so those carry the quietest features of each kind.
    private static readonly (Feature A, Feature B)[][] FeatureTable =
    [
        [(P, P), (Feature.LightPatch, P), (Feature.DarkPatch, P), (Feature.Clover, P), (P, P), (Feature.Flowers, P),
         (Feature.BareDirt, P), (P, P), (Feature.Pebbles, P), (Feature.TallGrass, P), (P, P), (Feature.LightPatch, Feature.YellowFlowers)],
        [(P, P), (Feature.LitterLight, P), (Feature.LitterDense, P), (Feature.Roots, P), (P, P), (Feature.Moss, P),
         (Feature.Twig, P), (P, P), (Feature.Fern, P), (Feature.Needles, P), (P, P), (Feature.Roots, Feature.Moss)],
        [(P, P), (Feature.Lichen, P), (Feature.Scree, P), (Feature.CrackA, P), (P, P), (Feature.Vein, P),
         (Feature.CrackB, P), (P, P), (Feature.Slabs, P), (Feature.Weathered, P), (P, P), (Feature.CrackA, Feature.Lichen)],
        [(P, P), (Feature.Stones, P), (Feature.RipplesSparse, P), (Feature.Clay, P), (P, P), (Feature.DryGrass, P),
         (Feature.RipplesDense, P), (P, P), (Feature.Salt, P), (Feature.Gravel, P), (P, P), (Feature.RipplesCross, Feature.Stones)],
        [(P, P), (P, P), (P, P), (P, P), (P, P), (P, P), (P, P), (P, P), (P, P), (P, P), (P, P), (P, P)],
    ];

    private static bool Has(int kindIndex, int variant, Feature f) => FeatureTable[kindIndex][variant].A == f || FeatureTable[kindIndex][variant].B == f;

    // Overlay layers of one kind and variant, drawn once: Under replaces or shifts the base texture (below meadow blades),
    // Over is painted on top of everything. A pixel with alpha 1 is a relative shift (channel - 128), any other opaque
    // pixel an absolute colour. Bare marks pixels where no blade grows, Tall where blades are dense and long.
    private sealed class Layer
    {
        public Canvas Under { get; } = new(TileWidth, TileHeight);

        public Canvas Over { get; } = new(TileWidth, TileHeight);

        public bool[] Bare { get; } = new bool[TileWidth * TileHeight];

        public bool[] Tall { get; } = new bool[TileWidth * TileHeight];
    }

    private static readonly Layer[][] Layers = BuildLayers();

    private static Rgba Rel(int dr, int dg, int db) => new((byte)(dr + 128), (byte)(dg + 128), (byte)(db + 128), 1);

    private static Rgba Rel(int d) => Rel(d, d, d);

    private static Rgba Apply(Rgba c, Rgba overlay) => overlay.A switch
    {
        0 => c,
        1 => c.Shift(overlay.R - 128, overlay.G - 128, overlay.B - 128),
        _ => overlay with { A = 255 },
    };

    private static Layer[][] BuildLayers()
    {
        Layer[][] all = new Layer[Kinds.Count][];
        for (int k = 0; k < Kinds.Count; k++)
        {
            all[k] = new Layer[Variants];
            for (int v = 0; v < Variants; v++)
            {
                Layer layer = new();
                uint h = Hash(70 + (uint)k, (uint)v, 0);
                int cx = 16 + (int)(h % 13) - 6;
                int cy = 8 + (int)((h >> 4) % 5) - 2;
                foreach (Feature f in new[] { FeatureTable[k][v].A, FeatureTable[k][v].B })
                {
                    DrawFeature(layer, f, cx, cy, (uint)((k * 100) + v));
                }

                all[k][v] = layer;
            }
        }

        return all;
    }

    // Iso distance: an ellipse twice as wide as tall.
    private static int IsoDist2(int x, int y, int cx, int cy) => ((x - cx) * (x - cx)) + (4 * (y - cy) * (y - cy));

    // Calls `paint` for every diamond pixel of a ragged iso blob of radius r around (cx, cy); the edge wobbles by one pixel.
    private static void Blob(int cx, int cy, int r, uint salt, Action<int, int, int> paint)
    {
        for (int y = 0; y < TileHeight; y++)
        {
            for (int x = 0; x < TileWidth; x++)
            {
                if (!InDiamond(x, y))
                {
                    continue;
                }

                int wobble = (int)(Hash(salt, (uint)(x / 2), (uint)y) % 3) - 1;
                int rr = r + wobble;
                int d = IsoDist2(x, y, cx, cy);
                if (d < rr * rr)
                {
                    paint(x, y, d * 100 / Math.Max(1, rr * rr));
                }
            }
        }
    }

    // A point within an iso radius of the centre, chosen by hash; stays inside the diamond with a 2 px margin.
    private static Pt Scatter(int cx, int cy, int r, uint salt, int i)
    {
        for (int attempt = 0; attempt < 8; attempt++)
        {
            uint h = Hash(salt, (uint)i, (uint)attempt + 7);
            int x = cx + (int)(h % (uint)((2 * r) + 1)) - r;
            int y = cy + (int)((h >> 8) % (uint)(r + 1)) - (r / 2);
            if (InDiamond(x, y) && InDiamond(x - 2, y) && InDiamond(x + 2, y) && InDiamond(x, y - 1) && InDiamond(x, y + 1))
            {
                return new Pt(x, y);
            }
        }

        return new Pt(cx, cy);
    }

    private static void SetIn(Canvas c, int x, int y, Rgba col)
    {
        if (InDiamond(x, y))
        {
            c.Set(x, y, col);
        }
    }

    private static void DrawFeature(Layer l, Feature f, int cx, int cy, uint salt)
    {
        switch (f)
        {
            case Feature.LightPatch:
                Blob(cx, cy, 9, salt, (x, y, d) => l.Under.Set(x, y, d < 45 ? Rel(14, 16, 3) : d < 80 || (x + y) % 2 == 0 ? Rel(8, 9, 1) : Rel(0)));
                break;
            case Feature.DarkPatch:
                Blob(cx, cy, 9, salt, (x, y, d) => l.Under.Set(x, y, d < 45 ? Rel(-16, -8, -12) : d < 80 || (x + y) % 2 == 0 ? Rel(-9, -4, -6) : Rel(0)));
                break;
            case Feature.Clover:
                for (int i = 0; i < 6; i++)
                {
                    Pt p = Scatter(cx, cy, 7, salt, i);
                    SetIn(l.Under, p.X, p.Y, Rgba.Hex(0x3E8238));
                    SetIn(l.Under, p.X - 1, p.Y, Rgba.Hex(0x58A84C));
                    SetIn(l.Under, p.X + 1, p.Y, Rgba.Hex(0x4E9A44));
                    SetIn(l.Under, p.X, p.Y - 1, Rgba.Hex(0x74C060));
                    if (i % 3 == 0)
                    {
                        SetIn(l.Over, p.X, p.Y - 2, Rgba.Hex(0xE8D8E8));
                    }
                }

                break;
            case Feature.Flowers:
            case Feature.YellowFlowers:
                Rgba petal = f == Feature.Flowers ? Rgba.Hex(0xF4F1E8) : Rgba.Hex(0xF2D24A);
                Rgba centre = f == Feature.Flowers ? Rgba.Hex(0xF2C230) : Rgba.Hex(0xE89A2A);
                for (int i = 0; i < 7; i++)
                {
                    Pt p = Scatter(cx, cy, 6, salt + 11, i);
                    SetIn(l.Under, p.X, p.Y + 1, Rel(-18, -10, -12));
                    SetIn(l.Over, p.X, p.Y, i % 3 == 0 ? centre : petal);
                    if (i % 2 == 0)
                    {
                        SetIn(l.Over, p.X + 1, p.Y, petal.Scale(88));
                    }
                }

                break;
            case Feature.BareDirt:
                Blob(cx, cy, 7, salt, (x, y, d) => l.Under.Set(x, y, Rel(-10, -8, -8)));
                Blob(cx, cy, 5, salt + 1, (x, y, d) =>
                {
                    uint h = Hash(salt, (uint)x, (uint)y);
                    Rgba soil = Rgba.Hex(0x7C5E3E).Shift((int)(h % 7) - 3);
                    l.Under.Set(x, y, h % 9 == 0 ? soil.Scale(80) : h % 11 == 0 ? soil.Shift(16) : soil);
                    l.Bare[(y * TileWidth) + x] = true;
                });
                break;
            case Feature.Pebbles:
            case Feature.Stones:
                Rgba grey = f == Feature.Pebbles ? Rgba.Hex(0x9A9DA3) : Rgba.Hex(0xA39A8C);
                int count = f == Feature.Pebbles ? 4 : 3;
                for (int i = 0; i < count; i++)
                {
                    Pt p = Scatter(cx, cy, 7, salt + 23, i);
                    int w = 2 + (int)(Hash(salt, (uint)i, 5) % 2);
                    Rgba tone = grey.Shift((int)(Hash(salt, (uint)i, 6) % 4 * 6) - 9);
                    for (int dx = 0; dx < w; dx++)
                    {
                        SetIn(l.Under, p.X + dx, p.Y, tone);
                        SetIn(l.Under, p.X + dx + 1, p.Y + 1, Rel(-22, -20, -16));
                        if (dx < w - 1)
                        {
                            SetIn(l.Under, p.X + dx, p.Y - 1, tone.Shift(24));
                        }
                    }
                }

                break;
            case Feature.TallGrass:
                Blob(cx, cy, 9, salt, (x, y, d) =>
                {
                    l.Under.Set(x, y, d < 60 ? Rel(-10, -4, -12) : Rel(-5, -2, -6));
                    l.Tall[(y * TileWidth) + x] = true;
                });
                break;
            case Feature.Roots:
                Rgba root = Rgba.Hex(0x5A3E26);
                for (int i = 0; i < 3; i++)
                {
                    uint h = Hash(salt, (uint)i, 31);
                    Pt a = new(cx - 10 + (int)(h % 3), cy - 2 + (i * 2) - 2);
                    Pt b = new(cx - 4 + (int)((h >> 4) % 3), cy - 1 + i);
                    Pt e = new(cx + 2 + (int)((h >> 8) % 5), cy + i - 1 + (int)((h >> 12) % 3) - 1);
                    LineIn(l.Under, a, b, root);
                    LineIn(l.Under, new Pt(a.X, a.Y - 1), new Pt(b.X, b.Y - 1), root.Shift(26));
                    LineIn(l.Under, b, e, root.Shift(8));
                }

                break;
            case Feature.Moss:
                Blob(cx + 2, cy, 7, salt, (x, y, d) => l.Under.Set(x, y, d < 40 ? Rel(22, 32, 0) : d < 85 || (x + y) % 2 == 0 ? Rel(12, 20, -2) : Rel(0)));
                break;
            case Feature.Twig:
                Rgba twig = Rgba.Hex(0x7A5634);
                LineIn(l.Under, new Pt(cx - 6, cy + 2), new Pt(cx + 5, cy - 2), twig);
                LineIn(l.Under, new Pt(cx - 5, cy + 3), new Pt(cx + 5, cy - 1), Rel(-14, -12, -10));
                LineIn(l.Under, new Pt(cx, cy), new Pt(cx + 2, cy + 2), twig.Shift(12));
                SetIn(l.Under, cx + 5, cy - 2, twig.Shift(30));
                SetIn(l.Under, cx - 2, cy, Rgba.Hex(0x4E9A3E));
                break;
            case Feature.Fern:
                Rgba frond = Rgba.Hex(0x3C8A3A);
                (int Dx, int Dy)[] tips = [(-7, -2), (-6, 2), (6, -2), (7, 2), (0, -4), (-2, 3), (3, 3)];
                foreach ((int dx, int dy) in tips)
                {
                    LineIn(l.Under, new Pt(cx, cy), new Pt(cx + dx, cy + dy), frond);
                    SetIn(l.Under, cx + dx, cy + dy, frond.Shift(30, 34, 12));
                    SetIn(l.Under, cx + (dx / 2), cy + (dy / 2) - 1, frond.Shift(20, 24, 8));
                }

                SetIn(l.Under, cx, cy, Rgba.Hex(0x23502A));
                break;
            case Feature.Needles:
                Blob(cx, cy, 9, salt, (x, y, d) =>
                {
                    uint h = Hash(salt, (uint)x, (uint)y);
                    if (h % 3 == 0)
                    {
                        l.Under.Set(x, y, (h >> 4) % 2 == 0 ? Rgba.Hex(0x8A5A32) : Rgba.Hex(0x9E6E3E));
                    }
                    else if (d < 70)
                    {
                        l.Under.Set(x, y, Rel(8, -2, -8));
                    }
                });
                break;
            case Feature.CrackA:
                Crack(l, [new Pt(cx - 10, cy - 1), new Pt(cx - 5, cy + 1), new Pt(cx - 1, cy), new Pt(cx + 4, cy + 2), new Pt(cx + 9, cy + 1)]);
                break;
            case Feature.CrackB:
                Crack(l, [new Pt(cx - 8, cy + 3), new Pt(cx - 3, cy + 1), new Pt(cx + 1, cy)]);
                Crack(l, [new Pt(cx + 1, cy), new Pt(cx + 5, cy - 3), new Pt(cx + 8, cy - 3)]);
                Crack(l, [new Pt(cx + 1, cy), new Pt(cx + 5, cy + 2), new Pt(cx + 9, cy + 3)]);
                break;
            case Feature.Lichen:
                for (int i = 0; i < 4; i++)
                {
                    Pt p = Scatter(cx, cy, 9, salt + 41, i);
                    Rgba col = i % 3 == 2 ? Rgba.Hex(0xA88A5A) : Rgba.Hex(0x98A060);
                    SetIn(l.Under, p.X, p.Y, col);
                    SetIn(l.Under, p.X + 1, p.Y, col.Shift(-14));
                    SetIn(l.Under, p.X, p.Y - 1, col.Shift(16));
                    if (i % 2 == 0)
                    {
                        SetIn(l.Under, p.X - 1, p.Y, col.Shift(-8));
                        SetIn(l.Under, p.X + 1, p.Y + 1, col.Shift(-20));
                    }
                }

                break;
            case Feature.Scree:
                Blob(cx, cy, 8, salt, (x, y, d) =>
                {
                    uint h = Hash(salt, (uint)x, (uint)y);
                    l.Under.Set(x, y, (h % 5) switch { 0 => Rel(26), 1 => Rel(-22), 2 => Rel(12), _ => Rel(-4) });
                });
                break;
            case Feature.Vein:
                for (int x = cx - 11; x <= cx + 11; x++)
                {
                    int y = cy + ((x - cx) / 4) + (int)(Hash(salt, (uint)(x / 3), 3) % 2);
                    SetIn(l.Under, x, y, Rel(26, 26, 22));
                    if ((x + cx) % 3 != 0)
                    {
                        SetIn(l.Under, x, y + 1, Rel(-12));
                    }
                }

                break;
            case Feature.Slabs:
                Pt[] slab = [new Pt(cx - 9, cy), new Pt(cx - 1, cy - 4), new Pt(cx + 8, cy - 1), new Pt(cx + 1, cy + 4)];
                for (int y = 0; y < TileHeight; y++)
                {
                    for (int x = 0; x < TileWidth; x++)
                    {
                        if (InDiamond(x, y) && Math.Abs(x - cx) + (2 * Math.Abs(y - cy)) < 8)
                        {
                            l.Under.Set(x, y, Rel(7));
                        }
                    }
                }

                for (int i = 0; i < slab.Length; i++)
                {
                    Pt a = slab[i];
                    Pt b = slab[(i + 1) % slab.Length];
                    LineIn(l.Under, a, b, i < 2 ? Rel(16) : Rel(-26));
                }

                break;
            case Feature.Weathered:
                Blob(cx, cy, 9, salt, (x, y, d) =>
                {
                    uint h = Hash(salt, (uint)x, (uint)y);
                    l.Under.Set(x, y, h % 7 == 0 ? Rel(-24, -22, -16) : d < 55 ? Rel(-12, -10, -6) : Rel(-6, -5, -3));
                });
                break;
            case Feature.Clay:
                ClayPatch(l, cx, cy, salt);
                break;
            case Feature.DryGrass:
                Rgba[] tones = [Rgba.Hex(0xDCC27C), Rgba.Hex(0xA0804A), Rgba.Hex(0xBE9A58)];
                for (int i = 0; i < 3; i++)
                {
                    Pt p = Scatter(cx, cy, 7, salt + 53, i);
                    SetIn(l.Under, p.X, p.Y + 1, Rel(-16, -16, -12));
                    for (int b = -1; b <= 1; b++)
                    {
                        int len = 2 + (int)(Hash(salt, (uint)i, (uint)(b + 5)) % 2) + (b == 0 ? 1 : 0);
                        for (int k = 0; k < len; k++)
                        {
                            SetIn(l.Over, p.X + b + (b * k / 2), p.Y - k, tones[(i + b + 3) % 3]);
                        }
                    }
                }

                break;
            case Feature.Salt:
                Blob(cx, cy, 7, salt, (x, y, d) =>
                {
                    uint h = Hash(salt, (uint)x, (uint)y);
                    l.Under.Set(x, y, d < 50 ? Rel(16 + (int)(h % 5), 18 + (int)(h % 5), 22) : (x + y) % 2 == 0 ? Rel(9, 10, 12) : Rel(3));
                });
                break;
            case Feature.Gravel:
                Blob(cx, cy, 8, salt, (x, y, d) =>
                {
                    uint h = Hash(salt, (uint)x, (uint)y);
                    l.Under.Set(x, y, (h % 9) switch { 0 => Rgba.Hex(0x9A9080), 1 or 2 => Rel(-14, -14, -10), 3 => Rel(10, 8, 4), _ => Rel(-7, -7, -5) });
                });
                break;
            default:
                break;
        }
    }

    private static void LineIn(Canvas c, Pt a, Pt b, Rgba col)
    {
        Canvas tmp = new(TileWidth, TileHeight);
        tmp.Line(a.X, a.Y, b.X, b.Y, col);
        for (int y = 0; y < TileHeight; y++)
        {
            for (int x = 0; x < TileWidth; x++)
            {
                if (tmp.Get(x, y).A != 0)
                {
                    SetIn(c, x, y, col);
                }
            }
        }
    }

    // A jagged dark crack through the points with a lit lip below it.
    private static void Crack(Layer l, Pt[] points)
    {
        for (int i = 0; i + 1 < points.Length; i++)
        {
            LineIn(l.Under, new Pt(points[i].X, points[i].Y + 1), new Pt(points[i + 1].X, points[i + 1].Y + 1), Rel(14));
        }

        for (int i = 0; i + 1 < points.Length; i++)
        {
            LineIn(l.Under, points[i], points[i + 1], Rel(-36));
        }
    }

    // Cracked clay: a reddish patch split into plates by the borders of a few seed cells.
    private static void ClayPatch(Layer l, int cx, int cy, uint salt)
    {
        Pt[] seeds = Enumerable.Range(0, 6).Select(i => Scatter(cx, cy, 9, salt + 61, i)).ToArray();
        Blob(cx, cy, 9, salt, (x, y, d) =>
        {
            int best = int.MaxValue;
            int second = int.MaxValue;
            foreach (Pt s in seeds)
            {
                int dd = IsoDist2(x, y, s.X, s.Y);
                if (dd < best)
                {
                    second = best;
                    best = dd;
                }
                else if (dd < second)
                {
                    second = dd;
                }
            }

            bool crack = second - best < 9;
            uint h = Hash(salt, (uint)x, (uint)y);
            Rgba plate = Rgba.Hex(0xB98C62).Shift((int)(h % 5) - 2);
            l.Under.Set(x, y, crack ? Rgba.Hex(0x94704C) : d > 80 && (x + y) % 2 == 0 ? Rel(-6, -10, -10) : plate);
        });
    }

    // ---- Side faces -----------------------------------------------------------------------------------------------

    // Lowest top-face row of column x (the side face starts one row below); hh - 1 for the two edge columns.
    private static int DiamondBottom(int x)
    {
        for (int y = TileHeight - 1; y >= 0; y--)
        {
            if (InDiamond(x, y))
            {
                return y;
            }
        }

        return (TileHeight / 2) - 1;
    }

    private static readonly Rgba Soil = Rgba.Hex(0x76553A);

    // Side faces of a raised block: two shaded planes (left lighter) with a soft 1 px rim. Meadow and forest show a
    // grass lip over soil layers with roots and stones, mountain shows stone courses with occasional lichen, wasteland
    // shows wavy sand layers. Layers run parallel to the top edge, at a depth counted from the lip.
    private static void DrawSides(Canvas cell, int kindIndex, TileKind kind, int variant, int raise)
    {
        int hw = TileWidth / 2;
        int hh = TileHeight / 2;
        cell.FillPolygon([new Pt(0, hh), new Pt(hw, TileHeight), new Pt(hw, TileHeight + raise), new Pt(0, hh + raise)], kind.Base);
        cell.FillPolygon([new Pt(TileWidth, hh), new Pt(hw, TileHeight), new Pt(hw, TileHeight + raise), new Pt(TileWidth, hh + raise)], kind.Base);
        for (int x = 0; x < TileWidth; x++)
        {
            int top = DiamondBottom(x) + 1;
            for (int y = top; y < cell.Height; y++)
            {
                if (cell.Get(x, y).A == 0)
                {
                    continue;
                }

                int d = y - top;
                Rgba p = kind.Id switch
                {
                    "meadow" or "forest" => SoilSide(kindIndex, kind, variant, x, d),
                    "mountain" => StoneSide(variant, kind.Base, x, d),
                    _ => SandSide(variant, kind.Base, x, d),
                };
                cell.Set(x, y, x < hw ? p.Scale(84) : p.Scale(64));
            }
        }

        // Roots hanging through the soil: a few thin strands from below the lip, chosen by variant.
        if (kind.Id is "meadow" or "forest")
        {
            int strands = kind.Id == "forest" ? 3 : 1 + (variant % 3 == 0 ? 1 : 0);
            for (int i = 0; i < strands; i++)
            {
                uint h = Hash(90 + (uint)kindIndex, (uint)variant, (uint)i);
                int x0 = 2 + (int)(h % 28);
                int len = 3 + (int)((h >> 5) % (uint)Math.Max(2, raise - 2));
                int dir = (h >> 9) % 2 == 0 ? 1 : -1;
                int top = DiamondBottom(x0) + 1;
                for (int d = 2; d < 2 + len; d++)
                {
                    int x = x0 + (dir * (d / 4));
                    int y = top + d;
                    if (x is >= 1 and < TileWidth - 1 && cell.Get(x, y).A != 0 && y < DiamondBottom(x) + 1 + raise)
                    {
                        cell.Set(x, y, Rgba.Hex(0x4A3320).Scale(x < hw ? 90 : 70));
                    }
                }
            }
        }

        // Only the bottom rim is outlined: vertical rims would show as seams between neighbouring cliff tiles.
        Rgba edge = kind.Base.Scale(40);
        cell.Line(0, hh - 1 + raise, hw - 1, TileHeight - 2 + raise, edge);
        cell.Line(hw, TileHeight - 2 + raise, TileWidth - 1, hh - 1 + raise, edge);
    }

    // Grass lip 2-3 px deep (a blade hangs a little lower here and there), then soil bands in three browns with stones.
    private static Rgba SoilSide(int kindIndex, TileKind kind, int variant, int x, int d)
    {
        uint col = Hash(80 + (uint)kindIndex, (uint)variant, (uint)x);
        int lip = 2 + (int)(col % 2) + (col % 7 == 0 ? 2 : 0);
        if (d < lip)
        {
            Rgba grass = kind.Id == "forest" ? kind.Base.Shift(-4, 2, -6) : kind.Base;
            return d == 0 ? grass.Shift(10, 14, 4) : d == lip - 1 ? grass.Shift(-14, -12, -8) : grass;
        }

        uint h = Hash(81 + (uint)kindIndex, (uint)variant, (uint)((d * TileWidth) + x));
        if (h % 37 == 0)
        {
            return Rgba.Hex(0x9A968E);
        }

        int wave = (int)(Hash(82, (uint)variant, (uint)(x / 5)) % 2);
        int band = ((d + wave + (variant % 3)) / 3) % 3;
        Rgba soil = kind.Id == "forest" ? Soil.Shift(-12, -12, -8) : Soil;
        soil = band switch { 0 => soil, 1 => soil.Shift(-12, -10, -6), _ => soil.Shift(8, 6, 2) };
        return soil.Shift((int)(h % 5) - 2);
    }

    // Stone courses 4 px tall with staggered joints; the top row of each stone is lit, joints dark; lichen on some variants.
    private static Rgba StoneSide(int variant, Rgba stone, int x, int d)
    {
        int course = d / 4;
        int row = d % 4;
        int jointStep = 7 + (int)(Hash(83, (uint)variant, (uint)course) % 4);
        int shift = (int)(Hash(84, (uint)variant, (uint)course) % 8);
        uint h = Hash(85, (uint)variant, (uint)((d * TileWidth) + x));
        Rgba c = stone.Shift((int)(Hash(86, (uint)variant, (uint)((course * 8) + ((x + shift) / jointStep))) % 9) - 4);
        if (row == 3 || (x + shift) % jointStep == 0)
        {
            return c.Shift(-26);
        }

        if (row == 0)
        {
            c = c.Shift(12);
        }

        bool lichen = variant % 3 == 1 && course < 2 && h % 9 == 0;
        return lichen ? Rgba.Hex(0xA8AE52) : c.Shift((int)(h % 5) - 2);
    }

    // Sand layers 2-3 px thick that wave a little; a pale crest at the top and the odd pebble.
    private static Rgba SandSide(int variant, Rgba sand, int x, int d)
    {
        uint h = Hash(87, (uint)variant, (uint)((d * TileWidth) + x));
        if (d == 0)
        {
            return sand.Shift(10, 8, 4);
        }

        if (h % 43 == 0)
        {
            return Rgba.Hex(0x8E8676);
        }

        int wave = (int)(Hash(88, (uint)variant, (uint)(x / 6)) % 2);
        int band = ((d + wave + variant) / 3) % 3;
        Rgba c = band switch { 0 => sand, 1 => sand.Shift(-12, -16, -14), _ => sand.Shift(-4, -8, -10) };
        return c.Shift((int)(h % 5) - 2);
    }

    // ---- Top-face textures ----------------------------------------------------------------------------------------

    // Per-variant tint: kept within a few points so the map is varied but not noisy.
    private static readonly (int R, int G, int B)[] MeadowTints =
        [(0, 0, 0), (3, 2, -2), (-2, 0, 2), (0, 0, 0), (4, 3, -3), (-3, -1, 2), (2, 2, -1), (-2, -2, 1), (0, 0, 0), (-2, 1, -2), (3, 3, -2), (0, 0, 0)];

    // Tip offset of a meadow blade per frame: 0, 2, 1 px to the right, so the loop never jumps by more than 2 px.
    private static readonly int[] MeadowSway = [0, 2, 1];

    // Meadow: three greens in soft patches, blades 3-4 px tall (4-5 in tall grass) that lean with the frame (the root
    // stays, the tip moves up to 2 px), a darker root pixel under each blade; then the variant's features.
    private static Rgba Grass(int x, int y, int variant, Rgba baseColour, int frame)
    {
        Layer layer = Layers[0][variant];
        uint h = Hash(1, (uint)variant, (uint)((y * TileWidth) + x));
        uint patch = Hash(2, (uint)variant, (uint)(((y / 3) * TileWidth) + (x / 4)));
        int tone = ((int)(patch % 3) - 1) * 6;
        (int tr, int tg, int tb) = MeadowTints[variant];
        Rgba c = baseColour.Shift(tone + tr, tone + 2 + tg, (tone / 2) + tb);
        c = Apply(c.Shift((int)((h >> 8) % 5) - 2), layer.Under.Get(x, y));

        Rgba? blade = Blade(layer, x, y, variant, frame, c);
        Rgba result = blade ?? c;
        if (blade is null && y > 0 && InDiamond(x, y - 1) && IsRoot(layer, x, y - 1, variant) > 0)
        {
            result = c.Shift(-12, -10, -8);
        }

        return Apply(result, layer.Over.Get(x, y));
    }

    // Blade length when a blade is rooted at (rx, ry), else 0.
    private static int IsRoot(Layer layer, int rx, int ry, int variant)
    {
        int i = (ry * TileWidth) + rx;
        if (layer.Bare[i])
        {
            return 0;
        }

        uint root = Hash(1, (uint)variant, (uint)i);
        if (layer.Tall[i])
        {
            return root % 4 == 0 ? 4 + (int)((root >> 12) % 2) : 0;
        }

        return root % 13 == 0 ? 3 + (int)((root >> 12) % 2) : 0;
    }

    // Blade pixel k rows above its root at (rx, ry), shifted right by tip * k / (len - 1); darker at the root, lightest at the tip.
    private static Rgba? Blade(Layer layer, int x, int y, int variant, int frame, Rgba c)
    {
        for (int k = 0; k < 5; k++)
        {
            int ry = y + k;
            for (int dx = 0; dx <= 2; dx++)
            {
                int rx = x - dx;
                if (rx < 0 || ry >= TileHeight || !InDiamond(rx, ry))
                {
                    continue;
                }

                int len = IsRoot(layer, rx, ry, variant);
                if (len == 0 || k >= len || (MeadowSway[frame % MeadowFrames] * k / (len - 1)) != dx)
                {
                    continue;
                }

                bool tall = layer.Tall[(ry * TileWidth) + rx];
                Rgba tip = tall ? c.Shift(26, 26, 4) : c.Shift(22, 28, 10);
                return k == len - 1 ? tip : k == 0 ? c.Shift(2, 6, -2) : c.Shift(12, 18, 6);
            }
        }

        return null;
    }

    // Forest floor: a darker green base, moss patches (coarse noise, yellow-green), brown leaf litter whose density depends
    // on the variant, a few dark dots; then the variant's features.
    private static Rgba ForestFloor(int x, int y, int variant, Rgba baseColour)
    {
        Layer layer = Layers[1][variant];
        uint h = Hash(3, (uint)variant, (uint)((y * TileWidth) + x));
        uint patch = Hash(4, (uint)variant, (uint)(((y / 2) * TileWidth) + (x / 3)));
        uint moss = Hash(9, (uint)variant, (uint)(((y / 3) * TileWidth) + ((x + (y % 2)) / 5)));
        int tone = ((int)(patch % 3) - 1) * 6;
        Rgba c = baseColour.Shift(tone - 12, tone - 10, tone - 10);
        if (moss % 5 == 0)
        {
            c = c.Shift(12, 18, -2);
        }

        int litter = Has(1, variant, Feature.LitterDense) ? 8 : Has(1, variant, Feature.LitterLight) ? 4 : 1;
        int r = (int)(h % 34);
        Rgba[] leaves = [Rgba.Hex(0x6B5A3A), Rgba.Hex(0x7A5C38), Rgba.Hex(0x86703E)];
        Rgba p = r < litter ? leaves[(h >> 8) % 3].Shift((int)((h >> 10) % 9) - 4)
            : r < litter + 3 ? c.Shift(8, 14, 2)
            : r == litter + 3 ? Rgba.Hex(0x1E3A24)
            : r == litter + 4 ? c.Shift(-12, -10, -8)
            : c.Shift((int)((h >> 8) % 5) - 2);
        return Apply(Apply(p, layer.Under.Get(x, y)), layer.Over.Get(x, y));
    }

    // Mountain: grey rock grain with faint cracks and a few pale and dark chips; then the variant's features.
    private static Rgba Rock(int x, int y, int variant, Rgba baseColour)
    {
        Layer layer = Layers[2][variant];
        uint h = Hash(5, (uint)variant, (uint)((y * TileWidth) + x));
        uint crack = Hash(6, (uint)variant, (uint)((((y + (x / 5)) / 4) * TileWidth) + ((x - (y / 2)) / 6)));
        int tint = (variant % 3) - 1;
        Rgba c = baseColour.Shift((int)((h >> 8) % 9) - 4 + tint, (int)((h >> 8) % 9) - 4, (int)((h >> 8) % 9) - 4 - tint);
        Rgba p = crack % 5 == 0 && (x + y) % 7 == 0 ? c.Shift(-20) : (h % 17) switch { 0 => c.Shift(18), 1 => c.Shift(-16), _ => c };
        return Apply(Apply(p, layer.Under.Get(x, y)), layer.Over.Get(x, y));
    }

    // Per-variant tint of the sand: warm (redder) and cool (greyer) shades, kept small.
    private static readonly (int R, int G, int B)[] SandTints =
        [(0, 0, 0), (4, 2, -3), (-3, -2, 1), (0, 0, 0), (3, 0, -3), (-2, -2, 2), (5, 3, -1), (0, 0, 0), (-2, -1, 1), (2, 1, -2), (-3, -3, 0), (0, 0, 0)];

    // Wasteland: tinted sand with soft wind ripples (a 2 px dark trough with a lit crest beside it, gently wavy). The ripple
    // period and contrast depend on the variant (sparse, dense, crossing); then the variant's features.
    private static Rgba Sand(int x, int y, int variant, Rgba baseColour)
    {
        Layer layer = Layers[3][variant];
        uint h = Hash(7, (uint)variant, (uint)((y * TileWidth) + x));
        (int tr, int tg, int tb) = SandTints[variant];
        (int period, int trough, int crest) = Has(3, variant, Feature.RipplesSparse) ? (13, -12, 8)
            : Has(3, variant, Feature.RipplesDense) ? (6, -9, 5)
            : Has(3, variant, Feature.RipplesCross) ? (8, -11, 6)
            : (9, -7, 4);
        int wave = (int)(Hash(10, (uint)variant, (uint)(x / 4)) % 2);
        bool cross = Has(3, variant, Feature.RipplesCross) ^ (variant % 2 == 1);
        int along = cross ? (2 * y) - x + TileWidth : x + (2 * y);
        int phase = (along + wave + (variant * 3)) % period;
        int ripple = phase < 2 ? trough : phase < 4 ? crest : 0;
        Rgba c = baseColour.Shift(tr + ripple, tg + ripple, tb + ripple).Shift((int)((h >> 8) % 5) - 2);
        Rgba p = (h % 29) switch
        {
            0 => c.Shift(-20, -18, -14),
            1 => c.Shift(14, 12, 6),
            _ => c,
        };
        return Apply(Apply(p, layer.Under.Get(x, y)), layer.Over.Get(x, y));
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
public sealed record TileKind(string Id, Rgba Base, bool Raisable);
