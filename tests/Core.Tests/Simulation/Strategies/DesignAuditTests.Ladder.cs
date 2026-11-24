using System.Globalization;
using Core.Content;
using Core.Sim;

namespace Core.Tests.Sim.Strategies;

/// <summary>
/// Wave 4b (Г10, 05_progression §6.4): the ladder's metrics P1–P14 over the runs of <c>design_ladder</c> and its variants. Every metric is
/// printed (<c>P1 …</c> lines of the test output); P5, P8, P9, P12 and P14 fail the audit, the others are goals (<c>GOAL MISSED</c>).
/// </summary>
public sealed partial class DesignAuditTests
{
    private const string LadderBot = "design_ladder";

    private static readonly string[] _ladderWithout = ["ladder_no_machines", "ladder_no_stable", "ladder_no_scouts", "ladder_no_tavern"];

    private static readonly string[] _newKinds = ["unit_rider", "siege_mantlet", "siege_ballista", "siege_catapult"];

    private static readonly string[] _incomeColumns = ["taxed_gold", "found_gold", "tribute_gold", "ransom_gold", "order_gold", "sold_gold"];

    private static readonly string[] _ladderSinkBuildings = ["scout_lodge", "siege_workshop", "stable"];

    private static readonly string[] _strictPrefixes = ["P5 ", "P8 ", "P9 ", "P12 ", "P13 "];

    private static double Days(long ticks) => ticks / (double)AuditRun.TicksPerDay;

    // The first day (counted from 1) a column passes the test, or null.
    private static int? FirstDay(AuditRun run, string column, Func<long, bool> test)
    {
        for (int i = 0; i < run.Rows.Count; i++)
        {
            if (run.Rows[i].Cells.Any(c => c.Column == column) && test(run.Rows[i].Long(column)))
            {
                return i + 1;
            }
        }

        return null;
    }

    private static long At(AuditRun run, int day, string column) => run.Rows[Math.Min(day, run.Rows.Count) - 1].Long(column);

