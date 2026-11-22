using Game.Ui;

namespace ArtGen;

/// <summary>
/// The icon atlas <c>src/Game/art/atlas_icons.png</c> (iteration 2, wave 2, docs/iteration2/04_ui_design.md A7): about a hundred
/// icons drawn procedurally on a 16×16 grid, then enlarged ×4 into 64×64 cells (the order and place come from
/// <see cref="IconAtlasLayout"/>, which the game reads too). Every icon is a flat fill of its group's colour; the same finish is
/// applied to all: light from the top left (the top edge of a shape is lighter, the bottom edge darker), a 1 px dark outline,
/// a 1 px shadow to the lower right. Silhouettes differ by shape, never by colour alone. Deterministic: no random generator.
/// </summary>
public static class IconArt
{
    /// <summary>Repo-relative path of the atlas.</summary>
    public const string AtlasPath = "src/Game/" + IconAtlasLayout.ResourcePath;

    private static readonly Rgba Line = Rgba.Hex(0x140D08);
    private static readonly Rgba Shadow = new(0, 0, 0, 96);
    private static readonly Rgba Wheat = Rgba.Hex(0xE3C25A);
    private static readonly Rgba Leaf = Rgba.Hex(0x7CC46A);
    private static readonly Rgba LeafDark = Rgba.Hex(0x4E8F45);
    private static readonly Rgba Berry = Rgba.Hex(0xC23B4E);
    private static readonly Rgba Carrot = Rgba.Hex(0xE8872E);
    private static readonly Rgba Flour = Rgba.Hex(0xEDE6D0);
    private static readonly Rgba Bread = Rgba.Hex(0xD9A05B);
    private static readonly Rgba Crust = Rgba.Hex(0x9A6A34);
    private static readonly Rgba Wood = Rgba.Hex(0xB68A5A);
    private static readonly Rgba WoodDark = Rgba.Hex(0x7A5230);
    private static readonly Rgba WoodLight = Rgba.Hex(0xD2A874);
    private static readonly Rgba Stone = Rgba.Hex(0xA3ADB8);
    private static readonly Rgba StoneDark = Rgba.Hex(0x6E7782);
    private static readonly Rgba Metal = Rgba.Hex(0x8FB4D8);
    private static readonly Rgba Steel = Rgba.Hex(0xD5DBE2);
    private static readonly Rgba Gold = Rgba.Hex(0xF2C94C);
    private static readonly Rgba GoldDark = Rgba.Hex(0xB8902A);
    private static readonly Rgba Red = Rgba.Hex(0xD8584A);
    private static readonly Rgba RedDark = Rgba.Hex(0x8E2F2A);
    private static readonly Rgba Skin = Rgba.Hex(0xE3B48A);
    private static readonly Rgba Blue = Rgba.Hex(0x5C8FD0);
    private static readonly Rgba Parch = Rgba.Hex(0xE2D2A6);
    private static readonly Rgba Flame = Rgba.Hex(0xF08A2E);
    private static readonly Rgba Violet = Rgba.Hex(0xB07CD8);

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

    /// <summary>One icon at its logical size (16×16), finished: shaded, outlined and shadowed.</summary>
    public static Canvas Draw(string id)
    {
        var c = new Canvas(IconAtlasLayout.Logical, IconAtlasLayout.Logical);
        Shape(c, id);
        Canvas shaded = Shade(c);
        return Finish(shaded);
    }

    /// <summary>The silhouette of an icon: true where a pixel is drawn (outline included, shadow not).</summary>
    public static bool[] Mask(string id)
    {
        Canvas icon = Draw(id);
        bool[] mask = new bool[IconAtlasLayout.Logical * IconAtlasLayout.Logical];
        for (int y = 0; y < IconAtlasLayout.Logical; y++)
        {
            for (int x = 0; x < IconAtlasLayout.Logical; x++)
            {
                Rgba p = icon.Get(x, y);
                mask[(y * IconAtlasLayout.Logical) + x] = p.A == 255;
            }
        }

        return mask;
    }

    // Light from the top left: the topmost pixel of a shape's column is lighter, the lowest darker.
    private static Canvas Shade(Canvas src)
    {
        var result = new Canvas(src.Width, src.Height);
        for (int y = 0; y < src.Height; y++)
        {
            for (int x = 0; x < src.Width; x++)
            {
                Rgba p = src.Get(x, y);
                if (p.A == 0)
                {
                    continue;
                }

                bool up = src.IsSet(x, y - 1);
                bool down = src.IsSet(x, y + 1);
                result.Set(x, y, !up ? p.Shift(26) : !down ? p.Shift(-30) : p);
            }
        }

        return result;
    }

