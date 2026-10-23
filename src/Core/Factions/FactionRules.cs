using Core.Content;
using Core.Sim;

namespace Core.Factions;

/// <summary>
/// The factions on the strategic layer (ADR 0014 a, в; FR-FAC-01…04, 09). The slices fill it in this order: C1 sets the
/// table up (settlements from the generated sites, no anger, no modifiers, the grace period) at a new game and after
/// loading a table that is not set up, and runs the hourly part (relations fade, settlements grow, garrisons and
/// treasuries); C3 adds anger, the raid decision and the parties; C6 materializes the settlements. In this build (C0)
/// the table stays <see cref="FactionTable.NotSetUp"/>, so the system has nothing to run.
/// </summary>
public static class FactionRules
{
    /// <summary>
    /// The <c>factions</c> system (<see cref="FactionSystem"/>): nothing to run while the table is not set up, which is the
    /// case in every game of this build (slice C1 sets it up).
    /// </summary>
    internal static void Update(Simulation sim) => ArgumentNullException.ThrowIfNull(sim);

    /// <summary>
    /// Called once by <see cref="Simulation.CreateNewGame(ContentCatalog, NewGameOptions, Logging.SimLog?)"/> after the hero
    /// exists. Slice C1 sets the table up here; in this build a new game keeps the empty table
    /// (<see cref="FactionTable.Empty"/>), exactly like a save from before format v10.
    /// </summary>
    internal static void InitializeNewGame(Simulation sim) => ArgumentNullException.ThrowIfNull(sim);

    /// <summary>
    /// Called by <see cref="Simulation.Restore"/> after every part of a game is loaded. Slice C1 sets up a table that is not
    /// set up (saves from before v10 and from C0 builds) as a new game would, with a grace period of
    /// <c>max(90 000, load tick + 18 000)</c> (ADR 0014 е); in this build the loaded table stays as it is.
    /// </summary>
    internal static void AfterLoad(Simulation sim) => ArgumentNullException.ThrowIfNull(sim);

    /// <summary>
    /// True when factions <paramref name="a"/> and <paramref name="b"/> fight each other: different factions whose relation
    /// (<see cref="RelationRules.Get"/>) is at or below <see cref="FactionBalanceDef.HostileRelation"/>. Slice C1 adds "or a
    /// fight between them is going on" with the modifiers; until then the relation is the races' start relation, so the
    /// player and the orcs (−80) are hostile, the player and the humans (+20) are not.
    /// </summary>
    public static bool IsHostile(Simulation sim, int a, int b)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return a != b && RelationRules.Get(sim, a, b) <= sim.Content.Factions.HostileRelation;
    }
}
