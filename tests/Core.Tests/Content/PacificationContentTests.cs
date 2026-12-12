using System.Text.Json.Nodes;
using Core.Content;
using Core.Factions;

namespace Core.Tests.Content;

/// <summary>Wave 6, step 1: the data of subjugation and captives (relations.json, factions.json, captives.json) loads and is checked.</summary>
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

        Assert.Equal((-20, 8, 3), (Delta(catalog, "subjugate_camp"), Delta(catalog, "captive_released"), Delta(catalog, "captive_ransomed")));
        TakeDef take = catalog.Factions.Take; // step 4, wave 4.13 (A3-21, P-341)
        Assert.Equal((4500, "subjugate_camp", true), (take.TakeTicks, take.Reason, take.ReleaseCampAllowed));
        Assert.Equal(catalog.Races.Max(r => r.SettlementLevels.Count), take.IncomeGoldPerDayByLevel.Count);
        Assert.Equal([30, 60, 100], take.IncomeGoldPerDayByLevel);
        Assert.Equal((24, 4, 8), (take.TerritoryTiles, take.RetakeMinDays, take.RetakeMaxDays));
        Assert.Equal(100, catalog.Factions.FriendPerks.MarketDiscountPermille);
        Assert.Equal((300, 3, "captive_released", "captive_ransomed"), (catalog.Captives.TakeShareStartPermille, catalog.Captives.MaxCaptives, catalog.Captives.ReleasedReason, catalog.Captives.RansomedReason));

        // Step 2, wave 2.4a (CUT-14): the neighbours' orders and the ally's help are gone with their data and relation reasons.
        Assert.DoesNotContain(catalog.RelationModifiers, r => r.Id is "order_done" or "order_failed");
    }

    private static int Delta(ContentCatalog catalog, string id) => catalog.RelationModifiers.Single(r => r.Id == id).Delta;

    [Fact]
    [Trait("Req", "FR-FAC-02")]
    public void TheNewEnumValuesAreNamedForTheSave()
    {
        Assert.Equal("subjugated", FactionNames.SettlementStates[(int)SettlementState.Subjugated]);
        Assert.Equal("take", FactionNames.AssaultModes[(int)AssaultMode.Take]); // step 4, wave 4.13: the save's name of «Взять»
        Assert.Equal(Enum.GetValues<SettlementState>().Length, FactionNames.SettlementStates.Count);
        Assert.Equal(Enum.GetValues<AssaultMode>().Length, FactionNames.AssaultModes.Count);
    }

    [Fact]
    [Trait("Req", "FR-FAC-02")]
    public void BadSubjugationAndFriendDataIsRejected()
    {
        const string F = "balance/factions.json";
        AssertSingleError(LoadWith(F, i => i["take"]!["reason"] = "nope"), ContentErrorKind.Reference, F, "$.items[0].take.reason");
        AssertSingleError(LoadWith(F, i => i["take"]!["takeTicks"] = 0), ContentErrorKind.Validation, F, "$.items[0].take.takeTicks");
        AssertSingleError(LoadWith(F, i => i["take"]!["incomeGoldPerDayByLevel"] = new JsonArray(15, 30)), ContentErrorKind.Validation, F, "$.items[0].take.incomeGoldPerDayByLevel");
        AssertSingleError(LoadWith(F, i => i["take"]!["incomeGoldPerDayByLevel"] = new JsonArray(15, 30, 20)), ContentErrorKind.Validation, F, "$.items[0].take.incomeGoldPerDayByLevel[2]");
        AssertSingleError(LoadWith(F, i => i["take"]!["retakeMinDays"] = 9), ContentErrorKind.Validation, F, "$.items[0].take.retakeMinDays");
        AssertSingleError(LoadWith(F, i => i["take"]!["territoryTiles"] = -1), ContentErrorKind.Validation, F, "$.items[0].take.territoryTiles");
        AssertSingleError(LoadWith(F, i => i["friendPerks"]!["marketDiscountPermille"] = 1001), ContentErrorKind.Validation, F, "$.items[0].friendPerks.marketDiscountPermille");

        // Step 5: the friend's discount never lets a good be bought below its sale price.
        AssertSingleError(LoadWith(F, i => i["friendPerks"]!["marketDiscountPermille"] = 1000), ContentErrorKind.Validation, F, "$.items[0].friendPerks.marketDiscountPermille");
        // Step 2 wave 2.4б (CUT-12): with constant prices (no market factors) stone (40/3 per ten, P-270) is the first to break, from a
        // discount of 888 on: 40 × (1000 − 920) × the trader's 0.8 is below 3 × 1000 × his 1.2; a discount of 200 is allowed now.
        AssertSingleError(LoadWith(F, i => i["friendPerks"]!["marketDiscountPermille"] = 920), ContentErrorKind.Validation, F, "$.items[0].friendPerks.marketDiscountPermille");
        Assert.NotNull(LoadWith(F, i => i["friendPerks"]!["marketDiscountPermille"] = 200).Catalog);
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
    public void TheCaptivesBalanceIsRequired()
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in TestPaths.LoadDataSource().GetFiles().Where(f => f.Path != "balance/captives.json"))
        {
            source.Add(file.Path, file.Text);
        }

        ContentLoadResult result = ContentCatalog.Load(source);

        Assert.Null(result.Catalog);
        Assert.Contains(result.Errors, e => e.Kind == ContentErrorKind.Missing);
    }
}
