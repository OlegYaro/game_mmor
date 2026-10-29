namespace ArtGen;

// Slice 1d: the buildings of the faction settlements that grow by level. A human well is a round stone ring with two posts,
// a little shingle roof, a windlass and a bucket. The orcs live in hide huts (a cone of stitched hides on poles, a dark door
// flap, red paint and bones), their chieftain in a large hide hall on a log skirt with a war banner and tusks at the door,
// and they gather at a big bonfire with a spit. These have no scaffolding: like the campfire their construction stages are
// the pegged-out ghost, the lower third with plank piles, the lower two thirds and the finished frame.
public static partial class BuildingArt
{
    private static readonly Rgba Hide = Rgba.Hex(0x9C7A52);
    private static readonly Rgba HideDark = Rgba.Hex(0x6E5236);
    private static readonly Rgba OrcRed = Rgba.Hex(0x9E2B25);
    private static readonly Rgba Bone = Rgba.Hex(0xE4DCC4);

    // Buildings drawn without a shell or scaffolding (their stages crop the finished frame).
    private static bool IsSimple(string id) => id is "campfire" or "well" or "orc_bonfire" or "orc_hut" or "orc_hall";

    private static void Well(Canvas c, Geo g)
    {
        // The ring: a short cylinder of stones, dark water inside.
        int rx = 9;
        int ry = 4;
        int h = 6;
        Pt top = new(g.Cx, g.Cy - h);
        for (int dx = -rx; dx <= rx; dx++)
        {
            int dy = (int)Math.Round(ry * Math.Sqrt(1.0 - ((double)(dx * dx) / (rx * rx))));
            Rgba stone = (((dx + rx) / 3) % 2 == 0 ? Stone : Stone.Shift(-14)).Scale(dx < 0 ? 82 : 100);
            c.Line(g.Cx + dx, top.Y + dy, g.Cx + dx, g.Cy + dy, stone);
            c.Set(g.Cx + dx, top.Y + dy + (h / 2), stone.Scale(70));
        }

        c.FillEllipse(top.X - rx, top.Y - ry, (2 * rx) + 1, (2 * ry) + 1, CutStone);
        c.FillEllipse(top.X - rx + 2, top.Y - ry + 1, (2 * rx) - 3, (2 * ry) - 1, Rgba.Hex(0x23384C));
        c.Set(top.X + 2, top.Y - 1, Rgba.Hex(0x5C7C9C));

        // Two posts, the windlass with its rope and bucket, and a small shingle roof.
        const int postH = 16;
        Pt left = new(g.Cx - rx + 1, g.Cy - 1);
        Pt right = new(g.Cx + rx - 1, g.Cy - 1);
        Post(c, left, postH);
        Post(c, right, postH);
        c.Line(left.X, left.Y - postH + 4, right.X, right.Y - postH + 4, Wood);
        c.Line(g.Cx, left.Y - postH + 5, g.Cx, top.Y - 2, CutWood.Scale(70));
        c.FillRect(g.Cx - 2, top.Y - 5, 4, 4, Rgba.Hex(0x7A5230));
        c.FillRect(g.Cx - 2, top.Y - 4, 4, 1, Rgba.Hex(0x4A4A50));
        Pt ridgeL = new(left.X - 2, left.Y - postH);
        Pt ridgeR = new(right.X + 2, right.Y - postH);
        Pt peak = new(g.Cx, left.Y - postH - 7);
        c.FillAndOutline([ridgeL, peak, ridgeR, new Pt(g.Cx, left.Y - postH + 2)], RoofTile, Ridge);
        c.Line(peak.X, peak.Y, g.Cx, left.Y - postH + 2, Ridge);
    }

    private static void OrcBonfire(Canvas c, Geo g)
    {
        Campfire(c, g);

        // A spit on two forked posts across the fire, a haunch on it, and a pole with a skull.
        Pt left = new(g.Cx - 11, g.Cy + 1);
        Pt right = new(g.Cx + 11, g.Cy + 1);
        Post(c, left, 11);
        Post(c, right, 11);
        c.Set(left.X - 1, left.Y - 12, Timber);
        c.Set(right.X + 1, right.Y - 12, Timber);
        c.Line(left.X, left.Y - 10, right.X, right.Y - 10, Wood.Shift(10));
        c.FillEllipse(g.Cx - 3, left.Y - 12, 7, 4, Rgba.Hex(0x8A3F24));
        c.Set(g.Cx + 3, left.Y - 11, Bone);
        Pt pole = new(g.Cx + 6, g.Cy - 5);
        Post(c, pole, 14);
        c.FillEllipse(pole.X - 2, pole.Y - 18, 5, 4, Bone);
        c.Set(pole.X - 1, pole.Y - 16, Timber);
        c.Set(pole.X + 1, pole.Y - 16, Timber);
    }

