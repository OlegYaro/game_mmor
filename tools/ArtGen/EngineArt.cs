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

    /// <summary>Step 4, wave 4.10 (A3-19): the art id prefix of the campaign train's wagon (the player's only: the unit's <c>engine</c> is <c>wagon</c>).</summary>
    public const string WagonSet = "own_wagon";

    /// <summary>Step 4, wave 4.12 (A3-09): the siege platform's engines, the player's only: the art id prefix and the engine kind.</summary>
    public static readonly IReadOnlyList<(string Set, string Kind)> PlatformSets = [("own_trebuchet", "trebuchet"), ("own_tower", "tower")];

    /// <summary>Step 4, wave 4.12: art ids of a platform's site by its stage s0..s3 (one frame each, the engine's size).</summary>
    public static readonly IReadOnlyList<string> PlatformSiteIds = ["platform_site_0", "platform_site_1", "platform_site_2", "platform_site_3"];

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
            case "wagon": Wagon(c, wood, cloth, trim, anim, frame, death); break;
            case "trebuchet": Trebuchet(c, wood, cloth, trim, anim, frame, death); break;
            case "tower": SiegeTower(c, wood, cloth, trim, anim, frame, death); break;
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

    /// <summary>
    /// Step 4, wave 4.12 (A3-09): a site of the siege platform at <paramref name="stage"/> 0..3 — stakes and a pile of logs; the base frame laid; the
    /// posts raised in their scaffold; the frame nearly whole with the arm hoisted.
    /// </summary>
    public static Canvas PlatformSite(int stage)
    {
        Canvas c = new(SiegeArt.RamWidth, SiegeArt.RamHeight);
        Rgba log = Rgba.Hex(0x8A6038);
        Rgba pole = Rgba.Hex(0xA37A47);
        c.FillEllipse(4, 25, 36, 8, Shade);
        // Four stakes with a cord mark the site from the first stage on.
        foreach ((int x, int y) in new[] { (5, 29), (38, 26), (12, 23), (33, 21) })
        {
            c.Line(x, y, x, y - 3, pole.Scale(75));
        }

        c.Line(5, 26, 12, 20, new Rgba(220, 210, 180, 160));
        c.Line(33, 18, 38, 23, new Rgba(220, 210, 180, 160));

        // The pile of logs by the site (smaller at each stage: the timber goes into the work).
        int logs = 4 - stage;
        for (int k = 0; k < logs; k++)
        {
            int y = 30 - (k % 2 * 2);
            int x = 2 + (k * 2);
            c.FillRect(x, y, 10, 2, log.Scale(85 + (k * 5)));
            c.Set(x + 9, y, log.Shift(30));
        }

        if (stage >= 1)
        {
            // The base frame: two long beams and the cross beams.
            c.FillRect(12, 25, 24, 2, log.Scale(80));
            c.FillRect(14, 22, 22, 2, log.Scale(70));
            c.Line(14, 22, 12, 25, log.Scale(75));
            c.Line(35, 22, 35, 25, log.Scale(75));
        }

        if (stage >= 2)
        {
            // The posts raised, propped by the scaffold.
            foreach (int x in new[] { 20, 28 })
            {
                c.Line(x, 24, x + 2, 9, log);
                c.Line(x + 1, 24, x + 3, 9, log.Scale(70));
            }

            c.Line(16, 24, 16, 8, pole.Scale(80));
            c.Line(33, 23, 33, 7, pole.Scale(80));
            c.Line(16, 12, 33, 11, pole);
        }

        if (stage >= 3)
        {
            // The axle on top and the arm hoisted on a rope, the counterweight box half filled.
            c.FillRect(21, 8, 10, 2, Iron);
            c.Line(9, 20, 30, 7, log.Shift(12));
            c.Line(30, 7, 33, 2, new Rgba(220, 210, 180, 200));
            c.FillRect(27, 14, 6, 5, log.Scale(60));
            c.FillRect(28, 15, 4, 2, Rgba.Hex(0x9A9A94));
        }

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

    // Step 4, wave 4.16 (VIS-23): the cracks read 1.5 times stronger than before. A crack was one dark pixel wide; now the line is doubled
    // (a second dark pixel beside it) and carries a light edge on its lit side, so it stands out from the wall at every zoom of the battle.
    private static void Zigzag(Canvas c, int[] points, Rgba color)
    {
        Rgba edge = new(226, 218, 200, 190);
        for (int i = 0; i + 3 < points.Length; i += 2)
        {
            c.Line(points[i] + 2, points[i + 1], points[i + 2] + 2, points[i + 3], edge);
        }

        for (int i = 0; i + 3 < points.Length; i += 2)
        {
            c.Line(points[i], points[i + 1], points[i + 2], points[i + 3], color);
            c.Line(points[i] + 1, points[i + 1], points[i + 2] + 1, points[i + 3], color);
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

    // Step 4, wave 4.10 (A3-19): the train's wagon — a cart bed on two big wheels with a canvas cover over hoops, sacks and a barrel peeking out at
    // the back, a shaft in front. It rolls (walk), is unloaded (work: the cover thrown back, a sack lifted), shakes when struck and burns down.
    private static void Wagon(Canvas c, Rgba wood, Rgba cloth, Rgba trim, string anim, int frame, int death)
    {
        bool rolling = anim == "walk";
        int bob = rolling && frame % 2 == 1 ? -1 : 0;
        bool spin = rolling && frame % 2 == 1;
        int shake = anim == "strike" ? frame switch { 1 => 1, 2 => -1, 3 => 2, _ => 0 } : 0;
        int sag = death switch { 1 => 3, 2 => 7, _ => 0 };
        Rgba canvasColor = Rgba.Hex(0xD8CCAE);
        Wheel(c, wood, 14, 27, near: false, spin);
        Wheel(c, wood, 30, 25, near: false, spin);

        // The bed and the shaft.
        c.FillAndOutline([new Pt(6 + shake, 22 + bob + sag), new Pt(34 + shake, 18 + bob + sag), new Pt(34 + shake, 21 + bob + sag), new Pt(6 + shake, 25 + bob + sag)], wood.Shift(10), wood.Scale(50));
        c.Line(34 + shake, 19 + bob + sag, 41, 21 + bob, wood.Scale(75));
        if (death < 2)
        {
            if (anim == "work")
            {
                // Unloading: the cover rolled back over the front hoop, a sack lifted out at the back.
                c.FillAndOutline([new Pt(22, 19 + bob), new Pt(33, 17 + bob), new Pt(32, 10 + bob), new Pt(24, 11 + bob)], canvasColor.Scale(90), canvasColor.Scale(55));
                int lift = frame * 2; // the sack goes up step by step over the four frames
                c.FillEllipse(8, 15 - lift, 6, 6, Rgba.Hex(0xBFA77A));
                c.FillEllipse(14, 17, 5, 5, Rgba.Hex(0xB39A6C));
                c.FillEllipse(18, 15, 5, 6, Rgba.Hex(0x7A5230));
            }
            else
            {
                // The canvas cover over three hoops, the side's cloth band along its foot.
                Pt[] cover = [new Pt(7 + shake, 22 + bob + sag), new Pt(33 + shake, 18 + bob + sag), new Pt(31 + shake, 8 + bob + (sag * 2)), new Pt(20 + shake, 6 + bob + (sag * 2)), new Pt(9 + shake, 11 + bob + (sag * 2))];
                c.FillAndOutline(cover, canvasColor, canvasColor.Scale(55));
                foreach (int x in new[] { 12, 20, 28 })
                {
                    c.Line(x + shake, 9 + bob + (sag * 2) - ((x - 12) / 8), x + shake + 1, 20 + bob + sag - ((x - 7) * 4 / 26), canvasColor.Scale(70));
                }

                c.Line(8 + shake, 21 + bob + sag, 32 + shake, 17 + bob + sag, cloth);
                c.Set(20 + shake, 19 + bob + sag, trim);
                c.FillEllipse(5 + shake, 16 + bob + sag, 4, 5, Rgba.Hex(0x7A5230)); // the barrel at the back
            }
        }

        if (death >= 1)
        {
            // It burns: flames and smoke over the bed.
            Rgba flame = frame % 2 == 0 ? Rgba.Hex(0xE8892A) : Rgba.Hex(0xF2B23A);
            c.FillEllipse(12, 12 + sag, 6, 8, flame);
            c.FillEllipse(22, 10 + sag, 5, 7, flame.Shift(20));
            c.FillEllipse(16, 3 + sag, 9, 5, new Rgba(70, 66, 62, 150));
        }

        Wheel(c, wood, 11, 28, near: true, spin);
        Wheel(c, wood, 27, 26, near: true, spin);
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

    // Step 4, wave 4.12 (A3-09): the trebuchet — a heavy base on rollers, a tall A-frame, a long arm with a sling at the short end's counterweight
    // box. At rest the arm is down at the back with the sling on the ground; the shot swings the box down and the sling over the top.
    private static void Trebuchet(Canvas c, Rgba wood, Rgba cloth, Rgba trim, string anim, int frame, int death)
    {
        bool packed = anim == "walk";
        int bob = packed && frame % 2 == 1 ? -1 : 0;
        int sag = death switch { 1 => 2, 2 => 6, _ => 0 };

        // The base: two long sills on four rollers, the cross beams.
        foreach (int x in new[] { 6, 15, 27, 36 })
        {
            c.FillEllipse(x - 2, 26 + bob, 4, 4, wood.Scale(55));
            c.Set(x, 27 + bob, packed && frame % 2 == 1 ? Iron : wood.Shift(20));
        }

        c.FillRect(3, 24 + bob + (sag / 2), 38, 3, wood.Scale(80));
        c.FillRect(3, 24 + bob + (sag / 2), 38, 1, wood.Shift(14));
        c.FillRect(10, 22 + bob + (sag / 2), 24, 2, wood.Scale(65));

        // The A-frame: two tall legs to the axle, braced.
        Pt axle = new(22, 5 + bob + sag);
        c.Line(12, 23 + bob, axle.X, axle.Y, wood);
        c.Line(13, 23 + bob, axle.X + 1, axle.Y, wood.Scale(70));
        c.Line(32, 23 + bob, axle.X, axle.Y, wood.Scale(75));
        c.Line(16, 15 + bob + (sag / 2), 28, 15 + bob + (sag / 2), wood.Scale(70));
        if (death >= 2)
        {
            c.Line(4, 22, 30, 18, wood.Shift(12)); // the arm lies broken across the base
            c.FillRect(30, 18, 6, 5, wood.Scale(55));
            return;
        }

        // The arm by the swing, from cocked (0: long end down at the back) to thrown (3: long end high in front).
        Pt[] longEnds = [new Pt(5, 22), new Pt(6, 10), new Pt(22, -1), new Pt(38, 6)];
        int step = anim switch
        {
            "walk" => 0,
            "work" => frame % 2 == 0 ? 0 : 1,
            "strike" => frame switch { 0 => 0, 1 => 1, 2 => 2, _ => 3 },
            _ => 0,
        };
        Pt tip = new(longEnds[step].X, Math.Max(0, longEnds[step].Y + bob));
        int bx = axle.X + ((axle.X - tip.X) / 3);
        int by = axle.Y + ((axle.Y - tip.Y) / 3);
        c.Line(axle.X, axle.Y, tip.X, tip.Y, wood.Shift(12));
        c.Line(axle.X + 1, axle.Y, tip.X + 1, tip.Y, wood.Scale(70));
        c.Line(axle.X, axle.Y, bx, by, wood.Scale(65));

        // The counterweight box hangs from the short end; stones show at its top.
        int boxY = Math.Clamp(by, 4, 17);
        c.FillRect(bx - 3, boxY, 7, 6, wood.Scale(55));
        c.FillRect(bx - 2, boxY + 1, 5, 2, Rgba.Hex(0x9A9A94));
        c.FillRect(axle.X - 1, axle.Y - 1, 3, 3, Iron);

        // The sling and its stone: on the ground at rest, flying out at the throw.
        if (step == 0)
        {
            c.Line(tip.X, tip.Y, tip.X + 6, 24 + bob, new Rgba(220, 210, 180, 220));
            c.FillEllipse(tip.X + 5, 22 + bob, 4, 3, Rgba.Hex(0x9A9A94));
        }
        else if (step == 3)
        {
            c.FillEllipse(Math.Min(40, tip.X + 2), Math.Max(0, tip.Y - 4), 4, 3, Rgba.Hex(0x9A9A94));
            c.Set(Math.Min(43, tip.X + 5), Math.Max(0, tip.Y - 5), new Rgba(220, 215, 200, 160));
        }

        // The winch at the foot of the frame: its spoke turns frame by frame while the crew winds the arm down (work).
        if (anim == "work")
        {
            Pt[] spokes = [new Pt(0, -2), new Pt(2, 0), new Pt(0, 2), new Pt(-2, 0)];
            Pt spoke = spokes[frame % spokes.Length];
            c.FillEllipse(31, 18, 4, 4, wood.Scale(60));
            c.Line(33, 20, 33 + spoke.X, 20 + spoke.Y, Iron);
        }

        // The side's banner on the frame.
        c.FillRect(30, 9 + bob + sag, 3, 4, cloth);
        c.Set(31, 9 + bob + sag, trim);
    }

    // Step 4, wave 4.12 (A3-09): the siege tower — a tall box of planks on four wheels under wet hides, three storeys with loopholes, the bridge on
    // top hinged at the front. It rolls (walk), the bridge drops (work, strike) and stays down; it falls apart in a heap of planks.
    private static void SiegeTower(Canvas c, Rgba wood, Rgba cloth, Rgba trim, string anim, int frame, int death)
    {
        bool rolling = anim == "walk";
        int bob = rolling && frame % 2 == 1 ? -1 : 0;
        bool spin = rolling && frame % 2 == 1;
        if (death >= 1)
        {
            int fall = death == 1 ? 4 : 10;
            c.FillRect(10, 14 + fall, 24, 26 - (14 + fall) + 6, wood.Scale(70));
            c.Line(8, 30, 36, 18 + fall, wood.Shift(10));
            c.Line(12, 31, 34, 25, wood.Scale(60));
            Wheel(c, wood, 12, 29, near: true, false);
            return;
        }

        Wheel(c, wood, 14, 28, near: false, spin);
        Wheel(c, wood, 31, 27, near: false, spin);

        // The body: wider at the bottom, the hides over the front, plank lines and loopholes.
        Rgba hide = Rgba.Hex(0x9C7B55);
        for (int y = 2; y <= 26; y++)
        {
            int inset = (26 - y) / 8;
            c.FillRect(11 + inset, y + bob, 22 - (2 * inset), 1, (y % 6 == 0) ? wood.Scale(65) : wood.Scale(85));
        }

        c.FillRect(13, 6 + bob, 6, 19, hide);
        c.FillRect(13, 6 + bob, 6, 1, hide.Shift(20));
        foreach (int y in new[] { 9, 16 })
        {
            c.FillRect(24, y + bob, 3, 2, Black);
        }

        c.FillRect(25, 23 + bob, 4, 3, Black);

        // The bridge on top: up against the front by default; when it works it drops frame by frame (up, half, down) and a fighter crosses it.
        int drop = anim is "work" or "strike" ? frame : 0;
        if (drop >= 2)
        {
            c.FillRect(33, 2 + bob, 10, 2, wood.Shift(10));
            c.Line(33, 2 + bob, 43, 3 + bob, wood.Scale(70));
            if (drop == 3)
            {
                c.FillRect(37, 0, 2, 2, cloth); // a fighter on the bridge
                c.Set(37, 0, trim);
            }
        }
        else if (drop == 1)
        {
            c.Line(33, 0 + bob, 40, 6 + bob, wood.Shift(10));
            c.Line(34, 0 + bob, 41, 6 + bob, wood.Scale(70));
        }
        else
        {
            c.FillRect(32, 0 + bob, 2, 10, wood.Shift(10));
        }

        // The side's banner on the roof.
        c.Line(16, 2 + bob, 16, -3 + bob < 0 ? 0 : -3 + bob, wood.Scale(60));
        c.FillRect(17, 0, 4, 2, cloth);
        c.Set(17, 0, trim);
        Wheel(c, wood, 11, 30, near: true, spin);
        Wheel(c, wood, 28, 29, near: true, spin);
    }
}
