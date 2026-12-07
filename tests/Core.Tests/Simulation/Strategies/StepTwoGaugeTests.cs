using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Core.Sim;
using Core.Tests.Content;

namespace Core.Tests.Sim.Strategies;

/// <summary>
/// Concept rework step 2, wave 2.0 «Мерка» (STEP2-PLAN.md row 27, STEP2-GAUGE.md): the quick gauge of the five metrics the cuts of step 2
/// are measured by — the novice's town day, the idle residents, the raids repelled, the decisions per hour and the wait between the goals
/// (the clicks, metric 4, are the Godot smoke's). <see cref="StepTwoGauge.Strategies"/> play the map 512 for 30 days on four seeds, normal,
/// four runs at once; the full profile (<c>GAUGE_FULL=1</c>: the map 2048, 90 days) is for the night. The runs take a minute or more, so
/// they run only with <c>GAUGE=1</c> (tools/analysis/gauge.sh); without it the test is skipped. Category <c>Gauge</c>.
/// Step 2 wave 2.8 (STEP2-PLAN.md row 27): these metrics replace the ladder's P1–P14 of the night audit (<see cref="DesignAuditTests"/>, now
/// the invariants of the checked bots and a journal of the exploits); what a player has to learn — keys, commands, windows — is
/// <see cref="Architecture.KnowledgeGaugeTests"/>, the clicks are the smoke's <c>ClickGauge</c>.
/// </summary>
/// <remarks>
/// Environment: <c>GAUGE_SEEDS</c> (default 1001,2002,3003,4004), <c>GAUGE_PARALLEL</c> (runs at once, default 4), <c>GAUGE_OUT</c>
/// (default docs/audit/gauge/quick or docs/audit/gauge/full), <c>GAUGE_SIZE</c> and <c>GAUGE_DAYS</c> (override the profile's map and days:
/// a run so changed is reported, its bounds are not checked).
/// </remarks>
[Trait("Category", "Gauge")]
public sealed class StepTwoGaugeTests(ITestOutputHelper output)
{
    public const string Variable = "GAUGE";

    private static string Env(string name, string fallback) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : fallback;

