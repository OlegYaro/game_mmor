using Core.Content;

namespace Core.Tests.Content;

public sealed class ContentCatalogTests
{
    private const string TimeJson = """
        { "items": [ { "id": "time", "ticksPerSecond": 10, "realMinutesPerGameDay": 15, "nightPermille": 333,
          "daysPerWeek": 7, "daysPerSeason": 15, "seasonsPerYear": 4 } ] }
        """;

    // The world generator parameters and fog radii are required too; tests that do not care about them use the real files.
    private static readonly string _worldGenJson = File.ReadAllText(Path.Combine(TestPaths.Data, "worldgen", "world.json"));
    private static readonly string _fogJson = File.ReadAllText(Path.Combine(TestPaths.Data, "balance", "fog.json"));
    private static readonly string _savesJson = File.ReadAllText(Path.Combine(TestPaths.Data, "balance", "saves.json"));
    // The hero data references items; tests with their own item lists use the real hero file without gathering entries.
    private static readonly string _heroJson = NoGathering(File.ReadAllText(Path.Combine(TestPaths.Data, "balance", "hero.json")));
    private static readonly string _constructionJson = File.ReadAllText(Path.Combine(TestPaths.Data, "balance", "construction.json"));

    private static string NoGathering(string json)
    {
        System.Text.Json.Nodes.JsonNode root = System.Text.Json.Nodes.JsonNode.Parse(json)!;
        root["items"]![0]!["gathering"] = new System.Text.Json.Nodes.JsonArray();
        return root.ToJsonString();
    }

    private static InMemoryContentSource WithTime() =>
        new InMemoryContentSource().Add("balance/time.json", TimeJson).Add("balance/fog.json", _fogJson).Add("balance/saves.json", _savesJson).Add("balance/hero.json", _heroJson).Add("balance/construction.json", _constructionJson).Add("worldgen/world.json", _worldGenJson).AddEconomyData();

    private static ContentLoadResult LoadItems(string itemsJson) =>
        ContentCatalog.Load(WithTime().Add("items/x.json", itemsJson));

    [Fact]
    [Trait("Req", "FR-MOD-01")]
    public void RealDataDirectoryLoads()
    {
        ContentLoadResult result = ContentCatalog.Load(TestPaths.LoadDataSource());

        Assert.Empty(result.Errors);
        ContentCatalog catalog = result.Catalog!;
        Assert.Equal(10, catalog.Time.TicksPerSecond);
        Assert.Equal(15, catalog.Time.RealMinutesPerGameDay);
        Assert.Equal(0, catalog.Time.NightPermille); // night off since MVP wave 3 (the mechanism stays, see SimTestData.WithNight)
        Assert.Equal(7, catalog.Time.DaysPerWeek);
        Assert.Equal(7, catalog.Time.DaysPerSeason); // wave 3 (К15): short seasons, so winter comes twice in the first 60 days
        Assert.Equal(4, catalog.Time.SeasonsPerYear);
        Assert.Equal(["spring", "summer", "autumn", "winter"], catalog.Time.Seasons!.Select(z => z.Id));
        Assert.Equal(new SeasonDef("winter", Winter: true, FieldsGrow: false, Forage: false, FirewoodPerResidentPermille: 500, TravelPermille: 700,
            Raids: false, ColdSlowdownPermille: 700), catalog.Time.SeasonAt(3));
        Assert.Equal("wood", catalog.Time.FirewoodItem);
        Assert.Equal(["berries", "bow", "bread", "flour", "gold", "ingot", "lumber", "ore", "stone", "stone_block", "sword", "vegetable", "wheat", "wood"], catalog.Items.Select(i => i.Id));
        Assert.Equal(["recipe_bow", "recipe_bread", "recipe_flour", "recipe_ingot", "recipe_lumber", "recipe_stone_block", "recipe_sword"], catalog.Recipes.Select(r => r.Id));
        Assert.Equal(new FogBalanceDef("fog", HeroDay: 24, VillagerDay: 16, TowerDay: 32), catalog.Fog);
        Assert.Equal(new SaveBalanceDef("saves", ManualSlots: 5, AutosavesKept: 3), catalog.Saves);
    }

