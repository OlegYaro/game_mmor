namespace ArtGen;

// The M3b buildings: town hall (three levels), mine, smelter, forge, windmill, bakery and wheat field. They reuse the
// half-timbered toolkit of BuildingArt.cs (Box, Wall, Facade, Gable, Roof, StoneStack) and add a few silhouette details
// each, so that every one reads from its outline alone.
public static partial class BuildingArt
{
    private static readonly Rgba Slate = Rgba.Hex(0x5C6270);
    private static readonly Rgba BlueTile = Rgba.Hex(0x4C6590);
    private static readonly Rgba BrownTile = Rgba.Hex(0x7B5638);
    private static readonly Rgba Ember = Rgba.Hex(0xE8641B);
    private static readonly Rgba Flame = Rgba.Hex(0xFFD23F);
    private static readonly Rgba Soot = Rgba.Hex(0x1C1511);
    private static readonly Rgba Gold = Rgba.Hex(0xE2C060);
    private static readonly Rgba Turf = Rgba.Hex(0x6FAA4E);
    private static readonly Rgba Banner = Rgba.Hex(0xC23B3B);
    private static readonly Rgba Sack = Rgba.Hex(0xDCCB9C);
    private static readonly Rgba Straw = Rgba.Hex(0xD8B84E);

    // ---- Shared pieces --------------------------------------------------------------------------------------------

    // A half-timbered cottage body: back slope, both facades, the gable and the front slope; reports body and wall height.
    // `brick` lays the footing (a masonry ground floor when it is 6 px or more) in brick.
    private static Roof Cottage(Sketch s, Box box, int h, int roofH, Rgba tile, int footing, Storey[] left, Opening? gable, Storey[] right, bool brick = false)
    {
        Roof roof = Roof.Of(box, h, roofH);
        s.Body = box;
        s.WallH = h;
        BackSlope(s, roof, tile);
        Facade(s, box.LeftWall, footing, left, brick);
        Gable(s, box.LeftWall, h, roofH, gable);
        Facade(s, box.RightWall, footing, right, brick);
        FrontSlope(s, roof, tile);
        return roof;
    }

    // The back corner of a box's ground rectangle.
    private static Pt BackOf(Box box) => new(box.Left.X + box.B, box.Left.Y - (box.B / 2));

    // The centre of the top face of a box of height h.
    private static Pt TopCentre(Box box, int h) => Lerp(Up(box.Front, h), Up(BackOf(box), h), 1, 2);

    // A flat top face of a box of height h.
    private static void Slab(Canvas c, Box box, int h, Rgba color) =>
        c.FillAndOutline([Up(box.Left, h), Up(box.Front, h), Up(box.Right, h), Up(BackOf(box), h)], color, color.Scale(65));

    // A solid stone wall of height h in staggered courses; a bare frame (s1) keeps only the footing courses and the end posts.
    private static void Masonry(Sketch s, Wall w, int h)
    {
        int solid = s.Mode == Build.Frame ? 2 : h;
        for (int u = 0; u < w.Length; u++)
        {
            for (int v = 0; v < solid; v++)
            {
                Put(s, w, u, v, FootingAt(u, v, h));
            }
        }

        if (s.Mode == Build.Frame)
        {
            foreach (int u in new[] { 0, w.Length - 1 })
            {
                for (int v = 2; v < h; v++)
                {
                    Put(s, w, u, v, Timber);
                }
            }
        }
    }

    // A rough rock face: boulder-sized patches of grey with a lit top row.
    private static void RockFace(Sketch s, Wall w, int h)
    {
        int solid = s.Mode == Build.Frame ? 2 : h;
        for (int u = 0; u < w.Length; u++)
        {
            for (int v = 0; v < solid; v++)
            {
                uint cell = TileArt.Hash(320, (uint)((u + (((v / 4) % 2) * 3)) / 5), (uint)(v / 4));
                Rgba c = Stone.Shift((int)(cell % 21) - 12);
                if ((u + (((v / 4) % 2) * 3)) % 5 == 0 || v % 4 == 0)
                {
                    c = c.Shift(-14);
                }

                Put(s, w, u, v, v == h - 1 ? c.Shift(16) : c);
            }
        }
    }

    // A hearth opening with an arched top: iron frame, an ember bed and a bright core. Drawn on a wall, so it is shaded on a left one.
    private static void Firebox(Sketch s, Wall w, int u0, int width, int height)
    {
        for (int du = 0; du < width; du++)
        {
            for (int v = 0; v < height; v++)
            {
                bool corner = v == height - 1 && (du == 0 || du == width - 1);
                if (corner)
                {
                    continue;
                }

                bool frame = du == 0 || du == width - 1 || v == height - 1;
                Rgba c;
                s.C.Tag = frame ? Glow.None : Glow.Fire;
                if (frame)
                {
                    c = Steel.Scale(48);
                }
                else if (v < 2 || (v == 2 && du % 2 == 0))
                {
                    c = Flame;
                }
                else
                {
                    c = v < height / 2 ? Ember : Ember.Scale(65);
                }

                Put(s, w, u0 + du, v, c);
                s.C.Tag = Glow.None;
            }
        }
    }

    // A cloth or tile awning over wall columns [u0, u1] at height v, pushed `depth` px out; colours alternate every 2 columns.
    private static void Awning(Sketch s, Wall w, int u0, int u1, int v, int depth, Rgba a, Rgba b)
    {
        if (s.Mode != Build.Done)
        {
            return;
        }

        for (int u = u0; u <= u1; u++)
        {
            Rgba c = ((u - u0) / 2) % 2 == 0 ? a : b;
            for (int k = 0; k <= depth; k++)
            {
                Pt p = w.Out(w.At(u, v), k);
                s.C.Set(p.X, p.Y, k == depth ? c.Scale(70) : c.Shift(k * 4));
                s.C.Set(p.X, p.Y - 1, c.Shift(14));
            }
        }
    }

    // A pole with a pennant (the pole base at `foot`, `height` px tall), flying to the right.
    private static void Flag(Canvas c, Pt foot, int height, Rgba cloth)
    {
        Pt tip = Up(foot, height);
        c.Line(foot.X, foot.Y, tip.X, tip.Y, Timber);
        c.Set(tip.X, tip.Y - 1, Gold);
        const int length = 9;
        for (int i = 0; i < length; i++)
        {
            int wave = (i % 4) < 2 ? 0 : 1;
            int tall = 5 - (i / 2);
            c.FillRect(tip.X + 1 + i, tip.Y + wave, 1, Math.Max(1, tall), i % 2 == 0 ? cloth : cloth.Shift(-16));
        }
    }

    private static void Clock(Canvas c, Pt centre)
    {
        Disc(c, centre, 3, Plaster.Shift(12), Timber);
        c.Set(centre.X, centre.Y - 1, Timber);
        c.Set(centre.X, centre.Y - 2, Timber);
        c.Set(centre.X + 1, centre.Y, Timber);
    }

