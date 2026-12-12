using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Heroes;
using Core.Jobs;
using Core.Logging;
using Core.Residents;
using Core.Save;
using Core.Sim;
using Core.Travel;

namespace Core.Raids;

/// <summary>
/// The scouts of the scout lodge (wave 4b, Г3, 05_progression §3.2, 06_plan Г3 and Р17; owner's question 10 = (а), MVP [решено, e3]
/// «отправляет жителя-разведчика»): the order «Разведать» (<see cref="ScoutCommand"/>) on the mark of a known camp sends a resident of the
/// player from a finished lodge to look at it, with no hero and no soldier. The ruins and the expeditions stay the hero's (crit. В6).
/// </summary>
/// <remarks>
/// <para><b>The order.</b> Refused (<see cref="WhyNot"/>) without the data's <see cref="ScoutingDef"/>, for anything but a finished lodge
/// of the player, for a lodge with <see cref="ScoutingDef.ScoutsPerLodge"/> scouts out, for a camp that is not known (an AI settlement with
/// a layout, not destroyed, whose site the player has seen or has intel of), for a camp a scout is already on its way to, in an alarm, and
/// with nobody to send. The scout (<see cref="PickScout"/>) is a resident of an ordinary profession that is no soldier, not in a party and
/// not away: a laborer first, then one without a job, then the nearest to the lodge (Chebyshev), then the lower id.</para>
/// <para><b>The trip</b> (<see cref="ScoutTrip"/>, <see cref="ScoutingState"/>). The scout leaves the map where it stands (like the hero's
/// companions, <see cref="TravelRules.TakeOff"/>) and needs <see cref="ScoutingDef.TicksPerTile"/> a tile from the lodge to the camp's
/// center (Chebyshev, at least one), each way, plus <see cref="ScoutingDef.LookTicks"/> at the camp. When its look ends it does not come
/// back with a chance of <see cref="ScoutingDef.LossPermille"/> (<see cref="ScoutingDef.GatheringLossPermille"/> while a war party of the
/// camp gathers): it dies (<see cref="ResidentRules.Die"/>). Otherwise it remembers what it saw: the garrison on the map of a camp on the
/// map (<see cref="Intel.CountCamp"/>), else the garrison the camp's points field, its shooters, the siege engines it knows, its layout
/// and what it prepares. Back next to its lodge (or where it left, the lodge gone), it hands in the report: the player's intel of the camp
/// becomes it unless the player saw the camp later.</para>
/// <para>Integers only; the loss is a hash of the seed, the scout and the tick it left, so no random stream moves. Part of every tick
/// after the travel (<see cref="Tick"/>).</para>
/// <para><b>On the raid's track</b> (concept rework step 1, the owner's decision Р5, «Пойти по следу», <see cref="TrackRaidCommand"/>). The
/// camp a raid came from is no longer explored when the raid ends: the player sends somebody on its track
/// (<see cref="FactionTable.LastRaid"/>). Refused (<see cref="WhyNotTrack"/>) without scouting or trail data, before any raid ended, when the camp
/// is gone or already found (its center tile is explored), while somebody is already on the way to it, in an alarm, and with nobody to send. A
/// scout of a finished lodge with room goes first (the lodge in entity order, the scout as for «Разведать»); with no such lodge a resident
/// goes by himself from where he stands (a laborer nearest the settlement's center first), slower
/// (<see cref="ScoutingDef.TrackLaborerPacePermille"/>) and with a weaker eye. Step 3b (A2-06, A2-05): he follows the last raid's trail on the
/// world map (<see cref="TrailRules.OfLastRaid"/>: its way back, else its way there; one is laid from the raid's record when none is kept),
/// starting at its near end or at the furthest mark somebody read on it, and reads it hour by hour (<see cref="TrackReading"/>): he may lose it
/// (and walk home; the next one goes on from where he stopped), be wounded by an ambush at the camp, or find the camp, which is found at once
/// (the circle of <see cref="RaidBalanceDef.TrackRevealTiles"/> around it explored) while his report goes home with him.</para>
/// <para><b>Nobody gets stuck.</b> <see cref="ScoutingDef.TrackHintTicks"/> after the raid's end, with its camp unfound and nobody on its
/// track, a reminder goes out; <see cref="ScoutingDef.TrackGuaranteeTicks"/> after it the camp is found whatever happened (the hunters bring
/// word of it): explored and counted as a scout would. Every step is a <see cref="FactionEventKind.RaidTrack"/> event for the letters.</para>
/// </remarks>
public static class Scouting
{
    /// <summary>Log category.</summary>
    public const string LogCategory = "scouting";

    /// <summary>Refusal: the data has no scouting (<see cref="CampaignBalanceDef.Scouting"/> omitted).</summary>
    public const string NoScouting = "no_scouting";

    /// <summary>Refusal: the building is no finished scout lodge of the player.</summary>
    public const string NotALodge = "not_a_lodge";

    /// <summary>Refusal: the settlement is no known camp.</summary>
    public const string UnknownCamp = "unknown_camp";

    /// <summary>Refusal: a scout is already on its way to the camp.</summary>
    public const string AlreadyOut = "scout_out";

