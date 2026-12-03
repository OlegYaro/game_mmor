namespace Game.Ui.Scenes;

/// <summary>The forge of the card scenes: a smith at the furnace forging a sword, making a bow, or asleep at his table.</summary>
public static partial class SceneArt
{
    // Layout (art pixels): furnace x 2..31, bellows 32..45, anvil 40..55, smith 59..72, tool rack 75..88, window 91..103,
    // table 77..106, floor y 46.
    private static GroupNode Forge(string state)
    {
        string s = state is "bow" or "sleep" ? state : "sword";
        int heat = s == "sword" ? 2 : s == "bow" ? 1 : 0;
        RoomParts room = Room();
        GroupNode g = G();
        double glowOp = new[] { .38, .7, 1 }[heat];
        string light = heat == 0 ? "pulse" : "flick";
        double lightSeconds = heat == 0 ? 4.8 : 1.2;

        g.Children.Add(room.Wall);
        g.Children.Add(An(light, lightSeconds, 0, Op(glowOp, Fill(Paint.Round(17, 37, 62, St(0, "glow", .55), St(.25, "ember", .28), St(.6, "ember", .08), St(1, "ember", 0)), 0, 0, Width, 46))));

        // Timber frame, window, shelves.
        Px st = Beams();
        st.Rect(91, 5, 13, 13, 'W');
        st.Rect(92, 6, 11, 11, s == "sleep" ? 'z' : 'q');
        if (s != "sleep")
        {
            st.Rect(92, 12, 11, 5, 'Q').Rect(92, 14, 5, 3, 'n').Rect(99, 15, 4, 2, 'n').Rect(93, 13, 2, 1, 'n');
        }

        st.Rect(97, 6, 1, 11, 'W').Rect(92, 11, 11, 1, 'W');
        st.Rect(90, 18, 15, 1, 'v').Rect(90, 19, 15, 1, 'W');
        st.Spr(["i.i", "l.i", "i.i", "lii"], 61, 7);
        st.Rect(36, 14, 16, 1, 'v').Rect(36, 15, 16, 1, 'W').Set(38, 16, 'W').Set(49, 16, 'W');
        st.Rect(38, 11, 5, 3, 'i').Rect(38, 11, 5, 1, 'l').Rect(39, 9, 3, 2, 'i').Rect(39, 9, 3, 1, 'l');
        st.Rect(44, 10, 3, 4, 'a').Rect(44, 10, 3, 1, 'A').Set(45, 11, 'y');
        st.Rect(75, 11, 14, 2, 'W').Rect(75, 11, 14, 1, 'w');
        st.Line(76, 13, 79, 21, 'i').Line(80, 13, 77, 21, 'I').Set(78, 17, 'l');
        st.Line(77, 21, 76, 24, 'I').Line(79, 21, 80, 24, 'i');
        st.Line(82, 13, 82, 20, 'w').Rect(80, 20, 5, 3, 'i').Rect(80, 20, 5, 1, 'l');
        st.Line(87, 13, 87, 15, 'W').Line(87, 16, 87, 22, 'I');
        g.Children.Add(L(st.Outline()));

        // The window's light: a crescent and stars at night, a drifting cloud by day, the beam.
        if (s == "sleep")
        {
            g.Children.Add(At(100, 7, L(P().Spr([".xx", "x..", "x..", ".xx"], 0, 0))));
            int[][] stars = [[93, 8], [95, 13], [99, 14], [94, 15]];
            for (int i = 0; i < stars.Length; i++)
            {
                g.Children.Add(An("twinkle", 2 + (i * .4), -i * .7, Dot('x', stars[i][0], stars[i][1])));
            }
        }
        else
        {
            g.Children.Add(An("drift", 6, -1, At(91, 8, L(P().Rect(1, 0, 3, 1, 'x').Rect(0, 1, 5, 1, 'x')))));
        }

        Paint beam = s == "sleep"
            ? Paint.Line(97, 6, 78, 46, St(0, "ironl", .3), St(1, "ironl", 0))
            : Paint.Line(97, 6, 78, 46, St(0, "glow", .16), St(1, "glow", 0));
        g.Children.Add(An("pulse", 6, 0, new FillNode(beam, [[92, 7], [103, 7], [86, 46], [66, 46]])));

        // The furnace: masonry, an iron hood and flue, the arched firebox with its ring of voussoirs, the hearth.
        Px f = P();
        Masonry(f, 3, 18, 28, 28, seed: 7);
        f.Rect(2, 16, 30, 1, 'u').Rect(2, 17, 30, 1, 'j');
        f.Poly([[5, 16], [30, 16], [25, 7], [10, 7]], 'i');
        f.Line(10, 7, 6, 14, 'l').Rect(5, 15, 25, 1, 'I');
        foreach (int x in new[] { 9, 14, 19, 24 })
        {
            f.Set(x, 13, 'I');
        }

        f.Rect(13, 0, 9, 7, 'i').Rect(13, 0, 1, 7, 'l').Rect(20, 0, 2, 7, 'I').Rect(12, 3, 11, 1, 'I');
        Px mouth = P();
        mouth.Rect(12, 29, 9, 1, 'K').Rect(10, 30, 13, 1, 'K').Rect(9, 31, 15, 1, 'K');
        mouth.Rect(8, 32, 17, 11, 'K');
        Px ring = P();
        foreach ((int x, int y, char _) in mouth.Pixels)
        {
            for (int dy = -2; dy <= 2; dy++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    if (y + dy <= 42 && !mouth.Has(x + dx, y + dy))
                    {
                        ring.Set(x + dx, y + dy, 'u');
                    }
                }
            }
        }

