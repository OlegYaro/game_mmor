namespace ArtGen;

/// <summary>
/// The art of the siege engines of wave 4a (ADR 0035) and the sights that go with them: the mantlet (a wheeled plank shield), the ballista
/// (a bow on a carriage) and the catapult (a throwing arm on posts), each in the player's colours and the enemy's, walking limbered or
/// pushed, working (setting up and loading), striking (the shot), standing and falling apart, in the four facings; the scaffold of an
/// engine a camp still builds; the cracks of a damaged wall and the rubble of a breach. Frames are <see cref="SiegeArt.RamWidth"/> x
/// <see cref="SiegeArt.RamHeight"/> with the ram's origin; a west facing is the east drawing mirrored, the back facings are shaded.
/// </summary>
public static class EngineArt
{
    /// <summary>The engine kinds drawn, as the unit's <c>engine</c> field names them.</summary>
    public static readonly IReadOnlyList<string> Kinds = ["mantlet", "ballista", "catapult"];

    /// <summary>The sets: the art id prefix, the engine kind and whether it is the enemy's (orc colours). The player's are <c>own_{kind}</c>.</summary>
    public static readonly IReadOnlyList<(string Set, string Kind, bool Orc)> Sets =
    [
        ("own_mantlet", "mantlet", false),
        ("own_ballista", "ballista", false),
        ("own_catapult", "catapult", false),
        ("enemy_siege_mantlet", "mantlet", true),
        ("enemy_siege_ballista", "ballista", true),
        ("enemy_siege_catapult", "catapult", true),
    ];

    /// <summary>Art id of the scaffold a camp's unfinished engine stands in (one frame, the engine's size).</summary>
    public const string ScaffoldId = "engine_scaffold";

    /// <summary>Art ids of the wall's cracks: slightly damaged, badly damaged (32x32 objects cells, origin on the tile).</summary>
    public static readonly IReadOnlyList<string> WallCrackIds = ["wall_cracks_1", "wall_cracks_2"];

    /// <summary>Art id of the rubble a breached wall or tower leaves.</summary>
    public const string RubbleId = "wall_rubble";

    private static readonly Rgba Black = new(20, 20, 24);
    private static readonly Rgba Shade = new(20, 20, 24, 70);
    private static readonly Rgba Iron = Rgba.Hex(0x6E7378);

    /// <summary>One frame of an engine of <paramref name="kind"/>, facing <paramref name="dir"/>, animation <paramref name="anim"/> (the ram's set of names).</summary>
    public static Canvas Engine(string kind, bool orc, string dir, string anim, int frame)
    {
        bool west = dir is "sw" or "nw";
        bool back = dir is "ne" or "nw";
        Canvas c = new(SiegeArt.RamWidth, SiegeArt.RamHeight);
        Rgba wood = orc ? Rgba.Hex(0x5A3B22) : Rgba.Hex(0x8A6038);
        Rgba trim = orc ? Rgba.Hex(0xD9CBA6) : Rgba.Hex(0xE2C25A);
        Rgba cloth = orc ? Rgba.Hex(0x7A2E22) : Rgba.Hex(0x3E5F8A);
        if (back)
        {
            wood = wood.Scale(82);
            cloth = cloth.Scale(80);
        }

        int death = anim == "death" ? Math.Min(frame, 2) : -1;
        c.FillEllipse(5, 25, 34, 7, Shade);
        if (anim == "walk")
        {
            // Dust kicked up behind the wheels, a puff that grows and shrinks over the four steps (like the ram's).
            int puff = frame switch { 0 => 1, 1 => 3, 2 => 4, _ => 2 };
            c.FillEllipse(2, 27 - puff, 3 + puff, 2 + (puff / 2), new Rgba(188, 176, 150, (byte)(120 + (puff * 20))));
        }

        switch (kind)
        {
            case "mantlet": Mantlet(c, wood, cloth, trim, anim, frame, death); break;
            case "ballista": Ballista(c, wood, cloth, trim, anim, frame, death); break;
            case "catapult": Catapult(c, wood, cloth, trim, anim, frame, death); break;
            default: throw new ArgumentException("Unknown engine kind " + kind, nameof(kind));
        }

        if (death == 2)
        {
            foreach ((int x, int y) in new[] { (6, 30), (14, 31), (31, 30), (37, 29) })
            {
                c.Line(x, y, x + 3, y - 1, wood);
            }
        }

        return west ? c.FlippedX() : c;
    }

