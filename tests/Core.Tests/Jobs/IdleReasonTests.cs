using Core.Entities;
using Core.Jobs;
using Core.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Jobs;

/// <summary>
/// Why an idle resident finds no work of its own trade (wave 1a, UI-016): no field, mine or workshop, every one full, or no
/// order in the workshop; nothing while it works or its trade is gathering. Read-only.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class IdleReasonTests
{
    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void AFarmerWithoutAFieldIsToldThereIsNoFieldAndWorksOnceOneStands()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId farmer = SpawnIdle(sim, "farmer");
        SetPriorities(sim, farmer, (JobKind.Farm, 1));
        sim.Step(2);

        Assert.Equal(new IdleReason(IdleCause.NoWorkplace, JobKind.Farm), JobBoard.IdleReasonOf(sim, farmer));

        Build(sim, "field");
        StepUntil(sim, () => JobOf(sim, farmer).Kind == JobKind.Farm);
        Assert.Equal(default, JobBoard.IdleReasonOf(sim, farmer));
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void ACraftsmanAtAWorkshopWhoseProductIsAtItsHoldRests()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId craftsman = Spawn(sim, "craftsman");
        sim.Step(2);
        Assert.Equal(new IdleReason(IdleCause.NoWorkplace, JobKind.Craft), JobBoard.IdleReasonOf(sim, craftsman));

        // Step 2 wave 2.3в: a workshop has no order of its own; «держать 0» of its product switches it off.
        Build(sim, "sawmill");
        sim.Enqueue(new SetStockLimitCommand("lumber", 0));
        sim.Step(2);
        Assert.Equal(new IdleReason(IdleCause.LimitReached, JobKind.Craft, sim.Content.Labor.LimitIndexOf("lumber")), JobBoard.IdleReasonOf(sim, craftsman));
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void AGathererOrAWorkerHasNoSuchReason()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId lumberjack = SpawnIdle(sim, "lumberjack");
        sim.Step(2);
        Assert.Equal(default, JobBoard.IdleReasonOf(sim, lumberjack));
        Assert.Equal(default, JobBoard.IdleReasonOf(sim, new EntityId(9999, 0)));
    }
}
