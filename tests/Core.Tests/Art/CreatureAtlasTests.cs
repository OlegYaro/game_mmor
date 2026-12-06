using ArtGen;

namespace Core.Tests.Art;

/// <summary>
/// The creature atlas and the poses as data (ADR 0018): every set has the living-world cells of its cast, the poses fit the
/// doll, the palette tags mark only the hair, skin and trousers of the dolls, the animals, the caravan and the mill's turning
/// sails are there, and the atlas fits a safe texture.
/// </summary>
public sealed class CreatureAtlasTests
{
    private static readonly ArtOutput _art = ArtGenerator.Generate();

    private static IEnumerable<(string Set, DollStyle Style, DollPoses.Cast Cast)> Sets() =>
        new[] { ("hero", DollArt.Hero, DollPoses.Cast.Hero) }
            .Concat(DollArt.Residents.Select(r => ("resident_" + r.Profession, r.Style, DollPoses.Cast.Residents)))
            .Concat(DollArt.Enemies.Select(e => ("enemy_" + e.Unit, e.Style, DollPoses.Cast.Others)));

    private static AtlasCell Cell(string id) => _art.Cells.Single(c => c.Id == id);

    [Fact]
    public void EverySetHasTheLivingWorldCellsOfItsCastInTheCreatureAtlas()
    {
        foreach ((string set, _, DollPoses.Cast cast) in Sets())
        {
            foreach (DollPoses.Anim anim in DollPoses.Anims)
            {
                foreach (string dir in DollArt.Directions)
                {
                    string id = $"{set}_{anim.Name}_{dir}";
                    if ((anim.Who & cast) == 0)
                    {
                        Assert.DoesNotContain(_art.Cells, c => c.Id == id);
                        continue;
                    }

                    AtlasCell cell = Cell(id);
                    Assert.Equal((CreatureArt.AtlasId, "object", 32, 32, 16, 24, anim.Frames, anim.FrameMs),
                        (cell.Atlas, cell.Kind, cell.W, cell.H, cell.OriginX, cell.OriginY, cell.Frames, cell.FrameMs));
                }
            }

            Assert.Contains(_art.Cells, c => c.Id == $"{set}_walk_se" && c.Atlas == CreatureArt.AtlasId);
        }

        // Nothing of a doll is left in the object atlas.
        Assert.DoesNotContain(_art.Cells, c => c.Atlas == "objects" && (c.Id.StartsWith("hero_", StringComparison.Ordinal) || c.Id.StartsWith("enemy_", StringComparison.Ordinal) || c.Id.Contains("_walk_", StringComparison.Ordinal)));
    }

    [Fact]
    public void ThePosesFitTheDollAndEveryAnimationHasOnePosePerFrame()
    {
        foreach (DollPoses.Anim anim in DollPoses.Anims.Where(a => a.Name != DollPoses.Strike))
        {
            IReadOnlyList<BodyPose> poses = DollPoses.PosesOf(anim.Name);
            Assert.Equal(anim.Frames, poses.Count);
            Assert.Equal(poses.Count, poses.Distinct().Count());
            foreach (BodyPose p in poses)
            {
                Assert.InRange(p.LiftLeft, 0, 1);
                Assert.InRange(p.LiftRight, 0, 1);
                Assert.InRange(p.ShiftY, -3, 8);
                Assert.InRange(Math.Abs(p.ShiftX) + Math.Abs(p.HeadDx), 0, 4);
                foreach ((int x, int y) in new[] { (p.LeftX, p.LeftY), (p.RightX, p.RightY) })
                {
                    Assert.True(x == 0 || (x is >= 2 and <= 29 && y is >= 0 and <= 28), $"{anim.Name}: a hand at {x},{y} leaves the cell");
                }
            }
        }

        foreach (JobPose[] cycle in new[] { DollPoses.ChopPoses, DollPoses.OverheadPoses, DollPoses.HoePoses, DollPoses.CraftPoses, DollPoses.GatherPoses,
            DollPoses.TrainPoses, DollPoses.ShootPoses, DollPoses.PlantPoses, DollPoses.ThrustPoses, DollPoses.BlowPoses })
        {
            Assert.Equal(DollArt.JobFrames, cycle.Length);
            Assert.All(cycle, p => Assert.True(p.Hx is >= 0 and < 32 && p.Hy is >= 0 and < 32, $"hand {p.Hx},{p.Hy}"));
        }

        Assert.Throws<ArgumentException>(() => DollPoses.PosesOf(DollPoses.Strike));
        Assert.Equal(DollPoses.Anims.Count, DollPoses.Anims.Select(a => a.Name).Distinct().Count());
    }