    /// <summary>Refusal: the lodge has as many scouts out as it sends.</summary>
    public const string LodgeBusy = "lodge_busy";

    /// <summary>Refusal: the alarm is on.</summary>
    public const string InAlarm = "alarm";

    /// <summary>Refusal: no resident may go.</summary>
    public const string NoScout = "no_scout";

    /// <summary>Refusal of the track: no raid on the player has ended yet.</summary>
    public const string NoRaid = "no_raid";

    /// <summary>Refusal of the track: the raid's camp is gone (destroyed, or no camp at all).</summary>
    public const string CampGone = "camp_gone";

    /// <summary>Refusal of the track: the raid's camp is found already (its center tile is explored).</summary>
    public const string CampFound = "camp_found";

    /// <summary>Event reason: somebody went on the track (<see cref="FactionEvent.AtTick"/> about when he is back if the trail holds).</summary>
    public const string TrackSetOut = "set_out";

    /// <summary>
    /// Event reason: the scout lost the trail and walks home (<see cref="FactionEvent.AtTick"/> the tick he is back, the direction where the trail
    /// went); the next one sent goes on from the furthest mark read.
    /// </summary>
    public const string TrackLostTrail = "lost_trail";

    /// <summary>Event reason: the scout found the camp, which is explored now (<see cref="FactionEvent.AtTick"/> the tick he is back with his report).</summary>
    public const string TrackFound = "found";

    /// <summary>
    /// Event reason kept for the letters of older games: the scout did not come back. Step 3b: nobody dies on the track (an ambush wounds,
    /// <see cref="TrackWounded"/>), so it is no longer sent.
    /// </summary>
    public const string TrackScoutLost = "scout_lost";

    /// <summary>Event reason (step 3b): the scout was ambushed at the camp and walks home wounded (<see cref="FactionEvent.AtTick"/> the tick he is back).</summary>
    public const string TrackWounded = "wounded";

    /// <summary>Event reason: the scout reached the camp and found it gone; he walks home with nothing.</summary>
    public const string TrackNothing = "nothing";

    /// <summary>Event reason: the reminder, the track cools and nobody is on it.</summary>
    public const string TrackCooling = "cooling";

    /// <summary>Event reason: the hunters brought word of the camp (the guarantee), which is explored now.</summary>
    public const string TrackHunters = "hunters";

    /// <summary>
    /// Event reason (step 3b, wave 3б.6, A2-21): a captive was set free and a scout follows its trail home (<see cref="FactionEvent.AtTick"/> about
    /// when he is back if the trail holds).
    /// </summary>
    public const string TrackFollow = "follow";

    /// <summary>
    /// Event reason (wave 3б.6, A2-21): the captive the scout followed noticed him and led him astray — the trail ended at an empty place or an
    /// abandoned site (the direction of it, <see cref="FactionEvent.AtTick"/> the tick he is back).
    /// </summary>
    public const string TrackDeceived = "deceived";

    /// <summary>Event reason (wave 3б.6, A2-05): the scout was called back and walks home with what he read (<see cref="FactionEvent.AtTick"/> the tick he is back).</summary>
    public const string TrackRecalled = "recalled";

    /// <summary>Refusal of «Вернуть» (wave 3б.6): the scout is on no trip.</summary>
    public const string NoTrip = "no_trip";

    /// <summary>Refusal of «Вернуть»: the scout's trip is a look at a known camp («Разведать»), which cannot be called back.</summary>
    public const string LookTrip = "camp_look";

    /// <summary>Refusal of «Вернуть»: the scout is on his way home already.</summary>
    public const string NotSearching = "scout_returning";

    private const int Permille = 1000;

    // Salt of the loss roll (any odd constant, fixed for the saves' sake).
    private const ulong LossSalt = 0x7F4A_7C15_5C0D_E5A1UL;

    /// <summary>The scouts of <paramref name="lodge"/> out now.</summary>
    public static int OutOf(GameWorld world, EntityId lodge)
    {
        ArgumentNullException.ThrowIfNull(world);
        int count = 0;
        foreach (ScoutTrip trip in world.Scouting.Trips)
        {
            count += trip.Lodge == lodge ? 1 : 0;
        }

        return count;
    }

    /// <summary>
    /// True for a known camp: a settlement of an AI faction with a camp layout, not destroyed, whose site the player has seen or has
    /// intel of (the mark on the map).
    /// </summary>
    public static bool IsKnownCamp(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && StrategicSettlements.TryGet(world, settlement, out SettlementRecord camp) && camp.State != SettlementState.Destroyed
            && FactionIds.IsAi(sim.Content, camp.Faction) && SettlementMaterializer.TemplateOf(sim.Content, camp) is not null
            && (world.Factions.Intel.TryGet(FactionIds.Player, settlement, out _) || world.Fog.GetState(camp.X, camp.Y) != FogState.Unknown);
    }

    /// <summary>Why <see cref="ScoutCommand"/> from <paramref name="lodge"/> to <paramref name="settlement"/> would be refused now (a reason above), or null.</summary>
    public static string? WhyNot(Simulation sim, EntityId lodge, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.Content.Campaign.Scouting is not { } rules)
        {
            return NoScouting;
        }

