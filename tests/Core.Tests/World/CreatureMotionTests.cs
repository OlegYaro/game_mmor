using Game.World;

namespace Core.Tests.World;

/// <summary>The sampling and interpolation shared by the resident and the fighter layers (no Godot).</summary>
public sealed class CreatureMotionTests
{
    private const float Snap = 96f;

    [Theory]
    [InlineData(0f)]
    [InlineData(6f)]
    [InlineData(-9f)]
    public void AStandingCreatureKeepsItsDrawnHeightAndPointOverHundredFramesOnTenTicks(float lift)
    {
        var m = default(CreatureMotion);
        var ys = new HashSet<float>();
        var lifts = new HashSet<float>();
        var xs = new HashSet<float>();
        for (int tick = 0; tick < 10; tick++)
        {
            // The same Core point every tick; the first tick starts from it (a fresh slot).
            m.Sample(100f, 50f, lift, 0f, snap: tick == 0, Snap);
            for (int frame = 0; frame < 10; frame++)
            {
                m.Evaluate(frame / 6f > 1f ? 1f : frame / 6f);
                xs.Add(m.DrawnX);
                ys.Add(m.DrawnY);
                lifts.Add(m.DrawnLift);
            }
        }

        Assert.Single(xs);
        Assert.Single(ys);
        Assert.Single(lifts);
        Assert.Equal(lift, m.DrawnLift);
        Assert.Equal(50f, m.DrawnY);
    }

    [Fact]
    public void AWalkerMovesFromWhereItIsDrawnToTheNextTickAndSnapsWhenFarOrFresh()
    {
        var m = default(CreatureMotion);
        m.Sample(0f, 0f, 0f, 0f, snap: true, Snap);
        m.Aim(16f, 8f, 4f, 0f);
        m.Evaluate(0.5f);
        Assert.Equal(8f, m.DrawnX, 3);
        Assert.Equal(4f, m.DrawnY, 3);
        Assert.Equal(2f, m.DrawnLift, 3);

        // The next tick starts where it is drawn now, not at the sampled point.
        m.Sample(16f, 8f, 4f, 0f, snap: false, Snap);
        Assert.Equal(8f, m.PrevX, 3);
        Assert.Equal(2f, m.PrevLift, 3);
        m.Evaluate(1f);
        Assert.Equal(16f, m.DrawnX, 3);

        // A jump far away is not walked.
        m.Sample(1000f, 1000f, 0f, 0f, snap: false, Snap);
        Assert.Equal(1000f, m.PrevX);
        Assert.Equal(1000f, m.PrevY);

        // Jump() shows the sampled point exactly.
        m.Aim(5f, 5f, 1f, 0f);
        m.Jump();
        m.Evaluate(0.3f);
        Assert.Equal(1000f, m.DrawnX);
    }

    [Fact]
    public void ARaiseIsInterpolatedAndADeckPlacementReplacesTheEndOfThePath()
    {
        var m = default(CreatureMotion);
        m.Sample(0f, 0f, 0f, 0f, snap: true, Snap);
        m.Aim(0f, 0f, 0f, 10f);
        m.Evaluate(0.5f);
        Assert.Equal(5f, m.DrawnRaise, 3);

        m.Sample(0f, 0f, 0f, 10f, snap: false, Snap);
        m.StartAt(3f, 3f, 2f, 20f);
        m.Place(3f, 3f, 2f, 20f);
        m.Evaluate(0.5f);
        Assert.Equal(3f, m.DrawnX);
        Assert.Equal(20f, m.DrawnRaise);
        Assert.Equal(3f, m.SampledX);
    }
}