    [Fact]
    public void TheWeaponOfAStrikeIsTheStylesWeaponOrAClub()
    {
        Assert.Equal(ToolKind.Sword, DollArt.WeaponOf(DollArt.Hero));
        Assert.Equal(ToolKind.Spear, DollArt.WeaponOf(DollArt.Residents.Single(r => r.Profession == "guard").Style));
        Assert.Equal(ToolKind.Bow, DollArt.WeaponOf(DollArt.Residents.Single(r => r.Profession == "archer").Style));
        Assert.Equal(ToolKind.Axe, DollArt.WeaponOf(DollArt.Residents.Single(r => r.Profession == "lumberjack").Style));
        Assert.Equal(ToolKind.Hammer, DollArt.WeaponOf(DollArt.Residents.Single(r => r.Profession == "unemployed").Style));
        Assert.Equal(ToolKind.Hammer, DollArt.WeaponOf(DollArt.Residents.Single(r => r.Profession == "specialist").Style));
    }

    [Fact]
    public void ThePaletteTagsMarkOnlyTheHairSkinAndTrousersOfTheDolls()
    {
        static bool Tagged(Rgba p) => p.A is DollArt.HairAlpha or DollArt.SkinAlpha or DollArt.PantsAlpha;

        foreach (AtlasCell cell in _art.Cells.Where(c => c.Atlas == CreatureArt.AtlasId))
        {
            bool doll = cell.Id.StartsWith("hero_", StringComparison.Ordinal) || cell.Id.StartsWith("resident_", StringComparison.Ordinal) || cell.Id.StartsWith("enemy_", StringComparison.Ordinal);
            var tags = new HashSet<byte>();
            for (int y = cell.Y; y < cell.Y + cell.H; y++)
            {
                for (int x = cell.X; x < cell.X + (cell.W * cell.Frames); x++)
                {
                    Rgba p = _art.Creatures.Get(x, y);
                    if (Tagged(p))
                    {
                        tags.Add(p.A);
                    }
                }
            }

            Assert.True(doll || tags.Count == 0, $"{cell.Id} carries palette tags");
        }

        // Every doll shows tagged skin from the front and tagged hair from behind.
        foreach ((string set, _, _) in Sets())
        {
            Assert.Contains(DollArt.SkinAlpha, TagsOf($"{set}_walk_se"));
            Assert.Contains(DollArt.HairAlpha, TagsOf($"{set}_walk_ne"));
        }

        // A farmer has trousers; the robed specialist has none.
        Assert.Contains(DollArt.PantsAlpha, TagsOf("resident_farmer_walk_se"));
        Assert.DoesNotContain(DollArt.PantsAlpha, TagsOf("resident_specialist_walk_se"));

        // Q18: every doll wears a tagged tunic the squad's colour goes on, the guard's tabard included.
        foreach ((string set, _, _) in Sets())
        {
            Assert.True(CountAlpha($"{set}_walk_se", DollArt.TunicAlpha) > 20, set + " has no tagged tunic");
        }

        Assert.True(CountAlpha("resident_guard_walk_se", DollArt.TunicAlpha) > CountAlpha("resident_farmer_walk_se", DollArt.TunicAlpha) / 2);

        // No other atlas uses the tag alphas.
        foreach (Canvas atlas in new[] { _art.Tiles, _art.Objects, _art.Buildings })
        {
            for (int i = 3; i < atlas.Pixels.Length; i += 4)
            {
                Assert.False(atlas.Pixels[i] is DollArt.HairAlpha or DollArt.SkinAlpha or DollArt.PantsAlpha or DollArt.TunicAlpha, $"a tag alpha at byte {i}");
            }
        }
    }

    [Fact]
    public void TheDeathEndsLyingOnTheGroundAndTheSitterIsLowerThanTheStander()
    {
        foreach (string dir in DollArt.Directions)
        {
            (int top, int bottom) = Rows(Cell($"resident_guard_death_{dir}"), DollPoses.LyingFrame);
            Assert.True(bottom - top <= 12, $"the lying guard ({dir}) is {bottom - top} rows tall");
            Assert.InRange(bottom, 22, 28);

            (int sitTop, _) = Rows(Cell($"resident_unemployed_sit_{dir}"), 0);
            (int standTop, _) = Rows(Cell($"resident_unemployed_idle_{dir}"), 0);
            Assert.True(sitTop >= standTop + 4, $"the sitter's head ({sitTop}) is not lower than the stander's ({standTop})");
        }
    }

    [Fact]
    public void TheHeroWearsACapeThatSwaysWhileItStands()
    {
        AtlasCell idle = Cell("hero_idle_ne");
        AtlasCell guard = Cell("resident_guard_idle_ne");
        int crimson = Count(idle, 0, p => p.R > 120 && p.G < 60 && p.B < 80);
        Assert.True(crimson > 60, $"the hero's back shows {crimson} crimson pixels");
        Assert.True(Count(guard, 0, p => p.R > 120 && p.G < 60 && p.B < 80) < crimson / 2);
        Assert.NotEqual(Pixels(idle, 1), Pixels(idle, 3));
    }

