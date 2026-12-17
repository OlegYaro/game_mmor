using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Residents;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.War.CaptiveTalkWorld;

namespace Core.Tests.War;

/// <summary>
/// The watch over a found camp (concept rework step 3b, wave 3б.13, A2-24, <see cref="CampWatch"/>; <see cref="ScoutOrderCommand"/> with
/// <see cref="ScoutOrder.Stay"/>): a scout walks to a camp the player found and watches it up to three days — the player's intel is what he sees, a raid
/// gathering there is told at once, an ambush wounds him, «Вернуть» calls him back; the one who found it may stay where he stands; a found clan's raid
/// is told three hours earlier; everything saves and goes on alike.
/// </summary>
public sealed class WatchTests
{
    private static SearchRewardsDef Rules => SimTestData.Real.Raids.SearchRewards!;

    // The data where scouts are never lost on a look, with the watch's ambush at `ambush` thousandths an hour.
    private static ContentCatalog Ambush(int ambush) => SimTestData.WithFiles(
        ("balance/campaign.json", json => json.Replace("\"lossPermille\": 100", "\"lossPermille\": 0", StringComparison.Ordinal)),
        ("balance/raids.json", json => json.Replace("\"watchAmbushPermilleHour\": 15", "\"watchAmbushPermilleHour\": " + ambush, StringComparison.Ordinal)));

    // A game with a scout lodge, two farmers and the first orc camp found.
    private static (Simulation Sim, EntityId Lodge, SettlementRecord Camp) Found(int ambush = 0)
    {
        (Simulation sim, EntityId lodge, SettlementRecord camp) = NewGame(Ambush(ambush), withLodge: true);
        Jobs.JobTestWorld.SpawnIdle(sim, "farmer");
        Jobs.JobTestWorld.SpawnIdle(sim, "farmer");
        sim.World!.Factions.GraceUntilTick = long.MaxValue / 4; // no raid of its own in these tests
        Scouting.ExploreCamp(sim, sim.World, camp);
        return (sim, lodge, camp);
    }

    private static ScoutTrip Watch(Simulation sim, SettlementRecord camp)
    {
        sim.Enqueue(new ScoutOrderCommand(EntityId.None, ScoutOrder.Stay, camp.Id));
        sim.Step();
        return Assert.Single(sim.World!.Scouting.Trips);
    }

    private static long Hour(Simulation sim) => sim.Calendar.TicksPerDay / Calendar.HoursPerDay;

