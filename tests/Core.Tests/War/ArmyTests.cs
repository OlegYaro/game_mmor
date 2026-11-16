using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Save;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.War.CombatTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The army, wave 2 (owner's decisions of 24.10.2026): recruiting by choice as a swordsman (a sword) or an archer (a bow),
/// soldiers never disbanded, the archer of the barracks drills there and "+" on a tower takes it up, soldiers patrol the
/// wall tops, a post of the player outlasts the alarm, the station order fills a tower and then its walls, the squads are
/// kept in the save.
/// </summary>
public sealed class ArmyTests
{
    private static readonly int _melee = SkillNames.All.ToList().IndexOf("melee");

    private static string Sword => SimTestData.Real.Combat.SoldierRules.WeaponFor("guard")!;

    private static string Bow => SimTestData.Real.Combat.SoldierRules.WeaponFor("archer")!;

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-WAR-01")]
    public void TheChosenResidentIsRecruitedAsASwordsmanOrAnArcherForItsWeapon()
    {
        (Simulation sim, EntityId barracks) = Barracks();
        GameWorld world = sim.World!;
        EntityId farmer = JobTestWorld.Spawn(sim, "farmer");
        EntityId lumberjack = JobTestWorld.Spawn(sim, "lumberjack");
        Arm(sim, 1);
        ArmBows(sim, 1);

        // The picker offers both roles of the barracks and both residents.
        Assert.Equal(["guard", "archer"], JobBoard.RolesOf(sim, barracks).Select(r => r.Profession));
        IReadOnlyList<RecruitCandidate> candidates = JobBoard.RecruitCandidates(sim, barracks);
        Assert.Contains(candidates, c => c.Resident == farmer && !c.IsSoldier);
        Assert.Contains(candidates, c => c.Resident == lumberjack && !c.IsSoldier);
        Assert.Equal(BuildResult.Ok, JobBoard.RecruitCheck(sim, barracks, farmer, "guard"));

        // The farmer becomes a swordsman for the sword, the lumberjack an archer for the bow.
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, farmer, "guard")).Result);
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, lumberjack, "archer")).Result);
        Assert.Equal([farmer, lumberjack], WorkCrews.Of(world, barracks));
        Assert.Equal((Id(sim, "guard"), Id(sim, "farmer")), (world.Residents.Get(farmer).Profession, world.Residents.Get(farmer).FormerProfession));
        Assert.Equal((Id(sim, "archer"), Id(sim, "lumberjack")), (world.Residents.Get(lumberjack).Profession, world.Residents.Get(lumberjack).FormerProfession));
        Assert.Equal((0, 0), (JobTestWorld.StoredEverywhere(sim, Sword), JobTestWorld.StoredEverywhere(sim, Bow)));
        Assert.Equal(Id(sim, "unit_archer"), CombatantOf(sim, lumberjack).Unit);

        // A soldier of a garrison is no candidate and cannot be recruited again.
        Assert.DoesNotContain(JobBoard.RecruitCandidates(sim, barracks), c => c.Resident == farmer || c.Resident == lumberjack);
        Assert.Equal(BuildResult.NotRecruitable, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, farmer, "guard")).Result);
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-WAR-01")]
    public void WithoutASwordOrABowTheRecruitIsRefusedAndOthersCannotBeRecruited()
    {
        (Simulation sim, EntityId barracks) = Barracks();
        GameWorld world = sim.World!;
        EntityId farmer = JobTestWorld.Spawn(sim, "farmer");

        // No weapon: the check and the order say which one is missing.
        Assert.Equal(BuildResult.NoWeapon, JobBoard.RecruitCheck(sim, barracks, EntityId.None, "guard"));
        Assert.Equal(BuildResult.NoBow, JobBoard.RecruitCheck(sim, barracks, EntityId.None, "archer"));
        Assert.Equal(BuildResult.NoWeapon, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, farmer, "guard")).Result);
        Assert.Equal(BuildResult.NoBow, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, farmer, "archer")).Result);
        Assert.Equal(Id(sim, "farmer"), world.Residents.Get(farmer).Profession);
        Assert.Equal(("no_weapon", "no_bow"), (Construction.NameOf(BuildResult.NoWeapon), Construction.NameOf(BuildResult.NoBow)));

        // A free guard joins as a guard without a sword, never as an archer; a specialist never; no role "farmer"; a tower
        // takes no guard.
        Arm(sim, 1);
        EntityId guard = JobTestWorld.Spawn(sim, "guard");
        EntityId smith = JobTestWorld.Spawn(sim, "blacksmith");
        Assert.Contains(JobBoard.RecruitCandidates(sim, barracks), c => c.Resident == guard && c.IsSoldier);
        Assert.DoesNotContain(JobBoard.RecruitCandidates(sim, barracks), c => c.Resident == smith);
        Assert.Equal(BuildResult.NotRecruitable, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, guard, "archer")).Result);
        Assert.Equal(BuildResult.NotRecruitable, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, smith, "guard")).Result);
        Assert.Equal(BuildResult.NotAWorkplace, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, farmer, "farmer")).Result);
        EntityId tower = Buildings.BuildingTestWorld.Build(sim, "tower", minDistance: 4);
        Assert.Equal(["archer"], JobBoard.RolesOf(sim, tower).Select(r => r.Profession));
        Assert.Equal(BuildResult.NotAWorkplace, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(tower, farmer, "guard")).Result);
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, guard, "guard")).Result);
        Assert.Equal(1, JobTestWorld.StoredEverywhere(sim, Sword));
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-WAR-05")]
    public void NoSoldierIsEverDisbandedAndItTakesNoOtherWork()
    {
        (Simulation sim, EntityId barracks) = Barracks();
        GameWorld world = sim.World!;
        Arm(sim, 2);
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1)).Result);
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1)).Result);
        EntityId[] crew = [.. WorkCrews.Of(world, barracks)];

        // "-", a lower target and another profession are refused, in peace and in the alarm.
        foreach (bool alarm in new[] { false, true })
        {
            if (alarm)
            {
                sim.Enqueue(new SetAlarmCommand(true));
                sim.Step();
            }

            Assert.Equal(BuildResult.NoDisband, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, -1)).Result);
            Assert.Equal(BuildResult.NoDisband, Buildings.BuildingTestWorld.Order(sim, new SetGarrisonCommand(barracks, 1, false)).Result);
            sim.Enqueue(new SetProfessionCommand(crew[0], "farmer"));
            sim.Step();
            Assert.Equal(crew, WorkCrews.Of(world, barracks));
            Assert.All(crew, s => Assert.Equal(Id(sim, "guard"), world.Residents.Get(s).Profession));
        }

        sim.Enqueue(new SetAlarmCommand(false));
        sim.Step();

        // A higher target is fine; the soldiers only ever train (no other job in a long run, the owner's "they work").
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new SetGarrisonCommand(barracks, 4, false)).Result);
        for (int i = 0; i < 4000; i++)
        {
            sim.Step();
            Assert.All(crew, s => Assert.Contains(world.Jobs.Get(s).Kind, new[] { JobKind.None, JobKind.Train }));
        }
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-WAR-12")]
    public void AnArcherOfTheBarracksDrillsThereAndPlusOnATowerTakesItUp()
    {
        (Simulation sim, EntityId barracks) = Barracks();
        GameWorld world = sim.World!;
        EntityId farmer = JobTestWorld.Spawn(sim, "farmer");
        ArmBows(sim, 1);
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, farmer, "archer")).Result);

        // It drills next to the barracks (a tile of the ring around it), at the drill's pace.
        JobTestWorld.StepUntil(sim, () => JobBoard.DutyOf(sim, farmer) == SoldierDuty.Drill && world.Jobs.Get(farmer).Phase == JobPhase.Working, 3000);
        Building b = world.Buildings.Get(barracks);
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        (int x, int y) = TileOf(sim, farmer);
        Assert.True(Ring(x, y, b, width, height), $"The archer drills at {x},{y}, the barracks at {b.X},{b.Y}.");
        int cycles = world.Residents.Get(farmer).TrainCycles;
        JobTestWorld.StepUntil(sim, () => world.Residents.Get(farmer).TrainCycles != cycles, 2 * sim.Content.Combat.TrainCycleTicks);

        // "+" on a tower takes it out of the barracks; the next "+" finds no archer.
        EntityId tower = Buildings.BuildingTestWorld.Build(sim, "tower", minDistance: 4);
        Assert.Equal(BuildResult.Ok, JobBoard.RecruitCheck(sim, tower));
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(tower, 1)).Result);
        Assert.Equal([farmer], WorkCrews.Of(world, tower));
        Assert.Empty(WorkCrews.Of(world, barracks));
        Assert.Equal(BuildResult.NoArcher, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(tower, 1)).Result);
        JobTestWorld.StepUntil(sim, () => JobBoard.DutyOf(sim, farmer) == SoldierDuty.Post && world.Jobs.Get(farmer).Phase == JobPhase.Working, 3000);
        Assert.Equal(2, world.SiegeHooks.RaiseAt(TileIndex(sim, farmer)));
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-WAR-06")]
    public void WithWallsThePatrolWalksTheWallTops()
    {
        (Simulation sim, EntityId barracks) = Barracks();
        GameWorld world = sim.World!;
        (int x0, int y0) = SiegeTestWorld.FlatArea(sim, 11, 11);
        SiegeTestWorld.Ring(sim, x0 + 1, y0 + 1, 9);
        EntityId guard = JobTestWorld.Spawn(sim, "guard");
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1)).Result);
        Position p = sim.Positions.Get(guard);
        int component = world.Pathfinder.Connectivity.GetComponent(world.Pathfinder.Grid.Index(p.TileX, p.TileY));

        // Every waypoint is a wall top (up the stairs), no more than the border points.
        IReadOnlyList<int> route = JobRules.PatrolRoute(sim, world, component);
        Assert.NotEmpty(route);
        Assert.True(route.Count <= sim.Content.Combat.SoldierRules.PatrolBorderPoints, $"{route.Count} waypoints");
        Assert.All(route, w => Assert.Equal(2, world.SiegeHooks.RaiseAt(w)));
        Assert.Equal(route.Count, route.Distinct().Count());

        // The guard stands on a wall top at a stop of its patrol.
        bool onWall = false;
        int turn = (sim.Content.Combat.SoldierRules.DrillCycles + sim.Content.Combat.SoldierRules.PatrolCycles) * sim.Content.Combat.TrainCycleTicks;
        for (int i = 0; i < 2 * turn && !onWall; i++)
        {
            sim.Step();
            ResidentJob job = world.Jobs.Get(guard);
            onWall = job is { Kind: JobKind.Train, Phase: JobPhase.Working, TargetTile: >= 0 } && world.SiegeHooks.RaiseAt(TileIndex(sim, guard)) == 2;
        }

        Assert.True(onWall, "The guard never stood on a wall top on its patrol.");
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "FR-WAR-14")]
    public void APostOfThePlayerOutlastsTheAlarmAndTrainsAtThePostsPace()
    {
        (Simulation sim, EntityId barracks) = Barracks();
        GameWorld world = sim.World!;
        EntityId guard = JobTestWorld.Spawn(sim, "guard");
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1)).Result);
        JobTestWorld.StepUntil(sim, () => world.Jobs.Get(guard).Kind == JobKind.Train, 600);

        // Sent to a tile: it walks there and holds it as a post (melee on the ground: the stance «defend»).
        (int mx, int my) = MeetingTile(sim);
        (int px, int py) = PassableAt(sim, mx, my, 5);
        sim.Enqueue(new CommandMoveCommand(new UnitSelection([guard]), px, py));
        JobTestWorld.StepUntil(sim, () => world.CombatOrders.TryGet(guard, out CombatOrder o) && o.Kind == CombatOrderKind.Hold, 600);
        CombatOrder post = world.CombatOrders.Get(guard);
        Assert.True(post.ByPlayer);
        Assert.Equal(CombatStance.Defend, post.Stance);
        int tile = post.Tile;
        Assert.Equal(SoldierDuty.Post, JobBoard.DutyOf(sim, guard));

        // The alarm comes and goes: the post stays, nobody drills there.
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step(5);
        sim.Enqueue(new SetAlarmCommand(false));
        sim.Step(5);
        Assert.Equal(tile, world.CombatOrders.Get(guard).Tile);
        Assert.Equal(tile, TileIndex(sim, guard));

        // 11 training cycles at the post: one level at the post's pace (10), where the drill's (5) would give two.
        ref Resident r = ref world.Residents.Get(guard);
        r = r with { Skills = r.Skills.With(_melee, 0), TrainCycles = 0 };
        Assert.Equal(10, sim.Content.Combat.PostCyclesPerLevel);
        for (int i = 0; i < 11 * sim.Content.Combat.TrainCycleTicks; i++)
        {
            sim.Step();
            Assert.Equal(JobKind.None, world.Jobs.Get(guard).Kind);
        }

        Assert.Equal(1, world.Residents.Get(guard).Skills.Get(_melee));
        Assert.Equal(tile, TileIndex(sim, guard));

        // Released (R, or the right button on the barracks), it drills again.
        sim.Enqueue(new CommandReleaseCommand(new UnitSelection([guard])));
        sim.Step();
        Assert.False(world.CombatOrders.Has(guard));
        JobTestWorld.StepUntil(sim, () => world.Jobs.Get(guard).Kind == JobKind.Train, 600);
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void AFighterOnTheMoveFightsBackAndWalksOn()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        GameWorld world = sim.World!;
        (int mx, int my) = MeetingTile(sim);
        EntityId guard = Soldier(sim, "guard", mx, my);
        (int gx, int gy) = PassableAt(sim, mx, my, 12);
        sim.Enqueue(new CommandMoveCommand(new UnitSelection([guard]), gx, gy));
        sim.Step();
        (int ox, int oy) = PassableAt(sim, mx, my, 1);
        EntityId orc = Spawn(sim, "orc_warrior", Orc, ox, oy);
        int orcHp = CombatantOf(sim, orc).Hp;

        // It strikes back the orc that attacks it (before 25.10.2026 a fighter on the move was passive).
        StepUntil(sim, () => !sim.Entities.IsAlive(orc) || CombatantOf(sim, orc).Hp < orcHp, 300);
        Assert.True(!sim.Entities.IsAlive(orc) || CombatantOf(sim, orc).Hp < orcHp);
        Assert.True(world.CombatOrders.Has(guard));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "FR-WAR-12")]
    public void TheStationOrderFillsTheTowerThenItsWallsAndThePostsStay()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 8, 6);
        EntityId tower = SiegeTestWorld.Fort(sim, "tower", x + 1, y + 1);
        SiegeTestWorld.WallLine(sim, x + 3, x + 6, y + 1);
        EntityId[] archers = [.. Enumerable.Range(0, 6).Select(i => Soldier(sim, "archer", x + 1 + i, y + 4))];
        int size = world.Size;

        // The plan: the tower's four tiles, then the wall next to it, nearest first; nobody is left out.
        Assert.True(CommandOrders.PlanStation(sim, new UnitSelection(archers), tower, out List<(EntityId Unit, int Tile)> places, out List<EntityId> rest));
        Assert.Empty(rest);
        int[] towerTiles = [.. Enumerable.Range(0, 4).Select(k => ((y + 1 + (k / 2)) * size) + x + 1 + (k % 2))];
        Assert.Equal(towerTiles.Order(), places.Take(4).Select(p => p.Tile).Order());
        Assert.Equal([((y + 1) * size) + x + 3, ((y + 1) * size) + x + 4], places.Skip(4).Select(p => p.Tile));

        // No stairs: they walk to the foot and are put up there, each on its own tile, with the tower's range bonus.
        sim.Enqueue(new CommandStationCommand(new UnitSelection(archers), tower));
        StepUntil(sim, () => archers.All(a => world.CombatOrders.TryGet(a, out CombatOrder o) && o.Kind == CombatOrderKind.Hold), 600);
        Assert.Equal(places.Select(p => p.Tile), archers.Select(a => TileIndex(sim, a)));
        Assert.All(archers, a => Assert.Equal(2, world.SiegeHooks.RaiseAt(TileIndex(sim, a))));
        int range = sim.Content.Get<UnitDef>(Id(sim, "unit_archer")).Range;
        int bonus = Construction.LevelOf(sim.Content, world.Buildings.Get(tower)).Defense!.RangeBonus;
        Assert.Equal(range + bonus, WeaponTiers.StatsOf(sim, archers[0], CombatantOf(sim, archers[0]), 0).Range);

        // The alarm's end leaves them; a second station order finds the tower taken.
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step(3);
        sim.Enqueue(new SetAlarmCommand(false));
        sim.Step(3);
        Assert.Equal(places.Select(p => p.Tile), archers.Select(a => TileIndex(sim, a)));
        EntityId late = Soldier(sim, "guard", x, y + 5);
        Assert.True(CommandOrders.PlanStation(sim, new UnitSelection([late]), tower, out List<(EntityId Unit, int Tile)> more, out _));
        Assert.DoesNotContain(more, p => places.Any(q => q.Tile == p.Tile));

        // Released, an archer comes down to the foot of the wall.
        sim.Enqueue(new CommandReleaseCommand(new UnitSelection([archers[5]])));
        sim.Step();
        Assert.Equal(0, world.SiegeHooks.RaiseAt(TileIndex(sim, archers[5])));

        // Not a tower or a wall: turned down.
        sim.Enqueue(new CommandStationCommand(new UnitSelection(archers), world.HeroEntity));
        sim.Step();
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Name == CommandStationCommand.KindName
            && e.Reason == CommandOrders.NotAStation);
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "FR-SAVE-02")]
    public void SquadsAreKeptInTheStateAndTheSave()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        GameWorld world = sim.World!;
        (int mx, int my) = MeetingTile(sim);
        EntityId a = Soldier(sim, "guard", mx, my);
        EntityId b = Soldier(sim, "guard", mx + 1, my);
        EntityId c = Soldier(sim, "archer", mx, my + 1);
        Core.Determinism.SubsystemHashes before = sim.ComputeHashes();

        sim.Enqueue(new SetSquadCommand(1, new UnitSelection([a, b])));
        sim.Enqueue(new SetSquadCommand(2, new UnitSelection([b, c])));
        sim.Step();
        Assert.Equal([(1, "a"), (2, "b c")], Squads.Of(sim).Select(s => (s.Number, string.Join(' ', s.Members.Select(m => m == a ? "a" : m == b ? "b" : "c")))));
        Assert.Equal((1, 2, 0), (Squads.NumberOf(sim, a), Squads.NumberOf(sim, c), Squads.NumberOf(sim, world.HeroEntity)));
        Assert.NotEqual(before.Entries, sim.ComputeHashes().Entries);

        // A bad number is turned down; the save keeps the squads and goes on alike.
        sim.Enqueue(new SetSquadCommand(10, new UnitSelection([a])));
        sim.Step();
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Reason == Squads.BadNumber);
        Simulation twin = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Simulation!;
        Assert.Equal(Squads.Of(sim), Squads.Of(twin));
        sim.Step(50);
        twin.Step(50);
        Assert.Equal(sim.ComputeHashes().Entries, twin.ComputeHashes().Entries);

        // A fighter that dies leaves its squad; clearing and an empty selection forget squads.
        CombatRules.Damage(sim, c, 10_000, EntityId.None);
        sim.Step(2);
        Assert.Equal([b], Squads.Members(sim, 2));
        sim.Enqueue(new ClearSquadCommand(1));
        sim.Step();
        Assert.Equal([2], Squads.Of(sim).Select(s => s.Number));
        sim.Enqueue(new SetSquadCommand(2, new UnitSelection([])));
        sim.Step();
        Assert.Empty(Squads.Of(sim));
    }

    // A village with food for days and a finished barracks.
    private static (Simulation Sim, EntityId Barracks) Barracks()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        Residents.ResidentTestWorld.StoreFood(sim, storage, 400);
        Village(sim);
        return (sim, Buildings.BuildingTestWorld.Build(sim, "barracks"));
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
}