        foreach ((int x, int y, char _) in ring.Pixels.ToArray())
        {
            int seg = (int)Math.Floor((Math.Atan2(y - 42, x - 16.5) + Math.PI) / (Math.PI / 8));
            ring.Set(x, y, seg % 2 == 1 ? 'u' : 't');
        }

        f.Add(ring);
        f.Rect(5, 43, 24, 1, 'u').Rect(5, 44, 24, 2, 'j');
        f.Outline();
        foreach ((int x, int y, char _) in mouth.Pixels)
        {
            int r = H((x * 53) + (y * 97), 6);
            char c = heat switch
            {
                2 => y >= 37 ? 'e' : y >= 34 ? (r < 2 ? 'e' : 'E') : y >= 32 ? (r < 1 ? 'E' : 'K') : 'K',
                1 => y >= 37 ? (r < 3 ? 'e' : 'E') : y >= 34 ? (r < 1 ? 'e' : 'E') : y >= 33 && r < 2 ? 'E' : 'K',
                _ => y >= 38 && r < 2 ? 'E' : 'K',
            };
            f.Set(x, y, c);
        }

        g.Children.Add(L(f));

        // Coals in two shimmering frames, then the flames.
        g.Children.Add(Cycle([Coal(11, heat), Coal(29, heat)], heat > 0 ? .8 : 2.4));
        if (heat > 0)
        {
            double[][] flames = heat == 2 ? [[9, .5, 0], [13, .6, -.2], [18, .45, -.1]] : [[11, .7, 0], [17, .8, -.3]];
            for (int i = 0; i < flames.Length; i++)
            {
                var frames = Flame.Select(rows =>
                {
                    string[] rr = heat == 2 ? rows : rows[3..];
                    return L(P().Spr(rr, (int)flames[i][0], 39 - rr.Length + 1));
                }).ToArray();
                if (i == 1)
                {
                    Array.Reverse(frames);
                }

                g.Children.Add(Cycle(frames, flames[i][1], flames[i][2]));
            }
        }

        g.Children.Add(room.Floor);
        g.Children.Add(An(light, lightSeconds, -.3, Op(glowOp, Fill(Paint.Ellipse(17, 47, 34, 1, .28, St(0, "glow", .55), St(.4, "ember", .25), St(1, "ember", 0)), 0, 40, 70, 15))));

