using Core.Content;
using Core.WorldGen;

namespace Core.Tests.WorldGen;

/// <summary>
/// Generator v8 (wave 1b, SIM-009): on a map of at least <c>veins.startMinMapSize</c> a vein centre lies within
/// <c>veins.startRadius</c> tiles of the start; the start prefers a candidate with ore near it, and when none is that close a
/// vein goes on the nearest vein land. Small maps keep their worlds.
/// </summary>
public sealed class StartVeinTests
{
    private static WorldGenParamsDef P => WorldGenTestData.Params;

    public static TheoryData<int> Seeds => [1, 9, 12, 15, 17, 22, 24];

    [Theory]
    [Trait("Req", "FR-WORLD-14")]
    [Trait("Req", "FR-WORLD-01")]
    [MemberData(nameof(Seeds))]
    public void EveryStartHasAVeinWithinTheRadiusAndTheWorldIsDeterministic(int seed)
    {
        WorldMap world = WorldGenTestData.GenerateWorld((ulong)seed, WorldGenTestData.InvariantSize);
        long radius2 = (long)P.Resources.Veins.StartRadius * P.Resources.Veins.StartRadius;
        Assert.Contains(world.Veins, v => WorldInvariants.Distance2(v.X, v.Y, world.Start.X, world.Start.Y) <= radius2);
        Assert.DoesNotContain(world.Warnings, w => w.Contains("v8 guarantee", StringComparison.Ordinal));
        WorldInvariants.AssertAll(world, P);

        WorldMap again = WorldGenTestData.GenerateWorld((ulong)seed, WorldGenTestData.InvariantSize);
        Assert.Equal(world.ComputeHash(), again.ComputeHash());
    }

    [Fact]
    [Trait("Req", "FR-WORLD-14")]
    public void WithoutTheGuaranteeOrOnASmallMapNothingChangesButTheVersion()
    {
        WorldGenParamsDef off = P with { Resources = P.Resources with { Veins = P.Resources.Veins with { StartRadius = 0 } } };
        WorldMap small = WorldGenTestData.GenerateWorld(3, 64);
        WorldMap smallOff = WorldGenTestData.GenerateWorld(3, 64, off);
        Assert.Equal(smallOff.ComputeHash(), small.ComputeHash());
        Assert.True(P.Resources.Veins.StartMinMapSize > 64);
    }

    /// <summary>
    /// Wave 4 (SIM-009, the brief «гарантия жилы уже в генераторе v8 — проверь на 30 seed»): on thirty seeds of the audit's map
    /// size and on the bot seeds a vein centre lies within the radius of the start — the iron needs no outpost to begin with —
    /// and the guarantee never had to give up.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WORLD-14")]
    [Trait("Category", "Simulation")]
    public void ThirtySeedsAndTheBotSeedsHaveAVeinNearTheStart()
    {
        long radius2 = (long)P.Resources.Veins.StartRadius * P.Resources.Veins.StartRadius;
        var far = new List<string>();
        IEnumerable<ulong> seeds = Enumerable.Range(100, 30).Select(s => (ulong)s).Concat([1001UL, 2002UL, 3003UL, 4004UL]);
        foreach (ulong seed in seeds)
        {
            WorldMap world = WorldGenTestData.GenerateWorld(seed, WorldGenTestData.InvariantSize);
            long best = world.Veins.Count == 0 ? long.MaxValue : world.Veins.Min(v => WorldInvariants.Distance2(v.X, v.Y, world.Start.X, world.Start.Y));
            if (best > radius2 || world.Warnings.Any(w => w.Contains("v8 guarantee", StringComparison.Ordinal)))
            {
                far.Add($"seed {seed}: nearest vein at a squared distance of {best}");
            }
        }

        Assert.True(far.Count == 0, string.Join("; ", far));
    }
}
