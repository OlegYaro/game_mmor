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
/// track (<see cref="ScoutPurpose.Track"/>). A trip on the track may have no lodge (<see cref="EntityId.None"/>): a resident went by himself.
/// </param>
/// <param name="TrailId">Step 3b (A2-06): the trail the scout reads (<see cref="RaidTrails"/>); 0 for a look at a camp.</param>
/// <param name="MarkIndex">The mark of the trail the scout stands at (the last one he read, or the one he walks to while <see cref="ScoutMode.ToTrail"/>).</param>
/// <param name="Tile">Where the scout is now on the strategic layer (the token on the map); -1 for a look at a camp.</param>
/// <param name="NextTick">
/// The tick of the scout's next step on the track (<see cref="TrackReading"/>): his next read or circle, or his coming home once he turned home;
/// -1 for a look at a camp.
/// </param>
/// <param name="Misses">Circles walked in vain in a row since the last mark read.</param>
/// <param name="Mode">What the scout on the track does now.</param>
/// <param name="Path">The tiles the scout passed on the track, oldest first (at most <see cref="MostPathTiles"/>, the newest kept); null for none.</param>
/// <param name="Branch">
/// Step 3b, wave 3б.14 (A2-07): true while the scout reads the side way of his trail's fork (<see cref="TrailFork"/>): <paramref name="MarkIndex"/> is then
/// a mark of the side way.
/// </param>
/// <remarks>
/// On the track (step 3b) <paramref name="WatchEndTick"/> and <paramref name="HomeTick"/> are <see cref="Factions.FactionTable.Never"/> while the
/// scout searches; once he turns home they are the tick he turned and the tick he is back.
/// </remarks>
public sealed record ScoutTrip(EntityId Scout, EntityId Lodge, int Settlement, int FromTile, long StartTick, long WatchEndTick, long HomeTick, IntelRecord? Report,
    ScoutPurpose Purpose = ScoutPurpose.Camp, int TrailId = 0, int MarkIndex = 0, int Tile = -1, long NextTick = -1, int Misses = 0,
    ScoutMode Mode = ScoutMode.ToTrail, IReadOnlyList<int>? Path = null, bool Branch = false)
    : IStateHashable
{
    /// <summary>Marks the purpose of a trip on the track in the hash (a look at a camp writes none, so a game without a track hashes as before).</summary>
    public const int PurposeMarker = -451;

    /// <summary>Marks the fields of a scout on the track in the hash (step 3b; only on the track).</summary>
    public const int TrackMarker = -452;

    /// <summary>Step 3b, wave 3б.14 (A2-07): marks a scout on the side way of a fork in the hash (written only then).</summary>
    public const int BranchMarker = -453;

    /// <summary>Most tiles of <see cref="Path"/> kept.</summary>
    public const int MostPathTiles = 64;

    /// <summary>True for a search on the last raid's track.</summary>
    public bool OnTrack => Purpose != ScoutPurpose.Camp;

    /// <summary>
    /// True while the scout on the track searches (walks to the trail, reads it, walks circles, waits at a fork for the player's word); false once he
    /// turned home.
    /// </summary>
    public bool Searching => OnTrack && Mode is ScoutMode.ToTrail or ScoutMode.Reading or ScoutMode.Circling or ScoutMode.AwaitingBranch;

    /// <summary>The tiles passed, never null.</summary>
    public IReadOnlyList<int> PathTiles => Path ?? [];

    /// <summary>
    /// Writes every field in declaration order, the report after a presence flag; only when on the track the purpose behind its marker and
    /// then the fields of the track behind theirs (the mode as one byte, the path with its count first); on the side way of a fork
    /// <see cref="BranchMarker"/> last.
    /// </summary>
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
        if (!OnTrack)
        {
            return;
        }

        writer.WriteInt32(PurposeMarker);
        writer.WriteByte((byte)Purpose);
        writer.WriteInt32(TrackMarker);
        writer.WriteInt32(TrailId);
        writer.WriteInt32(MarkIndex);
        writer.WriteInt32(Tile);
        writer.WriteInt64(NextTick);
        writer.WriteInt32(Misses);
        writer.WriteByte((byte)Mode);
        writer.WriteInt32(PathTiles.Count);
        foreach (int tile in PathTiles)
        {
            writer.WriteInt32(tile);
        }

        if (Branch)
        {
            writer.WriteInt32(BranchMarker);
        }
    }

    /// <inheritdoc />
    public bool Equals(ScoutTrip? other) =>
        other is not null && Scout == other.Scout && Lodge == other.Lodge && Settlement == other.Settlement && FromTile == other.FromTile
        && StartTick == other.StartTick && WatchEndTick == other.WatchEndTick && HomeTick == other.HomeTick && Equals(Report, other.Report)
        && Purpose == other.Purpose && TrailId == other.TrailId && MarkIndex == other.MarkIndex && Tile == other.Tile && NextTick == other.NextTick
        && Misses == other.Misses && Mode == other.Mode && PathTiles.SequenceEqual(other.PathTiles) && Branch == other.Branch;

    /// <inheritdoc />
    public override int GetHashCode() => (((Scout.Index * 31) + Settlement) * 31) + (int)StartTick;
}