    /// <summary>The scaffold around an unfinished engine (<see cref="ScaffoldId"/>): four posts, cross rails and a plank on the ground, drawn over the faint engine.</summary>
    public static Canvas Scaffold()
    {
        Canvas c = new(SiegeArt.RamWidth, SiegeArt.RamHeight);
        Rgba pole = Rgba.Hex(0xA37A47);
        c.FillEllipse(5, 25, 34, 7, Shade);
        foreach ((int x, int y) in new[] { (6, 27), (14, 29), (32, 26), (40, 24) })
        {
            c.Line(x, y, x, y - 22, pole.Scale(80));
            c.Line(x + 1, y, x + 1, y - 22, pole);
        }

        c.Line(6, 10, 40, 4, pole);
        c.Line(14, 14, 32, 11, pole.Scale(85));
        c.Line(6, 18, 14, 20, pole.Scale(85));
        c.Line(32, 16, 40, 14, pole.Scale(85));
        c.FillRect(9, 28, 12, 2, pole.Shift(20));
        c.FillRect(24, 30, 9, 2, pole.Shift(10));
        c.FillRect(29, 27, 3, 3, Rgba.Hex(0x7A5230));
        return c;
    }

    /// <summary>A crack overlay of a wall of the given <paramref name="stage"/> (1 slightly, 2 badly damaged): a 32x32 objects cell, origin on the tile.</summary>
    public static Canvas WallCracks(int stage)
    {
        Canvas c = new(ObjectArt.CellSize, ObjectArt.CellSize);
        Rgba dark = new(28, 24, 22, 230);
        Rgba light = new(210, 205, 195, 200);
        // Cracks on the left and the right face of the wall, zigzagging down from the rampart.
        int[][] left = [[9, 10, 12, 14, 11, 13, 12, 18], [6, 14, 8, 17, 10, 21]];
        int[][] right = [[21, 9, 19, 12, 22, 15, 20, 19], [25, 14, 23, 18, 26, 22]];
        int count = stage >= 2 ? 2 : 1;
        for (int k = 0; k < count; k++)
        {
            Zigzag(c, left[k], dark);
            Zigzag(c, right[k], dark);
        }

        if (stage >= 2)
        {
            // Chipped stones: lit scars where a block broke off, and fallen chunks at the foot.
            foreach ((int x, int y) in new[] { (10, 12), (13, 16), (20, 11), (22, 17), (17, 14) })
            {
                c.FillRect(x, y, 3, 2, dark);
                c.Set(x, y - 1, light);
            }

            foreach ((int x, int y) in new[] { (9, 25), (14, 27), (19, 26), (23, 24) })
            {
                c.FillEllipse(x, y, 4, 3, Rgba.Hex(0x8E9094));
                c.Set(x + 1, y, light);
            }
        }

        return c;
    }

    /// <summary>The rubble of a breached wall or tower (32x32 objects cell, origin on the tile): a low heap of broken blocks with splinters.</summary>
    public static Canvas Rubble()
    {
        Canvas c = new(ObjectArt.CellSize, ObjectArt.CellSize);
        Rgba stone = Rgba.Hex(0x8E9094);
        c.FillEllipse(2, 18, 28, 12, Shade);
        c.FillAndOutline([new Pt(3, 24), new Pt(8, 17), new Pt(16, 14), new Pt(24, 17), new Pt(29, 24), new Pt(16, 30)], stone.Scale(78), stone.Scale(48));
        foreach ((int x, int y, int w, int h, int s) in new[] { (6, 20, 7, 5, 0), (14, 16, 8, 6, 12), (21, 21, 7, 5, -8), (10, 25, 8, 4, 6), (17, 24, 7, 4, -12) })
        {
            c.FillAndOutline([new Pt(x, y + h), new Pt(x + 1, y), new Pt(x + w, y + 1), new Pt(x + w - 1, y + h)], stone.Shift(s), stone.Scale(55));
            c.Line(x + 1, y + 1, x + w - 2, y + 1, stone.Shift(s + 26));
        }

        c.Line(5, 22, 9, 20, Rgba.Hex(0x7A5230));
        c.Line(23, 19, 27, 21, Rgba.Hex(0x7A5230));
        c.Set(15, 13, Rgba.Hex(0xBDB6A4));
        return c;
    }

