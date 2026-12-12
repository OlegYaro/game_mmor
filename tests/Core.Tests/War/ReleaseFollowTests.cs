using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Raids;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using Game.Cinema;
using static Core.Tests.War.CaptiveTalkWorld;

namespace Core.Tests.War;

/// <summary>
/// «Отпустить и проследить» (concept rework step 3b, wave 3б.6, A2-21; <see cref="CaptiveFollow"/>): the captive set free walks home and lays a trail
/// of its own (900 strong, read with a bonus), the scout follows it to the camp and the relation grows as for «Отпустить»; a captive that notices the
/// tail leads him to an empty place, the letter says he was fooled, and the relation does not grow; the way home of a captive is never a raid's trail;
/// refusals as for the track.
/// </summary>
public sealed class ReleaseFollowTests
{
    private static readonly Lazy<ContentCatalog> _unseen = new(() => Sure(0));
    private static readonly Lazy<ContentCatalog> _noticed = new(() => Sure(1000));

    private static CaptivesBalanceDef Rules => SimTestData.Real.Captives;

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    [Trait("Req", "FR-WAR-09")]
    public void TheCaptiveSetFreeLaysItsWayHomeAndTheScoutFollowsItToTheCamp()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(_unseen.Value, withLodge: true);
        GameWorld world = sim.World!;
        JobTestWorld.SpawnIdle(sim, "farmer");
        CaptiveRecord captive = Hold(sim, camp);
        Assert.Null(CaptiveFollow.WhyNot(sim, captive.Id));
        Assert.False(CaptiveFollow.Notices(sim, captive));
        int orcs = RelationRules.Get(sim, FactionIds.Player, camp.Faction);

        sim.Enqueue(new CaptiveOrderCommand(captive.Id, CaptiveOrder.ReleaseFollow));
        sim.Step();

