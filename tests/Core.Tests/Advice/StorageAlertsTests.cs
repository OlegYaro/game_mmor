using Core.Economy;
using Core.Entities;
using Game.Advice;

namespace Core.Tests.Advice;

/// <summary>
/// The storage fill's colour and toasts (wave 1a, UI-006, UI-007): by the event of crossing a line, not once a day per item; no
/// flicker at the line; a gap between two toasts; a silent first look. The thresholds live in data/ui/advisor.json since step 2 wave 2.5.
/// </summary>
public sealed class StorageAlertsTests
{
    private static readonly AdvisorAlerts _alerts = new(StorageWarnPermille: 800, StorageFullPermille: 1000, StorageRearmPermille: 700, StorageToastGapSeconds: 30);

    // Step 2 wave 2.3г: the fill counts units; twenty units keep the thresholds readable (16 of 20 = 800‰).
    private static StorageFill Fill(int used, int capacity = 20) => new(used, capacity, [new StorageUnits(new EntityId(1, 0), used, capacity)]);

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

    [Theory]
    [InlineData(0, 0, StorageAlert.None)]
    [InlineData(1599, 2000, StorageAlert.None)]
    [InlineData(1600, 2000, StorageAlert.AlmostFull)]
    [InlineData(1999, 2000, StorageAlert.AlmostFull)]
    [InlineData(2000, 2000, StorageAlert.Full)]
    [InlineData(2100, 2000, StorageAlert.Full)]
    public void OneStorageWarnsFromTheWarningShareAndSaysFullAtItsCapacity(int used, int capacity, StorageAlert alert) =>
        Assert.Equal(alert, StorageAlerts.WarningOf(_alerts, used, capacity));

    [Fact]
    public void TheDataWarnsFromNinetyPercentAndRearmsBelowIt()
    {
        // Step 2 wave 2.3г: «Склад: N из M» turns amber at 90 % of the capacity in units and red when full.
        AdvisorAlerts data = AdvisorTests.Data.Alerts;
        Assert.Equal(900, data.StorageWarnPermille);
        Assert.Equal(1000, data.StorageFullPermille);
        Assert.True(data.StorageRearmPermille < data.StorageWarnPermille);
        Assert.Equal(StorageAlert.None, StorageAlerts.WarningOf(data, 1799, 2000));
        Assert.Equal(StorageAlert.AlmostFull, StorageAlerts.WarningOf(data, 1800, 2000));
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
