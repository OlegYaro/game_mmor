using Core.Content;
using Core.WorldGen;

namespace Core.Tests.WorldGen;

/// <summary>Checks of the placement steps (ADR 0006 steps 5–8) that must hold on every generated world.</summary>
internal static class WorldInvariants
{
    /// <summary>
    /// The fixed FR-WORLD-09 distance, independent of the data (which must not go below it): 120 tiles of the former
    /// 64×32 grid, 240 tiles of the 32×16 grid (P-07).
    /// </summary>
    public const int EvilMinStartDistance = 240;

    public static void AssertAll(WorldMap world, WorldGenParamsDef p)
    {
        ResourcesOnlyOnOpenLandWithStock(world, p.Resources);
        ResourcesRespectTheirBiomes(world, p.Resources);
        VeinsAreValid(world, p.Resources);
        StartVeinsAreValid(world, p.Resources);
        PointsOfInterestAreValid(world, p.PointsOfInterest);
        StartIsValid(world, p.Start);
        SettlementSitesAreValid(world, p);
    }

    public static bool IsLand(WorldMap world, int i) => (world.Terrain.Features[i] & TileFeatures.Water) == 0;

    public static bool IsOpen(WorldMap world, int i) => (world.Terrain.Features[i] & (TileFeatures.Water | TileFeatures.River)) == 0;