        if (sim.World is not { } world || !IsLodge(sim, world, lodge, rules, out _))
        {
            return NotALodge;
        }

        if (OutOf(world, lodge) >= rules.ScoutsPerLodge)
        {
            return LodgeBusy;
        }

        if (!IsKnownCamp(sim, settlement))
        {
            return UnknownCamp;
        }

        if (world.Scouting.Trips.Any(t => t.Settlement == settlement))
        {
            return AlreadyOut;
        }

        if (world.Combat.Alarm.On)
        {
            return InAlarm;
        }

        return PickScout(sim, lodge) == EntityId.None ? NoScout : null;
    }

    /// <summary>The resident the lodge would send now (see the class remarks), or <see cref="EntityId.None"/>.</summary>
    public static EntityId PickScout(Simulation sim, EntityId lodge)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Buildings.TryGet(lodge, out Building b))
        {
            return EntityId.None;
        }

        (int lx, int ly) = CenterOf(sim, b);
        return PickNear(sim, world, lx, ly);
    }

    /// <summary>
    /// Why <see cref="TrackRaidCommand"/> would be refused now (a reason above: <see cref="NoScouting"/>, <see cref="NoRaid"/>,
    /// <see cref="CampGone"/>, <see cref="CampFound"/>, <see cref="AlreadyOut"/>, <see cref="InAlarm"/>, <see cref="NoScout"/>), or null.
    /// </summary>
    public static string? WhyNotTrack(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.Content.Campaign.Scouting is null || sim.Content.Raids.Trail is null)
        {
            return NoScouting;
        }

        if (sim.World is not { Factions.LastRaid: { } last } world)
        {
            return NoRaid;
        }

        return WhyNotOnTrackOf(sim, world, last.Source);
    }

    /// <summary>
    /// Step 3b, wave 3б.6 (A2-21): why a scout could not follow a captive set free towards camp <paramref name="source"/> now (<see cref="NoScouting"/>,
    /// <see cref="CampGone"/>, <see cref="CampFound"/>, <see cref="AlreadyOut"/>, <see cref="InAlarm"/>, <see cref="NoScout"/>), or null.
    /// </summary>
    public static string? WhyNotFollow(Simulation sim, int source)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.Content.Campaign.Scouting is null || sim.Content.Raids.Trail is null || sim.World is not { } world)
        {
            return NoScouting;
        }

        return WhyNotOnTrackOf(sim, world, source);
    }

    /// <summary>
    /// Step 3b, wave 3б.6 (A2-05): why <see cref="ScoutOrder.Recall"/> of <paramref name="scout"/> would be refused now (<see cref="NoTrip"/>: he is on no
    /// trip, <see cref="LookTrip"/>: his trip is a look at a camp, <see cref="NotSearching"/>: he is on his way home already), or null.
    /// </summary>
    public static string? WhyNotRecall(Simulation sim, EntityId scout)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || world.Scouting.Trips.FirstOrDefault(t => t.Scout == scout) is not { } trip)
        {
            return NoTrip;
        }

        return !trip.OnTrack ? LookTrip : !trip.Searching && trip.Mode != ScoutMode.Watching ? NotSearching : null;
    }

    // Why nobody could go on the track of camp `source` now (see WhyNotTrack).
    private static string? WhyNotOnTrackOf(Simulation sim, GameWorld world, int source)
    {
        if (!StrategicSettlements.TryGet(world, source, out SettlementRecord camp) || camp.State == SettlementState.Destroyed
            || SettlementMaterializer.TemplateOf(sim.Content, camp) is null)
        {
            return CampGone;
        }

        if (IsFound(world, camp))
        {
            return CampFound;
        }

        if (world.Scouting.Trips.Any(t => t.Settlement == camp.Id))
        {
            return AlreadyOut;
        }

        if (world.Combat.Alarm.On)
        {
            return InAlarm;
        }

        return TrackScout(sim, world).Scout == EntityId.None ? NoScout : null;
    }

    /// <summary>The camp the last raid came from while it is still to be found on its track (no refusal but the ones of the moment), or 0.</summary>
    public static int TrackSource(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return WhyNotTrack(sim) is null or AlreadyOut or InAlarm or NoScout && sim.World?.Factions.LastRaid is { } last ? last.Source : 0;
    }

    /// <summary>True when the center tile of <paramref name="camp"/> is explored: the player found it (a march on it is not refused as unexplored).</summary>
    public static bool IsFound(GameWorld world, SettlementRecord camp)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Fog.GetState(camp.X, camp.Y) != FogState.Unknown;
    }

    /// <summary>The trip on the track of camp <paramref name="settlement"/> now, or null.</summary>
    public static ScoutTrip? TrackTripTo(GameWorld world, int settlement)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Scouting.Trips.FirstOrDefault(t => t.OnTrack && t.Settlement == settlement);
    }

    /// <summary>True when a scout of a lodge would go on the track now (false: a resident would go on his own, slower and at more risk).</summary>
    public static bool TrackFromLodge(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && sim.Content.Campaign.Scouting is not null && TrackScout(sim, world).Lodge != EntityId.None;
    }

    /// <summary>True in a party with «лёгкая разведка» (A2-38): a raid's camp is explored when the raid ends, as before decision Р5.</summary>
    public static bool EasyScouting(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World?.Chief.EasyScouting == true;
    }

    /// <summary>Step 3b, wave 3б.13 (A2-24): who would go now on the track or to watch a camp (the lodge, or none; the scout, or none).</summary>
    internal static (EntityId Lodge, EntityId Scout) TrackScoutFor(Simulation sim, GameWorld world) => TrackScout(sim, world);

    // Who goes on the track now: a scout of the first finished lodge with room (entity order), else a resident from the settlement's center.
    private static (EntityId Lodge, EntityId Scout) TrackScout(Simulation sim, GameWorld world)
    {
        ScoutingDef rules = sim.Content.Campaign.Scouting!;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            EntityId lodge = owners[i];
            if (IsLodge(sim, world, lodge, rules, out _) && OutOf(world, lodge) < rules.ScoutsPerLodge && PickScout(sim, lodge) is var scout && scout != EntityId.None)
            {
                return (lodge, scout);
            }
        }

        (int cx, int cy) = Construction.CenterTile(sim) ?? (world.Size / 2, world.Size / 2);
        return (EntityId.None, PickNear(sim, world, cx, cy));
    }

    // The resident nearest to (x, y) who may go (see the class remarks): a laborer first, then one without a job, then the nearest, then the lower id.
    private static EntityId PickNear(Simulation sim, GameWorld world, int lx, int ly)
    {
        DefId laborer = Wants.LaborerId(sim.Content);
        EntityId best = EntityId.None;
        (int Laborer, int Busy, int Distance) bestKey = (int.MaxValue, int.MaxValue, int.MaxValue);
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Resident r = residents[i];
            ProfessionDef profession = sim.Content.Get<ProfessionDef>(r.Profession);
            if (r.State is ResidentState.Arriving or ResidentState.Leaving or ResidentState.Sheltering or ResidentState.Sheltered or ResidentState.Defending
                    or ResidentState.Travelling
                || !string.Equals(profession.Kind, "ordinary", StringComparison.Ordinal) || WorkPriorities.IsSoldier(profession)
                || world.PartyMembers.Has(owners[i]) || !sim.Positions.TryGet(owners[i], out Position p))
            {
                continue;
            }

            (int, int, int) key = (r.Profession == laborer ? 0 : 1, world.Jobs.Get(owners[i]).Kind == JobKind.None ? 0 : 1, AgentMovement.Distance(p.TileX, p.TileY, lx, ly));
            if (key.CompareTo(bestKey) < 0)
            {
                (best, bestKey) = (owners[i], key);
            }
        }

        return best;
    }

    /// <summary>
    /// The scouting's part of every tick (wired after the travel): a scout whose look ends now is lost or remembers the camp; a scout whose
    /// way home ends is put down next to its lodge and hands in its report; a trip whose scout is gone or back on the map ends. Then the circle
    /// of the search (step 3b, A2-03, <see cref="SearchRules.Tick"/>). Nothing without a world.
    /// </summary>
    public static void Tick(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return;
        }

        LastRaidTrack(sim, world);
        if (!world.Scouting.IsDefault)
        {
            Trips(sim, world);
        }

        SearchRules.Tick(sim, world); // step 3b (A2-03): the circle of the search, right after the scouts
    }

    // The scouts out: each takes the step its tick holds (see Tick).
    private static void Trips(Simulation sim, GameWorld world)
    {
        foreach (ScoutTrip trip in world.Scouting.Trips.ToArray())
        {
            if (!sim.Entities.IsAlive(trip.Scout) || !world.Residents.TryGet(trip.Scout, out Resident scout) || scout.State != ResidentState.Travelling)
            {
                world.Scouting.Remove(trip.Scout);
            }
            else if (trip.OnTrack)
            {
                // Step 3b (A2-06): a scout on the track takes his steps at their ticks and comes home once he turned home.
                if (sim.Tick < trip.NextTick)
                {
                    continue;
                }

                if (trip.Mode == ScoutMode.Watching)
                {
                    CampWatch.Step(sim, world, trip); // step 3b, wave 3б.13 (A2-24): he walks to the found camp or watches it
                }
                else if (trip.Searching)
                {
                    TrackReading.Step(sim, world, trip);
                }
                else
                {
                    ComeHome(sim, world, trip);
                }
            }
            else if (sim.Tick == trip.WatchEndTick)
            {
                Watch(sim, world, trip);
            }
            else if (sim.Tick >= trip.HomeTick)
            {
                ComeHome(sim, world, trip);
            }
        }
    }

    // Concept rework step 1 (Р5): the reminder and the guarantee of the last raid's track (see the class remarks). Nothing without scouting
    // data, before a raid ended, for a camp that is gone or found.
    private static void LastRaidTrack(Simulation sim, GameWorld world)
    {
        if (sim.Content.Campaign.Scouting is not { } rules || world.Factions.LastRaid is not { } last
            || sim.Tick < last.EndTick + rules.TrackHintTicks || !StrategicSettlements.TryGet(world, last.Source, out SettlementRecord camp)
            || camp.State == SettlementState.Destroyed || IsFound(world, camp) || SettlementMaterializer.TemplateOf(sim.Content, camp) is null)
        {
            return;
        }

        if (sim.Tick == last.EndTick + rules.TrackHintTicks && !world.Scouting.Trips.Any(t => t.Settlement == camp.Id))
        {
            TrackEvent(sim, world, camp, TrackCooling, null, last.EndTick + rules.TrackGuaranteeTicks, -1);
        }

        if (sim.Tick >= last.EndTick + rules.TrackGuaranteeTicks)
        {
            ExploreCamp(sim, world, camp);
            Tell(sim, world, Look(sim, camp));
            TrackEvent(sim, world, camp, TrackHunters, null, sim.Tick, -1);
            SearchRules.OnFound(sim, world, camp.Id, ClueFrom.Hunters); // step 3b (A2-03): the hunters' word closes its investigations
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The hunters bring word of camp {camp}, the last raid's", LogField.Of("camp", camp.Id));
        }
    }

    /// <summary>
    /// The camp is found: the circle of <see cref="RaidBalanceDef.TrackRevealTiles"/> around it is explored (at least its center tile, so a data
    /// without a circle still marks it found and the hunters speak once).
    /// </summary>
    internal static void ExploreCamp(Simulation sim, GameWorld world, SettlementRecord camp) =>
        world.Fog.Explore(camp.X, camp.Y, Math.Max(1, sim.Content.Raids.TrackRevealTiles));

    /// <summary>
    /// A report becomes the player's intel unless the player saw the camp later; step 4, wave 4.15 (A3-04): each report is a look more at the camp
    /// (<see cref="IntelState.Look"/>).
    /// </summary>
    internal static void Tell(Simulation sim, GameWorld world, IntelRecord? report, bool newLook = true)
    {
        if (report is not null && (!world.Factions.Intel.TryGet(FactionIds.Player, report.Settlement, out IntelRecord known) || known.SeenTick < report.SeenTick))
        {
            world.Factions.Intel.Look(sim, report, newLook);
        }
    }

    /// <summary>
    /// A step of the track for the letters: the camp's faction and settlement, the reason, 1 for a lodge's scout (0 for a resident on his own)
    /// and the scout's name index (-1 for none), the direction of <paramref name="tile"/> from the settlement's center (-1: the side the raid came
    /// from), the tick named.
    /// </summary>
    internal static void TrackEvent(Simulation sim, GameWorld world, SettlementRecord camp, string reason, ScoutTrip? trip, long atTick, int tile)
    {
        int name = trip is not null && world.Residents.TryGet(trip.Scout, out Resident resident) ? resident.Name : -1;
        int entry = tile >= 0 ? tile : world.Factions.LastRaid is { } last && last.Source == camp.Id ? last.EntryTile : (camp.Y * world.Size) + camp.X;
        world.AddFactionEvent(sim.Tick, FactionEventKind.RaidTrack, camp.Faction, camp.Id, reason, trip is null || trip.Lodge == EntityId.None ? 0 : 1, name,
            RaidParty.DirectionFromCenter(sim, world, entry), atTick);
    }

    /// <summary>Where the scout of <paramref name="trip"/> comes home: next to his lodge while it stands, else where he left from.</summary>
    internal static int HomeTile(Simulation sim, GameWorld world, ScoutTrip trip)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(trip);
        if (world.Buildings.TryGet(trip.Lodge, out Building lodge) && lodge.Settlement == Building.PlayerSettlement)
        {
            (int lx, int ly) = CenterOf(sim, lodge);
            return (ly * world.Size) + lx;
        }

        return trip.FromTile;
    }

    /// <summary>
    /// What a scout sees of <paramref name="camp"/> now (see the class remarks): an intel record of the player seen and watched now; null for a
    /// camp without a layout.
    /// </summary>
    public static IntelRecord? Look(Simulation sim, SettlementRecord camp)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return null;
        }

        if (camp.State == SettlementState.Active)
        {
            return Intel.CountCamp(sim, world, camp);
        }

        if (SettlementMaterializer.TemplateOf(sim.Content, camp) is not { } template)
        {
            return null;
        }

        RaceDef race = FactionIds.RaceOf(sim.Content, camp.Faction);
        List<DefId> units = camp.IsSubjugated ? []
            : SettlementMaterializer.ComposeGarrison(sim.Content, race, camp.Level, camp.Garrison, t => CampGrowth.Knows(sim, camp.Id, race, camp.Level, t)).Units;
        int shooters = units.Count(u => sim.Content.Get<UnitDef>(u).IsRanged);
        var engines = new SortedSet<int>();
        foreach (ArmyEntryDef entry in race.Army)
        {
            if (!camp.IsSubjugated && entry.MinLevel <= camp.Level + 1 && sim.Content.TryGetId(entry.Unit, out DefId unit) && sim.Content.Get(unit) is UnitDef { Engine: not null }
                && (entry.Technology is not { } technology || CampGrowth.Knows(sim, camp.Id, race, camp.Level, technology)))
            {
                engines.Add(unit.Value);
            }
        }

        (byte gate, byte wall, byte towers) = CampaignEstimate.LayoutOf(sim.Content, template);
        return new IntelRecord(FactionIds.Player, camp.Id, sim.Tick, units.Count, units.Count, shooters, gate, wall, towers, template.GateCauldrons,
            [.. engines.Select(e => new DefId(e))], Intel.PrepOf(world, camp), sim.Tick);
    }

    /// <summary>Executes <see cref="ScoutCommand"/> (see the class remarks).</summary>
    internal static void Send(Simulation sim, EntityId lodge, int settlement)
    {
        if (WhyNot(sim, lodge, settlement) is { } why)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "{kind} ignored: {why}", LogField.Of("kind", ScoutCommand.KindName), LogField.Of("why", why));
            sim.World?.AddCombatEvent(sim.Tick, Combat.CombatEventKind.CommandRejected, lodge, EntityId.None, ScoutCommand.KindName, why, -1, -1);
            return;
        }

        GameWorld world = sim.World!;
        ScoutingDef rules = sim.Content.Campaign.Scouting!;
        EntityId scout = PickScout(sim, lodge);
        StrategicSettlements.TryGet(world, settlement, out SettlementRecord camp);
        (int lx, int ly) = CenterOf(sim, world.Buildings.Get(lodge));
        Position at = sim.Positions.Get(scout);
        long way = (long)Math.Max(1, AgentMovement.Distance(lx, ly, camp.X, camp.Y)) * rules.TicksPerTile;
        long watchEnd = sim.Tick + way + rules.LookTicks;
        TravelRules.TakeOff(sim, world, scout);
        world.Scouting.Set(new ScoutTrip(scout, lodge, settlement, (at.TileY * world.Size) + at.TileX, sim.Tick, watchEnd, watchEnd + way, null));
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Scout {scout} leaves lodge {lodge} for camp {camp}, back at {tick}",
            LogField.Of("scout", scout.ToString()), LogField.Of("lodge", lodge.ToString()), LogField.Of("camp", settlement), LogField.Of("tick", watchEnd + way));
    }

    /// <summary>Executes <see cref="TrackRaidCommand"/> (see the class remarks).</summary>
    internal static void Track(Simulation sim)
    {
        if (WhyNotTrack(sim) is { } why)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "{kind} ignored: {why}", LogField.Of("kind", TrackRaidCommand.KindName), LogField.Of("why", why));
            sim.World?.AddCombatEvent(sim.Tick, Combat.CombatEventKind.CommandRejected, EntityId.None, EntityId.None, TrackRaidCommand.KindName, why, -1, -1);
            return;
        }

        GameWorld world = sim.World!;
        LastRaidRecord last = world.Factions.LastRaid!;
        StrategicSettlements.TryGet(world, last.Source, out SettlementRecord camp);

        // Step 3b (A2-06): the last raid's trail (one laid from its record when none is kept); he starts at the furthest mark read on it.
        RaidTrail trail = TrailRules.OfLastRaid(world) ?? TrailRules.LayFromRecord(sim, world)!;
        SetOut(sim, world, camp, trail, TrackSetOut);
    }

    /// <summary>
    /// Executes <see cref="ScoutOrderCommand"/> with <see cref="ScoutOrder.Recall"/> (step 3b, wave 3б.6, A2-05): the scout on the track turns home now
    /// with what he read (<see cref="TrackReading.Recall"/>), or the order is refused with an event.
    /// </summary>
    internal static void Recall(Simulation sim, EntityId scout)
    {
        if (WhyNotRecall(sim, scout) is { } why)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "{kind} ignored: {why}", LogField.Of("kind", ScoutOrderCommand.KindName), LogField.Of("why", why));
            sim.World?.AddCombatEvent(sim.Tick, Combat.CombatEventKind.CommandRejected, scout, EntityId.None, ScoutOrderCommand.KindName, why, -1, -1);
            return;
        }

        GameWorld world = sim.World!;
        ScoutTrip trip = world.Scouting.Trips.First(t => t.Scout == scout);
        if (trip.Mode == ScoutMode.Watching)
        {
            CampWatch.Recall(sim, world, trip); // step 3b, wave 3б.13 (A2-24): a watch is called back too
            return;
        }

        TrackReading.Recall(sim, world, trip);
    }

    /// <summary>
    /// Somebody goes on <paramref name="trail"/> towards <paramref name="camp"/> now (checked by the caller: <see cref="WhyNotTrack"/> or
    /// <see cref="WhyNotFollow"/>): a scout of a lodge with room, or a resident on his own; he starts at the furthest mark read on it, and the event
    /// <paramref name="reason"/> tells it with about when he is back.
    /// </summary>
    internal static void SetOut(Simulation sim, GameWorld world, SettlementRecord camp, RaidTrail trail, string reason)
    {
        ScoutingDef rules = sim.Content.Campaign.Scouting!;
        (EntityId lodge, EntityId scout) = TrackScout(sim, world);
        Position at = sim.Positions.Get(scout);
        int from = (at.TileY * world.Size) + at.TileX;
        var trip = new ScoutTrip(scout, lodge, camp.Id, from, sim.Tick, FactionTable.Never, FactionTable.Never, null, ScoutPurpose.Track, trail.Id,
            trail.FurthestRead, from, 0, 0, ScoutMode.ToTrail, null);
        int start = HomeTile(sim, world, trip);
        int mark = trail.Marks[trail.FurthestRead].Tile;
        long walk = TrackReading.WalkTicks(rules, Math.Max(Math.Abs((start % world.Size) - (mark % world.Size)), Math.Abs((start / world.Size) - (mark / world.Size))),
            lodge != EntityId.None);
        trip = trip with { Tile = start, NextTick = sim.Tick + walk, Path = [start] };
        TravelRules.TakeOff(sim, world, scout);
        world.Scouting.Set(trip);
        long back = sim.Tick + ((long)TrackReading.EstimateHours(sim, trip) * Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay));
        TrackEvent(sim, world, camp, reason, trip, back, -1);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Scout {scout} goes on trail {trail} of the raid from camp {camp}{alone} at mark {mark}, back at about {tick}",
            LogField.Of("scout", scout.ToString()), LogField.Of("trail", trail.Id), LogField.Of("camp", camp.Id),
            LogField.Of("alone", lodge == EntityId.None ? " without a lodge" : string.Empty), LogField.Of("mark", trail.FurthestRead), LogField.Of("tick", back));
    }

    // The look ends: the scout is lost (it dies) or remembers the camp; a camp that is gone shows nothing.
    private static void Watch(Simulation sim, GameWorld world, ScoutTrip trip)
    {
        if (!StrategicSettlements.TryGet(world, trip.Settlement, out SettlementRecord camp) || camp.State == SettlementState.Destroyed)
        {
            return;
        }

        int loss = sim.Content.Campaign.Scouting is not { } rules ? 0
            : (Intel.PrepOf(world, camp) & IntelFlags.Gathering) != 0 ? rules.GatheringLossPermille
            : rules.LossPermille;
        if (Roll(sim, trip) < loss)
        {
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Scout {scout} does not come back from camp {camp}",
                LogField.Of("scout", trip.Scout.ToString()), LogField.Of("camp", trip.Settlement));
            world.Scouting.Remove(trip.Scout);
            ResidentRules.Die(sim, trip.Scout);
            return;
        }

        world.Scouting.Set(trip with { Report = Look(sim, camp) });
    }

    // The scout is back next to its lodge (or where it left) and hands in its report unless the player saw the camp later; step 3b: one wounded
    // on the track comes back with the health of a wounded man (the camp he found was explored when he found it, and its letter went then).
    private static void ComeHome(Simulation sim, GameWorld world, ScoutTrip trip)
    {
        int center = HomeTile(sim, world, trip);
        world.Scouting.Remove(trip.Scout);
        TravelRules.PutDownAround(sim, world, [trip.Scout], center, trip.FromTile, trip.FromTile, HeroStopReason.Arrived);
        Tell(sim, world, trip.Report);
        if (trip.OnTrack && trip.Mode == ScoutMode.Wounded)
        {
            TrackReading.Wound(sim, world, trip.Scout);
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Scout {scout} is back from camp {camp}{report}",
            LogField.Of("scout", trip.Scout.ToString()), LogField.Of("camp", trip.Settlement), LogField.Of("report", trip.Report is null ? " with nothing to tell" : string.Empty));
    }

    // 0–999 from the seed, the scout and the tick it left.
    internal static int Roll(Simulation sim, ScoutTrip trip) =>
        (int)(SplitMix64.Mix(sim.Seed ^ SplitMix64.Mix(LossSalt ^ ((ulong)(uint)trip.Scout.Index * SplitMix64.Gamma) ^ (ulong)trip.StartTick)) % Permille);

    // A finished scout lodge of the player.
    private static bool IsLodge(Simulation sim, GameWorld world, EntityId lodge, ScoutingDef rules, out Building building) =>
        world.Buildings.TryGet(lodge, out building) && building.Settlement == Building.PlayerSettlement && building.State == BuildingState.Active
        && string.Equals(Construction.DefOf(sim.Content, building).Id, rules.Building, StringComparison.Ordinal);

    // The middle tile of a building's footprint.
    private static (int X, int Y) CenterOf(Simulation sim, Building b)
    {
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        return (b.X + (width / 2), b.Y + (height / 2));
    }
}

