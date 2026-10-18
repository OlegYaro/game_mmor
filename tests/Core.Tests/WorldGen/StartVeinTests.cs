using Core.Content;
using Core.Pathfinding;
using Core.WorldGen;

namespace Core.Tests.WorldGen;

/// <summary>
/// Guaranteed veins near the start (M3, P-29; ADR 0006): every world has an ore and a coal vein within the guarantee
/// radius of the start that a walker reaches and a mine fits on, placed without moving anything else of the world.
/// </summary>
public sealed class StartVeinTests(ITestOutputHelper output)
{
    // The 100-seed run: 256² maps (the bot simulation's size; the start is relaxed there) and 512² maps.
    private const int SmallSize = 256;
    private const ulong SmallFirstSeed = 1000;
    private const int SmallSeedCount = 60;
    private const int LargeSeedCount = 40;

    private static WorldGenParamsDef P => WorldGenTestData.Params;

    private static VeinGuaranteeParams G => P.Resources.Veins.Guarantee;

    // Seed of the 256² bot chains map: a natural ore vein 9 tiles from the start, no coal vein (open question M3).
    private const ulong ChainsSeed = 1029;

    public static TheoryData<ulong, int> HundredSeeds
    {
        get
        {
            var data = new TheoryData<ulong, int>();
            foreach ((ulong seed, int size) in Maps())
            {
                data.Add(seed, size);
            }

            return data;
        }
    }

    private static IEnumerable<(ulong Seed, int Size)> Maps() =>
        Enumerable.Range(0, SmallSeedCount).Select(k => (SmallFirstSeed + (ulong)k, SmallSize))
            .Concat(Enumerable.Range(1, LargeSeedCount).Select(k => ((ulong)k, WorldGenTestData.InvariantSize)));

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    public void RealDataGuaranteesOreAndCoalInsideTheCampTerritory()
    {
        Assert.Equal([("ore", true), ("coal", true)], P.Resources.Veins.Kinds.Select(k => (k.Kind, k.Guaranteed)));
        Assert.Equal((12, 40, 44), (G.RadiusMin, G.RadiusMax, G.FallbackRadius));
        Assert.Equal(("mountain", 2), (G.Biomes[0].Biome, G.Biomes[0].MinHeight));

        // A mine on a placed vein stays inside the first era's territory around a centre on the start tile.
        int camp = Sim.SimTestData.Real.Eras.OrderBy(e => e.Order).First().TerritoryRadius;
        Assert.True(G.FallbackRadius + G.MineSide <= camp, $"Fallback radius {G.FallbackRadius} reaches past the camp territory {camp}.");
        BuildingDef mine = Sim.SimTestData.Real.Buildings.Single(b => b.Levels[0].Work is { IsMine: true });
        Assert.Equal(G.MineSide, Math.Max(mine.Footprint.Width, mine.Footprint.Height));
    }

