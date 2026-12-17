namespace Game.Ui.Scenes;

/// <summary>
/// The shared kit of the card scenes (UI v2 wave 4, port of <c>shared/scenes.js</c>): the builders of scene nodes (a layer of
/// pixels, a group with a motion, a cycle of frames, a move, a gradient fill) and the pieces every scene reuses — the interior
/// (<see cref="Room"/>), the outdoors (<see cref="Outdoor"/>), a villager (<see cref="Person"/>), trees, flags, birds, clouds, a
/// cottage and masonry. The numbers are the mockups' art pixels (a scene is 110 × 55, shown ×4).
/// </summary>
public static partial class SceneArt
{
    /// <summary>The width of a scene in art pixels.</summary>
    public const int Width = 110;

    /// <summary>The height of a scene in art pixels.</summary>
    public const int Height = 55;

    private static readonly string[] Smith =
    [
        "....KKKKK.....",
        "...KhhhhhKK...",
        "..KhhhhhhhhK..",
        "..KsshhhhhhK..",
        ".KssKsShhhhK..",
        "KsssssSShhK...",
        ".KhhssSShK....",
        "..KhhhhKK.....",
        "..KaaKccccK...",
        ".KaaaaacccCK..",
        ".KaaaaaaccCK..",
        ".KaaaaaaccCK..",
        ".KaaaaaaacCK..",
        ".KWWWWWWWWWK..",
        ".KaaaaaaaACK..",
        ".KaaaaaaaAIK..",
        ".KaaaaaaaAIK..",
        ".KaaaaaaaAIK..",
        ".KAAAAAAAKIK..",
        "..KIIK.KIIK...",
        "..KIIK.KIIK...",
        "..KIIK.KIIK...",
        ".KWWWK.KWWWK..",
        "KWWWWK.KWWWWK.",
    ];

    private static readonly string[][] Flame =
    [
        ["..g..", "..g..", ".ggg.", ".gxg.", "ggxgg", "gexeg", "eeeee"],
        [".g...", ".gg..", ".ggg.", "ggxg.", "gxxgg", "gexeg", "eeeee"],
        ["...g.", "..gg.", ".ggg.", ".gxgg", "ggxgg", "gexeg", "eeeee"],
    ];

    private static readonly string[] Cat =
    [
        ".K.K.........",
        "KyKyK..KKKK..",
        "KyyyKKKyyyyK.",
        "KyKyyyyyYyyyK",
        "KyyyyyyyyYyyK",
        ".KKKKKKKKKKK.",
    ];

    private static readonly string[] ZBig = ["xxxx", "..x.", ".x..", "xxxx"];
    private static readonly string[] ZSmall = ["xxx", "..x", ".x.", "xxx"];

    /// <summary>The mockups' hash (lowbias-like, 32 bits): the same numbers as in the browser.</summary>
    public static uint Hash(int value)
    {
        uint n = (uint)value;
        n = (n ^ 61) ^ (n >> 16);
        n += n << 3;
        n ^= n >> 4;
        n *= 0x27d4eb2d;
        n ^= n >> 15;
        return n;
    }

    // JavaScript's Math.round (halves up).
    private static int Round(double v) => (int)Math.Floor(v + 0.5);

    private static int H(int value, int mod) => (int)(Hash(value) % (uint)mod);

    private static Px P() => new();

    private static SceneNode L(Px pixels) => new PixelNode(pixels);

    private static GroupNode G(params SceneNode[] nodes)
    {
        var group = new GroupNode();
        group.Children.AddRange(nodes);
        return group;
    }

    private static GroupNode Op(double opacity, params SceneNode[] nodes)
    {
        var group = new GroupNode { Opacity = (float)opacity };
        group.Children.AddRange(nodes);
        return group;
    }

    private static GroupNode An(string motion, double seconds, double delay, params SceneNode[] nodes)
    {
        var group = new GroupNode { Motion = SceneMotion.Named[motion], Seconds = seconds, Delay = delay };
        group.Children.AddRange(nodes);
        return group;
    }

