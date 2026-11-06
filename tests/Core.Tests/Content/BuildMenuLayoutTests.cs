using System.Text.Json;
using Core.Content;
using Game.Ui;
using Json.Schema;

namespace Core.Tests.Content;

/// <summary>
/// The build menu's layout (iteration 2, В4, docs/iteration2/04_ui_design.md B1): <c>data/ui/build_menu.json</c> has seven tabs,
/// lists every building the player can place on exactly one of them, names only icons the atlas has and texts the strings have;
/// the town hall level that opens an era is read from the town hall's levels; the cards come in the order «можно», «не хватает»,
/// «позже».
/// </summary>
public sealed class BuildMenuLayoutTests
{
    private static string DataPath => Path.Combine(TestPaths.Data, BuildMenuFile.Folder, BuildMenuFile.FileName);

    private static BuildMenuFile Layout { get; } = BuildMenuFile.Parse(File.ReadAllText(DataPath));

    [Fact]
    [Trait("Req", "FR-UI-02")]
    public void TheDataMatchesItsSchema()
    {
        JsonSchema schema = JsonSchema.Build(JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "schema", BuildMenuFile.SchemaFileName))).RootElement);
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(DataPath));

        Assert.True(schema.Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid);
    }

    [Fact]
    [Trait("Req", "FR-UI-02")]
    public void SevenTabsHoldEveryBuildingThePlayerCanPlaceOnce()
    {
        ContentCatalog catalog = ContentCatalog.Load(TestPaths.LoadDataSource()).Catalog!;
        string[] placeable = [.. catalog.Buildings.Where(b => b.PlayerBuildable).Select(b => b.Id)];
        string[] listed = [.. Layout.Tabs.SelectMany(t => t.Buildings)];

        Assert.Equal(7, Layout.Tabs.Count);
        Assert.Equal(placeable.Order(StringComparer.Ordinal), listed.Order(StringComparer.Ordinal));
        Assert.Equal("other", Layout.CenterTab);
        Assert.Equal("other", Layout.TabOf("campfire"));
        Assert.Null(Layout.TabOf("no_such_building"));
    }

    [Fact]
    [Trait("Req", "FR-UI-02")]
    public void EveryTabHasAnIconAndATextAndEveryCardTextExists()
    {
        Dictionary<string, string[]> rows = LocalizationTests.ReadCsv(out _);
        IconsFile icons = IconsFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, IconsFile.Folder, IconsFile.FileName)));

        foreach (BuildTabDef tab in Layout.Tabs)
        {
            Assert.True(IconAtlasLayout.Has(tab.Icon), $"the tab '{tab.Id}' names the icon '{tab.Icon}', the atlas has none");
            Assert.Equal(tab.Icon, IconsFile.Lookup(icons.BuildCategories, tab.Id));
            Assert.Contains("ui.build.tab." + tab.Id, rows.Keys);
        }

        foreach (string key in new[]
        {
            "later", "card.hall_level", "card.population", "card.no_center", "card.center_exists", "card.needs", "card.limit",
            "short.housing", "short.storage", "short.craft", "short.yield", "short.vein", "short.defense", "short.garrison", "short.era",
            "short.luxury", "short.territory",
        })
        {
            Assert.Contains("ui.build." + key, rows.Keys);
        }
    }

    [Theory]
    [InlineData("village", 1)]
    [InlineData("town", 2)]
    [InlineData("fortress", 3)]
    [InlineData("no_such_era", 1)]
    [Trait("Req", "FR-UI-02")]
    public void TheTownHallLevelThatOpensAnEraComesFromTheHallsLevels(string era, int level)
    {
        ContentCatalog catalog = ContentCatalog.Load(TestPaths.LoadDataSource()).Catalog!;

        Assert.Equal(level, BuildMenuRules.HallLevelFor(catalog, era));
    }

    [Fact]
    [Trait("Req", "FR-UI-02")]
    public void CardsComeOpenThenShortThenLockedKeepingTheFileOrderInsideAGroup()
    {
        string[] ids = ["a", "b", "c", "d", "e"];
        var groups = new Dictionary<string, int>
        {
            ["a"] = BuildMenuRules.GroupOf(locked: true, shortOfMaterials: false),
            ["b"] = BuildMenuRules.GroupOf(locked: false, shortOfMaterials: true),
            ["c"] = BuildMenuRules.GroupOf(locked: false, shortOfMaterials: false),
            ["d"] = BuildMenuRules.GroupOf(locked: true, shortOfMaterials: true),
            ["e"] = BuildMenuRules.GroupOf(locked: false, shortOfMaterials: false),
        };

        Assert.Equal(["c", "e", "b", "a", "d"], BuildMenuRules.Arrange(ids, id => groups[id]));
        Assert.Empty(BuildMenuRules.Arrange([], _ => 0));
    }

    [Fact]
    [Trait("Req", "FR-UI-02")]
    public void AFileWithABuildingOnTwoTabsOrAnUnknownCenterTabIsRefused()
    {
        const string Twice = """{"centerTab":"a","tabs":[{"id":"a","icon":"cat_other","buildings":["house"]},{"id":"b","icon":"cat_food","buildings":["house"]}]}""";
        const string NoCenter = """{"centerTab":"z","tabs":[{"id":"a","icon":"cat_other","buildings":["house"]}]}""";
        const string Nobody = """{"centerTab":"a","tabs":[{"id":"a","icon":"cat_other","buildings":[]}]}""";

        Assert.Throws<InvalidDataException>(() => BuildMenuFile.Parse(Twice));
        Assert.Throws<InvalidDataException>(() => BuildMenuFile.Parse(NoCenter));
        Assert.Throws<InvalidDataException>(() => BuildMenuFile.Parse(Nobody));
    }
}