    [Fact]
    [Trait("Req", "FR-MOD-01")]
    public void DefIdsAreAssignedBySortedStringId()
    {
        ContentCatalog catalog = ContentCatalog.Load(TestPaths.LoadDataSource()).Catalog!;

        // Sorted ordinal over all ids (balance, items, world, eras, races, professions, relation reasons, buildings, recipes;
        // the loot tables since K1; units, weapons, the combat, faction, raid and siege balances and the camp layouts since M4;
        // the outpost since P-58; the bow and its recipe in, coal out since 24.10.2026; the trade balance "trading" since M5 C2;
        // the human hall, the market, the townsperson and the three human layouts since M5 C3; the travel balance since M5 C5;
        // the orc bonfire, the peon and the orc war camp and stronghold layouts since slice 1d; the labor balance since wave 1b; the campaign balance since wave 2;
        // the tavern and the chapel since wave 3; the wolf and the relation reason "freed_captive" since wave 4; the chief balance, 14
        // pieces of gear and 12 talents since wave 5a; the pacification balances and five relation reasons since wave 6; the assault
        // and battle balances since iteration 2, step 3a-0; the charters balance, three buildings, three engines and the rider since
        // step 4a-0; the rider's profession since wave 4b; the hunter, the armorer and the well out since step 2 wave 2.1; the charters
        // balance, the stable, the rider and his profession out since step 2 wave 2.2; "freed_captive" out since step 2 wave 2.4a; "poach_resident" out since wave 2.4b;
        // the well back in step 3a wave 3a.2, A1-19, sorted between "wall_stairs" and "wheat_field").
        Assert.True(catalog.TryGetId("fog", out DefId fog));
        Assert.True(catalog.TryGetId("loot", out DefId loot));
        Assert.True(catalog.TryGetId("stone", out DefId stone));
        Assert.True(catalog.TryGetId("time", out DefId time));
        Assert.True(catalog.TryGetId("wood", out DefId wood));
        Assert.True(catalog.TryGetId("world", out DefId world));
        // Step 3a, wave 3а.3: "city_requests" (before "fog") and "prosperity" (before "stone") came in; wave 3а.6: "steward" (before "stone");
        // step 3b, wave 3б.6: the relation reasons "captive_fed" and "captive_intimidated" (before "fog"); wave 3б.8: "template_orc_stand" (before "time");
        // step 4, wave 4.5: the levy's profession "levy" (before "stone") and its unit "unit_levy" (before "wood"); wave 4.10: the train's
        // wagon "unit_wagon" (before "wood"); wave 4.12: the platform's "siege_tower" and "siege_trebuchet" (before "stone"); wave 4.14: the chief of
        // the hall "orc_chief" (before "stone"); wave 4.17: the building "infirmary" (before "stone"); wave 4.18: "regiment_titles" (before "stone")
        // and "war_trophies" (before "wood").
        Assert.Equal(new DefId(31), fog);
        Assert.Equal(catalog.Loot, catalog.Get(loot));
        Assert.Equal(new DefId(113), stone);
        Assert.Equal(new DefId(128), time);
        Assert.Equal(new DefId(162), wood);
        Assert.Equal(new DefId(163), world);
        Assert.Equal("wood", catalog.Get(wood).Id);
        Assert.Equal(163, catalog.Count);
        Assert.False(catalog.TryGetId("nope", out _));
        Assert.Throws<KeyNotFoundException>(() => catalog.Get(new DefId(0)));
        Assert.Throws<InvalidCastException>(() => catalog.Get<ItemDef>(time));
    }

    [Fact]
    [Trait("Req", "FR-MOD-01")]
    public void DefIdsDoNotDependOnFileOrderOrContentOfOtherFiles()
    {
        string a = """{ "items": [ { "id": "b_item", "stackSize": 1, "weight": 1 } ] }""";
        string b = """{ "items": [ { "id": "a_item", "stackSize": 1, "weight": 1 } ] }""";
        ContentCatalog first = ContentCatalog.Load(WithTime().Add("items/1.json", a).Add("items/2.json", b)).Catalog!;
        ContentCatalog second = ContentCatalog.Load(WithTime().Add("items/2.json", b).Add("items/1.json", a)).Catalog!;

        Assert.Equal(first.All.Select(d => d.Id), second.All.Select(d => d.Id));
        first.TryGetId("a_item", out DefId id1);
        second.TryGetId("a_item", out DefId id2);
        Assert.Equal(id1, id2);
    }