    [Fact]
    public void TheAnimalsTheCaravanTheShadowAndTheSailsAreThere()
    {
        foreach ((string id, int frames, int ms) in CreatureArt.Animals)
        {
            AtlasCell cell = Cell(id);
            Assert.Equal((CreatureArt.AtlasId, 32, 32, frames, ms), (cell.Atlas, cell.W, cell.H, cell.Frames, cell.FrameMs));
            Assert.True(Count(cell, 0, p => p.A > 0) > 10, id + " is empty");
        }

        AtlasCell shadow = Cell(CreatureArt.ShadowId);
        Assert.Equal((16, 6, 8, 3, 1), (shadow.W, shadow.H, shadow.OriginX, shadow.OriginY, shadow.Frames));
        Assert.True(Count(shadow, 0, p => p.A is > 0 and < 160) > 20);

        AtlasCell walk = Cell(CreatureArt.CaravanWalkId);
        AtlasCell stand = Cell(CreatureArt.CaravanStandId);
        Assert.Equal((AnimalArt.CaravanWidth, AnimalArt.CaravanHeight, 4), (walk.W, walk.H, walk.Frames));
        Assert.Equal((AnimalArt.CaravanOrigin.X, AnimalArt.CaravanOrigin.Y, 2), (stand.OriginX, stand.OriginY, stand.Frames));

        for (int level = 1; level <= CreatureArt.MillLevels; level++)
        {
            AtlasCell sails = Cell(CreatureArt.SailsPrefix + level);
            Assert.Equal((BuildingArt.SailsSize, BuildingArt.SailPhases, BuildingArt.SailsOrigin.X), (sails.W, sails.Frames, sails.OriginX));

            // The bare mill has the hub anchor and lacks the sails the finished frame (and its icon) keeps.
            AtlasCell bare = Cell(BuildingArt.BareFrameId("mill", level));
            AtlasCell full = Cell(BuildingArt.FrameId("mill", level, BuildingArt.Stages - 1));
            Assert.Equal((bare.W, bare.H, bare.OriginX, bare.Variant), (full.W, full.H, full.OriginX, full.Variant));
            Assert.Contains(bare.Anchors!, a => a.Name == BuildingArt.SailsAnchor);
            int fullPixels = CountBuilding(full);
            Assert.True(CountBuilding(bare) < fullPixels - 60, $"mill level {level}: the bare frame still has its sails");
        }
    }

    [Fact]
    public void TheCreatureAtlasFitsASafeTexture()
    {
        Assert.Equal(CreatureArt.AtlasWidth, _art.Creatures.Width);
        Assert.InRange(_art.Creatures.Height, 32, CreatureArt.MaxHeight);
        Assert.Equal(CreatureArt.Specs.Count, _art.Cells.Count(c => c.Atlas == CreatureArt.AtlasId));
    }

    // Pixels of the first frame of a cell with the alpha `tag`.
    private static int CountAlpha(string id, byte tag)
    {
        AtlasCell cell = Cell(id);
        int count = 0;
        for (int y = cell.Y; y < cell.Y + cell.H; y++)
        {
            for (int x = cell.X; x < cell.X + cell.W; x++)
            {
                count += _art.Creatures.Get(x, y).A == tag ? 1 : 0;
            }
        }

        return count;
    }

    private static HashSet<byte> TagsOf(string id)
    {
        AtlasCell cell = Cell(id);
        var tags = new HashSet<byte>();
        for (int y = cell.Y; y < cell.Y + cell.H; y++)
        {
            for (int x = cell.X; x < cell.X + cell.W; x++)
            {
                byte a = _art.Creatures.Get(x, y).A;
                if (a is DollArt.HairAlpha or DollArt.SkinAlpha or DollArt.PantsAlpha)
                {
                    tags.Add(a);
                }
            }
        }

        return tags;
    }

    // The first and last painted rows of a frame.
    private static (int Top, int Bottom) Rows(AtlasCell cell, int frame)
    {
        int top = int.MaxValue;
        int bottom = int.MinValue;
        for (int y = 0; y < cell.H; y++)
        {
            for (int x = 0; x < cell.W; x++)
            {
                if (_art.Creatures.Get(cell.X + (frame * cell.W) + x, cell.Y + y).A != 0)
                {
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
            }
        }

        return (top, bottom);
    }

    private static int Count(AtlasCell cell, int frame, Func<Rgba, bool> test)
    {
        int count = 0;
        for (int y = 0; y < cell.H; y++)
        {
            for (int x = 0; x < cell.W; x++)
            {
                count += test(_art.Creatures.Get(cell.X + (frame * cell.W) + x, cell.Y + y)) ? 1 : 0;
            }
        }

        return count;
    }

    private static string Pixels(AtlasCell cell, int frame)
    {
        var text = new System.Text.StringBuilder();
        for (int y = 0; y < cell.H; y++)
        {
            for (int x = 0; x < cell.W; x++)
            {
                text.Append(_art.Creatures.Get(cell.X + (frame * cell.W) + x, cell.Y + y).ToString());
            }
        }

        return text.ToString();
    }

    private static int CountBuilding(AtlasCell cell)
    {
        int count = 0;
        for (int y = cell.Y; y < cell.Y + cell.H; y++)
        {
            for (int x = cell.X; x < cell.X + cell.W; x++)
            {
                count += _art.Buildings.Get(x, y).A != 0 ? 1 : 0;
            }
        }

        return count;
    }
}
