using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Jobs;
using Core.Raids;
using Core.Residents;
using Core.Save;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.War.CombatTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The army (24.10.2026, owner's notes: soldiers "stand and do nothing", archers without a barracks and beside the tower,
/// guards turned back into workers right after a raid; P-64…P-68): recruiting costs a sword, archers only by promotion in a
/// barracks II, no disbanding in the alarm or right after a raid, drill and patrol take turns, the archer stands on its
/// tower, an empty town lures stronger raids, the console's test raid.
/// </summary>
public sealed class MilitaryTests
{
    private static SoldierRulesDef Rules => SimTestData.Real.Combat.SoldierRules;

    private static readonly int _melee = SkillNames.All.ToList().IndexOf("melee");

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-WAR-01")]
    public void RecruitingAGuardCostsASwordAndAFreeGuardJoinsWithoutOne()
    {
        (Simulation sim, EntityId barracks) = Barracks();
        GameWorld world = sim.World!;
        string sword = Rules.Weapon;

        // No sword in the storages: nobody ordinary joins, by hand or by itself, and the check says why.
        Assert.Equal(BuildResult.NoWeapon, JobBoard.RecruitCheck(sim, barracks));
        Assert.Equal(BuildResult.NoWeapon, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1)).Result);
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new SetGarrisonCommand(barracks, 2, true)).Result);
        sim.Step(20);
        Assert.Empty(WorkCrews.Of(world, barracks));

        // One sword: one farmer joins by itself and the sword is spent.
        Arm(sim, 1);
        JobTestWorld.StepUntil(sim, () => WorkCrews.Of(world, barracks).Count == 1, 50);
        Assert.Equal(0, JobTestWorld.StoredEverywhere(sim, sword));
        EntityId recruit = WorkCrews.Of(world, barracks)[0];
        Assert.Equal((Id(sim, "guard"), Id(sim, "farmer")), (world.Residents.Get(recruit).Profession, world.Residents.Get(recruit).FormerProfession));
        sim.Step(20);
        Assert.Single(WorkCrews.Of(world, barracks));

        // A free guard (its barracks is gone, or spawned) is already armed: it joins without a sword.
        EntityId free = JobTestWorld.Spawn(sim, "guard");
        JobTestWorld.StepUntil(sim, () => WorkCrews.Of(world, barracks).Count == 2, 50);
        Assert.Equal(free, WorkCrews.Of(world, barracks)[1]);
        Assert.Equal(0, JobTestWorld.StoredEverywhere(sim, sword));
        Assert.Equal(BuildResult.Ok, JobBoard.DisbandCheck(sim));
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-NPC-06")]
    public void NobodyBecomesASoldierByHand()
    {
        (Simulation sim, _) = Barracks();
        GameWorld world = sim.World!;
        EntityId farmer = JobTestWorld.Spawn(sim, "farmer");
        sim.Enqueue(new SetProfessionCommand(farmer, "guard"));
        sim.Enqueue(new SetProfessionCommand(farmer, "archer"));
        sim.Step();
        Assert.Equal(Id(sim, "farmer"), world.Residents.Get(farmer).Profession);
        Assert.NotNull(JobRules.ProfessionRefusal(sim, world, farmer, "guard"));
        Assert.Null(JobRules.ProfessionRefusal(sim, world, farmer, "lumberjack"));

        // Disbanding by hand is allowed in peace: a guard becomes a lumberjack.
        EntityId guard = JobTestWorld.Spawn(sim, "guard");
        sim.Enqueue(new SetProfessionCommand(guard, "lumberjack"));
        sim.Step();
        Assert.Equal(Id(sim, "lumberjack"), world.Residents.Get(guard).Profession);
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-WAR-01")]
    public void OnlyABarracksTwoPromotesASkilledGuardToAnArcherAndTheTowerTakesOnlyArchers()
    {
        (Simulation sim, EntityId barracks) = Barracks();
        GameWorld world = sim.World!;
        Arm(sim, 2);
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1)).Result);
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1)).Result);
        EntityId[] crew = [.. WorkCrews.Of(world, barracks)];
        SetMelee(world, crew[0], Rules.ArcherSkill + 2);
        SetMelee(world, crew[1], Rules.ArcherSkill - 1);
        EntityId tower = Buildings.BuildingTestWorld.Build(sim, "tower", minDistance: 4);
        Assert.Equal(BuildResult.NoArcher, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(tower, 1)).Result);

        // A barracks I does not train archers.
        Assert.Equal(BuildResult.LevelTooLow, Buildings.BuildingTestWorld.Order(sim, new PromoteArcherCommand(barracks, EntityId.None)).Result);

        // At level II: the unskilled guard is refused, the skilled one (picked as the most skilled) becomes an archer.
        ref Building level = ref world.Buildings.Get(barracks);
        level = level with { Level = Rules.ArcherBarracksLevel };
        Assert.Equal(BuildResult.NotSkilled, Buildings.BuildingTestWorld.Order(sim, new PromoteArcherCommand(barracks, crew[1])).Result);
        Assert.Equal(BuildResult.NoAssignedWorker, Buildings.BuildingTestWorld.Order(sim, new PromoteArcherCommand(barracks, tower)).Result);
        BuildingEvent promoted = Buildings.BuildingTestWorld.Order(sim, new PromoteArcherCommand(barracks, EntityId.None));
        Assert.Equal(BuildResult.Ok, promoted.Result);
        Assert.Equal((Id(sim, "archer"), Id(sim, "farmer")), (world.Residents.Get(crew[0]).Profession, world.Residents.Get(crew[0]).FormerProfession));
        Assert.Equal([crew[1]], WorkCrews.Of(world, barracks));
        Assert.Equal(BuildResult.NotAWorkplace, Buildings.BuildingTestWorld.Order(sim, new PromoteArcherCommand(tower, EntityId.None)).Result);

        // "+" on the tower takes the archer, and only an archer.
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(tower, 1)).Result);
        Assert.Equal([crew[0]], WorkCrews.Of(world, tower));
        Assert.Equal(BuildResult.NoArcher, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(tower, 1)).Result);
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-WAR-05")]
    public void GuardsCannotBeDisbandedInTheAlarmNorRightAfterARaidAndTheSwordIsNotReturned()
    {
        (Simulation sim, EntityId barracks) = Barracks();
        GameWorld world = sim.World!;
        Arm(sim, 2);
        Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1));
        Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1));
        EntityId[] crew = [.. WorkCrews.Of(world, barracks)];
        Assert.Equal(2, crew.Length);

        // The alarm: no "-", no lower target, no other profession by hand.
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step();
        Assert.Equal(BuildResult.DisbandForbidden, JobBoard.DisbandCheck(sim));
        Assert.Equal(BuildResult.DisbandForbidden, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, -1)).Result);
        Assert.Equal(BuildResult.DisbandForbidden, Buildings.BuildingTestWorld.Order(sim, new SetGarrisonCommand(barracks, 0, false)).Result);
        sim.Enqueue(new SetProfessionCommand(crew[0], "farmer"));
        sim.Step();
        Assert.Equal(crew, WorkCrews.Of(world, barracks));
        Assert.Equal(Id(sim, "guard"), world.Residents.Get(crew[0]).Profession);
        sim.Enqueue(new SetAlarmCommand(false));
        sim.Step();
        Assert.Equal(BuildResult.Ok, JobBoard.DisbandCheck(sim));

        // A raid has just ended: the truce of the cooldown.
        int orc = world.Factions.StatesList.FindIndex(s => s.Faction == Orc);
        Assert.True(orc >= 0);
        world.Factions.StatesList[orc] = world.Factions.StatesList[orc] with { LastRaidEndTick = sim.Tick };
        Assert.Equal(BuildResult.DisbandForbidden, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, -1)).Result);
        sim.Step(Rules.DisbandCooldownTicks - 2);
        Assert.Equal(BuildResult.DisbandForbidden, JobBoard.DisbandCheck(sim));
        sim.Step(2);

        // After it: "-" disbands the last guard, a farmer again; the sword is gone for good.
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, -1)).Result);
        Assert.Equal((Id(sim, "farmer"), default(DefId)), (world.Residents.Get(crew[1]).Profession, world.Residents.Get(crew[1]).FormerProfession));
        Assert.Equal(0, JobTestWorld.StoredEverywhere(sim, Rules.Weapon));
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    public void AGuardTakesTurnsAtDrillAndPatrolAlongTheRoute()
    {
        (Simulation sim, EntityId barracks) = Barracks();
        GameWorld world = sim.World!;
        EntityId tower = Buildings.BuildingTestWorld.Build(sim, "tower", minDistance: 6);
        EntityId guard = JobTestWorld.Spawn(sim, "guard");
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1)).Result);
        Position p = sim.Positions.Get(guard);
        int component = world.Pathfinder.Connectivity.GetComponent(world.Pathfinder.Grid.Index(p.TileX, p.TileY));
        IReadOnlyList<int> route = JobRules.PatrolRoute(sim, world, component);
        Assert.True(route.Count >= 3, $"The route has {route.Count} waypoints.");
        Assert.Equal(route.Count, route.Distinct().Count());

        // The tower is a waypoint: a tile of the ring around it.
        Building t = world.Buildings.Get(tower);
        Assert.Contains(route, w => Ring(w % world.Size, w / world.Size, t, 2, 2));

        // Over two turns of the clock it drills next to the barracks and walks the route, standing at the waypoints.
        var duties = new HashSet<SoldierDuty>();
        var visited = new HashSet<int>();
        int turn = (Rules.DrillCycles + Rules.PatrolCycles) * sim.Content.Combat.TrainCycleTicks;
        for (int i = 0; i < 2 * turn; i++)
        {
            sim.Step();
            duties.Add(JobBoard.DutyOf(sim, guard));
            ResidentJob job = world.Jobs.Get(guard);
            if (job is { Kind: JobKind.Train, Phase: JobPhase.Working, TargetTile: >= 0 })
            {
                Assert.Contains(job.GoalTile, route);
                (int x, int y) = TileOf(sim, guard);
                Assert.True(Math.Max(Math.Abs(x - (job.GoalTile % world.Size)), Math.Abs(y - (job.GoalTile / world.Size))) <= 1);
                visited.Add(job.GoalTile);
            }
        }

        Assert.Contains(SoldierDuty.Drill, duties);
        Assert.Contains(SoldierDuty.Patrol, duties);
        Assert.True(visited.Count >= 2, $"The patrol stood at {visited.Count} waypoints.");

        // A save in the middle of a patrol goes on alike.
        JobTestWorld.StepUntil(sim, () => JobBoard.DutyOf(sim, guard) == SoldierDuty.Patrol, 2 * turn);
        Simulation twin = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Simulation!;
        sim.Step(500);
        twin.Step(500);
        Assert.Equal(sim.ComputeHashes().Entries, twin.ComputeHashes().Entries);
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-WAR-12")]
    public void AnArcherStandsOnItsTowerShootsFartherAndComesDownWhenTakenOffOrTheTowerGoes()
    {
        (Simulation sim, _) = Barracks();
        GameWorld world = sim.World!;
        EntityId tower = Buildings.BuildingTestWorld.Build(sim, "tower", minDistance: 4);
        EntityId archer = JobTestWorld.Spawn(sim, "archer");
        int range = sim.Content.Get<UnitDef>(Id(sim, "unit_archer")).Range;
        Assert.Equal(range, WeaponTiers.StatsOf(sim, archer, CombatantOf(sim, archer), 0).Range);
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(tower, 1)).Result);

        // It walks to the foot and is put on the tower: its tile is the tower's, raised, with the tower's range bonus.
        JobTestWorld.StepUntil(sim, () => JobBoard.DutyOf(sim, archer) == SoldierDuty.Post && world.Jobs.Get(archer).Phase == JobPhase.Working, 3000);
        Building t = world.Buildings.Get(tower);
        (int x, int y) = TileOf(sim, archer);
        Assert.True(x >= t.X && x < t.X + 2 && y >= t.Y && y < t.Y + 2, $"The archer stands at {x},{y}, the tower at {t.X},{t.Y}.");
        int tile = (y * world.Size) + x;
        Assert.Equal(2, world.SiegeHooks.RaiseAt(tile));
        int bonus = Construction.LevelOf(sim.Content, t).Defense!.RangeBonus;
        Assert.True(bonus > 0);
        Assert.Equal(range + bonus, WeaponTiers.StatsOf(sim, archer, CombatantOf(sim, archer), 0).Range);

        // The alarm keeps it on the tower, holding (it does not chase down).
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step(3);
        Assert.Equal((CombatOrderKind.Hold, tile, CombatStance.Hold), (world.CombatOrders.Get(archer).Kind, world.CombatOrders.Get(archer).Tile, world.CombatOrders.Get(archer).Stance));
        Assert.Equal(tile, TileIndex(sim, archer));
        sim.Enqueue(new SetAlarmCommand(false));
        sim.Step(3);

        // "-" takes it down to the foot of the tower: an archer still, free for another tower.
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(tower, -1)).Result);
        Assert.Equal(0, world.SiegeHooks.RaiseAt(TileIndex(sim, archer)));
        Assert.True(Ring(TileOf(sim, archer).X, TileOf(sim, archer).Y, t, 2, 2));
        Assert.Equal(Id(sim, "archer"), world.Residents.Get(archer).Profession);
        Assert.Equal(range, WeaponTiers.StatsOf(sim, archer, CombatantOf(sim, archer), 0).Range);

        // Back up, then the tower is demolished: it stands on the ground where the tower was, a free archer.
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(tower, 1)).Result);
        JobTestWorld.StepUntil(sim, () => JobBoard.DutyOf(sim, archer) == SoldierDuty.Post && world.Jobs.Get(archer).Phase == JobPhase.Working, 3000);
        Assert.Equal(2, world.SiegeHooks.RaiseAt(TileIndex(sim, archer)));
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new DemolishBuildingCommand(tower)).Result);
        sim.Step(2);
        Assert.False(world.Buildings.Has(tower));
        Assert.Equal(0, world.SiegeHooks.RaiseAt(TileIndex(sim, archer)));
        Assert.Equal(SoldierDuty.Idle, JobBoard.DutyOf(sim, archer));
        Assert.Equal(range, WeaponTiers.StatsOf(sim, archer, CombatantOf(sim, archer), 0).Range);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void AnEmptyTownLuresStrongerRaidsThanAStrongGarrison()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 4);
        RaidGarrisonDef weight = sim.Content.Raids.GarrisonWeight;
        Assert.Equal(weight.EmptyPermille, RaidDecision.GarrisonPermille(sim));

        EntityId[] guards = [.. Enumerable.Range(0, 3).Select(_ => JobTestWorld.Spawn(sim, "guard"))];
        int skills = guards.Sum(g => sim.World!.Residents.Get(g).Skills.Get(_melee));
        int expected = Math.Clamp(weight.EmptyPermille - (3 * weight.SoldierPermille) - (skills * weight.SkillPermille), weight.MinPermille, weight.EmptyPermille);
        Assert.Equal(expected, RaidDecision.GarrisonPermille(sim));
        Assert.True(expected < weight.EmptyPermille);

        // Trained to the cap the garrison weighs more; never below the floor.
        foreach (EntityId g in guards)
        {
            SetMelee(sim.World!, g, sim.Content.Combat.TrainSkillCap);
        }

        Assert.True(RaidDecision.GarrisonPermille(sim) < expected);
        Assert.True(RaidDecision.GarrisonPermille(sim) >= weight.MinPermille);

        // The points of the same town late in the game (the cap no longer binds): the weaker the garrison, the stronger the raid.
        int empty = RaidDecision.RaidPoints(sim.Content, 4000, 7, 300, 1000, false, weight.EmptyPermille);
        int strong = RaidDecision.RaidPoints(sim.Content, 4000, 7, 300, 1000, false, RaidDecision.GarrisonPermille(sim));
        Assert.True(empty > strong, $"{empty} vs {strong}");
        Assert.Equal(RaidDecision.RaidPoints(sim.Content, 4000, 7, 300, 1000, false), RaidDecision.RaidPoints(sim.Content, 4000, 7, 300, 1000, false, 1000));
    }

    [Theory]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "NFR-07")]
    [InlineData("w", false)]
    [InlineData("e", true)]
    [InlineData("auto", false)]
    public void ATestRaidComesFromItsSideAtOnceAndStorms(string side, bool ram)
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        GameWorld world = sim.World!;
        Territory territory = Construction.GetTerritory(sim)!.Value;
        TestRaidDef test = sim.Content.Raids.TestRaidRules;
        sim.Enqueue(new DevTestRaidCommand(6, side, ram));
        sim.Step();

        PartyRecord party = RaidTestWorld.Party(sim);
        Assert.Equal(PartyState.Engaged, party.State);
        List<EntityId> members = RaidTestWorld.Members(sim, party);
        Assert.Equal(6 + (ram ? 1 : 0), members.Count);
        int archers = 6 * test.ArcherPermille / 1000;
        Assert.Equal(archers, members.Count(m => CombatantOf(sim, m).Unit == Id(sim, test.Archer)));
        Assert.Equal(ram ? 1 : 0, members.Count(m => CombatantOf(sim, m).Unit == Id(sim, test.Ram)));
        Assert.True(world.Combat.Alarm.On);
        Assert.Contains(world.FactionEvents, e => e.Kind == FactionEventKind.RaidWarning && e.Shift == party.Id);

        // From the side asked for (auto: towards the orc camp in the far corner).
        int ex = party.EntryTile % world.Size;
        int ey = party.EntryTile / world.Size;
        int camp = world.Factions.Settlements[0].X;
        int dx = side switch { "w" => -1, "e" => 1, _ => Math.Sign(camp - territory.CenterX) };
        Assert.True((ex - territory.CenterX) * dx > 0, $"Entry {ex},{ey} for side {side}, center {territory.CenterX},{territory.CenterY}.");

        // They storm: every one gets its objective and they come nearer to the center.
        long before = members.Sum(m => Distance(sim, m, territory));
        sim.Step(200);
        List<EntityId> alive = RaidTestWorld.Members(sim, party);
        Assert.All(alive, m => Assert.True(world.CombatOrders.Has(m) || CombatantOf(sim, m).Target != EntityId.None));
        Assert.True(alive.Sum(m => Distance(sim, m, territory)) < before);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    public void ABadTestRaidIsRefused()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        sim.Enqueue(new DevTestRaidCommand(0, "w", false));
        sim.Enqueue(new DevTestRaidCommand(6, "up", false));
        sim.Step();
        Assert.Empty(sim.World!.Factions.Parties);
        Assert.Equal(2, sim.World.CombatEvents.Count(e => e.Kind == CombatEventKind.CommandRejected && e.Name == DevTestRaidCommand.KindName));
    }

    // A village with food for days and a finished barracks.
    private static (Simulation Sim, EntityId Barracks) Barracks()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        Residents.ResidentTestWorld.StoreFood(sim, storage, 400);
        Village(sim);
        return (sim, Buildings.BuildingTestWorld.Build(sim, "barracks"));
    }

    private static void SetMelee(GameWorld world, EntityId resident, int level)
    {
        ref Resident r = ref world.Residents.Get(resident);
        r = r with { Skills = r.Skills.With(_melee, level) };
    }

    private static int TileIndex(Simulation sim, EntityId entity)
    {
        (int x, int y) = TileOf(sim, entity);
        return (y * sim.World!.Size) + x;
    }

    // True when (x, y) is on the ring of tiles around the footprint of `building` (width × height).
    private static bool Ring(int x, int y, Building building, int width, int height) =>
        x >= building.X - 1 && x <= building.X + width && y >= building.Y - 1 && y <= building.Y + height
        && (x == building.X - 1 || x == building.X + width || y == building.Y - 1 || y == building.Y + height);

    private static long Distance(Simulation sim, EntityId entity, Territory territory)
    {
        (int x, int y) = TileOf(sim, entity);
        return Math.Max(Math.Abs(x - territory.CenterX), Math.Abs(y - territory.CenterY));
    }
}