    [Fact]
    [Trait("Req", "FR-MOD-01")]
    public void TypedLookupByIdWorks()
    {
        ContentCatalog catalog = ContentCatalog.Load(TestPaths.LoadDataSource()).Catalog!;

        Assert.True(catalog.TryGet("wood", out ItemDef wood));
        Assert.Equal("item.wood.name", wood.EffectiveNameKey);
        Assert.False(catalog.TryGet("time", out ItemDef _));
        Assert.False(catalog.TryGet("missing", out ItemDef _));
    }

    [Fact]
    [Trait("Req", "FR-MOD-01")]
    public void UnknownMemberIsRejectedWithFileAndPath()
    {
        ContentLoadResult result = LoadItems("""{ "items": [ { "id": "a", "stackSize": 1, "weight": 1, "bogus": 3 } ] }""");

        Assert.Null(result.Catalog);
        ContentError error = Assert.Single(result.Errors);
        Assert.Equal(ContentErrorKind.Parse, error.Kind);
        Assert.Equal("items/x.json", error.File);
        Assert.Contains("bogus", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "FR-MOD-01")]
    public void MissingRequiredMemberIsRejected()
    {
        ContentLoadResult result = LoadItems("""{ "items": [ { "id": "a", "weight": 1 } ] }""");

        ContentError error = Assert.Single(result.Errors);
        Assert.Equal(ContentErrorKind.Parse, error.Kind);
        Assert.Contains("stackSize", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("Req", "FR-MOD-01")]
    public void MalformedJsonAndWrongTypesAreReportedWithJsonPath()
    {
        ContentLoadResult result = LoadItems("""{ "items": [ { "id": "a", "stackSize": "many", "weight": 1 } ] }""");

        ContentError error = Assert.Single(result.Errors);
        Assert.StartsWith("$.items[0]", error.JsonPath, StringComparison.Ordinal);

        Assert.Single(LoadItems("{ not json").Errors);
        Assert.Single(LoadItems("""{ "items": [ ], }""").Errors); // trailing comma
    }

    [Fact]
    [Trait("Req", "FR-MOD-01")]
    public void ConstraintViolationsAreCollected()
    {
        ContentLoadResult result = LoadItems("""
            { "items": [ { "id": "Bad Id", "stackSize": 0, "weight": 1 }, { "id": "ok:id_1", "stackSize": 5, "weight": 1 } ] }
            """);

        Assert.Equal(2, result.Errors.Count);
        Assert.All(result.Errors, e => Assert.Equal(ContentErrorKind.Validation, e.Kind));
        Assert.Contains(result.Errors, e => e.JsonPath == "$.items[0].id");
        Assert.Contains(result.Errors, e => e.JsonPath == "$.items[0].stackSize");
    }

    [Theory]
    [InlineData("wood", true)]
    [InlineData("mod_a:wood_2", true)]
    [InlineData("Wood", false)]
    [InlineData("2wood", false)]
    [InlineData("a:b:c", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [Trait("Req", "FR-MOD-01")]
    public void IdFormatIsValidated(string? id, bool expected) => Assert.Equal(expected, ContentId.IsValid(id));

    [Fact]
    [Trait("Req", "FR-MOD-01")]
    public void AllErrorsAreCollectedAcrossFiles()
    {
        InMemoryContentSource source = new InMemoryContentSource()
            .Add("items/a.json", """{ "items": [ { "id": "wood", "stackSize": 1, "weight": 1 } ] }""")
            .Add("items/b.json", """{ "items": [ { "id": "wood", "stackSize": 1, "weight": 1 } ] }""")
            .Add("items/c.json", """{ "items": [ { "id": "x", "stackSize": 1 } ] }""")
            .Add("other/d.json", "{}");
        ContentLoadResult result = ContentCatalog.Load(source);

        Assert.Null(result.Catalog);
        Assert.Contains(result.Errors, e => e.Kind == ContentErrorKind.DuplicateId && e.File == "items/b.json");
        Assert.Contains(result.Errors, e => e.Kind == ContentErrorKind.Parse && e.File == "items/c.json");
        Assert.Contains(result.Errors, e => e.Kind == ContentErrorKind.Parse && e.File == "other/d.json");
        Assert.Contains(result.Errors, e => e.Kind == ContentErrorKind.Missing);
    }

    [Fact]
    [Trait("Req", "FR-MOD-01")]
    public void DanglingReferenceIsReportedInSeparatePass()
    {
        ContentLoadResult result = LoadItems("""
            { "items": [ { "id": "wheat", "stackSize": 1, "weight": 1, "spoilsInto": "rot" },
                         { "id": "bread", "stackSize": 1, "weight": 1, "spoilsInto": "time" },
                         { "id": "ok", "stackSize": 1, "weight": 1, "spoilsInto": "wheat" } ] }
            """);

        Assert.Null(result.Catalog);
        Assert.Equal(2, result.Errors.Count);
        Assert.All(result.Errors, e => Assert.Equal(ContentErrorKind.Reference, e.Kind));
        Assert.Contains(result.Errors, e => e.JsonPath == "$.items[0].spoilsInto" && e.Message.Contains("rot", StringComparison.Ordinal));
        Assert.Contains(result.Errors, e => e.JsonPath == "$.items[1].spoilsInto");
    }

    [Fact]
    [Trait("Req", "FR-MOD-01")]
    public void ValidReferenceAndModPrefixLoad()
    {
        ContentLoadResult result = LoadItems("""
            { "items": [ { "id": "grain", "stackSize": 1, "weight": 1, "spoilsInto": "mod:rot" },
                         { "id": "mod:rot", "stackSize": 1, "weight": 1, "nameKey": "custom.rot" } ] }
            """);

        Assert.Empty(result.Errors);
        Assert.Equal("custom.rot", result.Catalog!.Items.Single(i => i.Id == "mod:rot").EffectiveNameKey);
        Assert.Equal("item.mod.rot.name", ContentKeys.ItemName("mod:rot"));
    }

    [Fact]
    [Trait("Req", "FR-MOD-01")]
    public void MissingTimeBalanceIsAnError()
    {
        ContentLoadResult result = ContentCatalog.Load(new InMemoryContentSource().Add("balance/fog.json", _fogJson).Add("balance/saves.json", _savesJson).Add("balance/hero.json", _heroJson).Add("balance/construction.json", _constructionJson).Add("worldgen/world.json", _worldGenJson).AddEconomyData());

        ContentError error = Assert.Single(result.Errors);
        Assert.Equal(ContentErrorKind.Missing, error.Kind);
        Assert.Contains("TimeBalanceDef", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "FR-MOD-01")]
    [Trait("Req", "FR-WORLD-06")]
    public void ExactlyOneFogBalanceIsRequiredAndRadiiAreRangeChecked()
    {
        ContentLoadResult missing = ContentCatalog.Load(new InMemoryContentSource().Add("balance/time.json", TimeJson).Add("balance/saves.json", _savesJson).Add("balance/hero.json", _heroJson).Add("balance/construction.json", _constructionJson).Add("worldgen/world.json", _worldGenJson).AddEconomyData());
        ContentError error = Assert.Single(missing.Errors);
        Assert.Equal(ContentErrorKind.Missing, error.Kind);
        Assert.Contains("FogBalanceDef", error.Message, StringComparison.Ordinal);

        ContentLoadResult twice = ContentCatalog.Load(WithTime().Add("balance/fog.json", _fogJson.Replace("\"fog\"", "\"fog_two\"", StringComparison.Ordinal)));
        Assert.Contains(twice.Errors, e => e.Kind == ContentErrorKind.Validation && e.Message.Contains("FogBalanceDef", StringComparison.Ordinal));

        string zero = _fogJson.Replace("\"villagerDay\": 16", "\"villagerDay\": 0", StringComparison.Ordinal);
        ContentError range = Assert.Single(ContentCatalog.Load(new InMemoryContentSource()
            .Add("balance/time.json", TimeJson).Add("balance/saves.json", _savesJson).Add("balance/hero.json", _heroJson).Add("balance/construction.json", _constructionJson).Add("balance/fog.json", zero).Add("worldgen/world.json", _worldGenJson).AddEconomyData()).Errors);
        Assert.Equal(ContentErrorKind.Validation, range.Kind);
        Assert.Equal("balance/fog.json", range.File);
        Assert.Equal("$.items[0].villagerDay", range.JsonPath);

        // fog.json is parsed as fog radii, every other balance file as time constants.
        ContentError wrongShape = Assert.Single(ContentCatalog.Load(new InMemoryContentSource()
            .Add("balance/time.json", TimeJson).Add("balance/saves.json", _savesJson).Add("balance/hero.json", _heroJson).Add("balance/construction.json", _constructionJson).Add("balance/fog.json", TimeJson).Add("worldgen/world.json", _worldGenJson).AddEconomyData()).Errors,
            e => e.Kind == ContentErrorKind.Parse);
        Assert.Equal("balance/fog.json", wrongShape.File);
    }
}
