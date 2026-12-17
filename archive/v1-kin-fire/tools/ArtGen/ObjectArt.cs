namespace ArtGen;

/// <summary>Object icons on a transparent 32x32 cell; the base is centred on the diamond at (16, 24).</summary>
public static class ObjectArt
{
    /// <summary>Cell edge in pixels.</summary>
    public const int CellSize = 32;

    /// <summary>Texture origin: the pixel that sits on the map cell's diamond centre.</summary>
    public static readonly Pt Origin = new(16, 24);

    /// <summary>Slots (columns of CellSize) per atlas row; an animated cell reserves Frames x Width / CellSize of them.</summary>
    public const int Columns = 8;

    /// <summary>One atlas entry: a still cell (Frames 1) or an animation whose frames follow the cell to the right, each Width wide.</summary>
    /// <param name="Id">Art id.</param>
    /// <param name="Width">Width of one frame (32, or 64 for the falling tree).</param>
    /// <param name="Frames">Frame count.</param>
    /// <param name="FrameMs">Milliseconds per frame (0 for a still cell).</param>
    /// <param name="Frame">Draws one frame as a Width x CellSize canvas.</param>
    public sealed record Spec(string Id, int Width, int Frames, int FrameMs, Func<int, Canvas> Frame);

    private static readonly string[] StillIds =
        ["tree", "rock", "berry_bush", "poi_chest", "poi_ruins", "poi_lair", "settlement_site", "start_marker", "hero",
         "resident_lumberjack", "resident_stonemason", "resident_farmer", "resident_miner", "resident_guard", "resident_specialist", "resident_unemployed",
         "sapling", "stump", "rock_v1", "rock_v2", "poi_chest_open", "poi_ruins_open", "sapling_young",
         "poi_lair_old_mine", "poi_lair_quarry", "poi_lair_grove", "poi_lair_farmstead", "poi_lair_taken"];

    /// <summary>Wave 5b-1: art id of the cauldron of boiling oil over a gate (an animation: the steam).</summary>
    public const string CauldronId = "gate_cauldron";

    /// <summary>Wave 5b-1: art id of the oil's splash in front of a gate (an animation, played once).</summary>
    public const string OilSplashId = "oil_splash";

    /// <summary>Wave 5b-1: art id of a stone dropped from the wall.</summary>
    public const string StoneId = "siege_stone";

    /// <summary>Wave 5b-1: art id prefix of an assault ladder carried on the shoulder, by the direction of the walk.</summary>
    public const string CarriedLadderPrefix = "ladder_carried_";

    /// <summary>Wave 5b-2: the field camp's tents (<c>camp_tent_v0</c>, <c>camp_tent_v1</c>).</summary>
    public const string CampTentPrefix = "camp_tent_v";

    /// <summary>Wave 5b-2: the field camp's fire.</summary>
    public const string CampFireId = "camp_fire";

    /// <summary>Wave 5b-2: the campaign's war banner.</summary>
    public const string WarBannerId = "war_banner";

    /// <summary>Wave 5b-2: the rubble of a hut of a burnt camp.</summary>
    public const string HutRubbleId = "hut_rubble";

    /// <summary>Wave 6: the banner of a subjugated camp (gold cloth with the player's blue coin).</summary>
    public const string TributeBannerId = "tribute_banner";

    /// <summary>Step 3b, wave 3б.10: the heap of loot of a raid's stand.</summary>
    public const string StandLootId = "stand_loot";

    /// <summary>Step 3b, wave 3б.10: a tent of a stand burnt or left.</summary>
    public const string StandTentBurntId = "stand_tent_burnt";

    /// <summary>Step 3b, wave 3б.10: the cold fire place of a stand burnt or left.</summary>
    public const string StandAshesId = "stand_ashes";

    /// <summary>Hero walk frame time.</summary>
    public const int HeroWalkMs = 140;

    /// <summary>Hero gathering (chop, quarry, mine, forage) frame time.</summary>
    public const int HeroChopMs = 160;

    /// <summary>Per-job work frame time of residents.</summary>
    public const int ResidentJobMs = 170;

    /// <summary>Hero gathering animations: the cell is <c>hero_{name}_{dir}</c>.</summary>
    public static readonly IReadOnlyList<string> HeroGather = ["chop", "quarry", "mine", "forage"];

    /// <summary>Resident walk frame time.</summary>
    public const int ResidentWalkMs = 160;

    /// <summary>Resident work frame time.</summary>
    public const int ResidentWorkMs = 300;

    /// <summary>All entries in atlas order: the original still objects first, then the trees, the decor and the load icons.</summary>
    public static readonly IReadOnlyList<Spec> Specs = BuildSpecs();

    /// <summary>Object ids in atlas order.</summary>
    public static IReadOnlyList<string> Ids { get; } = Specs.Select(s => s.Id).ToArray();

    private static readonly Rgba Black = new(20, 20, 24);
    private static readonly Rgba White = new(250, 250, 250);

    /// <summary>Draws frame 0 of the object with the given id.</summary>
    public static Canvas Draw(string id) => Draw(id, 0);

    /// <summary>Draws one frame of the object with the given id.</summary>
    public static Canvas Draw(string id, int frame)
    {
        Spec spec = Specs.FirstOrDefault(x => x.Id == id) ?? throw new ArgumentException("Unknown object id " + id, nameof(id));
        return spec.Frame(frame);
    }

