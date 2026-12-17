namespace ArtGen;

/// <summary>
/// The creature atlas (ADR 0018, <c>art/atlas_creatures.png</c>): every animation of the doll (the hero, the residents, the
/// fighters and townsfolk of other settlements: walk, work, the jobs, and the living-world animations of
/// <see cref="DollPoses.Anims"/>), the shadow under a creature, the animals, the caravan, the mill's sails and (wave 5b-1) the
/// battering rams of <see cref="SiegeArt"/>. The object
/// atlas keeps the trees, the decor and the load icons; the creature layers of the game load this one.
/// </summary>
public static class CreatureArt
{
    /// <summary>Atlas id in <c>atlas.json</c>.</summary>
    public const string AtlasId = "creatures";

    /// <summary>Width of the atlas image (32 doll frames in a row).</summary>
    public const int AtlasWidth = 1024;

    /// <summary>Highest atlas the game may get (Godot's safe texture size).</summary>
    public const int MaxHeight = 8192;

    /// <summary>The doll cell's pixel on the ground point.</summary>
    public static readonly Pt DollOrigin = new(16, 24);

    /// <summary>Art id of the shadow under a creature.</summary>
    public const string ShadowId = "creature_shadow";

    /// <summary>Hen frame time.</summary>
    public const int HenMs = 260;

    /// <summary>Art id of the caravan walking.</summary>
    public const string CaravanWalkId = "caravan_walk";

    /// <summary>Art id of the caravan standing.</summary>
    public const string CaravanStandId = "caravan_stand";

    /// <summary>Art id prefix of a mill's turning sails by level: <c>mill_sails_l2</c>.</summary>
    public const string SailsPrefix = "mill_sails_l";

    /// <summary>Levels of the mill (one sails cell each).</summary>
    public const int MillLevels = 3;

    /// <summary>Frame time of the sails at full speed (the game slows them down for an idle mill).</summary>
    public const int SailsMs = 200;

    /// <summary>One cell: id, size of a frame, origin, frame count and time, and the frame drawer.</summary>
    /// <param name="Id">Art id.</param>
    /// <param name="Width">Frame width.</param>
    /// <param name="Height">Frame height.</param>
    /// <param name="Origin">The frame's pixel on the ground point.</param>
    /// <param name="Frames">Frame count.</param>
    /// <param name="FrameMs">Milliseconds per frame (0 for a still cell).</param>
    /// <param name="Frame">Draws one frame.</param>
    public sealed record Spec(string Id, int Width, int Height, Pt Origin, int Frames, int FrameMs, Func<int, Canvas> Frame);

    /// <summary>The animal cells: id, frames, frame time.</summary>
    public static readonly IReadOnlyList<(string Id, int Frames, int FrameMs)> Animals =
    [
        ("animal_hen_v0", AnimalArt.HenFrames, HenMs),
        ("animal_hen_v1", AnimalArt.HenFrames, HenMs),
        ("animal_crow", AnimalArt.CrowFrames, 300),
        ("animal_crow_fly", AnimalArt.CrowFlyFrames, 110),
        ("animal_deer", AnimalArt.DeerFrames, 520),
        ("animal_deer_run", AnimalArt.DeerRunFrames, 110),
        ("animal_splash", AnimalArt.SplashFrames, 130),
    ];

    /// <summary>The wolf's animations (wave 4): the game's set suffix, the pose, frames and frame time.</summary>
    public static readonly IReadOnlyList<(string Anim, string Pose, int Frames, int FrameMs)> WolfAnims =
    [
        ("walk", "run", AnimalArt.WolfRunFrames, 110),
        ("work", "bite", AnimalArt.WolfBiteFrames, 130),
        ("strike", "bite", AnimalArt.WolfBiteFrames, 110),
        ("idle", "idle", AnimalArt.WolfIdleFrames, 600),
        ("death", "death", AnimalArt.WolfDeathFrames, 200),
    ];

    /// <summary>All cells in atlas order: the dolls (hero, residents, others), the shadow, the animals, the caravan, the sails.</summary>
    public static readonly IReadOnlyList<Spec> Specs = BuildSpecs();

    /// <summary>Draws one frame of the creature cell with the given id.</summary>
    public static Canvas Draw(string id, int frame)
    {
        Spec spec = Specs.FirstOrDefault(x => x.Id == id) ?? throw new ArgumentException("Unknown creature cell " + id, nameof(id));
        return spec.Frame(frame);
    }

    /// <summary>The living-world animations a set of <paramref name="cast"/> has.</summary>
    public static IEnumerable<DollPoses.Anim> AnimsOf(DollPoses.Cast cast) => DollPoses.Anims.Where(a => (a.Who & cast) != 0);

    private static Spec Doll(string id, int frames, int frameMs, Func<int, Canvas> draw) => new(id, ObjectArt.CellSize, ObjectArt.CellSize, DollOrigin, frames, frameMs, draw);

