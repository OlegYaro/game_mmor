using Core.Content;
using Core.WorldGen;
using Core.WorldGen.Placement;

namespace Core.Tests.WorldGen;

/// <summary>
/// The regions of the vein mask of a world (P-93: listed biome at its height, no water or river, 4-connected) and the
/// vein centres in each, for the checks of the guarantee.
/// </summary>
internal sealed class VeinRegions
{
    private readonly int _size;
    private readonly int _threshold;

    public VeinRegions(WorldMap world, VeinParams v)
    {
        TerrainMap map = world.Terrain;
        _size = map.Size;
        _threshold = v.MinGuaranteedRegionTiles;
        int[] minHeight = new int[byte.MaxValue + 1];
        Array.Fill(minHeight, -1);
        foreach (VeinBiomeDef b in v.Biomes)
        {
            Assert.True(BiomeNames.TryParse(b.Biome, out Biome biome));
            minHeight[(int)biome] = b.MinHeight;
        }

        bool[] land = new bool[map.TileCount];
        for (int i = 0; i < land.Length; i++)
        {
            int b = (int)map.Biomes[i];
            land[i] = (map.Features[i] & (TileFeatures.Water | TileFeatures.River)) == 0 && minHeight[b] >= 0 && map.Heights[i] >= minHeight[b];
        }

        Regions = new MaskRegions(land, _size);
        Veins = new int[Regions.Count];
        foreach (Vein vein in world.Veins)
        {
            Veins[RegionOf(vein)]++;
        }
    }

    public MaskRegions Regions { get; }

    /// <summary>Vein centres per region.</summary>
    public int[] Veins { get; }

    /// <summary>Regions that the guarantee covers (at least the threshold of tiles; none when it is off).</summary>
    public IEnumerable<int> Large => Enumerable.Range(0, Regions.Count).Where(r => _threshold > 0 && Regions.Size(r) >= _threshold);

    public int RegionOf(Vein vein) => Regions.Labels[(vein.Y * _size) + vein.X];

    /// <summary>True when <paramref name="vein"/> could be a guaranteed one: the only vein of a large region.</summary>
    public bool IsGuaranteedCandidate(Vein vein)
    {
        int r = RegionOf(vein);
        return _threshold > 0 && Veins[r] == 1 && Regions.Size(r) >= _threshold;
    }
}