    // A stone anvil on a stump (x is the centre, y the ground), with a few sparks.
    private static void Anvil(Canvas c, int x, int y)
    {
        c.FillRect(x - 3, y - 4, 6, 4, Bark);
        c.FillRect(x - 3, y - 4, 6, 1, Bark.Shift(22));
        c.FillRect(x - 4, y - 8, 9, 2, Steel);
        c.FillRect(x - 4, y - 8, 9, 1, Steel.Shift(24));
        c.FillRect(x - 2, y - 6, 5, 2, Steel.Scale(62));
        c.FillRect(x + 5, y - 8, 2, 1, Steel.Scale(85));
        c.Set(x - 1, y - 10, Flame);
        c.Set(x + 2, y - 11, Ember);
        c.Set(x - 3, y - 12, Flame);
    }

    // ---- Town hall ------------------------------------------------------------------------------------------------

    // A civic hall that grows: level I a broad single-storey hall, II two storeys with dormers and a clock in the gable,
    // III a taller hall with a belfry on the ridge. A wide door with a hood and steps, a flag on the gable end.
    private static void TownHall(Sketch s, Geo g, int level)
    {
        (int a, int b, int h, int footing, int roofH) = level switch
        {
            1 => (26, 34, 14, 3, 12),
            2 => (28, 38, 24, 4, 15),
            3 => (30, 44, 28, 5, 16),
            _ => throw new ArgumentOutOfRangeException(nameof(level)),
        };
        Box box = Box.Centred(g.Cx, g.Cy - 2, a, b);
        int doorU = (b / 2) - 3;
        Opening door = new(Hole.Door, doorU, 0, 6, level == 1 ? 10 : 9);
        Storey[] left;
        Storey[] right;
        switch (level)
        {
            case 1:
                left = [new Storey(0, h, [new Opening(Hole.Window, 11, 5, 4, 5)])];
                right = [new Storey(0, h, [new Opening(Hole.Window, 4, 5, 4, 5), door, new Opening(Hole.Window, b - 8, 5, 4, 5)])];
                break;
            case 2:
                left = [new Storey(0, 12, [new Opening(Hole.Window, 12, 4, 4, 5)]), new Storey(12, h, [new Opening(Hole.Window, 12, 15, 4, 6)])];
                right = [new Storey(0, 12, [new Opening(Hole.Window, 4, 4, 4, 5), door, new Opening(Hole.Window, b - 8, 4, 4, 5)]),
                    new Storey(12, h, [new Opening(Hole.Window, 4, 15, 4, 6), new Opening(Hole.Window, 12, 15, 4, 6), new Opening(Hole.Window, b - 16, 15, 4, 6), new Opening(Hole.Window, b - 8, 15, 4, 6)])];
                break;
            default:
                left = [new Storey(0, 14, [new Opening(Hole.Window, 13, 5, 4, 6)]), new Storey(14, h, [new Opening(Hole.Window, 13, 17, 4, 7)])];
                right = [new Storey(0, 14, [new Opening(Hole.Window, 4, 5, 4, 6), new Opening(Hole.Window, 12, 5, 4, 6), door, new Opening(Hole.Window, b - 16, 5, 4, 6), new Opening(Hole.Window, b - 8, 5, 4, 6)]),
                    new Storey(14, h, [new Opening(Hole.Window, 4, 17, 4, 7), new Opening(Hole.Window, 12, 17, 4, 7), new Opening(Hole.Window, 20, 17, 4, 7), new Opening(Hole.Window, 28, 17, 4, 7), new Opening(Hole.Window, 36, 17, 4, 7)])];
                break;
        }

        Opening? gable = level == 1 ? new Opening(Hole.Loft, (a / 2) - 1, h + 3, 2, 3) : null;
        Roof roof = Cottage(s, box, h, roofH, RoofTile, footing, left, gable, right);
        if (level >= 2)
        {
            Jetty(s, box.LeftWall, level == 2 ? 12 : 14);
            Jetty(s, box.RightWall, level == 2 ? 12 : 14);
        }

        // The hood over the door and a wide flight of steps.
        Awning(s, box.RightWall, doorU - 2, doorU + 7, door.H + 1, 3, RoofTile, RoofTile.Shift(-10));
        if (s.Mode != Build.Frame)
        {
            Step(s, box.RightWall, doorU - 3, doorU + 8, Footing.Shift(18));
        }

        if (level >= 2)
        {
            Dormer(s, roof, 6, 40);
            Dormer(s, roof, level == 2 ? 24 : 30, 40);
            if (s.Mode == Build.Done)
            {
                Clock(s.C, box.LeftWall.At(a / 2, h + (roofH * 2 / 5)));
            }
        }

        Chimney(s, roof, b * 3 / 4, 7);
        if (s.Mode != Build.Done)
        {
            return;
        }

        if (level == 3)
        {
            Belfry(s.C, roof.RidgeAt(b / 2));
        }

        Flag(s.C, roof.RidgeAt(2), 10 + (2 * level), Banner);
    }

    // A small belfry on the ridge: plaster stage with two arched openings and a bell, under a tiled spire with a vane.
    private static void Belfry(Canvas c, Pt p)
    {
        const int width = 10;
        const int body = 11;
        int x = p.X - (width / 2);
        c.FillRect(x, p.Y - body, width / 2, body + 3, Plaster.Scale(80));
        c.FillRect(x + (width / 2), p.Y - body, width / 2, body + 3, Plaster);
        foreach (int post in new[] { x, x + (width / 2) - 1, x + width - 1 })
        {
            c.FillRect(post, p.Y - body, 1, body + 3, Timber);
        }

        c.FillRect(x, p.Y - body, width, 1, Timber);
        c.FillRect(x + 1, p.Y - body + 2, 3, 6, Attic);
        c.FillRect(x + 6, p.Y - body + 2, 3, 6, Attic);
        c.Set(x + 2, p.Y - body + 4, Gold);
        c.Set(x + 7, p.Y - body + 4, Gold);
        int eave = p.Y - body - 1;
        c.FillPolygon([new Pt(x - 2, eave + 1), new Pt(p.X, eave - 12), new Pt(p.X, eave + 2)], RoofTile.Scale(78));
        c.FillPolygon([new Pt(p.X, eave - 12), new Pt(x + width + 1, eave + 1), new Pt(p.X, eave + 2)], RoofTile);
        c.Line(p.X, eave - 12, p.X, eave - 16, Timber);
        c.Set(p.X, eave - 17, Gold);
    }

    // ---- Mine -----------------------------------------------------------------------------------------------------