    private static GroupNode Cycle(SceneNode[] frames, double seconds, double delay = 0)
    {
        var group = new GroupNode { CycleSeconds = seconds, CycleDelay = delay };
        group.Children.AddRange(frames);
        return group;
    }

    private static GroupNode At(int x, int y, SceneNode node, bool flip = false)
    {
        var group = new GroupNode { X = x, Y = y, FlipX = flip };
        group.Children.Add(node);
        return group;
    }

    private static SceneNode Dot(char c, int x = 0, int y = 0, int w = 1, int h = 1) => L(P().Rect(x, y, w, h, c));

    private static SceneNode Fill(Paint paint, double x, double y, double w, double h) =>
        new FillNode(paint, [[x, y], [x + w, y], [x + w, y + h], [x, y + h]]);

    private static Stop St(double at, string color, double alpha) => new(at, color, alpha);

    private static SceneNode Glyph(string[] rows) => L(P().Spr(rows, 0, 0).Outline());

    // The vignette: transparent in the middle, the outline colour at the edges (objectBoundingBox cx .5, cy .46, r .72).
    private static SceneNode Vignette(double from, double alpha) =>
        Fill(Paint.Ellipse(Width * .5, Height * .46, 1, Width * .72, Height * .72, St(0, "line", 0), St(from, "line", 0), St(1, "line", alpha)), 0, 0, Width, Height);

    // Brick or stone masonry: mortar, courses offset by half a brick, lit top edges.
    private static Px Masonry(Px p, int x, int y, int w, int h, int course = 4, int seed = 1, int brick = 7, string body = "tttj", char top = 'u', char mortar = 'T')
    {
        p.Rect(x, y, w, h, mortar);
        int row = 0;
        for (int yy = y; yy < y + h; row++, yy += course)
        {
            int xx = x - (row % 2 == 1 ? (brick / 2) + 1 : 0);
            int i = 0;
            int bh = Math.Min(course - 1, y + h - yy);
            while (xx < x + w)
            {
                int bw = brick + H((seed * 977) + (row * 31) + (i * 7), 3) - 1;
                int x0 = Math.Max(xx, x);
                int x1 = Math.Min(xx + bw - 1, x + w);
                if (x1 > x0 && bh > 0)
                {
                    char b = body[H((seed * 131) + (row * 13) + (i * 17), body.Length)];
                    p.Rect(x0, yy, x1 - x0, bh, b);
                    if (top != '\0' && b != 'j')
                    {
                        p.Rect(x0, yy, x1 - x0, 1, top);
                    }
                }

                xx += bw;
                i++;
            }
        }

        return p;
    }

    // A thick limb: shoulder to elbow in the sleeve, elbow to hand in skin, a 2 px brush.
    private static Px Limb(Px p, int[] shoulder, int[] elbow, int[] hand, char sleeve, char skin)
    {
        p.Line(shoulder[0], shoulder[1], elbow[0], elbow[1], sleeve, 2);
        p.Line(elbow[0], elbow[1], hand[0], hand[1], skin, 2);
        return p;
    }

    /// <summary>The options of a small villager (<see cref="Person"/>).</summary>
    private sealed record Folk(
        string Pose = "stand",
        bool Flip = false,
        char Cloth = 'c',
        char ClothDark = 'C',
        char Hair = 'h',
        char Legs = 'I',
        bool Helmet = false,
        char Hat = '\0',
        bool Beard = false,
        char Apron = '\0',
        Action<Px>? Arm = null);

