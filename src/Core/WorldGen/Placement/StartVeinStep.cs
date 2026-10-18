using Core.Content;
using Core.Pathfinding;

namespace Core.WorldGen.Placement;

/// <summary>
/// Guaranteed veins near the start (M3, P-29; ADR 0006), run right after the start (step 7) and before the settlement
/// sites (step 8), so the chains that need ore and coal work on every map. For each guaranteed kind, in data order,
/// nothing is placed when a vein of that kind is centred within <c>radiusMax</c> of the start and is usable (a mine fits
/// on it and a walker reaches it from the start). Otherwise one vein of the kind is placed:
/// <list type="number">
/// <item>Candidate centres: open land without a node or a point of interest, reachable from the start, whose biome and
/// height match an entry of the guarantee's biome list, from <c>radiusMin</c> up to <c>radiusMax</c> tiles from the
/// start, then (second pass) up to <c>fallbackRadius</c>.</item>
/// <item>Order: pass, biome rank (the index of the first matching entry), then a per-tile hash under the step's
/// sub-seed (a seeded draw over the ring, so placed veins do not all sit on its inner edge), then the tile index.</item>
/// <item>The first candidate at least <c>minSpacing</c> from every vein whose disc (radius from a hash, ragged edge as in
/// <see cref="VeinStep"/>) holds <c>minTiles</c> free tiles and leaves room for a mine wins; its stock follows the
/// formula of <see cref="VeinStep"/>.</item>
/// </list>
/// When neither pass finds a place, a warning is recorded and the world has no vein of that kind near the start.
/// </summary>
/// <remarks>
/// <para>A placed vein takes only open tiles without a node or a point of interest: the trees, stones and berries stay
/// where they are, so the start's B1 counts still hold and nothing but the vein's own tiles changes. The step reads its
/// own salts only, so no other step's random sequence moves.</para>
/// <para>Reachability is a flood from the start over the four straight steps with the walking rules of
/// <see cref="PassabilityGrid"/> (land, a height difference of at most <see cref="PassabilityGrid.MaxClimb"/>; diagonal
/// steps never connect more), limited to the square that holds every tile a mine on a placed vein may use. A path that
/// leaves the square is not seen, which only makes the check stricter.</para>
/// </remarks>
internal static class StartVeinStep
{
    // Chunk y of the hash salts (the vein step uses -4, the resource step -3, the noise seeds -1).
    private const int SaltRow = -5;
    private const int OrderLayer = 0;
    private const int VeinLayer = 1;
    private const int EdgeLayer = 2;

