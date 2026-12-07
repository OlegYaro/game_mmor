namespace ArtGen;

// M5 slice C3: the buildings of a human settlement. The town hall of the humans is the player's town hall of the same level with a
// blue banner pole in front; the market (the player builds it too since step 3a, A1-19) is an open stall of four timber posts under a
// striped cloth canopy, with a counter, crates and barrels. Step 3a: the well of the square, a round stone shaft with a little gable
// roof on two posts, a windlass and a bucket. Stages as everywhere: s1 the bare posts (the well: its first courses), s2 under
// scaffolding, s3 finished.
public static partial class BuildingArt
{
    private const int MarketPostHeight = 16;
    private const int WellShaftHeight = 6;
    private const int WellPostHeight = 16;

    private static readonly Rgba WellWater = Rgba.Hex(0x2E4A66);

    private static readonly Rgba HumanBlue = Rgba.Hex(0x2F5FA8);
    private static readonly Rgba Canvas1 = Rgba.Hex(0xE6D7B0);
    private static readonly Rgba Canvas2 = Rgba.Hex(0xB23A33);

    private static void HumanHall(Sketch s, Geo g, int level)
    {
        TownHall(s, g, level);
        if (s.Mode == Build.Done)
        {
            Flag(s.C, new Pt(g.Cx + (g.Hw / 2) + 4, g.Cy + (g.Hh / 2) + 2), 16 + (2 * level), HumanBlue);
        }
    }

    private static void Market(Sketch s, Geo g)
    {
        Box stall = Box.Centred(g.Cx, g.Cy, g.Hw - 6, g.Hw - 6);
        Rise(s, stall, MarketPostHeight);
        if (s.Mode == Build.Frame)
        {
            BareFrame(s, stall, MarketPostHeight);
            return;
        }

        // Goods on the ground behind the counter first, then the counter, the posts, and the canopy over everything.
        Pt back = Back(stall);
        Crate(s.C, back.X - 4, back.Y + 6, 6);
        Barrel(s.C, back.X + 3, back.Y + 7);

        Box counter = Box.Centred(g.Cx + 2, g.Cy + 3, 10, 18);
        Slab(s, counter, 5, (w, u, v) => PlankAt(w, u, v), CutWood);
        foreach (Pt p in new[] { stall.Left, back, stall.Right, stall.Front })
        {
            s.C.Line(p.X, p.Y, p.X, p.Y - MarketPostHeight, Timber);
            s.C.Line(p.X + 1, p.Y, p.X + 1, p.Y - MarketPostHeight, Timber.Shift(14));
        }

        if (s.Mode != Build.Done)
        {
            return;
        }

        // Wares on the counter: a sack of grain and two loaves.
        Pt top = Up(counter.Front, 5);
        s.C.FillEllipse(top.X - 6, top.Y - 7, 5, 4, Rgba.Hex(0xC8B07A));
        s.C.FillEllipse(top.X + 1, top.Y - 5, 4, 2, Rgba.Hex(0xB07A3A));
        s.C.FillEllipse(top.X + 4, top.Y - 7, 4, 2, Rgba.Hex(0xB07A3A));

        // The canopy: the top diamond raised a little above the posts, striped along one side, with a scalloped front hem.
        const int h = MarketPostHeight;
        Pt[] roof = [Up(stall.Left, h + 2), Up(stall.Front, h), Up(stall.Right, h + 2), Up(back, h + 4)];
        s.C.FillAndOutline(roof, Canvas1, Canvas1.Scale(70));
        const int stripes = 6;
        for (int i = 1; i < stripes; i += 2)
        {
            Pt a0 = Lerp(roof[0], roof[1], i, stripes);
            Pt a1 = Lerp(roof[0], roof[1], i + 1, stripes);
            Pt b0 = Lerp(roof[3], roof[2], i, stripes);
            Pt b1 = Lerp(roof[3], roof[2], i + 1, stripes);
            s.C.FillPolygon([a0, a1, b1, b0], Canvas2);
        }

        for (int k = 0; k < 2; k++)
        {
            Pt from = roof[k];
            Pt to = roof[k + 1];
            int steps = Math.Max(Math.Abs(to.X - from.X), 1);
            for (int i = 0; i <= steps; i += 2)
            {
                Pt p = Lerp(from, to, i, steps);
                s.C.Set(p.X, p.Y + 1, ((i / 4) % 2 == 0 ? Canvas2 : Canvas1).Scale(80));
            }
        }

        s.C.Outline(roof, Canvas1.Scale(60));
    }

    // The well: the shaft as stacked stone courses (an ellipse a pixel row each, joints every third row), the rim, then the water, the two
    // posts with the windlass and a red gable roof; the bucket stands on the rim.
    private static void Well(Sketch s, Geo g)
    {
        const int w = 18;
        const int h = 9;
        int left = g.Cx - (w / 2);
        int top = g.Cy - (h / 2);
        Rise(s, Box.Centred(g.Cx, g.Cy, 10, 10), WellPostHeight);
        int shaft = s.Mode == Build.Frame ? WellShaftHeight / 2 : WellShaftHeight;
        for (int v = 0; v < shaft; v++)
        {
            Rgba course = v % 3 == 2 ? Mortar : Stone.Shift((v * 5) - 6);
            s.C.FillEllipse(left, top - v, w, h, course);
        }

        // The rim and the dark inside of the shaft.
        s.C.FillEllipse(left, top - shaft, w, h, CutStone);
        s.C.FillEllipse(left + 3, top - shaft + 2, w - 6, h - 4, s.Mode == Build.Done ? WellWater : Attic);
        if (s.Mode == Build.Frame)
        {
            return;
        }

        int postTop = top - shaft - WellPostHeight;
        foreach (int x in new[] { left + 1, left + w - 3 })
        {
            s.C.FillRect(x, postTop, 2, WellPostHeight + 2, Timber);
            s.C.Set(x + 1, postTop + 2, Timber.Shift(14));
        }

        // The windlass with its rope down into the water.
        s.C.Line(left + 2, postTop + 5, left + w - 2, postTop + 5, Wood);
        s.C.Line(g.Cx, postTop + 6, g.Cx, top - shaft + 3, Lath);
        if (s.Mode != Build.Done)
        {
            return;
        }

        // The gable roof over the posts and the bucket on the rim.
        Pt[] roof = [new(left - 1, postTop + 1), new(g.Cx, postTop - 6), new(left + w, postTop + 1), new(g.Cx, postTop + 3)];
        s.C.FillAndOutline(roof, RoofTile, Ridge);
        s.C.Line(left - 1, postTop + 1, g.Cx, postTop - 6, RoofTile.Shift(20));
        Barrel(s.C, left + w - 7, top - shaft + 4);
    }
}