    [Fact]
    [Trait("Req", "NFR-04")]
    public void TheFiveMetricsStayWithinTheirBoundsOfTheMeasureBefore()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable(Variable) == "1", $"The gauge runs only with {Variable}=1 (tools/analysis/gauge.sh).");
        bool full = StepTwoGaugeThresholds.FullProfile;
        string profile = full ? "full" : "quick";
        int size = int.Parse(Env("GAUGE_SIZE", full ? "2048" : "512"), CultureInfo.InvariantCulture);
        int days = int.Parse(Env("GAUGE_DAYS", full ? "90" : "30"), CultureInfo.InvariantCulture);
        bool standard = size == (full ? 2048 : 512) && days == (full ? 90 : 30);
        ulong[] seeds = [.. Env("GAUGE_SEEDS", "1001,2002,3003,4004").Split(',').Select(s => ulong.Parse(s.Trim(), CultureInfo.InvariantCulture))];
        int parallel = int.Parse(Env("GAUGE_PARALLEL", "4"), CultureInfo.InvariantCulture);
        string outDir = Path.Combine(TestPaths.Root, Env("GAUGE_OUT", Path.Combine("docs", "audit", "gauge", profile)));

        var jobs = StepTwoGauge.Played.SelectMany(name => seeds.Select(seed => (Entry: StrategyCatalog.All.Single(e => e.Name == name), Seed: seed))).ToList();
        var runs = new ConcurrentBag<AuditRun>();
        var clock = Stopwatch.StartNew();
        Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = parallel }, job =>
        {
            AuditRun run = StrategyRunner.Run(job.Entry, job.Seed, size, Difficulty.Normal, days);
            AuditReport.WriteRun(run, outDir);
            runs.Add(run);
        });
        clock.Stop();
        AuditReport.WriteSummaries(outDir);

        AuditRun[] all = [.. runs.OrderBy(r => r.Key, StringComparer.Ordinal)];
        List<GaugeValue> values = StepTwoGauge.Measure(all);
        Func<GaugeValue, GaugeLimit?> limitOf = v => standard ? StepTwoGaugeThresholds.Of(v) : null;
        string title = string.Create(CultureInfo.InvariantCulture,
            $"Gauge {profile}: map {size}, {days} days, seeds {string.Join(' ', seeds)}, normal; {clock.Elapsed.TotalSeconds:0} s at {parallel} at once");
        File.WriteAllText(Path.Combine(outDir, "gauge.md"), StepTwoGauge.Markdown(values, limitOf, title));
        File.WriteAllText(Path.Combine(outDir, "gauge.csv"), StepTwoGauge.Csv(values, limitOf));
        output.WriteLine(title);
        foreach (GaugeValue v in values)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{v.Metric} {v.Strategy}: {v.Value:0.#} ({limitOf(v)?.Describe() ?? "no bound"}) — {v.Detail}"));
        }

        Assert.All(all, r => Assert.True(r.Bugs.Count == 0, $"{r.Key}: {r.Bugs.Count} bugs ({(r.Bugs.Count > 0 ? r.Bugs[0].Kind + ": " + r.Bugs[0].Message : string.Empty)})"));
        Assert.Equal(StepTwoGaugeThresholds.Limits.Length, values.Count(v => StepTwoGaugeThresholds.Of(v) is not null));
        List<string> broken = [.. values.Where(v => limitOf(v) is { } l && !l.Holds(v.Value))
            .Select(v => string.Create(CultureInfo.InvariantCulture, $"{v.Metric} {v.Strategy}: {v.Value:0.#}, the bound {limitOf(v)!.Describe()} ({v.Detail})"))];
        Assert.True(broken.Count == 0, "The gauge of step 2 left its bounds:\n" + string.Join("\n", broken));
    }

    [Fact]
    public void TheMetricsReadTheRunsAsDocumented()
    {
        // Two short runs made by hand: the novice becomes a town on day 2.5 of 3, the design never; the decisions count from day 12 only.
        static AuditDay Day(long idle, long laborers, long decisions, long ended, long repelled, long gap, long population) => new(
        [
            ("idle_real_permille", idle.ToString(CultureInfo.InvariantCulture)), ("idle_laborer_permille", laborers.ToString(CultureInfo.InvariantCulture)),
            ("decisions", decisions.ToString(CultureInfo.InvariantCulture)), ("raids_ended", ended.ToString(CultureInfo.InvariantCulture)),
            ("raids_repelled", repelled.ToString(CultureInfo.InvariantCulture)), ("goal_gap_max_12_60", gap.ToString(CultureInfo.InvariantCulture)),
            ("population", population.ToString(CultureInfo.InvariantCulture)),
        ]);

        // The residents grow to 40 on day 10 and fall to 23 by the last day: the metric reads the last day, not the peak.
        List<AuditDay> rows = [.. Enumerable.Range(0, 14).Select(i => Day(200, 100, i < StepTwoGauge.LateFromDay ? 50 : 3, i / 6, i / 13, AuditRun.TicksPerDay * 2,
            i <= 10 ? 4 * i : 40 - (6 * (i - 10)) + 1))];
        AuditRun Run(string strategy, Dictionary<string, long> milestones) =>
            new(strategy, 1001, Difficulty.Normal, rows.Count, rows, milestones, [], [], [], new Dictionary<string, long>(), [], 0);

        AuditRun novice = Run("novice_hints", new Dictionary<string, long> { ["town"] = AuditRun.TicksPerDay * 5 / 2 });
        AuditRun design = Run("design", []);
        List<GaugeValue> values = StepTwoGauge.Measure([novice, design]);

        double Of(string metric, string strategy) => values.Single(v => v.Metric == metric && v.Strategy == strategy).Value;
        Assert.Equal(2.5, Of(StepTwoGauge.TownDay, "novice_hints"), 3);
        Assert.Equal(1, Of(StepTwoGauge.TownSeeds, "novice_hints"));
        Assert.Equal(23, Of(StepTwoGauge.NovicePopulation, "novice_hints"), 3);
        Assert.DoesNotContain(values, v => v.Metric == StepTwoGauge.TownDay && v.Strategy == "design");
        Assert.DoesNotContain(values, v => v.Metric == StepTwoGauge.NovicePopulation && v.Strategy == "design");
        Assert.Equal(14, StepTwoGauge.TownDayOf(design));
        Assert.Equal(200, Of(StepTwoGauge.Idle, "design"), 3);
        Assert.Equal(100, Of(StepTwoGauge.LaborerIdle, "novice_hints"), 3);
        Assert.Equal(500, Of(StepTwoGauge.Repelled, "design"), 3); // one of the two raids ended
        Assert.Equal(3 * 60.0 / StepTwoGauge.MinutesPerDayAtX1, Of(StepTwoGauge.DecisionsPerHour, "novice_hints"), 3);
        Assert.Equal(2, Of(StepTwoGauge.GoalGap, "design"), 3);
        Assert.Equal(15, StepTwoGauge.MinutesPerDayAtX1);

        // The bounds: a ceiling holds at its value and breaks above it, a floor the other way round.
        var ceiling = new GaugeLimit("m", "s", Ceiling: true, Quick: 10, Full: 10);
        var floor = new GaugeLimit("m", "s", Ceiling: false, Quick: 10, Full: 10);
        Assert.True(ceiling.Holds(10) && !ceiling.Holds(10.5) && floor.Holds(10) && !floor.Holds(9.5));
        Assert.Contains("| town_day | novice_hints | 2.5 |", StepTwoGauge.Markdown(values, StepTwoGaugeThresholds.Of, "t"), StringComparison.Ordinal);
        Assert.StartsWith("metric,strategy,value,bound,ok,seeds\n", StepTwoGauge.Csv(values, StepTwoGaugeThresholds.Of), StringComparison.Ordinal);
    }

    [Fact]
    public void TheWorthAgainstMaxPopAndTheGoldAreReadFromTheLastDay()
    {
        static AuditRun Run(string strategy, ulong seed, long worth, long gold)
        {
            // The columns every gauge bot is measured by (step 3a wave 3а.3б: without them Measure threw before it reached the worth).
            (string, string)[] rest = [("idle_real_permille", "0"), ("idle_laborer_permille", "0"), ("decisions", "0"), ("raids_ended", "0"), ("raids_repelled", "0"),
                ("goal_gap_max_12_60", "0")];
            var rows = new List<AuditDay>
            {
                new([("gold", "1"), ("net_worth", "1"), .. rest]),
                new([("gold", gold.ToString(CultureInfo.InvariantCulture)), ("net_worth", worth.ToString(CultureInfo.InvariantCulture)), .. rest]),
            };
            return new AuditRun(strategy, seed, Difficulty.Normal, rows.Count, rows, new Dictionary<string, long>(), [], [], [], new Dictionary<string, long>(), [], 0);
        }

        // Pair 1001: 900 against 1000, pair 2002: 600 against 1000 — the sum, not the mean of the shares: 1500 against 2000.
        List<GaugeValue> values = StepTwoGauge.Measure(
            [Run("design", 1001, 900, 100), Run("design", 2002, 600, 300), Run("max_pop", 1001, 1000, 5000), Run("max_pop", 2002, 1000, 5000)]);
        Assert.Equal(750, values.Single(v => v.Metric == StepTwoGauge.WorthVsMaxPop).Value, 3);
        Assert.Equal(200, values.Single(v => v.Metric == StepTwoGauge.DesignGold).Value, 3);
        Assert.DoesNotContain(values, v => v.Strategy == "max_pop");

        // Without its yardstick design gets no worth share (the gold needs none).
        List<GaugeValue> alone = StepTwoGauge.Measure([Run("design", 1001, 900, 100)]);
        Assert.DoesNotContain(alone, v => v.Metric == StepTwoGauge.WorthVsMaxPop);
        Assert.Contains(alone, v => v.Metric == StepTwoGauge.DesignGold);
    }

    [Fact]
    public void EveryMetricOfEveryGaugeBotHasOneBound()
    {
        foreach (GaugeLimit limit in StepTwoGaugeThresholds.Limits)
        {
            Assert.Contains(limit.Strategy, StepTwoGauge.Strategies);
            Assert.Single(StepTwoGaugeThresholds.Limits, l => l.Metric == limit.Metric && l.Strategy == limit.Strategy);
        }

        string[] perStrategy = [StepTwoGauge.Idle, StepTwoGauge.LaborerIdle, StepTwoGauge.Repelled, StepTwoGauge.DecisionsPerHour, StepTwoGauge.GoalGap];
        foreach (string strategy in StepTwoGauge.Strategies)
        {
            Assert.All(perStrategy, m => Assert.Contains(StepTwoGaugeThresholds.Limits, l => l.Metric == m && l.Strategy == strategy));
        }

        Assert.Contains(StepTwoGaugeThresholds.Limits, l => l.Metric == StepTwoGauge.TownDay && l.Strategy == "novice_hints");

        // Step 3a wave 3а.3б (AX14): the novice's residents at the end are a floor, so a novice who loses his town later shows.
        Assert.Contains(StepTwoGaugeThresholds.Limits, l => l.Metric == StepTwoGauge.NovicePopulation && l.Strategy == "novice_hints" && !l.Ceiling);
    }
}
