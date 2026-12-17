using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Sim;
using Game.Advice;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Residents.ResidentTestWorld;

namespace Core.Tests.Advice;

/// <summary>
/// Step 3a, wave 3а.3 (A1-09, A1-10): the advisor's «мало достатка для ратуши» stands only while prosperity alone keeps the town hall II back,
/// and its «Исправить» lifts it the simple way — the well first, then a road from a house without one, then the market; the advisor
/// shows the townsfolk's open requests as Core has them. Read only: nothing in the simulation changes.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class ProsperityAdviceTests
{
    private static ProblemDef Problem => AdvisorTests.Data.Problems.Single(p => p.Id == "low_prosperity");

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void LowProsperityStandsOnlyWhenItAloneKeepsTheTownHallBackAndItsFixLiftsItTheSimpleWay()
    {
        (Simulation sim, EntityId storage) = VillageWithTownHall(residents: 15);
        Assert.True(Advisor.StateOf(sim, Problem).Met); // 15 residents: the population keeps the town hall II back, not prosperity
        Spawn(sim);
        sim.Step(10);

        ProblemState low = Advisor.StateOf(sim, Problem);
        Assert.False(low.Met);
        (long current, long target, bool alone) = Advisor.ProsperityFor(sim);
        Assert.Equal((Prosperity.Of(sim), 450L, true), (current, target, alone));
        Assert.Equal((current, target), (low.Conditions[0].Current, low.Conditions[0].Target));

        // The fix: the well first (it reads, it changes nothing).
        ulong hash = sim.ComputeHashes().Combined;
        FixAction fix = AdvisorFixes.Resolve(sim, low);
        Assert.Equal(new FixAction(FixIntent.Place, Id: "well"), fix);
        Assert.Equal(hash, sim.ComputeHashes().Combined);

        // A well being built: the problem waits for it.
        GiveCost(sim, "well", 1);
        (int x, int y) = FindSpot(sim, "well", 0, 2);
        EntityId well = Place(sim, "well", x, y, give: false);
        Assert.True(Advisor.IsUnderWay(sim, Advisor.StateOf(sim, Problem)));
        StepUntilActive(sim, well);

        // Then, with houses standing, a road from a house without one to the center: a command, laid at once.
        Build(sim, "house");
        Build(sim, "house");
        sim.Step(10);
        FixAction road = AdvisorFixes.LiftProsperity(sim);
        Assert.Equal(FixIntent.Command, road.Intent);
        BuildRoadCommand command = Assert.IsType<BuildRoadCommand>(road.Command);
        int before = Prosperity.Compute(sim).Of(ProsperityPart.Roads)!.Value.Points;
        Assert.Equal(BuildResult.Ok, Order(sim, command).Result);
        Assert.True(Prosperity.Compute(sim).Of(ProsperityPart.Roads)!.Value.Points > before);

        // Lifted to the town hall's need, the problem is gone.
        Core.Tests.Economy.ProsperityTests.LiftForTheTownHall(sim, storage, 450);
        Assert.True(Advisor.StateOf(sim, Problem).Met);
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void TheAdvisorShowsTheTownsfolksOpenRequests()
    {
        (Simulation sim, _) = VillageWithTownHall(residents: 4);
        var advisor = new Advisor(AdvisorTests.Data);
        advisor.Update(sim);
        Assert.Empty(advisor.Requests);
        StepTo(sim, sim.Calendar.FirstTickOf(sim.Now.Day + 1, 0));
        advisor.Update(sim);
        Assert.NotEmpty(advisor.Requests);
        Assert.Equal(CityRequests.Open(sim), advisor.Requests);
        Assert.Equal(sim.World!.OpenRequests.Select(r => sim.Content.CityRequests.Requests[r.Request].Id), advisor.Requests.Select(r => r.Def.Id));
    }

    // A village of the large map: a campfire, a storage, the town hall I and `residents` residents without houses.
    private static (Simulation Sim, EntityId Storage) VillageWithTownHall(int residents)
    {
        Simulation sim = NewLargeGame(Jobs.JobTestWorld.Quiet);
        Settle(sim, houses: 0);
        EntityId storage = Build(sim, "storage");
        for (int i = 0; i < 4; i++)
        {
            Spawn(sim);
        }

        Build(sim, "town_hall", minDistance: 4);
        while (Construction.SettlementPopulation(sim) < residents)
        {
            Spawn(sim);
        }

        Assert.Equal("village", Construction.CurrentEra(sim).Id);
        return (sim, storage);
    }
}
