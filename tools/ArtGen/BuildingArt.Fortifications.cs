namespace ArtGen;

// M4 slice C4 (ADR 0014): wall, gate, tower and wall stairs. Unlike the half-timbered houses these are plain solid blocks, so
// that neighbouring pieces join into one rampart: a wall tile fills its whole footprint diamond up to RampartHeight (the raise
// of 2 height steps the Core gives a wall top), a gate is two of them with a door in the face, a tower is a taller block with a
// gallery or battlements, and the stairs are three wooden treads climbing one height step.
public static partial class BuildingArt
{
    /// <summary>Height of a wall top above the ground in pixels: two height steps, the raise of a wall in the Core.</summary>
    public const int RampartHeight = 16;

    /// <summary>Height of a single stair climb in pixels: one height step.</summary>
    public const int StairHeight = 8;

    private static readonly Rgba PalisadeLog = Rgba.Hex(0x7A5533);
    private static readonly Rgba Plank = Rgba.Hex(0x9A7448);
    private static readonly Rgba Brick = Rgba.Hex(0x9A9CA0);
    private static readonly Rgba Iron = Rgba.Hex(0x3C4046);

    private static void Wall1x1(Sketch s, Geo g, int level)
    {
        Box box = TileBox(g);
        Rise(s, box, RampartHeight);
        if (s.Mode == Build.Frame)
        {
            BareFrame(s, box, RampartHeight);
            return;
        }

        if (level == 1)
        {
            Slab(s, box, RampartHeight, (w, u, v) => s.Mode == Build.Done ? LogAt(w, u, v) : PlankAt(w, u, v), Plank.Shift(-12));
            if (s.Mode == Build.Done)
            {
                Stakes(s, box.LeftWall, RampartHeight);
                Stakes(s, box.RightWall, RampartHeight);
            }

            return;
        }

        Slab(s, box, RampartHeight, (w, u, v) => s.Mode == Build.Done ? BrickAt(w, u, v, Brick, 320) : RoughAt(w, u, v, Brick), Brick.Shift(26));
        if (s.Mode == Build.Done)
        {
            Merlons(s, box.LeftWall, RampartHeight);
            Merlons(s, box.RightWall, RampartHeight);
            Slit(s, box.LeftWall, 7, 6);
            Slit(s, box.RightWall, 7, 6);
        }
    }

    private static void Gate(Sketch s, Geo g, int level)
    {
        Box box = Box.Centred(g.Cx, g.Cy, 32, 16);
        Rise(s, box, RampartHeight);
        if (s.Mode == Build.Frame)
        {
            BareFrame(s, box, RampartHeight);
            return;
        }

        bool done = s.Mode == Build.Done;
        Func<Wall, int, int, Rgba> body = level == 1
            ? (w, u, v) => done ? LogAt(w, u, v) : PlankAt(w, u, v)
            : (w, u, v) => done ? BrickAt(w, u, v, Brick, 330) : RoughAt(w, u, v, Brick);
        Slab(s, box, RampartHeight, body, level == 1 ? Plank.Shift(-12) : Brick.Shift(26));
        Wall face = box.LeftWall;
        if (level == 1)
        {
            // Timber frame: two posts and a lintel round a door of two plank leaves.
            Fill(s, face, 3, 0, 3, RampartHeight + 3, Timber);
            Fill(s, face, 26, 0, 3, RampartHeight + 3, Timber);
            Fill(s, face, 3, 12, 26, 3, Timber.Shift(10));
            if (done)
            {
                Leaves(s, face, DoorWood, false);
            }
            else
            {
                Fill(s, face, 6, 0, 20, 12, Attic);
            }

            return;
        }

        // Stone posts, a lighter lintel course and iron-banded leaves.
        Fill(s, face, 0, 0, 5, RampartHeight + 4, Brick.Shift(10));
        Fill(s, face, 27, 0, 5, RampartHeight + 4, Brick.Shift(10));
        Fill(s, face, 5, 12, 22, 4, Brick.Shift(22));
        Edge(s, face, 0, 5, RampartHeight + 4, Brick.Shift(34));
        Edge(s, face, 27, 5, RampartHeight + 4, Brick.Shift(34));
        if (done)
        {
            Leaves(s, face, DoorWood.Scale(80), true);
        }
        else
        {
            Fill(s, face, 5, 0, 22, 12, Attic);
        }
    }

