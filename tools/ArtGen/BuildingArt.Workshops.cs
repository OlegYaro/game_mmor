namespace ArtGen;

// The M3b buildings: town hall (three levels), mine, smelter, forge, windmill, bakery, tannery, weaver, wheat field and
// pasture. They reuse the half-timbered toolkit of BuildingArt.cs (Box, Wall, Facade, Gable, Roof, StoneStack) and add a few
// silhouette details each, so that every one reads from its outline alone.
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
    private static Roof Cottage(Sketch s, Box box, int h, int roofH, Rgba tile, int footing, Storey[] left, Opening? gable, Storey[] right)
    {
        Roof roof = Roof.Of(box, h, roofH);
        s.Body = box;
        s.WallH = h;
        BackSlope(s, roof, tile);
        Facade(s, box.LeftWall, footing, left);
        Gable(s, box.LeftWall, h, roofH, gable);
        Facade(s, box.RightWall, footing, right);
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
    // stone stack; charcoal at the side and ingots stacked by the door.
    private static void Smelter(Sketch s, Geo g)
    {
        const int a = 16;
        const int b = 20;
        const int h = 16;
        Box box = Box.Centred(g.Cx, g.Cy - 3, a, b);
        s.Body = box;
        s.WallH = h;
        Masonry(s, box.LeftWall, h);
        Masonry(s, box.RightWall, h);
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

        StoneStack(s, Lerp(Up(box.Front, h), Up(BackOf(box), h), 3, 4), 20, false);
        if (s.Mode != Build.Done)
        {
            return;
        }

        // Charcoal heap on the left, ingot stack on the right.
        foreach ((int dx, int dy, int r) in new[] { (-13, 9, 3), (-8, 11, 2), (-17, 6, 2) })
        {
            Disc(s.C, new Pt(g.Cx + dx, g.Cy + dy - r), r, Rgba.Hex(0x2E2C30), Rgba.Hex(0x1A1819));
            s.C.Set(g.Cx + dx - 1, g.Cy + dy - (2 * r) + 1, Rgba.Hex(0x5A5860));
        }

        foreach ((int dx, int dy) in new[] { (8, 6), (15, 4), (11, 4) })
        {
            int x = g.Cx + dx;
            int y = g.Cy + dy - (dx == 11 ? 2 : 0);
            s.C.FillRect(x, y, 6, 2, Steel);
            s.C.FillRect(x, y, 6, 1, Steel.Shift(26));
            s.C.FillRect(x, y + 1, 6, 1, Steel.Scale(60));
        }
    }

    // ---- Forge ----------------------------------------------------------------------------------------------------

    // A half-timbered smithy under a slate roof with a wide open hearth in the front wall and a big chimney; an anvil on a
    // stump, a quench barrel and a stack of ingots in the yard.
    private static void Forge(Sketch s, Geo g)
    {
        Box box = Box.Centred(g.Cx + 2, g.Cy - 4, 16, 22);
        Roof roof = Cottage(
            s,
            box,
            11,
            9,
            Slate,
            3,
            [new Storey(0, 11, [new Opening(Hole.Window, 6, 4, 4, 4)])],
            new Opening(Hole.Loft, 7, 14, 2, 2),
            [new Storey(0, 11, [new Opening(Hole.Hearth, 3, 0, 9, 8), new Opening(Hole.Door, 16, 0, 4, 8)])]);
        Chimney(s, roof, box.B * 3 / 5, 10);
        if (s.Mode != Build.Done)
        {
            return;
        }

        Anvil(s.C, g.Cx - 12, g.Cy + 10);
        Barrel(s.C, g.Cx - 24, g.Cy + 6);
        s.C.FillRect(g.Cx - 24, g.Cy - 3, 6, 1, Rgba.Hex(0x4F86A8));
        foreach ((int dx, int dy) in new[] { (12, 9), (19, 6), (15, 7) })
        {
            int x = g.Cx + dx;
            int y = g.Cy + dy - (dx == 15 ? 2 : 0);
            s.C.FillRect(x, y, 6, 2, Steel.Scale(88));
            s.C.FillRect(x, y, 6, 1, Steel.Shift(20));
            s.C.FillRect(x, y + 1, 6, 1, Steel.Scale(55));
        }
    }

    // ---- Mill -----------------------------------------------------------------------------------------------------

    // Point on a quad: `sn`/`den` across the bottom edge a-b (and the top edge a2-b2), `tn`/`den` of the way up.
    private static Pt Bilerp(Pt a, Pt b, Pt a2, Pt b2, int sn, int tn, int den) => Lerp(Lerp(a, b, sn, den), Lerp(a2, b2, sn, den), tn, den);

    // A tapering tower of whitewashed stone under a conical tiled cap, four lattice sails on the front, a door, a window; flour
    // sacks and a millstone in the yard.
    private static void Mill(Sketch s, Geo g)
    {
        const int half = 12;
        const int height = 30;
        const int topHalf = 8;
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

        Rgba wall = Plaster;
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
        }

        // Stone plinth: the lowest courses.
        Pt plinthL = Lerp(left, left2, 6, height);
        Pt plinthF = Lerp(front, front2, 6, height);
        Pt plinthR = Lerp(right, right2, 6, height);
        s.C.FillAndOutline([left, front, plinthF, plinthL], Footing.Scale(80), edge);
        s.C.FillAndOutline([front, right, plinthR, plinthF], Footing, edge);
        s.C.Line(front.X, front.Y, front2.X, front2.Y, Timber);

        // Conical cap: two shingled faces, a ring of rafters, a ridge point.
        Pt apex = new(g.Cx, ty - 14);
        Pt eaveL = new(g.Cx - topHalf - 3, ty + 1);
        Pt eaveF = new(g.Cx, ty + (topHalf / 2) + 3);
        Pt eaveR = new(g.Cx + topHalf + 3, ty + 1);
        Rgba cap = s.Mode == Build.Shell ? Lath : RoofTile;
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
        s.C.FillRect(win.X, win.Y, 2, 4, Glass.Scale(85));
        Pt winR = Bilerp(front, right, front2, right2, 12, 36, den);
        s.C.FillRect(winR.X, winR.Y, 2, 4, Glass);

        // Four sails on a shaft out of the front face; arms and lattice drawn in the plane of the front wall.
        Pt hub = Bilerp(front, right, front2, right2, 32, 52, den);
        hub = new Pt(hub.X + 3, hub.Y + 2);
        Pt P(int du, int dv) => new(hub.X + du, hub.Y - (int)FloorDiv(du, 2) - dv);
        const int arm = 12;
        const int blade = 4;
        foreach ((int sx, int sy) in new[] { (1, 1), (-1, 1), (-1, -1), (1, -1) })
        {
            int px = -sy;
            int py = sx;
            Pt[] sail = [P(sx * 3, sy * 3), P(sx * arm, sy * arm), P((sx * arm) + (px * blade), (sy * arm) + (py * blade)), P((sx * 3) + (px * blade), (sy * 3) + (py * blade))];
            s.C.FillAndOutline(sail, Plaster.Shift(8), Timber);
            for (int k = 1; k <= 2; k++)
            {
                int d = 3 + (k * (arm - 3) / 3);
                Pt a = P(sx * d, sy * d);
                Pt b = P((sx * d) + (px * blade), (sy * d) + (py * blade));
                s.C.Line(a.X, a.Y, b.X, b.Y, Timber.Shift(18));
            }

            Pt tip = P(sx * arm, sy * arm);
            s.C.Line(hub.X, hub.Y, tip.X, tip.Y, Timber);
            s.C.Line(hub.X + 1, hub.Y, tip.X + 1, tip.Y, Wood);
        }

        Disc(s.C, hub, 2, Wood.Shift(16), Timber);
        s.C.Set(hub.X, hub.Y, Gold);

        // Yard: flour sacks by the door and a millstone leaning on the left.
        Cube(s.C, g.Cx + 14, g.Cy + 8, 6, Sack, 55);
        Cube(s.C, g.Cx + 20, g.Cy + 5, 6, Sack, 55);
        Cube(s.C, g.Cx + 17, g.Cy + 4, 5, Sack, 55);
        s.C.FillEllipse(g.Cx - 22, g.Cy + 2, 12, 7, CutStone);
        s.C.FillEllipse(g.Cx - 22, g.Cy + 3, 12, 7, Stone.Scale(70));
        s.C.FillEllipse(g.Cx - 22, g.Cy + 2, 12, 6, CutStone);
        s.C.FillEllipse(g.Cx - 18, g.Cy + 4, 4, 2, Soot);
    }

    // ---- Bakery ---------------------------------------------------------------------------------------------------

    // A half-timbered shop with a striped awning over the counter window and a large chimney; a stone bread oven with a
    // glowing mouth built onto the gable end, a plank table of loaves and flour sacks at the door.
    private static void Bakery(Sketch s, Geo g)
    {
        Box box = Box.Centred(g.Cx + 4, g.Cy - 4, 18, 22);
        Roof roof = Cottage(
            s,
            box,
            11,
            9,
            RoofTile,
            2,
            [new Storey(0, 11, [])],
            new Opening(Hole.Loft, 8, 14, 2, 2),
            [new Storey(0, 11, [new Opening(Hole.Door, 3, 0, 4, 7), new Opening(Hole.Window, 12, 4, 5, 4)])]);
        Awning(s, box.RightWall, 10, 19, 8, 3, Banner, Sack);
        Chimney(s, roof, box.B * 2 / 3, 9);
        if (s.Mode != Build.Done)
        {
            return;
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
        s.C.FillRect(ox + 2, oy - 5, 3, 2, Ember);
        s.C.FillRect(ox + 3, oy - 5, 1, 1, Flame);

        // Table of loaves on two legs, flour sacks beside the door.
        int tx = g.Cx + 8;
        int ty = g.Cy + 10;
        s.C.FillRect(tx, ty - 3, 1, 4, Wood.Scale(70));
        s.C.FillRect(tx + 11, ty - 3, 1, 4, Wood.Scale(70));
        s.C.FillRect(tx - 1, ty - 4, 14, 2, CutWood);
        s.C.FillRect(tx - 1, ty - 3, 14, 1, CutWood.Scale(70));
        Rgba crust = Rgba.Hex(0xC8893A);
        for (int i = 0; i < 3; i++)
        {
            s.C.FillEllipse(tx + 1 + (i * 4), ty - 7, 4, 3, crust);
            s.C.Set(tx + 2 + (i * 4), ty - 7, crust.Shift(30));
        }

        Cube(s.C, g.Cx - 2, g.Cy + 12, 6, Sack, 55);
        Cube(s.C, g.Cx + 24, g.Cy + 5, 6, Sack, 55);
    }

    // ---- Tannery --------------------------------------------------------------------------------------------------

    // A low timber hut under a brown roof; in the yard a drying rack hung with stretched hides and a round tanning vat.
    private static void Tannery(Sketch s, Geo g)
    {
        Box box = Box.Centred(g.Cx + 5, g.Cy - 5, 14, 20);
        Cottage(
            s,
            box,
            9,
            7,
            BrownTile,
            2,
            [new Storey(0, 9, [new Opening(Hole.Window, 5, 3, 4, 4)])],
            null,
            [new Storey(0, 9, [new Opening(Hole.Door, 3, 0, 4, 7), new Opening(Hole.Window, 12, 3, 4, 4)])]);
        if (s.Mode != Build.Done)
        {
            return;
        }

        // Drying rack along the left front edge, three hides on the bar.
        Pt foot0 = new(g.Cx - 26, g.Cy + 2);
        Pt foot1 = new(g.Cx - 8, g.Cy + 11);
        const int bar = 15;
        Rgba[] hides = [Rgba.Hex(0xC9A272), Rgba.Hex(0xA97A4C), Rgba.Hex(0xD7B88A)];
        for (int i = 0; i < 3; i++)
        {
            Pt a = Lerp(foot0, foot1, (2 * i) + 1, 7);
            Pt top = Up(a, bar - 1);
            Rgba tone = hides[i];
            s.C.FillRect(top.X, top.Y, 5, 7, tone);
            s.C.FillRect(top.X, top.Y + 7, 2, 2, tone);
            s.C.FillRect(top.X + 3, top.Y + 7, 2, 2, tone);
            s.C.FillRect(top.X, top.Y, 1, 7, tone.Scale(78));
            s.C.FillRect(top.X + 4, top.Y + 1, 1, 6, tone.Scale(88));
            s.C.Set(top.X + 2, top.Y + 3, tone.Shift(-24));
            s.C.Set(top.X + 1, top.Y + 5, tone.Shift(16));
        }

        foreach (Pt foot in new[] { foot0, foot1 })
        {
            Post(s.C, foot, bar);
        }

        s.C.Line(foot0.X - 2, foot0.Y - bar, foot1.X + 2, foot1.Y - bar, Wood.Shift(16));
        s.C.Line(foot0.X - 2, foot0.Y - bar + 1, foot1.X + 2, foot1.Y - bar + 1, Wood.Scale(70));

        // Vat: hooped staves under a rim holding brown liquor.
        int vx = g.Cx + 16;
        int vy = g.Cy + 11;
        s.C.FillEllipse(vx - 7, vy - 3, 14, 5, Wood.Scale(70));
        s.C.FillRect(vx - 7, vy - 7, 14, 6, Wood);
        s.C.FillRect(vx - 7, vy - 7, 3, 6, Wood.Shift(14));
        s.C.FillRect(vx - 7, vy - 4, 14, 1, Steel.Scale(50));
        s.C.FillEllipse(vx - 7, vy - 10, 14, 7, Wood.Shift(22));
        s.C.FillEllipse(vx - 5, vy - 9, 10, 5, Rgba.Hex(0x4B3B22));
        s.C.Set(vx - 2, vy - 8, Rgba.Hex(0x7A6A44));
        s.C.Set(vx + 1, vy - 7, Rgba.Hex(0x7A6A44));

        // A bundle of limed hides on the ground.
        Cube(s.C, g.Cx + 4, g.Cy + 14, 5, Rgba.Hex(0xD7B88A), 50);
    }

    // ---- Weaver ---------------------------------------------------------------------------------------------------

    // A cottage under a blue roof with an upright loom in the yard: frame, warp threads, a patterned cloth below the
    // heddle bar; bolts of dyed cloth stacked on the left.
    private static void Weaver(Sketch s, Geo g)
    {
        Box box = Box.Centred(g.Cx - 4, g.Cy - 4, 16, 22);
        Cottage(
            s,
            box,
            11,
            9,
            BlueTile,
            2,
            [new Storey(0, 11, [new Opening(Hole.Window, 6, 4, 4, 4)])],
            new Opening(Hole.Loft, 7, 14, 2, 2),
            [new Storey(0, 11, [new Opening(Hole.Door, 3, 0, 4, 7), new Opening(Hole.Window, 12, 4, 4, 4)])]);
        if (s.Mode != Build.Done)
        {
            return;
        }

        Wall loom = new(new Pt(g.Cx + 8, g.Cy + 11), 14, false);
        Rgba[] warp = [Sack, Rgba.Hex(0x3F5E9C), Sack, Banner];
        const int beamTop = 17;
        const int beamBottom = 3;
        for (int u = 1; u < loom.Length - 1; u++)
        {
            for (int v = beamBottom + 1; v < beamTop; v++)
            {
                bool woven = v <= beamBottom + 5;
                Rgba thread = warp[u % warp.Length];
                Put(s, loom, u, v, woven ? (((u / 2) + (v / 2)) % 2 == 0 ? thread : thread.Scale(70)) : thread.Scale(88));
            }
        }

        for (int u = 0; u < loom.Length; u++)
        {
            Put(s, loom, u, beamTop, Timber);
            Put(s, loom, u, beamTop - 1, Wood);
            Put(s, loom, u, beamBottom, Timber);
            Put(s, loom, u, beamBottom + 7, Wood.Shift(12));
        }

        foreach (int u in new[] { 0, loom.Length - 1 })
        {
            for (int v = 0; v <= beamTop; v++)
            {
                Put(s, loom, u, v, v % 5 == 0 ? Wood.Shift(14) : Timber);
            }
        }

        Put(s, loom, 5, beamBottom + 7, Gold);
        Put(s, loom, 6, beamBottom + 7, Gold);

        // Bolts of cloth: two below, one on top.
        foreach ((int dx, int dy, Rgba color) in new[] { (-20, 5, Banner), (-13, 8, BlueTile.Shift(20)), (-17, 1, Sack) })
        {
            int x = g.Cx + dx;
            int y = g.Cy + dy;
            s.C.FillRect(x, y, 9, 4, color);
            s.C.FillRect(x, y, 9, 1, color.Shift(24));
            s.C.FillRect(x + 8, y, 1, 4, color.Scale(62));
            s.C.FillRect(x, y + 3, 9, 1, color.Scale(72));
            s.C.Set(x + 2, y + 1, color.Scale(80));
        }
    }

    // ---- Fields and pastures --------------------------------------------------------------------------------------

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

    // A fenced paddock: grass floor with tufts, a two-rail fence round the plot with a gate at the front right, hay and a
    // water trough, two sheep and a cow. The fence (s1 posts, s2 rails) is the construction; the floor and animals come last.
    private static void Pasture(Sketch s, Geo g)
    {
        s.Body = Box.Centred(g.Cx, g.Cy, 24, 24);
        s.WallH = 4;
        Pt[] ring = Diamond(g.Cx, g.Cy, g.Hw - 4, g.Hh - 2);
        if (s.Mode != Build.Frame)
        {
            s.C.FillPolygon(Diamond(g.Cx, g.Cy, g.Hw - 2, g.Hh - 1), Turf.Scale(92));
            for (int gy = -g.Hh; gy <= g.Hh; gy += 5)
            {
                for (int gx = -g.Hw; gx <= g.Hw; gx += 6)
                {
                    uint h = TileArt.Hash(330, (uint)(gx + 100), (uint)(gy + 100));
                    int x = g.Cx + gx + (int)(h % 4);
                    int y = g.Cy + gy + (int)((h >> 4) % 3);
                    bool inside = (Math.Abs(gx) * g.Hh) + (Math.Abs(gy) * g.Hw) <= g.Hw * g.Hh * 8 / 10;
                    if (!inside || h % 3 != 0)
                    {
                        continue;
                    }

                    Rgba blade = Turf.Shift(-22 + (int)((h >> 8) % 3 * 10));
                    s.C.Set(x, y, blade);
                    s.C.Set(x - 1, y - 1, blade.Shift(14));
                    s.C.Set(x + 1, y - 1, blade.Shift(8));
                    if (h % 17 == 0)
                    {
                        s.C.Set(x, y - 2, Rgba.Hex(0xF2E26A));
                    }
                }
            }
        }

        // Back fence first, the animals and props, then the front fence over them.
        Fence(s, ring[3], ring[0], false);
        Fence(s, ring[0], ring[1], false);
        if (s.Mode == Build.Done)
        {
            // Hay bales in the back corner and a water trough along the right.
            Cube(s.C, g.Cx - 30, g.Cy - 3, 8, Straw, 45);
            Cube(s.C, g.Cx - 22, g.Cy - 8, 7, Straw.Shift(-10), 45);
            Cube(s.C, g.Cx - 24, g.Cy - 12, 6, Straw, 45);
            Trough(s.C, g.Cx + 22, g.Cy - 8);
            Sheep(s.C, g.Cx - 4, g.Cy - 6, true);
            Sheep(s.C, g.Cx - 16, g.Cy + 3, false);
            Cow(s.C, g.Cx + 6, g.Cy + 5);
            Sheep(s.C, g.Cx + 20, g.Cy + 8, true);
        }

        Fence(s, ring[3], ring[2], false);
        Fence(s, ring[2], ring[1], true);
    }

    // A fence from `a` to `b`: posts every 8 px, two rails; with a gate the third span is a swung-open gate leaf.
    private static void Fence(Sketch s, Pt a, Pt b, bool gate)
    {
        int spans = Math.Max(2, Math.Abs(b.X - a.X) / 8);
        const int railLow = 2;
        const int railHigh = 5;
        for (int i = 0; i <= spans; i++)
        {
            Pt p = Lerp(a, b, i, spans);
            bool gatePost = gate && i is 3 or 4;
            if (s.Mode != Build.Frame && i < spans)
            {
                Pt q = Lerp(a, b, i + 1, spans);
                bool leaf = gate && i == 3;
                Rgba rail = leaf ? Lath : Wood.Shift(16);
                s.C.Line(p.X, p.Y - railLow, q.X, q.Y - railLow, rail);
                s.C.Line(p.X, p.Y - railLow + 1, q.X, q.Y - railLow + 1, rail.Scale(62));
                if (s.Mode == Build.Done)
                {
                    s.C.Line(p.X, p.Y - railHigh, q.X, q.Y - railHigh, rail);
                    s.C.Line(p.X, p.Y - railHigh + 1, q.X, q.Y - railHigh + 1, rail.Scale(62));
                    if (leaf)
                    {
                        s.C.Line(p.X, p.Y - railLow, q.X, q.Y - railHigh, Timber);
                    }
                }
            }

            int tall = gatePost ? 8 : 6;
            s.C.FillRect(p.X, p.Y - tall, 2, tall + 1, Wood);
            s.C.FillRect(p.X, p.Y - tall, 1, tall + 1, Wood.Shift(20));
            s.C.Set(p.X, p.Y - tall - 1, Wood.Shift(34));
        }
    }

    // A wooden water trough lying along the right-ascending direction.
    private static void Trough(Canvas c, int x, int y)
    {
        c.FillRect(x - 6, y - 3, 13, 4, Wood);
        c.FillRect(x - 6, y - 4, 13, 1, Wood.Shift(24));
        c.FillRect(x - 5, y - 3, 11, 1, Rgba.Hex(0x4F86A8));
        c.FillRect(x - 6, y, 13, 1, Wood.Scale(60));
        c.FillRect(x - 5, y + 1, 1, 2, Wood.Scale(60));
        c.FillRect(x + 5, y + 1, 1, 2, Wood.Scale(60));
    }

    // A sheep standing on (x, y): a wool body with a lit top, a dark head at the front, four dark legs.
    private static void Sheep(Canvas c, int x, int y, bool faceRight)
    {
        Rgba wool = Rgba.Hex(0xEFEBE0);
        Rgba dark = Rgba.Hex(0x3A3430);
        int dir = faceRight ? 1 : -1;
        c.FillRect(x - 3, y - 2, 1, 2, dark);
        c.FillRect(x + 2, y - 2, 1, 2, dark);
        c.FillEllipse(x - 5, y - 8, 10, 7, wool.Scale(78));
        c.FillEllipse(x - 5, y - 8, 10, 6, wool);
        c.FillRect(x - 3, y - 8, 5, 1, wool.Shift(12));
        c.Set(x - 2, y - 5, wool.Scale(86));
        c.Set(x + 1, y - 4, wool.Scale(86));
        int hx = faceRight ? x + 4 : x - 6;
        c.FillRect(hx, y - 7, 3, 3, dark);
        c.Set(hx + (dir > 0 ? 2 : 0), y - 8, dark);
    }

    // A cow standing on (x, y), facing right: a white body with brown patches, a head with horns, a tail.
    private static void Cow(Canvas c, int x, int y)
    {
        Rgba hide = Rgba.Hex(0xF3EFE6);
        Rgba patch = Rgba.Hex(0x6B4A2B);
        c.FillRect(x - 5, y - 3, 2, 3, hide.Scale(70));
        c.FillRect(x - 5, y - 3, 1, 3, patch);
        c.FillRect(x + 3, y - 3, 2, 3, hide.Scale(78));
        c.FillRect(x - 6, y - 10, 13, 7, hide);
        c.FillRect(x - 6, y - 10, 13, 1, hide.Shift(8));
        c.FillRect(x - 6, y - 4, 13, 1, hide.Scale(72));
        c.FillRect(x - 4, y - 10, 4, 3, patch);
        c.FillRect(x + 2, y - 8, 3, 3, patch);
        c.FillRect(x + 7, y - 11, 4, 4, patch);
        c.Set(x + 10, y - 8, Rgba.Hex(0xE8A8A0));
        c.Set(x + 7, y - 12, Sack);
        c.Set(x + 10, y - 12, Sack);
        c.Set(x + 9, y - 10, Soot);
        c.Line(x - 7, y - 9, x - 8, y - 5, patch);
    }
}
