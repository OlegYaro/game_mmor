namespace ArtGen;

/// <summary>
/// The small life of the world (ADR 0018): hens, crows, deer, a jumping fish, the caravan's ox cart and the soft shadow under a
/// creature. Drawn facing right (the game mirrors them with <c>FlipH</c> for the other way), 32x32 with the feet on (16, 24)
/// unless noted. Only the view: none of them exists in Core.
/// </summary>
public static class AnimalArt
{
    /// <summary>Hen frames: standing, pecking, head up, a step.</summary>
    public const int HenFrames = 4;

    /// <summary>Hen colour variants (white, brown).</summary>
    public const int HenVariants = 2;

    /// <summary>Crow frames on the ground: sitting, pecking, a hop, looking back.</summary>
    public const int CrowFrames = 4;

    /// <summary>Crow flight frames: wings up, level, down.</summary>
    public const int CrowFlyFrames = 3;

    /// <summary>Deer frames while grazing: head up, down to the grass, chewing, ears turned.</summary>
    public const int DeerFrames = 4;

    /// <summary>Deer frames of the run.</summary>
    public const int DeerRunFrames = 4;

    /// <summary>Frames of a fish jumping out of the water and back.</summary>
    public const int SplashFrames = 4;

    /// <summary>Frames of the walking ox and the turning wheel.</summary>
    public const int CaravanFrames = 4;

    /// <summary>Width of the caravan cell.</summary>
    public const int CaravanWidth = 64;

    /// <summary>Height of the caravan cell.</summary>
    public const int CaravanHeight = 48;

    /// <summary>The caravan cell's pixel on the ground point (under the middle of the cart).</summary>
    public static readonly Pt CaravanOrigin = new(30, 40);

    /// <summary>Width of the creature shadow cell.</summary>
    public const int ShadowWidth = 16;

    /// <summary>Height of the creature shadow cell.</summary>
    public const int ShadowHeight = 6;

    private static readonly Rgba Black = new(20, 20, 24);
    private static readonly Rgba Shade = new(20, 22, 26, 70);

    /// <summary>The soft shadow under a doll's feet: an ellipse 12x4 centred in a 16x6 cell (origin (8, 3)).</summary>
    public static Canvas CreatureShadow()
    {
        Canvas c = new(ShadowWidth, ShadowHeight);
        c.FillEllipse(2, 1, 12, 4, new Rgba(16, 18, 22, 92));
        c.FillEllipse(4, 2, 8, 2, new Rgba(16, 18, 22, 118));
        return c;
    }

    /// <summary>A hen (white or brown) on the ground; it pecks, looks up and steps.</summary>
    public static Canvas Hen(int variant, int frame)
    {
        Rgba body = variant == 0 ? Rgba.Hex(0xF2EEE4) : Rgba.Hex(0xA8683A);
        Rgba wing = variant == 0 ? Rgba.Hex(0xD8D2C4) : Rgba.Hex(0x7E4A26);
        Rgba comb = Rgba.Hex(0xD7263D);
        Rgba beak = Rgba.Hex(0xE8B23A);
        Canvas c = new(32, 32);
        int step = frame == 3 ? 1 : 0;
        c.FillEllipse(11 + step, 23, 10, 3, Shade);
        c.Set(14 + step, 24, beak.Scale(80));
        c.Set(17 - step, 24, beak.Scale(80));
        c.Set(14 + step, 23, beak.Scale(80));
        c.Set(17, 23, beak.Scale(80));

        // Body and tail, the wing on the side.
        c.FillAndOutline([new Pt(11 + step, 18), new Pt(19 + step, 18), new Pt(20 + step, 22), new Pt(12 + step, 23), new Pt(10 + step, 21)], body, body.Scale(55));
        c.FillAndOutline([new Pt(9 + step, 15), new Pt(12 + step, 17), new Pt(11 + step, 20), new Pt(9 + step, 19)], body.Scale(92), body.Scale(55));
        c.FillRect(13 + step, 19, 4, 2, wing);

        // Head: up, down to the ground (pecking), raised.
        (int hx, int hy) = frame switch
        {
            1 => (21, 20),
            2 => (19, 13),
            _ => (19, 14),
        };
        hx += step;
        c.FillAndOutline([new Pt(hx - 1, hy), new Pt(hx + 2, hy), new Pt(hx + 2, hy + 3), new Pt(hx - 1, hy + 3)], body, body.Scale(55));
        c.FillRect(hx - 1, hy + 2, 2, 3, body);
        c.Set(hx, hy - 1, comb);
        c.Set(hx + 1, hy - 1, comb);
        c.Set(hx + 2, hy + 1, beak);
        c.Set(hx + 3, hy + 1, beak);
        c.Set(hx + 1, hy + 1, Black);
        c.Set(hx + 1, hy + 3, comb.Scale(85));
        return c;
    }

