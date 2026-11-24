using Core.Sim;
using Core.Tests.Sim.Strategies;

namespace Core.Tests.War;

/// <summary>
/// The rule-1 test of the engines (06_plan Б13, 05_progression §6.4 P9 «не налог» and P10 «не лишнее»; wave 4a, stream 4a-4): the bot
/// <c>ladder_engines</c> (a siege workshop, two mantlets and a ballista with its campaigns) against <c>ladder_no_engines</c> (the same
/// without the new engines, the ram of the barracks only). P9: the bot without them is worth at least 850 ‰ of the one with them; P10:
/// its campaigns lose at least 30 % more fighters. Category <c>Simulation</c>: run with
/// <c>tools/test.sh --filter FullyQualifiedName~LadderEnginesScenarioTests</c>.
/// </summary>
public sealed class LadderEnginesScenarioTests(ITestOutputHelper output)
{
    /// <summary>Days of the runs (the campaigns start from day 20 but wait for a weak camp: by day 45 and by day 75 alike only seed 4004 had marched).</summary>
    private const int Days = 45;

    /// <summary>P9: the net worth and the residents of the bot without the engines against the one with them (‰).</summary>
    private const int MinWorthPermille = 850;

    /// <summary>P10: the losses of the campaigns of the bot without the engines against the one with them (‰).</summary>
    private const int MinLossesWithoutEnginesPermille = 1300;

    private static readonly ulong[] _seeds = [1001, 2002, 3003, 4004];

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-PROG-01")]
    [Trait("Category", "Simulation")]
    public void TheEnginesAreNoTaxAndNoLuxuryForTheLadder()
    {
        StrategyEntry with = StrategyCatalog.All.Single(e => e.Name == "ladder_engines");
        StrategyEntry without = StrategyCatalog.All.Single(e => e.Name == "ladder_no_engines");
        var withRuns = new AuditRun[_seeds.Length];
        var withoutRuns = new AuditRun[_seeds.Length];
        Parallel.For(0, 2 * _seeds.Length, k =>
        {
            int i = k / 2;
            if (k % 2 == 0)
            {
                withRuns[i] = StrategyRunner.Run(with, _seeds[i], 512, Difficulty.Normal, Days);
            }
            else
            {
                withoutRuns[i] = StrategyRunner.Run(without, _seeds[i], 512, Difficulty.Normal, Days);
            }
        });

        for (int i = 0; i < _seeds.Length; i++)
        {
            output.WriteLine($"seed {_seeds[i]}: with engines worth {withRuns[i].Last.Long("net_worth")}, residents {withRuns[i].Last.Long("population")}, "
                + $"campaigns {withRuns[i].Last.Long("campaigns")}, taken {withRuns[i].Last.Long("campaign_taken")}, lost {withRuns[i].Last.Long("campaign_lost")}, "
                + $"slain {withRuns[i].Last.Long("campaign_slain")}, rams {withRuns[i].Last.Long("rams_built")} | without worth {withoutRuns[i].Last.Long("net_worth")}, "
                + $"residents {withoutRuns[i].Last.Long("population")}, campaigns {withoutRuns[i].Last.Long("campaigns")}, taken {withoutRuns[i].Last.Long("campaign_taken")}, "
                + $"lost {withoutRuns[i].Last.Long("campaign_lost")}, slain {withoutRuns[i].Last.Long("campaign_slain")}");
        }

        Assert.Empty(withRuns.Concat(withoutRuns).SelectMany(r => r.Bugs));
        long worthWith = withRuns.Sum(r => r.Last.Long("net_worth"));
        long worthWithout = withoutRuns.Sum(r => r.Last.Long("net_worth"));
        long peopleWith = withRuns.Sum(r => r.Last.Long("population"));
        long peopleWithout = withoutRuns.Sum(r => r.Last.Long("population"));
        long lostWith = withRuns.Sum(r => r.Last.Long("campaign_lost"));
        long lostWithout = withoutRuns.Sum(r => r.Last.Long("campaign_lost"));
        output.WriteLine($"worth {worthWithout}/{worthWith}, residents {peopleWithout}/{peopleWith}, campaign losses {lostWithout} without against {lostWith} with");

        Assert.True(withRuns.Sum(r => r.Last.Long("campaigns")) > 0, "the bot with engines made no campaign: the stand measures nothing");
        Assert.True(worthWithout * 1000 >= worthWith * MinWorthPermille, $"P9: without the engines {worthWithout} against {worthWith} with them: the engines are a tax");
        Assert.True(peopleWithout * 1000 >= peopleWith * MinWorthPermille, $"P9: without the engines {peopleWithout} residents against {peopleWith}");
        Assert.True(lostWithout * 1000 >= lostWith * MinLossesWithoutEnginesPermille, $"P10: without the engines the campaigns lost {lostWithout}, with them {lostWith}");
    }
}
