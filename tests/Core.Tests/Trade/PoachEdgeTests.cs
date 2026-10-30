using Core.Entities;
using Core.Factions;
using Core.Sim;
using Core.Tests.Buildings;
using Core.Tests.Jobs;
using Core.Trade;

namespace Core.Tests.Trade;

/// <summary>Edge refusals of <see cref="PoachRules.Check"/> that <see cref="PoachTests"/> does not reach (test audit 30.10.2026).</summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class PoachEdgeTests
{
    [Fact]
    [Trait("Req", "FR-NPC-14")]
    public void ANullOrEmptyProfessionIsNoSpecialistAndCostsNothing()
    {
        (Simulation sim, EntityId storage, _) = PoachTests.PoachTown(level: 1);
        int gold = JobTestWorld.Stored(sim, storage, "gold");

        Assert.Equal(TradeRefusal.NoSpecialist, PoachRules.Check(sim, null!, out int price, out _));
        Assert.Equal(0, price);
        Assert.Equal(TradeRefusal.NoSpecialist, PoachRules.Check(sim, string.Empty, out _, out _));
        Assert.Equal("no_specialist", Assert.Single(TradeTestWorld.Run(sim, new PoachCommand(string.Empty))).Reason);
        Assert.Equal(gold, JobTestWorld.Stored(sim, storage, "gold"));
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    public void ASettlementAtTheResidentCapCannotTakeAPoachedSpecialist()
    {
        (Simulation sim, EntityId storage, _) = PoachTests.PoachTown(level: 1);
        int cap = sim.Content.Economy.MaxResidents;
        while (Core.Buildings.Construction.SettlementPopulation(sim) < cap)
        {
            JobTestWorld.Spawn(sim, "farmer");
        }

        int gold = JobTestWorld.Stored(sim, storage, "gold");
        Assert.Equal(TradeRefusal.PopulationCap, PoachRules.Check(sim, "healer", out _, out _));
        Assert.Equal("population_cap", Assert.Single(TradeTestWorld.Run(sim, new PoachCommand("healer"))).Reason);
        Assert.Equal(gold, JobTestWorld.Stored(sim, storage, "gold"));
    }
}