    // A dark outline round the shape and a shadow to the lower right of it.
    private static Canvas Finish(Canvas src)
    {
        var result = new Canvas(src.Width, src.Height);
        for (int y = 0; y < src.Height; y++)
        {
            for (int x = 0; x < src.Width; x++)
            {
                if (src.IsSet(x, y))
                {
                    // A shape that reaches the edge of the grid has no room for an outside outline: its edge pixel is the outline.
                    bool onEdge = x == 0 || y == 0 || x == src.Width - 1 || y == src.Height - 1;
                    result.Set(x, y, onEdge ? Line : src.Get(x, y));
                }
                else if (src.IsSet(x - 1, y) || src.IsSet(x + 1, y) || src.IsSet(x, y - 1) || src.IsSet(x, y + 1))
                {
                    result.Set(x, y, Line);
                }
            }
        }

        for (int y = 0; y < src.Height; y++)
        {
            for (int x = 0; x < src.Width; x++)
            {
                if (!result.IsSet(x, y) && result.Get(x - 1, y - 1).A == 255)
                {
                    result.Set(x, y, Shadow);
                }
            }
        }

        return result;
    }

    private static void R(Canvas c, int x, int y, int w, int h, Rgba col) => c.FillRect(x, y, w, h, col);

    private static void E(Canvas c, int x, int y, int w, int h, Rgba col) => c.FillEllipse(x, y, w, h, col);

    private static void L(Canvas c, int x0, int y0, int x1, int y1, Rgba col) => c.Line(x0, y0, x1, y1, col);

    private static void P(Canvas c, Rgba col, params int[] xy)
    {
        var pts = new Pt[xy.Length / 2];
        for (int i = 0; i < pts.Length; i++)
        {
            pts[i] = new Pt(xy[2 * i], xy[(2 * i) + 1]);
        }

        c.FillPolygon(pts, col);
    }

    // A polyline two pixels thick (a stroke of a tool or a bow).
    private static void Stroke(Canvas c, Rgba col, params int[] xy)
    {
        for (int i = 0; i + 3 < xy.Length; i += 2)
        {
            L(c, xy[i], xy[i + 1], xy[i + 2], xy[i + 3], col);
            L(c, xy[i] + 1, xy[i + 1], xy[i + 2] + 1, xy[i + 3], col);
        }
    }

    private static void Person(Canvas c, int dx, Rgba coat)
    {
        E(c, dx + 4, 2, 5, 5, Skin);
        P(c, coat, dx + 2, 14, dx + 3, 8, dx + 6, 7, dx + 7, 7, dx + 10, 8, dx + 11, 14);
    }

    private static void Gear(Canvas c, int x, int y, int d, Rgba col)
    {
        R(c, x + (d / 2) - 1, y - 1, 3, d + 2, col);
        R(c, x - 1, y + (d / 2) - 1, d + 2, 3, col);
        E(c, x, y, d, d, col);
        E(c, x + (d / 2) - 1, y + (d / 2) - 1, 3, 3, Line);
    }