    private static void OrcHut(Canvas c, Geo g) => HideCone(c, new Pt(g.Cx, g.Cy), g.Hw - 5, g.Hh - 2, 30, false);

    private static void OrcHall(Canvas c, Geo g)
    {
        // A skirt of upright logs round the base, the great hide cone on it, the war banner and tusks at the door.
        int rx = g.Hw - 6;
        int ry = g.Hh - 3;
        for (int dx = -rx; dx <= rx; dx += 2)
        {
            int dy = (int)Math.Round(ry * Math.Sqrt(1.0 - ((double)(dx * dx) / (rx * rx))));
            Rgba log = (dx / 2 % 2 == 0 ? Bark : Bark.Shift(14)).Scale(dx < 0 ? 80 : 100);
            c.FillRect(g.Cx + dx, g.Cy + dy - 8, 2, 8, log);
            c.Set(g.Cx + dx, g.Cy + dy - 9, CutWood.Scale(80));
        }

        HideCone(c, new Pt(g.Cx, g.Cy - 7), rx - 2, ry - 2, 46, true);
        Flag(c, new Pt(g.Cx + rx - 2, g.Cy + 2), 40, OrcRed);
        c.FillEllipse(g.Cx + rx - 4, g.Cy - 40, 5, 4, Bone);
    }

    // A cone of stitched hides on a base ellipse (rx, ry) around the footprint's centre, `rise` pixels tall: lit on the right,
    // the poles crossing out of the top, a dark door flap on the front left, a band of red paint; a hall gets tusks at the door.
    private static void HideCone(Canvas c, Pt centre, int rx, int ry, int rise, bool tusks)
    {
        Geo g = new(0, 0, centre.X, centre.Y, 0, 0, 0, 0);
        Pt apex = new(g.Cx, g.Cy - rise);
        List<Pt> outline = [apex];
        for (int dx = -rx; dx <= rx; dx++)
        {
            outline.Add(new Pt(g.Cx + dx, g.Cy + (int)Math.Round(ry * Math.Sqrt(1.0 - ((double)(dx * dx) / (rx * rx))))));
        }

        c.FillPolygon(outline, HideDark);
        for (int dx = -rx; dx <= rx; dx++)
        {
            int dy = (int)Math.Round(ry * Math.Sqrt(1.0 - ((double)(dx * dx) / (rx * rx))));
            int light = 70 + (30 * (dx + rx) / (2 * rx));
            bool seam = (dx + rx) % 7 == 0;
            Rgba hide = (seam ? HideDark : (((dx + rx) / 7) % 2 == 0 ? Hide : Hide.Shift(-10))).Scale(light);
            c.Line(g.Cx + dx, g.Cy + dy, apex.X + (dx / 6), apex.Y, hide);
        }

        // The red band a third of the way up.
        for (int dx = -rx; dx <= rx; dx++)
        {
            int dy = (int)Math.Round(ry * Math.Sqrt(1.0 - ((double)(dx * dx) / (rx * rx))));
            Pt foot = new(g.Cx + dx, g.Cy + dy);
            Pt p = Lerp(foot, apex, 1, 3);
            c.Set(p.X, p.Y, OrcRed.Scale(70 + (30 * (dx + rx) / (2 * rx))));
            c.Set(p.X, p.Y + 1, OrcRed.Scale(60 + (30 * (dx + rx) / (2 * rx))));
        }

        // Poles out of the top.
        foreach (int lean in new[] { -5, -1, 4 })
        {
            c.Line(apex.X, apex.Y + 2, apex.X + lean, apex.Y - 6, Timber);
        }

        // The door flap on the front left, laced back.
        Pt door = new(g.Cx - (rx / 3), g.Cy + ry - 1);
        int doorH = rise / 3;
        c.FillPolygon([new Pt(door.X - 4, door.Y), new Pt(door.X, door.Y - doorH), new Pt(door.X + 4, door.Y + 1)], Attic);
        c.Line(door.X, door.Y - doorH, door.X + 4, door.Y + 1, HideDark);
        if (tusks)
        {
            c.Line(door.X - 7, door.Y + 1, door.X - 5, door.Y - 7, Bone);
            c.Line(door.X + 7, door.Y + 2, door.X + 5, door.Y - 6, Bone);
        }
        else
        {
            c.FillEllipse(door.X + 6, door.Y - doorH, 3, 3, Bone);
        }
    }
}
