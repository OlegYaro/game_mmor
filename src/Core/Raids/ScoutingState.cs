using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Residents;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// A scout of a scout lodge out to a camp (wave 4b, Г3; <see cref="Scouting"/>): it left the map at <paramref name="StartTick"/>, watches
/// the camp until <paramref name="WatchEndTick"/> and is back next to its lodge at <paramref name="HomeTick"/>.
/// </summary>
/// <param name="Scout">The resident (state <see cref="ResidentState.Travelling"/> while out).</param>
/// <param name="Lodge">The lodge that sent it; it may be gone by the time the scout is back.</param>
/// <param name="Settlement">The camp it looks at.</param>
/// <param name="FromTile">The tile the scout left the map from: its way back finds a free tile reachable from it.</param>
/// <param name="StartTick">The tick it left.</param>
/// <param name="WatchEndTick">The tick its look at the camp ends: it is lost then, or takes what it saw home.</param>
/// <param name="HomeTick">The tick it is back next to the lodge with its report.</param>
/// <param name="Report">What it saw (an intel record of the player), from <paramref name="WatchEndTick"/> on; null before, or when the camp was gone.</param>
/// <param name="Purpose">
/// Concept rework step 1 (Р5): a look at a known camp (<see cref="ScoutPurpose.Camp"/>, every trip before it) or a search on the last raid's
/// track (<see cref="ScoutPurpose.Track"/>, <see cref="ScoutPurpose.TrackLost"/> once the track was lost). A trip on the track may have no
/// lodge (<see cref="EntityId.None"/>): a resident went by himself.
/// </param>
public sealed record ScoutTrip(EntityId Scout, EntityId Lodge, int Settlement, int FromTile, long StartTick, long WatchEndTick, long HomeTick, IntelRecord? Report,
    ScoutPurpose Purpose = ScoutPurpose.Camp)
    : IStateHashable
{
    /// <summary>Marks the purpose of a trip on the track in the hash (a look at a camp writes none, so a game without a track hashes as before).</summary>
    public const int PurposeMarker = -451;

    /// <summary>True for a search on the last raid's track.</summary>
    public bool OnTrack => Purpose != ScoutPurpose.Camp;

    /// <summary>Writes every field in declaration order, the report after a presence flag, the purpose behind its marker only when on the track.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Scout.WriteState(writer);
        Lodge.WriteState(writer);
        writer.WriteInt32(Settlement);
        writer.WriteInt32(FromTile);
        writer.WriteInt64(StartTick);
        writer.WriteInt64(WatchEndTick);
        writer.WriteInt64(HomeTick);
        writer.WriteBool(Report is not null);
        Report?.WriteState(writer);
        if (OnTrack)
        {
            writer.WriteInt32(PurposeMarker);
            writer.WriteByte((byte)Purpose);
        }
    }
}

/// <summary>What a scout's trip is for (concept rework step 1, Р5). Append only: saves name it by <see cref="ScoutPurposeNames.Names"/>.</summary>
public enum ScoutPurpose : byte
{
    /// <summary>A look at a known camp («Разведать»).</summary>
    Camp = 0,

    /// <summary>A search for the last raid's camp on its track («Пойти по следу»).</summary>
    Track = 1,

    /// <summary>The same once the track was lost: the scout searches on, longer, and then finds the camp.</summary>
    TrackLost = 2,
}

/// <summary>Save names of <see cref="ScoutPurpose"/> (snake_case, indexed by value, append only).</summary>
public static class ScoutPurposeNames
{
    /// <summary>Names of <see cref="ScoutPurpose"/>.</summary>
    public static IReadOnlyList<string> Names { get; } = ["camp", "track", "track_lost"];
}

/// <summary>
/// One <see cref="ScoutTrip"/> in the save block: the entities by index and generation, the report as an intel record of the save; the purpose
/// (concept rework step 1, format v25 without a bump) only for a trip on the track, so a file without it reads as a look at a camp.
/// </summary>
public sealed record ScoutTripDto(int ScoutIndex, int ScoutGeneration, int LodgeIndex, int LodgeGeneration, int Settlement, int FromTile, long StartTick,
    long WatchEndTick, long HomeTick, IntelRecordDto? Report,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Purpose = null);

