using System.Collections.Concurrent;
using System.Globalization;
using Core.Sim;
using Core.Tests.Content;

namespace Core.Tests.Sim.Strategies;

/// <summary>
/// The design audit's bot playtests (stage 1A, docs/audit/sim_report.md): every strategy of <see cref="StrategyCatalog"/>
/// plays new games (the hero alone, empty backpack) on several seeds and difficulties through the player's commands only,
/// the daily metrics go to docs/audit/sim/, and the obvious design invariants of <see cref="DesignAuditThresholds"/> are
/// checked. The runs take minutes, so they run only with <c>DESIGN_AUDIT=1</c> (tools/analysis/design-audit.sh); without
/// it every test here is skipped, in the plain test run and in CI alike. Category <c>DesignAudit</c>.
/// </summary>
/// <remarks>
/// Environment: <c>DESIGN_AUDIT_STRATEGIES</c> (comma separated names; all by default), <c>DESIGN_AUDIT_SEEDS</c> (default
/// 1001,2002,3003,4004), <c>DESIGN_AUDIT_DAYS</c> (default 60), <c>DESIGN_AUDIT_SIZE</c> (map side, default 512),
/// <c>DESIGN_AUDIT_DIFFICULTY</c> (normal, hard, peaceful or <c>all</c> for each strategy's own list; default all),
/// <c>DESIGN_AUDIT_PARALLEL</c> (runs at once, default 4), <c>DESIGN_AUDIT_OUT</c> (default docs/audit/sim).
/// </remarks>
[Trait("Category", "DesignAudit")]
public sealed class DesignAuditTests(ITestOutputHelper output)
{
    public const string Variable = "DESIGN_AUDIT";

    private static string Env(string name, string fallback) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : fallback;

    private static void SkipUnlessAsked() =>
        Assert.SkipUnless(Environment.GetEnvironmentVariable(Variable) == "1", $"Design audit runs only with {Variable}=1 (tools/analysis/design-audit.sh).");

    private static string OutDir => Path.Combine(TestPaths.Root, Env("DESIGN_AUDIT_OUT", Path.Combine("docs", "audit", "sim")));