    /// <summary>A crow on the ground: sitting, pecking, hopping, looking back.</summary>
    public static Canvas Crow(int frame)
    {
        Rgba feather = Rgba.Hex(0x23232C);
        Rgba sheen = Rgba.Hex(0x3C4256);
        Canvas c = new(32, 32);
        int hop = frame == 2 ? 2 : 0;
        c.FillEllipse(12, 23, 8, 2, Shade);
        c.Set(15, 24 - hop, Black);
        c.Set(17, 24 - hop, Black);
        c.FillAndOutline([new Pt(11, 18 - hop), new Pt(18, 18 - hop), new Pt(19, 22 - hop), new Pt(13, 23 - hop), new Pt(10, 21 - hop)], feather, Black);
        c.FillRect(13, 19 - hop, 4, 1, sheen);
        c.FillRect(8, 20 - hop, 3, 2, feather);
        (int hx, int hy) = frame switch
        {
            1 => (20, 20),
            3 => (17, 15),
            _ => (19, 15),
        };
        hy -= hop;
        c.FillAndOutline([new Pt(hx - 1, hy), new Pt(hx + 2, hy), new Pt(hx + 2, hy + 3), new Pt(hx - 1, hy + 3)], feather, Black);
        int beakX = frame == 3 ? hx - 2 : hx + 2;
        c.Set(beakX, hy + 1, Rgba.Hex(0x50545C));
        c.Set(beakX + (frame == 3 ? -1 : 1), hy + 2, Rgba.Hex(0x50545C));
        c.Set(frame == 3 ? hx : hx + 1, hy + 1, Rgba.Hex(0xE8E2CF));
        return c;
    }

    /// <summary>A crow flying (wings up, level, down), the body at y 14 above the cell's ground point.</summary>
    public static Canvas CrowFlying(int frame)
    {
        Rgba feather = Rgba.Hex(0x23232C);
        Canvas c = new(32, 32);
        c.FillAndOutline([new Pt(12, 13), new Pt(20, 13), new Pt(21, 15), new Pt(12, 16)], feather, Black);
        c.FillRect(20, 12, 3, 3, feather);
        c.Set(23, 13, Rgba.Hex(0x50545C));
        c.FillRect(9, 14, 3, 2, feather);
        int wingY = frame switch
        {
            0 => 6,
            1 => 13,
            _ => 19,
        };
        c.Line(14, 14, 11, wingY, feather);
        c.Line(15, 14, 12, wingY, Black);
        c.Line(17, 14, 19, wingY - 1, feather);
        c.Line(18, 14, 20, wingY - 1, Black);
        return c;
    }

    /// <summary>A red deer stag grazing: head up, down to the grass, chewing, ears turned.</summary>
    public static Canvas Deer(int frame) => DeerFrame(frame, run: false);

    /// <summary>A red deer stag running away (legs stretched and gathered).</summary>
    public static Canvas DeerRun(int frame) => DeerFrame(frame, run: true);

