using Core.Combat;
using Core.Content;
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
using Game.World;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.War;

/// <summary>
/// «Пойти по следу» (concept rework step 1, the owner's decision Р5, A2-02, CUT-21, A2-38, A2-37; step 3b, A2-06, A2-05): the camp a raid came
/// from is no longer explored when the raid ends; somebody goes on the raid's track (<see cref="TrackRaidCommand"/>) — a scout of the lodge, or
/// without a lodge a resident on his own, slower and with a weaker eye — and reads the raid's trail mark by mark (<see cref="TrackReading"/>):
/// a miss sends him circling, three circles in vain lose the trail and he walks home (the next one goes on from the furthest mark read), at the
/// camp an ambush wounds him or the camp is found at once; 72 game hours after the raid the hunters bring word of the camp whatever happened.
/// «Лёгкая разведка» is a setting of the new game. The camps have clan names (A2-15).
/// </summary>
public sealed class TrackRaidTests
{
    private const string RealTerrain = "\"terrain\": { \"meadow\": 1000, \"forest\": 900, \"mountain\": 750, \"stone\": 800, \"wasteland\": 950, \"ford\": 600 }";
    private const string EvenTerrain = "\"terrain\": { \"meadow\": 1000, \"forest\": 1000, \"mountain\": 1000, \"stone\": 1000, \"wasteland\": 1000, \"ford\": 1000 }";

    private static ScoutingDef Rules => Sim.SimTestData.Real.Campaign.Scouting!;

    // The data with a trail always read (as strong as it gets, any ground alike) and scouts never ambushed.
    private static ContentCatalog Sure => Sim.SimTestData.WithFiles(("balance/campaign.json", json => NoLoss(json).Replace(RealTerrain, EvenTerrain, StringComparison.Ordinal)),
            ("balance/raids.json", json => json.Replace("\"retreatBonus\": 100", "\"retreatBonus\": 1000", StringComparison.Ordinal)));

    // The data with a trail never read past its first mark (no strength at all) and scouts never ambushed.
    private static ContentCatalog Lost => Sim.SimTestData.WithFiles(("balance/campaign.json", NoLoss),
            ("balance/raids.json", json => json.Replace("\"baseStrength\": 600", "\"baseStrength\": 0", StringComparison.Ordinal)
                .Replace("\"perFighter\": 25", "\"perFighter\": 0", StringComparison.Ordinal)
                .Replace("\"retreatBonus\": 100", "\"retreatBonus\": 0", StringComparison.Ordinal)));

    // The sure trail with a camp that always ambushes the scout.
    private static ContentCatalog Ambush => Sim.SimTestData.WithFiles(("balance/campaign.json", json => json.Replace(RealTerrain, EvenTerrain, StringComparison.Ordinal)
                .Replace("\"lossPermille\": 100", "\"lossPermille\": 1000", StringComparison.Ordinal)),
            ("balance/raids.json", json => json.Replace("\"retreatBonus\": 100", "\"retreatBonus\": 1000", StringComparison.Ordinal)));

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    [Trait("Req", "FR-WAR-09")]
    public void AScoutOfTheLodgeSetsOutForTheNearEndOfTheLastRaidsTrail()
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
        Assert.True(world.Factions.Trails.IsDefault, "no trail is kept of a raid recorded by hand");

        sim.Enqueue(new TrackRaidCommand());
        sim.Step();
        ScoutTrip trip = Assert.Single(world.Scouting.Trips);
        Assert.Equal((laborer, lodge, camp.Id, ScoutPurpose.Track, true), (trip.Scout, trip.Lodge, trip.Settlement, trip.Purpose, trip.OnTrack));
        Assert.Equal(ResidentState.Travelling, world.Residents.Get(laborer).State);

        // The trail is laid from the raid's record: from its entry to the camp's center, a mark a travel cell, the scout bound for its near end.
        RaidTrail trail = Assert.Single(world.Factions.Trails.All);
        Assert.Equal((trail.Id, 0, ScoutMode.ToTrail, true), (trip.TrailId, trip.MarkIndex, trip.Mode, trip.Searching));
        Assert.Equal((TrailLeg.Retreat, camp.Id, last.EntryTile, (camp.Y * world.Size) + camp.X), (trail.Leg, trail.Source, trail.Marks[0].Tile, trail.Marks[^1].Tile));
        Assert.InRange(trail.Marks.Count, 3, sim.Content.Raids.Trail!.MaxMarks);
        Assert.Equal((FactionTable.Never, FactionTable.Never), (trip.WatchEndTick, trip.HomeTick)); // searching: no tick he is back yet
        Assert.True(trip.NextTick > sim.Tick);

