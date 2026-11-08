using Game.World;

namespace Core.Tests.World;

/// <summary>
/// The show of the battle (iteration 2, Б3, 03_combat_design §2): the shared crowd keeps the drawn bodies of different sides apart,
/// and the arithmetic of a blow, a recoil, a parry and an arrow's arc.
/// </summary>
public sealed class CrowdSolverTests
{
    private const float Tolerance = 0.01f;

    [Fact]
    public void TwoFoesDrawnOnOnePointEndAtLeastTheGapApartEachMovedHalf()
    {
        var solver = new CrowdSolver();
        solver.Begin();
        int orc = solver.Add(100, 50, 2);
        int guard = solver.Add(100, 50, 0);
        solver.Solve();

        (float ox, float oy) = solver.PositionOf(orc);
        (float gx, float gy) = solver.PositionOf(guard);
        float distance = MathF.Sqrt(((ox - gx) * (ox - gx)) + ((oy - gy) * (oy - gy)));
        Assert.True(distance >= CrowdSolver.MinGap - Tolerance, $"{distance} px apart");
        Assert.True(solver.LastMinGap >= CrowdSolver.MinGap - Tolerance);

        // Half each way: the middle stays where they stood.
        Assert.Equal(100f, (ox + gx) / 2, 3);
        Assert.Equal(50f, (oy + gy) / 2, 3);
    }

    [Fact]
    public void BodiesOfOneSideAreLeftWhereTheyStand()
    {
        var solver = new CrowdSolver();
        solver.Begin();
        solver.Add(10, 10, 0);
        solver.Add(11, 10, 0);
        solver.Add(10, 11, 0);
        solver.Solve();

        for (int i = 0; i < solver.Count; i++)
        {
            Assert.Equal((0f, 0f), solver.PushOf(i));
        }

        Assert.Equal(float.PositiveInfinity, solver.LastMinGap);
    }

    [Fact]
    public void ACrowdOfThreeAgainstThreeInContactIsPulledApartAndFarBodiesDoNotMove()
    {
        var solver = new CrowdSolver();
        solver.Begin();
        (float X, float Y, int Side)[] bodies =
        [
            (0, 0, 2), (3, 1, 2), (1, 3, 2),
            (2, 2, 0), (4, 0, 0), (0, 4, 0),
            (400, 400, 2), (300, 300, 0),
        ];
        foreach ((float x, float y, int side) in bodies)
        {
            solver.Add(x, y, side);
        }

        solver.Solve();

        for (int i = 0; i < 6; i++)
        {
            for (int j = i + 1; j < 6; j++)
            {
                if (bodies[i].Side == bodies[j].Side)
                {
                    continue;
                }

                (float ax, float ay) = solver.PositionOf(i);
                (float bx, float by) = solver.PositionOf(j);
                float distance = MathF.Sqrt(((ax - bx) * (ax - bx)) + ((ay - by) * (ay - by)));
                Assert.True(distance >= CrowdSolver.MinGap - Tolerance, $"bodies {i} and {j} are {distance} px apart");
            }
        }

        Assert.Equal((0f, 0f), solver.PushOf(6));
        Assert.Equal((0f, 0f), solver.PushOf(7));
        Assert.True(solver.LastMinGap >= CrowdSolver.MinGap - Tolerance, $"least gap {solver.LastMinGap}");
    }

    [Fact]
    public void TheSameBodiesAreAlwaysPushedTheSameWay()
    {
        (float X, float Y) First()
        {
            var solver = new CrowdSolver();
            solver.Begin();
            solver.Add(5, 5, 1);
            solver.Add(5, 5, 2);
            solver.Add(6, 5, 0);
            solver.Solve();
            return solver.PushOf(0);
        }

        Assert.Equal(First(), First());
    }

    [Fact]
    public void ABlowLungesOutAndBackAndPushesTheStruckThreeOrSixPixels()
    {
        Assert.Equal(0f, LifeMath.Lunge(0));
        Assert.Equal(LifeMath.LungePixels, LifeMath.Lunge(LifeMath.LungeOutSeconds), 3);
        Assert.Equal(LifeMath.LungePixels / 2, LifeMath.Lunge(LifeMath.LungeOutSeconds / 2), 3);
        Assert.Equal(0f, LifeMath.Lunge(LifeMath.LungeOutSeconds + LifeMath.LungeBackSeconds));
        Assert.Equal(0f, LifeMath.Lunge(-0.01));

        Assert.Equal(0f, LifeMath.RecoilPixels(0, 100));
        Assert.Equal(LifeMath.RecoilLightPixels, LifeMath.RecoilPixels(59, 100));
        Assert.Equal(LifeMath.RecoilHeavyPixels, LifeMath.RecoilPixels(60, 100));
        Assert.Equal(3f, LifeMath.RecoilLightPixels);
        Assert.Equal(6f, LifeMath.RecoilHeavyPixels);
    }

    [Theory]
    [InlineData(0, 8, 12, true)]
    [InlineData(8, 8, 12, true)]
    [InlineData(9, 8, 12, false)]
    [InlineData(12, 8, 12, false)]
    [InlineData(5, 8, 12, true)]
    [InlineData(10, 10, 10, false)]
    public void ABlowInTheLowerQuarterOfItsRollIsParried(int damage, int min, int max, bool parried) =>
        Assert.Equal(parried, LifeMath.IsParry(damage, min, max));

    [Fact]
    public void AnArrowFliesOnAnArcThatGrowsWithTheDistanceUpToItsCap()
    {
        Assert.Equal(6f, LifeMath.ArcHeight(0));
        Assert.Equal(16f, LifeMath.ArcHeight(5));
        Assert.Equal(28f, LifeMath.ArcHeight(11));
        Assert.Equal(28f, LifeMath.ArcHeight(40));

        Assert.Equal(0f, LifeMath.ArcLift(0, 20));
        Assert.Equal(20f, LifeMath.ArcLift(0.5, 20), 3);
        Assert.Equal(0f, LifeMath.ArcLift(1, 20), 3);
        Assert.True(LifeMath.ArcSlope(0.1, 20) > 0 && LifeMath.ArcSlope(0.9, 20) < 0);
        Assert.Equal(0f, LifeMath.ArcSlope(0.5, 20), 3);
    }
}