    private void CheckLadder(IReadOnlyList<AuditRun> runs, List<string> failures, List<string> goals)
    {
        AuditRun[] ladder = [.. runs.Where(r => r.Strategy == LadderBot && r.Difficulty == Difficulty.Normal && r.Rows.Count >= 60
            && r.Rows[0].Cells.Any(c => c.Column == "goal_gap_max_0_12")).OrderBy(r => r.Seed)];
        if (ladder.Length == 0)
        {
            return;
        }

        foreach (AuditRun run in ladder)
        {
            // P1, P2: the waits between the goals of the schedule.
            double early = Days(run.Rows[11].Long("goal_gap_max_0_12"));
            double late = Days(run.Last.Long("goal_gap_max_12_60"));
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"P1 {run.Key}: the longest wait between goals, days 0–12: {early:0.0} days (goal ≤ {DesignAuditThresholds.LadderMaxGoalGapEarlyDays:0.0})"));
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"P2 {run.Key}: days 12–60: {late:0.0} days (goal ≤ {DesignAuditThresholds.LadderMaxGoalGapLateDays:0.0})"));
            if (early > DesignAuditThresholds.LadderMaxGoalGapEarlyDays)
            {
                goals.Add(string.Create(CultureInfo.InvariantCulture, $"P1 {run.Key}: {early:0.0} days between two goals on days 0–12"));
            }

            if (late > DesignAuditThresholds.LadderMaxGoalGapLateDays)
            {
                goals.Add(string.Create(CultureInfo.InvariantCulture, $"P2 {run.Key}: {late:0.0} days between two goals on days 12–60"));
            }

            // P3: days on which the bot gave no order at all.
            int emptyEarly = run.Rows.Take(12).Count(d => d.Long("actions") == 0);
            int emptyLate = run.Rows.Skip(12).Take(48).Count(d => d.Long("actions") == 0);
            output.WriteLine($"P3 {run.Key}: days without an order {emptyEarly} / {emptyLate} (goal ≤ {DesignAuditThresholds.LadderMaxEmptyDaysEarly} / {DesignAuditThresholds.LadderMaxEmptyDaysLate})");
            if (emptyEarly > DesignAuditThresholds.LadderMaxEmptyDaysEarly || emptyLate > DesignAuditThresholds.LadderMaxEmptyDaysLate)
            {
                goals.Add($"P3 {run.Key}: days without an order {emptyEarly} / {emptyLate}");
            }

            // P4: the hero with nothing to do.
            long heroIdle = (long)run.Rows.Average(d => d.Long("hero_idle_permille"));
            output.WriteLine($"P4 {run.Key}: the hero idle {heroIdle}‰ of the decisions (goal ≤ {DesignAuditThresholds.LadderMaxHeroIdlePermille})");
            if (heroIdle > DesignAuditThresholds.LadderMaxHeroIdlePermille)
            {
                goals.Add($"P4 {run.Key}: the hero idle {heroIdle}‰");
            }

            // P5 (strict): the middle line of the panel is never empty (the party not won yet).
            long empty = run.Last.Long("medium_empty");
            output.WriteLine($"P5 {run.Key}: decisions with an empty middle goal: {empty} (strict, ≤ {DesignAuditThresholds.LadderMaxEmptyMiddleDecisions})");
            if (empty > DesignAuditThresholds.LadderMaxEmptyMiddleDecisions)
            {
                failures.Add($"P5 {run.Key}: the middle goal of the panel was empty in {empty} decisions");
            }

            // P6: the treasury.
            long gold60 = At(run, 60, "gold");
            long gold90 = run.Rows.Count >= 90 ? At(run, 90, "gold") : -1;
            output.WriteLine($"P6 {run.Key}: gold on day 60 {gold60}, on day 90 {(gold90 < 0 ? "-" : gold90.ToString(CultureInfo.InvariantCulture))} (goal ≤ {DesignAuditThresholds.LadderMaxGoldDay60} / {DesignAuditThresholds.LadderMaxGoldDay90})");
            if (gold60 > DesignAuditThresholds.LadderMaxGoldDay60 || gold90 > DesignAuditThresholds.LadderMaxGoldDay90)
            {
                goals.Add($"P6 {run.Key}: gold {gold60} on day 60, {gold90} on day 90");
            }

            CheckLadderSinks(run, goals);
        }

        CheckLadderNewKinds(ladder, failures, goals);
        CheckLadderGrowth(ladder, failures);
        CheckLadderHorde(ladder, failures, goals);
        CheckLadderWithout(runs, ladder, failures, goals);
        CheckLadderCharters(runs, goals);

        // P14: every threshold of the earlier waves held in the same audit (the invariants above are listed in the failures).
        int regressions = failures.Count(f => !_strictPrefixes.Any(p => f.StartsWith(p, StringComparison.Ordinal)));
        output.WriteLine($"P14 regression of the earlier waves: {regressions} thresholds of waves 1–6 violated in this audit (strict, 0)");
    }

    // P7 (goal): the share of the gold that came in (tax, finds, tribute, ransoms, orders, sales) that went into the ladder's sinks, priced from the
    // data: the lodge, the workshop and the stable at their gold cost, a rumour, a veteran of the town and a rider at theirs.
    private void CheckLadderSinks(AuditRun run, List<string> goals)
    {
        ContentCatalog content = SimTestData.Real;
        long income = run.Rows.Sum(d => _incomeColumns.Sum(d.Long));
        long sinks = 0;
        foreach (string id in _ladderSinkBuildings)
        {
            if (run.Milestones.ContainsKey(id))
            {
                sinks += content.Buildings.First(b => b.Id == id).Levels[0].Cost.Where(c => c.Item == Core.Economy.FoodSupply.TaxItem).Sum(c => c.Count);
            }
        }

        TavernDef? tavern = content.Buildings.First(b => b.Id == "tavern").Levels[0].Tavern;
        sinks += tavern is null ? 0 : (run.Last.Long("rumours_bought") * tavern.RumourGold) + (run.Last.Long("veterans_hired") * tavern.VeteranGoldIn(3));
        sinks += run.Rows.Max(d => d.Long("riders")) * (content.Combat.Riders?.GoldCost ?? 0);
        long share = income == 0 ? 0 : sinks * 1000 / income;
        output.WriteLine($"P7 {run.Key}: {sinks} of {income} gold income in the new sinks: {share}‰ (goal ≥ {DesignAuditThresholds.LadderMinNewSinksPermille})");
        if (share < DesignAuditThresholds.LadderMinNewSinksPermille)
        {
            goals.Add($"P7 {run.Key}: {share}‰ of the gold income in the new sinks");
        }
    }

    // P8 (strict): the campaigns of the town era used a new kind of unit; the fortress's catapult (printed as a goal).
    private void CheckLadderNewKinds(AuditRun[] ladder, List<string> failures, List<string> goals)
    {
        int used = ladder.Count(r => _newKinds.Any(k => r.Milestones.ContainsKey("storm_with:" + k)));
        int catapult = ladder.Count(r => r.Milestones.ContainsKey("storm_with:siege_catapult"));
        output.WriteLine($"P8 a new kind of unit in the campaigns of the town era: {used} of {ladder.Length} seeds (strict, ≥ {DesignAuditThresholds.LadderNewKindSeedsPermille}‰); the catapult of the fortress: {catapult} of {ladder.Length}");
        if (used * 1000 < ladder.Length * DesignAuditThresholds.LadderNewKindSeedsPermille)
        {
            failures.Add($"P8 {LadderBot}: a campaign with a new kind of unit on {used} of {ladder.Length} seeds");
        }

        if (catapult * 1000 < ladder.Length * DesignAuditThresholds.LadderNewKindSeedsPermille)
        {
            goals.Add($"P8 {LadderBot}: the catapult stormed on {catapult} of {ladder.Length} seeds (the fortress)");
        }
    }

    // P12 (strict): the AI grows without help — a war camp by day 32, a stronghold on days 36–55 on every seed, an engine in a raid by day 40 on enough seeds.
    private void CheckLadderGrowth(AuditRun[] ladder, List<string> failures)
    {
        int rams = 0;
        foreach (AuditRun run in ladder)
        {
            int? warcamp = FirstDay(run, "camp_level", l => l >= 1);
            int? stronghold = FirstDay(run, "camp_level", l => l >= 2);
            output.WriteLine($"P12 {run.Key}: the nearest camp is a war camp on day {warcamp?.ToString(CultureInfo.InvariantCulture) ?? "-"} (strict {DesignAuditThresholds.LadderWarcampFromDay}–{DesignAuditThresholds.LadderWarcampByDay}), a stronghold on day {stronghold?.ToString(CultureInfo.InvariantCulture) ?? "-"} ({DesignAuditThresholds.LadderStrongholdFromDay}–{DesignAuditThresholds.LadderStrongholdByDay}); an engine in a raid on day {run.DayOf("raid_with_engine")?.ToString("0.#", CultureInfo.InvariantCulture) ?? "-"}");
            if (warcamp is not { } w || w < DesignAuditThresholds.LadderWarcampFromDay || w > DesignAuditThresholds.LadderWarcampByDay)
            {
                failures.Add($"P12 {run.Key}: the war camp on day {warcamp?.ToString(CultureInfo.InvariantCulture) ?? "never"}, days {DesignAuditThresholds.LadderWarcampFromDay}–{DesignAuditThresholds.LadderWarcampByDay} wanted");
            }

            if (stronghold is not { } s || s < DesignAuditThresholds.LadderStrongholdFromDay || s > DesignAuditThresholds.LadderStrongholdByDay)
            {
                failures.Add($"P12 {run.Key}: the stronghold on day {stronghold?.ToString(CultureInfo.InvariantCulture) ?? "never"}, days {DesignAuditThresholds.LadderStrongholdFromDay}–{DesignAuditThresholds.LadderStrongholdByDay} wanted");
            }

            rams += run.DayOf("raid_with_engine") is { } d && d <= DesignAuditThresholds.LadderRamInRaidByDay ? 1 : 0;
        }

        if (rams * 1000 < ladder.Length * DesignAuditThresholds.LadderReachesHordeSeedsPermille)
        {
            failures.Add($"P12 {LadderBot}: an engine in an AI raid by day {DesignAuditThresholds.LadderRamInRaidByDay} on {rams} of {ladder.Length} seeds");
        }
    }

    // P13 and the exit of 4b: the bot gets to the Great Horde (strict), and beats it off (goal).
    private void CheckLadderHorde(AuditRun[] ladder, List<string> failures, List<string> goals)
    {
        int declared = ladder.Count(r => r.Milestones.ContainsKey("horde_announced"));
        int beaten = ladder.Count(r => r.Milestones.ContainsKey("horde_beaten"));
        output.WriteLine($"P13 the Horde declared on {declared} of {ladder.Length} seeds (≥ {DesignAuditThresholds.LadderReachesHordeSeedsPermille}‰), beaten off on {beaten} (goal ≥ {DesignAuditThresholds.LadderBeatsHordeSeedsPermille}‰)");
        if (declared * 1000 < ladder.Length * DesignAuditThresholds.LadderReachesHordeSeedsPermille)
        {
            failures.Add($"P13 {LadderBot}: the Horde declared on {declared} of {ladder.Length} seeds");
        }

        if (beaten * 1000 < ladder.Length * DesignAuditThresholds.LadderBeatsHordeSeedsPermille)
        {
            goals.Add($"P13 {LadderBot}: the Horde beaten off on {beaten} of {ladder.Length} seeds");
        }
    }

    // P9 (strict) and P10: the bot without one element — the full ladder is no tax (≥ 850 ‰ of the residents and the worth of the bot
    // without it, summed over the seeds), and the element pays in its own metric (printed; machines: the fallen of the campaigns).
    private void CheckLadderWithout(IReadOnlyList<AuditRun> runs, AuditRun[] ladder, List<string> failures, List<string> goals)
    {
        foreach (string name in _ladderWithout)
        {
            AuditRun[] without = [.. runs.Where(r => r.Strategy == name && r.Difficulty == Difficulty.Normal && r.Rows.Count >= 60)];
            long pop = 0, popWithout = 0, worth = 0, worthWithout = 0, lost = 0, lostWithout = 0;
            foreach (AuditRun run in without)
            {
                if (ladder.FirstOrDefault(r => r.Seed == run.Seed) is not { } full)
                {
                    continue;
                }

                int day = Math.Min(DesignAuditThresholds.LadderNoTaxDay, Math.Min(full.Rows.Count, run.Rows.Count));
                pop += At(full, day, "population");
                popWithout += At(run, day, "population");
                worth += At(full, day, "net_worth");
                worthWithout += At(run, day, "net_worth");
                lost += At(full, day, "campaign_lost");
                lostWithout += At(run, day, "campaign_lost");
            }

            if (popWithout == 0)
            {
                continue;
            }

            output.WriteLine($"P9 {name} on day {DesignAuditThresholds.LadderNoTaxDay}: residents {pop} against {popWithout} without the element ({pop * 1000 / popWithout}‰), worth {worth} against {worthWithout} ({(worthWithout == 0 ? 0 : worth * 1000 / worthWithout)}‰), strict ≥ {DesignAuditThresholds.LadderNoTaxPermille}‰; the fallen in campaigns {lost} against {lostWithout} (P10)");
            if (pop * 1000 < popWithout * DesignAuditThresholds.LadderNoTaxPermille || worth * 1000 < worthWithout * DesignAuditThresholds.LadderNoTaxPermille)
            {
                failures.Add($"P9 {name}: {LadderBot} has {pop} residents and {worth} worth against {popWithout} and {worthWithout} without the element — a tax");
            }

            if (name == "ladder_no_machines" && lostWithout * 1000 < lost * 1300)
            {
                goals.Add($"P10 {name}: the campaigns lost {lostWithout} without machines against {lost} with them (+30 % wanted)");
            }
        }
    }

    // P11 (goal): the charters do not dominate each other.
    private void CheckLadderCharters(IReadOnlyList<AuditRun> runs, List<string> goals)
    {
        foreach (ulong seed in runs.Where(r => r.Strategy == LadderBot).Select(r => r.Seed).Distinct().Order())
        {
            AuditRun[] trio = [.. runs.Where(r => r.Seed == seed && r.Difficulty == Difficulty.Normal && r.Rows.Count >= 60
                && r.Strategy is "design_bastion" or "design_raider" or LadderBot)];
            if (trio.Length < 3)
            {
                continue;
            }

            long minPop = trio.Min(r => r.Last.Long("population"));
            long maxPop = trio.Max(r => r.Last.Long("population"));
            long minWorth = trio.Min(r => r.Last.Long("net_worth"));
            long maxWorth = trio.Max(r => r.Last.Long("net_worth"));
            output.WriteLine($"P11 seed {seed}: residents {minPop}–{maxPop}, worth {minWorth}–{maxWorth} over the three charters");
            if ((maxPop - minPop) * 1000 > maxPop * DesignAuditThresholds.LadderCharterSpreadPermille
                || (maxWorth - minWorth) * 1000 > maxWorth * DesignAuditThresholds.LadderCharterSpreadPermille)
            {
                goals.Add($"P11 seed {seed}: the charters differ by more than {DesignAuditThresholds.LadderCharterSpreadPermille}‰ (residents {minPop}–{maxPop}, worth {minWorth}–{maxWorth})");
            }
        }
    }
}
