using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Raids;
using Core.Sim;
using Core.Tests.Content;
using Core.Tests.Factions;
using Core.Tests.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Step 3b, wave 3б.15 «Дым и вороны» (A2-39; <see cref="SearchRules.SmokeSources"/>, <see cref="ClueKind.Bearing"/>): a camp's smoke rises over the
/// fog and is seen from a finished tower or the chief within <c>rangeTiles</c> (<c>gatherRangeTiles</c> while it gathers a raid). Once a game hour
/// every place that sees the smoke of a camp still sought gives its investigation a bearing; two bearings from different places leave the area.
/// </summary>
public sealed class BearingTests
{
    private static SmokeDef Smoke => SimTestData.Real.Campaign.Scouting!.Search!.Smoke!;

    private static int AreaMax => SimTestData.Real.Campaign.Scouting!.Search!.AreaMax;

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void TheSmokesNumbersAreThePlansAndAGatheringCampIsNeverSeenNearer()
    {
        Assert.Equal((96, 128, 985), (Smoke.RangeTiles, Smoke.GatherRangeTiles, Smoke.BearingCosPermille));
        ScoutingDef scouting = SimTestData.Real.Campaign.Scouting!;
        Assert.DoesNotContain(scouting.CheckConsistency(), p => p.Path.Contains("smoke", StringComparison.Ordinal));
        ScoutingDef wrong = scouting with { Search = scouting.Search! with { Smoke = new SmokeDef(96, 95, 985) } };
        Assert.Contains(wrong.CheckConsistency(), p => p.Path == "scouting.search.smoke.gatherRangeTiles");
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void ABearingFromATowerCrossesOutWhatIsOffItsLineAndASecondFromAnotherPlaceLeavesTheArea()
    {
        Scene s = NewScene();
        GameWorld world = s.Sim.World!;
        s.Raid(1, entry: s.Entry);
        Investigation opened = Assert.Single(world.Investigations.All);
        Assert.Equal((5, Investigation.Side), (opened.AliveCount, opened.Level)); // the watchman crossed out the camp at 90°

        // From the town's center: the near places all lie within ±10°; the first bearing is kept though it crosses nothing out. The same tower
        // again adds nothing.
        SmokeDef wide = new(4096, 4096, Smoke.BearingCosPermille);
        WatchPoint center = new(s.Center.X, s.Center.Y, Chief: false);
        SearchRules.Bearings(s.Sim, world, wide, [center, center]);
        SearchRules.Bearings(s.Sim, world, wide, [center]);
        Investigation one = Assert.Single(world.Investigations.All);
        Clue bearing = Assert.Single(one.Clues, c => c.Kind == ClueKind.Bearing);
        Assert.Equal((ClueFrom.Watchman, 0UL, s.TileOf(s.Center), Smoke.BearingCosPermille), (bearing.From, bearing.Excluded, bearing.Origin, bearing.C));
        Assert.Equal((s.Source.X - s.Center.X, s.Source.Y - s.Center.Y), (bearing.A, bearing.B));
        Assert.Equal((5, Investigation.Side), (one.AliveCount, one.Level));
        Assert.True(SearchRules.Holds(world, bearing, SearchRules.KeyOf(world, s.Source), 0, 0));

        // From the side the two bearings cross at the smoke: the camp and its two nearest are left, the area is known.
        WatchPoint side = s.Watch(-s.Length, s.Length / 2, chief: false);
        SearchRules.Bearings(s.Sim, world, wide, [side]);
        Investigation crossed = Assert.Single(world.Investigations.All);
        Clue second = crossed.Clues[^1];
        Assert.Equal((ClueKind.Bearing, s.TileOf((side.X, side.Y))), (second.Kind, second.Origin));
        Assert.Equal(s.Bits("near", "far"), second.Excluded);
        Assert.Equal((AreaMax, Investigation.Area), (crossed.AliveCount, crossed.Level));
        Assert.True(crossed.IsAlive(0), "the camp's own place is never crossed out");
        FactionEvent told = world.FactionEvents.Last(e => e.Kind == FactionEventKind.ClueFound);
        Assert.Equal(("bearing", (int)Investigation.Area), (told.Reason, told.Total));
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void ABearingAloneNamesTheSideAndTheChiefBringsHisOwn()
    {
        Scene s = NewScene();
        GameWorld world = s.Sim.World!;
        s.Raid(1, entry: -1); // no watchman's side
        Assert.Equal(Investigation.Nothing, Assert.Single(world.Investigations.All).Level);

        // The chief on his way, 40 tiles off the camp to the side: his bearing crosses out the places off its line and names the side.
        WatchPoint chief = s.Watch(-40, 40, chief: true);
        SearchRules.Bearings(s.Sim, world, Smoke, [chief]);
        Investigation seen = Assert.Single(world.Investigations.All);
        Clue bearing = Assert.Single(seen.Clues);
        Assert.Equal((ClueKind.Bearing, ClueFrom.Chief), (bearing.Kind, bearing.From));
        Assert.NotEqual(0UL, bearing.Excluded & s.Bits("aside"));
        Assert.True(seen.Level >= Investigation.Side);
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void TheSmokeIsSeenWithinTheRangeAndFartherWhileTheCampGathersARaid()
    {
        Scene s = NewScene();
        GameWorld world = s.Sim.World!;
        s.Raid(1, entry: -1);
        int beyond = Smoke.RangeTiles + ((Smoke.GatherRangeTiles - Smoke.RangeTiles) / 2);
        WatchPoint far = s.Watch(-beyond, 0, chief: true);
        Assert.InRange(Distance(far, s.Source), Smoke.RangeTiles + 1, Smoke.GatherRangeTiles);

        // A quiet camp past the range: no bearing, and the hero standing there sees no smoke.
        SearchRules.Bearings(s.Sim, world, Smoke, [far]);
        Assert.Empty(Assert.Single(world.Investigations.All).Clues);
        s.Sim.Positions.Set(world.HeroEntity, Position.FromTile(far.X, far.Y));
        Assert.Contains(SearchRules.WatchPointsOf(s.Sim), w => w.Chief && w.X == far.X && w.Y == far.Y);
        Assert.DoesNotContain(SearchRules.SmokeSources(s.Sim), x => x.Settlement == s.Source.Id);

        // It gathers a raid: more fires, the smoke is seen from there and a bearing comes.
        world.Factions.PartiesList.Add(Party(s.Sim, 7, s.Source, -1, PartyState.Gathering));
        Assert.True(SearchRules.IsGathering(world, s.Source.Id));
        SmokeSource smoke = Assert.Single(SearchRules.SmokeSources(s.Sim), x => x.Settlement == s.Source.Id);
        Assert.Equal((s.Source.X, s.Source.Y, true, true), (smoke.X, smoke.Y, smoke.Gathering, smoke.Watch.Chief));
        SearchRules.Bearings(s.Sim, world, Smoke, [far]);
        Assert.Equal(ClueKind.Bearing, Assert.Single(Assert.Single(world.Investigations.All).Clues).Kind);
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void AFinishedTowerWatchesAndTheHourOfTheSearchTakesTheBearings()
    {
        Scene s = NewScene();
        GameWorld world = s.Sim.World!;
        Assert.Single(SearchRules.WatchPointsOf(s.Sim), w => w.Chief); // the chief only

        EntityId tower = Build(s.Sim, "tower");
        Building built = world.Buildings.Get(tower);
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(s.Sim.Content, built), built.Rotation);
        WatchPoint watch = Assert.Single(SearchRules.WatchPointsOf(s.Sim), w => !w.Chief);
        Assert.Equal((built.X + (width / 2), built.Y + (height / 2)), (watch.X, watch.Y));
        Assert.True(SearchRules.WatchPointsOf(s.Sim)[^1].Chief, "the chief comes last");
        Assert.All(SearchRules.SmokeSources(s.Sim), x => Assert.True(Distance(x.Watch, (x.X, x.Y)) <= Smoke.GatherRangeTiles));

        // The chief stands 60 tiles from the camp: at the next game hour the search takes his bearing (the tower stands too far, or adds its own first).
        s.Raid(1, entry: -1);
        WatchPoint near = s.Watch(-60, 0, chief: true);
        s.Sim.Positions.Set(world.HeroEntity, Position.FromTile(near.X, near.Y));
        long hour = s.Sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
        HeroTestWorldStep(s.Sim, hour + 1);
        Investigation seen = Assert.Single(world.Investigations.All);
        Assert.Contains(seen.Clues, c => c.Kind == ClueKind.Bearing && c.From == ClueFrom.Chief && c.Origin == s.TileOf((near.X, near.Y)) && c.Tick % hour == 0);
        Assert.Equal(seen.Clues.Count(c => c.Kind == ClueKind.Bearing), seen.Clues.Where(c => c.Kind == ClueKind.Bearing).Select(c => c.Origin).Distinct().Count());
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void ASaveWithBearingsContinuesTickForTickAndABearingWithoutItsTileIsRefused()
    {
        Scene s = NewScene();
        GameWorld world = s.Sim.World!;
        s.Raid(1, entry: s.Entry);
        SmokeDef wide = new(4096, 4096, Smoke.BearingCosPermille);
        SearchRules.Bearings(s.Sim, world, wide, [new WatchPoint(s.Center.X, s.Center.Y, false), s.Watch(-s.Length, s.Length / 2, chief: true)]);
        Assert.Equal(2, Assert.Single(world.Investigations.All).Clues.Count(c => c.Kind == ClueKind.Bearing));
        s.Sim.Step();

        Simulation copy = SiegeWorksTests.RoundTrip(s.Sim);
        Assert.Equal(world.Investigations.All, copy.World!.Investigations.All);
        for (int i = 0; i < 50; i++)
        {
            s.Sim.Step();
            copy.Step();
            Assert.Null(s.Sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        }

        InvestigationsDto good = world.Investigations.Write()!;
        InvestigationDto first = good.Items[0];
        int at = first.Clues.ToList().FindIndex(c => c.Kind == "bearing");
        Assert.NotNull(first.Clues[at].Origin);
        Assert.Null(first.Clues[0].Origin); // the watchman's side names no tile
        ClueDto[] noTile = [.. first.Clues];
        noTile[at] = noTile[at] with { Origin = null };
        Assert.NotNull(Investigations.Read(s.Sim, good with { Items = [first with { Clues = noTile }] }));
        ClueDto[] offMap = [.. first.Clues];
        offMap[at] = offMap[at] with { Origin = world.Size * world.Size };
        Assert.NotNull(Investigations.Read(s.Sim, good with { Items = [first with { Clues = offMap }] }));
        ClueDto[] sideWithTile = [.. first.Clues];
        sideWithTile[0] = sideWithTile[0] with { Origin = 5 };
        Assert.NotNull(Investigations.Read(s.Sim, good with { Items = [first with { Clues = sideWithTile }] }));
        Assert.Null(Investigations.Read(s.Sim, good));
        Assert.Equal(copy.World.Investigations.All.Count, world.Investigations.All.Count);
    }

    private static void HeroTestWorldStep(Simulation sim, long ticks) => sim.Step((int)ticks);

    private static long Distance(WatchPoint w, (int X, int Y) at) => RaidParty.ISqrt((((long)w.X - at.X) * (w.X - at.X)) + (((long)w.Y - at.Y) * (w.Y - at.Y)));

    private static long Distance(WatchPoint w, SettlementRecord camp) => Distance(w, (camp.X, camp.Y));

    private static PartyRecord Party(Simulation sim, int id, SettlementRecord camp, int entry, PartyState state = PartyState.Marching) =>
        new(id, camp.Faction, PartyKind.Raid, camp.Id, Building.PlayerSettlement, 60, [], state, sim.Tick, sim.Tick, sim.Tick + 1000, sim.Tick,
            entry, 0, FactionTable.Never);

    // The 512² game with a campfire and five more orc camps in the fog: two 6 tiles to either side of the raid's camp, one 12 beyond it and one
    // 12 nearer the town (on its line), one at 90° from the town's center.
    private static Scene NewScene()
    {
        Simulation sim = Simulation.CreateNewGame(WithoutAutoWants(SimTestData.Real),
            new NewGameOptions(FactionTestWorld.RealMap.Seed, FactionTestWorld.RealSize, Difficulty.Normal), null, FactionTestWorld.RealMap);
        Build(sim, "campfire");
        GameWorld world = sim.World!;
        SettlementRecord source = world.Factions.Settlements.First(r => r.Faction == CombatTestWorld.Orc);
        Territory territory = Construction.GetTerritory(sim)!.Value;
        var scene = new Scene(sim, source, (territory.CenterX, territory.CenterY));
        foreach ((string name, int along, int side) in new[] { ("left", 0, 6), ("right", 0, -6), ("far", 12, 0), ("near", -12, 0), ("aside", -scene.Length, scene.Length) })
        {
            (int x, int y) = scene.At(along, side);
            Assert.Equal(FogState.Unknown, world.Fog.GetState(x, y));
            List<SettlementRecord> settlements = world.Factions.SettlementsList;
            int id = settlements.Max(r => r.Id) + 1;
            settlements.Add(new SettlementRecord(id, source.Faction, x, y, 0, 240, 0, SettlementState.Strategic, FactionTable.Never, AssaultMode.None, FactionTable.Never));
            scene.Camps[name] = id;
        }

        Assert.Equal(FogState.Unknown, world.Fog.GetState(source.X, source.Y));
        return scene;
    }

    private sealed class Scene(Simulation sim, SettlementRecord source, (int X, int Y) center)
    {
        public Simulation Sim { get; } = sim;

        public SettlementRecord Source { get; } = source;

        public (int X, int Y) Center { get; } = center;

        public Dictionary<string, int> Camps { get; } = new(StringComparer.Ordinal);

        // The distance from the town's center to the camp.
        public int Length => (int)RaidParty.ISqrt((((long)Source.X - Center.X) * (Source.X - Center.X)) + (((long)Source.Y - Center.Y) * (Source.Y - Center.Y)));

        public int TileOf((int X, int Y) at) => (at.Y * Sim.World!.Size) + at.X;

        // The entry of the raids: 30 tiles from the town's center towards the camp.
        public int Entry => TileOf(At(30 - Length, 0));

        // The tile `along` tiles from the camp on the town's line (positive: farther from the town) and `side` across it.
        public (int X, int Y) At(int along, int side)
        {
            long dx = Source.X - Center.X;
            long dy = Source.Y - Center.Y;
            long length = Math.Max(1, Length);
            int last = Sim.World!.Size - 3;
            long x = Source.X + (((dx * along) - (dy * side)) / length);
            long y = Source.Y + (((dy * along) + (dx * side)) / length);
            return ((int)Math.Clamp(x, 2, last), (int)Math.Clamp(y, 2, last));
        }

        public WatchPoint Watch(int along, int side, bool chief)
        {
            (int x, int y) = At(along, side);
            return new WatchPoint(x, y, chief);
        }

        public ulong Bits(params string[] camps)
        {
            Investigation investigation = Sim.World!.Investigations.All[^1];
            return camps.Aggregate(0UL, (bits, camp) => bits | (1UL << investigation.Candidates.ToList().IndexOf(SearchRules.KeyOfSettlement(Camps[camp]))));
        }

        // A raid of the camp warned of now, entering at `entry` (−1: no entry, no watchman's side): its investigation opens.
        public PartyRecord Raid(int id, int entry)
        {
            PartyRecord party = Party(Sim, id, Source, entry);
            SearchRules.Open(Sim, Sim.World!, party);
            return party;
        }
    }
}