    private static IReadOnlyList<Spec> BuildSpecs()
    {
        List<Spec> specs = [];
        foreach (string id in StillIds)
        {
            specs.Add(new Spec(id, CellSize, 1, 0, _ => DrawStill(id)));
        }

        // The doll animations (hero, residents, fighters) live in the creature atlas since ADR 0018 (CreatureArt).
        // Trees: per species the sway loop and its out-of-phase copy, then all shakes, then all falls (a fall fills a whole row).
        foreach (TreeSpecies sp in DecorArt.Species)
        {
            specs.Add(new Spec(sp.SwayId, CellSize, DecorArt.SwayFrames, DecorArt.SwayMs, f => DecorArt.Sway(sp, f)));
            specs.Add(new Spec(sp.SwayPhaseId, CellSize, DecorArt.SwayFrames, DecorArt.SwayMs, f => DecorArt.Sway(sp, (f + 2) % DecorArt.SwayFrames)));
        }

        foreach (TreeSpecies sp in DecorArt.Species)
        {
            specs.Add(new Spec(sp.ShakeId, CellSize, DecorArt.ShakeFrames, DecorArt.ShakeMs, f => DecorArt.Shake(sp, f)));
        }

        foreach (TreeSpecies sp in DecorArt.Species)
        {
            specs.Add(new Spec(sp.FallId, DecorArt.FallWidth, DecorArt.FallFrames, DecorArt.FallMs, f => DecorArt.Fall(sp, f)));
        }

        specs.Add(new Spec("campfire_fire", CellSize, DecorArt.FireFrames, 120, DecorArt.Fire));
        for (int v = 0; v < DecorArt.TuftVariants; v++)
        {
            int variant = v;
            specs.Add(new Spec($"decor_tuft_v{v}", CellSize, DecorArt.TuftFrames, DecorArt.TuftMs, f => DecorArt.Tuft(variant, f)));
        }

        for (int v = 0; v < DecorArt.FlowerVariants; v++)
        {
            int variant = v;
            specs.Add(new Spec($"decor_flower_v{v}", CellSize, 1, 0, _ => DecorArt.Flower(variant)));
        }

        for (int v = 0; v < DecorArt.PebbleVariants; v++)
        {
            int variant = v;
            specs.Add(new Spec($"decor_pebbles_v{v}", CellSize, 1, 0, _ => DecorArt.Pebbles(variant)));
        }

        specs.Add(new Spec("decor_mushroom", CellSize, 1, 0, _ => DecorArt.Mushroom()));
        specs.Add(new Spec("decor_log", CellSize, 1, 0, _ => DecorArt.Log()));
        specs.Add(new Spec("decor_bush", CellSize, 1, 0, _ => DecorArt.Bush()));
        for (int v = 0; v < DecorArt.DirtVariants; v++)
        {
            int variant = v;
            specs.Add(new Spec($"decor_dirt_v{v}", CellSize, 1, 0, _ => DecorArt.Dirt(variant)));
        }

        specs.Add(new Spec("decor_fern", CellSize, 1, 0, _ => DecorArt.Fern()));
        for (int v = 0; v < DecorArt.DryGrassVariants; v++)
        {
            int variant = v;
            specs.Add(new Spec($"decor_drygrass_v{v}", CellSize, 1, 0, _ => DecorArt.DryGrass(variant)));
        }

        // Three copies of the blowing sand loop, started 0, 2 and 4 frames apart, so neighbouring tiles gust at different moments.
        for (int k = 0; k < DecorArt.DriftPhases; k++)
        {
            int shift = 2 * k;
            specs.Add(new Spec($"decor_sand_drift_p{k}", CellSize, DecorArt.DriftFrames, DecorArt.DriftMs, f => DecorArt.SandDrift((f + shift) % DecorArt.DriftFrames)));
        }

        // Alive touches: smoke over a house chimney (placed at the frame's chimney anchor) and two butterflies.
        specs.Add(new Spec("chimney_smoke", CellSize, DecorArt.SmokeFrames, DecorArt.SmokeMs, DecorArt.ChimneySmoke));
        specs.Add(new Spec("work_dust", CellSize, DecorArt.SmokeFrames, DecorArt.DustMs, f => DecorArt.WorkDust(f, false)));
        specs.Add(new Spec("work_flour", CellSize, DecorArt.SmokeFrames, DecorArt.DustMs, f => DecorArt.WorkDust(f, true)));
        for (int v = 0; v < DecorArt.ButterflyVariants; v++)
        {
            int variant = v;
            specs.Add(new Spec($"decor_butterfly_v{v}", CellSize, DecorArt.ButterflyFrames, DecorArt.ButterflyMs, f => DecorArt.Butterfly(variant, f)));
        }

        // Load icons over a carrying resident (23.10.2026), appended so the cells before them keep their places.
        foreach (string id in CarryArt.Ids)
        {
            specs.Add(new Spec(id, CellSize, 1, 0, _ => CarryArt.Draw(id)));
        }

        // Assault ladders (C4), appended last for the same reason: one cell per direction the ladder leans.
        foreach (string dir in BuildingArt.LadderDirs)
        {
            specs.Add(new Spec($"assault_ladder_{dir}", CellSize, 1, 0, _ => BuildingArt.Ladder(dir)));
        }

        // Wave 5b-1 (SiegeArt), appended last: the cauldron over a gate, the oil's splash, a dropped stone, a ladder carried on the shoulder.
        specs.Add(new Spec(CauldronId, CellSize, SiegeArt.CauldronFrames, SiegeArt.CauldronMs, SiegeArt.Cauldron));
        specs.Add(new Spec(OilSplashId, CellSize, SiegeArt.SplashFrames, SiegeArt.SplashMs, SiegeArt.OilSplash));
        specs.Add(new Spec(StoneId, CellSize, 1, 0, _ => SiegeArt.Stone()));
        foreach (string dir in BuildingArt.LadderDirs)
        {
            specs.Add(new Spec(CarriedLadderPrefix + dir, CellSize, 1, 0, _ => SiegeArt.CarriedLadder(dir)));
        }

        // Wave 4a (EngineArt), appended after the siege cells: the cracks of a damaged wall and the rubble of a breach.
        for (int stage = 1; stage <= EngineArt.WallCrackIds.Count; stage++)
        {
            int s = stage;
            specs.Add(new Spec(EngineArt.WallCrackIds[stage - 1], CellSize, 1, 0, _ => EngineArt.WallCracks(s)));
        }

        specs.Add(new Spec(EngineArt.RubbleId, CellSize, 1, 0, _ => EngineArt.Rubble()));

        // Wave 5b-2 (CampaignArt), appended last: the field camp's tents and fire, the war banner, the rubble of a burnt hut.
        for (int v = 0; v < CampaignArt.TentVariants; v++)
        {
            int variant = v;
            specs.Add(new Spec($"{CampTentPrefix}{v}", CellSize, 1, 0, _ => CampaignArt.Tent(variant)));
        }

        specs.Add(new Spec(CampFireId, CellSize, CampaignArt.FireFrames, CampaignArt.FireMs, CampaignArt.Fire));
        specs.Add(new Spec(WarBannerId, CellSize, CampaignArt.BannerFrames, CampaignArt.BannerMs, CampaignArt.Banner));
        specs.Add(new Spec(HutRubbleId, CellSize, 1, 0, _ => CampaignArt.HutRubble()));

        // Wave 6 (CampaignArt), appended after it: the banner of a subjugated camp.
        specs.Add(new Spec(TributeBannerId, CellSize, CampaignArt.BannerFrames, CampaignArt.BannerMs, CampaignArt.TributeBanner));

        // Q17 (VIS-12), appended last: the yards of the houses (YardRules in the game) — wattle fences both ways, a bed, a woodpile.
        specs.Add(new Spec("yard_fence_x", CellSize, 1, 0, _ => DecorArt.YardFence(alongX: true)));
        specs.Add(new Spec("yard_fence_y", CellSize, 1, 0, _ => DecorArt.YardFence(alongX: false)));
        specs.Add(new Spec("yard_bed", CellSize, 1, 0, _ => DecorArt.YardBed()));
        specs.Add(new Spec("yard_woodpile", CellSize, 1, 0, _ => DecorArt.YardWoodpile()));

        // Step 3a, wave 3а.4 (A1-20): the yards by prosperity — thirteen more items (see YardRules in the game).
        specs.Add(new Spec("yard_trough", CellSize, 1, 0, _ => DecorArt.YardTrough()));
        specs.Add(new Spec("yard_haystack", CellSize, 1, 0, _ => DecorArt.YardHaystack()));
        specs.Add(new Spec("yard_block", CellSize, 1, 0, _ => DecorArt.YardChoppingBlock()));
        specs.Add(new Spec("yard_barrel", CellSize, 1, 0, _ => DecorArt.YardBarrel()));
        specs.Add(new Spec("yard_coop", CellSize, 1, 0, _ => DecorArt.YardCoop()));
        specs.Add(new Spec("yard_laundry", CellSize, 1, 0, _ => DecorArt.YardLaundry()));
        specs.Add(new Spec("yard_picket_x", CellSize, 1, 0, _ => DecorArt.YardPicketFence(alongX: true)));
        specs.Add(new Spec("yard_picket_y", CellSize, 1, 0, _ => DecorArt.YardPicketFence(alongX: false)));
        specs.Add(new Spec("yard_flowers", CellSize, 1, 0, _ => DecorArt.YardFlowers()));
        specs.Add(new Spec("yard_well", CellSize, 1, 0, _ => DecorArt.YardWellBucket()));
        specs.Add(new Spec("yard_shed", CellSize, 1, 0, _ => DecorArt.YardWoodshed()));
        specs.Add(new Spec("yard_beehive", CellSize, 1, 0, _ => DecorArt.YardBeehive()));
        specs.Add(new Spec("yard_bench", CellSize, 1, 0, _ => DecorArt.YardBench()));

        // Step 3a (A1-20, the rest of the idea's list): the yards of the workshops, the fields and the storages, and three more house items.
        specs.Add(new Spec("yard_logs", CellSize, 1, 0, _ => DecorArt.YardLogs()));
        specs.Add(new Spec("yard_sawhorse", CellSize, 1, 0, _ => DecorArt.YardSawhorse()));
        specs.Add(new Spec("yard_scarecrow", CellSize, 1, 0, _ => DecorArt.YardScarecrow()));
        specs.Add(new Spec("yard_balk_x", CellSize, 1, 0, _ => DecorArt.YardBalk(alongX: true)));
        specs.Add(new Spec("yard_balk_y", CellSize, 1, 0, _ => DecorArt.YardBalk(alongX: false)));
        specs.Add(new Spec("yard_sheaves", CellSize, 1, 0, _ => DecorArt.YardSheaves()));
        specs.Add(new Spec("yard_crates", CellSize, 1, 0, _ => DecorArt.YardCrates()));
        specs.Add(new Spec("yard_cart", CellSize, 1, 0, _ => DecorArt.YardCart()));
        specs.Add(new Spec("yard_sacks", CellSize, 1, 0, _ => DecorArt.YardSacks()));
        specs.Add(new Spec("yard_stones", CellSize, 1, 0, _ => DecorArt.YardStones()));
        specs.Add(new Spec("yard_hens", CellSize, 1, 0, _ => DecorArt.YardHens()));
        specs.Add(new Spec("yard_mud", CellSize, 1, 0, _ => DecorArt.YardMud()));
        specs.Add(new Spec("yard_sweep", CellSize, 1, 0, _ => DecorArt.YardSweep()));

        // Step 3b, wave 3б.10 (A2-17), appended last: the heap of loot of a raid's stand, and a stand's burnt tent and cold fire place.
        specs.Add(new Spec(StandLootId, CellSize, 1, 0, _ => CampaignArt.StandLoot()));
        specs.Add(new Spec(StandTentBurntId, CellSize, 1, 0, _ => CampaignArt.StandTentBurnt()));
        specs.Add(new Spec(StandAshesId, CellSize, 1, 0, _ => CampaignArt.StandAshes()));

        // Step 3b, wave 3б.18 (VIS-26), appended last: the three palisade looks of the camps by character and the totem poles of the clans.
        specs.Add(new Spec(ClanArt.StakeIds[0], CellSize, 1, 0, _ => ClanArt.StakesFurious()));
        specs.Add(new Spec(ClanArt.StakeIds[1], CellSize, 1, 0, _ => ClanArt.StakesCunning()));
        specs.Add(new Spec(ClanArt.StakeIds[2], CellSize, 1, 0, _ => ClanArt.StakesCautious()));
        for (int t = 0; t < ClanArt.TotemCount; t++)
        {
            int totem = t;
            specs.Add(new Spec(ClanArt.TotemPrefix + totem, CellSize, 1, 0, _ => ClanArt.Totem(totem)));
        }

        return specs;
    }