/// <summary>
/// Wave 4b (Г3): the order «Разведать» — lodge <paramref name="Lodge"/> sends a scout to camp <paramref name="Settlement"/> (<see cref="Scouting"/>).
/// </summary>
/// <param name="Lodge">The player's finished scout lodge.</param>
/// <param name="Settlement">The known camp.</param>
public sealed record ScoutCommand(EntityId Lodge, int Settlement) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "scout_camp";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Scouting.Send(sim, Lodge, Settlement);
    }

    /// <summary>Writes the lodge and the settlement.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Lodge.WriteState(writer);
        writer.WriteInt32(Settlement);
    }
}

/// <summary>
/// Concept rework step 1 (the owner's decision Р5): «Пойти по следу» — somebody goes on the track of the last raid to find the camp it came
/// from (<see cref="Scouting"/>): a scout of a lodge with room, or a resident on his own. Core chooses who.
/// </summary>
public sealed record TrackRaidCommand : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "track_raid";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Scouting.Track(sim);
    }

    /// <summary>Writes nothing: the command has no fields.</summary>
    public void WriteState(StateWriter writer) => ArgumentNullException.ThrowIfNull(writer);
}

/// <summary>DTO of <see cref="TrackRaidCommand"/> (concept rework step 1, format v25: a new command kind without a bump): no fields, just the kind.</summary>
public sealed record TrackRaidCommandDto : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new TrackRaidCommand();
}

