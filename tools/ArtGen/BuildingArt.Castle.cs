namespace ArtGen;

// Wave 5a (CON-010): the town hall III is the castle, the centre of the fortress era — no longer the half-timbered hall with a
// belfry but a stone keep with a merloned roof walk, three corner turrets taller than the keep (the back one and the two side
// ones; the front corner stays open so the gate shows), arrow slits, an iron-bound gate under an arch and the chief's banner over
// the keep. Stages as for the fortifications: s1 the bare corner posts, s2 rough stone under scaffolding, s3 dressed stone.
public static partial class BuildingArt
{
    private const int KeepHeight = 38;
    private const int TurretHeight = 50;

    private static void Castle(Sketch s, Geo g)
    {
        Part keep = new(6, 42, 6, 42, true, true);
        Box keepBox = PartBox(g, keep);
        Rise(s, keepBox, KeepHeight);
        if (s.Mode == Build.Frame)
        {
            BareFrame(s, keepBox, KeepHeight);
            return;
        }

        // Back to front: the back turret, the keep, the two side turrets.
        Part back = new(0, 13, 0, 13, true, true);
        Part left = new(0, 13, 35, 48, true, true);
        Part right = new(35, 48, 0, 13, true, true);
        Rampart(s, g, [back], 13, TurretHeight, 2, []);
        Rampart(s, g, [keep], 36, KeepHeight, 2, []);
        Rampart(s, g, [left], 13, TurretHeight, 2, []);
        Rampart(s, g, [right], 13, TurretHeight, 2, []);
        if (s.Mode != Build.Done)
        {
            return;
        }

        // The gate: a dark arch with an iron-bound door under it, a stone sill, on the keep's front right face.
        Wall face = keepBox.RightWall;
        int gateU = (face.Length / 2) - 4;
        Fill(s, face, gateU, 0, 9, 12, Attic);
        Fill(s, face, gateU + 1, 0, 7, 10, Timber.Shift(-10));
        for (int v = 2; v < 10; v += 3)
        {
            Fill(s, face, gateU + 1, v, 7, 1, Iron);
        }

        Fill(s, face, gateU - 1, 12, 11, 1, Brick.Shift(26));
        Fill(s, face, gateU - 1, 0, 11, 1, Footing.Shift(18));

        // Arrow slits on the keep's faces, two per face high up, and on the turrets' faces.
        foreach (Wall w in new[] { keepBox.LeftWall, keepBox.RightWall })
        {
            Slit(s, w, 8, 26);
            Slit(s, w, w.Length - 9, 26);
        }

        foreach (Part turret in new[] { left, right })
        {
            Box box = PartBox(g, turret);
            Slit(s, box.LeftWall, 6, 34);
            Slit(s, box.RightWall, 6, 34);
            Fill(s, box.LeftWall, 0, TurretHeight - 6, box.LeftWall.Length, 1, Brick.Shift(18));
            Fill(s, box.RightWall, 0, TurretHeight - 6, box.RightWall.Length, 1, Brick.Shift(18));
        }

        // The chief's banner over the keep and pennants on the side turrets.
        Flag(s.C, Up(Back(keepBox), KeepHeight), 20, Banner);
        Flag(s.C, Up(PartBox(g, left).Front, TurretHeight), 10, Banner);
        Flag(s.C, Up(PartBox(g, right).Front, TurretHeight), 10, Banner);
    }
}
