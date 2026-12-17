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

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void TheRoadToolStartsWithWhatTheEraAllowsAndRTurnsThroughTheClassesAndTakingAway()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        Assert.Equal(Core.Tiles.RoadClass.Trail, SiteRules.FirstRoad(sim, area: false));
        Assert.True(sim.Content.TryGetId("town", out Core.Content.DefId town));
        sim.World!.ReachedEra = town;
        Assert.Equal(Core.Tiles.RoadClass.Road, SiteRules.FirstRoad(sim, area: false));
        Assert.Equal(Core.Tiles.RoadClass.Paved, SiteRules.FirstRoad(sim, area: true));

        var choice = (Class: Core.Tiles.RoadClass.Trail, Remove: false);
        List<string> names = [];
        for (int i = 0; i < 5; i++)
        {
            names.Add(SiteRules.RoadNameKey(choice.Class, choice.Remove));
            choice = SiteRules.NextRoad(choice.Class, choice.Remove);
        }

        Assert.Equal(["ui.build.road.trail", "ui.build.road.road", "ui.build.road.paved", "ui.build.road.remove", "ui.build.road.trail"], names);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void TheRoadHintsTellTheTilesTheClearingAndWhatTheMaterialsMiss()
    {
        RoadTile[] tiles = [new(0, 0, RoadTileState.Lay, BuildResult.Ok), new(1, 0, RoadTileState.Lay, BuildResult.Ok), new(2, 0, RoadTileState.OverBudget, BuildResult.Ok)];
        var plan = new RoadPlan(tiles, Core.Tiles.RoadClass.Road, false, BuildResult.Ok, [], 1);
        Assert.Equal(["build.hint.road", "build.hint.clearing", "build.line.over"], SiteRules.RoadHints(plan).Select(h => h.Key));
        Assert.Equal([2], SiteRules.RoadHints(plan)[0].Args);
        Assert.Equal(["build.hint.road_remove"], SiteRules.RoadHints(plan with { Remove = true, Clearing = 0, Tiles = tiles[..2] }).Select(h => h.Key));
        IReadOnlyList<(string Key, object[] Args)> refused = SiteRules.RoadHints(plan with { Reason = BuildResult.Water });
        Assert.Equal(("build.hint.refused", "build.reason.water"), (refused.Single().Key, (string)refused.Single().Args[0]));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void TheRingHintsTellThePiecesTheGapsTheClearingAndTheQueue()
    {
        RingPiece[] pieces =
        [
            new(RingPieceKind.Wall, 1, 0, 0, BuildResult.Ok, 2), new(RingPieceKind.Wall, 2, 0, 0, BuildResult.Water, 0),
            new(RingPieceKind.Tower, -1, -1, 0, BuildResult.Ok, 0), new(RingPieceKind.Gate, 1, 4, 0, BuildResult.Ok, 0),
        ];
        var plan = new RingPlan(0, 0, 4, 4, pieces, BuildResult.Ok, [new("wood", 54)], Affordable: false);

        IReadOnlyList<(string Key, object[] Args)> hints = SiteRules.RingHints(plan, 2, 8);

        Assert.Equal(["build.hint.ring", "build.hint.ring_gaps", "build.hint.clearing", "build.hint.ring_waits"], hints.Select(h => h.Key));
        Assert.Equal([1, 1, 1, 5, 5], hints[0].Args);
        Assert.Equal([1], hints[1].Args);
        Assert.Equal([3, 8], hints[3].Args);
        Assert.Equal("build.hint.ring_paid", SiteRules.RingHints(plan with { Affordable = true, Pieces = pieces[2..] }, 0, 8)[^1].Key);
        IReadOnlyList<(string Key, object[] Args)> refused = SiteRules.RingHints(plan with { Reason = BuildResult.RingSize, Pieces = [] }, 0, 8);
        Assert.Equal(("build.hint.refused", "build.reason.ring_size"), (refused.Single().Key, (string)refused.Single().Args[0]));
    }
}