        // Set free as by «Отпустить»: +8 with its people.
        Assert.Empty(world.Factions.Captives);
        Assert.Equal(orcs + 8, RelationRules.Get(sim, FactionIds.Player, camp.Faction));
        FactionEvent freed = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.CaptiveReleased);
        Assert.Equal((camp.Id, 8), (freed.Settlement, freed.Shift));

        // Its way home: from the town's center to the camp, every mark of the data's strength, no raid's.
        RaidTrail trail = Assert.Single(world.Factions.Trails.All);
        (int cx, int cy) = SearchRules.CenterOf(sim, world);
        Assert.Equal((TrailLeg.Released, camp.Id, 0), (trail.Leg, trail.Source, trail.Party));
        Assert.Equal(((cy * world.Size) + cx, (camp.Y * world.Size) + camp.X), (trail.Marks[0].Tile, trail.Marks[^1].Tile));
        Assert.All(trail.Marks, m => Assert.Equal(Rules.ReleasedStrength, m.Strength));
        world.Factions.LastRaid = new LastRaidRecord(camp.Id, camp.Faction, trail.Marks[0].Tile, sim.Tick, RaidOutcome.Retreated, 2, 0);
        Assert.Null(TrailRules.OfLastRaid(world));
        world.Factions.LastRaid = null;

        // The scout goes after it; nobody else can follow that camp now.
        ScoutTrip trip = Assert.Single(world.Scouting.Trips);
        Assert.Equal((trail.Id, true, camp.Id), (trip.TrailId, trip.OnTrack, trip.Settlement));
        Assert.Equal(Scouting.TrackFollow, Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.RaidTrack).Reason);
        Assert.Equal(Scouting.AlreadyOut, Scouting.WhyNotFollow(sim, camp.Id));

        // A save on the way goes on alike.
        Simulation copy = SiegeWorksTests.RoundTrip(sim);
        for (int i = 0; i < 300; i++)
        {
            sim.Step();
            copy.Step();
        }

        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));

        // He reads the way mark by mark — the map shows the marks he saw — and stands at the camp: found.
        StepUntil(sim, () => Assert.Single(world.Scouting.Trips).Mode == ScoutMode.Reading);
        Assert.Contains(Game.World.MinimapMarks.TrailMarksSeen(sim), m => m.Tile == trail.Marks[0].Tile);
        StepUntil(sim, () => !Assert.Single(world.Scouting.Trips).Searching);
        Assert.Equal(ScoutMode.FoundReturning, Assert.Single(world.Scouting.Trips).Mode);
        Assert.NotEqual(FogState.Unknown, world.Fog.GetState(camp.X, camp.Y));
        Assert.Equal(Scouting.TrackFound, world.FactionEvents.Last(e => e.Kind == FactionEventKind.RaidTrack).Reason);
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void TheMarksOfAWayHomeAreReadWithTheFollowersBonus()
    {
        Assert.Equal(300, Rules.FollowBonusPermille);
        Assert.Equal(650, TrackReading.FollowChance(Rules, 500));
        Assert.Equal(1000, TrackReading.FollowChance(Rules, 900));
        Assert.Equal(0, TrackReading.FollowChance(Rules, 0));
        Assert.Equal(0, TrackReading.FollowChance(Rules, -40));
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    [Trait("Req", "FR-FAC-02")]
    public void ACaptiveThatNoticesTheTailLeadsTheScoutToAnEmptyPlaceAndOwesNothing()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(_noticed.Value, withLodge: true);
        GameWorld world = sim.World!;
        JobTestWorld.SpawnIdle(sim, "farmer");
        CaptiveRecord captive = Hold(sim, camp);
        Assert.True(CaptiveFollow.Notices(sim, captive));
        int orcs = RelationRules.Get(sim, FactionIds.Player, camp.Faction);
        (int cx, int cy) = SearchRules.CenterOf(sim, world);
        int astray = CaptiveFollow.AstrayTile(sim, world, captive, camp, cx, cy);
        Assert.NotEqual((camp.Y * world.Size) + camp.X, astray);
        var watcher = new MomentWatcher();
        watcher.Collect(sim, []);

        sim.Enqueue(new CaptiveOrderCommand(captive.Id, CaptiveOrder.ReleaseFollow));
        sim.Step();

        // Free, but no goodwill: the relation stays.
        Assert.Empty(world.Factions.Captives);
        Assert.Equal(orcs, RelationRules.Get(sim, FactionIds.Player, camp.Faction));
        Assert.DoesNotContain(RelationRules.Breakdown(sim, FactionIds.Player, camp.Faction), p => p.Reason == Rules.ReleasedReason);
        Assert.Equal(0, Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.CaptiveReleased).Shift);
        RaidTrail trail = Assert.Single(world.Factions.Trails.All);
        Assert.Equal(astray, trail.Marks[^1].Tile);

        // He follows to the empty place, looks round it and walks home fooled; the camp stays in the fog.
        StepUntil(sim, () => !Assert.Single(world.Scouting.Trips).Searching);
        Assert.Equal(ScoutMode.Returning, Assert.Single(world.Scouting.Trips).Mode);
        FactionEvent fooled = world.FactionEvents.Last(e => e.Kind == FactionEventKind.RaidTrack);
        Assert.Equal((Scouting.TrackDeceived, camp.Id), (fooled.Reason, fooled.Settlement));
        Assert.NotEqual(FogState.Unknown, world.Fog.GetState(astray % world.Size, astray / world.Size));
        Assert.Equal(FogState.Unknown, world.Fog.GetState(camp.X, camp.Y));

        // The letter says so and offers to go on the track again.
        var moments = new List<Moment>();
        watcher.Collect(sim, moments);
        Moment letter = Assert.Single(moments, m => m.Reason == MomentText.TrackPrefix + Scouting.TrackDeceived);
        Assert.True(MomentText.For(letter, "village", 100, sim.Content).HasLetter);
        Assert.True(MomentText.OffersTrack(letter));
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void FollowingIsRefusedWithTheReasonsOfTheTrack()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(_unseen.Value, withLodge: true);
        GameWorld world = sim.World!;
        JobTestWorld.SpawnIdle(sim, "farmer");
        CaptiveRecord captive = Hold(sim, camp);
        Assert.Equal(CaptiveRules.NoCaptive, CaptiveFollow.WhyNot(sim, 999));

        // A captive of no camp: nowhere to follow it.
        world.Factions.CaptivesList.Add(captive with { Id = world.Factions.NextCaptiveId++, Source = 0 });
        Assert.Equal(Scouting.CampGone, CaptiveFollow.WhyNot(sim, world.Factions.Captives[^1].Id));

        // Its camp on the map already: refused with the event, the captive stays.
        Scouting.ExploreCamp(sim, world, camp);
        Assert.Equal(Scouting.CampFound, CaptiveRules.WhyNot(sim, captive.Id, CaptiveOrder.ReleaseFollow));
        sim.Enqueue(new CaptiveOrderCommand(captive.Id, CaptiveOrder.ReleaseFollow));
        sim.Step();
        CombatEvent refused = world.CombatEvents.Last(e => e.Kind == CombatEventKind.CommandRejected);
        Assert.Equal((CaptiveOrderCommand.KindName, Scouting.CampFound), (refused.Name, refused.Reason));
        Assert.Equal(2, world.Factions.Captives.Count);
        Assert.True(world.Factions.Trails.IsDefault);
        Assert.True(world.Scouting.IsDefault);
    }
}
