using System.Diagnostics;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Sim.Strategies;

namespace Core.Tests.War;

/// <summary>
/// М13 of 06_siege_research §7.3 for the campaign (wave 5b-2, ADR 0029; NFR-02): a campaign of the most fighters
/// (<see cref="Content.FactionBalanceDef.PlayerRaidFighters"/>, 64: 48 guards and 16 archers, in the last era) storming a war camp with a full garrison keeps
/// the tick's 99th percentile within <see cref="DesignAuditThresholds.CampaignTickP99Milliseconds"/> in Release (Debug only gets a sanity
/// bound). Excluded with <c>--filter "Category!=Benchmark"</c>. Runs alone, after the parallel tests (<see cref="TickBudgetBenchmarkGroup"/>).
/// </summary>
[Collection(TickBudgetBenchmarkGroup.Name)]
public sealed class CampaignBenchmarkTests(ITestOutputHelper output)
{
    private const int Ticks = 1500;
#if DEBUG
    private const double MaxP99Milliseconds = 40.0;
#else
    private const double MaxP99Milliseconds = DesignAuditThresholds.CampaignTickP99Milliseconds;
#endif

    [Fact]
    [Trait("Req", "NFR-02")]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Category", "Benchmark")]
    public void AFullCampaignStormingAWarCampKeepsTheTickBudget()
    {
        int fighters = Sim.SimTestData.Real.Factions.PlayerRaidFighters;
        (Simulation sim, _, SettlementRecord camp, List<Core.Entities.EntityId> soldiers) = CampaignTestWorld.NewGame(guards: fighters * 3 / 4, archers: fighters / 4, food: 600);
        GameWorld world = sim.World!;
        // Iteration 2 (Б18, 3b-2): the campaign's ceiling grows with the era (playerRaidFightersByEra); the last era lifts it to the
        // data's playerRaidFighters, the biggest campaign this budget is for.
        Assert.True(sim.Content.TryGetId(sim.Content.Eras.OrderBy(e => e.Order).Last().Id, out Core.Content.DefId lastEra));
        world.ReachedEra = lastEra;
        Assert.Equal(fighters, CampaignRules.FighterCap(sim));
        int index = world.Factions.SettlementsList.FindIndex(s => s.Id == camp.Id);
        RaceLevel(sim, index);
        CombatTestWorld.StockArrows(sim, 200);
        PartyRecord party = CampaignTestWorld.Start(sim, camp.Id);
        Assert.Equal(fighters + 1, PlayerRaidRules.Members(world).Count);
        CampaignTestWorld.StepUntil(sim, CampaignPhase.Camp, 30000);
        CampaignTestWorld.Order(sim, CampaignRules.AssaultOrder);
        int garrison = PlayerRaidTestWorld.Garrison(sim, camp.Id).Count;

        double[] ticks = new double[Ticks];
        int storming = 0;
        for (int i = 0; i < Ticks; i++)
        {
            long start = Stopwatch.GetTimestamp();
            sim.Step();
            ticks[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            storming += CampaignTestWorld.Phase(sim) == CampaignPhase.Assault ? 1 : 0;
        }

        double average = ticks.Average();
        double p99 = ticks.Order().ElementAt((Ticks * 99 / 100) - 1);
        output.WriteLine($"campaign of {soldiers.Count} against a war camp of {garrison}, {Ticks} ticks ({storming} storming): average {average:F3} ms, "
            + $"p99 {p99:F2} ms, worst {ticks.Max():F2} ms; projectiles up to now {world.Combat.NextProjectileId - 1}");
        Assert.True(storming > Ticks / 3, "the campaign storms");
        Assert.InRange(p99, 0.0, MaxP99Milliseconds);
        _ = party;
    }

    // The camp, back on the strategic layer once the hero left it, grows to the war camp with a full garrison (its towers, its cauldron)
    // before the campaign is called.
    private static void RaceLevel(Simulation sim, int index)
    {
        GameWorld world = sim.World!;
        CombatTestWorld.StepUntil(sim, () => world.Factions.SettlementsList[index].State != SettlementState.Active, 3000);
        SettlementRecord record = world.Factions.SettlementsList[index];
        Core.Content.RaceDef orcs = sim.Content.Races.First(r => r.Id == "orc");
        world.Factions.SettlementsList[index] = record with { Level = 1, Garrison = orcs.SettlementLevels[1].Garrison };
    }
}
