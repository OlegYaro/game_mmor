using Core.Content;
using Core.Determinism;

namespace Core.WorldGen.Placement;

/// <summary>
/// Ore veins (P-21; coal veins too up to generator v5), run after the resource nodes (step 5) and before the points of interest (step 6). Like
/// <see cref="PoiStep"/>: one candidate per square cell (a jittered grid point from a per-cell hash) whose tile lies in
/// the biome mask and wins the biome's chance roll; the candidates are shuffled with the step's seeded stream and
/// accepted greedily when no accepted vein lies closer than the minimum spacing and the vein's disc holds enough mask
/// tiles. A vein replaces the resource nodes on its tiles.
/// </summary>
/// <remarks>
/// Everything about a vein except whether it is accepted (kind, radius, stock, ragged edge) comes from hashes of its cell
/// and tiles, so rejecting one candidate never changes another vein. The vein's whole stock is rolled from its kind's
/// range (<see cref="VeinKindDef.StockMin"/>–<see cref="VeinKindDef.StockMax"/>), split over its tiles in row-major
/// order: every tile gets the quotient, the first <c>stock % tiles</c> tiles one more.
/// </remarks>
internal static class VeinStep
{
    // Chunk y of the hash salts (the resource step uses -3 and the noise seeds -1).
    private const int SaltRow = -4;
    private const int CellLayer = 0;
    private const int VeinLayer = 1;
    private const int EdgeLayer = 2;

    public static void Run(WorldMap world, ResourceParams p)
    {
        VeinParams v = p.Veins;
        VeinKind[] kinds = ParseKinds(v);
        int totalWeight = kinds.Sum(k => k.Weight);
        int[] chance = ResourceStep.BiomeTable(v.Biomes, b => b.Biome, b => b.ChancePermille, "Veins");
        int[] minHeight = ResourceStep.BiomeTable(v.Biomes, b => b.Biome, b => b.MinHeight, "Veins");
        if (kinds.Length == 0)
        {
            return;
        }

        TerrainMap map = world.Terrain;
        int size = map.Size;
        ulong cellSalt = WorldGenSeeds.Derive(map.Seed, WorldGenStep.Veins, CellLayer, SaltRow);
        ulong veinSalt = WorldGenSeeds.Derive(map.Seed, WorldGenStep.Veins, VeinLayer, SaltRow);
        ulong edgeSalt = WorldGenSeeds.Derive(map.Seed, WorldGenStep.Veins, EdgeLayer, SaltRow);

        // Candidates: one jittered point per cell, in the mask and below its biome's chance.
        int cell = v.CellSize;
        int cells = (size + cell - 1) / cell;
        List<int> candidates = [];
        for (int c = 0; c < cells * cells; c++)
        {
            ulong h = PlacementOps.Hash(cellSalt, c);
            int x = ((c % cells) * cell) + (int)(h % (ulong)cell);
            int y = ((c / cells) * cell) + (int)((h >> 20) % (ulong)cell);
            if (x < size && y < size && InMask((y * size) + x) && PlacementOps.Permille(h) < chance[(int)map.BiomeArray[(y * size) + x]])
            {
                candidates.Add(c);
            }
        }

        Xoshiro256StarStar rng = WorldGenSeeds.CreateRng(map.Seed, WorldGenStep.Veins);
        PlacementOps.Shuffle(candidates, rng);
        var grid = new SpacingGrid(size, v.MinSpacing);
        List<Vein> placed = [];
        List<int> tiles = [];
        foreach (int c in candidates)
        {
            ulong h = PlacementOps.Hash(cellSalt, c);
            int cx = ((c % cells) * cell) + (int)(h % (ulong)cell);
            int cy = ((c / cells) * cell) + (int)((h >> 20) % (ulong)cell);
            if (!grid.IsFar(cx, cy, v.MinSpacing))
            {
                continue;
            }

            ulong vh = PlacementOps.Hash(veinSalt, c);
            int radius = PlacementOps.InRange(vh >> 16, v.RadiusMin, v.RadiusMax);
            CollectTiles(size, cx, cy, radius, edgeSalt, v.EdgeJitterPermille, InMask, tiles);
            if (tiles.Count < v.MinTiles)
            {
                continue;
            }

            VeinKind kind = kinds[PickKind(kinds, PlacementOps.InRange(vh, 0, totalWeight - 1))];
            grid.Add(cx, cy);
            placed.Add(Fill(world, kind, vh, cx, cy, radius, tiles));
        }

        placed.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
        world.Veins = placed;

        // Open land of a listed biome at its height that is not already part of a vein.
        bool InMask(int i)
        {
            int b = (int)map.BiomeArray[i];
            return (map.FeatureArray[i] & (TileFeatures.Water | TileFeatures.River)) == 0
                && minHeight[b] >= 0 && map.HeightArray[i] >= minHeight[b]
                && !WorldNames.IsVein(world.ResourceKindArray[i]);
        }
    }

