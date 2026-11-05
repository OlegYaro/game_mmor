using System.Text.Json.Nodes;
using Core.Content;
using Core.Factions;

namespace Core.Tests.Content;

/// <summary>Wave 6, step 1: the data of subjugation, captives and orders (relations.json, factions.json, captives.json, orders.json) loads and is checked.</summary>
public sealed class PacificationContentTests
{
    private static ContentLoadResult LoadWith(string path, Action<JsonObject> edit)
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in TestPaths.LoadDataSource().GetFiles())
        {
            if (file.Path == path)
            {
                JsonObject item = JsonNode.Parse(file.Text)!.AsObject();
                edit(item["items"]![0]!.AsObject());
                source.Add(file.Path, item.ToJsonString());
            }
            else
            {
                source.Add(file.Path, file.Text);
            }
        }

        return ContentCatalog.Load(source);
    }

    private static void AssertSingleError(ContentLoadResult result, ContentErrorKind kind, string file, string jsonPath)
    {
        Assert.Null(result.Catalog);
        ContentError error = Assert.Single(result.Errors);
        Assert.Equal((kind, file, jsonPath), (error.Kind, error.File, error.JsonPath));
    }

    [Fact]
    [Trait("Req", "FR-FAC-02")]
    public void TheRealDataHasTheWave6Numbers()
    {
        ContentCatalog catalog = ContentCatalog.Load(TestPaths.LoadDataSource()).Catalog!;

        Assert.Equal((-20, 8, 3, 10, -3), (Delta(catalog, "subjugate_camp"), Delta(catalog, "captive_released"), Delta(catalog, "captive_ransomed"), Delta(catalog, "order_done"), Delta(catalog, "order_failed")));
        Assert.Equal((4500, "subjugate_camp", true), (catalog.Factions.Subjugation.SubjugateTicks, catalog.Factions.Subjugation.Reason, catalog.Factions.Subjugation.ReleaseCampAllowed));
        Assert.Equal(catalog.Races.Max(r => r.SettlementLevels.Count), catalog.Factions.Subjugation.TributeGoldPerDayByLevel.Count);
        Assert.Equal((100, 250, 4), (catalog.Factions.FriendPerks.MarketDiscountPermille, catalog.Factions.FriendPerks.PoachDiscountPermille, catalog.Factions.AllyHelp.GuardCount));
        Assert.Equal((216000, "human_militia"), (catalog.Factions.AllyHelp.CooldownTicks, catalog.Factions.AllyHelp.Unit));
        Assert.Equal((300, 3, "captive_released", "captive_ransomed"), (catalog.Captives.TakeShareStartPermille, catalog.Captives.MaxCaptives, catalog.Captives.ReleasedReason, catalog.Captives.RansomedReason));
        Assert.Equal((5, 8, 4, 10), (catalog.Orders.IntervalDaysMin, catalog.Orders.IntervalDaysMax, catalog.Orders.DurationDays, catalog.Orders.MinRelation));
        Assert.NotEmpty(catalog.Orders.Goods);
    }

    private static int Delta(ContentCatalog catalog, string id) => catalog.RelationModifiers.Single(r => r.Id == id).Delta;

    [Fact]
    [Trait("Req", "FR-FAC-02")]
    public void TheNewEnumValuesAreNamedForTheSave()
    {
        Assert.Equal("subjugated", FactionNames.SettlementStates[(int)SettlementState.Subjugated]);
        Assert.Equal("subjugate", FactionNames.AssaultModes[(int)AssaultMode.Subjugate]);
        Assert.Equal(Enum.GetValues<SettlementState>().Length, FactionNames.SettlementStates.Count);
        Assert.Equal(Enum.GetValues<AssaultMode>().Length, FactionNames.AssaultModes.Count);
    }

    [Fact]
    [Trait("Req", "FR-FAC-02")]
    public void BadSubjugationAndFriendDataIsRejected()
    {
        const string F = "balance/factions.json";
        AssertSingleError(LoadWith(F, i => i["subjugation"]!["reason"] = "nope"), ContentErrorKind.Reference, F, "$.items[0].subjugation.reason");
        AssertSingleError(LoadWith(F, i => i["subjugation"]!["subjugateTicks"] = 0), ContentErrorKind.Validation, F, "$.items[0].subjugation.subjugateTicks");
        AssertSingleError(LoadWith(F, i => i["subjugation"]!["tributeGoldPerDayByLevel"] = new JsonArray(15, 30)), ContentErrorKind.Validation, F, "$.items[0].subjugation.tributeGoldPerDayByLevel");
        AssertSingleError(LoadWith(F, i => i["subjugation"]!["tributeGoldPerDayByLevel"] = new JsonArray(15, 30, 20)), ContentErrorKind.Validation, F, "$.items[0].subjugation.tributeGoldPerDayByLevel[2]");
        AssertSingleError(LoadWith(F, i => i["friendPerks"]!["marketDiscountPermille"] = 1001), ContentErrorKind.Validation, F, "$.items[0].friendPerks.marketDiscountPermille");
        AssertSingleError(LoadWith(F, i => i["allyHelp"]!["guardCount"] = 0), ContentErrorKind.Validation, F, "$.items[0].allyHelp.guardCount");

        // Step 5: the ally's guards are a known unit that fights; the friend's discount never lets a good be bought below its sale price.
        AssertSingleError(LoadWith(F, i => i["allyHelp"]!["unit"] = "nope"), ContentErrorKind.Reference, F, "$.items[0].allyHelp.unit");
        AssertSingleError(LoadWith(F, i => i["allyHelp"]!["unit"] = "orc_ram"), ContentErrorKind.Validation, F, "$.items[0].allyHelp.unit");
        AssertSingleError(LoadWith(F, i => i["friendPerks"]!["marketDiscountPermille"] = 1000), ContentErrorKind.Validation, F, "$.items[0].friendPerks.marketDiscountPermille");
        AssertSingleError(LoadWith(F, i => i["friendPerks"]!["marketDiscountPermille"] = 200), ContentErrorKind.Validation, F, "$.items[0].friendPerks.marketDiscountPermille");
        Assert.NotNull(LoadWith(F, i => i["friendPerks"]!["poachDiscountPermille"] = 1000).Catalog); // poaching sells nothing back
    }

    [Fact]
    [Trait("Req", "FR-FAC-02")]
    public void BadCaptivesDataIsRejected()
    {
        const string C = "balance/captives.json";
        AssertSingleError(LoadWith(C, i => i["releasedReason"] = "nope"), ContentErrorKind.Reference, C, "$.items[0].releasedReason");
        AssertSingleError(LoadWith(C, i => i["ransomedReason"] = "wood"), ContentErrorKind.Reference, C, "$.items[0].ransomedReason");
        AssertSingleError(LoadWith(C, i => i["takeShareStartPermille"] = 1001), ContentErrorKind.Validation, C, "$.items[0].takeShareStartPermille");
        AssertSingleError(LoadWith(C, i => i["maxCaptives"] = 0), ContentErrorKind.Validation, C, "$.items[0].maxCaptives");
    }

    [Fact]
    [Trait("Req", "FR-FAC-02")]
    public void BadOrdersDataIsRejected()
    {
        const string O = "balance/orders.json";
        AssertSingleError(LoadWith(O, i => i["intervalDaysMax"] = 4), ContentErrorKind.Validation, O, "$.items[0].intervalDaysMax");
        AssertSingleError(LoadWith(O, i => i["doneReason"] = "nope"), ContentErrorKind.Reference, O, "$.items[0].doneReason");
        AssertSingleError(LoadWith(O, i => i["goods"]![0]!["item"] = "no_such_item"), ContentErrorKind.Reference, O, "$.items[0].goods[0].item");
        AssertSingleError(LoadWith(O, i => i["goods"]![0]!["item"] = "gold"), ContentErrorKind.Validation, O, "$.items[0].goods[0].item");
        AssertSingleError(LoadWith(O, i => i["goods"]![0]!["max"] = 1), ContentErrorKind.Validation, O, "$.items[0].goods[0].max");
        AssertSingleError(LoadWith(O, i => i["goods"]![1]!["item"] = "wood"), ContentErrorKind.Validation, O, "$.items[0].goods[1].item");
        AssertSingleError(LoadWith(O, i => i["goods"] = new JsonArray()), ContentErrorKind.Validation, O, "$.items[0].goods");
        AssertSingleError(LoadWith(O, i => i["clearLair"]!["radiusTiles"] = 0), ContentErrorKind.Validation, O, "$.items[0].clearLair.radiusTiles");
    }

    [Theory]
    [InlineData("balance/captives.json")]
    [InlineData("balance/orders.json")]
    [Trait("Req", "FR-FAC-02")]
    public void TheNewBalancesAreRequired(string path)
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in TestPaths.LoadDataSource().GetFiles().Where(f => f.Path != path))
        {
            source.Add(file.Path, file.Text);
        }

        ContentLoadResult result = ContentCatalog.Load(source);

        Assert.Null(result.Catalog);
        Assert.Contains(result.Errors, e => e.Kind == ContentErrorKind.Missing);
    }

    [Fact]
    [Trait("Req", "FR-FAC-02")]
    public void TheNewMilestoneKindsNeedTheirFields()
    {
        Assert.Null(new MilestoneDef("a", MilestoneKinds.RelationAtLeast, 50, "good").Problem());
        Assert.NotNull(new MilestoneDef("a", MilestoneKinds.RelationAtLeast, 50).Problem());
        Assert.NotNull(new MilestoneDef("a", MilestoneKinds.RelationAtLeast, 101, "good").Problem());
        Assert.Null(new MilestoneDef("a", MilestoneKinds.CampSubjugated).Problem());
        Assert.Null(new MilestoneDef("a", MilestoneKinds.CampSubjugated, Side: "evil").Problem());
        Assert.Null(new MilestoneDef("a", MilestoneKinds.CampsAllPacified, Side: "evil").Problem());
        Assert.NotNull(new MilestoneDef("a", MilestoneKinds.CampsAllPacified).Problem());
    }
}
