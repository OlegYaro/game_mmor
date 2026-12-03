using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Core.Tests.Factions;
using Core.Tests.Jobs;
using Game.Battle;
using Game.Cinema;
using Game.Ui;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.War;

/// <summary>
/// «Пойти по следу» (concept rework step 1, the owner's decision Р5, A2-02, CUT-21, A2-38, A2-37): the camp a raid came from is no longer
/// explored when the raid ends; somebody goes on the raid's track (<see cref="TrackRaidCommand"/>) — a scout of the lodge, or without a lodge a
/// resident on his own, slower and at more risk — and in a day or two (0.8–2.1 game days by a hash of the seed) comes home with the camp; a
/// lost track is searched on longer; 72 game hours after the raid the hunters bring word of the camp whatever happened. «Лёгкая разведка» is a
/// setting of the new game. The camps have clan names (A2-15).
/// </summary>
public sealed class TrackRaidTests
{
    private static readonly int[] _fledCounts = [0, 2];

    private static ScoutingDef Rules => Sim.SimTestData.Real.Campaign.Scouting!;

    // The data with a track that always holds and scouts that always come back.
    private static ContentCatalog Sure => Sim.SimTestData.WithFile("balance/campaign.json", json => NoLoss(json)
        .Replace("\"trackRetreatedPermille\": 900", "\"trackRetreatedPermille\": 1000", StringComparison.Ordinal)
        .Replace("\"trackRepelledPermille\": 750", "\"trackRepelledPermille\": 1000", StringComparison.Ordinal));

    // The data with a track that is always lost at first (and scouts that always come back).
    private static ContentCatalog Lost => Sim.SimTestData.WithFile("balance/campaign.json", json => NoLoss(json)
        .Replace("\"trackRetreatedPermille\": 900", "\"trackRetreatedPermille\": 0", StringComparison.Ordinal)
        .Replace("\"trackRepelledPermille\": 750", "\"trackRepelledPermille\": 0", StringComparison.Ordinal)
        .Replace("\"trackMinPermille\": 250", "\"trackMinPermille\": 0", StringComparison.Ordinal));

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    [Trait("Req", "FR-WAR-09")]
    public void AScoutOfTheLodgeFindsTheRaidsCampOnItsTrackInADayOrTwo()
    {
        (Simulation sim, EntityId lodge, SettlementRecord camp) = NewGame(Sure, withLodge: true);
        GameWorld world = sim.World!;
        EntityId laborer = JobTestWorld.SpawnIdle(sim, sim.Content.Get(Wants.LaborerId(sim.Content)).Id);
        Assert.Equal(Scouting.NoRaid, Scouting.WhyNotTrack(sim));

        LastRaidRecord last = EndRaid(sim, camp, RaidOutcome.Retreated);
        Assert.Null(Scouting.WhyNotTrack(sim));
        Assert.True(Scouting.TrackFromLodge(sim));
        Assert.Equal((camp.Id, camp.Id, 0), (Scouting.TrackSource(sim), CampaignTargets.TrackTarget(sim), CampaignTargets.RetaliationOf(sim)));
        Assert.Equal(Scouting.UnknownCamp, Scouting.WhyNot(sim, lodge, camp.Id)); // «Разведать» stays for known camps only

        sim.Enqueue(new TrackRaidCommand());
        sim.Step();
        ScoutTrip trip = Assert.Single(world.Scouting.Trips);
        Assert.Equal((laborer, lodge, camp.Id, ScoutPurpose.Track, true), (trip.Scout, trip.Lodge, trip.Settlement, trip.Purpose, trip.OnTrack));
        Assert.Equal(ResidentState.Travelling, world.Residents.Get(laborer).State);
        long ticksPerDay = sim.Calendar.TicksPerDay;
        Assert.InRange(trip.HomeTick - trip.StartTick, ticksPerDay * 8 / 10, ticksPerDay * 21 / 10); // the owner's «пара дней»
        Assert.Equal(Scouting.AlreadyOut, Scouting.WhyNotTrack(sim));
        Assert.Equal(camp.Id, Scouting.TrackSource(sim)); // still offered, with the reason «already on the track»
        Assert.Equal(TrackText.HoursLeft(sim, trip), (int)((trip.HomeTick - sim.Tick + (ticksPerDay / 24) - 1) / (ticksPerDay / 24)));
        Assert.StartsWith("Bram · ui.track.phase.searching", TrackText.TripLine(k => k == "ui.track.trip" ? "{0} · {1} · {2}" : k, sim, trip, "Bram"), StringComparison.Ordinal);
        FactionEvent setOut = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.RaidTrack);
        Assert.Equal((Scouting.TrackSetOut, camp.Id, 1, trip.HomeTick), (setOut.Reason, setOut.Settlement, setOut.Shift, setOut.AtTick));

