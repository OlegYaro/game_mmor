using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Sim;
using Core.Travel;

namespace Core.Raids;

/// <summary>
/// The watch over a found camp (concept rework step 3b, wave 3б.13, A2-24; <see cref="SearchRewardsDef"/>, <c>raids.json searchRewards</c>): a scout told
/// to stay at a camp or stand the player found («Оставить наблюдать», <see cref="ScoutOrderCommand"/> with <see cref="ScoutOrder.Stay"/>) watches it, so a
/// player who does not go to war still learns when the clan comes.
/// </summary>
/// <remarks>
/// <para><b>The order</b> (<see cref="WhyNot"/>): the place must be a camp or stand of an AI faction, with a layout, not destroyed, not subjugated, and
/// found (<see cref="Scouting.IsFound"/>); nobody may watch it already. Without a scout named, somebody goes as on the track (a scout of a lodge with
/// room first, else a resident on his own; refused in an alarm or with nobody to send). A scout named must be the one who found that place and walks home
/// with it (<see cref="ScoutMode.FoundReturning"/>): he stays where he stands and hands in what he saw at once.</para>
/// <para><b>The trip</b> (<see cref="ScoutPurpose.Watch"/>, <see cref="ScoutMode.Watching"/>): he walks to the place at the pace of the track
/// (<see cref="TrackReading.WalkTicks"/>), then watches it up to <see cref="SearchRewardsDef.WatchDays"/> whole days. Every game hour the player's intel of
/// the place is what he sees now (<see cref="Scouting.Look"/>), and an ambush wounds him with a chance of <see cref="SearchRewardsDef.WatchAmbushPermilleHour"/>
/// (a hash roll, no random stream): he walks home wounded. At the end of the watch, or with the place gone, he walks home. «Вернуть» calls him back.</para>
/// <para><b>The word</b> (<see cref="OnRaidDecided"/>, and when he arrives): a raid that gathers at the place he watches — or at the stand of the camp he
/// watches — is told at once (<see cref="FactionEventKind.RaidWatched"/>, its fighters, side and step). A raid of a clan whose camp or stand the player
/// found is told <see cref="SearchRewardsDef.KnownWarnBonusTicks"/> before its warning (<see cref="ForeseenTick"/>, <see cref="FactionEventKind.RaidForeseen"/>)
/// when no watch told it already; the warning and its alarm stay where they were.</para>
/// </remarks>
public static class CampWatch
{
    /// <summary>Refusal of «Оставить наблюдать»: the place is not found yet (or is no camp or stand that stands).</summary>
    public const string NotFound = "camp_unfound";

    /// <summary>Event reason (<see cref="FactionEventKind.RaidTrack"/>): somebody goes to watch the place (<see cref="FactionEvent.AtTick"/> the tick the watch ends if nothing happens).</summary>
    public const string WatchSetOut = "watch";

    /// <summary>Event reason: the watch ended (its days are over, or the place is gone) and he walks home (<see cref="FactionEvent.AtTick"/> the tick he is back).</summary>
    public const string WatchEnded = "watch_end";

    /// <summary>Event reason: an ambush wounded the watch and he walks home wounded (<see cref="FactionEvent.AtTick"/> the tick he is back).</summary>
    public const string WatchAmbushed = "watch_ambush";

    private const int Permille = 1000;

    // Salt of the ambush roll of the watch (any odd constant, fixed for the saves' sake).
    private const ulong AmbushSalt = 0x5D1C_3E97_A24B_08F3UL;