/// <summary>What a scout's trip is for (concept rework step 1, Р5). Append only: saves name it by <see cref="ScoutPurposeNames.Names"/>.</summary>
public enum ScoutPurpose : byte
{
    /// <summary>A look at a known camp («Разведать»).</summary>
    Camp = 0,

    /// <summary>A search for the last raid's camp on its trail («Пойти по следу»).</summary>
    Track = 1,

    /// <summary>
    /// Step 3b, wave 3б.13 (A2-24): a watch over a found camp or stand («Оставить наблюдать», <see cref="CampWatch"/>); no trail (its trail number is 0),
    /// the mode <see cref="ScoutMode.Watching"/> until he turns home.
    /// </summary>
    Watch = 2,
}

/// <summary>Save names of <see cref="ScoutPurpose"/> (snake_case, indexed by value, append only).</summary>
public static class ScoutPurposeNames
{
    /// <summary>Names of <see cref="ScoutPurpose"/>.</summary>
    public static IReadOnlyList<string> Names { get; } = ["camp", "track", "watch"];
}

/// <summary>
/// What a scout on the track does (concept rework step 3b, A2-06, A2-05; <see cref="TrackReading"/>). Append only: saves name it by
/// <see cref="ScoutModeNames.Names"/>.
/// </summary>
public enum ScoutMode : byte
{
    /// <summary>He walks to the near end of the trail (or to the furthest mark read on it).</summary>
    ToTrail = 0,

    /// <summary>He reads the trail mark by mark.</summary>
    Reading = 1,

    /// <summary>He missed the next mark and walks circles around the last one he read.</summary>
    Circling = 2,

    /// <summary>He lost the track (or found the camp gone) and walks home.</summary>
    Returning = 3,

    /// <summary>He was ambushed at the camp and walks home wounded.</summary>
    Wounded = 4,

    /// <summary>He found the camp and walks home with what he saw.</summary>
    FoundReturning = 5,

    /// <summary>
    /// Step 3b, wave 3б.13 (A2-24): a watch over a found camp or stand (<see cref="CampWatch"/>) — he walks to it while his
    /// <see cref="ScoutTrip.WatchEndTick"/> is <see cref="Factions.FactionTable.Never"/>, then watches it until that tick.
    /// </summary>
    Watching = 6,

    /// <summary>
    /// Step 3b, wave 3б.14 (A2-07): he stands at the fork of his trail (<see cref="TrailFork"/>), wrote to the player and waits for his word until
    /// <see cref="ScoutTrip.NextTick"/>; then he takes the stronger way himself (<see cref="TrackFork"/>).
    /// </summary>
    AwaitingBranch = 7,
}

/// <summary>Save names of <see cref="ScoutMode"/> (snake_case, indexed by value, append only).</summary>
public static class ScoutModeNames
{
    /// <summary>Names of <see cref="ScoutMode"/>.</summary>
    public static IReadOnlyList<string> Names { get; } = ["to_trail", "reading", "circling", "returning", "wounded", "found_returning", "watching", "awaiting_branch"];
}

