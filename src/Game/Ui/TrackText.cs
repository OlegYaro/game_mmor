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

    /// <summary>The key of a refusal.</summary>
    public static string WhyKey(string why) => "ui.track.why." + why;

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

    /// <summary>Game hours until <paramref name="trip"/> is back (as planned now), at least 1.</summary>
    public static int HoursLeft(Simulation sim, ScoutTrip trip)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(trip);
        long perHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
        return (int)Math.Max(1, Math.Min(int.MaxValue, (trip.HomeTick - sim.Tick + perHour - 1) / perHour));
    }

    /// <summary>
    /// The line of a scout on the track (the lodge's panel, the hints): «Рэй · по следу набега · вернётся примерно через 14 ч» — the camp is not
    /// named, it is what he looks for.
    /// </summary>
    public static string TripLine(Func<string, string> tr, Simulation sim, ScoutTrip trip, string name)
    {
        ArgumentNullException.ThrowIfNull(tr);
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(trip);
        string phase = sim.Tick < trip.WatchEndTick ? "searching" : "returning";
        return string.Format(CultureInfo.InvariantCulture, tr("ui.track.trip"), name, tr("ui.track.phase." + phase), HoursLeft(sim, trip));
    }
}