    private static void Zigzag(Canvas c, int[] points, Rgba color)
    {
        for (int i = 0; i + 3 < points.Length; i += 2)
        {
            c.Line(points[i], points[i + 1], points[i + 2], points[i + 3], color);
        }
    }

    private static void Wheel(Canvas c, Rgba wood, int x, int cy, bool near, bool spin)
    {
        Rgba rim = near ? wood.Scale(70) : wood.Scale(50);
        c.FillEllipse(x - 3, cy - 3, 7, 7, rim);
        c.FillEllipse(x - 2, cy - 2, 5, 5, wood.Scale(near ? 95 : 70));
        c.Line(x - (spin ? 2 : 0), cy - (spin ? 2 : 3), x + (spin ? 2 : 0), cy + (spin ? 2 : 3), rim.Shift(-10));
        c.Line(x - (spin ? 2 : 3), cy + (spin ? 2 : 0), x + (spin ? 2 : 3), cy - (spin ? 2 : 0), rim.Shift(-10));
    }

    // The mantlet: a tall plank panel seen from the side, on two struts and two small wheels; it is pushed (walk) and takes arrows (strike).
    private static void Mantlet(Canvas c, Rgba wood, Rgba cloth, Rgba trim, string anim, int frame, int death)
    {
        int bob = anim == "walk" && frame % 2 == 1 ? -1 : 0;
        int shake = anim is "work" or "strike" ? frame switch { 1 => 1, 2 => 2, 3 => -1, _ => 0 } : 0;
        bool spin = anim == "walk" && frame % 2 == 1;
        Wheel(c, wood, 13, 28, near: true, spin);
        Wheel(c, wood, 31, 26, near: true, spin);
        int sag = death switch { 1 => 5, 2 => 11, _ => 0 };
        int lean = death == 0 ? 0 : death * 3;
        c.Line(14, 22 + bob, 9, 27, wood.Scale(70));
        c.Line(30, 20 + bob, 35, 25, wood.Scale(70));
        if (death == 2)
        {
            // The panel lies in planks on the ground.
            c.FillAndOutline([new Pt(6, 27), new Pt(36, 22), new Pt(37, 26), new Pt(7, 31)], wood, wood.Scale(50));
            for (int x = 10; x < 36; x += 5)
            {
                c.Line(x, 27 - ((x - 6) / 6), x + 1, 30 - ((x - 6) / 6), wood.Scale(60));
            }

            return;
        }

        Pt[] panel = [new Pt(7 + shake + lean, 24 + bob + sag), new Pt(37 + shake, 19 + bob + sag), new Pt(37 + shake, 5 + bob + (sag * 2)), new Pt(7 + shake + lean, 10 + bob + sag)];
        c.FillAndOutline(panel, wood.Shift(8), wood.Scale(48));
        for (int x = 11; x < 37; x += 5)
        {
            int top = 10 + bob + sag - ((x - 7) * 5 / 30);
            int bottom = 24 + bob + sag - ((x - 7) * 5 / 30);
            c.Line(x + shake, top + 1, x + shake, bottom - 1, wood.Scale(62));
        }

        // The iron rim along the top, studs, and a strip of cloth of the side's colour.
        c.Line(panel[3].X, panel[3].Y, panel[2].X, panel[2].Y, Iron.Shift(20));
        c.FillAndOutline([new Pt(panel[3].X + 2, panel[3].Y + 3), new Pt(panel[2].X - 2, panel[2].Y + 3), new Pt(panel[2].X - 2, panel[2].Y + 6), new Pt(panel[3].X + 2, panel[3].Y + 6)], cloth, cloth.Scale(50));
        foreach (int x in new[] { 10, 20, 30 })
        {
            c.Set(x + shake, 14 + bob + sag - ((x - 7) * 5 / 30), trim);
        }

        if (anim == "strike")
        {
            // An arrow or two stuck in the planks: the panel taking fire.
            c.Line(22, 12, 27, 9, Rgba.Hex(0xC8A070));
            c.Set(27, 9, Black);
            if (frame >= 2)
            {
                c.Line(16, 17, 12, 20, Rgba.Hex(0xC8A070));
            }
        }
    }

