using Core.DevConsole;
using Core.Entities;
using Core.Jobs;
using Core.Logging;
using Core.Residents;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.Jobs.JobTestWorld;
using ConsoleType = Core.DevConsole.DevConsole;

namespace Core.Tests.DevConsoleTests;

/// <summary>Work, food, tile and workshop console commands (NFR-07, FR-NPC-06, FR-NPC-07, FR-ECO-10, FR-WORLD-04, FR-WORLD-15, FR-ECO-02): jobs, setprofession, setpriority, food, tile, order, assign.</summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class DevConsoleWorkTests
{
    private readonly SimLog _log = new();

    private ConsoleType Console(Simulation sim) =>
        new(new DevConsoleContext(new SimulationHolder(sim), new TickScheduler(10), _log, SimTestData.Real, Path.GetTempPath()));

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-NPC-07")]
    public void JobsListsEveryResidentsJobLoadAndPrioritiesThenTheReservationsAndBans()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        ConsoleType console = Console(sim);
        EntityId lumberjack = Spawn(sim, "lumberjack");
        EntityId smith = Spawn(sim, "blacksmith");
        ForbidAllWork(sim, smith);
        int tree = JobOf(sim, lumberjack).TargetTile;
        sim.World!.Reservations.Ban(smith, ReservationTarget.OfBuilding(ReservationLayer.Storage, storage), sim.Tick + 40);

        ConsoleResult jobs = console.Execute("jobs");

        Assert.True(jobs.Success, jobs.Text);
        Assert.Equal("residents 2 | with a job 1 | reservations 1 | bans 1", jobs.Lines[0]);
        string name = ResidentRules.NameOf(sim.Content, sim.World.Residents.Get(lumberjack));
        Assert.Equal($"{lumberjack} {name} lumberjack walking: chop to_target at node {tree % 64},{tree / 64} | carries nothing | farm=0 craft=0 forage=0 chop=1 quarry=0 mine=0 plant=1 train=0",
            jobs.Lines[1]);
        Assert.StartsWith($"{smith} ", jobs.Lines[2], StringComparison.Ordinal);
        Assert.Contains($": no job (looks again at tick {JobOf(sim, smith).NextThinkTick}) | carries nothing | farm=0 ", jobs.Lines[2], StringComparison.Ordinal);
        Assert.Equal($"reserved tile {tree % 64},{tree / 64} by {lumberjack}: 1", jobs.Lines[3]);
        Assert.Equal($"banned storage of {storage} for {smith} until tick {sim.Tick + 40}", jobs.Lines[4]);

        StepUntil(sim, () => JobOf(sim, lumberjack).Phase == JobPhase.ToStorage);
        string[] carrying = [.. console.Execute("jobs").Lines];
        Assert.Contains(carrying, l => l.Contains($"chop to_storage -> storage {storage} | carries {sim.Content.Economy.CarryCapacity} wood", StringComparison.Ordinal));
        Assert.Contains(carrying, l => l == $"reserved storage of {storage} by {lumberjack}: {sim.Content.Economy.CarryCapacity} wood");
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-NPC-06")]
    public void SetProfessionAndSetPriorityQueueTheirCommands()
    {
        (Simulation sim, _) = NewSettlement();
        ConsoleType console = Console(sim);
        EntityId resident = Spawn(sim, "lumberjack");

        ConsoleResult profession = console.Execute($"setprofession {resident.Index} Farmer");
        Assert.True(profession.Success, profession.Text);
        Assert.Equal($"profession farmer for {resident} queued for tick {sim.Tick + 1} (see 'jobs' for the result)", profession.Text);
        Assert.Equal(new SetProfessionCommand(resident, "farmer"), Assert.Single(sim.PendingCommands).Command);
        sim.Step();

        ConsoleResult priority = console.Execute($"setpriority {resident} CHOP 2");
        Assert.True(priority.Success, priority.Text);
        Assert.Equal($"priority chop=2 for {resident} queued for tick {sim.Tick + 1} (see 'jobs' for the result)", priority.Text);
        sim.Step();
        Assert.Equal(2, sim.World!.Residents.Get(resident).Priorities.Get(JobKind.Chop));
        Assert.Equal("farmer", sim.Content.Get(sim.World.Residents.Get(resident).Profession).Id);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    public void BadArgumentsAreRefused()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        ConsoleType console = Console(sim);
        EntityId resident = Spawn(sim, "lumberjack");

        Assert.False(console.Execute("jobs now").Success);
        Assert.False(console.Execute("food today").Success);
        Assert.False(console.Execute("setprofession 1").Success);
        Assert.Equal($"'{storage.Index}' is not a resident. Type 'residents' for a list.", console.Execute($"setprofession {storage.Index} farmer").Text);
        Assert.False(console.Execute("setprofession 7v9 farmer").Success);
        Assert.StartsWith("'blacksmith' is not an ordinary profession. Ordinary professions: builder, craftsman, farmer, ", console.Execute($"setprofession {resident} blacksmith").Text,
            StringComparison.Ordinal);
        Assert.StartsWith("'guard' is a soldier's profession", console.Execute($"setprofession {resident} guard").Text, StringComparison.Ordinal); // 24.10.2026        Assert.False(console.Execute($"setpriority {resident} chop").Success);
        Assert.Equal("Unknown job type 'dance'. Job types: farm, craft, forage, chop, quarry, mine, plant, train.", console.Execute($"setpriority {resident} dance 1").Text);
        Assert.StartsWith("Unknown job type 'deliver'.", console.Execute($"setpriority {resident} deliver 1").Text, StringComparison.Ordinal); // no priority
        Assert.False(console.Execute($"setpriority {resident} chop 5").Success);
        Assert.False(console.Execute($"setpriority {resident} chop x").Success);
        Assert.Empty(sim.PendingCommands);

        ConsoleType core = Console(new Simulation(1, SimTestData.Real));
        Assert.False(core.Execute("jobs").Success);
        Assert.False(core.Execute("food").Success);
        Assert.False(core.Execute("setprofession 1 farmer").Success);
        Assert.False(core.Execute("setpriority 1 chop 1").Success);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-ECO-10")]
    [Trait("Req", "FR-ECO-06")]
    public void FoodPrintsTheStockTheNeedTheShortageAndTheTax()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        ConsoleType console = Console(sim);
        Assert.Equal("food 0 units in storages | 0 residents eat 0 a day | nobody eats | no shortage", console.Execute("food").Lines[0]);

        SpawnIdle(sim, "blacksmith");
        SpawnIdle(sim, "blacksmith");
        Fill(sim, storage, "berries", 26);
        ConsoleResult food = console.Execute("food");
        Assert.True(food.Success, food.Text);
        Assert.Equal(["food 26 units in storages | 2 residents eat 8 a day | lasts 3 days | no shortage", "tax 2 gold a day (1 x residents x center level 1)"], food.Lines);

        sim.World!.DaysWithoutFood = 2;
        sim.World.LastLeaveDay = 0;
        StepToDay(sim, 1);
        string[] lines = [.. console.Execute("food").Lines];
        Assert.Equal("food 18 units in storages | 2 residents eat 8 a day | lasts 2 days | no shortage", lines[0]);
        Assert.Equal($"last event (tick {sim.Tick}): Tax amount 2 lost 0 days 0", lines[2]);

        sim.World.DaysWithoutFood = 3;
        sim.World.LastLeaveDay = 1;
        Assert.Equal("food 18 units in storages | 2 residents eat 8 a day | lasts 2 days | SHORTAGE 3 days (work at 500‰, last left on day 1)", console.Execute("food").Lines[0]);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-WORLD-04")]
    [Trait("Req", "FR-WORLD-15")]
    public void TilePrintsTheFloraAndWalkCountsOrOneTile()
    {
        (Simulation sim, _) = NewSettlement();
        ConsoleType console = Console(sim);
        GameWorld world = sim.World!;
        Assert.Equal("flora 0 tiles (stumps, saplings, grown trees) | walked 0 tiles | trails 0 | roads 0", console.Execute("tile").Text);

        (int x, int y) = Heroes.HeroTestWorld.NearestNode(sim, Core.WorldGen.ResourceKind.Tree);
        world.Tiles.TakeResource(x, y, int.MaxValue);
        for (int i = 0; i < 10; i++)
        {
            world.Tiles.Trample(x, y);
        }

        Assert.Equal($"tile {x},{y}: node None (0) | flora stump since tick {sim.Tick} | walk 40 (trail) | occupant none", console.Execute($"tile {x} {y}").Text);
        Assert.Equal("flora 1 tiles (stumps, saplings, grown trees) | walked 1 tiles | trails 1 | roads 0", console.Execute("tile").Text);
        Assert.False(console.Execute("tile 1").Success);
        Assert.False(console.Execute("tile a b").Success);
        Assert.False(console.Execute($"tile {world.Size} 0").Success);
        Assert.False(Console(new Simulation(1, SimTestData.Real)).Execute("tile").Success);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-ECO-02")]
    public void OrderListsTheWorkshopsAndQueuesAnOrder()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        ConsoleType console = Console(sim);
        Assert.Equal(["workshops 0"], console.Execute("order").Lines);
        EntityId sawmill = Core.Tests.Buildings.BuildingTestWorld.Build(sim, "sawmill");
        sim.Enqueue(new Core.Sim.SetWorkshopOrderCommand(sawmill, 0)); // iteration 2 (В5): a new workshop keeps a stock; stopped here
        sim.Step();
        Fill(sim, storage, "wood", 10);
        EntityId craftsman = Spawn(sim, "craftsman");

        ConsoleResult queued = console.Execute($"order {sawmill} 2");
        Assert.True(queued.Success, queued.Text);
        Assert.Equal($"order 2 at {sawmill} queued for tick {sim.Tick + 1} (see 'order' for the result)", queued.Text);
        StepUntil(sim, () => JobOf(sim, craftsman).Phase == JobPhase.ToSource);
        Assert.Equal(["workshops 1", $"{sawmill} sawmill recipe_lumber: ordered 2, left 2 | inputs none | crew none"], console.Execute("order").Lines);
        Assert.Contains(console.Execute("jobs").Lines, l => l.Contains($"craft to_source at {sawmill} <- storage {storage}", StringComparison.Ordinal));
        Assert.Contains(console.Execute("jobs").Lines, l => l == $"reserved stock of {storage} by {craftsman}: 4 wood");
        StepUntil(sim, () => JobOf(sim, craftsman).Phase == JobPhase.Working);
        Assert.Equal($"{sawmill} sawmill recipe_lumber: ordered 2, left 2 | inputs 4 wood | crew none", console.Execute("order").Lines[1]);

        Assert.False(console.Execute("order 1").Success);
        Assert.Equal($"'{storage.Index}' is not a finished workshop. Type 'order' for a list.", console.Execute($"order {storage.Index} 1").Text);
        Assert.False(console.Execute($"order {sawmill} -1").Success);
        Assert.False(console.Execute($"order {sawmill} many").Success);
        Assert.False(console.Execute("order 999 1").Success);
        Assert.False(Console(new Simulation(1, SimTestData.Real)).Execute("order").Success);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-NPC-06")]
    public void OrderInfKeepsAWorkshopRunningAndAssignAddsAndTakesOffWorkers()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        ConsoleType console = Console(sim);
        EntityId sawmill = Core.Tests.Buildings.BuildingTestWorld.Build(sim, "sawmill");
        Fill(sim, storage, "wood", 10);
        EntityId resident = SpawnIdle(sim, Laborer); // "+" takes a laborer only (wave 1b)

        ConsoleResult unlimited = console.Execute($"order {sawmill} inf");
        Assert.True(unlimited.Success, unlimited.Text);
        Assert.Equal($"order inf at {sawmill} queued for tick {sim.Tick + 1} (see 'order' for the result)", unlimited.Text);
        ConsoleResult assign = console.Execute($"assign {sawmill} +1");
        Assert.True(assign.Success, assign.Text);
        Assert.Equal($"assign +1 at {sawmill} queued for tick {sim.Tick + 1} (see 'buildings' for the result)", assign.Text);
        sim.Step();
        Assert.Equal($"{sawmill} sawmill recipe_lumber: ordered inf | inputs none | crew {resident}", console.Execute("order").Lines[1]);
        Assert.Contains(console.Execute("jobs").Lines, l => l.StartsWith($"{resident} ", StringComparison.Ordinal) && l.EndsWith($" | assigned to {sawmill}", StringComparison.Ordinal));
        Assert.True(console.Execute($"order {sawmill} INF").Success);

        Assert.True(console.Execute($"assign {sawmill} -1").Success);
        sim.Step();
        Assert.Empty(WorkCrews.Of(sim.World!, sawmill));
        Assert.DoesNotContain(console.Execute("jobs").Lines, l => l.Contains("assigned to", StringComparison.Ordinal));

        Assert.False(console.Execute($"assign {sawmill}").Success);
        Assert.False(console.Execute($"assign {sawmill} 2").Success);
        Assert.False(console.Execute($"assign {sawmill} 0").Success);
        Assert.False(console.Execute($"assign {sawmill} plus").Success);
        Assert.False(console.Execute("assign 999 1").Success);
        Assert.False(console.Execute($"order {sawmill} infinity").Success);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-ECO-01")]
    public void LimitAndWantListAndSetTheStockLimitsAndTheTrades()
    {
        // Wave 1b: the console counterparts of the storage window's limits and the residents window's wants.
        (Simulation sim, _) = NewSettlement();
        ConsoleType console = Console(sim);
        string[] limits = console.Execute("limit").Lines.ToArray();
        Assert.Equal(sim.Content.Labor.StockLimits.Count, limits.Length);
        Assert.StartsWith("wood hold 200: 0 of 200", limits[0], StringComparison.Ordinal);
        Assert.StartsWith("food hold 12 days: ", limits[2], StringComparison.Ordinal);

        ConsoleResult queued = console.Execute("limit wood 0");
        Assert.True(queued.Success, queued.Text);
        Assert.Equal($"limit wood 0 queued for tick {sim.Tick + 1} (see 'limit' for the result)", queued.Text);
        sim.Step();
        Assert.StartsWith("wood hold 0: 0 of 0, reached", console.Execute("limit").Lines[0], StringComparison.Ordinal);
        console.Execute("limit wood none");
        sim.Step();
        Assert.StartsWith("wood hold none: 0 of -", console.Execute("limit").Lines[0], StringComparison.Ordinal);
        Assert.False(console.Execute("limit wood").Success);
        Assert.False(console.Execute("limit wood lots").Success);
        Assert.Contains("is not a stock limit", console.Execute("limit planks 5").Text, StringComparison.Ordinal);

        Assert.Equal(["farmer: want 0, have 0", "lumberjack: want 0, have 0", "stonemason: want 0, have 0", "miner: want 0, have 0"], console.Execute("want").Lines);
        Assert.True(console.Execute("want stonemason 2").Success);
        sim.Step();
        Assert.Contains("stonemason: want 2, have 0", console.Execute("want").Lines);
        Assert.False(console.Execute("want guard 1").Success);
        Assert.False(console.Execute("want stonemason").Success);
        Assert.False(Console(new Simulation(1, SimTestData.Real)).Execute("limit").Success);
        Assert.False(Console(new Simulation(1, SimTestData.Real)).Execute("want").Success);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-ECO-02")]
    public void RecipeListsAndSwitchesTheRecipesOfAWorkshop()
    {
        // 24.10.2026, P-76: the forge makes swords or bows (the bow moved from the sawmill to the forge).
        (Simulation sim, EntityId storage) = NewSettlement();
        ConsoleType console = Console(sim);
        EntityId forge = Core.Tests.Buildings.BuildingTestWorld.Build(sim, "forge");
        Assert.Equal(["* recipe_sword: 2 ingot -> 1 sword", "  recipe_bow: 3 lumber -> 1 bow"], console.Execute($"recipe {forge}").Lines);

        ConsoleResult queued = console.Execute($"recipe {forge} recipe_bow");
        Assert.True(queued.Success, queued.Text);
        Assert.Equal($"recipe recipe_bow at {forge} queued for tick {sim.Tick + 1} (see 'order' for the result)", queued.Text);
        sim.Step();
        Assert.Equal("* recipe_bow: 3 lumber -> 1 bow", console.Execute($"recipe {forge}").Lines[1]);

        Assert.False(console.Execute("recipe").Success);
        Assert.Contains("is not a recipe of this workshop", console.Execute($"recipe {forge} recipe_lumber").Text, StringComparison.Ordinal);
        Assert.Contains("is not a finished workshop", console.Execute($"recipe {storage.Index}").Text, StringComparison.Ordinal);
        Assert.False(Console(new Simulation(1, SimTestData.Real)).Execute("recipe 1").Success);
    }
}