/// <summary>An order to a scout out on a trip (<see cref="ScoutOrderCommand"/>, step 3b wave 3б.6). Append only: replays name it by <see cref="ScoutOrderNames.Orders"/>.</summary>
public enum ScoutOrder : byte
{
    /// <summary>«Вернуть» (A2-05): the scout on the track turns home now with what he read.</summary>
    Recall = 0,

    /// <summary>
    /// «Оставить наблюдать» (step 3b, wave 3б.13, A2-24, <see cref="CampWatch"/>): a scout watches the found camp or stand numbered by the command's
    /// argument — the one named, who found it and walks home, stays; with no scout named Core sends one.
    /// </summary>
    Stay = 1,

    /// <summary>
    /// The answer at a fork (step 3b, wave 3б.14, A2-07, <see cref="TrackFork"/>): the scout waiting at the fork of his trail takes the way named by the
    /// command's argument — <see cref="TrackFork.Self"/> («Решай сам»: the stronger), <see cref="TrackFork.Onward"/> or <see cref="TrackFork.Aside"/>.
    /// </summary>
    Branch = 2,
}

/// <summary>Save names of the scouts' orders (snake_case, indexed by value, append only).</summary>
public static class ScoutOrderNames
{
    /// <summary>Names of <see cref="ScoutOrder"/>.</summary>
    public static IReadOnlyList<string> Orders { get; } = ["recall", "stay", "branch"];
}

