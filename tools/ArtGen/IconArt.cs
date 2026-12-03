using Game.Ui;
using static ArtGen.Ramps;
using static ArtGen.Shape;

namespace ArtGen;

/// <summary>
/// The icon atlas <c>src/Game/art/atlas_icons.png</c> (iteration 2 wave 2; redrawn for UI v2 wave 2, FINAL-SPEC §6): every icon is
/// a 16×16 pixel sprite drawn with the mockup rasteriser (<see cref="Pix"/>: four-tone material ramps lit from the top left, Bayer
/// dithering only where tones meet, inner part lines and a selective outline), enlarged ×4 into a 64×64 cell (order and place from
/// <see cref="IconAtlasLayout"/>, which the game reads too). The drawings are the approved mockup sprites
/// (<c>docs/ui-redesign/v2/shared/sprites.js</c>); ids the mockups lack are drawn in the same manner. Profession icons are the
/// head and shoulders of a portrait (<see cref="PortraitArt"/>). The dark outline keeps every icon readable on dark glass and on
/// light paper. Silhouettes differ by shape, never by colour alone. Deterministic: no random generator.
/// </summary>
public static class IconArt
{
    /// <summary>Repo-relative path of the atlas.</summary>
    public const string AtlasPath = "src/Game/" + IconAtlasLayout.ResourcePath;

    // The portrait each profession icon is cut from.
    private static readonly Dictionary<string, string> Professions = new(StringComparer.Ordinal)
    {
        ["prof_builder"] = "builder", ["prof_lumberjack"] = "hale", ["prof_stonemason"] = "stonemason_1", ["prof_miner"] = "miner_1",
        ["prof_farmer"] = "emmett", ["prof_hunter"] = "hunter_1", ["prof_guard"] = "edric", ["prof_archer"] = "wistan",
        ["prof_craftsman"] = "fenna", ["prof_blacksmith"] = "cedric", ["prof_healer"] = "brina", ["prof_armorer"] = "armorer_1",
    };

    // cos and sin of 22.5° + k·45° (the eight teeth of a gear), written out so no platform's trigonometry is involved.
    private static readonly (double C, double S)[] Eighths =
    [
        (0.9238795325112867, 0.3826834323650898), (0.3826834323650898, 0.9238795325112867),
        (-0.3826834323650898, 0.9238795325112867), (-0.9238795325112867, 0.3826834323650898),
        (-0.9238795325112867, -0.3826834323650898), (-0.3826834323650898, -0.9238795325112867),
        (0.3826834323650898, -0.9238795325112867), (0.9238795325112867, -0.3826834323650898),
    ];

    // cos and sin of k·60° (the six teeth of a small gear).
    private static readonly (double C, double S)[] Sixths =
    [
        (1, 0), (0.5, 0.8660254037844386), (-0.5, 0.8660254037844386), (-1, 0), (-0.5, -0.8660254037844386), (0.5, -0.8660254037844386),
    ];

    private static readonly Rgba Ink = Rgba.Hex(0x2a1c14);

    /// <summary>Draws the whole atlas.</summary>
    public static Canvas Generate()
    {
        var atlas = new Canvas(IconAtlasLayout.Width, IconAtlasLayout.Height);
        for (int i = 0; i < IconAtlasLayout.Ids.Count; i++)
        {
            Canvas icon = Draw(IconAtlasLayout.Ids[i]);
            int ox = i % IconAtlasLayout.Columns * IconAtlasLayout.Cell;
            int oy = i / IconAtlasLayout.Columns * IconAtlasLayout.Cell;
            for (int y = 0; y < IconAtlasLayout.Cell; y++)
            {
                for (int x = 0; x < IconAtlasLayout.Cell; x++)
                {
                    atlas.Set(ox + x, oy + y, icon.Get(x / IconAtlasLayout.Scale, y / IconAtlasLayout.Scale));
                }
            }
        }

        return atlas;
    }

    /// <summary>The PNG bytes of the atlas.</summary>
    public static byte[] Png() => PngWriter.Encode(Generate());

    /// <summary>One icon at its logical size (16×16), finished: shaded and outlined.</summary>
    public static Canvas Draw(string id)
    {
        var g = new Pix(IconAtlasLayout.Logical, IconAtlasLayout.Logical);
        if (Professions.TryGetValue(id, out string? portrait))
        {
            // The head and shoulders of the portrait (already outlined).
            return g.Blit(PortraitArt.Draw(portrait), -4, -2).ToCanvas();
        }

        Paint(g, id);
        return g.Outline().ToCanvas();
    }

    /// <summary>The silhouette of an icon: true where a pixel is drawn opaque (outline included).</summary>
    public static bool[] Mask(string id)
    {
        Canvas icon = Draw(id);
        bool[] mask = new bool[IconAtlasLayout.Logical * IconAtlasLayout.Logical];
        for (int y = 0; y < IconAtlasLayout.Logical; y++)
        {
            for (int x = 0; x < IconAtlasLayout.Logical; x++)
            {
                mask[(y * IconAtlasLayout.Logical) + x] = icon.Get(x, y).A == 255;
            }
        }

        return mask;
    }

    private static int Fl(double v) => (int)Math.Floor(v);

    // JavaScript's Math.round (half up), as the mockup rounds.
    private static int Rn(double v) => (int)Math.Floor(v + 0.5);

    internal static void Sparkle(Pix g, int x, int y)
    {
        Rgba core = Rgba.Hex(0xffffff), ray = Rgba.Hex(0xfff6d0);
        g.P(x, y, core, true).P(x - 1, y, ray, true).P(x + 1, y, ray, true).P(x, y - 1, ray, true).P(x, y + 1, ray, true);
    }

    private static void LogEnd(Pix g, double cx, double cy, double rx, double ry)
    {
        g.F(E(cx, cy, rx + 0.6, ry + 0.5), Bark, tone: 0, ol: true);
        g.F(E(cx + 0.1, cy, rx - 0.2, ry - 0.2), Grain, tone: 2);
        g.P(Fl(cx) - 1, Fl(cy) - 1, Grain, 4);
        g.P(Fl(cx), Fl(cy), Grain, 0).P(Fl(cx), Fl(cy) + 1, Grain, 1);
    }

    internal static void LogH(Pix g, double x0, double cy, double len, double r)
    {
        g.F(Or(R(x0, cy - r, len, 2 * r), E(x0 + len, cy, r * 0.55, r)), Bark, sh: Light.CylinderH, cy: cy, ry: r, ol: true);
        for (int x = (int)Math.Ceiling(x0 + 2); x < x0 + len; x += 3)
        {
            g.Tone(x, Rn(cy - 1), 1);
            g.Tone(x + 1, Rn(cy + 1), 1);
        }

        g.F(E(x0, cy, (r * 0.62) + 0.6, r + 0.5), Bark, tone: 0, ol: true);
        g.F(E(x0 + 0.2, cy, (r * 0.62) - 0.1, r - 0.35), Grain, tone: 3);
        g.P(Fl(x0), Fl(cy), Grain, 1).P(Fl(x0), Fl(cy) - 1, Grain, 2).P(Fl(x0) - 1, Fl(cy) - 2, Grain, 4);
    }

    internal static void Block(Pix g, double x, double y, double w, double h, double d, Ramp r)
    {
        g.F(P(x, y, x + d, y - d, x + w + d, y - d, x + w, y), r, tone: 3, ol: true);
        g.F(P(x + w, y, x + w + d, y - d, x + w + d, y + h - d, x + w, y + h), r, tone: 0, ol: true);
        g.F(R(x, y, w, h), r, b: -0.06, ol: true);
    }

    private static void Crate(Pix g, double x, double y, double w, double h, double d)
    {
        g.F(P(x, y, x + d, y - d, x + w + d, y - d, x + w, y), Plank, tone: 3, ol: true);
        g.F(P(x + w, y, x + w + d, y - d, x + w + d, y + h - d, x + w, y + h), Plank, tone: 0, ol: true);
        g.F(R(x, y, w, h), Plank, b: -0.04, ol: true);
        int bx = Rn(x), by = Rn(y), bw = Rn(w), bh = Rn(h);
        for (int i = 1; i < bw - 1; i++)
        {
            g.Tone(bx + i, by + Rn(bh / 2.0) - 1, 1);
        }

        g.Ln(bx + 1, by + bh - 2, bx + bw - 2, by + 1, Plank, 4);
        g.Ln(bx + 2, by + bh - 2, bx + bw - 2, by + 2, Plank, 1);
        g.Ps(Iron, 3, bx, by, bx + bw - 1, by, bx, by + bh - 1, bx + bw - 1, by + bh - 1);
    }

    private static void Cube(Pix g, double cx, double ty, double a, double hgt, Ramp r, int top, int left, int right)
    {
        double hb = a / 2;
        g.F(P(cx, ty, cx + a, ty + hb, cx, ty + a, cx - a, ty + hb), r, tone: top, ol: true);
        g.F(P(cx - a, ty + hb, cx, ty + a, cx, ty + a + hgt, cx - a, ty + hb + hgt), r, tone: left, olDown: true);
        g.F(P(cx, ty + a, cx + a, ty + hb, cx + a, ty + hb + hgt, cx, ty + a + hgt), r, tone: right, ol: true);
    }

    // A woven basket (food group, foraging): straw with a diagonal weave and a light rim.
    private static void Basket(Pix g, double top)
    {
        Shape body = P(1.6, top, 14.4, top, 12.8, 15, 3.2, 15);
        g.F(body, Straw, ol: true);
        g.Each(body, (x, y) =>
        {
            if (y > top && (x + (y >> 1)) % 3 == 0)
            {
                g.Tone(x, y, 1);
            }
        });
        g.F(R(1, top - 0.6, 14, 1.8), Straw, tone: 3, ol: true);
    }

