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
/// <remarks>
/// The order modes of the window «Производство» (iteration 2, В5): «Сделать N» (<paramref name="Ordered"/> N), «Держать N»
/// (<paramref name="Keep"/> N, no order), «Бесконечно» (<see cref="Unlimited"/>) and «Стоп» (all 0).
/// </remarks>
/// <param name="Recipe">The recipe (<see cref="RecipeDef"/>) of the building type.</param>
/// <param name="Ordered">
/// Cycles the player ordered last ("make N"); 0 without an order; <see cref="Unlimited"/> for "keep making while there are
/// inputs and room for the output".
/// </param>
/// <param name="Remaining">Cycles still to run of that order, 0 to <paramref name="Ordered"/>; <see cref="Unlimited"/> with an unlimited order.</param>
/// <param name="Buffer">The inputs waiting at the workshop: stacks for two input sets of the recipe (<see cref="WorkshopRules.BufferFor"/>).</param>
/// <param name="Keep">
/// Iteration 2 (В5, «Держать N»): the workshop makes its output while the main storages (and the loads on their way there) hold
/// fewer than this many (<see cref="WorkshopKeepState"/>); 0 without. Set only without an order (<paramref name="Ordered"/> and
/// <paramref name="Remaining"/> 0). A v24 field with a natural default: saves without it load as 0.
/// </param>
public readonly record struct Workshop(DefId Recipe, int Ordered, int Remaining, Inventory Buffer, int Keep = 0) : IComponent
{
    /// <summary>
    /// Value of <see cref="Ordered"/> and <see cref="Remaining"/> (and the count of <see cref="Sim.SetWorkshopOrderCommand"/>)
    /// for an unlimited order: the workshop runs its recipe for as long as the storages hold inputs and take the output.
    /// </summary>
    public const int Unlimited = -1;

    /// <summary>Marker of the «держать N» tail of <see cref="WriteState"/> (written only with a <see cref="Keep"/>).</summary>
    public const int KeepHashMarker = -291;

    /// <summary>True for an unlimited order (<see cref="Unlimited"/>); it never counts down.</summary>
    public bool IsUnlimited => Ordered == Unlimited;

    /// <summary>True in the mode «Держать N» (<see cref="Keep"/> above 0).</summary>
    public bool IsKeeping => Keep > 0;

    /// <summary>True when the player asked for anything: an order (limited or not) or a «держать N».</summary>
    public bool HasOrder => Ordered != 0 || Keep > 0;

    /// <summary>
    /// Writes the recipe id value, the order, the remaining cycles and the buffer; then, only with a <see cref="Keep"/>, the
    /// marker <see cref="KeepHashMarker"/> and the keep (a workshop without one hashes as before iteration 2).
    /// </summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Recipe.Value);
        writer.WriteInt32(Ordered);
        writer.WriteInt32(Remaining);
        Buffer.WriteState(writer);
        if (Keep != 0)
        {
            writer.WriteInt32(KeepHashMarker);
            writer.WriteInt32(Keep);
        }
    }
}
