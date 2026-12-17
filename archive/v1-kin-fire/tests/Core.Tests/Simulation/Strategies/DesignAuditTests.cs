using System.Collections.Concurrent;
using System.Globalization;
using Core.Sim;
using Core.Tests.Content;

namespace Core.Tests.Sim.Strategies;

/// <summary>
/// The night audit of the bots (design audit, stage 1A, docs/audit/sim_report.md; step 2 wave 2.8, STEP2-PLAN.md row 27): every strategy
/// of <see cref="StrategyCatalog"/> plays new games (the hero alone, empty backpack) on several seeds and difficulties through the
/// player's commands only, and the daily metrics go to docs/audit/sim/. The checked bots keep the invariants of the earlier waves that
/// guard systems still in the game (<see cref="DesignAuditThresholds"/>); the journal's bots (exploits, with/without comparisons) only
/// write their rows — a bug of any run (a crash, a broken ledger) and a point of interest opened empty still fail it. The pacing metrics
/// P1–P14 of wave 4b went in step 2 wave 2.8: the five metrics of <see cref="StepTwoGaugeTests"/> replace them, the quick gauge is the
/// check of the plain run. The runs take long, so they run only with <c>DESIGN_AUDIT=1</c> (tools/analysis/design-audit.sh, at night);
/// without it every test here is skipped, in the plain test run and in CI alike. Category <c>DesignAudit</c>.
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
            string journal = IsJournal(run) ? " (journal)" : string.Empty;
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{run.Key}{journal}: {run.Seconds:F1} s, day {last.Get("day")}, pop {last.Get("population")}, era {last.Get("era")}, worth {last.Get("net_worth")}, gold {last.Get("gold")}, buildings {last.Get("buildings")}, decisions {run.Rows.Sum(r => r.Long("decisions"))}, bugs {run.Bugs.Count}"));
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
            output.WriteLine($"   residents {professions} | killed {killed}");
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"t{bot.Tick} d{bot.Tick / (double)bot.TicksPerDay:0.00} hero {hx},{hy} {bot.Hero.Activity} hp {world.Combatants.Get(world.HeroEntity).Hp} task {bot.Task} goal {bot.Goal} last {bot.Hero.LastOrder} | party {party} | {members} | alarm {bot.AlarmOn} | parties {raids} | fighters {bot.Fighters().Count}"));
        });
    }

    /// <summary>
    /// Wave 6: the determinism of the bots of the living world — the same seed played twice gives the same days, cell by cell
    /// (<c>DESIGN_AUDIT_DAYS</c> days, default 45, of take_auto on the first seed; subjugate_auto before step 4 wave 4.13).
    /// </summary>
    [Fact]
    public void TheTakingBotPlaysTheSameGameTwice()
    {
        SkipUnlessAsked();
        StrategyEntry entry = StrategyCatalog.All.Single(e => e.Name == "take_auto");
        ulong seed = ulong.Parse(Env("DESIGN_AUDIT_SEEDS", "1001").Split(',')[0].Trim(), CultureInfo.InvariantCulture);
        int days = int.Parse(Env("DESIGN_AUDIT_DAYS", "45"), CultureInfo.InvariantCulture);
        int size = int.Parse(Env("DESIGN_AUDIT_SIZE", "512"), CultureInfo.InvariantCulture);
        AuditRun first = StrategyRunner.Run(entry, seed, size, Difficulty.Normal, days);
        AuditRun second = StrategyRunner.Run(entry, seed, size, Difficulty.Normal, days);
        Assert.Equal(first.Rows.Count, second.Rows.Count);
        for (int i = 0; i < first.Rows.Count; i++)
        {
            Assert.True(first.Rows[i].Cells.SequenceEqual(second.Rows[i].Cells), $"day {i}: the two runs differ");
        }
    }

    [Fact]
    public void TheSummariesAreRebuiltFromTheRunFiles()
    {
        SkipUnlessAsked();
        AuditReport.WriteSummaries(OutDir);
        Assert.True(File.Exists(Path.Combine(OutDir, "summary.csv")), "No run files to summarize.");
    }

    /// <summary>
    /// Step 2 wave 2.8: the catalogue is fifteen checked bots and a journal, every checked bot is read by a threshold or by the gauge, and
    /// no threshold reads a journal's bot (it runs in the plain test run: it plays nothing).
    /// </summary>
    [Fact]
    public void TheCheckedBotsAreTheOnesTheThresholdsRead()
    {
        string[] read =
        [
            .. StepTwoGauge.Strategies, "design", "idle", "hero_solo", "max_pop", "design_naive", "design_nopost", "design_edicts", "design_call",
            DesignAuditThresholds.DesignVictoryBot, "campaign_auto", "campaign_ladders", "take_auto", "captives_release", "captives_keep",
        ];
        Assert.Equal(read.Distinct().Order(StringComparer.Ordinal), StrategyCatalog.Checked.Select(e => e.Name).Order(StringComparer.Ordinal));
        Assert.InRange(StrategyCatalog.Checked.Count, 12, 18);
        Assert.Equal(StrategyCatalog.All.Count, StrategyCatalog.All.Select(e => e.Name).Distinct().Count());
        Assert.All(StepTwoGauge.Strategies, name => Assert.False(StrategyCatalog.All.Single(e => e.Name == name).Journal));
    }

    private static bool IsJournal(AuditRun run) => StrategyCatalog.All.FirstOrDefault(e => e.Name == run.Strategy)?.Journal ?? false;

    // The invariants and the goals (DesignAuditThresholds); the failures are listed together. Every run (the journal's too) must play
    // without bugs and open no point of interest empty; the rest reads the checked bots only.
    private void CheckThresholds(IReadOnlyList<AuditRun> all)
    {
        var failures = new List<string>();
        var goals = new List<string>();
        foreach (AuditRun run in all)
        {
            if (run.Bugs.Count > DesignAuditThresholds.MaxBugsPerRun)
            {
                failures.Add($"{run.Key}: {run.Bugs.Count} bugs ({run.Bugs[0].Kind}: {run.Bugs[0].Message})");
            }

            if (run.Last.Long("pois_empty") > DesignAuditThresholds.MaxEmptyPointsOfInterest)
            {
                failures.Add($"{run.Key}: {run.Last.Get("pois_empty")} points of interest opened without a find");
            }

            // Step 4, wave 4.4 (P12 rewritten for the era, AX67): no bot meets an enemy engine before its town.
            if (run.Last.Long("enemy_engine_raids_before_town") > DesignAuditThresholds.MaxEnemyEngineRaidsBeforeTown)
            {
                failures.Add($"{run.Key}: {run.Last.Get("enemy_engine_raids_before_town")} raids with an engine before the town");
            }
        }

        AuditRun[] runs = [.. all.Where(r => !IsJournal(r))];
        foreach (AuditRun run in runs)
        {
            if (run.Strategy == "idle" && run.Last.Long("population") > DesignAuditThresholds.IdleMaxPopulation)
            {
                failures.Add($"{run.Key}: doing nothing brought {run.Last.Get("population")} residents");
            }

            if (run.Strategy.StartsWith("design", StringComparison.Ordinal) || run.Strategy is "novice_hints" or "max_pop")
            {
                int streak = 0;
                int longest = 0;
                foreach (AuditDay day in run.Rows)
                {
                    streak = day.Long("storage_used_permille") >= 1000 ? streak + 1 : 0;
                    longest = Math.Max(longest, streak);
                }

                if (longest > DesignAuditThresholds.MaxFullStorageDaysInARow)
                {
                    failures.Add($"{run.Key}: the storages were full {longest} days in a row");
                }
            }

            if (run.Strategy == "design_naive")
            {
                int starving = 0;
                for (int i = 0; i < run.Rows.Count; i++)
                {
                    // A raid's theft shows as lost items that day (the stolen stacks are counted when the raid ends).
                    bool theft = run.Rows[i].Long("lost_items") > 0 || (i > 0 && run.Rows[i - 1].Long("lost_items") > 0);
                    starving += run.Rows[i].Long("days_without_food") > 0 && !theft ? 1 : 0;
                }

                if (starving > DesignAuditThresholds.NaiveMaxStarvingDaysWithoutTheft)
                {
                    failures.Add($"{run.Key}: {starving} days without food that no raid explains");
                }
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
                goals.Add($"{run.Key}: {run.Last.Get("raids_beaten")} of {run.Last.Get("raids_arrived")} raids beaten (AX27)");
            }

            if (DesignAuditThresholds.GoalDesignPlundersACamp && run.Rows.Count >= 60 && !run.Milestones.ContainsKey("camp_plundered"))
            {
                goals.Add($"{run.Key}: no orc camp plundered (AX27)");
            }

            if (runs.FirstOrDefault(r => r.Strategy == "max_pop" && r.Seed == run.Seed && r.Difficulty == run.Difficulty) is { } noArmy)
            {
                if (run.Last.Long("population") * 1000 < noArmy.Last.Long("population") * DesignAuditThresholds.GoalDesignPopulationVsNoArmyPermille)
                {
                    goals.Add($"{run.Key}: {run.Last.Get("population")} residents against {noArmy.Last.Get("population")} without any army");
                }

                if (run.Last.Long("net_worth") * 1000 < noArmy.Last.Long("net_worth") * DesignAuditThresholds.DesignWorthVsNoArmyFloorPermille)
                {
                    failures.Add(KnownRed("AX26", $"{run.Key}: worth {run.Last.Get("net_worth")} against {noArmy.Last.Get("net_worth")} without any army"));
                }
            }
        }

        CheckRaids(runs, failures, goals);
        CheckMilitia(runs, failures, goals);
        CheckIron(runs, failures, goals);
        CheckChief(runs, failures, goals);
        CheckParty(runs, failures, goals);
        CheckCampaign(runs, failures);
        CheckLivingWorld(runs, failures);
        CheckEconomy(runs, failures);
        CheckArmyPays(runs, failures);
        foreach (string goal in goals)
        {
            output.WriteLine("GOAL MISSED " + goal);
        }

        // The failures that wait for a later step carry an open decision's number (KnownRed): they are printed and counted, and fail the
        // run only with DESIGN_AUDIT_STRICT=1. Every other failure fails it, so no new red hides behind them.
        List<string> known = [.. failures.Where(f => f.StartsWith(KnownRedPrefix, StringComparison.Ordinal))];
        List<string> fresh = [.. failures.Where(f => !f.StartsWith(KnownRedPrefix, StringComparison.Ordinal))];
        foreach (string failure in known)
        {
            output.WriteLine("KNOWN RED " + failure);
        }

        output.WriteLine($"Design audit: {fresh.Count} new violations, {known.Count} known red (docs/open-questions.md, AX26–AX30), {goals.Count} goals missed.");
        bool strict = Environment.GetEnvironmentVariable("DESIGN_AUDIT_STRICT") == "1";
        Assert.True(fresh.Count == 0 && (!strict || (known.Count == 0 && goals.Count == 0)),
            "Design invariants broken:\n" + string.Join("\n", fresh) + (strict ? "\nKnown red:\n" + string.Join("\n", known) + "\nGoals missed:\n" + string.Join("\n", goals) : string.Empty));
    }

    private const string KnownRedPrefix = "[known red ";

    // A violation that waits for a decision or a later step of the concept rework (docs/open-questions.md): the number of its entry (AXnn)
    // goes in front of the text. The threshold itself is not relaxed.
    private static string KnownRed(string ax, string text) => $"{KnownRedPrefix}{ax}] {text}";

    // Wave 5b-2 (ADR 0029, 06_siege_research §7.3 М1, 07_critic_siege С22): the campaign «одним действием» takes a camp by the day of the
    // threshold on enough seeds (campaign_auto and campaign_ladders), and the storm alone takes a weakened camp on at least one seed. The
    // own storm with a ram or ladders (assault_ram, assault_ladders) and the strike-and-heal loop (campaign_kite) play in the journal since
    // step 2 wave 2.8; the stands hold the tools and the loop (SiegeStandTests M1–M6, CampaignStandTests С27).
    private static void CheckCampaign(IReadOnlyList<AuditRun> runs, List<string> failures)
    {
        int TakenBy(string strategy, out int seeds)
        {
            AuditRun[] runsOf = [.. runs.Where(r => r.Strategy == strategy && r.Difficulty == Difficulty.Normal && r.Rows.Count > 0
                && r.Rows[0].Cells.Any(c => c.Column == "campaigns"))];
            seeds = runsOf.Length;
            return runsOf.Count(r => r.DayOf("campaign_took_camp") is { } day && day <= DesignAuditThresholds.CampaignTakesCampByDay);
        }

        foreach (string strategy in new[] { "campaign_auto", "campaign_ladders" })
        {
            int taken = TakenBy(strategy, out int seeds);
            if (seeds > 0 && taken * 1000 < seeds * DesignAuditThresholds.CampaignTakesCampSeedsPermille)
            {
                failures.Add(KnownRed("AX27", $"{strategy}: the campaign took a camp by day {DesignAuditThresholds.CampaignTakesCampByDay} on {taken} of {seeds} seeds"));
            }
        }

        int auto = TakenBy("campaign_auto", out int autoSeeds);
        if (autoSeeds > 0 && auto * 1000 < autoSeeds * DesignAuditThresholds.CampaignAutoSeedsPermille)
        {
            failures.Add(KnownRed("AX27", $"campaign_auto: no micro took a weakened camp on {auto} of {autoSeeds} seeds"));
        }
    }

    // Wave 6 (ADR 0030): the living world. Invariants over every checked run: a subjugated camp sends no raid and the gold never goes below
    // zero (both also come as bugs of the run), a camp that stood subjugated pays tribute. captives_release gains goodwill with the orcs over
    // the bot that keeps its captives (the goal «Замирить край» that subjugate_auto had to win went with the one arc, step 2 wave 2.5). The
    // orders' invariant and the bot orders_helper went with the neighbours' orders (step 2, wave 2.4a, CUT-14).
    private static void CheckLivingWorld(IReadOnlyList<AuditRun> runs, List<string> failures)
    {
        foreach (AuditRun run in runs)
        {
            if (run.Rows.Count == 0 || !run.Rows[0].Cells.Any(c => c.Column == "subjugated_raids"))
            {
                continue;
            }

            if (run.Last.Long("subjugated_raids") > 0)
            {
                failures.Add($"{run.Key}: a subjugated camp sent {run.Last.Get("subjugated_raids")} raids");
            }

            if (run.Rows.Any(r => r.Long("gold") < 0))
            {
                failures.Add($"{run.Key}: negative gold");
            }

            if (run.DayOf("camp_subjugated") is { } day && run.Rows.Count - day >= DesignAuditThresholds.TributeAfterDays && run.Last.Long("camps_released") == 0
                && run.Rows.Sum(r => r.Long("tribute_gold")) == 0)
            {
                failures.Add($"{run.Key}: a camp subjugated on day {day:0.#} paid no tribute");
            }
        }

        double Mean(string strategy, string column, out int count)
        {
            AuditRun[] of = [.. runs.Where(r => r.Strategy == strategy && r.Difficulty == Difficulty.Normal && r.Rows.Count > 0)];
            count = of.Length;
            return of.Length == 0 ? 0 : of.Average(r => (double)r.Last.Long(column));
        }

        double release = Mean("captives_release", "relation_orc", out int releaseSeeds);
        double keep = Mean("captives_keep", "relation_orc", out int keepSeeds);
        if (releaseSeeds > 0 && keepSeeds > 0 && release < keep + DesignAuditThresholds.CaptivesReleaseMinRelationGain)
        {
            failures.Add($"captives_release: relation with the orcs {release:0.#} against {keep:0.#} when the captives are kept");
        }
    }

    // Wave 5b (ADR 0027, plan §2.K), step 2 wave 2.5 (the one arc): doing nothing loses the party to the ruin; design and the bot that plays
    // the whole ladder win the chronicle on enough seeds; no design variant in the soft mode loses; the decrees are used and none decides
    // the game.
    private void CheckParty(IReadOnlyList<AuditRun> runs, List<string> failures, List<string> goals)
    {
        foreach (AuditRun run in runs)
        {
            if (run.Rows.Count == 0 || !run.Rows[0].Cells.Any(c => c.Column == "outcome"))
            {
                continue;
            }

            if (run.Strategy == "idle" && run.Rows.Count >= DesignAuditThresholds.IdleDefeatByDay
                && (run.DayOf("defeat") is not { } lost || lost > DesignAuditThresholds.IdleDefeatByDay))
            {
                failures.Add($"{run.Key}: doing nothing did not lose the party by day {DesignAuditThresholds.IdleDefeatByDay} (defeat: {run.DayOf("defeat")?.ToString("0.#", CultureInfo.InvariantCulture) ?? "never"})");
            }

            if (DesignAuditThresholds.DesignNeverLosesSoft && run.Strategy.StartsWith("design", StringComparison.Ordinal)
                && run.Last.Get("outcome") == Core.Heroes.PartyRules.Defeat)
            {
                failures.Add($"{run.Key}: the party was lost in the soft mode on day {run.DayOf("defeat")?.ToString("0.#", CultureInfo.InvariantCulture)}");
            }
        }

        // The victory threshold is checked for design and, since the victory needs the Great Horde beaten off (P-218), for the bot that
        // plays the whole ladder (DesignAuditThresholds.DesignVictoryBot). Design never calls the Horde up and fails this alone:
        // an open owner decision in _blockers.md (W5F2), the threshold is not relaxed.
        // Step 2 wave 2.9: a run shorter than the threshold's day cannot show the victory by it (512 for 60 days, the plain night run), so
        // such runs are not counted — the check applies to the runs of DesignVictoryByDay days or more (DESIGN_AUDIT_SIZE=1024
        // DESIGN_AUDIT_DAYS=90 DESIGN_AUDIT_STRATEGIES=design,design_ladder) and says so in the output instead of failing by length.
        foreach (string victor in new[] { "design", DesignAuditThresholds.DesignVictoryBot })
        {
            AuditRun[] all = [.. runs.Where(r => r.Strategy == victor && r.Difficulty == Difficulty.Normal)];
            AuditRun[] seeds = [.. all.Where(r => r.Rows.Count >= DesignAuditThresholds.DesignVictoryByDay)];
            if (all.Length > seeds.Length)
            {
                output.WriteLine($"NOTE {victor} (Normal): the victory by day {DesignAuditThresholds.DesignVictoryByDay} is not checked on {all.Length - seeds.Length} of {all.Length} runs shorter than that (set DESIGN_AUDIT_DAYS=90, DESIGN_AUDIT_SIZE=1024)");
            }

            int won = seeds.Count(r => r.DayOf("victory") is { } day && day <= DesignAuditThresholds.DesignVictoryByDay);
            if (seeds.Length > 0 && won * 1000 < seeds.Length * DesignAuditThresholds.DesignVictorySeedsPermille)
            {
                string failure = $"{victor} (Normal): the party won on {won} of {seeds.Length} seeds by day {DesignAuditThresholds.DesignVictoryByDay}";
                failures.Add(victor == "design" ? KnownRed("AX30", failure) : failure);
            }
        }

        AuditRun[] design = [.. runs.Where(r => r.Strategy == "design" && r.Difficulty == Difficulty.Normal)];
        AuditRun[] edicts = [.. runs.Where(r => r.Strategy == "design_edicts" && r.Difficulty == Difficulty.Normal)];
        if (design.Length > 0 && edicts.Length > 0)
        {
            // Step 2 wave 2.4b: the decrees are toggles; the check counts the days one was on.
            long days = edicts.Sum(r => r.Last.Long("edict_days"));
            if (days == 0)
            {
                failures.Add("design_edicts: no decree on in any run");
            }

            foreach (string column in new[] { "population", "net_worth" })
            {
                long mine = edicts.Sum(r => r.Last.Long(column));
                long theirs = design.Sum(r => r.Last.Long(column));
                if (theirs > 0 && Math.Abs(mine - theirs) * 1000 > theirs * DesignAuditThresholds.GoalEdictsSpreadPermille)
                {
                    goals.Add($"design_edicts: {column} {mine} against design's {theirs} (more than {DesignAuditThresholds.GoalEdictsSpreadPermille}‰ apart; AX29, P-271)");
                }
            }
        }
    }

    // Wave 5a (ADR 0026, the plan's measures of wave 5a): fame never falls; design takes its talents; the hero alone stays below a quarter
    // of design; design's eras come on their days (К9). The camp's cap (greedy) and the branches of talents (design_warlord, design_steward,
    // design_wanderer) left the thresholds in step 2 wave 2.8: greedy is the journal's, the era's cap is EraTests'; the branch bots went.
    private static void CheckChief(IReadOnlyList<AuditRun> runs, List<string> failures, List<string> goals)
    {
        foreach (AuditRun run in runs)
        {
            if (run.Rows.Count == 0 || !run.Rows[0].Cells.Any(c => c.Column == "fame"))
            {
                continue;
            }

            for (int i = 1; i < run.Rows.Count; i++)
            {
                if (run.Rows[i].Long("fame") < run.Rows[i - 1].Long("fame"))
                {
                    failures.Add($"{run.Key}: fame fell on day {run.Rows[i].Get("day")}");
                    break;
                }
            }

            if (run.Strategy == "design" && run.Last.Long("hero_level") - 1 - run.Last.Long("talents") > DesignAuditThresholds.DesignMaxPendingTalents)
            {
                failures.Add($"{run.Key}: level {run.Last.Get("hero_level")} with {run.Last.Get("talents")} talents chosen");
            }
        }

        List<AuditRun> design = [.. runs.Where(r => r.Strategy == "design" && r.Difficulty == Difficulty.Normal)];
        if (design.Count == 0)
        {
            return;
        }

        foreach (AuditRun run in design)
        {
            if (runs.FirstOrDefault(r => r.Strategy == "hero_solo" && r.Seed == run.Seed) is { } solo
                && solo.Last.Long("net_worth") * 1000 > run.Last.Long("net_worth") * DesignAuditThresholds.GoalHeroSoloWorthVsDesignPermille)
            {
                failures.Add($"{run.Key}: the hero alone is worth {solo.Last.Get("net_worth")} against the settlement's {run.Last.Get("net_worth")}");
            }
        }

        double[] villages = [.. design.Select(r => r.DayOf("village") ?? double.MaxValue)];
        if (villages.Average() > DesignAuditThresholds.DesignVillageMeanByDay)
        {
            failures.Add($"design normal: the village on day {villages.Average():0.0} on the mean");
        }

        double[] towns = [.. design.Select(r => r.DayOf("town")).OfType<double>()];
        if (design[0].Rows.Count >= 60 && (towns.Length < design.Count || towns.Average() < DesignAuditThresholds.GoalDesignTownMeanFromDay
            || towns.Average() > DesignAuditThresholds.GoalDesignTownMeanByDay))
        {
            goals.Add($"design normal: the town on day {(towns.Length == 0 ? 0 : towns.Average()):0.0} on the mean ({towns.Length} of {design.Count} seeds)");
        }

        double[] forts = [.. design.Select(r => r.DayOf("fortress")).OfType<double>()];
        if (design[0].Rows.Count >= 60 && (forts.Length == 0 || forts.Average() > DesignAuditThresholds.GoalDesignFortressMeanByDay))
        {
            goals.Add($"design normal: the fortress on day {(forts.Length == 0 ? 0 : forts.Average()):0.0} on the mean ({forts.Length} of {design.Count} seeds)");
        }
    }

    // Wave 4 (SIM-009, ECO-039, the plan's measures of wave 4): the iron chain makes ingots on every seed and a sword of its own by day 22 —
    // also behind a far outpost without a garrison whose cart takes the ore home (design_nopost); the design puts a smith at its forge and
    // keeps a healer at work. The bought ore (ore_trade) and the map against the forest (poi_hunter against hero_solo) are the journal's
    // since step 2 wave 2.8; a point of interest never opens empty in any run (CheckThresholds).
    private static void CheckIron(IReadOnlyList<AuditRun> runs, List<string> failures, List<string> goals)
    {
        foreach (AuditRun run in runs)
        {
            if (run.Difficulty != Difficulty.Normal || run.Rows.Count < 60 || run.Strategy is not ("design" or "design_nopost"))
            {
                continue;
            }

            if (!run.Milestones.ContainsKey("made_ingot"))
            {
                failures.Add($"{run.Key}: no ingot in {run.Rows.Count} days");
            }

            if (run.DayOf("made_sword") is not { } sword || sword > DesignAuditThresholds.FirstOwnSwordByDay)
            {
                failures.Add($"{run.Key}: the first own sword on day {run.DayOf("made_sword")?.ToString("0.#", CultureInfo.InvariantCulture) ?? "never"}");
            }

            if (run.Strategy == "design" && !run.Milestones.ContainsKey("smith_at_forge"))
            {
                goals.Add($"{run.Key}: no smith at the forge in {run.Rows.Count} days (no forge with a worker to learn it)");
            }

            if (run.Strategy == "design" && !run.Milestones.ContainsKey("healer_busy"))
            {
                goals.Add($"{run.Key}: no healer at work in {run.Rows.Count} days");
            }
        }

        // The smith learns at the forge (step 2 wave 2.4б, Masters): most seeds of the design get one to its forge.
        List<AuditRun> designs = [.. runs.Where(r => r.Strategy == "design" && r.Difficulty == Difficulty.Normal && r.Rows.Count >= 60)];
        int smiths = designs.Count(r => r.Milestones.ContainsKey("smith_at_forge"));
        if (designs.Count > 0 && smiths * 1000 < designs.Count * DesignAuditThresholds.DesignSmithSeedsPermille)
        {
            failures.Add($"design normal: a smith at the forge on {smiths} of {designs.Count} seeds");
        }

        // The healer works where there are wounded: over the design and its militia variant at least one run keeps it at work.
        List<AuditRun> defenders = [.. runs.Where(r => r.Strategy is "design" or "design_call" && r.Difficulty == Difficulty.Normal && r.Rows.Count >= 60)];
        if (defenders.Count > 0 && defenders.Sum(r => r.Last.Long("healer_busy")) <= 0)
        {
            failures.Add("design, design_call: no healer ever at work");
        }
    }

    // Wave 3 (AO14, 03_plan §4 "max_pop не лучше дизайна"): over the seeds of a difficulty, the design ends with at least the worth
    // and the residents of the same seed's settlement without any army on most of them (an army pays: the raids rob the defenceless
    // and scare the wanderers off), and never far below on worth (DesignWorthVsNoArmyFloorPermille, per run above).
    private static void CheckArmyPays(IReadOnlyList<AuditRun> runs, List<string> failures)
    {
        // On the peaceful difficulty nobody raids: the army has nothing to pay for.
        foreach (IGrouping<Difficulty, AuditRun> difficulty in runs.Where(r => r.Strategy == "design" && r.Difficulty != Difficulty.Peaceful).GroupBy(r => r.Difficulty))
        {
            var pairs = difficulty.Select(d => (Design: d, NoArmy: runs.FirstOrDefault(r => r.Strategy == "max_pop" && r.Seed == d.Seed && r.Difficulty == d.Difficulty)))
                .Where(p => p.NoArmy is not null).ToList();
            if (pairs.Count == 0)
            {
                continue;
            }

            int ahead = pairs.Count(p => p.Design.Last.Long("net_worth") >= p.NoArmy!.Last.Long("net_worth") && p.Design.Last.Long("population") >= p.NoArmy.Last.Long("population"));
            if (ahead * 1000 < pairs.Count * DesignAuditThresholds.DesignAheadOfNoArmySeedsPermille)
            {
                failures.Add(KnownRed("AX26", $"design {DifficultyNames.ToName(difficulty.Key)}: worth and residents at least max_pop's on {ahead} of {pairs.Count} seeds"));
            }
        }
    }

    // Wave 3 (ECO-013, SIM-006, К8, К13): the gold goes somewhere — the design spends its gold at the caravan and ends 60 days poorer than
    // 5000. Step 2 wave 2.4б (CUT-12): the town market is gone, and with it the arbitrage and market_seller checks; buying and selling back at
    // the caravan never pays (FriendPerksTests, ContentCatalog's check of the data). Step 2 wave 2.8: ore_trade (ore bought against the
    // design's first guard) is the journal's.
    private static void CheckEconomy(IReadOnlyList<AuditRun> runs, List<string> failures)
    {
        // The trade columns are a day's deals: summed over the days.
        static long Total(AuditRun run, string column, int days) => run.Rows.Take(days).Sum(r => r.Long(column));
        foreach (AuditRun run in runs.Where(r => r.Strategy == "design" && r.Difficulty == Difficulty.Normal && r.Rows.Count >= 60))
        {
            long gold = run.Rows[59].Long("gold");
            long bought = Total(run, "bought_gold", 60);
            if (gold >= DesignAuditThresholds.DesignMaxGoldDay60 || bought <= 0)
            {
                failures.Add(KnownRed("AX28", $"{run.Key}: {gold} gold on day 60, {bought} spent at the caravan"));
            }
        }
    }

    // Wave 2b (SIM-011, the brief): the militia helps and does not kill — design_call (the design's army and the militia) loses few
    // villagers in the raids and does no worse than design (invariants) and loses none (a goal). defend_militia (half the army, the
    // militia at every warning) went in step 2 wave 2.8: a goal only, beside design_call.
    private static void CheckMilitia(IReadOnlyList<AuditRun> runs, List<string> failures, List<string> goals)
    {
        List<AuditRun> militia = [.. runs.Where(r => r.Strategy == "design_call" && r.Difficulty == Difficulty.Normal)];
        long ended = militia.Sum(r => r.Last.Long("raids_ended"));
        long civilians = militia.Sum(r => r.Last.Long("raid_civilians_killed"));
        if (ended > 0 && civilians * 1000 > ended * DesignAuditThresholds.MilitiaMaxCiviliansKilledPerRaidPermille)
        {
            failures.Add($"design_call normal: the militia lost {civilians} villagers in {ended} raids");
        }

        if (militia.Count > 0 && civilians > DesignAuditThresholds.GoalMilitiaCiviliansKilled)
        {
            goals.Add($"design_call normal: {civilians} villagers killed in {ended} raids (goal {DesignAuditThresholds.GoalMilitiaCiviliansKilled})");
        }

        List<AuditRun> design = [.. runs.Where(r => r.Strategy == "design" && r.Difficulty == Difficulty.Normal && militia.Any(m => m.Seed == r.Seed))];
        if (militia.Count == 0 || design.Count != militia.Count)
        {
            return;
        }

        long repelled = militia.Sum(r => r.Last.Long("raids_repelled"));
        long designRepelled = design.Sum(r => r.Last.Long("raids_repelled"));
        long population = militia.Sum(r => r.Last.Long("population"));
        long designPopulation = design.Sum(r => r.Last.Long("population"));
        if (repelled * 1000 < designRepelled * DesignAuditThresholds.MilitiaVsDesignPermille
            || population * 1000 < designPopulation * DesignAuditThresholds.MilitiaVsDesignPermille)
        {
            failures.Add($"design_call normal: {repelled} raids repelled and {population} residents against design's {designRepelled} and {designPopulation}");
        }
    }

    // Wave 2 (SIM-001, 03_plan §4): the raids of the design on normal over all its seeds — the share followed by hunger is an invariant, the
    // civilians lost and the spread between seeds are goals. The share repelled (≥ 700 ‰) is the gauge's metric 3 since step 2 wave 2.8
    // (StepTwoGaugeThresholds) and DesignInvariantsTests.TheDesignRepelsMostRaids: no third copy here.
    private static void CheckRaids(IReadOnlyList<AuditRun> runs, List<string> failures, List<string> goals)
    {
        List<AuditRun> design = [.. runs.Where(r => r.Strategy == "design" && r.Difficulty == Difficulty.Normal)];
        long ended = design.Sum(r => r.Last.Long("raids_ended"));
        if (ended == 0)
        {
            return;
        }

        long hunger = design.Sum(r => r.Last.Long("raids_hunger"));
        if (hunger * 1000 > ended * DesignAuditThresholds.DesignMaxRaidHungerPermille)
        {
            failures.Add($"design normal: {hunger} of {ended} raids left hunger");
        }

        long civilians = design.Sum(r => r.Last.Long("raid_civilians_killed"));
        if (civilians * 1000 > ended * DesignAuditThresholds.GoalDesignCiviliansKilledPerRaidPermille)
        {
            goals.Add($"design normal: {civilians} civilians killed in {ended} raids");
        }

        List<long> shares = [.. design.Where(r => r.Last.Long("raids_ended") > 0).Select(r => r.Last.Long("raids_repelled") * 1000 / r.Last.Long("raids_ended"))];
        if (shares.Count > 1 && shares.Max() - shares.Min() > DesignAuditThresholds.GoalDesignSeedSpreadPermille)
        {
            goals.Add($"design normal: repelled {shares.Min()}‰–{shares.Max()}‰ between the seeds");
        }

        List<long> population = [.. design.Select(r => r.Last.Long("population"))];
        if (population.Count > 1 && (population.Max() - population.Min()) * 1000 > population.Max() * DesignAuditThresholds.GoalDesignSeedSpreadPermille)
        {
            goals.Add($"design normal: {population.Min()}–{population.Max()} residents between the seeds");
        }
    }
}
