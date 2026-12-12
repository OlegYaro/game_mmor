using System.Text.Json;
using System.Text.Json.Nodes;
using Core.Content;
using Json.Schema;

namespace Core.Tests.Content;

/// <summary>
/// The M4 data (ADR 0014 д, slice C0): units, weapons, the combat, faction, raid and siege balances and the camp layouts —
/// required, cross-checked, matching their schemas, with the numbers of the research (raid-decision.md, siege-walls.md).
/// </summary>
public sealed class WarContentTests
{
    // The real data with one file edited by the caller (its first definition, or the whole item list).
    private static ContentLoadResult LoadWith(string path, Action<JsonArray> edit)
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in TestPaths.LoadDataSource().GetFiles())
        {
            if (file.Path == path)
            {
                JsonObject root = JsonNode.Parse(file.Text)!.AsObject();
                edit(root["items"]!.AsArray());
                source.Add(file.Path, root.ToJsonString());
            }
            else
            {
                source.Add(file.Path, file.Text);
            }
        }

        return ContentCatalog.Load(source);
    }

    private static ContentLoadResult LoadWithout(string path)
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in TestPaths.LoadDataSource().GetFiles().Where(f => f.Path != path))
        {
            source.Add(file.Path, file.Text);
        }

        return ContentCatalog.Load(source);
    }

    private static JsonObject Item(JsonArray items, string id) => items.Single(i => i!["id"]!.GetValue<string>() == id)!.AsObject();

    private static void AssertSingleError(ContentLoadResult result, ContentErrorKind kind, string file, string jsonPath)
    {
        Assert.Null(result.Catalog);
        ContentError error = Assert.Single(result.Errors);
        Assert.Equal((kind, file, jsonPath), (error.Kind, error.File, error.JsonPath));
    }

    private static ContentCatalog Real() => ContentCatalog.Load(TestPaths.LoadDataSource()).Catalog!;

    [Theory]
    [InlineData("balance/combat.json", "CombatBalanceDef")]
    [InlineData("balance/factions.json", "FactionBalanceDef")]
    [InlineData("balance/raids.json", "RaidBalanceDef")]
    [InlineData("balance/siege.json", "SiegeBalanceDef")]
    [Trait("Req", "FR-WAR-01")]
    public void TheWarBalancesAreRequired(string path, string type)
    {
        ContentLoadResult missing = LoadWithout(path);

        Assert.Null(missing.Catalog);
        Assert.Contains(missing.Errors, e => e.Kind == ContentErrorKind.Missing && e.Message.Contains(type, StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Req", "FR-HERO-09")]
    public void UnitsAndWeaponsHaveTheResearchNumbers()
    {
        ContentCatalog catalog = Real();

        Assert.Equal(
            ["human_archer", "human_militia", "human_townsfolk", "orc_archer", "orc_chief", "orc_peon", "orc_ram", "orc_warrior", "siege_ballista", "siege_catapult", "siege_mantlet",
                "siege_tower", "siege_trebuchet", "unit_archer", "unit_guard", "unit_hero", "unit_levy", "unit_villager", "unit_wagon", "wolf", "wolf_rider"],
            catalog.Units.Select(u => u.Id));
        UnitDef Unit(string id) => catalog.Units.Single(u => u.Id == id);

        // Step 4, wave 4.5 (A3-22, P-333): the levy's spearman — weaker than a guard, no weapon of the storage.
        Assert.Equal((60, 2, 3, 1, 3, (string?)null, "levy"), (Unit("unit_levy").Hp, Unit("unit_levy").Attack, Unit("unit_levy").Defense, Unit("unit_levy").DamageMin,
            Unit("unit_levy").DamageMax, Unit("unit_levy").Weapon, Unit("unit_levy").Profession));
        Assert.Equal((40, 0, 0, 1, 2), (Unit("unit_villager").Hp, Unit("unit_villager").Attack, Unit("unit_villager").Defense, Unit("unit_villager").DamageMin, Unit("unit_villager").DamageMax));
        Assert.Equal((false, "weapon_club", (int?)0), (Unit("unit_villager").Flees, Unit("unit_villager").Weapon, Unit("unit_villager").WeaponTier)); // 24.10.2026
        Assert.Equal((70, 2, 5, "weapon_sword", "guard"), (Unit("unit_guard").Hp, Unit("unit_guard").Attack, Unit("unit_guard").Defense, Unit("unit_guard").Weapon, Unit("unit_guard").Profession));
        Assert.Equal((50, 10, "weapon_bow", "archer"), (Unit("unit_archer").Hp, Unit("unit_archer").Range, Unit("unit_archer").Weapon, Unit("unit_archer").Profession));
        Assert.Equal((0, "weapon_sword", (int?)1), (Unit("unit_hero").Hp, Unit("unit_hero").Weapon, Unit("unit_hero").WeaponTier));
        // Wave 2 (03_plan §D п. 1, combat_calibration): a guard without forge and skill beats an orc warrior one on one in 55–60 %.
        Assert.Equal((73, 2, 2, 5, 9, 30), (Unit("orc_warrior").Hp, Unit("orc_warrior").Attack, Unit("orc_warrior").Defense, Unit("orc_warrior").DamageMin, Unit("orc_warrior").DamageMax, Unit("orc_warrior").Power));
        Assert.Equal((9, 30, 2, 4, 15), (Unit("orc_archer").Range, Unit("orc_archer").Power, Unit("orc_archer").DamageMin, Unit("orc_archer").DamageMax, Unit("orc_archer").CooldownTicks));
        Assert.Equal((90, 2, 60), (Unit("wolf_rider").Hp, Unit("wolf_rider").StepTicks, Unit("wolf_rider").Power));
        // Wave 4 (Q9): the wolf of a lair's pack, weaker than the hero one on one (LairCalibrationTests).
        Assert.Equal((30, 1, 0, 2, 4, 2, 12), (Unit("wolf").Hp, Unit("wolf").Attack, Unit("wolf").Defense, Unit("wolf").DamageMin, Unit("wolf").DamageMax,
            Unit("wolf").StepTicks, Unit("wolf").Power));
        // Wave 5b-1 (ADR 0028): the one ram of both sides — slower to break a gate (×3 by structures, since step 3a-1 in combat.json
        // counters, a blow in 4 s: the cauldron gets its pours), a step of 5 ticks (it keeps up with the march), a roof that stops 3 arrows in 4.
        Assert.Equal((400, true, 3000, 120, 40, 5), (Unit("orc_ram").Hp, Unit("orc_ram").StructuresOnly,
            catalog.Combat.Counters.Permille(Unit("orc_ram").AttackTag, catalog.Combat.Counters.StructureTag), Unit("orc_ram").Power,
            Unit("orc_ram").CooldownTicks, Unit("orc_ram").StepTicks));
        Assert.Equal(("ram", 750), (Unit("orc_ram").Engine, Unit("orc_ram").ArrowCoverPermille)); // frame K-2: the engine fields, read since wave 5b-1
        Assert.Equal((true, true), (Unit("unit_guard").CanClimb, Unit("unit_guard").PlacesLadders)); // wave 5b-1: the player's swordsmen set ladders
        Assert.All(catalog.Units.Where(u => u.Id is not ("orc_ram" or "siege_mantlet" or "siege_ballista" or "siege_catapult" or "unit_wagon" or "siege_trebuchet" or "siege_tower")), u => Assert.Equal((null, 0, 0, 0, 0, 0), (u.Engine, u.CrewMin, u.MinRange, u.SplashTiles, u.PackTicks, u.ArrowCoverPermille)));
        // Step 4, wave 4.10 (A3-19): the train's wagon is an engine by name only (it never fights, nobody orders it).
        Assert.Equal(("wagon", 0, 0, 0, 0, 0), (Unit("unit_wagon").Engine, Unit("unit_wagon").CrewMin, Unit("unit_wagon").MinRange, Unit("unit_wagon").SplashTiles,
            Unit("unit_wagon").PackTicks, Unit("unit_wagon").ArrowCoverPermille));
        // Step 4, wave 4.12 (A3-09): the platform's trebuchet (6…22 tiles) and the siege tower (a roof like the ram's).
        Assert.Equal(("trebuchet", 4, 6, 22, 1, 60), (Unit("siege_trebuchet").Engine, Unit("siege_trebuchet").CrewMin, Unit("siege_trebuchet").MinRange,
            Unit("siege_trebuchet").Range, Unit("siege_trebuchet").SplashTiles, Unit("siege_trebuchet").PackTicks));
        Assert.Equal(("tower", true, 750), (Unit("siege_tower").Engine, Unit("siege_tower").StructuresOnly, Unit("siege_tower").ArrowCoverPermille));
        Assert.Equal([25, 25], new[] { Unit("human_militia").Power, Unit("human_archer").Power });
        Assert.True(Unit("orc_archer").IsRanged);
        Assert.False(Unit("orc_warrior").IsRanged);

        Assert.Same(Unit("unit_guard"), catalog.UnitOfProfession("guard"));
        Assert.Same(Unit("unit_archer"), catalog.UnitOfProfession("archer"));
        Assert.Null(catalog.UnitOfProfession("farmer"));

        WeaponDef sword = catalog.Weapons.Single(w => w.Id == "weapon_sword");
        WeaponDef bow = catalog.Weapons.Single(w => w.Id == "weapon_bow");
        WeaponDef club = catalog.Weapons.Single(w => w.Id == "weapon_club");
        Assert.All(club.Tiers, t => Assert.Equal((2, 3, 0), (t.DamageMin, t.DamageMax, t.AttackBonus))); // no forge bonus (24.10.2026)
        Assert.False(club.Ranged);
        Assert.Equal([(4, 7, 0), (5, 8, 0), (5, 9, 1), (6, 11, 2)], sword.Tiers.Select(t => (t.DamageMin, t.DamageMax, t.AttackBonus)));
        Assert.Equal([(3, 5, 0), (3, 6, 0), (4, 7, 0), (5, 8, 1)], bow.Tiers.Select(t => (t.DamageMin, t.DamageMax, t.AttackBonus)));
        Assert.Equal((false, 0, true, 1), (sword.Ranged, sword.ProjectileTicksPerTile, bow.Ranged, bow.ProjectileTicksPerTile));
    }

    [Fact]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-FAC-02")]
    public void BalancesHaveTheResearchNumbers()
    {
        ContentCatalog catalog = Real();

        CombatBalanceDef combat = catalog.Combat;
        Assert.Equal((50, 300, 3000, 5, 8, 256), (combat.AttackSlopePermille, combat.MinMultiplierPermille, combat.MaxMultiplierPermille, combat.ThinkIntervalTicks, combat.BucketTiles, combat.MaxProjectiles));
        Assert.Equal((125, 120, 2250, 500, 1), (combat.HealDelayTicks, combat.HealPermillePerHour, combat.HeroDownedTicks, combat.HeroLossPermille, combat.SkillDivisor)); // 25.10.2026: skill 1:1; wave 4: the wounds heal slower, a healer speeds them up
        Assert.Equal((2000, 2), (combat.RestHealPermille, combat.RestRadiusTiles)); // 24.10.2026: healing that shows
        Assert.Equal(600, combat.ServiceTicks); // step 4, wave 4.6 (CUT-16): one round of service, no training
        Assert.Equal((6, 3, 4, 750, 240), (combat.LeashTiles, combat.FollowTiles, combat.ContactTiles, combat.AlarmQuietTicks, combat.MaxCommandUnits));
        Assert.Equal((1100, 2), (combat.FollowSpeedPermille, combat.FollowRepathTiles)); // 27.10.2026: the squad keeps up with the hero
        Assert.Equal(("unit_hero", "unit_villager"), (combat.HeroUnit, combat.VillagerUnit));

        FactionBalanceDef factions = catalog.Factions;
        Assert.Equal((-50, -10, 10, 10, 50, 500, 32), (factions.HostileRelation, factions.NeutralMin, factions.NeutralMax, factions.FriendlyMin, factions.AllianceMin, factions.EvilFriendshipPenaltyPermille, factions.MaxModifiersPerPair));
        Assert.Equal((10, 3, 20, 96, 128), (factions.GraceDays, factions.GraceResidents, factions.PlunderRecoveryDays, factions.MaterializeTiles, factions.DematerializeTiles));

        RaidBalanceDef raids = catalog.Raids;
        Assert.Equal((2, 200, 500, 5, 1000, 200), (raids.BaseAngerPerHour, raids.RelationAngerPermille, raids.WealthPerAnger, raids.AngerDecayPerHour, raids.AngerThreshold, raids.ThresholdSpreadPermille));
        Assert.Equal((27_000, 18_000), (raids.CooldownTicks, raids.MinArrivalGapTicks)); // 27.10.2026: three days and two days
        // Wave 2 (V1-C, ADR 0022): the size from the camp (the garrison's share, К17; the population cap, К7), no mirror of the player.
        Assert.Equal((60, 600, 60, 500, 40), (raids.MinPoints, raids.MaxGarrisonSharePermille, raids.MinSourceGarrison, raids.MinSourceGarrisonPermille, raids.MaxFighters));
        Assert.Equal([(0, 0), (1000, 1000), (1300, 750)], new[] { Core.Sim.Difficulty.Peaceful, Core.Sim.Difficulty.Normal, Core.Sim.Difficulty.Hard }
            .Select(d => (raids.DifficultyOf(d).SizePermille, raids.DifficultyOf(d).IntervalPermille)));
        Assert.Equal((14, 5), (raids.FirstRaid.MinDay, raids.FirstRaid.BelowResidents));
        // Step 4, wave 4.3 (A2-28, P-329): the first raid is a lesson — 2 warriors and an archer, at 10:00, a day's word ahead, one load, thieves at the edge.
        Assert.Equal([("orc_warrior", 2), ("orc_archer", 1)], raids.FirstRaid.Composition!.Select(u => (u.Unit, u.Count)));
        // AX66 (в): no clock hour — the lesson comes when the ordinary first raid would, told a day ahead.
        Assert.Equal((-1, 1, 24, "theft"), (raids.FirstRaid.ArrivalHour ?? -1, raids.FirstRaid.MaxStacks, raids.FirstRaid.RumourHours, raids.FirstRaid.Tier));
        Assert.Equal(10, catalog.Battle.SmallRaidMaxFighters); // CUT-20 (Р15): a raid of up to ten without engines keeps the city open
        Assert.Equal([90, 90, 150, 150, 300, 300, 600], _residents.Select(raids.PopulationCap));
        Assert.Equal(new RaidAdaptationDef(850, 1150, 50, 50, 250, 9000), raids.Adaptation); // К6: 0.85…1.15
        Assert.Equal(new TreasuryLootDef(200, 40), raids.TreasuryLoot); // К5: at most a fifth of the treasury
        Assert.Equal(3, raids.Trophies.MaxPerRaid); // К18: one sword for four warriors, one bow for three archers
        Assert.Equal([("orc_warrior", "sword", 4), ("orc_archer", "bow", 3)], raids.Trophies.PerUnit.Select(t => (t.Unit, t.Item, t.PerKilled)));
        Assert.Equal(["direct", "weak_wall"], raids.Habits.Select(h => h.Id));
        Assert.Equal((750, 4, 24, 1125), (raids.GatherTicks, raids.StrategicTicksPerTile, raids.EntryMarginTiles, raids.WarningTicks));
        Assert.Equal((500, 2250, 40, 50), (raids.RetreatAtPermille, raids.MaxSiegeTicks, raids.LootRadiusTiles, raids.LootPerFighter)); // step 2 wave 2.3г: a load of 50
        Assert.Equal((3, 7, 1500), (raids.RetaliationMinDays, raids.RetaliationMaxDays, raids.RetaliationPermille));
        Assert.True(raids.Goods.Where(g => g.Finished).All(g => g.Item is "lumber" or "stone_block" or "flour" or "bread" or "ingot" or "bow" or "sword"),
            "only finished goods call the raids (ECO-030: no raw goods)");

        SiegeBalanceDef siege = catalog.Siege;
        Assert.Equal((40, 30, 4000, 10, 1, 6, 4), (siege.LadderHp, siege.LadderPlaceTicks, siege.ClimbStepPermille, siege.FightersPerLadder, siege.MinLadders, siege.MaxLadders, siege.LadderSpacingTiles));
        Assert.Equal((20, 250, 2, 3), (siege.PushTicks, siege.FallDamagePermille, siege.HeightDefenseBonus, siege.ClimbDefensePenalty));
        Assert.Equal((10, 5, 1000, 2250), (siege.BreachBaseCost, siege.BreachHpDivisor, siege.BreachMaxCost, siege.GateRestoreTicks));
    }

    // Residents at the steps of the population cap (raids.json populationCaps).
    private static readonly int[] _residents = [0, 4, 5, 15, 16, 39, 40];

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheOrcCampLayoutRingsTheSite()
    {
        SettlementTemplateDef camp = Assert.Single(Real().SettlementTemplates, t => t.Level == "orc_camp" && !t.Stand); // a stand's layout is its own (3б.8)

        Assert.Equal(("template_orc_camp", "orc", "orc_camp"), (camp.Id, camp.Race, camp.Level));
        // A 15×15 palisade ring (56 tiles) with the 2×1 gate on the south side, two stairs, the hall and three huts.
        Assert.Equal(54, camp.Buildings.Count(b => b.Building == "wall"));
        Assert.All(camp.Buildings.Where(b => b.Building == "wall"), b => Assert.True(Math.Max(Math.Abs(b.Dx), Math.Abs(b.Dy)) == 7));
        Assert.Equal((0, 7), camp.Buildings.Where(b => b.Building == "gate").Select(b => (b.Dx, b.Dy)).Single());
        Assert.Equal(2, camp.Buildings.Count(b => b.Building == "wall_stairs"));
        Assert.Single(camp.Buildings, b => b.Building == "orc_hall");
        Assert.Equal(3, camp.Buildings.Count(b => b.Building == "orc_hut"));
        Assert.Single(camp.Buildings, b => b.Building == "orc_bonfire"); // slice 1d: the peons' fire
        Assert.Equal((3, "orc_peon", "orc_hut"), (camp.Civilians, camp.CivilianUnit, camp.CivilianHome));
        Assert.Contains(camp.PlunderLoot, l => l.Item == "gold" && l.Min > 0);
    }

    [Fact]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Req", "FR-MOD-01")]
    public void WarReferencesAndRulesAreChecked()
    {
        const string Units = "combat/units.json";
        AssertSingleError(LoadWith(Units, i => Item(i, "unit_guard")["profession"] = "wood"), ContentErrorKind.Reference, Units, "$.items[1].profession");
        AssertSingleError(LoadWith(Units, i => Item(i, "unit_guard")["weapon"] = "sword"), ContentErrorKind.Reference, Units, "$.items[1].weapon");
        AssertSingleError(LoadWith(Units, i => Item(i, "unit_villager")["damageMax"] = 0), ContentErrorKind.Validation, Units, "$.items[0].damageMax");
        AssertSingleError(LoadWith(Units, i => Item(i, "orc_warrior")["damageMax"] = 4), ContentErrorKind.Validation, Units, "$.items[4].damageMax");
        AssertSingleError(LoadWith(Units, i => Item(i, "orc_warrior")["hp"] = 0), ContentErrorKind.Validation, Units, "$.items[4].hp");
        AssertSingleError(LoadWith(Units, i => Item(i, "unit_hero")["hp"] = 100), ContentErrorKind.Validation, Units, "$.items[3].hp");
        AssertSingleError(LoadWith(Units, i => Item(i, "orc_warrior")["weaponTier"] = 1), ContentErrorKind.Validation, Units, "$.items[4].weaponTier");
        AssertSingleError(LoadWith(Units, i => Item(i, "unit_archer")["profession"] = "guard"), ContentErrorKind.Validation, Units, "$.items[1].profession");

        const string Weapons = "combat/weapons.json";
        AssertSingleError(LoadWith(Weapons, i => Item(i, "weapon_bow")["tiers"]!.AsArray().RemoveAt(3)), ContentErrorKind.Validation, Weapons, "$.items[1].tiers");
        AssertSingleError(LoadWith(Weapons, i => Item(i, "weapon_bow")["projectileTicksPerTile"] = 0), ContentErrorKind.Validation, Weapons, "$.items[1].projectileTicksPerTile");
        AssertSingleError(LoadWith(Weapons, i => Item(i, "weapon_sword")["tiers"]![2]!["damageMin"] = 10), ContentErrorKind.Validation, Weapons, "$.items[0].tiers[2].damageMax");

        const string Combat = "balance/combat.json";
        // A hero unit that is not a unit also leaves unit_hero as a unit with no health of its own.
        Assert.Contains(LoadWith(Combat, i => i[0]!["heroUnit"] = "hero").Errors, e => (e.Kind, e.File, e.JsonPath) == (ContentErrorKind.Reference, Combat, "$.items[0].heroUnit"));
        AssertSingleError(LoadWith(Combat, i => i[0]!["villagerUnit"] = "unit_guard"), ContentErrorKind.Validation, Combat, "$.items[0].villagerUnit");

        const string Factions = "balance/factions.json";
        AssertSingleError(LoadWith(Factions, i => i[0]!["neutralMin"] = -60), ContentErrorKind.Validation, Factions, "$.items[0].hostileRelation");
        AssertSingleError(LoadWith(Factions, i => i[0]!["dematerializeTiles"] = 96), ContentErrorKind.Validation, Factions, "$.items[0].dematerializeTiles");
        AssertSingleError(LoadWith(Factions, i => i[0]!["debugReason"] = "trade_war"), ContentErrorKind.Reference, Factions, "$.items[0].debugReason");

        const string Raids = "balance/raids.json";
        AssertSingleError(LoadWith(Raids, i => i[0]!["retaliationMinDays"] = 8), ContentErrorKind.Validation, Raids, "$.items[0].retaliationMinDays");
        AssertSingleError(LoadWith(Raids, i => i[0]!["adaptation"]!["minPermille"] = 1001), ContentErrorKind.Validation, Raids, "$.items[0].adaptation.minPermille");
        AssertSingleError(LoadWith(Raids, i => i[0]!["populationCaps"]![0]!["residents"] = 1), ContentErrorKind.Validation, Raids, "$.items[0].populationCaps[0].residents");
        AssertSingleError(LoadWith(Raids, i => i[0]!["difficulty"]!["hard"]!["sizePermille"] = 0), ContentErrorKind.Validation, Raids, "$.items[0].difficulty.hard");
        AssertSingleError(LoadWith(Raids, i => i[0]!["habits"]![1]!["id"] = "barrage"), ContentErrorKind.Validation, Raids, "$.items[0].habits[1].id");
        AssertSingleError(LoadWith(Raids, i => i[0]!["habits"]![1]!["id"] = "direct"), ContentErrorKind.Validation, Raids, "$.items[0].habits[1].id");
        AssertSingleError(LoadWith(Raids, i => i[0]!["goods"]![0]!["item"] = "silk"), ContentErrorKind.Reference, Raids, "$.items[0].goods[0].item");
        AssertSingleError(LoadWith(Raids, i => i[0]!["trophies"]!["perUnit"]![0]!["unit"] = "troll"), ContentErrorKind.Reference, Raids, "$.items[0].trophies.perUnit[0].unit");

        const string Campaign = "balance/campaign.json";
        AssertSingleError(LoadWith(Campaign, i => i[0]!["campHealPermille"] = 600), ContentErrorKind.Validation, Campaign, "$.items[0].campHealPermille");
        AssertSingleError(LoadWith(Units, i => Item(i, "orc_warrior")["crewMin"] = 2), ContentErrorKind.Validation, Units, "$.items[4].engine");
        AssertSingleError(LoadWith(Units, i => Item(i, "orc_archer")["minRange"] = 9), ContentErrorKind.Validation, Units, "$.items[5].minRange");

        const string Siege = "balance/siege.json";
        AssertSingleError(LoadWith(Siege, i => i[0]!["minLadders"] = 7), ContentErrorKind.Validation, Siege, "$.items[0].minLadders");

        const string Templates = "settlements/templates.json";
        AssertSingleError(LoadWith(Templates, i => i[0]!["level"] = "orc_castle"), ContentErrorKind.Reference, Templates, "$.items[0].level");
        AssertSingleError(LoadWith(Templates, i => i[0]!["race"] = "elf"), ContentErrorKind.Reference, Templates, "$.items[0].race");
        AssertSingleError(LoadWith(Templates, i => i[0]!["buildings"]![0]!["building"] = "castle"), ContentErrorKind.Reference, Templates, "$.items[0].buildings[0].building");
        AssertSingleError(LoadWith(Templates, i => i[0]!["buildings"]![0]!["level"] = 3), ContentErrorKind.Validation, Templates, "$.items[0].buildings[0]");
        AssertSingleError(LoadWith(Templates, i => i[0]!["buildings"]![0]!["dx"] = 13), ContentErrorKind.Validation, Templates, "$.items[0].buildings[0]");
        AssertSingleError(LoadWith(Templates, i => i[0]!["posts"]![0]!["role"] = "mage"), ContentErrorKind.Validation, Templates, "$.items[0].posts[0].role");
        AssertSingleError(LoadWith(Templates, i => i[0]!["plunderLoot"]![0]!["item"] = "orc_hut"), ContentErrorKind.Reference, Templates, "$.items[0].plunderLoot[0].item");
        AssertSingleError(LoadWith(Templates, i => i[0]!["plunderLoot"]![0]!["max"] = 1), ContentErrorKind.Validation, Templates, "$.items[0].plunderLoot[0].max");
    }

    [Theory]
    [InlineData("units.schema.json", """{ "items": [ { "id": "orc", "provisional": true, "hp": 1 } ] }""")]
    [InlineData("weapons.schema.json", """{ "items": [ { "id": "weapon_x", "provisional": true, "ranged": false, "projectileTicksPerTile": 0, "tiers": [ { "damageMin": 1 } ] } ] }""")]
    [InlineData("templates.schema.json", """{ "items": [ { "id": "t", "provisional": true, "race": "orc", "level": "orc_camp", "buildings": [], "posts": [ { "dx": 0, "dy": 0, "role": "mage" } ], "plunderLoot": [] } ] }""")]
    [InlineData("races.schema.json", """{ "items": [ { "id": "orc", "side": "evil", "startRelation": -80, "biome": "wasteland", "startTechnologies": [], "settlementBuildings": [], "army": ["orc_warrior"], "settlementLevels": [], "maxSettlements": 3, "raids": true, "retaliates": true } ] }""")]
    [Trait("Req", "FR-MOD-01")]
    public void WarSchemasRejectIncompleteDefinitions(string schemaFile, string json)
    {
        JsonSchema schema = JsonSchema.Build(JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "schema", schemaFile))).RootElement);
        using JsonDocument doc = JsonDocument.Parse(json);

        Assert.False(schema.Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid, json);
    }
}
