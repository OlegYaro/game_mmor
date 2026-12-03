using System.Globalization;
using System.Text;
using Core.Sim;

namespace Core.Tests.Sim.Strategies;

/// <summary>
/// The files of the design audit's bot runs (docs/audit/sim/): per run the daily CSV (<c>runs/&lt;key&gt;.csv</c>) and its
/// outcome (<c>runs/&lt;key&gt;.meta.csv</c>: section, key, value); from every run file present the summaries are rebuilt
/// (<c>summary.csv</c> one row per run, <c>strategies.csv</c> and <c>summary.md</c> averaged over the seeds,
/// <c>milestones.csv</c>, <c>raids.csv</c>, <c>payback.csv</c>, <c>bugs.csv</c>, <c>notes.csv</c>), so a run of a few
/// strategies adds to the earlier ones instead of replacing them.
/// </summary>
internal static class AuditReport
{
    /// <summary>The milestones shown in the summaries, in this order.</summary>
    public static readonly string[] KeyMilestones =
    [
        "campfire", "storage", "house", "resident1", "pop5", "pop10", "pop20", "pop40", "village", "town", "field", "sawmill",
        "stonecutter", "barracks", "outpost", "mine", "made_ore", "smelter", "forge", "made_ingot", "made_sword", "have_sword", "guard1",
        "archer1", "tower", "wall", "gate", "caravan", "first_sale", "first_purchase", "starvation", "departure_hungry", "raid_warning",
        "raid_arrived", "raid_beaten", "raid_repelled", "raid_lost", "resident_killed", "hero_downed", "player_raid", "plunder_started",
        "camp_plundered", "camp_destroyed", "settlement_empty", "lair_taken", "captive_freed", "smith_at_forge", "healer_busy",
        "fortress", "level2", "level3", "level4", "level5", "level6", // wave 5a: the third era and the chief's levels
        "milestone1", "milestone2", "milestone3", "milestone4", "victory", "defeat", "setback", "edict", // wave 5b: the party
        "campaign_set_out", "campaign_camped", "campaign_storm", "campaign_took_camp", // wave 5b-2: the campaign
        "camp_subjugated", "tribute", "captives_taken", "order_given", "order_done", "ally_help", "relation_human_50", "relation_good_50", "pacify_realm", // wave 6: the living world
    ];

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Clean(string s) => s.Replace(',', ';').Replace('\n', ' ').Replace('\r', ' ');

    /// <summary>Writes the files of one run.</summary>
    public static void WriteRun(AuditRun run, string dir)
    {
        string runs = Path.Combine(dir, "runs");
        Directory.CreateDirectory(runs);
        File.WriteAllText(Path.Combine(runs, run.Key + ".csv"), RunMetrics.Csv(run.Rows));
        var meta = new StringBuilder("section,key,value\n");
        void Add(string section, string key, object value) =>
            meta.Append(section).Append(',').Append(Clean(key)).Append(',').Append(Clean(Convert.ToString(value, CultureInfo.InvariantCulture)!)).Append('\n');

        foreach ((string key, string value) in Summary(run))
        {
            Add("summary", key, value);
        }

        foreach ((string key, long tick) in run.Milestones.OrderBy(m => m.Value))
        {
            Add("milestone", key, F(tick / (double)AuditRun.TicksPerDay));
        }

        for (int i = 0; i < run.Raids.Count; i++)
        {
            AuditRaid r = run.Raids[i];
            Add("raid", i.ToString(CultureInfo.InvariantCulture),
                string.Create(CultureInfo.InvariantCulture,
                    $"{F(r.Warned / (double)AuditRun.TicksPerDay)};{(r.Arrived < 0 ? "-" : F(r.Arrived / (double)AuditRun.TicksPerDay))};{r.Fighters};{(r.Ended < 0 ? "-" : F(r.Ended / (double)AuditRun.TicksPerDay))};{r.Stacks};{r.Beaten};{r.SoldiersAtWarning};{r.PopulationAtWarning};{r.Repelled};{r.Fallen};{r.CiviliansKilled};{r.Hunger}"));
        }

        foreach ((string building, int count, long cost, long output, double day) in run.Payback)
        {
            Add("payback", building, string.Create(CultureInfo.InvariantCulture, $"{count};{cost};{output};{(day < 0 ? "-" : F(day))}"));
        }

        foreach (AuditBug bug in run.Bugs)
        {
            Add("bug", bug.Kind, string.Create(CultureInfo.InvariantCulture, $"day {F(bug.Tick / (double)AuditRun.TicksPerDay)}: {bug.Message}"));
        }

        foreach ((long tick, string note) in run.Notes)
        {
            Add("note", F(tick / (double)AuditRun.TicksPerDay), note);
        }

        foreach ((string reason, long count) in run.Waits.OrderByDescending(w => w.Value).Take(15))
        {
            Add("wait", reason, count);
        }

        File.WriteAllText(Path.Combine(runs, run.Key + ".meta.csv"), meta.ToString());
    }

