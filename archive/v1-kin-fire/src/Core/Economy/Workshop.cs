using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Heroes;

namespace Core.Economy;

/// <summary>
/// A building that runs a recipe (M3b, FR-ECO-02): its recipe and the input buffer. Created when a building with the
/// <c>craft</c> job is completed, kept over upgrades and moves, gone with the building (its buffer goes to the storages).
/// Residents fetch the inputs from the storages into <paramref name="Buffer"/> and run the cycles there
/// (<see cref="Jobs.JobKind.Craft"/>).
/// </summary>
/// <remarks>
/// Step 2 wave 2.3в (CUT-01): a workshop has no order of its own any more. It makes its product while the settlement's stock
/// of it is below the product's stock limit "hold N" (<see cref="WorkshopRules.CyclesWanted"/>); "hold 0" stops it.
/// </remarks>
/// <param name="Recipe">The recipe (<see cref="RecipeDef"/>) of the building type.</param>
/// <param name="Buffer">The inputs waiting at the workshop: stacks for two input sets of the recipe (<see cref="WorkshopRules.BufferFor"/>).</param>
public readonly record struct Workshop(DefId Recipe, Inventory Buffer) : IComponent
{
    /// <summary>Writes the recipe id value and the buffer.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Recipe.Value);
        Buffer.WriteState(writer);
    }
}
