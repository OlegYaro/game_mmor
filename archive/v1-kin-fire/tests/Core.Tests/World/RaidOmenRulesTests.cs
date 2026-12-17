using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Factions;
using Core.Tests.Sim;
using Core.Tests.War;
using Game.World;

namespace Core.Tests.World;

// Q24 (VIS-37): the omens of a raid follow the news the game already gives (the rumour window, a raid coming) and rise on the side
// of the screen the raid comes from.
public sealed class RaidOmenRulesTests
{
    [Fact]
    public void TheOmenFollowsTheRumourWindowAndTheComingRaid()
    {
        long now = 1000;
        long window = 480;

        Assert.Equal(OmenStage.None, RaidOmenRules.StageOf(RaidOutlook.Calm, -1, now, window));
        Assert.Equal(OmenStage.None, RaidOmenRules.StageOf(RaidOutlook.Brewing, now + window + 1, now, window));
        Assert.Equal(OmenStage.Brewing, RaidOmenRules.StageOf(RaidOutlook.Brewing, now + window, now, window));
        Assert.Equal(OmenStage.Brewing, RaidOmenRules.StageOf(RaidOutlook.Grace, now + 10, now, window));
        Assert.Equal(OmenStage.None, RaidOmenRules.StageOf(RaidOutlook.Brewing, -1, now, window));
        Assert.Equal(OmenStage.None, RaidOmenRules.StageOf(RaidOutlook.Brewing, now + 10, now, 0));
        Assert.Equal(OmenStage.Coming, RaidOmenRules.StageOf(RaidOutlook.Coming, now + 5000, now, window));
        Assert.Equal(OmenStage.None, RaidOmenRules.StageOf(RaidOutlook.OnMap, now, now, window));
        Assert.True(RaidOmenRules.ColumnsOf(OmenStage.Coming) > RaidOmenRules.ColumnsOf(OmenStage.Brewing));
        Assert.Equal(0, RaidOmenRules.ColumnsOf(OmenStage.None));
    }

    [Fact]
    public void TheSmokeRisesOnTheSideOfTheScreenTheRaidComesFrom()
    {
        // On the isometric map +x goes down-right and +y down-left: a camp to the "east" in tiles (+x, -y) is to the right.
        (float rx, float ry) = RaidOmenRules.ScreenDirection(10, -10);
        Assert.True(rx > 0.99f && MathF.Abs(ry) < 0.01f, $"({rx}, {ry})");
        (float ux, float uy) = RaidOmenRules.ScreenDirection(-10, -10);
        Assert.True(uy < -0.99f && MathF.Abs(ux) < 0.01f, $"({ux}, {uy})");
        Assert.Equal((0f, -1f), RaidOmenRules.ScreenDirection(0, 0));

        // A 200 x 100 half view, 10 pixels in: straight right meets the right edge, a diagonal the nearer edge.
        Assert.Equal((190f, 0f), RaidOmenRules.EdgePoint(200, 100, 1, 0, 10));
        (float dx, float dy) = RaidOmenRules.EdgePoint(200, 100, 0.7071f, 0.7071f, 10);
        Assert.Equal(90f, dy, 0.01f);
        Assert.Equal(90f, dx, 0.01f);
    }

