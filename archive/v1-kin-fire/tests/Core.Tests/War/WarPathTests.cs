using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The camps' war paths (concept rework step 3b, WLD-11, <see cref="WarPathRules"/>, <see cref="WarPaths"/>): a camp's first raid plans its way and
/// the camp keeps it, every later raid enters where it crosses into the land, so two raids of one camp come in at one place and a way bent around
/// water enters from the side; the march takes the way's length; raids and survivors wear it, and a path no raid walked for its days fades; a worn
/// path helps the scout; without the data the raids come along the straight line, as before.
/// </summary>
public sealed class WarPathTests
{
    private static WarPathDef Rules => SimTestData.Real.Raids.WarPaths!;

    private static readonly Lazy<ContentCatalog> _straight = new(() => SimTestData.WithFiles(("balance/raids.json", json =>
    {
        string cut = json.Replace("\"warPaths\": { \"wearPerRaid\": 30, \"wearPerSurvivor\": 10, \"fadeDays\": 20, \"wornAt\": 60 },", string.Empty, StringComparison.Ordinal);
        Assert.NotEqual(json, cut);
        return cut;
    })));

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-WAR-16")]
    public void OnTheLargeMapTwoRaidsOfOneCampEnterAtOnePlaceAndAWayBentAroundTheWaterEntersFromTheSide()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(1001, 2048, Difficulty.Normal));
        Buildings.BuildingTestWorld.Build(sim, "campfire");
        GameWorld world = sim.World!;
        int size = world.Size;
        Territory territory = Construction.GetTerritory(sim)!.Value;
        long reach = territory.Radius + (long)sim.Content.Raids.EntryMarginTiles;

        // Seed 1001: the way of some camp bends (around the lakes between) and crosses into the land on another side than the line to the camp.
        SettlementRecord camp = world.Factions.Settlements.First(s =>
            WarPathRules.PathOf(sim, world, s, territory, reach) is { } way && WarPathRules.TryCrossing(way.Nodes, size, territory, reach, out int crossing, out _)
            && RaidParty.DirectionFromCenter(sim, world, crossing) != RaidParty.DirectionOf(s.X - territory.CenterX, s.Y - territory.CenterY));
        Assert.True(world.Factions.WarPaths.IsDefault); // looking plans nothing to keep

        Assert.True(RaidParty.TryLaunch(sim, world, camp.Faction, PartyKind.Raid, 60, camp.Id, out PartyRecord? first, out _));
        Assert.True(world.Factions.WarPaths.TryGet(camp.Id, out WarPath kept));
        Assert.Equal((Rules.WearPerRaid, sim.Tick), (kept.Wear, kept.LastUsedTick));
        Assert.NotEqual(RaidParty.DirectionOf(camp.X - territory.CenterX, camp.Y - territory.CenterY), RaidParty.DirectionFromCenter(sim, world, first!.EntryTile));
        Assert.NotEqual(RaidParty.FindEntryTile(sim, world, camp.X, camp.Y), first.EntryTile);

        // The march takes the way's length (longer than the straight line), the warning time at least.
        long march = WarPathRules.MarchTicks(sim, world, camp.Id, first.EntryTile);
        Assert.True(march >= RaidParty.TravelTicks(sim, world, camp.Id, first.EntryTile));
        Assert.Equal(Math.Max(first.DepartTick + march, first.DepartTick + sim.Content.Raids.WarningTicks), first.ArriveTick);

        // The fighters appear beyond the land and the margin, out of sight of the wall, along the way they came.
        Assert.True(first.ApproachTile >= 0);
        Assert.True(Squared(first.ApproachTile, territory, size) > reach * reach);
        Assert.Contains(first.ApproachTile, Enumerable.Range(1, sim.Content.Raids.ApproachTiles).Select(back =>
            Core.Travel.TravelRoute.TileAt(WarPathRules.OutwardOf(sim, world, camp.Id, first.EntryTile)!, size, back * 10L,
                Core.Travel.TravelRoute.Length(WarPathRules.OutwardOf(sim, world, camp.Id, first.EntryTile)!, size))));

        // The second raid of the camp walks the kept path into the same place.
        Assert.True(RaidParty.TryLaunch(sim, world, camp.Faction, PartyKind.Raid, 60, camp.Id, out PartyRecord? second, out _));
        Assert.Equal((first.EntryTile, first.ApproachTile), (second!.EntryTile, second.ApproachTile));
        Assert.True(world.Factions.WarPaths.TryGet(camp.Id, out WarPath again));
        Assert.Equal(kept.Nodes, again.Nodes);
        Assert.Equal(2 * Rules.WearPerRaid, again.Wear);
        Assert.Single(world.Factions.WarPaths.All);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void RaidsAndSurvivorsWearThePathAndAPathNoRaidWalkedFades()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        GameWorld world = sim.World!;
        EndGrace(sim);
        PartyRecord party = ForceRaid(sim, 90);
        Assert.True(world.Factions.WarPaths.TryGet(party.Source, out WarPath kept));
        Assert.Equal((Rules.WearPerRaid, party.DecisionTick), (kept.Wear, kept.LastUsedTick));
        Assert.False(WarPathRules.IsWorn(Rules, kept));

        StepUntil(sim, PartyState.Engaged);
        Assert.True(RaidRules.BeginRetreat(sim, party.Id));
        StepUntil(sim, null);
        PartyRecord home = Party(sim);
        Assert.Equal(PartyState.Returning, home.State);
        int survivors = RaidParty.CountOf(home.Composition);
        Assert.True(survivors > 0);
        Assert.Equal(sim.Tick + WarPathRules.MarchTicks(sim, world, home.Source, home.EntryTile), home.ReturnTick);
        Factions.FactionTestWorld.StepTo(sim, home.ReturnTick);
        Assert.Empty(world.Factions.Parties);
        Assert.True(world.Factions.WarPaths.TryGet(party.Source, out WarPath worn));
        Assert.Equal(Rules.WearPerRaid + (survivors * Rules.WearPerSurvivor), worn.Wear);
        Assert.Equal(home.ReturnTick, worn.LastUsedTick);
        Assert.True(WarPathRules.IsWorn(Rules, worn));

        // A day short of its fade it stays; at its fade the hourly check forgets it.
        long fade = (long)Rules.FadeDays * sim.Calendar.TicksPerDay;
        world.Factions.WarPaths.Set(worn with { LastUsedTick = sim.Tick - fade + 1 });
        WarPathRules.FadeHour(sim, world);
        Assert.Single(world.Factions.WarPaths.All);
        world.Factions.WarPaths.Set(worn with { LastUsedTick = sim.Tick - fade });
        sim.Step(sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        Assert.True(world.Factions.WarPaths.IsDefault);

        // The next raid of the camp plans a new path.
        PartyRecord next = ForceRaid(sim, 60);
        Assert.True(world.Factions.WarPaths.TryGet(next.Source, out WarPath fresh));
        Assert.Equal(Rules.WearPerRaid, fresh.Wear);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-WAR-16")]
    public void AKeptPathLeadsTheRaidInFromItsOwnSide()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        GameWorld world = sim.World!;
        int size = world.Size;
        EndGrace(sim);
        SettlementRecord camp = world.Factions.Settlements[0];
        Territory territory = Construction.GetTerritory(sim)!.Value;
        CompassDirection straight = RaidParty.DirectionOf(camp.X - territory.CenterX, camp.Y - territory.CenterY);

        // The camp lies in a corner; its path comes round from the west side (on 64² every tile lies within the reach: it enters at its start).
        (int wx, int wy) = CombatTestWorld.PassableNear(sim, 2, territory.CenterY);
        (int mx, int my) = CombatTestWorld.PassableNear(sim, territory.CenterX - 10, territory.CenterY);
        world.Factions.WarPaths.Set(new WarPath(camp.Id, [(wy * size) + wx, (my * size) + mx], 50, sim.Tick));
        PartyRecord party = ForceRaid(sim, 60);
        Assert.Equal(CompassDirection.West, RaidParty.DirectionFromCenter(sim, world, party.EntryTile));
        Assert.NotEqual(CompassDirection.West, straight);
        Assert.True(world.Factions.WarPaths.TryGet(camp.Id, out WarPath kept));
        Assert.Equal((50 + Rules.WearPerRaid, 2), (kept.Wear, kept.Nodes.Count));

        // Its trail runs along the way: from the entry by the path's start to the camp.
        RaidTrail trail = Assert.Single(world.Factions.Trails.All);
        Assert.Equal((party.EntryTile, (camp.Y * size) + camp.X), (trail.Marks[0].Tile, trail.Marks[^1].Tile));
        Assert.Contains(trail.Marks, m => m.Tile == (wy * size) + wx || m.Tile == party.EntryTile);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void WithoutTheDataTheRaidComesAlongTheStraightLineAndKeepsNoPath()
    {
        Assert.Null(_straight.Value.Raids.WarPaths);
        (Simulation sim, _) = NewTown(villagers: 3, content: _straight.Value);
        GameWorld world = sim.World!;
        EndGrace(sim);
        SettlementRecord camp = world.Factions.Settlements[0];
        int entry = RaidParty.FindEntryTile(sim, world, camp.X, camp.Y);
        PartyRecord party = ForceRaid(sim, 60);
        Assert.Equal(entry, party.EntryTile);
        Assert.True(world.Factions.WarPaths.IsDefault);
        Assert.Equal(RaidParty.TravelTicks(sim, world, camp.Id, entry), WarPathRules.MarchTicks(sim, world, camp.Id, entry));
        Assert.Null(WarPathRules.PathOf(sim, world, camp, Construction.GetTerritory(sim)!.Value, 72));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheWayCrossesIntoTheLandWhereItFirstComesWithinReach()
    {
        const int Size = 100;
        var territory = new Territory(50, 50, 10);
        int[] nodes = [Tile(90, 50), Tile(80, 50), Tile(60, 50), Tile(50, 50)];
        Assert.True(WarPathRules.TryCrossing(nodes, Size, territory, 20, out int crossing, out int inside));
        Assert.Equal((Tile(70, 50), 2), (crossing, inside));
        Assert.Equal([Tile(71, 50), Tile(70, 50), Tile(80, 50), Tile(90, 50), Tile(95, 50)],
            WarPathRules.Outward(nodes, inside, crossing, Tile(71, 50), Tile(95, 50)));
        Assert.Equal([Tile(70, 50), Tile(80, 50), Tile(90, 50)], WarPathRules.Outward(nodes, inside, crossing, crossing, Tile(90, 50))); // once each

        // The way begins within reach: it crosses at its start; it never comes near: no crossing.
        Assert.True(WarPathRules.TryCrossing([Tile(55, 50), Tile(50, 50)], Size, territory, 20, out crossing, out inside));
        Assert.Equal((Tile(55, 50), 0), (crossing, inside));
        Assert.False(WarPathRules.TryCrossing([Tile(90, 90), Tile(95, 95)], Size, territory, 20, out crossing, out inside));
        Assert.Equal((-1, -1), (crossing, inside));

        // A diagonal entering segment: the first tile on it within reach.
        Assert.True(WarPathRules.TryCrossing([Tile(80, 80), Tile(50, 50)], Size, territory, 20, out crossing, out _));
        Assert.Equal(Tile(64, 64), crossing);

        static int Tile(int x, int y) => (y * Size) + x;
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void AWornPathHelpsTheScoutOnItsMarks()
    {
        TrackingDef tracking = SimTestData.Real.Campaign.Scouting!.Tracking;
        int plain = TrackReading.ChanceOf(tracking, 500, fromLodge: true, 1000);
        Assert.Equal(plain * (1000 + tracking.WarPathBonusPermille) / 1000, TrackReading.ChanceOf(tracking, 500, fromLodge: true, 1000, onWornPath: true));
        Assert.Equal(1000, TrackReading.ChanceOf(tracking, 950, fromLodge: true, 1000, onWornPath: true));

        (Simulation sim, _) = NewTown(villagers: 3);
        GameWorld world = sim.World!;
        EndGrace(sim);
        PartyRecord party = ForceRaid(sim, 60);
        Assert.True(world.Factions.WarPaths.TryGet(party.Source, out WarPath path));
        int node = path.Nodes[^1];
        Assert.False(WarPathRules.IsOnWornPath(sim, world, party.Source, node)); // one raid: not worn yet
        world.Factions.WarPaths.Set(path with { Wear = Rules.WornAt });
        Assert.True(WarPathRules.IsOnWornPath(sim, world, party.Source, node));
        Assert.False(WarPathRules.IsOnWornPath(sim, world, party.Source + 1, node)); // another camp's trail
        int far = Enumerable.Range(0, world.Size * world.Size).First(t =>
            path.Nodes.All(n => Math.Max(Math.Abs((n % world.Size) - (t % world.Size)), Math.Abs((n / world.Size) - (t / world.Size))) > sim.Content.Travel.CellTiles));
        Assert.False(WarPathRules.IsOnWornPath(sim, world, party.Source, far));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-SAVE-04")]
    public void ThePathsAreKeptInTheSaveAndABrokenBlockIsRefused()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        GameWorld world = sim.World!;
        EndGrace(sim);
        SubsystemHashes before = sim.ComputeHashes();
        ForceRaid(sim, 60);
        Assert.False(world.Factions.WarPaths.IsDefault);
        Assert.NotNull(before.FindFirstMismatch(sim.ComputeHashes()));

        Simulation copy = SiegeWorksTests.RoundTrip(sim);
        Assert.Equal(world.Factions.WarPaths.All, copy.World!.Factions.WarPaths.All);
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));

        IReadOnlyList<WarPathDto> good = world.Factions.WarPaths.Write()!;
        WarPathDto path = good[0];
        Assert.Null(WarPaths.Read(sim, good));
        Assert.Null(WarPaths.Read(sim, null));
        Assert.True(world.Factions.WarPaths.IsDefault);
        Assert.Null(WarPaths.Read(sim, good));
        Assert.NotNull(WarPaths.Read(sim, [path, path])); // twice
        Assert.NotNull(WarPaths.Read(sim, [path with { Source = 99 }])); // no such camp
        Assert.NotNull(WarPaths.Read(sim, [path with { Nodes = [] }]));
        Assert.NotNull(WarPaths.Read(sim, [path with { Nodes = [world.Size * world.Size] }]));
        Assert.NotNull(WarPaths.Read(sim, [path with { Wear = -1 }]));
        Assert.NotNull(WarPaths.Read(sim, [path with { LastUsedTick = sim.Tick + 1 }]));
        Assert.True(world.Factions.WarPaths.IsDefault); // a refused block leaves none
    }

    // The raid of the open 128² town saved on the map (its approach tile set, its way back begun in the town) goes on tick for tick after loading.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void ASaveInTheMiddleOfARaidThatCameByLandContinuesTickForTick()
    {
        (Simulation sim, _) = NewOpenTown(villagers: 2);
        GameWorld world = sim.World!;
        PartyRecord party = ForceRaid(sim, 90);
        Assert.True(party.ApproachTile >= 0);
        StepUntil(sim, PartyState.Engaged);
        Territory territory = Construction.GetTerritory(sim)!.Value;
        CombatTestWorld.StepUntil(sim, () => Members(sim, party).All(m =>
            territory.Contains(sim.Positions.Get(m).TileX, sim.Positions.Get(m).TileY)), 3000); // they walked into the town
        sim.Step(60);
        Assert.True(RaidRules.BeginRetreat(sim, party.Id));
        sim.Step(Rules.WornAt); // a few town steps of the way back
        Assert.NotEmpty(world.Factions.Trails.All[^1].TownTileList);

        Simulation copy = SiegeWorksTests.RoundTrip(sim);
        Assert.Equal(party.ApproachTile, copy.World!.Factions.Parties[0].ApproachTile);
        for (int i = 0; i < 400; i++)
        {
            sim.Step();
            copy.Step();
            Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        }

        Assert.Equal(world.Factions.Trails.All, copy.World.Factions.Trails.All);
    }

    private static long Squared(int tile, Territory territory, int size)
    {
        long dx = (tile % size) - territory.CenterX;
        long dy = (tile / size) - territory.CenterY;
        return (dx * dx) + (dy * dy);
    }
}
