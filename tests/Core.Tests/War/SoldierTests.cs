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
/// Soldiers (24.10.2026, owner's notes after play): guards and archers take no ordinary work, they train at their garrison
/// building and their skill grows; a garrison recruits by itself up to its target; taking a soldier off gives it its former
/// profession back.
/// </summary>
public sealed class SoldierTests
{
    private static CombatBalanceDef Balance => SimTestData.Real.Combat;

    private static readonly int _melee = SkillIndex("melee");
    private static readonly int _shooting = SkillIndex("shooting");

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-NPC-06")]
    public void ASoldierTakesNoOrdinaryWorkAndTrainsNextToItsBarracks()
    {
        (Simulation sim, EntityId barracks) = Barracks();
        GameWorld world = sim.World!;

        // Without a garrison a guard has nothing to do: trees and storage are there, but it takes no work.
        EntityId guard = JobTestWorld.Spawn(sim, "guard");
        Resident fresh = world.Residents.Get(guard);
        Assert.All(JobKinds.WorkTypes, k => Assert.Equal(k == JobKind.Train ? 1 : 0, fresh.Priorities.Get(k)));
        for (int i = 0; i < 300; i++)
        {
            sim.Step();
            Assert.Equal(JobKind.None, JobTestWorld.JobOf(sim, guard).Kind);
        }

        // A soldier may not be given ordinary work, nor anybody else training.
        EntityId farmer = JobTestWorld.Spawn(sim, "farmer");
        sim.Enqueue(new SetWorkPriorityCommand(guard, "chop", 1));
        sim.Enqueue(new SetWorkPriorityCommand(farmer, "train", 1));
        sim.Step();
        Assert.Equal(0, world.Residents.Get(guard).Priorities.Get(JobKind.Chop));
        Assert.Equal(0, world.Residents.Get(farmer).Priorities.Get(JobKind.Train));

        // In the garrison it walks to its drill tile next to the barracks and trains there.
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1)).Result);
        Assert.Equal([guard], WorkCrews.Of(world, barracks));
        Assert.Equal(default, world.Residents.Get(guard).FormerProfession); // it was a guard already
        JobTestWorld.StepUntil(sim, () => JobTestWorld.JobOf(sim, guard) is { Kind: JobKind.Train, Phase: JobPhase.Working }, 2000);
        Assert.Equal((ResidentState.Working, barracks), (world.Residents.Get(guard).State, JobTestWorld.JobOf(sim, guard).Building));
        Assert.Equal(1, DistanceToFootprint(sim, barracks, guard));

        // A second soldier drills on another tile of the ring (a farmer: it needs a sword, 24.10.2026).
        Assert.Equal(BuildResult.NoWeapon, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1)).Result);
        Arm(sim, 1);
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1)).Result);
        EntityId second = WorkCrews.Of(world, barracks)[1];
        Assert.Equal(Id(sim, "farmer"), world.Residents.Get(second).FormerProfession);
        JobTestWorld.StepUntil(sim, () => JobTestWorld.JobOf(sim, second) is { Kind: JobKind.Train, Phase: JobPhase.Working }, 2000);
        Assert.Equal(1, DistanceToFootprint(sim, barracks, second));
        Assert.NotEqual(TileOf(sim, guard), TileOf(sim, second));
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-SAVE-04")]
    public void TrainingRaisesTheSkillEveryFewCyclesUpToTheCapAndASaveKeepsTheCount()
    {
        (Simulation sim, EntityId barracks) = Barracks();
        GameWorld world = sim.World!;
        EntityId guard = JobTestWorld.Spawn(sim, "guard");
        int cap = Balance.TrainSkillCap;
        ref Resident set = ref world.Residents.Get(guard);
        set = set with { Skills = set.Skills.With(_melee, cap - 2) };
        Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1));
        JobTestWorld.StepUntil(sim, () => JobTestWorld.JobOf(sim, guard).Phase == JobPhase.Working, 2000);

        // Drill and patrol take turns (24.10.2026, P-67): a level takes trainCyclesPerLevel counted cycles, a drill cycle is
        // one, a patrol counts more slowly, so a level takes at least that many cycles of time and at most a few turns.
        int cycle = Balance.TrainCycleTicks;
        SoldierRulesDef rules = Balance.SoldierRules;
        int turn = (rules.DrillCycles + rules.PatrolCycles) * cycle;
        int most = Balance.TrainCyclesPerLevel * turn * 2;
        JobTestWorld.StepUntil(sim, () => world.Residents.Get(guard).Skills.Get(_melee) == cap - 1, most);
        long first = sim.Tick;
        Assert.Equal(0, world.Residents.Get(guard).TrainCycles);
        int attackBefore = WeaponTiers.StatsOf(sim, guard, CombatantOf(sim, guard), 0).Attack;

        // Halfway to the next level: the count of cycles is in the save, and the loaded game goes on like the running one.
        JobTestWorld.StepUntil(sim, () => world.Residents.Get(guard).TrainCycles == 2, most);
        sim.Step(7);
        Simulation twin = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Simulation!;
        Assert.Equal(2, twin.World!.Residents.Get(guard).TrainCycles);
        JobTestWorld.StepUntil(sim, () => world.Residents.Get(guard).Skills.Get(_melee) == cap, most);
        Assert.True(sim.Tick - first >= Balance.TrainCyclesPerLevel * cycle, $"A level took {sim.Tick - first} ticks.");
        twin.Step((int)(sim.Tick - twin.Tick));
        Assert.Equal(sim.ComputeHashes().Entries, twin.ComputeHashes().Entries);
        Assert.Equal(cap, twin.World.Residents.Get(guard).Skills.Get(_melee));
        Assert.Equal(attackBefore + (cap / Balance.SkillDivisor) - ((cap - 1) / Balance.SkillDivisor),
            WeaponTiers.StatsOf(sim, guard, CombatantOf(sim, guard), 0).Attack);

        // At the cap it keeps drilling and patrolling, but neither the skill nor the count grows.
        sim.Step(3 * Balance.TrainCyclesPerLevel * cycle);
        Assert.Equal((cap, 0, JobKind.Train), (world.Residents.Get(guard).Skills.Get(_melee), world.Residents.Get(guard).TrainCycles, JobTestWorld.JobOf(sim, guard).Kind));
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    public void AnArcherStandsAtItsTowerAndItsShootingGrowsMoreSlowly()
    {
        (Simulation sim, _) = Barracks();
        GameWorld world = sim.World!;
        EntityId tower = Buildings.BuildingTestWorld.Build(sim, "tower", minDistance: 4);

        // A tower takes no farmer (24.10.2026, P-65): archers come only from a barracks II; this one is spawned.
        Assert.Equal(BuildResult.NoArcher, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(tower, 1)).Result);
        EntityId spawned = JobTestWorld.Spawn(sim, "archer");
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(tower, 1)).Result);
        EntityId archer = Assert.Single(WorkCrews.Of(world, tower));
        Assert.Equal((spawned, Id(sim, "archer")), (archer, world.Residents.Get(archer).Profession));
        ref Resident set = ref world.Residents.Get(archer);
        set = set with { Skills = set.Skills.With(_shooting, 0) };
        JobTestWorld.StepUntil(sim, () => JobTestWorld.JobOf(sim, archer) is { Kind: JobKind.Train, Phase: JobPhase.Working }, 2000);
        long start = sim.Tick;
        Assert.True(Balance.PostCyclesPerLevel > Balance.TrainCyclesPerLevel);

        JobTestWorld.StepUntil(sim, () => world.Residents.Get(archer).Skills.Get(_shooting) == 1, (Balance.PostCyclesPerLevel * Balance.TrainCycleTicks) + 10);
        Assert.Equal(start + (Balance.PostCyclesPerLevel * Balance.TrainCycleTicks), sim.Tick);
        Assert.Equal(0, DistanceToFootprint(sim, tower, archer)); // on the tower, not beside it (P-65)
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-SAVE-04")]
    public void AGarrisonRecruitsByItselfUpToItsTargetAndMinusGivesTheFormerProfessionBack()
    {
        (Simulation sim, EntityId barracks) = Barracks();
        GameWorld world = sim.World!;
        EntityId[] lumberjacks = [JobTestWorld.Spawn(sim, "lumberjack"), JobTestWorld.Spawn(sim, "lumberjack")];
        Arm(sim, 10); // every recruit pays a sword (24.10.2026)
        Assert.True(WorkCrews.TryGetGarrison(sim.Content, world.Buildings.Get(barracks), out _, out int slots));
        Assert.Equal(new GarrisonOrder(slots, false), JobRules.GarrisonOrderOf(world, barracks, slots)); // the default: all places, by hand
        sim.Step(20);
        Assert.Empty(WorkCrews.Of(world, barracks));

        // Target 3 with auto recruiting: three free residents join within a few ticks, each remembering its profession.
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new SetGarrisonCommand(barracks, 3, true)).Result);
        JobTestWorld.StepUntil(sim, () => WorkCrews.Of(world, barracks).Count == 3, 50);
        IReadOnlyList<EntityId> crew = WorkCrews.Of(world, barracks);
        Assert.All(crew, s => Assert.Equal(Id(sim, "guard"), world.Residents.Get(s).Profession));
        Assert.All(crew, s => Assert.Contains(world.Residents.Get(s).FormerProfession, new[] { Id(sim, "farmer"), Id(sim, "lumberjack") }));

        // A fallen soldier is replaced.
        EntityId fallen = crew[0];
        CombatRules.Damage(sim, fallen, CombatantOf(sim, fallen).Hp, EntityId.None);
        sim.Step();
        Assert.False(world.Residents.Has(fallen));
        JobTestWorld.StepUntil(sim, () => WorkCrews.Of(world, barracks).Count == 3, 50);

        // The order survives a save, the new commands too, and both go on alike.
        sim.Enqueue(new SetGarrisonCommand(barracks, 3, true));
        sim.Enqueue(new CallToArmsCommand(false)); // refused: nobody is called to arms
        Simulation loaded = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Simulation!;
        Assert.Equal(new GarrisonOrder(3, true), loaded.World!.GarrisonOrders.Get(barracks));
        Assert.Equal(sim.ComputeHashes().Entries, loaded.ComputeHashes().Entries);
        sim.Step();
        loaded.Step();
        Assert.Equal(sim.ComputeHashes().Entries, loaded.ComputeHashes().Entries);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Name == CallToArmsCommand.KindName);

        // A lower target sends the last ones home with their former profession.
        EntityId[] before = [.. WorkCrews.Of(world, barracks)];
        DefId[] formers = [.. before.Select(s => world.Residents.Get(s).FormerProfession)];
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new SetGarrisonCommand(barracks, 1, true)).Result);
        Assert.Equal([before[0]], WorkCrews.Of(world, barracks));
        for (int i = 1; i < before.Length; i++)
        {
            Assert.Equal((formers[i], default(DefId)), (world.Residents.Get(before[i]).Profession, world.Residents.Get(before[i]).FormerProfession));
        }

        // "-" takes the last one off and lowers the target with it, so nobody is recruited again.
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, -1)).Result);
        Assert.Equal(formers[0], world.Residents.Get(before[0]).Profession);
        Assert.Equal(new GarrisonOrder(0, true), world.GarrisonOrders.Get(barracks));
        sim.Step(50);
        Assert.Empty(WorkCrews.Of(world, barracks));

        // A guard from the start has no former profession: it becomes the first automatic one.
        EntityId born = JobTestWorld.Spawn(sim, "guard");
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1)).Result);
        Assert.Equal([born], WorkCrews.Of(world, barracks));
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, -1)).Result);
        Assert.Equal(Id(sim, sim.Content.Economy.AutoAssignPattern[0]), world.Residents.Get(born).Profession);

        // Only a garrison building takes the order.
        EntityId storage = world.Buildings.Entities.ToArray().First(b => Construction.IsStorage(Construction.DefOf(sim.Content, world.Buildings.Get(b))));
        Assert.Equal(BuildResult.NotAWorkplace, Buildings.BuildingTestWorld.Order(sim, new SetGarrisonCommand(storage, 2, true)).Result);
        Assert.False(world.GarrisonOrders.Has(storage));
        Assert.Equal(BuildResult.NotABuilding, Buildings.BuildingTestWorld.Order(sim, new SetGarrisonCommand(new EntityId(999, 1), 2, true)).Result);

        // A target above the places is held at the places.
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new SetGarrisonCommand(barracks, slots + 5, false)).Result);
        Assert.Equal(new GarrisonOrder(slots, false), world.GarrisonOrders.Get(barracks));
    }

    // A village with food for days and a finished barracks.
    private static (Simulation Sim, EntityId Barracks) Barracks()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        Residents.ResidentTestWorld.StoreFood(sim, storage, 400);
        Village(sim);
        return (sim, Buildings.BuildingTestWorld.Build(sim, "barracks"));
    }

    // Chebyshev distance from the resident's tile to the footprint of the building (0 inside).
    private static int DistanceToFootprint(Simulation sim, EntityId building, EntityId resident)
    {
        Building b = sim.World!.Buildings.Get(building);
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        (int x, int y) = TileOf(sim, resident);
        int dx = Math.Max(Math.Max(b.X - x, 0), x - (b.X + width - 1));
        int dy = Math.Max(Math.Max(b.Y - y, 0), y - (b.Y + height - 1));
        return Math.Max(dx, dy);
    }

    private static int SkillIndex(string skill) => SkillNames.All.ToList().IndexOf(skill);
}
