using Core.Determinism;

namespace Core.Sim;

/// <summary>
/// The hero and the <paramref name="Companions"/> travel across the world map to the explored tile (<paramref name="X"/>,
/// <paramref name="Y"/>) (M5 slice C5, FR-WORLD-16, FR-WORLD-12; <see cref="Travel.TravelRules.Begin"/>): they leave the map and
/// stand at the target when the travel time has passed, unless a threat at home stops them. Refused, with a
/// <see cref="Travel.TravelEventKind.Refused"/> event, for unexplored land, a target too near or unreachable, in an alarm or a
/// raid, in a fight, during the player's own raid, while travelling, or for a companion that cannot come. Saved since format v21.
/// </summary>
/// <param name="X">Target column.</param>
/// <param name="Y">Target row.</param>
/// <param name="Companions">The residents who come along (the hero always does), at most <see cref="Content.TravelBalanceDef.MaxCompanions"/>.</param>
public sealed record TravelCommand(int X, int Y, UnitSelection Companions) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "travel";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Travel.TravelRules.Begin(sim, X, Y, Companions);
    }

    /// <summary>Writes the target, then the companions.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(X);
        writer.WriteInt32(Y);
        Companions.WriteState(writer);
    }
}

/// <summary>
/// Calls the travel off (M5 slice C5; <see cref="Travel.TravelRules.Cancel"/>): the party stands where it has got to on its
/// route. Refused without a travelling party. Saved since format v21.
/// </summary>
public sealed record TravelCancelCommand : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "travel_cancel";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Travel.TravelRules.Cancel(sim);
    }

    /// <summary>Writes nothing: the command has no fields.</summary>
    public void WriteState(StateWriter writer) => ArgumentNullException.ThrowIfNull(writer);
}