    private static Canvas DrawStill(string id)
    {
        Canvas c = new(CellSize, CellSize);
        switch (id)
        {
            case "tree": c.Blit(DecorArt.Sway(DecorArt.Green, 0), 0, 0, CellSize, CellSize, 0, 0); break;
            case "rock": Rock(c, 0); break;
            case "rock_v1": Rock(c, 1); break;
            case "rock_v2": Rock(c, 2); break;
            case "berry_bush": Bush(c); break;
            case "poi_chest": Marked(c, Chest); break;
            case "poi_ruins": Marked(c, Ruins); break;
            case "poi_lair": Marked(c, Lair); break;
            case "poi_lair_old_mine": Marked(c, LairMine); break;
            case "poi_lair_quarry": Marked(c, LairQuarry); break;
            case "poi_lair_grove": Marked(c, LairGrove); break;
            case "poi_lair_farmstead": Marked(c, LairFarmstead); break;
            case "poi_lair_taken": Marked(c, LairTaken); break;
            case "poi_chest_open": Muted(c, OpenChest); break;
            case "poi_ruins_open": Muted(c, SearchedRuins); break;
            case "settlement_site": Marked(c, Site); break;
            case "start_marker": Marker(c); break;
            case "hero": Hero(c); break;
            case "resident_lumberjack": Lumberjack(c); break;
            case "resident_stonemason": Stonemason(c); break;
            case "resident_farmer": Farmer(c); break;
            case "resident_miner": Miner(c); break;
            case "resident_guard": Guard(c); break;
            case "resident_specialist": Specialist(c); break;
            case "resident_unemployed": Unemployed(c); break;
            case "sapling": Sapling(c); break;
            case "sapling_young": SaplingYoung(c); break;
            case "stump": Stump(c); break;
            default: throw new ArgumentException("Unknown object id " + id, nameof(id));
        }

        return c;
    }

