using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Sim;
using Game.World;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.World;

/// <summary>
/// Step 3b wave 3б.3 (A2-12, VIS-25, WLD-11): what the view shows of the raids on the ground — the trail the retreating raiders left in the
/// town, the dust of a raid coming, the column over the fog, the worn war paths on the map. The rules are Godot-free, so they are tested here.
/// </summary>
public sealed class RaidTrailRulesTests
{
    private const int Size = 64;
    private const long TicksPerHour = 100;
    private const long Laid = 1000;

    private static int Tile(int x, int y) => (y * Size) + x;

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void TheTownTrailRunsFromDeepInTheTownToTheWayOutAndSaysWhichSideItLeadsTo()
    {
        // A town at (20, 20); the raiders left by (40, 20), due east. The tiles come in the order Core wrote them, not in walking order.
        int[] written = [Tile(31, 20), Tile(22, 20), Tile(27, 21), Tile(25, 20)];
        TownTrail trail = RaidTrailRules.Build(written, Size, 20, 20, Tile(40, 20), 7, Laid, Laid, TicksPerHour)!.Value;

        Assert.Equal(new[] { (22, 20), (25, 20), (27, 21), (31, 20) }, trail.Points);
        Assert.Equal((31, 20), (trail.EndX, trail.EndY));
        Assert.Equal((1f, 0f), (trail.DirX, trail.DirY));
        Assert.Equal(CompassDirection.East, trail.Side);
        Assert.Equal((7, 1f, Laid), (trail.Source, trail.Strength, trail.LaidTick));
        Assert.Equal("direction.east", RaidTrailRules.SideKey(trail.Side));

        // The same tiles in any order give the same trail.
        TownTrail again = RaidTrailRules.Build([.. written.Reverse()], Size, 20, 20, Tile(40, 20), 7, Laid, Laid, TicksPerHour)!.Value;
        Assert.Equal(trail.Points, again.Points);

        // A way out to the north-east turns the sign that way, whichever way the last tile lies from the heart of the town.
        Assert.Equal(CompassDirection.NorthEast, RaidTrailRules.Build(written, Size, 20, 20, Tile(40, 0), 7, Laid, Laid, TicksPerHour)!.Value.Side);
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void WithoutAKnownWayOutTheTrailStartsAtTheHeartOfTheTownAndLeadsAwayFromIt()
    {
        TownTrail trail = RaidTrailRules.Build([Tile(14, 20), Tile(10, 20)], Size, 20, 20, -1, 7, Laid, Laid, TicksPerHour)!.Value;

        Assert.Equal(new[] { (14, 20), (10, 20) }, trail.Points);
        Assert.Equal((10, 20), (trail.EndX, trail.EndY));
        Assert.Equal((-1f, 0f), (trail.DirX, trail.DirY));
        Assert.Equal(CompassDirection.West, trail.Side);
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void TheTownTrailFadesOverTwoGameDaysAndThenIsGone()
    {
        long fade = RaidTrailRules.FadeHours * TicksPerHour;
        Assert.Equal(1f, RaidTrailRules.StrengthAt(Laid, Laid, TicksPerHour));
        Assert.Equal(0.5f, RaidTrailRules.StrengthAt(Laid, Laid + (fade / 2), TicksPerHour), 3);
        Assert.True(RaidTrailRules.StrengthAt(Laid, Laid + fade - 1, TicksPerHour) > 0f);
        Assert.Equal(0f, RaidTrailRules.StrengthAt(Laid, Laid + fade, TicksPerHour));
        Assert.Equal(0f, RaidTrailRules.StrengthAt(Laid, Laid - 1, TicksPerHour)); // a record from a later tick than the game's (a load)

        int[] tiles = [Tile(22, 20)];
        Assert.NotNull(RaidTrailRules.Build(tiles, Size, 20, 20, Tile(40, 20), 7, Laid, Laid + fade - 1, TicksPerHour));
        Assert.Null(RaidTrailRules.Build(tiles, Size, 20, 20, Tile(40, 20), 7, Laid, Laid + fade, TicksPerHour));
        Assert.Null(RaidTrailRules.Build([], Size, 20, 20, Tile(40, 20), 7, Laid, Laid, TicksPerHour));
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void TheFootprintsJoinTheTilesWithinReachAndLeaveAStubWhereNothingIsNear()
    {
        // Three tiles in a row, then one far off the end of them, the last one out.
        int[] tiles = [Tile(10, 20), Tile(14, 20), Tile(18, 20), Tile(50, 20)];
        TownTrail trail = RaidTrailRules.Build(tiles, Size, 30, 20, Tile(60, 20), 7, Laid, Laid, TicksPerHour)!.Value;
        List<TrailPrint> prints = RaidTrailRules.PrintsOf(trail, 42);

        // Each of the two joined gaps (4 tiles) holds a stride's worth of prints; the tile before the far one and the far one itself leave a stub.
        int joined = (int)(4 / RaidTrailRules.StrideTiles);
        Assert.Equal((2 * joined) + (2 * RaidTrailRules.StubPrints), prints.Count);
        Assert.Equal(prints, RaidTrailRules.PrintsOf(trail, 42)); // the same seed, the same trail
        Assert.NotEqual(prints, RaidTrailRules.PrintsOf(trail, 43));

        // The feet take turns, every print lies near its tile's line, and they all point the way out (east, +x).
        Assert.All(prints.Select((p, i) => (p, i)), x => Assert.Equal(x.i % 2 == 0, x.p.Left));
        Assert.All(prints, p =>
        {
            Assert.InRange(p.Y, 20f - 0.5f, 20f + 0.5f);
            Assert.True(p.DirX > 0.99f);
        });
        Assert.All(prints.Take(joined), p => Assert.InRange(p.X, 10f - 0.5f, 14f + 0.5f));
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void EverySideHasItsOwnWords()
    {
        string[] keys = [.. Enum.GetValues<CompassDirection>().Select(RaidTrailRules.SideKey)];
        Assert.Equal(8, keys.Distinct().Count());
        Assert.All(keys, k => Assert.StartsWith("direction.", k));
    }

    // The way back of a raid of the 64² town turned to retreat on the map: the view reads the town stretch Core kept.
    [Fact]
    [Trait("Req", "FR-VIS")]
    public void TheViewReadsTheTownStretchOfTheLastWayBackFromCore()
    {
        (Simulation sim, _) = NewTown(villagers: 1);
        GameWorld world = sim.World!;
        Assert.Null(RaidTrailRules.Of(sim)); // no raid retreated yet
        Assert.False(RaidTrailRules.HasTownTrail(sim)); // nothing to look at: the result's hint is not shown
        EndGrace(sim);
        PartyRecord party = ForceRaid(sim, 90);
        StepUntil(sim, PartyState.Engaged);
        Assert.Null(RaidTrailRules.Of(sim)); // fighting, not retreating
        Assert.True(RaidRules.BeginRetreat(sim, party.Id));
        StepUntil(sim, null);

        RaidTrail kept = world.Factions.Trails.All.Single(t => t.Party == party.Id && t.Leg == TrailLeg.Retreat);
        Assert.NotEmpty(kept.TownTileList);
        TownTrail trail = RaidTrailRules.Of(sim)!.Value;
        Assert.Equal(party.Source, trail.Source);
        Assert.Equal(kept.TownTileList.Select(t => (t % world.Size, t / world.Size)).Order(), trail.Points.Order());
        Assert.Equal(kept.LaidTick, trail.LaidTick);
        Assert.True(trail.Strength is > 0f and <= 1f);
        Assert.NotEmpty(RaidTrailRules.PrintsOf(trail, sim.Seed));
        Assert.True(RaidTrailRules.HasTownTrail(sim)); // step 4 wave 4.1 (AX48 (б)): the result's hint may point at it
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void TheSignStandsAtTheLastExploredTileOfTheTrailAndNoneWhenAllIsFog()
    {
        // Step 4 wave 4.1 (AX48 (в)): the sign never floats over the fog — it stands at the last tile in walking order the player has explored.
        int[] written = [Tile(31, 20), Tile(22, 20), Tile(27, 21), Tile(25, 20)];
        TownTrail trail = RaidTrailRules.Build(written, Size, 20, 20, Tile(40, 20), 7, Laid, Laid, TicksPerHour)!.Value;

        Assert.Equal(3, RaidTrailRules.SignIndex(trail, (_, _) => true)); // all explored: at the end, as before
        Assert.Equal(2, RaidTrailRules.SignIndex(trail, (x, _) => x < 30)); // (31, 20) under the fog: at (27, 21)
        Assert.Equal((27, 21), trail.Points[RaidTrailRules.SignIndex(trail, (x, _) => x < 30)]);
        Assert.Equal(0, RaidTrailRules.SignIndex(trail, (x, _) => x == 22));
        Assert.Equal(-1, RaidTrailRules.SignIndex(trail, (_, _) => false)); // nothing explored: no sign
        Assert.Equal(-1, RaidTrailRules.SignIndex(default, (_, _) => true));
    }

    // Step 3b (VIS-25): the dust rises from the news to the raiders' appearing, over the place they appear at, the thicker the nearer.
    [Fact]
    [Trait("Req", "FR-VIS")]
    public void TheDustOfARaidComingRisesFromTheNewsUntilItAppearsAndThickensAsItNears()
    {
        (Simulation sim, _) = NewOpenTown();
        Assert.Null(RaidApproachRules.DustOf(sim));
        PartyRecord party = ForceRaid(sim, 90);
        Assert.True(party.ApproachTile >= 0 && party.State is PartyState.Gathering or PartyState.Marching);

        if (party.WarnTick > sim.Tick)
        {
            Assert.Null(RaidApproachRules.DustOf(sim)); // the raid is decided but nobody knows yet
            Factions.FactionTestWorld.StepTo(sim, party.WarnTick);
        }

        ApproachDust first = RaidApproachRules.DustOf(sim)!.Value;
        Assert.Equal(party.ApproachTile, first.Tile);
        Assert.InRange(first.HeatPermille, RaidApproachRules.FirstDustPermille, 1000);

        Factions.FactionTestWorld.StepTo(sim, party.ArriveTick - 1);
        ApproachDust near = RaidApproachRules.DustOf(sim)!.Value;
        Assert.True(near.HeatPermille > first.HeatPermille || first.HeatPermille == 1000);
        Assert.Equal(party.ApproachTile, near.Tile);

        StepUntil(sim, PartyState.Engaged);
        Assert.Null(RaidApproachRules.DustOf(sim)); // they are on the map: the dust is the column's now
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void TheColumnIsTheRaidersOnTheMapAndTheFogHidesTheOnesStillFarOut()
    {
        (Simulation sim, _) = NewOpenTown();
        GameWorld world = sim.World!;
        var column = new List<ColumnFigure>();
        Assert.Equal(0, RaidApproachRules.Column(sim, column));

        PartyRecord party = ForceRaid(sim, 90);
        Assert.Equal(0, RaidApproachRules.Column(sim, column)); // marching on the strategic layer: nobody on the map yet
        StepUntil(sim, PartyState.Engaged);
        List<EntityId> members = Members(sim, party);
        Assert.Equal(members.Count, RaidApproachRules.Column(sim, column));
        Assert.Equal(members.Select(m => m.Index).Order(), column.Select(f => f.Entity.Index).Order());
        Assert.All(column, f =>
        {
            Position p = sim.Positions.Get(f.Entity);
            Assert.Equal((p.TileX, p.TileY, p, false), (f.TileX, f.TileY, f.Position, f.Retreating));
            Assert.Equal(world.Fog.GetState(f.TileX, f.TileY) == Core.Fog.FogState.Unknown, f.InFog);
            Assert.Equal(f.Entity.Index % RaidApproachRules.TorchEvery == 0, f.Torch);
        });
        Assert.Contains(column, f => f.InFog); // they appear beyond the land the player has seen

        // The survivors walking out are the column going away.
        Assert.True(RaidRules.BeginRetreat(sim, party.Id));
        sim.Step();
        RaidApproachRules.Column(sim, column);
        Assert.NotEmpty(column);
        Assert.All(column, f => Assert.True(f.Retreating));
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void TheTorchesBurnFromDuskOn()
    {
        Assert.False(RaidApproachRules.IsDusk(RaidApproachRules.DuskFromHour - 1, 24));
        Assert.True(RaidApproachRules.IsDusk(RaidApproachRules.DuskFromHour, 24));
        Assert.True(RaidApproachRules.IsDusk(23, 24));
        Assert.False(RaidApproachRules.IsDusk(10, 24));
        Assert.True(RaidApproachRules.IsDusk(10, 8)); // a night the data starts earlier
    }

    // Step 3b (WLD-11): a camp's path shows on the map once its raids wore it, and only where the player has explored.
    [Fact]
    [Trait("Req", "FR-VIS")]
    public void AWornWarPathShowsOnTheMapOnlyOnExploredTiles()
    {
        (Simulation sim, _) = NewTown(villagers: 1);
        GameWorld world = sim.World!;
        Core.Content.WarPathDef rules = sim.Content.Raids.WarPaths!;
        SettlementRecord camp = world.Factions.Settlements[0];
        int size = world.Size;
        List<int> seen = [];
        int unseen = -1;
        for (int i = 0; i < size * size && (seen.Count < 3 || unseen < 0); i++)
        {
            bool explored = world.Fog.IsExplored(i % size, i / size);
            if (explored && seen.Count < 3 && (seen.Count == 0 || i - seen[^1] > 2))
            {
                seen.Add(i);
            }
            else if (!explored && unseen < 0)
            {
                unseen = i;
            }
        }

        Assert.Equal(3, seen.Count);
        Assert.True(unseen >= 0);
        int[] nodes = [unseen, seen[0], seen[1], unseen, seen[2]];

        world.Factions.WarPaths.Set(new WarPath(camp.Id, nodes, rules.WornAt - 1, sim.Tick));
        Assert.Empty(MinimapMarks.WornWarPaths(sim)); // a path one raid walked is no trodden path yet

        world.Factions.WarPaths.Set(new WarPath(camp.Id, nodes, rules.WornAt, sim.Tick));
        IReadOnlyList<IReadOnlyList<int>> runs = MinimapMarks.WornWarPaths(sim);
        // The unexplored nodes cut the path: one run of two explored tiles; the lone explored tile after the gap shows nothing.
        Assert.Equal(new[] { seen[0], seen[1] }, Assert.Single(runs));
    }
}
