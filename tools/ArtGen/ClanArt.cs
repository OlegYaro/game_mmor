namespace ArtGen;

/// <summary>
/// Step 3b, wave 3б.18 (VIS-26): the clans in the face. The palisade of an orc camp has three looks by the camp's character — skulls on stakes
/// for the furious, brush and feathers for the cunning, a second row of sharpened stakes for the cautious — and a totem pole of the clan's sign
/// stands at every camp and stand. Objects cells of 32×32, the ground point at the cell's (16, 24) like the other objects.
/// </summary>
public static class ClanArt
{
    /// <summary>Art ids of the three palisade looks, in the order of the characters (furious, cunning, cautious).</summary>
    public static readonly IReadOnlyList<string> StakeIds = ["camp_stakes_furious", "camp_stakes_cunning", "camp_stakes_cautious"];

    /// <summary>Prefix of the totem poles' art ids; the number is the clan totem (skull, wolf, red hand, tusks, crow, axe, moon, eye).</summary>
    public const string TotemPrefix = "camp_totem_";

    /// <summary>Number of totems (the game's <c>ClanCrest.TotemCount</c>).</summary>
    public const int TotemCount = 8;

    private static readonly Rgba Black = new(20, 20, 24);
    private static readonly Rgba Bone = Rgba.Hex(0xE4DCC4);
    private static readonly Rgba BoneShade = Rgba.Hex(0xB8AE94);
    private static readonly Rgba Pole = Rgba.Hex(0x5A3B22);
    private static readonly Rgba PoleLit = Rgba.Hex(0x7A5533);
    private static readonly Rgba Red = Rgba.Hex(0x9E2B25);
    private static readonly Rgba Sock = Rgba.Hex(0x1C1814);

    /// <summary>The stakes of the furious: two tall stakes with a skull each, a red rag on one and bones at the foot.</summary>
    public static Canvas StakesFurious()
    {
        Canvas c = new(ObjectArt.CellSize, ObjectArt.CellSize);
        c.FillEllipse(4, 22, 24, 6, new Rgba(20, 20, 24, 60));
        Stake(c, 10, 26, 9, Pole);
        Stake(c, 22, 26, 14, Pole.Scale(90));
        Skull(c, 10, 3);
        Skull(c, 22, 8);
        // A red rag tied under the high skull and a few bones at the foot.
        c.FillPolygon([new Pt(11, 11), new Pt(16, 12), new Pt(14, 15), new Pt(16, 18), new Pt(11, 15)], Red);
        c.Line(9, 26, 13, 27, Bone);
        c.Line(18, 27, 21, 26, Bone);
        c.Set(8, 27, BoneShade);
        c.OutlineShape(Black);
        return c;
    }

    /// <summary>The brush of the cunning: a fan of bent branches with a few leaves, a snare's rope loop and a feather hanging.</summary>
    public static Canvas StakesCunning()
    {
        Canvas c = new(ObjectArt.CellSize, ObjectArt.CellSize);
        c.FillEllipse(3, 22, 26, 6, new Rgba(20, 20, 24, 60));
        Rgba[] wood = [Rgba.Hex(0x9A7C52), Rgba.Hex(0xB89A66), Rgba.Hex(0x6E5436)];
        (int From, int To, int Top)[] branches = [(6, 3, 7), (9, 8, 4), (13, 10, 9), (16, 17, 3), (19, 21, 8), (22, 26, 5), (25, 29, 10), (12, 5, 13), (20, 28, 14)];
        for (int i = 0; i < branches.Length; i++)
        {
            (int from, int to, int top) = branches[i];
            c.Line(from, 26, to, top, wood[i % wood.Length]);
            c.Line(from + 1, 26, to + 1, top + 1, wood[(i + 1) % wood.Length]);
            // A twig forking near the tip.
            c.Line(to, top, to + (i % 2 == 0 ? -3 : 3), top - 2, wood[i % wood.Length]);
        }

        Rgba leaf = Rgba.Hex(0x8FB04A);
        Rgba leafDry = Rgba.Hex(0xD0A648);
        foreach ((int x, int y, bool dry) in new[] { (4, 8, false), (9, 5, true), (11, 11, false), (17, 4, false), (21, 9, true), (26, 6, false), (28, 11, true), (6, 14, true) })
        {
            c.FillRect(x, y, 2, 2, dry ? leafDry : leaf);
        }

        // The snare: a rope loop between two branches, and a feather hanging from it.
        c.Line(13, 17, 20, 17, Rgba.Hex(0xB89A58));
        c.Line(13, 17, 14, 21, Rgba.Hex(0xB89A58));
        c.Line(20, 17, 19, 21, Rgba.Hex(0xB89A58));
        c.Line(16, 17, 16, 20, Rgba.Hex(0xB89A58));
        c.FillPolygon([new Pt(16, 20), new Pt(18, 22), new Pt(16, 26), new Pt(15, 22)], Rgba.Hex(0x2C3A5A));
        c.OutlineShape(Black);
        return c;
    }