    // A rock-faced hillside with a timbered portal, rails and a loaded cart; a turf-topped mound carries a timber headframe
    // with a pulley wheel and a bucket, and a rubble heap with copper ore lies by the foot.
    private static void Mine(Sketch s, Geo g)
    {
        const int side = 20;
        const int rock = 16;
        const int portalU = 6;
        const int portalW = 8;
        const int portalH = 9;
        Box box = Box.Centred(g.Cx, g.Cy - 1, side, side);
        s.Body = box;
        s.WallH = rock;
        Wall front = box.RightWall;
        RockFace(s, box.LeftWall, rock);
        RockFace(s, front, rock);
        Pt top = TopCentre(box, rock);
        if (s.Mode != Build.Frame)
        {
            Slab(s.C, box, rock, Turf.Scale(88));
            s.C.FillEllipse(top.X - 19, top.Y - 11, 38, 18, Turf.Scale(82));
            s.C.FillEllipse(top.X - 17, top.Y - 11, 32, 14, Turf.Scale(94));
            s.C.FillEllipse(top.X - 13, top.Y - 11, 22, 9, Turf);
            s.C.FillEllipse(top.X - 10, top.Y - 11, 9, 3, Turf.Shift(18));
            for (int u = portalU; u < portalU + portalW; u++)
            {
                for (int v = 0; v < portalH; v++)
                {
                    Put(s, front, u, v, u == portalU || v == portalH - 1 ? Soot.Shift(10) : Soot);
                }
            }

            Put(s, front, portalU + 1, 6, Gold);
        }

        // Timber portal: two posts and a double lintel.
        for (int v = 0; v <= portalH; v++)
        {
            Put(s, front, portalU - 1, v, Wood.Shift(14));
            Put(s, front, portalU + portalW, v, Wood);
        }

        for (int u = portalU - 2; u <= portalU + portalW + 1; u++)
        {
            Put(s, front, u, portalH + 1, Timber);
            Put(s, front, u, portalH + 2, Wood.Shift(10));
        }

        // Headframe: an A-frame on the mound with a crossbar, pulley wheel, rope and bucket.
        Pt apex = new(top.X - 3, top.Y - 17);
        Pt footL = new(top.X - 10, top.Y - 2);
        Pt footR = new(top.X + 4, top.Y - 2);
        foreach (int dx in new[] { 0, 1 })
        {
            Beam(s.C, footL, apex, dx, Wood.Shift(14));
            Beam(s.C, footR, apex, dx, Wood);
        }

        s.C.Line(top.X - 7, top.Y - 8, top.X + 1, top.Y - 8, Wood);
        if (s.Mode == Build.Frame)
        {
            return;
        }

        Disc(s.C, new Pt(apex.X, apex.Y + 1), 3, Steel, Steel.Scale(55));
        s.C.FillRect(apex.X, apex.Y + 1, 1, 1, Timber);
        s.C.Line(apex.X, apex.Y + 4, apex.X, top.Y - 5, CutWood.Scale(70));
        s.C.FillRect(apex.X - 2, top.Y - 5, 5, 4, Wood);
        s.C.FillRect(apex.X - 2, top.Y - 4, 5, 1, Steel.Scale(60));

        if (s.Mode != Build.Done)
        {
            return;
        }

        // Rails and sleepers run out of the portal; a cart stands on them.
        Pt railA = front.At(portalU + 1, 0);
        Pt railB = front.At(portalU + 6, 0);
        const int run = 18;
        for (int k = 2; k <= run; k += 4)
        {
            Pt a = front.Out(railA, k);
            Pt b = front.Out(railB, k);
            s.C.Line(a.X, a.Y, b.X, b.Y, Wood.Scale(80));
        }

        foreach (Pt rail in new[] { railA, railB })
        {
            Pt end = front.Out(rail, run);
            s.C.Line(rail.X, rail.Y, end.X, end.Y, Steel.Scale(85));
        }

        Pt cart = front.Out(front.At(portalU + 3, 0), 12);
        Cube(s.C, cart.X, cart.Y, 8, Wood.Shift(14), 45);
        Disc(s.C, new Pt(cart.X, cart.Y - 9), 2, Rgba.Hex(0x4A4F58), Rgba.Hex(0x2E3138));
        s.C.Set(cart.X - 1, cart.Y - 10, Rgba.Hex(0xC9803C));
        s.C.Set(cart.X + 1, cart.Y - 9, Rgba.Hex(0xC9803C));
        s.C.Set(cart.X - 3, cart.Y, Steel.Scale(50));
        s.C.Set(cart.X + 3, cart.Y - 2, Steel.Scale(50));

        // Rubble heap with copper ore at the foot of the hill.
        foreach ((int dx, int dy, int r) in new[] { (-17, 7, 4), (-23, 5, 3), (-12, 9, 3) })
        {
            Disc(s.C, new Pt(g.Cx + dx, g.Cy + dy - r), r, Stone.Scale(68), Stone.Scale(42));
            s.C.Set(g.Cx + dx - 1, g.Cy + dy - (2 * r) + 1, Rgba.Hex(0xC9803C));
        }
    }

    // One column of a 2 px wide beam from `a` to `b`, shifted `dx` columns right.
    private static void Beam(Canvas c, Pt a, Pt b, int dx, Rgba color) => c.Line(a.X + dx, a.Y, b.X + dx, b.Y, color);

    // ---- Smelter --------------------------------------------------------------------------------------------------

