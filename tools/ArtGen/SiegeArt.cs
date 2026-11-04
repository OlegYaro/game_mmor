namespace ArtGen;

/// <summary>
/// The art of the assault both ways (wave 5b-1, ADR 0028; 06_siege_research §5.1): the battering ram with its roof (the orcs' and the
/// player's, each walking, swinging its beam, standing and falling apart, in the four facings), the cauldron of boiling oil over a gate
/// with its steam, the splash of the oil on the ground, a stone dropped from the wall and an assault ladder carried on the shoulder.
/// </summary>
public static class SiegeArt
{
    /// <summary>Width of a ram frame (wider than a doll: the shed and the beam).</summary>
    public const int RamWidth = 44;

    /// <summary>Height of a ram frame.</summary>
    public const int RamHeight = 34;

    /// <summary>The ram frame's pixel on the ground point (under the middle of the shed).</summary>
    public static readonly Pt RamOrigin = new(22, 28);

    /// <summary>The ram's animations: the game's set suffix, frames and frame time (walk and work are what the combat layer needs).</summary>
    public static readonly IReadOnlyList<(string Anim, int Frames, int FrameMs)> RamAnims =
    [
        ("walk", 4, 160),
        ("work", 4, 190),
        ("strike", 4, 170),
        ("idle", 1, 0),
        ("death", 3, 230),
    ];

    /// <summary>The ram sets: the art id prefix and whose colours (the orcs' set is the enemy's, the player's is <c>own_ram</c>).</summary>
    public static readonly IReadOnlyList<(string Set, bool Orc)> RamSets = [("enemy_orc_ram", true), ("own_ram", false)];

    /// <summary>Frames of the cauldron's steam loop.</summary>
    public const int CauldronFrames = 4;

    /// <summary>Milliseconds per cauldron frame.</summary>
    public const int CauldronMs = 240;

    /// <summary>Frames of the oil's splash.</summary>
    public const int SplashFrames = 4;

    /// <summary>Milliseconds per splash frame.</summary>
    public const int SplashMs = 120;

    private static readonly Rgba Black = new(20, 20, 24);
    private static readonly Rgba Shade = new(20, 20, 24, 70);

    /// <summary>One frame of a ram: <paramref name="orc"/> colours, facing <paramref name="dir"/>, animation <paramref name="anim"/>.</summary>
    public static Canvas Ram(bool orc, string dir, string anim, int frame)
    {
        bool west = dir is "sw" or "nw";
        bool back = dir is "ne" or "nw";
        Canvas c = DrawRam(orc, back, anim, frame);
        return west ? c.FlippedX() : c;
    }