    // A timber-framed cottage with a tiled roof and a smoking chimney (home).
    private static void SmallHouse(Pix g)
    {
        g.F(R(2.4, 8, 11.2, 7), Plaster, g: 0.5);
        for (int y = 8; y <= 14; y++)
        {
            g.P(3, y, Wood, 1).P(12, y, Wood, 1);
        }

        for (int x = 3; x <= 12; x++)
        {
            g.P(x, 10, Wood, 1);
        }

        g.Ln(4, 11, 6, 14, Wood, 1);
        g.F(R(7, 10.6, 2.4, 4.4), Wood, tone: 0);
        g.P(9, 13, Gold, 3);
        g.F(R(10, 11.2, 1.6, 1.6), Fire, tone: 3);
        g.F(R(10.4, 2.8, 2, 4), Stone);
        g.P(11, 1, Rgba.Hex(0xc8ccd4), true).P(12, 0, Rgba.Hex(0xa8acb4), true);
        g.F(P(0.4, 8.6, 8, 1.6, 15.6, 8.6), Roof, ol: true);
        RoofTiles(g, 4, 9, 1, 16);
    }

    private static void RoofTiles(Pix g, int y0, int y1, int x0, int x1)
    {
        for (int y = y0; y < y1; y += 2)
        {
            for (int x = x0; x < x1; x += 2)
            {
                g.Tone(x + ((y >> 1) & 1), y, 1);
            }
        }
    }

    // A crenellated stone wall with brick courses (wall order and wall building).
    private static void StoneCourses(Pix g, int[] rows, params int[] joints)
    {
        foreach (int y in rows)
        {
            for (int x = 1; x < 15; x++)
            {
                g.Tone(x, y, 1);
            }
        }

        for (int i = 0; i + 1 < joints.Length; i += 2)
        {
            g.Tone(joints[i], joints[i + 1], 1);
        }
    }

    private static void Gear(Pix g, double cx, double cy, double toothIn, double toothOut, double width, double body, double hole, Ramp r, (double C, double S)[] dirs)
    {
        foreach ((double c, double s) in dirs)
        {
            g.F(Seg(cx + (toothIn * c), cy + (toothIn * s), cx + (toothOut * c), cy + (toothOut * s), width), r, b: -0.04);
        }

        g.F(Cut(E(cx, cy, body, body), E(cx, cy, hole, hole)), r, ol: true);
    }

    // A watchtower: stone shaft with courses, an arrow slit, a door and a conical roof with a pennant.
    private static void Tower(Pix g, double dx)
    {
        g.F(R(4.4 + dx, 6, 7.2, 9.4), Stone, g: 0.6);
        foreach ((int x, int y) in new[] { (5, 9), (6, 9), (8, 9), (9, 9), (10, 9), (5, 12), (7, 12), (8, 12), (10, 12), (6, 10), (9, 13) })
        {
            g.Tone(x + (int)dx, y, 1);
        }

        g.P(8 + (int)dx, 8, Ink).P(8 + (int)dx, 9, Ink);
        g.F(Or(R(6.8 + dx, 12, 2.4, 3.4), E(8 + dx, 12, 1.2, 1.2)), Wood, tone: 0);
        g.F(R(3.6 + dx, 5.6, 8.8, 1.6), Stone, tone: 2, ol: true);
        g.F(P(3.2 + dx, 6, 8 + dx, 1, 12.8 + dx, 6), Roof, ol: true);
        RoofTiles(g, 3, 6, 5 + (int)dx, 12 + (int)dx);
        g.Ln(8 + (int)dx, 0, 8 + (int)dx, 1, Bark, 1);
        g.Ps(Red, 3, 9 + (int)dx, 0, 10 + (int)dx, 0);
    }