    // A squat stone furnace with iron bands, an arched fire door glowing on the front, a throat on the flat top and a tall
    // stone stack; firewood at the side and ingots stacked by the door. Level II adds a tiled lean-to against the left side
    // over the firewood with a big leather bellows feeding the furnace, a third iron band and a longer ingot row; level III
    // rebuilds the furnace and its stack in brick with stone quoins, adds a second, smaller stack and a store of ingot
    // crates and charcoal sacks in front.
    private static void Smelter(Sketch s, Geo g, int level)
    {
        const int a = 16;
        const int b = 20;
        int h = level == 3 ? 18 : 16;
        Box box = Box.Centred(g.Cx, g.Cy - 3, a, b);
        s.Body = box;
        s.WallH = h;
        if (level == 3 && s.Mode != Build.Frame)
        {
            Facade(s, box.LeftWall, h, [new Storey(0, h, [])], true);
            Facade(s, box.RightWall, h, [new Storey(0, h, [])], true);
        }
        else
        {
            Masonry(s, box.LeftWall, h);
            Masonry(s, box.RightWall, h);
        }

        if (s.Mode == Build.Frame)
        {
            return;
        }

        foreach (Wall w in new[] { box.LeftWall, box.RightWall })
        {
            for (int u = 0; u < w.Length; u++)
            {
                Put(s, w, u, h - 4, Steel.Scale(50));
                Put(s, w, u, 3, Steel.Scale(50));
                if (level >= 2 && w.Left)
                {
                    Put(s, w, u, h - 9, Steel.Scale(50));
                }
            }
        }

        Slab(s.C, box, h, Stone.Shift(16));
        Pt top = TopCentre(box, h);
        s.C.FillEllipse(top.X - 4, top.Y - 2, 8, 4, Soot);
        Firebox(s, box.RightWall, 5, 9, 9);
        for (int u = 4; u <= 14; u++)
        {
            Put(s, box.RightWall, u, 9, Steel.Scale(70));
        }

        if (level == 3)
        {
            StoneStack(s, Lerp(Up(box.Left, h), Up(BackOf(box), h), 1, 2), 8, false, true);
        }

        StoneStack(s, Lerp(Up(box.Front, h), Up(BackOf(box), h), 3, 4), level == 3 ? 18 : 20, false, level == 3);
        if (s.Mode != Build.Done)
        {
            return;
        }

        // Firewood pile on the left (the smelter burns wood since 24.10.2026, P-74), ingot stack on the right.
        foreach ((int dx, int dy) in new[] { (-17, 8), (-12, 10), (-15, 5) })
        {
            Log(s.C, new Pt(g.Cx + dx + 6, g.Cy + dy - 3), new Pt(g.Cx + dx, g.Cy + dy), 3);
        }

        if (level >= 2)
        {
            LeanTo(s, box.LeftWall, 1, 14, 9, 12, 8, level == 3 ? Slate : RoofTile);

            // The bellows under it: a dark leather wedge with boards top and bottom, its nozzle in the furnace side.
            Pt nozzle = box.LeftWall.At(12, 4);
            Pt bellows = box.LeftWall.Out(nozzle, 6);
            s.C.FillPolygon([Add(bellows, -5, -1), Add(nozzle, 0, -1), Add(nozzle, 0, 1), Add(bellows, -5, 4)], Rgba.Hex(0x5A3A26));
            s.C.Line(bellows.X - 6, bellows.Y - 2, nozzle.X, nozzle.Y - 1, Wood.Shift(14));
            s.C.Line(bellows.X - 6, bellows.Y + 4, nozzle.X, nozzle.Y + 1, Wood.Scale(80));
            s.C.Line(bellows.X - 8, bellows.Y - 5, bellows.X - 5, bellows.Y - 2, Wood);
        }

        int ingots = level == 1 ? 3 : 5;
        foreach ((int dx, int dy) in new (int, int)[] { (8, 6), (15, 4), (11, 4), (22, 1), (18, 1) }.Take(ingots))
        {
            int x = g.Cx + dx;
            int y = g.Cy + dy - (dx is 11 or 18 ? 2 : 0);
            s.C.FillRect(x, y, 6, 2, Steel);
            s.C.FillRect(x, y, 6, 1, Steel.Shift(26));
            s.C.FillRect(x, y + 1, 6, 1, Steel.Scale(60));
        }

        if (level == 3)
        {
            Crate(s.C, g.Cx - 2, g.Cy + 14, 6);
            Crate(s.C, g.Cx + 4, g.Cy + 13, 6);
            Crate(s.C, g.Cx + 1, g.Cy + 9, 5);

            // A heap of charcoal by the right corner of the furnace.
            s.C.FillEllipse(g.Cx + 17, g.Cy - 4, 10, 6, Soot.Shift(30));
            s.C.FillEllipse(g.Cx + 19, g.Cy - 6, 6, 4, Soot.Shift(44));
            s.C.Set(g.Cx + 20, g.Cy - 5, Soot.Shift(70));
            s.C.Set(g.Cx + 23, g.Cy - 3, Soot.Shift(64));
        }
    }

    // An open lean-to against wall columns [u0, u0 + len] of `w`: a tiled mono-pitch roof from `high` on the wall down to
    // `low` on two posts `depth` px out from the wall. Draw what stands under it first.
    private static void LeanTo(Sketch s, Wall w, int u0, int len, int depth, int high, int low, Rgba tile)
    {
        Pt inA = w.At(u0, 0);
        Pt inB = w.At(u0 + len, 0);
        Pt outA = w.Out(inA, depth);
        Pt outB = w.Out(inB, depth);
        Pt eave = Up(outA, low);
        Pt eaveB = Up(outB, low);
        Pt[] poly = [Up(inA, high), Up(inB, high), Add(eaveB, 0, 1), Add(eave, 0, 1)];
        Pt along = w.Left ? new Pt(2, 1) : new Pt(2, -1);
        TiledPlane(s, poly, eave, along, new Pt(inA.X - outA.X, inA.Y - high - outA.Y + low), tile, w.Left != s.Flipped ? 84 : 100);
        s.C.Line(eave.X, eave.Y + 1, eaveB.X, eaveB.Y + 1, Timber.Shift(10));
        s.C.Line(eave.X, eave.Y + 2, eaveB.X, eaveB.Y + 2, Timber.Scale(70));
        Post(s.C, outA, low);
        Post(s.C, outB, low);
    }

    // ---- Forge ----------------------------------------------------------------------------------------------------

    // A half-timbered smithy under a slate roof with a wide open hearth in the front wall and a big chimney; an anvil on a
    // stump, a quench barrel and a stack of ingots in the yard. Level II stands on a tall stone base with quoins under a
    // blue tile roof, has a second chimney, a tiled lean-to over the quench barrel and a second anvil; level III is built
    // of dressed stone, taller, with brick chimneys, a pennant and a rack of finished tools by the door.
    private static void Forge(Sketch s, Geo g, int level)
    {
        Rgba tile = level switch { 1 => Slate, 2 => BlueTile, _ => RoofTile };
        int h = level == 3 ? 13 : 11;
        int footing = level switch { 1 => 3, 2 => 6, _ => h };
        Storey[] left = level == 1
            ? [new Storey(0, h, [new Opening(Hole.Window, 6, 4, 4, 4)])]
            : [new Storey(0, h, [new Opening(Hole.Window, 10, 4, 3, 4)])];
        Box box = Box.Centred(g.Cx + 2, g.Cy - 4, 16, 22);
        Roof roof = Cottage(
            s,
            box,
            h,
            level == 3 ? 10 : 9,
            tile,
            footing,
            left,
            new Opening(Hole.Loft, 7, h + 3, 2, 2),
            [new Storey(0, h, [new Opening(Hole.Hearth, 3, 0, 9, 8), new Opening(Hole.Door, 16, 0, 4, 8)])]);
        StoneStack(s, roof.RidgeAt(box.B * 3 / 5), 10, true, level == 3);
        if (level >= 2)
        {
            StoneStack(s, roof.RidgeAt(box.B * 1 / 5), 7, true, level == 3);
        }

        if (s.Mode != Build.Done)
        {
            return;
        }

        if (level >= 2)
        {
            Barrel(s.C, g.Cx - 24, g.Cy + 6);
            s.C.FillRect(g.Cx - 24, g.Cy - 3, 6, 1, Rgba.Hex(0x4F86A8));
            LeanTo(s, box.LeftWall, 0, 8, 9, 9, 6, level == 3 ? Slate : tile);
        }

        Anvil(s.C, g.Cx - 12, g.Cy + 10);
        if (level == 1)
        {
            Barrel(s.C, g.Cx - 24, g.Cy + 6);
            s.C.FillRect(g.Cx - 24, g.Cy - 3, 6, 1, Rgba.Hex(0x4F86A8));
        }

        if (level == 3)
        {
            // A rack of finished tools against the front wall right of the door: a rail on two posts, hanging blades.
            Pt rack = box.RightWall.Out(box.RightWall.At(21, 0), 2);
            s.C.FillRect(rack.X - 3, rack.Y - 9, 1, 10, Timber);
            s.C.FillRect(rack.X + 4, rack.Y - 12, 1, 10, Timber);
            s.C.Line(rack.X - 3, rack.Y - 9, rack.X + 4, rack.Y - 12, Timber.Shift(16));
            for (int k = 0; k < 3; k++)
            {
                s.C.FillRect(rack.X - 1 + (k * 2), rack.Y - 9 - k, 1, 5, Steel.Shift(k == 1 ? 20 : 0));
            }
        }

        int stack = level == 1 ? 3 : 5;
        for (int k = 0; k < stack; k++)
        {
            int dx = 12 + ((k % 3) * 7);
            int x = g.Cx + dx;
            int y = g.Cy + 9 - ((k % 3) * 3) - ((k / 3) * 3);
            s.C.FillRect(x, y, 6, 2, Steel.Scale(88));
            s.C.FillRect(x, y, 6, 1, Steel.Shift(20));
            s.C.FillRect(x, y + 1, 6, 1, Steel.Scale(55));
        }

        if (level >= 2)
        {
            Anvil(s.C, g.Cx - 2, g.Cy + 14);
        }

        if (level >= 3)
        {
            Flag(s.C, new Pt(g.Cx + 26, g.Cy + 8), 18, Ember);
        }
    }

