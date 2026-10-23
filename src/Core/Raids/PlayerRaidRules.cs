using Core.Sim;

namespace Core.Raids;

/// <summary>
/// The player's own raid on a faction camp (FR-WAR-09, FR-WAR-10, ADR 0014). Slice C6 carries it out (the party of the
/// hero and up to 12 fighters, plunder or destroy); in this build the mode command is turned down.
/// </summary>
public static class PlayerRaidRules
{
    /// <summary>Executes <see cref="SetRaidModeCommand"/> (slice C6).</summary>
    internal static void SetMode(Simulation sim, int settlement, string mode) =>
        M4CommandOutcome.NotYet(sim, SetRaidModeCommand.KindName, "C6", $"{settlement} {mode}");
}