    // The ballista: a carriage with a long stock and a bow across its front. Limbered it folds the bow; set up it draws the string back;
    // the shot lets the string go and a bolt leaves the stock.
    private static void Ballista(Canvas c, Rgba wood, Rgba cloth, Rgba trim, string anim, int frame, int death)
    {
        bool packed = anim == "walk";
        int bob = packed && frame % 2 == 1 ? -1 : 0;
        bool spin = packed && frame % 2 == 1;
        Wheel(c, wood, 12, 27, near: false, spin);
        Wheel(c, wood, 30, 25, near: false, spin);
        Wheel(c, wood, 10, 28, near: true, spin);
        Wheel(c, wood, 28, 26, near: true, spin);
        int sag = death switch { 1 => 2, 2 => 5, _ => 0 };
        c.FillRect(7, 21 + bob + (sag / 2), 30, 3, wood.Scale(80));
        Pt rear = new(8, 21 + bob + sag);
        Pt front = new(37, 14 + bob + sag);
        c.FillAndOutline([rear, front, new Pt(front.X, front.Y + 3), new Pt(rear.X, rear.Y + 3)], wood.Shift(14), wood.Scale(50));
        c.Line(rear.X + 1, rear.Y + 1, front.X - 1, front.Y + 1, wood.Shift(34));
        if (death >= 2)
        {
            return;
        }

        // The bow: two limbs from a block on the stock; folded back while limbered.
        Pt hub = new(31, 16 + bob + sag);
        Pt top = packed ? new Pt(28, 10 + bob) : new Pt(26, 5 + bob + sag);
        Pt bottom = packed ? new Pt(33, 22 + bob) : new Pt(35, 27 + bob + sag - (sag / 2));
        c.FillRect(hub.X - 1, hub.Y - 2, 4, 5, wood.Scale(60));
        c.Line(hub.X, hub.Y, top.X, top.Y, wood.Shift(10));
        c.Line(hub.X + 1, hub.Y, top.X + 1, top.Y, wood.Scale(70));
        c.Line(hub.X, hub.Y, bottom.X, bottom.Y, wood.Shift(10));
        c.Line(hub.X + 1, hub.Y, bottom.X + 1, bottom.Y, wood.Scale(70));
        c.Set(top.X, top.Y - 1, trim);
        c.Set(bottom.X, bottom.Y + 1, trim);

        // The string: slack when limbered, drawn back by the set-up, forward after the shot.
        int pull = anim switch
        {
            "work" => 2 + (frame * 2),
            "strike" => frame switch { 0 => 8, 3 => 1, _ => 0 },
            "idle" => 8,
            _ => 0,
        };
        Pt nock = new(hub.X - pull, hub.Y + 1 - (pull / 4));
        c.Line(top.X, top.Y, nock.X, nock.Y, Rgba.Hex(0xE8DCC0));
        c.Line(bottom.X, bottom.Y, nock.X, nock.Y, Rgba.Hex(0xE8DCC0));
        bool loaded = anim == "idle" || (anim == "work" && frame >= 1) || (anim == "strike" && frame == 0);
        if (loaded)
        {
            c.Line(nock.X, nock.Y, front.X + 4, front.Y - 1, Rgba.Hex(0xC8A070));
            c.Line(front.X + 4, front.Y - 1, front.X + 6, front.Y - 2, Iron.Shift(30));
        }
        else if (anim == "strike" && frame == 1)
        {
            // The bolt in flight, a streak just off the stock.
            c.Line(front.X + 1, front.Y - 1, front.X + 6, front.Y - 3, Rgba.Hex(0xE8DCC0));
            c.Set(front.X + 7, front.Y - 3, trim);
        }

        // A shield plate and the side's cloth over the stock's rear.
        c.FillRect(rear.X + 2, rear.Y - 4 + bob, 6, 3, cloth);
        c.Set(rear.X + 3, rear.Y - 4 + bob, trim);
    }