    /// <summary>The summary values of a run, in column order.</summary>
    public static List<(string Key, string Value)> Summary(AuditRun run)
    {
        IReadOnlyList<AuditDay> rows = run.Rows;
        AuditDay last = rows[^1];
        long Sum(string c) => rows.Sum(r => r.Long(c));
        long Avg(string c) => rows.Count == 0 ? 0 : Sum(c) / rows.Count;
        var list = new List<(string, string)>
        {
            ("strategy", run.Strategy),
            ("difficulty", DifficultyNames.ToName(run.Difficulty)),
            ("seed", run.Seed.ToString(CultureInfo.InvariantCulture)),
            ("days", rows.Count.ToString(CultureInfo.InvariantCulture)),
            ("population", last.Get("population")),
            ("max_population", rows.Max(r => r.Long("population")).ToString(CultureInfo.InvariantCulture)),
            ("era", last.Get("era")),
            ("net_worth", last.Get("net_worth")),
            ("gold", last.Get("gold")),
            ("buildings", last.Get("buildings_total")),
            ("soldiers", last.Get("soldiers")),
            ("idle_permille", Avg("idle_permille").ToString(CultureInfo.InvariantCulture)),
            ("idle_laborer_permille", Avg("idle_laborer_permille").ToString(CultureInfo.InvariantCulture)),
            ("idle_limit_permille", Avg("idle_limit_permille").ToString(CultureInfo.InvariantCulture)),
            ("idle_real_permille", Avg("idle_real_permille").ToString(CultureInfo.InvariantCulture)),
            ("no_option_permille", Avg("no_option_permille").ToString(CultureInfo.InvariantCulture)),
            ("options_avg_x10", Avg("options_avg_x10").ToString(CultureInfo.InvariantCulture)),
            ("hero_idle_permille", Avg("hero_idle_permille").ToString(CultureInfo.InvariantCulture)),
            ("starving_days", rows.Count(r => r.Long("days_without_food") > 0).ToString(CultureInfo.InvariantCulture)),
            ("left_hungry", Sum("left_hungry").ToString(CultureInfo.InvariantCulture)),
            ("killed", Sum("killed").ToString(CultureInfo.InvariantCulture)),
            ("killed_soldiers", Sum("killed_soldiers").ToString(CultureInfo.InvariantCulture)),
            ("raids_warned", last.Get("raids_warned")),
            ("raids_arrived", last.Get("raids_arrived")),
            ("raids_beaten", last.Get("raids_beaten")),
            ("raids_ended", last.Get("raids_ended")),
            ("raids_repelled", last.Get("raids_repelled")),
            ("raids_hunger", last.Get("raids_hunger")),
            ("raid_civilians_killed", last.Get("raid_civilians_killed")),
            ("militia_calls", last.Get("militia_calls")),
            ("militia_called", last.Get("militia_called")),
            ("stacks_lost", last.Get("stacks_lost")),
            ("taxed_gold", Sum("taxed_gold").ToString(CultureInfo.InvariantCulture)),
            ("found_gold", Sum("found_gold").ToString(CultureInfo.InvariantCulture)),
            ("sold_gold", Sum("sold_gold").ToString(CultureInfo.InvariantCulture)),
            ("bought_gold", Sum("bought_gold").ToString(CultureInfo.InvariantCulture)),
            ("gathered_wood", Sum("gathered_wood").ToString(CultureInfo.InvariantCulture)),
            ("made_ingot", Sum("made_ingot").ToString(CultureInfo.InvariantCulture)),
            ("made_sword", Sum("made_sword").ToString(CultureInfo.InvariantCulture)),
            ("relation_orc", last.Get("relation_orc")),
            ("relation_human", last.Get("relation_human")),

            // Wave 6: the living world — orders, captives, subjugated camps, tribute, ransoms, the allies' guards.
            ("relation_good_best", last.Get("relation_good_best")),
            ("orders_given", last.Get("orders_given")),
            ("orders_done", last.Get("orders_done")),
            ("orders_failed", last.Get("orders_failed")),
            ("captives_taken", last.Get("captives_taken")),
            ("captives_released", last.Get("captives_released")),
            ("captives_ransomed", last.Get("captives_ransomed")),
            ("captives_let_go", last.Get("captives_let_go")),
            ("camps_subjugated", last.Get("camps_subjugated")),
            ("camps_released", last.Get("camps_released")),
            ("tribute_gold", Sum("tribute_gold").ToString(CultureInfo.InvariantCulture)),
            ("ransom_gold", Sum("ransom_gold").ToString(CultureInfo.InvariantCulture)),
            ("order_gold", Sum("order_gold").ToString(CultureInfo.InvariantCulture)),
            ("ally_helps", last.Get("ally_helps")),
            ("subjugated_raids", last.Get("subjugated_raids")),

            // Wave 4: what the map gave by day 20 and by the end, the places of power, the specialists at work.
            ("found_20", (rows.Count >= 20 ? rows[19] : last).Get("found_value")),
            ("found_value", last.Get("found_value")),
            ("worth_20", (rows.Count >= 20 ? rows[19] : last).Get("net_worth")),
            ("pois_opened", last.Get("pois_opened")),
            ("pois_empty", last.Get("pois_empty")),
            ("lairs_taken", last.Get("lairs_taken")),
            ("lair_income", last.Get("lair_income")),
            ("lair_attacks", last.Get("lair_attacks")),
            ("lair_plundered", last.Get("lair_plundered")),
            ("lair_defended", last.Get("lair_defended")),
            ("specialists", last.Get("specialists")),
            ("healer_busy", last.Get("healer_busy")),
            ("healer_treated", last.Get("healer_treated")),

            // Wave 5b: the party (the goal, the milestones reached, the outcome, the setbacks, the decrees proclaimed).
            ("goal", last.Get("goal")),
            ("milestone", last.Get("milestone")),
            ("outcome", last.Get("outcome")),
            ("setbacks", last.Get("setbacks")),
            ("edicts_issued", last.Get("edicts_issued")),

            // Wave 5b-2: the campaigns.
            ("campaigns", last.Get("campaigns")),
            ("campaigns_home", last.Get("campaigns_home")),
            ("campaign_storms", last.Get("campaign_storms")),
            ("campaign_fallbacks", last.Get("campaign_fallbacks")),
            ("campaign_lost", last.Get("campaign_lost")),
            ("campaign_slain", last.Get("campaign_slain")),
            ("campaign_huts", last.Get("campaign_huts")),
            ("campaign_hours", last.Get("campaign_hours")),
            ("campaign_last", last.Get("campaign_last")),
            ("actions", Sum("actions").ToString(CultureInfo.InvariantCulture)),
            ("decisions", Sum("decisions").ToString(CultureInfo.InvariantCulture)),
            ("refusals", Sum("refusals").ToString(CultureInfo.InvariantCulture)),
            ("bugs", run.Bugs.Count.ToString(CultureInfo.InvariantCulture)),
            ("seconds", F(run.Seconds)),
        };
        foreach (string m in KeyMilestones)
        {
            list.Add(("d_" + m, run.DayOf(m) is { } d ? F(d) : string.Empty));
        }

        return list;
    }