        // The bellows on the furnace's side, working while the iron is hot.
        SceneNode open = L(P().Spr(
        [
            ".......KKKKKKKK...",
            ".....KKvvvvvvvvKKK",
            "...KKwwwwwwwwwwwwK",
            "..KAaAaAaAaAaAaKKK",
            "KKIaAaAaAaAaAaAK..",
            "KlIAaAaAaAaAaAaK..",
            "..KKwwwwwwwwwwwKKK",
            "....KKWWWWWWWWWWWK",
            "......KKKKKKKKKKKK",
        ], 31, 20));
        SceneNode shut = L(P().Spr(
        [
            "..................",
            "..................",
            ".......KKKKKKKKKKK",
            ".....KKvvvvvvvvvvK",
            "KKIKKwwwwwwwwwwKKK",
            "KlIaAaAaAaAaAaAK..",
            "..KKwwwwwwwwwwwKKK",
            "....KKWWWWWWWWWWWK",
            "......KKKKKKKKKKKK",
        ], 31, 20));
        g.Children.Add(heat == 2 ? Cycle([open, shut], 1.2, -.3) : shut);

        // The quench bucket.
        Px bucket = P();
        bucket.Rect(33, 40, 6, 6, 'w').Rect(33, 40, 6, 1, 'l').Rect(34, 40, 4, 1, 'I').Rect(33, 42, 6, 1, 'I').Rect(33, 44, 6, 1, 'I');
        bucket.Rect(35, 41, 1, 1, 'v').Rect(37, 43, 1, 1, 'W');
        g.Children.Add(L(bucket.Outline('K', noBottom: true)));

        // The table, the shavings pile and crate under it.
        Px table = P();
        table.Rect(77, 33, 30, 2, 'w').Rect(77, 33, 30, 1, 'v').Rect(77, 35, 30, 1, 'W');
        table.Rect(79, 36, 2, 10, 'W').Rect(103, 36, 2, 10, 'W').Rect(81, 41, 22, 1, 'W');
        g.Children.Add(L(table.Outline('K', noBottom: true)));
        g.Children.Add(L(P().Rect(88, 42, 9, 4, 'w').Rect(88, 42, 9, 1, 'v').Rect(92, 42, 1, 4, 'W').Outline('K', noBottom: true)));
        if (s != "sword")
        {
            g.Children.Add(L(P().Spr(["..v.y.", ".vyvvy", "yvyvyv"], 74, 43)));
        }

        // The anvil on its stump.
        Px anvil = P();
        anvil.Rect(44, 42, 11, 4, 'w').Rect(44, 42, 11, 1, 'v').Set(47, 43, 'W').Set(51, 44, 'W');
        anvil.Outline('K', noBottom: true);
        anvil.Spr(
        [
            "..KKKKKKKKKKKKK.",
            "KKllllllllllllK.",
            ".KKiiiiiiiiiiIK.",
            "...KKKiiiiiiIK..",
            "......KiiiiIK...",
            "......KiiiiIK...",
            ".....KiiiiiiIK..",
            "....KIIIIIIIIIK.",
        ], 40, 34);
        g.Children.Add(L(anvil));

        // The cat by the hearth in the quiet states.
        if (s != "sword")
        {
            g.Children.Add(L(P().Spr(Cat, 16, 40, map: new Dictionary<char, char> { ['y'] = 'v', ['Y'] = 'w' })));
            SceneNode tailA = L(P().Line(29, 44, 30, 43, 'v').Line(31, 42, 31, 41, 'v').Outline());
            SceneNode tailB = L(P().Line(29, 44, 31, 44, 'v').Set(32, 43, 'v').Outline());
            g.Children.Add(Cycle([tailA, tailA, tailB], 2.4, -.5));
        }

        g.Children.Add(s switch
        {
            "sword" => ForgeSword(),
            "bow" => ForgeBow(),
            _ => ForgeSleep(),
        });

        // Smoke from the flue and the firebox lip.
        double[][] puffs = heat == 0 ? [[23, 6, 0], [23, 5, -2.2]] : [[23, 6, 0], [24, 3, -1], [23, 7, -2]];
        for (int i = 0; i < puffs.Length; i++)
        {
            int size = 2 - (i % 2);
            g.Children.Add(At((int)puffs[i][0], (int)puffs[i][1], An("puff", heat > 0 ? 3 : 4.5, puffs[i][2], Dot('m', 0, 0, size, size))));
        }

        if (heat > 0)
        {
            g.Children.Add(At(14, 28, An("puff", 1.8, 0, Dot('m'))));
            g.Children.Add(At(18, 28, An("puff", 1.8, -.9, Dot('m'))));
        }

