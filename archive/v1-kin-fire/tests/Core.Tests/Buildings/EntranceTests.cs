using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Jobs;
using Core.Sim;
using Core.Tiles;
using Core.WorldGen;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Buildings;

/// <summary>
/// Step 3a, A1-18 «вход здания прилипает к дороге»: a building a built road touches has its entrance on that side
/// (<see cref="Entrances"/>); the ghost of a building pointed near a road is moved up to it, and the residents come to the building by its
/// entrance.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class EntranceTests
{
    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void TheEntranceIsOnTheSideABuiltRoadTouches()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        GameWorld world = sim.World!;
        (int x, int y) = FreeBlock(sim);
        Assert.Null(Entrances.Of(world, x + 1, y + 3, 2, 2));

        // A street under the block: the footprint right above it has its door in the south, at the tile nearest the side's middle.
        Order(sim, new BuildRoadCommand(x, y + 5, x + 3, y + 5, RoadClass.Trail));
        Assert.Equal(new Entrance(EntranceSide.South, x + 1, y + 4, x + 1, y + 5), Entrances.Of(world, x + 1, y + 3, 2, 2));
        Assert.Equal(new Entrance(EntranceSide.South, x + 1, y + 4, x + 1, y + 5), Entrances.Of(world, x, y + 3, 3, 2));
        Assert.Null(Entrances.Of(world, x + 1, y + 2, 2, 2)); // one tile off the road: no entrance

        // A second street on its east: the south keeps the door (the first side in order); a footprint only the east one touches turns to it.
        Order(sim, new BuildRoadCommand(x + 3, y, x + 3, y + 4, RoadClass.Trail));
        Assert.Equal(EntranceSide.South, Entrances.Of(world, x + 1, y + 3, 2, 2)!.Value.Side);
        Assert.Equal(new Entrance(EntranceSide.East, x + 2, y, x + 3, y), Entrances.Of(world, x + 1, y, 2, 2));

        // The same answer for a standing building, and none once the roads are gone.
        UnlockEraOf(sim, "house");
        EntityId house = Place(sim, "house", x + 1, y + 3);
        Assert.Equal(EntranceSide.South, Entrances.Of(sim.Content, world, BuildingOf(sim, house))!.Value.Side);
        Order(sim, new BuildRoadCommand(x, y + 5, x + 3, y + 5, RoadClass.Trail, Remove: true));
        Order(sim, new BuildRoadCommand(x + 3, y, x + 3, y + 4, RoadClass.Trail, Remove: true));
        Assert.Null(Entrances.Of(sim.Content, world, BuildingOf(sim, house)));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void AGhostNearARoadIsMovedUpToIt()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        (int x, int y) = FreeBlock(sim);
        BuildingDef house = Def(sim, "house");
        int reach = sim.Content.Roads.EntranceSnapTiles;
        Assert.Equal(2, reach);
        Assert.Equal((x + 1, y + 1), Entrances.Snap(sim, house, x + 1, y + 1, 0)); // no road: stays

        Order(sim, new BuildRoadCommand(x, y + 5, x + 3, y + 5, RoadClass.Trail));

        Assert.Equal((x + 1, y + 3), Entrances.Snap(sim, house, x + 1, y + 3, 0)); // touches already
        Assert.Equal((x + 1, y + 3), Entrances.Snap(sim, house, x + 1, y + 2, 0)); // one tile off
        Assert.Equal((x + 1, y + 3), Entrances.Snap(sim, house, x + 1, y + 1, 0)); // two tiles off
        Assert.Equal((x + 1, y), Entrances.Snap(sim, house, x + 1, y, 0));         // three: too far
        Assert.Equal((x + 1, y + 6), Entrances.Snap(sim, house, x + 1, y + 7, 0)); // from the other side of the street
        Assert.Equal((x + 1, y + 1), Entrances.Snap(sim, Def(sim, "wall"), x + 1, y + 1, 0));
        Assert.Equal((x + 1, y + 1), Entrances.Snap(sim, Def(sim, "campfire"), x + 1, y + 1, 0));

        // The place it is moved to is a place Core takes: the house stands by the street with its door on it.
        UnlockEraOf(sim, "house");
        (int sx, int sy) = Entrances.Snap(sim, house, x + 1, y + 1, 0);
        EntityId placed = Place(sim, "house", sx, sy);
        Assert.Equal(EntranceSide.South, Entrances.Of(sim.Content, sim.World!, BuildingOf(sim, placed))!.Value.Side);
    }

    // The house the ghost was moved to counts as a house by the road for the town's prosperity; the one left where it was pointed does not.
    [Fact]
    [Trait("Req", "FR-ECO-03")]
    public void AHouseMovedUpToTheRoadCountsAsAHouseByTheRoad()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        GameWorld world = sim.World!;
        (int x, int y) = FreeBlock(sim);
        Order(sim, new BuildRoadCommand(x, y + 5, x + 3, y + 5, RoadClass.Trail));
        (int sx, int sy) = Entrances.Snap(sim, Def(sim, "house"), x + 1, y + 1, 0);

        Assert.Equal(RoadClass.None, Amenities.BestAround(world, x + 1, y + 1, 2, 2, built: true));
        Assert.Equal(RoadClass.Trail, Amenities.BestAround(world, sx, sy, 2, 2, built: true));

        // The residents still come to the nearest tile of a building: the entrance does not change their walks.
        UnlockEraOf(sim, "house");
        EntityId house = Place(sim, "house", sx, sy);
        StepUntilActive(sim, house);
        int component = world.Pathfinder.Connectivity.GetComponent((y * world.Size) + x);
        Assert.Equal((sy * world.Size) + sx, JobSearch.ApproachTile(sim.Content, world, BuildingOf(sim, house), sx, y, component));
    }

    private static BuildingDef Def(Simulation sim, string id)
    {
        Assert.True(sim.Content.TryGet(id, out BuildingDef def));
        return def;
    }

    // The top-left tile of a block of 4 × 8 free tiles of plain dry ground inside the territory.
    private static (int X, int Y) FreeBlock(Simulation sim) =>
        FindTile(sim, (x, y) => FootprintTiles(x, y, 4, 8).All(t => Free(sim, t.X, t.Y)
            && sim.World!.Map.Terrain.GetHeight(t.X, t.Y) == sim.World.Map.Terrain.GetHeight(x, y)));

    private static bool Free(Simulation sim, int x, int y)
    {
        GameWorld world = sim.World!;
        return x >= 0 && y >= 0 && x < world.Size && y < world.Size && !world.Map.Terrain.IsWater(x, y) && !world.Map.Terrain.IsRiver(x, y)
            && !world.Tiles.IsOccupied(x, y) && world.Tiles.GetEffectiveResource(x, y) == ResourceKind.None && world.Tiles.GetRoadClass(x, y) == RoadClass.None
            && !world.Tiles.IsSapling(x, y) && Construction.IsInTerritory(sim, x, y, 1, 1) && !Construction.IsForeignSite(sim, x, y)
            && world.Pathfinder.Grid.IsPassable(x, y);
    }
}
