using Core.Content;
using Core.Entities;
using Core.Sim;
using Core.Tiles;

namespace Core.Buildings;

/// <summary>Service and decor points that reach a tile (<see cref="Amenities.At"/>).</summary>
/// <param name="Service">Service points: water, goods.</param>
/// <param name="Decor">Decor points: a well-kept place, a good road.</param>
public readonly record struct AmenityPoints(int Service, int Decor);

/// <summary>A finished building with an amenity (<see cref="Amenities.Sources"/>).</summary>
/// <param name="X">Column of its footprint's middle tile.</param>
/// <param name="Y">Row of its footprint's middle tile.</param>
/// <param name="RadiusSquared">The square of the radius it reaches.</param>
/// <param name="Service">Its service points.</param>
/// <param name="Decor">Its decor points.</param>
public readonly record struct AmenitySource(int X, int Y, long RadiusSquared, int Service, int Decor);

/// <summary>
/// Step 3a (A1-18, A1-19): what the town gives a house besides its walls — the well, the market (<see cref="AmenityDef"/> of a finished
/// level) and the road by its door (<see cref="BuiltRoadDef.Decor"/>): the points as the data give them. «Достаток» (A1-09, wave 3а.3,
/// <see cref="Economy.Prosperity"/>) weighs them at the houses (<see cref="ForBuilding"/>).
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

    /// <summary>
    /// Step 3a, wave 3а.3 (A1-09): the points a building gets — the amenities whose radius reaches its footprint's middle tile, plus the
    /// decor of the best road the player built on the ring of tiles around its footprint (a house by a paved street). <paramref name="sources"/>
    /// are <see cref="Sources"/> of the same moment (read once for many buildings).
    /// </summary>
    public static AmenityPoints ForBuilding(Simulation sim, IReadOnlyList<AmenitySource> sources, Building building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(sources);
        if (sim.World is not { } world)
        {
            return default;
        }

        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, building), building.Rotation);
        int mx = building.X + ((width - 1) / 2);
        int my = building.Y + ((height - 1) / 2);
        int service = 0;
        int decor = 0;
        foreach (AmenitySource source in sources)
        {
            long dx = mx - source.X;
            long dy = my - source.Y;
            if ((dx * dx) + (dy * dy) <= source.RadiusSquared)
            {
                service += source.Service;
                decor += source.Decor;
            }
        }

        RoadClass best = world.Tiles.BuiltRoadTiles == 0 ? RoadClass.None : BestAround(world, building.X, building.Y, width, height, built: true);
        return new AmenityPoints(service, decor + (BuiltRoads.DefOf(sim.Content, best)?.Decor ?? 0));
    }

    /// <summary>The finished buildings of the player whose level has an amenity: its middle tile, squared radius and points, in entity order.</summary>
    public static IReadOnlyList<AmenitySource> Sources(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return [];
        }

        var sources = new List<AmenitySource>();
        foreach (Building b in world.Buildings.Values)
        {
            if (b.Settlement != Building.PlayerSettlement || b.State == BuildingState.Constructing)
            {
                continue;
            }

            BuildingDef def = Construction.DefOf(sim.Content, b);
            if (def.Levels[b.Level - 1].Amenity is { } amenity)
            {
                (int width, int height) = Construction.FootprintOf(def, b.Rotation);
                sources.Add(new AmenitySource(b.X + ((width - 1) / 2), b.Y + ((height - 1) / 2), (long)amenity.Radius * amenity.Radius, amenity.Service, amenity.Decor));
            }
        }

        return sources;
    }

    /// <summary>
    /// The best road class on the ring of tiles right around the footprint at (<paramref name="x"/>, <paramref name="y"/>): the built roads
    /// only, or with <paramref name="built"/> false the class of the tile (the better of trodden and built).
    /// </summary>
    public static RoadClass BestAround(GameWorld world, int x, int y, int width, int height, bool built)
    {
        ArgumentNullException.ThrowIfNull(world);
        RoadClass best = RoadClass.None;
        for (int ty = y - 1; ty <= y + height; ty++)
        {
            for (int tx = x - 1; tx <= x + width; tx++)
            {
                bool ring = tx == x - 1 || tx == x + width || ty == y - 1 || ty == y + height;
                if (!ring || (uint)tx >= (uint)world.Size || (uint)ty >= (uint)world.Size)
                {
                    continue;
                }

                RoadClass here = built ? world.Tiles.GetBuiltRoad(tx, ty) : world.Tiles.GetRoadClass(tx, ty);
                best = here > best ? here : best;
            }
        }

        return best;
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
