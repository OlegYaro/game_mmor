using Game.World;

namespace ArtGen;

/// <summary>
/// The street atlas (VIS-16, «улица живёт»; layout in <see cref="StreetAtlasLayout"/>): children at play, the town dog, sheep and a
/// pig, the two halves of a pen's fence, a resident pushing a barrow and a horse cart. Drawn facing right like
/// <see cref="AnimalArt"/> (the game mirrors them), 32x32 with the feet on (16, 24) unless the layout says otherwise. Only the view:
/// none of them exists in Core, and the atlas is not in <c>data/art/atlas.json</c>.
/// </summary>
public static class StreetArt
{
    /// <summary>Repo-relative path of the atlas.</summary>
    public const string AtlasPath = "src/Game/" + StreetAtlasLayout.ResourcePath;

    private static readonly Rgba Black = new(20, 20, 24);
    private static readonly Rgba Shade = new(20, 22, 26, 70);
    private static readonly Rgba Clear = new(0, 0, 0, 0);
    private static readonly Rgba Skin = Rgba.Hex(0xF0BE90);
    private static readonly Rgba Wood = Rgba.Hex(0x7A5230);

    /// <summary>The atlas, encoded.</summary>
    public static byte[] Png() => PngWriter.Encode(Atlas());

    /// <summary>The atlas image: every cell's frames in a row at the layout's place.</summary>
    public static Canvas Atlas()
    {
        Canvas atlas = new(StreetAtlasLayout.Width, StreetAtlasLayout.Height);
        foreach (StreetCell cell in StreetAtlasLayout.Cells)
        {
            for (int f = 0; f < cell.Frames; f++)
            {
                Canvas frame = Draw(cell.Id, f);
                atlas.Blit(frame, 0, 0, cell.Width, cell.Height, cell.X + (f * cell.Width), cell.Y);
            }
        }

        return atlas;
    }

    /// <summary>Draws frame <paramref name="frame"/> of the cell <paramref name="id"/>.</summary>
    public static Canvas Draw(string id, int frame)
    {
        if (id.StartsWith(StreetAtlasLayout.ChildRun, StringComparison.Ordinal))
        {
            return Child(Variant(id), frame, run: true);
        }

        if (id.StartsWith(StreetAtlasLayout.ChildIdle, StringComparison.Ordinal))
        {
            return Child(Variant(id), frame, run: false);
        }

        if (id.StartsWith(StreetAtlasLayout.Sheep, StringComparison.Ordinal))
        {
            return SheepFrame(Variant(id), frame);
        }

        if (id.StartsWith(StreetAtlasLayout.Barrow, StringComparison.Ordinal))
        {
            return BarrowFrame(Variant(id), frame);
        }

        if (id.StartsWith(StreetAtlasLayout.Cart, StringComparison.Ordinal))
        {
            return CartFrame(Variant(id), frame);
        }

        return id switch
        {
            StreetAtlasLayout.DogTrot => Dog(frame, DogPose.Trot),
            StreetAtlasLayout.DogSit => Dog(frame, DogPose.Sit),
            StreetAtlasLayout.DogBark => Dog(frame, DogPose.Bark),
            StreetAtlasLayout.Pig => PigFrame(frame),
            StreetAtlasLayout.PenBack => Pen(front: false),
            StreetAtlasLayout.PenFront => Pen(front: true),
            _ => throw new ArgumentException("Unknown street cell " + id, nameof(id)),
        };
    }

    private enum DogPose
    {
        Trot,
        Sit,
        Bark,
    }

    private static int Variant(string id) => id[^1] - '0';