    public static void Run(WorldMap world, ResourceParams p)
    {
        VeinParams v = p.Veins;
        VeinGuaranteeParams g = v.Guarantee;
        VeinStep.VeinKind[] kinds = [.. VeinStep.ParseKinds(p).Where(k => k.Guaranteed)];
        int[] rank = Ranks(g);
        if (kinds.Length == 0)
        {
            return;
        }

        TerrainMap map = world.Terrain;
        int size = map.Size;
        StartPoint start = world.Start;
        var reach = new Reach(map, start, g.FallbackRadius + v.RadiusMax + g.MineSide);
        HashSet<int> pois = [.. world.PointsOfInterest.Select(q => (q.Y * size) + q.X)];
        ulong orderSalt = WorldGenSeeds.Derive(map.Seed, WorldGenStep.StartVeins, OrderLayer, SaltRow);
        ulong veinSalt = WorldGenSeeds.Derive(map.Seed, WorldGenStep.StartVeins, VeinLayer, SaltRow);
        ulong edgeSalt = WorldGenSeeds.Derive(map.Seed, WorldGenStep.StartVeins, EdgeLayer, SaltRow);
        List<int> candidates = Candidates(world, g, rank, reach, pois, orderSalt);

        List<Vein> veins = [.. world.Veins];
        List<int> tiles = [];
        long max2 = (long)g.RadiusMax * g.RadiusMax;
        long spacing2 = (long)g.MinSpacing * g.MinSpacing;
        foreach (VeinStep.VeinKind kind in kinds)
        {
            if (veins.Exists(q => q.Kind == kind.Kind && PlacementOps.DistanceSquared(q.X, q.Y, start.X, start.Y) <= max2
                && HasMineSpot(world, q.Kind, q.X, q.Y, q.Radius, g.MineSide, reach)))
            {
                continue;
            }

            Vein? placed = null;
            foreach (int c in candidates)
            {
                int cx = c % size;
                int cy = c / size;
                if (world.ResourceKindArray[c] != ResourceKind.None
                    || veins.Exists(q => PlacementOps.DistanceSquared(q.X, q.Y, cx, cy) < spacing2))
                {
                    continue;
                }

                ulong vh = PlacementOps.Hash(veinSalt, ((long)c << 8) | (byte)kind.Kind);
                int radius = PlacementOps.InRange(vh >> 16, v.RadiusMin, v.RadiusMax);
                VeinStep.CollectTiles(size, cx, cy, radius, edgeSalt, v.EdgeJitterPermille, Free, tiles);
                if (tiles.Count < v.MinTiles)
                {
                    continue;
                }

                Vein vein = VeinStep.Fill(world, kind, vh, cx, cy, radius, tiles, guaranteed: true);
                if (HasMineSpot(world, kind.Kind, cx, cy, radius, g.MineSide, reach))
                {
                    placed = vein;
                    break;
                }

                foreach (int t in tiles)
                {
                    world.ResourceKindArray[t] = ResourceKind.None;
                    world.ResourceAmountArray[t] = 0;
                }
            }

            if (placed is Vein added)
            {
                veins.Add(added);
            }
            else
            {
                world.WarningList.Add(
                    $"Start veins: no place for a guaranteed {WorldNames.VeinName(kind.Kind)} vein within {g.FallbackRadius} tiles of the start ({start.X}, {start.Y}).");
            }
        }

        veins.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
        world.Veins = veins;

        // Open land without a node or a point of interest.
        bool Free(int i) => world.ResourceKindArray[i] == ResourceKind.None
            && (map.FeatureArray[i] & (TileFeatures.Water | TileFeatures.River)) == 0
            && !pois.Contains(i);
    }

