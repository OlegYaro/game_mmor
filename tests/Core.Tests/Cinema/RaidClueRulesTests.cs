using Core.Factions;
using Game.Cinema;

namespace Core.Tests.Cinema;

/// <summary>
/// The clues of the last raid (Q29, VIS-27): the trail starts on the territory's edge on the side the raid came from and runs
/// away from home, a broken raid drops its shield, crows follow the fallen, and the clues fade and go after a game half-day.
/// </summary>
public sealed class RaidClueRulesTests
{
    private const int Size = 64;
    private const long TicksPerHour = 100;

    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheTrailStartsAtTheEdgeOnTheRaidsSideAndRunsAwayFromHome()
    {
        // Home at (20, 20) with radius 6; the raid came in at (40, 20), due +x.
        var raid = new LastRaidRecord(7, 3, (20 * Size) + 40, 1000, RaidOutcome.Repelled, 4);
        RaidClueSite site = RaidClueRules.Of(raid, Size, 20, 20, 6, 1000, TicksPerHour)!.Value;

        Assert.Equal(26f, site.GateX, 3);
        Assert.Equal(20f, site.GateY, 3);
        Assert.Equal((1f, 0f), (site.DirX, site.DirY));
        Assert.Equal(1f, site.Strength);
        Assert.Equal(7, site.Source);

        List<ClueStep> steps = RaidClueRules.StepsOf(site, 42);
        Assert.Equal(RaidClueRules.RoutSteps, steps.Count);
        // Every step lies further out than the one before, close to the trail's line, feet taking turns.
        for (int i = 0; i < steps.Count; i++)
        {
            Assert.InRange(steps[i].Y, 20f - (RaidClueRules.FootSideTiles + RaidClueRules.WanderTiles), 20f + RaidClueRules.FootSideTiles + RaidClueRules.WanderTiles);
            Assert.Equal(i % 2 == 0, steps[i].Left);
            if (i > 0)
            {
                Assert.True(steps[i].X > steps[i - 1].X);
            }
        }

        Assert.Equal(steps, RaidClueRules.StepsOf(site, 42));
        Assert.NotEqual(steps, RaidClueRules.StepsOf(site, 43));

        // The shield lies by the trail near the gate; the crows fly to the screen's right and down (+x on the isometric map).
        (float sx, float sy) = RaidClueRules.ShieldOf(site, 42);
        Assert.InRange(sx, 26f, 26f + (RaidClueRules.ShieldStep * RaidClueRules.StrideTiles) + 0.01f);
        Assert.Equal(RaidClueRules.ShieldSideTiles, MathF.Abs(sy - 20f), 3);
        (float dx, float dy) = RaidClueRules.ScreenDirection(site);
        Assert.True(dx > 0 && dy > 0);
        Assert.Equal(1f, (dx * dx) + (dy * dy), 3);

        // An entry inside the territory is the gate itself.
        var near = raid with { EntryTile = (20 * Size) + 23 };
        Assert.Equal(23f, RaidClueRules.Of(near, Size, 20, 20, 6, 1000, TicksPerHour)!.Value.GateX, 3);
    }

    [Fact]
    [Trait("Req", "FR-UI")]
    public void ABrokenRaidDropsItsShieldCrowsFollowTheFallenAndTheCluesFade()
    {
        var broken = new LastRaidRecord(7, 3, 5, 1000, RaidOutcome.Repelled, 0);
        var walkedOff = broken with { Outcome = RaidOutcome.Retreated };
        RaidClueSite rout = RaidClueRules.Of(broken, Size, 20, 20, 6, 1000, TicksPerHour)!.Value;
        RaidClueSite walk = RaidClueRules.Of(walkedOff, Size, 20, 20, 6, 1000, TicksPerHour)!.Value;

        Assert.True(rout.Shield);
        Assert.False(walk.Shield);
        Assert.True(RaidClueRules.Of(walkedOff with { Fallen = 1 }, Size, 20, 20, 6, 1000, TicksPerHour)!.Value.Shield);
        Assert.Equal(RaidClueRules.WalkOffSteps, walk.Steps);
        Assert.Equal(RaidClueRules.FewestCrows, rout.Crows);
        Assert.Equal(RaidClueRules.FewestCrows + 2, RaidClueRules.Of(broken with { Fallen = 2 }, Size, 20, 20, 6, 1000, TicksPerHour)!.Value.Crows);
        Assert.Equal(RaidClueRules.MostCrows, RaidClueRules.Of(broken with { Fallen = 40 }, Size, 20, 20, 6, 1000, TicksPerHour)!.Value.Crows);

        long linger = RaidClueRules.LingerHours * TicksPerHour;
        Assert.Equal(1f, RaidClueRules.Of(broken, Size, 20, 20, 6, 1000 + (linger / 2), TicksPerHour)!.Value.Strength);
        Assert.Equal(0.5f, RaidClueRules.Of(broken, Size, 20, 20, 6, 1000 + (linger * 7 / 8), TicksPerHour)!.Value.Strength, 2);
        Assert.Null(RaidClueRules.Of(broken, Size, 20, 20, 6, 1000 + linger, TicksPerHour));

        // No raid yet, no entry tile, a record from a later tick than the game's (a load): nothing.
        Assert.Null(RaidClueRules.Of(null, Size, 20, 20, 6, 1000, TicksPerHour));
        Assert.Null(RaidClueRules.Of(broken with { EntryTile = -1 }, Size, 20, 20, 6, 1000, TicksPerHour));
        Assert.Null(RaidClueRules.Of(broken, Size, 20, 20, 6, 999, TicksPerHour));
    }
}