    private static IReadOnlyList<Spec> BuildSpecs()
    {
        List<Spec> specs = [];
        foreach (string dir in DollArt.Directions)
        {
            specs.Add(Doll($"hero_walk_{dir}", DollArt.WalkFrames, ObjectArt.HeroWalkMs, f => DollArt.Draw(DollArt.Hero, dir, false, f)));
        }

        foreach (string gather in ObjectArt.HeroGather)
        {
            foreach (string dir in DollArt.Directions)
            {
                specs.Add(Doll($"hero_{gather}_{dir}", DollArt.JobFrames, ObjectArt.HeroChopMs, f => DollArt.DrawJob(DollArt.Hero, dir, gather, f)));
            }
        }

        AddLife(specs, "hero", DollArt.Hero, DollPoses.Cast.Hero);
        foreach ((string profession, DollStyle style) in DollArt.Residents)
        {
            string set = "resident_" + profession;
            foreach (string dir in DollArt.Directions)
            {
                specs.Add(Doll($"{set}_walk_{dir}", DollArt.WalkFrames, ObjectArt.ResidentWalkMs, f => DollArt.Draw(style, dir, false, f)));
            }

            foreach (string dir in DollArt.Directions)
            {
                specs.Add(Doll($"{set}_work_{dir}", DollArt.WorkFrames, ObjectArt.ResidentWorkMs, f => DollArt.Draw(style, dir, true, f)));
            }

            // Per-job cycles (resident_{profession}_{job}_{dir}); the game falls back to the generic work cell without one.
            foreach (string job in DollArt.JobsOf(profession))
            {
                foreach (string dir in DollArt.Directions)
                {
                    specs.Add(Doll($"{set}_{job}_{dir}", DollArt.JobFrames, ObjectArt.ResidentJobMs, f => DollArt.DrawJob(style, dir, job, f)));
                }
            }

            AddLife(specs, set, style, DollPoses.Cast.Residents);
        }

        foreach ((string unit, DollStyle style) in DollArt.Enemies)
        {
            string set = "enemy_" + unit;
            foreach (string dir in DollArt.Directions)
            {
                specs.Add(Doll($"{set}_walk_{dir}", DollArt.WalkFrames, ObjectArt.ResidentWalkMs, f => DollArt.Draw(style, dir, false, f)));
            }

            foreach (string dir in DollArt.Directions)
            {
                specs.Add(Doll($"{set}_work_{dir}", DollArt.WorkFrames, ObjectArt.ResidentWorkMs, f => DollArt.Draw(style, dir, true, f)));
            }

            AddLife(specs, set, style, DollPoses.Cast.Others);
        }

        // Wave 4: the wolf of a lair's pack (enemy_wolf_*): a quadruped, drawn facing right and mirrored for the west facings.
        foreach (string dir in DollArt.Directions)
        {
            bool west = dir is "sw" or "nw";
            foreach ((string anim, string pose, int frames, int ms) in WolfAnims)
            {
                specs.Add(Doll($"enemy_wolf_{anim}_{dir}", frames, ms, f => west ? AnimalArt.Wolf(pose, f).FlippedX() : AnimalArt.Wolf(pose, f)));
            }
        }

        specs.Add(new Spec(ShadowId, AnimalArt.ShadowWidth, AnimalArt.ShadowHeight, new Pt(AnimalArt.ShadowWidth / 2, AnimalArt.ShadowHeight / 2), 1, 0, _ => AnimalArt.CreatureShadow()));
        foreach ((string id, int frames, int frameMs) in Animals)
        {
            specs.Add(Doll(id, frames, frameMs, f => DrawAnimal(id, f)));
        }

        specs.Add(new Spec(CaravanWalkId, AnimalArt.CaravanWidth, AnimalArt.CaravanHeight, AnimalArt.CaravanOrigin, AnimalArt.CaravanFrames, ObjectArt.ResidentWalkMs, f => AnimalArt.Caravan(f, moving: true)));
        specs.Add(new Spec(CaravanStandId, AnimalArt.CaravanWidth, AnimalArt.CaravanHeight, AnimalArt.CaravanOrigin, 2, 700, f => AnimalArt.Caravan(f, moving: false)));
        for (int level = 1; level <= MillLevels; level++)
        {
            int l = level;
            specs.Add(new Spec(SailsPrefix + level, BuildingArt.SailsSize, BuildingArt.SailsSize, BuildingArt.SailsOrigin, BuildingArt.SailPhases, SailsMs, f => BuildingArt.MillSails(l, f)));
        }

        // Wave 5b-1: the battering rams (the orcs' enemy_orc_ram_*, the player's own_ram_*), appended last so the cells before keep their places.
        foreach ((string set, bool orc) in SiegeArt.RamSets)
        {
            foreach (string dir in DollArt.Directions)
            {
                foreach ((string anim, int frames, int ms) in SiegeArt.RamAnims)
                {
                    specs.Add(new Spec($"{set}_{anim}_{dir}", SiegeArt.RamWidth, SiegeArt.RamHeight, SiegeArt.RamOrigin, frames, ms, f => SiegeArt.Ram(orc, dir, anim, f)));
                }
            }
        }

        // Wave 4a (EngineArt), appended after the rams: the mantlet, the ballista and the catapult in both colours, and the camp's scaffold.
        foreach ((string set, string kind, bool orc) in EngineArt.Sets)
        {
            foreach (string dir in DollArt.Directions)
            {
                foreach ((string anim, int frames, int ms) in SiegeArt.RamAnims)
                {
                    specs.Add(new Spec($"{set}_{anim}_{dir}", SiegeArt.RamWidth, SiegeArt.RamHeight, SiegeArt.RamOrigin, frames, ms, f => EngineArt.Engine(kind, orc, dir, anim, f)));
                }
            }
        }

        specs.Add(new Spec(EngineArt.ScaffoldId, SiegeArt.RamWidth, SiegeArt.RamHeight, SiegeArt.RamOrigin, 1, 0, _ => EngineArt.Scaffold()));

        // Step 4, wave 4.10 (A3-19), appended after the scaffold so the cells before keep their places: the wagon of the campaign's train.
        foreach (string dir in DollArt.Directions)
        {
            foreach ((string anim, int frames, int ms) in SiegeArt.RamAnims)
            {
                specs.Add(new Spec($"{EngineArt.WagonSet}_{anim}_{dir}", SiegeArt.RamWidth, SiegeArt.RamHeight, SiegeArt.RamOrigin, frames, ms,
                    f => EngineArt.Engine("wagon", false, dir, anim, f)));
            }
        }

        // Step 4, wave 4.12 (A3-09), appended after the wagon: the siege platform's trebuchet and tower, and its site's four stages.
        foreach ((string set, string kind) in EngineArt.PlatformSets)
        {
            foreach (string dir in DollArt.Directions)
            {
                foreach ((string anim, int frames, int ms) in SiegeArt.RamAnims)
                {
                    specs.Add(new Spec($"{set}_{anim}_{dir}", SiegeArt.RamWidth, SiegeArt.RamHeight, SiegeArt.RamOrigin, frames, ms,
                        f => EngineArt.Engine(kind, false, dir, anim, f)));
                }
            }
        }

        for (int stage = 0; stage < EngineArt.PlatformSiteIds.Count; stage++)
        {
            int s = stage;
            specs.Add(new Spec(EngineArt.PlatformSiteIds[s], SiegeArt.RamWidth, SiegeArt.RamHeight, SiegeArt.RamOrigin, 1, 0, _ => EngineArt.PlatformSite(s)));
        }

        return specs;
    }

