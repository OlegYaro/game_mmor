using Core.Content;
using Core.Determinism;

namespace Core.WorldGen.Placement;

/// <summary>
/// Ore veins (P-21; coal veins too up to generator v5), run after the resource nodes (step 5) and before the points of interest (step 6). Like
/// <see cref="PoiStep"/>: one candidate per square cell (a jittered grid point from a per-cell hash) whose tile lies in
/// the biome mask and wins the biome's chance roll; the candidates are shuffled with the step's seeded stream and
/// accepted greedily when no accepted vein lies closer than the minimum spacing and the vein's disc holds enough mask
/// tiles. A vein replaces the resource nodes on its tiles. Then every large region of the mask that got no vein gets one
/// (the guarantee, P-93), closer to the other veins if it must; the veins of the main pass never change for it.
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
    private const int GuaranteedVeinLayer = 3;
    private const int GuaranteedPickLayer = 4;
    private const int StartVeinLayer = 5;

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

        if (v.MinGuaranteedRegionTiles > 0)
        {
            PlaceGuaranteed();
        }

        placed.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
        world.Veins = placed;

        // Open land of a listed biome at its height that is not already part of a vein.
        bool InMask(int i) => InLand(i) && !WorldNames.IsVein(world.ResourceKindArray[i]);

        // Land of a listed biome at its height, without water or a river: the regions of the guarantee.
        bool InLand(int i)
        {
            int b = (int)map.BiomeArray[i];
            return (map.FeatureArray[i] & (TileFeatures.Water | TileFeatures.River)) == 0
                && minHeight[b] >= 0 && map.HeightArray[i] >= minHeight[b];
        }

        // The guarantee (P-93): every 4-connected region of the land with at least MinGuaranteedRegionTiles tiles and no
        // vein centre gets one vein, after the main pass, so the veins of that pass stay as they are. Regions go in
        // row-major order of their first tile; the vein's kind, radius and stock come from a hash of that tile, its centre
        // is the open tile of the region that ranks first by (keeps MinSpacing, else GuaranteedMinSpacing; most open
        // tiles in its disc; per-tile hash; tile index) and gives a disc of at least MinTiles. A region without such a
        // tile stays without a vein.
        void PlaceGuaranteed()
        {
            ulong regionSalt = WorldGenSeeds.Derive(map.Seed, WorldGenStep.Veins, GuaranteedVeinLayer, SaltRow);
            ulong pickSalt = WorldGenSeeds.Derive(map.Seed, WorldGenStep.Veins, GuaranteedPickLayer, SaltRow);
            bool[] land = new bool[map.TileCount];
            for (int i = 0; i < land.Length; i++)
            {
                land[i] = InLand(i);
            }

            var regions = new MaskRegions(land, size);
            bool[] served = new bool[regions.Count];
            foreach (Vein q in placed)
            {
                served[regions.Labels[(q.Y * size) + q.X]] = true;
            }

            List<int> owed = [.. Enumerable.Range(0, regions.Count).Where(r => !served[r] && regions.Size(r) >= v.MinGuaranteedRegionTiles)];
            if (owed.Count == 0)
            {
                return;
            }

            // The land minus the veins of the main pass, counted once for all regions: a guaranteed vein keeps more than
            // 2 * radiusMax from the others, so its tiles never fall in a later disc.
            for (int i = 0; i < land.Length; i++)
            {
                land[i] = land[i] && !WorldNames.IsVein(world.ResourceKindArray[i]);
            }

            var open = new DiscCounter(land, size);
            List<Pick> ranked = [];
            foreach (int r in owed)
            {
                int start = regions.Start(r);
                ulong vh = PlacementOps.Hash(regionSalt, regions.Tiles[start]);
                int radius = PlacementOps.InRange(vh >> 16, v.RadiusMin, v.RadiusMax);
                int[] halfWidths = PlacementOps.DiscHalfWidths(radius);
                int area = open.Area(size / 2, size / 2, halfWidths);

                // The best centre in one linear scan. Only when the ragged edge leaves its disc short of MinTiles are the
                // other candidates ranked (a second scan and a sort) and tried in order.
                Pick best = Scan(start, regions.Size(r), area, halfWidths, null);
                if (best.Tier == int.MaxValue || TryPlace(best.Tile, vh, radius))
                {
                    continue;
                }

                ranked.Clear();
                Scan(start, regions.Size(r), area, halfWidths, ranked);
                ranked.Sort();
                foreach (Pick pick in ranked)
                {
                    if (pick.Tile != best.Tile && TryPlace(pick.Tile, vh, radius))
                    {
                        break;
                    }
                }
            }

            // Candidate centres of a region: open tiles whose disc holds MinTiles open tiles and that keep MinSpacing
            // (tier 0) or at least GuaranteedMinSpacing (tier 1) from every vein. Returns the first by Pick order and
            // adds them all to `into` when given.
            Pick Scan(int start, int count, int area, int[] halfWidths, List<Pick>? into)
            {
                Pick best = new(int.MaxValue, 0, 0, 0);
                for (int k = start; k < start + count; k++)
                {
                    int t = regions.Tiles[k];
                    int x = t % size;
                    int y = t / size;
                    int openTiles = open.Count(x, y, halfWidths);
                    if (openTiles < v.MinTiles || !InMask(t))
                    {
                        continue;
                    }

                    int tier = grid.IsFar(x, y, v.MinSpacing) ? 0 : grid.IsFar(x, y, v.GuaranteedMinSpacing) ? 1 : -1;
                    if (tier < 0)
                    {
                        continue;
                    }

                    var pick = new Pick(tier, area - openTiles, PlacementOps.Hash(pickSalt, t), t);
                    into?.Add(pick);
                    if (pick.CompareTo(best) < 0)
                    {
                        best = pick;
                    }
                }

                return best;
            }

            // Writes the region's vein centred on tile t when its disc holds MinTiles open tiles.
            bool TryPlace(int t, ulong vh, int radius)
            {
                int x = t % size;
                int y = t / size;
                CollectTiles(size, x, y, radius, edgeSalt, v.EdgeJitterPermille, InMask, tiles);
                if (tiles.Count < v.MinTiles)
                {
                    return false;
                }

                VeinKind kind = kinds[PickKind(kinds, PlacementOps.InRange(vh, 0, totalWeight - 1))];
                grid.Add(x, y);
                placed.Add(Fill(world, kind, vh, x, y, radius, tiles));
                return true;
            }
        }
    }

    /// <summary>
    /// The start guarantee (generator v8, wave 1b, SIM-009): on a map at least <see cref="VeinParams.StartMinMapSize"/> wide,
    /// when no vein centre lies within <see cref="VeinParams.StartRadius"/> tiles (straight line) of the start, one more vein is
    /// placed on the open vein land (the main pass's mask: a listed biome at its height, no water, river or vein) whose centre
    /// is nearest to the start, keeps <see cref="VeinParams.StartClearance"/> from the start and every settlement site's centre,
    /// <see cref="VeinParams.GuaranteedMinSpacing"/> from every vein, has no point of interest in its disc and whose ragged disc
    /// keeps at least <see cref="VeinParams.MinTiles"/> open tiles; centres beyond the radius (up to three radii) count only when
    /// none within it qualifies (the nearest then, a warning is recorded). Ties go to the per-tile hash, then the tile index. Its kind, radius and stock come from a hash of the start tile. Runs last, after the
    /// settlement sites, so nothing placed before it moves; it replaces the resource nodes on its tiles.
    /// </summary>
    public static void PlaceNearStart(WorldMap world, ResourceParams p, int siteSize)
    {
        VeinParams v = p.Veins;
        TerrainMap map = world.Terrain;
        int size = map.Size;
        VeinKind[] kinds = ParseKinds(v);
        if (v.StartRadius <= 0 || size < v.StartMinMapSize || kinds.Length == 0)
        {
            return;
        }

        StartPoint start = world.Start;
        long radius2 = (long)v.StartRadius * v.StartRadius;
        if (world.Veins.Any(q => PlacementOps.DistanceSquared(q.X, q.Y, start.X, start.Y) <= radius2))
        {
            return;
        }

        bool[] open = OpenVeinLand(world, v);
        bool[] poiMask = new bool[map.TileCount];
        foreach (PointOfInterest poi in world.PointsOfInterest)
        {
            poiMask[(poi.Y * size) + poi.X] = true;
        }

        ulong veinSalt = WorldGenSeeds.Derive(map.Seed, WorldGenStep.Veins, StartVeinLayer, SaltRow);
        ulong edgeSalt = WorldGenSeeds.Derive(map.Seed, WorldGenStep.Veins, EdgeLayer, SaltRow);
        ulong vh = PlacementOps.Hash(veinSalt, (start.Y * size) + start.X);
        int veinRadius = PlacementOps.InRange(vh >> 16, v.RadiusMin, v.RadiusMax);
        int[] halfWidths = PlacementOps.DiscHalfWidths(veinRadius);
        var openCount = new DiscCounter(open, size);
        var pois = new DiscCounter(poiMask, size);
        long clearance2 = (long)v.StartClearance * v.StartClearance;
        long guaranteed2 = (long)Math.Min(v.MinSpacing, v.GuaranteedMinSpacing) * Math.Min(v.MinSpacing, v.GuaranteedMinSpacing);
        long siteClearance2 = clearance2 + ((long)siteSize * siteSize / 4);

        // Candidates nearest to the start first, then by the per-tile hash and the tile index; the first whose ragged disc keeps
        // MinTiles open tiles wins.
        List<(long Distance, ulong Roll, int Tile)> ranked = [];
        for (int t = 0; t < open.Length; t++)
        {
            if (!open[t])
            {
                continue;
            }

            int x = t % size;
            int y = t / size;
            long d = PlacementOps.DistanceSquared(x, y, start.X, start.Y);
            if (d < clearance2 || d > 9 * radius2 || openCount.Count(x, y, halfWidths) < v.MinTiles || pois.Count(x, y, halfWidths) > 0
                || world.Veins.Any(q => PlacementOps.DistanceSquared(q.X, q.Y, x, y) < guaranteed2)
                || world.SettlementSites.Any(site => PlacementOps.DistanceSquared(x, y, site.X, site.Y) < siteClearance2))
            {
                continue;
            }

            ranked.Add((d, PlacementOps.Hash(veinSalt, t), t));
        }

        ranked.Sort();
        List<int> tiles = [];
        int best = -1;
        foreach ((long _, ulong _, int t) in ranked)
        {
            CollectTiles(size, t % size, t / size, veinRadius, edgeSalt, v.EdgeJitterPermille, i => open[i], tiles);
            if (tiles.Count >= v.MinTiles)
            {
                best = t;
                break;
            }
        }

        if (best < 0)
        {
            world.WarningList.Add("Veins: no vein land for a vein near the start (v8 guarantee).");
            return;
        }

        int totalWeight = kinds.Sum(k => k.Weight);
        VeinKind kind = kinds[PickKind(kinds, PlacementOps.InRange(vh, 0, totalWeight - 1))];
        List<Vein> placed = [.. world.Veins, Fill(world, kind, vh, best % size, best / size, veinRadius, tiles)];
        placed.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
        world.Veins = placed;
    }

    /// <summary>
    /// The open vein land (v8): tiles of a listed biome at its height, without water, a river or a vein — the main pass's mask.
    /// </summary>
    internal static bool[] OpenVeinLand(WorldMap world, VeinParams v)
    {
        TerrainMap map = world.Terrain;
        int[] minHeight = ResourceStep.BiomeTable(v.Biomes, b => b.Biome, b => b.MinHeight, "Veins");
        bool[] open = new bool[map.TileCount];
        for (int i = 0; i < open.Length; i++)
        {
            int b = (int)map.BiomeArray[i];
            open[i] = (map.FeatureArray[i] & (TileFeatures.Water | TileFeatures.River)) == 0 && minHeight[b] >= 0 && map.HeightArray[i] >= minHeight[b]
                && !WorldNames.IsVein(world.ResourceKindArray[i]);
        }

        return open;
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

    /// <summary>
    /// A candidate centre of a guaranteed vein, ordered by spacing tier (0 keeps minSpacing), then by tiles of its disc
    /// that are off the map or not open, then by its roll, then by tile index (unique, so the order is total).
    /// </summary>
    private readonly record struct Pick(int Tier, int Closed, ulong Roll, int Tile) : IComparable<Pick>
    {
        public int CompareTo(Pick other) =>
            Tier != other.Tier ? Tier.CompareTo(other.Tier)
            : Closed != other.Closed ? Closed.CompareTo(other.Closed)
            : Roll != other.Roll ? Roll.CompareTo(other.Roll)
            : Tile.CompareTo(other.Tile);
    }
}
