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
            s.C.FillAndOutline(Foot(g), Dirt, Dirt.Scale(70));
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
        Rampart(s, g, WallParts(mask), TileUnits, RampartHeight, level, JoinStubs(mask));
    }

    // Short stubs of the strip past the tile edge on the joined sides: the top's outline treats them as more wall, so the top
    // of joined tiles shows no seam at the tile edge.
    private static List<Part> JoinStubs(int mask)
    {
        List<Part> stubs = [];
        if ((mask & 1) != 0)
        {
            stubs.Add(new Part(TileUnits, TileUnits + 2, StripFrom, StripTo, false, false));
        }

        if ((mask & 2) != 0)
        {
            stubs.Add(new Part(StripFrom, StripTo, TileUnits, TileUnits + 2, false, false));
        }

        if ((mask & 4) != 0)
        {
            stubs.Add(new Part(-2, 0, StripFrom, StripTo, false, false));
        }

        if ((mask & 8) != 0)
        {
            stubs.Add(new Part(StripFrom, StripTo, -2, 0, false, false));
        }

        return stubs;
    }

    // ---- Gate ---------------------------------------------------------------------------------------------------------------

    /// <summary>Height of the gate posts (pier tops) of a level in pixels: above the wall's stakes, so the gate reads as a gate.</summary>
    public static int GatePostHeight(int level) => RampartHeight + (level == 1 ? 10 : 12);

    // The gate runs along x over two tiles in the wall strip (units 2 to 14), so the walls beside it meet its ends flush: a
    // post (pier) at each end that closes the wall end and stands above the wall, a beam (lintel) between them and the door
    // leaves set back in the opening under it. A quarter turn mirrors the frame (the game flips it).
    private const int GateLength = 32;

    private static void Gate(Sketch s, Geo g, int level)
    {
        Box box = Box.Centred(g.Cx, g.Cy, GateLength, TileUnits);
        int postH = GatePostHeight(level);
        Rise(s, box, RampartHeight);
        if (s.Mode == Build.Frame)
        {
            BareFrame(s, box, RampartHeight);
            return;
        }

        bool done = s.Mode == Build.Done;
        int post = level == 1 ? 4 : 5;
        int doorH = RampartHeight - 2;

        // The door leaves, set two units back from both faces of the strip.
        Part door = new(post, GateLength - post, StripFrom + 2, StripTo - 2, true, false);
        Box doorBox = PartBox(g, door);
        Wall leaves = doorBox.LeftWall;
        for (int u = 0; u < leaves.Length; u++)
        {
            for (int v = 0; v < doorH; v++)
            {
                Put(s, leaves, u, v, done ? LeafAt(u, v, leaves.Length, level) : PlankAt(leaves, u, v));
            }
        }

        s.C.FillPolygon([Up(doorBox.Left, doorH), Up(doorBox.Front, doorH), Up(doorBox.Right, doorH), Up(Back(doorBox), doorH)], Attic.Shift(10));

        // The beam (lintel) between the posts, from just over the door to a little under the post tops; a dark gap over the door.
        int beamFrom = doorH + 2;
        int beamTo = postH - 3;
        Part beam = new(post, GateLength - post, StripFrom + 1, StripTo - 1, true, false);
        Box beamBox = PartBox(g, beam);
        Wall lintel = beamBox.LeftWall;
        Fill(s, lintel, 0, doorH, lintel.Length, 2, Attic);
        Rgba beamColor = level == 1 ? Plank.Scale(86) : Brick.Shift(12);
        for (int u = 0; u < lintel.Length; u++)
        {
            for (int v = beamFrom; v < beamTo; v++)
            {
                Rgba c = level == 1
                    ? beamColor.Shift((v == beamFrom ? -20 : v == beamTo - 1 ? 10 : 0) + (int)(TileArt.Hash(341, (uint)(u / 6), (uint)v) % 5) - 2)
                    : BrickAt(lintel, u, v, beamColor, 330);
                Put(s, lintel, u, v, c);
            }
        }

        Rgba beamTop = level == 1 ? Plank.Shift(14) : Brick.Shift(20);
        s.C.FillAndOutline([Up(beamBox.Left, beamTo), Up(beamBox.Front, beamTo), Up(beamBox.Right, beamTo), Up(Back(beamBox), beamTo)], beamTop, beamTop.Scale(78));
        if (done && level == 2)
        {
            // A keystone in the middle of the stone lintel.
            int mid = lintel.Length / 2;
            Fill(s, lintel, mid - 2, beamFrom, 4, beamTo - beamFrom, Brick.Shift(30));
        }

        // The two posts, the far (-x) one first; each closes the end of the wall beside it. Timber posts carry iron bands and a
        // pointed cap, stone piers their merlons.
        foreach (Part p in new Part[] { new(0, post, StripFrom, StripTo, true, true), new(GateLength - post, GateLength, StripFrom, StripTo, true, true) })
        {
            Rampart(s, g, [p], TileUnits, postH, level, [], crown: level != 1);
            if (level != 1 || !done)
            {
                continue;
            }

            Box pb = PartBox(g, p);
            foreach (Wall w in new[] { pb.LeftWall, pb.RightWall })
            {
                Fill(s, w, 0, 3, w.Length, 1, Iron);
                Fill(s, w, 0, postH - 5, w.Length, 1, Iron);
            }

            Pt apex = Up(Lerp(pb.Left, pb.Right, 1, 2), postH + 7);
            Pt[] rim = [Up(pb.Left, postH), Up(pb.Front, postH), Up(pb.Right, postH), Up(Back(pb), postH)];
            s.C.FillPolygon([rim[3], rim[0], apex], Timber.Shift(-4));
            s.C.FillPolygon([rim[3], rim[2], apex], Timber.Shift(4));
            s.C.FillPolygon([rim[0], rim[1], apex], Timber.Shift(14));
            s.C.FillPolygon([rim[1], rim[2], apex], Timber.Shift(26));
            s.C.Line(rim[1].X, rim[1].Y, apex.X, apex.Y, CutWood.Scale(80));
        }

        if (done && level == 1)
        {
            // Iron hinges and a bar across the leaves.
            foreach (int v in new[] { 2, doorH - 3 })
            {
                Fill(s, leaves, 0, v, 3, 1, Iron);
                Fill(s, leaves, leaves.Length - 3, v, 3, 1, Iron);
            }

            Fill(s, leaves, 3, doorH / 2, leaves.Length - 6, 1, Timber.Shift(-8));
        }
    }

    // Door leaves of planks four pixels wide with a dark seam in the middle and a diagonal brace each (wood), or iron bands
    // with rivets (stone level).
    private static Rgba LeafAt(int u, int v, int length, int level)
    {
        Rgba wood = level == 1 ? Rgba.Hex(0x8A6038) : DoorWood;
        Rgba c = wood.Shift((u % 4 == 0 ? -12 : 0) + (int)(TileArt.Hash(340, (uint)(u / 4), (uint)(v / 5)) % 5) - 2);
        int half = length / 2;
        if (u == half || u == half - 1)
        {
            return Attic;
        }

        if (level == 2)
        {
            return v is 2 or 3 or 9 or 10 ? (u % 5 == 2 ? Steel : Iron) : c;
        }

        int local = u < half ? u : length - 1 - u;
        return local == 1 + (v * (half - 3) / 13) ? Timber : c;
    }

    // ---- Tower --------------------------------------------------------------------------------------------------------------

    /// <summary>Height of a tower's fighting deck above the ground in pixels, per level: where its garrison stands.</summary>
    public static int TowerDeckHeight(int level) => level == 1 ? 32 : 40;

    /// <summary>Name of the anchor on a finished tower frame that gives its deck height: (0, -deck height) from the origin.</summary>
    public const string DeckAnchor = "deck";

    // The tower fills its 2x2 footprint exactly (a 32 unit square block, so the wall sleeves meet the middle of its sides) up
    // to its deck; a parapet runs round the deck: pointed stakes (wood) or merlons (stone), a pennant on the back corner. The
    // front parapet is also drawn alone as the tower's front frame (DrawTowerFront), which the game draws over the soldiers
    // standing on the deck.
    private static void Tower(Sketch s, Geo g, int level)
    {
        const int a = 32;
        Box box = Box.Centred(g.Cx, g.Cy, a, a);
        int h = TowerDeckHeight(level);
        Rise(s, box, h);
        if (s.Mode == Build.Frame)
        {
            BareFrame(s, box, h);
            return;
        }

        bool done = s.Mode == Build.Done;
        Rampart(s, g, [new Part(0, a, 0, a, true, true)], a, h, level, [], crown: false);
        if (!done)
        {
            return;
        }

        if (level == 1)
        {
            // Round logs bound by rope-and-timber bands, a heavier post at each corner, two arrow slits per face.
            foreach (Wall w in new[] { box.LeftWall, box.RightWall })
            {
                foreach (int v in new[] { 1, 14, h - 4 })
                {
                    Fill(s, w, 0, v, a, 2, Timber);
                }

                Slit(s, w, 9, 18);
                Slit(s, w, 22, 18);
            }

            Fill(s, box.LeftWall, 0, 0, 3, h, Timber.Shift(8));
            Fill(s, box.RightWall, a - 3, 0, 3, h, Timber.Shift(8));
            Fill(s, box.RightWall, 0, 0, 3, h, Timber.Shift(-6));
        }
        else
        {
            foreach (Wall w in new[] { box.LeftWall, box.RightWall })
            {
                Fill(s, w, 0, 0, a, 3, Brick.Scale(70));
                Fill(s, w, 0, h - 5, a, 2, Brick.Shift(18));
                Slit(s, w, 9, 22);
                Slit(s, w, 22, 22);
            }

            Fill(s, box.LeftWall, 12, 0, 8, 11, Attic);
            Fill(s, box.LeftWall, 13, 11, 6, 1, Brick.Shift(30));
        }

        // The deck: boards (wood) or flagstones (stone) inside a dark rim.
        Pt[] deck = [Up(box.Left, h), Up(box.Front, h), Up(box.Right, h), Up(Back(box), h)];
        DeckPattern(s.C, deck, level);

        // The back parapet (along the far edges), a pennant at the back corner, then the front parapet.
        Crown(s, new Wall(box.Left, a, false), a, h, level, back: true);
        Crown(s, new Wall(Back(box), a, true), 0, h, level, back: true);
        Pt pole = Up(Back(box), h);
        Flag(s.C, pole, level == 1 ? 14 : 18, Banner);
        TowerFront(s, box, h, level);
    }

    // The parapet over the two front faces of the tower at deck height h.
    private static void TowerFront(Sketch s, Box box, int h, int level)
    {
        Crown(s, box.LeftWall, 0, h, level, back: true);
        Crown(s, box.RightWall, 0, h, level, back: true);
    }

    /// <summary>
    /// The front parapet of a finished tower alone, on a frame of the tower's size and origin: the game draws it over the
    /// soldiers on the deck (ADR 0010, «Стены, ворота, башня»), so they stand inside the parapet.
    /// </summary>
    public static Canvas DrawTowerFront(BuildingSpec b, int level)
    {
        if (b.Id != "tower")
        {
            throw new ArgumentException($"No front frame for {b.Id}.");
        }

        Geo g = new(b);
        Sketch s = new(new Canvas(g.W, g.H), Build.Done);
        TowerFront(s, Box.Centred(g.Cx, g.Cy, 32, 32), TowerDeckHeight(level), level);
        return s.C;
    }

    /// <summary>Frame id of the front parapet frame of a finished tower level: <c>tower_l1_s3_front</c>.</summary>
    public static string FrontFrameId(string building, int level) => $"{FrameId(building, level, Stages - 1)}_front";

    private static void DeckPattern(Canvas c, Pt[] deck, int level)
    {
        Canvas mask = new(c.Width, c.Height);
        Rgba top = level == 1 ? Plank.Shift(4) : Brick.Shift(10);
        mask.FillPolygon(deck, top);
        for (int y = 0; y < mask.Height; y++)
        {
            for (int x = 0; x < mask.Width; x++)
            {
                if (!mask.IsSet(x, y))
                {
                    continue;
                }

                // Boards along the screen diagonal (a seam every 4 px); flagstones in a staggered grid.
                int d = (x / 2) + y;
                Rgba px = level == 1
                    ? top.Shift(((d / 4) % 2 == 0 ? 0 : -8) + (d % 4 == 0 ? -16 : 0))
                    : top.Shift((((x / 6) + (y / 3)) % 2 == 0 ? 0 : -7) + ((x % 6 == 0 || y % 3 == 0) ? -14 : 0));
                bool rim = !mask.IsSet(x - 1, y) || !mask.IsSet(x + 1, y) || !mask.IsSet(x, y - 1) || !mask.IsSet(x, y + 1);
                c.Set(x, y, rim ? top.Scale(70) : px);
            }
        }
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

    // Screen point of the ground corner (lx, ly) of a footprint (even sums only: half pixels do not exist); the top corner
    // (0, 0) lies (Tw - Th) * 8 pixels left of the footprint centre.
    private static Pt Ground(Geo g, int lx, int ly) => new(g.Cx - (8 * (g.Tw - g.Th)) + lx - ly, g.Cy - g.Hh + ((lx + ly) / 2));

    private static Box PartBox(Geo g, Part p) => new(Ground(g, p.X1, p.Y1), p.X1 - p.X0, p.Y1 - p.Y0);

    // Draws the parts back to front as one solid of height h: the faces pixel by pixel, then the tops as one surface (so
    // joined parts show no seam and the outline runs only round the outside), then the stakes or merlons on the free faces.
    // `depth` is the footprint's extent along y: it keeps the pattern on the +x faces in step from tile to tile.
    private static void Rampart(Sketch s, Geo g, IReadOnlyList<Part> parts, int depth, int h, int level, IReadOnlyList<Part> stubs, bool crown = true)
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
        RampartTop(s, g, parts, stubs, h, top);
        if (!done || !crown)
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

    // The top surface of all parts at height h with a one pixel outline round the silhouette; the edge over a face catches
    // light. The stubs (beyond the joined tile edges) are not painted but count as top for the outline.
    private static void RampartTop(Sketch s, Geo g, IReadOnlyList<Part> parts, IReadOnlyList<Part> stubs, int h, Rgba top)
    {
        Canvas mask = new(s.C.Width, s.C.Height);
        Canvas whole = new(s.C.Width, s.C.Height);
        foreach (Part part in parts)
        {
            Box box = PartBox(g, part);
            Pt[] poly = [Up(box.Left, h), Up(box.Front, h), Up(box.Right, h), Up(Back(box), h)];
            mask.FillPolygon(poly, top);
            whole.FillPolygon(poly, top);
        }

        foreach (Part stub in stubs)
        {
            Box box = PartBox(g, stub);
            whole.FillPolygon([Up(box.Left, h), Up(box.Front, h), Up(box.Right, h), Up(Back(box), h)], top);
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
                if (!whole.IsSet(x, y + 1))
                {
                    c = s.C.IsSet(x, y + 1) ? top.Shift(16) : top.Scale(78);
                }
                else if (!whole.IsSet(x, y - 1) || !whole.IsSet(x - 1, y) || !whole.IsSet(x + 1, y))
                {
                    c = top.Scale(78);
                }

                s.C.Set(x, y, c);
            }
        }
    }

    // Stakes (level 1) or merlons (level 2) above a free face; `from` is the pattern column of its first pixel. A back crown
    // (the far edges of a tower deck) has no arrow slits.
    private static void Crown(Sketch s, Wall w, int from, int h, int level, bool back = false)
    {
        if (level == 1)
        {
            Stakes(s, w, from, h);
        }
        else
        {
            Merlons(s, w, from, h);
            for (int u = 0; !back && u < w.Length; u++)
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
