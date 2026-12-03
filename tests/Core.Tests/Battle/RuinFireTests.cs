using Game.World;

namespace Core.Tests.Battle;

/// <summary>
/// VIS-06: a hut of a camp the player burnt down burns for <see cref="RuinFire.BurnHours"/> game hours, smoulders for
/// <see cref="RuinFire.SmoulderHours"/> more and then lies cold, counted in the simulation's ticks (<see cref="RuinFire.StageAt"/>).
/// </summary>
public sealed class RuinFireTests
{
    private const int TicksPerDay = 2400;
    private const int Hour = TicksPerDay / 24;

    [Fact]
    [Trait("Req", "FR-WAR")]
    public void FreshRubbleBurnsThenSmouldersThenLiesCold()
    {
        long burnt = 5000;
        Assert.Equal(RuinStage.Burning, RuinFire.StageAt(burnt, burnt, TicksPerDay));
        Assert.Equal(RuinStage.Burning, RuinFire.StageAt(burnt, burnt + (RuinFire.BurnHours * Hour) - 1, TicksPerDay));
        Assert.Equal(RuinStage.Smouldering, RuinFire.StageAt(burnt, burnt + (RuinFire.BurnHours * Hour), TicksPerDay));
        Assert.Equal(RuinStage.Smouldering, RuinFire.StageAt(burnt, burnt + ((RuinFire.BurnHours + RuinFire.SmoulderHours) * Hour) - 1, TicksPerDay));
        Assert.Equal(RuinStage.Cold, RuinFire.StageAt(burnt, burnt + ((RuinFire.BurnHours + RuinFire.SmoulderHours) * Hour), TicksPerDay));
    }

    [Fact]
    [Trait("Req", "FR-WAR")]
    public void ATickBeforeTheFireAndATinyDayStillGiveAStage()
    {
        Assert.Equal(RuinStage.Burning, RuinFire.StageAt(100, 50, TicksPerDay));
        Assert.Equal(RuinStage.Burning, RuinFire.StageAt(0, 0, 1));
        Assert.Equal(RuinStage.Cold, RuinFire.StageAt(0, 1000, 1));
    }
}