    /// <summary>
    /// Mask tiles of the disc in row-major order into <paramref name="tiles"/>; tiles of the outer ring are left out
    /// when their hash under <paramref name="edgeSalt"/> falls below <paramref name="edgeJitterPermille"/> (ragged edge).
    /// </summary>
    private static void CollectTiles(int size, int cx, int cy, int radius, ulong edgeSalt, int edgeJitterPermille, Func<int, bool> inMask, List<int> tiles)
    {
        tiles.Clear();
        long inner2 = (long)(radius - 1) * (radius - 1);
        int[] halfWidths = PlacementOps.DiscHalfWidths(radius);
        for (int dy = -radius; dy <= radius; dy++)
        {
            int y = cy + dy;
            if ((uint)y >= (uint)size)
            {
                continue;
            }

            int w = halfWidths[dy + radius];
            for (int x = Math.Max(0, cx - w); x <= Math.Min(size - 1, cx + w); x++)
            {
                int i = (y * size) + x;
                bool ragged = PlacementOps.DistanceSquared(cx, cy, x, y) > inner2
                    && PlacementOps.Permille(PlacementOps.Hash(edgeSalt, i)) < edgeJitterPermille;
                if (!ragged && inMask(i))
                {
                    tiles.Add(i);
                }
            }
        }
    }

    /// <summary>
    /// Writes a vein of <paramref name="kind"/> on <paramref name="tiles"/>: its stock comes from bits 32+ of
    /// <paramref name="hash"/> and is split evenly in the tiles' order (the first <c>stock % tiles</c> get one more).
    /// </summary>
    private static Vein Fill(WorldMap world, VeinKind kind, ulong hash, int cx, int cy, int radius, List<int> tiles)
    {
        int stock = PlacementOps.InRange(hash >> 32, kind.StockMin, kind.StockMax);
        int share = stock / tiles.Count;
        int extra = stock % tiles.Count;
        for (int t = 0; t < tiles.Count; t++)
        {
            world.ResourceKindArray[tiles[t]] = kind.Kind;
            world.ResourceAmountArray[tiles[t]] = (ushort)(share + (t < extra ? 1 : 0));
        }

        return new Vein(kind.Kind, cx, cy, radius, tiles.Count, stock);
    }

    /// <summary>The vein kinds of the data, checked. Fails loudly on data the content checks would reject: unknown kinds, or stocks that do not fit a vein's tiles.</summary>
    private static VeinKind[] ParseKinds(VeinParams v)
    {
        int side = (2 * v.RadiusMax) + 1;
        return v.Kinds
            .Select(k => WorldNames.TryParseVein(k.Kind, out ResourceKind kind) && k.Weight > 0
                && k.StockMin <= k.StockMax && k.StockMax <= ushort.MaxValue && k.StockMin >= side * side
                    ? new VeinKind(kind, k.Weight, k.StockMin, k.StockMax)
                    : throw new ArgumentException(
                        $"Vein kind '{k.Kind}' with weight {k.Weight} and stock {k.StockMin}–{k.StockMax} is not valid.", nameof(v)))
            .ToArray();
    }

    private static int PickKind(VeinKind[] kinds, int roll)
    {
        int k = 0;
        while (k < kinds.Length - 1 && roll >= kinds[k].Weight)
        {
            roll -= kinds[k].Weight;
            k++;
        }

        return k;
    }

    private readonly record struct VeinKind(ResourceKind Kind, int Weight, int StockMin, int StockMax);
}