    // Static front-facing figure, feet on the ground centre (16, 24): head with hair, tunic with belt, arms, legs, boots, sword.
    private static void Hero(Canvas c)
    {
        Rgba skin = Rgba.Hex(0xF1C27D);
        Rgba cloth = Rgba.Hex(0x3A6EEA);
        Rgba pants = Rgba.Hex(0x39476B);
        Rgba boots = Rgba.Hex(0x4A3320);
        Rgba hair = Rgba.Hex(0x5B3A1E);
        Rgba steel = Rgba.Hex(0xC9CED6);

        c.FillAndOutline([new Pt(13, 19), new Pt(16, 19), new Pt(16, 25), new Pt(13, 25)], boots, boots.Scale(45));
        c.FillAndOutline([new Pt(16, 19), new Pt(19, 19), new Pt(19, 25), new Pt(16, 25)], boots, boots.Scale(45));
        c.FillAndOutline([new Pt(13, 17), new Pt(16, 17), new Pt(16, 22), new Pt(13, 22)], pants, pants.Scale(45));
        c.FillAndOutline([new Pt(16, 17), new Pt(19, 17), new Pt(19, 22), new Pt(16, 22)], pants, pants.Scale(45));
        c.FillAndOutline([new Pt(9, 10), new Pt(12, 10), new Pt(12, 18), new Pt(9, 18)], skin, skin.Scale(45));
        c.FillAndOutline([new Pt(20, 10), new Pt(23, 10), new Pt(23, 18), new Pt(20, 18)], skin, skin.Scale(45));
        c.FillAndOutline([new Pt(11, 10), new Pt(21, 10), new Pt(21, 18), new Pt(11, 18)], cloth, cloth.Scale(45));
        c.FillRect(12, 15, 8, 1, Rgba.Hex(0x7C521F));
        c.FillRect(15, 15, 2, 1, Rgba.Hex(0xF2C230));
        c.Line(25, 8, 25, 18, steel);
        c.Line(26, 9, 26, 17, steel.Scale(70));
        c.FillRect(24, 18, 3, 1, Rgba.Hex(0x7C521F));
        c.FillAndOutline([new Pt(14, 2), new Pt(18, 2), new Pt(20, 4), new Pt(20, 8), new Pt(18, 10), new Pt(14, 10), new Pt(12, 8), new Pt(12, 4)], skin, skin.Scale(45));
        c.FillPolygon([new Pt(13, 4), new Pt(14, 3), new Pt(18, 3), new Pt(19, 4), new Pt(19, 6), new Pt(13, 6)], hair);
        c.Set(14, 7, Black);
        c.Set(17, 7, Black);
    }

    // ---- Residents: the hero's pose without the sword, so a resident never reads as the hero. Each one differs by
    // clothes colour and one big attribute that stays readable at zoom 0.5 (the figure is 16 px wide there).

    private static readonly Rgba Skin = Rgba.Hex(0xF1C27D);
    private static readonly Rgba Boots = Rgba.Hex(0x4A3320);
    private static readonly Rgba Steel = Rgba.Hex(0xC9CED6);
    private static readonly Rgba Haft = Rgba.Hex(0x8A5A2B);

    // Feet on (16, 24); a null `hair` leaves the head to the caller's hat.
    private static void Person(Canvas c, Rgba cloth, Rgba pants, Rgba? hair)
    {
        c.FillAndOutline([new Pt(13, 19), new Pt(16, 19), new Pt(16, 25), new Pt(13, 25)], Boots, Boots.Scale(45));
        c.FillAndOutline([new Pt(16, 19), new Pt(19, 19), new Pt(19, 25), new Pt(16, 25)], Boots, Boots.Scale(45));
        c.FillAndOutline([new Pt(13, 17), new Pt(16, 17), new Pt(16, 22), new Pt(13, 22)], pants, pants.Scale(45));
        c.FillAndOutline([new Pt(16, 17), new Pt(19, 17), new Pt(19, 22), new Pt(16, 22)], pants, pants.Scale(45));
        c.FillAndOutline([new Pt(9, 10), new Pt(12, 10), new Pt(12, 18), new Pt(9, 18)], cloth.Scale(88), cloth.Scale(45));
        c.FillAndOutline([new Pt(20, 10), new Pt(23, 10), new Pt(23, 18), new Pt(20, 18)], cloth.Scale(88), cloth.Scale(45));
        c.FillRect(9, 16, 3, 3, Skin);
        c.FillRect(20, 16, 3, 3, Skin);
        c.FillAndOutline([new Pt(11, 10), new Pt(21, 10), new Pt(21, 18), new Pt(11, 18)], cloth, cloth.Scale(45));
        c.FillAndOutline([new Pt(14, 2), new Pt(18, 2), new Pt(20, 4), new Pt(20, 8), new Pt(18, 10), new Pt(14, 10), new Pt(12, 8), new Pt(12, 4)], Skin, Skin.Scale(45));
        if (hair is Rgba h)
        {
            c.FillPolygon([new Pt(13, 4), new Pt(14, 3), new Pt(18, 3), new Pt(19, 4), new Pt(19, 6), new Pt(13, 6)], h);
        }

        c.Set(14, 7, Black);
        c.Set(17, 7, Black);
    }

    // A tool shaft 2 px wide from y0 (top) to y1 (bottom).
    private static void Shaft(Canvas c, int x, int y0, int y1)
    {
        c.FillRect(x, y0, 2, y1 - y0 + 1, Haft);
        c.FillRect(x + 1, y0, 1, y1 - y0 + 1, Haft.Scale(70));
    }

    // Lumberjack: red tunic, beard, big axe with a steel blade.
    private static void Lumberjack(Canvas c)
    {
        Person(c, Rgba.Hex(0xC0392B), Rgba.Hex(0x3C4A5C), Rgba.Hex(0x6B3A1E));
        c.FillRect(14, 8, 4, 2, Rgba.Hex(0x6B3A1E));
        c.FillRect(11, 14, 10, 1, Rgba.Hex(0x1E1E22));
        Shaft(c, 25, 5, 19);
        c.FillAndOutline([new Pt(23, 3), new Pt(30, 3), new Pt(30, 11), new Pt(23, 9)], Steel, Steel.Scale(45));
        c.FillRect(24, 4, 6, 1, Steel.Shift(30));
    }

    // Stonemason: light grey tunic with a leather apron, hammer with a square head, a stone block beside the feet.
    private static void Stonemason(Canvas c)
    {
        Person(c, Rgba.Hex(0xB9B6AE), Rgba.Hex(0x5C5F6A), Rgba.Hex(0x7A7A7A));
        c.FillAndOutline([new Pt(13, 13), new Pt(19, 13), new Pt(19, 21), new Pt(13, 21)], Rgba.Hex(0x7C521F), Rgba.Hex(0x4A3014));
        Shaft(c, 25, 8, 19);
        Rgba iron = Rgba.Hex(0x4A4D55);
        c.FillAndOutline([new Pt(22, 3), new Pt(30, 3), new Pt(30, 9), new Pt(22, 9)], iron, Black);
        c.FillRect(23, 4, 6, 1, iron.Shift(40));
        Rgba block = Rgba.Hex(0x9A9DA3);
        c.FillAndOutline([new Pt(2, 21), new Pt(9, 21), new Pt(9, 26), new Pt(2, 26)], block, block.Scale(45));
        c.FillRect(2, 21, 7, 1, block.Shift(30));
    }

    // Farmer: green tunic, wide straw hat, hoe (shaft with a blade bent at the top).
    private static void Farmer(Canvas c)
    {
        Person(c, Rgba.Hex(0x5BA24A), Rgba.Hex(0x7A6240), Rgba.Hex(0x5B3A1E));
        Rgba straw = Rgba.Hex(0xE8C95A);
        c.FillAndOutline([new Pt(8, 5), new Pt(12, 2), new Pt(20, 2), new Pt(24, 5), new Pt(24, 6), new Pt(8, 6)], straw, straw.Scale(55));
        c.FillRect(12, 0, 8, 3, straw.Shift(-16));
        Shaft(c, 25, 6, 19);
        c.FillAndOutline([new Pt(25, 5), new Pt(30, 6), new Pt(30, 10), new Pt(27, 10), new Pt(27, 7), new Pt(25, 7)], Steel.Scale(80), Steel.Scale(40));
    }

