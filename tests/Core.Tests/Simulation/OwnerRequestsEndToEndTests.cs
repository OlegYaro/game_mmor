using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.DevConsole;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Jobs;
using Core.Logging;
using Core.Raids;
using Core.Replay;
using Core.Residents;
using Core.Save;
using Core.Sim;
using Core.Tests.Content;
using Core.Tests.Factions;
using Core.WorldGen;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;
using ConsoleType = Core.DevConsole.DevConsole;

namespace Core.Tests.Sim;

/// <summary>
/// End-to-end checks of the owner's requests of 24–25.10.2026 after the merge of six branches, on the real 512² map and the
/// real data, driven by the console and the commands the game sends: the economy without coal (ingots from ore and wood,
/// a far outpost with a mine, bows at the forge, one worker per workshop and faster upgrades, the gathering toggles
/// through a save and a replay) and the army (recruiting by choice for a sword or a bow, no path disbands, soldiers and
/// craftsmen never take other work for two days, "+" on a tower, posts after the alarm, the station order, squads in the
/// save, a test raid against six trained guards).
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class OwnerRequestsEndToEndTests
{
    private readonly SimLog _log = new();
    private readonly ITestOutputHelper _output;

    public OwnerRequestsEndToEndTests(ITestOutputHelper output) => _output = output;

    private ConsoleType Console(Simulation sim) =>
        new(new DevConsoleContext(new SimulationHolder(sim), new TickScheduler(10), _log, sim.Content, Path.GetTempPath()));

    // Runs a console line that must be accepted, then the tick that executes its command.
    private static void Run(ConsoleType console, Simulation sim, string line)
    {
        ConsoleResult result = console.Execute(line);
        Assert.True(result.Success, line + ": " + result.Text);
        sim.Step();
    }

    private static long Flow(Simulation sim, LedgerFlow flow, string item) => sim.World!.Ledger.Get(flow, Item(sim, item));

    // The real game with every tile explored (console «reveal»), a campfire, a storage with food, two houses and the village era.
    private (Simulation Sim, EntityId Storage, ConsoleType Console) Village()
    {
        Simulation sim = FactionTestWorld.NewRealGame();
        ConsoleType console = Console(sim);
        Run(console, sim, "reveal");
        Build(sim, "campfire");
        EntityId storage = Build(sim, "storage");
        Build(sim, "house");
        Build(sim, "house");
        Residents.ResidentTestWorld.StoreFood(sim, storage, 600);
        War.CombatTestWorld.Village(sim);
        return (sim, storage, console);
    }

    [Fact]
    [Trait("Category", "Simulation")]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-BUILD-09")]
    public void TheEconomyWithoutCoalWorksOnTheRealMap()
    {
        (Simulation sim, EntityId storage, ConsoleType console) = Village();
        GameWorld world = sim.World!;

        // No coal anywhere: no item, every vein of the map an ore vein, the ingot is 2 ore + 1 wood at the smelter.
        Assert.False(sim.Content.TryGetId("coal", out _));
        Assert.NotEmpty(world.Map.Veins);
        Assert.All(world.Map.Veins, v => Assert.Equal(ResourceKind.OreVein, v.Kind));
        RecipeDef ingot = sim.Content.Get<RecipeDef>(Item(sim, "recipe_ingot"));
        Assert.Equal([("ore", 2), ("wood", 1)], ingot.Inputs.Select(i => (i.Item, i.Count)));
        Assert.Equal(("ingot", 1), (ingot.Output.Item, ingot.Output.Count));

        // A far vein (the farthest one the residents can walk to): an outpost next to it, a mine on it, a miner mines it.
        Territory territory = Construction.GetTerritory(sim)!.Value;
        Position hero = sim.Positions.Get(world.HeroEntity);
        int home = world.Pathfinder.Connectivity.GetComponent(world.Pathfinder.Grid.Index(hero.TileX, hero.TileY));
        Vein far = world.Map.Veins
            .Where(v => Reachable(sim, home, v))
            .OrderByDescending(v => Distance(territory, v.X, v.Y))
            .First();
        Assert.True(Distance(territory, far.X, far.Y) >= 100, $"the farthest reachable vein is {Distance(territory, far.X, far.Y)} tiles away");
        Assert.False(territory.Contains(far.X, far.Y));
        GiveCost(sim, "outpost", 1);
        (int ox, int oy) = FindSpot(sim, "outpost", minDistance: 0, near: (far.X, far.Y));
        EntityId outpost = Place(sim, "outpost", ox, oy, give: false);
        StepUntilActive(sim, outpost);
        GiveCost(sim, "mine", 1);
        (int mx, int my) = FindSpot(sim, "mine", minDistance: 0, near: (far.X, far.Y));
        EntityId mine = Place(sim, "mine", mx, my, give: false);
        StepUntilActive(sim, mine);
        Spawn(sim, "miner");
        Run(console, sim, $"assign {mine.Index} +1");
        StepUntil(sim, () => StoredEverywhere(sim, "ore") >= 6, 30_000);

        // The smelter makes ingots of that ore and wood: one worker, the second "+" is refused.
        EntityId smelter = Build(sim, "smelter");
        Spawn(sim, "craftsman");
        Spawn(sim, "craftsman");
        Run(console, sim, $"assign {smelter.Index} +1");
        Assert.Equal(BuildResult.SlotsFull, Order(sim, new AssignWorkerCommand(smelter, 1)).Result);
        Fill(sim, storage, "wood", 10);

        // The outpost's ore stays at the outpost (only its convoy carries it away); the smelter works with ore of the main storage.
        Fill(sim, storage, "ore", 6);
        long oreUsed = Flow(sim, LedgerFlow.Consumed, "ore");
        long woodUsed = Flow(sim, LedgerFlow.Consumed, "wood");
        Run(console, sim, $"order {smelter.Index} 2");
        StepUntil(sim, () => StoredEverywhere(sim, "ingot") >= 2, 10_000);
        Assert.Equal(4, Flow(sim, LedgerFlow.Consumed, "ore") - oreUsed);
        Assert.Equal(2, Flow(sim, LedgerFlow.Consumed, "wood") - woodUsed);

        // The forge switched to bows by the console makes bows of boards.
        EntityId sawmill = Build(sim, "sawmill");
        Run(console, sim, $"assign {sawmill.Index} +1");
        EntityId forge = Build(sim, "forge");
        Spawn(sim, "craftsman");
        Run(console, sim, $"assign {forge.Index} +1");
        Assert.Contains(console.Execute($"recipe {forge.Index}").Lines, l => l.Contains("recipe_bow: 3 lumber -> 1 bow", StringComparison.Ordinal));
        Run(console, sim, $"recipe {forge.Index} recipe_bow");
        Fill(sim, storage, "lumber", 6);
        Run(console, sim, $"order {forge.Index} 2");
        StepUntil(sim, () => StoredEverywhere(sim, "bow") >= 2, 10_000);
        Assert.Equal(2, Flow(sim, LedgerFlow.Produced, "bow"));

        // Every workshop has one worker on every level and its upgrades are faster; the sawmill II makes boards faster.
        foreach (BuildingDef def in sim.Content.Buildings.Where(b => b.Levels[0].Work?.Job == "craft"))
        {
            Assert.All(def.Levels, l => Assert.Equal(1, l.Work!.Slots));
            Assert.True(def.Levels.Count >= 2, def.Id + " has no upgrade");
            Assert.True(def.Levels.Zip(def.Levels.Skip(1)).All(p => p.Second.Work!.CraftSpeedPercent > p.First.Work!.CraftSpeedPercent), def.Id);
        }

        Fill(sim, storage, "wood", 40);
        int slow = TicksForBoards(sim, console, sawmill, 4);
        Assert.Equal(100, WorkshopRules.SpeedPercentOf(sim.Content, world.Buildings.Get(sawmill)));
        GiveCost(sim, "sawmill", 2);
        Run(console, sim, $"upgrade {sawmill.Index}");
        StepUntilActive(sim, sawmill);
        Assert.Equal(2, world.Buildings.Get(sawmill).Level);
        Assert.Equal(150, WorkshopRules.SpeedPercentOf(sim.Content, world.Buildings.Get(sawmill)));
        int fast = TicksForBoards(sim, console, sawmill, 4);
        Assert.True(fast * 100 < slow * 85, $"4 boards took {slow} ticks at level I and {fast} at level II");
        _output.WriteLine($"economy: vein {far.X},{far.Y} at {Distance(territory, far.X, far.Y)} tiles, outpost {ox},{oy}, mine {mx},{my}; "
            + $"ore mined {Flow(sim, LedgerFlow.Harvested, "ore")}+{Flow(sim, LedgerFlow.Gathered, "ore")}, ingots {Flow(sim, LedgerFlow.Produced, "ingot")}, "
            + $"bows {Flow(sim, LedgerFlow.Produced, "bow")}; 4 boards {slow} ticks at I, {fast} at II; tick {sim.Tick}");
    }

    // Orders `count` boards at the sawmill and returns the ticks until they are produced.
    private static int TicksForBoards(Simulation sim, ConsoleType console, EntityId sawmill, int count)
    {
        long made = Flow(sim, LedgerFlow.Produced, "lumber");
        Run(console, sim, $"order {sawmill.Index} {count}");
        return StepUntil(sim, () => Flow(sim, LedgerFlow.Produced, "lumber") >= made + count, 20_000);
    }

    private static long Distance(Territory t, int x, int y) => (long)Math.Sqrt(((long)(x - t.CenterX) * (x - t.CenterX)) + ((long)(y - t.CenterY) * (y - t.CenterY)));

    private static bool Reachable(Simulation sim, int component, Vein vein)
    {
        GameWorld world = sim.World!;
        for (int dy = -vein.Radius - 2; dy <= vein.Radius + 2; dy++)
        {
            for (int dx = -vein.Radius - 2; dx <= vein.Radius + 2; dx++)
            {
                int x = vein.X + dx;
                int y = vein.Y + dy;
                if (x >= 0 && y >= 0 && x < world.Size && y < world.Size && world.Pathfinder.Grid.IsPassable(x, y)
                    && world.Pathfinder.Connectivity.GetComponent(world.Pathfinder.Grid.Index(x, y)) == component)
                {
                    return true;
                }
            }
        }

        return false;
    }

    [Fact]
    [Trait("Category", "Simulation")]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-SAVE-02")]
    public void TheWoodToggleStopsAndResumesTheLumberjackThroughASaveAndAReplay()
    {
        // Only commands from tick 0 (a replay must rebuild everything): the real map, a campfire and a storage, a lumberjack
        // that only chops.
        Simulation sim = FactionTestWorld.NewRealGame();
        var recorder = new ReplayRecorder(sim);
        recorder.Enqueue(new RevealAllCommand());
        // The test world has no automatic wants (WithoutAutoWants sets them straight, outside the commands): the same by command for
        // the replay too. Since step 1 of the concept rework (P-239) the lumberjacks and the stonemasons are automatic as well as the
        // farmers, and a replay that kept them automatic went its own way.
        foreach (WantDef want in sim.Content.Labor.Wants.Where(w => w.Default == LaborBalanceDef.AutoWant))
        {
            recorder.Enqueue(new SetWantCommand(want.Profession, 0));
        }
        foreach (string id in new[] { "campfire", "storage" })
        {
            BuildingDef def = sim.Content.Get<BuildingDef>(Item(sim, id));
            foreach (ItemAmountDef cost in def.Levels[0].Cost)
            {
                recorder.Enqueue(new GiveItemCommand(cost.Item, cost.Count));
            }

            sim.Step();
            (int x, int y) = FindSpot(sim, id);
            recorder.Enqueue(new PlaceBuildingCommand(id, x, y, 0));
            sim.Step();
            EntityId placed = sim.World!.BuildingEvents[^1].Building;
            StepUntilActive(sim, placed);
        }

        recorder.Enqueue(new SpawnResidentCommand("lumberjack"));
        sim.Step();
        EntityId lumberjack = Residents.ResidentTestWorld.Newest(sim);
        foreach (JobKind kind in JobKinds.WorkTypes.Where(k => k != JobKind.Chop && k != JobKind.Train))
        {
            recorder.Enqueue(new SetWorkPriorityCommand(lumberjack, JobKinds.NameOf(kind), 0));
        }

        recorder.Enqueue(new SetWorkPriorityCommand(lumberjack, "chop", 1));
        StepUntil(sim, () => Flow(sim, LedgerFlow.Gathered, "wood") > 0, 5000);

        // Hold 0 (wave 1b, the stock limit that replaced the toggle): no more chopping, also after a save and load in the middle.
        recorder.Enqueue(new SetStockLimitCommand("wood", 0));
        sim.Step(300);
        long chopped = Flow(sim, LedgerFlow.Gathered, "wood");
        Simulation twin = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Simulation!;
        Assert.Equal(0, twin.World!.StockHolds[twin.Content.Labor.LimitIndexOf("wood")]);
        for (int i = 0; i < 2000; i++)
        {
            sim.Step();
            twin.Step();
            Assert.NotEqual(JobKind.Chop, JobOf(sim, lumberjack).Kind);
            Assert.NotEqual(JobKind.Chop, JobOf(twin, lumberjack).Kind);
        }

        Assert.Equal(chopped, Flow(sim, LedgerFlow.Gathered, "wood"));
        Assert.Equal(sim.ComputeHashes().Entries, twin.ComputeHashes().Entries);
        // Idle, it names the limit; otherwise it does hands work, never chopping.
        Assert.True(JobOf(sim, lumberjack).Kind != JobKind.None || JobBoard.IdleRefusal(sim, lumberjack) == StorageRefusal.LimitReached);

        // No limit again: it chops again, the same way in the twin.
        recorder.Enqueue(new SetStockLimitCommand("wood", -1));
        twin.Enqueue(new SetStockLimitCommand("wood", -1));
        StepUntil(sim, () => Flow(sim, LedgerFlow.Gathered, "wood") > chopped, 5000);
        sim.Step(200);
        while (twin.Tick < sim.Tick)
        {
            twin.Step();
        }

        Assert.Equal(sim.ComputeHashes().Entries, twin.ComputeHashes().Entries);

        // The replay of the commands ends in the same state.
        ReplayPlayer player = ReplayPlayer.Start(ReplayFile.Parse(recorder.ToReplay().ToJson()), sim.Content);
        player.RunToEnd();
        while (player.Simulation.Tick < sim.Tick)
        {
            player.Simulation.Step();
        }

        Assert.Equal(sim.ComputeHashes().Combined, player.Simulation.ComputeHashes().Combined);
    }

    [Fact]
    [Trait("Category", "Simulation")]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "FR-NPC-07")]
    public void TheArmyAndTheCraftsmenKeepToTheirWorkOnTheRealMap()
    {
        (Simulation sim, EntityId storage, ConsoleType console) = Village();
        GameWorld world = sim.World!;
        EntityId barracks = Build(sim, "barracks");
        EntityId[] recruits = [.. Enumerable.Range(0, 6).Select(_ => Spawn(sim, "farmer"))];

        // "+" in the barracks: the chosen resident as a swordsman for a sword or an archer for a bow; refused without them.
        BuildingEvent refused = Recruit(sim, console, barracks, recruits[0], "guard");
        Assert.Equal(BuildResult.NoWeapon, refused.Result);
        Assert.Equal(BuildResult.NoBow, Recruit(sim, console, barracks, recruits[0], "archer").Result);
        War.CombatTestWorld.Arm(sim, 4);
        War.CombatTestWorld.ArmBows(sim, 2);
        for (int i = 0; i < 6; i++)
        {
            string role = i < 4 ? "guard" : "archer";
            Assert.Equal(BuildResult.Ok, Recruit(sim, console, barracks, recruits[i], role).Result);
            Assert.Equal(role, sim.Content.Get<ProfessionDef>(world.Residents.Get(recruits[i]).Profession).Id);
        }

        Assert.Equal((0, 0), (StoredEverywhere(sim, "sword"), StoredEverywhere(sim, "bow")));
        Assert.Equal(recruits, WorkCrews.Of(world, barracks));

        // No path disbands: "-" (console assign -1), a lower garrison target, another profession by the console.
        Assert.Equal(BuildResult.NoDisband, Order(sim, new AssignWorkerCommand(barracks, -1)).Result);
        Assert.Equal(BuildResult.NoDisband, Order(sim, new SetGarrisonCommand(barracks, 2, false)).Result);
        Assert.True(console.Execute($"assign {barracks.Index} -1").Success);
        sim.Step();
        Assert.Equal(BuildResult.NoDisband, LastEvent(sim).Result);
        console.Execute($"garrison {barracks.Index} 1"); // refused by the console or by Core; either way nobody leaves
        sim.Step();
        console.Execute($"setprofession {recruits[0].Index} farmer");
        sim.Step();
        Assert.Equal(recruits, WorkCrews.Of(world, barracks));
        Assert.Equal("guard", sim.Content.Get<ProfessionDef>(world.Residents.Get(recruits[0]).Profession).Id);

        // Craftsmen with no order anywhere and ordinary workers; farmers, lumberjacks and miners keep editable priorities.
        Build(sim, "sawmill");
        EntityId[] craftsmen = [Spawn(sim, "craftsman"), Spawn(sim, "craftsman")];
        EntityId lumberjack = Spawn(sim, "lumberjack");
        EntityId farmer = Spawn(sim, "farmer");
        EntityId miner = Spawn(sim, "miner");
        foreach (EntityId worker in new[] { lumberjack, farmer, miner })
        {
            ProfessionDef profession = sim.Content.Get<ProfessionDef>(world.Residents.Get(worker).Profession);
            foreach (JobKind kind in JobKinds.WorkTypes)
            {
                // 27.10.2026: fields are for farmers only.
                Assert.Equal(kind != JobKind.Train && (kind != JobKind.Farm || worker == farmer), WorkPriorities.Allows(profession, kind));
            }

            Run(console, sim, $"setpriority {worker.Index} quarry 2");
            Assert.Equal(2, world.Residents.Get(worker).Priorities.Get(JobKind.Quarry));
        }

        Run(console, sim, $"setpriority {craftsmen[0].Index} forage 1");
        Assert.Equal(0, world.Residents.Get(craftsmen[0]).Priorities.Get(JobKind.Forage));

        // Two game days: soldiers only train, craftsmen never gather, the lumberjack chops. Wave 3 (К8): the soldiers are paid
        // their wages from the treasury, or one leaves a day.
        world.Treasury = 1000;
        long chopped = Flow(sim, LedgerFlow.Gathered, "wood");
        int days = 2 * FactionTestWorld.TicksPerDay;
        var duties = new HashSet<SoldierDuty>();
        for (int i = 0; i < days; i++)
        {
            sim.Step();
            foreach (EntityId soldier in recruits)
            {
                Assert.Contains(JobOf(sim, soldier).Kind, new[] { JobKind.None, JobKind.Train });
                duties.Add(JobBoard.DutyOf(sim, soldier));
            }

            foreach (EntityId craftsman in craftsmen)
            {
                Assert.Contains(JobOf(sim, craftsman).Kind, new[] { JobKind.None, JobKind.Craft, JobKind.Deliver });
            }
        }

        Assert.True(Flow(sim, LedgerFlow.Gathered, "wood") > chopped);
        Assert.Contains(SoldierDuty.Drill, duties);
        Assert.Contains(SoldierDuty.Patrol, duties);
        Assert.All(recruits, s => Assert.True(sim.Entities.IsAlive(s)));

        // "+" on a tower takes an archer of the barracks up.
        EntityId tower = Build(sim, "tower", minDistance: 4);
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(tower, 1)).Result);
        EntityId up = Assert.Single(WorkCrews.Of(world, tower));
        Assert.Equal("archer", sim.Content.Get<ProfessionDef>(world.Residents.Get(up).Profession).Id);
        StepUntil(sim, () => JobBoard.DutyOf(sim, up) == SoldierDuty.Post && JobOf(sim, up).Phase == JobPhase.Working, 5000);
        Assert.Equal(2, world.SiegeHooks.RaiseAt(TileOf(sim, up)));

        // A post of the player outlasts the alarm; the station order puts the other archer on the tower.
        EntityId sentry = recruits[0];
        (int px, int py) = War.CombatTestWorld.PassableAt(sim, War.CombatTestWorld.MeetingTile(sim).X, War.CombatTestWorld.MeetingTile(sim).Y, 6);
        sim.Enqueue(new CommandMoveCommand(new UnitSelection([sentry]), px, py));
        StepUntil(sim, () => world.CombatOrders.TryGet(sentry, out CombatOrder o) && o.Kind == CombatOrderKind.Hold, 3000);
        EntityId other = recruits[5] == up ? recruits[4] : recruits[5];
        sim.Enqueue(new CommandStationCommand(new UnitSelection([other]), tower));
        StepUntil(sim, () => world.CombatOrders.TryGet(other, out CombatOrder o) && o.Kind == CombatOrderKind.Hold, 3000);
        Assert.Equal(2, world.SiegeHooks.RaiseAt(TileOf(sim, other)));
        int post = world.CombatOrders.Get(sentry).Tile;
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step(20);
        sim.Enqueue(new SetAlarmCommand(false));
        sim.Step(200);
        Assert.Equal(post, world.CombatOrders.Get(sentry).Tile);
        Assert.Equal(post, TileOf(sim, sentry));
        Assert.Equal(2, world.SiegeHooks.RaiseAt(TileOf(sim, other)));

        // Squads set and cleared, kept through a save and load that goes on alike.
        sim.Enqueue(new SetSquadCommand(1, new UnitSelection([recruits[1], recruits[2]])));
        sim.Enqueue(new SetSquadCommand(2, new UnitSelection([recruits[3]])));
        sim.Enqueue(new SetSquadCommand(3, new UnitSelection([recruits[1]])));
        sim.Step();
        Assert.Equal([(1, recruits[2]), (2, recruits[3]), (3, recruits[1])], Squads.Of(sim).Select(s => (s.Number, s.Members.Single())));
        sim.Enqueue(new ClearSquadCommand(2));
        sim.Step();
        SaveLoadResult loaded = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content);
        Assert.Equal(SaveFormat.CurrentVersion, loaded.SourceFormatVersion);
        Simulation twin = loaded.Simulation!;
        Assert.Equal(Squads.Of(sim), Squads.Of(twin));
        Assert.Equal([1, 3], Squads.Of(twin).Select(s => s.Number));
        Assert.Equal(post, twin.World!.CombatOrders.Get(sentry).Tile);
        sim.Step(600);
        twin.Step(600);
        Assert.Equal(sim.ComputeHashes().Entries, twin.ComputeHashes().Entries);
        Assert.Equal(recruits.OrderBy(e => e.Index), WorkCrews.Of(twin.World, barracks).Concat(WorkCrews.Of(twin.World, tower)).OrderBy(e => e.Index));
        _output.WriteLine($"army: tick {sim.Tick}, duties seen {string.Join(",", duties)}, wood chopped {Flow(sim, LedgerFlow.Gathered, "wood") - chopped}");
    }

    private static int TileOf(Simulation sim, EntityId entity)
    {
        Position p = sim.Positions.Get(entity);
        return (p.TileY * sim.World!.Size) + p.TileX;
    }

    // The recruit picker's "Hire" (RecruitSoldierCommand) through the console's «recruit».
    private static BuildingEvent Recruit(Simulation sim, ConsoleType console, EntityId building, EntityId resident, string role)
    {
        long before = sim.World!.LastBuildingEventSequence;
        ConsoleResult result = console.Execute($"recruit {building.Index} {resident.Index} {role}");
        Assert.True(result.Success, result.Text);
        Assert.Equal(new RecruitSoldierCommand(building, resident, role), sim.PendingCommands[^1].Command);
        sim.Step();
        Assert.Equal(before + 1, sim.World.LastBuildingEventSequence);
        return LastEvent(sim);
    }

    [Fact]
    [Trait("Category", "Simulation")]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-WAR-01")]
    public void SixTrainedGuardsMeetTheConsolesTestRaid()
    {
        (Simulation sim, _, ConsoleType console) = Village();
        GameWorld world = sim.World!;
        EntityId barracks = Build(sim, "barracks");
        War.CombatTestWorld.Arm(sim, 6);
        int melee = SkillNames.All.ToList().IndexOf("melee");
        var guards = new List<EntityId>();
        for (int i = 0; i < 6; i++)
        {
            EntityId recruit = Spawn(sim, "farmer");
            Assert.Equal(BuildResult.Ok, Recruit(sim, console, barracks, recruit, "guard").Result);
            guards.Add(recruit);
        }

        sim.Step(1200);
        foreach (EntityId g in guards)
        {
            ref Resident r = ref world.Residents.Get(g);
            r = r with { Skills = r.Skills.With(melee, 5) };
        }

        // «raidtest» (6 orcs by default): announced, on the map after the warning, then fought out.
        Run(console, sim, "raidtest");
        PartyRecord party = Assert.Single(world.Factions.Parties);
        Assert.Equal(PartyState.Marching, party.State);
        Assert.True(AlarmRules.IsOn(sim));
        StepUntil(sim, () => world.Factions.Parties[0].State != PartyState.Marching, sim.Content.Raids.TestRaidRules.WarningTicks + 5);
        List<EntityId> raiders = RaidTactics.MembersOf(world, party.Id);
        Assert.Equal(sim.Content.Raids.TestRaidRules.Count, raiders.Count);
        for (int i = 0; i < 20_000 && world.Factions.Parties.Count > 0 && world.Factions.Parties[0].State != PartyState.Returning; i++)
        {
            sim.Step();
        }

        int guardsLost = guards.Count(g => !CombatRules.IsAlive(sim, g));
        int orcsLeft = raiders.Count(o => sim.Entities.IsAlive(o) && CombatRules.IsAlive(sim, o));
        _output.WriteLine($"raidtest: guards lost {guardsLost}/6, orcs left {orcsLeft}/{raiders.Count}, tick {sim.Tick}");
        Assert.True(guardsLost < guards.Count, $"all six guards died ({orcsLeft} orcs left)");
        Assert.True(orcsLeft * 2 <= raiders.Count, $"{orcsLeft} of {raiders.Count} orcs left, {guardsLost} guards lost");
    }

    [Fact]
    [Trait("Category", "Simulation")]
    [Trait("Req", "FR-SAVE-04")]
    public void TheOneSaveSampleIsOfTheCurrentFormatAndFilesOfTheFormatsBeforeTheResetAreRefused()
    {
        // ADR 0040 (format reset of 03.12.2026): one golden sample, of the current format; it loads, plays on and saves again.
        string golden = Path.Combine(TestPaths.Root, "tests", "Core.Tests", "Golden");
        Assert.Equal([$"save_v{SaveFormat.CurrentVersion}.sav"], Directory.GetFiles(golden, "save_v*.sav").Select(Path.GetFileName));
        SaveLoadResult result = SaveGame.ReadFile(Path.Combine(golden, $"save_v{SaveFormat.CurrentVersion}.sav"), SimTestData.Real);
        Assert.True(result.Succeeded, $"{result.Error?.Kind} {result.Error?.Message}");
        Simulation sim = result.Simulation!;
        sim.Step(20);
        SaveLoadResult again = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content);
        Assert.True(again.Succeeded, again.Error?.Message);
        Assert.Equal(SaveFormat.CurrentVersion, again.SourceFormatVersion);

        // Every format before the reset (v1 to v25 were real, the rest up to v99 never existed) is an old build's file.
        byte[] bytes = SaveGame.ToBytes(sim);
        int newline = Array.IndexOf(bytes, (byte)'\n');
        for (int version = 1; version < SaveFormat.CurrentVersion; version++)
        {
            var header = System.Text.Json.Nodes.JsonNode.Parse(bytes.AsSpan(0, newline))!.AsObject();
            header[SaveFormat.VersionProperty] = version;
            SaveLoadResult old = SaveGame.Read([.. System.Text.Encoding.UTF8.GetBytes(header.ToJsonString()), .. bytes.AsSpan(newline)], SimTestData.Real);
            Assert.Equal(SaveErrorKind.OldFormat, old.Error?.Kind);
        }
    }
}
