using Core.Content;
using Core.Tests.Replay;
using Core.WorldGen;

namespace Core.Tests.WorldGen;

/// <summary>
/// Natural resource placement (FR-WORLD-04, ADR 0006 step 5): stone clusters thin out towards ragged edges with holes,
/// lone stones lie outside the clusters, forests get clearings; the old full discs and the old forests come back with
/// fill 1000, scatter 0 and clearing 0.
/// </summary>
public sealed class ResourcePlacementTests(ITestOutputHelper output)
{
    private const int Size = 256;
    private const ulong Seed = 2;

    // Map hash of seed 1 at 512² from the generator before ragged clusters, lone stones and clearings (world_512 golden of
    // 16.10.2026, generator v2: b1f4caaf3eaa2377). The world hash includes the generator version, so the pin was refreshed
    // with the bump to v3 (17.10.2026) right after the legacy parameters reproduced the v2 value. Refreshed again with
    // the bump to v4 (18.10.2026, guaranteed veins near the start, which the legacy parameters switch off) right after
    // the v4 code with version 3, no guarantee and no guaranteed flag in the hash reproduced 52ea6c3f18830de3. Generator
    // v5 (22.10.2026) dropped the lone ore and coal nodes, so no parameters reproduce the former worlds any more: the pin
    // was refreshed to the v5 world of the legacy parameters (full stone discs, no lone stones, no clearings, no ore or
    // coal nodes; v4 value c7754edc99ff974e). Refreshed with the bump to v6 (24.10.2026, coal veins became ore veins in place;
    // v5 value 3a86982df073ffb2). The bump to v7 (P-93, a vein in every large mountain region, which the legacy
    // parameters switch off) changes it only through the version in the hash: the v7 code with version 6 and the
    // guarantee off reproduced bbd00420a688c2c3 (checked again on 27.10.2026 together with every terrain, world and save
    // golden of v6), so the pin moved to the v7 value 9bd4b111c3529bd2. The bump to v8 (wave 1b, the start's vein and the start's
    // preference for ore, both off in the legacy parameters with startRadius 0) again changes it only through the version.
    // Frozen: if another generator change breaks it on purpose, drop or refresh this pin. The bump to v9 (step 3a, wave 3а.5: the good land,
    // switched off in the legacy parameters, so its layer is all zeros) changes it through the version and the empty layer in the hash
    // (v8 value 91d3df2f56e16b73).
    private const string LegacyWorld1Hash = "300190d571bd53ff";

    private static WorldGenParamsDef P => WorldGenTestData.Params;

