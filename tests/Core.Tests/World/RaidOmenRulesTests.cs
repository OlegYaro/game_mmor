using Core.Raids;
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
}
