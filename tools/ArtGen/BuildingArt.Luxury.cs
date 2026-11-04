namespace ArtGen;

// Wave 3 (К13): the luxury buildings. The tavern is a two-storey half-timbered house with a jetty, a wide door under a hood,
// a hanging sign with a tankard on a bracket and barrels by the door; the chapel is a masonry hall under a steep slate roof
// with a pointed window in the gable end, a stepped door and a small open belfry with a bell and a cross on the ridge.
// Stages as everywhere: s1 the bare frame, s2 under scaffolding, s3 finished.
public static partial class BuildingArt
{
    private static readonly Rgba Ale = Rgba.Hex(0xC98A2E);
    private static readonly Rgba Bronze = Rgba.Hex(0xB07A3A);

    private static void Tavern(Sketch s, Geo g)
    {
        const int a = 22;
        const int b = 34;
        const int h = 22;
        const int roofH = 13;
        Box box = Box.Centred(g.Cx + 2, g.Cy - 1, a, b);
        Opening door = new(Hole.Door, 5, 0, 6, 9);
        Storey[] left = [new Storey(0, 11, [new Opening(Hole.Window, 9, 4, 4, 4)]), new Storey(11, h, [new Opening(Hole.Window, 4, 14, 4, 5), new Opening(Hole.Window, 14, 14, 4, 5)])];
        Storey[] right = [new Storey(0, 11, [door, new Opening(Hole.Window, 15, 4, 5, 4), new Opening(Hole.Window, 24, 4, 5, 4)]),
            new Storey(11, h, [new Opening(Hole.Window, 5, 14, 4, 5), new Opening(Hole.Window, 15, 14, 4, 5), new Opening(Hole.Window, 25, 14, 4, 5)])];
        Roof roof = Cottage(s, box, h, roofH, RoofTile, 3, left, new Opening(Hole.Loft, (a / 2) - 1, h + 3, 2, 3), right);
        Jetty(s, box.LeftWall, 11);
        Jetty(s, box.RightWall, 11);
        Awning(s, box.RightWall, 3, 13, door.H + 1, 3, RoofTile, RoofTile.Shift(-10));
        if (s.Mode != Build.Frame)
        {
            Step(s, box.RightWall, 3, 13, Footing.Shift(18));
        }

        Dormer(s, roof, 10, 40);
        Chimney(s, roof, b * 3 / 4, 6);
        if (s.Mode != Build.Done)
        {
            return;
        }

        // The sign: a bracket out of the upper storey and a board with a tankard, hanging over the door.
        Pt bracket = box.RightWall.At(2, 13);
        s.C.Line(bracket.X, bracket.Y, bracket.X + 7, bracket.Y - 3, Timber);
        s.C.Line(bracket.X + 3, bracket.Y - 1, bracket.X + 3, bracket.Y + 1, Timber.Scale(80));
        s.C.Line(bracket.X + 6, bracket.Y - 2, bracket.X + 6, bracket.Y, Timber.Scale(80));
        s.C.FillRect(bracket.X + 2, bracket.Y + 1, 6, 5, CutWood);
        s.C.FillRect(bracket.X + 4, bracket.Y + 2, 2, 3, Ale);
        s.C.Set(bracket.X + 6, bracket.Y + 3, Ale.Scale(70));
        s.C.FillRect(bracket.X + 4, bracket.Y + 2, 2, 1, Plaster.Shift(20));

        // Barrels and a crate by the door.
        Pt foot = box.RightWall.At(16, 0);
        Barrel(s.C, foot.X + 3, foot.Y + 6);
        Barrel(s.C, foot.X + 8, foot.Y + 4);
        Crate(s.C, foot.X - 4, foot.Y + 8, 5);
    }

    private static void Chapel(Sketch s, Geo g)
    {
        const int a = 24;
        const int b = 40;
        const int h = 16;
        const int roofH = 20;
        Box box = Box.Centred(g.Cx, g.Cy - 2, a, b);
        Opening door = new(Hole.Door, (b / 2) - 3, 0, 6, 10);
        Storey[] left = [new Storey(0, h, [])];
        Storey[] right = [new Storey(0, h, [new Opening(Hole.Window, 6, 6, 3, 7), door, new Opening(Hole.Window, b - 10, 6, 3, 7)])];
        Roof roof = Cottage(s, box, h, roofH, Slate, h, left, new Opening(Hole.Window, (a / 2) - 2, h + 4, 4, 8), right);
        if (s.Mode != Build.Frame)
        {
            Step(s, box.RightWall, door.U - 2, door.U + door.W + 2, Footing.Shift(18));
        }

        Belfry(s, roof.RidgeAt(b / 4));
    }

    // A square open belfry standing on the ridge at `p`: stone corner posts, a bell in the opening, a pyramid cap and a cross.
    private static void Belfry(Sketch s, Pt p)
    {
        if (s.Mode == Build.Frame)
        {
            return;
        }

        const int body = 12;
        const int open = 6;
        int top = p.Y - body;
        Rgba stone = Footing.Shift(10);
        for (int x = p.X - 4; x <= p.X + 3; x++)
        {
            bool left = x < p.X;
            int bottom = left ? p.Y + 2 + ((x - (p.X - 4)) / 2) : p.Y + 3 - ((x - p.X) / 2);
            for (int y = top; y <= bottom; y++)
            {
                bool hole = y > top + 2 && y < top + 2 + open && x > p.X - 3 && x < p.X + 2;
                Rgba c = hole ? Rgba.Hex(0x1E1A1C) : (y - top) % 4 == 3 ? stone.Shift(-16) : stone;
                s.C.Set(x, y, left != s.Flipped ? c.Scale(82) : c);
            }
        }

        // The bell in the opening.
        s.C.FillRect(p.X - 1, top + 4, 2, 3, Bronze);
        s.C.Set(p.X - 2, top + 6, Bronze.Scale(80));
        s.C.Set(p.X + 1, top + 6, Bronze.Scale(80));

        // A pyramid cap of slate and a cross over it.
        for (int k = 0; k < 5; k++)
        {
            s.C.FillRect(p.X - 4 + k, top - k, 8 - (2 * k), 1, k % 2 == 0 ? Slate : Slate.Shift(14));
        }

        int cross = top - 5;
        s.C.Line(p.X, cross, p.X, cross - 5, Gold);
        s.C.Line(p.X - 2, cross - 3, p.X + 2, cross - 3, Gold);
    }
}