    private sealed record Meta(string Key, Dictionary<string, string> Summary, List<(string Section, string Key, string Value)> Lines);

    private static List<Meta> ReadAll(string dir)
    {
        string runs = Path.Combine(dir, "runs");
        var all = new List<Meta>();
        if (!Directory.Exists(runs))
        {
            return all;
        }

        foreach (string file in Directory.GetFiles(runs, "*.meta.csv").OrderBy(f => f, StringComparer.Ordinal))
        {
            var lines = new List<(string, string, string)>();
            var summary = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string line in File.ReadAllLines(file).Skip(1))
            {
                string[] parts = line.Split(',', 3);
                if (parts.Length < 3)
                {
                    continue;
                }

                lines.Add((parts[0], parts[1], parts[2]));
                if (parts[0] == "summary")
                {
                    summary[parts[1]] = parts[2];
                }
            }

            all.Add(new Meta(Path.GetFileName(file)[..^".meta.csv".Length], summary, lines));
        }

        return all;
    }

    /// <summary>Rebuilds the summaries from every run file in <paramref name="dir"/>.</summary>
    public static void WriteSummaries(string dir)
    {
        List<Meta> all = ReadAll(dir);
        if (all.Count == 0)
        {
            return;
        }

        List<string> columns = [.. all[0].Summary.Keys];
        var csv = new StringBuilder(string.Join(',', columns)).Append('\n');
        foreach (Meta m in all)
        {
            csv.Append(string.Join(',', columns.Select(c => m.Summary.GetValueOrDefault(c, string.Empty)))).Append('\n');
        }

        File.WriteAllText(Path.Combine(dir, "summary.csv"), csv.ToString());
        WriteSection(dir, all, "milestone", "milestones.csv", "run,milestone,day");
        WriteSection(dir, all, "raid", "raids.csv", "run,raid,warned_day;arrived_day;fighters;ended_day;stacks_lost;beaten;soldiers;population;repelled;fallen;civilians_killed;hunger");
        WriteSection(dir, all, "payback", "payback.csv", "run,building,count;cost_value;output_value;payback_day");
        WriteSection(dir, all, "bug", "bugs.csv", "run,kind,message");
        WriteSection(dir, all, "note", "notes.csv", "run,day,note");
        WriteSection(dir, all, "wait", "waits.csv", "run,reason,decisions");

        // Averages over the seeds of every strategy and difficulty.
        var groups = all.GroupBy(m => (m.Summary["strategy"], m.Summary["difficulty"]))
            .OrderBy(g => StrategyOrder(g.Key.Item1)).ThenBy(g => g.Key.Item2, StringComparer.Ordinal).ToList();
        string[] numeric =
        [
            "population", "max_population", "net_worth", "gold", "buildings", "soldiers", "idle_permille", "idle_real_permille", "idle_laborer_permille", "idle_limit_permille", "no_option_permille",
            "options_avg_x10", "hero_idle_permille", "starving_days", "left_hungry", "killed", "killed_soldiers", "raids_arrived", "raids_ended", "raids_beaten", "raids_repelled",
            "raids_hunger", "raid_civilians_killed", "militia_calls", "militia_called", "stacks_lost", "taxed_gold", "found_gold", "sold_gold", "bought_gold", "made_ingot", "made_sword", "relation_orc", "relation_human", "actions", "decisions", "refusals", "bugs", "seconds",
            "found_20", "found_value", "worth_20", "pois_opened", "pois_empty", "lairs_taken", "lair_income", "lair_attacks", "lair_plundered", "lair_defended",
            "specialists", "healer_busy", "healer_treated",
            "orders_given", "orders_done", "orders_failed", "captives_taken", "captives_released", "captives_ransomed", "camps_subjugated", "tribute_gold",
            "ransom_gold", "order_gold", "ally_helps",
        ];
        var agg = new StringBuilder("strategy,difficulty,runs,eras," + string.Join(',', numeric) + "," + string.Join(',', KeyMilestones.Select(k => "d_" + k)) + "\n");
        foreach (var g in groups)
        {
            agg.Append(g.Key.Item1).Append(',').Append(g.Key.Item2).Append(',').Append(g.Count()).Append(',');
            agg.Append(string.Join(' ', g.GroupBy(m => m.Summary["era"]).Select(e => e.Key + ":" + e.Count().ToString(CultureInfo.InvariantCulture))));
            foreach (string c in numeric)
            {
                agg.Append(',').Append(F(g.Average(m => double.Parse(m.Summary.GetValueOrDefault(c, "0"), CultureInfo.InvariantCulture))));
            }

            foreach (string k in KeyMilestones)
            {
                agg.Append(',').Append(MilestoneCell(g, k));
            }

            agg.Append('\n');
        }

        File.WriteAllText(Path.Combine(dir, "strategies.csv"), agg.ToString());
        File.WriteAllText(Path.Combine(dir, "summary.md"), Markdown(groups));
    }

    private static int StrategyOrder(string name)
    {
        int index = StrategyCatalog.All.Select(e => e.Name).ToList().IndexOf(name);
        return index < 0 ? int.MaxValue : index;
    }

    // Mean day over the seeds that reached it, with how many did: "12.3 (3/4)"; "—" when none.
    private static string MilestoneCell(IEnumerable<Meta> runs, string milestone)
    {
        List<Meta> list = [.. runs];
        List<double> days = [.. list.Select(m => m.Summary.GetValueOrDefault("d_" + milestone, string.Empty)).Where(v => v.Length > 0)
            .Select(v => double.Parse(v, CultureInfo.InvariantCulture))];
        return days.Count == 0 ? "-" : string.Create(CultureInfo.InvariantCulture, $"{days.Average():0.#} ({days.Count}/{list.Count})");
    }

    private static void WriteSection(string dir, List<Meta> all, string section, string file, string header)
    {
        var text = new StringBuilder(header).Append('\n');
        foreach (Meta m in all)
        {
            foreach ((string s, string key, string value) in m.Lines)
            {
                if (s == section)
                {
                    text.Append(m.Key).Append(',').Append(key).Append(',').Append(value).Append('\n');
                }
            }
        }

        File.WriteAllText(Path.Combine(dir, file), text.ToString());
    }

    private static string Markdown(List<IGrouping<(string, string), Meta>> groups)
    {
        var md = new StringBuilder();
        md.Append("# Бот-плейтесты: сводка (генерируется `DesignAuditTests`)\n\n");
        md.Append("## Стратегии\n\n| id | что делает |\n|---|---|\n");
        foreach (StrategyEntry entry in StrategyCatalog.All)
        {
            md.Append("| ").Append(entry.Name).Append(" | ").Append(entry.Create().Description).Append(" |\n");
        }

        md.Append('\n');
        md.Append("Средние по seed. Время в игровых днях от начала; `—` — не достигнуто ни в одном прогоне; `(k/n)` — в скольких прогонах достигнуто.\n\n");
        md.Append("| стратегия | слож. | прогонов | эпоха в конце | жителей (конец / макс) | ценность ₲ | золото | зданий | солдат | простой ‰: реальный (из них разнорабочие) | отдых по лимиту ‰ | «нечего делать» ‰ | дней голода | ушли с голоду | набегов / отбито (без добычи, сломлены или перебиты) / перебиты целиком | мирных убито в набегах | набегов с голодом после | стеков украдено | багов |\n");
        md.Append("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|\n");
        foreach (var g in groups)
        {
            double A(string c) => g.Average(m => double.Parse(m.Summary.GetValueOrDefault(c, "0"), CultureInfo.InvariantCulture));
            md.Append(string.Create(CultureInfo.InvariantCulture,
                $"| {g.Key.Item1} | {g.Key.Item2} | {g.Count()} | {string.Join(' ', g.GroupBy(m => m.Summary["era"]).Select(e => e.Key + "×" + e.Count()))} | {A("population"):0.#} / {A("max_population"):0.#} | {A("net_worth"):0} | {A("gold"):0} | {A("buildings"):0.#} | {A("soldiers"):0.#} | {A("idle_real_permille"):0} ({A("idle_laborer_permille"):0}) | {A("idle_limit_permille"):0} | {A("no_option_permille"):0} | {A("starving_days"):0.#} | {A("left_hungry"):0.#} | {A("raids_arrived"):0.#} / {A("raids_repelled"):0.#} / {A("raids_beaten"):0.#} | {A("raid_civilians_killed"):0.#} | {A("raids_hunger"):0.#} | {A("stacks_lost"):0.#} | {A("bugs"):0.#} |\n"));
        }

        // Wave 5b: the party's goal, its outcome, the setbacks and the decrees.
        md.Append("\n## Цель партии, указы (волна 5b)\n\n| стратегия | слож. | цель | вех (средн.) | победа: день (k/n) | поражение: день (k/n) | отброшено раз | указов объявлено |\n");
        md.Append("|---|---|---|---|---|---|---|---|\n");
        foreach (var g in groups)
        {
            double P(string c) => g.Average(m => double.Parse(m.Summary.GetValueOrDefault(c, "0") is { Length: > 0 } v ? v : "0", CultureInfo.InvariantCulture));
            string goal = string.Join(' ', g.GroupBy(m => m.Summary.GetValueOrDefault("goal", "-")).Select(e => e.Key));
            md.Append(string.Create(CultureInfo.InvariantCulture,
                $"| {g.Key.Item1} | {g.Key.Item2} | {goal} | {P("milestone"):0.#} | {MilestoneCell(g, "victory")} | {MilestoneCell(g, "defeat")} | {P("setbacks"):0.#} | {P("edicts_issued"):0.#} |\n"));
        }

        // Wave 5b-2: the campaigns (only the strategies that went on one).
        md.Append("\n## Походы (волна 5b-2)\n\n| стратегия | слож. | походов | вернулось | лагерь взят: день (k/n) | штурмов | отходов в лагерь | пало | сражено врагов | хижин разорено | часов в походе | последний исход |\n");
        md.Append("|---|---|---|---|---|---|---|---|---|---|---|---|\n");
        foreach (var g in groups)
        {
            double C(string c) => g.Average(m => double.Parse(m.Summary.GetValueOrDefault(c, "0") is { Length: > 0 } v ? v : "0", CultureInfo.InvariantCulture));
            if (C("campaigns") <= 0)
            {
                continue;
            }

            string last = string.Join(' ', g.GroupBy(m => m.Summary.GetValueOrDefault("campaign_last", "-") is { Length: > 0 } v ? v : "-").Select(e => e.Key + "×" + e.Count()));
            md.Append(string.Create(CultureInfo.InvariantCulture,
                $"| {g.Key.Item1} | {g.Key.Item2} | {C("campaigns"):0.#} | {C("campaigns_home"):0.#} | {MilestoneCell(g, "campaign_took_camp")} | {C("campaign_storms"):0.#} | {C("campaign_fallbacks"):0.#} | {C("campaign_lost"):0.#} | {C("campaign_slain"):0.#} | {C("campaign_huts"):0.#} | {C("campaign_hours"):0} | {last} |\n"));
        }

        // Wave 6: the living world (orders, captives, subjugated camps, tribute) — strategies that met any of it.
        md.Append("\n## Живой мир (волна 6)\n\n| стратегия | слож. | отношение: люди / орки | заказов дано / выполнено / провалено | пленных взято / отпущено / выкуплено | лагерей подчинено | дань ₲ | выкуп ₲ | награды заказов ₲ | союзных отрядов | «Замирить край»: день (k/n) | отношение ≥ 50: день (k/n) |\n");
        md.Append("|---|---|---|---|---|---|---|---|---|---|---|---|\n");
        foreach (var g in groups)
        {
            double W(string c) => g.Average(m => double.Parse(m.Summary.GetValueOrDefault(c, "0") is { Length: > 0 } v ? v : "0", CultureInfo.InvariantCulture));
            if (W("orders_given") + W("captives_taken") + W("camps_subjugated") + W("ally_helps") <= 0)
            {
                continue;
            }

            md.Append(string.Create(CultureInfo.InvariantCulture,
                $"| {g.Key.Item1} | {g.Key.Item2} | {W("relation_human"):0.#} / {W("relation_orc"):0.#} | {W("orders_given"):0.#} / {W("orders_done"):0.#} / {W("orders_failed"):0.#} | {W("captives_taken"):0.#} / {W("captives_released"):0.#} / {W("captives_ransomed"):0.#} | {W("camps_subjugated"):0.#} | {W("tribute_gold"):0} | {W("ransom_gold"):0} | {W("order_gold"):0} | {W("ally_helps"):0.#} | {MilestoneCell(g, "pacify_realm")} | {MilestoneCell(g, "relation_human_50")} |\n"));
        }

        // Wave 4: the map, the places of power and the specialists.
        md.Append("\n## Карта, места силы, специалисты (волна 4)\n\n| стратегия | слож. | с карты к 20-му дню ₲ | ценность к 20-му дню ₲ | с карты всего ₲ | точек открыто / пустых | мест силы взято | доход мест ₲ | нападений / разорено / отбито | специалистов | лекарь за работой (замеров) | лечений |\n");
        md.Append("|---|---|---|---|---|---|---|---|---|---|---|---|\n");
        foreach (var g in groups)
        {
            double B(string c) => g.Average(m => double.Parse(m.Summary.GetValueOrDefault(c, "0") is { Length: > 0 } v ? v : "0", CultureInfo.InvariantCulture));
            md.Append(string.Create(CultureInfo.InvariantCulture,
                $"| {g.Key.Item1} | {g.Key.Item2} | {B("found_20"):0} | {B("worth_20"):0} | {B("found_value"):0} | {B("pois_opened"):0.#} / {B("pois_empty"):0.#} | {B("lairs_taken"):0.#} | {B("lair_income"):0} | {B("lair_attacks"):0.#} / {B("lair_plundered"):0.#} / {B("lair_defended"):0.#} | {B("specialists"):0.#} | {B("healer_busy"):0} | {B("healer_treated"):0.#} |\n"));
        }

        string[] shown =
        [
            "house", "resident1", "pop5", "pop10", "pop20", "village", "town", "mine", "made_ingot", "made_sword", "guard1", "tower", "raid_arrived",
            "raid_beaten", "raid_lost", "camp_plundered", "camp_destroyed", "settlement_empty", "lair_taken", "smith_at_forge", "healer_busy", "victory",
            "defeat",
        ];
        md.Append("\n## Вехи (день)\n\n| стратегия | слож. | ").Append(string.Join(" | ", shown)).Append(" |\n|---|---|").Append(string.Concat(shown.Select(_ => "---|"))).Append('\n');
        foreach (var g in groups)
        {
            md.Append("| ").Append(g.Key.Item1).Append(" | ").Append(g.Key.Item2).Append(" | ")
                .Append(string.Join(" | ", shown.Select(k => MilestoneCell(g, k)))).Append(" |\n");
        }

        return md.ToString();
    }
}
