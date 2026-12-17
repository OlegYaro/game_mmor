using Core.Factions;
using Game.Cinema;
using Game.World;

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

    // Step 3b wave 3б.3 (A2-12): with the town stretch Core kept, the clues go on from where it ends and the way it leads, not from the
    // territory's edge on the side of the entry tile; a stretch of another camp's raid is ignored.
    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheCluesGoOnFromWhereTheTownTrailEnds()
    {
        // Home at (20, 20), radius 6; the raid came in at (40, 20), and its raiders walked off through (21, 18) and (23, 17), the last tile of the stretch.
        var raid = new LastRaidRecord(7, 3, (20 * Size) + 40, 1000, RaidOutcome.Retreated, 0);
        TownTrail town = RaidTrailRules.Build([(18 * Size) + 21, (17 * Size) + 23], Size, 20, 20, (20 * Size) + 40, 7, 1000, 1000, TicksPerHour)!.Value;
        Assert.Equal((23, 17), (town.EndX, town.EndY));

        RaidClueSite site = RaidClueRules.Of(raid, Size, 20, 20, 6, 1000, TicksPerHour, town)!.Value;
        Assert.Equal((23f, 17f), (site.GateX, site.GateY));
        Assert.Equal((town.DirX, town.DirY), (site.DirX, site.DirY));
        Assert.Equal(RaidClueRules.WalkOffSteps, site.Steps);
        Assert.Equal(1f, site.Strength);

        // The same raid without the stretch starts on the edge on the entry's side; so does one whose stretch is another camp's.
        Assert.Equal(26f, RaidClueRules.Of(raid, Size, 20, 20, 6, 1000, TicksPerHour, town: null)!.Value.GateX, 3);
        Assert.Equal(26f, RaidClueRules.Of(raid with { Source = 8 }, Size, 20, 20, 6, 1000, TicksPerHour, town)!.Value.GateX, 3);

        // The shield of a broken raid lies by the trail near that start.
        RaidClueSite broken = RaidClueRules.Of(raid with { Outcome = RaidOutcome.Repelled }, Size, 20, 20, 6, 1000, TicksPerHour, town)!.Value;
        (float sx, float sy) = RaidClueRules.ShieldOf(broken, 42);
        Assert.InRange(MathF.Sqrt(((sx - 23f) * (sx - 23f)) + ((sy - 17f) * (sy - 17f))), 0f, (RaidClueRules.ShieldStep * RaidClueRules.StrideTiles) + RaidClueRules.ShieldSideTiles + 0.01f);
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
