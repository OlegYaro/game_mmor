using Game.World;

namespace Core.Tests.World;

/// <summary>The arithmetic of the living world (ADR 0018): per-creature differences from hashes, places in a tile, hits and bodies.</summary>
public sealed class LifeMathTests
{
    [Fact]
    public void EveryCreatureHasItsOwnTempoAndPhaseInsideTheBoundsAndTheyDiffer()
    {
        var tempos = new HashSet<double>();
        var phases = new HashSet<double>();
        for (int i = 1; i <= 200; i++)
        {
            double tempo = LifeMath.Tempo(i);
            double phase = LifeMath.Phase(i, 1.68);
            Assert.InRange(tempo, LifeMath.MinTempo, LifeMath.MaxTempo);
            Assert.InRange(phase, 0.0, 1.68);
            Assert.Equal(tempo, LifeMath.Tempo(i));
            tempos.Add(tempo);
            phases.Add(phase);
        }

        // Neighbours do not move in step: many tempos and phases, not a handful.
        Assert.True(tempos.Count >= 15, $"{tempos.Count} tempos");
        Assert.True(phases.Count >= 150, $"{phases.Count} phases");
        Assert.Equal(0, LifeMath.Phase(7, 0));
    }

    [Fact]
    public void ASpotStaysInsideTheTopFaceOfTheTileAndCrowdsStandInARing()
    {
        var spots = new HashSet<(int, int)>();
        for (int i = 0; i < 300; i++)
        {
            (int x, int y) = LifeMath.Spot(i);
            Assert.InRange(x, -5, 5);
            Assert.InRange(y, -2, 2);

            // Inside the ground diamond 32x16 round the tile centre.
            Assert.True((Math.Abs(x) * 2) + (Math.Abs(y) * 4) < 32, $"{x},{y}");
            spots.Add((x, y));
            Assert.Equal((x, y), ((int, int))LifeMath.Place(i, 0, LifeMath.CrowdThreshold));
        }

        Assert.Equal(15, spots.Count);

        // Five on one tile stand on a flattened ring, all apart.
        var ring = Enumerable.Range(0, 5).Select(r => LifeMath.Place(r + 40, r, 5)).ToList();
        foreach ((float x, float y) in ring)
        {
            Assert.InRange(Math.Sqrt((x * x) + (4 * y * y)), LifeMath.CrowdRadius - 0.01, LifeMath.CrowdRadius + 0.01);
        }

        Assert.Equal(5, ring.Distinct().Count());
    }

    [Fact]
    public void EveryLookVariantOccursAndAVariantStaysWithItsCreature()
    {
        int[] counts = new int[LifeMath.Variants];
        for (int i = 0; i < 300; i++)
        {
            int variant = LifeMath.Variant(i);
            Assert.InRange(variant, 0, LifeMath.Variants - 1);
            Assert.Equal(variant, LifeMath.Variant(i));
            counts[variant]++;
        }

        Assert.All(counts, c => Assert.InRange(c, 60, 140));
    }

    [Fact]
    public void AResidentBowsOnlyNearTheHeroAndNotAgainBeforeTheCooldown()
    {
        Assert.True(LifeMath.ShouldBow(10, -1, 1));
        Assert.True(LifeMath.ShouldBow(10, -1, LifeMath.BowRange));
        Assert.False(LifeMath.ShouldBow(10, -1, LifeMath.BowRange + 1));
        Assert.False(LifeMath.ShouldBow(10, 0, 0));
        Assert.True(LifeMath.ShouldBow(LifeMath.BowCooldownSeconds, 0, 0));
        Assert.Equal(3, LifeMath.Chebyshev(1, 5, 4, 3));
    }

    [Fact]
    public void AHitFlashesAndKnocksBackForAMomentAndABodyFadesAfterLying()
    {
        Assert.Equal(1f, LifeMath.Flash(0, 0.14));
        Assert.Equal(0f, LifeMath.Flash(0.14, 0.14));
        Assert.Equal(0f, LifeMath.Flash(-1, 0.14));
        Assert.Equal(0f, LifeMath.Flash(double.PositiveInfinity, 0.14));
        Assert.Equal(2f, LifeMath.Knock(0.14 / 3, 0.14, 2f), 3);
        Assert.Equal(0f, LifeMath.Knock(0, 0.14, 2f));
        Assert.Equal(0f, LifeMath.Knock(0.2, 0.14, 2f));
        Assert.InRange(LifeMath.Knock(0.1, 0.14, 2f), 0.01f, 1.99f);

        Assert.Equal(1f, LifeMath.BodyAlpha(-0.3, 5, 0.5));
        Assert.Equal(1f, LifeMath.BodyAlpha(5, 5, 0.5));
        Assert.Equal(0.5f, LifeMath.BodyAlpha(5.25, 5, 0.5), 3);
        Assert.Equal(0f, LifeMath.BodyAlpha(6, 5, 0.5));
    }

    [Fact]
    public void TheDiceRepeatFromTheSameSeedAndStayInTheirRanges()
    {
        var a = new LifeMath.Dice(42);
        var b = new LifeMath.Dice(42);
        var zero = new LifeMath.Dice(0);
        for (int i = 0; i < 100; i++)
        {
            Assert.Equal(a.Next(), b.Next());
            float unit = a.Unit();
            b.Unit();
            Assert.InRange(unit, 0f, 0.9999999f);
            Assert.InRange(a.Range(-3f, 4f), -3f, 4f);
            b.Range(-3f, 4f);
            Assert.InRange(a.Below(5), 0, 4);
            b.Below(5);
            Assert.NotEqual(0u, zero.Next());
        }

        Assert.Equal(0, a.Below(1));
        Assert.NotEqual(LifeMath.Hash(1, 1), LifeMath.Hash(1, 2));
        Assert.NotEqual(LifeMath.Hash(1, 1), LifeMath.Hash(2, 1));
    }
}