    /// <summary>B2: land without a river whose 8 neighbours all have the same height.</summary>
    public static bool IsBuildable(WorldMap world, int x, int y)
    {
        TerrainMap t = world.Terrain;
        if (x < 1 || y < 1 || x > t.Size - 2 || y > t.Size - 2 || !IsOpen(world, t.Index(x, y)))
        {
            return false;
        }

        int h = t.GetHeight(x, y);
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (t.GetHeight(x + dx, y + dy) != h)
                {
                    return false;
                }
            }
        }

        return true;
    }

    public static long Distance2(int x0, int y0, int x1, int y1) => ((long)(x1 - x0) * (x1 - x0)) + ((long)(y1 - y0) * (y1 - y0));

    /// <summary>Tiles within <paramref name="radius"/> of (<paramref name="cx"/>, <paramref name="cy"/>) matching <paramref name="predicate"/> (by index).</summary>
    public static int CountInDisc(WorldMap world, int cx, int cy, int radius, Func<int, bool> predicate)
    {
        int n = 0;
        for (int y = Math.Max(0, cy - radius); y <= Math.Min(world.Size - 1, cy + radius); y++)
        {
            for (int x = Math.Max(0, cx - radius); x <= Math.Min(world.Size - 1, cx + radius); x++)
            {
                if (Distance2(cx, cy, x, y) <= (long)radius * radius && predicate((y * world.Size) + x))
                {
                    n++;
                }
            }
        }

        return n;
    }

    public static void ResourcesOnlyOnOpenLandWithStock(WorldMap world, ResourceParams p)
    {
        for (int i = 0; i < world.TileCount; i++)
        {
            ResourceKind kind = world.ResourceKinds[i];
            int amount = world.ResourceAmounts[i];
            if (kind == ResourceKind.None)
            {
                Assert.True(amount == 0, $"Tile {i}: stock {amount} without a resource.");
                continue;
            }

            Assert.True(IsOpen(world, i), $"Tile {i}: {kind} on water or a river.");
            (int min, int max) = kind switch
            {
                ResourceKind.Tree => (p.Trees.StockMin, p.Trees.StockMax),
                ResourceKind.Stone => (p.Stone.StockMin, p.Stone.StockMax),
                ResourceKind.Ore => (p.Ore.StockMin, p.Ore.StockMax),
                ResourceKind.BerryBush => (p.Berries.StockMin, p.Berries.StockMax),
                ResourceKind.Coal => (p.Coal.StockMin, p.Coal.StockMax),
                ResourceKind.OreVein or ResourceKind.CoalVein => (1, ushort.MaxValue), // a share of the vein (VeinsAreValid)
                _ => throw new InvalidOperationException($"Tile {i}: unknown resource kind {kind}."),
            };
            Assert.InRange(amount, min, max);
        }
    }

    public static void ResourcesRespectTheirBiomes(WorldMap world, ResourceParams p)
    {
        HashSet<string> treeBiomes = p.Trees.Biomes.Select(b => b.Biome).ToHashSet(StringComparer.Ordinal);
        HashSet<string> stoneBiomes = p.Stone.Biomes.Select(b => b.Biome).ToHashSet(StringComparer.Ordinal);
        HashSet<string> oreBiomes = p.Ore.Biomes.Select(b => b.Biome).ToHashSet(StringComparer.Ordinal);
        HashSet<string> coalBiomes = p.Coal.Biomes.Select(b => b.Biome).ToHashSet(StringComparer.Ordinal);
        HashSet<string> berryBiomes = p.Berries.Biomes.Select(b => b.Biome).ToHashSet(StringComparer.Ordinal);
        HashSet<int> guaranteedTiles = GuaranteedVeinTiles(world);
        for (int i = 0; i < world.TileCount; i++)
        {
            string biome = BiomeNames.ToName(world.Terrain.Biomes[i]);
            int height = world.Terrain.Heights[i];
            switch (world.ResourceKinds[i])
            {
                case ResourceKind.Tree:
                    Assert.Contains(biome, treeBiomes);
                    break;
                case ResourceKind.Stone:
                    Assert.Contains(biome, stoneBiomes);
                    Assert.True(height >= p.Stone.MinHeight);
                    break;
                case ResourceKind.Ore:
                    Assert.Contains(biome, oreBiomes);
                    Assert.True(height >= p.Ore.MinHeight, $"Ore on tile {i} at height {height}.");
                    break;
                case ResourceKind.BerryBush:
                    Assert.Contains(biome, berryBiomes);
                    break;
                case ResourceKind.Coal:
                    Assert.Contains(biome, coalBiomes);
                    Assert.True(height >= p.Coal.MinHeight, $"Coal on tile {i} at height {height}.");
                    break;
                case ResourceKind.OreVein:
                case ResourceKind.CoalVein:
                    // A guaranteed vein follows the guarantee's biome list at its centre (StartVeinsAreValid).
                    if (guaranteedTiles.Contains(i))
                    {
                        break;
                    }

                    VeinBiomeDef? veinBiome = p.Veins.Biomes.SingleOrDefault(b => b.Biome == biome);
                    Assert.True(veinBiome is not null && height >= veinBiome.MinHeight, $"Vein tile {i} in {biome} at height {height}.");
                    break;
            }
        }
    }

    /// <summary>
    /// Veins: sorted, spaced, sized as the data says; the tiles of the vein kind within its radius are exactly its tiles,
    /// their stocks add up to its stock (split evenly: they differ by at most 1), the stock is the average node stock
    /// times a multiplier in the data's range, and no vein tile lies outside a listed vein.
    /// </summary>
    public static void VeinsAreValid(WorldMap world, ResourceParams p)
    {
        VeinParams v = p.Veins;
        IReadOnlyList<Vein> veins = world.Veins;
        AssertSortedByRowThenColumn(veins.Select(q => (q.X, q.Y)).ToList());
        int listedTiles = 0;
        foreach (Vein vein in veins)
        {
            Assert.True(WorldNames.IsVein(vein.Kind), $"{vein} has a kind that is not a vein.");
            Assert.InRange(vein.Radius, v.RadiusMin, v.RadiusMax);
            Assert.True(vein.Tiles >= v.MinTiles, $"{vein} is smaller than {v.MinTiles} tiles.");
            Assert.Equal(vein.Kind, world.GetResource(vein.X, vein.Y));

            int tiles = 0;
            long stock = 0;
            int least = int.MaxValue;
            int most = 0;
            CountInDisc(world, vein.X, vein.Y, vein.Radius, i =>
            {
                if (world.ResourceKinds[i] == vein.Kind)
                {
                    tiles++;
                    stock += world.ResourceAmounts[i];
                    least = Math.Min(least, world.ResourceAmounts[i]);
                    most = Math.Max(most, world.ResourceAmounts[i]);
                }

                return false;
            });
            Assert.Equal(vein.Tiles, tiles);
            Assert.Equal(vein.Stock, stock);
            Assert.True(most - least <= 1, $"{vein}: tile stocks {least}–{most} are not an even split.");

            VeinKindDef def = v.Kinds.Single(k => WorldNames.TryParseVein(k.Kind, out ResourceKind kind) && kind == vein.Kind);
            ClusterResourceParams node = vein.Kind == ResourceKind.OreVein ? p.Ore : p.Coal;
            Assert.InRange(vein.Stock, VeinParams.TotalStock(node, def.StockMultiplierMinPermille), VeinParams.TotalStock(node, def.StockMultiplierMaxPermille));
            listedTiles += tiles;
        }

        // Natural veins keep minSpacing; a guaranteed vein keeps the guarantee's spacing from every other vein.
        for (int a = 0; a < veins.Count; a++)
        {
            for (int b = a + 1; b < veins.Count; b++)
            {
                int spacing = veins[a].Guaranteed || veins[b].Guaranteed ? v.Guarantee.MinSpacing : v.MinSpacing;
                Assert.True(Distance2(veins[a].X, veins[a].Y, veins[b].X, veins[b].Y) >= (long)spacing * spacing, $"{veins[a]} and {veins[b]} are too close.");
            }
        }

        int[] counts = world.CountResources();
        Assert.Equal(listedTiles, counts[(int)ResourceKind.OreVein] + counts[(int)ResourceKind.CoalVein]);
    }

    /// <summary>
    /// Guaranteed veins (M3): at most one per guaranteed kind, only for such a kind, from radiusMin up to fallbackRadius
    /// from the start, centred on a tile that matches the guarantee's biome list. A guaranteed kind with neither a vein
    /// within radiusMax of the start nor a placed one has a warning, and a warned kind has no placed vein.
    /// </summary>
    public static void StartVeinsAreValid(WorldMap world, ResourceParams p)
    {
        VeinGuaranteeParams g = p.Veins.Guarantee;
        StartPoint s = world.Start;
        List<ResourceKind> guaranteedKinds = [.. p.Veins.Kinds.Where(k => k.Guaranteed).Select(k => WorldNames.TryParseVein(k.Kind, out ResourceKind kind) ? kind : ResourceKind.None)];
        foreach (Vein vein in world.Veins.Where(q => q.Guaranteed))
        {
            Assert.Contains(vein.Kind, guaranteedKinds);
            Assert.Single(world.Veins, q => q.Guaranteed && q.Kind == vein.Kind);
            Assert.InRange(Distance2(s.X, s.Y, vein.X, vein.Y), (long)g.RadiusMin * g.RadiusMin, (long)g.FallbackRadius * g.FallbackRadius);
            string biome = BiomeNames.ToName(world.Terrain.GetBiome(vein.X, vein.Y));
            int height = world.Terrain.GetHeight(vein.X, vein.Y);
            Assert.Contains(g.Biomes, b => b.Biome == biome && height >= b.MinHeight);
        }

        long max2 = (long)g.RadiusMax * g.RadiusMax;
        foreach (ResourceKind kind in guaranteedKinds)
        {
            bool placed = world.Veins.Any(q => q.Kind == kind && q.Guaranteed);
            bool near = placed || world.Veins.Any(q => q.Kind == kind && Distance2(s.X, s.Y, q.X, q.Y) <= max2);
            bool warned = world.Warnings.Any(w => w.StartsWith($"Start veins: no place for a guaranteed {WorldNames.VeinName(kind)} vein", StringComparison.Ordinal));
            Assert.True(near || warned, $"No {kind} near the start {s} and no warning.");
            Assert.False(placed && warned, $"A {kind} vein was placed and warned about.");
        }
    }

    // Tiles of the vein kind within the radius of a guaranteed vein.
    private static HashSet<int> GuaranteedVeinTiles(WorldMap world)
    {
        HashSet<int> tiles = [];
        foreach (Vein vein in world.Veins.Where(q => q.Guaranteed))
        {
            CountInDisc(world, vein.X, vein.Y, vein.Radius, i => world.ResourceKinds[i] == vein.Kind && tiles.Add(i));
        }

        return tiles;
    }

    public static void PointsOfInterestAreValid(WorldMap world, PoiParams p)
    {
        IReadOnlyList<PointOfInterest> pois = world.PointsOfInterest;
        AssertSortedByRowThenColumn(pois.Select(q => (q.X, q.Y)).ToList());
        long spacing2 = (long)p.MinSpacing * p.MinSpacing;
        foreach (PointOfInterest poi in pois)
        {
            Assert.NotEqual(PoiKind.None, poi.Kind);
            Assert.True(IsBuildable(world, poi.X, poi.Y), $"{poi} is not on flat walkable land.");
            Assert.InRange(poi.X, p.EdgeMargin, world.Size - 1 - p.EdgeMargin);
            Assert.InRange(poi.Y, p.EdgeMargin, world.Size - 1 - p.EdgeMargin);
            Assert.Equal(ResourceKind.None, world.GetResource(poi.X, poi.Y));
        }

        for (int a = 0; a < pois.Count; a++)
        {
            for (int b = a + 1; b < pois.Count; b++)
            {
                Assert.True(Distance2(pois[a].X, pois[a].Y, pois[b].X, pois[b].Y) >= spacing2, $"{pois[a]} and {pois[b]} are too close.");
            }
        }
    }

    public static void StartIsValid(WorldMap world, StartParams p)
    {
        StartPoint s = world.Start;
        bool startWarning = world.Warnings.Any(w => w.StartsWith("Start:", StringComparison.Ordinal));
        Assert.Equal(world.StartRelaxation != StartRelaxation.None, startWarning);
        Assert.True(world.Terrain.Contains(s.X, s.Y));
        Assert.True(IsOpen(world, world.Terrain.Index(s.X, s.Y)), "The start is on water or a river.");
        if (world.StartRelaxation == StartRelaxation.Fallback)
        {
            return;
        }

        // FR-WORLD-08 / B1: forest, stone (and water unless relaxed with a warning) in the zone; flat building area.
        Assert.True(IsBuildable(world, s.X, s.Y));
        Assert.Equal(p.Biome, BiomeNames.ToName(world.Terrain.GetBiome(s.X, s.Y)));
        Assert.InRange(s.X, p.EdgeMargin, world.Size - 1 - p.EdgeMargin);
        Assert.InRange(s.Y, p.EdgeMargin, world.Size - 1 - p.EdgeMargin);
        Assert.True(CountInDisc(world, s.X, s.Y, p.ZoneRadius, i => world.ResourceKinds[i] == ResourceKind.Tree) >= p.MinTreeTiles);
        Assert.True(CountInDisc(world, s.X, s.Y, p.ZoneRadius, i => world.ResourceKinds[i] == ResourceKind.Stone) >= p.MinStoneTiles);
        if (world.StartRelaxation == StartRelaxation.None)
        {
            Assert.True(CountInDisc(world, s.X, s.Y, p.ZoneRadius, i => !IsOpen(world, i)) >= p.MinWaterTiles);
        }

        int flat = CountInDisc(world, s.X, s.Y, p.FlatRadius, i => IsBuildable(world, i % world.Size, i / world.Size));
        int area = CountInDisc(world, s.X, s.Y, p.FlatRadius, _ => true);
        Assert.True(flat * 1000L >= (long)p.MinFlatPermille * area, $"Only {flat} of {area} tiles around the start are buildable.");
        Assert.All(world.PointsOfInterest, q => Assert.True(Distance2(s.X, s.Y, q.X, q.Y) > (long)p.PoiClearance * p.PoiClearance, $"{q} is inside the start clearance."));
    }

    public static void SettlementSitesAreValid(WorldMap world, WorldGenParamsDef p)
    {
        SettlementParams sp = p.Settlements;
        IReadOnlyList<SettlementSite> sites = world.SettlementSites;
        AssertSortedByRowThenColumn(sites.Select(q => (q.X, q.Y)).ToList());
        StartPoint s = world.Start;
        int half = sp.SiteSize / 2;
        long zone2 = (long)p.Start.ZoneRadius * p.Start.ZoneRadius;
        foreach (SettlementSite site in sites)
        {
            FactionSitesDef def = sp.Factions.Single(f => f.Faction == WorldNames.ToName(site.Faction));
            long d2 = Distance2(s.X, s.Y, site.X, site.Y);
            Assert.True(d2 >= (long)def.MinStartDistance * def.MinStartDistance, $"{site} is too close to the start {s}.");
            if (WorldNames.IsEvil(site.Faction))
            {
                // FR-WORLD-09: guaranteed by construction, whatever the start relaxation.
                Assert.True(d2 >= (long)EvilMinStartDistance * EvilMinStartDistance, $"Evil {site} is closer than {EvilMinStartDistance} to the start.");
            }

            for (int y = site.Y - half; y <= site.Y + half; y++)
            {
                for (int x = site.X - half; x <= site.X + half; x++)
                {
                    Assert.True(IsBuildable(world, x, y), $"Footprint tile ({x}, {y}) of {site} is not buildable.");
                    Assert.Equal(ResourceKind.None, world.GetResource(x, y));
                    Assert.True(Distance2(s.X, s.Y, x, y) > zone2, $"Footprint tile ({x}, {y}) of {site} overlaps the start zone.");
                }
            }

            Assert.DoesNotContain(world.PointsOfInterest, q =>
                Math.Abs(q.X - site.X) <= half + sp.PoiClearance && Math.Abs(q.Y - site.Y) <= half + sp.PoiClearance);
        }

        for (int a = 0; a < sites.Count; a++)
        {
            for (int b = a + 1; b < sites.Count; b++)
            {
                Assert.True(Distance2(sites[a].X, sites[a].Y, sites[b].X, sites[b].Y) >= (long)sp.MinSpacing * sp.MinSpacing);
            }
        }

        // Every shortfall is reported.
        foreach (Faction faction in WorldNames.Factions)
        {
            FactionSitesDef? def = sp.Factions.SingleOrDefault(f => f.Faction == WorldNames.ToName(faction));
            int target = def is null || def.PerMillionTiles == 0 ? 0 : (int)Math.Max(1L, (long)def.PerMillionTiles * world.TileCount / 1_000_000);
            int got = sites.Count(q => q.Faction == faction);
            Assert.True(got <= target);
            Assert.Equal(got < target, world.Warnings.Any(w => w.Contains($" {WorldNames.ToName(faction)} sites", StringComparison.Ordinal)));
        }
    }

    private static void AssertSortedByRowThenColumn(List<(int X, int Y)> points)
    {
        for (int k = 1; k < points.Count; k++)
        {
            (int x0, int y0) = points[k - 1];
            (int x1, int y1) = points[k];
            Assert.True(y0 < y1 || (y0 == y1 && x0 < x1), $"List not strictly sorted by (y, x) at {k}.");
        }
    }
}
