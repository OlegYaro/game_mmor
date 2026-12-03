using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Sim;
using Core.WorldGen;

namespace Core.Tests.Save;

/// <summary>
/// Simulations with every kind of saved state: holes in the registry, generations above 1, advanced RNG, pending commands, and the
/// slices of a game (a building under construction, residents at work, workshops, soldiers, trade, a raid, the chief, a campaign on
/// the march) that the save round trip of <see cref="SaveRoundTripTests"/> writes, reads and plays on. Since the format reset of
/// 03.12.2026 (ADR 0040) they are no samples of old formats: every slice is built by today's code.
/// </summary>
internal static class SaveTestData
{
    /// <summary>The slices of a game for the round trip, by name (each built from its own seed by today's code).</summary>
    public static IReadOnlyDictionary<string, Func<Simulation>> Slices { get; } = new Dictionary<string, Func<Simulation>>(StringComparer.Ordinal)
    {
        ["hero_and_house"] = BuildHeroAndHouseSlice,
        ["newcomer"] = BuildNewcomerSlice,
        ["farm"] = BuildFarmSlice,
        ["mill"] = BuildMillSlice,
        ["chest"] = BuildChestSlice,
        ["defence"] = BuildDefenceSlice,
        ["training"] = BuildTrainingSlice,
        ["planting"] = BuildPlantingSlice,
        ["bows"] = BuildBowSlice,
        ["squads"] = BuildSquadSlice,
        ["workshop"] = BuildWorkshopSlice,
        ["outpost"] = BuildOutpostSlice,
        ["caravan"] = BuildCaravanSlice,
        ["town_trade"] = BuildTownTradeSlice,
        ["poach"] = BuildPoachSlice,
        ["travel"] = BuildTravelSlice,
        ["labor"] = BuildLaborSlice,
        ["raid"] = BuildRaidSlice,
        ["chief"] = BuildChiefSlice,
        ["march"] = BuildMarchSlice,
    };