    // Two door leaves between u = 6 and 25 with a dark centre seam; iron ones carry two bands with rivets.
    private static void Leaves(Sketch s, Wall face, Rgba wood, bool iron)
    {
        for (int u = 6; u < 26; u++)
        {
            for (int v = 0; v < 12; v++)
            {
                Rgba c = wood.Shift((u % 3 == 0 ? -10 : 0) + (int)(TileArt.Hash(340, (uint)u, (uint)(v / 5)) % 5) - 2);
                Put(s, face, u, v, c);
            }
        }

        Fill(s, face, 15, 0, 2, 12, Attic);
        if (iron)
        {
            foreach (int v in new[] { 2, 8 })
            {
                Fill(s, face, 6, v, 20, 2, Iron);
                foreach (int u in new[] { 8, 12, 19, 23 })
                {
                    Put(s, face, u, v, Steel);
                }
            }

            Put(s, face, 13, 5, Steel);
            Put(s, face, 18, 5, Steel);
        }
        else
        {
            for (int k = 0; k < 9; k++)
            {
                Put(s, face, 7 + k, 2 + (k * 7 / 9), Timber);
                Put(s, face, 24 - k, 2 + (k * 7 / 9), Timber);
            }
        }
    }

    private static void Tower(Sketch s, Geo g, int level)
    {
        const int a = 26;
        Box box = Box.Centred(g.Cx, g.Cy, a, a);
        int h = level == 1 ? 28 : 36;
        Rise(s, box, h);
        if (s.Mode == Build.Frame)
        {
            BareFrame(s, box, h);
            return;
        }

        bool done = s.Mode == Build.Done;
        if (level == 1)
        {
            Slab(s, box, h, (w, u, v) => PlankAt(w, u, v).Scale(done ? 100 : 94), Plank.Shift(-8));
            if (done)
            {
                foreach (Wall w in new[] { box.LeftWall, box.RightWall })
                {
                    Fill(s, w, 0, 0, 3, h, Timber);
                    Fill(s, w, a - 3, 0, 3, h, Timber);
                    Fill(s, w, 0, 0, a, 2, Timber);
                    Fill(s, w, 0, 13, a, 2, Timber);
                    Fill(s, w, 0, h - 3, a, 3, Timber);
                    for (int k = 0; k < 10; k++)
                    {
                        Put(s, w, 3 + (k * 2), 2 + k, Timber);
                        Put(s, w, a - 4 - (k * 2), 15 + k, Timber);
                    }
                }

                Slit(s, box.LeftWall, 11, 5);
                Gallery(s, box, h);
            }

            return;
        }

        Slab(s, box, h, (w, u, v) => done ? BrickAt(w, u, v, Brick.Scale(92), 350) : RoughAt(w, u, v, Brick.Scale(92)), Brick.Shift(26));
        if (!done)
        {
            return;
        }

        Fill(s, box.LeftWall, 0, 0, a, 3, Brick.Scale(70));
        Fill(s, box.RightWall, 0, 0, a, 3, Brick.Scale(70));
        Merlons(s, box.LeftWall, h);
        Merlons(s, box.RightWall, h);
        Slit(s, box.LeftWall, 12, 14);
        Slit(s, box.RightWall, 12, 14);
        Slit(s, box.RightWall, 12, 24);
        Fill(s, box.LeftWall, 9, 0, 8, 10, Attic);
        Fill(s, box.LeftWall, 10, 10, 6, 1, Brick.Shift(30));

        // Back battlements and a pennant.
        Pt back = Up(Back(box), h);
        Pt left = Up(box.Left, h);
        Pt right = Up(box.Right, h);
        for (int i = 1; i < 8; i += 2)
        {
            Pt p = Lerp(left, back, i, 8);
            s.C.FillRect(p.X, p.Y - 3, 3, 3, Brick.Shift(8));
            Pt q = Lerp(back, right, i, 8);
            s.C.FillRect(q.X - 2, q.Y - 3, 3, 3, Brick.Shift(8));
        }

        Pt top = Lerp(left, right, 1, 2);
        Flag(s.C, new Pt(top.X, top.Y + 2), 14, Banner);
    }

