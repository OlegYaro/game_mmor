using System.Text.Json;
using System.Text.Json.Nodes;
using Core.Content;
using Core.Factions;
using Json.Schema;

namespace Core.Tests.Content;

/// <summary>Eras, races, buildings, professions and relation reasons: real data and reference checks (ADR 0008, ADR 0012).</summary>
public sealed class CivilizationContentTests
{
    private static readonly string[] _files =
    [
        "balance/time.json", "balance/fog.json", "balance/saves.json", "balance/hero.json", "balance/construction.json", "worldgen/world.json", "items/basic.json",
        "balance/economy.json", "balance/roads.json", "balance/regrowth.json", "balance/loot.json", "names/names.json",
        "eras/eras.json", "races/races.json", "professions/professions.json", "balance/relations.json", "buildings/buildings.json",
        "recipes/recipes.json", // the workshops of buildings.json need their recipes
        "balance/combat.json", "balance/factions.json", "balance/raids.json", "balance/siege.json", "combat/units.json", "combat/weapons.json",
        "settlements/templates.json", // M4 (ADR 0014): required balances; the races' armies name units, the templates buildings
        "balance/trade.json", // M5 slice C2: required; it names items, a race and a relation reason
        "balance/travel.json", // M5 slice C5: required
        "balance/labor.json", // wave 1b: required; it names professions and items
        "balance/campaign.json", // wave 2, frame K-2: required
        "balance/chief.json", "heroes/gear.json", "heroes/talents.json", // wave 5a, frame K-3: required; loot and the chief name gear
        "balance/captives.json", // wave 6: required; it names relation reasons
        "balance/assault.json", "balance/battle.json", // iteration 2, step 3a-0: required
        "balance/prosperity.json", "balance/city_requests.json", // step 3a, wave 3а.3: required; they name buildings and eras
        "balance/steward.json", // step 3a, wave 3а.6: required; it names stock limits and trades
    ];

    private static string Read(string path) => File.ReadAllText(Path.Combine(TestPaths.Data, path));

    // The real data with one file replaced by `replacement` (parsed from the real text, edited by the caller).
    private static ContentLoadResult LoadWith(string path, Action<JsonArray> edit)
    {
        InMemoryContentSource source = new();
        foreach (string file in _files)
        {
            if (file == path)
            {
                JsonObject root = JsonNode.Parse(Read(file))!.AsObject();
                edit(root["items"]!.AsArray());
                source.Add(file, root.ToJsonString());
            }
            else
            {
                source.Add(file, Read(file));
            }
        }

        return ContentCatalog.Load(source);
    }

    private static ContentCatalog RealCatalog() => ContentCatalog.Load(TestPaths.LoadDataSource()).Catalog!;

    private static JsonObject Item(JsonArray items, string id) => items.Single(i => i!["id"]!.GetValue<string>() == id)!.AsObject();

