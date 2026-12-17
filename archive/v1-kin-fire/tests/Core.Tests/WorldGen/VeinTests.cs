using Core.Content;
using Core.WorldGen;

namespace Core.Tests.WorldGen;

/// <summary>
/// Ore veins (P-21, research #10; coal veins too until 24.10.2026) and the start zone after the density cut, on the real data. The general vein
/// invariants (spacing, size, even split, stock range of the data) run on every world in <see cref="WorldInvariants"/>.
/// </summary>
public sealed class VeinTests
{
    // Owner decision (MVP f1): a vein as a whole holds 5 to 10 times the average stock of a normal node of its resource.
    // Since generator v5 there are no ore nodes (coal left on 24.10.2026); the data keeps the ranges of the last ones (300–600, average 450).
    private const int MinTimesNode = 5;
    private const int MaxTimesNode = 10;
    private const int FormerNodeAverage = 450;

    // Seeds of the start distribution run (research #10: check 40+ seeds after raising the thresholds).
    private const int StartSeedCount = 40;

    // P-93: regions of the vein mask from this size on always hold a vein. Measured on seeds 1–20 before the guarantee
    // (regions of 16000–32000 tiles had a vein in 57–60 % of cases, 32000–64000 in 84–100 %, below 8000 in at most 25 %):
    // 16000 tiles cover 80 % of the mountain land of a 2048² map in 12 of its 54 regions (averages of seeds 1–20).
    private const int GuaranteedRegionTiles = 16000;

    // 512² maps whose only large mountain region had no vein before the guarantee (no vein on the map at all).
    public static TheoryData<int> VeinlessSeeds => [4, 9, 14, 15, 20];

    private static WorldGenParamsDef P => WorldGenTestData.Params;

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    [Trait("Req", "FR-WORLD-08")]
    public void RealDataFollowsTheOwnerDecisions()
    {
        VeinParams v = P.Resources.Veins;

        // Ore only as veins, only in the mountains at height 2+ (owner, 22.10.2026), 5–10 times an average node
        // in whole.
        Assert.Equal([("mountain", 2)], v.Biomes.Select(b => (b.Biome, b.MinHeight)));
        Assert.Equal(["ore"], v.Kinds.Select(k => k.Kind)); // no coal since 24.10.2026 (P-74)
        Assert.All(v.Kinds, k => Assert.Equal((MinTimesNode * FormerNodeAverage, MaxTimesNode * FormerNodeAverage), (k.StockMin, k.StockMax)));

        // P-93: a mountain region of 16000+ tiles (about 126×126, 1.7 cells of 96²) always holds a vein; a guaranteed
        // vein may come to 48 tiles of another when 96 leaves no room. No guarantee near the start (P-41).
        Assert.Equal((GuaranteedRegionTiles, 48), (v.MinGuaranteedRegionTiles, v.GuaranteedMinSpacing));
        Assert.InRange(v.GuaranteedMinSpacing, (2 * v.RadiusMax) + 1, v.MinSpacing);

        // Start thresholds raised with the density cut (research #10, section 6).
        Assert.Equal((400, 60), (P.Start.MinTreeTiles, P.Start.MinStoneTiles));
    }

