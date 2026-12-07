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
/// not bounded (the novice stays a week behind, AX43). Step 3a, «Доделки»: three probes beside them tell why — <c>novice_trade</c> and
/// <c>novice_steward_trade</c> (the novice who also sells his surplus as design does) and <c>design_steward</c> (design with the steward on
/// «строить»), with the gold sold, the treasury on day 10 and the first day that ends with the town hall's 200 gold.
/// Category <c>Simulation</c>: about a minute and a half.
/// </summary>
[Trait("Category", "Simulation")]
public sealed class StewardComparisonTests(ITestOutputHelper output)
{
    private static readonly ulong[] _seeds = [1001, 2002, 3003, 4004];

    // The gold the town hall II costs (data/buildings/buildings.json, town_hall level 2): what the novice's town waits for (AX43).
    private static int TownHallGold => SimTestData.Real.Buildings.Single(b => b.Id == "town_hall").Levels[1].Cost.Single(c => c.Item == "gold").Count;

    [Fact]
    [Trait("Req", "NFR-04")]
    public void TheNoviceWithTheStewardOnBuildIsMeasuredAgainstDesign()
    {
        string[] bots = ["novice_hints", "novice_steward", "novice_trade", "novice_steward_trade", "design", "design_steward"];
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
        var lines = new List<string>
        {
            "| bot | town day | seeds with a town | idle ‰ | laborers idle ‰ | residents at the end | gold sold | gold on day 10 | day of 200 gold |",
            "|---|---|---|---|---|---|---|---|---|",
        };
        var measured = new Dictionary<string, (double Town, double Idle)>(StringComparer.Ordinal);
        var traded = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (string bot in bots)
        {
            AuditRun[] of = [.. all.Where(r => r.Strategy == bot).OrderBy(r => r.Seed)];
            double town = of.Average(StepTwoGauge.TownDayOf);
            double idle = of.Average(r => StepTwoGauge.MeanOf(r, StepTwoGauge.Idle));
            double laborers = of.Average(r => StepTwoGauge.MeanOf(r, StepTwoGauge.LaborerIdle));
            double residents = of.Average(r => (double)r.Last.Long("population"));
            measured[bot] = (town, idle);
            string seeds = string.Join(" / ", of.Select(r => StepTwoGauge.TownDayOf(r).ToString("0.#", CultureInfo.InvariantCulture)));
            // What the town hall II waits for (step 3a, AX43): its 200 gold. The gold sold to the caravans, the treasury at the end of
            // day 10 (the town's people and prosperity are there by then) and the first day that ends with 200 gold in it.
            double sold = of.Average(r => (double)r.Rows.Sum(d => d.Long("sold_gold")));
            double tenth = of.Average(r => (double)r.Rows[Math.Min(9, r.Rows.Count - 1)].Long("gold"));
            double rich = of.Average(r => (double)(r.Rows.FirstOrDefault(d => d.Long("gold") >= TownHallGold)?.Long("day") ?? r.Rows.Count + 1));
            traded[bot] = sold;
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"| {bot} | {town:0.#} ({seeds}) | {of.Count(r => r.DayOf("town") is not null)} of {of.Length} | {idle:0.#} | {laborers:0.#} | {residents:0.#} | {sold:0} | {tenth:0} | {rich:0.#} |"));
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

        // Step 3a, «Доделки» (AX43): why. The town hall II costs gold (200), and the novice has only the taxes: nothing in the advisor tells
        // him to sell, and the steward does not trade. The probes: the same novice with the steward who also sells what lies above design's
        // reserve has his town on day 12.4 — before design (13.8); without the steward the same sale changes little (20.3 days, 37 gold
        // sold: the plain novice has no surplus). So the gold is what the town waits for, the steward's course makes the surplus, and the
        // sale is the decision that is missing. The probes play no part in the gauge; the two checks below keep the finding honest
        // (a margin of three days and of the seeds' noise: measured 9.1 days and 890 gold against 0).
        Assert.True(traded["novice_steward"] == 0 && traded["novice_hints"] == 0, "the novice sells nothing: " + string.Join("\n", lines));
        Assert.True(measured["novice_steward_trade"].Town <= measured["novice_steward"].Town - 3, string.Join("\n", lines));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"town: novice_steward_trade {measured["novice_steward_trade"].Town:0.#}, novice_trade {measured["novice_trade"].Town:0.#}, design_steward {measured["design_steward"].Town:0.#} days (the probes of AX43)"));
    }
}
