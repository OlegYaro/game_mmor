using Core.Entities;
using Core.Pathfinding;
using Core.Sim;
using Core.Tests.Heroes;
using Core.Tests.Sim;
using Core.WorldGen;

namespace Core.Tests.Loot;

/// <summary>Helpers for the chest and ruins tests (K1): a 192² map that has a chest, ruins and a lair.</summary>
internal static class LootTestWorld
{
    /// <summary>Side of the test map: big enough for about six points of interest.</summary>
    public const int Size = 192;

    /// <summary>xUnit collection of the loot test classes (they share the map and drive the same hot code).</summary>
    public const string Collection = "loot";

    // The first seed from 0x10C1 up whose 192² map has every point of interest kind, generated once.
    private static readonly Lazy<WorldMap> _map = new(() =>
    {
        for (ulong seed = 0x10C1; seed < 0x10C1 + 200; seed++)
        {
            WorldMap map = WorldGenerator.Generate(new WorldGenRequest(seed, Size, SimTestData.Real.WorldGen));
            if (WorldNames.PoiKinds.All(k => map.PointsOfInterest.Any(p => p.Kind == k)))
            {
                return map;
            }
        }

        throw new InvalidOperationException("No seed with every point of interest kind.");
    });

    /// <summary>The shared map.</summary>
    public static WorldMap Map => _map.Value;

    /// <summary>A new game on the shared map.</summary>
    public static Simulation NewGame() =>
        Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(Map.Seed, Size, Difficulty.Normal), null, Map);

    /// <summary>The first point of <paramref name="kind"/> in map order.</summary>
    public static PointOfInterest First(PoiKind kind) => Map.PointsOfInterest.First(p => p.Kind == kind);

    /// <summary>
    /// Puts the hero on a passable tile at Chebyshev distance <paramref name="distance"/> from (<paramref name="x"/>,
    /// <paramref name="y"/>) (the first in row order that has a path to the point's neighbourhood) and runs one tick, so
    /// the fog around it is explored.
    /// </summary>
    public static (int X, int Y) PlaceHeroNear(Simulation sim, int x, int y, int distance)
    {
        GameWorld world = sim.World!;
        PassabilityGrid grid = world.Pathfinder.Grid;
        for (int ty = y - distance; ty <= y + distance; ty++)
        {
            for (int tx = x - distance; tx <= x + distance; tx++)
            {
                if (Math.Max(Math.Abs(tx - x), Math.Abs(ty - y)) == distance && world.Map.Terrain.Contains(tx, ty) && grid.IsPassable(tx, ty)
                    && (tx, ty) != (x, y))
                {
                    sim.Positions.Get(HeroTestWorld.Hero(sim)) = Simulation.TileCenter(tx, ty);
                    sim.Step();
                    return (tx, ty);
                }
            }
        }

        throw new InvalidOperationException($"No passable tile {distance} tiles from {x},{y}.");
    }

    /// <summary>Count of <paramref name="item"/> in the hero's backpack.</summary>
    public static int Backpack(Simulation sim, string item)
    {
        if (Jobs.JobTestWorld.IsGold(item))
        {
            return sim.World!.Treasury; // wave 1b: found gold goes into the treasury
        }

        Assert.True(sim.Content.TryGetId(item, out Core.Content.DefId id));
        return HeroTestWorld.InventoryOf(sim).Count(id);
    }

    /// <summary>The hero entity.</summary>
    public static EntityId Hero(Simulation sim) => HeroTestWorld.Hero(sim);
}