    private static void AssertSingleError(ContentLoadResult result, ContentErrorKind kind, string file, string jsonPath)
    {
        Assert.Null(result.Catalog);
        ContentError error = Assert.Single(result.Errors);
        Assert.Equal(kind, error.Kind);
        Assert.Equal(file, error.File);
        Assert.Equal(jsonPath, error.JsonPath);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-13")]
    public void ErasCoverPopulationWithTheAgreedTerritoryRadii()
    {
        IReadOnlyList<EraDef> eras = RealCatalog().Eras;

        Assert.Equal(["camp", "village", "town", "fortress"], eras.Select(e => e.Id));
        Assert.Equal([48, 80, 128, 192], eras.Select(e => e.TerritoryRadius));
        Assert.Equal([1, 4, 16, 40], eras.Select(e => e.MinPopulation));
        Assert.Equal([3, 15, 39, (int?)null], eras.Select(e => e.MaxPopulation));
        Assert.Empty(EraDef.CheckCoverage(eras));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-13")]
    public void EraGapsOverlapsAndBadEndsAreReported()
    {
        ContentLoadResult gap = LoadWith("eras/eras.json", items => Item(items, "village")["minPopulation"] = 5);
        AssertSingleError(gap, ContentErrorKind.Validation, "eras/eras.json", "$.items[1].minPopulation");

        ContentLoadResult overlap = LoadWith("eras/eras.json", items => Item(items, "town")["minPopulation"] = 15);
        AssertSingleError(overlap, ContentErrorKind.Validation, "eras/eras.json", "$.items[2].minPopulation");

        ContentLoadResult start = LoadWith("eras/eras.json", items => Item(items, "camp")["minPopulation"] = 2);
        Assert.Contains(start.Errors, e => e.JsonPath == "$.items[0].minPopulation");

        ContentLoadResult bounded = LoadWith("eras/eras.json", items => Item(items, "fortress")["maxPopulation"] = 99);
        AssertSingleError(bounded, ContentErrorKind.Validation, "eras/eras.json", "$.items[3].maxPopulation");

        ContentLoadResult open = LoadWith("eras/eras.json", items => Item(items, "town")["maxPopulation"] = null);
        Assert.Contains(open.Errors, e => e.JsonPath == "$.items[2].maxPopulation");

        ContentLoadResult inverted = LoadWith("eras/eras.json", items => Item(items, "village")["maxPopulation"] = 2);
        Assert.Contains(inverted.Errors, e => e.JsonPath == "$.items[1].maxPopulation");

        ContentLoadResult order = LoadWith("eras/eras.json", items => Item(items, "town")["order"] = 4);
        Assert.Contains(order.Errors, e => e.Message.Contains("numbered", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Req", "FR-FAC-01")]
    public void RacesHaveTheAgreedStartRelationsAndTechnologies()
    {
        IReadOnlyList<RaceDef> races = RealCatalog().Races;

        Assert.Equal(["human", "orc"], races.Select(r => r.Id));
        Assert.Equal(["good", "evil"], races.Select(r => r.Side));
        Assert.Equal([20, -80], races.Select(r => r.StartRelation));
        Assert.Equal(["meadow", "wasteland"], races.Select(r => r.Biome));
        Assert.Empty(races[0].StartTechnologies);
        Assert.Equal(["siege_ladders"], races[1].StartTechnologies);
        Assert.All(races, r => Assert.Empty(r.SettlementBuildings));

        // M4 (ADR 0014 д, raid-decision.md): the armies, the settlement levels by day, three settlements each; only orcs raid.
        Assert.Equal([("human_militia", 5, 1), ("human_archer", 3, 1)], races[0].Army.Select(a => (a.Unit, a.Weight, a.MinLevel)));
        // Wave 4a (Б16): the war camp's wolves and engines come with the technologies the camp learns; the stronghold knows the ram by its level.
        Assert.Equal([("orc_warrior", 5, 1, null), ("orc_archer", 3, 1, null), ("wolf_rider", 2, 2, "wolf_riders"), ("orc_ram", 1, 2, "siege_ram"),
            ("siege_mantlet", 1, 2, "siege_mantlet"), ("siege_catapult", 1, 3, "siege_catapult")], races[1].Army.Select(a => (a.Unit, a.Weight, a.MinLevel, a.Technology)));
        Assert.All(races[1].Army.Where(a => a.Technology is not null), a => Assert.Contains(races[1].TechOrderList, t => t.Id == a.Technology));
        Assert.All(races[1].TechOrderList.SelectMany(t => t.Weights ?? []), w => Assert.True(CampGrowth.IsKnownSignal(w.Signal), w.Signal));
        Assert.Equal([0, 32, 55], races[1].SettlementLevels.Select(l => l.FromDay)); // wave 2: stretched, the calendar is the floor (03_plan §D п. 5)
        Assert.Equal([0, 10, 22], races[0].SettlementLevels.Select(l => l.FromDay));
        Assert.Equal([120, 210, 330], races[1].SettlementLevels.Select(l => l.RaidPoints)); // wave 2, V1-C: the raid's size from the camp
        Assert.Equal([0, 60, 150], races[1].SettlementLevels.Select(l => l.Might)); // wave 2: the might of events reaches a level earlier
        Assert.Equal([10, 20, 40], races[1].SettlementLevels.Select(l => l.Population));
        Assert.Equal([240, 480, 900], races[1].SettlementLevels.Select(l => l.Garrison));
        Assert.Equal([20, 40, 80], races[1].SettlementLevels.Select(l => l.TreasuryPerDay));
        Assert.Equal(["siege_ram"], races[1].SettlementLevels[2].Technologies);
        Assert.Equal([300, 600, 1100], races[0].SettlementLevels.Select(l => l.Garrison));
        Assert.All(races.SelectMany(r => r.SettlementLevels), l => Assert.Equal(100, l.GarrisonRegenPermillePerDay));
        Assert.All(races, r => Assert.Equal(3, r.MaxSettlements));
        Assert.Equal([false, true], races.Select(r => r.Raids));
        Assert.All(races, r => Assert.True(r.Retaliates));
    }

    [Fact]
    [Trait("Req", "FR-FAC-01")]
    public void RaceReferencesAreChecked()
    {
        ContentLoadResult unknown = LoadWith("races/races.json", items => Item(items, "human")["settlementBuildings"] = new JsonArray("castle"));
        AssertSingleError(unknown, ContentErrorKind.Reference, "races/races.json", "$.items[0].settlementBuildings[0]");

        ContentLoadResult wrongType = LoadWith("races/races.json", items => Item(items, "human")["settlementBuildings"] = new JsonArray("wood"));
        AssertSingleError(wrongType, ContentErrorKind.Reference, "races/races.json", "$.items[0].settlementBuildings[0]");

        ContentLoadResult known = LoadWith("races/races.json", items => Item(items, "human")["settlementBuildings"] = new JsonArray("campfire"));
        Assert.Equal(["campfire"], known.Catalog!.Races.Single(r => r.Id == "human").SettlementBuildings);

        ContentLoadResult badTech = LoadWith("races/races.json", items => Item(items, "orc")["startTechnologies"] = new JsonArray("Bad Id"));
        AssertSingleError(badTech, ContentErrorKind.Validation, "races/races.json", "$.items[1].startTechnologies[0]");

        ContentLoadResult badArmy = LoadWith("races/races.json", items => Item(items, "orc")["army"]![0]!["unit"] = "wood");
        AssertSingleError(badArmy, ContentErrorKind.Reference, "races/races.json", "$.items[1].army[0].unit");

        ContentLoadResult lateUnit = LoadWith("races/races.json", items => Item(items, "orc")["army"]![3]!["minLevel"] = 4);
        AssertSingleError(lateUnit, ContentErrorKind.Validation, "races/races.json", "$.items[1].army[3].minLevel");

        ContentLoadResult firstLevel = LoadWith("races/races.json", items => Item(items, "orc")["settlementLevels"]![0]!["fromDay"] = 1);
        AssertSingleError(firstLevel, ContentErrorKind.Validation, "races/races.json", "$.items[1].settlementLevels[0].fromDay");

        // Slice 1d: every orc level has a layout, so the renamed level also leaves the stronghold's layout without its level.
        ContentLoadResult twice = LoadWith("races/races.json", items => Item(items, "orc")["settlementLevels"]![2]!["id"] = "orc_camp");
        Assert.Null(twice.Catalog);
        Assert.Contains(twice.Errors, e => e.Kind == ContentErrorKind.Validation && e.File == "races/races.json" && e.JsonPath == "$.items[1].settlementLevels[2].id");

        ContentLoadResult player = LoadWith("races/races.json", items => Item(items, "human")["id"] = "player");
        Assert.Contains(player.Errors, e => e.JsonPath == "$.items[0].id" && e.Message.Contains("player", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Req", "FR-FAC-01")]
    public void RaceValuesAreRangeChecked()
    {
        Assert.Contains(LoadWith("races/races.json", items => Item(items, "orc")["startRelation"] = -101).Errors, e => e.JsonPath == "$.items[1].startRelation");
        Assert.Contains(LoadWith("races/races.json", items => Item(items, "orc")["side"] = "neutral").Errors, e => e.JsonPath == "$.items[1].side");
        Assert.Contains(LoadWith("races/races.json", items => Item(items, "orc")["biome"] = "lava").Errors, e => e.JsonPath == "$.items[1].biome");
    }

    [Fact]
    [Trait("Req", "FR-BUILD-13")]
    public void AcceptanceBuildingsHaveGrowingLevels()
    {
        ContentCatalog catalog = RealCatalog();

        // The orc camp's buildings are data only (M4BuildingsAreDataUntilTheirSlice); the barracks came with slice C2, the
        // walls, gates, towers and wall stairs with slice C4.
        Assert.Equal(
            ["bakery", "barracks", "campfire", "chapel", "field", "forge", "gate", "house", "infirmary", "market", "mill", "mine", "outpost", "sawmill", "scout_lodge", "siege_workshop",
                "smelter", "stonecutter", "storage", "tavern", "tower", "town_hall", "wall", "wall_stairs", "well", "wheat_field"], // wave 4a: the machines, the lodge; step 3a: the market, the well; step 4, wave 4.17: the infirmary
            catalog.Buildings.Where(b => b.PlayerBuildable).Select(b => b.Id).Order(StringComparer.Ordinal));
        Assert.All(catalog.Buildings, b => Assert.True(b.Provisional));
        BuildingDef campfire = catalog.Buildings.Single(b => b.Id == "campfire");
        BuildingDef house = catalog.Buildings.Single(b => b.Id == "house");
        BuildingDef storage = catalog.Buildings.Single(b => b.Id == "storage");

        Assert.Equal("settlement_center", campfire.Category);
        Assert.True(campfire.OutsideTerritory);
        Assert.Single(campfire.Levels);
        Assert.Equal([new ItemAmountDef("wood", 5)], campfire.Levels[0].Cost);

        Assert.False(house.OutsideTerritory);
        Assert.Equal(3, house.Levels.Count);
        Assert.Equal([2, 3, 4], house.Levels.Select(l => l.Capacity));
        Assert.All(house.Levels, l => Assert.Empty(l.Requirements)); // the era requirement is lifted for M2 (no residents before M3)
        Assert.Equal(["camp", "village", "town"], storage.Levels.Select(l => l.Requirements.Single().Value));
        Assert.Equal(
            ["bakery", "barracks", "forge", "gate", "house", "mill", "mine", "sawmill", "smelter", "stonecutter", "storage", "tavern"],
            catalog.Buildings.Where(b => b.Rotatable && b.PlayerBuildable).Select(b => b.Id).Order(StringComparer.Ordinal));
        Assert.All(catalog.Buildings.SelectMany(b => b.Levels), l => Assert.Equal(Math.Max(1, l.BuildTicks / 3), l.MoveTicks));

        Assert.Equal(3, storage.Levels.Count);
        Assert.Equal([4000, 8000, 16000], storage.Levels.Select(l => l.Storage)); // wave 1b (ECO-002): doubling at every level; step 2 wave 2.3г: in units

        foreach (BuildingDef building in catalog.Buildings.Where(b => b.PlayerBuildable))
        {
            // A wall or stairs tile is one piece of a long line (slice C4): 30–100 ticks; every other building 100–300.
            bool piece = building.Levels[0].Defense?.Kind is "wall" or "stairs";
            Assert.All(building.Levels, l => Assert.InRange(l.BuildTicks, piece ? 30 : 100, piece ? 100 : 300));
            Assert.All(building.Levels.SelectMany(l => l.Cost), c => Assert.True(catalog.TryGet<ItemDef>(c.Item, out _)));
        }
    }

    /// <summary>
    /// The M4 buildings (ADR 0014 д, siege-walls.md) are in the data from slice C0 with their numbers; the player can
    /// place them since their slice brought the rules and the art (C2: barracks, C4: walls, gates, towers, stairs). The orc
    /// camp's hall and huts only ever come from the camp layout.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-BUILD-07")]
    [Trait("Req", "FR-WAR-06")]
    public void M4BuildingsAreDataUntilTheirSlice()
    {
        ContentCatalog catalog = RealCatalog();

        // The orc camp's hall and huts (M4), the human town's hall (M5 slice C3) and the orc bonfire (slice 1d) stand only in faction
        // settlements; the market of the towns is the player's too since step 3a (A1-19).
        Assert.Equal(["human_hall", "orc_bonfire", "orc_hall", "orc_hut"], catalog.Buildings.Where(b => !b.PlayerBuildable).Select(b => b.Id));
        BuildingDef wall = catalog.Buildings.Single(b => b.Id == "wall");
        BuildingDef gate = catalog.Buildings.Single(b => b.Id == "gate");
        BuildingDef tower = catalog.Buildings.Single(b => b.Id == "tower");
        BuildingDef barracks = catalog.Buildings.Single(b => b.Id == "barracks");
        Assert.Equal([(1, 1), (2, 1), (2, 2), (3, 2)], new[] { wall, gate, tower, barracks }.Select(b => (b.Footprint.Width, b.Footprint.Height)));
        Assert.Equal([2, 2], wall.Levels.Select(l => l.Defense!.Raise));
        Assert.Equal([300, 500], wall.Levels.Select(l => l.Defense!.CoverPermille));
        Assert.Equal([new ItemAmountDef("wood", 4)], wall.Levels[0].Cost);
        Assert.Equal([(500, 5), (1500, 10)], gate.Levels.Select(l => (l.Defense!.Hp, l.Defense.Defense)));
        Assert.Equal([(2, 2, 500), (3, 3, 650)], tower.Levels.Select(l => (l.Garrison!.Slots, l.Defense!.RangeBonus, l.Defense.CoverPermille)));
        // III: wave 5a, fortress; step 4, wave 4.5 (A3-22, P-333): 24/48/72 places for the levy's army (were 6/12/18).
        Assert.Equal([("guard", 24), ("guard", 48), ("guard", 72)], barracks.Levels.Select(l => (l.Garrison!.Profession, l.Garrison.Slots)));
        // 25.10.2026: the archer belongs to the barracks; wave 4.5: the levy's spearman too.
        Assert.All(barracks.Levels, l => Assert.Equal(["guard", "archer", "levy"], l.Garrison!.Professions));
        Assert.All(tower.Levels, l => Assert.Equal(["archer"], l.Garrison!.Professions));
        Assert.Equal(1, catalog.Buildings.Single(b => b.Id == "wall_stairs").Levels[0].Defense!.Raise);
        Assert.Equal(("hall", 1200), (catalog.Buildings.Single(b => b.Id == "orc_hall").Levels[0].Defense!.Kind, catalog.Buildings.Single(b => b.Id == "orc_hall").Levels[0].Defense!.Hp));
        Assert.All(new[] { wall, gate, tower }, b => Assert.Equal("town", Assert.Single(b.Levels[1].Requirements).Value));

        // A level keeps the defense kind of the building; a requirement counts buildings exactly when its kind is building.
        AssertSingleError(LoadWith("buildings/buildings.json", items => Item(items, "wall")["levels"]![1]!["defense"]!["kind"] = "tower"),
            ContentErrorKind.Validation, "buildings/buildings.json", "$.items[13].levels[1].defense");
        AssertSingleError(LoadWith("buildings/buildings.json", items => Item(items, "barracks")["levels"]![0]!["garrison"]!["professions"]![1] = "wood"),
            ContentErrorKind.Reference, "buildings/buildings.json", "$.items[17].levels[0].garrison.professions[1]");
        AssertSingleError(LoadWith("buildings/buildings.json", items => Item(items, "barracks")["levels"]![0]!["garrison"]!["professions"] = new JsonArray()),
            ContentErrorKind.Validation, "buildings/buildings.json", "$.items[17].levels[0].garrison.professions");
        ContentLoadResult needsWalls = LoadWith("buildings/buildings.json", items =>
            Item(items, "town_hall")["levels"]![1]!["requirements"]!.AsArray().Add(new JsonObject { ["kind"] = "building", ["value"] = "wall", ["count"] = 10 }));
        Assert.Equal(new RequirementDef("building", "wall", 10), needsWalls.Catalog!.Buildings.Single(b => b.Id == "town_hall").Levels[1].Requirements[^1]);
        AssertSingleError(LoadWith("buildings/buildings.json", items =>
            Item(items, "town_hall")["levels"]![1]!["requirements"]!.AsArray().Add(new JsonObject { ["kind"] = "building", ["value"] = "wall" })),
            ContentErrorKind.Validation, "buildings/buildings.json", "$.items[6].levels[1].requirements[2].count");
        AssertSingleError(LoadWith("buildings/buildings.json", items =>
            Item(items, "town_hall")["levels"]![1]!["requirements"]!.AsArray().Add(new JsonObject { ["kind"] = "building", ["value"] = "wood", ["count"] = 1 })),
            ContentErrorKind.Reference, "buildings/buildings.json", "$.items[6].levels[1].requirements[2].value");

        // Wave 5a: a fame gate names the hero balance and has a count (step 1, Р4: no shipped center has one any more).
        AssertSingleError(LoadWith("buildings/buildings.json", items =>
            Item(items, "town_hall")["levels"]![1]!["requirements"]!.AsArray().Add(new JsonObject { ["kind"] = "hero_level", ["value"] = "hero" })),
            ContentErrorKind.Validation, "buildings/buildings.json", "$.items[6].levels[1].requirements[2].count");
        AssertSingleError(LoadWith("buildings/buildings.json", items =>
            Item(items, "town_hall")["levels"]![1]!["requirements"]!.AsArray().Add(new JsonObject { ["kind"] = "hero_level", ["value"] = "wood", ["count"] = 4 })),
            ContentErrorKind.Reference, "buildings/buildings.json", "$.items[6].levels[1].requirements[2].value");
    }

    [Fact]
    [Trait("Req", "FR-BUILD-13")]
    public void BuildingReferencesAreChecked()
    {
        ContentLoadResult item = LoadWith("buildings/buildings.json", items =>
            Item(items, "house")["levels"]![0]!["cost"] = JsonNode.Parse("""[ { "item": "mithril", "count": 1 } ]"""));
        AssertSingleError(item, ContentErrorKind.Reference, "buildings/buildings.json", "$.items[1].levels[0].cost[0].item");

        ContentLoadResult era = LoadWith("buildings/buildings.json", items =>
            Item(items, "house")["levels"]![1]!["requirements"] = JsonNode.Parse("""[ { "kind": "era", "value": "empire" } ]"""));
        AssertSingleError(era, ContentErrorKind.Reference, "buildings/buildings.json", "$.items[1].levels[1].requirements[0].value");

        ContentLoadResult eraWrongType = LoadWith("buildings/buildings.json", items =>
            Item(items, "house")["levels"]![1]!["requirements"] = JsonNode.Parse("""[ { "kind": "era", "value": "wood" } ]"""));
        AssertSingleError(eraWrongType, ContentErrorKind.Reference, "buildings/buildings.json", "$.items[1].levels[1].requirements[0].value");

        ContentLoadResult specialist = LoadWith("buildings/buildings.json", items =>
            Item(items, "storage")["levels"]![0]!["requirements"] = JsonNode.Parse("""[ { "kind": "specialist", "value": "wizard" } ]"""));
        AssertSingleError(specialist, ContentErrorKind.Reference, "buildings/buildings.json", "$.items[2].levels[0].requirements[0].value");

        ContentLoadResult ordinary = LoadWith("buildings/buildings.json", items =>
            Item(items, "storage")["levels"]![0]!["requirements"] = JsonNode.Parse("""[ { "kind": "specialist", "value": "builder" } ]"""));
        AssertSingleError(ordinary, ContentErrorKind.Reference, "buildings/buildings.json", "$.items[2].levels[0].requirements[0].value");

        ContentLoadResult valid = LoadWith("buildings/buildings.json", items =>
            Item(items, "storage")["levels"]![0]!["requirements"] = JsonNode.Parse("""[ { "kind": "specialist", "value": "blacksmith" } ]"""));
        Assert.NotNull(valid.Catalog);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-02")]
    [Trait("Req", "FR-BUILD-09")]
    public void AnItemRepeatedInOneCostIsRejected()
    {
        // Paying checks and spends each entry separately: [wood 3, wood 3] passed the check with 3 wood and the tick threw.
        ContentLoadResult repeated = LoadWith("buildings/buildings.json", items =>
            Item(items, "house")["levels"]![1]!["cost"] = JsonNode.Parse("""
                [ { "item": "wood", "count": 3 }, { "item": "stone", "count": 1 }, { "item": "wood", "count": 3 } ]
                """));
        AssertSingleError(repeated, ContentErrorKind.Validation, "buildings/buildings.json", "$.items[1].levels[1].cost[2].item");
        Assert.Contains("'wood'", repeated.Errors[0].Message, StringComparison.Ordinal);

        // The same item in different levels is fine.
        ContentLoadResult levels = LoadWith("buildings/buildings.json", items =>
        {
            Item(items, "house")["levels"]![0]!["cost"] = JsonNode.Parse("""[ { "item": "wood", "count": 3 } ]""");
            Item(items, "house")["levels"]![1]!["cost"] = JsonNode.Parse("""[ { "item": "wood", "count": 3 } ]""");
        });
        Assert.NotNull(levels.Catalog);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-09")]
    public void UpgradesNeverShrinkStorageOrCapacity()
    {
        ContentLoadResult storage = LoadWith("buildings/buildings.json", items => Item(items, "storage")["levels"]![1]!["storage"] = 10);
        AssertSingleError(storage, ContentErrorKind.Validation, "buildings/buildings.json", "$.items[2].levels[1]");

        ContentLoadResult capacity = LoadWith("buildings/buildings.json", items => Item(items, "house")["levels"]![2]!["capacity"] = 1);
        AssertSingleError(capacity, ContentErrorKind.Validation, "buildings/buildings.json", "$.items[1].levels[2]");
    }

    [Fact]
    [Trait("Req", "FR-HERO-01")]
    public void HeroBalanceLoadsWithAgreedStartValues()
    {
        HeroBalanceDef hero = RealCatalog().Hero;

        Assert.True(hero.Provisional);
        Assert.Equal((2, 2), (hero.Attack, hero.Defense));
        Assert.Equal((100, 100), (hero.Health, hero.Stamina));
        Assert.Equal((2, 1500, 2, 1, 2), (hero.StepTicks, hero.SprintPermille, hero.SprintStaminaDrain, hero.StaminaRegen, hero.InteractionRange));
        Assert.Equal(
            [new GatherDef("tree", "wood", 80, 5), new GatherDef("rock", "stone", 120, 5), new GatherDef("berry_bush", "berries", 60, 1)],
            hero.Gathering);
        Assert.Equal(30, hero.BackpackStacks);
        Assert.Equal(HeroBalanceDef.AllSlots, hero.EquipmentSlots);
        Assert.Equal(["head", "body", "hands", "legs", "weapon", "shield", "ring1", "ring2", "amulet"], hero.EquipmentSlots);
        Assert.Empty(hero.StartItems);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void ConstructionBalanceLoadsWithRefundShares()
    {
        ConstructionBalanceDef construction = RealCatalog().Construction;

        Assert.True(construction.Provisional);
        Assert.Equal(750, construction.DemolishRefundPermille);
        Assert.Equal(1000, construction.CancelRefundPermille);

        ContentLoadResult tooMuch = LoadWith("balance/construction.json", items => Item(items, "construction")["demolishRefundPermille"] = 1001);
        AssertSingleError(tooMuch, ContentErrorKind.Validation, "balance/construction.json", "$.items[0].demolishRefundPermille");
    }

    [Fact]
    [Trait("Req", "FR-HERO-01")]
    public void HeroReferencesAndShapeAreChecked()
    {
        ContentLoadResult badStart = LoadWith("balance/hero.json", items =>
            Item(items, "hero")["startItems"] = JsonNode.Parse("""[ { "item": "mithril", "count": 1 } ]"""));
        AssertSingleError(badStart, ContentErrorKind.Reference, "balance/hero.json", "$.items[0].startItems[0].item");

        ContentLoadResult notItem = LoadWith("balance/hero.json", items =>
            Item(items, "hero")["startItems"] = JsonNode.Parse("""[ { "item": "camp", "count": 1 } ]"""));
        AssertSingleError(notItem, ContentErrorKind.Reference, "balance/hero.json", "$.items[0].startItems[0].item");

        ContentLoadResult goodStart = LoadWith("balance/hero.json", items =>
            Item(items, "hero")["startItems"] = JsonNode.Parse("""[ { "item": "wood", "count": 5 } ]"""));
        Assert.Equal([new ItemAmountDef("wood", 5)], goodStart.Catalog!.Hero.StartItems);

        ContentLoadResult badGather = LoadWith("balance/hero.json", items =>
            Item(items, "hero")["gathering"]![0]!["item"] = "mithril");
        AssertSingleError(badGather, ContentErrorKind.Reference, "balance/hero.json", "$.items[0].gathering[0].item");

        ContentLoadResult dupGather = LoadWith("balance/hero.json", items =>
            Item(items, "hero")["gathering"]![1]!["source"] = "tree");
        AssertSingleError(dupGather, ContentErrorKind.Validation, "balance/hero.json", "$.items[0].gathering[1].source");

        ContentLoadResult badSlot = LoadWith("balance/hero.json", items =>
            Item(items, "hero")["equipmentSlots"]![0] = "feet");
        AssertSingleError(badSlot, ContentErrorKind.Validation, "balance/hero.json", "$.items[0].equipmentSlots[0]");

        ContentLoadResult dupSlot = LoadWith("balance/hero.json", items =>
            Item(items, "hero")["equipmentSlots"]![1] = "head");
        AssertSingleError(dupSlot, ContentErrorKind.Validation, "balance/hero.json", "$.items[0].equipmentSlots[1]");

        ContentLoadResult slowSprint = LoadWith("balance/hero.json", items => Item(items, "hero")["sprintPermille"] = 999);
        AssertSingleError(slowSprint, ContentErrorKind.Validation, "balance/hero.json", "$.items[0].sprintPermille");

        ContentLoadResult noStep = LoadWith("balance/hero.json", items => Item(items, "hero")["stepTicks"] = 0);
        AssertSingleError(noStep, ContentErrorKind.Validation, "balance/hero.json", "$.items[0].stepTicks");
    }

    [Fact]
    [Trait("Req", "FR-BUILD-06")]
    public void MoveTicksMustBePositiveAndRotatableIsRequired()
    {
        ContentLoadResult zero = LoadWith("buildings/buildings.json", items =>
            Item(items, "house")["levels"]![0]!["moveTicks"] = 0);
        AssertSingleError(zero, ContentErrorKind.Validation, "buildings/buildings.json", "$.items[1].levels[0].moveTicks");

        ContentLoadResult missing = LoadWith("buildings/buildings.json", items =>
            Item(items, "house").AsObject().Remove("rotatable"));
        Assert.Null(missing.Catalog);
        Assert.Contains(missing.Errors, e => e.Kind == ContentErrorKind.Parse && e.Message.Contains("rotatable", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-13")]
    public void BuildingShapeIsValidated()
    {
        // A building no settlement layout places (the human towns' layouts place houses since M5 slice C3).
        ContentLoadResult noLevels = LoadWith("buildings/buildings.json", items => Item(items, "field")["levels"] = new JsonArray());
        AssertSingleError(noLevels, ContentErrorKind.Validation, "buildings/buildings.json", "$.items[3].levels");

        ContentLoadResult nested = LoadWith("buildings/buildings.json", items =>
        {
            JsonNode level = Item(items, "house")["levels"]![0]!;
            level["buildTicks"] = 0;
            level["cost"] = JsonNode.Parse("""[ { "item": "wood", "count": 0 } ]""");
            level["requirements"] = JsonNode.Parse("""[ { "kind": "tech", "value": "wood" } ]""");
            Item(items, "house")["footprint"]!["width"] = 0;
            Item(items, "house")["placement"] = "water";
        });
        Assert.Null(nested.Catalog);
        Assert.All(nested.Errors, e => Assert.Equal(ContentErrorKind.Validation, e.Kind));
        Assert.Equal(
            [
                "$.items[1].placement", "$.items[1].footprint.width", "$.items[1].levels[0].buildTicks",
                "$.items[1].levels[0].cost[0].count", "$.items[1].levels[0].requirements[0].kind",
            ],
            nested.Errors.Select(e => e.JsonPath));
    }

    [Fact]
    [Trait("Req", "FR-NPC-05")]
    public void ProfessionsSplitIntoOrdinaryAndSpecialist()
    {
        IReadOnlyList<ProfessionDef> professions = RealCatalog().Professions;

        Assert.Equal(
            ["archer", "blacksmith", "builder", "craftsman", "farmer", "guard", "healer", "levy", "lumberjack", "miner", "stonemason"],
            professions.Select(p => p.Id));
        Assert.Equal(["blacksmith", "healer"], professions.Where(p => p.Kind == "specialist").Select(p => p.Id));
        Assert.Equal(9, professions.Count(p => p.Kind == "ordinary")); // the stable's rider cut in step 2, wave 2.2; the levy's spearman in step 4, wave 4.5
        Assert.Equal("shooting", professions.Single(p => p.Id == "archer").Skill); // M4
        Assert.Equal(["train"], professions.Single(p => p.Id == "archer").JobTypes); // soldiers train (24.10.2026)
        Assert.Equal("crafting", professions.Single(p => p.Id == "craftsman").Skill);
        Assert.Equal(["craft"], professions.Single(p => p.Id == "craftsman").JobTypes); // the workshops' job
        Assert.Equal("smithing", professions.Single(p => p.Id == "blacksmith").Skill);
        Assert.Equal("medicine", professions.Single(p => p.Id == "healer").Skill);
        Assert.Contains(LoadWith("professions/professions.json", items => Item(items, "guard")["skill"] = "magic").Errors, e => e.JsonPath == "$.items[5].skill");
        Assert.Contains(LoadWith("professions/professions.json", items => Item(items, "guard")["kind"] = "boss").Errors, e => e.JsonPath == "$.items[5].kind");
    }

    [Fact]
    [Trait("Req", "FR-FAC-04")]
    public void RelationReasonsHaveTheAgreedValues()
    {
        IReadOnlyList<RelationModifierDef> reasons = RealCatalog().RelationModifiers;

        // A9 (ADR 0014 д): penalties fade (20, 60 and 120 days of 9000 ticks), friendship stays; friend_of_evil and debug
        // have their shift computed.
        // Wave 6: subjugating a camp, releasing or ransoming a captive (the orders' reasons went with the orders and the freed
        // captive of a place of power with the captive, step 2 wave 2.4a). Step 3b wave 3б.6 (A2-20): a captive fed or
        // intimidated at the interrogation.
        Assert.Equal(
            ["captive_fed", "captive_intimidated", "captive_ransomed", "captive_released", "debug", "friend_of_evil", "raid_loot", "settlement_destroyed",
                "subjugate_camp", "trade"],
            reasons.OrderBy(r => r.Id, StringComparer.Ordinal).Select(r => r.Id));
        reasons = [.. reasons.OrderBy(r => r.Id, StringComparer.Ordinal)];
        Assert.Equal([3, -5, 3, 8, 0, 0, -50, -80, -20, 1], reasons.Select(r => r.Delta));
        Assert.Equal(["fading", "fading", "fading", "fading", "none", "none", "fading", "fading", "fading", "none"], reasons.Select(r => r.DecayKind));
        Assert.Equal([180_000, 180_000, 180_000, 360_000, 0, 0, 540_000, 1_080_000, 540_000, 0], reasons.Select(r => r.DecayTicks));
    }

    [Fact]
    [Trait("Req", "FR-FAC-04")]
    public void RelationDecayMustMatchItsKind()
    {
        ContentLoadResult none = LoadWith("balance/relations.json", items => Item(items, "trade")["decayTicks"] = 100);
        AssertSingleError(none, ContentErrorKind.Validation, "balance/relations.json", "$.items[2].decayTicks");

        ContentLoadResult fading = LoadWith("balance/relations.json", items => Item(items, "raid_loot")["decayTicks"] = 0);
        AssertSingleError(fading, ContentErrorKind.Validation, "balance/relations.json", "$.items[0].decayTicks");

        ContentLoadResult valid = LoadWith("balance/relations.json", items =>
        {
            Item(items, "raid_loot")["decayKind"] = "expiring";
            Item(items, "raid_loot")["decayTicks"] = 3000;
        });
        Assert.Equal(3000, valid.Catalog!.RelationModifiers.Single(r => r.Id == "raid_loot").DecayTicks);

        Assert.Contains(LoadWith("balance/relations.json", items => Item(items, "trade")["decayKind"] = "forever").Errors, e => e.JsonPath == "$.items[2].decayKind");
        Assert.Contains(LoadWith("balance/relations.json", items => Item(items, "trade")["delta"] = 101).Errors, e => e.JsonPath == "$.items[2].delta");
    }

    /// <summary>
    /// What each era opens (23.10.2026, ADR 0012 "Эпохи: что открывает каждая"): the center chain campfire → town hall
    /// I → II → III opens the eras one by one, each town hall level needs the population of the era it opens, and the
    /// era requirements of the other levels make the table below. A change of the table is a balance decision: update
    /// the ADR with it.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-TECH-03")]
    [Trait("Req", "FR-BUILD-09")]
    public void EachEraIsOpenedByOneCenterLevelAndUnlocksItsBuildings()
    {
        ContentCatalog catalog = RealCatalog();
        BuildingDef campfire = catalog.Buildings.Single(b => b.Id == "campfire");
        BuildingDef townHall = catalog.Buildings.Single(b => b.Id == "town_hall");

        // The center chain: every era is opened by exactly one center level, in era order.
        Assert.Equal("campfire", townHall.Replaces);
        Assert.Null(campfire.Replaces);
        (string Center, int Level, string Era)[] chain =
            [.. catalog.Buildings.Where(b => b.Category == "settlement_center")
                .SelectMany(b => b.Levels.Select((l, i) => (b.Id, i + 1, l.Era!)))
                .OrderBy(c => catalog.Eras.Single(e => e.Id == c.Item3).Order)];
        Assert.Equal([("campfire", 1, "camp"), ("town_hall", 1, "village"), ("town_hall", 2, "town"), ("town_hall", 3, "fortress")], chain);
        Assert.Equal(catalog.Eras.Select(e => e.Id), chain.Select(c => c.Era));
        Assert.Equal(["village", "town", "fortress"], townHall.Levels.Select(l => Assert.Single(l.Requirements, r => r.Kind == "population").Value));

        // Step 1 of the concept rework (owner's decision Р4 of 02.12.2026, A1-12, CUT-05): the town hall needs the population, the
        // materials and the gold only — no level of the chief (the fame gate of wave 5a is gone; fame stays the chief's experience
        // for the talents); every level costs something. The castle (the town hall III) holds a garrison of its own (CON-010).
        Assert.All(catalog.Buildings.Where(b => b.Category == "settlement_center").SelectMany(b => b.Levels),
            l => Assert.DoesNotContain(l.Requirements, r => r.Kind == "hero_level"));
        Assert.All(townHall.Levels, l => Assert.NotEmpty(l.Cost));
        // Step 3a, wave 3а.3 (A1-09, P-222): the town hall II and III ask for the town's prosperity besides the residents, rising.
        Assert.Equal([1, 2, 2], townHall.Levels.Select(l => l.Requirements.Count));
        Assert.Equal([0, 450, 650], townHall.Levels.Select(l => Core.Economy.Prosperity.RequiredBy(l)));
        Assert.Equal([0, 0, 8], townHall.Levels.Select(l => l.Garrison?.Slots ?? 0));
        Assert.All(catalog.Buildings.Where(b => b.Category != "settlement_center").SelectMany(b => b.Levels), l => Assert.Null(l.Era));

        // Boards and blocks are paid only for the town hall II and III, the workshops II and III (25.10.2026: every workshop
        // has an upgrade that makes it faster), the storage III, the barracks II, the forge II and III (slice C2: weapon
        // tiers) and the town's fortifications: stone wall, banded gate, stone tower (slice C4; the orc camp's buildings are
        // left out: M4BuildingsAreDataUntilTheirSlice).
        Assert.Equal(
            ["bakery 2", "bakery 3", "barracks 2", "barracks 3", "chapel 1", "forge 2", "forge 3", "gate 2", "infirmary 2", "market 1", "mill 2", "mill 3", "sawmill 2", "sawmill 3",
                "scout_lodge 1", "siege_workshop 1", "smelter 2", "smelter 3", "stonecutter 2", "stonecutter 3", "storage 3", "tower 2", "town_hall 2", "town_hall 3", "wall 2"],
            catalog.Buildings.Where(b => b.PlayerBuildable).SelectMany(b => b.Levels.Select((l, i) => (b.Id, Level: i + 1, l.Cost)))
                .Where(x => x.Cost.Any(c => c.Item is "lumber" or "stone_block")).Select(x => $"{x.Id} {x.Level}").Order(StringComparer.Ordinal));

        // The era requirements of the other levels (a level without one is open from the camp).
        Dictionary<string, string[]> unlocks = catalog.Eras.ToDictionary(e => e.Id, e => catalog.Buildings
            .Where(b => b.Category != "settlement_center" && b.PlayerBuildable)
            .SelectMany(b => b.Levels.Select((l, i) => (b.Id, Level: i + 1, l.Requirements)))
            .Where(x => x.Requirements.Any(r => r.Kind == "era" && r.Value == e.Id))
            .Select(x => $"{x.Id} {x.Level}").ToArray());
        Assert.Equal(["storage 1"], unlocks["camp"]);
        // Wave 3 (MOT-003): the village opens the mine, the smelter, the forge, the stonecutter, the mill, the bakery, the wheat
        // field and the tavern (step 3a: the market and the well); the town the chapel.
        Assert.Equal(["bakery 1", "bakery 2", "barracks 1", "forge 1", "forge 2", "gate 1", "market 1", "mill 1", "mill 2", "mine 1", "outpost 1", "sawmill 2", "scout_lodge 1",
                "smelter 1", "smelter 2", "stonecutter 1", "stonecutter 2", "storage 2", "tavern 1", "tower 1", "wall 1", "wall_stairs 1", "well 1", "wheat_field 1"],
            unlocks["village"].Order(StringComparer.Ordinal));
        Assert.Equal(["bakery 3", "barracks 2", "chapel 1", "forge 3", "gate 2", "infirmary 1", "mill 3", "sawmill 3", "siege_workshop 1", "smelter 3", "stonecutter 3",
                "storage 3", "tower 2", "wall 2"],
            unlocks["town"].Order(StringComparer.Ordinal));
        // Wave 5a (CON-010): the fortress opens the barracks III (its walls and machines are v1); step 4, wave 4.17: the infirmary II.
        Assert.Equal(["barracks 3", "infirmary 2"], unlocks["fortress"].Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// Wave 3 (MOT-003, К13, К14): each era limits how many of a type stand (the fortress raises them all), the houses' limits are
    /// the plan's 4 / 10 / 24 / 50, the levels II–III of the center and the workshops cost gold;
    /// a limit list of the wrong length or falling with the era is rejected.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-TECH-03")]
    [Trait("Req", "FR-BUILD-09")]
    public void EraLimitsGrowWithTheErasAndUpperLevelsCostGold()
    {
        ContentCatalog catalog = RealCatalog();
        BuildingDef house = catalog.Buildings.Single(b => b.Id == "house");
        Assert.Equal([4, 10, 24, 50], house.EraLimits);
        Assert.Equal([4, 10, 24, 50], catalog.Eras.Select(e => house.LimitIn(e.Order)));
        Assert.Equal(-1, catalog.Buildings.Single(b => b.Id == "campfire").LimitIn(1));
        foreach (BuildingDef limited in catalog.Buildings.Where(b => b.EraLimits is not null))
        {
            Assert.Equal(catalog.Eras.Count, limited.EraLimits!.Count);
            Assert.True(limited.EraLimits[^1] > limited.EraLimits[1] || limited.Category == "luxury" || limited.Id == "scout_lodge",
                $"{limited.Id}: a later era raises the village's limit");
        }

        // The one exception: the plan itself sets the scout lodge to a single lodge from the village on, never raised (06_plan Г3 and
        // 05_progression §3.2 table: eraLimits 0/1/1/1), so it is pinned to exactly those numbers instead of growing.
        Assert.Equal([0, 1, 1, 1], catalog.Buildings.Single(b => b.Id == "scout_lodge").EraLimits);

        string[] goldLevels = [.. catalog.Buildings.Where(b => b.PlayerBuildable).SelectMany(b => b.Levels.Select((l, i) => (b.Id, Level: i + 1, l.Cost)))
            .Where(x => x.Cost.Any(c => c.Item == "gold")).Select(x => $"{x.Id} {x.Level}").Order(StringComparer.Ordinal)];
        Assert.Equal(["bakery 2", "bakery 3", "barracks 2", "barracks 3", "chapel 1", "forge 2", "forge 3", "gate 2", "house 3", "infirmary 1", "infirmary 2", "market 1", "mill 2", "mill 3", "sawmill 2",
            "sawmill 3", "scout_lodge 1", "siege_workshop 1", "smelter 2", "smelter 3", "stonecutter 2", "stonecutter 3", "storage 3", "tavern 1", "tower 2",
            "town_hall 2", "town_hall 3", "well 1"], goldLevels); // step 3a (A1-19, AX28): the market and the well take gold

        const string BuildingsFile = "buildings/buildings.json";
        AssertSingleError(LoadWith(BuildingsFile, items => Item(items, "house")["eraLimits"] = JsonNode.Parse("[ 4, 10, 24 ]")),
            ContentErrorKind.Validation, BuildingsFile, "$.items[1].eraLimits");
        AssertSingleError(LoadWith(BuildingsFile, items => Item(items, "house")["eraLimits"] = JsonNode.Parse("[ 4, 10, 8, 50 ]")),
            ContentErrorKind.Validation, BuildingsFile, "$.items[1].eraLimits[2]");
    }

    [Fact]
    [Trait("Req", "FR-TECH-03")]
    public void CenterErasAndReplacementsAreChecked()
    {
        const string BuildingsFile = "buildings/buildings.json";
        AssertSingleError(LoadWith(BuildingsFile, items => Item(items, "town_hall")["levels"]![1]!.AsObject().Remove("era")),
            ContentErrorKind.Validation, BuildingsFile, "$.items[6].levels[1].era");
        AssertSingleError(LoadWith(BuildingsFile, items => Item(items, "town_hall")["levels"]![2]!["era"] = "village"),
            ContentErrorKind.Validation, BuildingsFile, "$.items[6].levels[2].era");
        AssertSingleError(LoadWith(BuildingsFile, items => Item(items, "town_hall")["levels"]![0]!["era"] = "empire"),
            ContentErrorKind.Reference, BuildingsFile, "$.items[6].levels[0].era");
        AssertSingleError(LoadWith(BuildingsFile, items => Item(items, "house")["levels"]![0]!["era"] = "camp"),
            ContentErrorKind.Validation, BuildingsFile, "$.items[1].levels[0].era");
        AssertSingleError(LoadWith(BuildingsFile, items => Item(items, "house")["replaces"] = "campfire"),
            ContentErrorKind.Validation, BuildingsFile, "$.items[1].replaces");
        AssertSingleError(LoadWith(BuildingsFile, items => Item(items, "town_hall")["replaces"] = "house"),
            ContentErrorKind.Reference, BuildingsFile, "$.items[6].replaces");
        AssertSingleError(LoadWith(BuildingsFile, items => Item(items, "town_hall")["replaces"] = "town_hall"),
            ContentErrorKind.Reference, BuildingsFile, "$.items[6].replaces");
        AssertSingleError(LoadWith(BuildingsFile, items => Item(items, "town_hall")["replaces"] = "castle"),
            ContentErrorKind.Reference, BuildingsFile, "$.items[6].replaces");
        AssertSingleError(LoadWith(BuildingsFile, items => Item(items, "town_hall")["levels"]![0]!["requirements"] = JsonNode.Parse("""[ { "kind": "population", "value": "wood" } ]""")),
            ContentErrorKind.Reference, BuildingsFile, "$.items[6].levels[0].requirements[0].value");
    }

    /// <summary>
    /// Step 3a (A1-18, A1-19): the built roads name real items and eras, each class once, a paved road walks faster than a road; the muster
    /// building and the caravan's stand are buildings.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-MOD-01")]
    public void BuiltRoadsAndTheSquaresBuildingsAreChecked()
    {
        const string Roads = "balance/roads.json";
        AssertSingleError(LoadWith(Roads, items => Item(items, "roads")["built"]![1]!["cost"]![0]!["item"] = "asphalt"),
            ContentErrorKind.Reference, Roads, "$.items[0].built[1].cost[0].item");
        AssertSingleError(LoadWith(Roads, items => Item(items, "roads")["built"]![2]!["era"] = "space_age"),
            ContentErrorKind.Reference, Roads, "$.items[0].built[2].era");
        AssertSingleError(LoadWith(Roads, items => Item(items, "roads")["built"]![2]!["class"] = "road"),
            ContentErrorKind.Validation, Roads, "$.items[0].built[2].class");
        AssertSingleError(LoadWith(Roads, items => Item(items, "roads")["pavedCostPermille"] = 600),
            ContentErrorKind.Validation, Roads, "$.items[0].pavedCostPermille");
        AssertSingleError(LoadWith("balance/campaign.json", items => Item(items, "campaign")["musterBuilding"] = "wood"),
            ContentErrorKind.Reference, "balance/campaign.json", "$.items[0].musterBuilding");
        AssertSingleError(LoadWith("balance/trade.json", items => Item(items, "trading")["standBuilding"] = "agora"),
            ContentErrorKind.Reference, "balance/trade.json", "$.items[0].standBuilding");
    }

    [Fact]
    [Trait("Req", "FR-MOD-01")]
    public void NewSchemasRejectBadData()
    {
        (string schemaName, string json)[] bad =
        [
            ("eras.schema.json", """{ "items": [ { "id": "camp", "order": 1, "minPopulation": 1, "territoryRadius": 48 } ] }"""),
            ("races.schema.json", """{ "items": [ { "id": "elf", "side": "good", "startRelation": 500, "biome": "forest", "startTechnologies": [], "settlementBuildings": [], "army": [] } ] }"""),
            ("buildings.schema.json", """{ "items": [ { "id": "a", "category": "housing", "footprint": { "width": 1, "height": 1 }, "outsideTerritory": false, "placement": "flat", "levels": [] } ] }"""),
            ("professions.schema.json", """{ "items": [ { "id": "a", "kind": "ordinary", "skill": "magic" } ] }"""),
            ("relations.schema.json", """{ "items": [ { "id": "a", "delta": 1, "decayKind": "none" } ] }"""),
        ];
        foreach ((string schemaName, string json) in bad)
        {
            JsonSchema schema = JsonSchema.Build(JsonDocument.Parse(Read("schema/" + schemaName)).RootElement);
            using JsonDocument doc = JsonDocument.Parse(json);
            Assert.False(schema.Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid, json);
        }
    }
}