    private static void Paint(Pix g, string id)
    {
        switch (id)
        {
            // Items.
            case "item_wood":
                LogH(g, 5.6, 5.4, 8.2, 2.9);
                LogH(g, 3, 11.6, 10.6, 3.1);
                g.P(11, 2, Bark, 2).P(12, 1, Leaf, 3).P(13, 1, Leaf, 2).P(12, 0, Leaf, 4).P(13, 2, Leaf, 1);
                break;
            case "item_lumber":
                foreach ((double x, double y) in new[] { (1, 10), (2, 6.6), (0.6, 3.2) })
                {
                    g.F(P(x + 1.6, y, x + 14.4, y, x + 12.8, y + 1.8, x, y + 1.8), Plank, tone: 3);
                    g.F(R(x, y + 1.8, 12.8, 2.2), Plank, tone: 1);
                    g.F(P(x + 12.8, y + 1.8, x + 14.4, y, x + 14.4, y + 2.2, x + 12.8, y + 4), Grain, tone: 1);
                    int yy = Fl(y + 2.6);
                    g.P(Fl(x + 2), yy, Iron, 3).P(Fl(x + 10), yy, Iron, 3);
                    g.P(Fl(x + 5), Fl(y + 1), Plank, 2).P(Fl(x + 6), Fl(y + 1), Plank, 2).P(Fl(x + 9), Fl(y + 0.6), Plank, 4);
                    g.P(Fl(x + 6), yy, Plank, 0).P(Fl(x + 7), yy, Plank, 1);
                }

                break;
            case "item_stone":
                g.F(P(9.4, 14.8, 10, 11.2, 12, 9.2, 14.2, 9.4, 15.6, 12, 15.4, 14.8), Slate, sh: Light.Sphere, cx: 12.5, cy: 11.5, rx: 3.6, ry: 3.4);
                g.F(P(1, 13.2, 1.6, 9.2, 4.4, 5.6, 8.6, 5.2, 11.2, 8, 11.4, 12.6, 9.6, 14.8, 2.4, 14.8), Stone, sh: Light.Sphere, cx: 5.6, cy: 9.4, rx: 5.6, ry: 5, ol: true);
                g.F(E(7.5, 14.2, 1.8, 1.1), Stone, b: 0.05);
                g.Ps(Stone, 1, 6, 8, 6, 9, 7, 10, 7, 11, 3, 11);
                g.Ps(Stone, 4, 4, 7, 5, 6, 3, 8);
                g.P(5, 5, Leaf, 3).P(6, 5, Leaf, 2).P(4, 6, Leaf, 2);
                break;
            case "item_stone_block":
                Block(g, 0.6, 10.2, 6.6, 4.8, 1.6, Sand);
                Block(g, 7.4, 10.2, 6.6, 4.8, 1.6, Sand);
                Block(g, 4, 5, 6.6, 4.8, 1.6, Sand);
                g.Ps(Sand, 1, 3, 12, 4, 13, 10, 13, 11, 12, 7, 7, 6, 8);
                g.Ps(Sand, 4, 2, 11, 9, 11, 5, 6);
                break;
            case "item_ore":
                g.F(P(1, 13.6, 2, 8.4, 5, 5.2, 9.6, 4.6, 12.6, 7.4, 13.4, 12, 11, 14.8, 2.6, 14.8), Slate, sh: Light.Sphere, cx: 6.5, cy: 8.6, rx: 6.2, ry: 5.6);
                g.Ps(Copper, 2, 5, 8, 6, 8, 6, 9, 7, 9, 9, 11, 10, 11, 10, 12, 4, 11, 9, 6);
                g.Ps(Copper, 3, 5, 7, 10, 10, 4, 10);
                g.Ps(Copper, 4, 5, 7, 10, 10);
                g.Ps(Slate, 4, 4, 6, 3, 8, 6, 5);
                g.F(E(13, 13.2, 2, 1.6), Copper);
                Sparkle(g, 13, 2);
                break;
            case "item_ingot":
                foreach ((double x, double y, double w, double hh) in new[] { (0.6, 10, 7.6, 4.4), (7.8, 10, 7.6, 4.4), (4.2, 5.8, 7.6, 4.2) })
                {
                    g.F(P(x, y + hh, x + w, y + hh, x + w - 1.4, y, x + 1.4, y), Iron, b: 0.04);
                }

                g.Ps(Iron, 1, 4, 12, 11, 12, 8, 8);
                Sparkle(g, 12, 3);
                break;
            case "item_gold":
                foreach ((int cx, double top, double bot) in new[] { (10, 5.4, 13.4), (5, 8.6, 14.6) })
                {
                    g.F(R(cx - 3, top, 6, bot - top), Gold, sh: Light.CylinderV, cx: cx, rx: 3);
                    for (int y = (int)Math.Ceiling(top) + 1; y < bot; y += 2)
                    {
                        for (int x = cx - 3; x < cx + 3; x++)
                        {
                            g.Tone(x, y, 1);
                        }
                    }

                    g.F(E(cx, top, 3, 1.3), Gold, tone: 3);
                    g.P(cx - 1, Fl(top), Gold, 4).P(cx, Fl(top), Gold, 2);
                }

                g.F(E(12.2, 12, 2.6, 2.8), Gold, ol: true);
                g.F(E(12.2, 12, 1.2, 1.4), Gold, tone: 1);
                g.P(12, 12, Gold, 3);
                Sparkle(g, 3, 3);
                break;
            case "item_wheat":
                g.Map(
                    0,
                    0,
                    [
                        "................",
                        ".......ab.......",
                        "..a...abba...b..",
                        ".aab..baab..abb.",
                        ".abba.abba.abba.",
                        "..bab.baab.bab..",
                        "..abb.abba.bba..",
                        "...ab.baab.ba...",
                        "....b..ab..b....",
                        ".....s.ss.s.....",
                        "......ssss......",
                        ".....rrrrrr.....",
                        "......tsst......",
                        ".....s.ss.s.....",
                        "....s..ss..s....",
                        "...s...ss...s...",
                    ],
                    new Dictionary<char, (Ramp, int)> { ['a'] = (Wheat, 4), ['b'] = (Wheat, 2), ['s'] = (Straw, 2), ['t'] = (Straw, 1), ['r'] = (Red, 2) });
                g.Ps(Wheat, 3, 7, 2, 8, 4, 3, 3, 12, 4, 7, 6, 3, 5, 13, 5);
                g.Ps(Wheat, 1, 8, 7, 4, 6, 11, 6);
                g.P(10, 11, Red, 1).P(5, 11, Red, 3);
                break;
            case "item_flour":
                g.F(E(8, 11, 5.8, 4.4), Sack, cy: 10);
                g.F(P(5.2, 7.4, 10.8, 7.4, 11.8, 4.4, 4.2, 4.4), Sack, ol: true);
                g.F(P(4, 4.6, 5.6, 1.6, 7.2, 3.6, 8.8, 1.4, 10.4, 3.6, 12, 4.6), Sack, tone: 3);
                g.F(R(4.8, 6.4, 6.4, 1.3), Leather, tone: 2);
                g.P(11, 6, Leather, 2).P(12, 7, Leather, 1);
                g.Ps(Wheat, 2, 8, 9, 7, 10, 9, 10, 8, 11, 8, 12, 8, 13);
                g.Ps(Wheat, 3, 8, 9, 7, 10);
                g.P(14, 14, Rgba.Hex(0xffffff), true).P(13, 15, Rgba.Hex(0xf2ead8), true).P(1, 14, Rgba.Hex(0xf2ead8), true).P(6, 2, Rgba.Hex(0xffffff), true);
                break;
            case "item_bread":
                g.F(E(12, 6.4, 3, 2.4), Crust);
                g.F(E(7.6, 10.2, 6.6, 3.8), Bread, ol: true, cy: 9.4);
                foreach ((int x, int y) in new[] { (4, 10), (7, 9), (10, 9) })
                {
                    g.P(x, y, Rgba.Hex(0xf6dcaa)).P(x + 1, y - 1, Rgba.Hex(0xfbe8c0)).P(x + 1, y, Bread, 1);
                }

                g.Ps(Bread, 4, 5, 7, 6, 7, 8, 7);
                g.Ps(Crust, 4, 11, 5);
                break;
            case "item_vegetable":
                g.F(E(3.4, 11, 2.4, 2.8), Cabb, b: -0.1);
                g.F(E(9.8, 11.2, 2.4, 2.8), Cabb, b: -0.1);
                g.F(E(6.6, 8.8, 4.6, 4.4), Cabb, ol: true);
                g.Ps(Cabb, 1, 6, 6, 6, 7, 7, 8, 7, 9, 7, 10, 5, 9, 4, 10, 9, 9);
                g.Ps(Cabb, 4, 4, 6, 5, 5);
                g.F(P(7, 15.4, 12.4, 6.2, 15, 7.6), Carrot, ol: true);
                g.Ps(Carrot, 1, 11, 10, 12, 9, 10, 12);
                g.Ps(Carrot, 4, 11, 8, 9, 11);
                g.Ln(13, 6, 15, 2, Leaf, 3).Ln(13, 6, 12, 2, Leaf, 2).Ln(14, 6, 15, 4, Leaf, 4);
                g.F(E(3.4, 13.6, 1.9, 1.7), Wine, ol: true);
                g.P(2, 15, Wine, 1).P(3, 11, Leaf, 3).P(4, 10, Leaf, 2);
                break;
            case "item_berries":
                g.Ln(2, 2, 8, 7, Bark, 2).Ln(8, 7, 9, 9, Bark, 2);
                g.F(E(4, 6.4, 2.4, 1.4), Leaf);
                g.F(E(9.6, 3.4, 2.4, 1.4), Leaf);
                g.Ps(Leaf, 1, 3, 6, 9, 3);
                foreach ((double x, double y) in new[] { (8.5, 9.5), (11.5, 9), (6, 11.5), (10, 12), (13, 12.2), (8, 14), (11.5, 14.4), (5, 14.2) })
                {
                    g.F(E(x, y, 1.6, 1.6), Berry, ol: true);
                    g.P(Fl(x - 0.6), Fl(y - 0.6), Rgba.Hex(0xffd0d4));
                }

                break;
            case "item_sword":
                Sword(g);
                Sparkle(g, 12, 6);
                break;
            case "item_bow":
                g.F(And(Cut(E(14, 14, 12.4, 12.4), E(14, 14, 10.6, 10.6)), Hp((x, y) => x < 14 && y < 14)), Wood, sh: Light.Bevel);
                g.Ln(2, 13, 13, 2, Linen, 3, true).Ln(3, 13, 13, 3, Linen, 1, true);
                g.F(Seg(3.2, 5.6, 5.6, 3.2, 2.4), Leather, ol: true);
                g.Ps(Leather, 3, 4, 4, 5, 3);
                g.P(1, 14, Wood, 0).P(14, 1, Wood, 0);
                g.F(Seg(6, 10, 13.6, 2.4, 1), Wood, tone: 3);
                g.F(P(13, 1, 15, 1, 15, 3), Iron);
                g.Ps(Red, 3, 6, 11, 5, 10, 7, 11);
                break;

            // Top bar groups.
            case "group_food":
                g.F(Seg(11.6, 8.4, 14.2, 2.8, 2), Carrot);
                g.Ln(14, 3, 15, 1, Leaf, 3);
                g.P(13, 1, Leaf, 2);
                g.F(E(5.6, 7.6, 3.8, 2.4), Bread);
                g.Ps(Bread, 4, 4, 6, 6, 6);
                g.F(E(10.2, 7.4, 2.4, 2.4), Apple, ol: true);
                g.P(10, 4, Bark, 1).P(11, 4, Leaf, 3).P(9, 6, Rgba.Hex(0xffd2c0));
                Basket(g, 9);
                break;
            case "group_wood":
                g.F(R(3, 8, 10, 6), Bark, sh: Light.CylinderV, cx: 8, rx: 5);
                g.F(P(1.4, 14.6, 3.4, 11.4, 4.4, 14.6), Bark);
                g.F(P(11.6, 14.6, 12.6, 11.4, 14.6, 14.6), Bark);
                g.Ps(Bark, 1, 5, 10, 5, 11, 10, 11, 10, 12, 7, 12);
                g.F(E(8, 8, 5, 2), Grain, tone: 2, ol: true);
                g.Ps(Grain, 1, 6, 8, 7, 7, 9, 7, 10, 8, 8, 8);
                g.F(Seg(9.2, 7.2, 14.6, 1.6, 1.4), Wood);
                g.F(P(5.8, 8.6, 7.6, 5.2, 10.4, 6.4, 9.4, 8.4), Iron, ol: true);
                g.P(7, 6, Iron, 4);
                break;
            case "group_stone":
                g.F(Seg(4, 2.8, 14.4, 13.6, 1.4), Wood);
                g.F(Seg(1.2, 7.4, 4.4, 2.6, 1.8), Iron);
                g.F(Seg(4.4, 2.6, 9.6, 1.2, 1.8), Iron);
                g.F(E(11.4, 13, 3.6, 2.4), Slate, ol: true);
                g.F(P(1, 15, 1.6, 11, 4.4, 8.6, 7.6, 9, 9, 12, 8.4, 15), Stone, sh: Light.Sphere, cx: 4.6, cy: 11.6, rx: 4.4, ry: 3.6, ol: true);
                g.Ps(Stone, 4, 3, 10, 4, 9);
                g.Ps(Stone, 1, 5, 12, 6, 13);
                break;
            case "group_metal":
                g.F(P(3, 15, 13, 15, 11.4, 11.4, 4.6, 11.4), Iron, b: -0.08);
                g.F(R(6, 8.4, 4, 3.4), Iron, b: -0.12);
                g.F(P(0.4, 5.6, 3.6, 5, 13.6, 5, 15.4, 6, 13.4, 8.6, 3.6, 8.6), Iron, ol: true);
                g.F(R(5.6, 3, 4.4, 2.2), Fire, tone: 3);
                g.P(6, 3, Fire, 4).P(9, 4, Fire, 2);
                g.P(12, 1, Fire, 4, true).P(13, 3, Fire, 3, true).P(3, 2, Fire, 3, true).P(11, 0, Fire, 3, true);
                break;
            case "group_weapon":
                g.F(Seg(13.6, 14.2, 4.2, 4.8, 1.4), Wood);
                g.F(P(1, 3.4, 4.2, 0.8, 7, 4.6, 4.6, 7), Iron, ol: true);
                g.P(2, 3, Iron, 4).P(3, 2, Iron, 4);
                g.F(P(4.4, 10.6, 12.6, 2.4, 14.6, 1.4, 13.6, 3.4, 5.4, 11.6), Iron, ol: true);
                g.Ln(5, 11, 12, 4, Iron, 4);
                g.F(Seg(2.4, 9.6, 6.4, 13.6, 1.6), Gold, ol: true);
                g.F(Seg(1.8, 14.2, 3.8, 12.2, 1.5), Leather);
                break;
            case "group_money":
                g.F(E(7.6, 10.6, 5.6, 4.6), Leather, cy: 9.6);
                g.F(P(4.8, 6.8, 10.4, 6.8, 11.8, 4.2, 3.4, 4.2), Leather, ol: true);
                g.F(P(3, 4.4, 4.4, 2.2, 6, 3.6, 7.6, 2, 9.2, 3.6, 10.8, 2.2, 12.2, 4.4), Leather, tone: 2);
                g.F(R(4.4, 6.2, 6.8, 1.3), Gold, tone: 2);
                g.F(E(7.6, 10.8, 1.8, 1.8), Gold, ol: true);
                g.P(7, 10, Gold, 4);
                g.F(E(13, 13.6, 2.4, 1.3), Gold, tone: 2, ol: true);
                g.F(E(12.6, 11.4, 2, 1.2), Gold, tone: 3, ol: true);
                Sparkle(g, 13, 7);
                break;
            case "group_storage":
                g.F(R(9.6, 5.6, 5.6, 8.8), Wood, sh: Light.CylinderV, cx: 12.4, rx: 2.8);
                g.F(E(12.4, 5.6, 2.8, 1.1), Grain, tone: 2);
                for (int x = 10; x < 15; x++)
                {
                    g.Tone(x, 7, 0).Tone(x, 12, 0);
                }

                Crate(g, 0.6, 6.6, 9, 8.4, 1.8);
                break;
            case "group_residents":
                g.F(P(0.6, 15, 1.4, 10.6, 4, 9.4, 7.6, 9.4, 9.8, 10.6, 10.4, 15), Blue);
                g.F(E(5.6, 6, 2.6, 2.8), Skin);
                g.F(And(E(5.6, 5.4, 2.9, 2.6), Hp((_, y) => y < 5.2)), HairBrown);
                g.P(5, 6, Ink).P(7, 6, Ink);
                g.F(P(5.4, 16, 6, 12.2, 8.6, 11, 13, 11, 15.2, 12.2, 15.8, 16), Red, ol: true);
                g.F(E(10.8, 7.4, 2.8, 3), SkinT, ol: true);
                g.F(And(E(10.8, 6.6, 3.1, 2.8), Hp((_, y) => y < 6.4)), HairBlond);
                g.P(10, 8, Ink).P(12, 8, Ink);
                break;

            // Jobs.
            case "job_farm":
                g.F(P(0.6, 12, 15.4, 12, 15.4, 15, 0.6, 15), Bark, tone: 1);
                for (int x = 1; x < 15; x += 3)
                {
                    g.P(x, 12, Bark, 3);
                }

                foreach ((int x, int y) in new[] { (3, 11), (8, 10), (13, 11) })
                {
                    g.Ln(x, y + 1, x, y - 2, Leaf, 2);
                    g.P(x - 1, y - 2, Leaf, 3).P(x + 1, y - 3, Leaf, 3).P(x + 1, y - 1, Leaf, 2);
                }

                g.F(Seg(4, 9, 12, 1, 1.3), Wood);
                g.F(P(1.6, 7, 4.6, 7.6, 3.8, 10.4, 1, 9.4), Iron, ol: true);
                break;
            case "job_craft":
                // A saw biting into a board on a trestle, sawdust falling.
                g.F(R(2, 12.4, 1.6, 3.2), Wood).F(R(11, 12.4, 1.6, 3.2), Wood, b: -0.1);
                g.F(P(0.6, 10, 12.6, 10, 15.4, 8, 3.4, 8), Plank, tone: 3, ol: true);
                g.F(R(0.6, 10, 12, 2.6), Plank, tone: 1, ol: true);
                g.F(P(12.6, 10, 15.4, 8, 15.4, 10.6, 12.6, 12.6), Grain, tone: 1, ol: true);
                g.Ps(Plank, 2, 3, 11, 4, 11, 9, 11);
                g.F(P(7.2, 9, 8.8, 9.4, 13.6, 3.2, 12.2, 1.8), Iron, b: 0.08, ol: true);
                for (int i = 0; i < 4; i++)
                {
                    g.Tone(8 + i, 8 - (i * 2) + 1, 1);
                }

                g.Ln(9, 8, 13, 3, Iron, 4);
                g.F(P(11.4, 2.6, 13.6, 0.4, 15.6, 2.2, 13.8, 4.4), Wood, ol: true);
                g.P(13, 2, Wood, 0).P(14, 2, Bark, 1);
                g.P(5, 13, Grain, 4, true).P(6, 14, Grain, 3, true).P(4, 15, Grain, 4, true).P(7, 15, Grain, 3, true);
                break;
            case "job_forage":
                foreach ((double x, double y) in new[] { (5, 6), (8, 5), (11, 6), (6.5, 4), (9.5, 3.6) })
                {
                    g.F(E(x, y, 1.5, 1.5), Berry, ol: true);
                    g.P(Fl(x - 0.5), Fl(y - 0.5), Rgba.Hex(0xffd0d4));
                }

                g.F(E(12.6, 3, 1.8, 1), Leaf);
                Basket(g, 7.6);
                break;
            case "job_chop":
                g.F(R(1, 9.4, 14, 5.2), Bark, sh: Light.CylinderH, cy: 12, ry: 2.6);
                LogEnd(g, 1.6, 12, 1.4, 2.4);
                g.F(Seg(7.4, 9, 13.4, 1.4, 1.5), Wood);
                g.F(P(4.6, 10.6, 5.6, 6.6, 9, 7.8, 8.4, 10.6), Iron, ol: true);
                g.P(6, 7, Iron, 4);
                break;
            case "job_quarry":
                Cube(g, 6, 7.2, 5, 3.4, Sand, 3, 2, 1);
                g.F(Seg(6.6, 2.4, 15, 10.4, 1.3), Wood);
                g.F(Seg(9.6, 0.6, 15, 3.2, 1.6), Iron);
                g.F(Seg(9.6, 0.6, 7.6, 5, 1.6), Iron);
                break;
            case "job_mine":
                // A mine cart heaped with ore on a rail.
                g.F(Or(E(4.8, 6, 2.6, 2.2), E(8.4, 4.8, 3, 2.6), E(11.8, 6, 2.4, 2)), Slate, ol: true);
                g.Ps(Copper, 3, 8, 3, 5, 5, 11, 5, 9, 6).Ps(Copper, 4, 8, 3, 11, 5).Ps(Slate, 4, 7, 4, 4, 5);
                g.F(P(1.6, 7.4, 14.4, 7.4, 12.8, 12.8, 3.2, 12.8), Iron, ol: true, b: -0.06);
                g.F(R(1, 6.6, 14, 1.6), Iron, tone: 2, ol: true);
                g.Ps(Iron, 4, 2, 7, 3, 7).Ps(Iron, 1, 4, 10, 8, 10, 12, 10);
                g.F(R(0, 14.6, 16, 1.2), Wood, tone: 1);
                g.F(E(4.6, 13.2, 1.9, 1.9), Slate, ol: true).F(E(11.4, 13.2, 1.9, 1.9), Slate, ol: true);
                g.P(4, 13, Iron, 4).P(11, 13, Iron, 4);
                break;
            case "job_plant":
                // A sapling with two leaves in a fresh mound, seeds beside it.
                g.F(And(E(8, 15.4, 7, 3.8), Hp((_, y) => y < 15.6)), Bark, ol: true);
                g.Ps(Bark, 1, 4, 14, 7, 13, 11, 14).Ps(Bark, 4, 5, 12, 6, 12);
                g.Ln(8, 12, 8, 5, LeafD, 2);
                g.F(P(8, 9.4, 6.2, 6, 2.2, 5.6, 3.6, 8.6), Leaf, ol: true);
                g.F(P(8, 7.4, 9.6, 3.2, 14, 2.4, 12.6, 6.2), Leaf, ol: true);
                g.Ln(4, 7, 7, 8, Leaf, 1).Ln(9, 6, 12, 4, Leaf, 1);
                g.Ps(Leaf, 4, 3, 6, 10, 3);
                g.P(8, 4, Leaf, 3);
                g.Ps(Wheat, 3, 1, 12, 14, 11).Ps(Wheat, 2, 2, 13, 15, 12);
                break;
            case "job_train":
                g.F(R(7.2, 6, 1.6, 9.6), Wood);
                g.F(R(2, 7.2, 12, 1.6), Wood, b: -0.06);
                g.F(E(8, 9.4, 3.6, 3.6), Straw, ol: true);
                g.F(E(8, 9.4, 2.2, 2.2), Red, tone: 2);
                g.F(E(8, 9.4, 1, 1), White, tone: 3);
                g.F(E(8, 3.6, 2.4, 2.6), Straw, ol: true);
                g.Ps(Straw, 1, 7, 3, 9, 3);
                break;

            // Build menu categories.
            case "cat_housing":
                // A cottage with a tree beside it.
                g.F(R(1.8, 10.4, 1.6, 4.8), Bark);
                g.F(Or(E(3, 7.2, 2.8, 3.4), E(4.6, 9.4, 1.8, 1.8)), Leaf, ol: true);
                g.Ps(Leaf, 4, 1, 5, 2, 5).Ps(Leaf, 1, 3, 9, 4, 8);
                g.F(R(5.4, 8.6, 9.6, 6.6), Plaster, g: 0.5, ol: true);
                for (int y = 9; y <= 14; y++)
                {
                    g.P(6, y, Wood, 1).P(14, y, Wood, 1);
                }

                for (int x = 6; x <= 14; x++)
                {
                    g.P(x, 11, Wood, 1);
                }

                g.F(R(9, 11.6, 2.4, 3.6), Wood, tone: 0);
                g.P(11, 13, Gold, 3);
                g.F(R(6.8, 12, 1.6, 1.6), Fire, tone: 3);
                g.F(R(12, 4, 1.8, 3.6), Stone);
                g.P(13, 2, Rgba.Hex(0xc8ccd4), true).P(12, 1, Rgba.Hex(0xa8acb4), true);
                g.F(P(4.4, 9.2, 10.2, 3.2, 15.8, 9.2), Roof, ol: true);
                RoofTiles(g, 5, 9, 6, 16);
                break;
            case "cat_food":
                foreach ((double x, double y) in new[] { (10.6, 3.8), (12.6, 3.2), (14.4, 4.4) })
                {
                    g.Ln(Rn(x), Rn(y) + 2, 12, 11, Straw, 1);
                }

                foreach ((double x, double y) in new[] { (10.6, 3.8), (12.6, 3.2), (14.4, 4.4) })
                {
                    g.F(E(x, y, 1.2, 2.3), Wheat);
                }

                g.F(E(7, 10.8, 6.4, 3.6), Bread, ol: true, cy: 10);
                foreach ((int x, int y) in new[] { (4, 11), (7, 10), (10, 10) })
                {
                    g.P(x, y, Rgba.Hex(0xf6dcaa)).P(x + 1, y - 1, Rgba.Hex(0xfbe8c0));
                }

                break;
            case "cat_mining":
                g.F(Seg(3.4, 3, 13.8, 13.4, 1.4), Wood);
                g.F(Seg(0.8, 7.4, 3.8, 2.4, 1.8), Iron);
                g.F(Seg(3.8, 2.4, 9.2, 0.8, 1.8), Iron);
                g.F(P(1, 15, 1.4, 11, 4.6, 8.6, 9, 9, 11, 12.4, 10, 15), Slate, sh: Light.Sphere, cx: 5.4, cy: 11.4, rx: 5, ry: 4, ol: true);
                g.Ps(Copper, 3, 4, 11, 5, 11, 7, 12, 6, 13).Ps(Copper, 4, 4, 10, 7, 11);
                break;
            case "cat_crafts":
                g.F(P(3, 15, 13, 15, 11.4, 12.2, 4.6, 12.2), Iron, b: -0.1);
                g.F(R(6, 10, 4, 2.4), Iron, b: -0.14);
                g.F(P(0.6, 7.6, 3.6, 7, 13.6, 7, 15.4, 8, 13.4, 10.2, 3.6, 10.2), Iron, ol: true);
                g.F(Seg(4.4, 6.8, 10.6, 0.8, 1.4), Wood);
                g.F(Seg(9, 0.2, 13.6, 4, 2.6), Iron, ol: true);
                g.P(4, 5, Fire, 4, true).P(2, 4, Fire, 3, true).P(5, 3, Fire, 3, true);
                break;
            case "cat_military":
                g.F(Seg(1.4, 1.4, 14.6, 14.6, 1.6), Iron, b: 0.06);
                g.F(Seg(14.6, 1.4, 1.4, 14.6, 1.6), Iron, b: 0.06);
                g.F(P(3.4, 3.6, 12.6, 3.6, 12.6, 8.6, 8, 14.4, 3.4, 8.6), Gold, ol: true);
                g.F(P(4.6, 4.8, 11.4, 4.8, 11.4, 8.4, 8, 12.6, 4.6, 8.4), Red, ol: true);
                g.Ps(Gold, 3, 7, 6, 8, 6, 7, 7, 8, 7, 7, 8, 8, 8, 7, 9, 8, 9, 6, 7, 9, 7);
                break;
            case "cat_defense":
                g.F(Or(R(0.6, 6.4, 14.8, 8.6), R(0.6, 3.6, 3, 3), R(6.5, 3.6, 3, 3), R(12.4, 3.6, 3, 3)), Stone, g: 0.5);
                StoneCourses(g, [9, 12], 3, 10, 11, 10, 2, 13, 13, 13, 6, 7, 10, 7);
                g.F(Or(R(5.4, 9.6, 5.2, 5.4), E(8, 9.8, 2.6, 2.4)), Wood, ol: true, b: -0.1);
                g.Ln(5, 12, 10, 12, Iron, 2).Ln(8, 8, 8, 14, Iron, 1);
                break;
            case "cat_other":
                Well(g);
                break;

            // Windows (dock hubs).
            case "win_build":
                g.F(R(1.6, 7.6, 9.2, 7.4), Plaster, g: 0.6);
                for (int y = 8; y <= 14; y++)
                {
                    g.P(2, y, Wood, 1).P(10, y, Wood, 1);
                }

                for (int x = 2; x <= 10; x++)
                {
                    g.P(x, 10, Wood, 1);
                }

                g.F(R(5, 11, 2.2, 4), Wood, tone: 0);
                g.P(6, 13, Gold, 3);
                g.F(R(7.8, 11.4, 1.6, 1.6), Glass, tone: 2).F(R(3.2, 11.4, 1.6, 1.6), Glass, tone: 2);
                g.F(R(8.4, 2.4, 1.8, 4), Stone);
                g.F(P(0, 8.2, 6.2, 2, 12.4, 8.2), Roof, ol: true);
                RoofTiles(g, 4, 8, 0, 13);
                g.F(Seg(9.4, 15, 13.2, 9.4, 1.5), Wood, ol: true);
                g.F(Seg(11.4, 7.6, 15.4, 10.6, 2.6), Iron, ol: true);
                g.P(12, 8, Iron, 4).P(13, 9, Iron, 4);
                break;
            case "win_stocks":
                Crate(g, 0.6, 7.4, 9.6, 7.6, 1.8);
                g.F(E(5.4, 4.6, 2.8, 2.6), Sack, ol: true);
                g.F(P(3.8, 2.8, 5.4, 0.6, 7, 2.8), Sack, tone: 3);
                g.P(5, 2, Leather, 2).P(6, 2, Leather, 1);
                g.F(R(11.6, 9.8, 4, 4.8), Gold, sh: Light.CylinderV, cx: 13.6, rx: 2);
                for (int x = 12; x < 16; x++)
                {
                    g.Tone(x, 11, 1).Tone(x, 13, 1);
                }

                g.F(E(13.6, 9.8, 2, 1), Gold, tone: 3);
                Sparkle(g, 14, 6);
                break;
            case "win_residents":
                g.F(P(-0.4, 15, 0.4, 11, 2.4, 10, 5.6, 10, 7, 11, 7.4, 15), Green, b: -0.08);
                g.F(E(3.6, 7, 2.2, 2.4), SkinT, b: -0.05);
                g.F(And(E(3.6, 6.3, 2.5, 2.2), Hp((_, y) => y < 6.4)), HairBlond);
                g.F(P(8.6, 15, 9, 11, 11, 10, 14.2, 10, 15.6, 11, 16.4, 15), Blue, b: -0.08);
                g.F(E(12.4, 7, 2.2, 2.4), Skin, b: -0.05);
                g.F(And(E(12.4, 6.3, 2.5, 2.2), Hp((_, y) => y < 6.4)), HairBlack);
                g.F(P(3.4, 16, 4, 12, 6.4, 10.8, 9.6, 10.8, 12, 12, 12.6, 16), Red, ol: true);
                g.F(E(8, 7.6, 2.6, 2.9), Skin, ol: true);
                g.F(And(E(8, 6.8, 2.9, 2.6), Hp((_, y) => y < 6.9)), HairBrown);
                g.P(7, 8, Ink).P(9, 8, Ink).P(3, 7, Ink).P(13, 7, Ink);
                g.Ps(Gold, 3, 8, 12);
                break;
            case "win_production":
                // Two meshing gears: a large iron one and a small gold one.
                Gear(g, 6.2, 6.4, 2.6, 5.8, 2.4, 4.2, 1.5, Iron, Eighths);
                g.F(Cut(E(6.2, 6.4, 2.6, 2.6), E(6.2, 6.4, 1.5, 1.5)), Iron, tone: 3, ol: true);
                Gear(g, 11.8, 11.8, 1.8, 4.1, 2, 2.9, 1, Gold, Sixths);
                g.Ps(Gold, 4, 10, 10, 11, 9).Ps(Iron, 4, 3, 4, 4, 3);
                break;
            case "win_trade":
                g.F(P(4.6, 15, 11.4, 15, 9.8, 13.2, 6.2, 13.2), Wood);
                g.F(R(7.2, 2.6, 1.6, 11), Wood, sh: Light.CylinderV, cx: 8, rx: 0.8);
                g.F(R(1.4, 3.6, 13.2, 1.4), Gold, tone: 2, ol: true);
                g.F(E(8, 2.4, 1.3, 1.3), Gold);
                g.Ln(2, 5, 1, 9, Iron, 3, true).Ln(2, 5, 4, 9, Iron, 3, true).Ln(13, 5, 12, 10, Iron, 3, true).Ln(13, 5, 15, 10, Iron, 3, true);
                g.F(P(-0.4, 9.2, 5.2, 9.2, 4, 11.2, 0.8, 11.2), Gold, ol: true);
                g.F(P(10.8, 10.2, 16.4, 10.2, 15.2, 12.2, 12, 12.2), Gold, ol: true);
                g.Ps(Gold, 4, 1, 8, 2, 8, 13, 9);
                break;
            case "win_map":
                Shape paper = P(2, 3.2, 14, 2.4, 14, 13.4, 2, 14);
                g.F(paper, Linen, tone: 3);
                g.Each(paper, (x, y) =>
                {
                    if (((x * 7) + (y * 3)) % 11 == 0)
                    {
                        g.Tone(x, y, 3);
                    }
                });
                g.F(E(6.2, 7, 2.8, 2), Leaf, tone: 1).F(E(10.8, 10.6, 2.2, 1.6), Leaf, tone: 1);
                g.F(E(10.6, 5, 2, 1.4), Glass, tone: 2);
                foreach ((int x, int y) in new[] { (4, 12), (5, 11), (6, 11), (8, 10), (9, 9), (10, 8) })
                {
                    g.P(x, y, Red, 2);
                }

                g.Ln(11, 4, 11, 8, Bark, 1);
                g.Ps(Red, 3, 12, 4, 13, 4, 12, 5);
                g.P(13, 5, Red, 1);
                g.F(R(0.6, 2.6, 2.2, 12), Linen, sh: Light.CylinderV, cx: 1.7, rx: 1.1, ol: true);
                g.F(R(13.2, 1.8, 2.2, 12.2), Linen, sh: Light.CylinderV, cx: 14.3, rx: 1.1, ol: true);
                break;
            case "win_hero":
                g.F(P(1.6, 11.4, 1.6, 4.4, 4.8, 8, 8, 2.6, 11.2, 8, 14.4, 4.4, 14.4, 11.4), Gold, b: 0.02);
                g.F(R(1.6, 10.2, 12.8, 3.6), Gold, ol: true, g: 0.4);
                g.F(E(8, 12, 1.3, 1.2), Red, ol: true);
                g.F(E(4.4, 12, 1, 1), Blue, ol: true).F(E(11.6, 12, 1, 1), Blue, ol: true);
                g.F(E(1.6, 3.6, 1, 1), White).F(E(8, 1.8, 1, 1), White).F(E(14.4, 3.6, 1, 1), White);
                g.Ps(Gold, 4, 3, 7, 7, 5, 2, 11);
                g.F(R(1, 13.8, 14, 1.4), Wine, tone: 1);
                break;
            case "win_factions":
                // A hanging banner of two colours on a crossbar, a gold emblem in the middle.
                g.F(R(1.4, 1.2, 13.2, 1.6), Wood, ol: true);
                g.F(E(1.4, 2, 1.2, 1.2), Gold).F(E(14.6, 2, 1.2, 1.2), Gold);
                g.F(P(3.2, 2.8, 8, 2.8, 8, 12.2, 5.6, 13.8, 3.2, 15.4), Blue, ol: true);
                g.F(P(8, 2.8, 12.8, 2.8, 12.8, 15.4, 10.4, 13.8, 8, 12.2), Red, ol: true, b: -0.06);
                g.F(P(8, 4.6, 10.6, 7.4, 8, 10.2, 5.4, 7.4), Gold, ol: true);
                g.P(7, 6, Gold, 4).P(8, 5, Gold, 4);
                g.Ps(Blue, 4, 4, 4, 4, 5).Ps(Red, 3, 11, 4);
                break;
            case "win_chronicle":
                g.F(P(3, 2.4, 14, 1.6, 14.4, 13, 3.4, 14), Linen, tone: 2);
                g.F(P(1.6, 2.8, 12.6, 2, 13, 13.4, 2, 14.4), Wine, ol: true);
                g.F(R(1.6, 2.6, 1.8, 12), Wine, tone: 0);
                g.F(P(6, 6.4, 7.8, 4.6, 9.6, 6.4, 7.8, 8.2), Gold, ol: true);
                g.Ln(5, 10, 11, 10, Gold, 2).Ln(6, 11, 10, 11, Gold, 1);
                g.F(P(10, 13.4, 11.4, 13.4, 11.4, 16, 10.7, 15.2, 10, 16), Gold, tone: 2);
                break;

            // Orders.
            case "order_hold":
                g.F(R(11.2, 2.6, 1.4, 13), Wood);
                g.F(P(11.9, 0, 13.8, 3, 10, 3), Iron);
                g.F(P(1.4, 3.4, 11, 3.4, 11, 8.6, 6.2, 14.6, 1.4, 8.6), Gold, ol: true);
                g.F(P(2.6, 4.6, 9.8, 4.6, 9.8, 8.4, 6.2, 12.8, 2.6, 8.4), Red, ol: true);
                g.Ps(Gold, 3, 6, 6, 5, 7, 6, 7, 7, 7, 6, 8, 6, 9);
                break;
            case "order_follow":
                g.F(R(3.4, 1.4, 1.4, 14), Wood);
                g.F(E(4.1, 1.2, 1.1, 1.1), Gold);
                g.F(P(4.8, 2.4, 14.6, 2.4, 12, 5.8, 14.6, 9.4, 4.8, 9.4), Red, ol: true);
                g.Ps(Gold, 3, 7, 5, 8, 4, 9, 5, 10, 4, 7, 6, 8, 6, 9, 6, 10, 6);
                g.F(P(8, 12, 12, 12, 12, 10.4, 15.4, 13, 12, 15.6, 12, 14, 8, 14), Gold, ol: true);
                break;
            case "order_release":
                g.F(E(8, 8, 2.2, 2.2), Linen);
                foreach (double[] arrow in new[]
                {
                    new[] { 1, 1, 6, 1, 4.4, 2.6, 6.6, 4.8, 4.8, 6.6, 2.6, 4.4, 1, 6 },
                    new[] { 15, 1, 15, 6, 13.4, 4.4, 11.2, 6.6, 9.4, 4.8, 11.6, 2.6, 10, 1 },
                    new[] { 1, 15, 1, 10, 2.6, 11.6, 4.8, 9.4, 6.6, 11.2, 4.4, 13.4, 6, 15 },
                    new[] { 15, 15, 10, 15, 11.6, 13.4, 9.4, 11.2, 11.2, 9.4, 13.4, 11.6, 15, 10 },
                })
                {
                    g.F(P(arrow), Green, ol: true);
                }

                break;
            case "order_shelter":
                g.F(R(4, 5.4, 8, 10), Stone, g: 0.6);
                g.F(Or(R(3, 3.4, 2.6, 2.6), R(6.7, 3.4, 2.6, 2.6), R(10.4, 3.4, 2.6, 2.6)), Stone, ol: true);
                g.F(R(3, 5.4, 10, 1.4), Stone, tone: 2, ol: true);
                g.F(Or(R(6.8, 11, 2.4, 4.4), E(8, 11, 1.2, 1.2)), Wood, tone: 0);
                g.P(8, 8, Rgba.Hex(0x0c0d10)).P(8, 9, Rgba.Hex(0x0c0d10));
                foreach ((int x, int y) in new[] { (5, 9), (10, 10), (5, 13), (10, 13) })
                {
                    g.Tone(x, y, 1);
                }

                g.Ln(8, 0, 8, 3, Bark, 1);
                g.Ps(Red, 3, 9, 0, 10, 1, 9, 1);
                break;
            case "order_alarm":
                g.F(P(4, 12.4, 4.6, 5.6, 8, 2.4, 11.4, 5.6, 12, 12.4, 13.8, 13.8, 2.2, 13.8), Gold);
                g.F(E(8, 14.6, 1.4, 1.1), Iron);
                g.F(R(7.4, 0.8, 1.2, 1.8), Iron);
                g.Ps(Gold, 4, 6, 5, 5, 7);
                g.Ln(0, 5, 1, 4, Amber, 3, true).Ln(0, 9, 1, 9, Amber, 3, true).Ln(15, 5, 14, 4, Amber, 3, true).Ln(15, 9, 14, 9, Amber, 3, true);
                break;
            case "order_attack":
                Sword(g);
                g.F(And(Cut(E(5, 4, 5.6, 5.6), E(5, 4, 4.4, 4.4)), Hp((x, y) => x > 4 && y > 1)), Red, tone: 2, noOutline: true);
                break;
            case "order_retreat":
                g.F(And(Cut(E(9, 9, 6, 6), E(9, 9, 3.6, 3.6)), Hp((x, y) => y < 9.6 || x > 9)), Amber);
                g.F(P(0.4, 9, 6.6, 9, 3.5, 13.8), Amber, ol: true);
                break;
            case "order_patrol":
                // A round of two arrows chasing each other about a watch light.
                g.F(And(Cut(E(8, 8, 6.6, 6.6), E(8, 8, 4.2, 4.2)), Hp((x, y) => y < 7.2 && x > 3.4)), Teal);
                g.F(P(0.4, 6.4, 6.6, 6.4, 3.5, 10.6), Teal, ol: true);
                g.F(And(Cut(E(8, 8, 6.6, 6.6), E(8, 8, 4.2, 4.2)), Hp((x, y) => y > 8.8 && x < 12.6)), Teal, b: -0.08);
                g.F(P(9.4, 9.6, 15.6, 9.6, 12.5, 5.4), Teal, ol: true, b: -0.08);
                g.F(E(8, 8, 1.6, 1.6), Gold, ol: true);
                g.P(7, 7, Gold, 4);
                break;
            case "order_rally":
                g.F(P(0.6, 4.6, 3.6, 3.6, 8.6, 5.4, 12.6, 8.4, 15, 11.8, 14, 13.2, 11, 10.6, 7.2, 9.2, 3.4, 9.6, 0.6, 9.2), Linen, cy: 6);
                g.F(E(1.4, 6.9, 1.2, 2.4), Bark, tone: 0);
                g.Ln(6, 5, 5, 9, Gold, 2).Ln(10, 7, 9, 10, Gold, 2);
                g.Ln(11, 12, 8, 15, Leather, 2);
                g.P(13, 2, Gold, 3, true).P(14, 4, Gold, 3, true).P(11, 2, Gold, 2, true);
                break;
            case "order_march":
                g.F(P(4.2, 1.6, 9.4, 1.6, 9.6, 9.4, 13.8, 10.4, 14.8, 13.4, 14.8, 14.6, 4, 14.6), Leather);
                g.F(R(4, 13.4, 10.8, 1.6), Bark, tone: 0);
                g.F(R(3.8, 1.2, 6, 1.8), Leather, tone: 3);
                g.Ps(Leather, 1, 7, 5, 7, 7, 8, 9).Ps(Gold, 3, 5, 5, 5, 7, 5, 9);
                g.Ln(0, 6, 2, 6, White, 2, true).Ln(0, 9, 2, 9, White, 3, true).Ln(1, 12, 2, 12, White, 2, true);
                break;
            case "order_wall":
                g.F(Or(R(1, 8.4, 14, 6.6), R(1, 5.6, 3.4, 3), R(6.3, 5.6, 3.4, 3), R(11.6, 5.6, 3.4, 3)), Stone);
                StoneCourses(g, [9, 12], 4, 10, 9, 10, 6, 13, 12, 13, 2, 7, 13, 7);
                g.F(P(8, 0.2, 11.4, 3.6, 9.2, 3.6, 9.2, 6.6, 6.8, 6.6, 6.8, 3.6, 4.6, 3.6), Gold, ol: true);
                break;
            case "order_tower":
                Tower(g, 3);
                g.F(P(0.4, 8, 3.2, 8, 3.2, 5.8, 6.8, 9.4, 3.2, 13, 3.2, 10.8, 0.4, 10.8), Gold, ol: true);
                break;

            // States.
            case "state_lock":
                g.F(Cut(E(8, 6.2, 4.4, 4.8), E(8, 6.2, 2.4, 2.9)), Iron);
                g.F(R(2.6, 7, 10.8, 8), Gold, ol: true);
                g.F(E(8, 10, 1.1, 1.1), Gold, tone: 0).F(R(7.4, 10.4, 1.2, 2.6), Gold, tone: 0);
                g.Ps(Gold, 4, 3, 8, 4, 8);
                break;
            case "state_alert":
                g.F(P(8, 0.6, 15.6, 14.8, 0.4, 14.8), Amber, b: 0.04);
                g.F(R(7, 4.6, 2, 5.6), Amber, tone: 0).F(R(7, 11.4, 2, 1.8), Amber, tone: 0);
                break;
            case "state_check":
                g.F(E(8, 8, 7, 7), Green);
                foreach ((int x, int y) in new[] { (4, 8), (5, 9), (6, 10), (7, 11), (8, 10), (9, 9), (10, 8), (11, 7), (12, 6) })
                {
                    g.P(x, y, Rgba.Hex(0xf4ffe8)).P(x, y - 1, Rgba.Hex(0xffffff));
                }

                break;
            case "state_clock":
                g.F(P(4.4, 2.8, 11.6, 2.8, 8.4, 7.8, 8.4, 8.2, 11.6, 13.2, 4.4, 13.2, 7.6, 8.2, 7.6, 7.8), Glass, tone: 2, dz: 0);
                g.F(P(5.8, 4.8, 10.2, 4.8, 8, 7.6), Sand, tone: 2);
                g.F(P(5, 13.2, 11, 13.2, 8, 10.4), Sand, tone: 2);
                g.P(8, 8, Sand, 3).P(8, 9, Sand, 3);
                g.Ps(Glass, 4, 5, 3, 6, 4, 5, 12);
                g.F(R(2.6, 1.2, 10.8, 1.8), Wood, ol: true).F(R(2.6, 13, 10.8, 1.8), Wood, ol: true);
                g.F(R(3, 2.8, 1.2, 10.2), Wood, tone: 2).F(R(11.8, 2.8, 1.2, 10.2), Wood, tone: 0);
                break;
            case "state_worker":
                g.F(Seg(3, 14, 10.6, 6.4, 1.8), Wood);
                g.F(Seg(7.4, 2.4, 13.6, 8.6, 3.2), Iron, ol: true);
                g.P(8, 3, Iron, 4).P(9, 3, Iron, 4);
                break;
            case "state_home":
                SmallHouse(g);
                break;
            case "state_health":
                g.F(Or(E(5.2, 5.8, 3.6, 3.4), E(10.8, 5.8, 3.6, 3.4), P(1.6, 7, 14.4, 7, 8, 14.6)), Red, sh: Light.Sphere, cx: 7.4, cy: 7.4, rx: 7, ry: 7);
                g.P(4, 4, Rgba.Hex(0xffe2da)).P(3, 5, Rgba.Hex(0xffb8a8)).P(5, 4, Rgba.Hex(0xffb8a8));
                break;
            case "state_enter":
                g.F(Or(R(5, 4.4, 10, 11), E(10, 4.6, 5, 3.6)), Stone);
                g.F(Or(R(6.6, 5, 6.8, 10), E(10, 5.2, 3.4, 2.6)), Wood, ol: true, b: -0.1);
                g.P(12, 10, Gold, 3);
                g.F(P(0.4, 8, 3.6, 8, 3.6, 5.6, 7.4, 9.4, 3.6, 13.2, 3.6, 10.8, 0.4, 10.8), Green, ol: true);
                break;
            case "state_exit":
                // The door of «enter» mirrored, the arrow leaving it.
                g.F(Or(R(1, 4.4, 10, 11), E(6, 4.6, 5, 3.6)), Stone);
                g.F(Or(R(2.6, 5, 6.8, 10), E(6, 5.2, 3.4, 2.6)), Wood, ol: true, b: -0.1);
                g.P(4, 10, Gold, 3);
                g.F(P(8.6, 8, 12, 8, 12, 5.6, 15.6, 9.4, 12, 13.2, 12, 10.8, 8.6, 10.8), Amber, ol: true);
                break;
            case "state_rise":
                g.F(P(8, 0.8, 14.6, 7.6, 10.6, 7.6, 10.6, 15, 5.4, 15, 5.4, 7.6, 1.4, 7.6), Green);
                break;
            case "state_fall":
                g.F(P(5.4, 1, 10.6, 1, 10.6, 8.4, 14.6, 8.4, 8, 15.2, 1.4, 8.4, 5.4, 8.4), Red);
                break;
            case "state_pause":
                g.F(R(3, 2, 3.6, 12), White).F(R(9.4, 2, 3.6, 12), White);
                break;
            case "state_shield":
                g.F(P(1.4, 1.4, 14.6, 1.4, 14.6, 8, 8, 15.4, 1.4, 8), Gold);
                g.F(P(2.8, 2.8, 13.2, 2.8, 13.2, 7.8, 8, 13.6, 2.8, 7.8), Blue, ol: true);
                g.F(P(8, 2.8, 13.2, 2.8, 13.2, 7.8, 8, 13.6), Blue, tone: 0);
                g.Ps(Gold, 3, 7, 5, 8, 5, 6, 6, 9, 6, 7, 7, 8, 7, 7, 8, 8, 8, 7, 9, 8, 9);
                g.Ps(Blue, 4, 3, 3, 4, 3, 3, 4);
                break;
            case "state_sword":
                g.F(P(6.8, 10, 6.8, 2.6, 8, 0.6, 9.2, 2.6, 9.2, 10), Iron);
                g.Ln(8, 2, 8, 9, Iron, 4);
                g.F(R(3.6, 9.8, 8.8, 1.8), Gold, ol: true);
                g.F(R(7, 11.6, 2, 2.6), Leather);
                g.F(E(8, 14.6, 1.4, 1.2), Gold);
                break;

            // Relations.
            case "rel_ally":
                // A round blue shield in a laurel wreath tied with a red ribbon.
                Shape wreath = And(Cut(E(8, 8, 7.2, 7.2), E(8, 8, 5, 5)), Hp((_, y) => y > 2.4));
                g.F(wreath, Leaf, ol: true);
                g.Each(wreath, (x, y) =>
                {
                    if ((x + y) % 3 == 0)
                    {
                        g.Tone(x, y, 1);
                    }
                    else if ((x + (2 * y)) % 5 == 0)
                    {
                        g.Tone(x, y, 4);
                    }
                });
                g.F(E(8, 7.8, 4, 4), Blue, ol: true);
                g.F(E(8, 7.8, 1.5, 1.5), Gold, ol: true);
                g.Ps(Blue, 4, 6, 5, 5, 6).P(7, 7, Gold, 4);
                g.F(P(5.4, 12.6, 10.6, 12.6, 12.2, 15.6, 8, 14, 3.8, 15.6), Red, ol: true);
                break;
            case "rel_neutral":
                // A white flag on a pole.
                g.F(R(2.4, 1.6, 1.4, 14), Wood);
                g.F(E(3.1, 1.3, 1.2, 1.2), Gold);
                g.F(P(3.8, 2.6, 8.6, 1.8, 14.8, 3, 14.2, 6.2, 14.8, 9.6, 8.6, 8.4, 3.8, 9.4), White, ol: true);
                g.Ps(White, 1, 8, 4, 8, 5, 9, 6, 12, 5, 12, 6).Ps(White, 4, 5, 3, 6, 3, 10, 3);
                break;

            // Map layers.
            case "layer_settlement":
                g.F(R(8.6, 6.4, 6, 5), Plaster, b: -0.1);
                g.F(P(7.6, 7, 11.6, 2.4, 15.6, 7), Slate, ol: true);
                g.F(R(1.4, 9, 7.6, 6), Plaster);
                g.F(P(0.4, 9.6, 5.2, 4.6, 10, 9.6), Roof, ol: true);
                g.F(R(4, 11.4, 2, 3.6), Wood, tone: 0).F(R(11, 8.4, 1.6, 1.6), Fire, tone: 3);
                g.Ln(1, 12, 1, 14, Wood, 1);
                break;
            case "layer_camp":
                g.F(P(1, 15, 7.6, 3, 14.6, 15), Leather, ol: true);
                g.F(P(5.4, 15, 7.6, 9, 9.8, 15), Bark, tone: 0);
                g.Ln(7, 3, 5, 0, Bark, 2).Ln(8, 3, 10, 0, Bark, 2);
                g.Ps(Leather, 4, 5, 8, 4, 10);
                g.F(R(12.8, 4, 1.2, 11), Bark);
                g.F(E(13.4, 4, 1.8, 1.6), White);
                g.P(13, 4, Rgba.Hex(0x1a1a1e)).P(14, 4, Rgba.Hex(0x1a1a1e));
                g.Ps(Orc, 3, 3, 12, 4, 13, 11, 13);
                break;
            case "layer_chest":
                g.F(R(1.6, 7.6, 12.8, 7), Wood);
                g.F(And(E(8, 7.8, 6.4, 4.6), Hp((_, y) => y < 7.8)), Wood, ol: true, b: 0.08);
                g.F(R(3.4, 3.2, 1.6, 11.4), Gold, tone: 2, ol: true).F(R(11, 3.2, 1.6, 11.4), Gold, tone: 1, ol: true);
                g.F(R(1.6, 7, 12.8, 1.4), Gold, tone: 2, ol: true);
                g.F(R(6.8, 8, 2.4, 2.8), Gold, ol: true);
                g.P(8, 9, Rgba.Hex(0x1a1006));
                Sparkle(g, 14, 2);
                break;
            case "layer_ruins":
                g.F(R(1.4, 4, 3.6, 11), Sand, g: 0.4);
                g.F(R(11, 7.4, 3.6, 7.6), Sand, g: 0.4);
                g.F(And(Cut(E(8, 6.6, 6.6, 4.6), E(8, 6.8, 3.4, 2.8)), Hp((x, y) => y < 6.8 && x < 9.4)), Sand, ol: true);
                g.F(P(0.4, 15.4, 15.6, 15.4, 14.4, 13.8, 2, 13.8), Sand, tone: 1);
                g.F(E(8.6, 13, 1.8, 1.2), Sand);
                g.Ps(Leaf, 3, 2, 4, 3, 3, 12, 7, 13, 14).Ps(Leaf, 2, 1, 5, 11, 8);
                g.Ps(Sand, 1, 3, 8, 2, 11, 12, 11);
                break;
            case "layer_power":
                g.F(E(8, 13.6, 6, 2), Slate, tone: 1);
                g.F(P(8, 0.6, 12, 6, 10.4, 14, 5.6, 14, 4, 6), Purple, b: 0.06);
                g.F(P(8, 0.6, 8, 14, 5.6, 14, 4, 6), Purple, b: 0.18);
                g.Ln(8, 2, 8, 13, Purple, 4);
                g.P(2, 3, Purple, 4, true).P(14, 4, Purple, 4, true).P(13, 10, Purple, 3, true).P(1, 9, Purple, 3, true);
                break;
            case "layer_raid":
                g.F(Seg(3, 15, 9.8, 6.4, 1.6), Wood);
                g.F(Or(E(11.4, 5, 3.4, 4.4), P(8, 6, 12, 0, 15, 6)), Fire, ol: true);
                g.F(E(11.4, 6, 1.6, 2.2), Fire, tone: 3);
                g.F(R(8.6, 7.6, 3, 1.6), Iron, tone: 1);
                g.P(5, 3, Fire, 3, true).P(15, 9, Fire, 2, true).P(7, 1, Fire, 2, true);
                break;
            case "layer_view":
                g.F(Seg(1.6, 13.4, 11, 4, 3.4), Leather, b: 0.04);
                g.F(Seg(9.2, 5.8, 14, 1, 4.2), Gold, ol: true);
                g.F(Seg(5.6, 9.4, 7.4, 7.6, 3.8), Gold, tone: 1, ol: true);
                g.F(E(14, 1.4, 1.4, 1.4), Glass, tone: 3);
                break;

            // Building symbols.
            case "bld_hall":
                g.F(R(1.4, 7, 13.2, 8), Plaster, g: 0.5);
                for (int x = 2; x < 15; x += 3)
                {
                    g.Ln(x, 7, x, 14, Wood, 1);
                }

                g.F(P(0, 7.6, 8, 1.6, 16, 7.6), Slate, ol: true);
                g.F(Or(R(6.6, 10.2, 2.8, 4.8), E(8, 10.4, 1.4, 1.2)), Wood, tone: 0);
                g.F(R(7.4, 3.2, 1.2, 3), Gold, tone: 3);
                g.Ln(8, 0, 8, 2, Bark, 1);
                g.Ps(Red, 3, 9, 0, 10, 0, 9, 1);
                break;
            case "bld_mill":
                g.F(P(4.4, 15, 11.6, 15, 10.4, 6, 5.6, 6), Plaster);
                g.F(P(4.6, 6.4, 8, 2.6, 11.4, 6.4), Roof, ol: true);
                g.F(R(7, 11.4, 2, 3.6), Wood, tone: 0);
                g.F(Seg(1.6, 0.6, 14.4, 12.2, 1.4), Wood, ol: true);
                g.F(Seg(14.4, 0.6, 1.6, 12.2, 1.4), Wood, ol: true);
                g.F(P(1.6, 0.6, 4.6, 0.6, 5.4, 4, 3, 3.4), Linen, tone: 2);
                g.F(P(14.4, 0.6, 11.4, 0.6, 10.6, 4, 13, 3.4), Linen, tone: 3);
                g.F(E(8, 6.4, 1, 1), Iron);
                break;
            case "bld_tower":
                Tower(g, 0);
                break;
            case "bld_wall":
                // A long wall with four merlons and a stair of courses.
                g.F(Or(R(0.4, 7, 15.2, 8.4), R(0.4, 4, 2.8, 3.2), R(4.6, 4, 2.8, 3.2), R(8.6, 4, 2.8, 3.2), R(12.8, 4, 2.8, 3.2)), Stone, g: 0.5);
                StoneCourses(g, [9, 12], 3, 10, 7, 10, 11, 10, 5, 13, 9, 13, 13, 13, 1, 8, 6, 8, 10, 8, 14, 8);
                g.Ps(Leaf, 3, 1, 14, 2, 14, 14, 11).Ps(Leaf, 2, 15, 11);
                g.Ps(Stone, 4, 1, 5, 5, 5, 9, 5, 13, 5);
                break;
            case "bld_tavern":
                g.F(R(2.6, 4.4, 8.6, 10.6), Wood, sh: Light.CylinderV, cx: 6.9, rx: 4.3);
                for (int x = 3; x < 11; x++)
                {
                    g.Tone(x, 6, 0).Tone(x, 13, 0);
                }

                g.F(Cut(E(12, 9.2, 3, 3.4), E(12, 9.2, 1.4, 1.8)), Wood, ol: true);
                g.F(Or(E(4.6, 3.6, 2.4, 1.8), E(8, 3, 2.6, 2), E(10.6, 4, 1.8, 1.6)), White);
                g.Ps(Amber, 3, 4, 9, 5, 10, 8, 8);
                break;
            case "bld_chapel":
                // A nave under a slate roof, a bell tower with a spire and a gold cross.
                g.F(R(0.8, 8.6, 14.4, 6.6), Plaster, g: 0.5);
                g.F(P(0, 9, 3.6, 5.6, 12.4, 5.6, 16, 9), Slate, ol: true);
                g.F(R(5.6, 5, 4.8, 10.2), Plaster, ol: true, b: 0.06);
                g.F(P(4.8, 5.6, 8, 2.4, 11.2, 5.6), Slate, ol: true);
                g.Ln(8, 0, 8, 2, Gold, 3);
                g.P(7, 1, Gold, 2).P(9, 1, Gold, 2);
                g.F(E(8, 7.4, 1.2, 1.2), Glass, tone: 2);
                g.F(Or(R(6.8, 11.8, 2.4, 3.4), E(8, 11.8, 1.2, 1.2)), Wood, tone: 0);
                g.F(Or(R(2.2, 10.6, 1.6, 2.4), E(3, 10.6, 0.8, 0.8)), Glass, tone: 1).F(Or(R(12.2, 10.6, 1.6, 2.4), E(13, 10.6, 0.8, 0.8)), Glass, tone: 1);
                break;
            case "bld_well":
                Well(g);
                // A bucket on the rim and the crank handle.
                g.F(P(12.4, 8.4, 15.6, 8.4, 15, 11.6, 13, 11.6), Wood, ol: true);
                g.Ln(13, 9, 15, 9, Iron, 3);
                g.F(R(0, 5.4, 2.4, 1.2), Iron, ol: true);
                g.F(R(0, 6.4, 1.2, 2), Wood);
                break;
            case "bld_siege":
                g.F(R(1, 11, 13, 2.4), Wood);
                g.F(E(3.4, 13.8, 1.8, 1.8), Bark).F(E(11.4, 13.8, 1.8, 1.8), Bark);
                g.F(Seg(4, 11, 13.4, 2.6, 1.6), Wood, ol: true);
                g.F(E(13.8, 2.4, 1.8, 1.8), Stone);
                g.F(P(7, 11, 9, 6, 10, 11), Wood, tone: 0);
                break;
            case "bld_lodge":
                g.F(R(2, 8.4, 12, 6.6), Bark, g: 0.4);
                for (int y = 10; y < 15; y += 2)
                {
                    for (int x = 2; x < 14; x++)
                    {
                        g.Tone(x, y, 1);
                    }
                }

                g.F(P(0.4, 9, 8, 3.4, 15.6, 9), Straw, ol: true);
                g.F(R(7, 10.6, 2.4, 4.4), Bark, tone: 0);
                g.Ln(3, 4, 6, 1, Wood, 3);
                break;
            case "bld_stable":
                // A barn under a gambrel roof: a braced double door and a hay loft.
                g.F(R(1.2, 7.6, 13.6, 7.6), Roof, g: 0.4);
                for (int x = 2; x < 15; x += 2)
                {
                    g.Ln(x, 8, x, 14, Roof, 1);
                }

                g.F(P(0, 8.4, 2, 4.4, 8, 1.4, 14, 4.4, 16, 8.4), Slate, ol: true);
                g.F(R(4.6, 9.4, 6.8, 5.8), Plank, tone: 2, ol: true);
                g.Ln(5, 10, 10, 14, Plank, 4).Ln(10, 10, 5, 14, Plank, 4);
                g.Ln(8, 10, 8, 14, Wood, 0);
                g.F(R(6.6, 4.6, 2.8, 2.4), Straw, tone: 2, ol: true);
                g.Ps(Straw, 3, 7, 5, 8, 6).Ps(Gold, 3, 8, 8);
                break;

            // Shared pieces.
            case "ui_gear":
                Gear(g, 8, 8, 3.6, 7.3, 2.8, 5.4, 2, Iron, Eighths);
                g.F(Cut(E(8, 8, 3.4, 3.4), E(8, 8, 2, 2)), Gold, tone: 2, ol: true);
                break;
            default:
                throw new ArgumentException($"No drawing for the icon '{id}'.", nameof(id));
        }
    }