        sim.Step((int)(trip.WatchEndTick - sim.Tick));
        Assert.NotNull(Assert.Single(world.Scouting.Trips).Report);
        Assert.Equal(FogState.Unknown, world.Fog.GetState(camp.X, camp.Y)); // told only once he is home
        Assert.False(world.Factions.Intel.TryGet(FactionIds.Player, camp.Id, out _));

        sim.Step((int)(trip.HomeTick - sim.Tick));
        Assert.True(world.Scouting.IsDefault);
        Assert.NotEqual(ResidentState.Travelling, world.Residents.Get(laborer).State);
        Assert.NotEqual(FogState.Unknown, world.Fog.GetState(camp.X, camp.Y));
        Assert.True(world.Factions.Intel.TryGet(FactionIds.Player, camp.Id, out IntelRecord known));
        Assert.Equal(trip.WatchEndTick, known.SeenTick);
        Assert.Equal(Scouting.TrackFound, world.FactionEvents.Last(e => e.Kind == FactionEventKind.RaidTrack).Reason);
        Assert.Equal((Scouting.CampFound, camp.Id, 0), (Scouting.WhyNotTrack(sim), CampaignTargets.RetaliationOf(sim), Scouting.TrackSource(sim)));
        Assert.Equal(last, world.Factions.LastRaid); // the raid stays the track's record
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    [Trait("Req", "NFR-04")]
    public void TheTripsLengthIsTheDatasPairOfDaysAndRepeatsForTheSeed()
    {
        // The data: 0.8 to 2.1 days a trip, the hunters' word after 72 hours.
        (Simulation probe, _, _) = NewGame(Sim.SimTestData.Real, withLodge: false);
        long ticksPerDay = probe.Calendar.TicksPerDay;
        Assert.Equal((ticksPerDay * 8 / 10, ticksPerDay * 21 / 10, ticksPerDay * 3), (Rules.TrackTripMinTicks, Rules.TrackTripMaxTicks, Rules.TrackGuaranteeTicks));
        Assert.Equal(Rules.TrackTripMinTicks, Scouting.TripTicks(Rules, 0, fromLodge: true, fugitives: false));
        Assert.Equal(Rules.TrackTripMaxTicks, Scouting.TripTicks(Rules, 999, fromLodge: true, fugitives: false));
        long middle = Scouting.TripTicks(Rules, 500, fromLodge: true, fugitives: false);
        Assert.Equal(middle * Rules.TrackLaborerPacePermille / 1000, Scouting.TripTicks(Rules, 500, fromLodge: false, fugitives: false));
        Assert.Equal(middle - (middle * Rules.TrackFledPermille / 1000), Scouting.TripTicks(Rules, 500, fromLodge: true, fugitives: true));

        // Two games of one seed send the same scout for the same time; the rolls spread over the range.
        ScoutTrip[] trips = [.. Enumerable.Range(0, 2).Select(run =>
        {
            Assert.InRange(run, 0, 1);
            (Simulation sim, _, SettlementRecord camp) = NewGame(Sim.SimTestData.Real, withLodge: true);
            JobTestWorld.SpawnIdle(sim, "farmer");
            EndRaid(sim, camp, RaidOutcome.Repelled);
            sim.Enqueue(new TrackRaidCommand());
            sim.Step();
            return Assert.Single(sim.World!.Scouting.Trips);
        })];
        Assert.Equal(trips[0], trips[1]);

        var lengths = new HashSet<long>();
        for (int i = 0; i < 200; i++)
        {
            lengths.Add(Scouting.TripTicks(Rules, i * 5, fromLodge: true, fugitives: false));
        }

        Assert.True(lengths.Count > 150, "the length is spread over the range");
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void AFugitiveOfABrokenRaidShowsTheWayAndTheTripIsShorter()
    {
        long[] lengths = [.. _fledCounts.Select(fled =>
        {
            (Simulation sim, _, SettlementRecord camp) = NewGame(Sure, withLodge: true);
            JobTestWorld.SpawnIdle(sim, "farmer");
            LastRaidRecord last = EndRaid(sim, camp, RaidOutcome.Repelled, fled);
            Assert.Equal(fled > 0, last.BrokenWithFugitives);
            sim.Enqueue(new TrackRaidCommand());
            sim.Step();
            ScoutTrip trip = Assert.Single(sim.World!.Scouting.Trips);
            return trip.HomeTick - trip.StartTick;
        })];

        Assert.True(lengths[1] < lengths[0], $"the fugitives show the way: {lengths[1]} < {lengths[0]}");
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void WithoutALodgeAResidentGoesHimselfSlowerAndAtMoreRiskAndNobodyIsStuck()
    {
        // A resident on his own: slower than a scout, and he comes home with the camp.
        ContentCatalog sure = Sim.SimTestData.WithFile("balance/campaign.json", json => NoLoss(json)
            .Replace("\"trackRetreatedPermille\": 900", "\"trackRetreatedPermille\": 1000", StringComparison.Ordinal)
            .Replace("\"trackLaborerLossPermille\": 250", "\"trackLaborerLossPermille\": 0", StringComparison.Ordinal));
        (Simulation sim, _, SettlementRecord camp) = NewGame(sure, withLodge: false);
        GameWorld world = sim.World!;
        EntityId farmer = JobTestWorld.SpawnIdle(sim, "farmer");
        EndRaid(sim, camp, RaidOutcome.Retreated);
        Assert.False(Scouting.TrackFromLodge(sim));
        Assert.Equal("ui.track.who.alone", TrackText.Who(sim, k => k));
        sim.Enqueue(new TrackRaidCommand());
        sim.Step();
        ScoutTrip trip = Assert.Single(world.Scouting.Trips);
        Assert.Equal((farmer, EntityId.None), (trip.Scout, trip.Lodge));
        Assert.True(trip.HomeTick - trip.StartTick >= Scouting.TripTicks(Rules, 0, fromLodge: false, fugitives: false), "slower than a scout");
        Assert.Equal(0, Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.RaidTrack).Shift); // the letter «иду сам»
        sim.Step((int)(trip.HomeTick - sim.Tick));
        Assert.NotEqual(FogState.Unknown, world.Fog.GetState(camp.X, camp.Y));
        Assert.NotEqual(ResidentState.Travelling, world.Residents.Get(farmer).State);

        // A resident who never comes back (the data's risk at its worst): the letter says so, he may be followed by another, and the hunters
        // bring word 72 hours after the raid all the same.
        ContentCatalog deadly = Sim.SimTestData.WithFile("balance/campaign.json", json => json
            .Replace("\"trackLaborerLossPermille\": 250", "\"trackLaborerLossPermille\": 1000", StringComparison.Ordinal));
        (sim, _, camp) = NewGame(deadly, withLodge: false);
        world = sim.World!;
        farmer = JobTestWorld.SpawnIdle(sim, "farmer");
        LastRaidRecord last = EndRaid(sim, camp, RaidOutcome.Retreated);
        sim.Enqueue(new TrackRaidCommand());
        sim.Step();
        trip = Assert.Single(world.Scouting.Trips);
        sim.Step((int)(trip.WatchEndTick - sim.Tick) + 1);
        Assert.False(sim.Entities.IsAlive(farmer), "the resident did not come back");
        Assert.True(world.Scouting.IsDefault);
        Assert.Equal(Scouting.TrackScoutLost, world.FactionEvents.Last(e => e.Kind == FactionEventKind.RaidTrack).Reason);
        Assert.Equal(FogState.Unknown, world.Fog.GetState(camp.X, camp.Y));

        sim.Step((int)(last.EndTick + Rules.TrackGuaranteeTicks - sim.Tick) + 1);
        Assert.NotEqual(FogState.Unknown, world.Fog.GetState(camp.X, camp.Y));
        Assert.True(world.Factions.Intel.TryGet(FactionIds.Player, camp.Id, out _));
        Assert.Equal(Scouting.TrackHunters, world.FactionEvents.Last(e => e.Kind == FactionEventKind.RaidTrack).Reason);
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void ALostTrackIsSearchedOnLongerAndThenTheCampIsFound()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(Lost, withLodge: true);
        GameWorld world = sim.World!;
        JobTestWorld.SpawnIdle(sim, "farmer");
        EndRaid(sim, camp, RaidOutcome.Retreated);
        sim.Enqueue(new TrackRaidCommand());
        sim.Step();
        ScoutTrip trip = Assert.Single(world.Scouting.Trips);
        Assert.Equal(0, Scouting.TrackChance(sim, sim.Content.Campaign.Scouting!, trip)); // this data's track never holds at first
        Assert.Equal(Rules.TrackRetreatedPermille, Scouting.TrackChance(sim, Rules, trip)); // the real data's: a fresh track of a raid with loot

        sim.Step((int)(trip.WatchEndTick - sim.Tick) + 1);
        ScoutTrip on = Assert.Single(world.Scouting.Trips);
        Assert.Equal(ScoutPurpose.TrackLost, on.Purpose);
        Assert.Null(on.Report);
        Assert.InRange(on.WatchEndTick - trip.WatchEndTick, sim.Content.Campaign.Scouting!.TrackLostMinTicks, sim.Content.Campaign.Scouting.TrackLostMaxTicks);
        Assert.Equal(on.HomeTick - on.WatchEndTick, trip.HomeTick - trip.WatchEndTick); // the way home is the same
        FactionEvent lost = world.FactionEvents.Last(e => e.Kind == FactionEventKind.RaidTrack);
        Assert.Equal((Scouting.TrackLostTrail, on.HomeTick), (lost.Reason, lost.AtTick));

        sim.Step((int)(on.HomeTick - sim.Tick));
        Assert.True(world.Scouting.IsDefault);
        Assert.NotEqual(FogState.Unknown, world.Fog.GetState(camp.X, camp.Y));
        Assert.Equal(Scouting.TrackFound, world.FactionEvents.Last(e => e.Kind == FactionEventKind.RaidTrack).Reason);
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheTrackCoolsAndSeventyTwoHoursAfterTheRaidTheHuntersBringWordOfTheCamp()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(Sim.SimTestData.Real, withLodge: false);
        GameWorld world = sim.World!;
        LastRaidRecord last = EndRaid(sim, camp, RaidOutcome.Repelled);
        sim.Step((int)(last.EndTick + Rules.TrackHintTicks - sim.Tick) + 1);
        FactionEvent cooling = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.RaidTrack);
        Assert.Equal((Scouting.TrackCooling, last.EndTick + Rules.TrackGuaranteeTicks), (cooling.Reason, cooling.AtTick));
        Assert.Equal(FogState.Unknown, world.Fog.GetState(camp.X, camp.Y));

        sim.Step((int)(last.EndTick + Rules.TrackGuaranteeTicks - sim.Tick) - 1);
        Assert.Equal(FogState.Unknown, world.Fog.GetState(camp.X, camp.Y));
        sim.Step(2);
        Assert.NotEqual(FogState.Unknown, world.Fog.GetState(camp.X, camp.Y));
        Assert.True(world.Factions.Intel.TryGet(FactionIds.Player, camp.Id, out _));
        Assert.Equal(Scouting.CampFound, Scouting.WhyNotTrack(sim));
        sim.Step(50);
        Assert.Equal(2, world.FactionEvents.Count(e => e.Kind == FactionEventKind.RaidTrack)); // the cooling and the hunters, each once
        Assert.Equal(Scouting.TrackHunters, world.FactionEvents.Last(e => e.Kind == FactionEventKind.RaidTrack).Reason);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void ASaveInTheMiddleOfTheSearchAndAfterALostTrackGoesOnTickForTick()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(Lost, withLodge: true);
        GameWorld world = sim.World!;
        JobTestWorld.SpawnIdle(sim, "farmer");
        EndRaid(sim, camp, RaidOutcome.Repelled, fled: 2);
        sim.Enqueue(new TrackRaidCommand());
        sim.Step(100);
        ScoutTrip trip = Assert.Single(world.Scouting.Trips);
        Assert.Equal("track", Assert.Single(world.Scouting.Write(sim.Content)!).Purpose);
        Simulation copy = SiegeWorksTests.RoundTrip(sim);
        Assert.Equal(trip, Assert.Single(copy.World!.Scouting.Trips));
        Assert.Equal(sim.World!.Factions.LastRaid, copy.World.Factions.LastRaid);

        sim.Step((int)(trip.WatchEndTick - sim.Tick) + 10);
        copy.Step((int)(trip.WatchEndTick - copy.Tick) + 10);
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        Assert.Equal("track_lost", Assert.Single(world.Scouting.Write(sim.Content)!).Purpose);
        Simulation again = SiegeWorksTests.RoundTrip(sim);
        long end = world.Scouting.Trips[0].HomeTick + 5;
        while (sim.Tick < end)
        {
            int step = (int)Math.Min(500, end - sim.Tick);
            sim.Step(step);
            copy.Step(step);
            again.Step(step);
            Assert.True(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()) is null, $"Tick {sim.Tick} differs after the first load.");
            Assert.True(sim.ComputeHashes().FindFirstMismatch(again.ComputeHashes()) is null, $"Tick {sim.Tick} differs after the second load.");
        }

