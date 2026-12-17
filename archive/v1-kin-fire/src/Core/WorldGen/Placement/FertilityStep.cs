using Core.Content;
using Core.WorldGen.Noise;
using Core.WorldGen.Terrain;

namespace Core.WorldGen.Placement;

/// <summary>
/// Step 3a, wave 3а.5 (A1-25 «Угодья», generator v9): the layer of good land (<see cref="FertilityParams"/>). Runs after every other step
/// and reads only the terrain, so the resources, the start and the settlement sites stay as they were.
/// </summary>
internal static class FertilityStep
{
    // The noise's layer of the step (FastNoiseLite seed; one noise only).
    private const int NoiseLayer = 0;

    private static readonly (int Dx, int Dy)[] _steps = [(1, 0), (0, 1), (-1, 0), (0, -1)];

    /// <summary>Fills <see cref="WorldMap.GoodLandArray"/> of <paramref name="world"/>; nothing without <paramref name="p"/>.</summary>
    /// <exception cref="ArgumentException">A biome name is unknown.</exception>
    public static void Run(WorldMap world, FertilityParams? p)
    {
        if (p is null || p.GoodPermille == 0)
        {
            return;
        }

        TerrainMap map = world.Terrain;
        bool[] biomes = new bool[BiomeNames.Generated.Count + 1];
        foreach (string name in p.Biomes)
        {
            if (!BiomeNames.TryParse(name, out Biome biome))
            {
                throw new ArgumentException($"Fertility: unknown biome '{name}'.", nameof(p));
            }

            biomes[(int)biome] = true;
        }

        int size = map.Size;
        int count = map.TileCount;
        bool[] eligible = new bool[count];
        for (int i = 0; i < count; i++)
        {
            bool wet = (map.FeatureArray[i] & (TileFeatures.Water | TileFeatures.River)) != 0;
            eligible[i] = !wet && (int)map.BiomeArray[i] < biomes.Length && biomes[(int)map.BiomeArray[i]];
        }

        int[] nearRiver = RiverDistance(map, p.RiverTiles);
        var noise = new FastNoiseLite(WorldGenSeeds.NoiseSeed(map.Seed, WorldGenStep.Fertility, NoiseLayer));
        noise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
        noise.SetFrequency(1f / p.Wavelength);
        noise.SetFractalType(FastNoiseLite.FractalType.FBm);
        noise.SetFractalOctaves(p.Octaves);
        int bonus = (int)(65535L * p.RiverBonusPermille / 1000);
        int[] value = new int[count];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int i = (y * size) + x;
                if (eligible[i])
                {
                    // Low values rank first and become good land; the river lowers them.
                    value[i] = GridOps.UnitToFixed16((noise.GetNoise((double)x, y) * 0.5) + 0.5) - (nearRiver[i] >= 0 ? bonus : 0);
                }
            }
        }

        ushort[] rank = new ushort[count];
        GridOps.RankPermille(value, eligible, rank);
        for (int i = 0; i < count; i++)
        {
            world.GoodLandArray[i] = eligible[i] && rank[i] < p.GoodPermille;
        }
    }

    // Steps (4-connected) from the nearest river tile, up to `tiles`; -1 farther or without rivers.
    private static int[] RiverDistance(TerrainMap map, int tiles)
    {
        int size = map.Size;
        int[] distance = new int[map.TileCount];
        Array.Fill(distance, -1);
        if (tiles <= 0)
        {
            return distance;
        }

        var queue = new Queue<int>();
        for (int i = 0; i < distance.Length; i++)
        {
            if ((map.FeatureArray[i] & TileFeatures.River) != 0)
            {
                distance[i] = 0;
                queue.Enqueue(i);
            }
        }

        while (queue.Count > 0)
        {
            int i = queue.Dequeue();
            if (distance[i] >= tiles)
            {
                continue;
            }

            int x = i % size;
            int y = i / size;
            foreach ((int dx, int dy) in _steps)
            {
                int nx = x + dx;
                int ny = y + dy;
                if ((uint)nx < (uint)size && (uint)ny < (uint)size && distance[(ny * size) + nx] < 0)
                {
                    distance[(ny * size) + nx] = distance[i] + 1;
                    queue.Enqueue((ny * size) + nx);
                }
            }
        }

        return distance;
    }
}
