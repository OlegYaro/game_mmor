using Core.Entities;
using Core.Heroes;
using Core.Sim;
using Core.Tests.Sim;
using Core.Travel;
using static Core.Tests.Travel.TravelTestWorld;

namespace Core.Tests.Travel;

/// <summary>
/// The refusals and edge answers of <see cref="TravelRules"/> that the main travel tests do not reach (test audit 30.10.2026):
/// no world, a downed hero, a cancel with nobody travelling, the lists while the party is away.
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class TravelRefusalTests
{
    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    public void WithoutAWorldThereIsNoHeroToSendAndNothingToList()
    {
        var core = new Simulation(7, SimTestData.Real);

        Assert.Equal(TravelRefusal.NoHero, TravelRules.Plan(core, 5, 5, []).Refusal);
        Assert.Empty(TravelRules.Candidates(core));
        Assert.Equal(-1, TravelRules.CurrentTile(core));
        Assert.False(TravelRules.IsTravelling(core));
    }

    [Theory]
    [Trait("Req", "FR-WORLD-16")]
    [InlineData(HeroActivity.Downed)]
    [InlineData(HeroActivity.Sheltering)]
    [InlineData(HeroActivity.Sheltered)]
    public void ADownedOrShelteringHeroDoesNotSetOut(HeroActivity activity)
    {
        (Simulation sim, _, _) = NewTown();
        (int x, int y) = Target(sim);
        GameWorld world = sim.World!;
        world.Heroes.Set(world.HeroEntity, world.Heroes.Get(world.HeroEntity) with { Activity = activity });

        Assert.Equal(TravelRefusal.HeroBusy, TravelRules.Plan(sim, x, y, []).Refusal);
        sim.Enqueue(new TravelCommand(x, y, default));
        sim.Step();

        Assert.Equal((TravelEventKind.Refused, "hero_busy"), (LastEvent(sim).Kind, LastEvent(sim).Reason));
        Assert.Null(world.Factions.Travel);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    public void CancellingWithNobodyTravellingIsRefusedAndChangesNothing()
    {
        (Simulation sim, _, _) = NewTown();

        sim.Enqueue(new TravelCancelCommand());
        sim.Step();

        Assert.Equal((TravelEventKind.Refused, "not_travelling"), (LastEvent(sim).Kind, LastEvent(sim).Reason));
        Assert.Null(sim.World!.Factions.Travel);
        Assert.Equal(-1, TravelRules.CurrentTile(sim));
        Assert.Null(TravelRules.ThreatAtHome(sim, sim.World));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    public void WhileThePartyIsAwayThereAreNoCompanionsToPickAndTheTileIsOnTheRoute()
    {
        (Simulation sim, _, EntityId guard) = NewTown();
        (int x, int y) = Target(sim);
        Assert.Contains(guard, TravelRules.Candidates(sim));

        TravelRecord travel = Start(sim, (x, y), guard);
        sim.Step(3);

        Assert.Empty(TravelRules.Candidates(sim));
        Assert.Contains(TravelRules.CurrentTile(sim), travel.Route);

        // A second travel command is refused and leaves the first one running.
        sim.Enqueue(new TravelCommand(x, y, default));
        sim.Step();
        Assert.Equal((TravelEventKind.Refused, "already_travelling"), (LastEvent(sim).Kind, LastEvent(sim).Reason));
        Assert.Equal(travel, sim.World!.Factions.Travel);
    }
}
