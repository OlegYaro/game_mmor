using System.Globalization;
using Core.Raids;
using Core.Sim;

namespace Game.Ui;

/// <summary>
/// The words of «Пойти по следу» (concept rework step 1, the owner's decision Р5), Godot-free so the tests read what the buttons say: the
/// refusal of the press in Core's reasons (<see cref="Scouting.WhyNotTrack"/>), «уже идёт: вернётся примерно через N ч», who would go, the line
/// of a scout on the track. It decides nothing.
/// </summary>
public static class TrackText
{
    /// <summary>Every refusal of «Пойти по следу» (<c>ui.track.why.*</c>).</summary>
    public static readonly IReadOnlyList<string> Reasons =
    [
        Scouting.NoScouting, Scouting.NoRaid, Scouting.CampGone, Scouting.CampFound, Scouting.AlreadyOut, Scouting.InAlarm, Scouting.NoScout,
    ];

    /// <summary>Every refusal of «Вернуть» (wave 3б.6, A2-05; <see cref="Scouting.WhyNotRecall"/>).</summary>
    public static readonly IReadOnlyList<string> RecallReasons = [Scouting.NoTrip, Scouting.LookTrip, Scouting.NotSearching];

    /// <summary>The key of a refusal.</summary>
    public static string WhyKey(string why) => "ui.track.why." + why;

    /// <summary>Why «Вернуть» cannot turn <paramref name="scout"/> home now, in words, or null when it can.</summary>
    public static string? RecallRefusal(Simulation sim, Core.Entities.EntityId scout, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        return Scouting.WhyNotRecall(sim, scout) is { } why ? tr(WhyKey(why)) : null;
    }

    /// <summary>The trip of <paramref name="scout"/> on a track, or null (the map's scout card).</summary>
    public static ScoutTrip? TripOfScout(Simulation sim, Core.Entities.EntityId scout)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World?.Scouting.Trips.FirstOrDefault(t => t.Scout == scout && t.OnTrack);
    }

    /// <summary>
    /// Why «Пойти по следу» cannot go now, in words, or null when it can. While somebody is on the track already, it says when he is back.
    /// </summary>
    public static string? Refusal(Simulation sim, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        if (Scouting.WhyNotTrack(sim) is not { } why)
        {
            return null;
        }

        return why == Scouting.AlreadyOut && TripOf(sim) is { } trip
            ? string.Format(CultureInfo.InvariantCulture, tr("ui.track.why.scout_out_hours"), HoursLeft(sim, trip))
            : tr(WhyKey(why));
    }

    /// <summary>The note of an enabled press: who goes (a lodge's scout, or a resident on his own — slower, at more risk).</summary>
    public static string Who(Simulation sim, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        return tr(Scouting.TrackFromLodge(sim) ? "ui.track.who.scout" : "ui.track.who.alone");
    }

    /// <summary>The trip on the last raid's track now, or null.</summary>
    public static ScoutTrip? TripOf(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { Factions.LastRaid: { } last } world ? Scouting.TrackTripTo(world, last.Source) : null;
    }

    /// <summary>
    /// About how many game hours until <paramref name="trip"/> is back, at least 1 (<see cref="TrackReading.EstimateHours"/>: while he searches,
    /// as if the rest of the trail read at the first try).
    /// </summary>
    public static int HoursLeft(Simulation sim, ScoutTrip trip)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(trip);
        return TrackReading.EstimateHours(sim, trip);
    }

    /// <summary>
    /// What a scout on the track does now (step 3b, <c>ui.track.mode.*</c>): walks to the trail, reads it («метка 4 из 15»), walks circles, or
    /// comes back (with nothing, wounded, with the camp found).
    /// </summary>
    public static string ModeLine(Func<string, string> tr, Simulation sim, ScoutTrip trip)
    {
        ArgumentNullException.ThrowIfNull(tr);
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(trip);
        string mode = ScoutModeNames.Names[(int)trip.Mode];
        if (trip.Mode != ScoutMode.Reading)
        {
            return tr("ui.track.mode." + mode);
        }

        // Step 3b, wave 3б.14 (A2-07): on the side way of a fork the line counts its marks («по ветке: отметка 2 из 6»).
        int marks = sim.World is { } world && world.Factions.Trails.TryGet(trip.TrailId, out RaidTrail trail) ? TrackReading.MarksOf(trail, trip).Count : trip.MarkIndex + 1;
        return string.Format(CultureInfo.InvariantCulture, tr(trip.Branch ? "ui.track.mode.reading_branch" : "ui.track.mode." + mode), trip.MarkIndex + 1, marks);
    }

    /// <summary>
    /// The line of a scout on the track (the lodge's panel, the hints): «Рэй · читает след: метка 4 из 15 · вернётся примерно через 14 ч» — the
    /// camp is not named, it is what he looks for.
    /// </summary>
    public static string TripLine(Func<string, string> tr, Simulation sim, ScoutTrip trip, string name)
    {
        ArgumentNullException.ThrowIfNull(tr);
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(trip);
        return string.Format(CultureInfo.InvariantCulture, tr("ui.track.trip"), name, ModeLine(tr, sim, trip), HoursLeft(sim, trip));
    }
}
