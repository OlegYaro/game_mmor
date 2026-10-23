using Core.Content;
using Core.Sim;

namespace Core.Factions;

/// <summary>
/// Relations between factions (P-18, P-27, ADR 0014 a): the race's start relation (the base) plus the sum of the pair's
/// modifiers with their decay, clamped to −100…100. Slice C1 adds the modifiers (with the mirror for good factions,
/// merging beyond the limit, the hourly decay and the console command); in this build the relation is the base alone and
/// no modifier can be added.
/// </summary>
public static class RelationRules
{
    /// <summary>
    /// The relation between factions <paramref name="a"/> and <paramref name="b"/> (either order): 100 for a faction with
    /// itself, the race's <see cref="RaceDef.StartRelation"/> between the player and a race, 0 between two races. Slice C1
    /// adds the modifiers of the pair.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">An unknown faction.</exception>
    public static int Get(Simulation sim, int a, int b)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ContentCatalog content = sim.Content;
        if (!FactionIds.IsValid(content, a) || !FactionIds.IsValid(content, b))
        {
            throw new ArgumentOutOfRangeException(nameof(a), $"Unknown faction {a} or {b}.");
        }

        if (a == b)
        {
            return FactionBalanceDef.RelationMax;
        }

        if (a == FactionIds.Player || b == FactionIds.Player)
        {
            return FactionIds.RaceOf(content, a == FactionIds.Player ? b : a).StartRelation;
        }

        return 0;
    }

    /// <summary>
    /// Adds a modifier of <paramref name="reason"/> about <paramref name="param"/> to the pair (<paramref name="a"/>,
    /// <paramref name="b"/>) and its mirror for the good factions; true when it was added. Slice C1 carries it out; in this
    /// build nothing is added (a warning is logged) and the result is false.
    /// </summary>
    public static bool Add(Simulation sim, int a, int b, DefId reason, int param)
    {
        ArgumentNullException.ThrowIfNull(sim);
        sim.Log.Write(sim.Tick, Logging.LogLevel.Warning, "factions", "Relation modifier {reason} for {a}-{b} not added: relations arrive with slice C1",
            Logging.LogField.Of("reason", reason.Value), Logging.LogField.Of("a", a), Logging.LogField.Of("b", b));
        return false;
    }

    /// <summary>Executes <see cref="DevRelationCommand"/>: a <c>debug</c> modifier of <paramref name="delta"/> between the player and <paramref name="faction"/> (slice C1).</summary>
    internal static void DevAdd(Simulation sim, string faction, int delta) =>
        M4CommandOutcome.NotYet(sim, DevRelationCommand.KindName, "C1", $"{faction} {delta}");
}