    // Open wooden gallery on top of a timber tower: a floor course, four corner posts and a hipped shingle roof.
    private static void Gallery(Sketch s, Box body, int h)
    {
        Box floor = new(Up(body.Front, h), body.A + 2, body.B + 2);
        floor = new Box(new Pt(floor.Front.X, floor.Front.Y + 1), floor.A, floor.B);
        Slab(s, floor, 3, (w, u, v) => Timber.Shift(v * 3).Scale(w.Left ? 100 : 118), PalisadeLog);
        Pt[] foot = [Up(floor.Left, 3), Up(floor.Front, 3), Up(floor.Right, 3), Up(Back(floor), 3)];
        Pt[] tip = foot.Select(p => Up(p, 11)).ToArray();
        Pt apex = Up(Lerp(foot[0], foot[2], 1, 2), 20);
        for (int i = 3; i >= 0; i--)
        {
            if (i == 1)
            {
                continue;
            }

            s.C.Line(foot[i].X, foot[i].Y, tip[i].X, tip[i].Y, Timber);
        }

        // Back slopes first, then the front posts, then the two front slopes over them.
        s.C.FillPolygon([tip[0], tip[3], apex], RoofTile.Scale(70));
        s.C.FillPolygon([tip[3], tip[2], apex], RoofTile.Scale(82));
        s.C.Line(foot[1].X, foot[1].Y, tip[1].X, tip[1].Y, Timber);
        s.C.FillPolygon([tip[0], tip[1], apex], RoofTile.Scale(90));
        s.C.FillPolygon([tip[1], tip[2], apex], RoofTile);
        s.C.Line(tip[0].X, tip[0].Y, apex.X, apex.Y, Ridge);
        s.C.Line(tip[1].X, tip[1].Y, apex.X, apex.Y, Ridge);
        s.C.Line(tip[2].X, tip[2].Y, apex.X, apex.Y, Ridge);
        s.C.Line(tip[0].X, tip[0].Y, tip[1].X, tip[1].Y, Ridge);
        s.C.Line(tip[1].X, tip[1].Y, tip[2].X, tip[2].Y, Ridge);
    }

    private static void Stairs(Sketch s, Geo g)
    {
        Box tile = TileBox(g);
        Rise(s, tile, StairHeight);
        if (s.Mode == Build.Frame)
        {
            BareFrame(s, tile, StairHeight);
            return;
        }

        // Three treads of decreasing height from the back (left) corner towards the front; the highest one is a full climb.
        int[] heights = [StairHeight, 5, 2];
        int[] starts = [0, 5, 10];
        int[] lengths = [5, 5, 6];
        for (int k = 0; k < 3; k++)
        {
            Pt left = new(tile.Left.X + starts[k], tile.Left.Y + (starts[k] / 2));
            Pt front = new(left.X + lengths[k], left.Y + (lengths[k] / 2));
            Box tread = new(front, lengths[k], 16);
            bool done = s.Mode == Build.Done;
            Slab(s, tread, heights[k], (w, u, v) => done ? PlankAt(w, u + (k * 3), v) : RoughAt(w, u, v, Plank), Plank.Shift(done ? 14 : 4));
            if (done)
            {
                // Nosing: a darker lip under the front edge of the tread top.
                Wall lip = tread.LeftWall;
                Fill(s, lip, 0, heights[k] - 1, lengths[k], 1, Plank.Shift(26));
            }
        }

        if (s.Mode != Build.Done)
        {
            return;
        }

        // Handrail on the front side: a post at each end and a rail between them.
        Pt lo = Up(new Pt(tile.Front.X - 1, tile.Front.Y - 1), StairHeight + 6);
        Pt hi = Up(new Pt(tile.Left.X + 1, tile.Left.Y + 1), 2 * StairHeight);
        s.C.Line(tile.Front.X - 1, tile.Front.Y - 1 - 2, lo.X, lo.Y, Timber);
        s.C.Line(tile.Left.X + 1, tile.Left.Y + 1 - StairHeight, hi.X, hi.Y, Timber);
        s.C.Line(hi.X, hi.Y, lo.X, lo.Y, CutWood);
    }

    // ---- Shared pieces ---------------------------------------------------------------------------------------------

    // The box of a whole one-tile footprint.
    private static Box TileBox(Geo g) => new(new Pt(g.Cx, g.Cy + g.Hh), g.Hw, g.Hw);

    private static void Rise(Sketch s, Box box, int h)
    {
        s.Body = box;
        s.WallH = h;
    }

    private static Pt Back(Box b) => new(b.Left.X + b.Right.X - b.Front.X, b.Left.Y + b.Right.Y - b.Front.Y);