/// <summary>
/// The scouts out of the scout lodges (wave 4b, Г3): one <see cref="ScoutTrip"/> per scout, by the scout's entity index. Part of the hash
/// only while not <see cref="IsDefault"/> (<see cref="WriteState"/>), and saved as its own block (<see cref="Write"/>, <see cref="Read"/>):
/// a tail block of format v25 whose natural default is «no scout out», so a file without it goes on tick for tick.
/// </summary>
public sealed class ScoutingState : IStateHashable
{
    /// <summary>Marks the block in the hash.</summary>
    public const int HashMarker = -450;

    private readonly List<ScoutTrip> _trips = [];

    /// <summary>The trips, by the scout's entity index.</summary>
    public IReadOnlyList<ScoutTrip> Trips => _trips;

    /// <summary>True while no scout is out: the state of every game before wave 4b.</summary>
    public bool IsDefault => _trips.Count == 0;

    /// <summary>The trip of <paramref name="scout"/>, or false.</summary>
    public bool TryGet(EntityId scout, out ScoutTrip trip)
    {
        int at = _trips.FindIndex(t => t.Scout == scout);
        trip = at >= 0 ? _trips[at] : null!;
        return at >= 0;
    }

    /// <summary>Writes <see cref="HashMarker"/>, the count and every trip; nothing while <see cref="IsDefault"/>.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (IsDefault)
        {
            return;
        }