/// <summary>
/// Step 3b, wave 3б.6 (A2-05): an order to scout <paramref name="Scout"/> out on a trip — one command for every order a scout gets (the game's
/// commands stay at 59): «Вернуть» (<see cref="ScoutOrder.Recall"/>, <see cref="Scouting.Recall"/>), «Оставить наблюдать» (<see cref="ScoutOrder.Stay"/>,
/// wave 3б.13, <see cref="CampWatch.Stay"/>: <paramref name="Scout"/> may be <see cref="EntityId.None"/>, Core then picks one), the answer at a fork
/// (<see cref="ScoutOrder.Branch"/>, wave 3б.14, <see cref="TrackFork.Answer"/>). <paramref name="Arg"/> is the order's number (none for «Вернуть»: 0; the
/// settlement to watch for «Оставить наблюдать»; the way for the fork).
/// </summary>
/// <param name="Scout">The scout (a resident on a trip).</param>
/// <param name="Order">What he is to do.</param>
/// <param name="Arg">The order's number, 0 when it takes none.</param>
public sealed record ScoutOrderCommand(EntityId Scout, ScoutOrder Order, int Arg = 0) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "scout_order";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (Order == ScoutOrder.Recall)
        {
            Scouting.Recall(sim, Scout);
            return;
        }

        if (Order == ScoutOrder.Stay)
        {
            CampWatch.Stay(sim, Scout, Arg); // step 3b, wave 3б.13 (A2-24): the argument is the place to watch
            return;
        }

        if (Order == ScoutOrder.Branch)
        {
            TrackFork.Answer(sim, Scout, Arg); // step 3b, wave 3б.14 (A2-07): the argument is the way to take
            return;
        }

        sim.World?.AddCombatEvent(sim.Tick, Combat.CombatEventKind.CommandRejected, Scout, EntityId.None, KindName, CaptiveRules.UnknownOrder, -1, -1);
    }

    /// <summary>Writes the scout, the order as one byte and its number.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Scout.WriteState(writer);
        writer.WriteByte((byte)Order);
        writer.WriteInt32(Arg);
    }
}

