using Core.Determinism;
using Core.Entities;

namespace Core.Jobs;

/// <summary>
/// The player's wish for a garrison building (barracks, tower; 24.10.2026, save format v11): how many soldiers it should
/// hold and whether free residents are recruited by themselves until it does. A garrison building without the component
/// wants as many as it has places (<see cref="WorkCrews.TryGetGarrison"/>) and recruits nobody by itself. The component
/// goes with the building.
/// </summary>
/// <remarks>
/// Set by <see cref="Sim.SetGarrisonCommand"/>; <see cref="Sim.AssignWorkerCommand"/> on a garrison moves the target with
/// the crew (+1 raises it to the crew when below, −1 lowers it to the crew when above). The target is kept even above the
/// places of the current level (an upgrade or a cancelled one changes the places); the wanted count is the smaller of both.
/// </remarks>
/// <param name="Target">How many soldiers it should hold, 0 to <see cref="MaxTarget"/>.</param>
/// <param name="AutoRecruit">True when free residents join by themselves until the crew reaches the target.</param>
public readonly record struct GarrisonOrder(int Target, bool AutoRecruit) : IComponent
{
    /// <summary>Highest target a save may hold (above any garrison's places in the data).</summary>
    public const int MaxTarget = 1000;

    /// <summary>Writes the target and the flag.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Target);
        writer.WriteBool(AutoRecruit);
    }
}
