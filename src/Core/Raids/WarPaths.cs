using Core.Determinism;
using Core.Factions;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// The war path of a camp to the player's town on the world map (concept rework step 3b, WLD-11, <see cref="WarPathRules"/>): the tiles of the
/// coarse route its first raid planned, from the camp's end to the town's, how worn it is and when a raid last walked it.
/// </summary>
/// <param name="Source">The camp whose raids walk it.</param>
/// <param name="Nodes">The route's tiles, from the camp's end (index 0) to a meeting tile next to the town's center (the last).</param>
/// <param name="Wear">How worn it is: <see cref="Content.WarPathDef.WearPerRaid"/> for every raid, <see cref="Content.WarPathDef.WearPerSurvivor"/> for every survivor home.</param>
/// <param name="LastUsedTick">The tick a raid last set out on it or came home along it: it fades from then on.</param>
public sealed record WarPath(int Source, IReadOnlyList<int> Nodes, int Wear, long LastUsedTick) : IStateHashable
{
    /// <summary>Writes every field in declaration order, the nodes with their count first.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Source);
        writer.WriteInt32(Nodes.Count);
        foreach (int node in Nodes)
        {
            writer.WriteInt32(node);
        }

        writer.WriteInt32(Wear);
        writer.WriteInt64(LastUsedTick);
    }

    /// <inheritdoc />
    public bool Equals(WarPath? other) =>
        other is not null && Source == other.Source && Nodes.SequenceEqual(other.Nodes) && Wear == other.Wear && LastUsedTick == other.LastUsedTick;

    /// <inheritdoc />
    public override int GetHashCode() => (((Source * 31) + Nodes.Count) * 31) + Wear;
}

/// <summary>A war path in the save block (<see cref="WarPath"/>).</summary>
/// <param name="Source">The camp whose raids walk it.</param>
/// <param name="Nodes">The route's tiles, from the camp's end to the town's.</param>
/// <param name="Wear">How worn it is.</param>
/// <param name="LastUsedTick">The tick a raid last walked it.</param>
public sealed record WarPathDto(int Source, IReadOnlyList<int> Nodes, int Wear, long LastUsedTick);

/// <summary>
/// The camps' war paths (concept rework step 3b, WLD-11, <see cref="WarPathRules"/>): at most one per camp, in camp order. Part of the
/// <c>factions</c> hash right after the trails, only once a path exists (<see cref="WriteState"/>), and saved as its own tail block of format v105
/// (<see cref="Write"/>, <see cref="Read"/>) whose natural default is «no path yet».
/// </summary>
public sealed class WarPaths : IStateHashable
{
    /// <summary>Marks the block in the <c>factions</c> hash.</summary>
    public const int HashMarker = -293;

    /// <summary>Most tiles of a saved path (a route over the coarse travel graph across the largest map is far shorter).</summary>
    public const int MostNodes = 4096;

    private readonly List<WarPath> _paths = [];

    /// <summary>The paths, in camp order.</summary>
    public IReadOnlyList<WarPath> All => _paths;

    /// <summary>True while no camp has a path: the state of every game before step 3b and of one whose paths all faded.</summary>
    public bool IsDefault => _paths.Count == 0;

    /// <summary>The path of camp <paramref name="source"/>, or false.</summary>
    public bool TryGet(int source, out WarPath path)
    {
        int at = _paths.FindIndex(p => p.Source == source);
        path = at >= 0 ? _paths[at] : null!;
        return at >= 0;
    }

    /// <summary>Writes <see cref="HashMarker"/>, the count and every path; nothing while <see cref="IsDefault"/>.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (IsDefault)
        {
            return;
        }

        writer.WriteInt32(HashMarker);
        writer.WriteInt32(_paths.Count);
        foreach (WarPath path in _paths)
        {
            path.WriteState(writer);
        }
    }

    /// <summary>The save block, or null while <see cref="IsDefault"/> (the file then has none).</summary>
    public IReadOnlyList<WarPathDto>? Write() => IsDefault ? null : [.. _paths.Select(p => new WarPathDto(p.Source, [.. p.Nodes], p.Wear, p.LastUsedTick))];

    /// <summary>
    /// Loads the save block <paramref name="dto"/> into the paths of <paramref name="sim"/>, after its world (the faction table) is restored; null
    /// for none. Refused, with the block left empty, when a path comes out of camp order or twice, names a camp not in the table, has no tile or
    /// too many, a tile off the map, a negative wear or a tick before the start or in the future.
    /// </summary>
    /// <returns>The first problem, or null when it was loaded.</returns>
    public static string? Read(Simulation sim, IReadOnlyList<WarPathDto>? dto)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return dto is null ? null : "the war paths in a simulation without a world";
        }

        WarPaths state = world.Factions.WarPaths;
        state._paths.Clear();
        if (dto is null)
        {
            return null;
        }

        var loaded = new List<WarPath>(dto.Count);
        long tiles = (long)world.Size * world.Size;
        foreach (WarPathDto p in dto)
        {
            if (p is null || (loaded.Count > 0 && loaded[^1].Source >= p.Source) || !StrategicSettlements.TryGet(world, p.Source, out _))
            {
                return $"war path of camp {p?.Source}: out of order, twice or of a camp not in the table";
            }

            IReadOnlyList<int> nodes = p.Nodes ?? [];
            if (nodes.Count is 0 or > MostNodes || nodes.Any(n => n < 0 || n >= tiles) || p.Wear < 0 || p.LastUsedTick < 0 || p.LastUsedTick > sim.Tick)
            {
                return $"war path of camp {p.Source}: {nodes.Count} tiles, a tile off the map, a negative wear or a tick out of range";
            }

            loaded.Add(new WarPath(p.Source, [.. nodes], p.Wear, p.LastUsedTick));
        }

        state._paths.AddRange(loaded);
        return null;
    }

    /// <summary>Puts <paramref name="path"/> in the place of its camp's path, or adds it in camp order.</summary>
    internal void Set(WarPath path)
    {
        int at = _paths.FindIndex(p => p.Source == path.Source);
        if (at >= 0)
        {
            _paths[at] = path;
            return;
        }

        int before = _paths.FindIndex(p => p.Source > path.Source);
        _paths.Insert(before < 0 ? _paths.Count : before, path);
    }

    /// <summary>Drops every path <paramref name="fades"/> holds for; the number dropped.</summary>
    internal int RemoveWhere(Predicate<WarPath> fades) => _paths.RemoveAll(fades);
}