    // A sword pointing up and right: blade with a ridge, gold guard, leather grip and pommel.
    private static void Sword(Pix g)
    {
        g.F(P(5.2, 9.8, 13, 2, 14.6, 1.4, 14, 3, 6.2, 10.8), Iron, b: 0.05);
        g.Ln(6, 10, 13, 3, Iron, 4);
        g.F(Seg(2.6, 9, 6.8, 13.2, 1.7), Gold, ol: true);
        g.F(Seg(2.2, 13.8, 4.6, 11.4, 1.6), Leather);
        g.Ps(Leather, 1, 3, 12, 4, 11);
        g.F(E(1.9, 14.1, 1.4, 1.4), Gold);
    }

    // A stone well with water, two posts and a little roof.
    private static void Well(Pix g)
    {
        g.F(R(2.6, 9, 10.8, 6), Stone, sh: Light.CylinderV, cx: 8, rx: 5.4);
        foreach ((int x, int y) in new[] { (4, 11), (8, 12), (11, 11), (5, 14), (10, 14) })
        {
            g.Tone(x, y, 1);
        }

        g.F(E(8, 9, 5.4, 1.8), Stone, tone: 3, ol: true);
        g.F(E(8, 9.2, 3.8, 1), Glass, tone: 1);
        g.F(R(2.4, 3, 1.4, 6.6), Wood).F(R(12.2, 3, 1.4, 6.6), Wood, b: -0.1);
        g.F(P(0.6, 4, 8, 0.4, 15.4, 4, 13.6, 4.6, 2.4, 4.6), Roof, ol: true);
        g.Ln(8, 4, 8, 5, Iron, 3, true);
        g.F(R(7, 5.4, 2, 1.6), Wood, tone: 2);
    }
}
