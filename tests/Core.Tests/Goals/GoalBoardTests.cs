using System.Text.Json;
using System.Text.Json.Nodes;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Content;
using Game.Goals;
using Json.Schema;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Goals;

/// <summary>
/// The goals panel's logic (wave 1a, §2.A of docs/audit/03_plan.md; ONB-001, MOT-001, MOT-005): data/ui/goals.json against its
/// schema and its parser's checks; the three lines of a new game; a step done stays done and a later step done first marks the
/// earlier ones done (the player's own way); a warning comes back when its condition fails; only a goal that was on the panel is
/// ticked off; the goal of the game is the party's goal of Core (wave 5b: its milestones, ticked off as Core reaches them); the
/// board file is cut at the loaded tick; nothing in the simulation changes.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class GoalBoardTests
{
    private static string DataPath => Path.Combine(TestPaths.Data, GoalsFile.Folder, GoalsFile.FileName);

    internal static GoalsFile Data { get; } = GoalsFile.Parse(File.ReadAllText(DataPath));

    private static string Changed(Action<JsonObject> change)
    {
        JsonObject root = JsonNode.Parse(File.ReadAllText(DataPath))!.AsObject();
        change(root);
        return root.ToJsonString();
    }

    [Fact]
    public void TheDataMatchesItsSchemaParsesAndStaysOutOfTheContent()
    {
        JsonSchema schema = JsonSchema.Build(JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "schema", GoalsFile.SchemaFileName))).RootElement);
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(DataPath));
        Assert.True(schema.Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid);

        // Wave 5b: the goal of the game is Core's (data/balance/chief.json); the panel's data lists only the short and middle lines.
        Assert.DoesNotContain(Data.Goals, g => g.Horizon == GoalHorizon.Long);
        Assert.Contains(Data.Goals, g => g.Id == "prepare_raid" && g.Horizon == GoalHorizon.Medium); // critic K1: the army before the raid
        Assert.DoesNotContain(TestPaths.LoadDataSource().GetFiles(), f => f.Path == GoalsFile.Folder + "/" + GoalsFile.FileName);
    }

    [Fact]
    public void TheParserRefusesATwiceListedIdAReactiveLongGoalAMissingIdAndFallingThresholds()
    {
        string twice = Changed(root => root["goals"]!.AsArray().Add(JsonNode.Parse("""{ "id": "light_fire", "horizon": "short", "conditions": [ { "kind": "population", "count": 1 } ] }""")));
        string reactiveLong = Changed(root => root["goals"]!.AsArray().Last()!["reactive"] = true);
        string noId = Changed(root => root["goals"]![0]!["conditions"]![0]!.AsObject().Remove("id"));
        string falling = Changed(root => root["alerts"]!["storageRearmPermille"] = 900);
        string longLine = Changed(root => root["goals"]!.AsArray().Add(JsonNode.Parse("""{ "id": "beat_raid", "horizon": "long", "conditions": [ { "kind": "population", "count": 1 } ] }""")));
        string milestone = Changed(root => root["goals"]!.AsArray().Add(JsonNode.Parse("""{ "id": "next_step", "horizon": "medium", "conditions": [ { "kind": "milestone", "count": 1 } ] }""")));

        Assert.Throws<InvalidDataException>(() => GoalsFile.Parse(twice));
        Assert.Throws<InvalidDataException>(() => GoalsFile.Parse(reactiveLong));
        Assert.Throws<InvalidDataException>(() => GoalsFile.Parse(noId));
        Assert.Throws<InvalidDataException>(() => GoalsFile.Parse(falling));
        Assert.Throws<InvalidDataException>(() => GoalsFile.Parse(longLine));
        Assert.Throws<InvalidDataException>(() => GoalsFile.Parse(milestone));
    }

    [Fact]
    public void ANewGameShowsTheFirstStepTheVillageAndTheFirstMilestoneAndChangesNothing()
    {
        Simulation sim = NewGame();
        ulong hash = sim.ComputeHashes().Combined;
        var board = new GoalBoard(Data);

        board.Update(sim);

        Assert.Equal("gather_wood", board.ShortGoal?.Def.Id);
        Assert.Equal("become_village", board.MediumGoal?.Def.Id);
        Assert.Equal("beat_raid", board.LongGoal?.Def.Id);
        Assert.Equal(0, board.PartyStep);
        Assert.Equal(5, board.PartySteps); // wave 4b (Г7): ... the Great Horde and its chief's stronghold
        Assert.Equal("conquer_orcs", board.PartyGoalId);
        ConditionState residents = board.MediumGoal!.Conditions[0];
        Assert.Equal((0, 4, false), (residents.Current, residents.Target, residents.Met));
        Assert.Empty(board.TakeCompleted());
        Assert.Equal(hash, sim.ComputeHashes().Combined);
    }

    [Fact]
    public void AStepDoneIsTickedOffOnceAndALaterStepDoneFirstMarksTheEarlierOnesDone()
    {
        Simulation sim = NewGame();
        var board = new GoalBoard(Data);
        board.Update(sim);

        Give(sim, "wood", 5);
        board.Update(sim);
        Assert.Equal("light_fire", board.ShortGoal?.Def.Id);
        Assert.Equal([new GoalCompletion("gather_wood", GoalHorizon.Short, false)], board.TakeCompleted());
        Assert.Empty(board.TakeCompleted());

        // The player builds a storage before the fire's house: the fire and the house steps... the fire first, it is the center.
        Build(sim, "campfire");
        Build(sim, "storage");
        board.Update(sim);
        Assert.True(board.IsDone("light_fire"));
        Assert.True(board.IsDone("build_house")); // the storage (a later step) is done: the house is not asked for any more
        Assert.True(board.IsDone("build_storage"));
        Assert.Equal("plant_field", board.ShortGoal?.Def.Id);
        Assert.Equal([new GoalCompletion("light_fire", GoalHorizon.Short, false)], board.TakeCompleted());

        // Spending the wood does not bring the first step back.
        Assert.True(board.IsDone("gather_wood"));
    }

    [Fact]
    public void AfterTheFirstStepsAWarningComesWhenThePlacesRunOutAndIsTickedOffWhenAHouseIsBuilt()
    {
        // A small file of its own: one step, one warning, so the test does not follow every change of the real data.
        var data = new GoalsFile(
            new GoalAlerts(800, 1000, 700, 30),
            [
                new GoalDef("light_fire", GoalHorizon.Short, [new GoalCondition(GoalConditionKind.Building, 1, "campfire")]),
                new GoalDef("need_house", GoalHorizon.Short, [new GoalCondition(GoalConditionKind.FreePlaces, 1)], Reactive: true),
            ]);
        Simulation sim = NewGame();
        var board = new GoalBoard(data);
        Build(sim, "campfire");
        board.Update(sim);

        Assert.Equal("need_house", board.ShortGoal?.Def.Id);
        Assert.Equal(0, board.ShortGoal!.Conditions[0].Current);

        Build(sim, "house");
        board.Update(sim);
        Assert.Null(board.ShortGoal);
        Assert.Equal([new GoalCompletion("need_house", GoalHorizon.Short, false)], board.TakeCompleted());
        Assert.False(board.IsDone("need_house")); // a warning is never done for good
    }

    [Fact]
    public void AWarningWithAWhenWaitsForItsCondition()
    {
        // need_farmer is asked for only once a field stands.
        Simulation sim = NewGame();
        var board = new GoalBoard(Data);
        Build(sim, "campfire");
        Build(sim, "storage");
        Build(sim, "house");
        board.Update(sim);
        Assert.Equal("plant_field", board.ShortGoal?.Def.Id);

        Build(sim, "field");
        board.Update(sim);
        Assert.Equal("need_farmer", board.ShortGoal?.Def.Id);
        Assert.Equal((0, 1), (board.ShortGoal!.Conditions[0].Current, board.ShortGoal.Conditions[0].Target));
    }

    [Fact]
    public void AFieldWithFewFarmersAsksForAWantOfAFifthOfTheResidentsUntilItIsSet()
    {
        // Wave 1b: the farmers' want is automatic (one per five residents, the owner's rule of about six); a player who set it lower is asked
        // for farmers in the residents window once a field stands, and the warning is ticked off once the want is set.
        Simulation sim = NewGame();
        var board = new GoalBoard(Data);
        Build(sim, "campfire");
        Build(sim, "storage");
        Build(sim, "house");
        Build(sim, "field");
        sim.Enqueue(new SetWantCommand("farmer", 0));
        for (int i = 0; i < 7; i++)
        {
            sim.Enqueue(new SpawnResidentCommand());
        }

        sim.Step();
        FillFood(sim); // wave 3: a hungry settlement hears about food first
        board.Update(sim);
        Assert.NotEqual("need_farmers", board.ShortGoal?.Def.Id); // the field's worker first

        EntityId field = sim.World!.Buildings.Entities.ToArray().First(b => sim.Content.Get(sim.World.Buildings.Get(b).Def).Id == "field");
        sim.Enqueue(new AssignWorkerCommand(field, 1));
        sim.Step();
        board.Update(sim);
        Assert.Equal("need_farmers", board.ShortGoal?.Def.Id);
        Assert.Equal((1, 2), (board.ShortGoal!.Conditions[0].Current, board.ShortGoal.Conditions[0].Target)); // want 1 of ⌈7/5⌉

        sim.Enqueue(new SetWantCommand("farmer", 2));
        sim.Step();
        board.Update(sim);
        Assert.NotEqual("need_farmers", board.ShortGoal?.Def.Id);

        // The automatic want keeps one per five residents: no warning either.
        sim.Enqueue(new SetWantCommand("farmer", -1));
        sim.Step();
        board.Update(sim);
        Assert.NotEqual("need_farmers", board.ShortGoal?.Def.Id);
    }

    /// <summary>
    /// Wave 3: the new warnings measure what the rules ask: a short harvest past the camp (the newcomers' gate), firewood and food for
    /// the coming winter, the era's house limit, a workshop without an order.
    /// </summary>
    [Fact]
    public void TheWinterTheHarvestTheLimitAndTheOrderWarningsMeasureTheRules()
    {
        Simulation sim = NewGame(Core.Tests.Sim.SimTestData.WinterFirst);
        var board = new GoalBoard(Data);
        GoalState Of(string id) => GoalBoard.StateOf(sim, Data.Goals.Single(g => g.Id == id));
        Build(sim, "campfire");
        EntityId storage = Build(sim, "storage");
        Build(sim, "house");
        for (int i = 0; i < 4; i++)
        {
            sim.Enqueue(new SpawnResidentCommand());
        }

        sim.Step();

        // Winter now (the first season of this content): firewood for the rest of it, 4 × 500 ‰ = 2 a day; food likewise.
        GoalState wood = Of("winter_wood");
        Assert.False(wood.Met);
        Assert.Equal(2L * Core.Economy.Seasons.DaysLeft(sim), wood.Conditions[0].Target);
        Core.Tests.Jobs.JobTestWorld.Fill(sim, storage, "wood", (int)wood.Conditions[0].Target + 10);
        sim.Step();
        Assert.True(Of("winter_wood").Met);
        GoalState food = Of("winter_food");
        Assert.Equal(16L * Core.Economy.Seasons.DaysLeft(sim), food.Conditions[0].Target);
        Core.Tests.Jobs.JobTestWorld.Fill(sim, storage, "bread", (int)(food.Conditions[0].Target / 2) + 1);
        Assert.True(Of("winter_food").Met);

        // Four residents and no harvest in winter: the stock to the spring decides — for them and a newcomer (a fifth eater). Wave 5a:
        // in a village (a camp of four waits for its town hall, the era's cap).
        Core.Content.DefId camp = sim.World!.ReachedEra;
        Assert.True(sim.Content.TryGetId("village", out Core.Content.DefId village));
        sim.World.ReachedEra = village;
        Assert.False(Of("need_harvest").Met);
        Core.Tests.Jobs.JobTestWorld.Fill(sim, storage, "bread", (int)(4L * Core.Economy.Seasons.DaysLeft(sim) / 2) + 1);
        Assert.True(Of("need_harvest").Met);
        sim.World.ReachedEra = camp;

        // The camp allows four houses: at the fourth the limit warning shows.
        Assert.True(Of("house_limit").Met);
        for (int i = 0; i < 3; i++)
        {
            GiveCost(sim, "house", 1);
            (int x, int y) = FindSpot(sim, "house", minDistance: 3);
            Place(sim, "house", x, y, give: false);
        }

        GoalState limit = Of("house_limit");
        Assert.Equal((false, 4L, 4L), (limit.Met, limit.Conditions[0].Current, limit.Conditions[0].Target));
    }

    [Fact]
    public void MoreFarmersThanFieldPlacesAskForAnotherField()
    {
        // Wave 1b: a field has two places; a third farmer only picks berries, so the panel asks for another field.
        Simulation sim = NewGame();
        var board = new GoalBoard(Data);
        Build(sim, "campfire");
        Build(sim, "storage");
        Build(sim, "house");
        Build(sim, "field");
        sim.Enqueue(new SetWantCommand("farmer", 3));
        for (int i = 0; i < 3; i++)
        {
            sim.Enqueue(new SpawnResidentCommand("farmer"));
        }

        sim.Step();
        FillFood(sim); // wave 3: a hungry settlement hears about food first
        EntityId field = sim.World!.Buildings.Entities.ToArray().First(b => sim.Content.Get(sim.World.Buildings.Get(b).Def).Id == "field");
        sim.Enqueue(new AssignWorkerCommand(field, 1));
        sim.Step();
        board.Update(sim);
        Assert.Equal("need_fields", board.ShortGoal?.Def.Id);
        Assert.Equal((2, 3), (board.ShortGoal!.Conditions[0].Current, board.ShortGoal.Conditions[0].Target));

        Build(sim, "field");
        board.Update(sim);
        Assert.NotEqual("need_fields", board.ShortGoal?.Def.Id);
    }

    [Fact]
    public void TheLongLineIsThePartysGoalOfCoreAndItsLastMilestoneReachesTheGoalOfTheGame()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        var board = new GoalBoard(Data);
        board.Update(sim);
        byte orc = FactionIds.TryOfRace(sim.Content, "orc", out byte o) ? o : throw new InvalidOperationException("no orcs");

        // A repelled raid is Core's first milestone (wave 5b): the board shows the next one and ticks the first off.
        Core.Heroes.PartyRules.OnRaidRepelled(sim);
        board.Update(sim);
        Assert.Equal("plunder_camp", board.LongGoal?.Def.Id);
        Assert.Equal(1, board.PartyStep);
        Assert.Equal([new GoalCompletion("beat_raid", GoalHorizon.Long, false)], board.TakeCompleted());

        // The only orc camp destroyed: plundered, destroyed and every camp gone at once — nobody is left to call the Horde, so the Horde and
        // the stronghold are counted with them and the goal of the game is reached.
        int camp = world.Factions.Settlements.Count == 0 ? FactionTable.FirstSettlementId : world.Factions.Settlements[^1].Id + 1;
        foreach (SettlementRecord other in world.Factions.Settlements.Where(r => r.Faction == orc).ToArray())
        {
            world.Factions.SettlementsList[world.Factions.SettlementsList.IndexOf(other)] = other with { State = SettlementState.Destroyed };
        }

        world.Factions.SettlementsList.Add(new SettlementRecord(camp, orc, 1, 1, 0, 0, 0, SettlementState.Destroyed, FactionTable.Never, AssaultMode.None,
            FactionTable.Never));
        Core.Heroes.PartyRules.OnCampDestroyed(sim, orc);
        board.Update(sim);
        Assert.Null(board.LongGoal);
        Assert.Equal(5, board.PartyStep);
        Assert.Equal(
            [
                new GoalCompletion("plunder_camp", GoalHorizon.Long, false),
                new GoalCompletion("destroy_camp", GoalHorizon.Long, false),
                new GoalCompletion("beat_horde", GoalHorizon.Long, false),
                new GoalCompletion("take_stronghold", GoalHorizon.Long, true),
            ],
            board.TakeCompleted());
    }

    /// <summary>
    /// Wave 4b (Г8, 05_progression §5): the middle line walks the ladder up to the Great Horde and the chief's stronghold, and its new
    /// conditions read Core: a camp scouted, a war camp taken (plundered now, destroyed or subjugated), the catapult's blueprint, the Horde beaten
    /// off and its stronghold taken. A blueprint names its engine; only a building or a camp takes a level.
    /// </summary>
    [Fact]
    public void TheMiddleLineWalksTheLadderToTheHordeAndItsNewConditionsReadCore()
    {
        Assert.Equal(
            ["become_village", "prepare_raid", "scout_camp", "become_town", "choose_charter", "build_siege_workshop", "take_warcamp", "find_catapult_blueprint",
                "become_fortress", "beat_horde", "take_stronghold"],
            Data.Of(GoalHorizon.Medium).Select(g => g.Id));
        Assert.Throws<InvalidDataException>(() => GoalsFile.Parse(Changed(root => root["goals"]!.AsArray().Add(JsonNode.Parse(
            """{ "id": "x", "horizon": "medium", "conditions": [ { "kind": "scouted", "count": 1, "level": 2 } ] }""")))));
        Assert.Throws<InvalidDataException>(() => GoalsFile.Parse(Changed(root => root["goals"]!.AsArray().Add(JsonNode.Parse(
            """{ "id": "x", "horizon": "medium", "conditions": [ { "kind": "blueprint", "count": 1 } ] }""")))));

        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        GoalState Of(string id) => GoalBoard.StateOf(sim, Data.Goals.Single(g => g.Id == id));
        byte orc = FactionIds.TryOfRace(sim.Content, "orc", out byte o) ? o : throw new InvalidOperationException("no orcs");
        int camp = world.Factions.Settlements.Count == 0 ? FactionTable.FirstSettlementId : world.Factions.Settlements[^1].Id + 1;
        world.Factions.SettlementsList.Add(new SettlementRecord(camp, orc, 1, 1, 0, 0, 0, SettlementState.Plundered, sim.Tick + 100, AssaultMode.None, FactionTable.Never));
        world.Factions.SettlementsList.Add(new SettlementRecord(camp + 1, orc, 3, 3, 1, 0, 0, SettlementState.Strategic, FactionTable.Never, AssaultMode.None,
            FactionTable.Never));

        // Nothing scouted, taken or found yet.
        Assert.All(Data.Of(GoalHorizon.Medium).Skip(2).Where(g => g.Id != "become_town" && g.Id != "become_fortress" && g.Id != "build_siege_workshop"),
            g => Assert.False(Of(g.Id).Met, g.Id));
        Assert.Equal((0, 1), (Of("take_warcamp").Conditions[0].Current, Of("take_warcamp").Conditions[0].Target)); // a plundered camp of level I is no war camp

        world.Factions.Intel.Set(new IntelRecord(FactionIds.Player, camp + 1, sim.Tick, 4, 4, 0, 0, 0, 0, false, [], 0, sim.Tick));
        Assert.True(Of("scout_camp").Met);
        int at = world.Factions.SettlementsList.FindIndex(s => s.Id == camp + 1);
        world.Factions.SettlementsList[at] = world.Factions.SettlementsList[at] with { SubjugatedSinceTick = sim.Tick, State = SettlementState.Subjugated };
        Assert.True(Of("take_warcamp").Met);
        Assert.True(sim.Content.TryGetId("siege_catapult", out Core.Content.DefId catapult));
        world.Engines.Learn(catapult);
        Assert.True(Of("find_catapult_blueprint").Met);
        Assert.Equal(HordeStage.None, HordeRules.Stage(sim));
        Assert.False(Of("beat_horde").Met);

        // Wave 4b-4: the town hall's charter is a step of the middle line once one is taken.
        Assert.False(Of("choose_charter").Met);
        world.Charter.Charter = "sturdy_walls";
        Assert.True(Of("choose_charter").Met);
    }

    [Fact]
    public void TheBoardFileKeepsTheStepsAndALoadCutsWhatCameLater()
    {
        Simulation sim = NewGame();
        var board = new GoalBoard(Data);
        Give(sim, "wood", 5);
        sim.Step();
        board.Update(sim);
        string json = board.ToJson();

        var later = new GoalBoard(Data);
        later.Adopt(sim, json);
        Assert.True(later.IsDone("gather_wood"));

        var earlier = new GoalBoard(Data);
        earlier.Load(json, tick: 0);
        Assert.False(earlier.IsDone("gather_wood"));

        // A file of an older game with the old long line's events reads too (they are ignored now).
        var old = new GoalBoard(Data);
        old.Load("""{"done":[{"id":"gather_wood","tick":1}],"raidsBeaten":[5],"plundered":[{"settlement":2,"tick":9}]}""", sim.Tick);
        Assert.True(old.IsDone("gather_wood"));

        // A new game (tick 0) of the same seed does not take the old file.
        Simulation fresh = NewGame();
        var restart = new GoalBoard(Data);
        restart.Adopt(fresh, json);
        Assert.False(restart.IsDone("gather_wood"));
    }

    [Fact]
    public void ALoadedGameRingsNoBellForWhatWasAlreadyTrue()
    {
        Simulation sim = NewGame();
        Build(sim, "campfire");
        var board = new GoalBoard(Data);

        board.Update(sim);

        Assert.True(board.IsDone("light_fire"));
        Assert.Empty(board.TakeCompleted());
    }

    // Bread for a week of everyone in the first storage, so the food warning stays quiet.
    private static void FillFood(Simulation sim)
    {
        EntityId storage = sim.World!.Buildings.Entities.ToArray().First(b => Core.Economy.Storages.IsAvailableStorage(sim, b));
        Core.Tests.Jobs.JobTestWorld.Fill(sim, storage, "bread", (int)(Core.Economy.FoodSupply.DailyNeed(sim) * 7 / 2) + 1);
    }
}
