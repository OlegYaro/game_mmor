namespace Core.Tests.Sim.Strategies;

/// <summary>
/// The design regression's thresholds (design audit, stage 1A), in one place so they are easy to tune. Two tiers, checked
/// over every seed of a strategy (<see cref="DesignAuditTests"/>):
/// <list type="bullet">
/// <item><b>Invariants</b>: obviously true of any working game; a violation fails the test.</item>
/// <item><b>Goals</b>: what docs/MVP.md promises a player who follows the design ("отбили набег орков → сами разграбили и
/// уничтожили лагерь"). On 01.11.2026 several are not met (findings SIM-xxx of docs/audit/sim_report.md); a violation is
/// printed and fails the test only with <c>DESIGN_AUDIT_STRICT=1</c>. Once the design is fixed, make them strict.</item>
/// </list>
/// When the design changes on purpose, change the number here and say why in docs/audit/sim_report.md.
/// </summary>
internal static class DesignAuditThresholds
{
    // ------------------------------------------------------------ invariants

    /// <summary>No run may crash or break an invariant (ledger, stacks, loads, population cap).</summary>
    public const int MaxBugsPerRun = 0;

    /// <summary>Doing nothing builds nothing and brings nobody: the idle run ends with this many residents at most.</summary>
    public const int IdleMaxPopulation = 0;

    /// <summary>Playing by design on peaceful (no raids), the settlement has at least this many residents on day 30 (the slowest seed had 14).</summary>
    public const int DesignPeacefulMinPopulationDay30 = 10;

    /// <summary>Playing by design, the village era (town hall) comes no later than this day.</summary>
    public const int DesignVillageByDay = 15;

    // ------------------------------------------------------------ goals (MVP promises; strict only with DESIGN_AUDIT_STRICT=1)

    /// <summary>Playing by design on normal, the settlement has at least this many residents on day 30.</summary>
    public const int GoalDesignMinPopulationDay30 = 8;

    /// <summary>Playing by design on normal, nobody leaves hungry more often than this over the run.</summary>
    public const int GoalDesignMaxHungryDepartures = 2;

    /// <summary>Playing by design on normal, at least one raid is beaten (every raider dead) by the end of the run (60 days).</summary>
    public const int GoalDesignRaidsBeaten = 1;

    /// <summary>Playing by design, the own raid plunders an orc camp by the end of the run (60 days).</summary>
    public const bool GoalDesignPlundersACamp = true;

    /// <summary>
    /// Playing by design on normal, the settlement ends with at least this share (permille) of the population of the same
    /// seed's "max_pop" run (no army at all): an army must not cost more people than it saves.
    /// </summary>
    public const int GoalDesignPopulationVsNoArmyPermille = 800;

    /// <summary>The hero alone (no residents) earns at most this share (permille) of the design settlement's net worth: residents must matter.</summary>
    public const int GoalHeroSoloWorthVsDesignPermille = 250;
}
