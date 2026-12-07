using Core.Buildings;
using Core.Sim;
using Core.Tests.Buildings;
using Game.Gameplay;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Ui;

/// <summary>
/// Step 3a wave 3a.1: the build mode's rules for the waiting sites and the clearing tool, without Godot (<see cref="SiteRules"/>): the area
/// between the drag's corners, what a release marks within the orders' limit, the hint lines of an order that will wait.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class SiteRulesTests
{
    [Theory]
    [Trait("Req", "FR-BUILD-01")]
    [InlineData(3, 4, 7, 9, 3, 4, 5, 6)]
    [InlineData(7, 9, 3, 4, 3, 4, 5, 6)]
    [InlineData(5, 5, 5, 5, 5, 5, 1, 1)]
    [InlineData(0, 0, 100, 2, 0, 0, Clearing.MaxAreaSide, 3)]
    public void TheAreaRunsBetweenTheCornersInAnyOrderCutToTheLongestSide(int x0, int y0, int x1, int y1, int x, int y, int width, int height)
    {
        Assert.Equal((x, y, width, height), SiteRules.AreaOf(x0, y0, x1, y1));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void AReleaseMarksWhatCoreWouldWithinTheLimit()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        GameWorld world = sim.World!;
        (int tx, int ty) = FindTile(sim, (x, y) => Clearing.Markable(sim, x, y, 6, 6).Count >= 3);
        int markable = Clearing.Markable(sim, tx, ty, 6, 6).Count;

        Assert.Equal(markable, SiteRules.MarkableNow(sim, (tx, ty, 6, 6)));
        Assert.Equal(0, SiteRules.MarkableNow(new Simulation(1, Core.Tests.Sim.SimTestData.Real), (tx, ty, 6, 6)));

        // The orders hold all but one place: a release marks one tile.
        for (int i = 0; world.ClearOrders.Count < sim.Content.Construction.ClearOrderLimit - 1; i++)
        {
            world.ClearOrderList.Add((world.Size * world.Size) - sim.Content.Construction.ClearOrderLimit + i);
        }

        Assert.Equal(1, SiteRules.MarkableNow(sim, (tx, ty, 6, 6)));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    [Trait("Req", "FR-BUILD-02")]
    public void AWaitingOrderNamesTheClearingAndItsPlaceAmongTheBlueprints()
    {
        Assert.Empty(SiteRules.WaitHints(PlacementResult.Valid, 0, 8));
        Assert.Empty(SiteRules.WaitHints(PlacementResult.Refuse(BuildResult.BlueprintLimit), 8, 8));

        IReadOnlyList<(string Key, object[] Args)> both = SiteRules.WaitHints(PlacementResult.Valid with { Clearing = 3, Waits = true }, 2, 8);

        Assert.Equal(["build.hint.clearing", "build.hint.blueprint"], both.Select(h => h.Key));
        Assert.Equal([3], both[0].Args);
        Assert.Equal([3, 8], both[1].Args);
        Assert.Equal(["build.hint.clearing"], SiteRules.WaitHints(PlacementResult.Valid with { Clearing = 1 }, 0, 8).Select(h => h.Key));
    }
}