    // The three visible faces of a block of height h: top diamond, then the left and right faces pixel by pixel.
    private static void Slab(Sketch s, Box box, int h, Func<Wall, int, int, Rgba> face, Rgba top)
    {
        Pt[] roof = [Up(box.Left, h), Up(box.Front, h), Up(box.Right, h), Up(Back(box), h)];
        s.C.FillAndOutline(roof, top, top.Scale(78));
        foreach (Wall w in new[] { box.LeftWall, box.RightWall })
        {
            for (int u = 0; u < w.Length; u++)
            {
                for (int v = 0; v < h; v++)
                {
                    Put(s, w, u, v, face(w, u, v));
                }
            }
        }

        // The front corner and the rim of the top catch light.
        for (int v = 0; v < h; v++)
        {
            Put(s, box.RightWall, 0, v, face(box.RightWall, 0, v).Scale(72));
        }

        s.C.Line(roof[0].X, roof[0].Y, roof[1].X, roof[1].Y, top.Shift(16));
        s.C.Line(roof[1].X, roof[1].Y, roof[2].X, roof[2].Y, top.Shift(8));
    }

    private static void Fill(Sketch s, Wall w, int u0, int v0, int uw, int vh, Rgba c)
    {
        for (int u = u0; u < u0 + uw; u++)
        {
            for (int v = v0; v < v0 + vh; v++)
            {
                Put(s, w, u, v, c);
            }
        }
    }

    private static void Edge(Sketch s, Wall w, int u0, int uw, int vTop, Rgba c) => Fill(s, w, u0, vTop - 1, uw, 1, c);

    // The bare frame of the first construction stage: corner posts and the rails round the top.
    private static void BareFrame(Sketch s, Box box, int h)
    {
        foreach (Pt p in new[] { box.Left, box.Front, box.Right })
        {
            s.C.Line(p.X, p.Y, p.X, p.Y - h, Timber);
            s.C.Line(p.X + 1, p.Y, p.X + 1, p.Y - h, Timber.Shift(12));
        }

        Pt[] top = [Up(box.Left, h), Up(box.Front, h), Up(box.Right, h)];
        s.C.Line(top[0].X, top[0].Y, top[1].X, top[1].Y, Wood);
        s.C.Line(top[1].X, top[1].Y, top[2].X, top[2].Y, Wood);
        Pt[] mid = [Up(box.Left, h / 2), Up(box.Front, h / 2), Up(box.Right, h / 2)];
        s.C.Line(mid[0].X, mid[0].Y, mid[1].X, mid[1].Y, Wood);
        s.C.Line(mid[1].X, mid[1].Y, mid[2].X, mid[2].Y, Wood);
    }

    // Vertical logs three pixels wide with a dark gap, two rope bands.
    private static Rgba LogAt(Wall w, int u, int v)
    {
        int idx = (u / 3) + (w.Left ? 50 : 0);
        Rgba c = PalisadeLog.Shift((int)(TileArt.Hash(310, (uint)idx, 0) % 11) - 3);
        if (u % 3 == 2)
        {
            c = c.Scale(66);
        }
        else if (u % 3 == 0)
        {
            c = c.Shift(8);
        }

        return v is 5 or 11 ? Timber.Shift(6) : v == 0 ? c.Scale(75) : c;
    }

    // Plain boards with horizontal seams (an unfinished stage).
    private static Rgba PlankAt(Wall w, int u, int v)
    {
        Rgba c = Plank.Shift((int)(TileArt.Hash(311, (uint)(u / 5 + (w.Left ? 20 : 0)), (uint)(v / 3)) % 9) - 4);
        return v % 3 == 2 ? c.Scale(78) : c;
    }

    private static Rgba RoughAt(Wall w, int u, int v, Rgba baseColor) =>
        baseColor.Scale(88).Shift((int)(TileArt.Hash(312, (uint)(u + (w.Left ? 90 : 0)), (uint)v) % 7) - 3);

    // Courses 4 px tall with staggered joints and per-brick shade.
    private static Rgba BrickAt(Wall w, int u, int v, Rgba baseColor, uint seed)
    {
        int course = v / 4;
        int off = (course & 1) * 4;
        Rgba c = baseColor.Shift((int)(TileArt.Hash(seed, (uint)(((u + off) / 8) + (w.Left ? 40 : 0)), (uint)course) % 13) - 6);
        if (v % 4 == 3 || (u + off) % 8 == 7)
        {
            return c.Scale(70);
        }

        return v % 4 == 0 ? c.Shift(-4) : c;
    }

