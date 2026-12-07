using System.Text.Json;
using System.Text.Json.Nodes;
using Core.Content;
using Json.Schema;

namespace Core.Tests.Content;

/// <summary>
/// Workshop data: recipes, their items (lumber, stone blocks) and buildings (sawmill, stonecutter) with the craft work of
/// M3b. Numbers from docs/research/economy-six-chains.md, all provisional.
/// </summary>
public sealed class RecipeContentTests
{
    private const string RecipesPath = "recipes/recipes.json";

    private static string Read(string path) => File.ReadAllText(Path.Combine(TestPaths.Data, path));

    private static ContentCatalog RealCatalog() => ContentCatalog.Load(TestPaths.LoadDataSource()).Catalog!;

    // The real data with one file edited by the caller (every file except the schemas).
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

    private static ContentLoadResult EditLumber(Action<JsonObject> edit) => LoadWith(RecipesPath, items => edit(items[0]!.AsObject()));

    private static void AssertSingleError(ContentLoadResult result, ContentErrorKind kind, string jsonPath, string file = RecipesPath)
    {
        Assert.Null(result.Catalog);
        ContentError error = Assert.Single(result.Errors);
        Assert.Equal(kind, error.Kind);
        Assert.Equal(file, error.File);
        Assert.Equal(jsonPath, error.JsonPath);
    }

    // A recipe moved away from the sawmill also leaves the sawmill's craft work without its recipe.
    private static void AssertMovedAway(ContentLoadResult result, ContentErrorKind kind, string jsonPath)
    {
        Assert.Null(result.Catalog);
        Assert.Equal(
            [(ContentErrorKind.Validation, BuildingsPath, "$.items[4].levels[0].work"), (kind, RecipesPath, jsonPath)],
            result.Errors.Select(e => (e.Kind, e.File, e.JsonPath)).OrderBy(e => e.File, StringComparer.Ordinal));
    }

    private static void AssertChain(ContentCatalog catalog, string id, string building, ItemAmountDef[] inputs, ItemAmountDef output, int seconds)
    {
        RecipeDef recipe = catalog.Recipes.Single(r => r.Id == id);
        Assert.Equal(building, recipe.Building);
        Assert.Equal(inputs, recipe.Inputs);
        Assert.Equal([output], recipe.Outputs);
        Assert.Equal(catalog.Time.TicksPerSecond * seconds, recipe.CycleTicks);
        Assert.Same(recipe, catalog.RecipeOf(building));
    }

    private const string BuildingsPath = "buildings/buildings.json";