    // Step 3b, wave 3б.18 (VIS-37): the omens take the side of the real source, and fires are lit at the edge of the fog at dusk.
    [Fact]
    public void TheOmenTakesTheSideOfTheRealSourceAScorchedCampIsNone()
    {
        Simulation sim = Simulation.CreateNewGame(Core.Tests.Buildings.BuildingTestWorld.WithoutAutoWants(SimTestData.Real),
            new NewGameOptions(FactionTestWorld.RealMap.Seed, FactionTestWorld.RealSize, Difficulty.Normal), null, FactionTestWorld.RealMap);
        GameWorld world = sim.World!;
        // The real map has one orc camp: a second stands twice as far from home (same faction), so the two can be told apart.
        SettlementRecord first = world.Factions.Settlements.First(s => s.Faction == CombatTestWorld.Orc);
        world.Factions.SettlementsList.Add(first with { Id = first.Id + 500, X = Math.Clamp((2 * first.X) - world.Map.Start.X, 2, world.Size - 3), Y = Math.Clamp((2 * first.Y) - world.Map.Start.Y, 2, world.Size - 3) });
        List<SettlementRecord> camps = [.. world.Factions.Settlements.Where(s => s.Faction == CombatTestWorld.Orc)];
        Assert.Equal(2, camps.Count);
        (int hx, int hy) = (world.Map.Start.X, world.Map.Start.Y);
        SettlementRecord near = camps.OrderBy(c => (((long)c.X - hx) * (c.X - hx)) + (((long)c.Y - hy) * (c.Y - hy))).First();
        var brewing = new RaidForecast(RaidOutlook.Brewing, near.Faction, -1, -1, 0, 500);
        Assert.Equal((near.X, near.Y), RaidOmenRules.SourceOf(world, brewing, hx, hy));

        // The nearest camp burnt: the smoke comes from the next one that stands.
        int at = world.Factions.SettlementsList.FindIndex(s => s.Id == near.Id);
        world.Factions.SettlementsList[at] = near with { State = SettlementState.Destroyed };
        (int X, int Y)? next = RaidOmenRules.SourceOf(world, brewing, hx, hy);
        Assert.NotEqual((near.X, near.Y), next);
        Assert.True(next is not null);

        // A raid coming from a camp: its camp, whatever the entry tile.
        SettlementRecord other = camps.First(c => c.Id != near.Id);
        var party = new PartyRecord(1, other.Faction, PartyKind.Raid, other.Id, Core.Buildings.Building.PlayerSettlement, 60, [], PartyState.Marching, sim.Tick, sim.Tick,
            sim.Tick + 1000, sim.Tick, 0, 0, FactionTable.Never);
        world.Factions.PartiesList.Add(party);
        Assert.Equal((other.X, other.Y), RaidOmenRules.SourceOf(world, new RaidForecast(RaidOutlook.Coming, other.Faction, sim.Tick + 1000, -1, 0, 1000), hx, hy));
        Assert.Null(RaidOmenRules.SourceOf(world, new RaidForecast(RaidOutlook.Brewing, 200, -1, -1, 0, 0), hx, hy));
    }

    [Fact]
    public void FiresAreLitAtTheEdgeOfTheFogFromDuskOn()
    {
        // The known land is the square of 10 tiles round the home at (20, 20); the camp lies far to the east.
        static bool Known(int x, int y) => Math.Abs(x - 20) <= 10 && Math.Abs(y - 20) <= 10;
        Assert.Equal((30, 20), RaidOmenRules.FogEdgeOf(Known, 20, 20, 80, 20));
        Assert.Equal((30, 30), RaidOmenRules.FogEdgeOf(Known, 20, 20, 80, 80));
        Assert.Null(RaidOmenRules.FogEdgeOf(Known, 20, 20, 25, 20)); // the whole way known: nothing hides
        Assert.Null(RaidOmenRules.FogEdgeOf((_, _) => false, 20, 20, 80, 20)); // not one tile known

        // Three fires side by side across the way east, the middle one on the edge.
        IReadOnlyList<(int X, int Y)> fires = RaidOmenRules.EdgeFireTiles(30, 20, 60, 0);
        Assert.Equal(RaidOmenRules.EdgeFires, fires.Count);
        Assert.Equal((30, 20), fires[RaidOmenRules.EdgeFires / 2]);
        Assert.Equal(RaidOmenRules.EdgeFireGap, Math.Abs(fires[1].Y - fires[0].Y));
        Assert.All(fires, f => Assert.Equal(30, f.X));
        Assert.Equal(RaidOmenRules.EdgeFires, RaidOmenRules.EdgeFireTiles(5, 5, 0, 0).Count);

        // Dusk starts a little before the night and lasts through it.
        var calendar = new Core.Sim.Calendar(SimTestData.Real.Time);
        int dusk = calendar.NightStartHour - RaidOmenRules.DuskHoursBefore;
        Assert.False(RaidOmenRules.IsDusk(calendar, dusk - 1));
        Assert.True(RaidOmenRules.IsDusk(calendar, dusk));
        Assert.True(RaidOmenRules.IsDusk(calendar, Core.Sim.Calendar.HoursPerDay - 1));
        Assert.False(RaidOmenRules.IsDusk(calendar, 0));
    }
}
