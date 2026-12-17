using Core.Determinism;
using Core.Factions;

namespace Core.Sim;

/// <summary>
/// Developer helper (step 4, wave 4.14, A3-33): settlement <paramref name="Settlement"/>, off the map, becomes a stronghold whose hall has a chief (the first
/// level of <c>campaign.json chiefHall.levels</c> of its race) with <paramref name="Garrison"/> garrison points — for the screenshots of the chief's hall
/// on a young map. Refused in the log for a settlement on the map, a stand or without a chief's hall in the data.
/// </summary>
/// <param name="Settlement">The settlement's number.</param>
/// <param name="Garrison">Its garrison points.</param>
public sealed record DevStrongholdCommand(int Settlement, int Garrison) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "dev_stronghold";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ChiefHallRules.DevMakeStronghold(sim, Settlement, Garrison);
    }

    /// <summary>Writes the settlement and the garrison.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Settlement);
        writer.WriteInt32(Garrison);
    }
}
