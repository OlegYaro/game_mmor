using System.Text.Json.Serialization;
using Core.Determinism;
using Core.Factions;
using Core.Sim;

namespace Core.Raids;

/// <summary>A clue in the save block (<see cref="Clue"/>): the kind and the source by their names.</summary>
/// <param name="Kind">One of <see cref="InvestigationNames.Kinds"/>.</param>
/// <param name="From">One of <see cref="InvestigationNames.Sources"/>.</param>
/// <param name="Tick">The tick it came.</param>
/// <param name="A">The first number of the kind.</param>
/// <param name="B">The second number of the kind.</param>
/// <param name="C">The third number of the kind.</param>
/// <param name="Excluded">The places it crossed out, as bits over the candidates.</param>
/// <param name="Origin">Step 3b, wave 3б.15 (A2-39): the tile a bearing was taken from; absent for every other kind (an optional field of v105).</param>
public sealed record ClueDto(string Kind, string From, long Tick, int A, int B, int C, ulong Excluded,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Origin = null);

/// <summary>
/// An investigation in the save block (<see cref="Investigation"/>): the faction by its number; the places left are not written, they follow
/// from the clues.
/// </summary>
/// <param name="Id">The investigation's number.</param>
/// <param name="Source">The camp the raid came from.</param>
/// <param name="Faction">The raid's faction number.</param>
/// <param name="Party">The raid's party number.</param>
/// <param name="OpenedTick">The tick it opened.</param>
/// <param name="Candidates">The keys of the places, in their strict order.</param>
/// <param name="Clues">The clues, in the order they came.</param>
/// <param name="Level">What the player knows, 0–4.</param>
/// <param name="ClosedTick">The tick it closed, or -1 while open.</param>
public sealed record InvestigationDto(int Id, int Source, int Faction, int Party, long OpenedTick, IReadOnlyList<int> Candidates, IReadOnlyList<ClueDto> Clues,
    int Level, long ClosedTick);

/// <summary>The save block of <see cref="Investigations"/>: the number of the next investigation and the investigations kept, oldest first.</summary>
/// <param name="NextId">Number the next investigation gets.</param>
/// <param name="Items">The investigations kept, in number order.</param>
public sealed record InvestigationsDto(int NextId, IReadOnlyList<InvestigationDto> Items);

/// <summary>
/// The investigations of the raids on the player (concept rework step 3b, A2-03, <see cref="SearchRules"/>): the newest
/// <see cref="Content.SearchDef.MaxOpen"/>, oldest first, and the number of the next one. Part of the <c>combat</c> hash after the scouts, only once
/// an investigation was opened (<see cref="WriteState"/>), and saved as its own tail block of format v105 (<see cref="Write"/>, <see cref="Read"/>)
/// whose natural default is «none yet».
/// </summary>
public sealed class Investigations : IStateHashable
{
    /// <summary>Marks the block in the hash.</summary>
    public const int HashMarker = -460;

    /// <summary>Marks the clues of every investigation in the hash.</summary>
    public const int CluesMarker = -461;

    /// <summary>Number of the first investigation.</summary>
    public const int FirstId = 1;

    /// <summary>Most places of an investigation (the bits of <see cref="Investigation.Alive"/>).</summary>
    public const int MostCandidates = 64;

    /// <summary>Most investigations a save may keep (the data's ceiling of <see cref="Content.SearchDef.MaxOpen"/>).</summary>
    public const int MostKept = 8;

    /// <summary>Most clues a saved investigation may have.</summary>
    public const int MostClues = 256;

    private readonly List<Investigation> _items = [];

    /// <summary>The investigations kept, oldest first (in number order).</summary>
    public IReadOnlyList<Investigation> All => _items;

    /// <summary>Number the next investigation gets.</summary>
    public int NextId { get; private set; } = FirstId;

    /// <summary>True while none was ever opened: the state of every game before step 3b.</summary>
    public bool IsDefault => _items.Count == 0 && NextId == FirstId;

    /// <summary>The investigation numbered <paramref name="id"/>, or false.</summary>
    public bool TryGet(int id, out Investigation investigation)
    {
        int at = _items.FindIndex(i => i.Id == id);
        investigation = at >= 0 ? _items[at] : null!;
        return at >= 0;
    }

    /// <summary>Writes <see cref="HashMarker"/>, the next number, the count and every investigation; nothing while <see cref="IsDefault"/>.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (IsDefault)
        {
            return;
        }