    [Theory]
    [Trait("Req", "FR-WORLD-04")]
    [MemberData(nameof(WorldGenTestData.InvariantSeeds), MemberType = typeof(WorldGenTestData))]
    public void EveryVeinHoldsFiveToTenAverageNodesInTheMountains(int seed)
    {
        WorldMap world = WorldGenTestData.InvariantWorld(seed);
        int half = P.Settlements.SiteSize / 2;
        foreach (Vein vein in world.Veins)
        {
            Assert.InRange(vein.Stock, MinTimesNode * FormerNodeAverage, MaxTimesNode * FormerNodeAverage);
            Assert.DoesNotContain(world.SettlementSites, s => SiteHoldsVeinTile(world, s, half, vein));
        }

        // Every vein tile belongs to a listed vein (WorldInvariants.VeinsAreValid) and lies in the mountains at height 2+;
        // there are no lone ore nodes.
        for (int i = 0; i < world.TileCount; i++)
        {
            Assert.True(world.ResourceKinds[i] is not ResourceKind.Ore and not (ResourceKind)5 and not (ResourceKind)7, $"A lone or retired {world.ResourceKinds[i]} on tile {i}.");
            if (WorldNames.IsVein(world.ResourceKinds[i]))
            {
                Assert.InRange(world.ResourceAmounts[i], 1, ushort.MaxValue);
            }
        }

        foreach (Vein vein in world.Veins)
        {
            WorldInvariants.CountInDisc(world, vein.X, vein.Y, vein.Radius, i =>
            {
                if (world.ResourceKinds[i] == vein.Kind)
                {
                    Assert.Equal(Biome.Mountain, world.Terrain.Biomes[i]);
                    Assert.True(world.Terrain.Heights[i] >= 2, $"Vein tile {i} below height 2.");
                }

                return false;
            });
        }
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    public void VeinsOfBothKindsAppear()
    {
        // About 4 veins per 1000² tiles with the research defaults (cell 96, chance 350‰ in the mountains), about 5 with
        // the region guarantee (P-93). Seeds 1–20 before → after the guarantee: 512² 0–3 → 1–3 per map (23 → 29 in all),
        // 1024² 2–7 (83 → 101), 2048² 14–26 → 17–28 (338 → 410).
        List<Vein> veins = [.. Enumerable.Range(1, WorldGenTestData.InvariantSeedCount).SelectMany(s => WorldGenTestData.InvariantWorld(s).Veins)];
        Assert.True(veins.Count >= WorldGenTestData.InvariantSeedCount / 2, $"Only {veins.Count} veins on {WorldGenTestData.InvariantSeedCount} maps.");
        Assert.Contains(veins, v => v.Kind == ResourceKind.OreVein);
        Assert.All(veins, v => Assert.Equal(ResourceKind.OreVein, v.Kind));
        Assert.All(WorldGenTestData.GoldenSeeds, seed => Assert.NotEmpty(WorldGenTestData.LargeWorld((int)seed).Veins));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-01")]
    public void SameSeedGivesTheSameVeins()
    {
        WorldMap cached = WorldGenTestData.GoldenWorld(2);
        WorldMap again = WorldGenTestData.GenerateWorld(cached.Seed, cached.Size);

        Assert.NotEmpty(again.Veins);
        Assert.Equal(cached.Veins, again.Veins);
        Assert.True(cached.ResourceKinds.SequenceEqual(again.ResourceKinds));
        Assert.True(cached.ResourceAmounts.SequenceEqual(again.ResourceAmounts));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-14")]
    [Trait("Req", "FR-WORLD-04")]
    public void EveryLargeMountainRegionHoldsAVeinOnTwentySixMaps()
    {
        // 20 maps of 512² and 6 of 1024² (3, 11, 14 and 18 had the largest veinless regions before the guarantee).
        List<WorldMap> worlds =
        [
            .. Enumerable.Range(1, WorldGenTestData.InvariantSeedCount).Select(WorldGenTestData.InvariantWorld),
            .. Enumerable.Range(1, 3).Select(WorldGenTestData.LargeWorld),
            .. new ulong[] { 11, 14, 18 }.Select(s => WorldGenTestData.GenerateWorld(s, WorldGenTestData.LargeSize)),
        ];
        int large = 0;
        int smallWithoutVein = 0;
        foreach (WorldMap world in worlds)
        {
            var regions = new VeinRegions(world, P.Resources.Veins);
            foreach (int r in regions.Large)
            {
                large++;
                Assert.True(regions.Veins[r] >= 1, $"Seed {world.Seed} at {world.Size}²: a region of {regions.Regions.Size(r)} tiles has no vein.");
            }

            smallWithoutVein += Enumerable.Range(0, regions.Regions.Count)
                .Count(r => regions.Regions.Size(r) < GuaranteedRegionTiles && regions.Regions.Size(r) >= 1000 && regions.Veins[r] == 0);
        }

        // Measured: 39 large regions; 29 regions of 1000–15999 tiles stay without a vein (small ones are not owed one).
        Assert.True(large >= 30, $"Only {large} large regions.");
        Assert.True(smallWithoutVein >= 20, $"Only {smallWithoutVein} veinless regions of 1000–15999 tiles.");
    }

    [Theory]
    [Trait("Req", "FR-WORLD-14")]
    [Trait("Req", "FR-WORLD-01")]
    [MemberData(nameof(VeinlessSeeds))]
    public void TheGuaranteeOnlyAddsVeinsToLargeRegionsWithoutOne(int seed)
    {
        // Without the start's vein (v8, StartVeinTests): this is about the regions only.
        WorldGenParamsDef regionsOnly = WithGuarantee(P.Resources.Veins.MinGuaranteedRegionTiles, P.Resources.Veins.GuaranteedMinSpacing);
        WorldMap world = WorldGenTestData.GenerateWorld((ulong)seed, WorldGenTestData.InvariantSize, regionsOnly);
        WorldMap natural = WorldGenTestData.GenerateWorld((ulong)seed, WorldGenTestData.InvariantSize, WithGuarantee(0, P.Resources.Veins.GuaranteedMinSpacing));
        var before = new VeinRegions(natural, P.Resources.Veins);
        var after = new VeinRegions(world, P.Resources.Veins);

        // The veins of the main pass stay as they were; each added vein is the only one of a large region that had none.
        Assert.Subset(world.Veins.ToHashSet(), natural.Veins.ToHashSet());
        List<Vein> added = [.. world.Veins.Except(natural.Veins)];
        Assert.NotEmpty(added);
        Assert.Equal(before.Large.Where(r => before.Veins[r] == 0).Order(), added.Select(after.RegionOf).Order());
        Assert.All(added, v => Assert.True(after.IsGuaranteedCandidate(v), $"{v} is not alone in a large region."));
        WorldInvariants.AssertAll(world, regionsOnly);

        // The same seed gives the same guaranteed veins, tiles and map.
        WorldMap again = WorldGenTestData.GenerateWorld((ulong)seed, WorldGenTestData.InvariantSize, regionsOnly);
        Assert.Equal(world.Veins, again.Veins);
        Assert.True(world.ResourceKinds.SequenceEqual(again.ResourceKinds));
        Assert.True(world.ResourceAmounts.SequenceEqual(again.ResourceAmounts));
        Assert.Equal(world.ComputeHash(), again.ComputeHash());
    }

    [Fact]
    [Trait("Req", "FR-WORLD-14")]
    public void WithoutNaturalVeinsEveryLargeRegionGetsExactlyOne()
    {
        // No candidate wins its roll: every vein is a guaranteed one, one per large region, none in the small ones.
        WorldGenParamsDef q = WithGuarantee(GuaranteedRegionTiles, P.Resources.Veins.GuaranteedMinSpacing);
        WorldGenParamsDef p = q with { Resources = q.Resources with { Veins = q.Resources.Veins with { Biomes = [new VeinBiomeDef("mountain", 0, 2)] } } };
        WorldMap world = WorldGenTestData.GenerateWorld(1, WorldGenTestData.LargeSize, p);
        var regions = new VeinRegions(world, p.Resources.Veins);

        Assert.NotEmpty(world.Veins);
        Assert.Equal(regions.Large.Order(), world.Veins.Select(regions.RegionOf).Order());
        WorldInvariants.AssertAll(world, p);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-14")]
    public void GuaranteedVeinsComeCloserOnlyWhenTheSpacingLeavesNoRoom()
    {
        // A main-pass spacing of 512 and a guarantee from 2000 tiles on leave most regions within 512 tiles of a vein:
        // their guaranteed veins keep only 48 tiles (WorldInvariants checks that every pair closer than 512 holds a
        // guaranteed vein).
        WorldGenParamsDef q = WithGuarantee(2000, 48);
        WorldGenParamsDef p = q with { Resources = q.Resources with { Veins = q.Resources.Veins with { MinSpacing = 512 } } };
        WorldMap world = WorldGenTestData.GenerateWorld(1, WorldGenTestData.LargeSize, p);
        var regions = new VeinRegions(world, p.Resources.Veins);

        Assert.All(regions.Large, r => Assert.True(regions.Veins[r] >= 1, $"A region of {regions.Regions.Size(r)} tiles has no vein."));
        Assert.Contains(world.Veins, a => world.Veins.Any(b => a != b && WorldInvariants.Distance2(a.X, a.Y, b.X, b.Y) < 512L * 512));
        WorldInvariants.AssertAll(world, p);
    }

    // The region guarantee with these numbers and without the start's vein (generator v8).
    private static WorldGenParamsDef WithGuarantee(int regionTiles, int spacing) =>
        P with { Resources = P.Resources with { Veins = P.Resources.Veins with { MinGuaranteedRegionTiles = regionTiles, GuaranteedMinSpacing = spacing, StartRadius = 0 } } };

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    [Trait("Req", "FR-WORLD-07")]
    [Trait("Req", "FR-WORLD-09")]
    public void VeinsOnFlatLandKeepTheirStockUnderPointsAndSites()
    {
        // Veins everywhere on land: points of interest and settlement footprints, which clear resources, must avoid them.
        WorldGenParamsDef p = P with
        {
            Resources = P.Resources with
            {
                Veins = P.Resources.Veins with
                {
                    CellSize = 32,
                    MinSpacing = 24,
                    GuaranteedMinSpacing = 24,
                    Biomes = [.. BiomeNames.Generated.Where(b => b != Biome.Water).Select(b => new VeinBiomeDef(BiomeNames.ToName(b), 1000, 0))],
                },
            },
        };
        WorldMap world = WorldGenTestData.GenerateWorld(4, WorldGenTestData.InvariantSize, p);

        Assert.True(world.Veins.Count >= 100, $"Only {world.Veins.Count} veins.");
        Assert.Contains(world.Veins, v => world.Terrain.GetBiome(v.X, v.Y) == Biome.Meadow);
        Assert.NotEmpty(world.SettlementSites);
        Assert.NotEmpty(world.PointsOfInterest);
        WorldInvariants.AssertAll(world, p);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-08")]
    public void StartsOnFortySeedsAreRarelyRelaxedAndKeepTheZoneStocked()
    {
        StartParams p = P.Start;
        List<WorldMap> worlds = [.. Enumerable.Range(1, StartSeedCount).Select(s => s <= WorldGenTestData.InvariantSeedCount
            ? WorldGenTestData.InvariantWorld(s)
            : WorldGenTestData.GenerateWorld((ulong)s, WorldGenTestData.InvariantSize))];
        List<int> trees = [];
        List<int> stone = [];
        foreach (WorldMap world in worlds)
        {
            StartPoint s = world.Start;
            int t = WorldInvariants.CountInDisc(world, s.X, s.Y, p.ZoneRadius, i => world.ResourceKinds[i] == ResourceKind.Tree);
            int st = WorldInvariants.CountInDisc(world, s.X, s.Y, p.ZoneRadius, i => world.ResourceKinds[i] == ResourceKind.Stone);
            if (world.StartRelaxation != StartRelaxation.Fallback)
            {
                Assert.True(t >= p.MinTreeTiles, $"Seed {world.Seed}: {t} trees in the start zone.");
                Assert.True(st >= p.MinStoneTiles, $"Seed {world.Seed}: {st} stone tiles in the start zone.");
            }

            trees.Add(t);
            stone.Add(st);
        }

        // Research #10: at most 5 % relaxed starts; a typical zone holds at least twice the thresholds (measured on
        // seeds 1–40: no relaxed start, median 1007 trees and 207 stone tiles over 80 starts at 512² and 1024²).
        int relaxed = worlds.Count(w => w.StartRelaxation != StartRelaxation.None);
        Assert.True(relaxed * 100 <= worlds.Count * 5, $"{relaxed} of {worlds.Count} starts relaxed.");
        trees.Sort();
        stone.Sort();
        Assert.True(trees[trees.Count / 2] >= 2 * p.MinTreeTiles, $"Median {trees[trees.Count / 2]} trees in the start zone.");
        Assert.True(stone[stone.Count / 2] >= 2 * p.MinStoneTiles, $"Median {stone[stone.Count / 2]} stone tiles in the start zone.");
    }

    // True when a tile of the footprint is a tile of the vein (its kind, within its radius).
    private static bool SiteHoldsVeinTile(WorldMap world, SettlementSite site, int half, Vein vein)
    {
        for (int y = site.Y - half; y <= site.Y + half; y++)
        {
            for (int x = site.X - half; x <= site.X + half; x++)
            {
                if (WorldInvariants.Distance2(vein.X, vein.Y, x, y) <= (long)vein.Radius * vein.Radius && world.GetResource(x, y) == vein.Kind)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