    // A villager of 6 × 11 art pixels (and its outline), the head's top left at (x, y), facing right unless flipped.
    private static Px Person(int x, int y, Folk o)
    {
        Px p = P();
        char c = o.Cloth;
        char cd = o.ClothDark;
        char h = o.Hair;
        char legs = o.Legs;
        p.Rect(1, 0, 4, 4, 's').Rect(1, 0, 4, 1, h).Rect(1, 1, 1, 2, h).Set(4, 2, 'K').Set(5, 2, 's');
        if (o.Helmet)
        {
            p.Rect(1, -1, 4, 2, 'i').Rect(1, -1, 4, 1, 'l').Rect(0, 1, 6, 1, 'i');
        }

        if (o.Hat != '\0')
        {
            p.Rect(0, 0, 6, 1, o.Hat).Rect(1, -1, 4, 1, o.Hat);
        }

        if (o.Beard)
        {
            p.Rect(3, 3, 2, 1, h);
        }

        p.Rect(1, 4, 4, 4, c).Rect(1, 4, 1, 4, cd);
        if (o.Apron != '\0')
        {
            p.Rect(3, 5, 2, 3, o.Apron);
        }

        switch (o.Pose)
        {
            case "walk1":
                p.Set(1, 8, legs).Set(1, 9, legs).Set(0, 10, legs).Set(4, 8, legs).Set(4, 9, legs).Set(5, 10, legs).Set(2, 8, legs).Set(3, 8, legs);
                break;
            case "walk2":
                p.Rect(2, 8, 2, 3, legs);
                break;
            case "sit":
                p.Rect(1, 8, 5, 1, legs).Rect(5, 9, 1, 2, legs).Rect(4, 8, 1, 1, legs);
                break;
            default:
                p.Rect(1, 8, 1, 3, legs).Rect(4, 8, 1, 3, legs).Rect(2, 8, 2, 1, legs);
                break;
        }

        if (o.Arm is not null)
        {
            o.Arm(p);
        }
        else
        {
            p.Rect(3, 5, 1, 2, cd).Set(3, 7, 's');
        }

        p.Outline();
        return p.Move(x, y, o.Flip ? 6 : 0);
    }

    // Walks 20 px right, turns, walks back; `frame(pose, back)` draws one frame.
    private static SceneNode Pace(int x, int y, double seconds, Func<string, bool, SceneNode> frame)
    {
        GroupNode right = Cycle([frame("walk1", false), frame("walk2", false)], .5);
        GroupNode left = Cycle([frame("walk1", true), frame("walk2", true)], .5);
        return At(x, y, An("walkback", seconds, 0, Cycle([right, left], seconds)));
    }

    private static Px Tree(Px p, int x, int baseY, int r)
    {
        p.Rect(x - 1, baseY - r - 2, 2, r + 2, 'W');
        p.Disc(x, baseY - r - 3, r, 'n');
        p.Disc(x - 1, baseY - r - 4, r - 2, 'L');
        p.Disc(x + 1, baseY - r - 1, r - 2, 'n');
        for (int i = 0; i < r * 3; i++)
        {
            double a = H((x * 31) + (i * 7), 360) * Math.PI / 180;
            double d = H(x + (i * 13), 100) / 100.0 * (r - 1);
            p.Set(Round(x + (Math.Cos(a) * d)), Round(baseY - r - 3 + (Math.Sin(a) * d)), i % 3 != 0 ? 'N' : 'L');
        }

        return p;
    }

    // Waving flag frames from a sine of the column.
    private static SceneNode[] FlagFrames(int x, int y, int w, int h, int n, char main, char shade)
    {
        var frames = new SceneNode[n];
        for (int f = 0; f < n; f++)
        {
            Px p = P();
            for (int i = 0; i < w; i++)
            {
                int dy = Round(Math.Sin((i * .9) - (f * 2 * Math.PI / n)) * ((double)i / w) * 1.6);
                p.Rect(x + i, y + dy, 1, h, main).Set(x + i, y + dy + h - 1, shade);
            }

            frames[f] = L(p.Outline());
        }

        return frames;
    }

    private static SceneNode Birds(params double[][] list)
    {
        var group = new GroupNode();
        foreach (double[] bird in list)
        {
            SceneNode up = L(P().Spr(["K.K", ".K."], 0, 0));
            SceneNode down = L(P().Spr(["...", "KKK"], 0, 0));
            group.Children.Add(At((int)bird[0], (int)bird[1], An("fly", bird[2], bird[3], Cycle([up, down], .5, bird[3]))));
        }

        return group;
    }

