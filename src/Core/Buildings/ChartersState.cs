using Core.Content;
using Core.Determinism;
using Core.Sim;

namespace Core.Buildings;

/// <summary>Save block of <see cref="CharterState"/> (format v25 tail block, wave 4b, Г2).</summary>
/// <param name="Charter">The charter chosen (<see cref="CharterDef.Id"/>).</param>
/// <param name="ActiveFromTick">The tick its effects start.</param>
public sealed record CharterDto(string Charter, long ActiveFromTick);

/// <summary>
/// The town hall's charter (wave 4b, Г2, <see cref="CharterRules"/>): the charter chosen and the tick its effects start. Part of the
/// <c>pois</c> hash after the chief, only while a charter was chosen, and saved as a tail block of format v25 (<see cref="Write"/>,
/// <see cref="Read"/>) whose natural default is «no charter yet»: a file without it is a game from before the wave and goes on tick for tick.
/// </summary>
public sealed class CharterState : IStateHashable
{
    /// <summary>Marks the block in the <c>pois</c> hash.</summary>
    public const int HashMarker = -470;

    /// <summary>The charter chosen; empty before the first choice.</summary>
    public string Charter { get; internal set; } = string.Empty;

    /// <summary>The tick the chosen charter's effects start (the choice's tick for the first, the change's delay later for a change); -1 without one.</summary>
    public long ActiveFromTick { get; internal set; } = -1;

    /// <summary>True before the first choice: the state of every game before wave 4b.</summary>
    public bool IsDefault => Charter.Length == 0;

    /// <summary>Writes <see cref="HashMarker"/>, the charter and the tick; nothing while <see cref="IsDefault"/>.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (IsDefault)
        {
            return;
        }

        writer.WriteInt32(HashMarker);
        writer.WriteString(Charter);
        writer.WriteInt64(ActiveFromTick);
    }

    /// <summary>The save block, or null while <see cref="IsDefault"/> (the file then has none).</summary>
    public CharterDto? Write() => IsDefault ? null : new CharterDto(Charter, ActiveFromTick);

    /// <summary>
    /// Loads the save block <paramref name="dto"/> into <paramref name="sim"/>'s charter after its world is restored; null for none. Refused, with
    /// no charter, when it names no charter of the data or its start lies before the game or past the change's delay.
    /// </summary>
    /// <returns>The first problem, or null when it was loaded.</returns>
    public static string? Read(Simulation sim, CharterDto? dto)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return dto is null ? null : "a charter in a simulation without a world";
        }

        CharterState state = world.Charter;
        state.Charter = string.Empty;
        state.ActiveFromTick = -1;
        if (dto is null)
        {
            return null;
        }

        long latest = sim.Tick + ((long)sim.Content.Charters.DelayDays * sim.Calendar.TicksPerDay);
        if (sim.Content.Charters.CharterOf(dto.Charter) is null || dto.ActiveFromTick < 0 || dto.ActiveFromTick > latest)
        {
            return $"charter '{dto.Charter}' from tick {dto.ActiveFromTick}: no such charter, or its start is out of range";
        }

        state.Charter = dto.Charter;
        state.ActiveFromTick = dto.ActiveFromTick;
        return null;
    }
}
