namespace ArtGen;

// M4 slice C4 (ADR 0014), joined into rampart lines by ADR 0010 «Стены: автосоединение»: wall, gate, tower and wall stairs share
// one style per level (level 1 a log palisade with pointed stakes, level 2 brick with merlons). A wall tile is a post in the
// middle of its tile with sleeves towards the neighbours it joins (one frame per neighbour mask), so a row of tiles reads as one
// wall; a gate is the same strip two tiles long with a door, a tower fills its whole 2x2 footprint, and the stairs are three
// wooden treads climbing one height step towards the wall they lean on.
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

    // ---- Wall: a post with sleeves ------------------------------------------------------------------------------------------

    /// <summary>Number of neighbour masks of a wall tile (bits: +x, +y, -x, -y; see <c>FortificationConnections</c> in the Core).</summary>
    public const int WallMasks = 16;

    /// <summary>Construction stages that have a frame per neighbour mask (scaffolding and finished); earlier stages share the plain frame.</summary>
    public static readonly IReadOnlyList<int> MaskedStages = [2, 3];

    /// <summary>The four sides wall stairs can lean on, as the bit index of the mask: 0 +x, 1 +y, 2 -x, 3 -y.</summary>
    public const int StairSides = 4;

    // The wall strip stands in the middle of its 16 unit tile: units 2 to 14 on both axes, so a lone wall is a 12x12 post and
    // joined sides are sleeves that run out to the tile edge.
    private const int TileUnits = 16;
    private const int StripFrom = 2;
    private const int StripTo = 14;

    /// <summary>Frame id of a wall tile with the neighbour <paramref name="mask"/> (1 to 15): <c>wall_l1_s3_m5</c>.</summary>
    public static string MaskedFrameId(string building, int level, int stage, int mask) => $"{FrameId(building, level, stage)}_m{mask}";

    /// <summary>Frame id of wall stairs leaning on <paramref name="side"/> (0 +x, 1 +y, 2 -x, 3 -y): <c>wall_stairs_l1_s3_d2</c>.</summary>
    public static string StairsFrameId(int level, int stage, int side) => $"{FrameId("wall_stairs", level, stage)}_d{side}";

    /// <summary>One wall tile of a finished (stage 3) or scaffolded (stage 2) wall whose neighbours sit on the sides of <paramref name="mask"/>.</summary>
    public static Canvas DrawWall(BuildingSpec b, int level, int stage, int mask)
    {
        if (b.Id != "wall" || stage is not (2 or 3) || mask is < 0 or >= WallMasks)
        {
            throw new ArgumentException($"No masked frame for {b.Id} stage {stage} mask {mask}.");
        }

        Geo g = new(b);
        Sketch s = new(new Canvas(g.W, g.H), stage == 2 ? Build.Shell : Build.Done);
        WallPiece(s, g, level, mask);
        return stage == 2 ? Scaffold(s) : s.C;
    }

    /// <summary>A stage of wall stairs that climb towards the wall on <paramref name="side"/> (0 +x, 1 +y, 2 -x, 3 -y).</summary>
    public static Canvas DrawStairs(BuildingSpec b, int level, int stage, int side)
    {
        if (b.Id != "wall_stairs" || side is < 0 or >= StairSides)
        {
            throw new ArgumentException($"No stairs frame for {b.Id} side {side}.");
        }

        // The wall lies on a back side (-x, -y) or a front side (+x, +y); a +y or -y side is the mirror image of +x or -x.
        bool mirrored = side is 1 or 3;
        bool wallBehind = side is 2 or 3;
        Geo g = new(b);
        Sketch Make(Build mode)
        {
            Sketch s = new(new Canvas(g.W, g.H), mode);
            s.C.FillAndOutline(Diamond(g.Cx, g.Cy, g.Hw, g.Hh), Dirt, Dirt.Scale(70));
            Stairs(s, g, wallBehind);
            return s;
        }

        Sketch done = Make(Build.Done);
        Canvas frame = stage switch
        {
            0 => Staked(done.C, g),
            1 => Planks(b, Crop(Make(Build.Frame).C, 2), g),
            2 => Scaffold(Make(Build.Shell)),
            _ => done.C,
        };
        return mirrored ? frame.FlippedX() : frame;
    }

    private static void Wall1x1(Sketch s, Geo g, int level)
    {
        if (s.Mode == Build.Frame)
        {
            Box box = TileBox(g);
            Rise(s, box, RampartHeight);
            BareFrame(s, box, RampartHeight);
            return;
        }

        WallPiece(s, g, level, 0);
    }

    // The ground footprint parts of a wall tile, back to front: sleeves on the back sides first, the post, then the front sleeves.
    private static List<Part> WallParts(int mask)
    {
        List<Part> parts = [];
        if ((mask & 4) != 0)
        {
            parts.Add(new Part(0, StripFrom, StripFrom, StripTo, true, false));
        }

        if ((mask & 8) != 0)
        {
            parts.Add(new Part(StripFrom, StripTo, 0, StripFrom, false, true));
        }

        parts.Add(new Part(StripFrom, StripTo, StripFrom, StripTo, (mask & 2) == 0, (mask & 1) == 0));
        if ((mask & 1) != 0)
        {
            parts.Add(new Part(StripTo, TileUnits, StripFrom, StripTo, true, true));
        }

        if ((mask & 2) != 0)
        {
            parts.Add(new Part(StripFrom, StripTo, StripTo, TileUnits, true, true));
        }

        return parts;
    }

    private static void WallPiece(Sketch s, Geo g, int level, int mask)
    {
        Rise(s, TileBox(g), RampartHeight);
        Rampart(s, g, WallParts(mask), TileUnits, RampartHeight, level);
    }

    // ---- Gate ---------------------------------------------------------------------------------------------------------------

    private static void Gate(Sketch s, Geo g, int level)
    {
        Box box = Box.Centred(g.Cx, g.Cy, 32, 16);
        Rise(s, box, RampartHeight);
        if (s.Mode == Build.Frame)
        {
            BareFrame(s, box, RampartHeight);
            return;
        }

        // The same 12 unit strip as the wall, the full two tiles long, so the ends meet the sleeves of the walls beside it.
        Part strip = new(0, 32, StripFrom, StripTo, true, true);
        Rampart(s, g, [strip], TileUnits, RampartHeight, level);
        bool done = s.Mode == Build.Done;
        Wall face = PartBox(g, strip).LeftWall;
        if (level == 1)
        {
            // Timber frame: two posts and a lintel round a door of two plank leaves.
            Fill(s, face, 0, 0, 4, RampartHeight + 3, Timber);
            Fill(s, face, 28, 0, 4, RampartHeight + 3, Timber);
            Fill(s, face, 4, 12, 24, 4, Timber.Shift(10));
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

    // ---- Tower --------------------------------------------------------------------------------------------------------------

    private static void Tower(Sketch s, Geo g, int level)
    {
        const int a = 32;
        Box box = Box.Centred(g.Cx, g.Cy, a, a);
        int h = level == 1 ? 28 : 36;
        Rise(s, box, h);
        if (s.Mode == Build.Frame)
        {
            BareFrame(s, box, h);
            return;
        }

        bool done = s.Mode == Build.Done;
        Rampart(s, g, [new Part(0, a, 0, a, true, true)], a, h, level);
        if (level == 1)
        {
            if (done)
            {
                // Round logs bound by rope-and-timber bands, a heavier post at each corner, an arrow slit and a lookout on top.
                foreach (Wall w in new[] { box.LeftWall, box.RightWall })
                {
                    foreach (int v in new[] { 1, 13, h - 4 })
                    {
                        Fill(s, w, 0, v, a, 2, Timber);
                    }
                }

                Fill(s, box.LeftWall, 0, 0, 3, h, Timber.Shift(8));
                Fill(s, box.RightWall, a - 3, 0, 3, h, Timber.Shift(8));
                Fill(s, box.RightWall, 0, 0, 3, h, Timber.Shift(-6));
                Slit(s, box.LeftWall, 14, 16);
                Slit(s, box.RightWall, 14, 16);
                Gallery(s, new Box(Up(new Pt(box.Front.X, box.Front.Y - 3), h), a - 6, a - 6));
            }

            return;
        }

        if (!done)
        {
            return;
        }

        Fill(s, box.LeftWall, 0, 0, a, 3, Brick.Scale(70));
        Fill(s, box.RightWall, 0, 0, a, 3, Brick.Scale(70));
        Slit(s, box.LeftWall, 14, 20);
        Slit(s, box.LeftWall, 22, 20);
        Slit(s, box.RightWall, 14, 20);
        Slit(s, box.RightWall, 14, 28);
        Fill(s, box.LeftWall, 12, 0, 8, 11, Attic);
        Fill(s, box.LeftWall, 13, 11, 6, 1, Brick.Shift(30));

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

    // Open wooden gallery on top of a timber tower: a floor course, four corner posts and a hipped shingle roof. The floor box
    // is the footprint of the gallery at the tower's rim height.
    private static void Gallery(Sketch s, Box floor)
    {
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

    // ---- Stairs -------------------------------------------------------------------------------------------------------------

    // Three wooden treads climbing one height step. With the wall behind (on a back side) the highest tread is at the back;
    // with the wall in front the highest one is at the front, hiding the lower ones.
    private static void Stairs(Sketch s, Geo g, bool wallBehind)
    {
        Box tile = TileBox(g);
        Rise(s, tile, StairHeight);
        if (s.Mode == Build.Frame)
        {
            BareFrame(s, tile, StairHeight);
            return;
        }

        int[] heights = wallBehind ? [StairHeight, 5, 2] : [2, 5, StairHeight];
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
        Pt a = new(tile.Left.X + 1, tile.Left.Y + 1);
        Pt b = new(tile.Front.X - 1, tile.Front.Y - 1);
        int hA = heights[0];
        int hB = heights[2];
        const int post = 9;
        Pt tipA = Up(a, hA + post);
        Pt tipB = Up(b, hB + post);
        s.C.Line(a.X, a.Y - hA, tipA.X, tipA.Y, Timber);
        s.C.Line(b.X, b.Y - hB, tipB.X, tipB.Y, Timber);
        s.C.Line(tipA.X, tipA.Y, tipB.X, tipB.Y, CutWood);
    }

    // ---- Rampart renderer ---------------------------------------------------------------------------------------------------

    // A box of a rampart on the ground, in units of the footprint (a tile is 16 units; x runs to the right and down on screen,
    // y to the left and down). LeftFace is the face towards +y, RightFace the one towards +x; faces that another part hides
    // or that join a neighbour are left out.
    private readonly record struct Part(int X0, int X1, int Y0, int Y1, bool LeftFace, bool RightFace);

    // Screen point of the ground corner (lx, ly) of a footprint (even sums only: half pixels do not exist).
    private static Pt Ground(Geo g, int lx, int ly) => new(g.Cx + lx - ly, g.Cy - g.Hh + ((lx + ly) / 2));

    private static Box PartBox(Geo g, Part p) => new(Ground(g, p.X1, p.Y1), p.X1 - p.X0, p.Y1 - p.Y0);

    // Draws the parts back to front as one solid of height h: the faces pixel by pixel, then the tops as one surface (so
    // joined parts show no seam and the outline runs only round the outside), then the stakes or merlons on the free faces.
    // `depth` is the footprint's extent along y: it keeps the pattern on the +x faces in step from tile to tile.
    private static void Rampart(Sketch s, Geo g, IReadOnlyList<Part> parts, int depth, int h, int level)
    {
        bool done = s.Mode == Build.Done;
        Func<Wall, int, int, Rgba> face = level == 1
            ? (w, p, v) => done ? LogAt(w, p, v) : PlankAt(w, p, v)
            : (w, p, v) => done ? BrickAt(w, p, v, Brick, 320) : RoughAt(w, p, v, Brick);
        foreach (Part part in parts)
        {
            Box box = PartBox(g, part);
            if (part.LeftFace)
            {
                Wall w = box.LeftWall;
                for (int u = 0; u < w.Length; u++)
                {
                    for (int v = 0; v < h; v++)
                    {
                        Put(s, w, u, v, face(w, part.X0 + u, v));
                    }
                }
            }

            if (part.RightFace)
            {
                Wall w = box.RightWall;
                int offset = depth - part.Y1;
                for (int u = 0; u < w.Length; u++)
                {
                    for (int v = 0; v < h; v++)
                    {
                        Put(s, w, u, v, face(w, offset + u, v).Scale(u == 0 && part.LeftFace ? 72 : 100));
                    }
                }
            }
        }

        Rgba top = level == 1 ? Plank.Shift(6) : Brick.Shift(4);
        RampartTop(s, g, parts, h, top);
        if (!done)
        {
            return;
        }

        foreach (Part part in parts)
        {
            Box box = PartBox(g, part);
            if (part.LeftFace)
            {
                Crown(s, box.LeftWall, part.X0, h, level);
            }

            if (part.RightFace)
            {
                Crown(s, box.RightWall, depth - part.Y1, h, level);
            }
        }
    }

    // The top surface of all parts at height h with a one pixel outline round the silhouette; the edge over a face catches light.
    private static void RampartTop(Sketch s, Geo g, IReadOnlyList<Part> parts, int h, Rgba top)
    {
        Canvas mask = new(s.C.Width, s.C.Height);
        foreach (Part part in parts)
        {
            Box box = PartBox(g, part);
            mask.FillPolygon([Up(box.Left, h), Up(box.Front, h), Up(box.Right, h), Up(Back(box), h)], top);
        }

        for (int y = 0; y < mask.Height; y++)
        {
            for (int x = 0; x < mask.Width; x++)
            {
                if (!mask.IsSet(x, y))
                {
                    continue;
                }

                Rgba c = top.Shift((int)(TileArt.Hash(314, (uint)x, (uint)y) % 5) - 2);
                if (!mask.IsSet(x, y + 1))
                {
                    c = s.C.IsSet(x, y + 1) ? top.Shift(16) : top.Scale(78);
                }
                else if (!mask.IsSet(x, y - 1) || !mask.IsSet(x - 1, y) || !mask.IsSet(x + 1, y))
                {
                    c = top.Scale(78);
                }

                s.C.Set(x, y, c);
            }
        }
    }

    // Stakes (level 1) or merlons (level 2) above a free face; `from` is the pattern column of its first pixel.
    private static void Crown(Sketch s, Wall w, int from, int h, int level)
    {
        if (level == 1)
        {
            Stakes(s, w, from, h);
        }
        else
        {
            Merlons(s, w, from, h);
            for (int u = 0; u < w.Length; u++)
            {
                if ((from + u) % TileUnits == 6)
                {
                    Slit(s, w, u, 6);
                }
            }
        }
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

    // Vertical logs four pixels wide (so the pattern repeats every tile) with a dark gap, two rope bands.
    private static Rgba LogAt(Wall w, int u, int v)
    {
        int idx = (u / 4) + (w.Left ? 50 : 0);
        Rgba c = PalisadeLog.Shift((int)(TileArt.Hash(310, (uint)idx, 0) % 11) - 3);
        if (u % 4 == 3)
        {
            c = c.Scale(66);
        }
        else if (u % 4 == 0)
        {
            c = c.Shift(8);
        }

        return v is 5 or 11 ? Timber.Shift(6) : v == 0 ? c.Scale(75) : c;
    }

    // Plain boards with horizontal seams (an unfinished stage).
    private static Rgba PlankAt(Wall w, int u, int v)
    {
        Rgba c = Plank.Shift((int)(TileArt.Hash(311, (uint)(u / 4 + (w.Left ? 20 : 0)), (uint)(v / 3)) % 9) - 4);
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

    // Pointed stakes above a log wall: every log ends in a point of its own height. `from` is the pattern column of the wall's first pixel.
    private static void Stakes(Sketch s, Wall w, int from, int h)
    {
        for (int u = 0; u < w.Length; u++)
        {
            int p = from + u;
            if (p % 4 == 3)
            {
                continue;
            }

            int extra = 6 + (int)(TileArt.Hash(313, (uint)(p / 4), 1) % 3);
            int rows = p % 4 == 1 ? extra : extra - 3;
            for (int k = 0; k < rows; k++)
            {
                Rgba c = LogAt(w, p, h - 2);
                Put(s, w, u, h + k, k == rows - 1 ? CutWood : c);
            }
        }
    }

    // Square merlons along the rim of a stone wall, four pixels wide with four-pixel gaps (the pattern repeats every tile).
    private static void Merlons(Sketch s, Wall w, int from, int h)
    {
        for (int u = 0; u < w.Length; u++)
        {
            int p = from + u;
            if ((p / 4) % 2 != 0)
            {
                continue;
            }

            for (int k = 0; k < 4; k++)
            {
                Rgba c = BrickAt(w, p, h - 1 + k, Brick.Shift(14), 321);
                Put(s, w, u, h + k, k == 3 ? c.Shift(26) : c);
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