    // A child about 12 px tall: running (legs apart and together, arms swinging, a bob) or standing and bouncing with a wave.
    private static Canvas Child(int variant, int frame, bool run)
    {
        Rgba tunic = variant switch
        {
            0 => Rgba.Hex(0xB8483A),
            1 => Rgba.Hex(0x4F74B0),
            _ => Rgba.Hex(0x6E9440),
        };
        Rgba hair = variant switch
        {
            0 => Rgba.Hex(0xD9B460),
            1 => Rgba.Hex(0x5A3820),
            _ => Rgba.Hex(0xA8441C),
        };
        Rgba legs = Rgba.Hex(0x5A4632);
        Canvas c = new(32, 32);
        int lift = run ? (frame % 2 == 1 ? -1 : 0) : (frame == 1 ? -1 : 0);
        c.FillEllipse(12, 23, 8, 2, Shade);

        // Legs: stretched, together, stretched the other way (run); straight, then off the ground in a hop (idle).
        (int back, int front) = run ? frame switch
        {
            0 => (-2, 2),
            2 => (2, -2),
            _ => (0, 1),
        } : (0, 0);
        c.Line(15, 21 + lift, 15 + back, 24 + lift, legs);
        c.Line(17, 21 + lift, 17 + front, 24 + lift, legs);
        c.Set(15 + back, 24 + lift, Black);
        c.Set(17 + front, 24 + lift, Black);

        // Body, head with the hair at the back, an eye to the right.
        c.FillAndOutline([new Pt(14, 17 + lift), new Pt(18, 17 + lift), new Pt(19, 21 + lift), new Pt(13, 21 + lift)], tunic, tunic.Scale(50));
        c.FillAndOutline([new Pt(14, 12 + lift), new Pt(18, 12 + lift), new Pt(18, 16 + lift), new Pt(14, 16 + lift)], Skin, Skin.Scale(55));
        c.FillRect(14, 11 + lift, 5, 2, hair);
        c.FillRect(14, 13 + lift, 1, 2, hair);
        c.Set(17, 14 + lift, Black);

        // Arms: swinging while running, one waving up in the hop.
        if (run)
        {
            int swing = frame switch
            {
                0 => 2,
                2 => -2,
                _ => 0,
            };
            c.Line(16, 18 + lift, 16 + swing, 20 + lift, Skin.Scale(90));
        }
        else if (frame == 1)
        {
            c.Line(18, 17 + lift, 20, 14 + lift, Skin.Scale(90));
        }
        else
        {
            c.Line(18, 18 + lift, 19, 20 + lift, Skin.Scale(90));
        }

        return c;
    }

    // The town dog, brown with a pale chest: trotting (legs in pairs), sitting with the tail wagging, sitting and barking.
    private static Canvas Dog(int frame, DogPose pose)
    {
        Rgba coat = Rgba.Hex(0x9A6A3C);
        Rgba pale = Rgba.Hex(0xE6D2AE);
        Rgba dark = coat.Scale(55);
        Canvas c = new(32, 32);
        c.FillEllipse(8, 23, 16, 3, Shade);
        if (pose == DogPose.Trot)
        {
            int bob = frame % 2 == 1 ? -1 : 0;
            (int a, int b) = frame switch
            {
                0 => (2, -2),
                2 => (-2, 2),
                _ => (0, 0),
            };
            foreach ((int x, int dx) in new[] { (19, a), (17, b), (11, b), (9, a) })
            {
                c.Line(x, 20 + bob, x + dx, 24, coat.Scale(75));
                c.Set(x + dx, 24, Black);
            }

            c.FillAndOutline([new Pt(8, 16 + bob), new Pt(20, 16 + bob), new Pt(21, 20 + bob), new Pt(9, 21 + bob)], coat, dark);
            c.FillRect(17, 18 + bob, 3, 2, pale);
            Head(c, 20, 11 + bob, open: false);
            c.Line(8, 17 + bob, 5, 13 + bob + (frame % 2), coat);
            return c;
        }

        // Sitting: haunches down at the back, front legs straight, chest up.
        c.FillAndOutline([new Pt(9, 18), new Pt(14, 15), new Pt(18, 13), new Pt(20, 17), new Pt(19, 24), new Pt(9, 24)], coat, dark);
        c.FillRect(16, 16, 3, 5, pale);
        c.Line(18, 20, 18, 24, coat.Scale(80));
        c.Line(16, 21, 16, 24, coat.Scale(80));
        c.Set(18, 24, Black);
        c.Set(16, 24, Black);
        bool open = pose == DogPose.Bark && frame == 1;
        Head(c, 18, open ? 7 : 8, open);
        int wag = pose == DogPose.Sit && frame == 1 ? 3 : 0;
        c.Line(9, 22, 5, 21 - wag, coat);
        return c;
    }