    // Miner: dark tunic, yellow helmet with a lamp, pickaxe with a curved steel head.
    private static void Miner(Canvas c)
    {
        Person(c, Rgba.Hex(0x4B4F63), Rgba.Hex(0x2C2F3B), null);
        Rgba helmet = Rgba.Hex(0xF2C230);
        c.FillAndOutline([new Pt(12, 6), new Pt(12, 3), new Pt(14, 1), new Pt(18, 1), new Pt(20, 3), new Pt(20, 6)], helmet, helmet.Scale(50));
        c.FillRect(11, 5, 10, 2, helmet.Scale(85));
        c.FillRect(15, 2, 2, 2, White);
        Shaft(c, 25, 7, 19);
        c.FillAndOutline([new Pt(20, 6), new Pt(25, 3), new Pt(30, 6), new Pt(30, 8), new Pt(25, 6), new Pt(20, 8)], Steel, Steel.Scale(45));
        c.FillRect(11, 14, 10, 1, Rgba.Hex(0xE8892B));
    }

    // Guard: steel helmet with a red plume, dark red tabard, round-ish shield on the left, spear on the right.
    private static void Guard(Canvas c)
    {
        Person(c, Rgba.Hex(0x7E2A2F), Rgba.Hex(0x30343F), null);
        c.FillRect(15, 10, 2, 8, Rgba.Hex(0xE8C95A));
        c.FillAndOutline([new Pt(12, 6), new Pt(12, 3), new Pt(14, 1), new Pt(18, 1), new Pt(20, 3), new Pt(20, 6)], Steel, Steel.Scale(45));
        c.FillRect(15, 6, 2, 2, Steel.Scale(70));
        c.FillRect(15, 0, 2, 2, Rgba.Hex(0xD7263D));
        Shaft(c, 26, 3, 24);
        c.FillAndOutline([new Pt(26, 0), new Pt(28, 5), new Pt(26, 5)], Steel, Steel.Scale(45));
        Rgba shield = Rgba.Hex(0x2F5DA8);
        c.FillAndOutline([new Pt(1, 11), new Pt(11, 11), new Pt(11, 19), new Pt(6, 24), new Pt(1, 19)], shield, Steel.Scale(60));
        c.FillRect(5, 12, 2, 10, Rgba.Hex(0xF2C230));
        c.FillRect(2, 15, 8, 2, Rgba.Hex(0xF2C230));
    }

    // Specialist: long purple robe with a white collar, pointed hat with a star, an open book.
    private static void Specialist(Canvas c)
    {
        Rgba robe = Rgba.Hex(0x7B4FB0);
        c.FillAndOutline([new Pt(10, 10), new Pt(22, 10), new Pt(24, 25), new Pt(8, 25)], robe, robe.Scale(45));
        c.FillAndOutline([new Pt(8, 11), new Pt(11, 11), new Pt(11, 18), new Pt(8, 18)], robe.Scale(85), robe.Scale(45));
        c.FillAndOutline([new Pt(21, 11), new Pt(24, 11), new Pt(24, 18), new Pt(21, 18)], robe.Scale(85), robe.Scale(45));
        c.FillRect(8, 17, 3, 2, Skin);
        c.FillRect(21, 17, 3, 2, Skin);
        c.FillRect(13, 10, 6, 2, White);
        c.FillRect(15, 12, 2, 12, Rgba.Hex(0xF2C230));
        c.FillAndOutline([new Pt(14, 2), new Pt(18, 2), new Pt(20, 4), new Pt(20, 8), new Pt(18, 10), new Pt(14, 10), new Pt(12, 8), new Pt(12, 4)], Skin, Skin.Scale(45));
        Rgba hat = Rgba.Hex(0x4B2E83);
        c.FillAndOutline([new Pt(16, 0), new Pt(21, 5), new Pt(11, 5)], hat, hat.Scale(50));
        c.FillRect(10, 4, 12, 2, hat);
        c.FillRect(15, 2, 2, 2, Rgba.Hex(0xF2C230));
        c.Set(14, 7, Black);
        c.Set(17, 7, Black);
        Rgba book = Rgba.Hex(0xE9E2CF);
        c.FillAndOutline([new Pt(3, 16), new Pt(10, 16), new Pt(10, 22), new Pt(3, 22)], book, Rgba.Hex(0x7C521F));
        c.FillRect(6, 16, 1, 6, Rgba.Hex(0x7C521F));
    }

    // Unemployed: faded grey-beige rags with patches and a ragged hem, empty hands, a small bundle on a stick.
    private static void Unemployed(Canvas c)
    {
        Person(c, Rgba.Hex(0x9C9684), Rgba.Hex(0x6E6A5C), Rgba.Hex(0x8A8A8A));
        c.FillRect(12, 12, 3, 3, Rgba.Hex(0x7F9B7A));
        c.FillRect(17, 15, 3, 2, Rgba.Hex(0xB07A5A));
        for (int x = 11; x < 21; x += 2)
        {
            c.Set(x, 18, new Rgba(0, 0, 0, 0));
        }

        Shaft(c, 4, 8, 22);
        Rgba cloth = Rgba.Hex(0xC9B98A);
        c.FillAndOutline([new Pt(1, 3), new Pt(8, 3), new Pt(8, 9), new Pt(1, 9)], cloth, cloth.Scale(50));
    }

    // Sapling: a thin stem with leaf pairs in a small soil mound.
    private static void Sapling(Canvas c)
    {
        Rgba soil = Rgba.Hex(0x6B4A2B);
        c.FillAndOutline([new Pt(10, 24), new Pt(13, 22), new Pt(19, 22), new Pt(22, 24), new Pt(19, 26), new Pt(13, 26)], soil, soil.Scale(55));
        Rgba stem = DecorArt.Green.Trunk.Shift(12);
        c.FillRect(15, 12, 2, 11, stem);
        Rgba g1 = DecorArt.Green.Mid;
        Rgba g2 = DecorArt.Green.Light;
        c.FillAndOutline([new Pt(16, 18), new Pt(23, 14), new Pt(24, 17), new Pt(17, 21)], g1, g1.Scale(50));
        c.FillAndOutline([new Pt(16, 18), new Pt(9, 14), new Pt(8, 17), new Pt(15, 21)], g1, g1.Scale(50));
        c.FillAndOutline([new Pt(16, 12), new Pt(21, 6), new Pt(22, 10), new Pt(17, 15)], g2, g2.Scale(50));
        c.FillAndOutline([new Pt(16, 12), new Pt(11, 6), new Pt(10, 10), new Pt(15, 15)], g2, g2.Scale(50));
        c.FillAndOutline([new Pt(14, 9), new Pt(16, 4), new Pt(18, 9), new Pt(16, 12)], g2.Shift(14), g2.Scale(50));
    }

