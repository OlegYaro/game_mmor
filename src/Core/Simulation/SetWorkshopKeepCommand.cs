using Core.Determinism;
using Core.Entities;

namespace Core.Sim;

/// <summary>
/// «Держать N» of a workshop (iteration 2, В5, window «Производство»): the workshop makes its output while the main storages hold
/// fewer than <paramref name="Count"/> of it (<see cref="Economy.WorkshopKeepState"/>); the order is cleared. 0 removes the keep
/// (the workshop stops). Ignored (logged) for anything but a finished workshop of the settlement or a negative count.
/// </summary>
/// <param name="Building">The workshop building.</param>
/// <param name="Count">The stock to keep, 0 or more.</param>
public sealed record SetWorkshopKeepCommand(EntityId Building, int Count) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "set_workshop_keep";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Economy.WorkshopKeepState.OrderKeep(sim, Building, Count);
    }

    /// <summary>Writes the building and the count.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Building.WriteState(writer);
        writer.WriteInt32(Count);
    }
}