    // The ram facing east (front to the right): a shed on wheels with a pitched roof of hides or cloth, the beam hanging on chains under
    // it with an iron head out of the front; from behind (`back`) the roof hides more of the beam and the far wheels show.
    private static Canvas DrawRam(bool orc, bool back, string anim, int frame)
    {
        Rgba wood = orc ? Rgba.Hex(0x5A3B22) : Rgba.Hex(0x8A6038);
        Rgba roof = orc ? Rgba.Hex(0x7A2E22) : Rgba.Hex(0x3E5F8A);
        Rgba trim = orc ? Rgba.Hex(0xD9CBA6) : Rgba.Hex(0xE2C25A);
        Rgba iron = Rgba.Hex(0x6E7378);
        Canvas c = new(RamWidth, RamHeight);
        int death = anim == "death" ? Math.Min(frame, 2) : -1;
        int bob = anim == "walk" && frame % 2 == 1 ? -1 : 0;
        int swing = anim is "work" or "strike" ? frame switch { 0 => -3, 1 => 0, 2 => 3, _ => 1 }
            : anim == "walk" ? frame switch { 1 => 1, 3 => -1, _ => 0 } : 0;
        c.FillEllipse(5, 25, 34, 7, Shade);
        if (anim == "walk")
        {
            // Dust kicked up behind the wheels, a puff on every other step.
            int puff = frame == 2 ? 3 : frame == 0 ? 1 : 2;
            c.FillEllipse(2, 27 - puff, 3 + puff, 2 + (puff / 2), new Rgba(188, 176, 150, (byte)(120 + (puff * 20))));
        }


        // The wheels: four, the near two in front; the spokes turn while it walks.
        foreach ((int x, bool near) in new[] { (12, false), (30, false), (10, true), (28, true) })
        {
            if (death >= 1 && near && x == 28)
            {
                continue; // a wheel broke off
            }

            Rgba rim = near ? wood.Scale(70) : wood.Scale(50);
            int cy = near ? 27 : 25;
            c.FillEllipse(x - 3, cy - 3, 7, 7, rim);
            c.FillEllipse(x - 2, cy - 2, 5, 5, wood.Scale(near ? 95 : 70));
            bool spin = anim == "walk" && frame % 2 == 1;
            c.Line(x - (spin ? 2 : 0), cy - (spin ? 2 : 3), x + (spin ? 2 : 0), cy + (spin ? 2 : 3), rim.Shift(-10));
            c.Line(x - (spin ? 2 : 3), cy + (spin ? 2 : 0), x + (spin ? 2 : 3), cy - (spin ? 2 : 0), rim.Shift(-10));
        }

        int sag = death switch { 1 => 2, 2 => 5, _ => 0 };
        int top = 6 + bob + sag;

        // The frame: two posts and the base beam.
        c.FillRect(7, 20 + bob + (sag / 2), 30, 3, wood.Scale(80));
        c.FillRect(9, top + 6, 2, 15 - sag, wood);
        c.FillRect(33, top + 6, 2, 15 - sag, wood);

        // The beam on its chains, swinging forward and back; the iron head out of the front.
        if (death < 2)
        {
            int by = top + 13;
            int bx = 4 + swing;
            if (!back)
            {
                c.Line(16 + swing, top + 7, 16 + swing, by, iron.Scale(80));
                c.Line(28 + swing, top + 7, 28 + swing, by, iron.Scale(80));
            }

            c.FillAndOutline([new Pt(bx, by - 2), new Pt(bx + 33, by - 2), new Pt(bx + 33, by + 1), new Pt(bx, by + 1)], wood.Shift(16), wood.Scale(50));
            c.Line(bx + 1, by - 1, bx + 32, by - 1, wood.Shift(34));
            c.FillAndOutline([new Pt(bx + 33, by - 3), new Pt(bx + 38, by - 2), new Pt(bx + 38, by + 1), new Pt(bx + 33, by + 2)], iron, Black);
            c.Line(bx + 34, by - 2, bx + 37, by - 2, iron.Shift(40));
            if (orc)
            {
                c.Set(bx + 35, by - 1, trim); // a tusk on the head
            }
        }

        // The roof: a pitched shed of hides or cloth, its ridge and the edge laced; from behind it covers the beam's top.
        Rgba roofDark = roof.Scale(70);
        IReadOnlyList<Pt> shed = [new Pt(5, top + 8), new Pt(22, top), new Pt(39, top + 8), new Pt(35, top + 11), new Pt(9, top + 11)];
        c.FillAndOutline(shed, back ? roofDark : roof, roof.Scale(45));
        c.Line(22, top, 22, top + 10, back ? roof : roofDark);
        for (int x = 9; x <= 35; x += 4)
        {
            c.Set(x, top + 10, trim);
        }

        if (death >= 1)
        {
            c.Line(14, top + 3, 19, top + 9, Black); // torn hide
            c.Line(26, top + 2, 31, top + 8, Black);
        }

        if (orc && death < 1)
        {
            // A skull on the ridge.
            c.FillEllipse(20, top - 3, 5, 4, trim);
            c.Set(21, top - 2, Black);
            c.Set(23, top - 2, Black);
        }
        else if (!orc && death < 1)
        {
            // The settlement's pennant on the ridge.
            c.Line(22, top - 5, 22, top, wood.Scale(60));
            c.FillAndOutline([new Pt(23, top - 5), new Pt(27, top - 4), new Pt(23, top - 3)], trim, trim.Scale(60));
        }

        if (death == 2)
        {
            // Splinters on the ground.
            foreach ((int x, int y) in new[] { (6, 30), (14, 31), (31, 30), (37, 29) })
            {
                c.Line(x, y, x + 3, y - 1, wood);
            }
        }

        return c;
    }

