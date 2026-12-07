using System.Globalization;
using System.Text;

namespace Core.Tests.Sim.Strategies;

/// <summary>One measured value of the gauge: a metric of one strategy over all the seeds of the run.</summary>
/// <param name="Metric">The metric's id (<see cref="StepTwoGauge"/>).</param>
/// <param name="Strategy">The bot measured.</param>
/// <param name="Value">The value over the seeds (a mean, a share or the worst seed, as the metric says).</param>
/// <param name="Detail">The values seed by seed, for the report.</param>
internal sealed record GaugeValue(string Metric, string Strategy, double Value, string Detail);

/// <summary>
/// Concept rework step 2 «Уборка», wave 2.0 «Мерка» (STEP2-PLAN.md, row 27): the five metrics the cuts of step 2 are measured by,
/// computed from the bot runs of <see cref="StrategyRunner"/>. The clicks (metric 4) are counted by the Godot smoke
/// (<c>NewbieClicksSmoke.Gauge</c>), not here. Every metric reads the daily rows and milestones the runs already keep.
/// </summary>
internal static class StepTwoGauge
{
    /// <summary>The bots of the gauge: the novice who follows the advisor «Что мешает?» only, and the bot that plays by design.</summary>
    public static readonly string[] Strategies = ["novice_hints", "design"];

    /// <summary>
    /// The bot played only to be compared with: <c>max_pop</c>, the settlement without any army, is the yardstick of
    /// <see cref="WorthVsMaxPop"/> (AO14). It has no metrics of its own.
    /// </summary>
    public static readonly string[] Companions = ["max_pop"];

    /// <summary>Every bot the gauge plays: the measured ones and the companions.</summary>
    public static IEnumerable<string> Played => Strategies.Concat(Companions);

    /// <summary>
    /// Metric 6 (wave 2.9, AO14): the worth of design (gold and stock at the goods' base value) over the worth of max_pop on the same seed,
    /// permille, summed over the seeds. Before step 2 the army paid (1.52 on the new yardstick of 274fac16), now it costs (0.89): the floor guards
    /// against the price of the army growing unnoticed. The yardstick is the daily column <c>net_worth</c> of the last day.
    /// </summary>
    public const string WorthVsMaxPop = "worth_vs_max_pop_permille";

    /// <summary>
    /// Metric 7 (wave 2.9, AX28): the gold design holds on the last day, the mean over the seeds. The gold that is not spent at the caravan
    /// (ECO-013, К8) piles up; the ceiling guards against the pile growing unnoticed.
    /// </summary>
    public const string DesignGold = "gold";

    /// <summary>Metric 1: the game day (index) the novice's settlement becomes a town, the mean over the seeds; a seed without a town counts the run's days.</summary>
    public const string TownDay = "town_day";

    /// <summary>Metric 1, its other half: the seeds that became a town at all, of all seeds.</summary>
    public const string TownSeeds = "town_seeds";

    /// <summary>
    /// Metric 8 (step 3a wave 3а.3б, AX14): the novice's residents on the last day of the run, the mean over the seeds (the daily column
    /// <c>population</c>). The other metrics stop at the town, the idle time and the raids; this one catches a novice who loses his town
    /// later — in wave 3а.3 the arc led him into lost campaigns one after another, 20 residents on day 90 instead of 60, and no bound saw it.
    /// </summary>
    public const string NovicePopulation = "population_end";

    /// <summary>
    /// Metric 2: the residents' real idle time — nothing to do, the rest at a stock limit the player set left out, as step 1 measured it —
    /// permille of their time, the mean over the days and the seeds.
    /// </summary>
    public const string Idle = "idle_real_permille";

    /// <summary>Metric 2: the laborers' idle time (part of <see cref="Idle"/>), permille of all residents' time.</summary>
    public const string LaborerIdle = "idle_laborer_permille";

    /// <summary>Metric 3: the raids repelled, permille of the raids that ended, over all seeds together.</summary>
    public const string Repelled = "repelled_permille";

    /// <summary>Metric 5: the player's decisions per real hour at ×1 (a game day is 15 minutes) from day <see cref="LateFromDay"/> on, the mean over the seeds.</summary>
    public const string DecisionsPerHour = "decisions_per_hour";

    /// <summary>
    /// Metric 5: the longest wait between two milestones in the days <see cref="LateFromDay"/>–60, in game days, the worst seed (step 2
    /// wave 2.5: the advisor's prologue problems, steps of the way and arc milestones done; the goals panel's warnings before).
    /// </summary>
    public const string GoalGap = "goal_gap_days";

    /// <summary>The first day (index) of the «middle of the party» the decisions and the waits are measured over.</summary>
    public const int LateFromDay = 12;

    /// <summary>Real minutes of one game day at ×1 (9000 ticks at 10 Hz).</summary>
    public const int MinutesPerDayAtX1 = AuditRun.TicksPerDay / 10 / 60;

