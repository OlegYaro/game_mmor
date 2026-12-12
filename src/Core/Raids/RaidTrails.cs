using Core.Determinism;
using Core.Factions;
using Core.Sim;

namespace Core.Raids;

/// <summary>A mark of a trail in the save block: the tile, the kind by its name, the strength.</summary>
/// <param name="Tile">Tile index on the map.</param>
/// <param name="Kind">One of <see cref="RaidTrailNames.MarkKinds"/>.</param>
/// <param name="Strength">Strength when laid.</param>
public sealed record TrailMarkDto(int Tile, string Kind, int Strength);

/// <summary>A trail in the save block (<see cref="RaidTrail"/>): the faction by its number, the leg by its name.</summary>
/// <param name="Id">The trail's number.</param>
/// <param name="Source">The camp the raid came from.</param>
/// <param name="Faction">The raid's faction number.</param>
/// <param name="Party">The raid's party number.</param>
/// <param name="Leg">One of <see cref="RaidTrailNames.Legs"/>.</param>
/// <param name="LaidTick">The tick it was laid.</param>
/// <param name="Marks">The marks, from the town's end to the camp's.</param>
/// <param name="FurthestRead">The furthest mark read on it.</param>
/// <param name="TownTiles">Step 3b (A2-12): the town stretch of a way back, in the order written; written only when it has a tile.</param>
/// <param name="Fork">Step 3b, wave 3б.14 (A2-07): the fork of a way back; written only when it forks.</param>
public sealed record RaidTrailDto(int Id, int Source, int Faction, int Party, string Leg, long LaidTick, IReadOnlyList<TrailMarkDto> Marks, int FurthestRead,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<int>? TownTiles = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] TrailForkDto? Fork = null);

/// <summary>The fork of a way back in the save block (<see cref="TrailFork"/>, step 3b, wave 3б.14).</summary>
/// <param name="At">The mark of the trail where it forks.</param>
/// <param name="Marks">The marks of the side way, from the fork.</param>
/// <param name="FurthestRead">The furthest mark read on the side way.</param>
/// <param name="Walkers">How many walked the side way.</param>
/// <param name="MainWalkers">How many walked on along the trail.</param>
/// <param name="Letters">Letters sent about the fork.</param>
public sealed record TrailForkDto(int At, IReadOnlyList<TrailMarkDto> Marks, int FurthestRead, int Walkers, int MainWalkers, int Letters);

/// <summary>The save block of <see cref="RaidTrails"/>: the number of the next trail and the trails in number order.</summary>
/// <param name="NextId">Number the next trail gets.</param>
/// <param name="Trails">The trails kept, oldest first.</param>
public sealed record RaidTrailsDto(int NextId, IReadOnlyList<RaidTrailDto> Trails);

/// <summary>
/// The raids' trails on the world map (concept rework step 3b, A2-01, <see cref="TrailRules"/>): the newest
/// <see cref="Content.RaidTrailDef.MaxTrails"/> trails, oldest first, and the number of the next one. Part of the <c>factions</c> hash right
/// after the last raid, only once a trail was laid (<see cref="WriteState"/>), and saved as its own tail block of format v105
/// (<see cref="Write"/>, <see cref="Read"/>) whose natural default is «no trail yet».
/// </summary>
public sealed class RaidTrails : IStateHashable
{
    /// <summary>Marks the block in the <c>factions</c> hash.</summary>
    public const int HashMarker = -292;

    /// <summary>Number of the first trail.</summary>
    public const int FirstId = 1;

    /// <summary>Most tiles of the town stretch of a saved trail (the data's ceiling of <see cref="Content.RaidTrailDef.TownMaxTiles"/>).</summary>
    public const int MostTownTiles = 256;

    // Most marks a saved trail may have (the data's ceiling of RaidTrailDef.MaxMarks).
    private const int MostMarks = 64;

    private readonly List<RaidTrail> _trails = [];

    /// <summary>The trails kept, oldest first (in number order).</summary>
    public IReadOnlyList<RaidTrail> All => _trails;

    /// <summary>Number the next trail gets.</summary>
    public int NextId { get; private set; } = FirstId;