    private static JsonObject Building(JsonArray items, string id) => items.Single(i => (string?)i!["id"] == id)!.AsObject();

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void RecipesHaveTheResearchValues()
    {
        ContentCatalog catalog = RealCatalog();

        Assert.Equal(
            ["recipe_bow", "recipe_bread", "recipe_flour", "recipe_ingot", "recipe_lumber", "recipe_stone_block", "recipe_sword"],
            catalog.Recipes.Select(r => r.Id));
        RecipeDef lumber = catalog.Recipes.Single(r => r.Id == "recipe_lumber");
        Assert.Equal("sawmill", lumber.Building);
        Assert.Equal([new ItemAmountDef("wood", 2)], lumber.Inputs);
        Assert.Equal([new ItemAmountDef("lumber", 1)], lumber.Outputs);
        Assert.Equal(600, lumber.CycleTicks); // 60 s at 10 ticks per second
        Assert.Equal("crafting", lumber.Skill);

        RecipeDef block = catalog.Recipes.Single(r => r.Id == "recipe_stone_block");
        Assert.Equal("stonecutter", block.Building);
        Assert.Equal([new ItemAmountDef("stone", 2)], block.Inputs);
        Assert.Equal([new ItemAmountDef("stone_block", 1)], block.Outputs);
        Assert.Equal(900, block.CycleTicks); // 90 s
        Assert.Equal("mining", block.Skill);

        // The M3b chains (economy-six-chains.md; leather and cloth left the MVP on 22.10.2026, P-42): building, inputs,
        // output, cycle in seconds x 10 ticks.
        AssertChain(catalog, "recipe_flour", "mill", [new ItemAmountDef("wheat", 2)], new ItemAmountDef("flour", 1), 45);
        AssertChain(catalog, "recipe_bread", "bakery", [new ItemAmountDef("flour", 1)], new ItemAmountDef("bread", 2), 60);
        // Coal left the game on 24.10.2026 (P-74): the smelter burns wood.
        AssertChain(catalog, "recipe_ingot", "smelter", [new ItemAmountDef("ore", 2), new ItemAmountDef("wood", 1)], new ItemAmountDef("ingot", 1), 120);
        Assert.False(catalog.TryGetId("coal", out _));
        AssertChain(catalog, "recipe_sword", "forge", [new ItemAmountDef("ingot", 2)], new ItemAmountDef("sword", 1), 180);

        // The bow (24.10.2026, P-76): a second recipe of the forge, 3 boards in 150 s; the forge still starts with swords.
        RecipeDef bow = catalog.Recipes.Single(r => r.Id == "recipe_bow");
        RecipeDef sword = catalog.Recipes.Single(r => r.Id == "recipe_sword");
        Assert.Equal(("forge", true, "crafting"), (bow.Building, bow.Alternative, bow.Skill));
        Assert.Equal([new ItemAmountDef("lumber", 3)], bow.Inputs);
        Assert.Equal(new ItemAmountDef("bow", 1), bow.Output);
        Assert.Equal(catalog.Time.TicksPerSecond * 150, bow.CycleTicks);
        Assert.Same(sword, catalog.RecipeOf("forge"));
        Assert.Equal([sword, bow], catalog.RecipesOf("forge"));
        Assert.Equal([lumber], catalog.RecipesOf("sawmill")); // the sawmill has no alternative since the bow moved to the forge
        Assert.All(catalog.Recipes.Where(r => r != bow), r => Assert.False(r.Alternative));
        Assert.Equal("material", catalog.Items.Single(i => i.Id == "bow").Category);

        Assert.All(catalog.Recipes, r => Assert.True(r.Provisional));
        Assert.All(catalog.Recipes, r => Assert.Null(r.Specialist));
        Assert.All(catalog.Recipes, r => Assert.Empty(r.CheckConsistency()));
        Assert.Equal(catalog.Time.TicksPerSecond * 60, lumber.CycleTicks);
        Assert.Equal(catalog.Time.TicksPerSecond * 90, block.CycleTicks);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-03")]
    public void WorkshopItemsAreMaterials()
    {
        ContentCatalog catalog = RealCatalog();

        Assert.True(catalog.TryGet("lumber", out ItemDef lumber));
        Assert.Equal(("material", 100, 1000, 0), (lumber.Category, lumber.StackSize, lumber.Weight, lumber.FoodValue));
        Assert.Equal("item.lumber.name", lumber.EffectiveNameKey);
        Assert.True(catalog.TryGet("stone_block", out ItemDef block));
        Assert.Equal(("material", 50, 2500, 0), (block.Category, block.StackSize, block.Weight, block.FoodValue));
        Assert.Equal("item.stone_block.name", block.EffectiveNameKey);
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-BUILD-01")]
    public void WorkshopBuildingsAreExtractionWithCraftWork()
    {
        ContentCatalog catalog = RealCatalog();

        Assert.True(catalog.TryGet("sawmill", out BuildingDef sawmill));
        Assert.Equal(("extraction", 3, 2, true, false, true), (sawmill.Category, sawmill.Footprint.Width, sawmill.Footprint.Height, sawmill.Rotatable, sawmill.OutsideTerritory, sawmill.Provisional));
        Assert.Equal(3, sawmill.Levels.Count);
        BuildingLevelDef sawmillLevel = sawmill.Levels[0];
        Assert.Equal([new ItemAmountDef("wood", 25), new ItemAmountDef("stone", 5)], sawmillLevel.Cost);
        Assert.Equal((100, 33, 0, 0), (sawmillLevel.BuildTicks, sawmillLevel.MoveTicks, sawmillLevel.Capacity, sawmillLevel.Storage));
        Assert.Empty(sawmillLevel.Requirements);
        // The recipe gives the cycle, the inputs and the output; a new sawmill keeps the boards' stock limit, it has no keep of its
        // own (step 1 of the concept rework, CUT-02: one hold per good; iteration 2 kept 20).
        Assert.Equal(new WorkDef("craft", 1, CraftSpeedPercent: 100), sawmillLevel.Work);
        Assert.True(sawmillLevel.Work!.IsCraft);

        Assert.True(catalog.TryGet("stonecutter", out BuildingDef stonecutter));
        Assert.Equal(("extraction", 2, 2, true, false, true), (stonecutter.Category, stonecutter.Footprint.Width, stonecutter.Footprint.Height, stonecutter.Rotatable, stonecutter.OutsideTerritory, stonecutter.Provisional));
        Assert.Equal(3, stonecutter.Levels.Count);
        BuildingLevelDef stonecutterLevel = stonecutter.Levels[0];
        Assert.Equal([new ItemAmountDef("wood", 20), new ItemAmountDef("stone", 10)], stonecutterLevel.Cost);
        Assert.Equal((100, 33, 0, 0), (stonecutterLevel.BuildTicks, stonecutterLevel.MoveTicks, stonecutterLevel.Capacity, stonecutterLevel.Storage));
        Assert.Equal([new RequirementDef("era", "village")], stonecutterLevel.Requirements); // wave 3 (MOT-003): the village opens it
        Assert.Equal(new WorkDef("craft", 1, CraftSpeedPercent: 100), stonecutterLevel.Work);

        // Level 2 (village era, 23.10.2026): paid in boards; since 25.10.2026 still one worker, but half as fast again.
        BuildingLevelDef stonecutter2 = stonecutter.Levels[1];
        Assert.Equal([new ItemAmountDef("lumber", 30), new ItemAmountDef("stone", 20), new ItemAmountDef("gold", 60)], stonecutter2.Cost); // wave 3 (К13, К14): gold, and half as many boards again
        Assert.Equal([new RequirementDef("era", "village")], stonecutter2.Requirements);
        Assert.Equal(new WorkDef("craft", 1, CraftSpeedPercent: 150), stonecutter2.Work);

        // Every recipe names one of these buildings, and each has exactly one main recipe.
        Assert.All(catalog.Recipes, r => Assert.True(catalog.TryGet(r.Building, out BuildingDef _)));
        Assert.Equal("recipe_lumber", catalog.RecipeOf("sawmill")!.Id);
        Assert.Equal("recipe_stone_block", catalog.RecipeOf("stonecutter")!.Id);
        Assert.Null(catalog.RecipeOf("field"));
        Assert.Equal(new ItemAmountDef("lumber", 1), catalog.RecipeOf("sawmill")!.Output);
    }

    /// <summary>
    /// 25.10.2026 (owner's decision): every workshop has 2 to 3 levels (MVP), exactly one worker at every level, and every
    /// upgrade makes the same recipes faster; the levels above the first need an era and cost more.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-BUILD-09")]
    public void EveryWorkshopHasOneWorkerAndGetsFasterWithEveryLevel()
    {
        ContentCatalog catalog = RealCatalog();
        BuildingDef[] workshops = [.. catalog.Buildings.Where(b => b.Levels[0].Work is { IsCraft: true })];

        Assert.Equal(["bakery", "forge", "mill", "sawmill", "smelter", "stonecutter"], workshops.Select(b => b.Id).Order(StringComparer.Ordinal));
        foreach (BuildingDef workshop in workshops)
        {
            Assert.InRange(workshop.Levels.Count, 2, 3);
            int[] speeds = [.. workshop.Levels.Select(l => l.Work!.CraftSpeedPercent!.Value)];
            Assert.All(workshop.Levels, l => Assert.Equal(1, l.Work!.Slots));
            Assert.Equal(100, speeds[0]);
            for (int level = 1; level < speeds.Length; level++)
            {
                Assert.True(speeds[level] > speeds[level - 1], $"{workshop.Id} level {level + 1} is not faster than level {level}");
                Assert.Contains(workshop.Levels[level].Requirements, r => r.Kind == "era");
                Assert.NotEmpty(workshop.Levels[level].Cost);
            }
        }

        // No other work has a craft speed.
        Assert.All(catalog.Buildings.SelectMany(b => b.Levels).Select(l => l.Work).Where(w => w is { IsCraft: false }), w => Assert.Null(w!.CraftSpeedPercent));
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void TheContentCheckRefusesASecondWorkerASlowerUpgradeAndAMisplacedSpeed()
    {
        const int Sawmill = 4;
        JsonObject WorkOf(JsonArray items, string id, int level = 0) => Building(items, id)["levels"]![level]!["work"]!.AsObject();

        AssertSingleError(LoadWith(BuildingsPath, items => WorkOf(items, "sawmill", 1)["slots"] = 2),
            ContentErrorKind.Validation, $"$.items[{Sawmill}].levels[1].work.slots", BuildingsPath);
        AssertSingleError(LoadWith(BuildingsPath, items => WorkOf(items, "sawmill", 2)["craftSpeedPercent"] = 120),
            ContentErrorKind.Validation, $"$.items[{Sawmill}].levels[2].work.craftSpeedPercent", BuildingsPath);
        AssertSingleError(LoadWith(BuildingsPath, items => WorkOf(items, "sawmill").Remove("craftSpeedPercent")),
            ContentErrorKind.Validation, $"$.items[{Sawmill}].levels[0].work.craftSpeedPercent", BuildingsPath);
        AssertSingleError(LoadWith(BuildingsPath, items => WorkOf(items, "field")["craftSpeedPercent"] = 100),
            ContentErrorKind.Validation, "$.items[3].levels[0].work.craftSpeedPercent", BuildingsPath);

        // The same speed again is allowed (an upgrade that only costs), as is a faster one.
        Assert.Empty(LoadWith(BuildingsPath, items => WorkOf(items, "sawmill", 2)["craftSpeedPercent"] = 150).Errors);
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void CraftWorkTakesItsCycleFromTheRecipeAndOtherWorkGivesItsOwn()
    {
        // Craft work with a cycle of its own, or field work without one, is refused field by field.
        AssertSingleError(LoadWith(BuildingsPath, items => Building(items, "sawmill")["levels"]![0]!["work"]!["cycleTicks"] = 600),
            ContentErrorKind.Validation, "$.items[4].levels[0].work.cycleTicks", BuildingsPath);
        AssertSingleError(LoadWith(BuildingsPath, items =>
            {
                JsonArray levels = Building(items, "stonecutter")["levels"]!.AsArray();
                while (levels.Count > 1)
                {
                    levels.RemoveAt(1); // levels 2 and 3 would also differ in their work
                }

                levels[0]!["work"]!["item"] = "stone_block";
            }),
            ContentErrorKind.Validation, "$.items[5].levels[0].work.item", BuildingsPath);
        AssertSingleError(LoadWith(BuildingsPath, items => Building(items, "field")["levels"]![0]!["work"]!.AsObject().Remove("yield")),
            ContentErrorKind.Validation, "$.items[3].levels[0].work.yield", BuildingsPath);

        // A recipe for a building whose work is not craft, and a second recipe for one workshop.
        AssertMovedAway(EditLumber(r => r["building"] = "field"), ContentErrorKind.Reference, "$.items[0].building");
        ContentLoadResult twice = LoadWith(RecipesPath, items => items[1]!["building"] = "sawmill");
        Assert.Equal(
            [
                (ContentErrorKind.Validation, BuildingsPath, "$.items[4].levels[0].work"), // two recipes
                (ContentErrorKind.Validation, BuildingsPath, "$.items[5].levels[0].work"), // none
            ],
            twice.Errors.Select(e => (e.Kind, e.File, e.JsonPath)));
        Assert.Contains("2 do", twice.Errors[0].Message, StringComparison.Ordinal);

        // A second recipe as an alternative is fine (the bow, P-76); an alternative only, without a main one, is not; an
        // alternative must share the main recipe's specialist.
        Assert.Empty(LoadWith(RecipesPath, items =>
            {
                JsonObject copy = JsonNode.Parse(items[1]!.ToJsonString())!.AsObject();
                copy["id"] = "recipe_block_at_sawmill";
                copy["building"] = "sawmill";
                copy["alternative"] = true;
                items.Add(copy);
            }).Errors);
        ContentLoadResult noMain = LoadWith(RecipesPath, items => items.Single(i => (string?)i!["id"] == "recipe_lumber")!["alternative"] = true);
        Assert.Contains(noMain.Errors, e => (e.File, e.JsonPath) == (BuildingsPath, "$.items[4].levels[0].work") && e.Message.Contains("0 do", StringComparison.Ordinal));
        ContentLoadResult otherSpecialist = LoadWith(RecipesPath, items => items.Single(i => (string?)i!["id"] == "recipe_bow")!["specialist"] = "blacksmith");
        Assert.Contains(otherSpecialist.Errors, e => (e.File, e.JsonPath) == (BuildingsPath, "$.items[9].levels[0].work") && e.Message.Contains("same specialist", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void TheMineAndTheWheatFieldHaveTheirWork()
    {
        ContentCatalog catalog = RealCatalog();

        Assert.True(catalog.TryGet("mine", out BuildingDef mine));
        Assert.Equal(new WorkDef("mine", 2, 600, null, 2), mine.Levels[0].Work); // the vein gives the item
        Assert.True(mine.Levels[0].Work!.IsMine);
        Assert.Null(catalog.RecipeOf("mine"));
        Assert.True(catalog.TryGet("wheat_field", out BuildingDef wheat));
        Assert.Equal(new WorkDef("farm", 2, 900, "wheat", 4), wheat.Levels[0].Work);
        // Step 2 wave 2.3в (CUT-01): a workshop keeps nothing of its own; the old keeps of iteration 2 are the holds of the products.
        foreach (string id in new[] { "smelter", "forge", "mill", "bakery" })
        {
            Assert.Equal(new WorkDef("craft", 1, CraftSpeedPercent: 100), catalog.Buildings.Single(b => b.Id == id).Levels[0].Work);
        }

        foreach ((string limit, int hold) in new[] { ("ingot", 10), ("sword", 5), ("bow", 5), ("flour", 20) })
        {
            Assert.Equal(hold, catalog.Labor.StockLimits[catalog.Labor.LimitIndexOf(limit)].Hold);
        }
        Assert.Equal(["mine"], catalog.Professions.Single(p => p.Id == "miner").JobTypes);
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void MineWorkTakesItsItemFromTheVeinAndAnUpgradeKeepsTheWorksItem()
    {
        const int Mine = 7;
        const int Wheat = 12;
        JsonObject WorkOf(JsonArray items, string id, int level = 0) => Building(items, id)["levels"]![level]!["work"]!.AsObject();

        // Mine work: no item, but a cycle and a yield.
        AssertSingleError(LoadWith(BuildingsPath, items => WorkOf(items, "mine")["item"] = "ore"),
            ContentErrorKind.Validation, $"$.items[{Mine}].levels[0].work.item", BuildingsPath);
        AssertSingleError(LoadWith(BuildingsPath, items => WorkOf(items, "mine").Remove("yield")),
            ContentErrorKind.Validation, $"$.items[{Mine}].levels[0].work.yield", BuildingsPath);
        AssertSingleError(LoadWith(BuildingsPath, items => WorkOf(items, "mine").Remove("cycleTicks")),
            ContentErrorKind.Validation, $"$.items[{Mine}].levels[0].work.cycleTicks", BuildingsPath);

        // The work bonus left with the pasture (22.10.2026, P-42): the member is unknown now.
        ContentLoadResult bonus = LoadWith(BuildingsPath, items => WorkOf(items, "wheat_field")["bonus"] = new JsonObject
        {
            ["item"] = "wood",
            ["yield"] = 1,
            ["everyCycles"] = 3,
        });
        Assert.Null(bonus.Catalog);
        Assert.Equal(ContentErrorKind.Parse, Assert.Single(bonus.Errors).Kind);

        // An upgrade keeps the work's item (the saved loads name the item of the current level).
        ContentLoadResult changed = LoadWith(BuildingsPath, items =>
        {
            JsonArray levels = Building(items, "wheat_field")["levels"]!.AsArray();
            JsonNode second = levels[0]!.DeepClone();
            second["work"]!["item"] = "vegetable";
            levels.Add(second);
        });
        AssertSingleError(changed, ContentErrorKind.Validation, $"$.items[{Wheat}].levels[1].work", BuildingsPath);
        ContentLoadResult kept = LoadWith(BuildingsPath, items =>
        {
            JsonArray levels = Building(items, "wheat_field")["levels"]!.AsArray();
            JsonNode second = levels[0]!.DeepClone();
            second["work"]!["yield"] = 5;
            levels.Add(second);
        });
        Assert.NotNull(kept.Catalog);

        // A worker takes a whole cycle into its load, so a cycle yields no more than a resident carries (carryCapacity 10,
        // 23.10.2026): a field, a mine and a recipe of 10 load; 11 do not.
        int carry = RealCatalog().Economy.CarryCapacity;
        Assert.Empty(LoadWith(BuildingsPath, items => WorkOf(items, "wheat_field")["yield"] = carry).Errors);
        AssertSingleError(LoadWith(BuildingsPath, items => WorkOf(items, "wheat_field")["yield"] = carry + 1),
            ContentErrorKind.Validation, $"$.items[{Wheat}].levels[0].work.yield", BuildingsPath);
        AssertSingleError(LoadWith(BuildingsPath, items => WorkOf(items, "mine")["yield"] = carry + 1),
            ContentErrorKind.Validation, $"$.items[{Mine}].levels[0].work.yield", BuildingsPath);
        Assert.Empty(EditLumber(r => r["outputs"]![0]!["count"] = carry).Errors);
        AssertSingleError(EditLumber(r => r["outputs"]![0]!["count"] = carry + 1), ContentErrorKind.Validation, "$.items[0].outputs[0].count");

        // A mine needs the item of every vein kind.
        ContentLoadResult noOre = LoadWith("items/basic.json", items => items.Remove(items.Single(i => (string?)i!["id"] == "ore")));
        Assert.Contains(noOre.Errors, e => (e.Kind, e.File, e.JsonPath) == (ContentErrorKind.Reference, BuildingsPath, $"$.items[{Mine}].levels[0].work.job"));
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void RecipeReferencesAreChecked()
    {
        AssertMovedAway(EditLumber(r => r["building"] = "house"), ContentErrorKind.Reference, "$.items[0].building");
        AssertMovedAway(EditLumber(r => r["building"] = "wood"), ContentErrorKind.Reference, "$.items[0].building");
        AssertSingleError(EditLumber(r => r["inputs"]![0]!["item"] = "plank"), ContentErrorKind.Reference, "$.items[0].inputs[0].item");
        AssertSingleError(EditLumber(r => r["inputs"]![0]!["item"] = "sawmill"), ContentErrorKind.Reference, "$.items[0].inputs[0].item");
        AssertSingleError(EditLumber(r => r["outputs"]![0]!["item"] = "plank"), ContentErrorKind.Reference, "$.items[0].outputs[0].item");
        AssertSingleError(EditLumber(r => r["outputs"]![0]!["item"] = "recipe_stone_block"), ContentErrorKind.Reference, "$.items[0].outputs[0].item");
        AssertSingleError(EditLumber(r => r["specialist"] = "carpenter"), ContentErrorKind.Reference, "$.items[0].specialist");
        AssertSingleError(EditLumber(r => r["specialist"] = "farmer"), ContentErrorKind.Reference, "$.items[0].specialist");
        AssertSingleError(EditLumber(r => r["specialist"] = "wood"), ContentErrorKind.Reference, "$.items[0].specialist");

        // A specialist profession is accepted (on every recipe of the sawmill).
        ContentLoadResult specialist = LoadWith(RecipesPath, items =>
        {
            foreach (JsonNode? recipe in items.Where(i => (string?)i!["building"] == "sawmill"))
            {
                recipe!["specialist"] = "blacksmith";
            }
        });
        Assert.Empty(specialist.Errors);
        Assert.Equal("blacksmith", specialist.Catalog!.Recipes.Single(r => r.Id == "recipe_lumber").Specialist);
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void RecipeValuesAreChecked()
    {
        AssertSingleError(EditLumber(r => r["cycleTicks"] = 0), ContentErrorKind.Validation, "$.items[0].cycleTicks");
        AssertSingleError(EditLumber(r => r["inputs"]![0]!["count"] = 0), ContentErrorKind.Validation, "$.items[0].inputs[0].count");
        AssertSingleError(EditLumber(r => r["outputs"]![0]!["count"] = 0), ContentErrorKind.Validation, "$.items[0].outputs[0].count");
        AssertSingleError(EditLumber(r => r["skill"] = "carpentry"), ContentErrorKind.Validation, "$.items[0].skill");
        AssertSingleError(EditLumber(r => r["inputs"] = new JsonArray()), ContentErrorKind.Validation, "$.items[0].inputs");
        AssertSingleError(EditLumber(r => r["outputs"] = new JsonArray()), ContentErrorKind.Validation, "$.items[0].outputs");
        AssertSingleError(
            EditLumber(r => r["inputs"] = new JsonArray(Amount("wood", 1), Amount("stone", 1), Amount("wood", 1))),
            ContentErrorKind.Validation, "$.items[0].inputs[2].item");

        // A worker carries one item type, so a recipe makes exactly one (MVP).
        AssertSingleError(
            EditLumber(r => r["outputs"] = new JsonArray(Amount("lumber", 1), Amount("wood", 1))),
            ContentErrorKind.Validation, "$.items[0].outputs");
        Assert.Equal(
            ["$.items[0].outputs", "$.items[0].outputs[1].item"],
            EditLumber(r => r["outputs"] = new JsonArray(Amount("lumber", 1), Amount("lumber", 1))).Errors.Select(e => e.JsonPath));

        // The same item may be an input and the output, and several different inputs are fine.
        ContentLoadResult mixed = EditLumber(r =>
        {
            r["inputs"] = new JsonArray(Amount("wood", 2), Amount("stone", 1));
            r["outputs"] = new JsonArray(Amount("wood", 1));
        });
        Assert.Empty(mixed.Errors);

        Assert.Contains(EditLumber(r => r.Remove("building")).Errors, e => e.Kind == ContentErrorKind.Parse && e.File == RecipesPath);
        Assert.Contains(EditLumber(r => r["bogus"] = 1).Errors, e => e.Kind == ContentErrorKind.Parse && e.File == RecipesPath);
    }

    [Fact]
    [Trait("Req", "FR-MOD-01")]
    public void RecipeIdsShareTheNamespaceWithItems()
    {
        // `lumber` is the item, so a recipe may not reuse it (one id namespace across categories, ADR 0008).
        ContentLoadResult result = EditLumber(r => r["id"] = "lumber");

        AssertSingleError(result, ContentErrorKind.DuplicateId, "$.items[0].id");
        Assert.Contains("items/basic.json", result.Errors[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "FR-MOD-01")]
    public void RecipesAreOptional()
    {
        // Data without recipes loads when no building has craft work (a workshop needs its recipe).
        InMemoryContentSource source = new();
        foreach (ContentFile file in TestPaths.LoadDataSource().GetFiles().Where(f => f.Path != RecipesPath))
        {
            JsonObject root = JsonNode.Parse(file.Text)!.AsObject();
            if (file.Path == BuildingsPath)
            {
                foreach (string workshop in new[] { "sawmill", "stonecutter", "smelter", "forge", "mill", "bakery" })
                {
                    foreach (JsonNode? level in Building(root["items"]!.AsArray(), workshop)["levels"]!.AsArray())
                    {
                        level!.AsObject().Remove("work");
                    }
                }
            }

            source.Add(file.Path, root.ToJsonString());
        }

        ContentLoadResult result = ContentCatalog.Load(source);

        Assert.Empty(result.Errors);
        Assert.Empty(result.Catalog!.Recipes);
        Assert.Equal("recipes.schema.json", ContentCategories.Find(RecipesPath)!.SchemaFileName);
    }

    [Fact]
    [Trait("Req", "FR-MOD-01")]
    public void RecipeSchemaRejectsBadData()
    {
        JsonSchema schema = JsonSchema.Build(JsonDocument.Parse(Read("schema/recipes.schema.json")).RootElement);
        const string Good = """{ "items": [ { "id": "r", "building": "b", "inputs": [ { "item": "a", "count": 1 } ], "outputs": [ { "item": "c", "count": 1 } ], "cycleTicks": 1, "skill": "crafting", "provisional": true } ] }""";
        using (JsonDocument good = JsonDocument.Parse(Good))
        {
            Assert.True(schema.Evaluate(good.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid);
        }

        string[] bad =
        [
            Good.Replace("\"cycleTicks\": 1", "\"cycleTicks\": 0", StringComparison.Ordinal),
            Good.Replace("\"crafting\"", "\"carpentry\"", StringComparison.Ordinal),
            Good.Replace("\"count\": 1 } ], \"outputs\"", "\"count\": 0 } ], \"outputs\"", StringComparison.Ordinal),
            Good.Replace("\"building\": \"b\"", "\"building\": \"Bad Id\"", StringComparison.Ordinal),
            Good.Replace("\"provisional\": true", "\"provisional\": true, \"specialist\": \"Bad\"", StringComparison.Ordinal),
            Good.Replace("\"building\": \"b\", ", string.Empty, StringComparison.Ordinal),
            Good.Replace("\"provisional\": true", "\"provisional\": true, \"extra\": 1", StringComparison.Ordinal),
        ];
        foreach (string json in bad)
        {
            Assert.NotEqual(Good, json);
            using JsonDocument doc = JsonDocument.Parse(json);
            Assert.False(schema.Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid, json);
        }
    }

    private static JsonObject Amount(string item, int count) => new() { ["item"] = item, ["count"] = count };

    /// <summary>
    /// Step 2 wave 2.3в (CUT-01): a workshop has no order of its own, the stock limit "hold N" of its product is its order; so the
    /// data refuses a recipe whose product no limit counts, and every product of the real data has one.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void EveryProductOfARecipeIsInAStockLimit()
    {
        ContentCatalog real = RealCatalog();
        Assert.All(real.Recipes, r => Assert.Contains(real.Labor.StockLimits, l => l.Items.Contains(r.Output.Item)));

        ContentLoadResult result = LoadWith("balance/labor.json", items =>
        {
            JsonArray limits = items[0]!["stockLimits"]!.AsArray();
            limits.Remove(limits.Single(l => (string?)l!["id"] == "sword"));
        });
        // Step 3a, wave 3а.6: the steward's course «война» names the cut limit too, so its file reports it as well.
        Assert.Null(result.Catalog);
        Assert.Equal(2, result.Errors.Count);
        ContentError error = Assert.Single(result.Errors, e => e.File == "balance/labor.json");
        Assert.Equal((ContentErrorKind.Validation, "$.items[0].stockLimits"), (error.Kind, error.JsonPath));
        Assert.Contains("'sword' of recipe 'recipe_sword'", error.Message, StringComparison.Ordinal);
        Assert.Equal(ContentErrorKind.Reference, Assert.Single(result.Errors, e => e.File == "balance/steward.json").Kind);
    }
}
