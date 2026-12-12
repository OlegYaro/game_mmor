using System.Globalization;

namespace Core.Tests.Sim.Strategies;

/// <summary>A bound of one gauge metric: a ceiling (the value must not go above it) or a floor, for the quick and the full profile.</summary>
/// <param name="Metric">The metric's id (<see cref="StepTwoGauge"/>).</param>
/// <param name="Strategy">The bot.</param>
/// <param name="Ceiling">True: the value must stay at or below the bound; false: at or above.</param>
/// <param name="Quick">The bound of the quick profile (512, 30 days).</param>
/// <param name="Full">The bound of the full profile (2048, 90 days).</param>
internal sealed record GaugeLimit(string Metric, string Strategy, bool Ceiling, double Quick, double Full)
{
    /// <summary>The bound of the profile this run uses.</summary>
    public double Bound => StepTwoGaugeThresholds.FullProfile ? Full : Quick;

    public bool Holds(double value) => Ceiling ? value <= Bound : value >= Bound;

    public string Describe() => string.Create(CultureInfo.InvariantCulture, $"{(Ceiling ? "≤" : "≥")} {Bound:0.#}");
}

/// <summary>
/// The gauge's bounds (concept rework step 2, wave 2.0 «Мерка», STEP2-PLAN.md row 27 and STEP2-GAUGE.md). They are a regression net,
/// not goals: each was set from the measure «before» of 03.12.2026 (the game at commit 2b49080a, normal, seeds 1001, 2002, 3003, 4004)
/// with a margin for the noise between the seeds, so a cut of step 2 that makes the game poorer or harder for the novice shows at once.
/// A cut that changes a metric on purpose lowers or raises its bound here, with the reason in STEP2-GAUGE.md and PROGRESS.md.
/// <para>
/// The goals of the plan stay apart (STEP2-PLAN.md §6 «Как меряем»): the novice's town no later than day 26 and its laborers idle at
/// about 100 ‰ or less (step 1's criteria), all idle ≤ 200 ‰ after step 2, the novice repelling raids no worse than step 1 (2 of 8.5 on
/// the 2048 map; «as many as design» waits for Р15 and A2-28 in step 4), the decisions per hour at least 80 % of the measure before and
/// the wait between the goals in the middle of the party not longer than before.
/// </para>
/// </summary>
internal static class StepTwoGaugeThresholds
{
    /// <summary>True when the gauge runs the full profile (<c>GAUGE_FULL=1</c>: the map 2048, 90 days).</summary>
    public static bool FullProfile => Environment.GetEnvironmentVariable("GAUGE_FULL") == "1";