    // Young tree (the second sapling stage, P-70): a thin trunk with a small round crown in three tones and a soft shadow,
    // about half the height of a grown tree, on the same soil mound as the sprout.
    private static void SaplingYoung(Canvas c)
    {
        Rgba soil = Rgba.Hex(0x6B4A2B);
        c.FillEllipse(9, 23, 15, 4, new Rgba(20, 22, 26, 80));
        c.FillAndOutline([new Pt(11, 24), new Pt(13, 22), new Pt(19, 22), new Pt(21, 24), new Pt(19, 26), new Pt(13, 26)], soil, soil.Scale(55));
        Rgba bark = DecorArt.Green.Trunk;
        c.FillRect(15, 13, 3, 11, bark);
        c.FillRect(15, 13, 1, 11, bark.Shift(18));
        c.FillRect(17, 13, 1, 11, bark.Scale(70));
        Rgba dark = DecorArt.Green.Dark;
        Rgba mid = DecorArt.Green.Mid;
        Rgba light = DecorArt.Green.Light;
        c.FillEllipse(9, 5, 15, 11, dark);
        c.FillEllipse(9, 4, 14, 9, mid);
        c.FillEllipse(11, 4, 8, 5, light);
        c.Set(13, 5, DecorArt.Green.Highlight);
        c.Set(14, 5, DecorArt.Green.Highlight);
        c.Outline([new Pt(12, 4), new Pt(19, 4), new Pt(23, 8), new Pt(23, 12), new Pt(19, 15), new Pt(12, 15), new Pt(9, 12), new Pt(9, 8)], DecorArt.Green.Outline);
    }

    // Stump: a cut trunk with a light top with rings, short roots.
    private static void Stump(Canvas c)
    {
        Rgba bark = DecorArt.Green.Trunk;
        Rgba top = Rgba.Hex(0xD2AA72);
        c.FillAndOutline([new Pt(8, 25), new Pt(11, 22), new Pt(11, 17), new Pt(21, 17), new Pt(21, 22), new Pt(24, 25), new Pt(20, 26), new Pt(16, 24), new Pt(12, 26)], bark, bark.Scale(50));
        c.FillRect(13, 19, 1, 4, bark.Scale(75));
        c.FillRect(18, 19, 1, 5, bark.Scale(75));
        c.FillAndOutline([new Pt(10, 17), new Pt(13, 14), new Pt(19, 14), new Pt(22, 17), new Pt(19, 20), new Pt(13, 20)], top, bark.Scale(55));
        c.Outline([new Pt(13, 17), new Pt(15, 15), new Pt(18, 15), new Pt(20, 17), new Pt(18, 19), new Pt(15, 19)], top.Scale(75));
        c.FillRect(15, 16, 2, 2, top.Scale(60));
    }

    // Rock variants: 0 the classic boulder (neutral grey), 1 flatter and wider (warm grey), 2 taller with a second
    // lump in front (cool grey). Each lump: base fill, lit top facet, dark lower-right facet, a crack, then a dark outline;
    // a soft ground shadow underneath.
    private static void Rock(Canvas c, int variant)
    {
        c.FillEllipse(6, 23, 21, 5, new Rgba(20, 22, 26, 80));
        switch (variant)
        {
            case 1:
                RockLump(c, Rgba.Hex(0x968F86),
                    [new Pt(3, 24), new Pt(5, 20), new Pt(10, 17), new Pt(19, 16), new Pt(26, 18), new Pt(29, 22), new Pt(27, 26), new Pt(17, 28), new Pt(7, 27)],
                    [new Pt(6, 20), new Pt(10, 18), new Pt(19, 17), new Pt(25, 19), new Pt(17, 21), new Pt(9, 21)],
                    [new Pt(17, 21), new Pt(25, 19), new Pt(28, 22), new Pt(26, 26), new Pt(17, 27)],
                    (12, 22, 15, 24));
                break;
            case 2:
                RockLump(c, Rgba.Hex(0x858C96),
                    [new Pt(7, 24), new Pt(8, 14), new Pt(11, 8), new Pt(16, 6), new Pt(20, 9), new Pt(22, 16), new Pt(21, 25), new Pt(13, 27)],
                    [new Pt(9, 14), new Pt(11, 9), new Pt(16, 7), new Pt(19, 10), new Pt(15, 13)],
                    [new Pt(15, 13), new Pt(19, 10), new Pt(21, 16), new Pt(20, 24), new Pt(15, 25)],
                    (12, 15, 13, 19));
                RockLump(c, Rgba.Hex(0x8B929C),
                    [new Pt(15, 25), new Pt(17, 19), new Pt(21, 16), new Pt(25, 18), new Pt(27, 23), new Pt(24, 27), new Pt(18, 28)],
                    [new Pt(17, 20), new Pt(21, 17), new Pt(25, 19), new Pt(21, 21)],
                    [new Pt(21, 21), new Pt(25, 19), new Pt(26, 23), new Pt(23, 26), new Pt(20, 26)],
                    (19, 23, 20, 25));
                break;
            default:
                RockLump(c, Rgba.Hex(0x8E9094),
                    [new Pt(7, 23), new Pt(9, 16), new Pt(15, 13), new Pt(21, 15), new Pt(25, 22), new Pt(20, 26), new Pt(12, 26)],
                    [new Pt(10, 16), new Pt(15, 14), new Pt(21, 16), new Pt(16, 19)],
                    [new Pt(16, 19), new Pt(21, 16), new Pt(24, 22), new Pt(20, 25), new Pt(16, 25)],
                    (11, 20, 13, 22));
                break;
        }
    }

    private static void RockLump(Canvas c, Rgba grey, Pt[] body, Pt[] top, Pt[] shade, (int X0, int Y0, int X1, int Y1) crack)
    {
        Canvas lump = new(CellSize, CellSize);
        lump.FillPolygon(body, grey);
        lump.FillPolygon(top, grey.Shift(26));
        lump.FillPolygon(shade, grey.Scale(76));
        lump.Line(crack.X0, crack.Y0, crack.X1, crack.Y1, grey.Scale(60));
        Pt hi = top[1];
        lump.Set(hi.X + 1, hi.Y + 1, grey.Shift(48));
        lump.Set(hi.X + 2, hi.Y + 1, grey.Shift(40));
        lump.OutlineShape(grey.Scale(42));
        c.Blit(lump, 0, 0, CellSize, CellSize, 0, 0);
    }

    private static void Bush(Canvas c)
    {
        Rgba green = Rgba.Hex(0x4C9A4F);
        Pt[] blob = [new Pt(8, 22), new Pt(10, 17), new Pt(15, 14), new Pt(21, 16), new Pt(24, 20), new Pt(22, 25), new Pt(16, 27), new Pt(10, 26)];
        c.FillAndOutline(blob, green, green.Scale(50));
        c.FillPolygon([new Pt(11, 18), new Pt(15, 15), new Pt(19, 16), new Pt(15, 19)], green.Shift(18));
        Rgba red = Rgba.Hex(0xD7263D);
        int[,] dots = { { 11, 22 }, { 15, 20 }, { 19, 23 }, { 14, 25 }, { 20, 18 } };
        for (int i = 0; i < dots.GetLength(0); i++)
        {
            c.FillRect(dots[i, 0], dots[i, 1], 2, 2, red);
        }
    }