    // The dog's head facing right with its top left at (x, y): skull, muzzle, ear, eye, nose; the jaw drops when it barks.
    private static void Head(Canvas c, int x, int y, bool open)
    {
        Rgba coat = Rgba.Hex(0x9A6A3C);
        c.FillAndOutline([new Pt(x, y + 1), new Pt(x + 4, y), new Pt(x + 5, y + 4), new Pt(x + 1, y + 6)], coat, coat.Scale(55));
        c.FillRect(x + 5, y + 2, 3, 2, coat.Shift(16));
        c.Set(x + 8, y + 2, Black);
        c.Set(x + 3, y + 2, Black);
        c.FillRect(x, y - 1, 2, 3, coat.Scale(60));
        if (open)
        {
            c.FillRect(x + 5, y + 4, 3, 1, Rgba.Hex(0xB0323C));
            c.Set(x + 7, y + 5, coat.Shift(16));
        }
    }

    // A sheep grazing (white or black-faced): head up, down to the grass, chewing, a step.
    private static Canvas SheepFrame(int variant, int frame)
    {
        Rgba wool = variant == 0 ? Rgba.Hex(0xEEEAE0) : Rgba.Hex(0xD9D2C4);
        Rgba face = variant == 0 ? Rgba.Hex(0xE2D6C2) : Rgba.Hex(0x2E2A2C);
        Canvas c = new(32, 32);
        int step = frame == 3 ? 1 : 0;
        c.FillEllipse(9, 23, 14, 3, Shade);
        foreach (int x in new[] { 10, 13, 17, 20 })
        {
            int dx = (x is 10 or 17) ? step : 0;
            c.Line(x + dx, 20, x + dx, 24, Rgba.Hex(0x3A3236));
        }

        c.FillEllipse(8, 14, 15, 8, wool.Scale(60));
        c.FillEllipse(9, 15, 13, 6, wool);
        c.FillRect(11, 15, 6, 1, wool.Shift(12));
        bool down = frame is 1 or 2;
        (int hx, int hy) = down ? (21, 19) : (21, 13);
        c.FillAndOutline([new Pt(hx, hy), new Pt(hx + 3, hy), new Pt(hx + 4, hy + 3), new Pt(hx + 1, hy + 4)], face, face.Scale(50));
        c.Set(hx, hy + 1, wool.Scale(80));
        c.Set(hx + 2, hy + 1, variant == 0 ? Black : wool);
        if (frame == 2)
        {
            c.Set(hx + 4, hy + 4, Rgba.Hex(0x5E8A3C));
        }

        return c;
    }

    // The pig rooting: snout up, down in the mud, a step, the curled tail flicking.
    private static Canvas PigFrame(int frame)
    {
        Rgba pink = Rgba.Hex(0xE8A8A0);
        Canvas c = new(32, 32);
        int step = frame == 2 ? 1 : 0;
        c.FillEllipse(8, 23, 16, 3, Shade);
        foreach (int x in new[] { 11, 13, 18, 20 })
        {
            int dx = (x is 11 or 18) ? step : 0;
            c.FillRect(x + dx, 21, 1, 3, pink.Scale(70));
            c.Set(x + dx, 24, Black);
        }

        c.FillEllipse(9, 15, 14, 8, pink.Scale(60));
        c.FillEllipse(10, 16, 12, 6, pink);
        c.FillRect(12, 16, 6, 1, pink.Shift(18));
        int down = frame is 1 or 3 ? 2 : 0;
        c.FillAndOutline([new Pt(21, 15 + down), new Pt(24, 16 + down), new Pt(25, 20 + down), new Pt(21, 21 + down)], pink, pink.Scale(50));
        c.FillRect(25, 18 + down, 2, 2, pink.Scale(80));
        c.Set(26, 19 + down, Black);
        c.Set(23, 17 + down, Black);
        c.Set(22, 14 + down, pink.Scale(70));
        int curl = frame == 3 ? 1 : 0;
        c.Set(9, 17 - curl, pink.Scale(70));
        c.Set(8, 16 - curl, pink.Scale(70));
        c.Set(8, 15 - curl, pink.Scale(70));
        return c;
    }