    /// <summary>The watch over settlement <paramref name="settlement"/> now, or null.</summary>
    public static ScoutTrip? WatchOf(GameWorld world, int settlement)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Scouting.Trips.FirstOrDefault(t => t.Purpose == ScoutPurpose.Watch && t.Mode == ScoutMode.Watching && t.Settlement == settlement);
    }

    /// <summary>True while the scout of <paramref name="trip"/> stands at his place and watches it (not on his way there).</summary>
    public static bool IsWatching(ScoutTrip trip)
    {
        ArgumentNullException.ThrowIfNull(trip);
        return trip.Mode == ScoutMode.Watching && trip.WatchEndTick != FactionTable.Never;
    }

    /// <summary>
    /// Why «Оставить наблюдать» over <paramref name="settlement"/> by <paramref name="scout"/> (<see cref="EntityId.None"/>: Core picks) would be refused now:
    /// <see cref="Scouting.NoScouting"/>, <see cref="NotFound"/>, <see cref="Scouting.AlreadyOut"/>, <see cref="Scouting.NoTrip"/> (the scout named did not
    /// find this place, or walks home with nothing), <see cref="Scouting.InAlarm"/>, <see cref="Scouting.NoScout"/>; null when it would go.
    /// </summary>
    public static string? WhyNot(Simulation sim, EntityId scout, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.Content.Campaign.Scouting is null || sim.Content.Raids.SearchRewards is null || sim.World is not { } world)
        {
            return Scouting.NoScouting;
        }

        if (!StrategicSettlements.TryGet(world, settlement, out SettlementRecord place) || place.State == SettlementState.Destroyed || place.IsSubjugated
            || !FactionIds.IsAi(sim.Content, place.Faction) || SettlementMaterializer.TemplateOf(sim.Content, place) is null || !Scouting.IsFound(world, place))
        {
            return NotFound;
        }

        if (world.Scouting.Trips.Any(t => t.Purpose == ScoutPurpose.Watch && t.Settlement == settlement && t.Mode == ScoutMode.Watching))
        {
            return Scouting.AlreadyOut;
        }

        if (scout != EntityId.None)
        {
            return world.Scouting.Trips.Any(t => t.Scout == scout && t.Purpose == ScoutPurpose.Track && t.Mode == ScoutMode.FoundReturning && t.Settlement == settlement)
                ? null : Scouting.NoTrip;
        }

        if (world.Combat.Alarm.On)
        {
            return Scouting.InAlarm;
        }

        return Scouting.TrackScoutFor(sim, world).Scout == EntityId.None ? Scouting.NoScout : null;
    }

    /// <summary>Executes «Оставить наблюдать» (see the class remarks), or refuses it with an event.</summary>
    internal static void Stay(Simulation sim, EntityId scout, int settlement)
    {
        if (WhyNot(sim, scout, settlement) is { } why)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, Scouting.LogCategory, "{kind} ignored: {why}", LogField.Of("kind", ScoutOrderCommand.KindName), LogField.Of("why", why));
            sim.World?.AddCombatEvent(sim.Tick, Combat.CombatEventKind.CommandRejected, scout, EntityId.None, ScoutOrderCommand.KindName, why, -1, -1);
            return;
        }

        GameWorld world = sim.World!;
        ScoutingDef rules = sim.Content.Campaign.Scouting!;
        StrategicSettlements.TryGet(world, settlement, out SettlementRecord place);
        int at = (place.Y * world.Size) + place.X;
        ScoutTrip trip;
        if (scout != EntityId.None)
        {
            // The one who found it stays where he stands (at the place) and sends word of what he saw at once.
            ScoutTrip found = world.Scouting.Trips.First(t => t.Scout == scout);
            Scouting.Tell(sim, world, found.Report);
            trip = found with { Purpose = ScoutPurpose.Watch, Mode = ScoutMode.Watching, TrailId = 0, MarkIndex = 0, Misses = 0, Report = null, Branch = false,
                WatchEndTick = FactionTable.Never, HomeTick = FactionTable.Never, NextTick = sim.Tick + 1 };
        }
        else
        {
            (EntityId lodge, EntityId picked) = Scouting.TrackScoutFor(sim, world);
            Position from = sim.Positions.Get(picked);
            int fromTile = (from.TileY * world.Size) + from.TileX;
            trip = new ScoutTrip(picked, lodge, settlement, fromTile, sim.Tick, FactionTable.Never, FactionTable.Never, null, ScoutPurpose.Watch, 0, 0, fromTile, 0, 0,
                ScoutMode.Watching, null);
            int start = Scouting.HomeTile(sim, world, trip);
            long walk = TrackReading.WalkTicks(rules, Distance(start, at, world.Size), lodge != EntityId.None);
            trip = trip with { Tile = start, NextTick = sim.Tick + walk, Path = [start] };
            TravelRules.TakeOff(sim, world, picked);
        }

        world.Scouting.Set(trip);
        long ends = trip.NextTick + WatchTicks(sim);
        Scouting.TrackEvent(sim, world, place, WatchSetOut, trip, ends, at);
        sim.Log.Write(sim.Tick, LogLevel.Info, Scouting.LogCategory, "Scout {scout} goes to watch settlement {place}, there at {tick}",
            LogField.Of("scout", trip.Scout.ToString()), LogField.Of("place", settlement), LogField.Of("tick", trip.NextTick));
    }

    /// <summary>
    /// A step of a watch, at its <see cref="ScoutTrip.NextTick"/> (from <see cref="Scouting"/>): he arrives, watches an hour (and may be ambushed), or turns
    /// home at the end of the watch or with the place gone.
    /// </summary>
    internal static void Step(Simulation sim, GameWorld world, ScoutTrip trip)
    {
        ScoutingDef? rules = sim.Content.Campaign.Scouting;
        SearchRewardsDef? rewards = sim.Content.Raids.SearchRewards;
        if (rules is null || rewards is null || !StrategicSettlements.TryGet(world, trip.Settlement, out SettlementRecord place)
            || place.State == SettlementState.Destroyed || place.IsSubjugated)
        {
            End(sim, world, trip, rules, null, ScoutMode.Returning);
            return;
        }

        int at = (place.Y * world.Size) + place.X;
        if (trip.WatchEndTick == FactionTable.Never)
        {
            // He is there: the watch starts, the player sees the place as he does, and a raid gathering there is told at once.
            long end = sim.Tick + WatchTicks(sim);
            ScoutTrip watching = trip with { Tile = at, Path = Passed(trip, at), WatchEndTick = end, NextTick = Math.Min(end, sim.Tick + TicksPerHour(sim)) };
            world.Scouting.Set(watching);
            Scouting.Tell(sim, world, Scouting.Look(sim, place));
            foreach (PartyRecord party in world.Factions.Parties)
            {
                if (party.State == PartyState.Gathering && party.Kind != PartyKind.Player && Watches(world, place.Id, party.Source, party.Source))
                {
                    Word(sim, world, party);
                }
            }

            return;
        }

        if (sim.Tick >= trip.WatchEndTick)
        {
            End(sim, world, trip, rules, Scouting.Look(sim, place), ScoutMode.Returning);
            return;
        }

        if (TrackReading.Roll(sim.Seed, trip.Scout.Index, trip.StartTick, sim.Tick, AmbushSalt, Permille) < rewards.WatchAmbushPermilleHour)
        {
            ScoutTrip hurt = End(sim, world, trip, rules, null, ScoutMode.Wounded);
            Scouting.TrackEvent(sim, world, place, WatchAmbushed, hurt, hurt.HomeTick, -1);
            sim.Log.Write(sim.Tick, LogLevel.Info, Scouting.LogCategory, "Scout {scout} watching settlement {place} is ambushed and walks home wounded",
                LogField.Of("scout", trip.Scout.ToString()), LogField.Of("place", place.Id));
            return;
        }

        Scouting.Tell(sim, world, Scouting.Look(sim, place), newLook: false); // step 4, wave 4.15: the hourly look of a watch counts by the gap
        world.Scouting.Set(trip with { NextTick = Math.Min(trip.WatchEndTick, sim.Tick + TicksPerHour(sim)) });
    }

    /// <summary>«Вернуть» of a watch (from <see cref="Scouting.Recall"/>): he walks home now, with what he saw when he stood at the place.</summary>
    internal static void Recall(Simulation sim, GameWorld world, ScoutTrip trip)
    {
        IntelRecord? report = IsWatching(trip) && StrategicSettlements.TryGet(world, trip.Settlement, out SettlementRecord place) ? Scouting.Look(sim, place) : null;
        ScoutTrip home = End(sim, world, trip, sim.Content.Campaign.Scouting, report, ScoutMode.Returning, Scouting.TrackRecalled);
        sim.Log.Write(sim.Tick, LogLevel.Info, Scouting.LogCategory, "Scout {scout} is called back from the watch of settlement {place}; back at {tick}",
            LogField.Of("scout", trip.Scout.ToString()), LogField.Of("place", trip.Settlement), LogField.Of("tick", home.HomeTick));
    }

    /// <summary>
    /// A raid was just decided (from <see cref="RaidParty"/>): <paramref name="party"/> sets out from its source, paid by camp <paramref name="origin"/>. A
    /// scout watching either of them tells it at once.
    /// </summary>
    internal static void OnRaidDecided(Simulation sim, GameWorld world, PartyRecord party, int origin)
    {
        if (world.Scouting.IsDefault || party.Kind == PartyKind.Player)
        {
            return;
        }

        foreach (ScoutTrip trip in world.Scouting.Trips)
        {
            if (trip.Purpose == ScoutPurpose.Watch && IsWatching(trip) && Watches(world, trip.Settlement, party.Source, origin))
            {
                Word(sim, world, party);
                return;
            }
        }
    }

    /// <summary>
    /// The ticks a raid from <paramref name="source"/>, paid by camp <paramref name="origin"/>, is told earlier: <see cref="SearchRewardsDef.KnownWarnBonusTicks"/>
    /// when the player found either place, else 0.
    /// </summary>
    public static long WarnBonus(Simulation sim, GameWorld world, SettlementRecord source, SettlementRecord origin)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        return sim.Content.Raids.SearchRewards is { KnownWarnBonusTicks: > 0 } rewards && (Scouting.IsFound(world, source) || Scouting.IsFound(world, origin))
            ? rewards.KnownWarnBonusTicks : 0;
    }

    /// <summary>
    /// The tick the player hears early of raid <paramref name="party"/> on his town (<see cref="Foresee"/>): <see cref="SearchRewardsDef.KnownWarnBonusTicks"/>
    /// before its warning, no sooner than the tick after it was decided, while its place (or the camp of its stand) is found; <see cref="FactionTable.Never"/>
    /// otherwise. The warning itself, and the alarm it raises, stay at <see cref="PartyRecord.WarnTick"/>: an earlier alarm would keep the town in shelter
    /// three hours longer at every raid (LadderEnginesScenarioTests made no campaign with it).
    /// </summary>
    public static long ForeseenTick(Simulation sim, GameWorld world, PartyRecord party)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(party);
        if (sim.Content.Raids.SearchRewards is not { KnownWarnBonusTicks: > 0 } rewards || party.Kind == PartyKind.Player || party.Target != Buildings.Building.PlayerSettlement
            || party.WarnTick == FactionTable.Never)
        {
            return FactionTable.Never;
        }

        long tick = Math.Max(party.DecisionTick + 1, party.WarnTick - rewards.KnownWarnBonusTicks);
        if (tick >= party.WarnTick || !StrategicSettlements.TryGet(world, party.Source, out SettlementRecord source))
        {
            return FactionTable.Never;
        }

        SettlementRecord origin = source.IsStand && StrategicSettlements.TryGet(world, source.Owner, out SettlementRecord camp) ? camp : source;
        return WarnBonus(sim, world, source, origin) > 0 ? tick : FactionTable.Never;
    }

    /// <summary>
    /// The early word of raid <paramref name="party"/> of a found clan, at its <see cref="ForeseenTick"/> (from <see cref="RaidParty"/>):
    /// <see cref="FactionEventKind.RaidForeseen"/> with its force, side and step — unless a watch over its place told it already.
    /// </summary>
    internal static void Foresee(Simulation sim, GameWorld world, PartyRecord party)
    {
        int origin = StrategicSettlements.TryGet(world, party.Source, out SettlementRecord source) && source.IsStand ? source.Owner : party.Source;
        if (world.Scouting.Trips.Any(t => t.Purpose == ScoutPurpose.Watch && IsWatching(t) && Watches(world, t.Settlement, party.Source, origin)))
        {
            return;
        }

        Word(sim, world, party, FactionEventKind.RaidForeseen);
    }

    // The whole days of the watch, in ticks.
    private static long WatchTicks(Simulation sim) =>
        (long)(sim.Content.Raids.SearchRewards?.WatchDays ?? 0) * sim.Calendar.TicksPerDay;

    // True when the scout watching `watched` sees a raid that sets out from `source`, paid by `origin`: he watches either, or the camp whose stand it is.
    private static bool Watches(GameWorld world, int watched, int source, int origin) =>
        watched == source || watched == origin
        || (StrategicSettlements.TryGet(world, source, out SettlementRecord s) && s.IsStand && s.Owner == watched);

    // The word of a raid seen by the watch (RaidWatched) or foreseen on its known road (RaidForeseen), for the letter.
    private static void Word(Simulation sim, GameWorld world, PartyRecord party, FactionEventKind kind = FactionEventKind.RaidWatched)
    {
        world.AddFactionEvent(sim.Tick, kind, party.Faction, party.Source, RaidHabits.NameOf(party.Habit), party.Id,
            RaidParty.CountOf(party.Composition), RaidParty.DirectionFromCenter(sim, world, party.EntryTile), party.ArriveTick, RaidTiers.IdOf(sim.Content, party.Tier));
        sim.Log.Write(sim.Tick, LogLevel.Info, Scouting.LogCategory, "Word of raid {id} from settlement {source} ({kind}): {count} fighters, arriving at {tick}",
            LogField.Of("id", party.Id), LogField.Of("source", party.Source), LogField.Of("kind", kind.ToString()), LogField.Of("count", RaidParty.CountOf(party.Composition)),
            LogField.Of("tick", party.ArriveTick));
    }

    // He turns home now in `mode` with `report` (the walk home from where he stands); the event `reason` unless he was ambushed (the caller tells it).
    private static ScoutTrip End(Simulation sim, GameWorld world, ScoutTrip trip, ScoutingDef? rules, IntelRecord? report, ScoutMode mode, string? reason = null)
    {
        int from = trip.Tile >= 0 ? trip.Tile : trip.FromTile;
        long walk = rules is null ? 1 : TrackReading.HomeTicks(rules, Distance(from, Scouting.HomeTile(sim, world, trip), world.Size), trip.Lodge != EntityId.None);
        long home = sim.Tick + walk;
        ScoutTrip turned = trip with { Mode = mode, Report = report, WatchEndTick = sim.Tick, HomeTick = home, NextTick = home };
        world.Scouting.Set(turned);
        if (mode != ScoutMode.Wounded && StrategicSettlements.TryGet(world, trip.Settlement, out SettlementRecord place))
        {
            Scouting.TrackEvent(sim, world, place, reason ?? WatchEnded, turned, home, -1);
        }

        return turned;
    }

    // The tiles passed with `tile` added (the newest MostPathTiles kept).
    private static IReadOnlyList<int> Passed(ScoutTrip trip, int tile)
    {
        IReadOnlyList<int> path = trip.PathTiles;
        if (path.Count > 0 && path[^1] == tile)
        {
            return path;
        }

        return [.. path.Skip(Math.Max(0, path.Count + 1 - ScoutTrip.MostPathTiles)), tile];
    }

    private static long TicksPerHour(Simulation sim) => Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);

    private static int Distance(int a, int b, int size) => Math.Max(Math.Abs((a % size) - (b % size)), Math.Abs((a / size) - (b / size)));
}