    private static SceneNode Cloud(int x, int y, int w)
    {
        Px p = P().Rect(x + 2, y, w - 4, 1, 'x').Rect(x, y + 1, w, 2, 'x').Rect(x + 1, y + 3, w - 2, 1, 'b');
        p.Rect(x + 3, y - 1, Math.Max(2, w - 8), 1, 'x');
        return L(p);
    }

    /// <summary>The parts of an outdoor scene: the sky and hills, the ground, the vignette and the night's tint.</summary>
    private sealed record OutdoorParts(SceneNode Back, SceneNode Ground, SceneNode Vig, SceneNode? Tint);

    // Sky, two layers of hills and the ground of an outdoor scene.
    private static OutdoorParts Outdoor(int ground = 44, bool night = false, bool dirt = false, int[][]? clouds = null)
    {
        GroupNode back = G();
        Paint sky = night
            ? Paint.Line(0, 0, 0, ground, St(0, "line", 1), St(1, "night", 1))
            : Paint.Line(0, 0, 0, ground, St(0, "skyt", 1), St(1, "skyb", 1));
        back.Children.Add(Fill(sky, 0, 0, Width, ground + 1));
        if (night)
        {
            back.Children.Add(L(P().Disc(92, 9, 3.5, 'x').Disc(94, 8, 3, 'z')));
            int[][] stars = [[8, 6], [21, 3], [33, 9], [47, 4], [60, 7], [72, 3], [81, 12], [103, 5], [15, 13], [54, 13]];
            for (int i = 0; i < stars.Length; i++)
            {
                back.Children.Add(An("twinkle", 1.8 + (i % 4 * .5), -i * .37, Dot('x', stars[i][0], stars[i][1])));
            }
        }
        else
        {
            back.Children.Add(Fill(Paint.Round(16, 9, 22, St(0, "glow", .55), St(1, "glow", 0)), 0, 0, 40, 30));
            back.Children.Add(L(P().Disc(16, 9, 3.5, 'g').Disc(15, 8, 2, 'x')));
            foreach (int[] c in clouds ?? [[30, 6, 12, 0], [70, 3, 9, -3]])
            {
                back.Children.Add(An("drift", 8, c[3], Cloud(c[0], c[1], c[2])));
            }
        }

        Px far = P();
        Px near = P();
        for (int x = 0; x < Width; x++)
        {
            int h1 = Round(ground - 9 + (3 * Math.Sin((x / 11.0) + 1)) + (2 * Math.Sin(x / 5.0)));
            int h2 = Round(ground - 4 + (2 * Math.Sin((x / 8.0) + 3)) + Math.Sin(x / 3.0));
            far.Rect(x, h1, 1, ground - h1, 'n');
            near.Rect(x, h2, 1, ground - h2, 'N');
        }

        back.Children.Add(Op(night ? .35 : .45, L(far)));
        back.Children.Add(L(near));
        Px gr = P().Rect(0, ground, Width, Height - ground, dirt ? 'f' : 'n').Rect(0, ground, Width, 1, dirt ? 'H' : 'L');
        for (int i = 0; i < 70; i++)
        {
            int gx = H((i * 17) + 3, Width);
            int gy = ground + 2 + H((i * 29) + 5, Height - ground - 2);
            gr.Set(gx, gy, dirt ? (i % 3 != 0 ? 'F' : 'H') : (i % 3 != 0 ? 'N' : 'L'));
            if (!dirt && i % 2 == 1)
            {
                gr.Set(gx, gy - 1, 'N');
            }
        }

        SceneNode? tint = night ? Op(.5, Dot('z', 0, 0, Width, Height)) : null;
        return new OutdoorParts(back, L(gr), Vignette(.6, night ? .7 : .45), tint);
    }

    /// <summary>The parts of an interior: the wall with its brick pattern, the plank floor and the vignette.</summary>
    private sealed record RoomParts(SceneNode Wall, SceneNode Floor, SceneNode Vig);

