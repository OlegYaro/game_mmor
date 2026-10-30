using Core.Buildings;
using Core.Entities;
using Core.Jobs;
using Core.Save;
using Core.Sim;
using Core.Tests.Buildings;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Jobs;

/// <summary>
/// A convoy haul whose outpost is gone (audit C-1, 30.10.2026): the outpost is demolished while its guard walks to it, waits at
/// it with a load or carries the load home. A haul without its outpost ends at once (empty hands) or turns into an ordinary
/// delivery to the main storages (a load in hand); every save after it loads and runs on in step, and a save written by the old
/// rules (a haul still naming the gone outpost) loads too.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class OutpostLostHaulTests
{
    // An outpost with one guard in its garrison and no mine (the mine on its land is demolished, so the outpost may go too);
    // two loads of ore in its stock call the convoy.
    private static (Simulation Sim, EntityId Storage, EntityId Outpost, EntityId Guard, EntityId GoneMine) NewHaul()
    {
        (Simulation sim, EntityId storage, EntityId outpost, EntityId mine) = OutpostTests.NewOutpostMine();
        sim.Enqueue(new SetGatherEnabledCommand("ore", false));
        sim.Step();
        // A free guard (no barracks: a barracks near the hero could stand on the outpost's land and keep it from going).
        EntityId guard = JobTestWorld.SpawnIdle(sim, "guard");
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(outpost, 1)).Result);
        Assert.Equal([guard], WorkCrews.Of(sim.World!, outpost));
        Assert.Equal(BuildResult.Ok, Order(sim, new DemolishBuildingCommand(mine)).Result);
        Assert.Equal(BuildResult.Ok, Construction.CheckDemolish(sim, outpost));
        sim.Step(200);
        JobTestWorld.Fill(sim, outpost, "ore", 2 * sim.Content.Economy.CarryCapacity);
        return (sim, storage, outpost, guard, mine);
    }

    private static bool Hauls(Simulation sim, EntityId guard, EntityId outpost, JobPhase phase) =>
        JobTestWorld.JobOf(sim, guard) is { Kind: JobKind.Haul } job && job.Building == outpost && job.Phase == phase;

    // Saves and loads `sim`: the copy re-saves to the same bytes and has the same hashes.
    private static Simulation Twin(Simulation sim)
    {
        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, OutpostTests.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation twin = loaded.Simulation!;
        Assert.Equal(bytes, SaveGame.ToBytes(twin));
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(twin.ComputeHashes()));
        return twin;
    }

    // Steps `sim` and its twins together, hashes equal every tick, until the guard has stored everything in the main storage.
    private static void RunOnInStep(Simulation sim, List<Simulation> twins, EntityId storage, EntityId guard)
    {
        int load = sim.Content.Economy.CarryCapacity;
        int limit = 5000;
        while (JobTestWorld.Stored(sim, storage, "ore") < 2 * load || JobTestWorld.JobOf(sim, guard).CarryCount > 0)
        {
            sim.Step();
            foreach (Simulation twin in twins)
            {
                twin.Step();
                Assert.Null(sim.ComputeHashes().FindFirstMismatch(twin.ComputeHashes()));
            }

            Assert.True(--limit > 0, "the ore never reached the main storage");
        }

        Assert.Equal(2 * load, JobTestWorld.Stored(sim, storage, "ore"));
        Assert.Equal(0, JobTestWorld.Carried(sim, "ore"));
        Assert.True(SaveGame.Read(SaveGame.ToBytes(sim), OutpostTests.Content).Succeeded);
    }

    [Theory]
    [InlineData(JobPhase.ToSource)]
    [InlineData(JobPhase.Waiting)]
    [InlineData(JobPhase.ToStorage)]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-SAVE-04")]
    public void AnOutpostDemolishedDuringAHaulLeavesALoadableSaveAndTheOreReachesTheMainStorage(JobPhase phase)
    {
        (Simulation sim, EntityId storage, EntityId outpost, EntityId guard, _) = NewHaul();
        int load = sim.Content.Economy.CarryCapacity;
        JobTestWorld.StepUntil(sim, () => Hauls(sim, guard, outpost, phase), 2000);
        int carried = JobTestWorld.JobOf(sim, guard).CarryCount;
        Assert.Equal(phase == JobPhase.ToSource ? 0 : load, carried);

        // The outpost goes (its stock to the main storage): in the same tick the haul ends or becomes a delivery, the load in hand.
        Assert.Equal(BuildResult.Ok, Order(sim, new DemolishBuildingCommand(outpost)).Result);
        Assert.False(sim.World!.Buildings.Has(outpost));
        ResidentJob job = JobTestWorld.JobOf(sim, guard);
        Assert.NotEqual(JobKind.Haul, job.Kind);
        Assert.Equal(carried, job.CarryCount);
        if (phase == JobPhase.ToStorage)
        {
            Assert.Equal((JobKind.Deliver, JobPhase.ToStorage, EntityId.None, storage), (job.Kind, job.Phase, job.Building, job.Storage));
        }

        // Saved now and again a little later, the game loads and runs on in step until the ore is stored.
        var twins = new List<Simulation> { Twin(sim) };
        sim.Step(5);
        twins[0].Step(5);
        twins.Add(Twin(sim));
        RunOnInStep(sim, twins, storage, guard);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-SAVE-04")]
    public void ASaveWithAHaulOfAGoneOutpostAsTheOldRulesWroteItLoadsAndDeliversToTheMainStorage()
    {
        (Simulation sim, EntityId storage, EntityId outpost, EntityId guard, EntityId goneMine) = NewHaul();
        JobTestWorld.StepUntil(sim, () => Hauls(sim, guard, outpost, JobPhase.ToStorage), 2000);

        // Before 30.10.2026 a haul on its way home went on naming its demolished outpost; such saves were refused.
        ref ResidentJob job = ref sim.World!.Jobs.Get(guard);
        Assert.False(sim.Entities.IsAlive(goneMine));
        job = job with { Building = goneMine };
        Simulation twin = Twin(sim);
        Assert.Equal(goneMine, twin.World!.Jobs.Get(guard).Building);

        // The next tick makes it a delivery to the main storage in both.
        sim.Step();
        twin.Step();
        Assert.Equal((JobKind.Deliver, EntityId.None), (JobTestWorld.JobOf(twin, guard).Kind, JobTestWorld.JobOf(twin, guard).Building));
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(twin.ComputeHashes()));
        JobTestWorld.StepUntil(twin, () => JobTestWorld.JobOf(twin, guard).CarryCount == 0, 3000);
        Assert.True(JobTestWorld.Stored(twin, storage, "ore") >= sim.Content.Economy.CarryCapacity);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void AWaitingOrWalkingHaulOfAGoneOutpostIsStillRefusedOnLoad()
    {
        (Simulation sim, _, EntityId outpost, EntityId guard, EntityId goneMine) = NewHaul();
        GameWorld world = sim.World!;
        foreach (JobPhase phase in new[] { JobPhase.ToSource, JobPhase.Waiting })
        {
            JobTestWorld.StepUntil(sim, () => Hauls(sim, guard, outpost, phase), 2000);
            ResidentJob before = world.Jobs.Get(guard);
            world.Jobs.Get(guard) = before with { Building = goneMine };
            SaveLoadResult result = SaveGame.Read(SaveGame.ToBytes(sim), OutpostTests.Content);
            Assert.False(result.Succeeded, phase.ToString());
            Assert.Equal(SaveErrorKind.InvalidState, result.Error!.Kind);
            world.Jobs.Get(guard) = before;
        }
    }
}