/// <summary>DTO of <see cref="ScoutOrderCommand"/> (format v105, step 3b wave 3б.6, a new command kind without a bump).</summary>
/// <param name="Index">The scout's slot index.</param>
/// <param name="Generation">The scout's generation.</param>
/// <param name="Order">The order's name (<see cref="ScoutOrderNames.Orders"/>).</param>
/// <param name="Arg">The order's number.</param>
public sealed record ScoutOrderCommandDto(int Index, int Generation, string Order, int Arg) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand()
    {
        int order = RaidTrailNames.IndexOf(ScoutOrderNames.Orders, Order);
        if (order < 0)
        {
            throw new ArgumentException($"Unknown scout order '{Order}'.", nameof(Order));
        }

        return new ScoutOrderCommand(new EntityId(Index, Generation), (ScoutOrder)order, Arg);
    }
}

/// <summary>DTO of <see cref="ScoutCommand"/> (format v25, wave 4b, a new command kind without a bump).</summary>
/// <param name="Index">Lodge slot index.</param>
/// <param name="Generation">Lodge generation.</param>
/// <param name="Settlement">The camp's settlement number.</param>
public sealed record ScoutCommandDto(int Index, int Generation, int Settlement) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new ScoutCommand(new EntityId(Index, Generation), Settlement);
}
