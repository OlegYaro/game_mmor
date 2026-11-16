using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Sim.Strategies;

namespace Core.Tests.War;

/// <summary>
/// Scenario 15 of 03_combat_design §12 «Подчинить всех» (iteration 2, Б20, К5, 06_plan 3b-4): the bot <c>subjugate_all</c> subjugates the
/// orc camps by campaigns and does not hold them (no orders of the neighbours, no released captives, no outpost or soldier at the camps).
/// Its town is worth at most <see cref="MaxWorthOverDesignPermille"/> ‰ of the design's by day <see cref="Days"/> (subjugation is no free
/// lunch); a camp that is not held pays less than its full tribute (the share fades by <c>unheldDecayPermille</c> a day); a subjugated camp
/// whose faction's relation fell below <c>holdRelation</c> would join the Great Horde (the Horde itself is wave 4b). Category
/// <c>Simulation</c>: run with <c>tools/test.sh --filter FullyQualifiedName~SubjugateAllScenarioTests</c>.
/// </summary>
public sealed class SubjugateAllScenarioTests(ITestOutputHelper output)
{
    /// <summary>Days of the runs (03 §12: the audit's 60).</summary>
    private const int Days = 60;

    /// <summary>03 §12: «ценность ≤ design + 10 %».</summary>
    private const int MaxWorthOverDesignPermille = 1100;

    private static readonly ulong[] _seeds = [1001, 2002, 3003, 4004];

    private sealed record CampView(int Id, bool Held, int TributeNow, int Tribute, bool Horde);

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Category", "Simulation")]
    public void SubjugatingEveryCampWithoutHoldingItIsNoFreeLunch()
    {
        StrategyEntry design = StrategyCatalog.All.Single(e => e.Name == "design");
        StrategyEntry all = StrategyCatalog.All.Single(e => e.Name == "subjugate_all");
        var designRuns = new AuditRun[_seeds.Length];
        var allRuns = new AuditRun[_seeds.Length];
        var camps = new List<CampView>[_seeds.Length];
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
                    camps[i] = Subjugated(bot.Sim);
                }
            });
        });

        for (int i = 0; i < _seeds.Length; i++)
        {
            output.WriteLine($"seed {_seeds[i]}: net worth {allRuns[i].Last.Long("net_worth")} (subjugate_all) against {designRuns[i].Last.Long("net_worth")} (design); "
                + $"subjugated {allRuns[i].Last.Long("camps_subjugated")}, tribute gold {allRuns[i].Last.Long("tribute_gold")}, camps on day {Days}: "
                + string.Join("; ", camps[i].Select(c => $"#{c.Id} {(c.Held ? "held" : "not held")} {c.TributeNow}/{c.Tribute} gold a day{(c.Horde ? ", would join the Horde" : string.Empty)}")));
        }

        Assert.All(allRuns, run => Assert.True(run.Last.Long("camps_subjugated") > 0, $"seed {run.Seed}: subjugate_all subjugated no camp in {Days} days"));
        long worthAll = allRuns.Sum(r => r.Last.Long("net_worth"));
        long worthDesign = designRuns.Sum(r => r.Last.Long("net_worth"));
        Assert.True(worthAll * 1000 <= worthDesign * MaxWorthOverDesignPermille,
            $"subjugate_all is worth {worthAll} against the design's {worthDesign}: more than {MaxWorthOverDesignPermille}‰");

        // Without holding the tribute fades: a camp not held on the last day pays less than its full tribute.
        List<CampView> unheld = [.. camps.SelectMany(c => c).Where(c => !c.Held)];
        Assert.NotEmpty(unheld);
        Assert.All(unheld, c => Assert.True(c.TributeNow < c.Tribute, $"camp #{c.Id} is not held and still pays its full tribute {c.Tribute}"));

        // A camp not held is angry (its faction's relation under holdRelation): it would go to the Horde.
        Assert.All(unheld, c => Assert.True(c.Horde, $"camp #{c.Id} is not held but would not join the Horde"));
        Assert.Empty(allRuns.SelectMany(r => r.Bugs));
    }

    // The subjugated camps now: held or not, the tribute they pay a day now and in full, whether they would join the Horde.
    private static List<CampView> Subjugated(Simulation sim) =>
        [.. sim.World!.Factions.Settlements.Where(s => s.IsSubjugated).Select(s => new CampView(s.Id, SubjugationRules.IsHeld(sim, s),
            SubjugationRules.TributeNow(sim, s.Id), SubjugationRules.TributeOf(sim.Content, s), SubjugationRules.JoinsHorde(sim, s.Id)))];
}
