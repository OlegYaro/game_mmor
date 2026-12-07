using Core.Content;
using Core.Entities;
using Core.Sim;
using Core.Tiles;

namespace Core.Buildings;

/// <summary>Service and decor points that reach a tile (<see cref="Amenities.At"/>).</summary>
/// <param name="Service">Service points: water, goods.</param>
/// <param name="Decor">Decor points: a well-kept place, a good road.</param>
public readonly record struct AmenityPoints(int Service, int Decor);

/// <summary>
/// Step 3a (A1-18, A1-19): what the town gives a house besides its walls — the well, the market (<see cref="AmenityDef"/> of a finished
/// level) and the road by its door (<see cref="BuiltRoadDef.Decor"/>). Only the points as the data give them, for the coming «Достаток»
/// (A1-09, wave 3а.3) to weigh; nothing in the simulation depends on them yet.
/// </summary>
public static class Amenities
{
    /// <summary>
    /// The points tile (<paramref name="x"/>, <paramref name="y"/>) gets: the sum over the finished buildings of the player whose level has an
    /// amenity and whose footprint's middle tile lies within its radius, plus the decor of the best road the player built on the tile or next
    /// to it (the four neighbours).
    /// </summary>
    public static AmenityPoints At(Simulation sim, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return default;
        }

        int service = 0;
        int decor = 0;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building b = buildings[i];
            if (b.Settlement != Building.PlayerSettlement || b.State == BuildingState.Constructing)
            {
                continue;
            }

            BuildingDef def = Construction.DefOf(sim.Content, b);
            if (def.Levels[b.Level - 1].Amenity is not { } amenity)
            {
                continue;
            }

            (int width, int height) = Construction.FootprintOf(def, b.Rotation);
            long dx = x - (b.X + ((width - 1) / 2));
            long dy = y - (b.Y + ((height - 1) / 2));
            if ((dx * dx) + (dy * dy) <= (long)amenity.Radius * amenity.Radius)
            {
                service += amenity.Service;
                decor += amenity.Decor;
            }
        }

        return new AmenityPoints(service, decor + RoadDecor(sim, world, x, y));
    }

    // The decor of the best built road on the tile or on one of its four neighbours.
    private static int RoadDecor(Simulation sim, GameWorld world, int x, int y)
    {
        if (world.Tiles.BuiltRoadTiles == 0)
        {
            return 0;
        }

        RoadClass best = RoadClass.None;
        ReadOnlySpan<(int Dx, int Dy)> around = [(0, 0), (1, 0), (-1, 0), (0, 1), (0, -1)];
        foreach ((int dx, int dy) in around)
        {
            int tx = x + dx;
            int ty = y + dy;
            if ((uint)tx < (uint)world.Size && (uint)ty < (uint)world.Size && world.Tiles.GetBuiltRoad(tx, ty) > best)
            {
                best = world.Tiles.GetBuiltRoad(tx, ty);
            }
        }

        return BuiltRoads.DefOf(sim.Content, best)?.Decor ?? 0;
    }
}