    /// <summary>The second row of the cautious: a row of low, pale, sharpened stakes leaning out, lashed together with a rope.</summary>
    public static Canvas StakesCautious()
    {
        Canvas c = new(ObjectArt.CellSize, ObjectArt.CellSize);
        c.FillEllipse(2, 22, 28, 6, new Rgba(20, 20, 24, 60));
        Rgba pale = Rgba.Hex(0xA8844C);
        Rgba paleDark = Rgba.Hex(0x80623A);
        Rgba tip = Rgba.Hex(0xD8C090);
        // Two staggered rows of stakes, each a pointed pale log; the back row taller.
        int[] backX = [4, 10, 16, 22, 28];
        foreach (int x in backX)
        {
            c.FillPolygon([new Pt(x - 2, 21), new Pt(x - 2, 12), new Pt(x, 7), new Pt(x + 2, 12), new Pt(x + 2, 21)], paleDark);
            c.Line(x, 8, x, 21, pale.Scale(90));
        }

        int[] frontX = [7, 13, 19, 25];
        foreach (int x in frontX)
        {
            c.FillPolygon([new Pt(x - 2, 26), new Pt(x - 2, 17), new Pt(x, 11), new Pt(x + 2, 17), new Pt(x + 2, 26)], pale);
            c.Line(x - 1, 14, x - 1, 25, pale.Shift(18));
            c.Set(x, 11, tip);
        }

        // The rope lashing the front row together, and a red mark of paint on the middle stake.
        c.Line(5, 20, 27, 20, Rgba.Hex(0x3E3022));
        c.Line(5, 21, 27, 21, Rgba.Hex(0x5A4630));
        c.FillRect(18, 15, 3, 2, Red);
        c.OutlineShape(Black);
        return c;
    }

    /// <summary>The totem pole of clan totem <paramref name="totem"/>: a carved pole with red paint bands, a carved face and a plate on top with the clan's sign.</summary>
    public static Canvas Totem(int totem)
    {
        Canvas c = new(ObjectArt.CellSize, ObjectArt.CellSize);
        c.FillEllipse(7, 22, 18, 6, new Rgba(20, 20, 24, 70));
        // The pole, lit from the right, and three bands of red paint.
        c.FillRect(13, 12, 6, 14, Pole);
        c.FillRect(16, 12, 3, 14, PoleLit);
        c.FillRect(13, 17, 6, 2, Red);
        c.FillRect(13, 23, 6, 2, Red);
        // The carved face: two dark eyes and a mouth.
        c.Set(14, 14, Sock);
        c.Set(17, 14, Sock);
        c.FillRect(15, 16, 2, 1, Sock);
        // The plate on top with the sign.
        c.FillRect(9, 1, 14, 11, BoneShade);
        c.FillRect(10, 2, 12, 9, Bone);
        Glyph(c, ((totem % TotemCount) + TotemCount) % TotemCount, 16, 6);
        // Tusk-like horns on the pole's shoulders and a thong with feathers.
        c.Line(12, 13, 10, 16, Bone);
        c.Line(19, 13, 21, 16, Bone);
        c.OutlineShape(Black);
        return c;
    }

    // A stake three pixels wide from row `top` down to its foot at row `foot`, lit on the right.
    private static void Stake(Canvas c, int x, int foot, int top, Rgba wood)
    {
        c.FillRect(x - 1, top, 3, foot - top, wood);
        c.Line(x + 1, top, x + 1, foot, wood.Shift(16));
    }

