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
/// Soldiers (24.10.2026, owner's notes after play): guards and archers take no ordinary work, they serve at their garrison
/// building (step 4 wave 4.6, CUT-16: no training, the skill grows no more); a garrison takes whom the player hires.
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
        Assert.All(JobKinds.WorkTypes, k => Assert.Equal(k == JobKind.Service ? 1 : 0, fresh.Priorities.Get(k)));
        for (int i = 0; i < 300; i++)
        {
            sim.Step();
            Assert.Equal(JobKind.None, JobTestWorld.JobOf(sim, guard).Kind);
        }

        // A soldier takes no ordinary work, nobody else trains (no order may change that since step 2 wave 2.3в).
        EntityId farmer = JobTestWorld.Spawn(sim, "farmer");
        sim.Step();
        Assert.Equal(0, world.Residents.Get(guard).Priorities.Get(JobKind.Chop));
        Assert.Equal(0, world.Residents.Get(farmer).Priorities.Get(JobKind.Service));
        Assert.False(WorkPriorities.Allows(sim.Content.Get<Core.Content.ProfessionDef>(world.Residents.Get(guard).Profession), JobKind.Chop));
        Assert.False(WorkPriorities.Allows(sim.Content.Get<Core.Content.ProfessionDef>(world.Residents.Get(farmer).Profession), JobKind.Service));

        // In the garrison it walks to its drill tile next to the barracks and trains there.
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1)).Result);
        Assert.Equal([guard], WorkCrews.Of(world, barracks));
        Assert.Equal(default, world.Residents.Get(guard).FormerProfession); // it was a guard already
        JobTestWorld.StepUntil(sim, () => JobTestWorld.JobOf(sim, guard) is { Kind: JobKind.Service, Phase: JobPhase.Working }, 2000);
        Assert.Equal((ResidentState.Working, barracks), (world.Residents.Get(guard).State, JobTestWorld.JobOf(sim, guard).Building));
        Assert.Equal(1, DistanceToFootprint(sim, barracks, guard));

        // A second soldier drills on another tile of the ring (a farmer: it needs a sword, 24.10.2026).
        Assert.Equal(BuildResult.NoWeapon, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1)).Result);
        Arm(sim, 1);
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1)).Result);
        EntityId second = WorkCrews.Of(world, barracks)[1];
        Assert.Equal(Id(sim, "farmer"), world.Residents.Get(second).FormerProfession);
        JobTestWorld.StepUntil(sim, () => JobTestWorld.JobOf(sim, second) is { Kind: JobKind.Service, Phase: JobPhase.Working }, 2000);
        Assert.Equal(1, DistanceToFootprint(sim, barracks, second));
        Assert.NotEqual(TileOf(sim, guard), TileOf(sim, second));
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-SAVE-04")]
    public void ServiceTeachesNothingAndASaveInTheMiddleOfARoundGoesOnAlike()
    {
        // Step 4 wave 4.6 (CUT-16, A3-28): no training cycles; a soldier grows only in battles, through its regiment's stars.
        (Simulation sim, EntityId barracks) = Barracks();
        GameWorld world = sim.World!;
        EntityId guard = JobTestWorld.Spawn(sim, "guard");
        ref Resident set = ref world.Residents.Get(guard);
        set = set with { Skills = set.Skills.With(_melee, 3) };
        Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1));
        JobTestWorld.StepUntil(sim, () => JobTestWorld.JobOf(sim, guard).Phase == JobPhase.Working, 2000);
        int attack = WeaponTiers.StatsOf(sim, guard, CombatantOf(sim, guard), 0).Attack;

        // Half a round in: the loaded game goes on like the running one.
        sim.Step(Balance.ServiceTicks / 2);
        Simulation twin = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Simulation!;
        sim.Step(5 * Balance.ServiceTicks);
        twin.Step(5 * Balance.ServiceTicks);
        Assert.Equal(sim.ComputeHashes().Entries, twin.ComputeHashes().Entries);

        // Five rounds later the skill, the cycle count and the attack are what they were; it is still on service.
        Assert.Equal((3, 0, JobKind.Service), (world.Residents.Get(guard).Skills.Get(_melee), world.Residents.Get(guard).TrainCycles, JobTestWorld.JobOf(sim, guard).Kind));
        Assert.Equal(attack, WeaponTiers.StatsOf(sim, guard, CombatantOf(sim, guard), 0).Attack);
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    public void AnArcherStandsAtItsTowerAndItsShootingDoesNotGrowThere()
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
        JobTestWorld.StepUntil(sim, () => JobTestWorld.JobOf(sim, archer) is { Kind: JobKind.Service, Phase: JobPhase.Working }, 2000);
        sim.Step(12 * Balance.ServiceTicks);
        Assert.Equal(0, world.Residents.Get(archer).Skills.Get(_shooting)); // step 4 wave 4.6: the post teaches nothing
        Assert.Equal(0, DistanceToFootprint(sim, tower, archer)); // on the tower, not beside it (P-65)
    }

    [Fact]
    [Trait("Req", "FR-NPC-09")]
    [Trait("Req", "FR-SAVE-04")]
    public void AGarrisonTakesOnlyWhomThePlayerHiresAndNeverSendsAnybodyBack()
    {
        (Simulation sim, EntityId barracks) = Barracks();
        GameWorld world = sim.World!;
        EntityId[] lumberjacks = [JobTestWorld.Spawn(sim, "lumberjack"), JobTestWorld.Spawn(sim, "lumberjack")];
        Arm(sim, 10); // every recruit pays a sword (24.10.2026)
        sim.Step(20);
        Assert.Empty(WorkCrews.Of(world, barracks)); // nobody joins by itself

        // Three hired residents join, each remembering its profession.
        Assert.Equal(3, JobTestWorld.Recruit(sim, barracks, 3));
        Assert.Equal(3, WorkCrews.Of(world, barracks).Count);
        IReadOnlyList<EntityId> crew = WorkCrews.Of(world, barracks);
        Assert.All(crew, s => Assert.Equal(Id(sim, "guard"), world.Residents.Get(s).Profession));
        Assert.All(crew, s => Assert.Contains(world.Residents.Get(s).FormerProfession, new[] { Id(sim, "farmer"), Id(sim, "lumberjack") }));

        // A fallen soldier is not replaced by itself.
        EntityId fallen = crew[0];
        CombatRules.Damage(sim, fallen, CombatantOf(sim, fallen).Hp, EntityId.None);
        sim.Step();
        Assert.False(world.Residents.Has(fallen));
        sim.Step(50);
        Assert.Equal(2, WorkCrews.Of(world, barracks).Count);

        // The new commands survive a save, and both go on alike.
        sim.Enqueue(new CallMilitiaCommand(false)); // refused: no militia is called
        Simulation loaded = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Simulation!;
        Assert.Equal(sim.ComputeHashes().Entries, loaded.ComputeHashes().Entries);
        sim.Step();
        loaded.Step();
        Assert.Equal(sim.ComputeHashes().Entries, loaded.ComputeHashes().Entries);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Name == CallMilitiaCommand.KindName);

        // 25.10.2026: soldiers are never disbanded. "-" is refused; the crew stays.
        EntityId[] before = [.. WorkCrews.Of(world, barracks)];
        Assert.Equal(BuildResult.NoDisband, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, -1)).Result);
        Assert.Equal(before, WorkCrews.Of(world, barracks));

        // A guard from the start joins without a sword by "+".
        EntityId born = JobTestWorld.Spawn(sim, "guard");
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(barracks, 1)).Result);
        Assert.Equal(born, WorkCrews.Of(world, barracks)[^1]);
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