    /// <summary>
    /// A peaceful 64² game; 40 wood and 7 berries given in tick 1 while the hero starts gathering the nearest explored tree; a
    /// campfire placed in tick 2 and built; a house placed right after it (still under construction in the save); the hero gathers
    /// until its first yield, is then sent sprinting 6 tiles away and the save is taken one tick into that walk (mid-step), with a
    /// pending gather order on the same tree.
    /// </summary>
    public static Simulation BuildHeroAndHouseSlice()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(0x5A5E_0003, 64, Difficulty.Peaceful));
        (int tx, int ty) = Heroes.HeroTestWorld.NearestNode(sim, ResourceKind.Tree);
        sim.Enqueue(new GiveItemCommand("wood", 40));
        sim.Enqueue(new GiveItemCommand("berries", 7));
        sim.Enqueue(new GatherCommand(tx, ty));
        sim.Step();
        (int cx, int cy) = Buildings.BuildingTestWorld.FindSpot(sim, "campfire", minDistance: 3);
        sim.Enqueue(new PlaceBuildingCommand("campfire", cx, cy));
        sim.Step();
        Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Buildings.Values[0].State == Core.Buildings.BuildingState.Active);
        (int hx, int hy) = Buildings.BuildingTestWorld.FindSpot(sim, "house", minDistance: 3);
        sim.Enqueue(new PlaceBuildingCommand("house", hx, hy));
        sim.Step();
        Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Tiles.IsResourceChanged(tx, ty));
        (int mx, int my) = Heroes.HeroTestWorld.StraightTarget(sim, 6);
        sim.Enqueue(new MoveHeroCommand(mx, my, Sprint: true));
        sim.Step();
        sim.Enqueue(new GatherCommand(tx, ty));
        return sim;
    }

    /// <summary>
    /// A normal 64² game; 150 wood and 30 berries given in tick 1; a campfire, two houses, a storage (that refuses money) and a field
    /// built near the hero; a blacksmith (every work priority set to 0 at once, so it stays idle), a lumberjack and a farmer spawned at
    /// the center; then mornings run until the first newcomer arrives. Three ticks into its walk the first tree in tile order that
    /// nobody works is felled (a stump) and a sapling is planted on the first free tile of the row three below the center, and the save
    /// is taken with a pending spawn of a farmer.
    /// </summary>
    public static Simulation BuildNewcomerSlice()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(0x5A5E_0004, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("berries", 30));
        sim.Step();
        foreach (string building in new[] { "campfire", "house", "house", "storage", "field" })
        {
            (int x, int y) = Buildings.BuildingTestWorld.FindSpot(sim, building);
            sim.Enqueue(new PlaceBuildingCommand(building, x, y));
            sim.Step();
            Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Buildings.Values[^1].State == Core.Buildings.BuildingState.Active);
        }

        sim.Enqueue(new SetStorageFilterCommand(sim.World!.Buildings.Entities[3], 0b0111));
        sim.Enqueue(new SpawnResidentCommand("blacksmith"));
        sim.Enqueue(new SpawnResidentCommand("lumberjack"));
        sim.Enqueue(new SpawnResidentCommand("farmer"));
        sim.Step();
        foreach (Core.Jobs.JobKind kind in Core.Jobs.JobKinds.WorkTypes)
        {
            sim.Enqueue(new SetWorkPriorityCommand(sim.World.Residents.Entities[0], Core.Jobs.JobKinds.NameOf(kind), 0));
        }

        Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Residents.Count == 4, limit: 100_000);
        sim.Step(3);
        GameWorld world = sim.World!;
        int tree = Enumerable.Range(0, world.Size * world.Size).First(i => world.Tiles.GetEffectiveResource(i % world.Size, i / world.Size) == ResourceKind.Tree
            && !world.Reservations.IsReserved(Core.Jobs.ReservationTarget.OfTile(i)));
        Assert.True(world.Tiles.TakeResource(tree % world.Size, tree / world.Size, int.MaxValue) > 0);
        Core.Buildings.Building center = world.Buildings.Get(Core.Buildings.Construction.FindCenter(sim));
        int sx = Enumerable.Range(0, world.Size).First(x => world.Tiles.CanPlant(x, center.Y + 3));
        Assert.True(world.Tiles.Plant(sx, center.Y + 3));
        sim.Enqueue(new SpawnResidentCommand("farmer"));
        return sim;
    }

    /// <summary>
    /// A normal 64² game; 150 wood and 30 berries given in tick 1; a campfire, a house, a storage and a field built near the hero; two
    /// farmers and a lumberjack spawned at the center; run until a farmer works the field with vegetables in its load (at most 20 000
    /// ticks), and the save is taken with a pending spawn of a stonemason.
    /// </summary>
    public static Simulation BuildFarmSlice()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(0x5A5E_0005, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("berries", 30));
        sim.Step();
        foreach (string building in new[] { "campfire", "house", "storage", "field" })
        {
            (int x, int y) = Buildings.BuildingTestWorld.FindSpot(sim, building);
            sim.Enqueue(new PlaceBuildingCommand(building, x, y));
            sim.Step();
            Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Buildings.Values[^1].State == Core.Buildings.BuildingState.Active);
        }

        sim.Enqueue(new SpawnResidentCommand("farmer"));
        sim.Enqueue(new SpawnResidentCommand("lumberjack"));
        sim.Enqueue(new SpawnResidentCommand("farmer"));
        sim.Step();
        StepAtMost(sim, () => sim.World!.Jobs.Values.ToArray().Any(j => j is { Kind: Core.Jobs.JobKind.Farm, Phase: Core.Jobs.JobPhase.Working, CarryCount: > 0 }), 20_000);
        sim.Enqueue(new SpawnResidentCommand("stonemason"));
        return sim;
    }

    /// <summary>
    /// A normal 64² game; 150 wood, 20 stone and 30 berries given in tick 1; a campfire, a house, a storage, a wheat field and a mill
    /// built near the hero; a farmer, a lumberjack, a stonemason and a lumberjack spawned at the center; one worker assigned to the
    /// wheat field and one to the mill, and the mill ordered without a limit; run until the miller works a cycle (at most 20 000
    /// ticks), and the save is taken with a pending assignment of a second worker to the wheat field.
    /// </summary>
    public static Simulation BuildMillSlice()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(0x5A5E_0008, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("stone", 20));
        sim.Enqueue(new GiveItemCommand("berries", 30));
        sim.Step();
        foreach (string building in new[] { "campfire", "house", "storage", "wheat_field", "mill" })
        {
            (int x, int y) = Buildings.BuildingTestWorld.FindSpot(sim, building);
            sim.Enqueue(new PlaceBuildingCommand(building, x, y));
            sim.Step();
            Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Buildings.Values[^1].State == Core.Buildings.BuildingState.Active);
        }

        EntityId field = sim.World!.Buildings.Entities[^2];
        EntityId mill = sim.World.Buildings.Entities[^1];
        sim.Enqueue(new SpawnResidentCommand("farmer"));
        sim.Enqueue(new SpawnResidentCommand("lumberjack"));
        sim.Enqueue(new SpawnResidentCommand("stonemason"));
        sim.Enqueue(new SpawnResidentCommand("lumberjack"));
        sim.Step();
        sim.Enqueue(new AssignWorkerCommand(field, 1));
        sim.Enqueue(new AssignWorkerCommand(mill, 1));
        sim.Enqueue(new SetWorkshopOrderCommand(mill, Core.Economy.Workshop.Unlimited));
        sim.Step();
        StepAtMost(sim, () => sim.World!.Jobs.Values.ToArray().Any(j => j is { Kind: Core.Jobs.JobKind.Craft, Phase: Core.Jobs.JobPhase.Working }), 20_000);
        sim.Enqueue(new AssignWorkerCommand(field, 1));
        return sim;
    }

    /// <summary>
    /// A normal 192² game (the loot test map's seed); the hero opens the chest at (79, 83) near the start (walking up to it), then the
    /// whole map is revealed and the hero is sent to open the ruins at (151, 119); after 40 ticks of that walk the save is taken with a
    /// pending order to open the chest again (it will be rejected: open already).
    /// </summary>
    public static Simulation BuildChestSlice()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(0x10C2, 192, Difficulty.Normal));
        sim.Enqueue(new OpenPointOfInterestCommand(79, 83));
        sim.Step();
        Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Pois.OpenedCount == 1, limit: 2000);
        sim.Enqueue(new RevealAllCommand());
        sim.Enqueue(new OpenPointOfInterestCommand(151, 119));
        sim.Step(40);
        sim.Enqueue(new OpenPointOfInterestCommand(79, 83));
        return sim;
    }

    /// <summary>
    /// A normal 64² game; 60 wood given in tick 1; a campfire and a house built near the hero; a guard, an archer and a farmer spawned
    /// at the center; 20 ticks later the save is taken with three commands pending: the alarm bell, a move order for the guard and the
    /// archer to the hero's tile, and a console relation change towards the orcs.
    /// </summary>
    public static Simulation BuildDefenceSlice()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(0x5A5E_000A, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 60));
        sim.Step();
        foreach (string building in new[] { "campfire", "house" })
        {
            (int x, int y) = Buildings.BuildingTestWorld.FindSpot(sim, building);
            sim.Enqueue(new PlaceBuildingCommand(building, x, y));
            sim.Step();
            Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Buildings.Values[^1].State == Core.Buildings.BuildingState.Active);
        }

        sim.Enqueue(new SpawnResidentCommand("guard"));
        sim.Enqueue(new SpawnResidentCommand("archer"));
        sim.Enqueue(new SpawnResidentCommand("farmer"));
        sim.Step(20);
        GameWorld world = sim.World!;
        Position hero = sim.Positions.Get(world.HeroEntity);
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Enqueue(new CommandMoveCommand(new UnitSelection([world.Residents.Entities[0], world.Residents.Entities[1]]), hero.TileX, hero.TileY));
        sim.Enqueue(new DevRelationCommand("orc", -10));
        return sim;
    }

    /// <summary>
    /// A normal 64² game; wood and stone given in tick 1; a campfire, four farmers, a town hall (village) and a barracks near the hero;
    /// the barracks wants 2 soldiers and recruits by itself, so farmers become guards that remember being farmers; the save is taken while
    /// they train, 100 ticks after a first training cycle (each wait at most 10 000 and 5000 ticks), with three commands pending: the alarm
    /// bell, a lower target by hand and one more soldier by hand.
    /// </summary>
    public static Simulation BuildTrainingSlice()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(0x5A5E_000B, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 120));
        sim.Enqueue(new GiveItemCommand("stone", 40));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        foreach (string profession in new[] { "farmer", "farmer", "farmer", "farmer" })
        {
            sim.Enqueue(new SpawnResidentCommand(profession));
        }

        sim.Step();
        PlaceAndBuild(sim, "town_hall", 4);
        EntityId barracks = PlaceAndBuild(sim, "barracks", 2);
        sim.Enqueue(new SetGarrisonCommand(barracks, 2, true));
        GameWorld world = sim.World!;
        StepAtMost(sim, () => Core.Jobs.WorkCrews.Of(world, barracks).Count == 2, 10_000);
        StepAtMost(sim, () => Core.Jobs.WorkCrews.Of(world, barracks).Any(r => world.Residents.Get(r).TrainCycles >= 1), 5000);
        sim.Step(100);
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Enqueue(new SetGarrisonCommand(barracks, 1, false));
        sim.Enqueue(new AssignWorkerCommand(barracks, 1));
        return sim;
    }

    /// <summary>
    /// A normal 64² game; wood and stone given in tick 1; a campfire and a storage near the hero; a sapling planted straight in the tile
    /// layer on the first free tile of the ring 3 around the hero; on day 2 (the sapling is a young tree) a lumberjack spawned; the save
    /// is taken while it plants the sapling it owes for its first felled tree, with two commands pending: planting set to 0 for the
    /// lumberjack (its job ends, the debt stays) and a second lumberjack.
    /// </summary>
    public static Simulation BuildPlantingSlice()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(0x5A5E_000C, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 120));
        sim.Enqueue(new GiveItemCommand("stone", 40));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        PlaceAndBuild(sim, "storage", 2);
        GameWorld world = sim.World!;
        Position hero = sim.Positions.Get(world.HeroEntity);
        (int sx, int sy) = Enumerable.Range(-3, 7).SelectMany(dy => Enumerable.Range(-3, 7).Select(dx => (X: hero.TileX + dx, Y: hero.TileY + dy)))
            .First(t => Math.Max(Math.Abs(t.X - hero.TileX), Math.Abs(t.Y - hero.TileY)) == 3 && world.Tiles.CanPlant(t.X, t.Y));
        Assert.True(world.Tiles.Plant(sx, sy));
        Residents.ResidentTestWorld.StepTo(sim, 2L * sim.Calendar.TicksPerDay);
        Assert.Equal(Core.Tiles.FloraState.Young, world.Tiles.GetFlora(sx, sy));
        sim.Enqueue(new SpawnResidentCommand("lumberjack"));
        sim.Step();
        EntityId lumberjack = world.Residents.Entities[^1];
        Heroes.HeroTestWorld.StepUntil(sim, () => world.Jobs.Get(lumberjack) is { Kind: Core.Jobs.JobKind.Plant, Phase: Core.Jobs.JobPhase.Working },
            limit: 200_000);
        sim.Step(5);
        sim.Enqueue(new SetWorkPriorityCommand(lumberjack, "plant", 0));
        sim.Enqueue(new SpawnResidentCommand("lumberjack"));
        return sim;
    }

    /// <summary>
    /// A normal 64² game; wood and stone given in tick 1; a campfire, a storage and a sawmill near the hero; the sawmill switched to bows
    /// and ordered to make 2; wood and food held at 0; a lumberjack spawned, which quarries instead (its fallback work); the save is
    /// taken 200 ticks later with two commands pending: wood without a limit again and the sawmill back to boards.
    /// </summary>
    public static Simulation BuildBowSlice()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(0x5A5E_000D, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        PlaceAndBuild(sim, "storage", 2);
        EntityId sawmill = PlaceAndBuild(sim, "sawmill", 2);
        sim.Enqueue(new SetWorkshopRecipeCommand(sawmill, "recipe_bow"));
        sim.Enqueue(new SetWorkshopOrderCommand(sawmill, 2));
        sim.Enqueue(new SetStockLimitCommand("wood", 0));
        sim.Enqueue(new SetStockLimitCommand("food", 0));
        sim.Enqueue(new SpawnResidentCommand("lumberjack"));
        sim.Step(200);
        sim.Enqueue(new SetStockLimitCommand("wood", -1));
        sim.Enqueue(new SetWorkshopRecipeCommand(sawmill, "recipe_lumber"));
        return sim;
    }

    /// <summary>
    /// A normal 64² game; wood and stone given in tick 1; a campfire and a storage near the hero, a sword and a bow put into the storage;
    /// a farmer and a lumberjack spawned and recruited by choice into a barracks put straight into the world (the farmer a swordsman, the
    /// lumberjack an archer); the archer is sent (command_move) to a tile next to the campfire; squad 1 is the swordsman and the archer,
    /// squad 3 the archer alone after it; the save is taken 200 ticks later with two commands pending: squad 1 cleared and the archer
    /// released.
    /// </summary>
    public static Simulation BuildSquadSlice()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(0x5A5E_000E, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        EntityId storage = PlaceAndBuild(sim, "storage", 2);
        GameWorld world = sim.World!;
        Jobs.JobTestWorld.Fill(sim, storage, "sword", 1);
        Jobs.JobTestWorld.Fill(sim, storage, "bow", 1);
        (int bx, int by) = War.SiegeTestWorld.FlatArea(sim, 5, 4); // no placement check: the slice never reaches the village era
        EntityId barracks = War.SiegeTestWorld.Fort(sim, "barracks", bx + 1, by + 1);
        EntityId farmer = Jobs.JobTestWorld.Spawn(sim, "farmer");
        EntityId lumberjack = Jobs.JobTestWorld.Spawn(sim, "lumberjack");
        sim.Enqueue(new RecruitSoldierCommand(barracks, farmer, "guard"));
        sim.Enqueue(new RecruitSoldierCommand(barracks, lumberjack, "archer"));
        sim.Step();
        Position hero = sim.Positions.Get(world.HeroEntity);
        sim.Enqueue(new CommandMoveCommand(new UnitSelection([lumberjack]), hero.TileX, hero.TileY + 2));
        sim.Enqueue(new SetSquadCommand(1, new UnitSelection([farmer, lumberjack])));
        sim.Enqueue(new SetSquadCommand(3, new UnitSelection([lumberjack])));
        sim.Step(200);
        sim.Enqueue(new ClearSquadCommand(1));
        sim.Enqueue(new CommandReleaseCommand(new UnitSelection([lumberjack])));
        return sim;
    }

    /// <summary>
    /// A normal 64² game; wood, stone and boards given in tick 1; a campfire, a storage and a sawmill near the hero; the village era set
    /// straight into the world and the sawmill's upgrade to level 2 ordered (at most 10 000 ticks of it); 20 wood put into the storage; a
    /// craftsman and a lumberjack spawned, the craftsman assigned to the sawmill with an unlimited order; the save is taken while it runs a
    /// cycle (or 20 000 ticks later), with two commands pending:
    /// a second worker for the sawmill (refused: one worker per workshop) and the craftsman's priority for chopping (refused: a craftsman
    /// crafts only).
    /// </summary>
    public static Simulation BuildWorkshopSlice()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(0x5A5E_000F, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Enqueue(new GiveItemCommand("lumber", 15));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        EntityId storage = PlaceAndBuild(sim, "storage", 2);
        EntityId sawmill = PlaceAndBuild(sim, "sawmill", 2);
        GameWorld world = sim.World!;
        Assert.True(sim.Content.TryGetId("village", out DefId village));
        world.ReachedEra = village;
        sim.Enqueue(new UpgradeBuildingCommand(sawmill));
        sim.Step();
        StepAtMost(sim, () => world.Buildings.Get(sawmill) is { Level: 2, State: Core.Buildings.BuildingState.Active }, 10_000);
        Jobs.JobTestWorld.Fill(sim, storage, "wood", 20);
        EntityId craftsman = Jobs.JobTestWorld.Spawn(sim, "craftsman");
        Jobs.JobTestWorld.Spawn(sim, "lumberjack");
        sim.Enqueue(new AssignWorkerCommand(sawmill, 1));
        sim.Enqueue(new SetWorkshopOrderCommand(sawmill, Core.Economy.Workshop.Unlimited));
        sim.Step();
        StepAtMost(sim, () => world.Jobs.Get(craftsman) is { Kind: Core.Jobs.JobKind.Craft, Phase: Core.Jobs.JobPhase.Working }, 20_000);
        sim.Enqueue(new AssignWorkerCommand(sawmill, 1));
        sim.Enqueue(new SetWorkPriorityCommand(craftsman, "chop", 1));
        return sim;
    }

    /// <summary>
    /// A normal 64² game; wood and stone given in tick 1; a campfire and a storage near the hero, a sword and a bow put into the storage;
    /// a barracks, a tower and an outpost put straight into the world; a farmer recruited by choice as a swordsman and a lumberjack as an
    /// archer, both of the barracks; "+" on the tower takes the archer up and "+" on the outpost the swordsman; 25 ore put into the
    /// outpost's stock; the save is taken while the swordsman walks to the outpost for its first load, with two commands pending: "−" on
    /// the tower and "−" on the outpost.
    /// </summary>
    public static Simulation BuildOutpostSlice()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(0x5A5E_0011, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        EntityId storage = PlaceAndBuild(sim, "storage", 2);
        GameWorld world = sim.World!;
        Jobs.JobTestWorld.Fill(sim, storage, "sword", 1);
        Jobs.JobTestWorld.Fill(sim, storage, "bow", 1);
        (int bx, int by) = War.SiegeTestWorld.FlatArea(sim, 12, 4);
        EntityId barracks = War.SiegeTestWorld.Fort(sim, "barracks", bx + 1, by + 1);
        EntityId tower = War.SiegeTestWorld.Fort(sim, "tower", bx + 5, by + 1);
        EntityId outpost = War.SiegeTestWorld.Fort(sim, "outpost", bx + 9, by + 1);
        world.Inventories.Add(outpost, Core.Heroes.Inventory.Create(Core.Buildings.Construction.LevelOf(sim.Content, world.Buildings.Get(outpost)).Storage, 0)); // its stock, as a build gives it
        EntityId farmer = Jobs.JobTestWorld.Spawn(sim, "farmer");
        EntityId lumberjack = Jobs.JobTestWorld.Spawn(sim, "lumberjack");
        sim.Enqueue(new RecruitSoldierCommand(barracks, farmer, "guard"));
        sim.Enqueue(new RecruitSoldierCommand(barracks, lumberjack, "archer"));
        sim.Step();
        sim.Enqueue(new AssignWorkerCommand(tower, 1));
        sim.Enqueue(new AssignWorkerCommand(outpost, 1));
        sim.Step();
        Jobs.JobTestWorld.Fill(sim, outpost, "ore", 25);
        Heroes.HeroTestWorld.StepUntil(sim, () => world.Jobs.Get(farmer) is { Kind: Core.Jobs.JobKind.Haul, Phase: Core.Jobs.JobPhase.ToSource }, limit: 2000);
        sim.Enqueue(new AssignWorkerCommand(tower, -1));
        sim.Enqueue(new AssignWorkerCommand(outpost, -1));
        return sim;
    }

    /// <summary>
    /// A normal 64² game; wood and stone given in tick 1; a campfire and a storage near the hero; a human village (level 0) put into the
    /// factions' table in the far corner; 400 gold and 20 boards put into the storage; a caravan made to stand at the storage
    /// (<c>dev_caravan</c>) and its specialists set to a healer and a blacksmith; 10 wood bought, 20 boards sold and the healer hired;
    /// the save is taken 50 ticks later with three commands pending: buy 5 stone, hire the blacksmith (refused: too little gold) and
    /// sell 1 board (refused: none left).
    /// </summary>
    public static Simulation BuildCaravanSlice()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(0x5A5E_0012, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        EntityId storage = PlaceAndBuild(sim, "storage", 2);
        War.RaidTestWorld.AddCamp(sim, War.RaidTestWorld.Human, 300, 0);
        Jobs.JobTestWorld.Fill(sim, storage, "gold", 400);
        Jobs.JobTestWorld.Fill(sim, storage, "lumber", 20);
        sim.Enqueue(new DevCaravanCommand());
        sim.Step();
        List<Core.Trade.CaravanRecord> caravans = sim.World!.Factions.CaravansList;
        caravans[0] = caravans[0] with { Specialists = [Jobs.JobTestWorld.Item(sim, "healer"), Jobs.JobTestWorld.Item(sim, "blacksmith")] };
        sim.Enqueue(new TradeBuyCommand("wood", 10));
        sim.Enqueue(new TradeSellCommand("lumber", 20));
        sim.Enqueue(new HireSpecialistCommand("healer"));
        sim.Step(50);
        sim.Enqueue(new TradeBuyCommand("stone", 5));
        sim.Enqueue(new HireSpecialistCommand("blacksmith"));
        sim.Enqueue(new TradeSellCommand("lumber", 1));
        return sim;
    }

    /// <summary>
    /// A normal 64² game; wood and stone given in tick 1; a campfire and a storage near the hero; 300 gold and 20 boards put into the
    /// storage; a human village (level 0, full garrison) put into the factions' table on the side of the map away from the center and
    /// brought onto the map at once; the hero put next to its market; 10 bread bought and 20 boards sold there; the save is taken 30
    /// ticks later with one command pending: buy 5 wood.
    /// </summary>
    public static Simulation BuildTownTradeSlice()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(0x5A5E_0013, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        EntityId storage = PlaceAndBuild(sim, "storage", 2);
        Jobs.JobTestWorld.Fill(sim, storage, "gold", 300);
        Jobs.JobTestWorld.Fill(sim, storage, "lumber", 20);
        SettlementRecord town = AddHumanTown(sim, level: 0);
        Trade.TownTestWorld.HeroAtMarket(sim, town);
        sim.Enqueue(new TradeBuyCommand("bread", 10));
        sim.Enqueue(new TradeSellCommand("lumber", 20));
        sim.Step(30);
        sim.Enqueue(new TradeBuyCommand("wood", 5));
        return sim;
    }

    /// <summary>
    /// A normal 64² game; wood and stone given in tick 1; a campfire, a storage and a house near the hero; 1000 gold put into the
    /// storage; a human town (level 1, full garrison) put into the factions' table on the side of the map away from the center and
    /// brought onto the map at once; the hero put next to its market; a healer poached there; the save is taken 30 ticks later with one
    /// command pending: poach a blacksmith.
    /// </summary>
    public static Simulation BuildPoachSlice()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(0x5A5E_0014, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        EntityId storage = PlaceAndBuild(sim, "storage", 2);
        PlaceAndBuild(sim, "house", 2);
        Jobs.JobTestWorld.Fill(sim, storage, "gold", 1000);
        SettlementRecord town = AddHumanTown(sim, level: 1);
        Trade.TownTestWorld.HeroAtMarket(sim, town);
        sim.Enqueue(new PoachCommand("healer"));
        sim.Step(30);
        sim.Enqueue(new PoachCommand("blacksmith"));
        return sim;
    }

    /// <summary>Seed of <see cref="BuildTravelSlice"/>.</summary>
    public const ulong TravelSliceSeed = 0x5A5E_0015;

    /// <summary>
    /// A normal 64² game; wood and stone given in tick 1; a campfire and a storage near the hero; the map revealed; an idle guard spawned
    /// at the center; the hero and the guard set out for an explored tile about 22 tiles away; the save is taken 20 ticks later, on the
    /// way, with one command pending: <c>travel_cancel</c>.
    /// </summary>
    public static Simulation BuildTravelSlice()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(TravelSliceSeed, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        PlaceAndBuild(sim, "storage", 2);
        EntityId guard = Jobs.JobTestWorld.SpawnIdle(sim, "guard");
        (int x, int y) = Travel.TravelTestWorld.Target(sim);
        sim.Enqueue(new TravelCommand(x, y, new UnitSelection([guard])));
        sim.Step(21);
        Assert.NotNull(sim.World!.Factions.Travel);
        sim.Enqueue(new TravelCancelCommand());
        return sim;
    }

    /// <summary>
    /// A normal 64² game; wood and stone given in tick 1; a campfire, a storage and a field near the hero; 120 gold given (it goes to the
    /// treasury); the wood limit set to 60 and the want of farmers to 1; a laborer and a lumberjack spawned (the laborer becomes the
    /// wanted farmer); the storage filled with stone and 7 more stone left in its yard; a house placed and under construction; the save
    /// is taken 40 ticks later with three commands pending: the ore limit 0, two stonemasons wanted, and the lumberjack picked for the
    /// field.
    /// </summary>
    public static Simulation BuildLaborSlice()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(0x5A5E_0016, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 200));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Enqueue(new GiveItemCommand("gold", 120));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        EntityId storage = PlaceAndBuild(sim, "storage", 2);
        EntityId field = PlaceAndBuild(sim, "field", 2);
        sim.Enqueue(new SetStockLimitCommand("wood", 60));
        sim.Enqueue(new SetWantCommand("farmer", 1));
        sim.Enqueue(new SpawnResidentCommand("builder"));
        sim.Enqueue(new SpawnResidentCommand("lumberjack"));
        sim.Enqueue(new SpawnResidentCommand("builder"));
        sim.Step();
        Jobs.JobTestWorld.Fill(sim, storage, "stone", 50 * 20);
        sim.World!.AddToYard(storage, Jobs.JobTestWorld.Item(sim, "stone"), 7);
        (int x, int y) = Buildings.BuildingTestWorld.FindSpot(sim, "house", minDistance: 2);
        sim.Enqueue(new PlaceBuildingCommand("house", x, y));
        sim.Step(40);
        EntityId lumberjack = sim.World.Residents.Entities.ToArray().Single(r => sim.Content.Get(sim.World.Residents.Get(r).Profession).Id == "lumberjack");
        sim.Enqueue(new SetStockLimitCommand("ore", 0));
        sim.Enqueue(new SetWantCommand("stonemason", 2));
        sim.Enqueue(new AssignResidentCommand(field, lumberjack));
        return sim;
    }

    /// <summary>
    /// A normal 64² game without the first raid's floor; wood and stone given in tick 1; a campfire, a storage and a house near the hero;
    /// four farmers and three guards spawned; 40 boards and two swords put into the storage, 500 gold into the treasury; an orc camp in
    /// the far corner of the map whose faction has adapted to 1050 and which has 12 might; the grace ended and a raid decided by the
    /// formula; once it is on the map and its first fighter has fallen it is turned to retreat; the save is taken once a retreating
    /// raider carries loot (or 3000 ticks after the arrival), with one command pending: wood held at 100.
    /// </summary>
    public static Simulation BuildRaidSlice()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.NoFirstRaidFloor, new NewGameOptions(0x5A5E_0017, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 200));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        EntityId storage = PlaceAndBuild(sim, "storage", 2);
        PlaceAndBuild(sim, "house", 2);
        GameWorld world = sim.World!;
        for (int i = 0; i < 4; i++)
        {
            Jobs.JobTestWorld.SpawnIdle(sim, "farmer");
        }

        for (int i = 0; i < 3; i++)
        {
            Jobs.JobTestWorld.SpawnIdle(sim, "guard");
        }

        Jobs.JobTestWorld.Fill(sim, storage, "lumber", 40);
        Jobs.JobTestWorld.Fill(sim, storage, "sword", 2);
        world.Treasury += 500;
        byte orc = War.RaidTestWorld.Orc;
        int camp = War.RaidTestWorld.AddCamp(sim, orc);
        int index = world.Factions.SettlementsList.FindIndex(s => s.Id == camp);
        world.Factions.SettlementsList[index] = world.Factions.SettlementsList[index] with { Might = 12 };
        int state = world.Factions.StatesList.FindIndex(s => s.Faction == orc);
        world.Factions.StatesList[state] = world.Factions.StatesList[state] with { AdaptPermille = 1050 };
        War.RaidTestWorld.EndGrace(sim);
        PartyRecord party = War.RaidTestWorld.ForceRaid(sim);
        War.RaidTestWorld.StepUntil(sim, PartyState.Engaged);
        Heroes.HeroTestWorld.StepUntil(sim, () => world.Factions.Parties[0].FallenList.Count > 0 || world.Factions.Parties[0].State != PartyState.Engaged, 3000);
        RaidRules.BeginRetreat(sim, party.Id);
        Heroes.HeroTestWorld.StepUntil(sim, () => War.RaidTestWorld.Members(sim, party).Any(m => world.Inventories.TryGet(m, out Core.Heroes.Inventory pack) && pack.UsedStacks > 0)
            || world.Factions.Parties.Count == 0 || world.Factions.Parties[0].State == PartyState.Returning, 3000);
        sim.Enqueue(new SetStockLimitCommand("wood", 100));
        return sim;
    }

    /// <summary>Seed of <see cref="BuildChiefSlice"/> and of the golden sample.</summary>
    public const ulong ChiefSliceSeed = 0x5A5E_0018;

    /// <summary>
    /// A normal 128² game (it has points of interest); wood and stone given in tick 1; a campfire, a storage and a house near the hero;
    /// two farmers spawned; the chief earns the fame of level 4 and ten more (three choices) and takes the banner and the keen eye; the
    /// spear, the chief's sword and the silver ring come (the sword is worn, the spear goes to the armory) and the ring a second time
    /// (gold instead); the mail shirt's blueprint is learnt and the smith works on it; a captive waits at the first point of interest and
    /// a guard there is 12 points short; 50 ticks on, the save is taken with one command pending: the third talent.
    /// </summary>
    public static Simulation BuildChiefSlice()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(ChiefSliceSeed, 128, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 200));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        PlaceAndBuild(sim, "storage", 2);
        PlaceAndBuild(sim, "house", 2);
        Jobs.JobTestWorld.SpawnIdle(sim, "farmer");
        Jobs.JobTestWorld.SpawnIdle(sim, "farmer");
        GameWorld world = sim.World!;
        Core.Heroes.ChiefRules.AddFame(sim, sim.Content.Chief.LevelFame[3] + 10, Core.Heroes.ChiefDeeds.Raid);
        sim.Enqueue(new ChooseTalentCommand("warlord_banner"));
        sim.Step();
        sim.Enqueue(new ChooseTalentCommand("wanderer_eye"));
        sim.Step();
        foreach (string gear in new[] { "gear_boar_spear", "gear_chief_sword", "gear_silver_ring", "gear_silver_ring" })
        {
            Assert.True(Core.Heroes.GearRules.TryGive(sim, gear, "chest"));
        }

        Assert.True(Core.Heroes.GearRules.LearnBlueprint(sim, "gear_mail_shirt", "ruins"));
        Assert.True(sim.Content.TryGetId("gear_mail_shirt", out DefId mail));
        world.Chief.ForgeList.Add(new Core.Heroes.ForgeOrder(mail, sim.Tick + 900));
        Assert.True(sim.Content.TryGetId("healer", out DefId healer));
        Assert.True(world.Pois.Count > 0);
        world.Chief.CaptiveList.Add(new Core.Heroes.WaitingCaptive(0, healer, sim.Tick + 5000));
        world.Chief.WoundList.Add(new Core.Heroes.PlaceWound(0, 12, sim.Tick + 3000));
        sim.Step(50);
        sim.Enqueue(new ChooseTalentCommand(Core.Heroes.ChiefRules.Offer(sim)[0].Id));
        return sim;
    }

    /// <summary>
    /// Script of the golden sample of the current format (<c>Golden/save_v100.sav</c>, ADR 0040): the chief's game of
    /// <see cref="BuildChiefSlice"/>, 40 more ticks on so the talent is chosen and the squads of the factions have formed.
    /// </summary>
    public static Simulation BuildGoldenSample()
    {
        Simulation sim = BuildChiefSlice();
        sim.Step(40);
        return sim;
    }

    /// <summary>
    /// The town era with an army: the real 512² test map; a campfire and a storage with 600 berries; the town era reached; six guards and
    /// two archers by the hero; the first orc camp explored and a «plunder» campaign called on it; the march goes on until the party is on
    /// the road, then 150 ticks more (the fixture of wave 0 of iteration 2, built by today's code since the format reset).
    /// </summary>
    public static Simulation BuildMarchSlice()
    {
        (Simulation sim, EntityId _, SettlementRecord camp, _) = War.CampaignTestWorld.NewGame(guards: 6, archers: 2, food: 600);
        Assert.True(sim.Content.TryGetId("town", out DefId town));
        sim.World!.ReachedEra = town;
        War.CampaignTestWorld.Start(sim, camp.Id, "plunder");
        War.CampaignTestWorld.StepUntil(sim, CampaignPhase.March);
        sim.Step(150);
        Assert.Equal(CampaignPhase.March, War.CampaignTestWorld.Phase(sim));
        return sim;
    }

    /// <summary>
    /// A new 64² game where the hero walks (sprinting) to a node, gathers from it and is then sent elsewhere; a marker
    /// occupies a tile. Runs <paramref name="ticks"/> ticks after the orders.
    /// </summary>
    public static Simulation BuildHeroGame(int ticks)
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(0x4E50, 64, Difficulty.Normal));
        (int tx, int ty) = Heroes.HeroTestWorld.NearestNode(sim, ResourceKind.Tree);
        sim.Enqueue(new GiveItemCommand("stone", 120));
        sim.Enqueue(new SpawnMarkerCommand(Position.FromTile(4, 4)));
        sim.Enqueue(new GatherCommand(tx, ty));
        sim.Step();
        Assert.True(sim.World!.Tiles.TryOccupy(4, 4, sim.Entities.Registry.AliveEntities().Last()));
        sim.Step(ticks);
        return sim;
    }

    /// <summary>A new 64² game run for <paramref name="ticks"/> ticks with a few markers, ending with a pending reveal.</summary>
    public static Simulation BuildWorld(ulong seed = 0xF06, int ticks = 30, Difficulty difficulty = Difficulty.Normal)
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(seed, 64, difficulty));
        for (int i = 0; i < ticks; i++)
        {
            if (i % 7 == 0)
            {
                sim.Enqueue(new SpawnMarkerCommand(Position.FromTile(i % 64, (i * 3) % 64)));
            }

            sim.Step();
        }

        sim.Enqueue(new RevealAllCommand());
        return sim;
    }

    /// <summary>A longer busy run (seeded random script) ending with a pending spawn and a pending destroy of a live entity.</summary>
    public static Simulation BuildBusy(ulong seed = 0xBEEF, int ticks = 120)
    {
        var sim = new Simulation(seed, SimTestData.Real);
        var script = new Xoshiro256StarStar(seed ^ 0x1234);
        for (int i = 0; i < ticks; i++)
        {
            if (script.ChancePercent(30))
            {
                sim.Enqueue(new SpawnMarkerCommand(new Position(script.NextInt(-1000, 1000), script.NextInt(-1000, 1000))));
            }

            EntityId[] alive = sim.Entities.Registry.AliveEntities().ToArray();
            if (alive.Length > 0 && script.ChancePercent(15))
            {
                sim.Enqueue(new DestroyEntityCommand(alive[script.NextInt(alive.Length)]));
            }

            sim.Step();
        }

        sim.Rng[RngStreamId.Events].NextUInt64();
        sim.Enqueue(new SpawnMarkerCommand(new Position(1, 2)));
        sim.Enqueue(new DestroyEntityCommand(sim.Entities.Registry.AliveEntities().First()));
        return sim;
    }

    // Steps until `done` or `limit` ticks, whichever comes first: a slice is a state of the game to save, not a test of its rules, so a
    // rule that changed (a worker that carries less, a barracks that recruits later) moves the moment of the save instead of breaking it.
    private static void StepAtMost(Simulation sim, Func<bool> done, int limit)
    {
        for (int i = 0; i < limit && !done(); i++)
        {
            sim.Step();
        }
    }

    // Places a building near the hero (its cost must be in the backpack) and runs until it is built.
    private static EntityId PlaceAndBuild(Simulation sim, string id, int minDistance)
    {
        (int x, int y) = Buildings.BuildingTestWorld.FindSpot(sim, id, minDistance: minDistance);
        sim.Enqueue(new PlaceBuildingCommand(id, x, y));
        sim.Step();
        EntityId placed = sim.World!.BuildingEvents[^1].Building;
        Heroes.HeroTestWorld.StepUntil(sim, () => sim.World.Buildings.Get(placed).State == Core.Buildings.BuildingState.Active);
        return placed;
    }

    // A human settlement of `level` (full garrison) on the side of the map away from the territory's center, brought onto the map.
    private static SettlementRecord AddHumanTown(Simulation sim, int level)
    {
        GameWorld world = sim.World!;
        Core.Buildings.Territory territory = Core.Buildings.Construction.GetTerritory(sim)!.Value;
        int x = territory.CenterX < world.Size / 2 ? world.Size - 14 : 13;
        int y = territory.CenterY < world.Size / 2 ? world.Size - 14 : 13;
        byte human = War.RaidTestWorld.Human;
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int id = settlements.Count == 0 ? FactionTable.FirstSettlementId : settlements[^1].Id + 1;
        settlements.Add(new SettlementRecord(id, human, x, y, level, FactionIds.RaceOf(sim.Content, human).SettlementLevels[level].Garrison, 0,
            SettlementState.Strategic, FactionTable.Never, AssaultMode.None, FactionTable.Never));
        SettlementMaterializer.Materialize(sim, world, settlements.Count - 1);
        return settlements[^1];
    }
}