    /// <summary>Every bound of the gauge. The comments give the measure before (quick | full) and, where the plan has one, the goal.</summary>
    public static readonly GaugeLimit[] Limits =
    [
        // Metric 1: the novice's town day (mean; a seed without a town counts the run's days) and the seeds that reach it.
        // Before: 21.5 (20–23) | 21.8 (21–22), 4 of 4 seeds both. Goal: no later than day 26 on every seed (step 1's criterion).
        new(StepTwoGauge.TownDay, "novice_hints", Ceiling: true, Quick: 24, Full: 24),
        new(StepTwoGauge.TownSeeds, "novice_hints", Ceiling: false, Quick: 4, Full: 4),

        // Metric 2: the real idle time of all residents and the laborers' idle time.
        // Before, all: novice 196 (177–234) | 247 (232–268), design 174 (118–216) | 281 (238–313). Goal: ≤ 200 ‰ after step 2.
        // Before, laborers: novice 35 | 74, design 13 | 56. Goal: about 100 ‰ or less (step 1's criterion).
        new(StepTwoGauge.Idle, "novice_hints", Ceiling: true, Quick: 240, Full: 290),
        new(StepTwoGauge.Idle, "design", Ceiling: true, Quick: 220, Full: 320),
        new(StepTwoGauge.LaborerIdle, "novice_hints", Ceiling: true, Quick: 60, Full: 100),
        new(StepTwoGauge.LaborerIdle, "design", Ceiling: true, Quick: 40, Full: 85),

        // Metric 3: the raids repelled. Before: novice 333 (2 of 6) | 242 (8 of 33), design 875 (7 of 8) | 842 (32 of 38).
        // Goal: the novice no worse than step 1; «as many as design» waits for Р15 and A2-28 (step 4). Design's invariant is 700 (DesignAuditThresholds.DesignMinRepelledPermille, SIM-001).
        new(StepTwoGauge.Repelled, "novice_hints", Ceiling: false, Quick: 160, Full: 180),
        new(StepTwoGauge.Repelled, "design", Ceiling: false, Quick: 700, Full: 750),

        // Metric 5: «не обеднело». The decisions per real hour at ×1 from day 12 on: before novice 7.7 | 5.9, design 25.6 | 26.7;
        // the bound is the plan's own «at least 80 % of the measure before». The longest wait between two milestones on the days
        // 12–30 | 12–60, the worst seed; goal: not longer than before (+3 days of noise). Step 2 wave 2.5: a milestone is whatever the
        // advisor ticks off — a problem that was the main one and holds again (the goals panel's warnings, the same rule), the prologue,
        // the steps of the way, the arc's milestones. Its measure before is the goals panel's on HEAD 3204cbdf (same bots and seeds, the
        // same rule): novice 5.2 | 9, design 6.4 | 5.2 days (the measure of wave 2.0 was 5.8 | 7.4 and 14.9 | 13.9).
        // Step 4 milestone 4.14 (AX70, AX72, AX89; STEP2-GAUGE.md «Веха 4.14»): the novice's full bound is re-set by the same rule, 80 % of the
        // measure after wave 4.14 — 4.5 (4.3 / 4.5 / 4.5 / 4.6) → 3.6 (was 4.7 = 80 % of step 2's 5.9): the levy (A3-22: fewer lost raids, fewer
        // hirings after them) and no drill (CUT-16) cut it on purpose. The quick bound stays 6 (80 % of its 7.0 would be 5.6, a looser one).
        // The plan's goal «80 % of step 2's measure» (4.72) is not met and stays open in AX89.
        new(StepTwoGauge.DecisionsPerHour, "novice_hints", Ceiling: false, Quick: 6, Full: 3.6),
        new(StepTwoGauge.DecisionsPerHour, "design", Ceiling: false, Quick: 20.5, Full: 21.3),
        new(StepTwoGauge.GoalGap, "novice_hints", Ceiling: true, Quick: 8.2, Full: 12),
        new(StepTwoGauge.GoalGap, "design", Ceiling: true, Quick: 9.4, Full: 8.2),

        // Wave 2.9 (the night audit's red AO14 and AX28, STEP2-GAUGE.md «Волна 2.9»): the worth of design against max_pop (the settlement
        // without any army) and the gold design holds on the last day. Measured on 06.12.2026 on HEAD cfeb50d4 (normal, seeds 1001, 2002,
        // 3003, 4004), the bound is the measure with a margin: worth 802.6 ‰ (24052 against 29968) | 1050 ‰ (90925 against 86583); gold
        // 1884 (1516–2391) | 15744 (14493–17937). The night audit sees the same two at 60 days: worth 839–871 ‰ against the goal 900 (AX26),
        // gold 6.2–7.6 thousand against the ceiling 5000 (AX28); the gauge only keeps them from getting worse unnoticed.
        // Step 4 milestone 4.14 (AX70, AX87, AX89; STEP2-GAUGE.md «Веха 4.14»): the gold's bounds are re-set by the same rule — the measure
        // after wave 4.14 with the margin of wave 2.9 (×1.327 quick, ×1.270 full), rounded down to a hundred: 2574.3 (2987 / 2611 / 2063 / 2636)
        // → 3400 (was 2500, red since 4.5) | 19 994.3 (21 711 / 17 790 / 19 354 / 21 122) → 25 300 (was 20 000, red in 4.13, green now by
        // 5.7 only). The soldiers out of the residents (A3-22) and the taken camp's income (A3-21) raise the gold on purpose; the sink is the
        // mercenaries of wave 4.26. The night audit's goal (AX28, 5000 at 60 days) stays where it was.
        new(StepTwoGauge.WorthVsMaxPop, "design", Ceiling: false, Quick: 750, Full: 950),
        new(StepTwoGauge.DesignGold, "design", Ceiling: true, Quick: 3400, Full: 25300),

        // Step 3a wave 3а.3б (AX14, STEP3A-GAUGE.md «Волна 3а.3б»): the novice's residents on the last day, the mean over the seeds. The
        // measure before wave 3а.3 (commit 263b4b52, a copy by git archive, same bots and seeds): 31.3 (32 / 32 / 28 / 33) | 48.3
        // (60 / 11 / 62 / 60: seed 2002 already lost its town in 23 campaigns); the bound is that measure less the noise between the
        // seeds. Wave 3а.3 broke it unseen (32 | 20: 20 / 21 / 19 / 20, the arc led the novice into 11–21 lost campaigns).
        new(StepTwoGauge.NovicePopulation, "novice_hints", Ceiling: false, Quick: 27, Full: 40),
    ];

    /// <summary>The bound of a measured value, or null when it has none.</summary>
    public static GaugeLimit? Of(GaugeValue value) => Limits.FirstOrDefault(l => l.Metric == value.Metric && l.Strategy == value.Strategy);
}