    // ---- Barracks -------------------------------------------------------------------------------------------------

    // A long half-timbered barrack hall under a slate roof (level 2: taller, two storeys with a brown tile roof); a red
    // pennant, a weapon rack with spears and a straw training dummy in the yard.
    private static void Barracks(Sketch s, Geo g, int level)
    {
        (int a, int b, int h, int footing, int roofH) = level switch
        {
            1 => (22, 34, 12, 3, 11),
            2 => (22, 34, 18, 5, 11),
            _ => (22, 34, 20, 7, 11), // wave 5a: the barracks III of the fortress — a high stone footing, a red roof
        };
        Rgba tile = level switch { 1 => Slate, 2 => BrownTile, _ => RoofTile };
        Box box = Box.Centred(g.Cx + 2, g.Cy - 1, a, b);
        Storey[] left = level == 1
            ? [new Storey(0, h, [new Opening(Hole.Window, 9, 5, 4, 4)])]
            : [new Storey(0, 9, [new Opening(Hole.Window, 9, 3, 4, 4)]), new Storey(9, h, [new Opening(Hole.Window, 9, 12, 4, 4)])];
        Storey[] right = level == 1
            ? [new Storey(0, h, [new Opening(Hole.Window, 4, 5, 4, 4), new Opening(Hole.Door, 14, 0, 6, 9), new Opening(Hole.Window, 26, 5, 4, 4)])]
            : [new Storey(0, 9, [new Opening(Hole.Window, 4, 3, 4, 4), new Opening(Hole.Door, 14, 0, 6, 9), new Opening(Hole.Window, 26, 3, 4, 4)]),
               new Storey(9, h, [new Opening(Hole.Window, 4, 12, 4, 4), new Opening(Hole.Window, 15, 12, 4, 4), new Opening(Hole.Window, 26, 12, 4, 4)])];
        Roof roof = Cottage(s, box, h, roofH, tile, footing, left, new Opening(Hole.Loft, (a / 2) - 1, h + 3, 2, 3), right);
        Chimney(s, roof, box.B * 4 / 5, 8);
        if (s.Mode != Build.Done)
        {
            return;
        }

        // Weapon rack: a rail on two posts with leaning spears.
        int rx = box.Front.X + 28;
        int ry = box.Front.Y - 2;
        s.C.FillRect(rx, ry - 8, 1, 9, Timber);
        s.C.FillRect(rx + 9, ry - 8, 1, 9, Timber);
        s.C.FillRect(rx, ry - 8, 10, 1, Timber.Shift(16));
        for (int k = 0; k < 3; k++)
        {
            s.C.Line(rx + 2 + (k * 3), ry, rx + 3 + (k * 3), ry - 12, Wood);
            s.C.Set(rx + 3 + (k * 3), ry - 13, Steel);
            s.C.Set(rx + 3 + (k * 3), ry - 14, Steel.Shift(24));
        }

        // Training dummy: a post with a straw body and a cross arm.
        int dx = box.Front.X - 8;
        int dy = box.Front.Y + 6;
        s.C.FillRect(dx, dy - 12, 1, 12, Wood);
        s.C.FillRect(dx - 3, dy - 9, 7, 1, Wood);
        s.C.FillRect(dx - 2, dy - 11, 5, 5, Straw);
        s.C.FillRect(dx - 1, dy - 15, 3, 3, Sack);
        Flag(s.C, new Pt(box.Front.X + 14, box.Front.Y + 12), level == 1 ? 14 : 18 + (2 * (level - 2)), Banner);
        if (level >= 3)
        {
            // A second standard at the door and a shield rack: the fortress's veterans.
            Flag(s.C, new Pt(box.Front.X - 12, box.Front.Y + 4), 16, Banner);
            s.C.FillRect(rx - 6, ry - 6, 4, 5, Steel);
            s.C.FillRect(rx - 5, ry - 5, 2, 3, Banner);
        }
    }

    // ---- Mill -----------------------------------------------------------------------------------------------------

    // Point on a quad: `sn`/`den` across the bottom edge a-b (and the top edge a2-b2), `tn`/`den` of the way up.
    private static Pt Bilerp(Pt a, Pt b, Pt a2, Pt b2, int sn, int tn, int den) => Lerp(Lerp(a, b, sn, den), Lerp(a2, b2, sn, den), tn, den);

    /// <summary>Phases of the turning sails: a quarter turn (the four sails look alike after it) in this many steps.</summary>
    public const int SailPhases = 4;

    // Unit directions (x100) in the wall plane of the first sail at each phase: 45, 67.5, 90 and 112.5 degrees.
    private static readonly (int U, int V)[] SailDirections = [(71, 71), (38, 92), (0, 100), (-38, 92)];

    /// <summary>Side of the square canvas of the turning sails; the hub sits in its middle (<see cref="SailsOrigin"/>).</summary>
    public const int SailsSize = 48;

    /// <summary>The hub's pixel in the sails canvas.</summary>
    public static readonly Pt SailsOrigin = new(SailsSize / 2, SailsSize / 2);

    /// <summary>One phase of the mill's turning sails of <paramref name="level"/> on their own canvas, the hub on <see cref="SailsOrigin"/>.</summary>
    public static Canvas MillSails(int level, int phase)
    {
        Canvas c = new(SailsSize, SailsSize);
        Sails(c, SailsOrigin, level, phase);
        return c;
    }

    // Four lattice sails round `hub` in the plane of the mill's front wall (u along the wall, rising one pixel every two; v up),
    // turned by `phase` steps of a sixteenth turn; arms, lattice bars and the hub disc.
    private static void Sails(Canvas c, Pt hub, int level, int phase)
    {
        Pt P(int du, int dv) => new(hub.X + du, hub.Y - (int)FloorDiv(du, 2) - dv);
        static int Scale(int unit, int length) => (int)Math.Round(unit * length / 100.0, MidpointRounding.AwayFromZero);
        int arm = level == 3 ? 20 : 17;
        int blade = level == 3 ? 7 : 6;
        (int u, int v) = SailDirections[phase % SailPhases];
        for (int k = 0; k < 4; k++)
        {
            int pu = -v;
            int pv = u;
            Pt At(int along, int across) => P(Scale(u, along) + Scale(pu, across), Scale(v, along) + Scale(pv, across));
            Pt[] sail = [At(4, 0), At(arm, 0), At(arm, blade), At(4, blade)];
            c.FillAndOutline(sail, Plaster.Shift(8), Timber);
            for (int bar = 1; bar <= 2; bar++)
            {
                int d = 4 + (bar * (arm - 4) / 3);
                Pt a = At(d, 0);
                Pt b = At(d, blade);
                c.Line(a.X, a.Y, b.X, b.Y, Timber.Shift(18));
            }

            Pt tip = At(arm, 0);
            c.Line(hub.X, hub.Y, tip.X, tip.Y, Timber);
            c.Line(hub.X + 1, hub.Y, tip.X + 1, tip.Y, Wood);
            (u, v) = (-v, u);
        }

        Disc(c, hub, 2, Wood.Shift(16), Timber);
        c.Set(hub.X, hub.Y, Gold);
    }