    // A camp the player did not find is refused; a found one gets a scout of the lodge, who walks there and watches it three days: the intel is his,
    // a raid decided there (or at its stand) is told at once, another camp's not; at the end he walks home with what he saw.
    [Fact]
    [Trait("Req", "FR-WAR-07")]
    [Trait("Req", "FR-WAR-09")]
    public void AScoutWatchesAFoundCampAndTellsARaidGatheringThereAtOnce()
    {
        (Simulation sim, EntityId lodge, SettlementRecord camp) = NewGame(Ambush(0), withLodge: true);
        GameWorld world = sim.World!;
        Jobs.JobTestWorld.SpawnIdle(sim, "farmer");
        world.Factions.GraceUntilTick = long.MaxValue / 4;
        Assert.Equal(3, Rules.WatchDays);
        Assert.Equal(15, Rules.WatchAmbushPermilleHour);
        Assert.Equal(1125, Rules.KnownWarnBonusTicks);

        // Not found yet: refused, with its reason.
        Assert.Equal(CampWatch.NotFound, CampWatch.WhyNot(sim, EntityId.None, camp.Id));
        sim.Enqueue(new ScoutOrderCommand(EntityId.None, ScoutOrder.Stay, camp.Id));
        sim.Step();
        Assert.Equal((ScoutOrderCommand.KindName, CampWatch.NotFound),
            (world.CombatEvents.Last(e => e.Kind == CombatEventKind.CommandRejected).Name, world.CombatEvents.Last(e => e.Kind == CombatEventKind.CommandRejected).Reason));
        Assert.True(world.Scouting.IsDefault);

        Scouting.ExploreCamp(sim, world, camp);
        Assert.Null(CampWatch.WhyNot(sim, EntityId.None, camp.Id));
        ScoutTrip walking = Watch(sim, camp);
        Assert.Equal((ScoutPurpose.Watch, ScoutMode.Watching, FactionTable.Never, lodge, camp.Id),
            (walking.Purpose, walking.Mode, walking.WatchEndTick, walking.Lodge, walking.Settlement));
        Assert.True(walking.NextTick > sim.Tick);
        Assert.False(CampWatch.IsWatching(walking));
        Assert.Equal(ResidentState.Travelling, world.Residents.Get(walking.Scout).State);
        Assert.Equal(CampWatch.WatchSetOut, world.FactionEvents.Last(e => e.Kind == FactionEventKind.RaidTrack).Reason);
        Assert.Equal(Scouting.AlreadyOut, CampWatch.WhyNot(sim, EntityId.None, camp.Id));
        Assert.True(TrackReading.EstimateHours(sim, walking) >= Rules.WatchDays * Calendar.HoursPerDay);

        // He is there: the watch starts, and the intel of the camp is his look.
        StepUntil(sim, () => CampWatch.IsWatching(Assert.Single(world.Scouting.Trips)));
        ScoutTrip watching = Assert.Single(world.Scouting.Trips);
        Assert.Equal((camp.Y * world.Size) + camp.X, watching.Tile);
        Assert.Equal(watching, CampWatch.WatchOf(world, camp.Id));
        Assert.True(world.Factions.Intel.TryGet(FactionIds.Player, camp.Id, out IntelRecord seen));
        Assert.Equal(seen.SeenTick + (Rules.WatchDays * sim.Calendar.TicksPerDay), watching.WatchEndTick);
        Assert.InRange(seen.SeenTick, sim.Tick - 1, sim.Tick);
        sim.Step((int)Hour(sim) + 1);
        Assert.True(world.Factions.Intel.TryGet(FactionIds.Player, camp.Id, out IntelRecord later) && later.SeenTick > seen.SeenTick);

        // A raid decided at the camp, or at its stand, is told at once; one of another camp is not.
        int events = world.FactionEvents.Count(e => e.Kind == FactionEventKind.RaidWatched);
        CampWatch.OnRaidDecided(sim, world, Gathering(sim, camp.Id, 77), camp.Id);
        FactionEvent word = world.FactionEvents.Last(e => e.Kind == FactionEventKind.RaidWatched);
        Assert.Equal((camp.Id, 77, 5), (word.Settlement, word.Shift, word.Total));
        SettlementRecord other = AddCamp(sim, camp, 0, 1000, 1000, cunning: false);
        int stand = other.Id + 1;
        world.Factions.SettlementsList.Add(new SettlementRecord(stand, camp.Faction, camp.X - 3, camp.Y - 3, 0, 100, 0, SettlementState.Strategic, FactionTable.Never,
            AssaultMode.None, FactionTable.Never, Kind: SettlementKind.Stand, Owner: camp.Id, LeaveTick: sim.Tick + sim.Calendar.TicksPerDay));
        CampWatch.OnRaidDecided(sim, world, Gathering(sim, stand, 78), camp.Id);
        CampWatch.OnRaidDecided(sim, world, Gathering(sim, other.Id, 79), other.Id);
        Assert.Equal(events + 2, world.FactionEvents.Count(e => e.Kind == FactionEventKind.RaidWatched));
        world.Factions.SettlementsList.RemoveAt(world.Factions.SettlementsList.Count - 1);

        // The watch ends: home with what he saw.
        StepUntil(sim, () => Assert.Single(world.Scouting.Trips).Mode != ScoutMode.Watching);
        ScoutTrip back = Assert.Single(world.Scouting.Trips);
        Assert.Equal(ScoutMode.Returning, back.Mode);
        Assert.NotNull(back.Report);
        Assert.Equal(CampWatch.WatchEnded, world.FactionEvents.Last(e => e.Kind == FactionEventKind.RaidTrack).Reason);
        StepUntil(sim, () => world.Scouting.IsDefault);
        Assert.NotEqual(ResidentState.Travelling, world.Residents.Get(back.Scout).State);
    }