        writer.WriteInt32(HashMarker);
        writer.WriteInt32(_trips.Count);
        foreach (ScoutTrip trip in _trips)
        {
            trip.WriteState(writer);
        }
    }

    /// <summary>The save block, or null while <see cref="IsDefault"/> (the file then has none).</summary>
    public IReadOnlyList<ScoutTripDto>? Write(ContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return IsDefault ? null : [.. _trips.Select(t => new ScoutTripDto(t.Scout.Index, t.Scout.Generation, t.Lodge.Index, t.Lodge.Generation, t.Settlement,
            t.FromTile, t.StartTick, t.WatchEndTick, t.HomeTick, t.Report is { } r ? ToDto(content, r) : null,
            t.OnTrack ? ScoutPurposeNames.Names[(int)t.Purpose] : null))];
    }

    /// <summary>
    /// Loads the save block <paramref name="dto"/> into the scouting of <paramref name="sim"/>, after its world (entities, residents, the faction
    /// table) is restored; null for none. Refused, with the block left empty, when a trip names a scout that is no living resident off the map,
    /// a settlement not in the table, a tile off the map, ticks out of order (or a report before its look ended), a report of another
    /// observer or settlement or with an unknown engine, or comes out of order.
    /// </summary>
    /// <returns>The first problem, or null when it was loaded.</returns>
    public static string? Read(Simulation sim, IReadOnlyList<ScoutTripDto>? dto)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return dto is null ? null : "scouting in a simulation without a world";
        }

        ScoutingState state = world.Scouting;
        state._trips.Clear();
        if (dto is null)
        {
            return null;
        }

        var loaded = new List<ScoutTrip>(dto.Count);
        foreach (ScoutTripDto t in dto)
        {
            var scout = new EntityId(t?.ScoutIndex ?? -1, t?.ScoutGeneration ?? -1);
            if (t is null || !sim.Entities.IsAlive(scout) || !world.Residents.TryGet(scout, out Resident resident) || resident.State != ResidentState.Travelling
                || (loaded.Count > 0 && loaded[^1].Scout.Index >= scout.Index))
            {
                return $"scout {scout}: no resident off the map, or out of order";
            }

            if (!StrategicSettlements.TryGet(world, t.Settlement, out _) || t.FromTile < 0 || t.FromTile >= world.Size * world.Size
                || t.LodgeIndex < 0 || t.LodgeGeneration < 0)
            {
                return $"scout {scout}: unknown settlement {t.Settlement}, lodge or tile";
            }

            if (t.StartTick > sim.Tick || t.WatchEndTick <= t.StartTick || t.HomeTick < t.WatchEndTick || t.HomeTick <= sim.Tick
                || (t.Report is not null && t.WatchEndTick > sim.Tick))
            {
                return $"scout {scout}: ticks out of order";
            }

            IntelRecord? report = t.Report is { } r ? FromDto(sim.Content, r) : null;
            if ((t.Report is not null && report is null)
                || (report is not null && (report.Observer != FactionIds.Player || report.Settlement != t.Settlement || report.SeenTick > sim.Tick)))
            {
                return $"scout {scout}: a report of another observer, settlement or tick, or with an unknown engine";
            }

            // Concept rework step 1: the purpose of a trip on the track (none: a look at a camp, as every trip before it).
            int purpose = t.Purpose is null ? (int)ScoutPurpose.Camp : IndexOf(ScoutPurposeNames.Names, t.Purpose);
            if (purpose < 0 || (t.Purpose is not null && purpose == (int)ScoutPurpose.Camp))
            {
                return $"scout {scout}: unknown purpose '{t.Purpose}'";
            }

            loaded.Add(new ScoutTrip(scout, new EntityId(t.LodgeIndex, t.LodgeGeneration), t.Settlement, t.FromTile, t.StartTick, t.WatchEndTick,
                t.HomeTick, report, (ScoutPurpose)purpose));
        }

        state._trips.AddRange(loaded);
        return null;
    }

    /// <summary>Puts <paramref name="trip"/> in its place, replacing the scout's.</summary>
    internal void Set(ScoutTrip trip)
    {
        int at = _trips.FindIndex(t => t.Scout == trip.Scout);
        if (at >= 0)
        {
            _trips[at] = trip;
            return;
        }

        int insert = _trips.FindIndex(t => t.Scout.Index > trip.Scout.Index);
        _trips.Insert(insert < 0 ? _trips.Count : insert, trip);
    }

    /// <summary>Removes the trip of <paramref name="scout"/>, if any.</summary>
    internal void Remove(EntityId scout) => _trips.RemoveAll(t => t.Scout == scout);

    private static int IndexOf(IReadOnlyList<string> names, string name)
    {
        for (int i = 0; i < names.Count; i++)
        {
            if (string.Equals(names[i], name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private static IntelRecordDto ToDto(ContentCatalog content, IntelRecord r) =>
        new(r.Observer, r.Settlement, r.SeenTick, r.GarrisonLow, r.GarrisonHigh, r.Shooters, r.GateLevel, r.WallLevel, r.Towers, r.Cauldron,
            [.. r.EnginesSeen.Select(e => content.Get(e).Id)], r.PrepFlags, r.WatchedTick);

    // An intel record of the save; null when a number is out of range or an engine is unknown or out of order.
    private static IntelRecord? FromDto(ContentCatalog content, IntelRecordDto r)
    {
        if (r.Observer is < 0 or > byte.MaxValue || r.GarrisonLow < -1 || r.GarrisonHigh < r.GarrisonLow || (r.GarrisonLow < 0) != (r.GarrisonHigh < 0)
            || r.Shooters < 0 || r.GateLevel is < 0 or > byte.MaxValue || r.WallLevel is < 0 or > byte.MaxValue || r.Towers is < 0 or > byte.MaxValue
            || r.WatchedTick > r.SeenTick)
        {
            return null;
        }

        var engines = new List<DefId>();
        foreach (string id in r.EnginesSeen ?? [])
        {
            if (!content.TryGetId(id ?? string.Empty, out DefId engine) || content.Get(engine) is not UnitDef { Engine: not null }
                || (engines.Count > 0 && engine.Value <= engines[^1].Value))
            {
                return null;
            }

            engines.Add(engine);
        }

        return new IntelRecord((byte)r.Observer, r.Settlement, r.SeenTick, r.GarrisonLow, r.GarrisonHigh, r.Shooters, (byte)r.GateLevel, (byte)r.WallLevel,
            (byte)r.Towers, r.Cauldron, engines, r.PrepFlags, r.WatchedTick);
    }
}
