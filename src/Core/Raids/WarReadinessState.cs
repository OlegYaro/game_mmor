using Core.Determinism;
using Core.Sim;

namespace Core.Raids;

/// <summary>The save block of <see cref="WarReadinessState"/>: the last step of the readiness told, by its id.</summary>
/// <param name="Step">Id of the highest step told (<see cref="Content.ReadinessStepDef.Id"/>).</param>
public sealed record WarReadinessDto(string Step);

/// <summary>
/// The steps of the player's readiness for war already told (concept rework step 4, wave 4.4, A3-01, <see cref="WarReadiness.Hour"/>): only for the
/// letters, the readiness itself is never kept. Part of the <c>factions</c> hash after the Horde, only once a step was told (<see cref="WriteState"/>),
/// and saved as its own block (<see cref="Write"/>, <see cref="Read"/>): a tail block of format v105 whose natural default is «nothing told».
/// </summary>
public sealed class WarReadinessState : IStateHashable
{
    /// <summary>Marks the block in the <c>factions</c> hash.</summary>
    public const int HashMarker = -509;

    /// <summary>How many steps of the data were told (the highest told is the step of this number, from 1); 0: none.</summary>
    public int Told { get; private set; }

    /// <summary>True while no step was told.</summary>
    public bool IsDefault => Told == 0;

    /// <summary>Writes <see cref="HashMarker"/> and <see cref="Told"/>; nothing while <see cref="IsDefault"/>.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (IsDefault)
        {
            return;
        }

        writer.WriteInt32(HashMarker);
        writer.WriteInt32(Told);
    }

    /// <summary>The save block, or null while <see cref="IsDefault"/> (the file then has none).</summary>
    public WarReadinessDto? Write(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return IsDefault || sim.Content.Raids.WarReadiness is not { } def || Told > def.Steps.Count ? null : new WarReadinessDto(def.Steps[Told - 1].Id);
    }

    /// <summary>
    /// Loads the save block <paramref name="dto"/> into the readiness of <paramref name="sim"/>, after its world is restored; null for none (nothing
    /// told). Refused, with the block left at its default, when the step is no step of the data.
    /// </summary>
    /// <returns>The first problem, or null when it was loaded.</returns>
    public static string? Read(Simulation sim, WarReadinessDto? dto)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return dto is null ? null : "the readiness for war in a simulation without a world";
        }

        WarReadinessState state = world.Factions.Readiness;
        state.Told = 0;
        if (dto is null)
        {
            return null;
        }

        IReadOnlyList<Content.ReadinessStepDef> steps = sim.Content.Raids.WarReadiness?.Steps ?? [];
        for (int i = 0; i < steps.Count; i++)
        {
            if (string.Equals(steps[i].Id, dto.Step, StringComparison.Ordinal))
            {
                state.Told = i + 1;
                return null;
            }
        }

        return $"the readiness step '{dto.Step}' is unknown";
    }

    /// <summary>The steps up to number <paramref name="told"/> are told.</summary>
    internal void Tell(int told) => Told = told;
}