    // The game's letters: the watch's word names the force, its side and the camp's clan, shown at the place; the loads taken back are a letter at
    // the place; a raid gone with loads says the trail is heavy.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheWatcherTellsTheWatchsWordAndTheLoadsBack()
    {
        (Simulation sim, _, SettlementRecord camp) = Found();
        GameWorld world = sim.World!;
        var watcher = new Game.Cinema.MomentWatcher();
        watcher.Collect(sim, []);
        PartyRecord party = Gathering(sim, camp.Id, 77);
        world.Factions.PartiesList.Add(party);
        world.AddFactionEvent(sim.Tick, FactionEventKind.RaidWatched, party.Faction, camp.Id, "direct", party.Id, 5, CompassDirection.East, party.ArriveTick);
        world.AddFactionEvent(sim.Tick, FactionEventKind.LootRecovered, party.Faction, camp.Id, string.Empty, 3, 120, CompassDirection.North, 0);
        Assert.True(sim.Content.TryGetId("wood", out DefId wood));
        world.Factions.LootHeld.Add(new LootLot(camp.Id, party.Id, wood, 10, FactionTable.Never));
        world.AddFactionEvent(sim.Tick, FactionEventKind.RaidRetreated, party.Faction, camp.Id, string.Empty, party.Id, 1, CompassDirection.North, 0);

        var moments = new List<Game.Cinema.Moment>();
        watcher.Collect(sim, moments);
        CampName name = CampNames.Of(sim, camp.Id)!.Value;
        Game.Cinema.Moment word = Assert.Single(moments, m => m.Kind == Game.Cinema.MomentKind.RaidWatched);
        Assert.Equal((camp.X, camp.Y, name.Clan, 5L, CompassDirection.East, party.ArriveTick), (word.X, word.Y, word.Clan, word.Amount, word.Direction, word.AtTick));
        Assert.Equal(["5*unit.orc_warrior.name"], word.Force);
        Game.Cinema.Moment back = Assert.Single(moments, m => m.Kind == Game.Cinema.MomentKind.LootRecovered);
        Assert.Equal((camp.X, camp.Y, 3L), (back.X, back.Y, back.Amount));
        Assert.Equal([1L], Assert.Single(moments, m => m.Kind == Game.Cinema.MomentKind.RaidRetreated).Numbers);
    }

    // A party of the orcs decided now at `source`, gathering, of five fighters.
    private static PartyRecord Gathering(Simulation sim, int source, int id)
    {
        Assert.True(sim.Content.TryGetId("orc_warrior", out DefId warrior));
        return new PartyRecord(id, CombatTestWorld.Orc, PartyKind.Raid, source, Building.PlayerSettlement, 150, [new PartyUnitCount(warrior, 5)], PartyState.Gathering,
            sim.Tick, sim.Tick + 750, sim.Tick + 3000, sim.Tick + 1875, -1, 0, FactionTable.Never);
    }

    // An ambush wounds him: he walks home wounded and comes back with the health of a wounded man; «Вернуть» calls a watch back with what he saw.
    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void AnAmbushWoundsTheWatchAndARecallCallsItBack()
    {
        (Simulation sim, _, SettlementRecord camp) = Found(ambush: 1000);
        GameWorld world = sim.World!;
        ScoutTrip trip = Watch(sim, camp);
        StepUntil(sim, () => CampWatch.IsWatching(Assert.Single(world.Scouting.Trips)));
        StepUntil(sim, () => Assert.Single(world.Scouting.Trips).Mode != ScoutMode.Watching);
        Assert.Equal(ScoutMode.Wounded, Assert.Single(world.Scouting.Trips).Mode);
        Assert.Equal(CampWatch.WatchAmbushed, world.FactionEvents.Last(e => e.Kind == FactionEventKind.RaidTrack).Reason);
        StepUntil(sim, () => world.Scouting.IsDefault);
        Assert.True(world.Combatants.Get(trip.Scout).Hp < Combatants.MaxHp(sim, trip.Scout));

        (Simulation calm, _, SettlementRecord found) = Found();
        GameWorld w = calm.World!;
        ScoutTrip watch = Watch(calm, found);
        Assert.Null(Scouting.WhyNotRecall(calm, watch.Scout)); // on his way there
        StepUntil(calm, () => CampWatch.IsWatching(Assert.Single(w.Scouting.Trips)));
        calm.Enqueue(new ScoutOrderCommand(watch.Scout, ScoutOrder.Recall));
        calm.Step();
        ScoutTrip home = Assert.Single(w.Scouting.Trips);
        Assert.Equal(ScoutMode.Returning, home.Mode);
        Assert.NotNull(home.Report);
        Assert.Equal(Scouting.TrackRecalled, w.FactionEvents.Last(e => e.Kind == FactionEventKind.RaidTrack).Reason);
        Assert.Equal(Scouting.NotSearching, Scouting.WhyNotRecall(calm, home.Scout));
    }

