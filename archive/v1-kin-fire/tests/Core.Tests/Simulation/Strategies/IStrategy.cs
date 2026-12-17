using Core.Sim;

namespace Core.Tests.Sim.Strategies;

/// <summary>
/// A way to play a new game (design audit, stage 1A, <c>docs/audit/sim_report.md</c>): the runner calls
/// <see cref="Act"/> every <see cref="StrategyRunner.DecisionTicks"/> ticks with the bot's hands (<see cref="BotContext"/>);
/// the strategy reads the state and gives commands, like a player who looks at the screen every few seconds. A new
/// instance plays each run (strategies keep state of their own).
/// </summary>
internal interface IStrategy
{
    /// <summary>Short id (CSV file names, the summary table).</summary>
    string Name { get; }

    /// <summary>One line on what it does (the report).</summary>
    string Description { get; }

    /// <summary>One decision: read the state, give commands.</summary>
    void Act(BotContext bot);
}

/// <summary>A strategy of the audit's catalogue with the difficulties it is run on.</summary>
/// <param name="Name">Strategy id.</param>
/// <param name="Create">Makes a fresh instance for one run.</param>
/// <param name="Difficulties">Difficulties it is run on.</param>
/// <param name="Journal">
/// True for a bot of the night journal (step 2 wave 2.8, STEP2-PLAN.md row 27): an exploit or a with/without comparison that plays in the
/// night audit and writes its rows, with no threshold of its own; only the bugs of its runs (a crash, a broken ledger) fail the audit.
/// </param>
internal sealed record StrategyEntry(string Name, Func<IStrategy> Create, IReadOnlyList<Difficulty> Difficulties, bool Journal = false);
