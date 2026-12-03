using static ArtGen.Ramps;
using static ArtGen.Shape;

namespace ArtGen;

/// <summary>
/// Load icons shown over a resident that carries something (ADR 0010): <c>carry_{item}</c> for the items residents carry
/// and the generic bundle <c>carry_bundle</c> for an item without its own icon. Each icon is <see cref="Size"/> pixels square,
/// drawn into a 32x32 object cell with its bottom row on the cell origin (16, 24), so the game puts the origin just above
/// the resident's head. Since UI v2 wave 2 they are drawn like the interface icons (<see cref="Pix"/>: four-tone ramps lit from
/// the top left, a selective dark outline), small versions of the item icons, so a load reads the same on the map and in a list.
/// </summary>
public static class CarryArt
{
    /// <summary>Icon edge in pixels.</summary>
    public const int Size = 12;

    /// <summary>Art id of the generic bundle.</summary>
    public const string BundleId = "carry_bundle";

    /// <summary>Art id prefix of an item icon (<c>carry_{item id}</c>).</summary>
    public const string Prefix = "carry_";

    /// <summary>Items with an icon of their own, in atlas order (every item of data/items a resident can carry; gold is only taxed).</summary>
    public static readonly IReadOnlyList<string> Items =
        ["wood", "stone", "wheat", "berries", "vegetable", "lumber", "stone_block", "ore", "ingot", "sword", "bow", "flour", "bread"];

    /// <summary>All carry cell ids: the bundle, then the items.</summary>
    public static IReadOnlyList<string> Ids { get; } = [BundleId, .. Items.Select(i => Prefix + i)];

    /// <summary>Draws the icon of <paramref name="id"/> (a <see cref="Ids"/> entry) into a 32x32 object cell.</summary>
    public static Canvas Draw(string id)
    {
        Canvas icon = Icon(id);
        Canvas cell = new(ObjectArt.CellSize, ObjectArt.CellSize);
        cell.Blit(icon, 0, 0, Size, Size, ObjectArt.Origin.X - (Size / 2), ObjectArt.Origin.Y - Size + 1);
        return cell;
    }

    /// <summary>The finished 12×12 icon of <paramref name="id"/>.</summary>
    public static Canvas Icon(string id)
    {
        var g = new Pix(Size, Size);
        switch (id)
        {
            case BundleId: Bag(g, Leather, false); break;
            case "carry_wood": Logs(g); break;
            case "carry_stone": Stones(g, false); break;
            case "carry_wheat": Sheaf(g); break;
            case "carry_berries": Berries(g); break;
            case "carry_vegetable": Vegetables(g); break;
            case "carry_lumber": Planks(g); break;
            case "carry_stone_block": IconArt.Block(g, 1, 4.6, 6.8, 6, 2.4, Sand); break;
            case "carry_ore": Stones(g, true); break;
            case "carry_ingot": Ingots(g); break;
            case "carry_sword": Sword(g); break;
            case "carry_bow": Bow(g); break;
            case "carry_flour": Bag(g, Ramps.Sack, true); break;
            case "carry_bread": Loaf(g); break;
            default: throw new ArgumentException("Unknown carry id " + id, nameof(id));
        }

        return g.Outline().ToCanvas();
    }

    // A tied sack: round body, gathered neck with a cord; flour has a wheat mark.
    private static void Bag(Pix g, Ramp cloth, bool flour)
    {
        g.F(E(6, 8, 4.6, 3.2), cloth, cy: 7.2);
        g.F(P(3.8, 5.6, 8.2, 5.6, 9, 3.2, 3, 3.2), cloth, ol: true);
        g.F(P(2.6, 3.4, 4, 1.2, 5.2, 2.6, 6.4, 1, 7.6, 2.6, 9.4, 3.4), cloth, tone: 3);
        g.F(R(3.4, 4.6, 5.2, 1), flour ? Leather : Wheat, tone: 2);
        if (flour)
        {
            g.Ps(Wheat, 2, 6, 7, 5, 8, 7, 8, 6, 9).P(6, 7, Wheat, 3);
        }
        else
        {
            g.Ps(cloth, 1, 4, 8, 5, 9, 8, 9);
        }
    }