/// <summary>
/// One <see cref="ScoutTrip"/> in the save block: the entities by index and generation, the report as an intel record of the save; the purpose
/// (concept rework step 1, format v25 without a bump) only for a trip on the track, so a file without it reads as a look at a camp; the
/// fields of the track (step 3b) only on the track.
/// </summary>
public sealed record ScoutTripDto(int ScoutIndex, int ScoutGeneration, int LodgeIndex, int LodgeGeneration, int Settlement, int FromTile, long StartTick,
    long WatchEndTick, long HomeTick, IntelRecordDto? Report,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Purpose = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ScoutTrackDto? Track = null);

/// <summary>The fields of a scout on the track in the save block (step 3b): the mode by its name.</summary>
/// <param name="TrailId">The trail he reads.</param>
/// <param name="MarkIndex">The mark he stands at.</param>
/// <param name="Tile">Where he is.</param>
/// <param name="NextTick">His next step.</param>
/// <param name="Misses">Circles in vain in a row.</param>
/// <param name="Mode">One of <see cref="ScoutModeNames.Names"/>.</param>
/// <param name="Path">The tiles passed, oldest first.</param>
/// <param name="Branch">Step 3b, wave 3б.14 (A2-07): true on the side way of a fork; written only then.</param>
public sealed record ScoutTrackDto(int TrailId, int MarkIndex, int Tile, long NextTick, int Misses, string Mode, IReadOnlyList<int> Path,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] bool? Branch = null);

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
            t.OnTrack ? ScoutPurposeNames.Names[(int)t.Purpose] : null,
            t.OnTrack ? new ScoutTrackDto(t.TrailId, t.MarkIndex, t.Tile, t.NextTick, t.Misses, ScoutModeNames.Names[(int)t.Mode], [.. t.PathTiles],
                t.Branch ? true : null) : null))];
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

            // Concept rework step 1: the purpose of a trip on the track (none: a look at a camp, as every trip before it).
            int purpose = t.Purpose is null ? (int)ScoutPurpose.Camp : IndexOf(ScoutPurposeNames.Names, t.Purpose);
            if (purpose < 0 || (t.Purpose is not null && purpose == (int)ScoutPurpose.Camp) || (purpose == (int)ScoutPurpose.Camp) != (t.Track is null))
            {
                return $"scout {scout}: unknown purpose '{t.Purpose}', or the fields of the track without it (or it without them)";
            }

            IntelRecord? report = t.Report is { } r ? FromDto(sim.Content, r) : null;
            if ((t.Report is not null && report is null)
                || (report is not null && (report.Observer != FactionIds.Player || report.Settlement != t.Settlement || report.SeenTick > sim.Tick)))
            {
                return $"scout {scout}: a report of another observer, settlement or tick, or with an unknown engine";
            }

            var trip = new ScoutTrip(scout, new EntityId(t.LodgeIndex, t.LodgeGeneration), t.Settlement, t.FromTile, t.StartTick, t.WatchEndTick,
                t.HomeTick, report, (ScoutPurpose)purpose);
            if (t.Track is null)
            {
                if (t.StartTick > sim.Tick || t.WatchEndTick <= t.StartTick || t.HomeTick < t.WatchEndTick || t.HomeTick <= sim.Tick
                    || (t.Report is not null && t.WatchEndTick > sim.Tick))
                {
                    return $"scout {scout}: ticks out of order";
                }
            }
            else if (TrackProblem(sim, t, ref trip) is { } problem)
            {
                return $"scout {scout}: {problem}";
            }

            loaded.Add(trip);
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

    // The fields of a trip on the track (step 3b): a trail number, a known mode, tiles on the map, nothing negative, at most MostPathTiles
    // tiles passed; while he searches the next step is ahead and the turn and the coming home are Never; once he turned home he turned
    // after he left and no later than now, and the next step is his coming home, ahead. A report only once he turned home.
    private static string? TrackProblem(Simulation sim, ScoutTripDto t, ref ScoutTrip trip)
    {
        ScoutTrackDto track = t.Track!;
        long tiles = (long)sim.World!.Size * sim.World.Size;
        int mode = IndexOf(ScoutModeNames.Names, track.Mode ?? string.Empty);
        IReadOnlyList<int> path = track.Path ?? [];

        // Step 3b, wave 3б.13 (A2-24): a watch has no trail and is watching or on its way home; a trip on a trail never watches.
        bool watch = trip.Purpose == ScoutPurpose.Watch;
        bool trailOk = watch
            ? track.TrailId == 0 && track.MarkIndex == 0 && track.Misses == 0 && mode is (int)ScoutMode.Watching or (int)ScoutMode.Returning or (int)ScoutMode.Wounded
            : track.TrailId >= RaidTrails.FirstId && mode != (int)ScoutMode.Watching;
        if (mode < 0 || !trailOk || track.MarkIndex < 0 || track.Misses < 0 || track.Tile < 0 || track.Tile >= tiles
            || path.Count > ScoutTrip.MostPathTiles || path.Any(p => p < 0 || p >= tiles))
        {
            return $"a trail {track.TrailId}, mode '{track.Mode}', mark, misses, tile or path out of range";
        }

        trip = trip with { TrailId = track.TrailId, MarkIndex = track.MarkIndex, Tile = track.Tile, NextTick = track.NextTick, Misses = track.Misses,
            Mode = (ScoutMode)mode, Path = path.Count == 0 ? null : [.. path], Branch = track.Branch == true };

        // Step 3b, wave 3б.14 (A2-07): the side way of a fork and the wait at it only on a trail (not a watch), never both at once; while the trail is
        // kept, it forks and the scout stands on its side way (or, waiting, at the fork itself).
        if ((track.Branch == false) || (watch && (trip.Branch || trip.Mode == ScoutMode.AwaitingBranch)) || (trip.Branch && trip.Mode == ScoutMode.AwaitingBranch)
            || ((trip.Branch || trip.Mode == ScoutMode.AwaitingBranch) && sim.World.Factions.Trails.TryGet(trip.TrailId, out RaidTrail forked)
                && (forked.Fork is not { } fork || (trip.Branch ? trip.MarkIndex > fork.LastMark : trip.MarkIndex != fork.At))))
        {
            return "a side way or a wait at a fork without a fork there";
        }

        bool ok = trip.Mode == ScoutMode.Watching
            ? t.StartTick <= sim.Tick && track.NextTick > sim.Tick && t.HomeTick == FactionTable.Never && t.Report is null
                && (t.WatchEndTick == FactionTable.Never || t.WatchEndTick >= track.NextTick)
            : trip.Searching
            ? t.StartTick <= sim.Tick && track.NextTick > sim.Tick && t.WatchEndTick == FactionTable.Never && t.HomeTick == FactionTable.Never && t.Report is null
            : t.StartTick <= t.WatchEndTick && t.WatchEndTick <= sim.Tick && t.HomeTick > sim.Tick && track.NextTick == t.HomeTick;
        return ok ? null : "ticks out of order for its mode";
    }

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
            [.. r.EnginesSeen.Select(e => content.Get(e).Id)], r.PrepFlags, r.WatchedTick, r.Looks > 0 ? r.Looks : null);

    // An intel record of the save; null when a number is out of range or an engine is unknown or out of order.
    private static IntelRecord? FromDto(ContentCatalog content, IntelRecordDto r)
    {
        if (r.Observer is < 0 or > byte.MaxValue || r.GarrisonLow < -1 || r.GarrisonHigh < r.GarrisonLow || (r.GarrisonLow < 0) != (r.GarrisonHigh < 0)
            || r.Shooters < 0 || r.GateLevel is < 0 or > byte.MaxValue || r.WallLevel is < 0 or > byte.MaxValue || r.Towers is < 0 or > byte.MaxValue
            || r.WatchedTick > r.SeenTick || r.Looks is < 1)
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
            (byte)r.Towers, r.Cauldron, engines, r.PrepFlags, r.WatchedTick, r.Looks ?? 0);
    }
}