    [Theory]
    [Trait("Req", "FR-WORLD-04")]
    [Trait("Req", "FR-WORLD-08")]
    [MemberData(nameof(HundredSeeds))]
    public void EveryWorldHasAReachableOreAndCoalVeinNearTheStart(ulong seed, int size)
    {
        WorldMap world = World(seed, size);
        StartPoint s = world.Start;
        var connectivity = new ConnectivityMap(new PassabilityGrid(world.Terrain));

        Assert.DoesNotContain(world.Warnings, w => w.StartsWith("Start veins:", StringComparison.Ordinal));
        foreach (ResourceKind kind in WorldNames.VeinKinds)
        {
            Vein vein = Assert.Single(world.Veins.Where(v => v.Kind == kind && Usable(world, connectivity, v)).OrderBy(v => Distance2(s, v)).Take(1));
            long d2 = Distance2(s, vein);
            Assert.True(d2 <= (long)G.RadiusMax * G.RadiusMax, $"Seed {seed} ({size}²): the nearest usable {kind} {vein} lies {Math.Sqrt(d2):F1} tiles from {s}.");
            if (vein.Guaranteed)
            {
                Assert.True(d2 >= (long)G.RadiusMin * G.RadiusMin, $"Seed {seed}: guaranteed {vein} is closer than {G.RadiusMin} to {s}.");
            }
        }

        Assert.True(world.Veins.Count(v => v.Guaranteed) <= 2);
        WorldInvariants.AssertAll(world, P);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    public void MostVeinsNearTheStartArePlacedAndTheyKeepOffTheCamp()
    {
        List<WorldMap> worlds = [.. Maps().Select(m => World(m.Seed, m.Size))];
        List<Vein> guaranteed = [.. worlds.SelectMany(w => w.Veins.Where(v => v.Guaranteed))];
        List<double> distances = [.. worlds.SelectMany(w => w.Veins.Where(v => v.Guaranteed).Select(v => Math.Sqrt(Distance2(w.Start, v))))];
        output.WriteLine($"{guaranteed.Count} guaranteed veins on {worlds.Count} maps ({guaranteed.Count(v => v.Kind == ResourceKind.OreVein)} ore), "
            + $"distance {distances.Min():F1}–{distances.Max():F1}, median {distances.Order().ElementAt(distances.Count / 2):F1}; "
            + $"biomes {string.Join(", ", worlds.SelectMany(w => w.Veins.Where(v => v.Guaranteed).Select(v => w.Terrain.GetBiome(v.X, v.Y))).GroupBy(b => b).Select(g => $"{g.Key} {g.Count()}"))}.");

        // Measured: natural veins rarely lie near a meadow start, so nearly every map gets both placed veins.
        Assert.True(guaranteed.Count >= worlds.Count, $"Only {guaranteed.Count} guaranteed veins on {worlds.Count} maps.");
        Assert.All(distances, d => Assert.InRange(d, G.RadiusMin, G.FallbackRadius));
    }

    [Theory]
    [Trait("Req", "FR-WORLD-01")]
    [InlineData(1003UL, 256)]
    [InlineData(ChainsSeed, 256)]
    [InlineData(4UL, 512)]
    public void SameSeedGivesTheSameGuaranteedVeins(ulong seed, int size)
    {
        WorldMap a = WorldGenTestData.GenerateWorld(seed, size);
        WorldMap b = WorldGenTestData.GenerateWorld(seed, size);

        Assert.Contains(a.Veins, v => v.Guaranteed);
        Assert.Equal(a.ComputeHash(), b.ComputeHash());
        Assert.Equal(a.Veins, b.Veins);
    }

    [Theory]
    [Trait("Req", "FR-WORLD-04")]
    [InlineData(1003UL, 256)]
    [InlineData(ChainsSeed, 256)]
    [InlineData(2UL, 512)]
    [InlineData(4UL, 512)]
    public void GuaranteeChangesOnlyTheTilesOfThePlacedVeins(ulong seed, int size)
    {
        WorldMap with = World(seed, size);
        WorldMap without = WorldGenTestData.GenerateWorld(seed, size, WithoutGuarantee());

        Assert.Equal(without.Terrain.ComputeHash(), with.Terrain.ComputeHash());
        Assert.Equal(without.Start, with.Start);
        Assert.Equal(without.StartRelaxation, with.StartRelaxation);
        Assert.Equal(without.PointsOfInterest, with.PointsOfInterest);
        Assert.Equal(without.SettlementSites, with.SettlementSites);
        Assert.Equal(without.Veins, with.Veins.Where(v => !v.Guaranteed));
        Assert.Equal(without.Warnings, with.Warnings);

        List<Vein> placed = [.. with.Veins.Where(v => v.Guaranteed)];
        Assert.NotEmpty(placed);
        int changed = 0;
        for (int i = 0; i < with.TileCount; i++)
        {
            if (with.ResourceKinds[i] == without.ResourceKinds[i] && with.ResourceAmounts[i] == without.ResourceAmounts[i])
            {
                continue;
            }

            // A placed vein takes only tiles without a node.
            changed++;
            Assert.Equal(ResourceKind.None, without.ResourceKinds[i]);
            int x = i % with.Size;
            int y = i / with.Size;
            Assert.Contains(placed, v => v.Kind == with.ResourceKinds[i] && WorldInvariants.Distance2(v.X, v.Y, x, y) <= (long)v.Radius * v.Radius);
        }

        Assert.Equal(placed.Sum(v => v.Tiles), changed);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    public void ANaturalVeinNearTheStartCountsAndOnlyTheMissingKindIsPlaced()
    {
        WorldMap world = World(ChainsSeed, SmallSize);
        WorldMap without = WorldGenTestData.GenerateWorld(ChainsSeed, SmallSize, WithoutGuarantee());

        Vein natural = Assert.Single(without.Veins);
        Assert.Equal(ResourceKind.OreVein, natural.Kind);
        Assert.True(Distance2(world.Start, natural) <= 11L * 11, $"{natural} is far from {world.Start}."); // 9 tiles Chebyshev, 10.8 Euclidean
        Vein placed = Assert.Single(world.Veins, v => v.Guaranteed);
        Assert.Equal(ResourceKind.CoalVein, placed.Kind);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    public void SecondPassGoesOutToTheFallbackRadius()
    {
        // A one-tile ring at radiusMax that only wasteland may use: most starts have none there, the second pass finds
        // one further out.
        WorldGenParamsDef p = P with
        {
            Resources = P.Resources with
            {
                Veins = P.Resources.Veins with { Guarantee = G with { RadiusMin = 20, RadiusMax = 20, Biomes = [new VeinGuaranteeBiomeDef("forest", 0)] } },
            },
        };
        List<WorldMap> worlds = [.. Enumerable.Range(0, 10).Select(k => WorldGenTestData.GenerateWorld(SmallFirstSeed + (ulong)k, SmallSize, p))];

        List<Vein> far = [.. worlds.SelectMany(w => w.Veins.Where(v => v.Guaranteed && Distance2(w.Start, v) > 20L * 20))];
        Assert.NotEmpty(far);
        Assert.All(worlds, w => Assert.All(w.Veins.Where(v => v.Guaranteed), v =>
        {
            Assert.InRange(Distance2(w.Start, v), 20L * 20, (long)G.FallbackRadius * G.FallbackRadius);
            Assert.Equal(Biome.Forest, w.Terrain.GetBiome(v.X, v.Y));
        }));
        Assert.All(worlds, w => WorldInvariants.AssertAll(w, p));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    public void NoPlaceLeavesAWarningInsteadOfFailing()
    {
        // Only height-3 wasteland, which a meadow start never has nearby on this map.
        WorldGenParamsDef p = P with
        {
            Resources = P.Resources with
            {
                Veins = P.Resources.Veins with { Guarantee = G with { Biomes = [new VeinGuaranteeBiomeDef("wasteland", 3)] } },
            },
        };
        WorldMap world = WorldGenTestData.GenerateWorld(SmallFirstSeed, SmallSize, p);

        Assert.DoesNotContain(world.Veins, v => v.Guaranteed);
        Assert.Equal(
            [$"Start veins: no place for a guaranteed ore vein within {G.FallbackRadius} tiles of the start ({world.Start.X}, {world.Start.Y}).",
             $"Start veins: no place for a guaranteed coal vein within {G.FallbackRadius} tiles of the start ({world.Start.X}, {world.Start.Y})."],
            world.Warnings.Where(w => w.StartsWith("Start veins:", StringComparison.Ordinal)));
        WorldInvariants.AssertAll(world, p);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    public void NoGuaranteedKindPlacesNothing()
    {
        WorldMap world = WorldGenTestData.GenerateWorld(SmallFirstSeed, SmallSize, WithoutGuarantee());

        Assert.DoesNotContain(world.Veins, v => v.Guaranteed);
        Assert.DoesNotContain(world.Warnings, w => w.StartsWith("Start veins:", StringComparison.Ordinal));
    }

    private static WorldMap World(ulong seed, int size) =>
        size == WorldGenTestData.InvariantSize && seed <= WorldGenTestData.InvariantSeedCount
            ? WorldGenTestData.InvariantWorld((int)seed)
            : SmallWorlds.Get(seed, size);

    private static WorldGenParamsDef WithoutGuarantee() => P with
    {
        Resources = P.Resources with
        {
            Veins = P.Resources.Veins with { Kinds = [.. P.Resources.Veins.Kinds.Select(k => k with { Guaranteed = false })] },
        },
    };

    private static long Distance2(StartPoint s, Vein v) => WorldInvariants.Distance2(s.X, s.Y, v.X, v.Y);

    // A vein is usable when a mine square (open land of one height, tiles of the vein's kind or without a node, at least
    // one of the kind) lies on it and a walker gets there from the start (checked with the game's connectivity map).
    private static bool Usable(WorldMap world, ConnectivityMap connectivity, Vein vein)
    {
        int side = G.MineSide;
        int start = world.Terrain.Index(world.Start.X, world.Start.Y);
        for (int y0 = vein.Y - vein.Radius - side + 1; y0 <= vein.Y + vein.Radius; y0++)
        {
            for (int x0 = vein.X - vein.Radius - side + 1; x0 <= vein.X + vein.Radius; x0++)
            {
                if (x0 < 0 || y0 < 0 || x0 + side > world.Size || y0 + side > world.Size
                    || !connectivity.AreConnected(start, world.Terrain.Index(x0, y0)))
                {
                    continue;
                }

                int height = world.Terrain.GetHeight(x0, y0);
                bool fits = true;
                bool onVein = false;
                for (int y = y0; y < y0 + side; y++)
                {
                    for (int x = x0; x < x0 + side; x++)
                    {
                        ResourceKind node = world.GetResource(x, y);
                        fits &= WorldInvariants.IsOpen(world, world.Terrain.Index(x, y)) && world.Terrain.GetHeight(x, y) == height
                            && (node == ResourceKind.None || node == vein.Kind);
                        onVein |= node == vein.Kind;
                    }
                }

                if (fits && onVein)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // The 256² maps of the 100-seed run, generated once per test run.
    private static class SmallWorlds
    {
        private static readonly Dictionary<(ulong, int), Lazy<WorldMap>> _cache = [];

        public static WorldMap Get(ulong seed, int size)
        {
            Lazy<WorldMap> lazy;
            lock (_cache)
            {
                if (!_cache.TryGetValue((seed, size), out lazy!))
                {
                    lazy = new Lazy<WorldMap>(() => WorldGenTestData.GenerateWorld(seed, size));
                    _cache[(seed, size)] = lazy;
                }
            }

            return lazy.Value;
        }
    }
}