    private static Canvas DeerFrame(int frame, bool run)
    {
        Rgba coat = Rgba.Hex(0x8A5A33);
        Rgba belly = Rgba.Hex(0xC9A06A);
        Rgba antler = Rgba.Hex(0xD8C8A4);
        Canvas c = new(32, 32);
        int rise = run && frame is 1 or 2 ? 2 : 0;
        c.FillEllipse(6, 23, 20, 3, Shade);

        // Legs: standing straight, or stretched (frames 0, 2) and gathered (1, 3) in the run.
        (int Front, int Back)[] spread = run
            ? [(4, -4), (1, -1), (5, -5), (0, 0)]
            : [(0, 0), (0, 0), (0, 0), (0, 0)];
        (int front, int back) = spread[frame];
        foreach ((int x, int dx) in new[] { (20, front), (18, front - 1), (11, back), (9, back + 1) })
        {
            c.Line(x, 18 - rise, x + dx, 24 - rise, coat.Scale(70));
            c.Set(x + dx, 24 - rise, Black);
        }

        // Body, belly, white rump and tail.
        c.FillAndOutline([new Pt(8, 13 - rise), new Pt(21, 12 - rise), new Pt(23, 15 - rise), new Pt(21, 19 - rise), new Pt(9, 19 - rise), new Pt(7, 16 - rise)], coat, coat.Scale(50));
        c.FillRect(10, 17 - rise, 10, 2, belly);
        c.FillRect(7, 13 - rise, 2, 3, Rgba.Hex(0xF2EEE4));

        // Neck and head: up and alert, or down in the grass.
        bool down = !run && frame is 1 or 2;
        if (down)
        {
            c.FillAndOutline([new Pt(20, 13), new Pt(23, 13), new Pt(26, 21), new Pt(23, 22)], coat, coat.Scale(50));
            c.FillAndOutline([new Pt(23, 20), new Pt(27, 20), new Pt(28, 23), new Pt(24, 23)], coat.Shift(10), coat.Scale(50));
            c.Set(frame == 2 ? 27 : 28, 23, Black);
            c.Line(23, 19, 21, 16, antler);
            c.Line(22, 17, 20, 17, antler);
            return c;
        }

        int ear = !run && frame == 3 ? -1 : 0;
        c.FillAndOutline([new Pt(20, 13 - rise), new Pt(23, 12 - rise), new Pt(25, 6 - rise), new Pt(22, 6 - rise)], coat, coat.Scale(50));
        c.FillAndOutline([new Pt(22, 4 - rise), new Pt(27, 5 - rise), new Pt(28, 8 - rise), new Pt(23, 8 - rise)], coat.Shift(10), coat.Scale(50));
        c.Set(28, 7 - rise, Black);
        c.Set(25, 5 - rise, Black);
        c.Set(22 + ear, 3 - rise, coat.Scale(70));
        c.Line(23, 4 - rise, 21, 0 - rise + 1, antler);
        c.Line(25, 4 - rise, 27, 1 - rise + 1, antler);
        c.Set(20, 1 - rise + 1, antler);
        c.Set(28, 2 - rise + 1, antler);
        return c;
    }

    /// <summary>A fish leaps out of the water and drops back: a ring, the fish in the air, the splash, the spreading ripple.</summary>
    public static Canvas Splash(int frame)
    {
        Rgba foam = new(236, 244, 250, 230);
        Rgba ring = new(214, 232, 244, 170);
        Rgba fish = Rgba.Hex(0xA9B8C4);
        Canvas c = new(32, 32);
        switch (frame)
        {
            case 0:
                c.Outline([new Pt(13, 23), new Pt(16, 22), new Pt(19, 23), new Pt(16, 25)], ring);
                c.Set(16, 20, foam);
                c.Set(14, 21, foam);
                break;
            case 1:
                c.Outline([new Pt(11, 23), new Pt(16, 21), new Pt(21, 23), new Pt(16, 26)], ring);
                c.FillAndOutline([new Pt(14, 15), new Pt(18, 13), new Pt(20, 15), new Pt(16, 17)], fish, fish.Scale(55));
                c.Set(13, 16, fish.Scale(70));
                c.Set(16, 19, foam);
                break;
            case 2:
                c.FillAndOutline([new Pt(17, 18), new Pt(20, 20), new Pt(19, 22), new Pt(16, 21)], fish, fish.Scale(55));
                c.Set(14, 20, foam);
                c.Set(21, 19, foam);
                c.Set(15, 18, foam);
                c.Set(18, 17, foam);
                c.Outline([new Pt(12, 23), new Pt(17, 21), new Pt(22, 23), new Pt(17, 26)], foam);
                break;
            default:
                c.Outline([new Pt(9, 24), new Pt(16, 20), new Pt(23, 24), new Pt(16, 28)], ring);
                c.Outline([new Pt(13, 24), new Pt(16, 23), new Pt(19, 24), new Pt(16, 26)], new Rgba(214, 232, 244, 110));
                break;
        }

        return c;
    }

