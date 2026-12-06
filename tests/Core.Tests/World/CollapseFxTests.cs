using Core.Combat;
using Game.World;

namespace Core.Tests.World;

// Q16 (VIS-24): a broken gate or a breached wall falls as a picture.
public sealed class CollapseFxTests
{
    [Fact]
    public void OnlyABreakBringsABuildingDown()
    {
        Assert.True(CollapseFx.Falls(CombatEventKind.GateBroken));
        Assert.True(CollapseFx.Falls(CombatEventKind.WallBreached));
        Assert.False(CollapseFx.Falls(CombatEventKind.GateRestored));
        Assert.False(CollapseFx.Falls(CombatEventKind.EngineDestroyed));
    }

    [Fact]
    public void ItLeansFasterAsItFallsAndFadesAtTheEnd()
    {
        Assert.Equal((0.0, 0.0, 1.0), CollapseFx.At(0, 1));
        (double tiltEnd, double sinkEnd, double alphaEnd) = CollapseFx.At(CollapseFx.Seconds, -1);
        Assert.Equal(-CollapseFx.MaxTiltDegrees, tiltEnd, 6);
        Assert.Equal(CollapseFx.SinkPixels, sinkEnd, 6);
        Assert.Equal(0.0, alphaEnd, 6);

        (double early, _, double alphaEarly) = CollapseFx.At(CollapseFx.Seconds / 4, 1);
        (double late, _, _) = CollapseFx.At(CollapseFx.Seconds * 3 / 4, 1);
        Assert.Equal(1.0, alphaEarly);
        Assert.True(late - early > early, "the second half leans more than the first (it falls)");
    }

    [Fact]
    public void TheSideIsTheSameForOnePlaceAndBothSidesHappen()
    {
        Assert.Equal(CollapseFx.SideOf(10, 12), CollapseFx.SideOf(10, 12));
        Assert.Contains(1, new[] { CollapseFx.SideOf(0, 0), CollapseFx.SideOf(1, 0) });
        Assert.Contains(-1, new[] { CollapseFx.SideOf(0, 0), CollapseFx.SideOf(1, 0) });
    }
}
