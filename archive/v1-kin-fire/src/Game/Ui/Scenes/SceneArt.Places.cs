namespace Game.Ui.Scenes;

/// <summary>
/// The other scenes of the building cards (port of <c>shared/scenes.js</c>): the mill, the sawmill, the field, the house, the
/// barracks, the town hall, the bakery and a building site; and <see cref="Build"/>, which picks one by its id.
/// </summary>
public static partial class SceneArt
{
    /// <summary>The scene ids and their states, the first state the default.</summary>
    public static IReadOnlyDictionary<string, string[]> States { get; } = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["forge"] = ["sword", "bow", "sleep"],
        ["mill"] = ["work", "idle"],
        ["sawmill"] = ["work", "idle"],
        ["field"] = ["work", "idle"],
        ["house"] = ["day", "night"],
        ["barracks"] = ["drill", "idle"],
        ["hall"] = ["idle"],
        ["construct"] = ["progress"],
        ["bakery"] = ["work", "idle"],
    };

    /// <summary>
    /// The scene <paramref name="id"/> in <paramref name="state"/> (an unknown state: the scene's first), a building site at
    /// <paramref name="progress"/> percent; an unknown id gives the town hall.
    /// </summary>
    public static GroupNode Build(string id, string state, int progress = 60)
    {
        string[] states = States.TryGetValue(id, out string[]? known) ? known : States["hall"];
        string st = states.Contains(state) ? state : states[0];
        return id switch
        {
            "forge" => Forge(st),
            "mill" => Mill(st),
            "sawmill" => Sawmill(st),
            "field" => Field(st),
            "house" => House(st),
            "barracks" => Barracks(st),
            "construct" => Construct(Math.Clamp(progress, 0, 100)),
            "bakery" => Bakery(st),
            _ => Hall(),
        };
    }

    private static GroupNode Mill(string state)
    {
        bool work = state != "idle";
        OutdoorParts o = Outdoor(ground: 42);
        GroupNode s = G(o.Back);
        s.Children.Add(L(P().Add(Tree(P(), 8, 42, 5)).Add(Tree(P(), 100, 42, 6)).Outline('K', noBottom: true)));
        s.Children.Add(o.Ground);

        // The tower: tapered stone, a wooden cap.
        Px t = P();
        Px tower = P().Poly([[58, 46], [78, 46], [75, 18], [61, 18]], 'b');
        foreach ((int x, int y, char _) in tower.Pixels)
        {
            t.Set(x, y, H((x * 7) + (y * 131), 9) == 0 ? 'u' : x > 72 ? 'j' : 't');
        }

        for (int y = 22; y < 46; y += 5)
        {
            for (int x = 58; x < 79; x++)
            {
                if (t.Has(x, y))
                {
                    t.Set(x, y, 'T');
                }
            }
        }

        t.Rect(64, 37, 7, 9, 'W').Rect(65, 38, 5, 8, 'K').Rect(64, 36, 7, 1, 'u');
        t.Rect(70, 27, 3, 4, 'K').Rect(70, 27, 3, 1, 'u');
        t.Poly([[58, 19], [78, 19], [72, 10], [64, 10]], 'r');
        for (int ry = 12; ry < 19; ry += 2)
        {
            for (int x = 58; x < 79; x++)
            {
                if (t.Get(x, ry) == 'r' && (x + ry) % 4 != 0)
                {
                    t.Set(x, ry, 'R');
                }
            }
        }

        t.Rect(57, 18, 23, 1, 'W');
        s.Children.Add(L(t.Outline('K', noBottom: true)));

        // Sacks by the door and a cart.
        Px sacks = P().Spr([".bb.", "bbbb", "bbbb", "bbbb"], 79, 42).Spr([".bb.", "bbbb", "bbbb"], 82, 43).Set(80, 42, 'W').Set(83, 43, 'W');
        s.Children.Add(L(sacks.Outline('K', noBottom: true)));
        Px cart = P().Rect(88, 40, 16, 3, 'w').Rect(88, 40, 16, 1, 'v').Rect(103, 38, 1, 3, 'W').Line(87, 41, 83, 41, 'W');
        cart.Spr([".bb..bb.", "bbbbbbbb"], 90, 38).Disc(92, 45, 2.5, 'W').Disc(100, 45, 2.5, 'W').Set(92, 45, 'v').Set(100, 45, 'v');
        s.Children.Add(L(cart.Outline()));

        // The sails: four frames over a quarter turn.
        SceneNode[] frames = [.. Enumerable.Range(0, 4).Select(k => Sail((Math.PI / 4) + (k * Math.PI / 8)))];
        s.Children.Add(work ? Cycle(frames, 1.2) : frames[0]);
        if (work)
        {
            // The miller carries a sack from the door to the cart and comes back empty-handed.
            s.Children.Add(Pace(70, 34, 4.8, (pose, back) => L(Person(0, 0, new Folk(pose, back, 'b', 'u', 'h', Arm: back ? null : p =>
                p.Spr([".bb.", "bbbb", "bbbb"], 0, 1).Set(1, 1, 'W').Rect(3, 5, 2, 1, 's'))))));
            double[][] dust = [[66, 38, 0], [68, 39, -.8], [67, 37, -1.6]];
            foreach (double[] d in dust)
            {
                s.Children.Add(At((int)d[0], (int)d[1], An("steam", 2.4, d[2], Dot('b'))));
            }
        }
        else
        {
            s.Children.Add(L(Person(84, 33, new Folk("sit", false, 'b', 'u', 'h', Arm: p => p.Rect(4, 5, 2, 1, 's').Set(6, 4, 'W').Set(6, 3, 'm')))));
            s.Children.Add(At(91, 35, An("rise", 2.4, 0, Dot('m'))));
            s.Children.Add(At(91, 35, An("rise", 2.4, -1.2, Dot('m'))));
        }

        // Wheat in the foreground, swaying.
        s.Children.Add(Cycle([Wheat(0), Wheat(1)], 1.6));
        s.Children.Add(Birds([18, 12, 8, 0], [26, 16, 8, -3]));
        s.Children.Add(o.Vig);
        return s;

        static SceneNode Wheat(int phase)
        {
            Px p = P();
            for (int x = 1; x < 50; x += 2)
            {
                int hgt = 6 + H(x * 5, 3);
                int tip = ((x >> 1) + phase) % 2;
                p.Line(x, 54, x, 54 - hgt + 2, 'w').Rect(x + tip, 54 - hgt, 1, 2, 'g').Set(x + tip, 54 - hgt + 2, 'v');
            }

            return L(p);
        }

        static SceneNode Sail(double angle)
        {
            Px p = P();
            const int cx = 68;
            const int cy = 15;
            const int r = 14;
            for (int k = 0; k < 4; k++)
            {
                double a = angle + (k * Math.PI / 2);
                double ux = Math.Cos(a);
                double uy = Math.Sin(a);
                double vx = -uy;
                double vy = ux;
                double[] Pt(double along, double across) => [cx + .5 + (ux * along) + (vx * across), cy + .5 + (uy * along) + (vy * across)];
                int[] I(double along, double across)
                {
                    double[] v = Pt(along, across);
                    return [(int)Math.Floor(v[0]), (int)Math.Floor(v[1])];
                }

                p.Poly([Pt(5, .6), Pt(r, .6), Pt(r, 4.6), Pt(5, 4.6)], 'b');
                for (int along = 8; along < r; along += 4)
                {
                    int[] from = I(along, 1);
                    int[] to = I(along, 4);
                    p.Line(from[0], from[1], to[0], to[1], 'W');
                }

                int[] e = I(r, 4.2);
                int[] f = I(5, 4.2);
                p.Line(f[0], f[1], e[0], e[1], 'W');
                int[] s0 = I(1, 0);
                int[] s1 = I(r + 1, 0);
                p.Line(s0[0], s0[1], s1[0], s1[1], 'W');
            }

            p.Disc(cx, cy, 1.6, 'W').Set(cx, cy, 'v');
            return L(p);
        }
    }

    private static GroupNode Sawmill(string state)
    {
        bool work = state != "idle";
        OutdoorParts o = Outdoor(ground: 44, dirt: true, clouds: [[44, 4, 10, -2]]);
        GroupNode s = G(o.Back);
        Px trees = P();
        int[] treeXs = [6, 18, 96, 106];
        for (int i = 0; i < treeXs.Length; i++)
        {
            Tree(trees, treeXs[i], 44, 5 + (i % 2));
        }

        s.Children.Add(L(trees.Outline('K', noBottom: true)));
        s.Children.Add(o.Ground);

        // The open shed: posts and a lean-to roof.
        Px sh = P();
        sh.Rect(30, 14, 2, 32, 'W').Rect(86, 10, 2, 36, 'W').Rect(30, 14, 1, 32, 'w');
        sh.Poly([[22, 14], [96, 6], [96, 11], [22, 19]], 'r');
        for (int x = 22; x < 97; x++)
        {
            double ry = 14 - ((x - 22) * 8.0 / 74);
            if (x % 4 != 0)
            {
                sh.Set(x, Round(ry + 1.5), 'R');
            }

            if ((x + 2) % 4 != 0)
            {
                sh.Set(x, Round(ry + 3.3), 'R');
            }
        }

        sh.Line(22, 19, 96, 11, 'W');
        s.Children.Add(L(sh.Outline('K', noBottom: true)));

        // The log pile and the plank stack.
        Px pile = P();
        int[][] logs = [[36, 41], [40, 41], [44, 41], [38, 37], [42, 37]];
        foreach (int[] l in logs)
        {
            pile.Disc(l[0], l[1], 2.2, 'w').Set(l[0], l[1], 'v').Set(l[0] - 1, l[1] - 1, 'W');
        }

        pile.Rect(90, 35, 16, 2, 'v').Rect(91, 37, 15, 2, 'w').Rect(90, 39, 16, 2, 'v').Rect(91, 41, 15, 2, 'w').Rect(90, 43, 16, 2, 'v');
        s.Children.Add(L(pile.Outline('K', noBottom: true)));

        // The trestle with a log.
        Px tr = P();
        tr.Line(52, 45, 56, 37, 'W').Line(60, 45, 56, 37, 'W').Line(72, 45, 76, 37, 'W').Line(80, 45, 76, 37, 'W');
        tr.Rect(48, 33, 34, 4, 'w').Rect(48, 33, 34, 1, 'v').Rect(48, 36, 34, 1, 'W');
        tr.Rect(47, 33, 1, 4, 'v').Set(47, 34, 'W').Set(47, 35, 'w');
        s.Children.Add(L(tr.Outline('K', noBottom: true)));
        var worker = new Dictionary<char, char> { ['h'] = 'W', ['c'] = 'n', ['C'] = 'N', ['a'] = 'w', ['A'] = 'W' };
        if (work)
        {
            s.Children.Add(L(P().Rect(66, 33, 1, 2, 'K')));
            SceneNode Frame(int dx)
            {
                Px p = P();
                Limb(p, [92, 31], [88, 33], [82 + dx, 30], 'C', 'S');
                p.Outline();
                Px b = P().Spr(Smith, 85, 22, map: worker);
                Px f = P();
                Limb(f, [93, 31], [88, 34], [81 + dx, 31], 'n', 's');
                f.Line(62 + dx, 32, 80 + dx, 32, 'l').Line(64 + dx, 32, 66 + dx, 27, 'w').Line(78 + dx, 32, 76 + dx, 27, 'w').Line(66 + dx, 27, 76 + dx, 27, 'W');
                f.Outline();
                return G(L(p), L(b), L(f));
            }

            s.Children.Add(Cycle([Frame(0), Frame(-3), Frame(-6), Frame(-3)], 1.2));
            double[][] chips = [[66, 37, 0], [67, 37, -.4], [65, 37, -.8]];
            foreach (double[] d in chips)
            {
                s.Children.Add(At((int)d[0], (int)d[1], An("fall", 1.2, d[2], Dot(d[2] != 0 ? 'v' : 'g'))));
            }

            s.Children.Add(L(P().Spr(["..v.", ".vgv", "vgvv"], 64, 43)));
        }
        else
        {
            s.Children.Add(L(P().Rect(40, 40, 6, 6, 'w').Rect(40, 40, 6, 1, 'v').Line(43, 39, 46, 34, 'W').Rect(45, 33, 3, 2, 'l').Outline('K', noBottom: true)));
            Px sit = P().Spr(Smith[..13], 92, 21, map: worker);
            Px legs = P().Rect(86, 33, 9, 2, 'I').Rect(86, 35, 2, 8, 'I').Rect(84, 43, 4, 2, 'W');
            Limb(legs, [99, 30], [96, 34], [91, 33], 'n', 's');
            legs.Outline();
            s.Children.Add(L(legs));
            s.Children.Add(Cycle([L(sit), L(sit.Move(0, -1))], 3));
            s.Children.Add(At(93, 16, An("z", 3.6, 0, Glyph(ZSmall))));
            s.Children.Add(At(95, 14, An("z", 3.6, -1.8, Glyph(ZSmall))));
        }

        (int X, int Y, double D, char C)[] leaves = [(98, 30, 0, 'n'), (10, 30, -1.7, 'L'), (104, 28, -3.1, 'v')];
        foreach ((int x, int y, double d, char c) in leaves)
        {
            s.Children.Add(At(x, y, An("fall", 4.8, d, Dot(c))));
        }

        s.Children.Add(Birds([50, 4, 9, -1]));
        s.Children.Add(o.Vig);
        return s;
    }

    private static GroupNode Field(string state)
    {
        bool work = state != "idle";
        OutdoorParts o = Outdoor(ground: 34);
        GroupNode s = G(o.Back, o.Ground);
        s.Children.Add(L(P().Rect(0, 36, Width, 1, 'N').Rect(0, 42, Width, 1, 'N')));
        s.Children.Add(Op(.8, Cycle([Row(38, 4, 2, 0, 'w', 'v'), Row(38, 4, 2, 1, 'w', 'v')], 2, 0)));
        s.Children.Add(Cycle([Row(44, 6, 2, 0, 'v', 'g'), Row(44, 6, 2, 1, 'v', 'g')], 2, -.5));

        // The scarecrow and its crow.
        Px sc = P().Rect(20, 22, 1, 22, 'W').Rect(14, 27, 13, 1, 'W').Rect(18, 26, 5, 8, 'a').Rect(18, 26, 5, 1, 'A');
        sc.Rect(18, 20, 5, 5, 'v').Rect(17, 19, 7, 2, 'W').Rect(18, 18, 5, 1, 'W').Set(19, 22, 'K').Set(21, 22, 'K').Rect(14, 28, 2, 2, 'v').Rect(25, 28, 2, 2, 'v');
        s.Children.Add(L(sc.Outline('K', noBottom: true)));
        SceneNode Crow(int dy) => L(P().Spr([".KK.", "KKKy", "KKK.", ".K.K"], 0, dy));
        s.Children.Add(At(23, 14, Cycle([Crow(0), Crow(0), Crow(-1)], 2.4, -.4)));
        if (work)
        {
            // A farmer with a scythe: wind-up, middle, sweep.
            SceneNode Mower(int[] snath, int[] blade, int[] hands) => L(Person(0, 0, new Folk("stand", Cloth: 'c', Hat: 'v', Arm: p =>
            {
                p.Line(snath[0], snath[1], snath[2], snath[3], 'w').Line(blade[0], blade[1], blade[2], blade[3], 'l');
                p.Rect(hands[0], hands[1], 1, 1, 's').Rect(hands[2], hands[3], 1, 1, 's');
            })));
            SceneNode f1 = Mower([4, 4, -2, 11], [-2, 11, -6, 10], [3, 5, 1, 8]);
            SceneNode f2 = Mower([4, 4, 5, 11], [5, 11, 1, 11], [4, 5, 4, 8]);
            SceneNode f3 = Mower([3, 4, 10, 10], [10, 10, 7, 11], [5, 6, 7, 8]);
            s.Children.Add(At(60, 36, Cycle([f1, f1, f2, f3, f3, f2], 1.8)));
            s.Children.Add(L(P().Spr([".v.v.", "vvgvv", ".WWW.", "vvvvv"], 44, 41).Spr([".v.v", "vgvv", ".WW.", "vvvv"], 36, 42).Outline('K', noBottom: true)));
            s.Children.Add(At(68, 46, An("steam", 1.8, 0, Dot('g'))));
            s.Children.Add(At(70, 45, An("steam", 1.8, -.9, Dot('g'))));
        }
        else
        {
            int[][] flies = [[56, 30], [80, 26]];
            foreach (int[] b in flies)
            {
                s.Children.Add(At(b[0], b[1], An("firefly", 4, b[1] / 10.0, Cycle([Dot('x'), Dot('b')], .3))));
            }

            s.Children.Add(L(Person(78, 34, new Folk("sit", Cloth: 'c', Hat: 'v', Arm: p => p.Rect(4, 5, 2, 1, 's').Rect(6, 2, 1, 4, 'w')))));
            s.Children.Add(At(82, 30, An("z", 3.6, -1, Glyph(ZSmall))));
        }

        s.Children.Add(Cycle([Row(54, 8, 2, 0, 'v', 'g'), Row(54, 8, 2, 1, 'v', 'g')], 2, -1));
        s.Children.Add(Birds([60, 8, 10, -2], [66, 11, 10, -5]));
        s.Children.Add(o.Vig);
        return s;

        // A furrow of wheat at one depth.
        static SceneNode Row(int baseY, int hgt, int step, int phase, char c, char tip)
        {
            Px p = P();
            int n = 0;
            for (int x = baseY % 3; x < Width; x += step + (H((x * 7) + baseY, 3) == 0 ? 1 : 0), n++)
            {
                uint r = Hash((x * 3) + (baseY * 11));
                if (r % 9 == 0)
                {
                    continue;
                }

                int hh = hgt + (int)(r % 3) - 1;
                int top = ((n >> 1) + phase) % 2;
                p.Line(x, baseY, x, baseY - hh + 2, c).Rect(x + top, baseY - hh, 1, 2, r % 4 != 0 ? tip : 'v');
                if (r % 5 == 0)
                {
                    p.Set(x - 1, baseY - 2, c);
                }
            }

            return L(p);
        }
    }

    private static GroupNode House(string state)
    {
        bool night = state == "night";
        OutdoorParts o = Outdoor(ground: 44, night: night);
        GroupNode s = G(o.Back);
        s.Children.Add(L(P().Add(Tree(P(), 10, 44, 6)).Add(Tree(P(), 98, 44, 5)).Outline('K', noBottom: true)));
        s.Children.Add(o.Ground);
        Px fence = P();
        for (int x = 2; x < 30; x += 4)
        {
            fence.Rect(x, 39, 1, 6, 'w').Set(x, 38, 'v');
        }

        for (int x = 84; x < 110; x += 4)
        {
            fence.Rect(x, 39, 1, 6, 'w').Set(x, 38, 'v');
        }

        fence.Rect(0, 41, 30, 1, 'W').Rect(84, 41, 26, 1, 'W');
        s.Children.Add(L(fence));
        s.Children.Add(L(P().Poly([[52, 45], [58, 45], [62, 55], [48, 55]], 'f')));
        Px c = P();
        c.Rect(66, 8, 4, 10, 't').Rect(66, 8, 4, 1, 'u').Rect(65, 7, 6, 1, 'j');
        int[][] windows = [[40, 29], [65, 29], [40, 37], [65, 37]];
        Cottage(c, 36, 25, 38, 20, roof: 15, door: 53, windows: windows, lit: night);
        s.Children.Add(L(c.Outline('K', noBottom: true)));
        double[][] puffs = [[67, 5, 0], [68, 4, -1], [67, 5, -2]];
        for (int i = 0; i < puffs.Length; i++)
        {
            int size = 2 - (i % 2);
            s.Children.Add(At((int)puffs[i][0], (int)puffs[i][1], An("puff", 3, puffs[i][2], Dot('m', 0, 0, size, size))));
        }

        if (!night)
        {
            // The washing line, the hens, the flowers by the door.
            s.Children.Add(L(P().Rect(80, 30, 1, 15, 'W').Rect(104, 30, 1, 15, 'W').Line(80, 31, 104, 31, 'K')));
            SceneNode Wash(int f)
            {
                Px p = P().Rect(84, 32, 4, 5 - f, 'c').Rect(90, 32, 5, 4 + f, 'b').Rect(97, 32, 4, 5 - f, 'y');
                p.Set(84 + (3 * f), 37 - f, 'c').Set(94 - f, 36 + f, 'b');
                return L(p);
            }

            s.Children.Add(Cycle([Wash(0), Wash(1)], 1.2));
            SceneNode Hen(bool peck) => L(P().Spr(peck ? ["....", ".xx.", "xxxxe", ".KK."] : ["..xe", ".xxx", "xxxx.", ".KK."], 0, 0).Outline('K', noBottom: true));
            s.Children.Add(At(24, 47, Cycle([Hen(false), Hen(true), Hen(false), Hen(false)], 2.4)));
            s.Children.Add(At(31, 49, Cycle([Hen(true), Hen(false), Hen(false)], 1.8, -.4)));
            s.Children.Add(L(P().Set(47, 43, 'y').Set(49, 42, 'e').Set(51, 43, 'y').Set(59, 43, 'e').Set(61, 42, 'y').Rect(46, 44, 7, 1, 'N').Rect(58, 44, 7, 1, 'N')));
            s.Children.Add(Birds([20, 14, 9, 0], [27, 10, 9, -4]));
            s.Children.Add(o.Vig);
        }
        else
        {
            if (o.Tint is not null)
            {
                s.Children.Add(o.Tint);
            }

            Px lit = P();
            foreach (int[] w in windows)
            {
                lit.Rect(w[0] + 1, w[1] + 1, 3, 2, 'g').Set(w[0] + 2, w[1] + 1, 'W').Set(w[0] + 2, w[1] + 2, 'W');
            }

            s.Children.Add(An("flick", 1.4, 0, Fill(Paint.Round(55, 38, 30, St(0, "glow", .55), St(1, "glow", 0)), 20, 18, 70, 37), L(lit)));
            s.Children.Add(L(P().Rect(54, 38, 3, 1, 'g')));
            double[][] flies = [[20, 40, 0], [88, 36, -1.3], [34, 47, -2.6], [96, 46, -.7], [76, 42, -3.3]];
            foreach (double[] f in flies)
            {
                s.Children.Add(At((int)f[0], (int)f[1], An("firefly", 4, f[2], Dot('g'))));
            }

            s.Children.Add(L(P().Spr(["K.K..", "KKK..", "KKKKK", ".K.K."], 46, 7)));
            s.Children.Add(o.Vig);
        }

        return s;
    }

    private static GroupNode Barracks(string state)
    {
        bool drill = state != "idle";
        OutdoorParts o = Outdoor(ground: 38, dirt: true, clouds: [[50, 3, 10, -4]]);
        GroupNode s = G(o.Back);
        Px pal = P();
        for (int x = 40; x < Width; x += 3)
        {
            int hh = 15 + H(x, 3);
            pal.Rect(x, 38 - hh, 3, hh, 'w').Set(x + 1, 38 - hh - 1, 'w').Rect(x, 38 - hh, 1, hh, 'v').Rect(x + 2, 38 - hh, 1, hh, 'W');
        }

        pal.Rect(40, 27, 70, 1, 'W');
        s.Children.Add(L(pal.Outline('K', noBottom: true)));
        Px b = P();
        Cottage(b, 2, 20, 34, 18, roof: 10, door: 16, windows: [[5, 25], [27, 25]]);
        b.Rect(18, 1, 1, 10, 'W');
        s.Children.Add(L(b.Outline('K', noBottom: true)));
        s.Children.Add(Cycle(FlagFrames(19, 2, 8, 5, 3, 'c', 'C'), .9));
        s.Children.Add(o.Ground);
        SceneNode Dummy(int lean)
        {
            Px p = P().Rect(97, 30, 1, 16, 'W').Rect(93 + lean, 28, 9, 2, 'W');
            p.Rect(95 + lean, 30, 5, 8, 'v').Rect(95 + lean, 30, 5, 1, 'w').Set(97 + lean, 33, 'w').Rect(96 + lean, 25, 3, 3, 'b').Set(97 + lean, 26, 'K');
            return L(p.Outline('K', noBottom: true));
        }

        if (drill)
        {
            s.Children.Add(Cycle([Dummy(0), Dummy(1)], 1.2, -.6));
            SceneNode Soldier(bool thrust) => L(Person(0, 0, new Folk(thrust ? "walk1" : "stand", Helmet: true, Cloth: 'c', Arm: p =>
            {
                if (thrust)
                {
                    p.Line(1, 6, 13, 6, 'w').Set(14, 6, 'l').Set(15, 6, 'l').Rect(4, 5, 3, 1, 's');
                }
                else
                {
                    p.Line(4, -4, 4, 9, 'w').Set(4, -5, 'l').Set(4, -6, 'l').Rect(4, 6, 1, 1, 's');
                }

                p.Rect(0, 5, 2, 3, 'y');
            })));
            int[][] places = [[48, 35], [64, 35], [80, 35]];
            foreach (int[] pos in places)
            {
                s.Children.Add(At(pos[0], pos[1], Cycle([Soldier(false), Soldier(true)], 1.2)));
                s.Children.Add(At(pos[0] + 1, pos[1] + 11, An("dust", 1.2, 0, Dot('H', 0, 0, 2, 1))));
            }

            SceneNode Sarge(bool up) => L(Person(0, 0, new Folk(Cloth: 'a', Beard: true, Hat: 'y', Arm: p =>
            {
                if (up)
                {
                    p.Line(4, 5, 6, 1, 's');
                }
                else
                {
                    p.Rect(4, 5, 1, 3, 's');
                }
            })));
            s.Children.Add(At(36, 34, Cycle([Sarge(true), Sarge(false)], 1.2)));
        }
        else
        {
            s.Children.Add(Dummy(0));
            s.Children.Add(L(P().Rect(62, 45, 9, 1, 'W').Set(63, 44, 'W').Set(69, 44, 'W')));
            s.Children.Add(Cycle([.. Flame.Select(f => L(P().Spr(f[2..], 64, 40)))], .5));
            s.Children.Add(At(65, 38, An("puff", 3, 0, Dot('m'))));
            s.Children.Add(At(67, 38, An("puff", 3, -1.5, Dot('m'))));
            s.Children.Add(L(Person(52, 36, new Folk("sit", Helmet: true, Cloth: 'c'))));
            s.Children.Add(L(Person(75, 36, new Folk("sit", Flip: true, Helmet: true, Cloth: 'c'))));
            s.Children.Add(L(P().Line(47, 34, 51, 46, 'w').Set(46, 33, 'l')));
            s.Children.Add(Pace(84, 35, 6, (pose, back) => L(Person(0, 0, new Folk(pose, back, Helmet: true, Cloth: 'c', Arm: p =>
                p.Line(4, -4, 4, 9, 'w').Set(4, -5, 'l').Rect(4, 6, 1, 1, 's'))))));
        }

        s.Children.Add(o.Vig);
        return s;
    }

    private static GroupNode Hall()
    {
        OutdoorParts o = Outdoor(ground: 42);
        GroupNode s = G(o.Back);
        s.Children.Add(L(P().Add(Tree(P(), 6, 42, 5)).Add(Tree(P(), 104, 42, 5)).Outline('K', noBottom: true)));
        s.Children.Add(o.Ground);
        Px plaza = P().Rect(0, 45, Width, 10, 'j');
        for (int y = 45; y < Width; y += 3)
        {
            for (int x = y % 2 * 2; x < Width; x += 5)
            {
                plaza.Rect(x, y, 4, 2, 'u');
            }
        }

        // The plaza stops at the scene's foot.
        Px cut = P();
        foreach ((int x, int y, char c) in plaza.Pixels)
        {
            if (y < Height)
            {
                cut.Set(x, y, c);
            }
        }

        s.Children.Add(L(cut));
        Px h = P();
        Masonry(h, 28, 30, 54, 15, course: 3, seed: 5, brick: 6);
        Cottage(h, 30, 19, 50, 11, roof: 8, windows: [[34, 22], [46, 22], [60, 22], [72, 22]]);
        h.Rect(49, 34, 12, 11, 'W').Rect(50, 35, 10, 10, 'w').Rect(54, 35, 1, 10, 'W').Set(53, 40, 'y').Set(56, 40, 'y');
        h.Rect(48, 33, 14, 1, 'u').Rect(46, 45, 18, 1, 'u');
        Masonry(h, 51, 6, 9, 13, course: 3, seed: 9, brick: 5);
        h.Rect(53, 9, 5, 5, 'K').Rect(54, 10, 3, 4, 'y').Set(55, 10, 'K').Rect(50, 6, 11, 1, 'u');
        h.Poly([[49, 6], [62, 6], [56, 0], [55, 0]], 'r');
        for (int ry = 2; ry < 6; ry += 2)
        {
            for (int rx = 49; rx < 62; rx++)
            {
                if (h.Get(rx, ry) == 'r' && rx % 3 != 0)
                {
                    h.Set(rx, ry, 'R');
                }
            }
        }

        foreach (int bx in new[] { 32, 74 })
        {
            h.Rect(bx, 31, 4, 9, 'c').Rect(bx, 31, 4, 1, 'y').Set(bx + 1, 35, 'y').Set(bx + 2, 35, 'y').Set(bx, 40, 'c').Set(bx + 3, 40, 'c');
        }

        s.Children.Add(L(h.Outline('K', noBottom: true)));
        s.Children.Add(L(P().Rect(55, -3, 1, 1, 'W')));
        Px well = P().Rect(8, 38, 9, 7, 't').Rect(8, 38, 9, 1, 'u').Rect(9, 30, 1, 8, 'W').Rect(15, 30, 1, 8, 'W').Poly([[6, 31], [19, 31], [12.5, 26]], 'r').Rect(10, 32, 5, 1, 'W');
        s.Children.Add(L(well.Outline('K', noBottom: true)));
        s.Children.Add(An("bob", 2, 0, L(P().Rect(12, 34, 2, 2, 'w').Set(12, 33, 'K'))));
        s.Children.Add(L(P().Rect(88, 12, 1, 33, 'W').Rect(87, 44, 3, 1, 'W').Set(88, 11, 'y').Outline('K', noBottom: true)));
        s.Children.Add(Cycle(FlagFrames(89, 12, 10, 6, 3, 'y', 'Y'), .9));
        SceneNode Walker(Folk folk) => Cycle([L(Person(0, 0, folk with { Pose = "walk1" })), L(Person(0, 0, folk with { Pose = "walk2" }))], .5);
        s.Children.Add(At(20, 42, An("walk", 8, 0, Walker(new Folk(Cloth: 'c')))));
        s.Children.Add(At(60, 43, An("walk", 8, -4, Walker(new Folk(Cloth: 'a', Hair: 'W', Apron: 'b')))));
        s.Children.Add(At(84, 41, At(6, 0, An("walk", 10, -2, Walker(new Folk(Cloth: 'n', ClothDark: 'N', Hat: 'y'))), flip: true)));
        SceneNode Pigeon() => L(P().Spr([".l.", "lll", ".K."], 0, 0));
        s.Children.Add(At(40, 50, An("hop", 3, 0, Pigeon())));
        s.Children.Add(At(70, 51, An("hop", 3.6, -1.3, Pigeon())));
        s.Children.Add(Birds([16, 10, 9, -2]));
        s.Children.Add(o.Vig);
        return s;
    }

    private static GroupNode Construct(int progress)
    {
        OutdoorParts o = Outdoor(ground: 44, dirt: true, clouds: [[20, 5, 10, -1]]);
        GroupNode s = G(o.Back, o.Ground);
        const int baseY = 45;
        const int full = 22;
        int built = Round(full * Math.Min(progress, 80) / 80.0);
        s.Children.Add(Op(.25, L(P().Rect(34, baseY - full, 1, full, 'x').Rect(78, baseY - full, 1, full, 'x').Rect(34, baseY - full, 45, 1, 'x'))));
        Px wl = P();
        if (built > 0)
        {
            Masonry(wl, 34, baseY - built, 45, built, course: 3, seed: 4, brick: 6);
        }

        if (built > 4)
        {
            wl.Rect(52, baseY - Math.Min(built, 9), 7, Math.Min(built, 9), 'K');
        }

        if (progress > 80)
        {
            int rh = Round(14 * (progress - 80) / 20.0);
            wl.Poly([[31, baseY - full + 1], [82, baseY - full + 1], [56.5, baseY - full - rh]], progress >= 100 ? 'r' : 'w');
            if (progress < 100)
            {
                for (int x = 34; x < 80; x += 4)
                {
                    wl.Line(x, baseY - full, 56, baseY - full - rh, 'W');
                }
            }
        }

        s.Children.Add(L(wl.Outline('K', noBottom: true)));
        Px sc = P();
        int top = baseY - built;
        foreach (int x in new[] { 30, 56, 82 })
        {
            int from = Math.Min(top - 6, 30);
            sc.Rect(x, from, 1, baseY - from, 'W');
        }

        for (int ly = baseY - 7; ly >= top - 4 && ly > 16; ly -= 8)
        {
            sc.Rect(28, ly, 57, 1, 'v').Rect(28, ly + 1, 57, 1, 'W');
        }

        s.Children.Add(L(sc));
        if (progress < 100)
        {
            int bx = 60;
            int by = Math.Max(top - 12, 10);
            SceneNode Hammer(bool up) => L(Person(0, 0, new Folk(Cloth: 'a', Hat: 'v', Arm: p =>
            {
                if (up)
                {
                    p.Line(4, 5, 6, 1, 's').Rect(6, -1, 3, 2, 'i').Line(6, 1, 6, 0, 'w');
                }
                else
                {
                    p.Line(4, 5, 7, 7, 's').Rect(8, 7, 2, 2, 'i');
                }
            })));
            s.Children.Add(At(bx, by, Cycle([Hammer(true), Hammer(false)], .8)));
            s.Children.Add(At(bx + 9, by + 9, G(An("dust", .8, 0, Dot('b')), An("dust", .8, -.05, Dot('b', 1, -1)))));
            Px crane = P().Line(12, 45, 18, 20, 'W', 2).Line(24, 45, 18, 20, 'W', 2).Line(14, 37, 23, 37, 'W');
            crane.Line(19, 21, 37, 11, 'w', 2).Disc(19, 41, 2.6, 'w').Line(17, 41, 21, 41, 'W').Line(19, 39, 19, 43, 'W');
            s.Children.Add(L(crane.Outline('K', noBottom: true)));
            s.Children.Add(L(P().Line(21, 40, 37, 13, 'K').Disc(38, 12, 1.6, 'i').Set(38, 12, 'l')));
            Px load = P().Rect(38, 14, 1, 25, 'K').Rect(36, 39, 5, 4, 't').Rect(36, 39, 5, 1, 'u').Set(39, 41, 'j').Outline('K', noBottom: true);
            var clip = new GroupNode { ClipTop = 13 };
            clip.Children.Add(An("lift", 4, 0, L(load)));
            s.Children.Add(clip);
        }
        else
        {
            s.Children.Add(Cycle(FlagFrames(57, 8, 7, 4, 3, 'y', 'Y'), .9));
            s.Children.Add(L(P().Rect(56, 7, 1, 10, 'W')));
            SceneNode Cheer(bool up) => L(Person(0, 0, new Folk(Cloth: 'a', Hat: 'v', Arm: p =>
            {
                if (up)
                {
                    p.Line(4, 5, 6, 1, 's').Set(6, 0, 's');
                }
                else
                {
                    p.Line(4, 5, 6, 3, 's');
                }
            })));
            s.Children.Add(At(42, 34, Cycle([Cheer(true), Cheer(false)], .6)));
            s.Children.Add(At(64, 34, Cycle([Cheer(false), Cheer(true)], .7)));
            s.Children.Add(At(48, 30, An("z", 2.4, 0, Dot('y'))));
            s.Children.Add(At(61, 29, An("zl", 2.4, -1.2, Dot('g'))));
        }

        s.Children.Add(Pace(84, 33, 6, (pose, back) => L(Person(0, 0, new Folk(pose, back, Cloth: 'c', Arm: p => p.Rect(-3, 3, 12, 1, 'v').Rect(3, 4, 1, 2, 's'))))));
        s.Children.Add(L(P().Rect(1, 41, 9, 4, 't').Rect(2, 38, 6, 3, 't').Rect(1, 41, 9, 1, 'u').Rect(2, 38, 6, 1, 'u').Set(5, 42, 'j').Rect(92, 42, 16, 1, 'v')
            .Rect(93, 43, 15, 1, 'w').Rect(92, 44, 16, 1, 'v').Outline('K', noBottom: true)));
        s.Children.Add(o.Vig);
        return s;
    }

    private static GroupNode Bakery(string state)
    {
        bool work = state != "idle";
        RoomParts room = Room();
        GroupNode s = G(room.Wall);
        s.Children.Add(An("flick", 1.4, 0, Op(work ? .9 : .45, Fill(Paint.Round(20, 38, 50, St(0, "glow", .5), St(.4, "ember", .18), St(1, "ember", 0)), 0, 0, Width, Height))));
        s.Children.Add(L(Beams().Outline()));

        // The dome oven.
        Px oven = P();
        Px dome = P().Disc(20, 33, 16, 'x').Rect(4, 33, 33, 13, 'x');
        Px mas = Masonry(P(), 2, 16, 37, 30, course: 3, seed: 12, brick: 5);
        foreach ((int x, int y, char _) in dome.Pixels)
        {
            char c = mas.Get(x, y);
            oven.Set(x, y, c == '\0' ? 't' : c);
        }

        oven.Rect(17, 3, 6, 15, 't').Rect(17, 3, 1, 15, 'u').Rect(16, 3, 8, 1, 'j');
        oven.Rect(2, 44, 37, 2, 'j').Rect(2, 44, 37, 1, 'u');
        oven.Outline('K', noBottom: true);
        oven.Rect(16, 30, 9, 1, 'K').Rect(14, 31, 13, 1, 'K').Rect(13, 32, 15, 1, 'K');
        oven.Rect(13, 33, 15, 9, 'K').Rect(13, 39, 15, 3, work ? 'E' : 'K');
        s.Children.Add(L(oven));
        SceneNode Coals(int seed)
        {
            Px p = P();
            char[] pal = ['e', 'E', 'g', 'e'];
            for (int x = 14; x < 27; x++)
            {
                p.Set(x, 41, pal[H(seed + (x * 5), 4)]);
            }

            return L(p);
        }

        s.Children.Add(Cycle([Coals(3), Coals(8)], work ? .8 : 2.4));
        if (work)
        {
            double[][] flames = [[15, .5, 0], [20, .6, -.2]];
            foreach (double[] f in flames)
            {
                s.Children.Add(Cycle([.. Flame.Select(rows => L(P().Spr(rows[2..], (int)f[0], 36)))], f[1], f[2]));
            }
        }

        s.Children.Add(L(P().Spr([".vvv.", "vgvvv"], 21, 40)));
        s.Children.Add(room.Floor);

        // Shelves with loaves, steam off the fresh ones.
        Px shelf = P();
        int[] shelves = [16, 25];
        for (int i = 0; i < shelves.Length; i++)
        {
            int y = shelves[i];
            shelf.Rect(76, y, 28, 1, 'v').Rect(76, y + 1, 28, 1, 'W');
            for (int x = 78 + (i * 2); x < 101; x += 6)
            {
                shelf.Spr([".www.", "wvgvw", "wwwww"], x, y - 3);
            }
        }

        s.Children.Add(L(shelf.Outline()));
        double[][] steam = [[81, 11, 0], [93, 11, -1.2], [87, 20, -.6], [99, 20, -1.8]];
        foreach (double[] d in steam)
        {
            s.Children.Add(At((int)d[0], (int)d[1], An("steam", 2.4, d[2], Dot('x'))));
        }

        // The flour sack and the table.
        s.Children.Add(L(P().Spr([".bb..", ".WW..", "bbbbu", "bbbbu", "bbbbu", "bbbyu", "bbbbu", "bbbuu"], 44, 38).Outline('K', noBottom: true)));
        Px tb = P().Rect(50, 34, 30, 2, 'w').Rect(50, 34, 30, 1, 'v').Rect(52, 36, 2, 10, 'W').Rect(76, 36, 2, 10, 'W').Rect(54, 41, 22, 1, 'W');
        tb.Rect(54, 33, 6, 1, 'b').Set(56, 32, 'b');
        tb.Rect(60, 32, 6, 1, 'w').Set(59, 32, 'W').Set(66, 32, 'W');
        s.Children.Add(L(tb.Outline('K', noBottom: true)));
        var baker = new Dictionary<char, char> { ['h'] = 'W', ['a'] = 'b', ['A'] = 'u', ['c'] = 'c', ['C'] = 'C' };
        const int ox = 77;
        const int oy = 22;
        Px cap = P().Rect(ox + 3, oy - 2, 7, 3, 'b').Rect(ox + 4, oy - 3, 5, 1, 'b').Outline();
        Px body = P().Spr(Smith, ox, oy, map: baker);
        if (work)
        {
            SceneNode Knead(bool press)
            {
                Px p = P();
                Limb(p, [83, 31], [79, 34], [73, press ? 32 : 30], 'C', 'S');
                p.Outline();
                Px dough = press ? P().Rect(67, 32, 9, 2, 'b').Rect(68, 31, 7, 1, 'b') : P().Rect(68, 30, 6, 3, 'b').Rect(69, 29, 4, 1, 'b');
                Px f = P();
                Limb(f, [85, 31], [80, 35], [72, press ? 31 : 29], 'c', 's');
                f.Outline();
                return G(L(dough.Outline('K', noBottom: true)), L(p), L(body), L(cap), L(f));
            }

            s.Children.Add(Cycle([Knead(false), Knead(true)], 1));
            s.Children.Add(At(70, 30, G(An("dust", 1, 0, Dot('b')), An("dust", 1, -.1, Dot('b', 4, 0)))));
        }
        else
        {
            SceneNode Rest(int dy)
            {
                Px p = P().Add(body).Add(cap);
                Px f = P();
                Limb(f, [85, 31], [82, 34], [80, 32], 'c', 's');
                f.Rect(78, 30, 2, 2, 'b');
                f.Outline();
                return G(At(0, dy, L(p)), L(f));
            }

            s.Children.Add(Cycle([Rest(0), Rest(0), Rest(-1)], 3));
            s.Children.Add(L(P().Spr([".K.K.........", "KvKvK..KKKK..", "KvvvKKKvvvvK.", "KvKvvvvvvwvvK", "KvvvvvvvvvwvK", ".KKKKKKKKKKK."], 30, 40)));
            s.Children.Add(At(79, 27, An("steam", 2.4, 0, Dot('x'))));
        }

        s.Children.Add(room.Vig);
        return s;
    }
}