        // Dust motes in the window's beam, glints on the hanging tools.
        double[][] motes = [[84, 24, 0], [78, 31, -1.5], [88, 20, -3], [73, 36, -4.5]];
        foreach (double[] m in motes)
        {
            g.Children.Add(At((int)m[0], (int)m[1], An("mote", 6, m[2], Dot(s == "sleep" ? 'x' : 'g'))));
        }

        g.Children.Add(An("glint", 4.8, -1, Dot('x', 81, 20)));
        g.Children.Add(An("glint", 4.8, -3.2, Dot('x', 79, 17)));

        // Warm light over everything near the fire, then the vignette.
        g.Children.Add(An(light, lightSeconds, -.6, Op(glowOp, Fill(Paint.Round(17, 37, 48, St(0, "glow", .22), St(.5, "ember", .08), St(1, "ember", 0)), 0, 0, 70, Height))));
        g.Children.Add(room.Vig);
        return g;
    }

    private static SceneNode Coal(int seed, int heat)
    {
        char[] pal = heat switch
        {
            2 => ['e', 'g', 'x', 'g'],
            1 => ['e', 'E', 'g', 'e'],
            _ => ['E', 'W', 'E', 'e'],
        };
        Px p = P();
        for (int x = 8; x <= 24; x++)
        {
            for (int y = 40; y <= 42; y++)
            {
                p.Set(x, y, pal[H(seed + (x * 7) + (y * 131), 4)]);
            }
        }

        for (int x = 9; x <= 23; x++)
        {
            if (H(seed + x, 3) == 0)
            {
                p.Set(x, 39, pal[H((seed * 3) + x, 4)]);
            }
        }

        return L(p);
    }

    // The sword: the hammer's beat, sparks, the blade on the table appearing piece by piece.
    private static SceneNode ForgeSword()
    {
        GroupNode s = G();
        s.Children.Add(Op(.22, L(P().Rect(80, 30, 21, 2, 'l').Rect(85, 28, 1, 6, 'l'))));
        s.Children.Add(L(P().Rect(80, 32, 21, 1, 'W')));
        s.Children.Add(An("rev1", 4.8, 0, L(P().Rect(80, 30, 2, 2, 'y').Rect(82, 30, 3, 2, 'W').Rect(85, 28, 1, 6, 'y').Set(85, 28, 'g'))));
        s.Children.Add(An("rev2", 4.8, 0, L(P().Rect(86, 30, 5, 1, 'l').Rect(86, 31, 5, 1, 'i'))));
        s.Children.Add(An("rev3", 4.8, 0, L(P().Rect(91, 30, 5, 1, 'l').Rect(91, 31, 5, 1, 'i'))));
        s.Children.Add(An("rev4", 4.8, 0, L(P().Rect(96, 30, 4, 1, 'l').Rect(96, 31, 4, 1, 'i').Set(100, 31, 'l'))));
        s.Children.Add(An("done", 4.8, 0, Dot('x', 85, 30, 2, 1)));
        s.Children.Add(L(P().Rect(102, 31, 4, 2, 'i').Rect(102, 31, 4, 1, 'l').Outline('K', noBottom: true)));

        // The hot bar on the anvil, brighter at each blow.
        s.Children.Add(L(P().Rect(44, 33, 8, 1, 'e')));
        s.Children.Add(An("hot", 1.2, 0, L(P().Rect(45, 33, 6, 1, 'g').Set(47, 33, 'x'))));

        // The smith: the back arm with the tongs, the body, the three frames of the hammer arm.
        Px back = P();
        Limb(back, [64, 31], [61, 35], [57, 34], 'C', 'S');
        back.Line(56, 35, 52, 33, 'I');
        s.Children.Add(L(back.Outline()));
        Px body = P().Spr(Smith, 59, 22);
        s.Children.Add(L(body));
        s.Children.Add(An("flick", 1.2, -.2, Op(.5, L(body.Rim(false, 'g')))));
        Px armR = P();
        Limb(armR, [66, 31], [67, 25], [65, 20], 'c', 's');
        armR.Line(66, 19, 69, 15, 'v').Rect(68, 11, 5, 4, 'i').Rect(68, 11, 5, 1, 'l').Rect(68, 14, 5, 1, 'I');
        Px armM = P();
        Limb(armM, [66, 31], [63, 27], [60, 23], 'c', 's');
        armM.Line(59, 22, 56, 19, 'v').Rect(52, 15, 4, 4, 'i').Rect(52, 15, 4, 1, 'l').Rect(52, 18, 1, 1, 'I');
        Px armS = P();
        Limb(armS, [66, 31], [61, 33], [56, 30], 'c', 's');
        armS.Line(51, 30, 55, 30, 'v').Rect(46, 28, 5, 4, 'i').Rect(46, 28, 5, 1, 'l').Rect(46, 31, 5, 1, 'I');
        s.Children.Add(An("hamR", 1.2, 0, L(armR.Outline())));
        s.Children.Add(An("hamM", 1.2, 0, L(armM.Outline())));
        s.Children.Add(An("hamS", 1.2, 0, L(armS.Outline())));

        // The blow: a flash, sparks to the left and mirrored to the right, steam off the bar and the bucket.
        s.Children.Add(An("flash", 1.2, 0, Fill(Paint.Round(48, 31, 16, St(0, "glow", .75), St(.35, "glow", .3), St(1, "ember", 0)), 30, 14, 36, 34)));
        s.Children.Add(At(47, 31, G(Spark("spk1", 'g'), Spark("spk1", 'e', -1.17), Spark("spk2", 'x'), Spark("spk3", 'g'), Spark("spk4", 'e'))));
        s.Children.Add(At(49, 31, G(Spark("spk1", 'g'), Spark("spk2", 'e'), Spark("spk4", 'g')), flip: true));
        s.Children.Add(At(45, 32, An("wisp", 1.2, 0, Dot('m'))));
        s.Children.Add(At(50, 32, An("wisp", 1.2, -.08, Dot('m'))));
        s.Children.Add(At(35, 39, An("steam", 2.4, 0, Dot('m'))));
        s.Children.Add(At(37, 39, An("steam", 2.4, -1.2, Dot('m'))));
        return s;

        static SceneNode Spark(string motion, char c, double delay = 0) => An(motion, 1.2, delay, Dot(c));
    }

    // The bow: planing the stave, then stringing and drawing it.
    private static SceneNode ForgeBow()
    {
        GroupNode s = G();
        s.Children.Add(L(P().Rect(80, 32, 17, 1, 'v').Rect(96, 29, 4, 4, 'W').Rect(96, 29, 4, 1, 'w').Rect(100, 30, 2, 1, 'I').Outline('K', noBottom: true)));
        Px wallBow = P().Path([[101, 21], [102, 22], [103, 24], [103, 31], [102, 33], [101, 34]], 'v').Line(100, 21, 100, 34, 'x');
        s.Children.Add(An("bowPlane", 6, 0, L(wallBow)));
        s.Children.Add(L(P().Rect(101, 24, 1, 1, 'K')));

        int[] shoulder = [67, 31];
        int[] shoulderBack = [66, 31];
        Px body = P().Spr(Smith, 63, 22, flip: true);
        Px BackArm(int[] elbow, int[] hand) => P().Add(Limb(P(), shoulderBack, elbow, hand, 'C', 'S')).Outline();
        Px FrontArm(int[] elbow, int[] hand, Action<Px>? extra = null)
        {
            Px p = Limb(P(), shoulder, elbow, hand, 'c', 's');
            extra?.Invoke(p);
            return p.Outline();
        }

        Action<Px> Knife(int x0) => p => p.Line(x0, 32, x0 + 7, 32, 'l').Rect(x0, 30, 1, 2, 'w').Rect(x0 + 7, 30, 1, 2, 'w');
        SceneNode p1 = G(L(BackArm([72, 35], [83, 31])), L(body), L(FrontArm([72, 34], [78, 31], Knife(78))));
        SceneNode p2 = G(L(BackArm([70, 35], [80, 31])), L(body), L(FrontArm([70, 34], [75, 31], Knife(75))));
        GroupNode shavings = G(At(78, 34, An("fall", .75, 0, Dot('v', 0, 0, 2, 1))), At(80, 34, An("fall", .75, -.35, Dot('v', 0, 0, 2, 1))));
        s.Children.Add(An("bowPlane", 6, 0, Cycle([p1, p2], .75), shavings));

        int[][] relaxed = [[78, 22], [79, 23], [80, 25], [80, 35], [79, 37], [78, 38]];
        int[][] bent = [[78, 22], [80, 24], [81, 26], [81, 34], [80, 36], [78, 38]];
        SceneNode d1 = G(L(BackArm([73, 31], [79, 30])), L(body),
            L(P().Path(relaxed, 'v').Set(78, 22, 'W').Set(78, 38, 'W').Line(77, 23, 77, 37, 'x')), L(FrontArm([71, 34], [75, 30])));
        SceneNode d2 = G(L(BackArm([74, 31], [80, 30])), L(body),
            L(P().Path(bent, 'v').Set(78, 22, 'W').Set(78, 38, 'W').Path([[78, 23], [72, 30], [78, 37]], 'x')), L(FrontArm([65, 33], [71, 30])));
        s.Children.Add(An("bowD1", 6, 0, d1));
        s.Children.Add(An("bowD2", 6, 0, d2));
        s.Children.Add(An("twang", 6, 0, L(P().Line(76, 25, 76, 35, 'x'))));
        s.Children.Add(An("flick", 1.6, 0, Op(.35, L(body.Rim(false, 'g')))));
        return s;
    }

    // Asleep: head on the arms, breathing, z z z, a candle.
    private static SceneNode ForgeSleep()
    {
        GroupNode s = G();
        s.Children.Add(L(P().Rect(94, 30, 3, 3, 'w').Rect(94, 30, 3, 1, 'v').Set(97, 31, 'w').Outline('K', noBottom: true)));
        s.Children.Add(Fill(Paint.Round(102, 26, 14, St(0, "glow", .35), St(1, "glow", 0)), 88, 14, 28, 24));
        s.Children.Add(L(P().Rect(101, 29, 2, 4, 'x').Rect(100, 32, 4, 1, 'I').Rect(102, 29, 1, 3, 'u').Outline('K', noBottom: true)));
        s.Children.Add(Cycle(
        [
            L(P().Spr([".g", "gg", "eg"], 101, 26)),
            L(P().Spr(["g.", "gg", "ge"], 101, 26)),
            L(P().Spr(["..", "g.", "gg"], 101, 26)),
        ], .6));

        s.Children.Add(L(P().Rect(63, 38, 9, 2, 'w').Rect(63, 38, 9, 1, 'v').Rect(64, 40, 2, 6, 'W').Rect(69, 40, 2, 6, 'W').Outline('K', noBottom: true)));
        Px b0 = Sleeper(0);
        Px b1 = Sleeper(1);
        s.Children.Add(Cycle([L(b0), L(b1)], 3.6));
        s.Children.Add(An("pulse", 4.8, 0, Op(.35, L(b0.Rim(false, 'e')))));
        s.Children.Add(At(73, 21, An("zl", 3.6, 0, Glyph(ZSmall))));
        s.Children.Add(At(72, 19, An("zl", 3.6, -1.2, Glyph(ZBig))));
        s.Children.Add(At(74, 20, An("zl", 3.6, -2.4, Glyph(ZSmall))));
        return s;

        static Px Sleeper(int b)
        {
            Px p = P();
            p.Rect(65, 35, 10, 3, 'I').Rect(73, 38, 3, 6, 'I').Rect(73, 44, 5, 2, 'W');
            p.Poly([[63, 38], [72, 38], [78, 30 - b], [69, 26 - b]], 'c');
            p.Poly([[68, 38], [72, 38], [78, 30 - b], [76, 29 - b]], 'a');
            p.Rect(64, 34, 9, 1, 'W');
            p.Line(76, 29 - b, 78, 31, 'c', 2).Rect(77, 30, 8, 2, 'c').Rect(84, 30, 2, 2, 's');
            p.Spr([".hhhh..", "hhhhhh.", "hhhhhhS", "hhhShss", ".hhhssh", "..hhhh."], 77, 25 - b);
            return p.Outline('K', noBottom: true);
        }
    }
}