    private static void Shape(Canvas c, string id)
    {
        switch (id)
        {
            // Items.
            case "item_wheat":
                L(c, 8, 7, 8, 14, WoodLight);
                E(c, 5, 5, 3, 4, Wheat);
                E(c, 9, 5, 3, 4, Wheat);
                E(c, 5, 9, 3, 4, Wheat);
                E(c, 9, 9, 3, 4, Wheat);
                E(c, 7, 1, 3, 5, Wheat);
                break;
            case "item_berries":
                E(c, 2, 7, 5, 5, Berry);
                E(c, 8, 7, 5, 5, Berry);
                E(c, 5, 4, 5, 5, Berry.Shift(14));
                R(c, 7, 1, 2, 3, LeafDark);
                R(c, 9, 1, 3, 2, Leaf);
                break;
            case "item_vegetable":
                P(c, Carrot, 3, 3, 7, 2, 14, 12, 12, 14);
                E(c, 1, 0, 5, 4, Leaf);
                E(c, 4, 0, 4, 3, LeafDark);
                break;
            case "item_flour":
                E(c, 2, 5, 11, 9, Flour);
                R(c, 5, 2, 5, 4, Flour);
                R(c, 4, 4, 7, 1, WoodDark);
                R(c, 6, 9, 3, 2, Crust);
                break;
            case "item_bread":
                E(c, 0, 5, 15, 8, Bread);
                L(c, 4, 6, 5, 10, Crust);
                L(c, 7, 5, 8, 9, Crust);
                L(c, 10, 6, 11, 10, Crust);
                break;
            case "item_wood":
                R(c, 3, 3, 11, 5, Wood);
                R(c, 3, 9, 11, 5, Wood);
                E(c, 1, 3, 4, 5, WoodLight);
                E(c, 1, 9, 4, 5, WoodLight);
                R(c, 2, 5, 2, 1, WoodDark);
                R(c, 2, 11, 2, 1, WoodDark);
                break;
            case "item_lumber":
                R(c, 1, 2, 13, 3, WoodLight);
                R(c, 2, 6, 13, 3, WoodLight);
                R(c, 1, 10, 13, 3, WoodLight);
                R(c, 4, 3, 1, 1, WoodDark);
                R(c, 11, 7, 1, 1, WoodDark);
                R(c, 4, 11, 1, 1, WoodDark);
                break;
            case "item_stone":
                P(c, Stone, 1, 13, 1, 8, 4, 4, 9, 3, 13, 7, 14, 13);
                L(c, 5, 5, 6, 10, StoneDark);
                break;
            case "item_stone_block":
                R(c, 2, 4, 12, 10, Stone.Shift(14));
                R(c, 2, 8, 12, 1, StoneDark);
                R(c, 7, 4, 1, 4, StoneDark);
                R(c, 4, 9, 1, 5, StoneDark);
                R(c, 10, 9, 1, 5, StoneDark);
                break;
            case "item_ore":
                E(c, 1, 8, 7, 6, StoneDark);
                E(c, 8, 7, 7, 7, StoneDark);
                E(c, 4, 1, 8, 8, StoneDark);
                R(c, 6, 4, 2, 2, Flame);
                R(c, 3, 10, 2, 2, Gold);
                R(c, 10, 9, 2, 2, Flame);
                break;
            case "item_ingot":
                P(c, Metal, 0, 13, 3, 6, 12, 6, 15, 13);
                R(c, 4, 7, 7, 2, Steel);
                break;
            case "item_sword":
                P(c, Steel, 13, 0, 15, 2, 6, 11, 4, 9);
                P(c, Gold, 2, 8, 4, 7, 9, 12, 8, 14);
                R(c, 2, 12, 3, 3, WoodDark);
                break;
            case "item_bow":
                Stroke(c, Wood, 5, 1, 10, 4, 11, 8, 10, 12, 5, 14);
                L(c, 5, 1, 5, 14, Steel);
                L(c, 2, 8, 12, 8, WoodLight);
                P(c, Steel, 12, 6, 15, 8, 12, 10);
                break;
            case "item_gold":
                E(c, 1, 1, 14, 14, Gold);
                E(c, 4, 4, 8, 8, GoldDark);
                E(c, 5, 5, 6, 6, Gold);
                R(c, 7, 5, 2, 6, GoldDark);
                break;

            // Top bar groups.
            case "group_food":
                E(c, 2, 4, 12, 10, Leaf);
                L(c, 8, 1, 9, 4, WoodDark);
                R(c, 9, 1, 4, 2, LeafDark);
                R(c, 5, 6, 2, 3, Leaf.Shift(40));
                break;
            case "group_wood":
                R(c, 1, 5, 9, 8, Wood);
                E(c, 7, 4, 7, 10, WoodLight);
                E(c, 9, 7, 3, 4, WoodDark);
                break;
            case "group_stone":
                E(c, 0, 7, 8, 7, Stone);
                E(c, 5, 3, 10, 11, Stone.Shift(10));
                L(c, 8, 5, 9, 9, StoneDark);
                break;
            case "group_metal":
                R(c, 1, 3, 14, 4, Metal);
                P(c, Metal, 1, 4, 0, 4, 1, 6);
                R(c, 5, 7, 6, 3, Metal);
                R(c, 3, 10, 10, 4, Metal);
                break;
            case "group_weapon":
                P(c, Steel, 11, 0, 14, 4, 12, 6, 9, 3);
                L(c, 2, 14, 11, 4, WoodLight);
                L(c, 3, 14, 12, 5, WoodLight);
                break;
            case "group_money":
                E(c, 1, 10, 14, 5, Gold);
                E(c, 1, 6, 14, 5, Gold);
                E(c, 1, 2, 14, 5, Gold.Shift(16));
                R(c, 6, 3, 4, 1, GoldDark);
                break;
            case "group_storage":
                R(c, 1, 3, 14, 4, WoodLight);
                R(c, 2, 7, 12, 7, Wood);
                R(c, 2, 10, 12, 1, WoodDark);
                R(c, 7, 7, 2, 7, WoodDark);
                break;
            case "group_residents":
                Person(c, 2, Skin.Shift(-30));
                break;

            // Professions.
            case "prof_builder":
                R(c, 7, 4, 3, 10, WoodDark);
                R(c, 2, 1, 12, 5, Stone);
                R(c, 2, 1, 3, 5, StoneDark);
                break;
            case "prof_lumberjack":
                L(c, 3, 14, 11, 3, WoodDark);
                L(c, 4, 14, 12, 3, WoodDark);
                P(c, Steel, 8, 1, 15, 2, 15, 8, 11, 6);
                break;
            case "prof_stonemason":
                R(c, 1, 8, 10, 6, Stone);
                L(c, 12, 1, 8, 8, Metal);
                L(c, 13, 1, 9, 8, Metal);
                R(c, 11, 0, 4, 2, WoodDark);
                break;
            case "prof_miner":
                Stroke(c, Steel, 1, 6, 4, 2, 9, 1, 13, 3, 14, 7);
                R(c, 7, 3, 3, 11, WoodDark);
                break;
            case "prof_farmer":
                R(c, 7, 6, 2, 8, WoodDark);
                R(c, 3, 5, 10, 2, Steel);
                R(c, 3, 1, 2, 5, Steel);
                R(c, 7, 1, 2, 5, Steel);
                R(c, 11, 1, 2, 5, Steel);
                break;
            case "prof_hunter":
                L(c, 1, 14, 13, 2, WoodLight);
                P(c, Steel, 11, 0, 15, 0, 15, 4);
                P(c, Red, 1, 11, 4, 11, 1, 14);
                P(c, Red, 3, 13, 5, 13, 3, 15);
                break;
            case "prof_guard":
                P(c, Steel, 2, 14, 2, 7, 4, 3, 12, 3, 14, 7, 14, 14);
                R(c, 5, 8, 6, 2, Line);
                R(c, 7, 6, 2, 6, Line);
                R(c, 7, 3, 2, 2, Red);
                break;
            case "prof_archer":
                // A quiver with three arrows.
                P(c, Wood, 5, 6, 12, 6, 11, 15, 6, 15);
                R(c, 5, 6, 8, 2, WoodDark);
                R(c, 6, 1, 2, 5, Steel);
                R(c, 9, 0, 2, 6, Steel);
                R(c, 12, 2, 2, 4, Steel);
                break;
            case "prof_craftsman":
                P(c, Steel, 1, 8, 15, 3, 15, 8, 1, 10);
                for (int x = 3; x < 15; x += 3)
                {
                    R(c, x, 8, 1, 2, Line);
                }

                R(c, 1, 9, 5, 5, WoodDark);
                break;
            case "prof_blacksmith":
                L(c, 2, 14, 10, 5, WoodDark);
                L(c, 3, 14, 11, 5, WoodDark);
                P(c, Stone, 7, 1, 15, 4, 13, 8, 6, 5);
                R(c, 1, 3, 2, 2, Flame);
                R(c, 4, 1, 1, 1, Gold);
                R(c, 2, 7, 1, 1, Gold);
                break;
            case "prof_healer":
                R(c, 6, 1, 4, 14, Flour);
                R(c, 1, 6, 14, 4, Flour);
                R(c, 7, 3, 2, 10, Red);
                R(c, 3, 7, 10, 2, Red);
                break;
            case "prof_armorer":
                P(c, Metal, 1, 2, 5, 3, 11, 3, 15, 2, 14, 9, 8, 15, 2, 9);
                R(c, 7, 4, 2, 7, Steel);
                R(c, 4, 7, 8, 1, Steel);
                break;

            // Jobs.
            case "job_farm":
                R(c, 0, 9, 16, 5, WoodDark);
                R(c, 0, 11, 16, 1, Wood);
                R(c, 3, 5, 2, 4, Leaf);
                R(c, 8, 4, 2, 5, Leaf);
                R(c, 13, 5, 2, 4, Leaf);
                R(c, 1, 4, 2, 2, LeafDark);
                R(c, 10, 3, 2, 2, LeafDark);
                break;
            case "job_craft":
                R(c, 1, 7, 14, 3, Wood);
                R(c, 2, 10, 3, 5, WoodDark);
                R(c, 11, 10, 3, 5, WoodDark);
                R(c, 4, 3, 5, 4, Steel);
                R(c, 10, 5, 3, 2, Gold);
                break;
            case "job_forage":
                P(c, Wood, 1, 7, 14, 7, 12, 14, 3, 14);
                Stroke(c, WoodLight, 3, 7, 4, 3, 10, 3, 12, 7);
                E(c, 4, 4, 3, 3, Berry);
                E(c, 8, 4, 3, 3, Berry);
                R(c, 4, 9, 8, 1, WoodDark);
                break;
            case "job_chop":
                R(c, 7, 8, 3, 6, WoodDark);
                E(c, 1, 0, 14, 10, LeafDark);
                E(c, 3, 1, 8, 6, Leaf);
                P(c, Steel, 10, 8, 15, 7, 15, 11);
                break;
            case "job_quarry":
                P(c, Stone, 1, 14, 2, 8, 6, 5, 11, 7, 13, 14);
                L(c, 7, 6, 6, 9, StoneDark);
                R(c, 12, 2, 2, 2, StoneDark);
                R(c, 9, 0, 2, 2, Stone);
                R(c, 14, 6, 1, 2, Stone);
                break;
            case "job_mine":
                P(c, StoneDark, 1, 5, 14, 5, 12, 11, 3, 11);
                E(c, 3, 11, 4, 4, Steel);
                E(c, 9, 11, 4, 4, Steel);
                E(c, 3, 1, 5, 5, Flame);
                E(c, 7, 2, 6, 4, Gold);
                break;
            case "job_plant":
                R(c, 7, 6, 2, 8, LeafDark);
                E(c, 2, 2, 6, 5, Leaf);
                E(c, 8, 1, 6, 5, Leaf);
                R(c, 3, 13, 10, 2, WoodDark);
                break;
            case "job_train":
                R(c, 7, 5, 2, 9, WoodDark);
                R(c, 2, 7, 12, 2, Wood);
                E(c, 5, 0, 6, 5, Wheat);
                R(c, 4, 13, 8, 2, WoodDark);
                break;

            // Build menu categories.
            case "cat_housing":
                R(c, 1, 3, 3, 11, WoodDark);
                R(c, 1, 8, 14, 4, Flour);
                R(c, 4, 6, 4, 3, Blue);
                R(c, 13, 10, 2, 4, WoodDark);
                break;
            case "cat_food":
                P(c, Wood, 1, 8, 15, 8, 12, 14, 4, 14);
                L(c, 5, 6, 7, 3, Flour);
                L(c, 9, 6, 11, 2, Flour);
                break;
            case "cat_mining":
                P(c, Stone, 0, 14, 6, 2, 9, 7, 11, 5, 15, 14);
                P(c, Line, 6, 14, 7, 9, 10, 9, 11, 14);
                break;
            case "cat_crafts":
                L(c, 4, 1, 9, 10, Steel);
                L(c, 5, 1, 10, 10, Steel);
                L(c, 12, 1, 7, 10, Steel);
                L(c, 11, 1, 6, 10, Steel);
                R(c, 2, 10, 4, 5, WoodDark);
                R(c, 10, 10, 4, 5, WoodDark);
                break;
            case "cat_military":
                P(c, Red, 8, 1, 15, 14, 1, 14);
                P(c, Line, 7, 14, 8, 8, 9, 14);
                break;
            case "cat_defense":
                R(c, 1, 4, 14, 10, Stone);
                P(c, Line, 4, 14, 4, 8, 6, 6, 10, 6, 12, 8, 12, 14);
                R(c, 1, 1, 3, 3, Stone);
                R(c, 6, 1, 4, 3, Stone);
                R(c, 12, 1, 3, 3, Stone);
                R(c, 8, 6, 1, 8, Steel);
                break;
            case "cat_other":
                R(c, 1, 1, 6, 6, Wood);
                R(c, 9, 1, 6, 6, Metal);
                R(c, 1, 9, 6, 6, Leaf);
                R(c, 9, 9, 6, 6, Gold);
                break;

            // Windows.
            case "win_build":
                R(c, 2, 1, 12, 14, Blue);
                R(c, 4, 4, 8, 1, Flour);
                R(c, 4, 7, 8, 1, Flour);
                R(c, 4, 10, 5, 1, Flour);
                R(c, 10, 9, 2, 3, Gold);
                break;
            case "win_stocks":
                E(c, 2, 1, 12, 14, Wood);
                R(c, 2, 4, 12, 1, WoodDark);
                R(c, 2, 10, 12, 1, WoodDark);
                R(c, 7, 1, 2, 14, WoodLight);
                break;
            case "win_residents":
                Person(c, -2, Skin.Shift(-30));
                Person(c, 6, Blue);
                break;
            case "win_production":
                Gear(c, 2, 3, 8, Metal);
                Gear(c, 9, 8, 5, Gold);
                break;
            case "win_trade":
                R(c, 7, 2, 2, 12, WoodDark);
                R(c, 1, 3, 14, 2, Gold);
                P(c, Gold, 0, 6, 6, 6, 3, 10);
                P(c, Gold, 10, 6, 16, 6, 13, 10);
                R(c, 4, 14, 8, 1, WoodDark);
                break;
            case "win_map":
                R(c, 1, 2, 14, 12, Parch);
                R(c, 5, 2, 1, 12, WoodLight);
                R(c, 10, 2, 1, 12, WoodLight);
                L(c, 3, 5, 12, 11, Red);
                L(c, 12, 5, 3, 11, Red);
                break;
            case "win_hero":
                P(c, Gold, 1, 13, 1, 4, 4, 8, 8, 2, 12, 8, 15, 4, 15, 13);
                R(c, 1, 11, 14, 3, GoldDark);
                R(c, 7, 7, 2, 2, Red);
                break;
            case "win_factions":
                R(c, 3, 1, 2, 14, WoodDark);
                P(c, Red, 5, 2, 15, 2, 12, 5, 15, 8, 5, 8);
                break;
            case "win_chronicle":
                R(c, 0, 4, 16, 10, RedDark);
                R(c, 2, 4, 13, 8, Parch);
                R(c, 3, 6, 9, 1, WoodDark);
                R(c, 3, 9, 9, 1, WoodDark);
                R(c, 12, 11, 2, 5, Gold);
                break;

            // Orders.
            case "order_hold":
                P(c, Steel, 4, 0, 12, 0, 12, 9, 8, 15, 4, 9);
                R(c, 7, 2, 2, 8, StoneDark);
                R(c, 5, 4, 6, 2, StoneDark);
                break;
            case "order_follow":
                P(c, Gold, 1, 2, 5, 2, 9, 8, 5, 14, 1, 14, 5, 8);
                P(c, Gold, 8, 2, 12, 2, 16, 8, 12, 14, 8, 14, 12, 8);
                break;
            case "order_release":
                Stroke(c, Red, 2, 2, 12, 13);
                Stroke(c, Red, 13, 2, 3, 13);
                break;
            case "order_shelter":
                P(c, Wood, 0, 8, 8, 1, 16, 8);
                R(c, 2, 8, 12, 7, WoodLight);
                P(c, Line, 5, 14, 5, 9, 11, 9, 11, 14);
                P(c, Gold, 6, 10, 10, 10, 8, 13);
                break;
            case "order_alarm":
                P(c, Gold, 2, 12, 4, 6, 5, 3, 8, 1, 11, 3, 12, 6, 14, 12);
                R(c, 1, 12, 14, 2, GoldDark);
                E(c, 6, 13, 4, 3, Steel);
                break;
            case "order_attack":
                L(c, 2, 2, 13, 13, Steel);
                L(c, 3, 2, 14, 13, Steel);
                L(c, 13, 2, 2, 13, Steel);
                L(c, 12, 2, 1, 13, Steel);
                R(c, 5, 9, 6, 2, Red);
                break;
            case "order_retreat":
                P(c, Blue, 1, 8, 7, 2, 7, 6, 15, 6, 15, 10, 7, 10, 7, 14);
                break;
            case "order_patrol":
                E(c, 1, 3, 12, 12, Metal);
                E(c, 4, 6, 6, 6, Line);
                R(c, 4, 3, 7, 3, Line);
                P(c, Gold, 7, 0, 15, 4, 7, 8);
                break;
            case "order_rally":
                P(c, Gold, 1, 6, 8, 5, 13, 1, 15, 2, 15, 14, 13, 15, 8, 10, 1, 10);
                R(c, 2, 11, 3, 4, WoodDark);
                break;
            case "order_march":
                E(c, 2, 2, 5, 7, Wood);
                E(c, 9, 7, 5, 7, Wood);
                R(c, 2, 10, 4, 2, Wood);
                R(c, 9, 3, 4, 2, Wood);
                break;

            // States.
            case "state_lock":
                Stroke(c, Steel, 4, 7, 4, 3, 5, 1, 9, 1, 11, 3, 11, 7);
                R(c, 2, 7, 12, 8, Gold);
                R(c, 7, 9, 2, 4, Line);
                break;
            case "state_alert":
                P(c, Gold, 8, 0, 15, 14, 1, 14);
                R(c, 7, 5, 2, 5, Line);
                R(c, 7, 11, 2, 2, Line);
                break;
            case "state_check":
                Stroke(c, Leaf, 2, 8, 6, 12, 14, 3);
                break;
            case "state_clock":
                // An hourglass.
                R(c, 2, 1, 12, 2, WoodDark);
                R(c, 2, 13, 12, 2, WoodDark);
                P(c, Flour, 3, 3, 13, 3, 9, 8, 13, 13, 3, 13, 7, 8);
                P(c, Gold, 6, 11, 10, 11, 8, 8);
                break;
            case "state_worker":
                E(c, 4, 4, 5, 5, Skin);
                P(c, Gold, 3, 5, 4, 1, 9, 1, 10, 5);
                R(c, 2, 5, 9, 1, GoldDark);
                P(c, Blue, 2, 14, 3, 10, 10, 10, 11, 14);
                break;
            case "state_home":
                P(c, Red, 0, 8, 8, 1, 16, 8);
                R(c, 2, 8, 12, 7, Flour);
                R(c, 6, 10, 4, 5, WoodDark);
                R(c, 11, 2, 2, 4, StoneDark);
                break;
            case "state_health":
                E(c, 1, 2, 7, 7, Red);
                E(c, 8, 2, 7, 7, Red);
                P(c, Red, 2, 7, 14, 7, 8, 14);
                break;
            case "state_enter":
                R(c, 11, 1, 4, 14, Stone);
                P(c, Leaf, 0, 6, 6, 6, 6, 3, 11, 8, 6, 13, 6, 10, 0, 10);
                break;
            case "state_exit":
                R(c, 1, 1, 4, 14, Stone);
                P(c, Flame, 5, 6, 11, 6, 11, 3, 16, 8, 11, 13, 11, 10, 5, 10);
                break;
            case "state_rise":
                P(c, Leaf, 8, 1, 15, 9, 10, 9, 10, 15, 6, 15, 6, 9, 1, 9);
                break;
            case "state_fall":
                P(c, Red, 6, 1, 10, 1, 10, 7, 15, 7, 8, 15, 1, 7, 6, 7);
                break;
            case "state_pause":
                R(c, 3, 2, 4, 12, Steel);
                R(c, 9, 2, 4, 12, Steel);
                break;
            case "state_shield":
                P(c, Metal, 8, 0, 15, 4, 13, 11, 8, 15, 3, 11, 1, 4);
                P(c, Steel, 8, 3, 12, 5, 11, 10, 8, 12, 5, 10, 4, 5);
                break;
            case "state_sword":
                P(c, Steel, 8, 0, 10, 3, 10, 10, 6, 10, 6, 3);
                R(c, 3, 10, 10, 2, Gold);
                R(c, 7, 12, 2, 3, WoodDark);
                break;

            // Relations.
            case "rel_ally":
                P(c, Blue, 0, 1, 8, 4, 16, 1, 15, 9, 8, 15, 1, 9);
                E(c, 5, 5, 6, 6, Flour);
                break;
            case "rel_neutral":
                P(c, Stone, 4, 1, 12, 1, 15, 8, 12, 15, 4, 15, 1, 8);
                R(c, 6, 6, 4, 4, Line);
                break;

            // Map layers.
            case "layer_settlement":
                R(c, 4, 7, 9, 8, Wood);
                P(c, Red, 2, 8, 8, 3, 15, 8);
                L(c, 8, 0, 8, 3, WoodDark);
                R(c, 9, 0, 4, 2, Leaf);
                break;
            case "layer_camp":
                R(c, 1, 12, 14, 3, WoodDark);
                P(c, Flame, 8, 0, 12, 7, 12, 12, 4, 12, 4, 7);
                P(c, Gold, 8, 5, 10, 9, 10, 12, 6, 12, 6, 9);
                break;
            case "layer_chest":
                R(c, 1, 7, 14, 8, Wood);
                E(c, 1, 2, 14, 10, WoodLight);
                R(c, 1, 9, 14, 1, WoodDark);
                R(c, 6, 8, 4, 4, Gold);
                break;
            case "layer_ruins":
                R(c, 1, 11, 14, 4, Stone);
                R(c, 2, 2, 4, 9, Stone);
                R(c, 10, 6, 4, 5, Stone);
                R(c, 10, 3, 2, 2, StoneDark);
                R(c, 2, 2, 4, 2, StoneDark);
                break;
            case "layer_power":
                P(c, Violet, 8, 0, 10, 6, 15, 8, 10, 10, 8, 15, 6, 10, 1, 8, 6, 6);
                R(c, 7, 7, 2, 2, Flour);
                break;
            case "layer_raid":
                R(c, 7, 6, 3, 9, WoodDark);
                P(c, Flame, 8, 0, 12, 4, 12, 7, 5, 7, 5, 4);
                P(c, Gold, 8, 3, 10, 5, 10, 7, 6, 7, 6, 5);
                break;
            case "layer_view":
                E(c, 0, 3, 16, 10, Flour);
                E(c, 5, 4, 6, 8, Blue);
                R(c, 7, 6, 2, 4, Line);
                break;

            // Building symbols.
            case "bld_hall":
                P(c, Gold, 0, 5, 8, 1, 16, 5);
                R(c, 1, 5, 14, 2, Flour);
                R(c, 2, 7, 2, 7, Flour);
                R(c, 7, 7, 2, 7, Flour);
                R(c, 12, 7, 2, 7, Flour);
                R(c, 0, 14, 16, 1, Stone);
                break;
            case "bld_mill":
                R(c, 5, 6, 6, 9, Flour);
                P(c, Red, 4, 6, 8, 3, 12, 6);
                L(c, 1, 1, 14, 12, WoodLight);
                L(c, 14, 1, 1, 12, WoodLight);
                R(c, 7, 11, 2, 4, WoodDark);
                break;
            case "bld_tower":
                R(c, 4, 4, 8, 11, Stone);
                R(c, 3, 1, 3, 4, Stone);
                R(c, 7, 1, 2, 4, Stone);
                R(c, 10, 1, 3, 4, Stone);
                R(c, 7, 6, 2, 3, Line);
                R(c, 6, 11, 4, 4, WoodDark);
                break;
            case "bld_wall":
                R(c, 0, 5, 16, 10, Stone);
                R(c, 0, 2, 4, 3, Stone);
                R(c, 6, 2, 4, 3, Stone);
                R(c, 12, 2, 4, 3, Stone);
                R(c, 0, 9, 16, 1, StoneDark);
                R(c, 4, 5, 1, 4, StoneDark);
                R(c, 10, 5, 1, 4, StoneDark);
                R(c, 7, 10, 1, 5, StoneDark);
                break;
            case "bld_tavern":
                R(c, 2, 4, 9, 11, Gold);
                R(c, 2, 2, 9, 3, Flour);
                Stroke(c, Gold, 12, 6, 14, 6, 14, 11, 12, 12);
                R(c, 4, 7, 1, 6, GoldDark);
                R(c, 8, 7, 1, 6, GoldDark);
                break;
            case "bld_chapel":
                R(c, 7, 0, 2, 6, Gold);
                R(c, 5, 2, 6, 2, Gold);
                P(c, Stone, 2, 8, 8, 5, 14, 8);
                R(c, 3, 8, 10, 7, Flour);
                P(c, Line, 6, 15, 6, 11, 10, 11, 10, 15);
                break;
            case "bld_well":
                R(c, 3, 8, 10, 7, Stone);
                R(c, 3, 3, 2, 6, WoodDark);
                R(c, 11, 3, 2, 6, WoodDark);
                P(c, Red, 1, 4, 8, 0, 15, 4);
                R(c, 5, 9, 6, 3, Blue);
                break;
            case "bld_siege":
                // A catapult: a frame on wheels with a throwing arm and a stone in its cup.
                R(c, 1, 12, 14, 2, WoodDark);
                E(c, 2, 11, 4, 4, Wood);
                E(c, 10, 11, 4, 4, Wood);
                R(c, 6, 6, 3, 6, Wood);
                L(c, 7, 6, 12, 1, WoodLight);
                L(c, 8, 6, 13, 1, WoodLight);
                E(c, 11, 0, 4, 3, Stone);
                break;
            case "bld_lodge":
                // A hut under a pitched roof with a pennant on a pole.
                R(c, 3, 8, 10, 7, WoodLight);
                P(c, WoodDark, 1, 8, 8, 3, 15, 8);
                R(c, 7, 11, 3, 4, Line);
                L(c, 8, 0, 8, 3, Line);
                R(c, 9, 0, 4, 2, Red);
                break;
            case "bld_stable":
                // A long barn with a wide door and a hay bale beside it.
                R(c, 1, 7, 14, 8, Wood);
                P(c, WoodDark, 0, 7, 8, 2, 16, 7);
                R(c, 5, 9, 6, 6, Line);
                L(c, 8, 9, 8, 14, WoodDark);
                R(c, 12, 12, 3, 3, Gold);
                break;
            default:
                throw new ArgumentException($"No drawing for the icon '{id}'.", nameof(id));
        }
    }
}
