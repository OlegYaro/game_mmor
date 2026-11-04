using Core.Economy;
using Core.Entities;
using Game.Goals;

namespace Core.Tests.Goals;

/// <summary>
/// The storage fill's colour and toasts (wave 1a, UI-006, UI-007): by the event of crossing a line, not once a day per item; no
/// flicker at the line; a gap between two toasts; a silent first look.
/// </summary>
public sealed class StorageAlertsTests
{
    private static readonly GoalAlerts _alerts = new(StorageWarnPermille: 800, StorageFullPermille: 1000, StorageRearmPermille: 700, StorageToastGapSeconds: 30);

    private static StorageFill Fill(int used, int capacity = 20) => new(used, capacity, [new StorageStacks(new EntityId(1, 0), used, capacity)]);

    [Theory]
    [InlineData(0, 0, StockLevel.Normal)]
    [InlineData(15, 20, StockLevel.Normal)]
    [InlineData(16, 20, StockLevel.Low)]
    [InlineData(19, 20, StockLevel.Low)]
    [InlineData(20, 20, StockLevel.None)]
    public void TheColourFollowsTheThresholds(int used, int capacity, StockLevel level) =>
        Assert.Equal(level, new StorageAlerts(_alerts).LevelOf(Fill(used, capacity)));

    [Fact]
    public void EachLineCrossedUpwardsToastsOnceAndAgainOnlyAfterTheFillFellBelowTheRearmLine()
    {
        var alerts = new StorageAlerts(_alerts);
        Assert.Equal(StorageAlert.None, alerts.Observe(Fill(10), 0));
        Assert.Equal(StorageAlert.AlmostFull, alerts.Observe(Fill(16), 100));
        Assert.Equal(StorageAlert.None, alerts.Observe(Fill(17), 200));
        Assert.Equal(StorageAlert.None, alerts.Observe(Fill(15), 300)); // 750‰: above the rearm line, no flicker
        Assert.Equal(StorageAlert.None, alerts.Observe(Fill(16), 400));
        Assert.Equal(StorageAlert.Full, alerts.Observe(Fill(20), 500));
        Assert.Equal(StorageAlert.None, alerts.Observe(Fill(19), 600));
        Assert.Equal(StorageAlert.None, alerts.Observe(Fill(20), 700));
        Assert.Equal(StorageAlert.None, alerts.Observe(Fill(13), 800)); // 650‰: rearmed
        Assert.Equal(StorageAlert.Full, alerts.Observe(Fill(20), 900));
    }

    [Fact]
    public void TwoToastsKeepTheGapAndAHeldToastComesWhenItPassed()
    {
        var alerts = new StorageAlerts(_alerts);
        alerts.Observe(Fill(0), 0);
        Assert.Equal(StorageAlert.AlmostFull, alerts.Observe(Fill(16), 10));
        Assert.Equal(StorageAlert.None, alerts.Observe(Fill(20), 20)); // 10 s later: held
        Assert.Equal(StorageAlert.Full, alerts.Observe(Fill(20), 40));
    }

    [Fact]
    public void TheFirstLookIsSilentAndAResetMakesTheNextOneSilentAgain()
    {
        var alerts = new StorageAlerts(_alerts);
        Assert.Equal(StorageAlert.None, alerts.Observe(Fill(20), 0)); // a loaded full storage: red, no toast
        Assert.Equal(StorageAlert.None, alerts.Observe(Fill(20), 100));
        alerts.Reset();
        Assert.Equal(StorageAlert.None, alerts.Observe(Fill(16), 200));
        Assert.Equal(StorageAlert.Full, alerts.Observe(Fill(20), 300));
    }
}