    // A tapering tower of whitewashed stone under a conical tiled cap, four lattice sails on the front, a door, a window; flour
    // sacks and a millstone in the yard. Level II raises the stone plinth to a third of the tower, rings it with a timber
    // gallery and adds a sack store; level III builds the whole tower in dressed stone under a slate cap with longer sails
    // and puts a half-timbered granary against its back.
    private static void Mill(Sketch s, Geo g, int level)
    {
        const int half = 12;
        const int height = 30;
        const int topHalf = 8;
        if (level == 3)
        {
            // The granary behind the tower's left side: drawn first, the tower stands in front of it.
            Cottage(s, Box.Centred(g.Cx - 14, g.Cy - 5, 10, 14), 9, 6, BrownTile, 3, [new Storey(0, 9, [])], null,
                [new Storey(0, 9, [new Opening(Hole.BarnDoor, 3, 0, 6, 7)])]);
        }

        Box box = new(new Pt(g.Cx, g.Cy + (half / 2) - 2), half, half);
        s.Body = box;
        s.WallH = height;
        Pt left = box.Left;
        Pt front = box.Front;
        Pt right = box.Right;
        int ty = g.Cy - 2 - height;
        Pt left2 = new(g.Cx - topHalf, ty);
        Pt front2 = new(g.Cx, ty + (topHalf / 2));
        Pt right2 = new(g.Cx + topHalf, ty);
        Rgba edge = Footing.Scale(55);
        if (s.Mode == Build.Frame)
        {
            // Bare tower: four edges, a top ring and two bands.
            foreach ((Pt p, Pt q) in new[] { (left, left2), (front, front2), (right, right2) })
            {
                s.C.Line(p.X, p.Y, q.X, q.Y, Timber);
            }

            for (int k = 0; k <= 3; k++)
            {
                int num = k == 3 ? 3 : k;
                Pt a = Lerp(left, left2, num, 3);
                Pt b = Lerp(front, front2, num, 3);
                Pt c = Lerp(right, right2, num, 3);
                s.C.Line(a.X, a.Y, b.X, b.Y, Timber);
                s.C.Line(b.X, b.Y, c.X, c.Y, Timber);
            }

            return;
        }

        Rgba wall = level == 3 ? Footing.Shift(14) : Plaster;
        s.C.FillAndOutline([left, front, front2, left2], wall.Scale(78), edge);
        s.C.FillAndOutline([front, right, right2, front2], wall, edge);
        const int courses = height / 3;
        for (int k = 1; k < courses; k++)
        {
            Pt a = Lerp(left, left2, k, courses);
            Pt b = Lerp(front, front2, k, courses);
            Pt c = Lerp(right, right2, k, courses);
            s.C.Line(a.X + 1, a.Y, b.X - 1, b.Y, wall.Scale(k % 2 == 0 ? 68 : 74));
            s.C.Line(b.X + 1, b.Y, c.X - 1, c.Y, wall.Scale(k % 2 == 0 ? 86 : 92));
            if (level == 3)
            {
                // Dressed stone: staggered vertical joints between the courses.
                Pt a2 = Lerp(left, left2, k + 1, courses);
                Pt b2 = Lerp(front, front2, k + 1, courses);
                Pt c2 = Lerp(right, right2, k + 1, courses);
                for (int j = 1 + (k % 2); j < 6; j += 2)
                {
                    Pt pl = Lerp(a, b, j, 6);
                    Pt pr = Lerp(b, c, j, 6);
                    Pt ql = Lerp(a2, b2, j, 6);
                    Pt qr = Lerp(b2, c2, j, 6);
                    s.C.Line(pl.X, pl.Y - 1, ql.X, ql.Y + 1, wall.Scale(66));
                    s.C.Line(pr.X, pr.Y - 1, qr.X, qr.Y + 1, wall.Scale(82));
                }
            }
        }

        // Stone plinth: the lowest courses (a third of the tower from level II).
        int plinth = level == 1 ? 6 : 10;
        Pt plinthL = Lerp(left, left2, plinth, height);
        Pt plinthF = Lerp(front, front2, plinth, height);
        Pt plinthR = Lerp(right, right2, plinth, height);
        s.C.FillAndOutline([left, front, plinthF, plinthL], Footing.Scale(80), edge);
        s.C.FillAndOutline([front, right, plinthR, plinthF], Footing, edge);
        if (level >= 2)
        {
            s.C.Line(plinthL.X + 1, plinthL.Y + 3, plinthF.X - 1, plinthF.Y + 3, Footing.Scale(60));
            s.C.Line(plinthF.X + 1, plinthF.Y + 3, plinthR.X - 1, plinthR.Y + 3, Footing.Scale(72));
        }

        s.C.Line(front.X, front.Y, front2.X, front2.Y, level == 3 ? CutStone.Scale(80) : Timber);

        // Conical cap: two shingled faces, a ring of rafters, a ridge point.
        Pt apex = new(g.Cx, ty - 14);
        Pt eaveL = new(g.Cx - topHalf - 3, ty + 1);
        Pt eaveF = new(g.Cx, ty + (topHalf / 2) + 3);
        Pt eaveR = new(g.Cx + topHalf + 3, ty + 1);
        Rgba cap = s.Mode == Build.Shell ? Lath : level == 3 ? Slate : RoofTile;
        s.C.FillAndOutline([eaveL, eaveF, apex], cap.Scale(76), cap.Scale(50));
        s.C.FillAndOutline([eaveF, eaveR, apex], cap, cap.Scale(50));
        for (int k = 1; k <= 4; k++)
        {
            Pt a = Lerp(eaveL, apex, k, 5);
            Pt b = Lerp(eaveF, apex, k, 5);
            Pt c = Lerp(eaveR, apex, k, 5);
            s.C.Line(a.X + 1, a.Y, b.X - 1, b.Y, cap.Scale(60));
            s.C.Line(b.X + 1, b.Y, c.X - 1, c.Y, cap.Shift(14).Scale(88));
        }

        if (s.Mode != Build.Done)
        {
            return;
        }

        s.C.Set(apex.X, apex.Y - 1, Gold);

        // Door on the left face (the sails cross the right one) with a window above and beside it.
        const int den = 60;
        Pt[] door = [Bilerp(left, front, left2, front2, 30, 0, den), Bilerp(left, front, left2, front2, 42, 0, den),
            Bilerp(left, front, left2, front2, 42, 20, den), Bilerp(left, front, left2, front2, 30, 20, den)];
        s.C.FillAndOutline(door, DoorWood.Scale(80), Timber);
        s.C.Set(door[0].X + 2, door[0].Y - 4, Gold);
        Pt win = Bilerp(left, front, left2, front2, 12, 36, den);
        Pt winR = Bilerp(front, right, front2, right2, 12, 36, den);
        s.C.Tag = Glow.Window;
        s.C.FillRect(win.X, win.Y, 2, 4, Glass.Scale(85));
        s.C.FillRect(winR.X, winR.Y, 2, 4, Glass);
        s.C.Tag = Glow.None;

        if (level >= 2)
        {
            // Sacks waiting by the door, then the timber gallery round the tower at the top of the plinth.
            Cube(s.C, g.Cx - 9, g.Cy + 11, 5, Sack, 55);
            Gallery(s.C, Lerp(left, left2, plinth, height), Lerp(front, front2, plinth, height), Lerp(right, right2, plinth, height));
        }

        // Four sails on a shaft out of the front face, in the plane of the front wall (the bare frame leaves them to the game).
        Pt hub = Bilerp(front, right, front2, right2, 32, 52, den);
        hub = new Pt(hub.X + 3, hub.Y + 2);
        s.Sails = hub;
        if (!s.NoSails)
        {
            Sails(s.C, hub, level, 0);
        }

        // Yard: flour sacks by the door and a millstone leaning on the left; an upgraded mill keeps a sack store under a
        // lean-to roof on the right.
        if (level >= 2)
        {
            foreach ((int dx, int dy, int size) in new[] { (18, 1, 5), (23, 0, 5), (21, -3, 4) })
            {
                Cube(s.C, g.Cx + dx, g.Cy + dy, size, Sack, 55);
            }
        }

        Cube(s.C, g.Cx + 14, g.Cy + 8, 6, Sack, 55);
        Cube(s.C, g.Cx + 20, g.Cy + 5, 6, Sack, 55);
        Cube(s.C, g.Cx + 17, g.Cy + 4, 5, Sack, 55);
        if (level >= 2)
        {
            Canopy(s, Box.Centred(g.Cx + 17, g.Cy + 2, 10, 12), 10, level == 3 ? Slate : RoofTile);
        }

        s.C.FillEllipse(g.Cx - 22, g.Cy + 2, 12, 7, CutStone);
        s.C.FillEllipse(g.Cx - 22, g.Cy + 3, 12, 7, Stone.Scale(70));
        s.C.FillEllipse(g.Cx - 22, g.Cy + 2, 12, 6, CutStone);
        s.C.FillEllipse(g.Cx - 18, g.Cy + 4, 4, 2, Soot);
    }