    /// <summary>
    /// The trade caravan heading right (ADR 0018): an ox in a yoke pulling a covered two-wheeled cart, a driver on the front
    /// seat, the coin of the trade on the canopy. <paramref name="moving"/> walks the ox and turns the wheel; standing, the
    /// ox nods and swishes its tail. <see cref="CaravanWidth"/> x <see cref="CaravanHeight"/>, origin <see cref="CaravanOrigin"/>.
    /// </summary>
    public static Canvas Caravan(int frame, bool moving)
    {
        Rgba wood = Rgba.Hex(0x7A5230);
        Rgba canvasTop = Rgba.Hex(0xE6D7B0);
        Rgba ox = Rgba.Hex(0x6E4A30);
        Rgba horn = Rgba.Hex(0xE8DEC4);
        Canvas c = new(CaravanWidth, CaravanHeight);
        c.FillEllipse(8, 37, 50, 6, Shade);

        // Cart: box, canopy hoops and cloth, the coin of the trade.
        c.FillAndOutline([new Pt(6, 26), new Pt(36, 26), new Pt(36, 34), new Pt(6, 34)], wood, wood.Scale(45));
        c.FillRect(7, 29, 28, 1, wood.Scale(75));
        c.FillAndOutline([new Pt(7, 26), new Pt(9, 13), new Pt(14, 10), new Pt(28, 10), new Pt(33, 13), new Pt(35, 26)], canvasTop, canvasTop.Scale(55));
        foreach (int x in new[] { 14, 21, 28 })
        {
            c.Line(x, 11, x, 25, canvasTop.Scale(82));
        }

        c.FillEllipse(18, 4, 7, 7, Black);
        c.FillEllipse(19, 5, 5, 5, Rgba.Hex(0xF2C230));
        c.Set(21, 7, Rgba.Hex(0xFFF2B0));

        // Driver on the front seat: hat, face, coat, hands on the reins.
        Rgba coat = Rgba.Hex(0x5B6E8C);
        c.FillAndOutline([new Pt(34, 18), new Pt(40, 18), new Pt(40, 26), new Pt(34, 26)], coat, coat.Scale(45));
        c.FillAndOutline([new Pt(35, 12), new Pt(39, 12), new Pt(39, 17), new Pt(35, 17)], Rgba.Hex(0xF1C27D), Rgba.Hex(0xF1C27D).Scale(45));
        c.FillRect(34, 11, 7, 2, Rgba.Hex(0x4A3320));
        c.Set(38, 14, Black);
        c.Line(40, 21, 46, 26, Rgba.Hex(0x3A2A18));

        // The wheel: rim and four spokes that turn while moving.
        int spin = moving ? frame % 2 : 0;
        Disc(c, new Pt(20, 35), 6, wood.Scale(60), Black);
        Disc(c, new Pt(20, 35), 4, new Rgba(0, 0, 0, 0), wood.Scale(80));
        if (spin == 0)
        {
            c.Line(20, 30, 20, 40, wood.Shift(20));
            c.Line(15, 35, 25, 35, wood.Shift(20));
        }
        else
        {
            c.Line(16, 31, 24, 39, wood.Shift(20));
            c.Line(24, 31, 16, 39, wood.Shift(20));
        }

        // Shaft and yoke to the ox.
        c.Line(36, 31, 46, 29, wood.Scale(70));

        // The ox: body, legs (walking or standing), head with horns (nodding while it stands), tail.
        int step = moving ? frame : 0;
        (int, int)[] legs = step switch
        {
            1 => [(-1, 1), (1, -1)],
            2 => [(0, 0), (0, 0)],
            3 => [(1, -1), (-1, 1)],
            _ => [(0, 0), (0, 0)],
        };
        int bob = moving && frame == 2 ? -1 : 0;
        foreach ((int x, int pair) in new[] { (44, 0), (47, 1), (55, 0), (58, 1) })
        {
            int dx = pair == 0 ? legs[0].Item1 : legs[1].Item1;
            c.FillRect(x + dx, 34 + bob, 2, 5 - bob, ox.Scale(70));
            c.Set(x + dx, 38, Black);
            c.Set(x + dx + 1, 38, Black);
        }

        c.FillAndOutline([new Pt(42, 26 + bob), new Pt(58, 25 + bob), new Pt(60, 29 + bob), new Pt(58, 35 + bob), new Pt(43, 35 + bob), new Pt(41, 30 + bob)], ox, ox.Scale(45));
        c.FillRect(45, 33 + bob, 11, 1, ox.Shift(18));
        int nod = !moving && frame == 1 ? 1 : 0;
        c.FillAndOutline([new Pt(57, 24 + bob + nod), new Pt(62, 25 + bob + nod), new Pt(63, 31 + bob + nod), new Pt(59, 32 + bob + nod), new Pt(57, 29 + bob + nod)], ox.Shift(8), ox.Scale(45));
        c.Set(61, 28 + bob + nod, Black);
        c.Line(57, 24 + bob + nod, 55, 21 + bob + nod, horn);
        c.Line(61, 24 + bob + nod, 63, 21 + bob + nod, horn);
        c.FillRect(57, 26 + bob, 2, 4, Rgba.Hex(0x5A3A22));
        int swish = !moving && frame == 1 ? 2 : 0;
        c.Line(41, 28 + bob, 39 - swish, 34 + bob, ox.Scale(60));
        return c;
    }