    // Two logs, one on the other, with light cut ends and rings.
    private static void Logs(Pix g)
    {
        IconArt.LogH(g, 4.4, 3.8, 5.6, 2.2);
        IconArt.LogH(g, 2.4, 8.2, 7.6, 2.4);
    }

    // A grey rock with a dark one beside it; ore shows copper veins and a glint.
    private static void Stones(Pix g, bool ore)
    {
        g.F(P(6.8, 11, 7.4, 8.4, 9, 7, 10.6, 7.2, 11.2, 9, 11, 11), Slate, sh: Light.Sphere, cx: 9.2, cy: 8.8, rx: 2.8, ry: 2.6);
        g.F(P(1, 9.8, 1.4, 6.8, 3.4, 4.2, 6.2, 4, 8.2, 6, 8.4, 9.2, 7.2, 11, 2, 11), ore ? Slate : Stone, sh: Light.Sphere, cx: 4.2, cy: 7, rx: 4.2, ry: 3.8, ol: true);
        if (ore)
        {
            g.Ps(Copper, 2, 4, 7, 5, 7, 5, 8, 6, 9, 3, 9).Ps(Copper, 4, 4, 6, 6, 8);
            g.Ps(Slate, 4, 3, 5, 2, 7);
            g.P(10, 1, Rgba.Hex(0xffffff), true).P(10, 2, Rgba.Hex(0xfff6d0), true).P(9, 1, Rgba.Hex(0xfff6d0), true);
        }
        else
        {
            g.Ps(Stone, 4, 3, 5, 4, 5, 2, 6).Ps(Stone, 1, 5, 7, 5, 8, 6, 9);
        }
    }

    // A sheaf: ears fanning out over a red band, stalks below.
    private static void Sheaf(Pix g)
    {
        g.Map(
            0,
            0,
            [
                ".....ab.....",
                "..a..bb..b..",
                ".abb.ab.abb.",
                ".bab.ba.bab.",
                "..bb.ab.bb..",
                "...b.bb.b...",
                "....s.ss....",
                "....rrrr....",
                "....tsst....",
                "...s.ss.s...",
                "..s..ss..s..",
                "..s..ss..s..",
            ],
            new Dictionary<char, (Ramp, int)> { ['a'] = (Wheat, 4), ['b'] = (Wheat, 2), ['s'] = (Straw, 2), ['t'] = (Straw, 1), ['r'] = (Red, 2) });
        g.Ps(Wheat, 3, 5, 2, 2, 3, 9, 3).Ps(Wheat, 1, 6, 4, 3, 4, 10, 4);
    }

    // A bunch of berries on a twig with two leaves.
    private static void Berries(Pix g)
    {
        g.Ln(2, 1, 6, 5, Bark, 2);
        g.F(E(3, 4.4, 1.8, 1.1), Leaf).F(E(7.6, 2.2, 1.8, 1.1), Leaf);
        foreach ((double x, double y) in new[] { (6.4, 6.6), (9, 6.6), (4.6, 8.6), (7.6, 8.8), (10, 9.2), (6, 10.6), (8.8, 10.8) })
        {
            g.F(E(x, y, 1.4, 1.4), Berry, ol: true);
            g.P((int)Math.Floor(x - 0.6), (int)Math.Floor(y - 0.6), Rgba.Hex(0xffd0d4));
        }
    }

