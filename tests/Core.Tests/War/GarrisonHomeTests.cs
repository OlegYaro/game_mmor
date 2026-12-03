using Core.Buildings;
using Core.Entities;
using Core.Jobs;
using Core.Sim;
using Core.Tests.Jobs;
using static Core.Tests.War.CombatTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The barracks keeps a place for its soldiers (owner's decision of 27.10.2026, ADR 0014 «Казарма держит место»): a
/// soldier put on a tower or at an outpost keeps its place in the barracks, so no more soldiers are recruited than the
/// barracks hold places; "−" on a post sends the soldier home; a demolished post sends them home; a demolished barracks
/// leaves them free soldiers, which a barracks takes in again without a weapon.
/// </summary>
public sealed class GarrisonHomeTests
{
    // A settlement with a storage, a barracks (6 places) and a tower put straight into the world.
    private static (Simulation Sim, EntityId Barracks, EntityId Tower) Fortified()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        Residents.ResidentTestWorld.StoreFood(sim, storage, 400);
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 8, 4);
        EntityId barracks = SiegeTestWorld.Fort(sim, "barracks", x + 1, y + 1);
        EntityId tower = SiegeTestWorld.Fort(sim, "tower", x + 5, y + 1);
        return (sim, barracks, tower);
    }

    private static EntityId Recruit(Simulation sim, EntityId barracks, string role)
    {
        EntityId resident = JobTestWorld.SpawnIdle(sim, "farmer");
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, resident, role)).Result);
        return resident;
    }

    // BUG-2 (wave 2): while the alarm is on nobody is recruited into the barracks — not by "+" nor by the automatic recruiting;
    // a recruit would walk out of the shelter into the fight. After the alarm, the same order is taken.
    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-WAR-03")]
    public void NobodyIsRecruitedIntoTheBarracksWhileTheAlarmIsOn()
    {
        (Simulation sim, EntityId barracks, _) = Fortified();
        Arm(sim, 1);
        EntityId resident = JobTestWorld.SpawnIdle(sim, "farmer");
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step();
        Assert.True(sim.World!.Combat.Alarm.On);

        Assert.Equal(BuildResult.RecruitInAlarm, JobBoard.RecruitCheck(sim, barracks, resident, "guard"));
        Assert.Equal(BuildResult.RecruitInAlarm, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, resident, "guard")).Result);
        sim.Step(50);
        Assert.Equal(0, JobBoard.GarrisonCount(sim, barracks));

        sim.Enqueue(new SetAlarmCommand(false));
        sim.Step();
        Assert.False(sim.World.Combat.Alarm.On);
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, resident, "guard")).Result);
        Assert.Equal(1, JobBoard.GarrisonCount(sim, barracks));
    }

    // A resident hired straight onto a tower keeps his place in the nearest barracks with room that takes his profession: the
    // nearer one while it has a free place, the farther one once the nearer is full.
    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-WAR-12")]
    public void AResidentHiredOntoATowerKeepsHisPlaceInTheNearestBarracksWithRoom()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        Residents.ResidentTestWorld.StoreFood(sim, storage, 400);
        GameWorld world = sim.World!;
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 12, 4);
        EntityId far = SiegeTestWorld.Fort(sim, "barracks", x + 1, y + 1);
        EntityId tower = SiegeTestWorld.Fort(sim, "tower", x + 5, y + 1);
        EntityId near = SiegeTestWorld.Fort(sim, "barracks", x + 8, y + 1);
        ArmBows(sim, 2);
        EntityId farmer = JobTestWorld.SpawnIdle(sim, "farmer");

        Assert.Equal(BuildResult.Ok, JobBoard.RecruitCheck(sim, tower, farmer, "archer"));
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(tower, farmer, "archer")).Result);
        Assert.Equal(near, world.Residents.Get(farmer).HomeBarracks);
        Assert.Equal((0, 1), (JobBoard.GarrisonCount(sim, far), JobBoard.GarrisonCount(sim, near)));

        // The nearer barracks full: the next one hired onto the tower keeps his place in the farther one.
        Arm(sim, 5);
        for (int i = 0; i < 5; i++)
        {
            Recruit(sim, near, "guard");
        }

        EntityId second = JobTestWorld.SpawnIdle(sim, "farmer");
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(tower, second, "archer")).Result);
        Assert.Equal(far, world.Residents.Get(second).HomeBarracks);
        Assert.Equal((1, 6), (JobBoard.GarrisonCount(sim, far), JobBoard.GarrisonCount(sim, near)));
    }

    // Critic, stream 7-F: the squad window recruits into a barracks, never into a tower, whatever the order of the buildings, and
    // keeps the first barracks when it is full.
    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-WAR-12")]
    public void TheSquadWindowRecruitsIntoABarracksNeverATowerEvenFirstInOrder()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        Residents.ResidentTestWorld.StoreFood(sim, storage, 400);
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 9, 4);
        EntityId tower = SiegeTestWorld.Fort(sim, "tower", x + 1, y + 1);
        EntityId barracks = SiegeTestWorld.Fort(sim, "barracks", x + 5, y + 1);

        Assert.True(JobBoard.IsRecruitBarracks(sim, barracks));
        Assert.False(JobBoard.IsRecruitBarracks(sim, tower));
        Assert.Equal(barracks, SquadRecruit.RecruitBarracks(sim));

        // The barracks full: still the barracks (the tower is a post, nobody is recruited into it from the squad window).
        Arm(sim, 6);
        for (int i = 0; i < 6; i++)
        {
            Recruit(sim, barracks, "guard");
        }

        Assert.Equal(0, SquadRecruit.FreePlaces(sim, barracks));
        Assert.Equal(barracks, SquadRecruit.RecruitBarracks(sim));
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    public void NoRecruitBarracksWithOnlyATower()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 6, 4);
        SiegeTestWorld.Fort(sim, "tower", x + 1, y + 1);
        Assert.Equal(EntityId.None, SquadRecruit.RecruitBarracks(sim));
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    public void ARecruitWithoutAResidentIsRefusedNotThrown()
    {
        // Correctness audit C-10: an empty resident id (a replay, a saved queue) reached Residents.Get(None) and threw.
        (Simulation sim, EntityId barracks, _) = Fortified();
        Arm(sim, 1);
        JobTestWorld.SpawnIdle(sim, "farmer");
        Assert.Equal(BuildResult.NotRecruitable, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, EntityId.None, "guard")).Result);
        Assert.Equal(0, JobBoard.GarrisonCount(sim, barracks));
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-WAR-12")]
    public void ASoldierOnATowerKeepsItsPlaceInTheBarracksAndComesBackWithMinus()
    {
        (Simulation sim, EntityId barracks, EntityId tower) = Fortified();
        GameWorld world = sim.World!;
        Arm(sim, 6);
        ArmBows(sim, 2);
        EntityId[] guards = [.. Enumerable.Range(0, 5).Select(_ => Recruit(sim, barracks, "guard"))];
        EntityId archer = Recruit(sim, barracks, "archer");
        Assert.All(guards.Append(archer), s => Assert.Equal(barracks, world.Residents.Get(s).HomeBarracks));
        Assert.Equal((6, 6), (JobBoard.GarrisonCount(sim, barracks), WorkCrews.Of(world, barracks).Count));

        // Full: a seventh is refused, by choice and by "+".
        EntityId spare = JobTestWorld.SpawnIdle(sim, "farmer");
        Assert.Equal(BuildResult.SlotsFull, JobBoard.RecruitCheck(sim, barracks, spare, "guard"));
        Assert.Equal(BuildResult.SlotsFull, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, spare, "guard")).Result);
        Assert.Equal(BuildResult.SlotsFull, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1)).Result);

        // The tower's picker offers the barracks' archer first; wave 4 (SIM-009): then a resident, hired through a barracks with a
        // free place — the full barracks has none. Up there the archer keeps its place: still full.
        Assert.True(JobBoard.IsPostGarrison(sim, tower));
        Assert.False(JobBoard.IsPostGarrison(sim, barracks));
        RecruitCandidate candidate = JobBoard.RecruitCandidates(sim, tower)[0];
        Assert.Equal((archer, true, barracks), (candidate.Resident, candidate.IsSoldier, candidate.Workplace));
        Assert.All(JobBoard.RecruitCandidates(sim, tower).Skip(1), c => Assert.False(c.IsSoldier));
        Assert.Equal(BuildResult.NoBarracksPlace, JobBoard.RecruitCheck(sim, tower, spare, "archer"));
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(tower, archer, "archer")).Result);
        Assert.Equal([archer], WorkCrews.Of(world, tower));
        Assert.Equal(guards, WorkCrews.Of(world, barracks));
        Assert.Equal(barracks, world.Residents.Get(archer).HomeBarracks);
        Assert.Equal((6, 5), (JobBoard.GarrisonCount(sim, barracks), WorkCrews.Of(world, barracks).Count));
        Assert.Equal([archer], JobBoard.SoldiersAway(sim, barracks));
        Assert.Equal(BuildResult.SlotsFull, JobBoard.RecruitCheck(sim, barracks, spare, "guard"));
        Assert.Equal(BuildResult.NoDisband, Buildings.BuildingTestWorld.Order(sim, new SetGarrisonCommand(barracks, 5, false)).Result); // below the roster
        Assert.DoesNotContain(JobBoard.RecruitCandidates(sim, barracks), c => c.IsSoldier);
        JobTestWorld.StepUntil(sim, () => JobBoard.DutyOf(sim, archer) == SoldierDuty.Post, 3000);

        // "−" on the tower sends it home: it comes down, joins the barracks' crew and drills there; the roster is the same.
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(tower, -1)).Result);
        Assert.Empty(WorkCrews.Of(world, tower));
        Assert.Equal(guards.Append(archer), WorkCrews.Of(world, barracks));
        Assert.Equal(0, world.SiegeHooks.RaiseAt(TileIndexOf(sim, archer)));
        Assert.Equal((6, 6), (JobBoard.GarrisonCount(sim, barracks), WorkCrews.Of(world, barracks).Count));
        JobTestWorld.StepUntil(sim, () => JobBoard.DutyOf(sim, archer) is SoldierDuty.Drill or SoldierDuty.Patrol, 3000);
        Assert.Equal(barracks, JobTestWorld.JobOf(sim, archer).Building);

        // A demolished tower sends its soldier home the same way.
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(tower, 1)).Result);
        Assert.Equal([archer], WorkCrews.Of(world, tower));
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new DemolishBuildingCommand(tower)).Result);
        sim.Step();
        Assert.Equal(guards.Append(archer), WorkCrews.Of(world, barracks));
        Assert.Equal(barracks, world.Residents.Get(archer).HomeBarracks);
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    public void ADemolishedBarracksLeavesItsSoldiersFreeAndAnotherBarracksTakesThemInWithoutAWeapon()
    {
        (Simulation sim, EntityId barracks, EntityId tower) = Fortified();
        GameWorld world = sim.World!;
        Arm(sim, 1);
        ArmBows(sim, 1);
        EntityId guard = Recruit(sim, barracks, "guard");
        EntityId archer = Recruit(sim, barracks, "archer");
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(tower, 1)).Result);
        Assert.Equal([archer], WorkCrews.Of(world, tower));

        // The barracks goes: the guard is a free soldier (no home, no garrison, waits at the center, still a guard); the
        // archer stays on its tower without a home.
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new DemolishBuildingCommand(barracks)).Result);
        sim.Step();
        Assert.False(world.Buildings.Has(barracks));
        Assert.Equal((EntityId.None, EntityId.None), (world.Residents.Get(guard).HomeBarracks, world.Residents.Get(archer).HomeBarracks));
        Assert.Equal(EntityId.None, WorkCrews.WorkplaceOf(world, guard));
        Assert.Equal([archer], WorkCrews.Of(world, tower));
        Assert.Equal("guard", sim.Content.Get(world.Residents.Get(guard).Profession).Id);
        sim.Step(200);
        Assert.Equal(SoldierDuty.Idle, JobBoard.DutyOf(sim, guard));
        Assert.Equal(JobKind.None, JobTestWorld.JobOf(sim, guard).Kind);

        // A new barracks lists the free guard first (armed already) and takes it in without a sword; the roster counts it.
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 5, 4);
        EntityId other = SiegeTestWorld.Fort(sim, "barracks", x + 1, y + 1);
        Assert.Equal(0, Buildings.BuildingTestWorld.Count(sim, sim.Content.Combat.SoldierRules.WeaponFor("guard")!));
        RecruitCandidate first = JobBoard.RecruitCandidates(sim, other)[0];
        Assert.Equal((guard, true), (first.Resident, first.IsSoldier));
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(other, guard, "guard")).Result);
        Assert.Equal([guard], WorkCrews.Of(world, other));
        Assert.Equal((other, 1), (world.Residents.Get(guard).HomeBarracks, JobBoard.GarrisonCount(sim, other)));

        // "+" on the tower (one more place) takes nobody out of the new barracks but a free archer: the free archer on the
        // tower is not in a barracks, so a second "+" finds no archer.
        Assert.Equal(BuildResult.NoArcher, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(tower, 1)).Result);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-NPC-09")]
    public void TheHomesAreKeptInTheSaveAndInTheHash()
    {
        (Simulation sim, EntityId barracks, EntityId tower) = Fortified();
        GameWorld world = sim.World!;
        Arm(sim, 1);
        ArmBows(sim, 1);
        EntityId guard = Recruit(sim, barracks, "guard");
        EntityId archer = Recruit(sim, barracks, "archer");
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(tower, 1)).Result);
        sim.Step(50);

        byte[] bytes = Core.Save.SaveGame.ToBytes(sim);
        Core.Save.SaveLoadResult loaded = Core.Save.SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation twin = loaded.Simulation!;
        Assert.Equal(bytes, Core.Save.SaveGame.ToBytes(twin));
        Assert.Equal((barracks, barracks), (twin.World!.Residents.Get(guard).HomeBarracks, twin.World.Residents.Get(archer).HomeBarracks));
        Assert.Equal([archer], WorkCrews.Of(twin.World, tower));
        Assert.Equal(sim.ComputeHashes().Entries, twin.ComputeHashes().Entries);

        // The home is part of the state: the same game without it hashes differently.
        ref Core.Residents.Resident r = ref world.Residents.Get(archer);
        r = r with { HomeBarracks = EntityId.None };
        Assert.NotEqual(sim.ComputeHashes().Entries, twin.ComputeHashes().Entries);
    }

    private static int TileIndexOf(Simulation sim, EntityId entity)
    {
        (int x, int y) = TileOf(sim, entity);
        return (y * sim.World!.Size) + x;
    }
}
