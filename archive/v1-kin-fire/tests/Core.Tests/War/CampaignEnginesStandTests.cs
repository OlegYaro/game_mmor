namespace Core.Tests.War;

/// <summary>
/// The compositions with engines (06_plan Б13, Б14, P10 of 05_progression §6.4; wave 4a, stream 4a-4): the same whole campaign against the
/// same full camp with the fighters alone, with the barracks' ram, with the ram and the workshop's mantlets, and with a ballista too. The
/// engines are put out next to the hero as the workshop puts a finished one out. Category <c>Simulation</c>: run with
/// <c>tools/test.sh --filter FullyQualifiedName~CampaignEnginesStandTests</c>.
/// </summary>
public sealed class CampaignEnginesStandTests(ITestOutputHelper output)
{
    /// <summary>Runs per composition (the combat stream shifted).</summary>
    private const int Seeds = 6;

    /// <summary>The full camp of the first level.</summary>
    private const int FullCamp = 240;

    /// <summary>05_progression P10: a campaign without engines loses at least this share (‰) more soldiers than one with them.</summary>
    private const int MinLossesWithoutEnginesPermille = 1300;

    private sealed record Row(string Name, int Taken, int Soldiers, int Engines, int Went, int Slain, int Gold, int Goods);

    private Row Play(string name, int garrison, int rams, int mantlets, int ballistas)
    {
        var outcomes = new List<CampaignStandOutcome>();
        for (int seed = 0; seed < Seeds; seed++)
        {
            outcomes.Add(new CampaignStand(CampaignStandTactic.Storm, seed, guards: 6, archers: 2, garrisonPoints: garrison, rams: rams, mantlets: mantlets, ballistas: ballistas).Run());
        }

        var row = new Row(name, outcomes.Count(o => o.Taken), outcomes.Sum(o => o.SoldiersLost), outcomes.Sum(o => o.EnginesLost), outcomes.Sum(o => o.Report.Out),
            outcomes.Sum(o => o.Report.Slain), outcomes.Sum(o => o.Report.Gold), outcomes.Sum(o => o.Report.Goods));
        output.WriteLine($"{garrison} points, {name,-28}: taken {row.Taken}/{Seeds}, soldiers lost {row.Soldiers}, engines lost {row.Engines}, went {row.Went}, "
            + $"slain {row.Slain}, gold {row.Gold}, goods {row.Goods}, outcomes {string.Join(" ", outcomes.Select(o => o.Report.Outcome))}");
        return row;
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Category", "Simulation")]
    public void TheEnginesTakeAFullCampThatTheFightersAloneDoNotAndCostFewerLives()
    {
        Row none = Play("fighters alone", FullCamp, 0, 0, 0);
        Row ram = Play("ram", FullCamp, 1, 0, 0);
        Row full = Play("ram + 2 mantlets + ballista", FullCamp, 1, 2, 1);

        Assert.True(none.Taken < ram.Taken, "the ram changes nothing for a full camp");
        Assert.True(full.Taken * 2 >= Seeds, $"the engines take the full camp in {full.Taken} of {Seeds}");
        Assert.True(none.Soldiers * 1000 >= full.Soldiers * MinLossesWithoutEnginesPermille,
            $"without engines {none.Soldiers} soldiers fell, with them {full.Soldiers}: the engines are no use");
    }

    /// <summary>
    /// The mantlet in a whole campaign: two of them next to the ram must not make the storm cost more soldiers than the ram alone (they are
    /// the point of the shield against the archers of the walls). RED on 22.11.2026 (stream 4a-4): 29 soldiers fell with them against 16 with
    /// the ram alone over six runs; see PROGRESS-4a-notes (W4A4-3). Green since stream 6-M (the mantlet is the shooters' shield, not a crew
    /// of the gate): 19 against 21.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Category", "Simulation")]
    public void TwoMantletsNextToTheRamDoNotMakeTheStormCostMoreSoldiers()
    {
        Row ram = Play("ram", FullCamp, 1, 0, 0);
        Row mantlets = Play("ram + 2 mantlets", FullCamp, 1, 2, 0);
        Assert.True(mantlets.Soldiers <= ram.Soldiers, $"with two mantlets {mantlets.Soldiers} soldiers fell, with the ram alone {ram.Soldiers}");
    }
}