    // A cabbage with a carrot leaning on it.
    private static void Vegetables(Pix g)
    {
        g.F(E(2.8, 8.4, 1.8, 2.2), Cabb, b: -0.1);
        g.F(E(5, 7, 3.6, 3.4), Cabb, ol: true);
        g.Ps(Cabb, 1, 5, 5, 5, 6, 5, 7, 4, 8, 6, 8).Ps(Cabb, 4, 3, 5, 4, 4);
        g.F(P(5.4, 11.2, 9.4, 4.4, 11.2, 5.6), Carrot, ol: true);
        g.Ps(Carrot, 1, 8, 8, 7, 9).Ps(Carrot, 4, 8, 6);
        g.Ln(10, 4, 11, 1, Leaf, 3).Ln(10, 4, 9, 1, Leaf, 2);
    }

    // Three planks in a stack, end grain to the right, nail heads.
    private static void Planks(Pix g)
    {
        foreach ((double x, double y) in new[] { (0.6, 7.6), (1.4, 4.8), (0.4, 2) })
        {
            g.F(P(x + 1.2, y, x + 10.8, y, x + 9.6, y + 1.4, x, y + 1.4), Plank, tone: 3);
            g.F(R(x, y + 1.4, 9.6, 1.8), Plank, tone: 1);
            g.F(P(x + 9.6, y + 1.4, x + 10.8, y, x + 10.8, y + 1.8, x + 9.6, y + 3.2), Grain, tone: 1);
            int yy = (int)Math.Floor(y + 2);
            g.P((int)Math.Floor(x + 1.6), yy, Iron, 3).P((int)Math.Floor(x + 7.6), yy, Iron, 3).P((int)Math.Floor(x + 4), (int)Math.Floor(y + 0.6), Plank, 4);
        }
    }

    // Two metal bars, one on the other, with a glint.
    private static void Ingots(Pix g)
    {
        g.F(P(0.6, 11, 7, 11, 6, 8, 1.6, 8), Iron, b: 0.04);
        g.F(P(4.6, 11, 11.2, 11, 10.2, 8, 5.6, 8), Iron, b: 0.04);
        g.F(P(2.6, 8, 9, 8, 8, 5, 3.6, 5), Iron, b: 0.08, ol: true);
        g.Ps(Iron, 4, 4, 5, 5, 5);
        g.P(10, 2, Rgba.Hex(0xffffff), true).P(9, 2, Rgba.Hex(0xfff6d0), true).P(10, 3, Rgba.Hex(0xfff6d0), true);
    }

    // A sword pointing up and right: blade with a ridge, gold guard, grip.
    private static void Sword(Pix g)
    {
        g.F(P(3.8, 7.4, 9.8, 1.4, 11, 1, 10.6, 2.2, 4.6, 8.2), Iron, b: 0.05);
        g.Ln(5, 7, 10, 2, Iron, 4);
        g.F(Seg(2, 6.8, 5.2, 10, 1.4), Gold, ol: true);
        g.F(Seg(1.6, 10.4, 3.4, 8.6, 1.3), Leather);
        g.F(E(1.4, 10.6, 1, 1), Gold);
    }

    // A bow with its string and a leather grip.
    private static void Bow(Pix g)
    {
        g.F(And(Cut(E(10.6, 10.6, 9.4, 9.4), E(10.6, 10.6, 8, 8)), Hp((x, y) => x < 10.6 && y < 10.6)), Wood, sh: Light.Bevel);
        g.Ln(2, 10, 10, 2, Linen, 3, true);
        g.F(Seg(2.4, 4.2, 4.2, 2.4, 1.8), Leather, ol: true);
        g.P(1, 11, Wood, 0).P(11, 1, Wood, 0);
    }

    // A round loaf with scores and a light top.
    private static void Loaf(Pix g)
    {
        g.F(E(6, 7.4, 5, 3.2), Bread, ol: true, cy: 6.6);
        foreach ((int x, int y) in new[] { (3, 7), (5, 6), (8, 6) })
        {
            g.P(x, y, Rgba.Hex(0xf6dcaa)).P(x + 1, y - 1, Rgba.Hex(0xfbe8c0)).P(x + 1, y, Bread, 1);
        }

        g.Ps(Bread, 4, 4, 5, 5, 4);
    }
}
