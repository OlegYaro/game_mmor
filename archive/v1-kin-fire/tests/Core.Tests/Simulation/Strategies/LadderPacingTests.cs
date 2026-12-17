using System.Globalization;
using Core.Sim;

namespace Core.Tests.Sim.Strategies;

/// <summary>
/// Wave 4b (Г10, 05_progression §6.3 п. 8, critic К1): the quick regression of the ladder's pace on the map the menu offers — one seed, 30 days,
/// <c>design_ladder</c> on a 1024 map (about 15 s). The advisor's line «Дальше» never stands empty in a decision while the party goes on
/// (step 2 wave 2.5: a step of the way or the chronicle's next milestone), the bot plays no bugs, it follows its chain of goals (a village,
/// the first raid beaten, a town) and plays the same game twice. The ladder's metrics P1–P14 of the night audit went in step 2 wave 2.8
/// (the five metrics of <see cref="StepTwoGaugeTests"/> replace them); this test keeps the advisor's line, which was P5.
/// Category <c>Simulation</c>: <c>tools/test.sh --filter Category=Simulation</c>.
/// </summary>
public sealed class LadderPacingTests(ITestOutputHelper output)
{
    private const int Size = 1024;
    private const ulong Seed = 1001;
    private const int Days = 30;

    /// <summary>The decisions in which the advisor shows neither a next step nor a milestone of the chronicle (the party not decided).</summary>
    private const int MaxEmptyNextDecisions = 0;

    /// <summary>The goals of the first month the bot must have done (measured on 24.11.2026: 20 of the 22 goals of the two lines by day 30; the floor is 14).</summary>
    private const int MinGoalsDone = 14;

    private static AuditRun Play(int days) =>
        StrategyRunner.Run(StrategyCatalog.All.Single(e => e.Name == "design_ladder"), Seed, Size, Difficulty.Normal, days);

    [Fact]
    [Trait("Req", "FR-PROG-01")]
    [Trait("Category", "Simulation")]
    public void TheLadderBotFollowsItsChainOfGoalsAndTheMiddleLineNeverStandsEmpty()
    {
        AuditRun run = Play(Days);
        long gapEarly = run.Rows[11].Long("goal_gap_max_0_12");
        long gapLate = run.Last.Long("goal_gap_max_12_60");
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"design_ladder, 1024, seed {Seed}, {Days} days: {run.Last.Get("goals_done")} goals done, the longest wait {gapEarly / (double)AuditRun.TicksPerDay:0.0} days (0–12) and {gapLate / (double)AuditRun.TicksPerDay:0.0} days (12–{Days}), middle line empty in {run.Last.Get("medium_empty")} decisions, the next goal «{run.Last.Get("next_goal")}», era {run.Last.Get("era")}"));
        foreach (string milestone in run.Milestones.Keys.Where(k => k.StartsWith("goal:", StringComparison.Ordinal)).OrderBy(k => run.Milestones[k]))
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  day {run.DayOf(milestone):0.0}: {milestone}"));
        }

        Assert.Empty(run.Bugs);
        Assert.True(run.Last.Long("medium_empty") <= MaxEmptyNextDecisions,
            $"the advisor's line «Дальше» was empty in {run.Last.Get("medium_empty")} decisions");
        Assert.True(run.Last.Long("goals_done") >= MinGoalsDone, $"only {run.Last.Get("goals_done")} goals of the panel done in {Days} days");
        Assert.True(run.DayOf("goal:become_village") is { } village && village <= DesignAuditThresholds.DesignVillageByDay, "a village by day 9");
        Assert.True(run.Milestones.ContainsKey("goal:beat_raid"), "the first raid beaten in a month");
        Assert.True(run.Milestones.ContainsKey("goal:become_town"), "a town in a month");
        // Concept rework 1b (A1-32): «scout_camp» is a plan of the ribbon, shown only with barracks; the bot's own scouting counts.
        Assert.True(run.Milestones.ContainsKey("scout_lodge") && run.Milestones.ContainsKey("camp_scouted"), "a scout lodge and a camp scouted in a month");
    }

    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Category", "Simulation")]
    public void TheLadderBotPlaysTheSameGameTwice()
    {
        AuditRun first = Play(20);
        AuditRun second = Play(20);
        Assert.Equal(first.Rows.Count, second.Rows.Count);
        for (int i = 0; i < first.Rows.Count; i++)
        {
            Assert.True(first.Rows[i].Cells.SequenceEqual(second.Rows[i].Cells), $"day {i}: the two runs differ");
        }
    }
}
