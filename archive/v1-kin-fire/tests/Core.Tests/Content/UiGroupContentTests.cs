using System.Text.Json;
using System.Text.Json.Nodes;
using Core.Content;
using Json.Schema;

namespace Core.Tests.Content;

/// <summary>
/// The data behind the top bar (FR-UI-01, docs/research/resource-bar.md variant A): every item names its slot
/// (<c>uiGroup</c>), weapons have their own slot instead of hiding in the materials, processed goods are listed but not
/// counted, the thresholds live in <c>data/balance/economy.json</c>, the schemas check both, and every slot has its name.
/// </summary>
public sealed class UiGroupContentTests
{
    private static ContentCatalog RealCatalog() => ContentCatalog.Load(TestPaths.LoadDataSource()).Catalog!;

    // The real data with one file edited by the caller.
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

    [Fact]
    [Trait("Req", "FR-UI-01")]
    public void EveryItemNamesItsSlotAndEverySlotHasItems()
    {
        ContentCatalog catalog = RealCatalog();
        Assert.Equal(14, catalog.Items.Count);
        foreach (ItemDef item in catalog.Items)
        {
            Assert.True(item.UiGroup is not null && ItemUiGroups.All.Contains(item.UiGroup), $"{item.Id} has no top bar group");
        }

        foreach (string group in ItemUiGroups.All)
        {
            Assert.Contains(catalog.Items, i => i.UiGroup == group && (!i.UiDetailOnly || group == ItemUiGroups.Food));
        }

        string GroupOf(string id) => catalog.Items.Single(i => i.Id == id).UiGroup!;
        Assert.Equal(ItemUiGroups.Weapon, GroupOf("sword"));
        Assert.Equal(ItemUiGroups.Weapon, GroupOf("bow"));
        Assert.Equal("material", catalog.Items.Single(i => i.Id == "sword").Category); // the storage filter keeps its categories
        Assert.Equal(ItemUiGroups.Metal, GroupOf("ore"));
        Assert.Equal(ItemUiGroups.Metal, GroupOf("ingot"));
        Assert.Equal(ItemUiGroups.Money, GroupOf("gold"));
        Assert.Equal(ItemUiGroups.Food, GroupOf("flour"));
        Assert.Equal(ItemUiGroups.Wood, GroupOf("lumber"));
        Assert.Equal(ItemUiGroups.Stone, GroupOf("stone_block"));

        // Only processed goods (and the inedible food chain) are listed without being counted.
        Assert.Equal(["flour", "lumber", "stone_block", "wheat"], catalog.Items.Where(i => i.UiDetailOnly).Select(i => i.Id).Order(StringComparer.Ordinal));
        Assert.All(catalog.Items.Where(i => i.UiGroup == ItemUiGroups.Food && !i.UiDetailOnly), i => Assert.True(i.FoodValue > 0, i.Id));
        Assert.Equal(ItemUiGroups.All.Count, ItemUiGroups.IndexOf(null));
        Assert.Equal(ItemUiGroups.All.Count, ItemUiGroups.IndexOf(ItemUiGroups.Other));
        Assert.Equal(0, ItemUiGroups.IndexOf(ItemUiGroups.Food));
    }

    [Fact]
    [Trait("Req", "FR-UI-01")]
    public void TheThresholdsComeFromTheEconomyBalance()
    {
        EconomyBalanceDef economy = RealCatalog().Economy;
        Assert.Equal(3, economy.TrendWindowDays);
        Assert.Equal(3, economy.LowFoodDays); // the 3 days the HUD had in code
        Assert.Equal(3, economy.LowStockDays);

        foreach ((string member, int value) in new[] { ("trendWindowDays", 0), ("trendWindowDays", Core.Economy.EconomyTrend.MaxWindowDays + 1), ("lowFoodDays", -1), ("lowStockDays", 101) })
        {
            ContentLoadResult result = LoadWith("balance/economy.json", items => items[0]![member] = value);
            Assert.Null(result.Catalog);
            ContentError error = Assert.Single(result.Errors);
            Assert.Equal("$.items[0]." + member, error.JsonPath);
        }
    }

    [Fact]
    [Trait("Req", "FR-UI-01")]
    [Trait("Req", "FR-MOD-01")]
    public void AnUnknownGroupIsRejectedByTheLoaderAndTheSchema()
    {
        ContentLoadResult result = LoadWith("items/basic.json", items => items[0]!["uiGroup"] = "spice");
        Assert.Null(result.Catalog);
        Assert.Equal("$.items[0].uiGroup", Assert.Single(result.Errors).JsonPath);

        JsonSchema schema = JsonSchema.FromText(File.ReadAllText(Path.Combine(TestPaths.Data, "schema", "items.schema.json")));
        static bool Valid(JsonSchema schema, string json)
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            return schema.Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid;
        }

        Assert.True(Valid(schema, """{ "items": [ { "id": "sword", "stackSize": 1, "weight": 1, "uiGroup": "weapon", "uiDetailOnly": false } ] }"""));
        Assert.True(Valid(schema, """{ "items": [ { "id": "trinket", "stackSize": 1, "weight": 1 } ] }""")); // a mod item may name none
        Assert.False(Valid(schema, """{ "items": [ { "id": "sword", "stackSize": 1, "weight": 1, "uiGroup": "weapons" } ] }"""));
        Assert.False(Valid(schema, """{ "items": [ { "id": "sword", "stackSize": 1, "weight": 1, "uiDetailOnly": "yes" } ] }"""));
    }

    [Fact]
    [Trait("Req", "FR-UI-01")]
    [Trait("Req", "FR-UI-09")]
    public void EverySlotAndTooltipLineHasItsStrings()
    {
        Dictionary<string, string[]> rows = LocalizationTests.ReadCsv(out _);
        foreach (string group in ItemUiGroups.All.Append("residents").Append(ItemUiGroups.Other))
        {
            Assert.Contains("ui.res.group." + group, rows.Keys);
        }

        foreach (string key in new[]
        {
            "food_days", "thousands", "millions", "tip.title", "tip.food", "tip.food_nobody", "tip.item", "tip.item_backpack", "tip.item_trend",
            "tip.detail_only", "trend.line", "trend.wait", "trend.idle", "trend.empty", "trend.spent", "trend.note", "low_food", "none_food",
            "low", "none", "tax", "people", "click_storage", "click_residents",
        })
        {
            Assert.Contains("ui.res." + key, rows.Keys);
        }

        // The old HUD food/gold/residents lines and the per-item chip are gone with the new bar.
        Assert.DoesNotContain("ui.hud.food", rows.Keys);
        Assert.DoesNotContain("ui.res.chip_tooltip", rows.Keys);

        // A warning says it in words too, not only in colour.
        Assert.StartsWith("!", rows["ui.res.low"][1], StringComparison.Ordinal);
        Assert.StartsWith("!", rows["ui.res.none_food"][2], StringComparison.Ordinal);
    }
}
