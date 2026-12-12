using System.Text.Json.Nodes;
using Core.Content;

namespace Core.Tests.Content;

/// <summary>
/// The data of the battle core 3a (iteration 2, step 3a-0, docs/iteration2/06_plan.md §2.4 and appendix A, numbers_map.md): the
/// assault commander (assault.json), the battle theatre (battle.json), the counters table and the melee cap (combat.json), the drop
/// from a wall (siege.json), the withdrawal by power (raids.json) and the races' technologies — required, cross-checked and with the
/// numbers of 03_combat_design §7, §16 and §17.
/// </summary>
public sealed class BattleContentTests
{
    private static ContentLoadResult LoadWith(string path, Action<JsonObject> edit)
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in TestPaths.LoadDataSource().GetFiles())
        {
            if (file.Path == path)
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

    private static ContentLoadResult LoadWithout(string path)
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in TestPaths.LoadDataSource().GetFiles().Where(f => f.Path != path))
        {
            source.Add(file.Path, file.Text);
        }

        return ContentCatalog.Load(source);
    }

    private static ContentLoadResult LoadWithUnit(string id, Action<JsonObject> edit)
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in TestPaths.LoadDataSource().GetFiles())
        {
            if (file.Path == "combat/units.json")
            {
                JsonObject root = JsonNode.Parse(file.Text)!.AsObject();
                edit(root["items"]!.AsArray().Single(i => i!["id"]!.GetValue<string>() == id)!.AsObject());
                source.Add(file.Path, root.ToJsonString());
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

    private static ContentCatalog Real() => ContentCatalog.Load(TestPaths.LoadDataSource()).Catalog!;

    [Theory]
    [InlineData("balance/assault.json", "AssaultBalanceDef")]
    [InlineData("balance/battle.json", "BattleBalanceDef")]
    [Trait("Req", "FR-COMBAT")]
    public void TheAssaultAndBattleBalancesAreRequired(string path, string type)
    {
        ContentLoadResult missing = LoadWithout(path);

        Assert.Null(missing.Catalog);
        Assert.Contains(missing.Errors, e => e.Kind == ContentErrorKind.Missing && e.Message.Contains(type, StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void TheAssaultCommanderHasTheDesignNumbers()
    {
        AssaultBalanceDef assault = Real().Assault;

        // 03_combat_design §7.1 and 06_plan Б4: a look every 25 ticks, a switch only 25 % better and after 100 ticks, up to 3 fronts
        // at an advantage of 1500 ‰, a reserve of 250 ‰, two carriers per ladder, withdrawal at 600 ‰ routed.
        Assert.Equal((25, 250, 100, 250), (assault.EvaluateTicks, assault.SwitchGainPermille, assault.MinHoldTicks, assault.ReviewLossPermille));
        Assert.Equal((3, 6, 1500, 3, 250), (assault.FrontSegmentTiles, assault.FrontDefenderTiles, assault.MultiFrontPowerPermille, assault.MaxFronts, assault.ReservePermille));
        Assert.Equal((2, 2, 2), (assault.CarriersPerLadder, assault.MaxLaddersPerFront, assault.RamEscortTiles));
        Assert.Equal((10, 12, 15, 2), (assault.Risk.DefenderPoints, assault.Risk.TowerPoints, assault.Risk.CauldronPoints, assault.Risk.DistanceWeight));
        Assert.Equal((1, 3, 2), (assault.Capacity.Ladder, assault.Capacity.Breach, assault.Capacity.Gate));
        Assert.Equal(600, assault.Withdraw.RoutedPermille);

        // §7.5: the furious love the gate and the storm, the cunning the ladders and the reserve, the cautious withdraw sooner;
        // the player's own assault is led by the cautious one (§7.4).
        Assert.Equal(["furious", "cunning", "cautious"], assault.Personalities.Select(p => p.Id));
        AssaultTacticWeightsDef furious = assault.PersonalityOf("furious")!.Tactics;
        AssaultTacticWeightsDef cunning = assault.PersonalityOf("cunning")!.Tactics;
        Assert.Equal((1300, 1200), (furious.Gate, furious.Storm));
        Assert.Equal((1300, 1300), (cunning.Escalade, cunning.Reserve));
        Assert.True(assault.PersonalityOf("cautious")!.Tactics.Withdraw > 1000);
        Assert.Equal("cautious", assault.PlayerPersonality);
        Assert.Null(assault.PersonalityOf("berserk"));

        // The old coin of the habit (raids.json habits) maps onto a personality for older saves.
        Assert.Equal("furious", assault.PersonalityOfHabit("direct")!.Id);
        Assert.Equal("cunning", assault.PersonalityOfHabit("weak_wall")!.Id);
        Assert.Null(assault.PersonalityOfHabit("none"));
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void TheBattleTheatreHasTheDesignNumbers()
    {
        BattleBalanceDef battle = Real().Battle;

        // 03_combat_design §17.10: two theatres at most, the deployment an hour (375 ticks) ahead, wounded below 500 ‰, the alarm ends at the result.
        Assert.Equal((2, 375, 500, true), (battle.MaxTheatres, battle.DeployLeadTicks, battle.WoundedHpPermille, battle.ReleaseOnResult));
        Assert.Equal((10, 3), (battle.DeployZoneTiles, battle.RoutCausesShown));
        Assert.True(battle.Provisional);
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void TheSiegeRaidAndCombatSectionsHaveTheDesignNumbers()
    {
        ContentCatalog catalog = Real();

        Assert.Equal(4, catalog.Combat.MaxMeleePerTarget);
        Assert.Equal((300, 3000), (catalog.Combat.MinMultiplierPermille, catalog.Combat.MaxMultiplierPermille)); // the clamp of Б19, [GDD] 0.3–3.0
        Assert.Equal((2, 250, 3000), (catalog.Siege.MaxDropTiles, catalog.Siege.FallDamagePermille, catalog.Siege.DropStepPermille));
        Assert.Equal(600, catalog.Raids.RetreatPowerPermille);
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void TheCountersCarryTheStructureDamageOfEveryUnitUnchanged()
    {
        ContentCatalog catalog = Real();
        CountersDef counters = catalog.Combat.Counters;

        // Step 3a-0 moved units.json structureDamagePermille into the table without a change, so the gates fall as before; step 3a-1
        // removed the field, and these are its numbers of then (docs/iteration2/numbers_map.md).
        var before = new Dictionary<string, int>
        {
            ["unit_villager"] = 350, ["unit_guard"] = 350, ["unit_hero"] = 350, ["orc_warrior"] = 350, ["wolf_rider"] = 350, ["human_militia"] = 350,
            ["unit_archer"] = 350, ["orc_archer"] = 350, ["human_archer"] = 350, ["wolf"] = 0, ["human_townsfolk"] = 0, ["orc_peon"] = 0, ["orc_ram"] = 3000,
            // Wave 4a (step 4a-0): the machines; the bolt and the mantlet harm no building, the stone breaks walls and towers.
            ["siege_mantlet"] = 0, ["siege_ballista"] = 0, ["siege_catapult"] = 3000,
            ["unit_levy"] = 350, // step 4, wave 4.5 (A3-22): the levy's spearman strikes a building like any melee fighter
            ["unit_wagon"] = 0, // step 4, wave 4.10 (A3-19): the train's wagon strikes nothing
            ["siege_trebuchet"] = 3000, ["siege_tower"] = 0, // step 4, wave 4.12 (A3-09): the platform's stone breaks walls, its tower only bridges them
            ["orc_chief"] = 350, // step 4, wave 4.14 (A3-33): the stronghold's chief strikes a building like any melee fighter
        };
        Assert.Equal(before.Keys.Order(StringComparer.Ordinal), catalog.Units.Select(u => u.Id).Order(StringComparer.Ordinal));
        Assert.All(catalog.Units, u => Assert.Equal(before[u.Id], counters.Permille(u.AttackTag, counters.StructureTag)));
        Assert.Equal(350, counters.Permille("melee", "structure")); // a swordsman against a building
        Assert.Equal(3000, counters.Permille("ram", "structure"));
        Assert.Equal(0, counters.Permille("ram", "infantry")); // the ram strikes only buildings
        Assert.Equal(CountersDef.Neutral, counters.Permille("melee", "ranged")); // not listed: no change (balance of 3b)
        Assert.Equal(CountersDef.Neutral, counters.Permille("nobody", "nothing"));

        UnitDef ram = catalog.Units.Single(u => u.Id == "orc_ram");
        Assert.Equal(("ram", "engine"), (ram.AttackTag, ram.TargetTag));
        Assert.All(catalog.Units, u => Assert.Contains(u.AttackTag, counters.AttackTags));
        Assert.All(catalog.Units, u => Assert.Contains(u.TargetTag, counters.TargetTags));
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void TheRacesTechnologiesAreReadByLevel()
    {
        RaceDef orc = Real().Races.Single(r => r.Id == "orc");

        Assert.Equal(["siege_ladders"], orc.TechnologiesAt(-1));
        Assert.Equal(["siege_ladders"], orc.TechnologiesAt(0));
        Assert.True(orc.Knows(2, "siege_ram"));
        Assert.False(orc.Knows(1, "siege_ram"));
        Assert.Equal(orc.TechnologiesAt(orc.SettlementLevels.Count - 1), orc.TechnologiesAt(99));
        Assert.Equal(orc.TechnologiesAt(99).Distinct(StringComparer.Ordinal), orc.TechnologiesAt(99));
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void TheCountersTableIsCheckedOnLoad()
    {
        AssertSingleError(LoadWith("balance/combat.json", c => c["counters"]!["table"]!.AsArray().Add(new JsonObject { ["attack"] = "melee", ["target"] = "structure", ["permille"] = 1 })),
            ContentErrorKind.Validation, "balance/combat.json", "$.items[0].counters.table[31]");
        AssertSingleError(LoadWith("balance/combat.json", c => c["counters"]!["table"]![0]!["attack"] = "bite"),
            ContentErrorKind.Validation, "balance/combat.json", "$.items[0].counters.table[0].attack");
        AssertSingleError(LoadWith("balance/combat.json", c => c["counters"]!["table"]![0]!["target"] = "dragon"),
            ContentErrorKind.Validation, "balance/combat.json", "$.items[0].counters.table[0].target");
        AssertSingleError(LoadWith("balance/combat.json", c => c["counters"]!["structureTag"] = "building"),
            ContentErrorKind.Validation, "balance/combat.json", "$.items[0].counters.structureTag");
        AssertSingleError(LoadWith("balance/combat.json", c => c["counters"]!["attackTags"]!.AsArray().Add("arrow")),
            ContentErrorKind.Validation, "balance/combat.json", "$.items[0].counters.attackTags[7]");
        AssertSingleError(LoadWith("balance/combat.json", c => c["counters"]!["targetTags"]!.AsArray().Add("Bad Tag")),
            ContentErrorKind.Validation, "balance/combat.json", "$.items[0].counters.targetTags[8]");
        AssertSingleError(LoadWith("balance/combat.json", c => c["counters"]!["table"]![0]!["permille"] = 10001),
            ContentErrorKind.Validation, "balance/combat.json", "$.items[0].counters.table[0].permille");
        AssertSingleError(LoadWith("balance/combat.json", c => c["maxMeleePerTarget"] = 0),
            ContentErrorKind.Validation, "balance/combat.json", "$.items[0].maxMeleePerTarget");

        ContentLoadResult noTags = LoadWith("balance/combat.json", c => c["counters"]!["attackTags"] = new JsonArray());
        Assert.Null(noTags.Catalog);
        Assert.Contains(noTags.Errors, e => e.JsonPath == "$.items[0].counters.attackTags");
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void AUnitNeedsTagsOfTheCountersTable()
    {
        AssertSingleError(LoadWithUnit("orc_warrior", u => u["attackTag"] = "bite"), ContentErrorKind.Reference, "combat/units.json", "$.items[4].attackTag");
        AssertSingleError(LoadWithUnit("orc_warrior", u => u["targetTag"] = "dragon"), ContentErrorKind.Reference, "combat/units.json", "$.items[4].targetTag");

        ContentLoadResult untagged = LoadWithUnit("orc_warrior", u => u.Remove("attackTag"));
        Assert.Null(untagged.Catalog);
        Assert.Contains(untagged.Errors, e => e.Kind == ContentErrorKind.Parse && e.File == "combat/units.json");
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void TheAssaultBalanceIsCheckedOnLoad()
    {
        AssertSingleError(LoadWith("balance/assault.json", a => a["playerPersonality"] = "reckless"),
            ContentErrorKind.Validation, "balance/assault.json", "$.items[0].playerPersonality");
        // The renamed personality is listed twice, and the clan's hand of the search (step 3b, A2-15) and the clan that lies at the
        // interrogation (wave 3б.6, A2-20) name the one gone.
        ContentLoadResult twice = LoadWith("balance/assault.json", a => a["personalities"]![1]!["id"] = "furious");
        Assert.Equal(3, twice.Errors.Count);
        Assert.Contains(twice.Errors, e => e.Kind == ContentErrorKind.Reference && e.File == "balance/captives.json" && e.JsonPath == "$.items[0].cunningPersonality");
        Assert.Contains(twice.Errors, e => e.Kind == ContentErrorKind.Validation && e.File == "balance/assault.json" && e.JsonPath == "$.items[0].personalities[1].id");
        Assert.Contains(twice.Errors, e => e.Kind == ContentErrorKind.Reference && e.File == "balance/campaign.json"
            && e.JsonPath == "$.items[0].scouting.search.personalityStrength[1].personality");
        AssertSingleError(LoadWith("balance/assault.json", a => a["personalities"]![1]!["habit"] = "direct"),
            ContentErrorKind.Validation, "balance/assault.json", "$.items[0].personalities[1].habit");
        AssertSingleError(LoadWith("balance/assault.json", a => a["personalities"]![0]!["habit"] = "sneaky"),
            ContentErrorKind.Validation, "balance/assault.json", "$.items[0].personalities[0].habit");
        AssertSingleError(LoadWith("balance/assault.json", a => a["personalities"]![2]!["habit"] = "none"),
            ContentErrorKind.Validation, "balance/assault.json", "$.items[0].personalities[2].habit");
        AssertSingleError(LoadWith("balance/assault.json", a => a["evaluateTicks"] = 0),
            ContentErrorKind.Validation, "balance/assault.json", "$.items[0].evaluateTicks");
        AssertSingleError(LoadWith("balance/assault.json", a => a["risk"]!["riskTicks"] = -1),
            ContentErrorKind.Validation, "balance/assault.json", "$.items[0].risk.riskTicks");
        AssertSingleError(LoadWith("balance/assault.json", a => a["personalities"]![2]!["tactics"]!["withdraw"] = 10001),
            ContentErrorKind.Validation, "balance/assault.json", "$.items[0].personalities[2].tactics.withdraw");

        ContentLoadResult weightless = LoadWith("balance/assault.json", a =>
        {
            foreach (JsonNode? personality in a["personalities"]!.AsArray())
            {
                personality!["weight"] = 0;
            }
        });
        AssertSingleError(weightless, ContentErrorKind.Validation, "balance/assault.json", "$.items[0].personalities");

        ContentLoadResult none = LoadWith("balance/assault.json", a => a["personalities"] = new JsonArray());
        Assert.Null(none.Catalog);
        Assert.Contains(none.Errors, e => e.JsonPath == "$.items[0].personalities");
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void TheBattleSiegeAndRaidNumbersAreRangeChecked()
    {
        AssertSingleError(LoadWith("balance/battle.json", b => b["maxTheatres"] = 0), ContentErrorKind.Validation, "balance/battle.json", "$.items[0].maxTheatres");
        AssertSingleError(LoadWith("balance/battle.json", b => b["woundedHpPermille"] = 1001), ContentErrorKind.Validation, "balance/battle.json", "$.items[0].woundedHpPermille");
        AssertSingleError(LoadWith("balance/siege.json", s => s["maxDropTiles"] = 0), ContentErrorKind.Validation, "balance/siege.json", "$.items[0].maxDropTiles");
        AssertSingleError(LoadWith("balance/siege.json", s => s["dropStepPermille"] = 999), ContentErrorKind.Validation, "balance/siege.json", "$.items[0].dropStepPermille");
        AssertSingleError(LoadWith("balance/raids.json", r => r["retreatPowerPermille"] = -1), ContentErrorKind.Validation, "balance/raids.json", "$.items[0].retreatPowerPermille");
    }
}