    // The living-world cells of one set: {set}_{anim}_{dir} for every animation its cast has.
    private static void AddLife(List<Spec> specs, string set, DollStyle style, DollPoses.Cast cast)
    {
        foreach (DollPoses.Anim anim in AnimsOf(cast))
        {
            foreach (string dir in DollArt.Directions)
            {
                Func<int, Canvas> draw = anim.Name == DollPoses.Strike
                    ? f => DollArt.DrawStrike(style, dir, f)
                    : f => DollArt.DrawBody(style, dir, anim.Name, f);
                specs.Add(Doll($"{set}_{anim.Name}_{dir}", anim.Frames, anim.FrameMs, draw));
            }
        }
    }

    private static Canvas DrawAnimal(string id, int frame) => id switch
    {
        "animal_hen_v0" => AnimalArt.Hen(0, frame),
        "animal_hen_v1" => AnimalArt.Hen(1, frame),
        "animal_crow" => AnimalArt.Crow(frame),
        "animal_crow_fly" => AnimalArt.CrowFlying(frame),
        "animal_deer" => AnimalArt.Deer(frame),
        "animal_deer_run" => AnimalArt.DeerRun(frame),
        "animal_splash" => AnimalArt.Splash(frame),
        _ => throw new ArgumentException("Unknown animal " + id, nameof(id)),
    };

    /// <summary>
    /// Shelf-packs the cells left to right into an <see cref="AtlasWidth"/>-wide image (every frame of a cell in one row) and
    /// appends their table rows.
    /// </summary>
    public static Canvas Pack(List<AtlasCell> cells)
    {
        List<(Spec Spec, int X, int Y)> placed = [];
        int cx = 0;
        int cy = 0;
        int shelf = 0;
        foreach (Spec spec in Specs)
        {
            int w = spec.Width * spec.Frames;
            if (cx + w > AtlasWidth)
            {
                cx = 0;
                cy += shelf;
                shelf = 0;
            }

            placed.Add((spec, cx, cy));
            cx += w;
            shelf = Math.Max(shelf, spec.Height);
        }

        Canvas atlas = new(AtlasWidth, cy + shelf);
        foreach ((Spec spec, int x, int y) in placed)
        {
            for (int f = 0; f < spec.Frames; f++)
            {
                atlas.Blit(spec.Frame(f), 0, 0, spec.Width, spec.Height, x + (f * spec.Width), y);
            }

            cells.Add(new AtlasCell(spec.Id, AtlasId, "object", x, y, spec.Width, spec.Height, spec.Origin.X, spec.Origin.Y, 0, 0, spec.Frames, spec.Frames > 1 ? spec.FrameMs : 0));
        }

        return atlas;
    }
}
