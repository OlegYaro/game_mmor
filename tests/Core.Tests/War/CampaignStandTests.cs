using Core.Sim;
using Core.Tests.Sim.Strategies;

namespace Core.Tests.War;

/// <summary>
/// The stand of wave 5b-2 (ADR 0029; 07_critic_siege С27 «ударить → отойти → вылечиться» and С22): whole campaigns with the same forces
/// against the same camp, stormed three ways. Category <c>Simulation</c>: run with <c>tools/test.sh --filter Category=Simulation</c>.
/// </summary>
public sealed class CampaignStandTests(ITestOutputHelper output)
{
    /// <summary>Runs per tactic (the combat stream shifted).</summary>
    private const int Seeds = 6;

    /// <summary>The camp's garrison points (a full first-level camp is 240).</summary>
    private static readonly int _points = int.Parse(Environment.GetEnvironmentVariable("STAND_POINTS") ?? "240", System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Category", "Simulation")]
    public void KitingIsNoFreeLunchAndAWeakenedCampFallsToTheStormAlone()
    {
        CampaignStandTactic[] tactics = [CampaignStandTactic.Storm, CampaignStandTactic.Ladders, CampaignStandTactic.Kite];
        string? only = Environment.GetEnvironmentVariable("STAND_ONLY");
        var taken = new Dictionary<CampaignStandTactic, int>();
        var lost = new Dictionary<CampaignStandTactic, int>();
        foreach (CampaignStandTactic tactic in tactics.Where(t => only is null || t.ToString() == only))
        {
            var outcomes = new List<CampaignStandOutcome>();
            for (int seed = 0; seed < Seeds; seed++)
            {
                outcomes.Add(new CampaignStand(tactic, seed, guards: 6, archers: 2, garrisonPoints: _points).Run());
            }

            taken[tactic] = outcomes.Count(o => o.Taken);
            lost[tactic] = outcomes.Sum(o => o.Report.Lost);
            output.WriteLine($"{tactic,-8}: taken {taken[tactic]}/{Seeds}, lost {outcomes.Sum(o => o.Report.Lost)}/{outcomes.Sum(o => o.Report.Out)}, "
                + $"slain {outcomes.Sum(o => o.Report.Slain)}, strikes {string.Join(" ", outcomes.Select(o => o.Strikes))}, sorties {outcomes.Sum(o => o.CampSorties)}, "
                + $"outcomes {string.Join(" ", outcomes.Select(o => o.Report.Outcome))}, hours {string.Join(" ", outcomes.Select(o => o.Ticks / 375))}");
        }

        var weakened = new List<CampaignStandOutcome>();
        for (int seed = 0; seed < Seeds; seed++)
        {
            weakened.Add(new CampaignStand(CampaignStandTactic.Storm, seed, guards: 6, archers: 2, garrisonPoints: 120).Run());
        }

        int weak = weakened.Count(o => o.Taken);
        output.WriteLine($"weakened camp (120 points), storm only: taken {weak}/{Seeds}, lost {weakened.Sum(o => o.Report.Lost)}/{weakened.Sum(o => o.Report.Out)}");

        if (only is not null)
        {
            return;
        }

        // С27 «истощает гарнизон без потерь»: the strike-and-heal loop is no free lunch — it loses nearly as many soldiers as the plain
        // storm (strict). That it takes no more camps than the storm and the ladders is the plan's goal (printed: falling back saves the
        // badly hurt from the horn of heavy losses, and the ladders alone trail at a palisade, AS6, AT1).
        Assert.True((long)lost[CampaignStandTactic.Kite] * 1000 >= (long)lost[CampaignStandTactic.Storm] * DesignAuditThresholds.CampaignKiteMinLossPermille,
            $"kiting loses {lost[CampaignStandTactic.Kite]} soldiers, the storm {lost[CampaignStandTactic.Storm]}: healing in the field camp is a free lunch");
        if (taken[CampaignStandTactic.Kite] > taken[CampaignStandTactic.Storm] + DesignAuditThresholds.CampaignKiteMaxLeadRuns)
        {
            output.WriteLine($"GOAL MISSED: campaign_kite takes {taken[CampaignStandTactic.Kite]}/{Seeds}, the plain storm {taken[CampaignStandTactic.Storm]}/{Seeds}");
        }

        if (DesignAuditThresholds.GoalCampaignKiteNoBetterThanLadders && taken[CampaignStandTactic.Kite] > taken[CampaignStandTactic.Ladders])
        {
            output.WriteLine($"GOAL MISSED: campaign_kite takes {taken[CampaignStandTactic.Kite]}/{Seeds}, campaign_ladders {taken[CampaignStandTactic.Ladders]}/{Seeds}");
        }

        Assert.True(weak * 1000 >= Seeds * DesignAuditThresholds.CampaignWeakenedStormPermille, "the storm alone does not take a weakened camp");
    }

    /// <summary>
    /// A full camp is the work of a machine (06_plan Б13, Б14: a campaign without machines on a war camp pays back ≈ 0.35, with them ≥ 1.1;
    /// ядро 3a, поток 3a-4): the same campaign with the barracks' ram — «Штурм!» alone, the commander's ram and its escort at the gate —
    /// takes the full camp in at least half of the runs.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Category", "Simulation")]
    public void AFullCampFallsToTheStormWithTheBarracksRam()
    {
        var outcomes = new List<CampaignStandOutcome>();
        for (int seed = 0; seed < Seeds; seed++)
        {
            outcomes.Add(new CampaignStand(CampaignStandTactic.Storm, seed, guards: 6, archers: 2, garrisonPoints: _points, rams: 1).Run());
        }

        int taken = outcomes.Count(o => o.Taken);
        output.WriteLine($"full camp ({_points} points), storm with a ram: taken {taken}/{Seeds}, lost {outcomes.Sum(o => o.Report.Lost)}/{outcomes.Sum(o => o.Report.Out)}, "
            + $"outcomes {string.Join(" ", outcomes.Select(o => o.Report.Outcome))}, hours {string.Join(" ", outcomes.Select(o => o.Ticks / 375))}");
        Assert.True(taken * 1000 >= Seeds * DesignAuditThresholds.CampaignFullCampWithRamPermille, $"the storm with a ram took the full camp in {taken} of {Seeds}");
    }
}