    // The scout who found the camp and walks home may stay where he stands: his word goes home at once and he watches from the next tick; another
    // scout named, or one who found another place, is refused; a destroyed camp ends the watch.
    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void TheOneWhoFoundItMayStayAndAGoneCampEndsTheWatch()
    {
        (Simulation sim, EntityId lodge, SettlementRecord camp) = Found();
        GameWorld world = sim.World!;
        EntityId scout = Scouting.PickScout(sim, lodge);
        Core.Travel.TravelRules.TakeOff(sim, world, scout);
        int at = (camp.Y * world.Size) + camp.X;
        IntelRecord report = Scouting.Look(sim, camp)!;
        world.Scouting.Set(new ScoutTrip(scout, lodge, camp.Id, at, sim.Tick, sim.Tick, sim.Tick + 5000, report, ScoutPurpose.Track, RaidTrails.FirstId, 3, at,
            sim.Tick + 5000, 0, ScoutMode.FoundReturning, [at]));
        Assert.Equal(Scouting.NoTrip, CampWatch.WhyNot(sim, world.HeroEntity, camp.Id));
        Assert.Null(CampWatch.WhyNot(sim, scout, camp.Id));

        sim.Enqueue(new ScoutOrderCommand(scout, ScoutOrder.Stay, camp.Id));
        sim.Step();
        ScoutTrip stays = Assert.Single(world.Scouting.Trips);
        Assert.Equal((ScoutPurpose.Watch, ScoutMode.Watching, 0, (IntelRecord?)null), (stays.Purpose, stays.Mode, stays.TrailId, stays.Report));
        Assert.True(world.Factions.Intel.TryGet(FactionIds.Player, camp.Id, out _));
        sim.Step(2);
        Assert.True(CampWatch.IsWatching(Assert.Single(world.Scouting.Trips)));

        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.Id == camp.Id);
        settlements[index] = settlements[index] with { State = SettlementState.Destroyed };
        StepUntil(sim, () => Assert.Single(world.Scouting.Trips).Mode != ScoutMode.Watching);
        ScoutTrip home = Assert.Single(world.Scouting.Trips);
        Assert.Equal((ScoutMode.Returning, (IntelRecord?)null), (home.Mode, home.Report));
    }

    // A save on the way there and one while he watches go on tick for tick; the load refuses a watch with a trail or a trail trip that watches.
    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    public void ASaveDuringTheWatchGoesOnTickForTick()
    {
        (Simulation a, _, SettlementRecord camp) = Found();
        ScoutTrip trip = Watch(a, camp);
        foreach (long until in new[] { trip.NextTick + 10, trip.NextTick + (2 * Hour(a)) + 10 })
        {
            byte[] bytes = SaveGame.ToBytes(a);
            SaveLoadResult loaded = SaveGame.Read(bytes, a.Content);
            Assert.True(loaded.Succeeded, loaded.Error?.Message);
            Simulation copy = loaded.Simulation!;
            Assert.Equal(bytes, SaveGame.ToBytes(copy));
            Assert.Equal(a.World!.Scouting.Trips, copy.World!.Scouting.Trips);
            while (a.Tick < until)
            {
                a.Step();
                copy.Step();
            }

            Assert.Null(a.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        }

        Assert.True(CampWatch.IsWatching(Assert.Single(a.World!.Scouting.Trips)));

        // A watch that names a trail, or a trail trip that watches, does not load.
        ScoutTrip watching = a.World.Scouting.Trips[0];
        a.World.Scouting.Set(watching with { TrailId = RaidTrails.FirstId });
        Assert.False(SaveGame.Read(SaveGame.ToBytes(a), a.Content).Succeeded);
        a.World.Scouting.Set(watching with { Purpose = ScoutPurpose.Track, TrailId = RaidTrails.FirstId });
        Assert.False(SaveGame.Read(SaveGame.ToBytes(a), a.Content).Succeeded);
        a.World.Scouting.Set(watching);
        Assert.True(SaveGame.Read(SaveGame.ToBytes(a), a.Content).Succeeded);
    }

    // A raid from a camp the player found is told knownWarnBonusTicks before its warning (no sooner than the tick after it is decided), with its force;
    // the warning and its alarm stay where they were; one of a camp in the fog has no early word; a watch that told it already is not told again.
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-WAR-07")]
    public void AFoundClansRaidIsToldEarlierButTheAlarmKeepsItsTime()
    {
        (Simulation fog, _) = RaidTestWorld.NewTown(villagers: 1);
        (Simulation found, _) = RaidTestWorld.NewTown(villagers: 1);
        SettlementRecord camp = found.World!.Factions.Settlements[0];
        Scouting.ExploreCamp(found, found.World, camp);
        Assert.False(Scouting.IsFound(fog.World!, fog.World!.Factions.Settlements[0]));
        Assert.Equal(0, CampWatch.WarnBonus(fog, fog.World, fog.World.Factions.Settlements[0], fog.World.Factions.Settlements[0]));
        Assert.Equal(Rules.KnownWarnBonusTicks, CampWatch.WarnBonus(found, found.World, camp, camp));

        PartyRecord plain = RaidTestWorld.ForceRaid(fog, 90);
        PartyRecord told = RaidTestWorld.ForceRaid(found, 90);
        Assert.Equal((plain.ArriveTick, plain.WarnTick), (told.ArriveTick, told.WarnTick)); // the warning (and the alarm) where it was
        Assert.Equal(plain.ArriveTick - fog.Content.Raids.WarningTicks, plain.WarnTick);
        Assert.Equal(FactionTable.Never, CampWatch.ForeseenTick(fog, fog.World, plain));
        long early = CampWatch.ForeseenTick(found, found.World, told);
        Assert.Equal(Math.Max(told.DecisionTick + 1, told.WarnTick - Rules.KnownWarnBonusTicks), early);
        Assert.True(early < told.WarnTick);

        Factions.FactionTestWorld.StepTo(found, told.WarnTick + 1);
        Factions.FactionTestWorld.StepTo(fog, plain.WarnTick + 1);
        FactionEvent word = Assert.Single(found.World.FactionEvents, e => e.Kind == FactionEventKind.RaidForeseen);
        Assert.Equal((early, camp.Id, told.Id, RaidParty.CountOf(told.Composition), told.ArriveTick), (word.Tick, word.Settlement, word.Shift, word.Total, word.AtTick));
        Assert.Contains(found.World.FactionEvents, e => e.Kind == FactionEventKind.RaidWarning && e.Tick == told.WarnTick);
        Assert.DoesNotContain(fog.World.FactionEvents, e => e.Kind == FactionEventKind.RaidForeseen);
        Assert.DoesNotContain(found.World.FactionEvents, e => e.Kind == FactionEventKind.RaidWarning && e.Tick < told.WarnTick);

        // A watch over the place told the raid already: no second word.
        (Simulation watched, _, SettlementRecord at) = Found();
        GameWorld world = watched.World!;
        Watch(watched, at);
        StepUntil(watched, () => CampWatch.IsWatching(Assert.Single(world.Scouting.Trips)));
        PartyRecord party = Gathering(watched, at.Id, 99) with { WarnTick = watched.Tick + 2 };
        Assert.Equal(watched.Tick + 1, CampWatch.ForeseenTick(watched, world, party));
        CampWatch.Foresee(watched, world, party);
        Assert.DoesNotContain(world.FactionEvents, e => e.Kind == FactionEventKind.RaidForeseen);
    }
}