    // Icons are drawn in ground-standing coordinates (base near y=22) and lifted by IconLift so they stay above the ground
    // centre row and are never covered by the tiles in front of the cell.
    private const int IconLift = 6;

    // VIS-01: a place to visit (chest, ruins, lair, a site for a settlement) carries no word on the map — the old Latin labels
    // (CHEST, RUINS, SITE...) are gone; the name is the interface's, in the player's language. What marks it as a goal is a gold
    // ring on the ground under the lifted icon, which the plundered (Muted) look lacks.
    private static void Marked(Canvas c, Action<Canvas> icon)
    {
        Rgba gold = Rgba.Hex(0xF2C230);
        Pt[] ring = [new Pt(16, 14), new Pt(26, 19), new Pt(16, 24), new Pt(6, 19)];
        Pt[] inner = [new Pt(16, 15), new Pt(25, 19), new Pt(16, 23), new Pt(7, 19)];
        c.Outline(ring, Black);
        c.Outline(inner, gold);
        Canvas tmp = new(CellSize, CellSize);
        icon(tmp);
        c.Blit(tmp, 0, IconLift, CellSize, CellSize - IconLift, 0, 0);
    }

    // A plundered decoration (iteration 2 И3): the icon on the ground without a label, its colours half way to grey and darker,
    // so an opened chest or searched ruins reads as part of the land, not as a goal.
    private static void Muted(Canvas c, Action<Canvas> icon)
    {
        const int DarkPercent = 80;
        icon(c);
        for (int y = 0; y < c.Height; y++)
        {
            for (int x = 0; x < c.Width; x++)
            {
                Rgba p = c.Get(x, y);
                if (p.A == 0)
                {
                    continue;
                }

                int grey = ((p.R * 3) + (p.G * 6) + p.B) / 10;
                c.Set(x, y, new Rgba((byte)((p.R + grey) / 2), (byte)((p.G + grey) / 2), (byte)((p.B + grey) / 2), p.A).Scale(DarkPercent));
            }
        }
    }

    private static void Chest(Canvas c)
    {
        Rgba wood = Rgba.Hex(0x9A6B33);
        Rgba lid = Rgba.Hex(0x7C521F);
        c.FillAndOutline([new Pt(9, 13), new Pt(23, 13), new Pt(23, 22), new Pt(9, 22)], wood, wood.Scale(45));
        c.FillAndOutline([new Pt(9, 7), new Pt(23, 7), new Pt(23, 14), new Pt(9, 14)], lid, lid.Scale(45));
        Rgba gold = Rgba.Hex(0xF2C230);
        c.FillRect(14, 12, 3, 4, gold);
        c.FillRect(10, 17, 12, 1, gold.Scale(70));
    }

    private static void Ruins(Canvas c)
    {
        Rgba stone = Rgba.Hex(0xB9B2A3);
        Rgba edge = stone.Scale(45);
        c.FillAndOutline([new Pt(6, 22), new Pt(6, 12), new Pt(8, 10), new Pt(10, 13), new Pt(12, 11), new Pt(12, 22)], stone, edge);
        c.FillAndOutline([new Pt(15, 22), new Pt(15, 9), new Pt(17, 10), new Pt(18, 7), new Pt(21, 10), new Pt(21, 22)], stone.Shift(-14), edge);
        c.FillAndOutline([new Pt(24, 22), new Pt(24, 16), new Pt(27, 17), new Pt(27, 22)], stone.Shift(-26), edge);
    }

    // The chest after the hero opened it (K1): the lid tipped back behind the box, a dark empty inside, no gold.
    private static void OpenChest(Canvas c)
    {
        Rgba wood = Rgba.Hex(0x9A6B33);
        Rgba lid = Rgba.Hex(0x7C521F);
        c.FillAndOutline([new Pt(10, 3), new Pt(22, 3), new Pt(23, 11), new Pt(9, 11)], lid, lid.Scale(45));
        c.FillAndOutline([new Pt(9, 13), new Pt(23, 13), new Pt(23, 22), new Pt(9, 22)], wood, wood.Scale(45));
        c.FillPolygon([new Pt(10, 11), new Pt(22, 11), new Pt(22, 14), new Pt(10, 14)], new Rgba(28, 20, 14));
        c.FillRect(10, 17, 12, 1, wood.Scale(70));
    }

    // Ruins after the hero searched them (K1): the same walls, greyer and lower, with dug-up rubble in front.
    private static void SearchedRuins(Canvas c)
    {
        Rgba stone = Rgba.Hex(0x9C978C);
        Rgba edge = stone.Scale(45);
        c.FillAndOutline([new Pt(6, 22), new Pt(6, 15), new Pt(8, 13), new Pt(10, 16), new Pt(12, 14), new Pt(12, 22)], stone, edge);
        c.FillAndOutline([new Pt(15, 22), new Pt(15, 12), new Pt(17, 13), new Pt(18, 11), new Pt(21, 13), new Pt(21, 22)], stone.Shift(-14), edge);
        c.FillAndOutline([new Pt(24, 22), new Pt(24, 18), new Pt(27, 19), new Pt(27, 22)], stone.Shift(-26), edge);
        Rgba dirt = Rgba.Hex(0x5E4630);
        c.FillRect(11, 21, 10, 2, dirt);
        c.FillRect(13, 20, 2, 1, stone.Shift(-20));
        c.FillRect(18, 20, 2, 1, stone.Shift(-30));
    }

    private static void Lair(Canvas c)
    {
        Rgba rock = Rgba.Hex(0x6F6A66);
        c.FillAndOutline([new Pt(4, 22), new Pt(6, 14), new Pt(12, 8), new Pt(20, 9), new Pt(26, 15), new Pt(28, 22)], rock, rock.Scale(40));
        c.FillPolygon([new Pt(10, 21), new Pt(11, 16), new Pt(16, 13), new Pt(21, 16), new Pt(22, 21)], new Rgba(18, 14, 16));
        Rgba eye = Rgba.Hex(0xFF3B30);
        c.FillRect(13, 17, 2, 2, eye);
        c.FillRect(18, 17, 2, 2, eye);
    }

    // Wave 4, the places of power: what they stand on, who guards them (orc banners or a den's eyes) and the smoke of a guard
    // that lives there; a held place flies the player's banner over the same ground.
    private static readonly Rgba OrcRed = Rgba.Hex(0x8E1E1A);
    private static readonly Rgba OrcBlack = Rgba.Hex(0x2A2220);
    private static readonly Rgba Smoke = new(196, 196, 200, 150);

    // A pole with a ragged banner of the given colours at x (base at y 22).
    private static void Banner(Canvas c, int x, Rgba cloth, Rgba mark)
    {
        Rgba pole = Rgba.Hex(0x4A3420);
        c.FillRect(x, 4, 1, 18, pole);
        c.FillAndOutline([new Pt(x + 1, 4), new Pt(x + 7, 5), new Pt(x + 6, 8), new Pt(x + 7, 11), new Pt(x + 1, 10)], cloth, cloth.Scale(50));
        c.FillRect(x + 3, 6, 2, 2, mark);
    }

