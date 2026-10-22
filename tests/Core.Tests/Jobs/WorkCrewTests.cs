using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Replay;
using Core.Residents;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Jobs;

/// <summary>
/// Assigned workers (FR-NPC-06, FR-ECO-02, ADR 0009): <see cref="AssignWorkerCommand"/> takes the nearest free ordinary
/// resident, gives it the profession of the building's work and puts it in the building's crew (at most the slots); the
/// crew works its building first and other work when it has none, keeps its slots from other residents, and the
/// assignment ends with the building, the resident, a profession change by hand, a priority of 0 or fewer slots.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class WorkCrewTests
{
    private static BuildingEvent Assign(Simulation sim, EntityId building, int delta = 1) => Order(sim, new AssignWorkerCommand(building, delta));

    private static IReadOnlyList<EntityId> CrewOf(Simulation sim, EntityId building) => WorkCrews.Of(sim.World!, building);

    private static BuildingDef SawmillDef(Simulation sim) => sim.Content.TryGet("sawmill", out BuildingDef def) ? def : throw new InvalidOperationException();

    private static string ProfessionOf(Simulation sim, EntityId resident) => sim.Content.Get(sim.World!.Residents.Get(resident).Profession).Id;

    // Runs until no resident walks (the spawned ones have parked next to the center).
    private static void Settle(Simulation sim) =>
        StepUntil(sim, () => sim.World!.Residents.Entities.ToArray().All(r => !sim.World.Movers.Get(r).IsMoving), limit: 2000);

    // Puts a standing resident on the first free passable tile (row by row) at Chebyshev distance `ring` from the building's
    // footprint, in the component it stands in.
    private static void PutAt(Simulation sim, EntityId resident, EntityId building, int ring)
    {
        GameWorld world = sim.World!;
        Position at = sim.Positions.Get(resident);
        int component = world.Pathfinder.Connectivity.GetComponent(at.TileX, at.TileY);
        HashSet<(int, int)> taken = world.Residents.Entities.ToArray().Where(r => r != resident)
            .Select(r => (sim.Positions.Get(r).TileX, sim.Positions.Get(r).TileY)).ToHashSet();
        (int x, int y) = FindTile(sim, (x, y) => RingOf(sim, building, x, y) == ring
            && world.Pathfinder.Grid.IsPassable(x, y) && world.Pathfinder.Connectivity.GetComponent(x, y) == component && !taken.Contains((x, y)));
        sim.Positions.Get(resident) = Simulation.TileCenter(x, y);
        world.Movers.Get(resident) = Mover.Idle;
    }

    // Chebyshev distance from a tile to the building's footprint (0 inside).
    private static int RingOf(Simulation sim, EntityId building, int x, int y)
    {
        Building b = sim.World!.Buildings.Get(building);
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        return Math.Max(Math.Max(Math.Max(b.X - x, 0), x - (b.X + width - 1)), Math.Max(Math.Max(b.Y - y, 0), y - (b.Y + height - 1)));
    }

    // The real data plus a field whose first level has one slot and whose second has two.
    private static readonly Lazy<ContentCatalog> _growingField = new(() =>
    {
        InMemoryContentSource source = Content.TestPaths.LoadDataSource();
        source.Add("buildings/test_crew.json", """
            {
              "items": [
                { "id": "test_field", "category": "food", "footprint": { "width": 1, "height": 1 }, "outsideTerritory": false,
                  "placement": "flat", "rotatable": false, "provisional": true,
                  "levels": [
                    { "cost": [ { "item": "wood", "count": 1 } ], "buildTicks": 10, "moveTicks": 5, "requirements": [],
                      "work": { "job": "farm", "slots": 1, "cycleTicks": 900, "item": "vegetable", "yield": 3 } },
                    { "cost": [ { "item": "wood", "count": 1 } ], "buildTicks": 50, "moveTicks": 5, "requirements": [],
                      "work": { "job": "farm", "slots": 2, "cycleTicks": 900, "item": "vegetable", "yield": 3 } } ] }
              ]
            }
            """);
        ContentLoadResult result = ContentCatalog.Load(source);
        return result.Catalog ?? throw new InvalidOperationException(string.Join("\n", result.Errors));
    });

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-ECO-02")]
    public void PlusTakesTheNearestFreeOrdinaryResidentAndGivesItTheProfessionOfTheWork()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        EntityId smith = SpawnIdle(sim, "blacksmith");
        EntityId far = SpawnIdle(sim, "lumberjack");
        EntityId near = SpawnIdle(sim, "stonemason");
        Settle(sim);
        PutAt(sim, smith, sawmill, 1); // a specialist is never taken
        PutAt(sim, near, sawmill, 2);
        PutAt(sim, far, sawmill, 6);

        BuildingEvent assigned = Assign(sim, sawmill);

        Assert.Equal((AssignWorkerCommand.KindName, BuildResult.Ok, sawmill, "sawmill"), (assigned.Command, assigned.Result, assigned.Building, assigned.BuildingId));
        Assert.Equal([near], CrewOf(sim, sawmill));
        Assert.Equal(sawmill, WorkCrews.WorkplaceOf(sim.World!, near));
        Assert.Equal(EntityId.None, WorkCrews.WorkplaceOf(sim.World!, far));
        Assert.Equal(("craftsman", "lumberjack", "blacksmith"), (ProfessionOf(sim, near), ProfessionOf(sim, far), ProfessionOf(sim, smith)));
        Assert.Equal(WorkPriorities.ForProfession(sim.Content.Get<ProfessionDef>(sim.World!.Residents.Get(near).Profession)),
            sim.World.Residents.Get(near).Priorities); // the new profession's defaults

        // The profession follows the work (data: the first ordinary profession that lists the job).
        Assert.True(WorkCrews.TryGetProfessionFor(sim.Content, JobKind.Mine, out DefId miner));
        Assert.True(WorkCrews.TryGetProfessionFor(sim.Content, JobKind.Farm, out DefId farmer));
        Assert.Equal(("miner", "farmer"), (sim.Content.Get(miner).Id, sim.Content.Get(farmer).Id));
        Assert.False(WorkCrews.TryGetProfessionFor(sim.Content, JobKind.Deliver, out _));
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void OneWhoseProfessionDoesTheWorkComesFirstAndTiesGoToTheLowerId()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        EntityId first = SpawnIdle(sim, "lumberjack");
        EntityId second = SpawnIdle(sim, "farmer");
        EntityId craftsman = SpawnIdle(sim, "craftsman");
        Settle(sim);
        PutAt(sim, second, sawmill, 1);
        PutAt(sim, first, sawmill, 1);
        PutAt(sim, craftsman, sawmill, 7);

        Assign(sim, sawmill);

        // The far craftsman keeps its profession; its priority for the work (0: it was told to do nothing) becomes 1.
        Assert.Equal([craftsman], CrewOf(sim, sawmill));
        Assert.Equal(1, sim.World!.Residents.Get(craftsman).Priorities.Get(JobKind.Craft));
        Assert.Equal(0, sim.World.Residents.Get(craftsman).Priorities.Get(JobKind.Chop));

        Assign(sim, sawmill);

        Assert.Equal([craftsman, first], CrewOf(sim, sawmill)); // the same distance: the lower id
        Assert.Equal(("craftsman", "farmer"), (ProfessionOf(sim, first), ProfessionOf(sim, second)));
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void TheCrewIsAtMostTheSlotsAndMinusTakesTheLastAssignedOff()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        EntityId a = SpawnIdle(sim, "lumberjack");
        EntityId b = SpawnIdle(sim, "lumberjack");
        EntityId c = SpawnIdle(sim, "lumberjack");
        Assert.Equal(2, SawmillDef(sim).Levels[0].Work!.Slots);

        Assert.Equal(BuildResult.Ok, Assign(sim, sawmill).Result);
        Assert.Equal(BuildResult.Ok, Assign(sim, sawmill).Result);
        Assert.Equal(BuildResult.SlotsFull, Assign(sim, sawmill).Result);
        EntityId[] crew = [.. CrewOf(sim, sawmill)];
        Assert.Equal(2, crew.Length);
        EntityId free = new[] { a, b, c }.Single(r => !crew.Contains(r));
        Assert.Equal("lumberjack", ProfessionOf(sim, free));

        Assert.Equal(BuildResult.Ok, Assign(sim, sawmill, -1).Result);
        Assert.Equal([crew[0]], CrewOf(sim, sawmill));
        Assert.Equal("craftsman", ProfessionOf(sim, crew[1])); // the profession stays
        Assert.Equal(BuildResult.Ok, Assign(sim, sawmill, -1).Result);
        Assert.False(sim.World!.Crews.Has(sawmill));
        Assert.Equal(BuildResult.NoAssignedWorker, Assign(sim, sawmill, -1).Result);
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void RefusalsNameTheirReasonAndBadOrdersAreIgnored()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");

        Assert.Equal(BuildResult.NotAWorkplace, Assign(sim, storage).Result);
        Assert.Equal(BuildResult.NotAWorkplace, Assign(sim, Construction.FindCenter(sim), -1).Result);
        Assert.Equal(BuildResult.NoFreeResident, Assign(sim, sawmill).Result); // nobody lives here
        EntityId smith = SpawnIdle(sim, "blacksmith");
        Assert.Equal(BuildResult.NoFreeResident, Assign(sim, sawmill).Result); // a specialist does not count
        BuildingEvent stranger = Assign(sim, smith);
        Assert.Equal((BuildResult.NotABuilding, smith, string.Empty, -1, -1), (stranger.Result, stranger.Building, stranger.BuildingId, stranger.X, stranger.Y));

        EntityId lumberjack = SpawnIdle(sim, "lumberjack");
        Assert.Equal(BuildResult.Ok, Assign(sim, sawmill).Result);
        Assert.Equal(BuildResult.NoFreeResident, Assign(sim, sawmill).Result); // the only one is assigned already

        long events = sim.World!.LastBuildingEventSequence;
        foreach (int delta in new[] { 0, 2, -2, int.MinValue })
        {
            sim.Enqueue(new AssignWorkerCommand(sawmill, delta));
            sim.Step();
        }

        Assert.Equal(events, sim.World.LastBuildingEventSequence);
        Assert.Equal([lumberjack], CrewOf(sim, sawmill));

        var core = new Simulation(1, sim.Content);
        core.Enqueue(new AssignWorkerCommand(sawmill, 1));
        core.Step(); // no world: ignored
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-ECO-02")]
    public void AnAssignedWorkerWorksItsOwnBuildingFirstEvenWhenAnotherIsNearer()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId own = Build(sim, "sawmill");
        EntityId other = Build(sim, "sawmill", minDistance: 8);
        Fill(sim, storage, "wood", 40);
        EntityId worker = SpawnIdle(sim, "craftsman");
        Assert.Equal(BuildResult.Ok, Assign(sim, own).Result);
        Assert.Equal([worker], CrewOf(sim, own));
        EntityId outsider = SpawnIdle(sim, "craftsman");
        sim.Enqueue(new SetWorkPriorityCommand(outsider, "craft", 1));
        Settle(sim);
        PutAt(sim, outsider, other, 1);
        PutAt(sim, worker, other, 1);
        Position spot = sim.Positions.Get(worker);
        Assert.True(RingOf(sim, own, spot.TileX, spot.TileY) > 1); // the other sawmill is nearer

        // The order wakes the crew: in the same tick the worker takes its own workshop, the other craftsman the nearer one.
        sim.World!.Jobs.Get(outsider) = JobOf(sim, outsider) with { NextThinkTick = sim.Tick + 1 };
        sim.Enqueue(new SetWorkshopOrderCommand(other, 3));
        sim.Enqueue(new SetWorkshopOrderCommand(own, 3));
        sim.Step();

        Assert.Equal((JobKind.Craft, own), (JobOf(sim, worker).Kind, JobOf(sim, worker).Building));
        Assert.Equal((JobKind.Craft, other), (JobOf(sim, outsider).Kind, JobOf(sim, outsider).Building));
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void AnAssignedWorkerDoesOtherWorkWhileItsBuildingHasNoneAndComesBack()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        EntityId worker = SpawnIdle(sim, "lumberjack");
        Assert.Equal(BuildResult.Ok, Assign(sim, sawmill).Result);
        Assert.Equal("craftsman", ProfessionOf(sim, worker));

        // No order: it does not stand idle but gathers at the craftsman's fallback priority.
        StepUntil(sim, () => JobOf(sim, worker).Kind is not (JobKind.None or JobKind.Craft));
        Assert.Equal([worker], CrewOf(sim, sawmill));

        Fill(sim, storage, "wood", 10);
        sim.Enqueue(new SetWorkshopOrderCommand(sawmill, 2));
        StepUntil(sim, () => JobOf(sim, worker).Kind == JobKind.Craft);
        Assert.Equal(sawmill, JobOf(sim, worker).Building);
        StepUntil(sim, () => Stored(sim, storage, "lumber") == 2, limit: 40_000);
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void OtherResidentsLeaveTheSlotsOfTheCrew()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        Fill(sim, storage, "wood", 40);
        EntityId a = SpawnIdle(sim, "craftsman");
        EntityId b = SpawnIdle(sim, "craftsman");
        Assign(sim, sawmill);
        Assign(sim, sawmill);
        Assert.Equal(2, CrewOf(sim, sawmill).Count);
        Assert.Contains(a, CrewOf(sim, sawmill));
        Assert.Contains(b, CrewOf(sim, sawmill));
        EntityId outsider = SpawnIdle(sim, "craftsman");
        sim.Enqueue(new SetWorkPriorityCommand(outsider, "craft", 1));
        sim.Step();

        // Both members hold a load no storage takes, so they hold no slot: the sawmill's two slots still wait for them.
        GameWorld world = sim.World!;
        foreach (EntityId member in new[] { a, b })
        {
            ref ResidentJob load = ref world.Jobs.Get(member);
            load = load with { CarryItem = Item(sim, "stone"), CarryCount = 5 };
        }

        sim.Enqueue(new SetStorageFilterCommand(storage, ItemCategories.AllMask & ~ItemCategories.BitOf("resource")));
        sim.Enqueue(new SetWorkshopOrderCommand(sawmill, 5));
        world.Jobs.Get(outsider) = JobOf(sim, outsider) with { NextThinkTick = sim.Tick + 1 };
        sim.Step(50);
        Assert.Equal(JobKind.None, JobOf(sim, outsider).Kind);
        Assert.Equal((5, 5), (JobOf(sim, a).CarryCount, JobOf(sim, b).CarryCount));

        // With one member left, one slot is free for anybody.
        Assign(sim, sawmill, -1);
        world.Jobs.Get(outsider) = JobOf(sim, outsider) with { NextThinkTick = sim.Tick + 1 };
        sim.Step();
        Assert.Equal((JobKind.Craft, sawmill), (JobOf(sim, outsider).Kind, JobOf(sim, outsider).Building));
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void DemolitionCancellingAndDepartureEndTheAssignmentAndAMoveKeepsIt()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        for (int i = 0; i < 3; i++)
        {
            SpawnIdle(sim, "lumberjack");
        }

        Assign(sim, sawmill);
        Assign(sim, sawmill);
        EntityId[] crew = [.. CrewOf(sim, sawmill)];

        // A move keeps the entity and the crew, during the move and after it.
        Building before = BuildingOf(sim, sawmill);
        (int x, int y) = FindSpot(sim, "sawmill", minDistance: 4, moving: sawmill);
        Assert.Equal(BuildResult.Ok, Order(sim, new MoveBuildingCommand(sawmill, x, y, 0)).Result);
        Assert.Equal(crew, CrewOf(sim, sawmill));
        StepUntilActive(sim, sawmill);
        Assert.NotEqual((before.X, before.Y), (BuildingOf(sim, sawmill).X, BuildingOf(sim, sawmill).Y));
        Assert.Equal(crew, CrewOf(sim, sawmill));

        // A resident who leaves the settlement leaves the crew at once.
        ResidentRules.Leave(sim, crew[0]);
        Assert.Equal([crew[1]], CrewOf(sim, sawmill));

        // The demolished building takes its crew with it; the resident keeps its profession.
        Assert.Equal(BuildResult.Ok, Order(sim, new DemolishBuildingCommand(sawmill)).Result);
        Assert.Equal(0, sim.World!.Crews.Count);
        Assert.Equal(EntityId.None, WorkCrews.WorkplaceOf(sim.World, crew[1]));
        Assert.Equal("craftsman", ProfessionOf(sim, crew[1]));

        // A building under construction takes a crew; cancelling it ends the crew too.
        GiveCost(sim, "sawmill", 1);
        (int sx, int sy) = FindSpot(sim, "sawmill");
        EntityId site = Place(sim, "sawmill", sx, sy, give: false);
        Assert.Equal(BuildingState.Constructing, BuildingOf(sim, site).State);
        Assert.Equal(BuildResult.Ok, Assign(sim, site).Result);
        Assert.Single(CrewOf(sim, site));
        Assert.Equal(BuildResult.Ok, Order(sim, new CancelBuildingCommand(site)).Result);
        Assert.Equal(0, sim.World.Crews.Count);
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void AProfessionChangeByHandAPriorityOfZeroOrAGoneResidentEndTheAssignment()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        EntityId resident = SpawnIdle(sim, "craftsman");

        // Even to the same profession.
        Assign(sim, sawmill);
        sim.Enqueue(new SetProfessionCommand(resident, "craftsman"));
        sim.Step();
        Assert.Empty(CrewOf(sim, sawmill));

        Assign(sim, sawmill);
        sim.Enqueue(new SetWorkPriorityCommand(resident, "chop", 0)); // another job: the assignment stays
        sim.Step();
        Assert.Equal([resident], CrewOf(sim, sawmill));
        sim.Enqueue(new SetWorkPriorityCommand(resident, "craft", 0));
        sim.Step();
        Assert.Empty(CrewOf(sim, sawmill));

        Assign(sim, sawmill);
        sim.Enqueue(new DestroyEntityCommand(resident));
        sim.Step();
        Assert.False(sim.World!.Residents.Has(resident));
        Assert.Equal(0, sim.World.Crews.Count);
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void AnUpgradeKeepsTheCrewAndFewerSlotsAfterACancelledUpgradeDropTheLastAssigned()
    {
        ContentCatalog content = _growingField.Value;
        (Simulation sim, _) = NewSettlement(content);
        EntityId field = Build(sim, "test_field");
        EntityId a = SpawnIdle(sim, "lumberjack");
        EntityId b = SpawnIdle(sim, "lumberjack");
        Assert.Equal(BuildResult.Ok, Assign(sim, field).Result);
        Assert.Equal(BuildResult.SlotsFull, Assign(sim, field).Result);

        GiveCost(sim, "test_field", 2);
        Assert.Equal(BuildResult.Ok, Order(sim, new UpgradeBuildingCommand(field)).Result);
        Assert.Equal(BuildingState.Upgrading, BuildingOf(sim, field).State);
        Assert.Equal(BuildResult.Ok, Assign(sim, field).Result); // the new level has two slots
        EntityId[] crew = [.. CrewOf(sim, field)];
        Assert.Equal(2, crew.Length);
        Assert.Equal(["farmer", "farmer"], new[] { a, b }.Select(r => ProfessionOf(sim, r)));

        Assert.Equal(BuildResult.Ok, Order(sim, new CancelBuildingCommand(field)).Result);
        Assert.Equal(1, BuildingOf(sim, field).Level);
        Assert.Equal([crew[0]], CrewOf(sim, field));
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-NPC-05")]
    public void AWorkshopForASpecialistTakesAFreeSpecialistAndChangesNoProfession()
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in Content.TestPaths.LoadDataSource().GetFiles())
        {
            source.Add(file.Path, file.Path == "recipes/recipes.json"
                ? file.Text.Replace("\"skill\": \"crafting\",", "\"skill\": \"crafting\", \"specialist\": \"blacksmith\",", StringComparison.Ordinal)
                : file.Text);
        }

        ContentCatalog content = ContentCatalog.Load(source).Catalog!;
        (Simulation sim, EntityId storage) = NewSettlement(content);
        EntityId sawmill = Build(sim, "sawmill");
        EntityId craftsman = SpawnIdle(sim, "craftsman");
        Assert.Equal(BuildResult.NoFreeResident, Assign(sim, sawmill).Result);

        EntityId smith = SpawnIdle(sim, "blacksmith");
        Assert.Equal(BuildResult.Ok, Assign(sim, sawmill).Result);
        Assert.Equal([smith], CrewOf(sim, sawmill));
        Assert.Equal(("blacksmith", "craftsman"), (ProfessionOf(sim, smith), ProfessionOf(sim, craftsman)));
        Assert.True(WorkCrews.CanWork(sim.Content, sim.World!.Residents.Get(smith).Profession, SawmillDef(sim), JobKind.Craft));
        Assert.False(WorkCrews.CanWork(sim.Content, sim.World.Residents.Get(craftsman).Profession, SawmillDef(sim), JobKind.Craft));

        Fill(sim, storage, "wood", 4);
        sim.Enqueue(new SetWorkshopOrderCommand(sawmill, 1));
        StepUntil(sim, () => Stored(sim, storage, "lumber") == 1);
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void AnUnlimitedOrderRunsWhileThereAreInputsAndZeroEndsIt()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        Fill(sim, storage, "wood", 12);
        EntityId worker = SpawnIdle(sim, "lumberjack");
        Assign(sim, sawmill);
        sim.World!.Residents.Get(worker) = sim.World.Residents.Get(worker) with { Priorities = default(WorkPriorities).With(JobKind.Craft, 1) };

        sim.Enqueue(new SetWorkshopOrderCommand(sawmill, Workshop.Unlimited));
        sim.Step();
        Workshop shop = sim.World.Workshops.Get(sawmill);
        Assert.Equal((Workshop.Unlimited, Workshop.Unlimited, true), (shop.Ordered, shop.Remaining, shop.IsUnlimited));

        // Six boards from twelve wood; the order never counts down, and the worker waits without inputs.
        StepUntil(sim, () => Stored(sim, storage, "lumber") == 6, limit: 60_000);
        sim.Step(100);
        Assert.Equal((Workshop.Unlimited, JobKind.None, 0), (sim.World.Workshops.Get(sawmill).Remaining, JobOf(sim, worker).Kind, Stored(sim, storage, "wood")));

        // New wood: it goes on by itself.
        Fill(sim, storage, "wood", 4);
        StepUntil(sim, () => Stored(sim, storage, "lumber") == 8, limit: 60_000);
        Assert.Equal(Workshop.Unlimited, sim.World.Workshops.Get(sawmill).Remaining);

        // 0 ends it: the wood stays.
        Fill(sim, storage, "wood", 4);
        sim.Enqueue(new SetWorkshopOrderCommand(sawmill, 0));
        sim.Step();
        Assert.Equal((0, 0, false), (sim.World.Workshops.Get(sawmill).Ordered, sim.World.Workshops.Get(sawmill).Remaining,
            sim.World.Workshops.Get(sawmill).IsUnlimited));
        sim.Step(3000);
        Assert.Equal(8, Stored(sim, storage, "lumber"));
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "NFR-04")]
    public void TwoRunsWithAssignmentsGiveIdenticalHashesEveryTick()
    {
        static Simulation Run()
        {
            (Simulation sim, EntityId storage) = NewSettlement();
            EntityId sawmill = Build(sim, "sawmill");
            Fill(sim, storage, "wood", 30);
            Spawn(sim, "lumberjack");
            Spawn(sim, "farmer");
            Spawn(sim, "lumberjack");
            sim.Enqueue(new AssignWorkerCommand(sawmill, 1));
            sim.Enqueue(new AssignWorkerCommand(sawmill, 1));
            sim.Enqueue(new SetWorkshopOrderCommand(sawmill, Workshop.Unlimited));
            return sim;
        }

        Simulation a = Run();
        Simulation b = Run();
        for (int tick = 0; tick < 3000; tick++)
        {
            if (tick == 1500)
            {
                a.Enqueue(new AssignWorkerCommand(a.World!.Crews.Entities[0], -1));
                b.Enqueue(new AssignWorkerCommand(b.World!.Crews.Entities[0], -1));
            }

            a.Step();
            b.Step();
            Assert.Null(a.ComputeHashes().FindFirstMismatch(b.ComputeHashes()));
        }

        Assert.Single(a.World!.Crews.Values[0].Workers);
        Assert.True(a.World.Ledger.Get(LedgerFlow.Produced, Item(a, "lumber")) > 0);
    }
    [Fact]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "NFR-04")]
    public void AReplayOfAssignmentsAndAnUnlimitedOrderReproducesTheGame()
    {
        Simulation sim = Simulation.CreateNewGame(Quiet, new NewGameOptions(Heroes.HeroTestWorld.Seed, 64, Difficulty.Normal));
        var recorder = new ReplayRecorder(sim);
        recorder.Enqueue(new GiveItemCommand("wood", 200));
        recorder.Enqueue(new GiveItemCommand("stone", 30));
        sim.Step();
        EntityId sawmill = EntityId.None;
        foreach (string id in new[] { "campfire", "storage", "sawmill" })
        {
            (int x, int y) = FindSpot(sim, id);
            recorder.Enqueue(new PlaceBuildingCommand(id, x, y));
            sim.Step();
            sawmill = LastEvent(sim).Building;
            StepUntilActive(sim, sawmill);
        }

        for (int i = 0; i < 3; i++)
        {
            recorder.Enqueue(new SpawnResidentCommand("lumberjack"));
        }

        sim.Step();
        recorder.Enqueue(new AssignWorkerCommand(sawmill, 1));
        recorder.Enqueue(new AssignWorkerCommand(sawmill, 1));
        recorder.Enqueue(new SetWorkshopOrderCommand(sawmill, Workshop.Unlimited));
        sim.Step(2500);
        recorder.Enqueue(new AssignWorkerCommand(sawmill, -1));
        sim.Step(500);
        Assert.Single(WorkCrews.Of(sim.World!, sawmill));

        ReplayFile replay = ReplayFile.Parse(recorder.ToReplay().ToJson());
        Assert.Contains(replay.Commands, c => c.Command.Equals(new AssignWorkerCommand(sawmill, -1)));
        Assert.Contains(replay.Commands, c => c.Command.Equals(new SetWorkshopOrderCommand(sawmill, Workshop.Unlimited)));
        ReplayPlayer player = ReplayPlayer.Start(replay, Quiet);
        player.RunToEnd();

        Assert.Equal(sim.Tick, player.Simulation.Tick);
        Assert.Null(player.Simulation.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        Assert.Equal(sim.World!.Crews.GetEntries(), player.Simulation.World!.Crews.GetEntries());
    }
    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void ACrewIsEqualByItsMembersInOrder()
    {
        var a = new EntityId(3, 1);
        var b = new EntityId(4, 2);
        var crew = new WorkCrew([a, b]);

        Assert.True(crew == new WorkCrew([a, b]));
        Assert.True(crew != new WorkCrew([b, a]));
        Assert.True(crew.Equals((object)new WorkCrew([a, b])));
        Assert.False(crew.Equals("crew"));
        Assert.Equal(crew.GetHashCode(), new WorkCrew([a, b]).GetHashCode());
        Assert.True(crew.Contains(b));
        Assert.False(crew.Contains(EntityId.None));
        Assert.True(default(WorkCrew) == new WorkCrew([])); // an empty crew, never stored
        Assert.False(default(WorkCrew).Contains(a));
        Assert.Throws<ArgumentNullException>(() => new WorkCrew(null!));
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void AWorkshopWhoseWorkNoProfessionDoesTakesNobody()
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in Content.TestPaths.LoadDataSource().GetFiles())
        {
            source.Add(file.Path, file.Path == "professions/professions.json"
                ? file.Text.Replace("\"jobTypes\": [ \"craft\" ]", "\"jobTypes\": []", StringComparison.Ordinal)
                : file.Text);
        }

        ContentCatalog content = ContentCatalog.Load(source).Catalog!;
        Assert.False(WorkCrews.TryGetProfessionFor(content, JobKind.Craft, out _));
        (Simulation sim, _) = NewSettlement(content);
        EntityId sawmill = Build(sim, "sawmill");
        SpawnIdle(sim, "lumberjack");

        Assert.Equal(BuildResult.NotAWorkplace, Assign(sim, sawmill).Result);
        Assert.Empty(CrewOf(sim, sawmill));
    }

    // A resident of `profession` that does only `kind` and works until it has started that job (`loaded`: with part of a
    // load in its hands, else with empty hands).
    private static EntityId SpawnBusy(Simulation sim, string profession, JobKind kind, bool loaded)
    {
        EntityId worker = Spawn(sim, profession);
        SetPriorities(sim, worker, (kind, 1));
        StepUntil(sim, () => JobOf(sim, worker) is { } job && job.Kind == kind && (loaded ? job.CarryCount > 0 && job.Phase == JobPhase.Working
            : job.CarryCount == 0), limit: 40_000);
        return worker;
    }

    // Assigned while busy elsewhere, a resident drops that work in the tick of the order: a load goes to a storage first (as
    // after any job), then the resident goes to its building; it works nowhere else on the way.
    [Theory]
    [Trait("Req", "FR-NPC-06")]
    [InlineData("farmer", true)]
    [InlineData("farmer", false)]
    [InlineData("lumberjack", true)]
    [InlineData("lumberjack", false)]
    public void ABusyResidentAssignedToAFieldGoesThereAtOnceDeliveringItsLoadFirst(string profession, bool loaded)
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        JobKind kind = profession == "farmer" ? JobKind.Farm : JobKind.Chop;
        EntityId first = kind == JobKind.Farm ? Build(sim, "field") : EntityId.None;
        EntityId worker = SpawnBusy(sim, profession, kind, loaded);
        EntityId field = Build(sim, "field", minDistance: 8);
        StepUntil(sim, () => JobOf(sim, worker) is { } job && job.Kind == kind && job.CarryCount > 0 == loaded, limit: 40_000);
        ResidentJob before = JobOf(sim, worker);
        Assert.Equal(first, before.Building); // a farmer at the first field, a lumberjack at a tree
        int stored = Stored(sim, storage, "vegetable") + Stored(sim, storage, "wood");

        Assert.Equal(BuildResult.Ok, Assign(sim, field).Result);

        Assert.Equal([worker], CrewOf(sim, field));
        ResidentJob now = JobOf(sim, worker);
        if (loaded)
        {
            // The load goes first, the whole of it, to the storage; the old target is released. (A worker that stands next
            // to the storage hands the load in and heads for the field in the same tick.)
            Assert.True(now.Kind == JobKind.Deliver || (now.Kind, now.Building) == (JobKind.Farm, field), $"{now}");
            if (now.Kind == JobKind.Deliver)
            {
                Assert.Equal((JobPhase.ToStorage, storage, before.CarryItem, before.CarryCount), (now.Phase, now.Storage, now.CarryItem, now.CarryCount));
                Assert.DoesNotContain(sim.World!.Reservations.HeldBy(worker), r => r.Target.Layer is ReservationLayer.WorkSlot or ReservationLayer.Tile);
            }

            var kinds = new HashSet<JobKind>();
            StepUntil(sim, () =>
            {
                kinds.Add(JobOf(sim, worker).Kind);
                return JobOf(sim, worker).Kind == JobKind.Farm;
            }, limit: 40_000);
            Assert.All(kinds, k => Assert.Contains(k, new[] { JobKind.Deliver, JobKind.None, JobKind.Farm }));
            Assert.Equal(stored + before.CarryCount, Stored(sim, storage, "vegetable") + Stored(sim, storage, "wood"));
            now = JobOf(sim, worker);
        }

        Assert.Equal((JobKind.Farm, field, 0), (now.Kind, now.Building, now.CarryCount));
        Assert.Contains(sim.World!.Reservations.HeldBy(worker), r => r.Target == ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, field));
        Assert.Equal(field, WorkCrews.WorkplaceOf(sim.World, worker));
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void AnAssignmentToTheBuildingAtWorkOrDuringADeliveryChangesNothingInTheRunningJob()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId field = Build(sim, "field", minDistance: 10); // a walk away from the storage
        EntityId farmer = SpawnBusy(sim, "farmer", JobKind.Farm, loaded: true);
        EntityId other = Build(sim, "field");
        Assert.Equal((field, JobPhase.Working), (JobOf(sim, farmer).Building, JobOf(sim, farmer).Phase));
        ResidentJob before = JobOf(sim, farmer);

        // Its own field: it works on (one tick of work later).
        Assert.Equal(BuildResult.Ok, Assign(sim, field).Result);
        ResidentJob now = JobOf(sim, farmer);
        Assert.Equal((JobKind.Farm, JobPhase.Working, field, before.CarryCount), (now.Kind, now.Phase, now.Building, now.CarryCount));
        Assert.True(now.WorkLeft < before.WorkLeft);

        // On its way to a storage: the delivery goes on.
        Assert.Equal(BuildResult.Ok, Assign(sim, field, -1).Result);
        StepUntil(sim, () => JobOf(sim, farmer).Kind == JobKind.Deliver, limit: 40_000);
        ResidentJob delivering = JobOf(sim, farmer);
        Assert.Equal(BuildResult.Ok, Assign(sim, other).Result);
        Assert.Equal((JobKind.Deliver, delivering.Storage, delivering.CarryCount), (JobOf(sim, farmer).Kind, JobOf(sim, farmer).Storage, JobOf(sim, farmer).CarryCount));
        StepUntil(sim, () => JobOf(sim, farmer).Kind == JobKind.Farm, limit: 40_000);
        Assert.Equal(other, JobOf(sim, farmer).Building);
        Assert.True(Stored(sim, storage, "vegetable") > 0);
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void PlusPrefersAFreeResidentToABusyOneThatIsNearer()
    {
        (Simulation sim, _) = NewSettlement();
        Build(sim, "field");
        EntityId busy = SpawnBusy(sim, "farmer", JobKind.Farm, loaded: false);
        EntityId free = SpawnIdle(sim, "farmer");
        EntityId target = Build(sim, "field", minDistance: 6);
        StepUntil(sim, () => JobOf(sim, busy).Phase == JobPhase.Working, limit: 40_000);
        Position at = sim.Positions.Get(busy);
        PutAt(sim, free, target, RingOf(sim, target, at.TileX, at.TileY) + 3);
        ResidentJob before = JobOf(sim, busy);

        Assert.Equal(BuildResult.Ok, Assign(sim, target).Result);

        Assert.Equal([free], CrewOf(sim, target));
        Assert.Equal((before.Kind, before.Building), (JobOf(sim, busy).Kind, JobOf(sim, busy).Building));

        // With nobody free left, the busy one is taken (and leaves its field at once).
        Assert.Equal(BuildResult.Ok, Assign(sim, target).Result);
        Assert.Equal([free, busy], CrewOf(sim, target));
        Assert.Equal((JobKind.Farm, target), (JobOf(sim, busy).Kind, JobOf(sim, busy).Building));
    }
}
