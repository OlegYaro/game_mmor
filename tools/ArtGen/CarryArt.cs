namespace ArtGen;

/// <summary>
/// Load icons shown over a resident that carries something (ADR 0010): <c>carry_{item}</c> for the items residents carry
/// and the generic bundle <c>carry_bundle</c> for an item without its own icon. Each icon is <see cref="Size"/> pixels square,
/// drawn into a 32x32 object cell with its bottom row on the cell origin (16, 24), so the game puts the origin just above
/// the resident's head.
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

    private static readonly Rgba Ink = new(28, 22, 18);

    /// <summary>All carry cell ids: the bundle, then the items.</summary>
    public static IReadOnlyList<string> Ids { get; } = [BundleId, .. Items.Select(i => Prefix + i)];

    /// <summary>Draws the icon of <paramref name="id"/> (a <see cref="Ids"/> entry) into a 32x32 object cell.</summary>
    public static Canvas Draw(string id)
    {
        Canvas icon = new(Size, Size);
        switch (id)
        {
            case BundleId: Bundle(icon, Rgba.Hex(0xA9784A)); break;
            case "carry_wood": Logs(icon); break;
            case "carry_stone": Stones(icon, Rgba.Hex(0x9EA3A8), null); break;
            case "carry_wheat": Sheaf(icon); break;
            case "carry_berries": Berries(icon); break;
            case "carry_vegetable": Carrots(icon); break;
            case "carry_lumber": Planks(icon); break;
            case "carry_stone_block": Block(icon); break;
            case "carry_ore": Stones(icon, Rgba.Hex(0x6E5A4E), Rgba.Hex(0xD9822B)); break;
            case "carry_ingot": Ingot(icon); break;
            case "carry_sword": Sword(icon); break;
            case "carry_bow": Bow(icon); break;
            case "carry_flour": Bundle(icon, Rgba.Hex(0xEDE6D6)); break;
            case "carry_bread": Loaf(icon); break;
            default: throw new ArgumentException("Unknown carry id " + id, nameof(id));
        }

        icon.OutlineShape(Ink);
        Canvas cell = new(ObjectArt.CellSize, ObjectArt.CellSize);
        cell.Blit(icon, 0, 0, Size, Size, ObjectArt.Origin.X - (Size / 2), ObjectArt.Origin.Y - Size + 1);
        return cell;
    }

    // A tied sack: round body, a neck and a knot on top.
    private static void Bundle(Canvas c, Rgba cloth)
    {
        c.FillEllipse(1, 3, 10, 9, cloth);
        c.FillRect(4, 1, 4, 3, cloth.Scale(85));
        c.FillRect(3, 3, 6, 1, Rgba.Hex(0x6B4A2A));
        c.FillEllipse(3, 5, 3, 3, cloth.Shift(25));
    }

    // Three logs, two below and one on top, with light cut ends.
    private static void Logs(Canvas c)
    {
        Rgba bark = Rgba.Hex(0x7A4E2A);
        Rgba cut = Rgba.Hex(0xE2B77A);
        foreach ((int x, int y) in new[] { (0, 6), (6, 6), (3, 1) })
        {
            c.FillEllipse(x, y, 6, 6, bark);
            c.FillEllipse(x + 1, y + 1, 4, 4, cut);
            c.Set(x + 2, y + 2, bark.Shift(20));
        }
    }

    // Two rocks; `speck` adds the vein colour (ore).
    private static void Stones(Canvas c, Rgba rock, Rgba? speck)
    {
        c.FillEllipse(0, 4, 8, 8, rock);
        c.FillEllipse(5, 2, 7, 8, rock.Shift(18));
        c.FillRect(6, 4, 2, 1, rock.Shift(45));
        c.FillRect(2, 6, 2, 1, rock.Shift(35));
        if (speck is Rgba s)
        {
            c.Set(3, 8, s);
            c.Set(8, 6, s);
            c.Set(9, 8, s);
            c.Set(4, 9, s);
        }
    }

    // A sheaf: stalks fanning out from a band, ears on top.
    private static void Sheaf(Canvas c)
    {
        Rgba straw = Rgba.Hex(0xE3B94A);
        Rgba ear = Rgba.Hex(0xC9962B);
        for (int i = 0; i < 5; i++)
        {
            c.Line(4 + i, 11, 2 + (2 * i), 3, straw);
            c.FillRect(1 + (2 * i), 1, 3, 3, ear);
        }

        c.FillRect(3, 7, 6, 2, Rgba.Hex(0x8A5A2B));
    }

    // A cluster of berries under a leaf.
    private static void Berries(Canvas c)
    {
        Rgba berry = Rgba.Hex(0xC4283C);
        c.FillPolygon([new Pt(3, 0), new Pt(9, 1), new Pt(7, 4), new Pt(3, 3)], Rgba.Hex(0x4C9A3A));
        foreach ((int x, int y) in new[] { (1, 4), (6, 4), (3, 7), (7, 7) })
        {
            c.FillEllipse(x, y, 5, 5, berry);
            c.Set(x + 1, y + 1, berry.Shift(70));
        }
    }

    // Two carrots with green tops.
    private static void Carrots(Canvas c)
    {
        Rgba carrot = Rgba.Hex(0xE8782A);
        Rgba leaf = Rgba.Hex(0x4C9A3A);
        c.FillPolygon([new Pt(0, 4), new Pt(5, 4), new Pt(3, 12)], carrot);
        c.FillPolygon([new Pt(6, 3), new Pt(11, 3), new Pt(9, 11)], carrot.Shift(15));
        c.FillRect(1, 1, 3, 3, leaf);
        c.FillRect(7, 0, 3, 3, leaf.Shift(15));
    }

    // A stack of three planks.
    private static void Planks(Canvas c)
    {
        Rgba wood = Rgba.Hex(0xD7A866);
        for (int i = 0; i < 3; i++)
        {
            c.FillRect(0, 2 + (3 * i), 12, 3, i % 2 == 0 ? wood : wood.Scale(88));
        }

        c.Set(3, 3, wood.Scale(70));
        c.Set(8, 6, wood.Scale(70));
        c.Set(5, 9, wood.Scale(70));
    }

    // A cut stone block seen from above the front corner: lit top, two faces.
    private static void Block(Canvas c)
    {
        Rgba stone = Rgba.Hex(0xB9BCC0);
        c.FillPolygon([new Pt(0, 3), new Pt(6, 0), new Pt(12, 3), new Pt(6, 6)], stone.Shift(30));
        c.FillPolygon([new Pt(0, 3), new Pt(6, 6), new Pt(6, 12), new Pt(0, 9)], stone);
        c.FillPolygon([new Pt(6, 6), new Pt(12, 3), new Pt(12, 9), new Pt(6, 12)], stone.Scale(78));
    }

    // A metal bar: trapezoid with a lit top.
    private static void Ingot(Canvas c)
    {
        Rgba metal = Rgba.Hex(0x9AA3AD);
        c.FillPolygon([new Pt(0, 11), new Pt(2, 5), new Pt(10, 5), new Pt(12, 11)], metal);
        c.FillPolygon([new Pt(2, 5), new Pt(10, 5), new Pt(9, 7), new Pt(3, 7)], metal.Shift(50));
    }

    // A sword pointing up and right: blade, guard, grip.
    private static void Sword(Canvas c)
    {
        Rgba steel = Rgba.Hex(0xD3D8DE);
        for (int i = 0; i < 8; i++)
        {
            c.FillRect(3 + i, 7 - i, 2, 2, steel);
        }

        c.Line(1, 6, 6, 11, Rgba.Hex(0xB08A2E));
        c.FillRect(0, 10, 3, 2, Rgba.Hex(0x6B4A2A));
    }

    // A bow standing up: a curved wooden stave bulging to the right, a light string and a grip wrap in the middle.
    private static void Bow(Canvas c)
    {
        Rgba wood = Rgba.Hex(0x9A6A3A);
        int[] bulge = [0, 1, 2, 3, 3, 4, 4, 3, 3, 2, 1, 0];
        for (int y = 0; y < Size; y++)
        {
            c.FillRect(3 + bulge[y], y, 2, 1, y is 5 or 6 ? Rgba.Hex(0x5A3A22) : wood.Shift(y < 6 ? 20 : 0));
        }

        c.Line(3, 0, 3, Size - 1, Rgba.Hex(0xE8E2CF));
    }

    // A round loaf with scores.
    private static void Loaf(Canvas c)
    {
        Rgba crust = Rgba.Hex(0xB9772F);
        c.FillEllipse(0, 3, 12, 8, crust);
        c.FillEllipse(2, 4, 8, 4, crust.Shift(35));
        c.Set(4, 5, crust.Scale(70));
        c.Set(7, 5, crust.Scale(70));
    }
}