    [Fact]
    public void TheStrategiesPlayNewGamesAndKeepTheDesignInvariants()
    {
        SkipUnlessAsked();
        IReadOnlyList<StrategyEntry> entries = StrategyCatalog.Select(Environment.GetEnvironmentVariable("DESIGN_AUDIT_STRATEGIES"));
        ulong[] seeds = [.. Env("DESIGN_AUDIT_SEEDS", "1001,2002,3003,4004").Split(',').Select(s => ulong.Parse(s.Trim(), CultureInfo.InvariantCulture))];
        int days = int.Parse(Env("DESIGN_AUDIT_DAYS", "60"), CultureInfo.InvariantCulture);
        int size = int.Parse(Env("DESIGN_AUDIT_SIZE", "512"), CultureInfo.InvariantCulture);
        string difficulty = Env("DESIGN_AUDIT_DIFFICULTY", "all");
        int parallel = int.Parse(Env("DESIGN_AUDIT_PARALLEL", "4"), CultureInfo.InvariantCulture);
        var jobs = new List<(StrategyEntry Entry, ulong Seed, Difficulty Difficulty)>();
        foreach (StrategyEntry entry in entries)
        {
            IEnumerable<Difficulty> list = difficulty == "all" ? entry.Difficulties
                : DifficultyNames.TryParse(difficulty, out Difficulty one) ? [one] : entry.Difficulties;
            foreach (Difficulty d in list)
            {
                foreach (ulong seed in seeds)
                {
                    jobs.Add((entry, seed, d));
                }
            }
        }

        Assert.NotEmpty(jobs);
        var runs = new ConcurrentBag<AuditRun>();
        Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = parallel }, job =>
        {
            AuditRun run = StrategyRunner.Run(job.Entry, job.Seed, size, job.Difficulty, days);
            AuditReport.WriteRun(run, OutDir);
            runs.Add(run);
        });

        AuditReport.WriteSummaries(OutDir);
        foreach (AuditRun run in runs.OrderBy(r => r.Key, StringComparer.Ordinal))
        {
            AuditDay last = run.Last;
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{run.Key}: {run.Seconds:F1} s, day {last.Get("day")}, pop {last.Get("population")}, era {last.Get("era")}, worth {last.Get("net_worth")}, gold {last.Get("gold")}, buildings {last.Get("buildings")}, bugs {run.Bugs.Count}"));
            foreach (AuditBug bug in run.Bugs)
            {
                output.WriteLine($"  BUG {bug.Kind} at tick {bug.Tick}: {bug.Message}");
            }
        }

        CheckThresholds([.. runs]);
    }

    /// <summary>
    /// A trace of one run for debugging a strategy: <c>DESIGN_AUDIT_TRACE=strategy:seed:fromDay:toDay[:difficulty]</c> prints the
    /// hero, the own raid's party and its members, the alarm and the raids every decision of those days.
    /// </summary>
    [Fact]
    public void TraceOneRun()
    {
        SkipUnlessAsked();
        string[] spec = Env("DESIGN_AUDIT_TRACE", string.Empty).Split(':');
        Assert.SkipWhen(spec.Length < 4, "Set DESIGN_AUDIT_TRACE=strategy:seed:fromDay:toDay[:difficulty].");
        StrategyEntry entry = StrategyCatalog.All.Single(e => e.Name == spec[0]);
        ulong seed = ulong.Parse(spec[1], CultureInfo.InvariantCulture);
        int from = int.Parse(spec[2], CultureInfo.InvariantCulture);
        int to = int.Parse(spec[3], CultureInfo.InvariantCulture);
        Difficulty difficulty = spec.Length > 4 && DifficultyNames.TryParse(spec[4], out Difficulty d) ? d : Difficulty.Normal;
        StrategyRunner.Run(entry, seed, int.Parse(Env("DESIGN_AUDIT_SIZE", "512"), CultureInfo.InvariantCulture), difficulty, to, bot =>
        {
            if (bot.Day < from)
            {
                return;
            }

            GameWorld world = bot.World;
            string party = Core.Raids.PlayerRaidRules.TryGetParty(world, out Core.Factions.PartyRecord p) ? $"{p.State} target {p.Target}" : "-";
            string members = string.Join(' ', Core.Raids.PlayerRaidRules.Members(world).Select(m =>
                bot.Sim.Positions.TryGet(m, out Core.Entities.Position pos) ? $"{m.Index}@{pos.TileX},{pos.TileY}" : m.Index.ToString(CultureInfo.InvariantCulture)));
            string raids = string.Join(' ', world.Factions.Parties.Select(r => $"{r.Kind}:{r.State}:{r.Target}"));
            (int hx, int hy) = bot.HeroTile;
            string professions = string.Join(' ', world.Residents.Values.ToArray().GroupBy(r => bot.Content.Get(r.Profession).Id + "/" + r.State)
                .Select(g => g.Key + ":" + g.Count().ToString(CultureInfo.InvariantCulture)));
            string killed = string.Join(' ', world.ResidentEvents.Where(e => e.Kind == Core.Residents.ResidentEventKind.Killed && e.Tick > bot.Tick - StrategyRunner.DecisionTicks)
                .Select(e => e.Profession + "@" + e.X.ToString(CultureInfo.InvariantCulture) + "," + e.Y.ToString(CultureInfo.InvariantCulture)));
            output.WriteLine($"   residents {professions} | killed {killed} | call {world.Combat.Alarm.CallToArms}");
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"t{bot.Tick} d{bot.Tick / (double)bot.TicksPerDay:0.00} hero {hx},{hy} {bot.Hero.Activity} hp {world.Combatants.Get(world.HeroEntity).Hp} task {bot.Task} goal {bot.Goal} last {bot.Hero.LastOrder} | party {party} | {members} | alarm {bot.AlarmOn} | parties {raids} | fighters {bot.Fighters().Count}"));
        });
    }

    [Fact]
    public void TheSummariesAreRebuiltFromTheRunFiles()
    {
        SkipUnlessAsked();
        AuditReport.WriteSummaries(OutDir);
        Assert.True(File.Exists(Path.Combine(OutDir, "summary.csv")), "No run files to summarize.");
    }

    // The invariants and the goals (DesignAuditThresholds); the failures are listed together.
    private void CheckThresholds(IReadOnlyList<AuditRun> runs)
    {
        var failures = new List<string>();
        var goals = new List<string>();
        foreach (AuditRun run in runs)
        {
            if (run.Bugs.Count > DesignAuditThresholds.MaxBugsPerRun)
            {
                failures.Add($"{run.Key}: {run.Bugs.Count} bugs ({run.Bugs[0].Kind}: {run.Bugs[0].Message})");
            }

            if (run.Strategy == "idle" && run.Last.Long("population") > DesignAuditThresholds.IdleMaxPopulation)
            {
                failures.Add($"{run.Key}: doing nothing brought {run.Last.Get("population")} residents");
            }

            if (run.Strategy != "design")
            {
                continue;
            }

            if (run.DayOf("village") is not { } village || village > DesignAuditThresholds.DesignVillageByDay)
            {
                failures.Add($"{run.Key}: village era on day {run.DayOf("village")?.ToString("0.#", CultureInfo.InvariantCulture) ?? "never"}");
            }

            if (run.Difficulty == Difficulty.Peaceful && run.Rows.Count >= 30 && run.Rows[29].Long("population") < DesignAuditThresholds.DesignPeacefulMinPopulationDay30)
            {
                failures.Add($"{run.Key}: {run.Rows[29].Get("population")} residents on day 30 in peace");
            }

            if (run.Difficulty != Difficulty.Normal)
            {
                continue;
            }

            if (run.Rows.Count >= 30 && run.Rows[29].Long("population") < DesignAuditThresholds.GoalDesignMinPopulationDay30)
            {
                goals.Add($"{run.Key}: {run.Rows[29].Get("population")} residents on day 30");
            }

            long hungry = run.Rows.Sum(r => r.Long("left_hungry"));
            if (hungry > DesignAuditThresholds.GoalDesignMaxHungryDepartures)
            {
                goals.Add($"{run.Key}: {hungry} residents left hungry");
            }

            if (run.Rows.Count >= 60 && run.Last.Long("raids_beaten") < DesignAuditThresholds.GoalDesignRaidsBeaten)
            {
                goals.Add($"{run.Key}: {run.Last.Get("raids_beaten")} of {run.Last.Get("raids_arrived")} raids beaten");
            }

            if (DesignAuditThresholds.GoalDesignPlundersACamp && run.Rows.Count >= 60 && !run.Milestones.ContainsKey("camp_plundered"))
            {
                goals.Add($"{run.Key}: no orc camp plundered");
            }

            if (runs.FirstOrDefault(r => r.Strategy == "max_pop" && r.Seed == run.Seed && r.Difficulty == run.Difficulty) is { } peaceful
                && run.Last.Long("population") * 1000 < peaceful.Last.Long("population") * DesignAuditThresholds.GoalDesignPopulationVsNoArmyPermille)
            {
                goals.Add($"{run.Key}: {run.Last.Get("population")} residents against {peaceful.Last.Get("population")} without any army");
            }

            if (runs.FirstOrDefault(r => r.Strategy == "hero_solo" && r.Seed == run.Seed) is { } solo
                && solo.Last.Long("net_worth") * 1000 > run.Last.Long("net_worth") * DesignAuditThresholds.GoalHeroSoloWorthVsDesignPermille)
            {
                goals.Add($"{run.Key}: the hero alone is worth {solo.Last.Get("net_worth")} against the settlement's {run.Last.Get("net_worth")}");
            }
        }

        foreach (string goal in goals)
        {
            output.WriteLine("GOAL MISSED " + goal);
        }

        bool strict = Environment.GetEnvironmentVariable("DESIGN_AUDIT_STRICT") == "1";
        Assert.True(failures.Count == 0 && (!strict || goals.Count == 0),
            "Design invariants broken:\n" + string.Join("\n", failures) + (strict ? "\nGoals missed:\n" + string.Join("\n", goals) : string.Empty));
    }
}