    /// <summary>The metrics of every gauge strategy present in <paramref name="runs"/>.</summary>
    public static List<GaugeValue> Measure(IReadOnlyList<AuditRun> runs)
    {
        var values = new List<GaugeValue>();
        foreach (string strategy in Strategies)
        {
            AuditRun[] of = [.. runs.Where(r => r.Strategy == strategy && r.Rows.Count > 0).OrderBy(r => r.Seed)];
            if (of.Length == 0)
            {
                continue;
            }

            string Seeds(Func<AuditRun, double> f) => string.Join(' ', of.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.Seed}:{f(r):0.#}")));

            if (strategy == "novice_hints")
            {
                values.Add(new GaugeValue(TownDay, strategy, of.Average(TownDayOf), Seeds(TownDayOf)));
                values.Add(new GaugeValue(TownSeeds, strategy, of.Count(r => r.DayOf("town") is not null), $"{of.Count(r => r.DayOf("town") is not null)} of {of.Length}"));
                values.Add(new GaugeValue(NovicePopulation, strategy, of.Average(r => (double)r.Last.Long("population")), Seeds(r => r.Last.Long("population"))));
            }

            values.Add(new GaugeValue(Idle, strategy, of.Average(r => MeanOf(r, Idle)), Seeds(r => MeanOf(r, Idle))));
            values.Add(new GaugeValue(LaborerIdle, strategy, of.Average(r => MeanOf(r, LaborerIdle)), Seeds(r => MeanOf(r, LaborerIdle))));
            long ended = of.Sum(r => r.Last.Long("raids_ended"));
            long repelled = of.Sum(r => r.Last.Long("raids_repelled"));
            values.Add(new GaugeValue(Repelled, strategy, ended == 0 ? 1000 : repelled * 1000.0 / ended,
                $"{repelled} of {ended}; " + Seeds(r => r.Last.Long("raids_repelled"))));
            values.Add(new GaugeValue(DecisionsPerHour, strategy, of.Average(DecisionsPerHourOf), Seeds(DecisionsPerHourOf)));
            values.Add(new GaugeValue(GoalGap, strategy, of.Max(GoalGapOf), Seeds(GoalGapOf)));

            if (strategy == "design" && of[0].Rows[0].Cells.Any(c => c.Column == "gold") && of[0].Rows[0].Cells.Any(c => c.Column == "net_worth"))
            {
                values.Add(new GaugeValue(DesignGold, strategy, of.Average(r => (double)r.Last.Long("gold")), Seeds(r => r.Last.Long("gold"))));
                AuditRun[] noArmy = [.. of.Select(r => runs.FirstOrDefault(m => m.Strategy == "max_pop" && m.Seed == r.Seed && m.Rows.Count > 0)).OfType<AuditRun>()];
                if (noArmy.Length == of.Length)
                {
                    long design = of.Sum(r => r.Last.Long("net_worth"));
                    long yardstick = noArmy.Sum(r => r.Last.Long("net_worth"));
                    values.Add(new GaugeValue(WorthVsMaxPop, strategy, yardstick == 0 ? 0 : design * 1000.0 / yardstick,
                        $"{design} against {yardstick}; " + string.Join(' ', of.Select(r => string.Create(CultureInfo.InvariantCulture,
                            $"{r.Seed}:{r.Last.Long("net_worth")}/{noArmy.First(m => m.Seed == r.Seed).Last.Long("net_worth")}")))));
                }
            }
        }

        return values;
    }

    /// <summary>The day the run became a town, or its length when it never did.</summary>
    public static double TownDayOf(AuditRun run) => run.DayOf("town") ?? run.Rows.Count;

    /// <summary>The mean of a daily column over the run.</summary>
    public static double MeanOf(AuditRun run, string column) => run.Rows.Average(r => (double)r.Long(column));

    /// <summary>The decisions per real hour at ×1 over the days from <see cref="LateFromDay"/> on (0 when the run is shorter).</summary>
    public static double DecisionsPerHourOf(AuditRun run)
    {
        AuditDay[] late = [.. run.Rows.Skip(LateFromDay)];
        return late.Length == 0 ? 0 : late.Average(r => (double)r.Long("decisions")) * 60 / MinutesPerDayAtX1;
    }

    /// <summary>The longest wait between two goals done in the days <see cref="LateFromDay"/>–60 of the run, in game days.</summary>
    public static double GoalGapOf(AuditRun run) => run.Last.Long("goal_gap_max_12_60") / (double)AuditRun.TicksPerDay;

    /// <summary>The report table: metric, strategy, value, bound, verdict and the values seed by seed.</summary>
    public static string Markdown(IReadOnlyList<GaugeValue> values, Func<GaugeValue, GaugeLimit?> limitOf, string title)
    {
        var text = new StringBuilder("# ").Append(title).Append("\n\n| metric | strategy | value | bound | ok | seeds |\n|---|---|---|---|---|---|\n");
        foreach (GaugeValue v in values)
        {
            GaugeLimit? limit = limitOf(v);
            text.Append(CultureInfo.InvariantCulture, $"| {v.Metric} | {v.Strategy} | {v.Value:0.#} | {(limit is null ? "-" : limit.Describe())} | {(limit is null ? "-" : limit.Holds(v.Value) ? "yes" : "**no**")} | {v.Detail} |\n");
        }

        return text.ToString();
    }

    /// <summary>The CSV of the values: metric, strategy, value, bound, ok.</summary>
    public static string Csv(IReadOnlyList<GaugeValue> values, Func<GaugeValue, GaugeLimit?> limitOf)
    {
        var text = new StringBuilder("metric,strategy,value,bound,ok,seeds\n");
        foreach (GaugeValue v in values)
        {
            GaugeLimit? limit = limitOf(v);
            text.Append(CultureInfo.InvariantCulture,
                $"{v.Metric},{v.Strategy},{v.Value:0.##},{(limit is null ? "-" : limit.Describe())},{(limit is null ? "-" : limit.Holds(v.Value) ? "1" : "0")},{v.Detail.Replace(',', ';')}\n");
        }

        return text.ToString();
    }
}
