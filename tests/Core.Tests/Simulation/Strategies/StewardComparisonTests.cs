using System.Collections.Concurrent;
using System.Globalization;
using Core.Sim;
using Core.Tests.Content;

namespace Core.Tests.Sim.Strategies;

/// <summary>
/// Step 3a, wave 3а.6 (UX-09 «Староста»): the idea's check — «новичок со старостой должен догнать design по деревне и городу» — as a fact the
/// suite measures. On the quick gauge's profile (map 512, 30 days, the gauge's four seeds, normal) the novice who turns the steward to
/// «строить» (<c>novice_steward</c>) is played beside <c>novice_hints</c> and <c>design</c>; the town's day and the residents' real idle time
/// (the gauge's metrics, <see cref="StepTwoGauge"/>) are written to <c>docs/audit/gauge/steward/steward.md</c> (outside git) and checked:
/// the steward never makes the novice worse, and with it the novice idles no more than design; the town's day against design is written,
/// not bounded (the novice stays a week behind, AX43).
/// Category <c>Simulation</c>: about a minute.
/// </summary>
[Trait("Category", "Simulation")]
public sealed class StewardComparisonTests(ITestOutputHelper output)
{
    private static readonly ulong[] _seeds = [1001, 2002, 3003, 4004];

    [Fact]
    [Trait("Req", "NFR-04")]
    public void TheNoviceWithTheStewardOnBuildIsMeasuredAgainstDesign()
    {
        string[] bots = ["novice_hints", "novice_steward", "design"];
        var jobs = bots.SelectMany(name => _seeds.Select(seed => (Entry: StrategyCatalog.All.Single(e => e.Name == name), Seed: seed))).ToList();
        var runs = new ConcurrentBag<AuditRun>();
        string outDir = Path.Combine(TestPaths.Root, "docs", "audit", "gauge", "steward");
        Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = 4 }, job =>
        {
            AuditRun run = StrategyRunner.Run(job.Entry, job.Seed, 512, Difficulty.Normal, 30);
            AuditReport.WriteRun(run, outDir);
            runs.Add(run);
        });

        AuditRun[] all = [.. runs.OrderBy(r => r.Key, StringComparer.Ordinal)];
        Assert.All(all, r => Assert.True(r.Bugs.Count == 0, $"{r.Key}: {r.Bugs.Count} bugs"));
        var lines = new List<string> { "| bot | town day | seeds with a town | idle ‰ | laborers idle ‰ | residents at the end |", "|---|---|---|---|---|---|" };
        var measured = new Dictionary<string, (double Town, double Idle)>(StringComparer.Ordinal);
        foreach (string bot in bots)
        {
            AuditRun[] of = [.. all.Where(r => r.Strategy == bot).OrderBy(r => r.Seed)];
            double town = of.Average(StepTwoGauge.TownDayOf);
            double idle = of.Average(r => StepTwoGauge.MeanOf(r, StepTwoGauge.Idle));
            double laborers = of.Average(r => StepTwoGauge.MeanOf(r, StepTwoGauge.LaborerIdle));
            double residents = of.Average(r => (double)r.Last.Long("population"));
            measured[bot] = (town, idle);
            string seeds = string.Join(" / ", of.Select(r => StepTwoGauge.TownDayOf(r).ToString("0.#", CultureInfo.InvariantCulture)));
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"| {bot} | {town:0.#} ({seeds}) | {of.Count(r => r.DayOf("town") is not null)} of {of.Length} | {idle:0.#} | {laborers:0.#} | {residents:0.#} |"));
        }

        Directory.CreateDirectory(outDir);
        File.WriteAllText(Path.Combine(outDir, "steward.md"), "# The novice with the steward on «строить» against design (512, 30 days)\n\n" + string.Join("\n", lines) + "\n");
        lines.ForEach(output.WriteLine);

        // The steward on «строить» does not make the novice slower to his town nor idler than the plain novice (a margin of half a day and
        // 10 ‰: the seeds' noise). At the wave (07.12.2026): 21.5 against 21.3 days, 159.3 against 192.2 ‰.
        Assert.True(measured["novice_steward"].Town <= measured["novice_hints"].Town + 0.5, string.Join("\n", lines));
        Assert.True(measured["novice_steward"].Idle <= measured["novice_hints"].Idle + 10, string.Join("\n", lines));

        // Against design: the idle time — no worse (159.3 against 213.3 ‰). The town — the idea's hope does not hold: 21.5 against 13.8 days;
        // the novice's town waits for what the advisor asks (the residents, the town hall's prosperity), not for the routine (AX43). Kept as a
        // measured fact, not as a bound.
        Assert.True(measured["novice_steward"].Idle <= measured["design"].Idle, string.Join("\n", lines));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"town: novice_steward {measured["novice_steward"].Town:0.#} against design {measured["design"].Town:0.#} days (AX43)"));
    }
}