    private static readonly Lazy<WorldMap> _real = new(() => WorldGenTestData.GenerateWorld(Seed, Size));

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    [Trait("Req", "FR-WORLD-01")]
    public void FullFillNoScatterAndNoClearingsGiveThePinnedLegacyWorld()
    {
        WorldMap world = WorldGenTestData.GenerateWorld(1, WorldGenTestData.GoldenSize, Legacy(P));

        Assert.Equal(LegacyWorld1Hash, ContentHash.Format(world.ComputeHash()));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    public void StoneClustersThinOutTowardsTheirEdgesAndGetHoles()
    {
        WorldMap full = WorldGenTestData.GenerateWorld(Seed, Size, WithStone(P, fill: 1000, scatter: 0));
        WorldMap ragged = WorldGenTestData.GenerateWorld(Seed, Size, WithStone(P, fill: null, scatter: 0));

        // The same discs, fewer tiles: every ragged cluster tile is a full-disc tile, and some full-disc tiles are left
        // out, also inside the clusters (a left-out tile with stone on at least three of its four sides is a hole).
        int fullCount = 0;
        int raggedCount = 0;
        int holes = 0;
        for (int i = 0; i < full.TileCount; i++)
        {
            bool inFull = full.ResourceKinds[i] == ResourceKind.Stone;
            bool inRagged = ragged.ResourceKinds[i] == ResourceKind.Stone;
            Assert.False(inRagged && !inFull, $"Tile {i} is stone only in the ragged world.");
            fullCount += inFull ? 1 : 0;
            raggedCount += inRagged ? 1 : 0;
            if (inFull && !inRagged && StoneSides(ragged, i) >= 3)
            {
                holes++;
            }
        }

        output.WriteLine($"stone tiles: full {fullCount}, ragged {raggedCount}, holes {holes}");
        Assert.True(fullCount > 0);
        Assert.InRange(raggedCount * 1000L / fullCount, 550, 950);
        Assert.True(holes > 0, "No cluster has a hole.");
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    public void LoneStonesLieOutsideTheClustersByTheBiomesScatterChance()
    {
        WorldMap clustersOnly = WorldGenTestData.GenerateWorld(Seed, Size, WithStone(P, fill: null, scatter: 0));
        WorldMap world = _real.Value;

        // Scattering only adds stones: the clusters stay the same.
        long[] added = new long[BiomeNames.Generated.Count + 1];
        long[] tiles = new long[BiomeNames.Generated.Count + 1];
        int lone = 0;
        for (int i = 0; i < world.TileCount; i++)
        {
            bool before = clustersOnly.ResourceKinds[i] == ResourceKind.Stone;
            bool after = world.ResourceKinds[i] == ResourceKind.Stone;
            Assert.False(before && !after, $"Scattering removed the stone of tile {i}.");
            Biome biome = world.Terrain.Biomes[i];
            tiles[(int)biome]++;
            if (after && !before)
            {
                added[(int)biome]++;
                lone += StoneSides(world, i) == 0 ? 1 : 0;
            }
        }

        foreach (ClusterBiomeDef b in P.Resources.Stone.Biomes)
        {
            Assert.True(BiomeNames.TryParse(b.Biome, out Biome biome));
            output.WriteLine($"{b.Biome}: {added[(int)biome]} scattered of {tiles[(int)biome]} tiles ({b.ScatterPermille} permille)");
        }

        Assert.True(lone > 0, "No lone stone.");
        Assert.InRange(added[(int)Biome.Mountain] * 1000 / Math.Max(1, tiles[(int)Biome.Mountain]), 5, 25);
        Assert.InRange(added[(int)Biome.Meadow] * 1000 / Math.Max(1, tiles[(int)Biome.Meadow]), 1, 6);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    public void ClearingsBreakTheForestsUp()
    {
        WorldMap plain = WorldGenTestData.GenerateWorld(Seed, Size, P with { Resources = P.Resources with { Trees = P.Resources.Trees with { ClearingPermille = 0 } } });
        WorldMap world = _real.Value;

        (int plainTrees, int plainEdges) = TreesAndEdges(plain);
        (int trees, int edges) = TreesAndEdges(world);
        output.WriteLine($"trees: plain {plainTrees} (edge {plainEdges}), clearings {trees} (edge {edges})");

        // The same share starts as trees, but the clearing noise moves it into a finer pattern with more forest edge, and
        // the cellular automaton then thins the broken-up woods: fewer trees from the same share.
        Assert.NotEqual(plain.ComputeHash(), world.ComputeHash());
        Assert.InRange(trees, plainTrees * 3 / 4, plainTrees - 1);
        Assert.True(edges * 1000L / trees > plainEdges * 1000L / plainTrees, "The clearings did not add forest edge.");
    }

    // The real parameters with every resource placed the former way: full discs, no lone nodes, no clearings.
    private static WorldGenParamsDef Legacy(WorldGenParamsDef p)
    {
        static ClusterResourceParams Full(ClusterResourceParams c) =>
            c with { Biomes = [.. c.Biomes.Select(b => b with { FillPermille = 1000, ScatterPermille = 0 })] };

        return p with
        {
            Resources = p.Resources with
            {
                Stone = Full(p.Resources.Stone),
                Trees = p.Resources.Trees with { ClearingPermille = 0 },
                Veins = p.Resources.Veins with { MinGuaranteedRegionTiles = 0, StartRadius = 0 }, // no region guarantee (P-93, v7), no start vein (v8)
            },
            Fertility = null, // no good land (v9)
        };
    }

    // The real parameters with the stone fill (unless null) and scatter of every biome replaced.
    private static WorldGenParamsDef WithStone(WorldGenParamsDef p, int? fill, int scatter) => p with
    {
        Resources = p.Resources with
        {
            Stone = p.Resources.Stone with
            {
                Biomes = [.. p.Resources.Stone.Biomes.Select(b => b with { FillPermille = fill ?? b.FillPermille, ScatterPermille = scatter })],
            },
        },
    };

    // Stone tiles among the four sides of tile i.
    private static int StoneSides(WorldMap world, int i)
    {
        int size = world.Size;
        int x = i % size;
        int y = i / size;
        int n = 0;
        foreach ((int dx, int dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
        {
            int nx = x + dx;
            int ny = y + dy;
            if ((uint)nx < (uint)size && (uint)ny < (uint)size && world.ResourceKinds[(ny * size) + nx] == ResourceKind.Stone)
            {
                n++;
            }
        }

        return n;
    }

    // Tree tiles, and tree tiles with at least one side that is not a tree.
    private static (int Trees, int Edges) TreesAndEdges(WorldMap world)
    {
        int size = world.Size;
        int trees = 0;
        int edges = 0;
        for (int y = 1; y < size - 1; y++)
        {
            for (int x = 1; x < size - 1; x++)
            {
                int i = (y * size) + x;
                if (world.ResourceKinds[i] != ResourceKind.Tree)
                {
                    continue;
                }

                trees++;
                if (world.ResourceKinds[i - 1] != ResourceKind.Tree || world.ResourceKinds[i + 1] != ResourceKind.Tree
                    || world.ResourceKinds[i - size] != ResourceKind.Tree || world.ResourceKinds[i + size] != ResourceKind.Tree)
                {
                    edges++;
                }
            }
        }

        return (trees, edges);
    }
}