    // The catapult: a base of two rails on wheels, two posts and a throwing arm with a cup. The arm's rest is cocked back; the shot swings
    // it up and over; limbered it lies lashed down.
    private static void Catapult(Canvas c, Rgba wood, Rgba cloth, Rgba trim, string anim, int frame, int death)
    {
        bool packed = anim == "walk";
        int bob = packed && frame % 2 == 1 ? -1 : 0;
        bool spin = packed && frame % 2 == 1;
        Wheel(c, wood, 12, 27, near: false, spin);
        Wheel(c, wood, 31, 25, near: false, spin);
        Wheel(c, wood, 9, 28, near: true, spin);
        Wheel(c, wood, 28, 26, near: true, spin);
        int sag = death switch { 1 => 2, 2 => 5, _ => 0 };
        c.FillRect(6, 22 + bob + (sag / 2), 32, 3, wood.Scale(80));
        c.FillRect(6, 22 + bob + (sag / 2), 32, 1, wood.Shift(14));

        // Two A-posts and the crossbar the arm rests against.
        foreach (int x in new[] { 17, 25 })
        {
            c.Line(x - 3, 22 + bob, x, 12 + bob + sag, wood);
            c.Line(x + 3, 22 + bob, x, 12 + bob + sag, wood.Scale(75));
        }

        c.FillRect(32, 15 + bob, 3, 7, wood.Scale(70));
        if (death >= 2)
        {
            return;
        }

        // The arm's tip by the state of the swing, from cocked (0) to thrown (4); the cup and the stone at the tip.
        Pt[] tips = [new Pt(8, 22), new Pt(8, 15), new Pt(14, 6), new Pt(27, 3), new Pt(34, 11)];
        int step = anim switch
        {
            "walk" => 1,
            "work" => frame % 2 == 0 ? 0 : 1,
            "strike" => frame switch { 0 => 0, 1 => 2, 2 => 4, _ => 3 },
            _ => 0,
        };
        Pt pivot = new(21, 14 + bob + sag);
        Pt tip = new(tips[step].X, tips[step].Y + bob + (sag * 2));
        c.Line(pivot.X, pivot.Y, tip.X, tip.Y, wood.Shift(12));
        c.Line(pivot.X + 1, pivot.Y, tip.X + 1, tip.Y, wood.Scale(70));
        c.FillRect(pivot.X - 1, pivot.Y - 1, 3, 3, Iron);
        c.FillEllipse(tip.X - 2, tip.Y - 2, 5, 4, wood.Scale(60));
        bool stone = anim == "idle" || (anim == "work" && frame >= 2) || (anim == "strike" && frame == 0);
        if (stone)
        {
            c.FillEllipse(tip.X - 1, tip.Y - 3, 4, 3, Rgba.Hex(0x9A9A94));
            c.Set(tip.X, tip.Y - 3, Rgba.Hex(0xC8C6BC));
        }
        else if (anim == "strike" && frame == 1)
        {
            // The stone leaves the cup: a streak ahead of the arm.
            c.FillEllipse(tip.X + 3, tip.Y - 5, 4, 3, Rgba.Hex(0x9A9A94));
            c.Set(tip.X + 8, tip.Y - 7, new Rgba(220, 215, 200, 160));
        }

        // The windlass at the rear with a cloth band, the side's colour.
        c.FillRect(8, 19 + bob, 4, 3, wood.Scale(60));
        c.FillRect(8, 18 + bob, 4, 1, cloth);
        c.Set(9, 18 + bob, trim);
    }
}
