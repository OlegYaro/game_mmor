using System.Text.Json;
using System.Text.Json.Nodes;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Content;
using Game.Advice;
using Json.Schema;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Advice;

/// <summary>
/// The advisor «Что мешает?» (step 2 wave 2.5, STEP2-PLAN row 24, UX-13; the goals panel of wave 1a before it): data/ui/advisor.json
/// against its schema and its parser's checks; the main problem with at most two more; the prologue's problems done once (a later one
/// marks the earlier ones done) and the others back whenever their conditions fail; a problem whose fix is under way yields; the way
/// (the economy's ladder and the plans of war, without the arc's own milestones); the arc of Core; what got done is ticked off; the
/// memory file is cut at the loaded tick; the advisor only reads the simulation.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class AdvisorTests
{
    private static string DataPath => Path.Combine(TestPaths.Data, AdvisorFile.Folder, AdvisorFile.FileName);

    internal static AdvisorFile Data { get; } = AdvisorFile.Parse(File.ReadAllText(DataPath));

    private static readonly AdvisorAlerts _alerts = new(800, 1000, 700, 30);

    private static string Changed(Action<JsonObject> change)
    {
        JsonObject root = JsonNode.Parse(File.ReadAllText(DataPath))!.AsObject();
        change(root);
        return root.ToJsonString();
    }

    private static ProblemDef ProblemOf(string id) => Data.Problems.Single(p => p.Id == id);

    private static ProblemState StateOf(Simulation sim, string id) => Advisor.StateOf(sim, ProblemOf(id));

    /// <summary>A new game of the real content with the trades' automatic want (the other games of this class keep their trades).</summary>
    internal static Simulation RealGame(Core.Content.ContentCatalog? content = null) =>
        Simulation.CreateNewGame(content ?? Core.Tests.Sim.SimTestData.Real, new NewGameOptions(Core.Tests.Heroes.HeroTestWorld.Seed, 64, Difficulty.Normal), null, SharedMap);

    [Fact]
    public void TheDataMatchesItsSchemaParsesAndStaysOutOfTheContent()
    {
        JsonSchema schema = JsonSchema.Build(JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "schema", AdvisorFile.SchemaFileName))).RootElement);
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(DataPath));
        Assert.True(schema.Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid);
        Assert.DoesNotContain(TestPaths.LoadDataSource().GetFiles(), f => f.Path == AdvisorFile.Folder + "/" + AdvisorFile.FileName);
        Assert.False(File.Exists(Path.Combine(TestPaths.Data, AdvisorFile.Folder, "goals.json")));

        // Critic K1: the army before the raid. Concept rework 1b (A1-32): a problem from the size at which the orcs may come before their
        // first day (raids.json firstRaid.belowResidents) in the village, whose era opens the barracks; its fix recruits at the barracks.
        ProblemDef prepare = ProblemOf("prepare_raid");
        Assert.False(prepare.Once);
        Assert.Equal(
            [new AdviceCondition(AdviceConditionKind.Population, Core.Tests.Sim.SimTestData.Real.Raids.FirstRaid.BelowResidents), new AdviceCondition(AdviceConditionKind.Era, 1, "village")],
            prepare.When);
        Assert.Equal(new AdviceFix(FixKind.Soldier, "barracks"), prepare.Fix);

        // The arc's own milestones left the way (the duplicate «лента целей / дорога вех», STEP2-PLAN row 23).
        Assert.DoesNotContain(Data.Steps, s => s.Id is "beat_horde" or "take_stronghold");
    }

    [Fact]
    public void TheParserRefusesATwiceListedIdAMissingFixALateProloguesProblemAMissingIdAndFallingThresholds()
    {
        string twice = Changed(root => root["problems"]!.AsArray().Add(JsonNode.Parse("""{ "id": "become_town", "conditions": [ { "kind": "population", "count": 1 } ], "fix": { "kind": "alarm" } }""")));
        string noFix = Changed(root => root["problems"]![6]!.AsObject().Remove("fix"));
        string fixId = Changed(root => root["problems"]![6]!["fix"] = JsonNode.Parse("""{ "kind": "build" }"""));
        string alarmId = Changed(root => root["problems"]![6]!["fix"] = JsonNode.Parse("""{ "kind": "alarm", "id": "house" }"""));
        string latePrologue = Changed(root => root["problems"]!.AsArray().Last()!["once"] = true);
        string prologueWhen = Changed(root => root["problems"]![0]!["when"] = JsonNode.Parse("""[ { "kind": "population", "count": 1 } ]"""));
        string noId = Changed(root => root["problems"]![0]!["conditions"]![0]!.AsObject().Remove("id"));
        string tradeNoId = Changed(root => root["problems"]!.AsArray().Last()!["conditions"]![0]!.AsObject().Remove("id"));
        string falling = Changed(root => root["alerts"]!["storageRearmPermille"] = 900);
        string level = Changed(root => root["steps"]!.AsArray().Add(JsonNode.Parse("""{ "id": "x", "conditions": [ { "kind": "scouted", "count": 1, "level": 2 } ] }""")));
        string milestone = Changed(root => root["steps"]!.AsArray().Add(JsonNode.Parse("""{ "id": "x", "conditions": [ { "kind": "milestone", "count": 1 } ] }""")));
        string band = Changed(root => root["steps"]!.AsArray().Add(JsonNode.Parse("""{ "id": "x", "conditions": [ { "kind": "army_strength", "count": 4 } ] }""")));

        foreach (string json in new[] { twice, noFix, fixId, alarmId, latePrologue, prologueWhen, noId, tradeNoId, falling, level, band })
        {
            Assert.ThrowsAny<Exception>(() => AdvisorFile.Parse(json));
        }

        // The old goals panel's milestone condition is gone: the arc is Core's.
        Assert.ThrowsAny<JsonException>(() => AdvisorFile.Parse(milestone));
    }

    /// <summary>
    /// The rules of the data: the prologue's five head the problems; every problem has a fix whose ids name the content (an item, a
    /// building, a stock limit); the old warnings keep their order with «враг у границы» right after the militia and the two trades
    /// last; every problem and step has its title, why and what to do; the panel's texts are there.
    /// </summary>
    [Fact]
    public void EveryProblemHasAFixOfTheContentThePrologueHeadsTheListAndEveryKeyHasTexts()
    {
        Core.Content.ContentCatalog content = Core.Tests.Sim.SimTestData.Real;
        Assert.Equal(["gather_wood", "light_fire", "build_house", "build_storage", "plant_field"], Data.Problems.Where(p => p.Once).Select(p => p.Id));
        Assert.Equal(
            ["gather_wood", "light_fire", "build_house", "build_storage", "plant_field", "raid_militia", "enemy_near", "need_food", "need_farmer", "need_fields",
                "need_house", "need_room", "spare_house", "need_harvest", "winter_food", "winter_wood", "prepare_raid", "guard_after_raid", "low_prosperity",
                "house_limit", "abducted", "no_lumberjacks", "no_stonemasons"],
            Data.Problems.Select(p => p.Id));
        foreach (ProblemDef problem in Data.Problems)
        {
            AdviceFix fix = problem.Fix;
            Assert.True(Enum.IsDefined(fix.Kind), problem.Id);
            switch (fix.Kind)
            {
                case FixKind.Gather:
                    Assert.True(content.TryGet(fix.Id!, out Core.Content.ItemDef _), problem.Id);
                    break;
                case FixKind.Build or FixKind.Upgrade or FixKind.Staff or FixKind.Soldier:
                    Assert.True(content.TryGet(fix.Id!, out Core.Content.BuildingDef _), problem.Id);
                    break;
                case FixKind.Hold:
                    Assert.True(content.Labor.LimitIndexOf(fix.Id!) >= 0, problem.Id);
                    break;
                default:
                    Assert.Null(fix.Id);
                    break;
            }
        }

        Dictionary<string, string[]> rows = LocalizationTests.ReadCsv(out _);
        foreach (string id in Data.Problems.Select(p => p.Id).Concat(Data.Steps.Select(s => s.Id)))
        {
            foreach (string part in new[] { "title", "why", "opens" })
            {
                Assert.Contains("goal." + id + "." + part, rows.Keys);
            }
        }

        foreach (string key in new[] { "title", "fix", "fix_none", "gather_hint", "none", "next", "arc", "arc_done", "others", "under_way", "more", "less", "chain", "fold", "unfold" })
        {
            Assert.Contains("ui.advisor." + key, rows.Keys);
        }

        // The goals panel's own keys are gone (the rule lines keep theirs: today, the threat, the arrival).
        Assert.DoesNotContain(rows.Keys, k => k.StartsWith("ui.goals.tag.", StringComparison.Ordinal) || k.StartsWith("ui.goals.count.", StringComparison.Ordinal));
    }

    [Fact]
    public void ANewGameShowsTheFirstProblemTheVillageAndTheFirstMilestoneAndChangesNothing()
    {
        Simulation sim = NewGame();
        ulong hash = sim.ComputeHashes().Combined;
        var advisor = new Advisor(Data);

        advisor.Update(sim);

        Assert.Equal("gather_wood", advisor.Problem?.Def.Id);
        Assert.Equal(new FixAction(FixIntent.Gather, Id: "wood"), AdvisorFixes.Resolve(sim, advisor.Problem!));
        Assert.Equal(["light_fire", "build_house"], advisor.Others.Select(p => p.Def.Id));
        Assert.Equal("become_village", advisor.Next?.Def.Id);
        Assert.Equal(("found_town", "founding", 0, 6), (advisor.Arc?.Milestone.Id, advisor.ArcActId, advisor.ArcReached, advisor.ArcCount));
        Assert.False(advisor.ArcComplete);
        Assert.Equal((0, 10), (advisor.WayDone, advisor.WaySteps.Count()));
        ConditionState residents = advisor.Next!.Conditions[0];
        Assert.Equal((0, 4, false), (residents.Current, residents.Target, residents.Met));
        Assert.Empty(advisor.TakeCompleted());
        Assert.Equal(hash, sim.ComputeHashes().Combined);
    }

    /// <summary>The advisor is a pure read: two looks without a tick show the same and change nothing in the simulation.</summary>
    [Fact]
    public void TwoLooksWithoutATickShowTheSameAndChangeNothing()
    {
        Simulation sim = NewGame();
        Build(sim, "campfire");
        Build(sim, "house");
        Build(sim, "storage");
        Build(sim, "field");
        for (int i = 0; i < 3; i++)
        {
            sim.Enqueue(new SpawnResidentCommand());
        }

        sim.Step();
        ulong hash = sim.ComputeHashes().Combined;
        var advisor = new Advisor(Data);
        advisor.Update(sim);
        (string?, string[], string?, string?) first = (advisor.Problem?.Def.Id, [.. advisor.Others.Select(p => p.Def.Id)], advisor.Next?.Def.Id, advisor.Arc?.Milestone.Id);
        string memory = advisor.ToJson();
        advisor.Update(sim);

        Assert.Equal(first.Item1, advisor.Problem?.Def.Id);
        Assert.Equal(first.Item2, advisor.Others.Select(p => p.Def.Id));
        Assert.Equal((first.Item3, first.Item4), (advisor.Next?.Def.Id, advisor.Arc?.Milestone.Id));
        Assert.Equal(memory, advisor.ToJson());
        Assert.Empty(advisor.TakeCompleted());
        Assert.Equal(hash, sim.ComputeHashes().Combined);
        Assert.NotNull(advisor.Problem); // the three eat and nothing is stored: a problem stands
        Assert.InRange(advisor.Others.Count, 0, Advisor.MaxOthers);
    }

    [Fact]
    public void APrologueProblemDoneIsTickedOffOnceAndALaterOneDoneMarksTheEarlierOnesDone()
    {
        Simulation sim = NewGame();
        var advisor = new Advisor(Data);
        advisor.Update(sim);

        Give(sim, "wood", 5);
        advisor.Update(sim);
        Assert.Equal("light_fire", advisor.Problem?.Def.Id);
        Assert.Equal([new AdviceCompletion("gather_wood", AdviceKind.Problem, false)], advisor.TakeCompleted());
        Assert.Empty(advisor.TakeCompleted());

        // The player builds the fire and a storage before the house: the house is not asked for any more. The three were on the panel
        // (the fire the main problem, the house and the storage under «ещё»): each is ticked off.
        Build(sim, "campfire");
        Build(sim, "storage");
        advisor.Update(sim);
        Assert.True(advisor.IsDone("light_fire") && advisor.IsDone("build_house") && advisor.IsDone("build_storage"));
        Assert.Equal("plant_field", advisor.Problem?.Def.Id);
        Assert.Equal(
            [new AdviceCompletion("light_fire", AdviceKind.Problem, false), new AdviceCompletion("build_house", AdviceKind.Problem, false),
                new AdviceCompletion("build_storage", AdviceKind.Problem, false)],
            advisor.TakeCompleted());

        // Spending the wood does not bring the first problem back.
        Assert.True(advisor.IsDone("gather_wood"));
    }

    [Fact]
    public void AfterThePrologueAProblemComesWhenThePlacesRunOutAndGoesWhenAHouseIsBuiltWithoutABell()
    {
        // A small file of its own: one prologue problem, one other, so the test does not follow every change of the real data.
        var data = new AdvisorFile(
            _alerts,
            [
                new ProblemDef("light_fire", [new AdviceCondition(AdviceConditionKind.Building, 1, "campfire")], new AdviceFix(FixKind.Build, "campfire"), Once: true),
                new ProblemDef("need_house", [new AdviceCondition(AdviceConditionKind.FreePlaces, 1)], new AdviceFix(FixKind.Build, "house")),
            ],
            [new StepDef("far", [new AdviceCondition(AdviceConditionKind.Population, 100)])]);
        Simulation sim = NewGame();
        var advisor = new Advisor(data);
        Build(sim, "campfire");
        advisor.Update(sim);

        Assert.Equal("need_house", advisor.Problem?.Def.Id);
        Assert.Equal(0, advisor.Problem!.Conditions[0].Current);
        Assert.Equal(new FixAction(FixIntent.Place, Id: "house"), AdvisorFixes.Resolve(sim, advisor.Problem));

        // Placed, the house is being built: the fix is under way and the problem waits for it instead of asking again.
        GiveCost(sim, "house", 1);
        (int x, int y) = FindSpot(sim, "house");
        EntityId house = Place(sim, "house", x, y, give: false);
        advisor.Update(sim);
        Assert.Null(advisor.Problem);
        Assert.Equal(["need_house"], advisor.UnderWay.Select(p => p.Def.Id));

        StepUntilActive(sim, house);
        advisor.Update(sim);
        Assert.Null(advisor.Problem);
        Assert.Empty(advisor.UnderWay);
        Assert.Equal([new AdviceCompletion("need_house", AdviceKind.Problem, false)], advisor.TakeCompleted()); // fixed: ticked off
        Assert.False(advisor.IsDone("need_house")); // a problem other than the prologue's is never done for good
    }

    /// <summary>
    /// A problem pushed down by another before it was fixed rings nothing (the goals panel's rule): only the main problem that holds
    /// again is ticked off.
    /// </summary>
    [Fact]
    public void AProblemPushedDownByAnotherRingsNothing()
    {
        var data = new AdvisorFile(
            _alerts,
            [
                new ProblemDef("light_fire", [new AdviceCondition(AdviceConditionKind.Building, 1, "campfire")], new AdviceFix(FixKind.Build, "campfire"), Once: true),
                new ProblemDef("first", [new AdviceCondition(AdviceConditionKind.FreePlaces, 1)], new AdviceFix(FixKind.Build, "house")),
                new ProblemDef("second", [new AdviceCondition(AdviceConditionKind.Building, 1, "field")], new AdviceFix(FixKind.Build, "field")),
            ],
            [new StepDef("far", [new AdviceCondition(AdviceConditionKind.Population, 100)])]);
        Simulation sim = NewGame();
        Build(sim, "campfire");
        Build(sim, "house");
        var advisor = new Advisor(data);
        advisor.Update(sim);
        Assert.Equal("second", advisor.Problem?.Def.Id);

        // Two newcomers fill the house: «first» comes on top, «second» is pushed down; a field built later rings nothing for it.
        sim.Enqueue(new SpawnResidentCommand());
        sim.Enqueue(new SpawnResidentCommand());
        sim.Step();
        advisor.Update(sim);
        Assert.Equal("first", advisor.Problem?.Def.Id);
        Build(sim, "field");
        advisor.Update(sim);
        Assert.Empty(advisor.TakeCompleted());
    }

    [Fact]
    public void AProblemWithAWhenWaitsForItsCondition()
    {
        // need_farmer is asked for only once a field stands; its fix is the field's «+».
        Simulation sim = NewGame();
        var advisor = new Advisor(Data);
        Build(sim, "campfire");
        Build(sim, "storage");
        Build(sim, "house");
        advisor.Update(sim);
        Assert.Equal("plant_field", advisor.Problem?.Def.Id);

        EntityId field = Build(sim, "field");
        advisor.Update(sim);
        Assert.Equal("need_farmer", advisor.Problem?.Def.Id);
        Assert.Equal((0, 1), (advisor.Problem!.Conditions[0].Current, advisor.Problem.Conditions[0].Target));
        Assert.Equal(new FixAction(FixIntent.Select, Target: field), AdvisorFixes.Resolve(sim, advisor.Problem)); // nobody free: the card's picker
    }

    [Fact]
    public void AFieldWithAFarmerAsksForNoWantAnyMore()
    {
        // Step 2 wave 2.3в (CUT-01): the farmers' want is automatic and no order sets it; a field with its farmer is ticked off without any.
        Assert.DoesNotContain(Data.Problems, p => p.Id == "need_farmers");
        Simulation sim = NewGame();
        var advisor = new Advisor(Data);
        Build(sim, "campfire");
        Build(sim, "storage");
        Build(sim, "house");
        EntityId field = Build(sim, "field");
        for (int i = 0; i < 7; i++)
        {
            sim.Enqueue(new SpawnResidentCommand());
        }

        sim.Step();
        FillFood(sim); // wave 3: a hungry settlement hears about food first
        advisor.Update(sim);
        Assert.Equal("need_farmer", advisor.Problem?.Def.Id); // the field's worker first

        // «Исправить» is the field's «+»: a free laborer becomes its farmer.
        FixAction fix = AdvisorFixes.Resolve(sim, advisor.Problem!);
        Assert.Equal(new FixAction(FixIntent.Command, new AssignWorkerCommand(field, 1)), fix);
        sim.Enqueue(fix.Command!);
        sim.Step();
        advisor.Update(sim);
        Assert.NotEqual("need_farmer", advisor.Problem?.Def.Id);
    }

    /// <summary>
    /// Wave 3: the problems measure what the rules ask: firewood and food for the coming winter, a short harvest past the camp, the era's
    /// house limit; the winter's fixes raise the holds of wood and food to what the winter asks.
    /// </summary>
    [Fact]
    public void TheWinterTheHarvestAndTheLimitProblemsMeasureTheRules()
    {
        Simulation sim = NewGame(Core.Tests.Sim.SimTestData.WinterFirst);
        Build(sim, "campfire");
        EntityId storage = Build(sim, "storage");
        Build(sim, "house");
        for (int i = 0; i < 4; i++)
        {
            sim.Enqueue(new SpawnResidentCommand());
        }

        sim.Step();

        // Winter now (the first season of this content): firewood for the rest of it, 4 × 500 ‰ = 2 a day; food likewise.
        ProblemState wood = StateOf(sim, "winter_wood");
        Assert.False(wood.Met);
        Assert.Equal(2L * Core.Economy.Seasons.DaysLeft(sim), wood.Conditions[0].Target);
        int woodStep = sim.Content.Labor.StockLimits[sim.Content.Labor.LimitIndexOf("wood")].Step;
        long woodHold = (wood.Conditions[0].Target + woodStep - 1) / woodStep * woodStep;
        Assert.Equal((int)woodHold, AdvisorFixes.HoldFor(sim, "wood", wood));

        // The data's hold (200) covers the winter already, but nobody chops (the residents are laborers): the fix is the hero's axe.
        Assert.True(AdvisorFixes.HoldCovers(sim, "wood", wood));
        Assert.False(Advisor.IsUnderWay(sim, wood));
        Assert.Equal(new FixAction(FixIntent.Gather, Id: "wood"), AdvisorFixes.Resolve(sim, wood));
        Core.Tests.Jobs.JobTestWorld.Fill(sim, storage, "wood", (int)wood.Conditions[0].Target + 10);
        sim.Step();
        Assert.True(StateOf(sim, "winter_wood").Met);
        ProblemState food = StateOf(sim, "winter_food");
        Assert.Equal(16L * Core.Economy.Seasons.DaysLeft(sim), food.Conditions[0].Target);
        long need = Core.Economy.FoodSupply.DailyNeed(sim);
        Assert.Equal((int)((food.Conditions[0].Target + need - 1) / need), AdvisorFixes.HoldFor(sim, "food", food)); // days, step 1
        Core.Tests.Jobs.JobTestWorld.Fill(sim, storage, "bread", (int)(food.Conditions[0].Target / 2) + 1);
        Assert.True(StateOf(sim, "winter_food").Met);

        // Step 2, wave 2.3a: the harvest is advice for a season with harvest only.
        Assert.False(Core.Economy.Seasons.FieldsGrow(sim));
        Assert.True(StateOf(sim, "need_harvest").Met);

        // The camp allows four houses: at the fourth the limit problem shows, and its fix upgrades the lowest house.
        Assert.True(StateOf(sim, "house_limit").Met);
        for (int i = 0; i < 3; i++)
        {
            GiveCost(sim, "house", 1);
            (int x, int y) = FindSpot(sim, "house", minDistance: 3);
            Place(sim, "house", x, y, give: false);
        }

        ProblemState limit = StateOf(sim, "house_limit");
        Assert.Equal((false, 4L, 4L), (limit.Met, limit.Conditions[0].Current, limit.Conditions[0].Target));
        Assert.True(AdvisorFixes.AtLimit(sim, "house"));
        GiveCost(sim, "house", 2);
        FixAction up = AdvisorFixes.Resolve(sim, limit);
        Assert.True(up is { Intent: FixIntent.Command, Command: UpgradeBuildingCommand }, up.ToString());
        sim.Enqueue(up.Command!);
        sim.Step();
        Assert.True(Advisor.IsUnderWay(sim, StateOf(sim, "house_limit"))); // the upgrade under way: the problem waits for it
    }

    /// <summary>
    /// Step 2, wave 2.3a: the harvest and the guard problems are advice, no gates of the newcomers any more. In a season with harvest the
    /// fields should feed everyone with one more mouth; without a raid lately no guard is asked for.
    /// </summary>
    [Fact]
    public void TheHarvestAndTheGuardProblemsAreAdviceOnly()
    {
        Simulation sim = NewGame();
        Build(sim, "campfire");
        Build(sim, "house");
        Build(sim, "house");
        Build(sim, "field");
        for (int i = 0; i < 3; i++)
        {
            sim.Enqueue(new SpawnResidentCommand());
        }

        sim.Step();
        Assert.True(Core.Economy.Seasons.FieldsGrow(sim));
        ProblemState harvest = StateOf(sim, "need_harvest");
        Assert.Equal((false, 0L, 16L), (harvest.Met, harvest.Conditions[0].Current, harvest.Conditions[0].Target)); // (3 + 1) × 4

        // A farmer's field gives 24 a day: enough for the four with one more (5 × 4 = 20).
        sim.Enqueue(new SpawnResidentCommand("farmer"));
        sim.Step();
        harvest = StateOf(sim, "need_harvest");
        Assert.Equal((true, 24L, 20L), (harvest.Met, harvest.Conditions[0].Current, harvest.Conditions[0].Target));

        // The food problem stands while the stock is under three days, harvest or not (as the goals panel's warning did); its fix is the
        // hero's berries.
        ProblemState food = StateOf(sim, "need_food");
        Assert.False(food.Met);
        Assert.False(Advisor.IsUnderWay(sim, food));
        Assert.Equal(new FixAction(FixIntent.Gather, Id: "berries"), AdvisorFixes.Resolve(sim, food));

        // No raid so far: no guard is asked for, soldiers or not.
        ProblemState guard = StateOf(sim, "guard_after_raid");
        Assert.Equal((true, 0L), (guard.Met, guard.Conditions[0].Current));
    }

    [Fact]
    public void MoreFarmersThanFieldPlacesAskForAnotherField()
    {
        // Wave 1b: a field has two places; a third farmer only picks berries, so the advisor asks for another field.
        Simulation sim = NewGame();
        var advisor = new Advisor(Data);
        Build(sim, "campfire");
        Build(sim, "storage");
        Build(sim, "house");
        Build(sim, "field");
        for (int i = 0; i < 3; i++)
        {
            sim.Enqueue(new SpawnResidentCommand("farmer"));
        }

        sim.Step();
        FillFood(sim); // wave 3: a hungry settlement hears about food first
        EntityId field = sim.World!.Buildings.Entities.ToArray().First(b => sim.Content.Get(sim.World.Buildings.Get(b).Def).Id == "field");
        sim.Enqueue(new AssignWorkerCommand(field, 1));
        sim.Step();
        advisor.Update(sim);
        Assert.Equal("need_fields", advisor.Problem?.Def.Id);
        Assert.Equal((2, 3), (advisor.Problem!.Conditions[0].Current, advisor.Problem.Conditions[0].Target));
        Assert.Equal(new FixAction(FixIntent.Place, Id: "field"), AdvisorFixes.Resolve(sim, advisor.Problem));

        Build(sim, "field");
        advisor.Update(sim);
        Assert.NotEqual("need_fields", advisor.Problem?.Def.Id);
    }

    /// <summary>
    /// Step 2 wave 2.5: no lumberjack while the settlement wants one — every hand is busy, a trade with a floor of free laborers takes none
    /// (labor.json minLaborers) — until a newcomer comes; below the trade's perResidents nothing is asked. Its fix: the hero chops.
    /// </summary>
    [Fact]
    public void NoLumberjacksIsAProblemOnlyWhileTheSettlementWantsOneAndTheHandsAreBusy()
    {
        Simulation sim = RealGame();
        Build(sim, "campfire");
        EntityId storage = Build(sim, "storage");
        Build(sim, "house");
        Build(sim, "house");
        Build(sim, "house");
        Assert.True(Advisor.Applies(sim, ProblemOf("no_lumberjacks").When)); // the wood is short (below half its hold): it matters
        for (int i = 0; i < 4; i++)
        {
            sim.Enqueue(new SpawnResidentCommand());
        }

        sim.Step(2);
        Assert.True(StateOf(sim, "no_lumberjacks").Met); // four residents: fewer than the trade's perResidents (5)

        sim.Enqueue(new SpawnResidentCommand());
        sim.Step(2);
        Core.Content.WantDef lumber = sim.Content.Labor.Wants[sim.Content.Labor.WantIndexOf("lumberjack")];
        Assert.True(lumber.MinLaborers > 0);
        Assert.True(sim.Content.TryGetId("lumberjack", out Core.Content.DefId lumberjack));
        Assert.True(sim.Content.TryGetId("builder", out Core.Content.DefId builder));
        int lumberjacks = Core.Residents.Wants.CountOf(sim.World!, lumberjack);
        int laborers = Core.Residents.Wants.CountOf(sim.World!, builder);
        ProblemState problem = StateOf(sim, "no_lumberjacks");
        Assert.Equal(lumberjacks > 0, problem.Met);
        if (!problem.Met)
        {
            // The honest reason of the hint: no laborer to spare beyond the floor and the farmers the food still asks for.
            int farmers = Core.Residents.Wants.WantOf(sim, sim.Content.Labor.WantIndexOf("farmer"));
            Assert.True(laborers <= lumber.MinLaborers + farmers, $"{laborers} laborers and no lumberjack");
            Assert.Equal(new FixAction(FixIntent.Gather, Id: "wood"), AdvisorFixes.Resolve(sim, problem));
        }

        // With wood enough (at least half its hold) nobody misses a lumberjack.
        int hold = Core.Economy.StockLimits.HoldOf(sim, sim.Content.Labor.LimitIndexOf("wood"));
        Core.Tests.Jobs.JobTestWorld.Fill(sim, storage, "wood", hold);
        Assert.False(Advisor.Applies(sim, ProblemOf("no_lumberjacks").When));

        // A lumberjack (a newcomer of the trade): nothing to say.
        sim.Enqueue(new SpawnResidentCommand("lumberjack"));
        sim.Step();
        Assert.True(StateOf(sim, "no_lumberjacks").Met);
    }

    /// <summary>Step 2 wave 2.5: a raid announced and on its way with the alarm rung off is «враг у границы»; its fix rings the bell.</summary>
    [Fact]
    public void AnAnnouncedRaidWithTheAlarmOffIsTheEnemyNearAndItsFixRingsTheBell()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        Assert.True(StateOf(sim, "enemy_near").Met);
        byte orc = FactionIds.TryOfRace(sim.Content, "orc", out byte o) ? o : throw new InvalidOperationException("no orcs");
        int camp = world.Factions.Settlements.Where(s => s.Faction == orc).Select(s => s.Id).DefaultIfEmpty(FactionTable.FirstSettlementId).First();
        world.Factions.PartiesList.Add(new PartyRecord(FactionTable.FirstPartyId, orc, PartyKind.Raid, camp, Core.Buildings.Building.PlayerSettlement, 30, [],
            PartyState.Marching, sim.Tick, sim.Tick, sim.Tick + 5000, sim.Tick, -1, 3, -1));
        Assert.False(AlarmRules.IsOn(sim));
        ProblemState near = StateOf(sim, "enemy_near");
        Assert.False(near.Met);
        FixAction fix = AdvisorFixes.Resolve(sim, near);
        Assert.Equal(new FixAction(FixIntent.Command, new SetAlarmCommand(true)), fix);
        sim.Enqueue(fix.Command!);
        sim.Step();
        Assert.True(AlarmRules.IsOn(sim));
        Assert.True(StateOf(sim, "enemy_near").Met);

        // On the map it is the militia's business, not the bell's.
        int at = world.Factions.PartiesList.FindIndex(p => p.Id == FactionTable.FirstPartyId);
        world.Factions.PartiesList[at] = world.Factions.PartiesList[at] with { State = PartyState.Engaged };
        AlarmRules.End(sim, "test");
        Assert.True(StateOf(sim, "enemy_near").Met);
        Assert.Equal(new FixAction(FixIntent.Command, new CallMilitiaCommand(true)), AdvisorFixes.Resolve(sim, StateOf(sim, "raid_militia")));
    }

    // Step 3b, wave 3б.11 (A2-19): a resident held by a camp is the problem «уведён житель», its fix opens the board of the clues; one still in a
    // raider's hands on the map is not (the fight's business), and he home again ends it.
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void AResidentHeldByACampIsAProblemWhoseFixOpensTheSearch()
    {
        (Simulation sim, _) = War.RaidTestWorld.NewTown(villagers: 1);
        GameWorld world = sim.World!;
        Assert.True(StateOf(sim, "abducted").Met);
        byte orc = War.RaidTestWorld.Orc;
        int camp = world.Factions.Settlements[0].Id;
        EntityId resident = world.Residents.Entities[0];
        Core.Travel.TravelRules.TakeOff(sim, world, resident);
        int party = world.Factions.NextPartyId++;
        world.Factions.CaptivesList.Add(new CaptiveRecord(world.Factions.NextCaptiveId++, orc, FactionIds.Player, camp, world.Combatants.Get(resident).Unit, sim.Tick,
            Resident: resident, Party: party));

        // In the raid's hands on the map: not yet.
        world.Factions.PartiesList.Add(new PartyRecord(party, orc, PartyKind.Raid, camp, Core.Buildings.Building.PlayerSettlement, 30, [],
            PartyState.Retreating, sim.Tick, sim.Tick, sim.Tick, sim.Tick, -1, 3, -1));
        Assert.True(StateOf(sim, "abducted").Met);

        world.Factions.PartiesList.Clear();
        ProblemState held = StateOf(sim, "abducted");
        Assert.False(held.Met);
        Assert.Equal(new FixAction(FixIntent.Search), AdvisorFixes.Resolve(sim, held));

        AbductionRules.OnHolderTaken(sim, world, camp);
        Assert.True(StateOf(sim, "abducted").Met);
    }

    [Fact]
    public void TheArcIsCoresAndItsLastMilestoneReachesTheGoalOfTheGame()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        var advisor = new Advisor(Data);
        advisor.Update(sim);
        byte orc = FactionIds.TryOfRace(sim.Content, "orc", out byte o) ? o : throw new InvalidOperationException("no orcs");

        // Step 2 wave 2.5: the town is the arc's first milestone; a raid repelled or a camp destroyed before it counts nothing.
        Core.Heroes.PartyRules.OnRaidRepelled(sim);
        Core.Heroes.PartyRules.OnCampDestroyed(sim, orc);
        advisor.Update(sim);
        Assert.Equal(("found_town", 0, "founding"), (advisor.Arc?.Milestone.Id, advisor.ArcReached, advisor.ArcActId));
        Assert.Empty(advisor.TakeCompleted());

        // The town reached: the advisor shows the raids' act and ticks the town off.
        Assert.True(sim.Content.TryGetId("town", out Core.Content.DefId town));
        world.ReachedEra = town;
        Core.Heroes.PartyRules.Update(sim, world);
        advisor.Update(sim);
        Assert.Equal(("beat_raid", 1, "raids"), (advisor.Arc?.Milestone.Id, advisor.ArcReached, advisor.ArcActId));
        Assert.Contains(new AdviceCompletion("found_town", AdviceKind.Arc, false), advisor.TakeCompleted());

        // The rest of the arc at once (the console's victory): every milestone is ticked off, the last one with the goal of the game.
        Assert.True(Core.Heroes.PartyRules.Win(sim));
        advisor.Update(sim);
        Assert.Null(advisor.Arc);
        Assert.True(advisor.ArcComplete);
        Assert.Equal((6, "war"), (advisor.ArcReached, advisor.ArcActId));
        Assert.Equal(
            [
                new AdviceCompletion("beat_raid", AdviceKind.Arc, false),
                new AdviceCompletion("find_camp", AdviceKind.Arc, false),
                new AdviceCompletion("punish_camp", AdviceKind.Arc, false),
                new AdviceCompletion("beat_horde", AdviceKind.Arc, false),
                new AdviceCompletion("take_stronghold", AdviceKind.Arc, true),
            ],
            advisor.TakeCompleted().Where(c => c.Kind == AdviceKind.Arc));
    }

    /// <summary>
    /// Wave 4b (Г8): the way walks the ladder up to the fortress, and its conditions read Core: a camp scouted, a war camp taken (plundered
    /// now, destroyed or subjugated), the catapult's blueprint. Concept rework 1b (A1-32): after the village the way walks the economy; the
    /// war comes as plans. Step 2 wave 2.5: the Horde and the stronghold are the arc's, no steps of the way.
    /// </summary>
    [Fact]
    public void TheWayWalksTheLadderToTheFortressAndItsConditionsReadCore()
    {
        Assert.Equal(
            ["become_village", "staff_sawmill", "staff_stonecutter", "bread_chain", "storage_two", "houses_two", "become_town", "iron_chain",
                "houses_three", "scout_camp", "burn_stand", "build_siege_workshop", "take_warcamp", "find_catapult_blueprint", "become_fortress"],
            Data.Steps.Select(s => s.Id));
        Assert.Equal(["scout_camp", "burn_stand", "build_siege_workshop", "take_warcamp", "find_catapult_blueprint"],
            Data.Steps.Where(Advisor.IsPlan).Select(s => s.Id));
        Assert.Equal(AdviceConditionKind.StandFound, Data.Steps.Single(s => s.Id == "burn_stand").When!.Single().Kind); // step 3b, wave 3б.9
        Assert.Equal(6, Data.Steps.Single(s => s.Id == "take_warcamp").When!.Single(c => c.Kind == AdviceConditionKind.Soldiers).Count); // AX14

        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        StepState Of(string id) => Advisor.StateOf(sim, Data.Steps.Single(s => s.Id == id));
        byte orc = FactionIds.TryOfRace(sim.Content, "orc", out byte o) ? o : throw new InvalidOperationException("no orcs");
        int camp = world.Factions.Settlements.Count == 0 ? FactionTable.FirstSettlementId : world.Factions.Settlements[^1].Id + 1;
        world.Factions.SettlementsList.Add(new SettlementRecord(camp, orc, 1, 1, 0, 0, 0, SettlementState.Plundered, sim.Tick + 100, AssaultMode.None, FactionTable.Never));
        world.Factions.SettlementsList.Add(new SettlementRecord(camp + 1, orc, 3, 3, 1, 0, 0, SettlementState.Strategic, FactionTable.Never, AssaultMode.None,
            FactionTable.Never));

        Assert.All(Data.Steps.Skip(2).Where(s => s.Id is not ("become_town" or "become_fortress" or "build_siege_workshop")), s => Assert.False(Of(s.Id).Met, s.Id));
        Assert.Equal((0, 1), (Of("take_warcamp").Conditions[0].Current, Of("take_warcamp").Conditions[0].Target)); // a plundered camp of level I is no war camp

        world.Factions.Intel.Set(new IntelRecord(FactionIds.Player, camp + 1, sim.Tick, 4, 4, 0, 0, 0, 0, false, [], 0, sim.Tick));
        Assert.True(Of("scout_camp").Met);
        int at = world.Factions.SettlementsList.FindIndex(s => s.Id == camp + 1);
        world.Factions.SettlementsList[at] = world.Factions.SettlementsList[at] with { SubjugatedSinceTick = sim.Tick, State = SettlementState.Subjugated };
        Assert.True(Of("take_warcamp").Met);
        Assert.True(sim.Content.TryGetId("siege_catapult", out Core.Content.DefId catapult));
        world.Engines.Learn(catapult);
        Assert.True(Of("find_catapult_blueprint").Met);

        // Step 3b, wave 3б.9 (A2-17): a stand of the clan, found once the player knows it, burnt once it is taken (a stand left is not).
        int standId = camp + 2;
        world.Factions.SettlementsList.Add(new SettlementRecord(standId, orc, 0, 3, 0, 0, 0, SettlementState.Strategic, FactionTable.Never, AssaultMode.None,
            FactionTable.Never) with { Kind = SettlementKind.Stand, Owner = camp, LeaveTick = sim.Tick + 5000 });
        Assert.Empty(StandRules.Found(sim));
        Assert.False(Of("burn_stand").Met);
        world.Factions.Intel.Set(new IntelRecord(FactionIds.Player, standId, sim.Tick, 4, 4, 0, 0, 0, 0, false, [], 0, sim.Tick));
        Assert.Equal([standId], StandRules.Found(sim).Select(s => s.Id));
        at = world.Factions.SettlementsList.FindIndex(s => s.Id == standId);
        world.Factions.SettlementsList[at] = world.Factions.SettlementsList[at] with { State = SettlementState.Destroyed };
        Assert.False(Of("burn_stand").Met);
        world.Factions.SettlementsList[at] = world.Factions.SettlementsList[at] with { LeaveTick = FactionTable.Never };
        Assert.True(Of("burn_stand").Met);
    }

    /// <summary>
    /// Step 3a wave 3а.3б (AX14): the war camp is offered as the next step only to an army the camp's card tells at least «равные силы»
    /// (<see cref="AdviceConditionKind.ArmyStrength"/> in its «when»): the best band of a campaign of the default fighters against a camp of
    /// the evil races the player knows, as <see cref="CampaignEstimate"/> tells it; no known camp fails, a destroyed one is left out.
    /// </summary>
    [Fact]
    public void TheWarCampIsOfferedOnlyToAnArmyTheCampsCardCallsEvenOrBetter()
    {
        AdviceCondition strength = Data.Steps.Single(s => s.Id == "take_warcamp").When!.Single(c => c.Kind == AdviceConditionKind.ArmyStrength);
        Assert.Equal((int)StrengthBand.Even, strength.Count);

        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        byte orc = FactionIds.TryOfRace(sim.Content, "orc", out byte o) ? o : throw new InvalidOperationException("no orcs");
        foreach (SettlementRecord other in world.Factions.Settlements.ToArray())
        {
            world.Factions.SettlementsList.Remove(other);
        }

        int camp = FactionTable.FirstSettlementId;
        world.Factions.SettlementsList.Add(new SettlementRecord(camp, orc, 3, 3, 1, 0, 0, SettlementState.Strategic, FactionTable.Never, AssaultMode.None, FactionTable.Never));
        Assert.Equal((-1L, 2L, false), Measured()); // the camp is not known yet

        // Forty fighters seen against the hero alone: «безнадёжно»; the plan stays hidden though the advisor names no problem for it.
        world.Factions.Intel.Set(new IntelRecord(FactionIds.Player, camp, sim.Tick, 40, 40, 0, 0, 0, 0, false, [], 0, sim.Tick));
        Assert.Equal((long)StrengthBand.Hopeless, Measured().Current);
        Assert.Equal(CampaignEstimate.Of(sim, camp, CampaignRules.DefaultFighters(sim))!.Band, (StrengthBand)Measured().Current);
        Assert.False(Measured().Met);

        // A second known camp with nobody inside: the best band counts.
        world.Factions.SettlementsList.Add(new SettlementRecord(camp + 1, orc, 5, 5, 1, 0, 0, SettlementState.Strategic, FactionTable.Never, AssaultMode.None, FactionTable.Never));
        world.Factions.Intel.Set(new IntelRecord(FactionIds.Player, camp + 1, sim.Tick, 0, 0, 0, 0, 0, 0, false, [], 0, sim.Tick));
        Assert.Equal(((long)StrengthBand.Advantage, 2L, true), Measured());

        // Burnt, it is no target any more.
        int at = world.Factions.SettlementsList.FindIndex(s => s.Id == camp + 1);
        world.Factions.SettlementsList[at] = world.Factions.SettlementsList[at] with { State = SettlementState.Destroyed };
        Assert.Equal((long)StrengthBand.Hopeless, Measured().Current);

        (long Current, long Target, bool Met) Measured()
        {
            ConditionState state = Advisor.Measure(sim, strength);
            return (state.Current, state.Target, state.Met);
        }
    }

    /// <summary>
    /// Concept rework 1b (A1-32, AX14): a plan of the way is shown in its place only while its «when» holds and skipped otherwise; it is
    /// done by its own conditions only — no later step marks it done, and a plan done marks no earlier step done.
    /// </summary>
    [Fact]
    public void APlanWaitsForItsWhenAndIsDoneOnlyByItsOwnConditions()
    {
        AdviceCondition storage = new(AdviceConditionKind.Building, 1, "storage");
        var data = new AdvisorFile(
            _alerts,
            [new ProblemDef("never", [new AdviceCondition(AdviceConditionKind.Population, 0)], new AdviceFix(FixKind.Alarm))],
            [
                new StepDef("early", [storage]),
                new StepDef("plan_fire", [new AdviceCondition(AdviceConditionKind.Building, 1, "campfire")], When: [storage]),
                new StepDef("plan_house", [new AdviceCondition(AdviceConditionKind.Building, 1, "house")], When: [storage]),
                new StepDef("late", [new AdviceCondition(AdviceConditionKind.Building, 1, "field")]),
                new StepDef("last", [new AdviceCondition(AdviceConditionKind.Population, 100)]),
            ]);
        Simulation sim = NewGame();
        var advisor = new Advisor(data);
        advisor.Update(sim);
        Assert.Equal("early", advisor.Next?.Def.Id);

        Build(sim, "campfire");
        advisor.Update(sim);
        Assert.True(advisor.IsDone("plan_fire"));
        Assert.False(advisor.IsDone("early"));
        Assert.Equal("early", advisor.Next?.Def.Id);

        Build(sim, "field");
        advisor.Update(sim);
        Assert.True(advisor.IsDone("late"));
        Assert.False(advisor.IsDone("plan_house"));

        Build(sim, "storage");
        advisor.Update(sim);
        Assert.Equal("plan_house", advisor.Next?.Def.Id);
        advisor.TakeCompleted();
        Build(sim, "house");
        advisor.Update(sim);
        Assert.Equal("last", advisor.Next?.Def.Id);
        Assert.Equal([new AdviceCompletion("plan_house", AdviceKind.Step, false)], advisor.TakeCompleted());
    }

    /// <summary>Concept rework 1b: on the way only a later era reached sweeps the steps before it.</summary>
    [Fact]
    public void OnTheWayOnlyALaterEraSweepsTheStepsBeforeIt()
    {
        var data = new AdvisorFile(
            _alerts,
            [new ProblemDef("never", [new AdviceCondition(AdviceConditionKind.Population, 0)], new AdviceFix(FixKind.Alarm))],
            [
                new StepDef("first", [new AdviceCondition(AdviceConditionKind.Population, 50)]),
                new StepDef("village", [new AdviceCondition(AdviceConditionKind.Era, 1, "village")]),
                new StepDef("cheap", [new AdviceCondition(AdviceConditionKind.Building, 1, "campfire")]),
                new StepDef("town", [new AdviceCondition(AdviceConditionKind.Population, 16), new AdviceCondition(AdviceConditionKind.Era, 1, "town")]),
            ]);
        Simulation sim = NewGame();
        var advisor = new Advisor(data);
        Build(sim, "campfire");
        advisor.Update(sim);
        Assert.True(advisor.IsDone("cheap"));
        Assert.False(advisor.IsDone("first") || advisor.IsDone("village"));
        Assert.Equal("first", advisor.Next?.Def.Id);
        advisor.TakeCompleted();

        Assert.True(sim.Content.TryGetId("village", out Core.Content.DefId village));
        sim.World!.ReachedEra = village;
        advisor.Update(sim);
        Assert.True(advisor.IsDone("first"));
        Assert.Equal("town", advisor.Next?.Def.Id);
        Assert.Contains(new AdviceCompletion("village", AdviceKind.Step, false), advisor.TakeCompleted());

        var after = new Advisor(data);
        after.Adopt(sim, """{"done":[{"id":"town","tick":0}]}""");
        after.Update(sim);
        Assert.True(after.IsDone("village") && after.IsDone("first"));
        Assert.Null(after.Next); // the way has nothing ready
    }

    /// <summary>
    /// A problem whose fix is under way yields to the next one: a house being built, a hold that already covers the winter with a
    /// lumberjack at work; the problems under «ещё» are at most two, one per fix.
    /// </summary>
    [Fact]
    public void AProblemWhoseFixIsUnderWayYieldsAndTheOthersAreAtMostTwoOnePerFix()
    {
        // The real content: the trades' wants say who gathers the goods of a stock limit (the lumberjacks the wood).
        Simulation sim = RealGame(Core.Tests.Sim.SimTestData.WinterFirst);
        var advisor = new Advisor(Data);
        Build(sim, "campfire");
        EntityId storage = Build(sim, "storage");
        Build(sim, "house");
        Build(sim, "field");
        for (int i = 0; i < 2; i++)
        {
            sim.Enqueue(new SpawnResidentCommand("lumberjack"));
        }

        sim.Step();
        Core.Tests.Jobs.JobTestWorld.Fill(sim, storage, "bread", 200);
        advisor.Update(sim);
        Assert.NotNull(advisor.Problem);
        string[] standing = [.. new[] { advisor.Problem }.Concat(advisor.Others).Select(p => p.Def.Id)];
        Assert.InRange(advisor.Others.Count, 0, Advisor.MaxOthers);
        Assert.Equal(standing.Length, standing.Select(id => ProblemOf(id).Fix).Distinct().Count());

        // Winter without firewood and the wood held at 0: once the hold covers what the winter asks and the lumberjacks chop, the
        // problem waits.
        sim.Enqueue(new SetStockLimitCommand("wood", 0));
        sim.Step();
        ProblemState wood = StateOf(sim, "winter_wood");
        Assert.False(wood.Met);
        Assert.False(Advisor.IsUnderWay(sim, wood));
        FixAction hold = AdvisorFixes.Resolve(sim, wood);
        Assert.True(hold is { Intent: FixIntent.Command, Command: SetStockLimitCommand { Limit: "wood" } });
        sim.Enqueue(hold.Command!);
        sim.Step();
        wood = StateOf(sim, "winter_wood");
        Assert.True(Advisor.IsUnderWay(sim, wood));
        Assert.Equal(new FixAction(FixIntent.Gather, Id: "wood"), AdvisorFixes.Resolve(sim, wood)); // the hold covers it: only the hero's axe adds
        advisor.Update(sim);
        Assert.NotEqual("winter_wood", advisor.Problem?.Def.Id);
        Assert.DoesNotContain(advisor.Others, p => p.Def.Id == "winter_wood");
        Assert.Contains(advisor.UnderWay, p => p.Def.Id == "winter_wood");
    }

    /// <summary>
    /// Concept rework 1b (A1-34): the growth sheet names the next era, the center's level that opens it and every row it asks for — the
    /// residents of the era, the cost item by item against the stock and the treasury, and no chief's level since wave 1a; the last era
    /// has none. Nothing in the simulation changes.
    /// </summary>
    [Fact]
    public void TheGrowthSheetNamesTheNextEraItsResidentsAndTheCostWithoutTheChiefsLevel()
    {
        Simulation sim = NewGame();
        ulong hash = sim.ComputeHashes().Combined;
        GrowthOutlook camp = GrowthSheet.Next(sim)!;
        Assert.Equal(("village", "town_hall", 1, false), (camp.Era.Id, camp.Center, camp.Level, camp.Paid));
        Assert.Equal(new GrowthRow(GrowthRowKind.Residents, string.Empty, 0, camp.Era.MinPopulation), camp.Rows[0]);
        Assert.Equal(["wood", "stone"], camp.Rows.Skip(1).Select(r => r.Id));
        Assert.Equal(hash, sim.ComputeHashes().Combined);

        Assert.True(sim.Content.TryGetId("village", out Core.Content.DefId village));
        sim.World!.ReachedEra = village;
        GrowthOutlook town = GrowthSheet.Next(sim)!;
        Assert.Equal(("town", 2), (town.Era.Id, town.Level));
        Assert.DoesNotContain(town.Rows, r => r.Kind == GrowthRowKind.HeroLevel);

        // Step 3a, wave 3а.3 (A1-09): the town's prosperity against what the town hall II asks for.
        Assert.Equal(new GrowthRow(GrowthRowKind.Prosperity, string.Empty, Core.Economy.Prosperity.Of(sim), 450), town.Rows.Single(r => r.Kind == GrowthRowKind.Prosperity));
        Assert.Equal([("lumber", 60L), ("stone_block", 20L), ("gold", 200L)], town.Rows.Where(r => r.Kind == GrowthRowKind.Item).Select(r => (r.Id, r.Need)));
        Give(sim, "lumber", 60);
        sim.Step();
        Assert.True(GrowthSheet.Next(sim)!.Rows.Single(r => r.Id == "lumber").Met);
        Assert.False(GrowthSheet.Next(sim)!.Ready);

        Assert.True(sim.Content.TryGetId("fortress", out Core.Content.DefId fortress));
        sim.World.ReachedEra = fortress;
        Assert.Null(GrowthSheet.Next(sim));
    }

    /// <summary>Concept rework 1b (PAC-37): the founding's countdown reads Core's rule.</summary>
    [Fact]
    public void TheFoundingClockCountsTheDaysOfTheHerosFastGathering()
    {
        Simulation sim = NewGame();
        Core.Content.HeroBalanceDef hero = sim.Content.Hero;
        Assert.True(hero.FoundingDays > 0);
        Assert.Equal(((long)hero.FoundingDays * sim.Calendar.TicksPerDay) - sim.Tick, FoundingClock.TicksLeft(sim));
        Core.Content.GatherDef tree = hero.Gathering.First(g => g.Source == "tree");
        Assert.Equal(hero.ActionTicksOf(tree, hero.FoundingDays), FoundingClock.Speedup(sim) * hero.ActionTicksOf(tree, hero.FoundingDays - 1));
        Assert.Equal(5, FoundingClock.Speedup(sim)); // gatherPermille 200
    }

    // Critic, stream 7-F: «Разведать лагерь» and «Взять военный лагерь» are about the orcs' camps; a human town counts for neither.
    [Fact]
    public void AScoutedOrTakenHumanTownIsNoOrcCamp()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        StepState Of(string id) => Advisor.StateOf(sim, Data.Steps.Single(s => s.Id == id));
        byte human = FactionIds.TryOfRace(sim.Content, "human", out byte h) ? h : throw new InvalidOperationException("no humans");
        byte orc = FactionIds.TryOfRace(sim.Content, "orc", out byte o) ? o : throw new InvalidOperationException("no orcs");
        foreach (SettlementRecord other in world.Factions.Settlements.ToArray())
        {
            world.Factions.SettlementsList.Remove(other);
        }

        int town = FactionTable.FirstSettlementId;
        world.Factions.SettlementsList.Add(new SettlementRecord(town, human, 3, 3, 1, 0, 0, SettlementState.Subjugated, FactionTable.Never, AssaultMode.None,
            FactionTable.Never) with { SubjugatedSinceTick = sim.Tick });
        world.Factions.Intel.Set(new IntelRecord(FactionIds.Player, town, sim.Tick, 4, 4, 0, 0, 0, 0, false, [], 0, sim.Tick));
        Assert.False(Of("scout_camp").Met);
        Assert.False(Of("take_warcamp").Met);

        world.Factions.SettlementsList.Add(new SettlementRecord(town + 1, orc, 3, 3, 1, 0, 0, SettlementState.Subjugated, FactionTable.Never, AssaultMode.None,
            FactionTable.Never) with { SubjugatedSinceTick = sim.Tick });
        world.Factions.Intel.Set(new IntelRecord(FactionIds.Player, town + 1, sim.Tick, 4, 4, 0, 0, 0, 0, false, [], 0, sim.Tick));
        Assert.True(Of("scout_camp").Met);
        Assert.True(Of("take_warcamp").Met);
    }

    [Fact]
    public void TheMemoryFileKeepsWhatIsDoneAndALoadCutsWhatCameLater()
    {
        Simulation sim = NewGame();
        var advisor = new Advisor(Data);
        Give(sim, "wood", 5);
        sim.Step();
        advisor.Update(sim);
        Build(sim, "campfire");
        advisor.Update(sim);
        string json = advisor.ToJson();
        Assert.Equal("advisor_3846_64.json", Advisor.FileName(Core.Tests.Heroes.HeroTestWorld.Seed, 64));

        // The round trip: the same done things, the same file.
        var later = new Advisor(Data);
        later.Adopt(sim, json);
        Assert.True(later.IsDone("gather_wood") && later.IsDone("light_fire"));
        Assert.Equal(json, later.ToJson());

        var earlier = new Advisor(Data);
        earlier.Load(json, tick: 0);
        Assert.False(earlier.IsDone("gather_wood"));

        // Ids the data does not keep (a reactive problem, the old goals panel's milestones) are not read.
        var old = new Advisor(Data);
        old.Load("""{"done":[{"id":"gather_wood","tick":1},{"id":"need_house","tick":1},{"id":"beat_horde","tick":1}],"raidsBeaten":[5]}""", sim.Tick);
        Assert.True(old.IsDone("gather_wood"));
        Assert.False(old.IsDone("need_house") || old.IsDone("beat_horde"));

        // A new game (tick 0) of the same seed does not take the old file.
        var restart = new Advisor(Data);
        restart.Adopt(NewGame(), json);
        Assert.False(restart.IsDone("gather_wood"));
    }

    [Fact]
    public void ALoadedGameRingsNoBellForWhatWasAlreadyTrue()
    {
        Simulation sim = NewGame();
        Build(sim, "campfire");
        var advisor = new Advisor(Data);

        advisor.Update(sim);

        Assert.True(advisor.IsDone("light_fire"));
        Assert.Empty(advisor.TakeCompleted());
    }

    // Bread for a week of everyone in the first storage, so the food problem stays quiet.
    internal static void FillFood(Simulation sim)
    {
        EntityId storage = sim.World!.Buildings.Entities.ToArray().First(b => Core.Economy.Storages.IsAvailableStorage(sim, b));
        Core.Tests.Jobs.JobTestWorld.Fill(sim, storage, "bread", (int)(Core.Economy.FoodSupply.DailyNeed(sim) * 7 / 2) + 1);
    }
}
