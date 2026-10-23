namespace ArtGen;

// P-58: the outpost, a watch post far from the center. A low palisade of pointed logs (the style of the wooden wall) closes
// the 2x2 yard, with a gap for the gate in the front right side, and a slim timber watchtower with a roofed gallery and a
// pennant rises from the middle. Stages as everywhere: s1 the bare frame of the fence and the tower, s2 plank walls under
// scaffolding, s3 finished.
public static partial class BuildingArt
{
    /// <summary>Height of the outpost's palisade in pixels (below a wall's rampart: it is a fence, not a wall top).</summary>
    public const int OutpostFenceHeight = 10;

    private const int OutpostTowerHeight = 26;

    private static void Outpost(Sketch s, Geo g)
    {
        Box yard = Box.Centred(g.Cx, g.Cy, g.Hw - 3, g.Hw - 3);
        Box tower = Box.Centred(g.Cx, g.Cy - 2, 18, 18);
        Rise(s, tower, OutpostTowerHeight);
        if (s.Mode == Build.Frame)
        {
            BareFrame(s, yard, OutpostFenceHeight);
            BareFrame(s, tower, OutpostTowerHeight);
            return;
        }

        bool done = s.Mode == Build.Done;
        Func<Wall, int, int, Rgba> fence = (w, u, v) => done ? LogAt(w, u, v) : PlankAt(w, u, v);

        // Back fence first (seen from the inside, darker), then the tower, then the front fence over the tower's foot.
        Pt back = Back(yard);
        Wall backLeft = new(yard.Left, yard.B, false);
        Wall backRight = new(back, yard.A, true);
        foreach (Wall w in new[] { backLeft, backRight })
        {
            for (int u = 0; u < w.Length; u++)
            {
                for (int v = 0; v < OutpostFenceHeight; v++)
                {
                    Put(s, w, u, v, fence(w, u, v).Scale(82));
                }
            }

            if (done)
            {
                Stakes(s, w, 0, OutpostFenceHeight);
            }
        }

        Slab(s, tower, OutpostTowerHeight, (w, u, v) => PlankAt(w, u, v).Scale(done ? 100 : 94), Plank.Shift(-8));
        if (done)
        {
            foreach (Wall w in new[] { tower.LeftWall, tower.RightWall })
            {
                Fill(s, w, 0, 0, 2, OutpostTowerHeight, Timber);
                Fill(s, w, w.Length - 2, 0, 2, OutpostTowerHeight, Timber);
                Fill(s, w, 0, 12, w.Length, 2, Timber);
                Fill(s, w, 0, OutpostTowerHeight - 2, w.Length, 2, Timber);
            }

            Slit(s, tower.LeftWall, 7, 16);
            Gallery(s, new Box(Up(new Pt(tower.Front.X, tower.Front.Y - 3), OutpostTowerHeight), tower.LeftWall.Length - 6, tower.RightWall.Length - 6));
            Pt top = Up(Lerp(tower.Left, tower.Right, 1, 2), OutpostTowerHeight + 3);
            Flag(s.C, new Pt(top.X, top.Y - 18), 10, Banner);
        }

        foreach (Wall w in new[] { yard.LeftWall, yard.RightWall })
        {
            for (int u = 0; u < w.Length; u++)
            {
                for (int v = 0; v < OutpostFenceHeight; v++)
                {
                    Put(s, w, u, v, fence(w, u, v));
                }
            }

            if (done)
            {
                Stakes(s, w, 0, OutpostFenceHeight);
            }
        }

        // The gate: a dark gap with a lintel in the front right fence.
        Wall gate = yard.RightWall;
        int gateU = (gate.Length / 2) - 4;
        Fill(s, gate, gateU, 0, 8, OutpostFenceHeight - 2, Attic);
        if (done)
        {
            Fill(s, gate, gateU - 1, OutpostFenceHeight - 2, 10, 2, Timber);
        }
    }
}
