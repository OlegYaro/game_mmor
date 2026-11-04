using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Core.Tests.Buildings;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Jobs;

/// <summary>
/// The outpost's storage serves its mine only (29.10.2026, ADR 0014 «Аванпост: склад только для шахты»): only a resident of
/// the outpost carrying mined ore delivers there; everybody else (the center's residents, a lumberjack on the outpost's
/// land) delivers to the main storages, and only the convoy takes anything out.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class OutpostStorageScopeTests
{
    // A resident of `profession` next to the outpost (on its land) holding a load of `item` as if a job had just ended.
    private static EntityId SpawnLoadedAt(Simulation sim, EntityId outpost, string profession, string item, int count)
    {
        EntityId resident = JobTestWorld.SpawnIdle(sim, profession);
        Building o = sim.World!.Buildings.Get(outpost);
        sim.Positions.Get(resident) = Position.FromTile(o.X + 2, o.Y + 2);
        sim.World.Movers.Get(resident) = Mover.Idle;
        ref ResidentJob job = ref sim.World.Jobs.Get(resident);
        job = job with { CarryItem = JobTestWorld.Item(sim, item), CarryCount = count, NextThinkTick = sim.Tick + 1 };
        return resident;
    }

    private static bool CoversOutpost(Simulation sim, EntityId outpost, StorageScope scope) =>
        scope.Covers(sim.Content, sim.World!.Buildings.Get(outpost));

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-BUILD-10")]
    public void ACenterResidentNeverDeliversToTheOutpostsStorageEvenWhenItIsNearer()
    {
        (Simulation sim, EntityId storage, EntityId outpost, _) = OutpostTests.NewOutpostMine();
        EntityId farmer = JobTestWorld.SpawnIdle(sim, "farmer");
        Resident resident = sim.World!.Residents.Get(farmer);
        Assert.Equal(EntityId.None, Outposts.HomeOf(sim, sim.World, farmer, out _));
        foreach (string item in new[] { "ore", "wood" })
        {
            StorageScope scope = JobRules.DeliveryScope(sim, sim.World, farmer, resident, JobTestWorld.Item(sim, item));
            Assert.False(CoversOutpost(sim, outpost, scope));
            Assert.True(scope.MainOnly);
        }

        // Standing next to the outpost with a load of ore (the outpost is the nearest storage), it still walks to the main one.
        EntityId carrier = SpawnLoadedAt(sim, outpost, "farmer", "ore", 4);
        JobTestWorld.SetPriorities(sim, carrier, (JobKind.Farm, 1));
        Assert.Equal(outpost, Outposts.HomeOf(sim, sim.World, carrier, out _));
        StorageScope near = JobRules.DeliveryScope(sim, sim.World, carrier, sim.World.Residents.Get(carrier), JobTestWorld.Item(sim, "ore"));
        Assert.False(CoversOutpost(sim, outpost, near));
        Assert.Equal(storage, Storages.FindNearest(sim, sim.Positions.Get(carrier).TileX, sim.Positions.Get(carrier).TileY,
            JobTestWorld.Item(sim, "ore"), carrier, near, out _));
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-BUILD-10")]
    public void TheOutpostMinerDeliversOreToTheOutpostsStorage()
    {
        (Simulation sim, _, EntityId outpost, _) = OutpostTests.NewOutpostMine();
        EntityId miner = SpawnLoadedAt(sim, outpost, "miner", "ore", 4);
        JobTestWorld.SetPriorities(sim, miner, (JobKind.Mine, 1));
        StorageScope scope = JobRules.DeliveryScope(sim, sim.World!, miner, sim.World!.Residents.Get(miner), JobTestWorld.Item(sim, "ore"));
        Assert.True(CoversOutpost(sim, outpost, scope));
        JobTestWorld.StepUntil(sim, () => JobTestWorld.Stored(sim, outpost, "ore") == 4, 3000);
        Assert.False(JobTestWorld.JobOf(sim, miner).IsCarrying);
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-BUILD-10")]
    public void ALumberjackOnTheOutpostsLandDeliversWoodToTheMainStorage()
    {
        (Simulation sim, EntityId storage, EntityId outpost, _) = OutpostTests.NewOutpostMine();
        EntityId lumberjack = SpawnLoadedAt(sim, outpost, "lumberjack", "wood", 4);
        Assert.Equal(outpost, Outposts.HomeOf(sim, sim.World!, lumberjack, out _));
        StorageScope scope = JobRules.DeliveryScope(sim, sim.World!, lumberjack, sim.World!.Residents.Get(lumberjack), JobTestWorld.Item(sim, "wood"));
        Assert.False(CoversOutpost(sim, outpost, scope));
        int before = JobTestWorld.Stored(sim, storage, "wood");
        JobTestWorld.StepUntil(sim, () => JobTestWorld.Stored(sim, storage, "wood") == before + 4, 20_000);
        Assert.Equal(0, JobTestWorld.Stored(sim, outpost, "wood"));

        // With the main storages full its load waits in the main storage's yard (wave 1b), never at the outpost.
        EntityId waiting = SpawnLoadedAt(sim, outpost, "lumberjack", "wood", 4);
        JobTestWorld.Fill(sim, storage, "wood", sim.Content.Get<ItemDef>(JobTestWorld.Item(sim, "wood")).StackSize * sim.World!.Inventories.Get(storage).Backpack.Count - JobTestWorld.Stored(sim, storage, "wood"));
        JobTestWorld.StepUntil(sim, () => !JobTestWorld.JobOf(sim, waiting).IsCarrying, 20_000);
        Assert.Equal(4, sim.World.YardCount(storage, JobTestWorld.Item(sim, "wood")));
        Assert.Equal(0, JobTestWorld.Stored(sim, outpost, "wood"));
    }
}