    /// <summary>True while no trail was ever laid: the state of every game before step 3b.</summary>
    public bool IsDefault => _trails.Count == 0 && NextId == FirstId;

    /// <summary>The trail numbered <paramref name="id"/>, or false.</summary>
    public bool TryGet(int id, out RaidTrail trail)
    {
        int at = _trails.FindIndex(t => t.Id == id);
        trail = at >= 0 ? _trails[at] : null!;
        return at >= 0;
    }

    /// <summary>Writes <see cref="HashMarker"/>, the next number, the count and every trail; nothing while <see cref="IsDefault"/>.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (IsDefault)
        {
            return;
        }

        writer.WriteInt32(HashMarker);
        writer.WriteInt32(NextId);
        writer.WriteInt32(_trails.Count);
        foreach (RaidTrail trail in _trails)
        {
            trail.WriteState(writer);
        }
    }

    /// <summary>The save block, or null while <see cref="IsDefault"/> (the file then has none).</summary>
    public RaidTrailsDto? Write() => IsDefault ? null
        : new RaidTrailsDto(NextId, [.. _trails.Select(t => new RaidTrailDto(t.Id, t.Source, t.Faction, t.Party, RaidTrailNames.Legs[(int)t.Leg], t.LaidTick,
            [.. t.Marks.Select(ToDto)], t.FurthestRead, t.TownTileList.Count == 0 ? null : [.. t.TownTileList],
            t.Fork is { } f ? new TrailForkDto(f.At, [.. f.Marks.Select(ToDto)], f.FurthestRead, f.Walkers, f.MainWalkers, f.Letters) : null))]);

    /// <summary>
    /// Loads the save block <paramref name="dto"/> into the trails of <paramref name="sim"/>, after its world (the faction table) is restored; null
    /// for none. Refused, with the block left empty, when a trail comes out of order or at or past the next number, names a camp not in the
    /// table, a faction that is no AI faction, a negative party, an unknown leg or mark kind, a tick in the future, no mark (only a way back still
    /// walked in the town may have none) or too many, a tile off the map, a negative strength, a furthest mark read that is not one of its marks,
    /// or a town stretch that is too long, off the map or on a way there.
    /// </summary>
    /// <returns>The first problem, or null when it was loaded.</returns>
    public static string? Read(Simulation sim, RaidTrailsDto? dto)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return dto is null ? null : "the trails in a simulation without a world";
        }

        RaidTrails state = world.Factions.Trails;
        state._trails.Clear();
        state.NextId = FirstId;
        if (dto is null)
        {
            return null;
        }

        if (dto.NextId < FirstId)
        {
            return $"the next trail number {dto.NextId} is out of range";
        }

        var loaded = new List<RaidTrail>();
        long tiles = (long)world.Size * world.Size;
        foreach (RaidTrailDto t in dto.Trails ?? [])
        {
            if (t is null || t.Id < FirstId || t.Id >= dto.NextId || (loaded.Count > 0 && loaded[^1].Id >= t.Id))
            {
                return $"trail {t?.Id}: out of order or not below the next number";
            }

            int leg = RaidTrailNames.IndexOf(RaidTrailNames.Legs, t.Leg);
            if (!StrategicSettlements.TryGet(world, t.Source, out _) || !FactionIds.IsAi(sim.Content, t.Faction) || t.Party < 0 || leg < 0
                || t.LaidTick < 0 || t.LaidTick > sim.Tick)
            {
                return $"trail {t.Id}: unknown camp {t.Source}, faction {t.Faction}, party {t.Party} or leg '{t.Leg}', or a tick in the future";
            }

            IReadOnlyList<TrailMarkDto> marks = t.Marks ?? [];
            bool retreat = (TrailLeg)leg == TrailLeg.Retreat;
            if (marks.Count > MostMarks || (marks.Count == 0 && !retreat) || t.FurthestRead < 0 || t.FurthestRead >= Math.Max(1, marks.Count))
            {
                return $"trail {t.Id}: {marks.Count} marks, or the furthest read {t.FurthestRead} is none of them";
            }

            IReadOnlyList<int> town = t.TownTiles ?? [];
            if (town.Count > MostTownTiles || (town.Count > 0 && !retreat) || town.Any(tile => tile < 0 || tile >= tiles))
            {
                return $"trail {t.Id}: a town stretch of {town.Count} tiles that is too long, off the map or on a way there";
            }

            if (MarksOf(marks, tiles) is not { } read)
            {
                return $"trail {t.Id}: a mark off the map, of an unknown kind or with a negative strength";
            }

            TrailFork? fork = null;
            if (t.Fork is { } f)
            {
                // Step 3b, wave 3б.14 (A2-07): a fork only on a way back with marks, at a mark between its ends; its side way starts at that mark.
                IReadOnlyList<TrailMarkDto> side = f.Marks ?? [];
                if (!retreat || f.At < 1 || f.At >= marks.Count - 1 || side.Count < 2 || side.Count > MostMarks || MarksOf(side, tiles) is not { } branch
                    || branch[0].Tile != read[f.At].Tile || f.FurthestRead < 0 || f.FurthestRead >= side.Count || f.Walkers < 1 || f.MainWalkers < 1 || f.Letters < 0)
                {
                    return $"trail {t.Id}: a fork at mark {f.At} that is off the trail, with {side.Count} marks, a furthest read, walkers or letters out of range";
                }

                fork = new TrailFork(f.At, branch, f.FurthestRead, f.Walkers, f.MainWalkers, f.Letters);
            }

            loaded.Add(new RaidTrail(t.Id, t.Source, (byte)t.Faction, t.Party, (TrailLeg)leg, t.LaidTick, read, t.FurthestRead, town.Count == 0 ? null : [.. town], fork));
        }

        state._trails.AddRange(loaded);
        state.NextId = dto.NextId;
        return null;
    }

    private static TrailMarkDto ToDto(TrailMark m) => new(m.Tile, RaidTrailNames.MarkKinds[(int)m.Kind], m.Strength);

    // The marks of the save, or null when one is off the map, of an unknown kind or negative.
    private static List<TrailMark>? MarksOf(IReadOnlyList<TrailMarkDto> marks, long tiles)
    {
        var read = new List<TrailMark>(marks.Count);
        foreach (TrailMarkDto m in marks)
        {
            int kind = RaidTrailNames.IndexOf(RaidTrailNames.MarkKinds, m?.Kind);
            if (m is null || m.Tile < 0 || m.Tile >= tiles || kind < 0 || m.Strength < 0)
            {
                return null;
            }

            read.Add(new TrailMark(m.Tile, (TrailMarkKind)kind, m.Strength));
        }

        return read;
    }

    /// <summary>Adds <paramref name="trail"/> under the next number and drops the oldest beyond <paramref name="keep"/>; returns the trail as kept.</summary>
    internal RaidTrail Add(RaidTrail trail, int keep)
    {
        RaidTrail numbered = trail with { Id = NextId++ };
        _trails.Add(numbered);
        while (_trails.Count > Math.Max(1, keep))
        {
            _trails.RemoveAt(0);
        }

        return numbered;
    }

    /// <summary>Puts <paramref name="trail"/> in the place of the trail with its number (nothing when it is gone).</summary>
    internal void Set(RaidTrail trail)
    {
        int at = _trails.FindIndex(t => t.Id == trail.Id);
        if (at >= 0)
        {
            _trails[at] = trail;
        }
    }

    /// <summary>Drops the trail numbered <paramref name="id"/> (nothing when it is gone); the next number stays.</summary>
    internal void Remove(int id) => _trails.RemoveAll(t => t.Id == id);

    /// <summary>The newest way back of party <paramref name="party"/> that has no mark yet (begun in the town), or null.</summary>
    internal RaidTrail? TownStretchOf(int party)
    {
        for (int i = _trails.Count - 1; i >= 0; i--)
        {
            if (_trails[i].Party == party && _trails[i].Leg == TrailLeg.Retreat && _trails[i].Marks.Count == 0)
            {
                return _trails[i];
            }
        }

        return null;
    }
}
