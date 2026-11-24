using Core.Determinism;
using Core.Entities;
using Core.Sim;

namespace Core.Economy;

/// <summary>Save block of <see cref="TavernState"/> (format v25 tail block, wave 4b, Г4).</summary>
/// <param name="RumourTick">See <see cref="TavernState.LastRumourTick"/>.</param>
/// <param name="VeteranTick">See <see cref="TavernState.LastVeteranTick"/>.</param>
/// <param name="VeteranIndices">The living veterans' entity indices, ascending.</param>
/// <param name="VeteranGenerations">Their entity generations, in the same order.</param>
public sealed record TavernDto(long RumourTick, long VeteranTick, IReadOnlyList<int> VeteranIndices, IReadOnlyList<int> VeteranGenerations);

/// <summary>
/// The tavern's memory (wave 4b, Г4, <see cref="TavernRules"/>): the tick of the last rumour and of the last veteran, and the veterans living
/// in the settlement, who do not count towards the population threshold of the eras (<see cref="Buildings.Construction.EraPopulation"/>). Part
/// of the <c>economy</c> hash after the economy's own state, only while used, and saved as a tail block of format v25 (<see cref="Write"/>,
/// <see cref="Read"/>) whose natural default is «never bought, nobody hired»: a file without it is a game from before the wave.
/// </summary>
public sealed class TavernState : IStateHashable
{
    /// <summary>Marks the block in the <c>economy</c> hash.</summary>
    public const int HashMarker = -471;

    /// <summary>Value of the ticks before the first rumour or veteran.</summary>
    public const long Never = -1;

    private readonly List<EntityId> _veterans = [];

    /// <summary>The tick of the last rumour; <see cref="Never"/> before the first.</summary>
    public long LastRumourTick { get; internal set; } = Never;

    /// <summary>The tick of the last veteran; <see cref="Never"/> before the first.</summary>
    public long LastVeteranTick { get; internal set; } = Never;

    /// <summary>The veterans living in the settlement, by entity index.</summary>
    public IReadOnlyList<EntityId> Veterans => _veterans;

    /// <summary>True while nothing was bought nor hired: the state of every game before wave 4b.</summary>
    public bool IsDefault => LastRumourTick == Never && LastVeteranTick == Never && _veterans.Count == 0;

    /// <summary>True when <paramref name="resident"/> is a veteran of the tavern.</summary>
    public bool IsVeteran(EntityId resident) => _veterans.Contains(resident);

    /// <summary>The veterans that are living residents of <paramref name="world"/> now (one who fell this tick is dropped at the tick's end).</summary>
    public int CountLiving(Simulation sim, GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        int count = 0;
        foreach (EntityId veteran in _veterans)
        {
            count += sim.Entities.IsAlive(veteran) && world.Residents.Has(veteran) ? 1 : 0;
        }

        return count;
    }

    /// <summary>Writes <see cref="HashMarker"/>, both ticks and the veterans; nothing while <see cref="IsDefault"/>.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (IsDefault)
        {
            return;
        }

        writer.WriteInt32(HashMarker);
        writer.WriteInt64(LastRumourTick);
        writer.WriteInt64(LastVeteranTick);
        writer.WriteInt32(_veterans.Count);
        foreach (EntityId veteran in _veterans)
        {
            veteran.WriteState(writer);
        }
    }

    /// <summary>The save block, or null while <see cref="IsDefault"/> (the file then has none).</summary>
    public TavernDto? Write() => IsDefault
        ? null
        : new TavernDto(LastRumourTick, LastVeteranTick, [.. _veterans.Select(v => v.Index)], [.. _veterans.Select(v => v.Generation)]);

    /// <summary>
    /// Loads the save block <paramref name="dto"/> into <paramref name="sim"/>'s tavern after its world is restored; null for none. Refused, with
    /// the tavern left at its default, when a tick lies outside the game, the lists differ in length, or a veteran is no living resident or comes
    /// out of order.
    /// </summary>
    /// <returns>The first problem, or null when it was loaded.</returns>
    public static string? Read(Simulation sim, TavernDto? dto)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return dto is null ? null : "a tavern in a simulation without a world";
        }

        TavernState state = world.Tavern;
        state.LastRumourTick = Never;
        state.LastVeteranTick = Never;
        state._veterans.Clear();
        if (dto is null)
        {
            return null;
        }

        IReadOnlyList<int> indices = dto.VeteranIndices ?? [];
        IReadOnlyList<int> generations = dto.VeteranGenerations ?? [];
        if (dto.RumourTick < Never || dto.RumourTick > sim.Tick || dto.VeteranTick < Never || dto.VeteranTick > sim.Tick || indices.Count != generations.Count)
        {
            return $"tavern: rumour tick {dto.RumourTick}, veteran tick {dto.VeteranTick} or {indices.Count} veterans with {generations.Count} generations";
        }

        var veterans = new List<EntityId>();
        for (int i = 0; i < indices.Count; i++)
        {
            var veteran = new EntityId(indices[i], generations[i]);
            if (indices[i] < 0 || generations[i] < 0 || !sim.Entities.IsAlive(veteran) || !world.Residents.Has(veteran)
                || (veterans.Count > 0 && veterans[^1].Index >= veteran.Index))
            {
                return $"tavern veteran {veteran}: no living resident, or out of order";
            }

            veterans.Add(veteran);
        }

        state.LastRumourTick = dto.RumourTick;
        state.LastVeteranTick = dto.VeteranTick;
        state._veterans.AddRange(veterans);
        return null;
    }

    /// <summary>Adds <paramref name="veteran"/> in its place by entity index.</summary>
    internal void Add(EntityId veteran)
    {
        int insert = _veterans.FindIndex(v => v.Index > veteran.Index);
        _veterans.Insert(insert < 0 ? _veterans.Count : insert, veteran);
    }

    /// <summary>Drops the veterans that are no living residents any more (fallen, gone); true when one was dropped.</summary>
    internal bool Prune(Simulation sim, GameWorld world) =>
        _veterans.RemoveAll(v => !sim.Entities.IsAlive(v) || !world.Residents.Has(v)) > 0;
}
