using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Pathfinding;
using Core.Sim;
using Core.Tiles;
using Core.WorldGen;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Buildings;

/// <summary>
/// Step 3a wave 3a.2, A1-18 «Дороги, которые прокладываете вы» and A1-19 «Площадь, колодец и рынок»: the player lays a trail, a road or a
/// paved road along a line or over a rectangle, paid per tile while the materials last; the tile's class is the better of its built and
/// trodden class, so walking on it is faster; a building does not stand on a built road, a wall line over one gets a gate; roads are taken
/// away for part of their price; the well musters the army and the market takes the caravan.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class BuiltRoadsTests
{
    [Fact]
    [Trait("Req", "FR-WORLD-15")]
    public void ATrailIsFreeAndItsTilesAreCheaperAndFaster()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        GameWorld world = sim.World!;
        (int x, int y) = FreeRow(sim, 6);
        Assert.Equal(PathCosts.Straight, world.Tiles.GetCost(x, y));

        BuildingEvent laid = Order(sim, new BuildRoadCommand(x, y, x + 5, y, RoadClass.Trail));

        Assert.Equal((BuildResult.Ok, 6, 0), (laid.Result, laid.Upgraded, laid.Missing));
        Assert.Equal(6, world.Tiles.BuiltRoadTiles);
        for (int i = 0; i < 6; i++)
        {
            Assert.Equal((RoadClass.Trail, RoadClass.Trail), (world.Tiles.GetBuiltRoad(x + i, y), world.Tiles.GetRoadClass(x + i, y)));
            Assert.Equal(sim.Content.Roads.TrailCostPermille, world.Tiles.GetStepPermille(x + i, y));
            Assert.True(world.Tiles.GetCost(x + i, y) < PathCosts.Straight);
        }

        Assert.False(world.Tiles.IsUniform);
        Assert.Equal(BuildResult.RoadExists, Order(sim, new BuildRoadCommand(x, y, x + 5, y, RoadClass.Trail)).Result);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-15")]
    public void AHeroWalksABuiltRoadFasterThanPlainGround()
    {
        int Walk(bool road)
        {
            (Simulation sim, _) = ClearingTests.RevealedSettlement();
            (int hx, int hy) = Heroes.HeroTestWorld.HeroTile(sim);
            (int tx, int ty) = Heroes.HeroTestWorld.StraightTarget(sim, 8);
            if (road)
            {
                UnlockRoads(sim, "village");
                Give(sim, "stone", 9);
                Assert.Equal(BuildResult.Ok, Order(sim, new BuildRoadCommand(hx, hy, tx, ty, RoadClass.Road)).Result);
            }
            else
            {
                sim.Step();
            }

            sim.Enqueue(new MoveHeroCommand(tx, ty));
            return Heroes.HeroTestWorld.StepUntil(sim, () => Heroes.HeroTestWorld.HeroTile(sim) == (tx, ty), 2_000);
        }

        int plain = Walk(road: false);
        int road = Walk(road: true);
        Assert.True(road < plain, $"{road} ticks on the road, {plain} on plain ground");
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void ARoadIsPaidPerTileAndStopsWhereTheStoneRunsOut()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        GameWorld world = sim.World!;
        (int x, int y) = FreeRow(sim, 6);
        Assert.Equal(BuildResult.RequirementNotMet, BuiltRoads.Plan(sim, x, y, x + 5, y, false, RoadClass.Road, false).Reason);

        UnlockRoads(sim, "village");
        int stone = Count(sim, "stone");
        Give(sim, "stone", 4 - stone);
        RoadPlan plan = BuiltRoads.Plan(sim, x, y, x + 5, y, false, RoadClass.Road, false);
        Assert.Equal((4, 2, 0), (plan.Laid, plan.OverBudget, plan.Refused));
        Assert.Equal([new ItemAmountDef("stone", 4)], plan.Cost);

        BuildingEvent laid = Order(sim, new BuildRoadCommand(x, y, x + 5, y, RoadClass.Road));

        Assert.Equal((BuildResult.Ok, 4, 2), (laid.Result, laid.Upgraded, laid.Missing));
        Assert.Equal(0, Count(sim, "stone"));
        Assert.Equal(RoadClass.Road, world.Tiles.GetBuiltRoad(x + 3, y));
        Assert.Equal(RoadClass.None, world.Tiles.GetBuiltRoad(x + 4, y));
        Assert.Equal(BuildResult.NotEnoughMaterials, Order(sim, new BuildRoadCommand(x + 4, y, x + 5, y, RoadClass.Road)).Result);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void ABetterRoadGoesOverAWorseOneAndTakingItAwayGivesPartBack()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        GameWorld world = sim.World!;
        (int x, int y) = FreeRow(sim, 4);
        UnlockRoads(sim, "town");
        Order(sim, new BuildRoadCommand(x, y, x + 3, y, RoadClass.Trail));
        Give(sim, "stone_block", 4);
        Give(sim, "gold", 8);
        int gold = world.Treasury;

        Assert.Equal((BuildResult.Ok, 4), (Order(sim, new BuildRoadCommand(x, y, x + 3, y, RoadClass.Paved)) is var paved ? (paved.Result, paved.Upgraded) : default));
        Assert.Equal((RoadClass.Paved, sim.Content.Roads.PavedCostPermille), (world.Tiles.GetRoadClass(x, y), world.Tiles.GetStepPermille(x, y)));
        Assert.Equal(gold - 8, world.Treasury);
        Assert.Equal(BuildResult.RoadExists, Order(sim, new BuildRoadCommand(x, y, x + 3, y, RoadClass.Road)).Result);

        BuildingEvent removed = Order(sim, new BuildRoadCommand(x, y, x + 3, y, RoadClass.Trail, Remove: true));

        Assert.Equal((BuildResult.Ok, 4), (removed.Result, removed.Upgraded));
        Assert.Equal(0, world.Tiles.BuiltRoadTiles);
        Assert.Equal(RoadClass.None, world.Tiles.GetRoadClass(x, y));
        int permille = sim.Content.Construction.DemolishRefundPermille;
        Assert.Equal(4 * permille / 1000, Count(sim, "stone_block"));
        Assert.Equal(gold - 8 + (8 * permille / 1000), world.Treasury);
        Assert.Equal(BuildResult.NothingToCancel, Order(sim, new BuildRoadCommand(x, y, x + 3, y, RoadClass.Trail, Remove: true)).Result);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void ASquareIsAPavedRectangleCutToItsLongestSide()
    {
        Assert.Equal(9, BuiltRoads.Area(4, 4, 2, 2).Count);
        Assert.Equal((2, 2), BuiltRoads.Area(4, 4, 2, 2)[0]);
        Assert.Equal(BuiltRoads.MaxAreaSide * BuiltRoads.MaxAreaSide, BuiltRoads.Area(0, 0, 100, 100).Count);
        Assert.Equal((BuiltRoads.MaxAreaSide - 1, 0), BuiltRoads.Area(0, 0, 100, 0)[^1]);
        Assert.Equal(BuiltRoads.MaxAreaSide, BuiltRoads.Area(int.MaxValue, 0, int.MaxValue - 100, 0).Count);
        Assert.Equal(BuiltRoads.MaxLength, BuiltRoads.Line(0, 0, 1000, 1000).Count);
        Assert.Equal([(0, 0), (1, 0), (2, 0), (2, 1)], BuiltRoads.Line(0, 0, 2, 1));

        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        GameWorld world = sim.World!;
        (int x, int y) = FindTile(sim, (tx, ty) => BuiltRoads.Area(tx, ty, tx + 2, ty + 2).All(t => Free(sim, t.X, t.Y)));
        UnlockRoads(sim, "town");
        Give(sim, "stone_block", 9);
        Give(sim, "gold", 18);

        BuildingEvent square = Order(sim, new BuildRoadCommand(x, y, x + 2, y + 2, RoadClass.Paved, Area: true));

        Assert.Equal((BuildResult.Ok, 9), (square.Result, square.Upgraded));
        Assert.Equal(9, world.Tiles.PavedTiles);
        Assert.Equal(sim.Content.Roads.BuiltOf(RoadClass.Paved)!.Decor, Amenities.At(sim, x + 1, y + 1).Decor);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void TilesThatCannotTakeARoadAreRefusedAndTreesOnItAreMarkedForClearing()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        GameWorld world = sim.World!;
        Building storage = world.Buildings.Values.ToArray().First(b => Construction.IsStorage(Construction.DefOf(sim.Content, b)));
        Assert.Equal(BuildResult.Occupied, BuiltRoads.Plan(sim, storage.X, storage.Y, storage.X, storage.Y, false, RoadClass.Trail, false).Reason);
        Assert.Equal(BuildResult.OutOfMap, BuiltRoads.Plan(sim, -2, 0, -1, 0, false, RoadClass.Trail, false).Reason);
        Assert.Equal(BuildResult.NotBuildable, BuiltRoads.Plan(sim, 0, 0, 0, 0, false, RoadClass.None, false).Reason);

        (int fx, int fy) = FindTile(sim, (tx, ty) => world.Tiles.GetEffectiveResource(tx, ty) == ResourceKind.Tree && !world.Tiles.IsOccupied(tx, ty)
            && Construction.IsInTerritory(sim, tx, ty, 1, 1) && !Construction.IsForeignSite(sim, tx, ty));
        RoadPlan plan = BuiltRoads.Plan(sim, fx, fy, fx, fy, false, RoadClass.Trail, false);
        Assert.Equal((1, 1), (plan.Laid, plan.Clearing));
        Order(sim, new BuildRoadCommand(fx, fy, fx, fy, RoadClass.Trail));
        Assert.Contains((fy * world.Size) + fx, world.ClearOrders);
        Assert.Equal(RoadClass.Trail, world.Tiles.GetBuiltRoad(fx, fy));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void NothingButAGateStandsOnABuiltRoad()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        GameWorld world = sim.World!;
        (int x, int y) = FreeRow(sim, 4);
        Order(sim, new BuildRoadCommand(x, y, x, y, RoadClass.Trail));
        UnlockEraOf(sim, "house");
        GiveCost(sim, "house", 1);
        Assert.Equal(new PlacementResult(BuildResult.OnRoad, x, y), Construction.CheckOrder(sim, "house", x, y, 0));
        UnlockEraOf(sim, "wall");
        GiveCost(sim, "wall", 1);
        Assert.Equal(BuildResult.OnRoad, Construction.CheckOrder(sim, "wall", x, y, 0).Reason);

        // A gate across the road: refused alone (no wall beside it), placed when the dragged line's walls are planned on both sides.
        UnlockEraOf(sim, "gate");
        GiveCost(sim, "gate", 1);
        BuildingDef gate = sim.Content.Get<BuildingDef>(sim.Content.TryGetId("gate", out DefId id) ? id : default);
        List<(int X, int Y)> line = [(x - 1, y), (x, y), (x + 1, y), (x + 2, y)];
        var at = BuiltRoads.GateAcross(gate, line, 1, _ => false);
        Assert.Equal((x, y, 0, 1, 2), at);
        Assert.Equal(BuildResult.NotInWallLine, Construction.CheckOrder(sim, "gate", x, y, 0).Reason);
        Assert.True(Construction.CheckOrder(sim, "gate", x, y, 0, (px, py) => (px, py) == (x - 1, y) || (px, py) == (x + 2, y)).IsOk);

        // The gate fits over the tiles before the road at the line's end, and never round a corner or over a taken tile.
        Assert.Equal((x - 1, y, 0, 0, 1), BuiltRoads.GateAcross(gate, line[..2], 1, _ => false));
        Assert.Null(BuiltRoads.GateAcross(gate, [(x, y), (x, y + 1)], 0, _ => true));
        Assert.Equal((x, y, 1, 0, 1), BuiltRoads.GateAcross(gate, [(x, y), (x, y + 1)], 0, _ => false));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void TheWellMustersTheArmyAndTheMarketTakesTheCaravan()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        Assert.Null(Construction.NearestFinished(sim, "well"));
        Assert.Equal("well", sim.Content.Campaign.MusterBuilding);
        Assert.Equal("market", sim.Content.Trade.StandBuilding);
        int before = Core.Trade.CaravanRules.StandTile(sim, sim.World!);

        EntityId well = Build(sim, "well");
        EntityId market = Build(sim, "market");

        (EntityId Building, int X, int Y) found = Construction.NearestFinished(sim, "well")!.Value;
        Assert.Equal(well, found.Building);
        int wellService = Construction.DefOf(sim.Content, BuildingOf(sim, well)).Levels[0].Amenity!.Service;
        int marketService = Construction.DefOf(sim.Content, BuildingOf(sim, market)).Levels[0].Amenity!.Service;
        Assert.True(Amenities.At(sim, found.X, found.Y).Service >= wellService);
        Building stallAt = BuildingOf(sim, market);
        Assert.True(Amenities.At(sim, stallAt.X, stallAt.Y).Service >= marketService);
        int stand = Core.Trade.CaravanRules.StandTile(sim, sim.World!);
        Building stall = BuildingOf(sim, market);
        (int sx, int sy) = (stand % sim.World!.Size, stand / sim.World.Size);
        Assert.NotEqual(before, stand);
        Assert.True(sx >= stall.X - 1 && sx <= stall.X + 2 && sy >= stall.Y - 1 && sy <= stall.Y + 2, $"the caravan stands at {sx},{sy}, the market at {stall.X},{stall.Y}");
    }

    [Fact]
    [Trait("Req", "FR-WORLD-15")]
    public void BuiltRoadsAreHashedOnlyWhenThereIsOne()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        (int x, int y) = FreeRow(sim, 3);
        Core.Determinism.SubsystemHashes plain = sim.ComputeHashes();
        Assert.True(sim.World!.Tiles.SetBuiltRoad(x, y, RoadClass.Trail));
        Assert.NotNull(sim.ComputeHashes().FindFirstMismatch(plain));
        Assert.True(sim.World.Tiles.SetBuiltRoad(x, y, RoadClass.None));
        Assert.False(sim.World.Tiles.SetBuiltRoad(x, y, RoadClass.None));
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(plain));
    }

    // A row of `length` free tiles of plain dry ground inside the territory.
    private static (int X, int Y) FreeRow(Simulation sim, int length) =>
        FindTile(sim, (x, y) => Enumerable.Range(0, length).All(i => Free(sim, x + i, y)));

    private static bool Free(Simulation sim, int x, int y)
    {
        GameWorld world = sim.World!;
        return x >= 0 && y >= 0 && x < world.Size && y < world.Size && !world.Map.Terrain.IsWater(x, y) && !world.Map.Terrain.IsRiver(x, y)
            && !world.Tiles.IsOccupied(x, y) && world.Tiles.GetEffectiveResource(x, y) == ResourceKind.None && world.Tiles.GetRoadClass(x, y) == RoadClass.None
            && !world.Tiles.IsSapling(x, y) && Construction.IsInTerritory(sim, x, y, 1, 1) && !Construction.IsForeignSite(sim, x, y)
            && world.Pathfinder.Grid.IsPassable(x, y);
    }

    private static void UnlockRoads(Simulation sim, string era)
    {
        Assert.True(sim.Content.TryGetId(era, out DefId id));
        sim.World!.ReachedEra = id;
    }
}