    // A timber gallery round a mill tower at the ring left-front-right: a plank deck 3 px out from the walls on the visible
    // sides, a dark edge under it, a railing on posts.
    private static void Gallery(Canvas c, Pt left, Pt front, Pt right)
    {
        Pt l2 = Add(left, -4, 1);
        Pt f2 = Add(front, 0, 3);
        Pt r2 = Add(right, 4, 1);
        c.FillPolygon([left, front, f2, l2], Wood.Shift(6));
        c.FillPolygon([front, right, r2, f2], Wood.Shift(20));
        c.Line(l2.X, l2.Y + 1, f2.X, f2.Y + 1, Timber);
        c.Line(f2.X, f2.Y + 1, r2.X, r2.Y + 1, Timber.Scale(80));
        for (int k = 0; k <= 6; k++)
        {
            foreach ((Pt a, Pt b) in new[] { (l2, f2), (f2, r2) })
            {
                Pt p = Lerp(a, b, k, 6);
                c.FillRect(p.X, p.Y - 3, 1, 3, Timber.Shift(12));
            }
        }

        c.Line(l2.X, l2.Y - 3, f2.X, f2.Y - 3, Wood.Shift(24));
        c.Line(f2.X, f2.Y - 3, r2.X, r2.Y - 3, Wood.Shift(30));
    }

    // ---- Bakery ---------------------------------------------------------------------------------------------------

    // A half-timbered shop with a striped awning over the counter window and a large chimney; a stone bread oven with a
    // glowing mouth built onto the gable end, a plank table of loaves and flour sacks at the door. Level II stands on a tall
    // stone base, gets a dormer, a woodpile for the oven and a second table; level III has a brick ground floor under a
    // taller half-timbered top, a tiled bake house roof over the oven, brick chimneys and a store of sacks and barrels.
    private static void Bakery(Sketch s, Geo g, int level)
    {
        Box box = Box.Centred(g.Cx + 4, g.Cy - 4, 18, 22);
        int h = level == 3 ? 14 : 11;
        int footing = level switch { 1 => 2, 2 => 6, _ => 9 };
        Roof roof = Cottage(
            s,
            box,
            h,
            9,
            RoofTile,
            footing,
            [new Storey(0, h, level == 3 ? [new Opening(Hole.Window, 7, 10, 3, 3)] : [])],
            new Opening(Hole.Loft, 8, h + 3, 2, 2),
            [new Storey(0, h, [new Opening(Hole.Door, 3, 0, 4, 7), new Opening(Hole.Window, 12, 4, 5, 4)])],
            level == 3);
        Awning(s, box.RightWall, 10, 19, 8, 3, Banner, Sack);
        if (level == 2)
        {
            Dormer(s, roof, 6, 36);
        }

        StoneStack(s, roof.RidgeAt(box.B * 2 / 3), 9, true, level == 3);
        if (s.Mode != Build.Done)
        {
            return;
        }

        if (level >= 2)
        {
            // Firewood for the oven stacked against the gable end behind it.
            foreach ((int dx, int dy) in new[] { (-21, 1), (-17, 3), (-19, -2) })
            {
                Log(s.C, new Pt(g.Cx + dx + 6, g.Cy + dy - 3), new Pt(g.Cx + dx, g.Cy + dy), 3);
            }
        }

        // Oven dome against the gable end.
        int ox = g.Cx - 14;
        int oy = g.Cy + 8;
        Rgba dome = Footing.Shift(4);
        s.C.FillEllipse(ox - 8, oy - 14, 16, 14, dome.Scale(80));
        s.C.FillEllipse(ox - 8, oy - 14, 14, 13, dome);
        s.C.FillEllipse(ox - 6, oy - 13, 6, 4, dome.Shift(16));
        s.C.Line(ox - 6, oy - 7, ox + 6, oy - 7, dome.Scale(78));
        s.C.Line(ox - 7, oy - 4, ox + 7, oy - 4, dome.Scale(78));
        s.C.FillRect(ox + 1, oy - 8, 5, 5, Soot);
        s.C.Tag = Glow.Fire;
        s.C.FillRect(ox + 2, oy - 5, 3, 2, Ember);
        s.C.FillRect(ox + 3, oy - 5, 1, 1, Flame);
        s.C.Tag = Glow.None;
        if (level == 3)
        {
            // The bake house: a tiled lean-to over the oven against the gable end.
            LeanTo(s, box.LeftWall, 2, 15, 10, 15, 13, RoofTile);
            Barrel(s.C, g.Cx + 18, g.Cy - 1);
        }

        // Table of loaves on two legs, flour sacks beside the door.
        Loaves(s.C, g.Cx + 8, g.Cy + 10, 3);
        if (level >= 2)
        {
            Loaves(s.C, g.Cx + 18, g.Cy + 5, 2);
        }

        Cube(s.C, g.Cx - 2, g.Cy + 12, 6, Sack, 55);
        Cube(s.C, g.Cx + 24, g.Cy + 5, 6, Sack, 55);
        if (level == 3)
        {
            Cube(s.C, g.Cx + 3, g.Cy + 14, 5, Sack, 55);
        }
    }