    // A filled disc of radius r with a rim.
    private static void Disc(Canvas c, Pt centre, int r, Rgba fill, Rgba rim)
    {
        for (int y = -r; y <= r; y++)
        {
            for (int x = -r; x <= r; x++)
            {
                int d = (x * x) + (y * y);
                if (d <= r * r)
                {
                    c.Set(centre.X + x, centre.Y + y, d >= (r - 1) * (r - 1) ? rim : fill);
                }
            }
        }
    }

    /// <summary>Frames of the wolf's lope (legs stretched and gathered).</summary>
    public const int WolfRunFrames = 4;

    /// <summary>Frames of the wolf's bite (crouch, lunge, back).</summary>
    public const int WolfBiteFrames = 3;

    /// <summary>Frames of the wolf standing (breathing, ears turned).</summary>
    public const int WolfIdleFrames = 2;

    /// <summary>Frames of the wolf falling (stagger, on its side, still).</summary>
    public const int WolfDeathFrames = 3;

    /// <summary>
    /// A grey wolf of a lair's pack (wave 4): facing right, 32x32 with the feet on (16, 24); <paramref name="pose"/> is
    /// <c>run</c>, <c>bite</c>, <c>idle</c> or <c>death</c>.
    /// </summary>
    public static Canvas Wolf(string pose, int frame)
    {
        Rgba coat = Rgba.Hex(0x6E6A66);
        Rgba back = Rgba.Hex(0x4C4945);
        Rgba belly = Rgba.Hex(0xB8B0A4);
        Rgba eye = Rgba.Hex(0xF2C230);
        Canvas c = new(32, 32);
        c.FillEllipse(6, 23, 20, 3, Shade);
        if (pose == "death")
        {
            // Stagger (0), on its side (1, 2): the body low and long, the legs out, the eye shut.
            if (frame == 0)
            {
                c.FillAndOutline([new Pt(8, 15), new Pt(21, 14), new Pt(24, 18), new Pt(10, 21), new Pt(7, 19)], coat, coat.Scale(50));
                c.FillAndOutline([new Pt(21, 15), new Pt(27, 16), new Pt(27, 20), new Pt(22, 20)], coat, coat.Scale(50));
                c.Line(11, 20, 9, 24, coat.Scale(70));
                c.Line(19, 19, 21, 24, coat.Scale(70));
                return c;
            }

            c.FillAndOutline([new Pt(6, 19), new Pt(22, 18), new Pt(27, 20), new Pt(25, 23), new Pt(7, 23)], coat, coat.Scale(50));
            c.FillRect(9, 21, 12, 2, belly);
            c.Line(10, 23, 8, 25, coat.Scale(70));
            c.Line(20, 23, 22, 25, coat.Scale(70));
            c.Line(4, 20, 6, 20, back);
            c.Set(24, 20, Black);
            if (frame == 2)
            {
                c.FillRect(12, 24, 6, 1, Rgba.Hex(0x6A1D1A));
            }

            return c;
        }

        bool run = pose == "run";
        int rise = run && frame is 1 or 2 ? 1 : 0;
        int crouch = pose == "bite" && frame == 0 ? 1 : 0;
        int lunge = pose == "bite" && frame == 1 ? 3 : 0;

        // Legs: stretched (0, 2) and gathered (1, 3) in the lope, straight otherwise.
        (int Front, int Back)[] spread = run ? [(3, -3), (1, -1), (4, -4), (0, 0)] : [(0, 0), (0, 0), (0, 0), (0, 0)];
        (int front, int back2) = spread[Math.Min(frame, 3)];
        foreach ((int x, int dx) in new[] { (20 + lunge, front), (18 + lunge, front - 1), (11, back2), (9, back2 + 1) })
        {
            c.Line(x, 18 - rise + crouch, x + dx, 24 - rise, coat.Scale(70));
            c.Set(x + dx, 24 - rise, Black);
        }

        // Body with the darker back, the pale belly and the bushy tail (up in the lope, down when standing).
        int y = crouch - rise;
        c.FillAndOutline([new Pt(8, 14 + y), new Pt(21 + lunge, 13 + y), new Pt(23 + lunge, 16 + y), new Pt(21 + lunge, 19 + y), new Pt(9, 19 + y), new Pt(7, 16 + y)],
            coat, coat.Scale(50));
        c.FillRect(10, 13 + y, 10, 2, back);
        c.FillRect(11, 17 + y, 9, 2, belly);
        int tail = run ? -2 : 2;
        c.FillAndOutline([new Pt(8, 15 + y), new Pt(3, 14 + y + tail), new Pt(2, 16 + y + tail), new Pt(7, 18 + y)], back, back.Scale(60));

        // Head: pointed muzzle, ears up (one turned in the idle), the bite opens the jaw.
        int hx = 21 + lunge;
        int hy = 11 + y + (pose == "bite" && frame != 2 ? 2 : 0);
        c.FillAndOutline([new Pt(hx, hy + 2), new Pt(hx + 4, hy), new Pt(hx + 9, hy + 3), new Pt(hx + 8, hy + 5), new Pt(hx + 2, hy + 6)], coat, coat.Scale(50));
        int ear = pose == "idle" && frame == 1 ? 1 : 0;
        c.FillAndOutline([new Pt(hx + 2, hy + 1), new Pt(hx + 3 + ear, hy - 3), new Pt(hx + 5, hy)], back, back.Scale(60));
        c.Set(hx + 5, hy + 2, eye);
        c.Set(hx + 9, hy + 3, Black);
        if (pose == "bite" && frame == 1)
        {
            c.Line(hx + 5, hy + 6, hx + 9, hy + 7, Rgba.Hex(0x3A1414));
            c.Set(hx + 8, hy + 5, Rgba.Hex(0xF2EEE4));
        }

        return c;
    }
}