    private static RoomParts Room()
    {
        Px brick = P();
        for (int ty = 0; ty < 46; ty += 8)
        {
            for (int tx = 0; tx < Width; tx += 12)
            {
                brick.Rect(tx, ty + 3, 12, 1, 'K').Rect(tx, ty + 7, 12, 1, 'K').Rect(tx, ty, 1, 3, 'K').Rect(tx + 6, ty + 4, 1, 3, 'K');
            }
        }

        // The pattern is cut to the wall's 46 rows.
        Px cut = P();
        foreach ((int x, int y, char c) in brick.Pixels)
        {
            if (y < 46 && x < Width)
            {
                cut.Set(x, y, c);
            }
        }

        SceneNode wall = G(Fill(Paint.Line(0, 0, 0, 46, St(0, "bgt", 1), St(1, "bgb", 1)), 0, 0, Width, 46), Op(.22, L(cut)));
        Px fl = P();
        fl.Rect(0, 46, Width, 9, 'f').Rect(0, 46, Width, 1, 'F');
        int[] rows = [49, 52];
        for (int r = 0; r < rows.Length; r++)
        {
            fl.Rect(0, rows[r], Width, 1, 'F');
            for (int x = r == 1 ? 7 : 0; x < Width; x += 15)
            {
                fl.Rect(x, rows[r] - 2, 1, 2, 'F');
            }
        }

        for (int x = 4; x < Width; x += 15)
        {
            fl.Rect(x, 53, 1, 2, 'F');
        }

        return new RoomParts(wall, L(fl), Vignette(.55, .72));
    }

    private static Px Beams()
    {
        Px st = P();
        st.Rect(0, 0, Width, 2, 'W').Rect(0, 2, Width, 1, 'w');
        foreach (int x in new[] { 24, 56, 86 })
        {
            st.Rect(x, 0, 3, 2, 'v');
        }

        st.Rect(106, 3, 4, 43, 'W').Rect(106, 3, 1, 43, 'w');
        return st;
    }

    // A timber-framed cottage; windows at the given cells, lit at night.
    private static Px Cottage(Px p, int x, int y, int w, int h, int roof = 0, int door = 0, int[][]? windows = null, bool lit = false)
    {
        int rh = roof > 0 ? roof : Round(w * .42);
        p.Rect(x, y, w, h, 'b');
        p.Rect(x, y, w, 1, 'W').Rect(x, y + h - 1, w, 1, 'W').Rect(x, y, 1, h, 'W').Rect(x + w - 1, y, 1, h, 'W');
        p.Rect(x, y + (h / 2), w, 1, 'W');
        for (int bx = x + 6; bx < x + w - 3; bx += 7)
        {
            p.Rect(bx, y, 1, h, 'W');
        }

        p.Poly([[x - 3, y + 1], [x + w + 3, y + 1], [x + (w / 2.0) + 1.5, y - rh], [x + (w / 2.0) - 1.5, y - rh]], 'r');
        for (int ry = y - rh + 2; ry < y; ry += 2)
        {
            for (int rx = x - 3; rx < x + w + 3; rx++)
            {
                if (p.Get(rx, ry) == 'r' && (rx + ry) % 4 != 0)
                {
                    p.Set(rx, ry, 'R');
                }
            }
        }

        p.Rect(x - 3, y, w + 6, 1, 'W');
        if (door > 0)
        {
            p.Rect(door, y + h - 8, 5, 8, 'W').Rect(door + 1, y + h - 7, 3, 7, 'w').Set(door + 3, y + h - 4, 'y');
        }

        foreach (int[] wx in windows ?? [])
        {
            p.Rect(wx[0], wx[1], 5, 4, 'W').Rect(wx[0] + 1, wx[1] + 1, 3, 2, lit ? 'g' : 'z').Set(wx[0] + 2, wx[1] + 1, 'W').Set(wx[0] + 2, wx[1] + 2, 'W');
            p.Rect(wx[0] - 1, wx[1] + 4, 7, 1, 'v');
        }

        return p;
    }
}