        Assert.NotEqual(FogState.Unknown, again.World!.Fog.GetState(camp.X, camp.Y));
        Assert.True(again.World.Scouting.IsDefault);

        // A purpose the save does not know, or «camp» written out, is refused.
        (Simulation fresh, _, SettlementRecord other) = NewGame(Sure, withLodge: true);
        JobTestWorld.SpawnIdle(fresh, "farmer");
        EndRaid(fresh, other, RaidOutcome.Retreated);
        fresh.Enqueue(new TrackRaidCommand());
        fresh.Step();
        ScoutTripDto good = Assert.Single(fresh.World!.Scouting.Write(fresh.Content)!);
        Assert.NotNull(ScoutingState.Read(fresh, [good with { Purpose = "camp" }]));
        Assert.NotNull(ScoutingState.Read(fresh, [good with { Purpose = "hunt" }]));
        Assert.Null(ScoutingState.Read(fresh, [good]));
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void TheTrackIsRefusedWithAReasonWhenNobodyCanGo()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(Sim.SimTestData.Real, withLodge: true);
        GameWorld world = sim.World!;
        foreach (EntityId resident in world.Residents.Entities.ToArray())
        {
            sim.Enqueue(new DevKillCommand(resident));
        }

        sim.Step(2);
        EndRaid(sim, camp, RaidOutcome.Retreated);
        Assert.Equal(Scouting.NoScout, Scouting.WhyNotTrack(sim));
        Assert.Equal(camp.Id, Scouting.TrackSource(sim)); // offered, disabled with its reason
        Assert.Equal("ui.track.why.no_scout", TrackText.Refusal(sim, k => k));
        sim.Enqueue(new TrackRaidCommand());
        sim.Step();
        Assert.True(world.Scouting.IsDefault);
        Assert.Contains(world.CombatEvents, e => e.Kind == Core.Combat.CombatEventKind.CommandRejected && e.Reason == Scouting.NoScout);

