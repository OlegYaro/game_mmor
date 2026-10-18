using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Heroes;

namespace Core.Economy;

/// <summary>
/// A building that runs a recipe (M3b, FR-ECO-02): the player's order and the input buffer. Created when a building
/// with the <c>craft</c> job is completed, kept over upgrades and moves, gone with the building (its buffer goes to the
/// storages). Residents fetch the inputs from the storages into <paramref name="Buffer"/> and run the cycles there
/// (<see cref="Jobs.JobKind.Craft"/>).
/// </summary>
/// <param name="Recipe">The recipe (<see cref="RecipeDef"/>) of the building type.</param>
/// <param name="Ordered">
/// Cycles the player ordered last ("make N"); 0 without an order; <see cref="Unlimited"/> for "keep making while there are
/// inputs and room for the output".
/// </param>
/// <param name="Remaining">Cycles still to run of that order, 0 to <paramref name="Ordered"/>; <see cref="Unlimited"/> with an unlimited order.</param>
/// <param name="Buffer">The inputs waiting at the workshop: stacks for two input sets of the recipe (<see cref="WorkshopRules.BufferFor"/>).</param>
public readonly record struct Workshop(DefId Recipe, int Ordered, int Remaining, Inventory Buffer) : IComponent
{
    /// <summary>
    /// Value of <see cref="Ordered"/> and <see cref="Remaining"/> (and the count of <see cref="Sim.SetWorkshopOrderCommand"/>)
    /// for an unlimited order: the workshop runs its recipe for as long as the storages hold inputs and take the output.
    /// </summary>
    public const int Unlimited = -1;

    /// <summary>True for an unlimited order (<see cref="Unlimited"/>); it never counts down.</summary>
    public bool IsUnlimited => Ordered == Unlimited;

    /// <summary>Writes the recipe id value, the order, the remaining cycles and the buffer.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Recipe.Value);
        writer.WriteInt32(Ordered);
        writer.WriteInt32(Remaining);
        Buffer.WriteState(writer);
    }
}