    // Half of a pen's fence round a 2x2-tile diamond centred at the layout's pen centre: trampled earth and the back edges (back),
    // or the front edges with a gate on the left (front). The two halves sort apart, so the animals stand between them.
    private static Canvas Pen(bool front)
    {
        Canvas c = new(StreetAtlasLayout.PenWidth, StreetAtlasLayout.PenHeight);
        int cx = StreetAtlasLayout.PenCentreX, cy = StreetAtlasLayout.PenCentreY;
        Pt top = new(cx, cy - 16), right = new(cx + 32, cy), bottom = new(cx, cy + 16), left = new(cx - 32, cy);
        if (!front)
        {
            c.FillPolygon([new Pt(cx, cy - 14), new Pt(cx + 28, cy), new Pt(cx, cy + 14), new Pt(cx - 28, cy)], new Rgba(122, 94, 60, 120));
            foreach ((int dx, int dy) in new[] { (-10, -2), (6, 3), (14, -1), (-4, 6), (-18, 1), (2, -7) })
            {
                c.Set(cx + dx, cy + dy, Rgba.Hex(0xD2B060));
                c.Set(cx + dx + 1, cy + dy, Rgba.Hex(0xB8963E));
            }

            // A trough at the back.
            c.FillAndOutline([new Pt(cx - 6, cy - 8), new Pt(cx + 4, cy - 8), new Pt(cx + 4, cy - 5), new Pt(cx - 6, cy - 5)], Wood, Wood.Scale(45));
            c.FillRect(cx - 5, cy - 8, 8, 1, Rgba.Hex(0x7AA8C8));
            Fence(c, left, top, gate: false);
            Fence(c, top, right, gate: false);
        }
        else
        {
            Fence(c, left, bottom, gate: true);
            Fence(c, bottom, right, gate: false);
        }

        return c;
    }

    // A fence from ground point a to b: two rails and a post every 8 px across; a gate of pale boards in the middle when asked.
    private static void Fence(Canvas c, Pt a, Pt b, bool gate)
    {
        Rgba rail = Rgba.Hex(0x9A6E42);
        Rgba post = Rgba.Hex(0x6A4428);
        Rgba board = Rgba.Hex(0xC49A62);
        int dx = b.X - a.X, dy = b.Y - a.Y;
        c.Line(a.X, a.Y - 3, b.X, b.Y - 3, rail);
        c.Line(a.X, a.Y - 6, b.X, b.Y - 6, rail);
        int posts = Math.Abs(dx) / 8;
        for (int i = 0; i <= posts; i++)
        {
            int x = a.X + (dx * i / posts);
            int y = a.Y + (dy * i / posts);
            c.FillRect(x - (i == posts ? 1 : 0), y - 8, 2, 9, post);
            c.Set(x - (i == posts ? 1 : 0), y - 8, post.Shift(30));
        }

        if (gate)
        {
            int x0 = a.X + (dx * 3 / 8), y0 = a.Y + (dy * 3 / 8);
            int x1 = a.X + (dx * 5 / 8), y1 = a.Y + (dy * 5 / 8);
            for (int k = 0; k <= 7; k++)
            {
                c.Line(x0, y0 - k, x1, y1 - k, k is 0 or 7 ? board.Scale(70) : board);
            }

            c.Line(x0, y0 - 1, x1, y1 - 6, board.Scale(75));
        }
    }