    // Pointed stakes above a log wall: every log ends in a point of its own height.
    private static void Stakes(Sketch s, Wall w, int h)
    {
        for (int u = 0; u < w.Length; u++)
        {
            if (u % 3 == 2)
            {
                continue;
            }

            int idx = (u / 3) + (w.Left ? 50 : 0);
            int extra = 4 + (int)(TileArt.Hash(313, (uint)idx, 1) % 3);
            int rows = u % 3 == 1 ? extra : extra - 2;
            for (int k = 0; k < rows; k++)
            {
                Rgba c = LogAt(w, u, h - 2);
                Put(s, w, u, h + k, k == rows - 1 ? CutWood : c);
            }
        }
    }

    // Square merlons along the rim of a stone wall, three pixels wide with three-pixel gaps.
    private static void Merlons(Sketch s, Wall w, int h)
    {
        for (int u = 0; u < w.Length; u++)
        {
            if ((u / 3) % 2 != 0)
            {
                continue;
            }

            for (int k = 0; k < 4; k++)
            {
                Rgba c = BrickAt(w, u, h - 1 + k, Brick.Shift(6), 321);
                Put(s, w, u, h + k, k == 3 ? c.Shift(22) : c);
            }
        }
    }

    // A narrow dark arrow slit.
    private static void Slit(Sketch s, Wall w, int u, int v)
    {
        Fill(s, w, u, v, 1, 4, Iron.Scale(60));
        Fill(s, w, u + 1, v + 1, 1, 2, Iron.Scale(75));
    }

    // ---- Assault ladder object --------------------------------------------------------------------------------------

    /// <summary>The four lean directions of an assault ladder cell: the way the ladder's top points on screen (towards the wall).</summary>
    public static readonly IReadOnlyList<string> LadderDirs = ["se", "sw", "ne", "nw"];

    /// <summary>
    /// A wooden ladder on a 32x32 object cell leaning from its foot at the tile centre towards the adjacent wall tile in the
    /// direction <paramref name="dir"/>: two rails, rungs, a little shadow. The top ends one wall height above the foot.
    /// </summary>
    public static Canvas Ladder(string dir)
    {
        Canvas c = new(ObjectArt.CellSize, ObjectArt.CellSize);
        (int sx, int sy) = dir switch
        {
            "se" => (1, 1),
            "sw" => (-1, 1),
            "ne" => (1, -1),
            "nw" => (-1, -1),
            _ => throw new ArgumentException("Unknown ladder direction " + dir, nameof(dir)),
        };

        Pt foot = ObjectArt.Origin;
        c.FillEllipse(foot.X - 6, foot.Y - 2, 12, 5, new Rgba(20, 20, 24, 70));
        int rise = RampartHeight - 1;
        Pt top = sy > 0 ? new Pt(foot.X + (sx * 4), foot.Y + 1 - rise) : new Pt(foot.X + (sx * 9), foot.Y + (sy * 4) - rise);
        Rgba rail = Rgba.Hex(0x8A6038);
        Rgba rung = CutWood;

        // Two rails offset sideways across the lean, the far one darker.
        (int ox, int oy) = sy > 0 ? (-4, 0) : (-sx * 3, sy * 2);
        for (int side = 0; side < 2; side++)
        {
            int dx = side == 0 ? ox : -ox;
            int dy = side == 0 ? oy : -oy;
            Rgba col = side == 0 ? rail.Scale(80) : rail;
            c.Line(foot.X + dx, foot.Y + dy, top.X + dx, top.Y + dy, col);
            c.Line(foot.X + dx + 1, foot.Y + dy, top.X + dx + 1, top.Y + dy, col.Shift(-14));
        }

        for (int k = 1; k <= 6; k++)
        {
            int num = k;
            Pt a = Lerp(new Pt(foot.X + ox, foot.Y + oy), new Pt(top.X + ox, top.Y + oy), num, 7);
            Pt b = Lerp(new Pt(foot.X - ox, foot.Y - oy), new Pt(top.X - ox, top.Y - oy), num, 7);
            c.Line(a.X, a.Y, b.X, b.Y, rung);
        }

        return c;
    }
}
