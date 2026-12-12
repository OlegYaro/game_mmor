namespace ArtGen;

// Step 4, wave 4.17 (A3-29): the infirmary. A long whitewashed hall of one storey with a row of small windows, a wide door under a
// hood with a white board and a red cross over it, and stretchers leaning by the door; level II stands on a stone base under slate
// with a second chimney. Stages as everywhere: s1 the bare frame, s2 under scaffolding, s3 finished.
public static partial class BuildingArt
{
    private static readonly Rgba Whitewash = Rgba.Hex(0xF1ECE0);
    private static readonly Rgba CrossRed = Rgba.Hex(0xB3262A);
    private static readonly Rgba Canvas = Rgba.Hex(0xCFC6A8);

    private static void Infirmary(Sketch s, Geo g, int level)
    {
        const int a = 22;
        const int b = 40;
        const int h = 14;
        const int roofH = 14;
        Box box = Box.Centred(g.Cx, g.Cy - 1, a, b);
        Opening door = new(Hole.Door, (b / 2) - 3, 0, 7, 10);
        Storey[] left = [new Storey(0, h, [new Opening(Hole.Window, 8, 5, 4, 5)])];
        Storey[] right = [new Storey(0, h, [new Opening(Hole.Window, 4, 5, 4, 5), new Opening(Hole.Window, 11, 5, 4, 5), door,
            new Opening(Hole.Window, b - 15, 5, 4, 5), new Opening(Hole.Window, b - 8, 5, 4, 5)])];
        Roof roof = Cottage(s, box, h, roofH, level >= 2 ? Slate : RoofTile, level >= 2 ? 4 : 3, left, new Opening(Hole.Loft, (a / 2) - 1, h + 3, 2, 3), right);
        Awning(s, box.RightWall, door.U - 1, door.U + door.W + 1, door.H + 1, 3, RoofTile, RoofTile.Shift(-10));
        if (s.Mode != Build.Frame)
        {
            Step(s, box.RightWall, door.U - 2, door.U + door.W + 2, Footing.Shift(18));
        }

        Chimney(s, roof, b / 4, 5);
        if (level >= 2)
        {
            Chimney(s, roof, b * 3 / 4, 5);
        }

        if (s.Mode != Build.Done)
        {
            return;
        }

        // The whitewash over the half-timbering: the walls between the openings lighten.
        WashWall(s, box.RightWall, b, h);
        WashWall(s, box.LeftWall, a, h);

        // The white board with a red cross over the door.
        Pt sign = box.RightWall.At(door.U + 1, door.H + 4);
        s.C.FillRect(sign.X - 1, sign.Y - 1, 7, 7, Timber);
        s.C.FillRect(sign.X, sign.Y, 5, 5, Whitewash);
        s.C.FillRect(sign.X + 2, sign.Y, 1, 5, CrossRed);
        s.C.FillRect(sign.X, sign.Y + 2, 5, 1, CrossRed);

        // Two stretchers leaning against the wall by the door.
        Pt foot = box.RightWall.At(door.U + door.W + 3, 0);
        for (int k = 0; k < 2; k++)
        {
            int x = foot.X + (k * 4);
            s.C.Line(x, foot.Y, x + 2, foot.Y - 9, Timber);
            s.C.Line(x + 2, foot.Y + 1, x + 4, foot.Y - 8, Timber);
            s.C.Line(x + 1, foot.Y - 2, x + 3, foot.Y - 7, Canvas);
        }
    }

    // Lightens the plaster of `wall` (length `len`, height `h`) to whitewash, leaving the timbers, openings and roof alone.
    private static void WashWall(Sketch s, Wall wall, int len, int h)
    {
        for (int u = 0; u < len; u++)
        {
            for (int v = 1; v < h; v++)
            {
                Pt p = wall.At(u, v);
                Rgba c = s.C.Get(p.X, p.Y);
                if (c == Plaster)
                {
                    s.C.Set(p.X, p.Y, Whitewash);
                }
                else if (c == Plaster.Scale(82))
                {
                    s.C.Set(p.X, p.Y, Whitewash.Scale(82));
                }
            }
        }
    }
}
