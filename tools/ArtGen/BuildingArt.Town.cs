namespace ArtGen;

// M5 slice C3: the buildings of a human settlement that the player does not build. The town hall of the humans is the
// player's town hall of the same level with a blue banner pole in front; the market is an open stall of four timber posts
// under a striped cloth canopy, with a counter, crates and barrels. Stages as everywhere: s1 the bare posts, s2 posts and
// counter under scaffolding, s3 finished.
public static partial class BuildingArt
{
    private const int MarketPostHeight = 16;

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
}