    /// <summary>
    /// One frame of the cauldron over a gate (32×32 objects cell, drawn on the gate's top): an iron pot on a timber beam with the fire
    /// under it and steam curling up.
    /// </summary>
    public static Canvas Cauldron(int frame)
    {
        Canvas c = new(ObjectArt.CellSize, ObjectArt.CellSize);
        Rgba iron = Rgba.Hex(0x3C3F44);
        Rgba wood = Rgba.Hex(0x7A5230);
        c.FillRect(6, 21, 20, 2, wood);
        c.FillRect(8, 23, 2, 3, wood.Scale(70));
        c.FillRect(22, 23, 2, 3, wood.Scale(70));
        c.FillAndOutline([new Pt(10, 14), new Pt(22, 14), new Pt(21, 20), new Pt(11, 20)], iron, Black);
        c.FillRect(10, 13, 12, 2, iron.Shift(70));
        c.FillRect(11, 14, 10, 1, Rgba.Hex(0x2A1C0E)); // the oil
        Rgba fire = frame % 2 == 0 ? Rgba.Hex(0xF29A2E) : Rgba.Hex(0xF2C230);
        c.FillEllipse(13, 21, 6, 3, fire);
        c.Set(15 + (frame % 2), 20, Rgba.Hex(0xFFF2B0));
        int[] rise = [0, 2, 4, 6];
        for (int k = 0; k < 3; k++)
        {
            int step = (frame + k) % CauldronFrames;
            byte a = (byte)(200 - (step * 45));
            c.FillEllipse(11 + (k * 4) + (step % 2), 9 - rise[step], 4 + (step / 2), 3, new Rgba(235, 235, 230, a));
        }

        return c;
    }

    /// <summary>One frame of the oil's splash on the ground in front of a gate (32×32 objects cell): a dark spatter that spreads and steams.</summary>
    public static Canvas OilSplash(int frame)
    {
        Canvas c = new(ObjectArt.CellSize, ObjectArt.CellSize);
        Rgba oil = new(170, 118, 42, 235);
        int w = 8 + (frame * 5);
        c.FillEllipse(16 - (w / 2), 22 - (frame / 2), w, 4 + frame, oil);
        c.FillEllipse(16 - (w / 4), 22, w / 2, 2, new Rgba(242, 196, 92, 220));
        for (int k = 0; k < frame + 2; k++)
        {
            int x = 6 + (k * 5) + (frame * (k % 2 == 0 ? -1 : 1));
            c.Set(x, 18 - frame, oil);
            c.FillEllipse(x - 1, 12 - (frame * 2), 3, 3, new Rgba(235, 235, 230, (byte)(180 - (frame * 40))));
        }

        return c;
    }

    /// <summary>A stone dropped from the wall (32×32 objects cell, the stone in the middle): grey, cracked, a highlight.</summary>
    public static Canvas Stone()
    {
        Canvas c = new(ObjectArt.CellSize, ObjectArt.CellSize);
        Rgba stone = Rgba.Hex(0x8C8A84);
        c.FillAndOutline([new Pt(13, 14), new Pt(18, 13), new Pt(20, 17), new Pt(17, 20), new Pt(12, 19)], stone, Black);
        c.Set(15, 15, stone.Shift(40));
        c.Line(16, 16, 18, 18, stone.Scale(60));
        return c;
    }

    /// <summary>
    /// An assault ladder carried on the shoulder (32×32 objects cell, drawn over the carrier): the two rails slanting along the walk
    /// in direction <paramref name="dir"/>, the rungs between them.
    /// </summary>
    public static Canvas CarriedLadder(string dir)
    {
        Canvas c = new(ObjectArt.CellSize, ObjectArt.CellSize);
        int sx = dir is "se" or "ne" ? 1 : -1;
        int sy = dir is "se" or "sw" ? 1 : -1;
        Rgba rail = Rgba.Hex(0x8A6038);
        Rgba rung = Rgba.Hex(0xC8A070);
        Pt from = new(16 - (sx * 13), 10 - (sy * 2));
        Pt to = new(16 + (sx * 13), 10 + (sy * 2));
        c.Line(from.X, from.Y - 1, to.X, to.Y - 1, rail.Scale(80));
        c.Line(from.X, from.Y + 2, to.X, to.Y + 2, rail);
        for (int k = 1; k < 7; k++)
        {
            int x = from.X + ((to.X - from.X) * k / 7);
            int y = from.Y + ((to.Y - from.Y) * k / 7);
            c.Line(x, y - 1, x, y + 2, rung);
        }

        return c;
    }
}
