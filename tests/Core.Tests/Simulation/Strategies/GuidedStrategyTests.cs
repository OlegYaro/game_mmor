using System.Globalization;
using Core.Sim;

namespace Core.Tests.Sim.Strategies;

/// <summary>
/// Wave 1a, the metric of the goals panel (docs/audit/03_plan.md §2.A): a bot that follows only the panel's lines becomes a
/// village on every seed of the audit, no later than day index <see cref="DesignAuditThresholds.NoviceVillageByDay"/> and on
/// average by <see cref="DesignAuditThresholds.NoviceVillageMeanByDay"/>, with nobody homeless or hungry on the way (wave 1b);
/// the panel walks it through the first steps in order. Category Simulation (bot runs, about a minute; tools/test.sh --filter Category=Simulation).
/// </summary>
public sealed class GuidedStrategyTests(ITestOutputHelper output)
{
    private static readonly ulong[] _seeds = [1001, 2002, 3003, 4004];

    [Fact]
    [Trait("Category", "Simulation")]
    public void ANoviceWhoFollowsTheHintsBecomesAVillage()
    {
        StrategyEntry entry = StrategyCatalog.All.Single(e => e.Name == "novice_hints");
        var days = new List<double>();
        foreach (ulong seed in _seeds)
        {
            AuditRun run = StrategyRunner.Run(entry, seed, 512, Difficulty.Normal, DesignAuditThresholds.NoviceVillageByDay + 1);
            Assert.Empty(run.Bugs);
            double? village = run.DayOf("village");
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"seed {seed}: campfire {run.DayOf("campfire"):0.00} house {run.DayOf("house"):0.00} storage {run.DayOf("storage"):0.00} field {run.DayOf("field"):0.00} 1st resident {run.DayOf("resident1"):0.00} village {village:0.00}"));
            Assert.True(village is not null, $"seed {seed}: no village in {DesignAuditThresholds.NoviceVillageByDay + 1} days");
            Assert.True(run.DayOf("campfire") < run.DayOf("house") || run.DayOf("house") is null, $"seed {seed}: the panel did not lead to the fire first");

            // Wave 1b: the quicker arrivals bring nobody without a home and nobody goes hungry on the way.
            Assert.All(run.Rows, r => Assert.True(r.Long("homeless") == 0 && r.Long("days_without_food") == 0,
                $"seed {seed}, day {r.Get("day")}: {r.Get("homeless")} homeless, {r.Get("days_without_food")} days without food"));
            days.Add(village!.Value);
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"village: mean {days.Average():0.00}, worst {days.Max():0.00} (game day index; HUD «день» = index + 1)"));
        Assert.All(days, d => Assert.True((int)d <= DesignAuditThresholds.NoviceVillageByDay, $"village on day {d:0.00}"));
        Assert.True(days.Average() <= DesignAuditThresholds.NoviceVillageMeanByDay, $"village on day {days.Average():0.00} on average");
    }
}