    // A resident pushing a barrow to the right: the walker on the left, the tray with its load, the wheel in front turning.
    private static Canvas BarrowFrame(int variant, int frame)
    {
        Rgba tunic = Rgba.Hex(0x7C6040);
        Rgba legs = Rgba.Hex(0x4A3A2A);
        Canvas c = new(48, 32);
        c.FillEllipse(8, 24, 30, 4, Shade);
        int bob = frame % 2 == 1 ? -1 : 0;

        // Walker: legs, body leaning on the handles, head with a cap.
        (int back, int front) = frame switch
        {
            0 => (-2, 2),
            2 => (2, -2),
            _ => (0, 1),
        };
        c.Line(12, 20 + bob, 12 + back, 26, legs);
        c.Line(14, 20 + bob, 14 + front, 26, legs);
        c.Set(12 + back, 26, Black);
        c.Set(14 + front, 26, Black);
        c.FillAndOutline([new Pt(11, 13 + bob), new Pt(16, 13 + bob), new Pt(17, 20 + bob), new Pt(11, 20 + bob)], tunic, tunic.Scale(50));
        c.FillAndOutline([new Pt(12, 8 + bob), new Pt(16, 8 + bob), new Pt(16, 12 + bob), new Pt(12, 12 + bob)], Skin, Skin.Scale(55));
        c.FillRect(11, 7 + bob, 6, 2, Rgba.Hex(0x5A3A22));
        c.Set(15, 10 + bob, Black);
        c.Line(16, 15 + bob, 20, 18, Skin.Scale(90));

        // Handles, tray, stand, load.
        c.Line(18, 18, 22, 19, Wood.Scale(70));
        c.FillAndOutline([new Pt(21, 16), new Pt(36, 15), new Pt(34, 21), new Pt(23, 21)], Wood, Wood.Scale(45));
        c.Line(24, 21, 24, 25, Wood.Scale(70));
        if (variant == 0)
        {
            foreach ((int x, int y) in new[] { (23, 13), (27, 13), (31, 13), (25, 11), (29, 11) })
            {
                c.FillAndOutline([new Pt(x, y), new Pt(x + 4, y), new Pt(x + 4, y + 2), new Pt(x, y + 2)], Rgba.Hex(0x8D5E33), Rgba.Hex(0x4A2C16));
                c.Set(x + 4, y + 1, Rgba.Hex(0xD8B47A));
            }
        }
        else
        {
            foreach ((int x, int y) in new[] { (23, 10), (29, 11) })
            {
                c.FillEllipse(x, y, 6, 6, Rgba.Hex(0x93856A));
                c.FillEllipse(x + 1, y + 1, 4, 4, Rgba.Hex(0xC4B694));
                c.Set(x + 3, y, Rgba.Hex(0x5A4A30));
            }
        }

        Disc(c, new Pt(35, 23), 3, Wood.Scale(60), Black);
        if (frame % 2 == 0)
        {
            c.Line(35, 21, 35, 25, Wood.Shift(24));
        }
        else
        {
            c.Line(33, 23, 37, 23, Wood.Shift(24));
        }

        return c;
    }

