namespace ArtGen;

// Wave 4a: the buildings of the war economy (ADR 0035). The siege workshop is a broad timber hangar under a brown tile roof with a
// wide barn door, a stack of stone shot and a mantlet leaning on the wall; the scout lodge is a small hut with a lookout pole and a
// pennant; the stable is a long barn with a wide door, a hay bale and a hitching rail. Stages as everywhere: s1 the bare frame, s2
// under scaffolding, s3 finished.
public static partial class BuildingArt
{
    private static void SiegeWorkshop(Sketch s, Geo g)
    {
        const int a = 40;
        const int b = 44;
        const int h = 20;
        const int roofH = 14;
        Box box = Box.Centred(g.Cx, g.Cy - 2, a, b);
        Opening door = new(Hole.BarnDoor, 10, 0, 14, 14);
        Storey[] left = [new Storey(0, h, [new Opening(Hole.Window, 8, 9, 4, 5), new Opening(Hole.Window, 26, 9, 4, 5)])];
        Storey[] right = [new Storey(0, h, [door, new Opening(Hole.Window, 30, 9, 4, 5)])];
        Roof roof = Cottage(s, box, h, roofH, BrownTile, 4, left, new Opening(Hole.Hayloft, (a / 2) - 3, h + 2, 6, 6), right);
        if (s.Mode != Build.Done)
        {
            return;
        }

        // Stone shot stacked by the door, a mantlet (a plank shield on legs) leaning on the wall and a pennant on the ridge.
        Pt foot = box.RightWall.At(30, 0);
        Barrel(s.C, foot.X + 6, foot.Y + 6);
        for (int i = 0; i < 3; i++)
        {
            s.C.FillEllipse(foot.X + 10 + (i * 4), foot.Y + 8 - (i % 2), 4, 3, Stone.Shift(i * 5));
        }

        Pt shield = box.RightWall.At(2, 0);
        s.C.FillRect(shield.X - 6, shield.Y + 1, 8, 9, Plank);
        s.C.FillRect(shield.X - 6, shield.Y + 1, 8, 1, Plank.Shift(20));
        s.C.Line(shield.X - 4, shield.Y + 1, shield.X - 4, shield.Y + 9, Timber);
        s.C.Line(shield.X - 1, shield.Y + 1, shield.X - 1, shield.Y + 9, Timber);
        Flag(s.C, roof.RidgeAt(b / 3), 14, Banner);
    }

    private static void ScoutLodge(Sketch s, Geo g)
    {
        const int a = 22;
        const int b = 26;
        const int h = 14;
        const int roofH = 10;
        Box box = Box.Centred(g.Cx, g.Cy - 2, a, b);
        Opening door = new(Hole.Door, 6, 0, 5, 9);
        Storey[] left = [new Storey(0, h, [new Opening(Hole.Window, 8, 5, 4, 5)])];
        Storey[] right = [new Storey(0, h, [door, new Opening(Hole.Window, 15, 5, 4, 5)])];
        Cottage(s, box, h, roofH, RoofTile, 3, left, new Opening(Hole.Loft, (a / 2) - 1, h + 3, 2, 3), right);
        if (s.Mode != Build.Frame)
        {
            Step(s, box.RightWall, door.U - 1, door.U + door.W + 1, Footing.Shift(18));
        }

        if (s.Mode != Build.Done)
        {
            return;
        }

        // A lookout pole with a green pennant beside the hut and a bundle of arrows leaning on the wall.
        Pt pole = box.RightWall.At(b - 3, 0);
        Flag(s.C, new Pt(pole.X + 5, pole.Y + 5), 34, Turf.Scale(75));
        Pt quiver = box.RightWall.At(1, 0);
        s.C.FillRect(quiver.X - 4, quiver.Y + 2, 3, 7, Bark);
        s.C.Line(quiver.X - 4, quiver.Y + 2, quiver.X - 5, quiver.Y - 1, CutWood);
        s.C.Line(quiver.X - 2, quiver.Y + 2, quiver.X - 1, quiver.Y - 1, CutWood);
    }

    private static void Stable(Sketch s, Geo g)
    {
        const int a = 22;
        const int b = 38;
        const int h = 16;
        const int roofH = 11;
        Box box = Box.Centred(g.Cx + 2, g.Cy - 1, a, b);
        Opening door = new(Hole.BarnDoor, 6, 0, 12, 12);
        Storey[] left = [new Storey(0, h, [new Opening(Hole.Window, 9, 6, 4, 5)])];
        Storey[] right = [new Storey(0, h, [door, new Opening(Hole.Window, 22, 6, 4, 5), new Opening(Hole.Window, 30, 6, 4, 5)])];
        Cottage(s, box, h, roofH, RoofTile, 4, left, new Opening(Hole.Hayloft, (a / 2) - 3, h + 2, 6, 6), right);
        if (s.Mode != Build.Done)
        {
            return;
        }

        // A hay bale by the door and a hitching rail of two posts and a bar.
        Pt foot = box.RightWall.At(20, 0);
        s.C.FillRect(foot.X + 2, foot.Y + 6, 7, 5, Straw);
        s.C.FillRect(foot.X + 2, foot.Y + 6, 7, 1, Straw.Shift(18));
        s.C.Line(foot.X + 4, foot.Y + 7, foot.X + 4, foot.Y + 10, Straw.Scale(70));
        Pt rail = box.RightWall.At(4, 0);
        s.C.Line(rail.X + 6, rail.Y + 10, rail.X + 6, rail.Y + 4, Timber);
        s.C.Line(rail.X + 16, rail.Y + 14, rail.X + 16, rail.Y + 8, Timber);
        s.C.Line(rail.X + 6, rail.Y + 5, rail.X + 16, rail.Y + 9, Timber.Shift(14));
    }
}
