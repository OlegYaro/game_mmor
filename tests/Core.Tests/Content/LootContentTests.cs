using System.Text.Json;
using System.Text.Json.Nodes;
using Core.Content;
using Json.Schema;

namespace Core.Tests.Content;

/// <summary>The loot tables of chests and ruins (K1, data/balance/loot.json): required, checked, matching their schema.</summary>
public sealed class LootContentTests
{
    private const string LootPath = "balance/loot.json";

    // The real data with the loot file edited by the caller.
    private static ContentLoadResult LoadWith(Action<JsonObject> edit)
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in TestPaths.LoadDataSource().GetFiles())
        {
            if (file.Path == LootPath)
            {
                JsonObject root = JsonNode.Parse(file.Text)!.AsObject();
                edit(root["items"]![0]!.AsObject());
                source.Add(file.Path, root.ToJsonString());
            }
            else
            {
                source.Add(file.Path, file.Text);
            }
        }

        return ContentCatalog.Load(source);
    }

    private static JsonObject Table(JsonObject loot, int index) => loot["tables"]![index]!.AsObject();

    private static void AssertSingleError(ContentLoadResult result, ContentErrorKind kind, string jsonPath)
    {
        Assert.Null(result.Catalog);
        ContentError error = Assert.Single(result.Errors);
        Assert.Equal((kind, LootPath, jsonPath), (error.Kind, error.File, error.JsonPath));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-07")]
    public void LootIsRequiredOnce()
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in TestPaths.LoadDataSource().GetFiles().Where(f => f.Path != LootPath))
        {
            source.Add(file.Path, file.Text);
        }

        ContentLoadResult missing = ContentCatalog.Load(source);
        Assert.Null(missing.Catalog);
        Assert.Contains(missing.Errors, e => e.Kind == ContentErrorKind.Missing && e.Message.Contains("LootBalanceDef", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-07")]
    public void LootRulesAreChecked()
    {
        AssertSingleError(LoadWith(l => Table(l, 0)["goldMax"] = 10), ContentErrorKind.Validation, "$.items[0].tables[0].goldMax");
        AssertSingleError(LoadWith(l => Table(l, 1)["poi"] = "chest"), ContentErrorKind.Validation, "$.items[0].tables[1].poi");
        AssertSingleError(LoadWith(l => Table(l, 1)["poi"] = "lair"), ContentErrorKind.Validation, "$.items[0].tables[1].poi");
        AssertSingleError(LoadWith(l => l["openRange"] = 17), ContentErrorKind.Validation, "$.items[0].openRange");
        AssertSingleError(LoadWith(l => Table(l, 0)["itemChancePermille"] = 1001), ContentErrorKind.Validation, "$.items[0].tables[0].itemChancePermille");
        AssertSingleError(LoadWith(l => Table(l, 0)["items"] = new JsonArray()), ContentErrorKind.Validation, "$.items[0].tables[0].items");
        AssertSingleError(LoadWith(l => Table(l, 0)["items"]![0]!["max"] = 0), ContentErrorKind.Validation, "$.items[0].tables[0].items[0].max");
        AssertSingleError(LoadWith(l => Table(l, 0)["items"]![1]!["min"] = 5), ContentErrorKind.Validation, "$.items[0].tables[0].items[1].max");
        AssertSingleError(LoadWith(l => Table(l, 0)["items"]![1]!["item"] = "ingot"), ContentErrorKind.Validation, "$.items[0].tables[0].items[1].item");
        AssertSingleError(LoadWith(l => Table(l, 1)["items"]![0]!["item"] = "dragon_egg"), ContentErrorKind.Reference, "$.items[0].tables[1].items[0].item");
        AssertSingleError(LoadWith(l => Table(l, 1)["items"]![0]!["item"] = "storage"), ContentErrorKind.Reference, "$.items[0].tables[1].items[0].item");
        AssertSingleError(LoadWith(l =>
        {
            Table(l, 0)["goldMin"] = 0;
            Table(l, 0)["goldMax"] = 0;
            Table(l, 0)["itemChancePermille"] = 0;
        }), ContentErrorKind.Validation, "$.items[0].tables[0].goldMax");
        AssertSingleError(LoadWith(l => l["tables"] = new JsonArray()), ContentErrorKind.Validation, "$.items[0].tables");

        // No items at all is fine without an item chance; a lone ruins table too.
        Assert.NotNull(LoadWith(l =>
        {
            Table(l, 0)["itemChancePermille"] = 0;
            Table(l, 0)["items"] = new JsonArray();
        }).Catalog);
        Assert.NotNull(LoadWith(l => l["tables"]!.AsArray().RemoveAt(0)).Catalog);
    }

    [Fact]
    [Trait("Req", "FR-MOD-01")]
    public void LootSchemaRejectsIncompleteTablesAndALair()
    {
        JsonSchema schema = JsonSchema.Build(JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "schema", "loot.schema.json"))).RootElement);
        foreach (string json in new[]
        {
            """{ "items": [ { "id": "loot", "openRange": 1 } ] }""",
            """{ "items": [ { "id": "loot", "openRange": 1, "tables": [ { "poi": "lair", "goldMin": 1, "goldMax": 2, "itemChancePermille": 0, "items": [] } ] } ] }""",
            """{ "items": [ { "id": "loot", "openRange": 1, "tables": [ { "poi": "chest", "goldMin": 1, "goldMax": 2, "itemChancePermille": 0, "items": [ { "item": "ingot" } ] } ] } ] }""",
        })
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            Assert.False(schema.Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid, json);
        }
    }

    private static JsonObject Lairs(JsonObject loot) => loot["lairs"]!.AsObject();

    private static JsonObject Kind(JsonObject loot, int index) => Lairs(loot)["kinds"]![index]!.AsObject();

    [Fact]
    [Trait("Req", "FR-WORLD-07")]
    public void ThePlacesOfPowerAreChecked()
    {
        const string L = "$.items[0].lairs.";
        AssertSingleError(LoadWith(l => Lairs(l)["dematerializeTiles"] = 4), ContentErrorKind.Validation, "$.items[0].lairs.dematerializeTiles");
        AssertSingleError(LoadWith(l => Lairs(l)["guards"]![0]!["units"] = new JsonArray()), ContentErrorKind.Validation, L + "guards[0].units");
        Assert.Contains(LoadWith(l => Lairs(l)["guards"]![1]!["id"] = "pack").Errors, e => e.JsonPath == L + "guards[1].id"); // and the kinds lose their squad
        AssertSingleError(LoadWith(l => Lairs(l)["guards"]![0]!["maxPoints"] = 10), ContentErrorKind.Validation, L + "guards[0].maxPoints");
        AssertSingleError(LoadWith(l => Kind(l, 3)["near"] = "tree"), ContentErrorKind.Validation, L + "kinds");
        AssertSingleError(LoadWith(l => Kind(l, 0)["near"] = "none"), ContentErrorKind.Validation, L + "kinds[0].near");
        AssertSingleError(LoadWith(l => Kind(l, 1)["id"] = "old_mine"), ContentErrorKind.Validation, L + "kinds[1].id");
        AssertSingleError(LoadWith(l => Kind(l, 1)["guard"] = "dragons"), ContentErrorKind.Validation, L + "kinds[1].guard");
        AssertSingleError(LoadWith(l => Kind(l, 2)["cache"]!["goldMax"] = 1), ContentErrorKind.Validation, L + "kinds[2].cache.goldMax");
        AssertSingleError(LoadWith(l =>
        {
            Kind(l, 2)["cache"]!["goldMin"] = 0;
            Kind(l, 2)["cache"]!["goldMax"] = 0;
            Kind(l, 2)["cache"]!["items"] = new JsonArray();
        }), ContentErrorKind.Validation, L + "kinds[2].cache");
        AssertSingleError(LoadWith(l => Kind(l, 2)["cache"]!["items"]![0]!["max"] = 1), ContentErrorKind.Validation, L + "kinds[2].cache.items[0].max");
        AssertSingleError(LoadWith(l =>
        {
            Kind(l, 2)["incomeGold"] = 0;
            Kind(l, 2)["arrivalPoints"] = 0;
        }), ContentErrorKind.Validation, L + "kinds[2]");
        AssertSingleError(LoadWith(l => Lairs(l)["captives"] = new JsonArray("healer", "healer")), ContentErrorKind.Validation, L + "captives[1]");
        Assert.Equal([L + "kinds[0].captivePermille", L + "kinds[3].captivePermille"], LoadWith(l => Lairs(l)["captives"] = new JsonArray()).Errors.Select(e => e.JsonPath));
        AssertSingleError(LoadWith(l => Lairs(l)["attacks"]!["warnHours"] = 20), ContentErrorKind.Validation, L + "attacks.warnHours");
        AssertSingleError(LoadWith(l => Lairs(l)["captives"] = new JsonArray("blacksmith", "armorer")), ContentErrorKind.Validation, L + "captives[1]");
        AssertSingleError(LoadWith(l => Lairs(l)["guards"]![0]!["units"]![0]!["unit"] = "unit_villager"), ContentErrorKind.Validation, L + "guards[0].units[0].unit");
        AssertSingleError(LoadWith(l => Lairs(l)["faction"] = "dwarf"), ContentErrorKind.Reference, L + "faction");
        AssertSingleError(LoadWith(l => Kind(l, 0)["cache"]!["items"]![0]!["item"] = "dragon_egg"), ContentErrorKind.Reference, L + "kinds[0].cache.items[0].item");
        AssertSingleError(LoadWith(l => Lairs(l)["captiveReason"] = "trade_war"), ContentErrorKind.Reference, L + "captiveReason");

        // Without the section a lair stays an empty point, as before the wave.
        ContentLoadResult without = LoadWith(l => l.Remove("lairs"));
        Assert.Null(Assert.IsType<ContentCatalog>(without.Catalog).Loot.Lairs);
    }
}