        JobTestWorld.SpawnIdle(sim, "farmer");
        Assert.Null(TrackText.Refusal(sim, k => k));
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step();
        Assert.Equal(Scouting.InAlarm, Scouting.WhyNotTrack(sim));
        sim.Enqueue(new SetAlarmCommand(false));
        sim.Step();

        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        Assert.Equal(Scouting.CampFound, Scouting.WhyNotTrack(sim));
        Assert.Equal(0, Scouting.TrackSource(sim));
        Assert.All(TrackText.Reasons, r => Assert.StartsWith("ui.track.why.", TrackText.WhyKey(r), StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-SAVE-04")]
    public void EasyScoutingIsChosenOnTheFirstDayAndKeptInTheSave()
    {
        (Simulation sim, _, _) = NewGame(Sim.SimTestData.Real, withLodge: false);
        GameWorld world = sim.World!;
        SubsystemHashes before = sim.ComputeHashes();
        Assert.False(world.Chief.EasyScouting);
        Assert.False(Scouting.EasyScouting(sim));

        sim.Enqueue(new ChooseScoutingCommand(true));
        sim.Step();
        Assert.True(Scouting.EasyScouting(sim));
        Simulation copy = SiegeWorksTests.RoundTrip(sim);
        Assert.True(copy.World!.Chief.EasyScouting);
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));

        sim.Enqueue(new ChooseScoutingCommand(true)); // on already
        sim.Step();
        Assert.Contains(world.ChiefEvents, e => e.Kind == Core.Heroes.ChiefEventKind.Refused && e.Name == ChooseScoutingCommand.KindName
            && e.Reason == "easy scouting is on already");
        Assert.NotNull(before.FindFirstMismatch(sim.ComputeHashes())); // the setting is part of the state
        sim.Enqueue(new ChooseScoutingCommand(false));
        sim.Step();
        Assert.False(world.Chief.EasyScouting);
        Assert.True(world.Chief.IsDefault, "off again, the chief hashes as a game that never chose");

        // After the first day the setting stays as it is.
        sim.Step((int)(sim.Calendar.TicksPerDay - (sim.Tick % sim.Calendar.TicksPerDay)) + 1);
        sim.Enqueue(new ChooseScoutingCommand(true));
        sim.Step();
        Assert.False(world.Chief.EasyScouting);
        Assert.Contains(world.ChiefEvents, e => e.Kind == Core.Heroes.ChiefEventKind.Refused && e.Name == ChooseScoutingCommand.KindName
            && e.Reason == "the scouting is chosen at the start");
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheCampsHaveClanNamesFromTheSeedAndTheSettlementsNumber()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(Sim.SimTestData.Real, withLodge: false);
        GameWorld world = sim.World!;
        SettlementRecord[] camps = [.. world.Factions.Settlements.Where(s => FactionIds.IsAi(sim.Content, s.Faction) && FactionIds.RaceOf(sim.Content, s.Faction).ClanList.Count > 0)];
        Assert.NotEmpty(camps);
        CampName[] names = [.. camps.Select(s => Assert.IsType<CampName>(CampNames.Of(sim, s.Id)))];
        Assert.Equal(names.Length, names.Select(n => n.Clan).Distinct().Count()); // no two camps of a game share a clan
        RaceDef orcs = FactionIds.RaceOf(sim.Content, camp.Faction);
        Assert.All(names, n => Assert.Contains(n.Clan, orcs.ClanList));
        Assert.All(names, n => Assert.Contains(n.Chief, orcs.ChiefList));

        // The same seed names them the same; another seed names them otherwise; the player and a race without clans have no name.
        Assert.Equal(CampNames.Of(orcs, sim.Seed, camp.Id), CampNames.Of(sim, camp.Id));
        Assert.Contains(Enumerable.Range(1, 8), s => CampNames.Of(orcs, sim.Seed + (ulong)s, camp.Id) != CampNames.Of(sim, camp.Id));
        Assert.Null(CampNames.Of(sim, Core.Buildings.Building.PlayerSettlement));
        Assert.Null(CampNames.Of(Sim.SimTestData.Real.Races.Single(r => r.Id == "human"), sim.Seed, camp.Id));
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheWatcherTellsABrokenRaidAsAVictoryAndEveryStepOfTheTrackAsALetter()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(Sim.SimTestData.Real, withLodge: false);
        GameWorld world = sim.World!;
        var watcher = new MomentWatcher();
        watcher.Collect(sim, []);
        CampName name = CampNames.Of(sim, camp.Id)!.Value;

        // A2-37: the raid broken (3 fell) and its fugitives walking home the same tick are one victory, not «враг ушёл».
        world.AddFactionEvent(sim.Tick, FactionEventKind.RaidRepelled, camp.Faction, camp.Id, string.Empty, 3, 1, CompassDirection.North, 0);
        world.AddFactionEvent(sim.Tick, FactionEventKind.RaidRetreated, camp.Faction, camp.Id, string.Empty, 77, 0, CompassDirection.North, 0);
        world.Factions.LastRaid = new LastRaidRecord(camp.Id, camp.Faction, 0, sim.Tick, RaidOutcome.Repelled, 3, 2);
        foreach (string step in new[] { Scouting.TrackSetOut, Scouting.TrackLostTrail, Scouting.TrackFound, Scouting.TrackScoutLost, Scouting.TrackCooling, Scouting.TrackHunters })
        {
            world.AddFactionEvent(sim.Tick, FactionEventKind.RaidTrack, camp.Faction, camp.Id, step, 1, -1, CompassDirection.North, sim.Tick + 900);
        }

        var moments = new List<Moment>();
        watcher.Collect(sim, moments);
        Moment victory = Assert.Single(moments, m => m.Kind is MomentKind.RaidDefeated or MomentKind.RaidRetreated);
        Assert.Equal((MomentKind.RaidDefeated, MomentText.BrokenReason, 3L, 2L), (victory.Kind, victory.Reason, victory.Numbers[0], victory.Numbers[1]));
        Assert.Equal((name.Clan, name.Chief), (victory.Clan, victory.Chief));

        Moment[] track = [.. moments.Where(MomentText.IsTrack)];
        Assert.Equal(6, track.Length);
        Assert.All(track, m => Assert.True(MomentText.For(m, "village", 100, sim.Content).HasLetter, m.Reason));
        Moment found = track.Single(m => m.Reason == MomentText.TrackPrefix + Scouting.TrackFound);
        Assert.Equal((camp.X, camp.Y, name.Clan), (found.X, found.Y, found.Clan)); // «Показать» the camp found
        Assert.False(track.Single(m => m.Reason == MomentText.TrackPrefix + Scouting.TrackSetOut).HasPlace); // the camp is not shown before it is found
    }