        Assert.Equal(Scouting.AlreadyOut, Scouting.WhyNotTrack(sim));
        Assert.Equal(camp.Id, Scouting.TrackSource(sim)); // still offered, with the reason «already on the track»
        int hours = TrackText.HoursLeft(sim, trip);
        Assert.Equal(TrackReading.EstimateHours(sim, trip), hours);
        Assert.InRange(hours, 6, 72);
        Assert.Equal($"Bram · ui.track.mode.to_trail · {hours}", TrackText.TripLine(k => k == "ui.track.trip" ? "{0} · {1} · {2}" : k, sim, trip, "Bram"));
        FactionEvent setOut = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.RaidTrack);
        Assert.Equal((Scouting.TrackSetOut, camp.Id, 1), (setOut.Reason, setOut.Settlement, setOut.Shift));
        Assert.True(setOut.AtTick > trip.NextTick, "the letter names about when he is back");

        // At the near end the fog opens around the mark and he reads; the line counts the marks.
        sim.Step((int)(trip.NextTick - sim.Tick) + 1);
        ScoutTrip reading = Assert.Single(world.Scouting.Trips);
        Assert.Equal((ScoutMode.Reading, trail.Marks[0].Tile), (reading.Mode, reading.Tile));
        Assert.NotEqual(FogState.Unknown, world.Fog.GetState(trail.Marks[0].Tile % world.Size, trail.Marks[0].Tile / world.Size));
        Assert.Equal($"ui.track.mode.reading:1:{trail.Marks.Count}",
            TrackText.ModeLine(k => k == "ui.track.mode.reading" ? "ui.track.mode.reading:{0}:{1}" : k, sim, reading));
        Assert.Equal(last, world.Factions.LastRaid); // the raid stays the track's record

        // The map shows his token where he stands, the way he walked, and the marks of the trail explored.
        MinimapScout token = Assert.Single(Game.World.MinimapMarks.Scouts(sim));
        Assert.Equal((reading.Tile, ScoutMode.Reading), (token.Tile, token.Mode));
        Assert.Equal(reading.PathTiles, token.Path);
        var marks = new List<MinimapMark>();
        Game.World.MinimapMarks.Collect(sim, marks);
        Assert.Contains(new MinimapMark(reading.Tile, MinimapMarkKind.Scout), marks);
        IReadOnlyList<(int Tile, int Strength)> seen = Game.World.MinimapMarks.TrailMarksSeen(sim);
        Assert.Contains((trail.Marks[0].Tile, trail.Marks[0].Strength), seen); // fresh: at full strength
        Assert.DoesNotContain(seen, m => m.Tile == trail.Marks[^1].Tile); // the camp's end stays in the fog
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    [Trait("Req", "FR-WAR-09")]
    public void TheScoutReadsTheTrailMarkByMarkAndTheCampIsFoundTheMomentHeStandsAtIt()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(Sure, withLodge: true);
        GameWorld world = sim.World!;
        EntityId scout = JobTestWorld.SpawnIdle(sim, "farmer");
        EndRaid(sim, camp, RaidOutcome.Retreated);
        sim.Enqueue(new TrackRaidCommand());
        sim.Step();
        RaidTrail trail = Assert.Single(world.Factions.Trails.All);

        // Mark by mark, never circling on a sure trail; the trail remembers the furthest mark read; the camp stays unknown on the way.
        int lastIndex = 0;
        StepUntil(sim, () =>
        {
            ScoutTrip on = Assert.Single(world.Scouting.Trips);
            Assert.NotEqual(ScoutMode.Circling, on.Mode);
            Assert.True(on.MarkIndex >= lastIndex, "he never walks back along the trail");
            lastIndex = on.MarkIndex;
            Assert.Equal(on.Searching, world.Fog.GetState(camp.X, camp.Y) == FogState.Unknown);
            return !on.Searching;
        });

        ScoutTrip found = Assert.Single(world.Scouting.Trips);
        Assert.Equal((ScoutMode.FoundReturning, trail.LastMark, trail.Marks[^1].Tile), (found.Mode, found.MarkIndex, found.Tile));
        Assert.True(world.Factions.Trails.TryGet(trail.Id, out RaidTrail read));
        Assert.Equal(trail.LastMark, read.FurthestRead);
        Assert.Equal(found.Tile, found.PathTiles[^1]);
        Assert.True(found.PathTiles.Count >= 2, "the path he walked is kept for the map");

        // Found at once: the camp is explored and its letter goes now; his report waits until he is home.
        Assert.NotEqual(FogState.Unknown, world.Fog.GetState(camp.X, camp.Y));
        FactionEvent letter = world.FactionEvents.Last(e => e.Kind == FactionEventKind.RaidTrack);
        Assert.Equal((Scouting.TrackFound, found.HomeTick), (letter.Reason, letter.AtTick));
        Assert.Equal(Scouting.CampFound, Scouting.WhyNotTrack(sim));
        Assert.NotNull(found.Report);
        Assert.False(world.Factions.Intel.TryGet(FactionIds.Player, camp.Id, out _));
        Assert.Equal((sim.Tick, found.HomeTick), (found.WatchEndTick, found.NextTick));

        sim.Step((int)(found.HomeTick - sim.Tick) + 1);
        Assert.True(world.Scouting.IsDefault);
        Assert.NotEqual(ResidentState.Travelling, world.Residents.Get(scout).State);
        Assert.True(world.Factions.Intel.TryGet(FactionIds.Player, camp.Id, out IntelRecord known));
        Assert.Equal(found.Report!.SeenTick, known.SeenTick);
        Assert.Equal(1, world.FactionEvents.Count(e => e.Kind == FactionEventKind.RaidTrack && e.Reason == Scouting.TrackFound)); // told once
        Assert.Equal((Scouting.CampFound, camp.Id, 0), (Scouting.WhyNotTrack(sim), CampaignTargets.RetaliationOf(sim), Scouting.TrackSource(sim)));
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void AMissSendsHimCirclingAndThreeCirclesInVainLoseTheTrailAndTheNextOneGoesOnFromTheFurthestMarkRead()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(Lost, withLodge: true);
        GameWorld world = sim.World!;
        JobTestWorld.SpawnIdle(sim, "farmer");
        JobTestWorld.SpawnIdle(sim, "farmer");
        EndRaid(sim, camp, RaidOutcome.Retreated);
        sim.Enqueue(new TrackRaidCommand());
        sim.Step();
        ScoutTrip trip = Assert.Single(world.Scouting.Trips);
        RaidTrail trail = Assert.Single(world.Factions.Trails.All);
        Assert.Equal(0, TrailRules.StrengthAt(sim.Content.Raids.Trail!, trail, trail.Marks[1], sim.Tick, sim.Calendar.TicksPerDay));

        // At the trail, the first reading misses: circles of 8, 16, 24 tiles, one game hour each, counted as misses.
        long hour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
        StepUntil(sim, () => Assert.Single(world.Scouting.Trips).Mode == ScoutMode.Circling);
        ScoutTrip circling = Assert.Single(world.Scouting.Trips);
        Assert.Equal((0, trail.Marks[0].Tile, sim.Tick + hour), (circling.Misses, circling.Tile, circling.NextTick));
        Assert.Equal("ui.track.mode.circling", TrackText.ModeLine(k => k, sim, circling));
        sim.Step((int)(circling.NextTick - sim.Tick) + 1);
        Assert.Equal((ScoutMode.Circling, 1), (Assert.Single(world.Scouting.Trips).Mode, world.Scouting.Trips[0].Misses));
        sim.Step((int)hour);
        Assert.Equal(2, Assert.Single(world.Scouting.Trips).Misses);

        // The third circle in vain loses the trail: the letter names the side and when he is back, and he walks home with nothing.
        sim.Step((int)hour);
        ScoutTrip home = Assert.Single(world.Scouting.Trips);
        Assert.Equal((ScoutMode.Returning, false, null), (home.Mode, home.Searching, home.Report));
        FactionEvent lost = world.FactionEvents.Last(e => e.Kind == FactionEventKind.RaidTrack);
        Assert.Equal((Scouting.TrackLostTrail, home.HomeTick), (lost.Reason, lost.AtTick));
        Assert.Equal(RaidParty.DirectionFromCenter(sim, world, trail.Marks[0].Tile), lost.Direction);
        Assert.Equal(Scouting.AlreadyOut, Scouting.WhyNotTrack(sim));
        sim.Step((int)(home.HomeTick - sim.Tick) + 1);
        Assert.True(world.Scouting.IsDefault);
        Assert.Equal(FogState.Unknown, world.Fog.GetState(camp.X, camp.Y));
        Assert.Null(Scouting.WhyNotTrack(sim));
        Assert.True(trip.StartTick < sim.Tick);

        // Somebody read further on before (the trail remembers it): the next one sent walks straight there.
        Assert.True(world.Factions.Trails.TryGet(trail.Id, out RaidTrail kept));
        world.Factions.Trails.Set(kept with { FurthestRead = 2 });
        sim.Enqueue(new TrackRaidCommand());
        sim.Step();
        ScoutTrip again = Assert.Single(world.Scouting.Trips);
        Assert.Equal((trail.Id, 2, ScoutMode.ToTrail), (again.TrailId, again.MarkIndex, again.Mode));
        Assert.Single(world.Factions.Trails.All); // the same trail, not a new one
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void AnAmbushAtTheCampWoundsTheScoutWhoComesHomeAliveForTheHealer()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(Ambush, withLodge: true);
        GameWorld world = sim.World!;
        EntityId scout = JobTestWorld.SpawnIdle(sim, "farmer");
        EndRaid(sim, camp, RaidOutcome.Retreated);
        sim.Enqueue(new TrackRaidCommand());
        sim.Step();
        StepUntil(sim, () => !Assert.Single(world.Scouting.Trips).Searching);

        ScoutTrip hurt = Assert.Single(world.Scouting.Trips);
        Assert.Equal((ScoutMode.Wounded, null), (hurt.Mode, hurt.Report));
        Assert.Equal(FogState.Unknown, world.Fog.GetState(camp.X, camp.Y)); // he never saw the camp
        FactionEvent letter = world.FactionEvents.Last(e => e.Kind == FactionEventKind.RaidTrack);
        Assert.Equal((Scouting.TrackWounded, hurt.HomeTick), (letter.Reason, letter.AtTick));
        Assert.Equal("ui.track.mode.wounded", TrackText.ModeLine(k => k, sim, hurt));
        Assert.True(world.Factions.Trails.TryGet(hurt.TrailId, out RaidTrail trail));
        Assert.Equal(trail.LastMark, trail.FurthestRead); // the next one walks straight to the camp

        sim.Step((int)(hurt.HomeTick - sim.Tick) + 1);
        Assert.True(sim.Entities.IsAlive(scout), "nobody dies on the track");
        Assert.True(world.Scouting.IsDefault);
        Assert.NotEqual(ResidentState.Travelling, world.Residents.Get(scout).State);
        int most = Combatants.MaxHp(sim, scout);
        Assert.InRange(world.Combatants.Get(scout).Hp, 1, (most * Rules.Tracking.WoundHpPermille / 1000) + 1);
        Assert.Equal(0, world.FactionEvents.Count(e => e.Kind == FactionEventKind.RaidTrack && e.Reason == Scouting.TrackScoutLost));
        Assert.Null(Scouting.WhyNotTrack(sim)); // send another
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void WithoutALodgeAResidentGoesHimselfSlowerAndWithAWeakerEye()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(Sure, withLodge: false);
        GameWorld world = sim.World!;
        EntityId farmer = JobTestWorld.SpawnIdle(sim, "farmer");
        EndRaid(sim, camp, RaidOutcome.Retreated);
        Assert.False(Scouting.TrackFromLodge(sim));
        Assert.Equal("ui.track.who.alone", TrackText.Who(sim, k => k));
        sim.Enqueue(new TrackRaidCommand());
        sim.Step();
        ScoutTrip trip = Assert.Single(world.Scouting.Trips);
        Assert.Equal((farmer, EntityId.None), (trip.Scout, trip.Lodge));
        Assert.Equal(0, Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.RaidTrack).Shift); // the letter «иду сам»

        // Slower on foot and with a weaker eye than a lodge's scout, by the data.
        Assert.True(TrackReading.WalkTicks(Rules, 16, fromLodge: false) > TrackReading.WalkTicks(Rules, 16, fromLodge: true));
        Assert.True(TrackReading.HomeTicks(Rules, 16, fromLodge: false) > TrackReading.HomeTicks(Rules, 16, fromLodge: true));
        Assert.True(TrackReading.ChanceOf(Rules.Tracking, 800, fromLodge: false, 1000) < TrackReading.ChanceOf(Rules.Tracking, 800, fromLodge: true, 1000));

        StepUntil(sim, () => world.Scouting.IsDefault);
        Assert.NotEqual(FogState.Unknown, world.Fog.GetState(camp.X, camp.Y));
        Assert.NotEqual(ResidentState.Travelling, world.Residents.Get(farmer).State);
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
    public void ASaveInTheMiddleOfTheSearchGoesOnTickForTickAndTheSameSeedReadsTheSame()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(Sim.SimTestData.Real, withLodge: false);
        GameWorld world = sim.World!;
        JobTestWorld.SpawnIdle(sim, "farmer");
        EndRaid(sim, camp, RaidOutcome.Repelled, fled: 2);
        sim.Enqueue(new TrackRaidCommand());
        sim.Step();
        StepUntil(sim, () => Assert.Single(world.Scouting.Trips).Mode != ScoutMode.ToTrail);
        sim.Step(5);
        ScoutTrip trip = Assert.Single(world.Scouting.Trips);
        ScoutTripDto dto = Assert.Single(world.Scouting.Write(sim.Content)!);
        Assert.Equal("track", dto.Purpose);
        Assert.NotNull(dto.Track);
        Assert.NotNull(world.Factions.Trails.Write());
        Simulation copy = SiegeWorksTests.RoundTrip(sim);
        Assert.Equal(trip, Assert.Single(copy.World!.Scouting.Trips));
        Assert.Equal(world.Factions.Trails.All, copy.World.Factions.Trails.All);
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));

        Simulation? again = null;
        while (!world.Scouting.IsDefault)
        {
            sim.Step(250);
            copy.Step(250);
            again?.Step(250);
            Assert.True(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()) is null, $"Tick {sim.Tick} differs after the first load.");
            if (again is null && world.Scouting.Trips.Count == 1 && !world.Scouting.Trips[0].Searching)
            {
                again = SiegeWorksTests.RoundTrip(sim); // once more on the way home
            }

            Assert.True(again is null || sim.ComputeHashes().FindFirstMismatch(again.ComputeHashes()) is null, $"Tick {sim.Tick} differs after the second load.");
            Assert.True(sim.Tick < 200_000, "the trip ends");
        }

        Assert.True(copy.World.Scouting.IsDefault);

        // A track without its block, a camp's look with one, or a mode the save does not know, is refused.
        Assert.NotNull(ScoutingState.Read(sim, [dto with { Track = null }]));
        Assert.NotNull(ScoutingState.Read(sim, [dto with { Purpose = "camp" }]));
        Assert.NotNull(ScoutingState.Read(sim, [dto with { Track = dto.Track! with { Mode = "hunt" } }]));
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
        Assert.True(world.Factions.Trails.IsDefault, "a refused track lays nothing");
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

        // Without trail data there is no track to follow.
        ContentCatalog noTrail = Sim.SimTestData.WithFile("balance/raids.json",
            json => System.Text.RegularExpressions.Regex.Replace(json, ",\\s*\"trail\": \\{[^}]*\\}", string.Empty));
        Assert.Null(noTrail.Raids.Trail);
        (Simulation plain, _, SettlementRecord other) = NewGame(noTrail, withLodge: false);
        JobTestWorld.SpawnIdle(plain, "farmer");
        EndRaid(plain, other, RaidOutcome.Retreated);
        Assert.Equal(Scouting.NoScouting, Scouting.WhyNotTrack(plain));
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-SAVE-04")]
    public void EasyScoutingIsChosenOnTheFirstDayAndKeptInTheSave()
    {
        (Simulation sim, _, _) = NewGame(Sim.SimTestData.Real, withLodge: false);
        GameWorld world = sim.World!;
        Core.Determinism.SubsystemHashes before = sim.ComputeHashes();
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
        string[] steps = [Scouting.TrackSetOut, Scouting.TrackLostTrail, Scouting.TrackFound, Scouting.TrackWounded, Scouting.TrackScoutLost,
            Scouting.TrackCooling, Scouting.TrackHunters];
        foreach (string step in steps)
        {
            world.AddFactionEvent(sim.Tick, FactionEventKind.RaidTrack, camp.Faction, camp.Id, step, 1, -1, CompassDirection.North, sim.Tick + 900);
        }

        var moments = new List<Moment>();
        watcher.Collect(sim, moments);
        Moment victory = Assert.Single(moments, m => m.Kind is MomentKind.RaidDefeated or MomentKind.RaidRetreated);
        Assert.Equal((MomentKind.RaidDefeated, MomentText.BrokenReason, 3L, 2L), (victory.Kind, victory.Reason, victory.Numbers[0], victory.Numbers[1]));
        Assert.Equal((name.Clan, name.Chief), (victory.Clan, victory.Chief));

        Moment[] track = [.. moments.Where(MomentText.IsTrack)];
        Assert.Equal(steps.Length, track.Length);
        Assert.All(track, m => Assert.True(MomentText.For(m, "village", 100, sim.Content).HasLetter, m.Reason));
        Moment found = track.Single(m => m.Reason == MomentText.TrackPrefix + Scouting.TrackFound);
        Assert.Equal((camp.X, camp.Y, name.Clan), (found.X, found.Y, found.Clan)); // «Показать» the camp found
        Assert.Equal([(long)camp.Id, 0L], found.Numbers); // step 3b wave 3б.17: the scene's map and the letter's «Собрать войско» name the camp
        Assert.True(MomentText.IsCampFound(found));

        // Step 4 wave 4.1 (P-324): the letter says «лагерь» of a camp and «стоянку» of a stand (the second number).
        Assert.Equal("letter.track.found", MomentText.For(found, "village", 100, sim.Content).LetterBody!.Key);
        Assert.Equal("letter.track.found_stand", MomentText.For(found with { Numbers = [camp.Id, 1] }, "village", 100, sim.Content).LetterBody!.Key);
        Assert.False(MomentText.IsCampFound(track.Single(m => m.Reason == MomentText.TrackPrefix + Scouting.TrackLostTrail)));
        Assert.False(track.Single(m => m.Reason == MomentText.TrackPrefix + Scouting.TrackSetOut).HasPlace); // the camp is not shown before it is found

        // A lost trail and a wounded scout offer to send another (he goes on from where the trail broke off).
        Assert.True(MomentText.OffersTrack(track.Single(m => m.Reason == MomentText.TrackPrefix + Scouting.TrackLostTrail)));
        Assert.True(MomentText.OffersTrack(track.Single(m => m.Reason == MomentText.TrackPrefix + Scouting.TrackWounded)));
        Assert.False(MomentText.OffersTrack(found));
    }

    private static string NoLoss(string json) => json.Replace("\"lossPermille\": 100", "\"lossPermille\": 0", StringComparison.Ordinal)
        .Replace("\"gatheringLossPermille\": 400", "\"gatheringLossPermille\": 0", StringComparison.Ordinal)
        .Replace("\"trackLaborerLossPermille\": 250", "\"trackLaborerLossPermille\": 0", StringComparison.Ordinal);

    // Steps until `done` holds (checked after every game hour's tick, at most two weeks).
    private static void StepUntil(Simulation sim, Func<bool> done)
    {
        long end = sim.Tick + (sim.Calendar.TicksPerDay * 14);
        while (!done())
        {
            Assert.True(sim.Tick < end, $"still waiting at tick {sim.Tick}");
            sim.Step();
        }
    }

    // A game on the shared 512² map with a campfire and a storage, a finished scout lodge on request, and the first orc camp of the table (in
    // the fog).
    private static (Simulation Sim, EntityId Lodge, SettlementRecord Camp) NewGame(ContentCatalog content, bool withLodge)
    {
        Simulation sim = Simulation.CreateNewGame(WithoutAutoWants(content),
            new NewGameOptions(FactionTestWorld.RealMap.Seed, FactionTestWorld.RealSize, Difficulty.Normal), null, FactionTestWorld.RealMap);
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

    // A raid of camp `camp` ended now with the outcome given (as RaidTactics and BattleOutcomeRules record it), entered at the town's center.
    private static LastRaidRecord EndRaid(Simulation sim, SettlementRecord camp, RaidOutcome outcome, int fled = 0)
    {
        Core.Buildings.Territory territory = Core.Buildings.Construction.GetTerritory(sim)!.Value;
        var last = new LastRaidRecord(camp.Id, camp.Faction, (territory.CenterY * sim.World!.Size) + territory.CenterX, sim.Tick, outcome, 2, fled);
        sim.World.Factions.LastRaid = last;
        return last;
    }
}