    // Two curls of smoke rising from (x, y).
    private static void SmokeCurls(Canvas c, int x, int y)
    {
        c.FillEllipse(x, y - 3, 4, 3, Smoke);
        c.FillEllipse(x + 2, y - 7, 5, 3, Smoke.Scale(95));
        c.FillEllipse(x + 1, y - 11, 4, 3, new Rgba(210, 210, 214, 90));
    }

    // A den's dark mouth with eyes in it.
    private static void Den(Canvas c, int x, int y)
    {
        c.FillPolygon([new Pt(x, y + 5), new Pt(x + 1, y + 1), new Pt(x + 4, y), new Pt(x + 7, y + 1), new Pt(x + 8, y + 5)], new Rgba(18, 14, 16));
        Rgba eye = Rgba.Hex(0xF2C230);
        c.Set(x + 3, y + 3, eye);
        c.Set(x + 5, y + 3, eye);
    }

    private static void LairMine(Canvas c)
    {
        Rgba rock = Rgba.Hex(0x6F6A66);
        c.FillAndOutline([new Pt(3, 22), new Pt(6, 13), new Pt(13, 8), new Pt(21, 9), new Pt(27, 15), new Pt(29, 22)], rock, rock.Scale(40));
        Rgba beam = Rgba.Hex(0x6B4A2B);
        c.FillPolygon([new Pt(11, 22), new Pt(11, 15), new Pt(19, 15), new Pt(19, 22)], new Rgba(18, 14, 16));
        c.FillRect(10, 14, 11, 2, beam);
        c.FillRect(10, 15, 2, 7, beam);
        c.FillRect(19, 15, 2, 7, beam);
        Rgba ore = Rgba.Hex(0xB86A3C);
        c.FillRect(6, 19, 2, 2, ore);
        c.FillRect(24, 18, 2, 1, ore);
        Banner(c, 23, OrcRed, OrcBlack);
        SmokeCurls(c, 6, 13);
    }

    private static void LairQuarry(Canvas c)
    {
        Rgba stone = Rgba.Hex(0xA8A296);
        Rgba edge = stone.Scale(45);
        c.FillAndOutline([new Pt(4, 22), new Pt(5, 12), new Pt(14, 10), new Pt(15, 22)], stone, edge);
        c.FillAndOutline([new Pt(14, 22), new Pt(15, 14), new Pt(27, 13), new Pt(28, 22)], stone.Shift(-18), edge);
        c.Line(6, 16, 13, 15, edge);
        c.Line(16, 18, 26, 17, edge);
        Den(c, 17, 16);
        Rgba bone = Rgba.Hex(0xE8E0CC);
        c.Line(6, 22, 10, 21, bone);
        c.Set(5, 22, bone);
        c.Set(11, 21, bone);
    }

    private static void LairGrove(Canvas c)
    {
        Rgba stone = Rgba.Hex(0x8E8A80);
        Rgba leaf = Rgba.Hex(0x3E6B2E);
        c.FillEllipse(2, 4, 12, 12, leaf);
        c.FillEllipse(18, 3, 12, 13, leaf.Shift(-12));
        c.FillRect(7, 14, 2, 8, Rgba.Hex(0x5A3D22));
        c.FillRect(23, 14, 2, 8, Rgba.Hex(0x5A3D22));
        foreach (int x in new[] { 4, 11, 19, 26 })
        {
            c.FillAndOutline([new Pt(x, 22), new Pt(x, 15), new Pt(x + 1, 14), new Pt(x + 2, 15), new Pt(x + 2, 22)], stone, stone.Scale(45));
        }

        Den(c, 12, 16);
    }

    private static void LairFarmstead(Canvas c)
    {
        Rgba burnt = Rgba.Hex(0x3E3029);
        Rgba wall = Rgba.Hex(0x7A5A3A);
        c.FillAndOutline([new Pt(4, 22), new Pt(4, 13), new Pt(16, 13), new Pt(16, 22)], wall, wall.Scale(45));
        c.FillPolygon([new Pt(3, 13), new Pt(8, 8), new Pt(10, 11), new Pt(13, 7), new Pt(17, 13)], burnt);
        c.FillRect(8, 16, 4, 6, burnt);
        Rgba bars = Rgba.Hex(0x4A3420);
        c.Outline([new Pt(19, 22), new Pt(19, 15), new Pt(27, 15), new Pt(27, 22)], bars);
        foreach (int x in new[] { 21, 23, 25 })
        {
            c.Line(x, 15, x, 22, bars);
        }

        c.FillRect(22, 18, 2, 3, Rgba.Hex(0xC9A06A)); // somebody in the cage
        Banner(c, 28, OrcRed, OrcBlack);
        SmokeCurls(c, 9, 9);
    }

    private static void LairTaken(Canvas c)
    {
        Rgba ground = Rgba.Hex(0x7E7468);
        c.FillAndOutline([new Pt(5, 22), new Pt(8, 16), new Pt(16, 13), new Pt(24, 16), new Pt(27, 22)], ground, ground.Scale(45));
        c.FillRect(10, 20, 12, 1, ground.Scale(70));
        Banner(c, 15, Rgba.Hex(0x2E5EA8), Rgba.Hex(0xF2C230));
    }

    private static void Site(Canvas c)
    {
        Rgba wood = Rgba.Hex(0x6B4A2B);
        c.FillRect(14, 7, 2, 15, wood);
        c.Outline([new Pt(14, 7), new Pt(15, 7), new Pt(15, 21), new Pt(14, 21)], wood.Scale(55));
        Rgba flag = Rgba.Hex(0xD7263D);
        c.FillAndOutline([new Pt(16, 7), new Pt(26, 11), new Pt(16, 16)], flag, flag.Scale(50));
        c.FillRect(11, 21, 8, 1, wood.Scale(80));
    }

    private static void Marker(Canvas c)
    {
        Rgba gold = Rgba.Hex(0xFFD23F);
        Rgba dark = Rgba.Hex(0x8A6A00);
        // Diamond ring around the ground tile centre (16, 24).
        Pt[] outer = [new Pt(6, 24), new Pt(16, 19), new Pt(26, 24), new Pt(16, 29)];
        Pt[] inner = [new Pt(10, 24), new Pt(16, 21), new Pt(22, 24), new Pt(16, 27)];
        c.FillPolygon(outer, gold);
        c.FillPolygon(inner, new Rgba(0, 0, 0, 0));
        c.Outline([new Pt(6, 23), new Pt(16, 18), new Pt(25, 23), new Pt(16, 28)], dark);
        // Arrow pointing down at the start tile.
        c.FillAndOutline([new Pt(13, 3), new Pt(19, 3), new Pt(19, 10), new Pt(23, 10), new Pt(16, 18), new Pt(9, 10), new Pt(13, 10)], gold, dark);
    }
}
