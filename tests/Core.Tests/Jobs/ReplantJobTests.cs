using Core.Entities;
using Core.Jobs;
using Core.Sim;
using Core.Tiles;
using Core.WorldGen;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Jobs;

/// <summary>
/// Replanting (24.10.2026, owner's note "lumberjacks never plant"): a lumberjack that felled a tree plants a sapling near
/// it before it chops the next one, even with trees left to chop.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class ReplantJobTests
{
    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    [Trait("Req", "FR-NPC-06")]
    public void ALumberjackThatFelledATreePlantsBeforeItChopsTheNext()
    {
        (Simulation sim, _) = NewSettlement(OpenPlanting);
        GameWorld world = sim.World!;
        EntityId lumberjack = Spawn(sim, "lumberjack");
        StepUntil(sim, () => world.Tiles.FloraTiles > 0, 200_000);
        var stumps = new List<int>();
        world.Tiles.CollectFlora(FloraState.Stump, stumps);
        int felled = Assert.Single(stumps);

        // Trees are left all around, yet the next job it takes after the felled tree is planting.
        (int tx, int ty) = Heroes.HeroTestWorld.NearestNode(sim, ResourceKind.Tree);
        Assert.True(world.Tiles.GetEffectiveAmount(tx, ty) > 0);
        StepUntil(sim, () => JobOf(sim, lumberjack).Kind is JobKind.Plant or JobKind.Chop && JobOf(sim, lumberjack).TargetTile != felled, 50_000);
        Assert.Equal(JobKind.Plant, JobOf(sim, lumberjack).Kind);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    [Trait("Req", "NFR-04")]
    public void TwoRunsOfFellingAndReplantingOverThreeDaysGiveIdenticalHashes()
    {
        (Simulation first, _) = NewSettlement(OpenPlanting);
        (Simulation second, _) = NewSettlement(OpenPlanting);
        foreach (Simulation sim in new[] { first, second })
        {
            Spawn(sim, "lumberjack");
            Spawn(sim, "lumberjack");
        }

        long end = 3L * first.Calendar.TicksPerDay;
        while (first.Tick < end)
        {
            first.Step();
            second.Step();
            if (first.Tick % 1000 == 0)
            {
                Assert.Null(second.ComputeHashes().FindFirstMismatch(first.ComputeHashes()));
            }
        }

        // Both felled, replanted and saw stumps go.
        var saplings = new List<int>();
        first.World!.Tiles.CollectFlora(FloraState.Sapling, saplings);
        first.World.Tiles.CollectFlora(FloraState.Young, saplings);
        first.World.Tiles.CollectFlora(FloraState.Tree, saplings);
        Assert.NotEmpty(saplings);
        Assert.Equal(first.ComputeHashes().Combined, second.ComputeHashes().Combined);
    }
}