    // A horse cart heading right: an open box with hay or barrels, a driver on the front, a bay horse walking in the shafts.
    private static Canvas CartFrame(int variant, int frame)
    {
        Rgba horse = Rgba.Hex(0x7A4A2A);
        Rgba mane = Rgba.Hex(0x2E1E14);
        Canvas c = new(64, 48);
        c.FillEllipse(6, 37, 54, 6, Shade);

        // Load first (it sits in the box), then the box over its bottom.
        if (variant == 0)
        {
            c.FillAndOutline([new Pt(8, 26), new Pt(10, 17), new Pt(16, 13), new Pt(26, 13), new Pt(33, 17), new Pt(35, 26)], Rgba.Hex(0xE6C66C), Rgba.Hex(0x8A6A24));
            foreach ((int x, int y) in new[] { (14, 16), (20, 15), (27, 18), (17, 21), (24, 22), (30, 23) })
            {
                c.Line(x, y, x + 3, y - 1, Rgba.Hex(0xC9A448));
            }
        }
        else
        {
            foreach (int x in new[] { 9, 18, 27 })
            {
                c.FillAndOutline([new Pt(x, 15), new Pt(x + 7, 15), new Pt(x + 8, 20), new Pt(x + 7, 26), new Pt(x, 26), new Pt(x - 1, 20)], Rgba.Hex(0x97622F), Rgba.Hex(0x3A2410));
                c.Line(x, 18, x + 7, 18, Rgba.Hex(0x636E82));
                c.Line(x, 23, x + 7, 23, Rgba.Hex(0x636E82));
            }
        }

        c.FillAndOutline([new Pt(6, 25), new Pt(37, 25), new Pt(36, 33), new Pt(7, 33)], Wood, Wood.Scale(45));
        c.FillRect(8, 28, 27, 1, Wood.Scale(75));

        // Driver on the front board.
        Rgba coat = Rgba.Hex(0x6E5A3C);
        c.FillAndOutline([new Pt(34, 18), new Pt(39, 18), new Pt(39, 25), new Pt(34, 25)], coat, coat.Scale(45));
        c.FillAndOutline([new Pt(35, 12), new Pt(39, 12), new Pt(39, 17), new Pt(35, 17)], Skin, Skin.Scale(55));
        c.FillRect(34, 11, 6, 2, Rgba.Hex(0xC9A448));
        c.Set(38, 14, Black);
        c.Line(39, 20, 47, 23, Rgba.Hex(0x3A2A18));

        // The wheel turns.
        Disc(c, new Pt(21, 35), 6, Wood.Scale(60), Black);
        Disc(c, new Pt(21, 35), 4, Clear, Wood.Scale(80));
        if (frame % 2 == 0)
        {
            c.Line(21, 30, 21, 40, Wood.Shift(20));
            c.Line(16, 35, 26, 35, Wood.Shift(20));
        }
        else
        {
            c.Line(17, 31, 25, 39, Wood.Shift(20));
            c.Line(25, 31, 17, 39, Wood.Shift(20));
        }

        // Shafts, then the horse: legs walking in pairs, body, neck and head with the mane, tail.
        c.Line(36, 30, 47, 28, Wood.Scale(70));
        int bob = frame % 2 == 1 ? -1 : 0;
        (int a, int b) = frame switch
        {
            0 => (2, -2),
            2 => (-2, 2),
            _ => (0, 0),
        };
        foreach ((int x, int dx) in new[] { (56, a), (54, b), (46, b), (44, a) })
        {
            c.Line(x, 31 + bob, x + dx, 39, horse.Scale(70));
            c.Set(x + dx, 39, Black);
        }

        c.FillAndOutline([new Pt(43, 24 + bob), new Pt(57, 23 + bob), new Pt(59, 27 + bob), new Pt(57, 32 + bob), new Pt(44, 32 + bob), new Pt(42, 28 + bob)], horse, horse.Scale(45));
        c.FillAndOutline([new Pt(55, 23 + bob), new Pt(58, 16 + bob), new Pt(61, 16 + bob), new Pt(59, 25 + bob)], horse, horse.Scale(45));
        c.FillAndOutline([new Pt(58, 14 + bob), new Pt(62, 15 + bob), new Pt(63, 19 + bob), new Pt(60, 19 + bob)], horse.Shift(10), horse.Scale(45));
        c.Line(56, 23 + bob, 58, 15 + bob, mane);
        c.Set(61, 16 + bob, Black);
        c.Set(59, 13 + bob, horse.Scale(60));
        c.Line(42, 25 + bob, 40, 31 + bob - (frame == 3 ? 1 : 0), mane);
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
                if (d <= r * r && (fill.A != 0 || d >= (r - 1) * (r - 1)))
                {
                    c.Set(centre.X + x, centre.Y + y, d >= (r - 1) * (r - 1) ? rim : fill);
                }
            }
        }
    }
}