    // A plank table on two legs (left leg at x, ground y) with `loaves` loaves on it.
    private static void Loaves(Canvas c, int tx, int ty, int loaves)
    {
        int width = (loaves * 4) + 2;
        c.FillRect(tx, ty - 3, 1, 4, Wood.Scale(70));
        c.FillRect(tx + width - 3, ty - 3, 1, 4, Wood.Scale(70));
        c.FillRect(tx - 1, ty - 4, width, 2, CutWood);
        c.FillRect(tx - 1, ty - 3, width, 1, CutWood.Scale(70));
        Rgba crust = Rgba.Hex(0xC8893A);
        for (int i = 0; i < loaves; i++)
        {
            c.FillEllipse(tx + 1 + (i * 4), ty - 7, 4, 3, crust);
            c.Set(tx + 2 + (i * 4), ty - 7, crust.Shift(30));
        }
    }

    // ---- Fields --------------------------------------------------------------------------------------

    // A wheat field: s1 green shoots in the furrows, s2 tall green wheat with a scarecrow, s3 golden ears.
    private static Canvas WheatField(Geo g, int stage)
    {
        Canvas c = new(g.W, g.H);
        Rgba soil = Rgba.Hex(0x7A5A3A);
        Rgba rim = Rgba.Hex(0x5E9A44);
        c.FillPolygon(Diamond(g.Cx, g.Cy, g.Hw, g.Hh), rim);
        c.FillAndOutline(Diamond(g.Cx, g.Cy, g.Hw - 4, g.Hh - 2), soil, soil.Scale(60));
        Pt[] d = Diamond(g.Cx, g.Cy, g.Hw - 6, g.Hh - 3);
        const int rows = 12;
        const int steps = 22;
        for (int i = 1; i < rows; i++)
        {
            Pt a = Lerp(d[0], d[3], i, rows);
            Pt z = Lerp(d[1], d[2], i, rows);
            c.Line(a.X, a.Y + 1, z.X, z.Y + 1, soil.Scale(62));
            c.Line(a.X, a.Y, z.X, z.Y, soil.Shift(10));
        }

        Rgba shoot = Rgba.Hex(0x7CC25A);
        Rgba green = Rgba.Hex(0x5BA04A);
        Rgba gold = Rgba.Hex(0xE3BE4A);
        for (int i = 1; i < rows; i++)
        {
            Pt a = Lerp(d[0], d[3], i, rows);
            Pt z = Lerp(d[1], d[2], i, rows);
            for (int u = 1; u < steps; u++)
            {
                Pt p = Lerp(a, z, u, steps);
                uint h = TileArt.Hash(311, (uint)i, (uint)u);
                switch (stage)
                {
                    case 1:
                        c.Set(p.X, p.Y - 1, shoot.Scale(80));
                        c.Set(p.X, p.Y - 2, shoot.Shift(20));
                        c.Set(p.X + 1, p.Y - 2, shoot);
                        break;
                    case 2:
                        {
                            int tall = 5 + (int)(h % 2);
                            Rgba stalk = green.Shift((int)(h >> 3) % 9 - 4);
                            c.FillRect(p.X, p.Y - tall, 1, tall, stalk.Scale(80));
                            c.FillRect(p.X, p.Y - tall - 2, 2, 3, stalk.Shift(26));
                            c.Set(p.X - 1, p.Y - tall + 1, stalk);
                            break;
                        }

                    default:
                        {
                            int tall = 7 + (int)(h % 3);
                            Rgba stalk = gold.Shift((int)(h >> 3) % 11 - 5);
                            c.FillRect(p.X, p.Y - tall + 2, 1, tall - 1, stalk.Scale(76));
                            c.FillRect(p.X, p.Y - tall - 1, 2, 4, stalk);
                            c.Set(p.X + 1, p.Y - tall - 1, stalk.Shift(30));
                            c.Set(p.X - 1, p.Y - tall + 1, stalk.Scale(88));
                            if (h % 31 == 0)
                            {
                                c.Set(p.X + 1, p.Y - 4, Banner);
                            }

                            break;
                        }
                }
            }

            // The scarecrow stands in the middle of the field; the rows in front of it overlap its feet.
            if (i == rows / 2 && stage >= 2)
            {
                Scarecrow(c, Lerp(a, z, steps / 2, steps));
            }
        }

        return c;
    }

    // A scarecrow whose pole stands on `foot`: crossed arms, a blue shirt, a sack head under a straw hat; a crow on one arm.
    private static void Scarecrow(Canvas c, Pt foot)
    {
        c.FillRect(foot.X, foot.Y - 16, 1, 16, Wood);
        c.FillRect(foot.X - 7, foot.Y - 12, 15, 1, Wood);
        c.FillRect(foot.X - 3, foot.Y - 13, 7, 6, Rgba.Hex(0x4F6FA0));
        c.FillRect(foot.X - 3, foot.Y - 13, 3, 6, Rgba.Hex(0x4F6FA0).Scale(80));
        c.Set(foot.X - 1, foot.Y - 9, Rgba.Hex(0xC9803C));
        c.Set(foot.X + 2, foot.Y - 10, Rgba.Hex(0xC9803C));
        foreach (int x in new[] { foot.X - 8, foot.X + 8 })
        {
            c.Set(x, foot.Y - 11, Straw);
            c.Set(x, foot.Y - 12, Straw.Shift(-20));
        }

        c.Set(foot.X - 2, foot.Y - 6, Straw.Scale(80));
        c.Set(foot.X + 1, foot.Y - 5, Straw.Scale(80));
        Disc(c, new Pt(foot.X, foot.Y - 17), 2, Rgba.Hex(0xD8C08A), Rgba.Hex(0x8A7440));
        c.Set(foot.X - 1, foot.Y - 17, Soot);
        c.Set(foot.X + 1, foot.Y - 17, Soot);
        c.FillRect(foot.X - 4, foot.Y - 20, 9, 1, Straw.Shift(-14));
        c.FillRect(foot.X - 2, foot.Y - 23, 5, 3, Straw);
        c.FillRect(foot.X - 2, foot.Y - 21, 5, 1, Banner);
        c.FillRect(foot.X + 4, foot.Y - 14, 3, 2, Soot);
        c.Set(foot.X + 7, foot.Y - 14, Flame);
    }
}