    /// <summary>
    /// True when a <paramref name="side"/> square that a walker from the start reaches holds a tile of the vein of
    /// <paramref name="kind"/> centred at (<paramref name="cx"/>, <paramref name="cy"/>) and is fit for a mine: open land of
    /// one height whose tiles are all of that kind or without a node.
    /// </summary>
    private static bool HasMineSpot(WorldMap world, ResourceKind kind, int cx, int cy, int radius, int side, Reach reach)
    {
        TerrainMap map = world.Terrain;
        int size = map.Size;
        for (int y0 = Math.Max(0, cy - radius - side + 1); y0 <= Math.Min(size - side, cy + radius); y0++)
        {
            for (int x0 = Math.Max(0, cx - radius - side + 1); x0 <= Math.Min(size - side, cx + radius); x0++)
            {
                if (reach.Contains(x0, y0) && IsMineSpot(world, kind, x0, y0, side))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsMineSpot(WorldMap world, ResourceKind kind, int x0, int y0, int side)
    {
        TerrainMap map = world.Terrain;
        int size = map.Size;
        byte height = map.HeightArray[(y0 * size) + x0];
        bool onVein = false;
        for (int y = y0; y < y0 + side; y++)
        {
            for (int x = x0; x < x0 + side; x++)
            {
                int i = (y * size) + x;
                ResourceKind node = world.ResourceKindArray[i];
                if ((map.FeatureArray[i] & (TileFeatures.Water | TileFeatures.River)) != 0 || map.HeightArray[i] != height
                    || (node != ResourceKind.None && node != kind))
                {
                    return false;
                }

                onVein |= node == kind;
            }
        }

        return onVein;
    }

    // Candidate centres in the order they are tried (see the class summary).
    private static List<int> Candidates(WorldMap world, VeinGuaranteeParams g, int[] rank, Reach reach, HashSet<int> pois, ulong orderSalt)
    {
        TerrainMap map = world.Terrain;
        int size = map.Size;
        StartPoint s = world.Start;
        long min2 = (long)g.RadiusMin * g.RadiusMin;
        long max2 = (long)g.RadiusMax * g.RadiusMax;
        long fallback2 = (long)g.FallbackRadius * g.FallbackRadius;
        List<(int Pass, int Rank, ulong Hash, int Index)> keyed = [];
        for (int y = Math.Max(0, s.Y - g.FallbackRadius); y <= Math.Min(size - 1, s.Y + g.FallbackRadius); y++)
        {
            for (int x = Math.Max(0, s.X - g.FallbackRadius); x <= Math.Min(size - 1, s.X + g.FallbackRadius); x++)
            {
                long d2 = PlacementOps.DistanceSquared(s.X, s.Y, x, y);
                int i = (y * size) + x;
                int r = rank[((int)map.BiomeArray[i] * (TerrainMap.MaxHeight + 1)) + map.HeightArray[i]];
                if (d2 < min2 || d2 > fallback2 || r < 0 || !reach.Contains(x, y) || pois.Contains(i)
                    || world.ResourceKindArray[i] != ResourceKind.None || (map.FeatureArray[i] & TileFeatures.River) != 0)
                {
                    continue;
                }

                keyed.Add((d2 <= max2 ? 0 : 1, r, PlacementOps.Hash(orderSalt, i), i));
            }
        }

        keyed.Sort();
        return [.. keyed.Select(k => k.Index)];
    }

    // Rank per (biome, height): the index of the first entry of the list the tile matches, -1 for none.
    private static int[] Ranks(VeinGuaranteeParams g)
    {
        int heights = TerrainMap.MaxHeight + 1;
        int[] rank = new int[(BiomeNames.Generated.Count + 1) * heights];
        Array.Fill(rank, -1);
        for (int e = 0; e < g.Biomes.Count; e++)
        {
            VeinGuaranteeBiomeDef entry = g.Biomes[e];
            if (!BiomeNames.TryParse(entry.Biome, out Biome biome) || biome is Biome.None or Biome.Water)
            {
                throw new ArgumentException($"Guaranteed veins list '{entry.Biome}', which is not a land biome.", nameof(g));
            }

            for (int h = entry.MinHeight; h < heights; h++)
            {
                int k = ((int)biome * heights) + h;
                rank[k] = rank[k] < 0 ? e : rank[k];
            }
        }

        return rank;
    }

    /// <summary>Tiles a walker from the start reaches inside the square of a given reach around it.</summary>
    private sealed class Reach
    {
        private readonly int _x0;
        private readonly int _y0;
        private readonly int _width;
        private readonly int _height;
        private readonly bool[] _reached;

        public Reach(TerrainMap map, StartPoint start, int reach)
        {
            int size = map.Size;
            _x0 = Math.Max(0, start.X - reach);
            _y0 = Math.Max(0, start.Y - reach);
            int x1 = Math.Min(size - 1, start.X + reach);
            int y1 = Math.Min(size - 1, start.Y + reach);
            _width = x1 - _x0 + 1;
            _height = y1 - _y0 + 1;
            _reached = new bool[_width * _height];
            if (IsLand(map, start.X, start.Y))
            {
                Flood(map, start, x1, y1);
            }
        }

        public bool Contains(int x, int y)
        {
            int lx = x - _x0;
            int ly = y - _y0;
            return (uint)lx < (uint)_width && (uint)ly < (uint)_height && _reached[(ly * _width) + lx];
        }

        private static bool IsLand(TerrainMap map, int x, int y) => (map.FeatureArray[(y * map.Size) + x] & TileFeatures.Water) == 0;

        private void Flood(TerrainMap map, StartPoint start, int x1, int y1)
        {
            int size = map.Size;
            ReadOnlySpan<int> dx = [1, 0, -1, 0];
            ReadOnlySpan<int> dy = [0, 1, 0, -1];
            var queue = new Queue<(int X, int Y)>();
            _reached[((start.Y - _y0) * _width) + start.X - _x0] = true;
            queue.Enqueue((start.X, start.Y));
            while (queue.Count > 0)
            {
                (int x, int y) = queue.Dequeue();
                int height = map.HeightArray[(y * size) + x];
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + dx[d];
                    int ny = y + dy[d];
                    if (nx < _x0 || ny < _y0 || nx > x1 || ny > y1)
                    {
                        continue;
                    }

                    int local = ((ny - _y0) * _width) + nx - _x0;
                    if (!_reached[local] && IsLand(map, nx, ny)
                        && Math.Abs(map.HeightArray[(ny * size) + nx] - height) <= PassabilityGrid.MaxClimb)
                    {
                        _reached[local] = true;
                        queue.Enqueue((nx, ny));
                    }
                }
            }
        }
    }
}
