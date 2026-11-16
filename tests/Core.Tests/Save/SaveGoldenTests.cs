using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Economy;
using Core.Entities;
using Core.Fog;
using Core.Heroes;
using Core.Jobs;
using Core.Residents;
using Core.Save;
using Core.Sim;
using Core.Tests.Replay;
using Core.Tests.Sim;
using Core.Tiles;
using Core.WorldGen;

namespace Core.Tests.Save;

/// <summary>
/// Committed samples of every past save format version must load forever (ADR 0007). The expectations below are
/// frozen together with the file; they do not come from running today's code.
/// </summary>
public sealed class SaveGoldenTests
{
    private const string V1Sample = "save_v1.sav";
    private const string V2Sample = "save_v2.sav";
    private const string V3Sample = "save_v3.sav";
    private const string V4Sample = "save_v4.sav";
    private const string V5Sample = "save_v5.sav";
    private const string V6Sample = "save_v6.sav";
    private const string V7Sample = "save_v7.sav";
    private const string V8Sample = "save_v8.sav";
    private const string V9Sample = "save_v9.sav";
    private const string V10Sample = "save_v10.sav";
    private const string V11Sample = "save_v11.sav";
    private const string V12Sample = "save_v12.sav";
    private const string V13Sample = "save_v13.sav";
    private const string V14Sample = "save_v14.sav";
    private const string V15Sample = "save_v15.sav";
    private const string V16Sample = "save_v16.sav";
    private const string V17Sample = "save_v17.sav";
    private const string V18Sample = "save_v18.sav";
    private const string V19Sample = "save_v19.sav";
    private const string V20Sample = "save_v20.sav";
    private const string V21Sample = "save_v21.sav";
    private const string V22Sample = "save_v22.sav";
    private const string V23Sample = "save_v23.sav";
    private const string V24Sample = "save_v24.sav";

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV1SampleLoads()
    {
        CreateSampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V1Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(1, result.SourceFormatVersion);
        Assert.Equal(SaveFormat.CodecBrotliJson, result.Header!.Codec);
        Assert.Equal(0, result.Header.WorldGenVersion);
        Assert.Equal(SaveTestData.V1SampleSeed, result.Header.Seed);

        Simulation sim = result.Simulation!;
        Assert.Equal(9, sim.Tick);
        Assert.Equal(SaveTestData.V1SampleSeed, sim.Seed);
        Assert.Equal([new EntityId(1, 2), new EntityId(2, 1)], sim.Entities.Registry.AliveEntities());
        Assert.Equal(3, sim.Entities.Registry.Capacity);
        Assert.Equal(
            [new ComponentEntry<Position>(new EntityId(1, 2), new Position(7, 7)), new ComponentEntry<Position>(new EntityId(2, 1), new Position(1000, 1000))],
            sim.Positions.GetEntries());
        Assert.Equal(8, sim.NextCommandSequence);
        Assert.Equal(
            [new PendingCommand(10, 6, new SpawnMarkerCommand(new Position(11, -22))), new PendingCommand(10, 7, new DestroyEntityCommand(new EntityId(2, 1)))],
            sim.PendingCommands);

        // RNG: AI advanced once, combat twice, the rest untouched.
        var fresh = new RngStreams(SaveTestData.V1SampleSeed);
        fresh[RngStreamId.Ai].NextUInt64();
        fresh[RngStreamId.Combat].NextUInt64();
        fresh[RngStreamId.Combat].NextUInt64();
        Assert.Equal(fresh.GetStates(), sim.Rng.GetStates());

        // And it keeps running: the pending spawn reuses slot 0 with generation 2.
        sim.Step();
        Assert.Equal([new EntityId(0, 2), new EntityId(1, 2)], sim.Entities.Registry.AliveEntities());

        // v1 -> v2: a core simulation without a world, Normal difficulty, no fog.
        Assert.Null(sim.World);
        Assert.Equal(Difficulty.Normal, sim.Difficulty);
        Assert.Equal(
            [Simulation.CalendarHashName, Simulation.RngHashName, Simulation.EntitiesHashName, Simulation.ComponentsHashName, Simulation.CommandsHashName],
            sim.ComputeHashes().Entries.Select(e => e.Name));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV1SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutMigrations = SaveGame.Read(GoldenFiles.ReadBytes(V1Sample), SimTestData.Real, null, []);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutMigrations.Error!.Kind);
        Assert.Contains("v1 to v2", withoutMigrations.Error.Message, StringComparison.Ordinal);
    }

    // The first format with a world. The map is regenerated from the seed, so this sample also guards the world
    // generator: if it fails with WorldGenMismatch, the generator or data/worldgen changed without a version bump.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-SAVE-05")]
    [Trait("Req", "FR-WORLD-06")]
    public void SaveV2SampleLoads()
    {
        CreateV2SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V2Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(2, result.SourceFormatVersion);
        Assert.Equal(8, result.Header!.WorldGenVersion);
        Assert.Equal(SaveTestData.V2SampleSeed, result.Header.Seed);

        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(4, sim.Tick);
        Assert.Equal(Difficulty.Hard, sim.Difficulty);
        Assert.Equal(SaveTestData.V2SampleMapSize, world.Size);
        Assert.Equal(V2Frozen.MapHash, ContentHash.Format(world.MapHash));
        Assert.Equal(new StartPoint(V2Frozen.StartX, V2Frozen.StartY), world.Map.Start);
        Assert.Equal([new EntityId(0, 1), new EntityId(1, 1)], sim.Entities.Registry.AliveEntities());
        Assert.Equal([new ComponentEntry<Revealer>(new EntityId(0, 1), new Revealer(RevealerKind.Hero))], world.Revealers.GetEntries());
        Assert.Equal(
            [
                new ComponentEntry<Position>(new EntityId(0, 1), Simulation.TileCenter(V2Frozen.StartX + 3, V2Frozen.StartY)),
                new ComponentEntry<Position>(new EntityId(1, 1), Position.FromTile(5, 6)),
            ],
            sim.Positions.GetEntries());
        Assert.Equal(V2Frozen.Counts, world.Fog.CountStates());
        Assert.Equal(FogState.Visible, world.Fog.GetState(V2Frozen.StartX + 3, V2Frozen.StartY));
        Assert.Equal(
            [new PendingCommand(5, 1, new RevealAllCommand()), new PendingCommand(5, 2, new SpawnMarkerCommand(Position.FromTile(1, 1)))],
            sim.PendingCommands);

        // v2 -> v3: the start marker (the hero revealer) becomes the hero with default data; no tile changes.
        Assert.Equal(new EntityId(0, 1), world.HeroEntity);
        Assert.Equal(Hero.FromBalance(SimTestData.Real.Hero), world.Heroes.Get(world.HeroEntity));
        Assert.Equal(Inventory.Create(SimTestData.Real.Hero), world.Inventories.Get(world.HeroEntity));
        Assert.Equal(Mover.Idle, world.Movers.Get(world.HeroEntity));
        Assert.Single(world.Heroes.GetEntries());
        Assert.Equal(TileChangesState.Empty.Resources, world.Tiles.CaptureState().Resources);
        Assert.Equal(0, world.Tiles.OccupiedTiles);

        // It keeps running: the pending reveal explores everything.
        sim.Step();
        FogCounts after = world.Fog.CountStates();
        Assert.Equal(0, after.Unknown);
        Assert.Equal(V2Frozen.Counts.Visible, after.Visible);

        // The upgraded game saves as the current format and loads back identically.
        byte[] current = SaveGame.ToBytes(sim);
        SaveLoadResult again = SaveGame.Read(current, SimTestData.Real);
        Assert.Equal(SaveFormat.CurrentVersion, again.SourceFormatVersion);
        Assert.Equal(current, SaveGame.ToBytes(again.Simulation!));

        // The hero of an upgraded game takes orders.
        sim.Enqueue(new MoveHeroCommand(V2Frozen.StartX, V2Frozen.StartY));
        sim.Step(20);
        Assert.Equal(Simulation.TileCenter(V2Frozen.StartX, V2Frozen.StartY), sim.Positions.Get(world.HeroEntity));
        Assert.Equal(HeroStopReason.Arrived, world.Heroes.Get(world.HeroEntity).LastStop);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV2SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutV3 = SaveGame.Read(GoldenFiles.ReadBytes(V2Sample), SimTestData.Real, null, [new SaveMigrationV1ToV2()]);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutV3.Error!.Kind);
        Assert.Contains("v2 to v3", withoutV3.Error.Message, StringComparison.Ordinal);
    }

    // The first format with the hero (stats, path, inventory), buildings and tile changes (gathered stock, occupancy).
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-HERO-01")]
    [Trait("Req", "FR-WORLD-05")]
    [Trait("Req", "FR-BUILD-02")]
    public void SaveV3SampleLoads()
    {
        CreateV3SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V3Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(3, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V3SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V3Frozen.Tick, sim.Tick);
        Assert.Equal(Difficulty.Peaceful, sim.Difficulty);
        Assert.Equal(V3Frozen.MapHash, ContentHash.Format(world.MapHash));

        EntityId heroEntity = world.HeroEntity;
        Assert.Equal(new EntityId(0, 1), heroEntity);
        Hero hero = world.Heroes.Get(heroEntity);
        Assert.Equal(HeroActivity.Walking, hero.Activity);
        Assert.Equal(HeroOrderResult.Accepted, hero.LastOrder);
        Assert.Equal(V3Frozen.Stamina, hero.Stamina);
        Mover mover = world.Movers.Get(heroEntity);
        Assert.True(mover.Sprint);
        Assert.Equal(7, mover.Path.Count);
        Assert.Equal(0, mover.StepIndex);
        Assert.Equal(SimTestData.Real.Hero.SprintPermille, mover.StepProgress);
        Assert.Equal(V3Frozen.Goal, mover.Goal);

        Inventory inventory = world.Inventories.Get(heroEntity);
        Assert.True(SimTestData.Real.TryGetId("wood", out DefId wood));
        Assert.True(SimTestData.Real.TryGetId("berries", out DefId berries));
        Assert.Equal(40 - 5 - 20 + V3Frozen.Gathered, inventory.Count(wood)); // campfire and house paid
        Assert.Equal(7, inventory.Count(berries));
        Assert.Equal(2, inventory.UsedStacks);

        Assert.Equal(1, world.Tiles.ChangedResourceTiles);
        Assert.Equal(V3Frozen.TreeStock, world.Tiles.GetEffectiveAmount(V3Frozen.TreeX, V3Frozen.TreeY));
        Assert.True(SimTestData.Real.TryGetId("campfire", out DefId campfire));
        Assert.True(SimTestData.Real.TryGetId("house", out DefId house));
        Assert.Equal(
            [
                new ComponentEntry<Building>(new EntityId(1, 1), new Building(campfire, 1, BuildingState.Active, 0, V3Frozen.CampfireX, V3Frozen.CampfireY, 0, -1, -1, -1, 1)),
                new ComponentEntry<Building>(new EntityId(2, 1), new Building(house, 1, BuildingState.Constructing, V3Frozen.HouseTicksLeft, V3Frozen.HouseX, V3Frozen.HouseY, 0, -1, -1, -1, 1)),
            ],
            world.Buildings.GetEntries());
        Assert.Equal(new EntityId(1, 1), world.Tiles.GetOccupant(V3Frozen.CampfireX, V3Frozen.CampfireY));
        Assert.Equal(new EntityId(2, 1), world.Tiles.GetOccupant(V3Frozen.HouseX + 1, V3Frozen.HouseY + 1));
        Assert.Equal(5, world.Tiles.OccupiedTiles);
        Assert.Equal([new PendingCommand(V3Frozen.Tick + 1, V3Frozen.PendingSequence, new GatherCommand(V3Frozen.TreeX, V3Frozen.TreeY))], sim.PendingCommands);

        // v3 -> v4: no residents, the first era reached.
        Assert.Equal(0, world.Residents.Count);
        Assert.Equal("camp", SimTestData.Real.Get(world.ReachedEra).Id);
        Assert.Equal("camp", Construction.CurrentEra(sim).Id);

        // It keeps running: the pending order sends the hero back to the tree, which it gathers again; the house gets built.
        Heroes.HeroTestWorld.StepUntil(sim, () => world.Tiles.GetEffectiveAmount(V3Frozen.TreeX, V3Frozen.TreeY) < V3Frozen.TreeStock);
        Assert.Equal(HeroActivity.Gathering, world.Heroes.Get(heroEntity).Activity);
        Heroes.HeroTestWorld.StepUntil(sim, () => world.Buildings.Get(new EntityId(2, 1)).State == BuildingState.Active);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV3SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutV4 = SaveGame.Read(GoldenFiles.ReadBytes(V3Sample), SimTestData.Real, null, [new SaveMigrationV1ToV2(), new SaveMigrationV2ToV3()]);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutV4.Error!.Kind);
        Assert.Contains("v3 to v4", withoutV4.Error.Message, StringComparison.Ordinal);
    }

    // The first format with residents (name, profession, skills, home, state, priorities), the reached era, jobs,
    // reservations, field outputs, storage filters and the food state.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-NPC-01")]
    [Trait("Req", "FR-NPC-02")]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-NPC-07")]
    [Trait("Req", "FR-ECO-01")]
    public void SaveV4SampleLoads()
    {
        CreateV4SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V4Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(4, result.SourceFormatVersion);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V4Frozen.Tick, sim.Tick);
        Assert.Equal(V4Frozen.MapHash, ContentHash.Format(world.MapHash));
        Assert.Equal("village", SimTestData.Real.Get(world.ReachedEra).Id); // four residents
        Assert.Equal(4, Construction.SettlementPopulation(sim));

        var house1 = new EntityId(2, 1);
        var house2 = new EntityId(3, 1);
        var storage = new EntityId(4, 1);
        var field = new EntityId(5, 1);
        (string Name, string Profession, int[] Skills, EntityId Home, Core.Residents.ResidentState State)[] expected =
        [
            ("Osric", "blacksmith", [3, 6, 0, 0, 4, 2, 4, 2, 3, 0, 3, 2], house1, Core.Residents.ResidentState.Idle),
            ("Loris", "lumberjack", [1, 5, 5, 0, 6, 3, 4, 0, 4, 4, 0, 4], house1, Core.Residents.ResidentState.Working),
            ("Merrin", "farmer", [5, 2, 6, 6, 5, 1, 4, 3, 1, 2, 0, 0], house2, Core.Residents.ResidentState.Working),
            ("Wilmer", "lumberjack", [5, 5, 0, 2, 6, 6, 5, 2, 2, 0, 6, 6], house2, Core.Residents.ResidentState.Arriving), // v4 -> v5: was a carrier
        ];
        EntityId[] residents = [new EntityId(6, 1), new EntityId(7, 1), new EntityId(8, 1), new EntityId(9, 1)];
        Assert.Equal(residents, world.Residents.Entities.ToArray());
        Assert.Equal(expected, world.Residents.Values.ToArray().Select(r => (Core.Residents.ResidentRules.NameOf(sim.Content, r),
            sim.Content.Get(r.Profession).Id, r.Skills.ToArray(), r.Home, r.State)));
        Assert.Equal(default, world.Residents.Get(residents[0]).Priorities); // the smith was told to do nothing
        // v4 -> v5: the haul priorities are gone; the carrier's chop and plant are at 1, so it has a lumberjack's defaults.
        Assert.All(world.Residents.Values.ToArray()[1..], r => Assert.Equal(WorkPriorities.ForProfession(sim.Content.Get<ProfessionDef>(r.Profession)), r.Priorities));

        // Jobs: the lumberjack works its tree with a partial load, the farmer works the field; their targets are reserved.
        Assert.True(SimTestData.Real.TryGetId("wood", out DefId wood));
        Assert.Equal(new ResidentJob(JobKind.None, JobPhase.None, EntityId.None, -1, EntityId.None, -1, 0, default, 0, V4Frozen.SmithThinks, V4Frozen.SmithIdleLooks),
            world.Jobs.Get(residents[0])); // the smith has nothing to do: it looks less and less often
        Assert.Equal(new ResidentJob(JobKind.Chop, JobPhase.Working, EntityId.None, V4Frozen.Tree, EntityId.None, V4Frozen.Tree, V4Frozen.ChopLeft, wood, V4Frozen.Carried,
            V4Frozen.LumberjackThought), world.Jobs.Get(residents[1]));
        Assert.Equal(new ResidentJob(JobKind.Farm, JobPhase.Working, field, -1, EntityId.None, V4Frozen.FieldTile, V4Frozen.FarmLeft, default, 0,
            V4Frozen.FarmerThought), world.Jobs.Get(residents[2]));
        Assert.Equal(
            [
                new Reservation(ReservationTarget.OfTile(V4Frozen.Tree), residents[1], default, 1),
                new Reservation(ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, field), residents[2], default, 1),
            ],
            world.Reservations.Reservations);
        Assert.Empty(world.Reservations.Bans);
        // v4 -> v5: the field's waiting output (V4Frozen.FieldOutput vegetables) is dropped with the store.
        Assert.DoesNotContain(sim.Entities.Stores, store => store.Name == "work_output");
        Assert.Equal([new ComponentEntry<StorageFilter>(storage, new StorageFilter(0b0111))], world.StorageFilters.GetEntries());
        Assert.Equal(V4Frozen.StoredWood, world.Inventories.Get(storage).Count(wood));
        Assert.Equal((0, GameWorld.NoLeaveDay), (world.DaysWithoutFood, world.LastLeaveDay));
        Assert.Equal(new Revealer(RevealerKind.Villager), world.Revealers.Get(residents[3]));

        // Flora: the sample's own stump and sapling (at the slower gathering of MVP wave 1 the lumberjack has not felled a
        // tree yet); the residents' walks.
        Assert.Equal(
            [(41, 4, FloraState.Stump, V4Frozen.Tick), (4, 33, FloraState.Sapling, V4Frozen.Tick)],
            new[] { (41, 4), (4, 33) }.Select(t => (t.Item1, t.Item2, world.Tiles.GetFlora(t.Item1, t.Item2), world.Tiles.GetFloraTick(t.Item1, t.Item2))));
        Assert.Equal(2, world.Tiles.FloraTiles);
        Assert.Equal((V4Frozen.WalkedTiles, 0, 0), (world.Tiles.WalkedTiles, world.Tiles.TrailTiles, world.Tiles.RoadTiles));
        Assert.Equal(V4Frozen.WalkSum, Enumerable.Range(0, 64 * 64).Sum(i => world.Tiles.GetWalkCounter(i % 64, i / 64)));

        Mover walk = world.Movers.Get(residents[3]);
        Assert.True(walk.IsMoving);
        Assert.Equal(V4Frozen.NewcomerGoal, walk.Goal);
        Assert.Equal([new PendingCommand(V4Frozen.Tick + 1, V4Frozen.PendingSequence, new SpawnResidentCommand("farmer"))], sim.PendingCommands);

        // It keeps running: the pending spawn makes five residents; the newcomer reaches the campfire and goes to work;
        // the lumberjack hands its load in.
        sim.Step();
        Assert.Equal(5, Construction.SettlementPopulation(sim));
        Heroes.HeroTestWorld.StepUntil(sim, () => world.Residents.Get(residents[3]).State != Core.Residents.ResidentState.Arriving);
        Position at = sim.Positions.Get(residents[3]);
        Assert.Equal(1, AgentMovement.Distance(at.TileX, at.TileY, V4Frozen.CampfireX, V4Frozen.CampfireY));
        Heroes.HeroTestWorld.StepUntil(sim, () => world.Inventories.Get(storage).Count(wood) > V4Frozen.StoredWood);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV4SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutV5 = SaveGame.Read(GoldenFiles.ReadBytes(V4Sample), SimTestData.Real, null,
            [new SaveMigrationV1ToV2(), new SaveMigrationV2ToV3(), new SaveMigrationV3ToV4()]);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutV5.Error!.Kind);
        Assert.Contains("v4 to v5", withoutV5.Error.Message, StringComparison.Ordinal);
    }

    // The first format where farmers carry their own harvest (no field output, no carriers, the deliver job).
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-NPC-05")]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-ECO-01")]
    public void SaveV5SampleLoads()
    {
        CreateV5SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V5Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(5, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V5SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V5Frozen.Tick, sim.Tick);
        Assert.Equal(V5Frozen.MapHash, ContentHash.Format(world.MapHash));

        var storage = new EntityId(3, 1);
        var field = new EntityId(4, 1);
        EntityId[] residents = [new EntityId(5, 1), new EntityId(6, 1), new EntityId(7, 1)];
        Assert.Equal(residents, world.Residents.Entities.ToArray());
        Assert.Equal(["farmer", "lumberjack", "farmer"], world.Residents.Values.ToArray().Select(r => sim.Content.Get(r.Profession).Id));
        Assert.All(world.Residents.Values.ToArray(), r => Assert.Equal(WorkPriorities.ForProfession(sim.Content.Get<ProfessionDef>(r.Profession)), r.Priorities));

        // A farmer mid-cycle with two cycles of vegetables in its load, holding a work slot of the field.
        Assert.True(SimTestData.Real.TryGetId("vegetable", out DefId vegetable));
        Assert.Equal(new ResidentJob(JobKind.Farm, JobPhase.Working, field, -1, EntityId.None, V5Frozen.FarmerGoal, V5Frozen.FarmLeft, vegetable,
            V5Frozen.FarmerLoad, V5Frozen.FarmerThought), world.Jobs.Get(residents[V5Frozen.Farmer]));
        Assert.Contains(world.Reservations.Reservations, r => r == new Reservation(ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, field),
            residents[V5Frozen.Farmer], default, 1));
        Assert.Equal((JobKind.Farm, JobPhase.Working, vegetable, V5Frozen.OtherFarmerLoad), (world.Jobs.Get(residents[2]).Kind,
            world.Jobs.Get(residents[2]).Phase, world.Jobs.Get(residents[2]).CarryItem, world.Jobs.Get(residents[2]).CarryCount)); // one cycle in
        Assert.Equal(2, world.Reservations.HolderCount(ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, field)));
        Assert.Equal(V5Frozen.StoredVegetables, world.Inventories.Get(storage).Count(vegetable));
        Assert.Equal([new PendingCommand(V5Frozen.Tick + 1, V5Frozen.PendingSequence, new SpawnResidentCommand("stonemason"))], sim.PendingCommands);

        // It keeps running: the farmer fills its load, delivers it and goes back to the field.
        Heroes.HeroTestWorld.StepUntil(sim, () => world.Jobs.Get(residents[V5Frozen.Farmer]).Kind == JobKind.Deliver, limit: 100_000);
        Heroes.HeroTestWorld.StepUntil(sim, () => world.Inventories.Get(storage).Count(vegetable) > V5Frozen.StoredVegetables, limit: 100_000);
        Assert.Equal(4, Construction.SettlementPopulation(sim));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV5SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutV6 = SaveGame.Read(GoldenFiles.ReadBytes(V5Sample), SimTestData.Real, null,
            [new SaveMigrationV1ToV2(), new SaveMigrationV2ToV3(), new SaveMigrationV3ToV4(), new SaveMigrationV4ToV5()]);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutV6.Error!.Kind);
        Assert.Contains("v5 to v6", withoutV6.Error.Message, StringComparison.Ordinal);
    }

    // The first format with workshops (order, input buffer), the craft job and stock reservations, pastures (work bonus)
    // and mines (the mine job; their stock lives in the tiles, which earlier formats already hold).
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-02")]
    public void SaveV6SampleLoads()
    {
        CreateV6SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V6Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(6, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V6SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V6Frozen.Tick, sim.Tick);
        Assert.Equal(V6Frozen.MapHash, ContentHash.Format(world.MapHash));

        var storage = new EntityId(3, 1);
        var sawmill = new EntityId(4, 1);
        var pasture = new EntityId(5, 1);
        EntityId[] residents = [new EntityId(6, 1), new EntityId(7, 1), new EntityId(8, 1)];
        Assert.Equal(residents, world.Residents.Entities.ToArray());
        Assert.Equal(["lumberjack", "farmer", "craftsman"], world.Residents.Values.ToArray().Select(r => sim.Content.Get(r.Profession).Id));
        Assert.All(world.Residents.Values.ToArray(), r => Assert.Equal(WorkPriorities.ForProfession(sim.Content.Get<ProfessionDef>(r.Profession)), r.Priorities));

        // The sawmill made one board of the order of three; one input set waits for the cycle that has just begun.
        Assert.True(SimTestData.Real.TryGetId("wood", out DefId wood));
        Assert.True(SimTestData.Real.TryGetId("lumber", out DefId lumber));
        Assert.True(SimTestData.Real.TryGetId("recipe_lumber", out DefId recipe));
        Workshop shop = world.Workshops.Get(sawmill);
        Assert.Equal((recipe, 3, 2, V6Frozen.BufferWood), (shop.Recipe, shop.Ordered, shop.Remaining, shop.Buffer.Count(wood)));
        Assert.Equal(new ResidentJob(JobKind.Craft, JobPhase.Working, sawmill, -1, EntityId.None, V6Frozen.CraftsmanGoal, V6Frozen.CycleLeft, lumber, 1,
            V6Frozen.CraftsmanThought), world.Jobs.Get(residents[2]));
        Assert.Contains(new Reservation(ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, sawmill), residents[2], default, 1), world.Reservations.Reservations);

        // v7 -> v8 (P-42): the pasture the farmer worked (two cycles of wool in its load, V6Frozen.FarmerWool) is gone with
        // its tiles, its bonus and its work slot; the entity slot is free with the next generation. The farmer has no job
        // and no load (the wool is gone too) and looks for work at the save's tick.
        Assert.False(world.Buildings.Has(pasture));
        Assert.False(sim.Entities.IsAlive(pasture));
        Assert.Equal(pasture.Generation + 1, sim.Entities.Registry.GetState().Generations[pasture.Index]);
        Assert.Equal([new EntityId(1, 1), new EntityId(2, 1), storage, sawmill], world.Buildings.Entities.ToArray());
        Assert.Equal(world.Buildings.Values.ToArray().Sum(b => FootprintArea(sim, b)), world.Tiles.OccupiedTiles);
        Assert.Equal(ResidentJob.Idle(V6Frozen.Tick), world.Jobs.Get(residents[1]));
        Assert.Equal(Core.Residents.ResidentState.Idle, world.Residents.Get(residents[1]).State);
        Assert.Empty(world.Reservations.HeldBy(residents[1]));
        Assert.False(SimTestData.Real.TryGetId("wool", out _));
        Assert.False(SimTestData.Real.TryGetId("pasture", out _));
        Assert.DoesNotContain(sim.Entities.Stores, store => store.Name == "work_bonus");
        Assert.Equal(V6Frozen.StoredWood, world.Inventories.Get(storage).Count(wood));
        Assert.Equal([new PendingCommand(V6Frozen.Tick + 1, V6Frozen.PendingSequence, new SetWorkshopOrderCommand(sawmill, 5))], sim.PendingCommands);

        // It keeps running: the new order of five (the running cycle counts towards it) is made from the stored wood and
        // the wood the lumberjack brings; the board in the load at the save is delivered with them.
        sim.Step();
        Assert.Equal((5, 5), (world.Workshops.Get(sawmill).Ordered, world.Workshops.Get(sawmill).Remaining));
        Heroes.HeroTestWorld.StepUntil(sim, () => world.Inventories.Get(storage).Count(lumber) == 6, limit: 100_000);
        Assert.Equal((5L, 0), (world.Ledger.Get(LedgerFlow.Produced, lumber), world.Workshops.Get(sawmill).Remaining)); // the ledger starts at the load
    }

    // Tiles a building occupies now (its footprint; both footprints while it moves).
    private static int FootprintArea(Simulation sim, Building building)
    {
        BuildingDef def = Construction.DefOf(sim.Content, building);
        (int width, int height) = Construction.FootprintOf(def, building.Rotation);
        (int targetWidth, int targetHeight) = building.State == BuildingState.Moving ? Construction.FootprintOf(def, building.TargetRotation) : (0, 0);
        return (width * height) + (targetWidth * targetHeight);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV7SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutV8 = SaveGame.Read(GoldenFiles.ReadBytes(V7Sample), SimTestData.Real, null,
            [new SaveMigrationV1ToV2(), new SaveMigrationV2ToV3(), new SaveMigrationV3ToV4(), new SaveMigrationV4ToV5(), new SaveMigrationV5ToV6(),
                new SaveMigrationV6ToV7()]);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutV8.Error!.Kind);
        Assert.Contains("v7 to v8", withoutV8.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV6SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutV7 = SaveGame.Read(GoldenFiles.ReadBytes(V6Sample), SimTestData.Real, null,
            [new SaveMigrationV1ToV2(), new SaveMigrationV2ToV3(), new SaveMigrationV3ToV4(), new SaveMigrationV4ToV5(), new SaveMigrationV5ToV6()]);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutV7.Error!.Kind);
        Assert.Contains("v6 to v7", withoutV7.Error.Message, StringComparison.Ordinal);
    }

    // The first format with assigned workers (the work crews) and unlimited workshop orders.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-ECO-02")]
    public void SaveV7SampleLoads()
    {
        CreateV7SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V7Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(7, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V7SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V7Frozen.Tick, sim.Tick);
        Assert.Equal(V7Frozen.MapHash, ContentHash.Format(world.MapHash));

        var storage = new EntityId(3, 1);
        var sawmill = new EntityId(4, 1);
        var field = new EntityId(5, 1);
        EntityId[] residents = [new EntityId(6, 1), new EntityId(7, 1), new EntityId(8, 1), new EntityId(9, 1)];
        Assert.Equal(residents, world.Residents.Entities.ToArray());
        Assert.Equal(V7Frozen.Professions, world.Residents.Values.ToArray().Select(r => sim.Content.Get(r.Profession).Id));

        // The farmer works the field, the craftsman the sawmill; each is the crew of its building.
        Assert.Equal([sawmill, field], world.Crews.Entities.ToArray());
        Assert.Equal([residents[V7Frozen.Craftsman]], WorkCrews.Of(world, sawmill));
        Assert.Equal([residents[1]], WorkCrews.Of(world, field));
        Assert.True(SimTestData.Real.TryGetId("lumber", out DefId lumber));
        Assert.True(SimTestData.Real.TryGetId("wood", out DefId wood));
        Workshop shop = world.Workshops.Get(sawmill);
        Assert.Equal((Workshop.Unlimited, Workshop.Unlimited, V7Frozen.BufferWood), (shop.Ordered, shop.Remaining, shop.Buffer.Count(wood)));
        Assert.Equal(new ResidentJob(JobKind.Craft, JobPhase.Working, sawmill, -1, EntityId.None, V7Frozen.CraftsmanGoal, V7Frozen.CycleLeft, lumber, 1,
            V7Frozen.CraftsmanThought), world.Jobs.Get(residents[V7Frozen.Craftsman]));
        Assert.Equal((JobKind.Farm, field), (world.Jobs.Get(residents[1]).Kind, world.Jobs.Get(residents[1]).Building));
        Assert.Equal([new PendingCommand(V7Frozen.Tick + 1, V7Frozen.PendingSequence, new AssignWorkerCommand(sawmill, 1))], sim.PendingCommands);

        // It keeps running: since 25.10.2026 a workshop has one worker, so the second assignment is refused (slots_full);
        // the sawmill goes on making boards from the wood brought in.
        sim.Step();
        Assert.Equal([residents[V7Frozen.Craftsman]], WorkCrews.Of(world, sawmill));
        Assert.Equal(BuildResult.SlotsFull, world.BuildingEvents[^1].Result);
        Heroes.HeroTestWorld.StepUntil(sim, () => world.Inventories.Get(storage).Count(lumber) >= 4, limit: 100_000);
        Assert.Equal(Workshop.Unlimited, world.Workshops.Get(sawmill).Remaining);
    }

    // The first format without the leather and cloth chains and the work bonus (P-42): the wheat chain with assigned
    // workers.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-ECO-02")]
    public void SaveV8SampleLoads()
    {
        CreateV8SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V8Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(8, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V8SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V8Frozen.Tick, sim.Tick);
        Assert.Equal(V8Frozen.MapHash, ContentHash.Format(world.MapHash));
        Assert.DoesNotContain(sim.Entities.Stores, store => store.Name == "work_bonus");

        var storage = new EntityId(3, 1);
        var field = new EntityId(4, 1);
        var mill = new EntityId(5, 1);
        EntityId[] residents = [new EntityId(6, 1), new EntityId(7, 1), new EntityId(8, 1), new EntityId(9, 1)];
        Assert.Equal(residents, world.Residents.Entities.ToArray());
        Assert.Equal(V8Frozen.Professions, world.Residents.Values.ToArray().Select(r => sim.Content.Get(r.Profession).Id));

        // The farmer works the wheat field, the miller the mill; each is the crew of its building.
        Assert.Equal([field, mill], world.Crews.Entities.ToArray());
        Assert.Equal([residents[0]], WorkCrews.Of(world, field));
        Assert.Equal([residents[V8Frozen.Miller]], WorkCrews.Of(world, mill));
        Assert.True(SimTestData.Real.TryGetId("wheat", out DefId wheat));
        Assert.True(SimTestData.Real.TryGetId("flour", out DefId flour));
        Workshop shop = world.Workshops.Get(mill);
        Assert.Equal((Workshop.Unlimited, Workshop.Unlimited, V8Frozen.BufferWheat), (shop.Ordered, shop.Remaining, shop.Buffer.Count(wheat)));
        Assert.Equal(new ResidentJob(JobKind.Craft, JobPhase.Working, mill, -1, EntityId.None, V8Frozen.MillerGoal, V8Frozen.CycleLeft, flour, 1,
            V8Frozen.MillerThought), world.Jobs.Get(residents[V8Frozen.Miller]));
        Assert.Equal((JobKind.Farm, JobPhase.Working, field), (world.Jobs.Get(residents[0]).Kind, world.Jobs.Get(residents[0]).Phase, world.Jobs.Get(residents[0]).Building));
        Assert.Equal(V8Frozen.StoredWheat, world.Inventories.Get(storage).Count(wheat));
        Assert.Equal([new PendingCommand(V8Frozen.Tick + 1, V8Frozen.PendingSequence, new AssignWorkerCommand(field, 1))], sim.PendingCommands);

        // It keeps running: the pending "+" finds no free laborer (wave 1b, CTRL-002: it no longer takes another trade's
        // resident), and the mill goes on grinding.
        sim.Step();
        Assert.Single(WorkCrews.Of(world, field));
        Assert.Equal((AssignWorkerCommand.KindName, BuildResult.NoFreeLaborer), (world.BuildingEvents[^1].Command, world.BuildingEvents[^1].Result));
        Heroes.HeroTestWorld.StepUntil(sim, () => world.Inventories.Get(storage).Count(flour) >= 4, limit: 100_000);
        Assert.Equal(Workshop.Unlimited, world.Workshops.Get(mill).Remaining);
    }

    // v8 -> v9 (K1): a v8 game has opened nothing and gets the loot stream a new game of its seed starts with.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-WORLD-07")]
    public void SaveV8SampleGetsNoOpenedPointsAndAFreshLootStream()
    {
        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V8Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Simulation sim = result.Simulation!;
        Assert.Equal(0, sim.World!.Pois.OpenedCount);
        Assert.Equal(new RngStreams(SaveTestData.V8SampleSeed)[RngStreamId.Loot].GetState(), sim.Rng[RngStreamId.Loot].GetState());
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV8SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutV9 = SaveGame.Read(GoldenFiles.ReadBytes(V8Sample), SimTestData.Real, null,
            [new SaveMigrationV1ToV2(), new SaveMigrationV2ToV3(), new SaveMigrationV3ToV4(), new SaveMigrationV4ToV5(), new SaveMigrationV5ToV6(),
                new SaveMigrationV6ToV7(), new SaveMigrationV7ToV8()]);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutV9.Error!.Kind);
        Assert.Contains("v8 to v9", withoutV9.Error.Message, StringComparison.Ordinal);
    }

    // The first format with opened chests and ruins (K1): one chest open, the hero on its way to the ruins.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-WORLD-07")]
    public void SaveV9SampleLoads()
    {
        CreateV9SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V9Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(9, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V9SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V9Frozen.Tick, sim.Tick);
        Assert.Equal(V9Frozen.MapHash, ContentHash.Format(world.MapHash));
        Assert.Equal([(83 * 192) + 79], world.Pois.CopyOpenedTiles());
        Assert.True(SimTestData.Real.TryGetId("gold", out DefId gold));
        // v22 (wave 1b): the chest's gold moved from the backpack into the treasury.
        Assert.Equal(0, world.Inventories.Get(world.HeroEntity).Count(gold));
        Assert.Equal(V9Frozen.ChestGold, world.Treasury);
        Hero hero = world.Heroes.Get(world.HeroEntity);
        Assert.Equal((HeroActivity.Opening, 151, 119), (hero.Activity, hero.TargetX, hero.TargetY));
        Assert.Equal(new Xoshiro256State(V9Frozen.Loot0, V9Frozen.Loot1, V9Frozen.Loot2, V9Frozen.Loot3), sim.Rng[RngStreamId.Loot].GetState());
        Assert.Equal([new PendingCommand(V9Frozen.Tick + 1, V9Frozen.PendingSequence, new OpenPointOfInterestCommand(79, 83))], sim.PendingCommands);

        // It keeps running: the second order for the chest is turned down, and the hero walks on and opens the ruins.
        sim.Step();
        Assert.Equal((HeroActivity.Opening, HeroOrderResult.AlreadyOpened), (world.Heroes.Get(world.HeroEntity).Activity, world.Heroes.Get(world.HeroEntity).LastOrder));
        Heroes.HeroTestWorld.StepUntil(sim, () => world.Pois.OpenedCount == 2, limit: 2000);
        Assert.True(world.Pois.IsOpenedAt(151, 119));
        Assert.True(world.Treasury > V9Frozen.ChestGold);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV9SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutV10 = SaveGame.Read(GoldenFiles.ReadBytes(V9Sample), SimTestData.Real, null,
            [new SaveMigrationV1ToV2(), new SaveMigrationV2ToV3(), new SaveMigrationV3ToV4(), new SaveMigrationV4ToV5(), new SaveMigrationV5ToV6(),
                new SaveMigrationV6ToV7(), new SaveMigrationV7ToV8(), new SaveMigrationV8ToV9()]);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutV10.Error!.Kind);
        Assert.Contains("v9 to v10", withoutV10.Error.Message, StringComparison.Ordinal);
    }

    // v9 -> v10 (M4 C0): a fresh raid stream, the hero gets its combatant at full health and the factions' table is set up
    // on load (C1).
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-WAR-01")]
    public void SaveV9SampleGetsEmptyWarTablesAFreshRaidStreamAndAHeroCombatant()
    {
        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V9Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(new RngStreams(SaveTestData.V9SampleSeed)[RngStreamId.Raid].GetState(), sim.Rng[RngStreamId.Raid].GetState());
        Assert.Equal(FactionsSetUpAtLoad(world), world.Factions.CaptureState());
        Assert.Equal(Core.Combat.CombatState.Empty, world.Combat.CaptureState());
        Assert.Equal([world.HeroEntity], world.Combatants.Entities.ToArray());
        Assert.True(SimTestData.Real.TryGetId("unit_hero", out DefId heroUnit));
        Assert.Equal(Core.Combat.Combatant.Fresh(heroUnit, Core.Factions.FactionIds.Player, world.Heroes.Get(world.HeroEntity).Health),
            world.Combatants.Get(world.HeroEntity));
        Assert.Equal(0, world.CombatOrders.Count + world.PartyMembers.Count + world.Durabilities.Count + world.Ladders.Count);
    }

    // v8 -> v10: every resident gets the combatant of its profession's unit (a villager's for those without one).
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-NPC-09")]
    public void SaveV8SampleResidentsGetCombatantsOnLoad()
    {
        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V8Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        GameWorld world = result.Simulation!.World!;
        Assert.Equal([world.HeroEntity, .. world.Residents.Entities.ToArray()], world.Combatants.Entities.ToArray());
        Assert.All(world.Residents.Entities.ToArray(), r =>
            Assert.Equal(("unit_villager", 40), (SimTestData.Real.Get(world.Combatants.Get(r).Unit).Id, world.Combatants.Get(r).Hp)));
    }

    // The first format of M4 (ADR 0014 е): a guard, an archer and a farmer with their combatants, M4 commands pending.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-WAR-01")]
    public void SaveV10SampleLoads()
    {
        CreateV10SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V10Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(10, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V10SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V10Frozen.Tick, sim.Tick);
        Assert.Equal(V10Frozen.MapHash, ContentHash.Format(world.MapHash));
        EntityId[] residents = world.Residents.Entities.ToArray();
        Assert.Equal(V10Frozen.Residents, residents.Select(r => r.Index));
        Assert.Equal(["guard", "archer", "farmer"], world.Residents.Values.ToArray().Select(r => sim.Content.Get(r.Profession).Id));
        Assert.Equal([world.HeroEntity, .. residents], world.Combatants.Entities.ToArray());
        Assert.Equal([("unit_hero", 100), ("unit_guard", 60), ("unit_archer", 50), ("unit_villager", 40)],
            world.Combatants.Values.ToArray().Select(c => (sim.Content.Get(c.Unit).Id, c.Hp)));
        Assert.Equal(FactionsSetUpAtLoad(world), world.Factions.CaptureState());
        Assert.Equal(Core.Combat.CombatState.Empty, world.Combat.CaptureState());
        Assert.Equal(new RngStreams(SaveTestData.V10SampleSeed)[RngStreamId.Raid].GetState(), sim.Rng[RngStreamId.Raid].GetState());
        Assert.Equal(
            [
                new PendingCommand(V10Frozen.Tick + 1, V10Frozen.PendingSequence, new SetAlarmCommand(true)),
                new PendingCommand(V10Frozen.Tick + 1, V10Frozen.PendingSequence + 1,
                    new CommandMoveCommand(new UnitSelection([residents[0], residents[1]]), V10Frozen.HeroX, V10Frozen.HeroY)),
                new PendingCommand(V10Frozen.Tick + 1, V10Frozen.PendingSequence + 2, new DevRelationCommand("orc", -10)),
            ],
            sim.PendingCommands);

        // It keeps running and saves the same again.
        sim.Step(5);
        Assert.Empty(sim.PendingCommands);
        byte[] again = SaveGame.ToBytes(sim);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, SimTestData.Real).Simulation!));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV10SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutV11 = SaveGame.Read(GoldenFiles.ReadBytes(V10Sample), SimTestData.Real, null,
            [.. SaveMigrations.All.Where(m => m.FromVersion != 10)]);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutV11.Error!.Kind);
        Assert.Contains("v10 to v11", withoutV11.Error.Message, StringComparison.Ordinal);
    }

    // v10 -> v11 (24.10.2026): the guard and the archer of the sample train and do nothing else, the farmer keeps its
    // priorities; nobody has trained or remembers a profession, no garrison has an order, nobody is called to arms.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-NPC-09")]
    public void SaveV10SampleSoldiersTrainAfterTheMigration()
    {
        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V10Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Resident[] residents = world.Residents.Values.ToArray();
        Assert.Equal(["guard", "archer", "farmer"], residents.Select(r => sim.Content.Get(r.Profession).Id));
        foreach (Resident soldier in residents.Take(2))
        {
            Assert.All(JobKinds.WorkTypes, k => Assert.Equal(k == JobKind.Train ? 1 : 0, soldier.Priorities.Get(k)));
        }

        Assert.True(sim.Content.TryGet("farmer", out Core.Content.ProfessionDef farmer));
        Assert.Equal(WorkPriorities.ForProfession(farmer), residents[2].Priorities);
        Assert.All(residents, r => Assert.Equal((default(DefId), 0), (r.FormerProfession, r.TrainCycles)));
        Assert.Equal(0, world.GarrisonOrders.Count);
        Assert.False(world.Combat.Alarm.CallToArms);
    }

    // Soldiers training at a barracks that recruits by itself, three defence commands pending (24.10.2026).
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-NPC-09")]
    public void SaveV11SampleLoads()
    {
        CreateV11SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V11Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(11, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V11SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V11Frozen.Tick, sim.Tick);
        Assert.Equal(V11Frozen.MapHash, ContentHash.Format(world.MapHash));
        var barracks = new EntityId(V11Frozen.Barracks, 1);
        Assert.Equal("barracks", Construction.DefOf(sim.Content, world.Buildings.Get(barracks)).Id);
        Assert.Equal(new GarrisonOrder(2, true), world.GarrisonOrders.Get(barracks));
        EntityId[] crew = [.. WorkCrews.Of(world, barracks)];
        Assert.Equal(V11Frozen.Crew, crew.Select(c => c.Index));
        Assert.True(sim.Content.TryGetId("farmer", out DefId farmer));
        Assert.True(sim.Content.TryGetId("guard", out DefId guard));
        for (int i = 0; i < crew.Length; i++)
        {
            Resident soldier = world.Residents.Get(crew[i]);
            Assert.Equal((guard, farmer, 1), (soldier.Profession, soldier.FormerProfession, soldier.TrainCycles));
            Assert.Equal((JobKind.Train, JobPhase.Working, V11Frozen.WorkLeft[i]), (world.Jobs.Get(crew[i]).Kind, world.Jobs.Get(crew[i]).Phase, world.Jobs.Get(crew[i]).WorkLeft));
        }

        Assert.False(world.Combat.Alarm.On);
        Assert.Equal(
            [
                new PendingCommand(V11Frozen.Tick + 1, V11Frozen.PendingSequence, new CallToArmsCommand(true)),
                new PendingCommand(V11Frozen.Tick + 1, V11Frozen.PendingSequence + 1, new SetGarrisonCommand(barracks, 1, false)),
                new PendingCommand(V11Frozen.Tick + 1, V11Frozen.PendingSequence + 2, new AssignWorkerCommand(barracks, 1)),
            ],
            sim.PendingCommands);

        // It keeps running: everyone to the defence (the soldiers stop training). Since 25.10.2026 nobody is ever disbanded,
        // so the lower target is refused and the crew stays, and since wave 2 (BUG-2) the barracks recruits nobody while the
        // alarm is on; it saves the same again.
        sim.Step(5);
        Assert.Empty(sim.PendingCommands);
        Assert.True(world.Combat.Alarm is { On: true, CallToArms: true });
        Assert.Equal(crew, WorkCrews.Of(world, barracks));
        Assert.Equal((guard, farmer, 1), (world.Residents.Get(crew[1]).Profession, world.Residents.Get(crew[1]).FormerProfession, world.Residents.Get(crew[1]).TrainCycles));
        Assert.Equal(new GarrisonOrder(2, true), world.GarrisonOrders.Get(barracks));
        Assert.Equal(1, world.Residents.Get(crew[0]).TrainCycles);
        Assert.Contains(world.BuildingEvents, e => e.Command == SetGarrisonCommand.KindName && e.Result == BuildResult.NoDisband);
        Assert.Contains(world.BuildingEvents, e => e.Command == AssignWorkerCommand.KindName && e.Result == BuildResult.RecruitInAlarm);
        Assert.All(world.Residents.Entities.ToArray(), r => Assert.NotEqual(JobKind.Train, world.Jobs.Get(r).Kind));
        byte[] again = SaveGame.ToBytes(sim);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, SimTestData.Real).Simulation!));
    }

    // Frozen together with save_v11.sav (values read once from the generated file on 24.10.2026, never from today's code).
    private static class V11Frozen
    {
        public const long Tick = 1270;
        public const string MapHash = "533c6b72f2153764";
        public const long PendingSequence = 10;
        public const int Barracks = 6;                       // the town hall took the campfire's slot (#1v2)
        public static readonly int[] Crew = [4, 5];          // two of the four farmers (#2..#5), in the order they joined
        public static readonly int[] WorkLeft = [500_000, 504_000]; // thousandths of a tick left in their second cycle
    }

    private static void CreateV11SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V11Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 11)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV11Sample()));
        }
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV11SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutV12 = SaveGame.Read(GoldenFiles.ReadBytes(V11Sample), SimTestData.Real, null,
            [.. SaveMigrations.All.Where(m => m.FromVersion != 11)]);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutV12.Error!.Kind);
        Assert.Contains("v11 to v12", withoutV12.Error.Message, StringComparison.Ordinal);
    }

    // A lumberjack planting the sapling it owes for its first felled tree, its stump, a young tree; planting set to 0 and a
    // second lumberjack pending (P-70, 24.10.2026).
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-WORLD-04")]
    public void SaveV12SampleLoads()
    {
        CreateV12SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V12Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(12, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V12SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V12Frozen.Tick, sim.Tick);
        Assert.Equal(V12Frozen.MapHash, ContentHash.Format(world.MapHash));
        var lumberjack = new EntityId(V12Frozen.Lumberjack, 1);
        ResidentJob job = world.Jobs.Get(lumberjack);
        Assert.Equal((JobKind.Plant, JobPhase.Working, V12Frozen.PlantTile, 1, V12Frozen.FelledTile),
            (job.Kind, job.Phase, job.TargetTile, job.FelledTrees, job.ReplantTile));
        int size = world.Size;
        Assert.Equal((FloraState.Stump, V12Frozen.FelledTick), (world.Tiles.GetFlora(V12Frozen.FelledTile % size, V12Frozen.FelledTile / size),
            world.Tiles.GetFloraTick(V12Frozen.FelledTile % size, V12Frozen.FelledTile / size)));
        Assert.Equal((FloraState.Young, V12Frozen.SaplingTick), (world.Tiles.GetFlora(V12Frozen.SaplingX, V12Frozen.SaplingY),
            world.Tiles.GetFloraTick(V12Frozen.SaplingX, V12Frozen.SaplingY)));
        Assert.Equal(
            [
                new PendingCommand(V12Frozen.Tick + 1, V12Frozen.PendingSequence, new SetWorkPriorityCommand(lumberjack, "plant", 0)),
                new PendingCommand(V12Frozen.Tick + 1, V12Frozen.PendingSequence + 1, new SpawnResidentCommand("lumberjack")),
            ],
            sim.PendingCommands);

        // It keeps running: the planting ends unplanted, the debt stays and the lumberjack fells again, the stump goes
        // exactly a day after its felling, and it saves the same again.
        sim.Step();
        Assert.Equal((JobKind.Chop, 1), (world.Jobs.Get(lumberjack).Kind, world.Jobs.Get(lumberjack).FelledTrees));
        Assert.Equal(FloraState.None, world.Tiles.GetFlora(V12Frozen.PlantTile % size, V12Frozen.PlantTile / size));
        Residents.ResidentTestWorld.StepTo(sim, V12Frozen.FelledTick + sim.Calendar.TicksPerDay - 1);
        Assert.Equal(FloraState.Stump, world.Tiles.GetFlora(V12Frozen.FelledTile % size, V12Frozen.FelledTile / size));
        sim.Step();
        Assert.Equal(FloraState.None, world.Tiles.GetFlora(V12Frozen.FelledTile % size, V12Frozen.FelledTile / size));
        byte[] again = SaveGame.ToBytes(sim);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, SimTestData.Real).Simulation!));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV12SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutV13 = SaveGame.Read(GoldenFiles.ReadBytes(V12Sample), SimTestData.Real, null,
            [.. SaveMigrations.All.Where(m => m.FromVersion != 12)]);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutV13.Error!.Kind);
        Assert.Contains("v12 to v13", withoutV13.Error.Message, StringComparison.Ordinal);
    }

    // The gathering toggles (wood and berries off) and a sawmill making bows, wood on again and boards again pending
    // (economy wave A, 24.10.2026, P-76, P-77).
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-ECO-02")]
    public void SaveV13SampleLoads()
    {
        CreateV13SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V13Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(13, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V13SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V13Frozen.Tick, sim.Tick);
        Assert.Equal(V13Frozen.MapHash, ContentHash.Format(world.MapHash));
        // v22 (wave 1b): the toggles became holds; wood off is hold 0, berries alone off leave the food limit at its default.
        Assert.Equal(0, world.StockHolds[sim.Content.Labor.LimitIndexOf("wood")]);
        Assert.Equal(sim.Content.Labor.StockLimits[sim.Content.Labor.LimitIndexOf("food")].Hold, world.StockHolds[sim.Content.Labor.LimitIndexOf("food")]);
        var sawmill = new EntityId(V13Frozen.Sawmill, 1);
        Workshop shop = world.Workshops.Get(sawmill);
        // The bow moved to the forge (27.10.2026): the sawmill makes boards again from the load, without an order.
        Assert.Equal(("recipe_lumber", 0, 0), (sim.Content.Get(shop.Recipe).Id, shop.Ordered, shop.Remaining));
        var lumberjack = new EntityId(V13Frozen.Lumberjack, 1);
        Assert.Equal(JobKind.Quarry, world.Jobs.Get(lumberjack).Kind); // no wood to chop: its fallback work
        Assert.Equal(StorageRefusal.None, JobBoard.IdleRefusal(sim, lumberjack));
        Assert.Equal(
            [
                new PendingCommand(V13Frozen.Tick + 1, V13Frozen.PendingSequence, new SetStockLimitCommand("wood", -1)),
                new PendingCommand(V13Frozen.Tick + 1, V13Frozen.PendingSequence + 1, new SetWorkshopRecipeCommand(sawmill, "recipe_lumber")),
            ],
            sim.PendingCommands);

        // It keeps running: wood is on again (no limit), the sawmill makes boards, the lumberjack chops again; it saves the same again.
        sim.Step();
        Assert.Equal(-1, world.StockHolds[sim.Content.Labor.LimitIndexOf("wood")]);
        Assert.Equal(("recipe_lumber", 0), (sim.Content.Get(world.Workshops.Get(sawmill).Recipe).Id, world.Workshops.Get(sawmill).Ordered));
        Jobs.JobTestWorld.StepUntil(sim, () => world.Jobs.Get(lumberjack).Kind == JobKind.Chop, 5000);
        byte[] again = SaveGame.ToBytes(sim);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, SimTestData.Real).Simulation!));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV13SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutV14 = SaveGame.Read(GoldenFiles.ReadBytes(V13Sample), SimTestData.Real, null,
            [.. SaveMigrations.All.Where(m => m.FromVersion != 13)]);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutV14.Error!.Kind);
        Assert.Contains("v13 to v14", withoutV14.Error.Message, StringComparison.Ordinal);
    }

    // The army of wave 2 (25.10.2026): a swordsman and an archer recruited by choice into a barracks, the archer at a post
    // of the player, squads 1 and 3; squad 1 cleared and the archer released pending.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "FR-NPC-09")]
    public void SaveV14SampleLoads()
    {
        CreateV14SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V14Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(14, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V14SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V14Frozen.Tick, sim.Tick);
        Assert.Equal(V14Frozen.MapHash, ContentHash.Format(world.MapHash));
        var barracks = new EntityId(V14Frozen.Barracks, 1);
        var swordsman = new EntityId(V14Frozen.Swordsman, 1);
        var archer = new EntityId(V14Frozen.Archer, 1);
        Assert.Equal([swordsman, archer], WorkCrews.Of(world, barracks));
        Assert.Equal(("guard", "archer"), (sim.Content.Get(world.Residents.Get(swordsman).Profession).Id, sim.Content.Get(world.Residents.Get(archer).Profession).Id));
        Assert.Equal([(1, swordsman), (3, archer)], Core.Combat.Squads.Of(sim).Select(s => (s.Number, s.Members.Single())));
        Core.Combat.CombatOrder post = world.CombatOrders.Get(archer);
        Assert.Equal((Core.Combat.CombatOrderKind.Hold, true), (post.Kind, post.ByPlayer));
        Assert.Equal(
            [
                new PendingCommand(V14Frozen.Tick + 1, V14Frozen.PendingSequence, new ClearSquadCommand(1)),
                new PendingCommand(V14Frozen.Tick + 1, V14Frozen.PendingSequence + 1, new CommandReleaseCommand(new UnitSelection([archer]))),
            ],
            sim.PendingCommands);

        // It keeps running: squad 1 is forgotten, the archer drills again; it saves the same again.
        sim.Step();
        Assert.Equal([3], Core.Combat.Squads.Of(sim).Select(s => s.Number));
        Assert.False(world.CombatOrders.Has(archer));
        Jobs.JobTestWorld.StepUntil(sim, () => world.Jobs.Get(archer).Kind == JobKind.Train, 2000);
        byte[] again = SaveGame.ToBytes(sim);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, SimTestData.Real).Simulation!));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV14SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutV15 = SaveGame.Read(GoldenFiles.ReadBytes(V14Sample), SimTestData.Real, null,
            [.. SaveMigrations.All.Where(m => m.FromVersion != 14)]);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutV15.Error!.Kind);
        Assert.Contains("v14 to v15", withoutV15.Error.Message, StringComparison.Ordinal);
    }

    // Workshops and craftsmen (25.10.2026): a sawmill upgraded to level 2 with its one craftsman running a cycle; a second
    // worker and the craftsman's chopping pending (both refused).
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-NPC-07")]
    public void SaveV15SampleLoads()
    {
        CreateV15SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V15Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(15, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V15SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V15Frozen.Tick, sim.Tick);
        Assert.Equal(V15Frozen.MapHash, ContentHash.Format(world.MapHash));
        var sawmill = new EntityId(V15Frozen.Sawmill, 1);
        var craftsman = new EntityId(V15Frozen.Craftsman, 1);
        Assert.Equal((2, BuildingState.Active), (world.Buildings.Get(sawmill).Level, world.Buildings.Get(sawmill).State));
        Assert.Equal([craftsman], WorkCrews.Of(world, sawmill));
        Assert.Equal(default(WorkPriorities).With(JobKind.Craft, 1), world.Residents.Get(craftsman).Priorities);
        Assert.Equal((JobKind.Craft, JobPhase.Working, sawmill), (world.Jobs.Get(craftsman).Kind, world.Jobs.Get(craftsman).Phase, world.Jobs.Get(craftsman).Building));
        Assert.Equal(
            [
                new PendingCommand(V15Frozen.Tick + 1, V15Frozen.PendingSequence, new AssignWorkerCommand(sawmill, 1)),
                new PendingCommand(V15Frozen.Tick + 1, V15Frozen.PendingSequence + 1, new SetWorkPriorityCommand(craftsman, "chop", 1)),
            ],
            sim.PendingCommands);

        // It keeps running: both commands are refused, the cycle runs at level 2's speed; it saves the same again.
        int before = world.Jobs.Get(craftsman).WorkLeft;
        sim.Step();
        Assert.Equal([craftsman], WorkCrews.Of(world, sawmill));
        Assert.Equal(0, world.Residents.Get(craftsman).Priorities.Get(JobKind.Chop));
        int crafting = Array.IndexOf([.. SkillNames.All], "crafting");
        Assert.Equal(WorkshopRules.SpeedPermille(JobBoard.SkillSpeedPermille(sim, world.Residents.Get(craftsman), crafting), 150),
            before - world.Jobs.Get(craftsman).WorkLeft);
        byte[] again = SaveGame.ToBytes(sim);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, SimTestData.Real).Simulation!));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV15SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutV16 = SaveGame.Read(GoldenFiles.ReadBytes(V15Sample), SimTestData.Real, null,
            [.. SaveMigrations.All.Where(m => m.FromVersion != 15)]);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutV16.Error!.Kind);
        Assert.Contains("v15 to v16", withoutV16.Error.Message, StringComparison.Ordinal);
    }

    // The barracks keeps a place and the outpost's haul (27.10.2026): a swordsman of the barracks sent to haul the outpost's
    // ore (walking to it), its archer up the tower (its place in the barracks kept); "−" on the tower and one more hauler pending.
    // Format v17 (28.10.2026): the v16 -> v17 migration drops the swordsman's haul outpost and the pending send_haulers; the
    // swordsman no longer serves the outpost, so its haul ends on the first tick and the ore stays in the outpost.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-BUILD-10")]
    public void SaveV16SampleLoads()
    {
        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V16Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(16, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V16SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V16Frozen.Tick, sim.Tick);
        Assert.Equal(V16Frozen.MapHash, ContentHash.Format(world.MapHash));
        var barracks = new EntityId(V16Frozen.Barracks, 1);
        var tower = new EntityId(V16Frozen.Tower, 1);
        var outpost = new EntityId(V16Frozen.Outpost, 1);
        var swordsman = new EntityId(V16Frozen.Swordsman, 1);
        var archer = new EntityId(V16Frozen.Archer, 1);
        Assert.Equal([swordsman], WorkCrews.Of(world, barracks));
        Assert.Equal([archer], WorkCrews.Of(world, tower));
        Assert.Equal((barracks, barracks), (world.Residents.Get(swordsman).HomeBarracks, world.Residents.Get(archer).HomeBarracks));
        Assert.Equal((2, 1), (JobBoard.GarrisonCount(sim, barracks), JobBoard.GarrisonCount(sim, tower)));
        ResidentJob haul = world.Jobs.Get(swordsman);
        Assert.Equal((JobKind.Haul, JobPhase.ToSource, outpost, 0), (haul.Kind, haul.Phase, haul.Building, haul.CarryCount));
        Assert.True(Storages.IsAvailableStorage(sim, haul.Storage));
        Assert.Equal(25, Jobs.JobTestWorld.Stored(sim, outpost, "ore"));
        Assert.Equal(
            [
                new PendingCommand(V16Frozen.Tick + 1, V16Frozen.PendingSequence, new AssignWorkerCommand(tower, -1)),
            ],
            sim.PendingCommands);

        // It keeps running: the archer goes home to the barracks; wave 4 (SIM-009): the outpost has no soldier of its own, so the
        // swordsman of the barracks is its convoy's escort and its haul goes on with its reservations; it saves the same again.
        sim.Step();
        Assert.Equal([swordsman, archer], WorkCrews.Of(world, barracks));
        Assert.Empty(WorkCrews.Of(world, tower));
        Assert.Equal(swordsman, JobRules.BarracksEscortOf(sim, world, outpost));
        Assert.Equal((JobKind.Haul, outpost), (world.Jobs.Get(swordsman).Kind, world.Jobs.Get(swordsman).Building));
        Assert.NotEmpty(world.Reservations.HeldBy(swordsman));
        byte[] again = SaveGame.ToBytes(sim);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, SimTestData.Real).Simulation!));
    }

    // Frozen together with save_v16.sav (values read once from the generated file on 27.10.2026, never from today's code).
    private static class V16Frozen
    {
        public const long Tick = 206;
        public const string MapHash = "3d17eb601e2afbd8";
        public const long PendingSequence = 10;
        public const int Barracks = 3;           // after the hero, the campfire and the storage
        public const int Tower = 4;
        public const int Outpost = 5;
        public const int Swordsman = 6;
        public const int Archer = 7;
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV16SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutV17 = SaveGame.Read(GoldenFiles.ReadBytes(V16Sample), SimTestData.Real, null,
            [.. SaveMigrations.All.Where(m => m.FromVersion != 16)]);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutV17.Error!.Kind);
        Assert.Contains("v16 to v17", withoutV17.Error.Message, StringComparison.Ordinal);
    }

    // The outpost's convoy, no haulers from a barracks (28.10.2026): the swordsman of the barracks serves the outpost and
    // walks to it for its first load, the archer stands on the tower (both keep their places in the barracks); "−" on the
    // tower and on the outpost pending.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-BUILD-10")]
    public void SaveV17SampleLoads()
    {
        CreateV17SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V17Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(17, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V17SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V17Frozen.Tick, sim.Tick);
        Assert.Equal(V17Frozen.MapHash, ContentHash.Format(world.MapHash));
        var barracks = new EntityId(V17Frozen.Barracks, 1);
        var tower = new EntityId(V17Frozen.Tower, 1);
        var outpost = new EntityId(V17Frozen.Outpost, 1);
        var swordsman = new EntityId(V17Frozen.Swordsman, 1);
        var archer = new EntityId(V17Frozen.Archer, 1);
        Assert.Empty(WorkCrews.Of(world, barracks));
        Assert.Equal([archer], WorkCrews.Of(world, tower));
        Assert.Equal([swordsman], WorkCrews.Of(world, outpost));
        Assert.Equal((barracks, barracks), (world.Residents.Get(swordsman).HomeBarracks, world.Residents.Get(archer).HomeBarracks));
        Assert.Equal(2, JobBoard.GarrisonCount(sim, barracks));
        ResidentJob haul = world.Jobs.Get(swordsman);
        Assert.Equal((JobKind.Haul, JobPhase.ToSource, outpost, 0), (haul.Kind, haul.Phase, haul.Building, haul.CarryCount));
        Assert.True(Storages.IsAvailableStorage(sim, haul.Storage));
        Assert.Equal(25, Jobs.JobTestWorld.Stored(sim, outpost, "ore"));
        Assert.Equal(
            [
                new PendingCommand(V17Frozen.Tick + 1, V17Frozen.PendingSequence, new AssignWorkerCommand(tower, -1)),
                new PendingCommand(V17Frozen.Tick + 1, V17Frozen.PendingSequence + 1, new AssignWorkerCommand(outpost, -1)),
            ],
            sim.PendingCommands);

        // It keeps running: both soldiers go home to the barracks; wave 4 (SIM-009): the outpost is left without a soldier of its
        // own, so the swordsman goes on with its haul as the escort of the convoy from the barracks; it saves the same again.
        sim.Step();
        Assert.Equal([swordsman, archer], WorkCrews.Of(world, barracks).OrderBy(e => e.Index).ToArray());
        Assert.Empty(WorkCrews.Of(world, tower));
        Assert.Empty(WorkCrews.Of(world, outpost));
        Assert.Equal(swordsman, JobRules.BarracksEscortOf(sim, world, outpost));
        Assert.Equal((JobKind.Haul, outpost), (world.Jobs.Get(swordsman).Kind, world.Jobs.Get(swordsman).Building));
        Assert.NotEmpty(world.Reservations.HeldBy(swordsman));
        byte[] again = SaveGame.ToBytes(sim);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, SimTestData.Real).Simulation!));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV17SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutV18 = SaveGame.Read(GoldenFiles.ReadBytes(V17Sample), SimTestData.Real, null,
            [.. SaveMigrations.All.Where(m => m.FromVersion != 17)]);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutV18.Error!.Kind);
        Assert.Contains("v17 to v18", withoutV18.Error.Message, StringComparison.Ordinal);
    }

    // The v17 -> v18 migration gives the v17 sample a table without caravans; its first caravan follows the trade data.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-ECO-07")]
    public void SaveV17SampleGetsNoCaravansAndTheFirstOnTheTradeDay()
    {
        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V17Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Core.Factions.FactionTable table = result.Simulation!.World!.Factions;
        Assert.Empty(table.Caravans);
        Assert.Equal((1, -1L, -1L, 0), (table.NextCaravanId, table.NextCaravanTick, table.TradeBonusDay, table.TradeBonusCount));
        Assert.Equal((long)SimTestData.Real.Trade.FirstCaravanDay * result.Simulation.Calendar.TicksPerDay,
            Core.Trade.CaravanRules.NextDepartureTick(result.Simulation));
    }

    // Caravans and trade (M5 slice C2): a caravan stands at the storage with a blacksmith left for hire after the player bought
    // wood, sold boards and hired the healer; buy 5 stone, hire the blacksmith and sell 1 board are pending.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-07")]
    [Trait("Req", "FR-NPC-14")]
    public void SaveV18SampleLoads()
    {
        CreateV18SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V18Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(18, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V18SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V18Frozen.Tick, sim.Tick);
        Assert.Equal(V18Frozen.MapHash, ContentHash.Format(world.MapHash));
        var storage = new EntityId(V18Frozen.Storage, 1);
        var healer = new EntityId(V18Frozen.Healer, 1);
        Core.Trade.CaravanRecord caravan = Assert.Single(world.Factions.Caravans);
        Assert.Equal((1, Core.Trade.CaravanState.Standing, V18Frozen.Village, V18Frozen.CaravanTile, V18Frozen.LeaveTick, V18Frozen.Purse),
            (caravan.Id, caravan.State, caravan.Source, caravan.Tile, caravan.LeaveTick, caravan.Purse));
        Assert.Equal([Jobs.JobTestWorld.Item(sim, "blacksmith")], caravan.Specialists);
        Assert.Equal(50, caravan.StockOf(Jobs.JobTestWorld.Item(sim, "wood")));
        Assert.Equal("healer", sim.Content.Get(world.Residents.Get(healer).Profession).Id);
        Assert.Equal((V18Frozen.Gold, 10, 0), (Jobs.JobTestWorld.Stored(sim, storage, "gold"), Jobs.JobTestWorld.Stored(sim, storage, "wood"),
            Jobs.JobTestWorld.Stored(sim, storage, "lumber")));
        Assert.Equal((V18Frozen.Day, 2), (world.Factions.TradeBonusDay, world.Factions.TradeBonusCount));
        Assert.Equal(22, Core.Factions.RelationRules.Get(sim, Core.Factions.FactionIds.Player, War.RaidTestWorld.Human));
        Assert.Equal(
            [
                new PendingCommand(V18Frozen.Tick + 1, V18Frozen.PendingSequence, new TradeBuyCommand("stone", 5)),
                new PendingCommand(V18Frozen.Tick + 1, V18Frozen.PendingSequence + 1, new HireSpecialistCommand("blacksmith")),
                new PendingCommand(V18Frozen.Tick + 1, V18Frozen.PendingSequence + 2, new TradeSellCommand("lumber", 1)),
            ],
            sim.PendingCommands);

        // It keeps running: the stone is bought (the third deal of the day moves no relation), the blacksmith is too dear now,
        // no board is left to sell; the caravan leaves on its tick; it saves the same again.
        long before = world.LastTradeEventSequence;
        sim.Step();
        Assert.Equal(
            [(Core.Trade.TradeEventKind.Bought, ""), (Core.Trade.TradeEventKind.Refused, "no_gold"), (Core.Trade.TradeEventKind.Refused, "no_items")],
            world.TradeEvents.Where(e => e.Sequence > before).Select(e => (e.Kind, e.Reason)));
        Assert.Equal(5, Jobs.JobTestWorld.Stored(sim, storage, "stone"));
        Assert.Equal(22, Core.Factions.RelationRules.Get(sim, Core.Factions.FactionIds.Player, War.RaidTestWorld.Human));
        byte[] again = SaveGame.ToBytes(sim);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, SimTestData.Real).Simulation!));
        sim.Step((int)(V18Frozen.LeaveTick - sim.Tick));
        Assert.Empty(world.Factions.Caravans);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV18SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutV19 = SaveGame.Read(GoldenFiles.ReadBytes(V18Sample), SimTestData.Real, null,
            [.. SaveMigrations.All.Where(m => m.FromVersion != 18)]);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutV19.Error!.Kind);
        Assert.Contains("v18 to v19", withoutV19.Error.Message, StringComparison.Ordinal);
    }

    // The v18 -> v19 migration gives the v18 sample a table without market records: every town has its full stock.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-ECO-07")]
    public void SaveV18SampleGetsNoMarkets()
    {
        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V18Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Empty(result.Simulation!.World!.Factions.Markets);
    }

    // Human towns and trade in town (M5 slice C3): a human village stands on the map with its garrison and peaceful figures;
    // the hero at its market bought 10 bread and sold 20 boards; buy 5 wood is pending.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-07")]
    [Trait("Req", "FR-WAR-09")]
    public void SaveV19SampleLoads()
    {
        CreateV19SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V19Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(19, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V19SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V19Frozen.Tick, sim.Tick);
        Assert.Equal(V19Frozen.MapHash, ContentHash.Format(world.MapHash));
        var storage = new EntityId(V19Frozen.Storage, 1);
        Assert.True(Core.Factions.StrategicSettlements.TryGet(world, V19Frozen.Town, out Core.Factions.SettlementRecord town));
        Assert.Equal(Core.Factions.SettlementState.Active, town.State);
        Assert.Equal(V19Frozen.Buildings, Core.Factions.SettlementMaterializer.BuildingsOf(world, town.Id).Count);
        Assert.Equal(V19Frozen.Civilians, Core.Factions.SettlementMaterializer.CiviliansOf(sim, world, town).Count);
        Core.Trade.MarketRecord market = Assert.Single(world.Factions.Markets);
        Assert.Equal((V19Frozen.Town, V19Frozen.Day, V19Frozen.Purse), (market.Settlement, market.Day, market.Purse));
        Assert.Equal((V19Frozen.Gold, 10, 0), (Jobs.JobTestWorld.Stored(sim, storage, "gold"), Jobs.JobTestWorld.Stored(sim, storage, "bread"),
            Jobs.JobTestWorld.Stored(sim, storage, "lumber")));
        Assert.Equal([new PendingCommand(V19Frozen.Tick + 1, V19Frozen.PendingSequence, new TradeBuyCommand("wood", 5))], sim.PendingCommands);

        // It keeps running: the wood is bought from the town's market (the hero still stands at it); it saves the same again.
        long before = world.LastTradeEventSequence;
        sim.Step();
        Core.Trade.TradeEvent bought = Assert.Single(world.TradeEvents, e => e.Sequence > before);
        Assert.Equal((Core.Trade.TradeEventKind.Bought, V19Frozen.Town), (bought.Kind, bought.Settlement));
        Assert.Equal(5, Jobs.JobTestWorld.Stored(sim, storage, "wood"));
        byte[] again = SaveGame.ToBytes(sim);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, SimTestData.Real).Simulation!));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV19SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutV20 = SaveGame.Read(GoldenFiles.ReadBytes(V19Sample), SimTestData.Real, null,
            [.. SaveMigrations.All.Where(m => m.FromVersion != 19)]);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutV20.Error!.Kind);
        Assert.Contains("v19 to v20", withoutV20.Error.Message, StringComparison.Ordinal);
    }

    // The v19 -> v20 migration gives the v19 sample no specialist records: its village has the full stock of its level, and the
    // specialist hired there in v19 counted against nobody.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-NPC-14")]
    public void SaveV19SampleGetsNoSpecialistRecords()
    {
        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V19Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        GameWorld world = result.Simulation!.World!;
        Assert.Empty(world.Factions.Specialists);
        Assert.True(Core.Factions.StrategicSettlements.TryGet(world, V19Frozen.Town, out Core.Factions.SettlementRecord town));
        Assert.True(SimTestData.Real.TryGetId("healer", out Core.Content.DefId healer));
        Assert.Equal(2, Core.Factions.SettlementSpecialists.CountOf(result.Simulation, town, healer));
    }

    // Poaching (M5 slice C4): a human town (level 1) stands on the map; the hero at its market poached a healer; poach a
    // blacksmith is pending.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-NPC-14")]
    [Trait("Req", "FR-FAC-04")]
    public void SaveV20SampleLoads()
    {
        CreateV20SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V20Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(20, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V20SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V20Frozen.Tick, sim.Tick);
        Assert.Equal(V20Frozen.MapHash, ContentHash.Format(world.MapHash));
        var storage = new EntityId(V20Frozen.Storage, 1);
        Assert.True(Core.Factions.StrategicSettlements.TryGet(world, V20Frozen.Town, out Core.Factions.SettlementRecord town));
        Assert.Equal((Core.Factions.SettlementState.Active, 1), (town.State, town.Level));
        Core.Factions.SpecialistRecord record = Assert.Single(world.Factions.Specialists);
        Assert.Equal(V20Frozen.Town, record.Settlement);
        Assert.Equal([V20Frozen.PoachTick], record.PoachTicks);
        Assert.Equal(V20Frozen.RefillTick, record.RefillTick);
        Assert.True(SimTestData.Real.TryGetId("healer", out Core.Content.DefId healer));
        Assert.True(SimTestData.Real.TryGetId("blacksmith", out Core.Content.DefId blacksmith));
        Assert.Equal((2, 3), (Core.Factions.SettlementSpecialists.CountOf(sim, town, healer), Core.Factions.SettlementSpecialists.CountOf(sim, town, blacksmith)));
        Assert.Equal(V20Frozen.Gold, Jobs.JobTestWorld.Stored(sim, storage, "gold"));
        Assert.Equal([new PendingCommand(V20Frozen.Tick + 1, V20Frozen.PendingSequence, new PoachCommand("blacksmith"))], sim.PendingCommands);

        // It keeps running: the blacksmith is poached at the raised price (wave 4, ECO-040: 200 × 70 % × 125 %), and since wave 6 the humans
        // are friends (20 at the start, −5 for the first poaching: still at least friendlyMin 10), so for the friend's discount less
        // (× 75 %, rounded down once); it saves the same again.
        Assert.True(Core.Factions.FriendPerks.IsFriend(sim, town.Faction));
        long before = world.LastTradeEventSequence;
        sim.Step();
        Core.Trade.TradeEvent poached = Assert.Single(world.TradeEvents, e => e.Sequence > before);
        Assert.Equal((Core.Trade.TradeEventKind.Poached, V20Frozen.Town, 131), (poached.Kind, poached.Settlement, poached.Gold));
        Assert.Equal(2, Core.Factions.SettlementSpecialists.CountOf(sim, town, blacksmith));
        byte[] again = SaveGame.ToBytes(sim);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, SimTestData.Real).Simulation!));
    }

    // Frozen together with save_v20.sav (values read once from the generated file on 29.10.2026, never from today's code).
    private static class V20Frozen
    {
        public const long Tick = 331;
        public const string MapHash = "c95ee8ff66600156";
        public const long PendingSequence = 6;
        public const int Storage = 2;           // after the hero and the campfire
        public const int Town = 2;
        public const long PoachTick = 302;
        public const long RefillTick = 90302;   // ten days later
        public const int Gold = 700;            // 1000 - 300 (healer: 150 × 2)
    }

    private static void CreateV20SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V20Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 20)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV20Sample()));
        }
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV20SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutV21 = SaveGame.Read(GoldenFiles.ReadBytes(V20Sample), SimTestData.Real, null,
            [.. SaveMigrations.All.Where(m => m.FromVersion != 20)]);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutV21.Error!.Kind);
        Assert.Contains("v20 to v21", withoutV21.Error.Message, StringComparison.Ordinal);
    }

    // The v20 -> v21 migration gives the v20 sample no travelling party: its hero stands at the town's market as before.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-WORLD-16")]
    public void SaveV20SampleGetsNoTravel()
    {
        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V20Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        GameWorld world = result.Simulation!.World!;
        Assert.Null(world.Factions.Travel);
        Assert.NotEqual(HeroActivity.Travelling, world.Heroes.Get(world.HeroEntity).Activity);
    }

    // Travel across the world map (M5 slice C5): the hero and a guard are on their way; travel_cancel is pending.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-WORLD-16")]
    public void SaveV21SampleLoads()
    {
        CreateV21SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V21Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(21, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V21SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V21Frozen.Tick, sim.Tick);
        Assert.Equal(V21Frozen.MapHash, ContentHash.Format(world.MapHash));
        Core.Travel.TravelRecord travel = world.Factions.Travel!;
        var guard = new EntityId(V21Frozen.Guard, 1);
        Assert.Equal((V21Frozen.StartTick, V21Frozen.ArriveTick, V21Frozen.StartTile, V21Frozen.TargetTile),
            (travel.StartTick, travel.ArriveTick, travel.StartTile, travel.TargetTile));
        Assert.Equal([world.HeroEntity, guard], travel.Members);
        Assert.Equal(HeroActivity.Travelling, world.Heroes.Get(world.HeroEntity).Activity);
        Assert.Equal(ResidentState.Travelling, world.Residents.Get(guard).State);
        Assert.Equal([new PendingCommand(V21Frozen.Tick + 1, V21Frozen.PendingSequence, new TravelCancelCommand())], sim.PendingCommands);

        // It keeps running: the travel is cancelled at the reached point of the route; it saves the same again.
        long before = world.LastTravelEventSequence;
        sim.Step();
        Core.Travel.TravelEvent cancelled = Assert.Single(world.TravelEvents, e => e.Sequence > before);
        Assert.Equal(Core.Travel.TravelEventKind.Cancelled, cancelled.Kind);
        Assert.Null(world.Factions.Travel);
        Assert.Equal(HeroActivity.Idle, world.Heroes.Get(world.HeroEntity).Activity);
        byte[] again = SaveGame.ToBytes(sim);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, SimTestData.Real).Simulation!));
    }

    // v22 (wave 1b, frame K-1): the treasury, the stock limits, the wants and a yard load and keep going; the pending commands
    // change the limits, the wants and the field's crew.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-06")]
    public void SaveV22SampleLoads()
    {
        CreateV22SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V22Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(22, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V22SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V22Frozen.Tick, sim.Tick);
        Assert.Equal(V22Frozen.MapHash, ContentHash.Format(world.MapHash));
        Assert.Equal(120, world.Treasury);
        Assert.Equal(60, world.StockHolds[sim.Content.Labor.LimitIndexOf("wood")]);
        Assert.Equal(1, world.Wants[sim.Content.Labor.WantIndexOf("farmer")]);
        var storage = new EntityId(V22Frozen.Storage, 1);
        Assert.Equal(V22Frozen.YardStone, world.YardCount(storage, sim.Content.TryGetId("stone", out DefId stone) ? stone : default));
        // The laborer better at farming took the wanted farmer's trade; the other one helped to build.
        Assert.Equal(["builder", "lumberjack", "farmer"], world.Residents.Values.ToArray().Select(r => sim.Content.Get(r.Profession).Id));
        Assert.Equal(3, sim.PendingCommands.Count);

        // It keeps running: the lumberjack goes to the field as a farmer, the lumberjacks' want stays (a trade the player took
        // somebody from is filled up from the laborers), so the laborer becomes the lumberjack — wood is further below its limit
        // than stone, which fills the storage — before a stonemason; it saves the same again.
        sim.Step();
        Assert.Equal(0, world.StockHolds[sim.Content.Labor.LimitIndexOf("ore")]);
        Assert.Equal(["lumberjack", "farmer", "farmer"], world.Residents.Values.ToArray().Select(r => sim.Content.Get(r.Profession).Id));
        Assert.Contains(world.ResidentEvents, e => e.Kind == ResidentEventKind.ProfessionChanged && e.Change == ProfessionChange.Picked);
        byte[] again = SaveGame.ToBytes(sim);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, SimTestData.Real).Simulation!));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV22SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutV23 = SaveGame.Read(GoldenFiles.ReadBytes(V22Sample), SimTestData.Real, null,
            [.. SaveMigrations.All.Where(m => m.FromVersion != 22)]);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutV23.Error!.Kind);
        Assert.Contains("v22 to v23", withoutV23.Error.Message, StringComparison.Ordinal);
    }

    // The v22 -> v23 migration (frame K-2) gives the v22 sample's factions the defaults: no adaptation, no might, no tribute, no
    // captive, nothing burning; its state hash is the one it had before the frame (the v23 part enters the hash only when used).
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-WAR-05")]
    public void SaveV22SampleGetsTheDefaultsOfTheWarFrame()
    {
        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V22Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        GameWorld world = result.Simulation!.World!;
        Assert.All(world.Factions.States, st => Assert.Equal((1000, 0, -1L), (st.AdaptPermille, st.TributePerDay, st.TributeSinceTick)));
        Assert.All(world.Factions.Settlements, st => Assert.Equal((0, -1L), (st.Might, st.RazedUntilTick)));
        Assert.Empty(world.Factions.Captives);
        Assert.Equal(Core.Factions.FactionTable.FirstCaptiveId, world.Factions.NextCaptiveId);
        Assert.Empty(world.Combat.Burning);
    }

    // v23 (wave 2, frame K-2): a raid of the model V1-C retreats with loot after its first fallen; its habit, fallen, losses and
    // loot, the faction's adaptation and the camp's might load and keep going; it saves the same again.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-WAR-05")]
    public void SaveV23SampleLoads()
    {
        CreateV23SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V23Sample), SimTestData.NoFirstRaidFloor);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(23, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V23SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V23Frozen.Tick, sim.Tick);
        Assert.Equal(V23Frozen.MapHash, ContentHash.Format(world.MapHash));
        Core.Factions.PartyRecord party = Assert.Single(world.Factions.Parties);
        Assert.Equal(Core.Factions.PartyState.Retreating, party.State);
        Assert.Equal(V23Frozen.Habit, party.Habit);
        Assert.Equal(V23Frozen.Fallen, Core.Raids.RaidParty.CountOf(party.FallenList));
        Assert.Equal(1050, world.Factions.States.First(st => st.Faction == War.RaidTestWorld.Orc).AdaptPermille);
        Assert.Equal(12, world.Factions.Settlements.Single().Might);
        Assert.Contains(Core.Raids.RaidTactics.MembersOf(world, party.Id), m => world.Inventories.TryGet(m, out Core.Heroes.Inventory pack) && pack.UsedStacks > 0);
        Assert.Single(sim.PendingCommands);

        // It keeps running: the raiders walk off with their loot; it saves the same again.
        sim.Step(20);
        byte[] again = SaveGame.ToBytes(sim);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, SimTestData.NoFirstRaidFloor).Simulation!));
    }

    // The shipped chain without the v23 -> v24 step (frame K-3) cannot read the v23 sample.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV23SampleIsUpgradedByTheShippedMigrationOnly()
    {
        SaveLoadResult withoutV24 = SaveGame.Read(GoldenFiles.ReadBytes(V23Sample), SimTestData.NoFirstRaidFloor, null,
            [.. SaveMigrations.All.Where(m => m.FromVersion != 23)]);

        Assert.Equal(SaveErrorKind.MissingMigration, withoutV24.Error!.Kind);
        Assert.Contains("v23 to v24", withoutV24.Error.Message, StringComparison.Ordinal);
    }

    // The v23 -> v24 migration (frame K-3) gives the v23 sample a chief with nothing earned: level 1, no talent, no gear, no
    // blueprint, nothing on the forge, no captive waiting, no wound, the party's frame at its defaults; the chief enters the state
    // hash only once it is used.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-HERO-05")]
    public void SaveV23SampleGetsAChiefWithNothingEarned()
    {
        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V23Sample), SimTestData.NoFirstRaidFloor);

        Assert.True(result.Succeeded, result.Error?.Message);
        Simulation sim = result.Simulation!;
        Assert.True(sim.World!.Chief.IsDefault);
        Assert.Equal(1, Core.Heroes.ChiefRules.Level(sim));
        Assert.Empty(Core.Heroes.GearRules.Worn(sim));
        Assert.Equal(Core.Heroes.ChiefState.DefaultMode, sim.World.Chief.Mode);

        // A body that has the chief already is not a v23 body.
        System.Text.Json.Nodes.JsonObject header = [];
        System.Text.Json.Nodes.JsonObject body = new() { ["chief"] = new System.Text.Json.Nodes.JsonObject() };
        Assert.Throws<InvalidOperationException>(() => SaveMigrations.All.Single(m => m.FromVersion == 23).Migrate(header, body));
    }

    // v25 (iteration 2, wave 3b-1): the sample is the chief's game of v24 saved in the format with squads as entities; it loads
    // without a migration, keeps the chief and runs on; it saves the same again.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveV25SampleLoads()
    {
        CreateV25SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V25Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(25, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V24SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        Assert.Equal(V25Frozen.Tick, sim.Tick);
        Assert.Equal(V25Frozen.MapHash, ContentHash.Format(sim.World!.MapHash));
        Assert.True(sim.World.Chief.Fame >= 160);

        sim.Step(20);
        byte[] again = SaveGame.ToBytes(sim);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, SimTestData.Real).Simulation!));
    }

    private const string V25Sample = "save_v25.sav";

    // Frozen together with save_v25.sav (values read once from the generated file on 16.11.2026, never from today's code).
    private static class V25Frozen
    {
        public const long Tick = 397;
        public const string MapHash = "19b0114fc36d854f";
    }

    private static void CreateV25SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V25Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 25)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV25Sample()));
        }
    }

    // v24 (wave 5a, frame K-3 «вождь»): the chief's fame, talents, worn gear and armory, blueprint, forge order, waiting captive and
    // wound load and keep going; the pending talent is chosen after the load; it saves the same again.
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-HERO-05")]
    public void SaveV24SampleLoads()
    {
        CreateV24SampleIfMissing();

        SaveLoadResult result = SaveGame.Read(GoldenFiles.ReadBytes(V24Sample), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(24, result.SourceFormatVersion);
        Assert.Equal(SaveTestData.V24SampleSeed, result.Header!.Seed);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        Assert.Equal(V24Frozen.Tick, sim.Tick);
        Assert.Equal(V24Frozen.MapHash, ContentHash.Format(world.MapHash));
        Core.Heroes.ChiefState chief = world.Chief;
        Assert.True(chief.Fame >= 160); // the farmers' arrival is not fame (they were spawned), the deeds after it may be
        Assert.Equal(["warlord_banner", "wanderer_eye"], chief.Talents.Select(t => sim.Content.Get(t).Id));
        Assert.Equal(["gear_boar_spear"], chief.Armory.Select(g => sim.Content.Get(g).Id));
        Assert.Contains(Core.Heroes.GearRules.Worn(sim), g => g.Id == "gear_chief_sword");
        Assert.Contains(Core.Heroes.GearRules.Worn(sim), g => g.Id == "gear_silver_ring");
        Assert.Equal(["gear_mail_shirt"], chief.Blueprints.Select(g => sim.Content.Get(g).Id));
        Assert.Single(chief.ForgeOrders);
        Assert.Single(chief.WaitingCaptives);
        Assert.Equal(12, Assert.Single(chief.Wounds).LostPoints);
        Assert.Single(sim.PendingCommands);

        // It keeps running: the third talent is chosen; it saves the same again.
        sim.Step(20);
        Assert.Equal(3, chief.Talents.Count);
        byte[] again = SaveGame.ToBytes(sim);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, SimTestData.Real).Simulation!));
    }

    // Frozen together with save_v24.sav (values read once from the generated file on 03.11.2026, never from today's code).
    private static class V24Frozen
    {
        public const long Tick = 357;
        public const string MapHash = "19b0114fc36d854f";
    }

    private static void CreateV24SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V24Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 24)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV24Sample()));
        }
    }

    // Frozen together with save_v23.sav (values read once from the generated file on 03.11.2026, never from today's code).
    private static class V23Frozen
    {
        public const long Tick = 2352;
        public const string MapHash = "2ad677a80e35648d";
        public const Core.Raids.RaidHabit Habit = Core.Raids.RaidHabit.Direct;
        public const int Fallen = 1;
    }

    private static void CreateV23SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V23Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 23)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV23Sample()));
        }
    }

    // Frozen together with save_v22.sav (values read once from the generated file on 02.11.2026, never from today's code).
    private static class V22Frozen
    {
        public const long Tick = 342;
        public const string MapHash = "9a8333a3bc28b61d";
        public const int Storage = 2;           // after the hero and the campfire
        public const int YardStone = 7;
    }

    private static void CreateV22SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V22Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 22)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV22Sample()));
        }
    }

    // Frozen together with save_v21.sav (values read once from the generated file on 29.10.2026, never from today's code).
    private static class V21Frozen
    {
        public const long Tick = 224;
        public const string MapHash = "abcef0f3f1696d56";
        public const long PendingSequence = 15;
        public const int Guard = 3;             // after the hero, the campfire and the storage
        public const long StartTick = 204;
        public const long ArriveTick = 297;     // 93 ticks at the guard's pace (3 ticks per plain tile)
        public const int StartTile = 2080;      // 32,32
        public const int TargetTile = 650;      // 10,10
    }

    private static void CreateV21SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V21Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 21)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV21Sample()));
        }
    }

    // Frozen together with save_v19.sav (values read once from the generated file on 29.10.2026, never from today's code).
    private static class V19Frozen
    {
        public const long Tick = 231;
        public const string MapHash = "e68c5110a6361743";
        public const long PendingSequence = 6;
        public const int Storage = 2;           // after the hero and the campfire
        public const int Town = 2;
        public const int Buildings = 8;         // the whole village layout
        public const int Civilians = 4;
        public const long Day = 0;
        public const int Purse = 210;           // 200 + 50 (bread) - 40 (boards)
        public const int Gold = 290;            // 300 - 50 + 40
    }

    private static void CreateV19SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V19Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 19)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV19Sample()));
        }
    }

    // Frozen together with save_v18.sav (values read once from the generated file on 29.10.2026, never from today's code).
    private static class V18Frozen
    {
        public const long Tick = 252;
        public const string MapHash = "4a7ff65461f39d09";
        public const long PendingSequence = 8;
        public const int Storage = 2;           // after the hero and the campfire
        public const int Healer = 3;
        public const int Village = 2;
        public const int CaravanTile = 1886;
        public const long LeaveTick = 9202;
        public const int Purse = 360;           // 200 + 20 (wood) - 40 (boards) + 180 (healer)
        public const int Gold = 240;            // 400 - 20 + 40 - 180
        public const long Day = 0;
    }

    private static void CreateV18SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V18Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 18)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV18Sample()));
        }
    }

    // Frozen together with save_v17.sav (values read once from the generated file on 28.10.2026, never from today's code).
    private static class V17Frozen
    {
        public const long Tick = 210;
        public const string MapHash = "292dd1bd799ef5a7";
        public const long PendingSequence = 10;
        public const int Barracks = 3;           // after the hero, the campfire and the storage
        public const int Tower = 4;
        public const int Outpost = 5;
        public const int Swordsman = 6;
        public const int Archer = 7;
    }

    private static void CreateV17SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V17Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 17)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV17Sample()));
        }
    }

    // Frozen together with save_v15.sav (values read once from the generated file on 25.10.2026, never from today's code).
    private static class V15Frozen
    {
        public const long Tick = 442;
        public const string MapHash = "84a77979c7b83e3c";
        public const long PendingSequence = 11;
        public const int Sawmill = 3;           // after the hero, the campfire and the storage
        public const int Craftsman = 4;
    }

    private static void CreateV15SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V15Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 15)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV15Sample()));
        }
    }

    // Frozen together with save_v14.sav (values read once from the generated file on 25.10.2026, never from today's code).
    private static class V14Frozen
    {
        public const long Tick = 404;
        public const string MapHash = "efad1fe3897f105b";
        public const long PendingSequence = 11;
        public const int Barracks = 3;           // after the hero, the campfire and the storage
        public const int Swordsman = 4;
        public const int Archer = 5;
    }

    private static void CreateV14SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V14Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 14)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV14Sample()));
        }
    }

    // Frozen together with save_v13.sav (values read once from the generated file on 24.10.2026, never from today's code).
    private static class V13Frozen
    {
        public const long Tick = 501;
        public const string MapHash = "f78680c155350f05";
        public const long PendingSequence = 10;
        public const int Sawmill = 3;           // after the hero, the campfire and the storage
        public const int Lumberjack = 4;
    }

    private static void CreateV13SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V13Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 13)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV13Sample()));
        }
    }

    // Frozen together with save_v12.sav (values read once from the generated file on 24.10.2026, never from today's code).
    private static class V12Frozen
    {
        public const long Tick = 24513;
        public const string MapHash = "fd797e3d6e0690ed";
        public const long PendingSequence = 5;
        public const int Lumberjack = 3;        // after the hero, the campfire and the storage
        public const int FelledTile = 2203;     // (27, 34)
        public const long FelledTick = 24497;
        public const int PlantTile = 2140;      // (28, 33)
        public const int SaplingX = 29;
        public const int SaplingY = 29;
        public const long SaplingTick = 201;
    }

    private static void CreateV12SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V12Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 12)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV12Sample()));
        }
    }

    // Frozen together with save_v10.sav (values read once from the generated file on 23.10.2026, never from today's code).
    private static class V10Frozen
    {
        public const long Tick = 221;
        public const string MapHash = "b626bc308b73cfa4";
        public const long PendingSequence = 6;
        public const int HeroX = 32;            // the hero's tile when the save was taken
        public const int HeroY = 32;
        public static readonly int[] Residents = [3, 4, 5]; // after the hero, the campfire and the house
    }

    // The table an empty one (format v9, C0 builds) gets at load: set up as at a new game early in the game (M4 C1).
    private static Core.Factions.FactionTableState FactionsSetUpAtLoad(GameWorld world) =>
        new(90_000, [Core.Factions.FactionState.Fresh(1), Core.Factions.FactionState.Fresh(2)],
            [new Core.Factions.RelationPair(0, 1, []), new Core.Factions.RelationPair(0, 2, [])],
            Core.Factions.FactionRules.PlaceSettlements(SimTestData.Real, world.Map.SettlementSites, world.Map.Start, 0), [], 1);

    private static void CreateV10SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V10Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 10)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV10Sample()));
        }
    }

    // Frozen together with save_v9.sav (values read once from the generated file on 23.10.2026, never from today's code).
    private static class V9Frozen
    {
        public const long Tick = 82;
        public const string MapHash = "666e01407b7848d2";
        public const long PendingSequence = 3;
        public const int ChestGold = 46;           // the chest's gold (the start backpack is empty)
        public const ulong Loot0 = 0x98DE30A0A1BF397AUL;
        public const ulong Loot1 = 0xF2A027D18245EC12UL;
        public const ulong Loot2 = 0x35181E36ACA7A45BUL;
        public const ulong Loot3 = 0x95CFEE3F4811B5A3UL;
    }

    private static void CreateV9SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V9Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 9)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV9Sample()));
        }
    }

    // Frozen together with save_v8.sav (values read once from the generated file on 22.10.2026, never from today's code).
    private static class V8Frozen
    {
        public const long Tick = 5374;
        public const string MapHash = "4aa3a91914636bd3";
        public const long PendingSequence = 15;
        public const int Miller = 1;               // index among the residents: the first lumberjack became the craftsman
        public const int BufferWheat = 2;          // one set of 2 wheat for the second cycle
        public const int MillerGoal = 2079;        // the mill's nearest tile
        public const int CycleLeft = 450000;       // the second cycle has just begun
        public const long MillerThought = 4957;
        public const int StoredWheat = 36;
        public static readonly string[] Professions = ["farmer", "craftsman", "stonemason", "lumberjack"];
    }

    private static void CreateV8SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V8Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 8)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV8Sample()));
        }
    }

    // Frozen together with save_v7.sav (values read once from the generated file on 18.10.2026, never from today's code).
    private static class V7Frozen
    {
        public const long Tick = 6246;
        public const string MapHash = "a74f824c29d9302d";
        public const long PendingSequence = 15;
        public const int Craftsman = 0;            // index among the residents: the first lumberjack, the nearest to the sawmill
        public const int BufferWood = 2;           // one set of 2 wood for the second cycle
        public const int CraftsmanGoal = 2144;     // tile (32, 33), the sawmill's nearest tile
        public const int CycleLeft = 600000;       // the second cycle has just begun
        public const long CraftsmanThought = 5672;
        public static readonly string[] Professions = ["craftsman", "farmer", "stonemason", "lumberjack"];
    }

    private static void CreateV7SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V7Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 7)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV7Sample()));
        }
    }

    // Frozen together with save_v6.sav (values read once from the generated file on 18.10.2026, never from today's code).
    // Made again the same day, before v6 was released, when pastures and mines joined format v6 (ADR 0007): the script
    // also builds a pasture and spawns a farmer before the craftsman.
    // World generator v4 (18.10.2026, guaranteed veins near the start): in this and every other sample with a world the
    // header's worldGenVersion (3 -> 4) and the body's mapHash were rewritten to the regenerated map, nothing else. The
    // placed veins take only empty tiles at least 8 tiles from the start (32, 32), away from every building, node and
    // walk of the samples, so their state stays valid; only the MapHash constants changed.
    // Format v8 (22.10.2026, P-42): the file stays as it is; the v7 -> v8 migration drops its pasture. The pasture's values
    // below (the farmer's goal, work left, wool and thought, the cycles counted) are no longer asserted: they describe
    // what the file holds before the migration.
    // World generator v6 (24.10.2026, P-74, coal veins became ore veins in place): in this and every other sample with a
    // world (save_v2 … save_v12) the header's worldGenVersion (5 -> 6) and the body's mapHash were rewritten to the
    // regenerated map, nothing else. The veins kept their places, sizes and stocks and no sample mines, so their state stays
    // valid; only the MapHash constants changed.
    // World generator v7 (27.10.2026, P-93, a vein in every large mountain region): in every sample with a world
    // (save_v2 … save_v15) the header's worldGenVersion (6 -> 7) and the body's mapHash were rewritten, nothing else. No
    // sample map has a mountain region that large (the guarantee off gives the same tiles), so only the version in the map
    // hash changed and only the MapHash constants changed.
    private static class V6Frozen
    {
        public const long Tick = 2814;
        public const string MapHash = "acc5ed1316813ac1";
        public const long PendingSequence = 12;
        public const int BufferWood = 2;           // one set of 2 wood for the second cycle
        public const int CraftsmanGoal = 2146;     // tile (34, 33), the sawmill's nearest tile
        public const int CycleLeft = 600000;       // the second cycle has just begun
        public const long CraftsmanThought = 2290;
        public const int StoredWood = 16;          // the lumberjack's first load less one fetch of two sets
        public const int FarmerGoal = 2269;        // tile (29, 35), the pasture's nearest tile
        public const int PastureLeft = 1188450;    // the third cycle has just begun
        public const int FarmerWool = 4;           // two cycles of yield 2
        public const long FarmerThought = 502;
        public const int PastureCycles = 2;
    }

    private static void CreateV6SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V6Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 6)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV6Sample()));
        }
    }

    // Frozen together with save_v5.sav (values read once from the generated file on 17.10.2026, never from today's code).
    private static class V5Frozen
    {
        public const long Tick = 2022;
        public const string MapHash = "1e0e33311a95d34b";
        public const long PendingSequence = 9;
        public const int Farmer = 0;               // index among the residents
        public const int FarmerGoal = 2082;        // tile (34, 32), the field's nearest tile
        public const int FarmLeft = 900000;        // the third cycle has just begun
        public const int FarmerLoad = 6;           // two cycles of yield 3
        public const long FarmerThought = 402;
        public const int OtherFarmerLoad = 3;
        public const int StoredVegetables = 0;     // nothing delivered yet
    }

    private static void CreateV5SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V5Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 5)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV5Sample()));
        }
    }

    // Frozen together with save_v4.sav (values read once from the generated file, never from today's code). The sample
    // was made again on 16.10.2026 when jobs, reservations, field outputs, storage filters and the food state joined
    // format v4 before its release, and twice more the same day: for flora and walk counters, and for the idle looks of
    // the job (ADR 0007). Made again on 17.10.2026 for world generator v3 (ragged clusters, lone stones, clearings) and
    // the MVP wave 1 balance (slower gathering, field cycle 900 with yield 3, resident gather speed 250 permille): the map
    // hash, the lumberjack's tree, load, work left and thought, the farmer's work left and thought, the field output, the
    // stored wood and the walk counters changed, and no tree is felled by the lumberjack yet; the tick, the buildings,
    // the residents, the smith's looks and the newcomer's goal stayed the same. Made again on 17.10.2026 evening for
    // hero-paced resident gathering with a scaled yield, fallback work at priority 4 and the new automatic pattern: the
    // smith is told to do nothing and the second resident is spawned as a lumberjack explicitly; the newcomer is a
    // carrier; the lumberjack's work left, load and thought, the smith's thought, the pending sequence and the walk
    // counters changed.
    private static class V4Frozen
    {
        public const long Tick = 2253;             // day 0, 06:00 + 3 ticks: the first morning brought the newcomer
        public const string MapHash = "c099b66b0d0a24db";
        public const long PendingSequence = 17;
        public const int CampfireX = 30;
        public const int CampfireY = 30;
        public const int NewcomerGoal = 1886;      // tile (30, 29), next to the campfire
        public const int Tree = 987;               // tile (27, 15)
        public const int ChopLeft = 50750;
        public const int Carried = 2;
        public const long LumberjackThought = 2033;
        public const int FieldTile = 1891;         // tile (35, 29), the field's nearest tile
        public const int FarmLeft = 706800;
        public const long FarmerThought = 2084;
        public const long SmithThinks = 2413;
        public const int SmithIdleLooks = 8;
        public const int FieldOutput = 6;
        public const int StoredWood = 20;
        public const int WalkedTiles = 33;         // the newcomer's first step and the walks of the morning that have not faded yet
        public const int WalkSum = 72;
    }

    private static void CreateV4SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V4Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 4)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV4Sample()));
        }
    }

    // Frozen together with save_v3.sav (values read once from the generated file, never from today's code). The sample
    // was made again on 15.10.2026 when buildings joined format v3 before its release (ADR 0007). Made again on
    // 17.10.2026 for world generator v3 and the MVP wave 1 balance: format v3 has no writer any more, so the script
    // (SaveTestData.BuildV3Sample) was saved as format v4 and turned back into v3 by removing exactly what the v3 -> v4
    // migration adds (no residents, jobs or flora in this script; its walk counters, which v3 cannot hold, are dropped)
    // and setting formatVersion 3; the map hash, the tree, the gathered wood, the hero's goal and the house changed.
    private static class V3Frozen
    {
        public const long Tick = 103;
        public const string MapHash = "4d60bf0976d4d97e";
        public const int Stamina = 98;   // one sprinting tick
        public const int Goal = 1698;    // tile (34, 26)
        public const int Gathered = 5;   // one tree action
        public const int TreeX = 26;
        public const int TreeY = 24;
        public const int TreeStock = 71;
        public const long PendingSequence = 6;
        public const int CampfireX = 29;
        public const int CampfireY = 29;
        public const int HouseX = 28;
        public const int HouseY = 23;
        public const int HouseTicksLeft = 98;
    }

    private static void CreateV3SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V3Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 3)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV3Sample()));
        }
    }

    // Frozen together with save_v2.sav (values read once from the generated file, never from today's code).
    private static class V2Frozen
    {
        // Sample refreshed again on 15.10.2026 for world generator v2 (veins, density cut, P-21) and on 17.10.2026 for
        // generator v3 (ragged clusters, lone stones, clearings; made the same way as save_v3.sav, from
        // SaveTestData.BuildV2Sample without what the v2 -> v3 and v3 -> v4 migrations add): only the map hash and the
        // header's worldGenVersion changed; the start and the fog counts stayed the same.
        public const string MapHash = "2b0d09a770d898dd";
        public const int StartX = 32;
        public const int StartY = 32;

        // Values read once from the regenerated file (sample refreshed on 15.10.2026 when the grid moved to 32x16 and the
        // fog radii doubled: a radius-24 disc clipped by the 64x64 map; moving it 3 tiles east left 143 tiles explored only).
        public static readonly FogCounts Counts = new(Unknown: 2160, Explored: 143, Visible: 1793);
    }

    private static void CreateV2SampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V2Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 2)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV2Sample()));
        }
    }

    // Past-version samples are created once and never overwritten, even with UPDATE_GOLDEN=1.
    private static void CreateSampleIfMissing()
    {
        string path = GoldenFiles.PathOf(V1Sample);
        if (GoldenFiles.MayCreateSamples && !File.Exists(path) && SaveFormat.CurrentVersion == 1)
        {
            Directory.CreateDirectory(GoldenFiles.Directory);
            File.WriteAllBytes(path, SaveGame.ToBytes(SaveTestData.BuildV1Sample()));
        }
    }
}