        writer.WriteInt32(HashMarker);
        writer.WriteInt32(NextId);
        writer.WriteInt32(_items.Count);
        foreach (Investigation investigation in _items)
        {
            investigation.WriteState(writer);
        }
    }

    /// <summary>The save block, or null while <see cref="IsDefault"/> (the file then has none).</summary>
    public InvestigationsDto? Write() => IsDefault ? null
        : new InvestigationsDto(NextId, [.. _items.Select(i => new InvestigationDto(i.Id, i.Source, i.Faction, i.Party, i.OpenedTick, [.. i.Candidates],
            [.. i.Clues.Select(c => new ClueDto(InvestigationNames.Kinds[(int)c.Kind], InvestigationNames.Sources[(int)c.From], c.Tick, c.A, c.B, c.C, c.Excluded,
                c.Kind == ClueKind.Bearing ? c.Origin : null))],
            i.Level, i.ClosedTick))]);

    /// <summary>
    /// Loads the save block <paramref name="dto"/> into the investigations of <paramref name="sim"/>, after its world (the map and the faction
    /// table) is restored; null for none. Refused, with the block left empty, when an investigation comes out of order or at or past the next
    /// number, or there are too many; names a camp not in the table, a faction that is no AI faction, a negative party or a tick out of range; has
    /// no place, too many, a place that is no site of the map or no camp of the table, or places out of their order or twice; a clue of an unknown
    /// kind or source, of a tick out of range, crossing out a place that is none of its own or one an earlier clue crossed out; a level out of
    /// range, a found camp still open, or a closing tick out of range.
    /// </summary>
    /// <returns>The first problem, or null when it was loaded.</returns>
    public static string? Read(Simulation sim, InvestigationsDto? dto)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return dto is null ? null : "the investigations in a simulation without a world";
        }

        Investigations state = world.Investigations;
        state._items.Clear();
        state.NextId = FirstId;
        if (dto is null)
        {
            return null;
        }

        IReadOnlyList<InvestigationDto> items = dto.Items ?? [];
        if (dto.NextId < FirstId || items.Count > MostKept)
        {
            return $"the next investigation number {dto.NextId} is out of range, or {items.Count} are kept";
        }

        var loaded = new List<Investigation>(items.Count);
        foreach (InvestigationDto i in items)
        {
            if (i is null || i.Id < FirstId || i.Id >= dto.NextId || (loaded.Count > 0 && loaded[^1].Id >= i.Id))
            {
                return $"investigation {i?.Id}: out of order or not below the next number";
            }

            if (!StrategicSettlements.TryGet(world, i.Source, out _) || !FactionIds.IsAi(sim.Content, i.Faction) || i.Party < 0 || i.OpenedTick < 0
                || i.OpenedTick > sim.Tick)
            {
                return $"investigation {i.Id}: unknown camp {i.Source} or faction {i.Faction}, a negative party, or a tick out of range";
            }

            if (Problem(sim, world, i) is { } problem)
            {
                return $"investigation {i.Id}: {problem}";
            }

            List<Clue> clues = [];
            ulong crossed = 0;
            foreach (ClueDto c in i.Clues ?? [])
            {
                int kind = RaidTrailNames.IndexOf(InvestigationNames.Kinds, c?.Kind);
                int from = RaidTrailNames.IndexOf(InvestigationNames.Sources, c?.From);
                ulong full = SearchRules.MaskOf(i.Candidates.Count);
                if (c is null || kind < 0 || from < 0 || c.Tick < i.OpenedTick || c.Tick > sim.Tick || (c.Excluded & ~full) != 0 || (c.Excluded & crossed) != 0)
                {
                    return $"investigation {i.Id}: a clue of an unknown kind or source, a tick out of range, or crossing out a place it may not";
                }

                // Step 3b, wave 3б.15 (A2-39): a bearing names the tile it was taken from, on the map; no other clue names one.
                bool bearing = (ClueKind)kind == ClueKind.Bearing;
                if (bearing ? c.Origin is not { } origin || origin < 0 || origin >= (long)world.Size * world.Size : c.Origin is not null)
                {
                    return $"investigation {i.Id}: a bearing without its tile on the map, or another clue with one";
                }

                crossed |= c.Excluded;
                clues.Add(new Clue((ClueKind)kind, (ClueFrom)from, c.Tick, c.A, c.B, c.C, c.Excluded, c.Origin ?? Clue.NoOrigin));
            }

            if (clues.Count > MostClues)
            {
                return $"investigation {i.Id}: {clues.Count} clues";
            }

            loaded.Add(new Investigation(i.Id, i.Source, (byte)i.Faction, i.Party, i.OpenedTick, [.. i.Candidates], SearchRules.MaskOf(i.Candidates.Count) & ~crossed,
                clues, (byte)i.Level, i.ClosedTick));
        }

        state._items.AddRange(loaded);
        state.NextId = dto.NextId;
        return null;
    }

    /// <summary>Adds <paramref name="investigation"/> under the next number; returns it as kept.</summary>
    internal Investigation Add(Investigation investigation)
    {
        Investigation numbered = investigation with { Id = NextId++ };
        _items.Add(numbered);
        return numbered;
    }

    /// <summary>Puts <paramref name="investigation"/> in the place of the one with its number (nothing when it is gone).</summary>
    internal void Set(Investigation investigation)
    {
        int at = _items.FindIndex(i => i.Id == investigation.Id);
        if (at >= 0)
        {
            _items[at] = investigation;
        }
    }

    /// <summary>Drops the oldest investigation and returns it (null when none is kept).</summary>
    internal Investigation? DropOldest()
    {
        if (_items.Count == 0)
        {
            return null;
        }

        Investigation oldest = _items[0];
        _items.RemoveAt(0);
        return oldest;
    }

    // The places, the level and the closing of a saved investigation (see Read).
    private static string? Problem(Simulation sim, GameWorld world, InvestigationDto i)
    {
        IReadOnlyList<int> keys = i.Candidates ?? [];
        if (keys.Count is 0 or > MostCandidates)
        {
            return $"{keys.Count} places";
        }

        for (int k = 0; k < keys.Count; k++)
        {
            if (!SearchRules.TryTileOf(world, keys[k], out _) || (k > 0 && SearchRules.CompareKeys(keys[k - 1], keys[k]) >= 0))
            {
                return $"place {keys[k]} is no site or camp, or out of order";
            }
        }

        bool closed = i.ClosedTick != FactionTable.Never;
        if (i.Level is < Investigation.Nothing or > Investigation.Scouted || (i.Level >= Investigation.Found && !closed)
            || (closed && (i.ClosedTick < i.OpenedTick || i.ClosedTick > sim.Tick)))
        {
            return $"level {i.Level} or closing tick {i.ClosedTick} out of range";
        }

        return null;
    }
}