    private static string NoLoss(string json) => json.Replace("\"lossPermille\": 100", "\"lossPermille\": 0", StringComparison.Ordinal)
        .Replace("\"gatheringLossPermille\": 400", "\"gatheringLossPermille\": 0", StringComparison.Ordinal);

    // A game on the shared 512² map with a campfire and a storage, a finished scout lodge on request, and the first orc camp of the table (in
    // the fog).
    private static (Simulation Sim, EntityId Lodge, SettlementRecord Camp) NewGame(ContentCatalog content, bool withLodge)
    {
        Simulation sim = WithoutAutoWants(Simulation.CreateNewGame(content,
            new NewGameOptions(FactionTestWorld.RealMap.Seed, FactionTestWorld.RealSize, Difficulty.Normal), null, FactionTestWorld.RealMap));
        Build(sim, "campfire");
        EntityId storage = Build(sim, "storage");
        JobTestWorld.Fill(sim, storage, "berries", 400);
        EntityId lodge = EntityId.None;
        if (withLodge)
        {
            (int x, int y) = SiegeTestWorld.FlatArea(sim, 4, 4);
            lodge = SiegeTestWorld.Fort(sim, Rules.Building, x + 1, y + 1);
        }

        SettlementRecord camp = sim.World!.Factions.Settlements.First(s => s.Faction == CombatTestWorld.Orc);
        Assert.Equal(FogState.Unknown, sim.World.Fog.GetState(camp.X, camp.Y));
        return (sim, lodge, camp);
    }

    // A raid of camp `camp` ended now with the outcome given (as RaidTactics and BattleOutcomeRules record it).
    private static LastRaidRecord EndRaid(Simulation sim, SettlementRecord camp, RaidOutcome outcome, int fled = 0)
    {
        var last = new LastRaidRecord(camp.Id, camp.Faction, (camp.Y * sim.World!.Size) + camp.X, sim.Tick, outcome, 2, fled);
        sim.World.Factions.LastRaid = last;
        return last;
    }
}
