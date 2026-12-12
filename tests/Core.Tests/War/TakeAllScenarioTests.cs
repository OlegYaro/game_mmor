using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Sim.Strategies;

namespace Core.Tests.War;

/// <summary>
/// Scenario 15 of 03_combat_design §12 «Подчинить всех» (iteration 2, Б20, К5, 06_plan 3b-4; step 4 wave 4.13, A3-21: «Взять всех»): the bot
/// <c>take_all</c> takes the orc camps by campaigns and does nothing more for them (no outpost or soldier at the camps). Its town is worth at most
/// <see cref="MaxWorthOverDesignPermille"/> ‰ of the design's by day <see cref="Days"/> (taking is no free lunch: the clan comes to win each camp
/// back, <see cref="TakeRules"/>). A camp still taken on the last day pays its full income and never joins the Great Horde (the hold and decay of
/// iteration 2 are gone). Category <c>Simulation</c>: run with <c>tools/test.sh --filter FullyQualifiedName~TakeAllScenarioTests</c>.
/// </summary>
public sealed class TakeAllScenarioTests(ITestOutputHelper output)
{
    /// <summary>Days of the runs (03 §12: the audit's 60).</summary>
    private const int Days = 60;

    /// <summary>03 §12: «ценность ≤ design + 10 %».</summary>
    private const int MaxWorthOverDesignPermille = 1100;

    private static readonly ulong[] _seeds = [1001, 2002, 3003, 4004];

    private sealed record CampView(int Id, int IncomeNow, int Income, bool Horde, bool RetakeComing);

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Category", "Simulation")]
    public void TakingEveryCampIsNoFreeLunch()
    {
        StrategyEntry design = StrategyCatalog.All.Single(e => e.Name == "design");
        StrategyEntry all = StrategyCatalog.All.Single(e => e.Name == "take_all");
        var designRuns = new AuditRun[_seeds.Length];
        var allRuns = new AuditRun[_seeds.Length];
        var camps = new List<CampView>[_seeds.Length];
        var retaken = new int[_seeds.Length];
        Parallel.For(0, 2 * _seeds.Length, k =>
        {
            int i = k / 2;
            if (k % 2 == 0)
            {
                designRuns[i] = StrategyRunner.Run(design, _seeds[i], 512, Difficulty.Normal, Days);
                return;
            }

            camps[i] = [];
            allRuns[i] = StrategyRunner.Run(all, _seeds[i], 512, Difficulty.Normal, Days, bot =>
            {
                if (bot.Day >= Days - 1)
                {
                    camps[i] = Taken(bot.Sim);
                    retaken[i] = bot.Sim.World!.FactionEvents.Count(e => e.Kind == FactionEventKind.CampRetaken);
                }
            });
        });

        for (int i = 0; i < _seeds.Length; i++)
        {
            output.WriteLine($"seed {_seeds[i]}: net worth {allRuns[i].Last.Long("net_worth")} (take_all) against {designRuns[i].Last.Long("net_worth")} (design); "
                + $"taken {allRuns[i].Last.Long("camps_subjugated")}, income gold {allRuns[i].Last.Long("tribute_gold")}, won back by the clans (recent events) {retaken[i]}, "
                + $"camps on day {Days}: "
                + string.Join("; ", camps[i].Select(c => $"#{c.Id} {c.IncomeNow}/{c.Income} gold a day{(c.Horde ? ", would join the Horde" : string.Empty)}{(c.RetakeComing ? ", retake coming" : string.Empty)}")));
        }

        Assert.All(allRuns, run => Assert.True(run.Last.Long("camps_subjugated") > 0, $"seed {run.Seed}: take_all took no camp in {Days} days"));
        long worthAll = allRuns.Sum(r => r.Last.Long("net_worth"));
        long worthDesign = designRuns.Sum(r => r.Last.Long("net_worth"));
        Assert.True(worthAll * 1000 <= worthDesign * MaxWorthOverDesignPermille,
            $"take_all is worth {worthAll} against the design's {worthDesign}: more than {MaxWorthOverDesignPermille}‰");

        // A camp still taken pays in full and never joins the Horde.
        List<CampView> taken = [.. camps.SelectMany(c => c)];
        Assert.All(taken, c => Assert.Equal(c.Income, c.IncomeNow));
        Assert.All(taken, c => Assert.False(c.Horde, $"camp #{c.Id} is taken but would join the Horde"));
        Assert.Empty(allRuns.SelectMany(r => r.Bugs));
    }

    // The taken camps now: the income they pay a day now and in full, whether they would join the Horde, whether the clan comes for them.
    private static List<CampView> Taken(Simulation sim) =>
        [.. sim.World!.Factions.Settlements.Where(s => s.IsSubjugated).Select(s => new CampView(s.Id, TakeRules.IncomeNow(sim, s.Id),
            TakeRules.IncomeOf(sim.Content, s), HordeRules.Joiners(sim, s.Faction).Contains(s.Id), TakeRules.RetakeComing(sim.World!, s.Id)))];
}