    // A skull seen from the front on top of a stake: a rounded cranium, dark sockets, a nose and a few teeth.
    private static void Skull(Canvas c, int x, int top)
    {
        c.FillEllipse(x - 4, top, 9, 7, Bone);
        c.FillRect(x - 2, top + 6, 5, 2, BoneShade);
        c.FillRect(x - 3, top + 3, 2, 2, Sock);
        c.FillRect(x + 1, top + 3, 2, 2, Sock);
        c.Set(x, top + 5, Sock);
        c.Set(x - 1, top + 7, Sock);
        c.Set(x + 1, top + 7, Sock);
    }

    // The sign of a totem inside the plate, centred at (cx, cy), about eight pixels wide.
    private static void Glyph(Canvas c, int totem, int cx, int cy)
    {
        Rgba ink = Rgba.Hex(0x2A2420);
        switch (totem)
        {
            case 0: // skull
                c.FillEllipse(cx - 3, cy - 4, 7, 6, ink);
                c.FillRect(cx - 2, cy + 1, 5, 2, ink);
                c.Set(cx - 2, cy - 1, Bone);
                c.Set(cx + 1, cy - 1, Bone);
                c.Set(cx, cy + 1, Bone);
                break;
            case 1: // wolf's head: two pointed ears, a broad head, a snout
                c.FillPolygon([new Pt(cx - 4, cy - 4), new Pt(cx - 2, cy - 1), new Pt(cx - 4, cy)], ink);
                c.FillPolygon([new Pt(cx + 4, cy - 4), new Pt(cx + 2, cy - 1), new Pt(cx + 4, cy)], ink);
                c.FillRect(cx - 3, cy - 2, 7, 4, ink);
                c.FillPolygon([new Pt(cx - 2, cy + 2), new Pt(cx + 2, cy + 2), new Pt(cx, cy + 4)], ink);
                c.Set(cx - 2, cy - 1, Bone);
                c.Set(cx + 2, cy - 1, Bone);
                break;
            case 2: // red hand
                c.FillRect(cx - 3, cy - 1, 7, 5, Red);
                for (int f = 0; f < 4; f++)
                {
                    c.FillRect(cx - 3 + (f * 2), cy - 4 + (f == 1 || f == 2 ? -1 : 0), 1, 4, Red);
                }

                c.FillRect(cx + 4, cy, 2, 1, Red);
                break;
            case 3: // two tusks
                c.Line(cx - 3, cy - 4, cx - 3, cy + 1, ink);
                c.Line(cx - 3, cy + 1, cx - 1, cy + 3, ink);
                c.Line(cx + 3, cy - 4, cx + 3, cy + 1, ink);
                c.Line(cx + 3, cy + 1, cx + 1, cy + 3, ink);
                c.Line(cx - 2, cy - 4, cx - 2, cy, ink);
                c.Line(cx + 2, cy - 4, cx + 2, cy, ink);
                break;
            case 4: // crow: a dark bird with spread wings and a beak
                c.FillPolygon([new Pt(cx - 5, cy - 3), new Pt(cx, cy - 1), new Pt(cx + 5, cy - 3), new Pt(cx + 2, cy + 1), new Pt(cx - 2, cy + 1)], ink);
                c.FillRect(cx - 1, cy + 1, 3, 3, ink);
                c.Set(cx, cy + 4, Red);
                break;
            case 5: // axe: a haft and a crescent blade
                c.Line(cx - 3, cy + 4, cx + 2, cy - 4, ink);
                c.FillPolygon([new Pt(cx, cy - 4), new Pt(cx + 4, cy - 3), new Pt(cx + 4, cy + 1), new Pt(cx + 1, cy - 1)], ink);
                break;
            case 6: // crescent moon
                c.FillEllipse(cx - 4, cy - 4, 8, 8, ink);
                c.FillEllipse(cx - 2, cy - 5, 8, 8, Bone);
                break;
            default: // eye
                c.FillEllipse(cx - 5, cy - 2, 11, 5, ink);
                c.FillEllipse(cx - 3, cy - 1, 7, 3, Bone);
                c.FillRect(cx - 1, cy - 1, 3, 3, Red);
                c.Set(cx, cy, ink);
                break;
        }
    }
}
