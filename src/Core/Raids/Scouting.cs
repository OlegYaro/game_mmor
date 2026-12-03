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
/// (<see cref="FactionTable.LastRaid"/>). Refused (<see cref="WhyNotTrack"/>) without scouting data, before any raid ended, when the camp is
/// gone or already found (its center tile is explored), while somebody is already on the way to it, in an alarm, and with nobody to send. A
/// scout of a finished lodge with room goes first (the lodge in entity order, the scout as for «Разведать»); with no such lodge a resident
/// goes by himself from the settlement's center (a laborer first), <see cref="ScoutingDef.TrackLaborerPacePermille"/> slower each way and
/// with <see cref="ScoutingDef.TrackLaborerLossPermille"/> of loss. The whole trip takes <see cref="TripTicks"/>:
/// <see cref="ScoutingDef.TrackTripMinTicks"/>…<see cref="ScoutingDef.TrackTripMaxTicks"/> by a hash of the seed (the owner's «пара дней»,
/// 0.8–2.1 days), slower for the resident, shorter by <see cref="ScoutingDef.TrackFledPermille"/> when raiders fled a broken raid (they show
/// the way); of it the way out takes <see cref="ScoutingDef.TrackTicksPerTile"/> a tile, the way home <see cref="ScoutingDef.TicksPerTile"/>
/// a tile, and the search at the end of the way out the rest (at least <see cref="ScoutingDef.LookTicks"/>, so a far camp takes longer).
/// When the search ends the scout is lost as on a look (the gathering's loss while the camp
/// gathers); else it finds the camp with the chance of the raid's outcome (<see cref="ScoutingDef.TrackRetreatedPermille"/>,
/// <see cref="ScoutingDef.TrackRepelledPermille"/>), less <see cref="ScoutingDef.TrackDecayPermillePerDay"/> for every whole day the track
/// waited, at least <see cref="ScoutingDef.TrackMinPermille"/>. A scout that lost the track searches on
/// (<see cref="ScoutingDef.TrackLostMinTicks"/>…<see cref="ScoutingDef.TrackLostMaxTicks"/> more) and then finds it. Back home with the camp,
/// the circle of <see cref="RaidBalanceDef.TrackRevealTiles"/> around it is explored and its report becomes the player's intel.</para>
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

    /// <summary>Event reason: somebody went on the track (<see cref="FactionEvent.AtTick"/> the tick he is back if the search goes well).</summary>
    public const string TrackSetOut = "set_out";

    /// <summary>Event reason: the scout lost the track and searches on (<see cref="FactionEvent.AtTick"/> the new tick he is back).</summary>
    public const string TrackLostTrail = "lost_trail";

    /// <summary>Event reason: the scout is back with the camp, which is explored now.</summary>
    public const string TrackFound = "found";

    /// <summary>Event reason: the scout did not come back.</summary>
    public const string TrackScoutLost = "scout_lost";

    /// <summary>Event reason: the scout is back with nothing (the camp was gone).</summary>
    public const string TrackNothing = "nothing";

    /// <summary>Event reason: the reminder, the track cools and nobody is on it.</summary>
    public const string TrackCooling = "cooling";

    /// <summary>Event reason: the hunters brought word of the camp (the guarantee), which is explored now.</summary>
    public const string TrackHunters = "hunters";

    private const int Permille = 1000;

    // Salt of the loss roll (any odd constant, fixed for the saves' sake).
    private const ulong LossSalt = 0x7F4A_7C15_5C0D_E5A1UL;

    // Salts of the track's rolls: the length of the search, the luck at its end, the search on after a lost track.
    private const ulong SearchSalt = 0x2545_F491_4F6C_DD1DUL;
    private const ulong LuckSalt = 0x5851_F42D_4C95_7F2DUL;
    private const ulong LostSalt = 0x1405_7B7E_F767_814FUL;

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
        if (sim.Content.Campaign.Scouting is null)
        {
            return NoScouting;
        }

        if (sim.World is not { Factions.LastRaid: { } last } world)
        {
            return NoRaid;
        }

        if (!StrategicSettlements.TryGet(world, last.Source, out SettlementRecord camp) || camp.State == SettlementState.Destroyed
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
    /// way home ends is put down next to its lodge and hands in its report; a trip whose scout is gone or back on the map ends. Nothing
    /// without a world or while no scout is out.
    /// </summary>
    public static void Tick(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return;
        }

        LastRaidTrack(sim, world);
        if (world.Scouting.IsDefault)
        {
            return;
        }

        foreach (ScoutTrip trip in world.Scouting.Trips.ToArray())
        {
            if (!sim.Entities.IsAlive(trip.Scout) || !world.Residents.TryGet(trip.Scout, out Resident scout) || scout.State != ResidentState.Travelling)
            {
                world.Scouting.Remove(trip.Scout);
            }
            else if (sim.Tick == trip.WatchEndTick)
            {
                if (trip.OnTrack)
                {
                    WatchTrack(sim, world, trip);
                }
                else
                {
                    Watch(sim, world, trip);
                }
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
            TrackEvent(sim, world, camp, TrackCooling, null, last.EndTick + rules.TrackGuaranteeTicks);
        }

        if (sim.Tick >= last.EndTick + rules.TrackGuaranteeTicks)
        {
            Reveal(sim, world, camp, Look(sim, camp));
            TrackEvent(sim, world, camp, TrackHunters, null, sim.Tick);
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The hunters bring word of camp {camp}, the last raid's", LogField.Of("camp", camp.Id));
        }
    }

    // The camp is found: the circle around it is explored (at least its center tile, so a data without a circle still marks it found and the
    // hunters speak once) and the report becomes the player's intel unless the player saw the camp later.
    private static void Reveal(Simulation sim, GameWorld world, SettlementRecord camp, IntelRecord? report)
    {
        world.Fog.Explore(camp.X, camp.Y, Math.Max(1, sim.Content.Raids.TrackRevealTiles));
        if (report is not null && (!world.Factions.Intel.TryGet(FactionIds.Player, camp.Id, out IntelRecord known) || known.SeenTick < report.SeenTick))
        {
            world.Factions.Intel.Set(report);
        }
    }

    // A step of the track for the letters: the camp's faction and settlement, the reason, 1 for a lodge's scout (0 for a resident on his own)
    // and the scout's name index (-1 for none), the direction the raid came from, the tick named.
    private static void TrackEvent(Simulation sim, GameWorld world, SettlementRecord camp, string reason, ScoutTrip? trip, long atTick)
    {
        int name = trip is not null && world.Residents.TryGet(trip.Scout, out Resident resident) ? resident.Name : -1;
        int entry = world.Factions.LastRaid is { } last && last.Source == camp.Id ? last.EntryTile : (camp.Y * world.Size) + camp.X;
        world.AddFactionEvent(sim.Tick, FactionEventKind.RaidTrack, camp.Faction, camp.Id, reason, trip is null || trip.Lodge == EntityId.None ? 0 : 1, name,
            RaidParty.DirectionFromCenter(sim, world, entry), atTick);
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
        ScoutingDef rules = sim.Content.Campaign.Scouting!;
        LastRaidRecord last = world.Factions.LastRaid!;
        StrategicSettlements.TryGet(world, last.Source, out SettlementRecord camp);
        (EntityId lodge, EntityId scout) = TrackScout(sim, world);
        Position at = sim.Positions.Get(scout);
        (int fx, int fy) = lodge == EntityId.None ? (at.TileX, at.TileY) : CenterOf(sim, world.Buildings.Get(lodge));
        long tiles = Math.Max(1, AgentMovement.Distance(fx, fy, camp.X, camp.Y));
        long pace = lodge == EntityId.None ? rules.TrackLaborerPacePermille : Permille;
        long wayOut = tiles * rules.TrackTicksPerTile * pace / Permille;
        long wayHome = tiles * rules.TicksPerTile * pace / Permille;
        var trip = new ScoutTrip(scout, lodge, camp.Id, (at.TileY * world.Size) + at.TileX, sim.Tick, 0, 0, null, ScoutPurpose.Track);
        long total = TripTicks(rules, Roll(sim, trip, SearchSalt, Permille), lodge != EntityId.None, last.BrokenWithFugitives);
        long search = Math.Max(Math.Max(1, rules.LookTicks), total - wayOut - wayHome);
        long watchEnd = sim.Tick + wayOut + search;
        trip = trip with { WatchEndTick = watchEnd, HomeTick = watchEnd + wayHome };
        TravelRules.TakeOff(sim, world, scout);
        world.Scouting.Set(trip);
        TrackEvent(sim, world, camp, TrackSetOut, trip, trip.HomeTick);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Scout {scout} goes on the track of the raid from camp {camp}{alone}, searching until {watch}, back at {tick}",
            LogField.Of("scout", scout.ToString()), LogField.Of("camp", camp.Id), LogField.Of("alone", lodge == EntityId.None ? " without a lodge" : string.Empty),
            LogField.Of("watch", watchEnd), LogField.Of("tick", trip.HomeTick));
    }

    /// <summary>
    /// The ticks a trip on the track takes from leaving to coming home when the track holds (see the class remarks): the roll
    /// <paramref name="roll"/> (0…999) between <see cref="ScoutingDef.TrackTripMinTicks"/> and <see cref="ScoutingDef.TrackTripMaxTicks"/>,
    /// <see cref="ScoutingDef.TrackLaborerPacePermille"/> of it for a resident without a lodge, less <see cref="ScoutingDef.TrackFledPermille"/>
    /// when fugitives of a broken raid show the way. A camp farther than that takes the walk itself.
    /// </summary>
    public static long TripTicks(ScoutingDef rules, int roll, bool fromLodge, bool fugitives)
    {
        ArgumentNullException.ThrowIfNull(rules);
        long total = rules.TrackTripMinTicks + (Math.Clamp(roll, 0, Permille - 1) * (long)(rules.TrackTripMaxTicks - rules.TrackTripMinTicks) / (Permille - 1));
        if (!fromLodge)
        {
            total = total * rules.TrackLaborerPacePermille / Permille;
        }

        if (fugitives)
        {
            total -= total * rules.TrackFledPermille / Permille; // the fled raiders show the way (A2-37)
        }

        return total;
    }

    // The search on the track ends (see the class remarks): the scout is lost, finds the camp, or loses the track and searches on; after a lost
    // track it finds the camp. A camp that is gone shows nothing.
    private static void WatchTrack(Simulation sim, GameWorld world, ScoutTrip trip)
    {
        ScoutingDef rules = sim.Content.Campaign.Scouting!;
        if (!StrategicSettlements.TryGet(world, trip.Settlement, out SettlementRecord camp) || camp.State == SettlementState.Destroyed)
        {
            return;
        }

        if (trip.Purpose == ScoutPurpose.TrackLost)
        {
            world.Scouting.Set(trip with { Report = Look(sim, camp) });
            return;
        }

        int loss = trip.Lodge == EntityId.None ? rules.TrackLaborerLossPermille : rules.LossPermille;
        if ((Intel.PrepOf(world, camp) & IntelFlags.Gathering) != 0)
        {
            loss = Math.Max(loss, rules.GatheringLossPermille);
        }

        if (Roll(sim, trip) < loss)
        {
            TrackEvent(sim, world, camp, TrackScoutLost, trip, sim.Tick);
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Scout {scout} does not come back from the track of camp {camp}",
                LogField.Of("scout", trip.Scout.ToString()), LogField.Of("camp", trip.Settlement));
            world.Scouting.Remove(trip.Scout);
            ResidentRules.Die(sim, trip.Scout);
            return;
        }

        if (Roll(sim, trip, LuckSalt, Permille) < TrackChance(sim, rules, trip))
        {
            world.Scouting.Set(trip with { Report = Look(sim, camp) });
            return;
        }

        long more = rules.TrackLostMinTicks + (Roll(sim, trip, LostSalt, Permille) * (long)(rules.TrackLostMaxTicks - rules.TrackLostMinTicks) / (Permille - 1));
        long watchEnd = sim.Tick + Math.Max(1, more);
        ScoutTrip on = trip with { WatchEndTick = watchEnd, HomeTick = watchEnd + (trip.HomeTick - trip.WatchEndTick), Purpose = ScoutPurpose.TrackLost };
        world.Scouting.Set(on);
        TrackEvent(sim, world, camp, TrackLostTrail, on, on.HomeTick);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Scout {scout} lost the track of camp {camp}; searching until {watch}",
            LogField.Of("scout", trip.Scout.ToString()), LogField.Of("camp", trip.Settlement), LogField.Of("watch", watchEnd));
    }

    /// <summary>
    /// The chance, in thousandths, that the search of <paramref name="trip"/> ends with its camp found (see the class remarks): by the outcome of
    /// the raid it follows, less the decay for every whole day between the raid's end and the scout's leaving, at least the minimum; the minimum
    /// when the last raid is another camp's.
    /// </summary>
    public static int TrackChance(Simulation sim, ScoutingDef rules, ScoutTrip trip)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(trip);
        if (sim.World?.Factions.LastRaid is not { } last || last.Source != trip.Settlement)
        {
            return rules.TrackMinPermille;
        }

        int chance = last.Outcome == RaidOutcome.Retreated ? rules.TrackRetreatedPermille : rules.TrackRepelledPermille;
        long days = Math.Max(0, trip.StartTick - last.EndTick) / Math.Max(1, sim.Calendar.TicksPerDay);
        return (int)Math.Max(rules.TrackMinPermille, chance - (days * rules.TrackDecayPermillePerDay));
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

    // The scout is back next to its lodge (or where it left) and hands in its report unless the player saw the camp later.
    private static void ComeHome(Simulation sim, GameWorld world, ScoutTrip trip)
    {
        int center = trip.FromTile;
        if (world.Buildings.TryGet(trip.Lodge, out Building lodge) && lodge.Settlement == Building.PlayerSettlement)
        {
            (int lx, int ly) = CenterOf(sim, lodge);
            center = (ly * world.Size) + lx;
        }

        world.Scouting.Remove(trip.Scout);
        TravelRules.PutDownAround(sim, world, [trip.Scout], center, trip.FromTile, trip.FromTile, HeroStopReason.Arrived);
        if (trip.OnTrack && StrategicSettlements.TryGet(world, trip.Settlement, out SettlementRecord camp))
        {
            // Concept rework step 1 (Р5): back from the track, the camp he found is explored around and told; nothing found, he says so.
            bool news = !IsFound(world, camp);
            if (trip.Report is not null)
            {
                Reveal(sim, world, camp, trip.Report);
            }

            if (trip.Report is null || news)
            {
                TrackEvent(sim, world, camp, trip.Report is null ? TrackNothing : TrackFound, trip, sim.Tick);
            }
        }
        else if (trip.Report is { } report
            && (!world.Factions.Intel.TryGet(FactionIds.Player, trip.Settlement, out IntelRecord known) || known.SeenTick < report.SeenTick))
        {
            world.Factions.Intel.Set(report);
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Scout {scout} is back from camp {camp}{report}",
            LogField.Of("scout", trip.Scout.ToString()), LogField.Of("camp", trip.Settlement), LogField.Of("report", trip.Report is null ? " with nothing to tell" : string.Empty));
    }

    // 0–999 from the seed, the scout and the tick it left.
    internal static int Roll(Simulation sim, ScoutTrip trip) =>
        (int)(SplitMix64.Mix(sim.Seed ^ SplitMix64.Mix(LossSalt ^ ((ulong)(uint)trip.Scout.Index * SplitMix64.Gamma) ^ (ulong)trip.StartTick)) % Permille);

    // 0…range-1 from the seed, the scout, the tick it left and a salt (a roll of its own for every question of the track).
    internal static int Roll(Simulation sim, ScoutTrip trip, ulong salt, int range) =>
        (int)(SplitMix64.Mix(sim.Seed ^ SplitMix64.Mix(salt ^ ((ulong)(uint)trip.Scout.Index * SplitMix64.Gamma) ^ (ulong)trip.StartTick)) % (ulong)Math.Max(1, range));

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

/// <summary>DTO of <see cref="ScoutCommand"/> (format v25, wave 4b, a new command kind without a bump).</summary>
/// <param name="Index">Lodge slot index.</param>
/// <param name="Generation">Lodge generation.</param>
/// <param name="Settlement">The camp's settlement number.</param>
public sealed record ScoutCommandDto(int Index, int Generation, int Settlement) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new ScoutCommand(new EntityId(Index, Generation), Settlement);
}
