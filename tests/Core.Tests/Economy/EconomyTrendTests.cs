using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Economy;
using Core.Entities;
using Core.Residents;
using Core.Save;
using Core.Sim;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Economy;

/// <summary>
/// The top bar's trend (FR-UI-01, FR-ECO-08, docs/research/resource-bar.md 5.2): daily snapshots of the ledger in a ring
/// buffer give "inflow minus outflow per day" over a window of completed days, whole numbers rounded toward zero; spending,
/// gifts and refunds stay out; the buffer is presentation only (not saved, not hashed) and starts again after a load.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class EconomyTrendTests
{
    private const int TicksPerDay = 100;
    private static readonly DefId _item = new(1);
    private static readonly DefId _other = new(2);

    // Takes the snapshot of day `day` (its first tick).
    private static void Day(EconomyTrend trend, EconomyLedger ledger, long day) => trend.Observe(day * TicksPerDay, TicksPerDay, ledger);

    [Fact]
    [Trait("Req", "FR-UI-01")]
    public void TheTrendIsInflowMinusOutflowOfTheCompletedDay()
    {
        var ledger = new EconomyLedger(4);
        var trend = new EconomyTrend(4);
        Day(trend, ledger, 0);
        Assert.False(trend.Get(_item, 3).Known); // no full day yet: no trend is made up

        ledger.Add(LedgerFlow.Gathered, _item, 30);
        ledger.Add(LedgerFlow.Eaten, _item, 10);
        trend.Observe(50, TicksPerDay, ledger); // not a day boundary
        Assert.Equal(1, trend.Snapshots);
        Day(trend, ledger, 1);

        ItemTrend t = trend.Get(_item, 3);
        Assert.Equal(new ItemTrend(1, 30, 10, 0), t);
        Assert.True(t.Known);
        Assert.Equal(20, t.NetPerDay);
        Assert.True(trend.Get(_other, 3) is { Known: true, Idle: true, NetPerDay: 0 });
        Assert.Equal(0, trend.Get(new DefId(99), 3).In); // an id beyond the content: nothing
    }

    [Fact]
    [Trait("Req", "FR-UI-01")]
    public void SpendingGiftsAndRefundsStayOutOfTheTrend()
    {
        var ledger = new EconomyLedger(4);
        var trend = new EconomyTrend(4);
        Day(trend, ledger, 0);
        ledger.Add(LedgerFlow.Spent, _item, 50);
        ledger.Add(LedgerFlow.Given, _item, 40);
        ledger.Add(LedgerFlow.Refunded, _item, 7);
        ledger.Add(LedgerFlow.Gathered, _item, 1);
        ledger.Add(LedgerFlow.Harvested, _item, 5);
        ledger.Add(LedgerFlow.Taxed, _item, 6);
        ledger.Add(LedgerFlow.Produced, _item, 3);
        ledger.Add(LedgerFlow.Found, _item, 4);
        ledger.Add(LedgerFlow.Eaten, _item, 8);
        ledger.Add(LedgerFlow.Consumed, _item, 2);
        ledger.Add(LedgerFlow.Lost, _item, 1);
        Day(trend, ledger, 1);

        ItemTrend t = trend.Get(_item, 1);
        Assert.Equal(19, t.In); // gathered, harvested, taxed, produced, found
        Assert.Equal(11, t.Out); // eaten, consumed, lost
        Assert.Equal(50, t.Spent); // shown apart
        Assert.Equal(8, t.NetPerDay);
        Assert.Equal(50, t.SpentPerDay);
    }

    [Fact]
    [Trait("Req", "FR-UI-01")]
    public void TheWindowAveragesTheLastDaysRoundingTowardZero()
    {
        var ledger = new EconomyLedger(4);
        var trend = new EconomyTrend(4);
        Day(trend, ledger, 0);
        int[] nets = [10, -1, -4, 0];
        for (int d = 0; d < nets.Length; d++)
        {
            if (nets[d] > 0)
            {
                ledger.Add(LedgerFlow.Gathered, _item, nets[d]);
            }
            else
            {
                ledger.Add(LedgerFlow.Eaten, _item, -nets[d]);
            }

            Day(trend, ledger, d + 1);
        }

        Assert.Equal(0, trend.Get(_item, 1).NetPerDay); // the last day only
        Assert.Equal(-2, trend.Get(_item, 2).NetPerDay); // (-4 + 0) / 2
        Assert.Equal(-1, trend.Get(_item, 3).NetPerDay); // (-1 - 4 + 0) / 3 = -1.67 toward zero
        ItemTrend all = trend.Get(_item, 10); // more than there is: the 4 days held
        Assert.Equal(4, all.Days);
        Assert.Equal(1, all.NetPerDay); // (10 - 1 - 4 + 0) / 4 = 1.25
        Assert.Equal(4, trend.CompletedDays(EconomyTrend.MaxWindowDays + 5));
    }

    [Fact]
    [Trait("Req", "FR-UI-01")]
    public void TheRingKeepsTheNewestDaysAndAGapStartsAgain()
    {
        var ledger = new EconomyLedger(4);
        var trend = new EconomyTrend(4);
        for (int d = 0; d <= 30; d++)
        {
            Day(trend, ledger, d);
            Day(trend, ledger, d); // the same day twice is one snapshot
            ledger.Add(LedgerFlow.Gathered, _item, d + 1);
        }

        // Days 17..30 brought 17+18+...+30 = 329 (day d's flows land before the snapshot of day d + 1).
        ItemTrend t = trend.Get(_item, EconomyTrend.MaxWindowDays);
        Assert.Equal(EconomyTrend.MaxWindowDays, t.Days);
        Assert.Equal(Enumerable.Range(17, 14).Sum(), (int)t.In);
        Assert.Equal(30, trend.NewestDay);

        Day(trend, ledger, 32); // day 31 was skipped: no trend until a full day is watched again
        Assert.Equal(0, trend.CompletedDays(3));
        Assert.False(trend.Get(_item, 3).Known);
        Day(trend, ledger, 33);
        Assert.True(trend.Get(_item, 3).Known);

        trend.Clear();
        Assert.Equal(-1, trend.NewestDay);
        trend.Observe(5, 0, ledger); // no day length: nothing
        Assert.Equal(0, trend.Snapshots);
    }

    [Fact]
    [Trait("Req", "FR-UI-01")]
    [Trait("Req", "FR-ECO-10")]
    public void TheSimulationFeedsTheTrendAtDayBoundariesAndFoodTurnsIntoDays()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        for (int i = 0; i < 3; i++)
        {
            SpawnIdle(sim, "blacksmith"); // no job: the stock changes only by eating
        }

        Fill(sim, storage, "berries", 100);
        Assert.False(ResourceOverview.TrendOf(sim, Item(sim, "berries")).Known);

        StepToDay(sim, 3);
        sim.Step();
        ItemTrend berries = ResourceOverview.TrendOf(sim, Item(sim, "berries"));
        Assert.True(berries.Known);
        Assert.Equal(Math.Min(3, sim.Content.Economy.TrendWindowDays), berries.Days); // the game began at tick 0: days 0, 1 and 2 are complete
        Assert.Equal(-12, berries.NetPerDay); // 3 residents × 4 food units a day

        ResourceOverview overview = ResourceOverview.Capture(sim);
        ResourceGroup food = overview.Group(ItemUiGroups.Food)!;
        Assert.Equal(FoodSupply.DaysLeft(sim), food.Value);
        Assert.Equal(-12, food.Trend.NetPerDay); // in food units (berries give 1)
        Assert.Equal(FoodSupply.Stored(sim) / 12, food.DaysToEmpty);
        Assert.Equal(overview.FoodStored, FoodSupply.Stored(sim));
        Assert.Equal(12, overview.FoodNeed);
    }

    [Fact]
    [Trait("Req", "FR-UI-01")]
    [Trait("Req", "NFR-02")]
    public void TwoRunsGiveTheSameTrend()
    {
        static ItemTrend Run()
        {
            (Simulation sim, EntityId storage) = NewSettlement();
            Spawn(sim, "lumberjack");
            SpawnIdle(sim, "blacksmith");
            Fill(sim, storage, "vegetable", 40);
            StepToDay(sim, 3);
            return ResourceOverview.TrendOf(sim, Item(sim, "wood")).Plus(ResourceOverview.TrendOf(sim, Item(sim, "vegetable")));
        }

        ItemTrend first = Run();
        Assert.True(first.Known);
        Assert.Equal(first, Run());
    }

    [Fact]
    [Trait("Req", "FR-UI-01")]
    [Trait("Req", "FR-SAVE-04")]
    public void TheTrendIsNeitherSavedNorHashedAndALoadStartsItAgain()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        SpawnIdle(sim, "blacksmith");
        Fill(sim, storage, "berries", 50);
        StepToDay(sim, 2);
        sim.Step(7);
        Assert.True(sim.World!.Trend.Snapshots > 1);
        SubsystemHashes hashes = sim.ComputeHashes();
        byte[] bytes = SaveGame.ToBytes(sim);

        SaveLoadResult loaded = SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(0, copy.World!.Trend.Snapshots);
        Assert.False(ResourceOverview.TrendOf(copy, Item(copy, "berries")).Known);
        Assert.Null(hashes.FindFirstMismatch(copy.ComputeHashes()));
        Assert.Equal(bytes, SaveGame.ToBytes(copy));

        // Forgetting the trend changes nothing of the state either.
        sim.World.Trend.Clear();
        Assert.Null(hashes.FindFirstMismatch(sim.ComputeHashes()));
        Assert.Equal(bytes, SaveGame.ToBytes(sim));

        // Both go on alike; the loaded game knows a trend again once it watched a full day.
        StepToDay(copy, 3);
        Assert.False(ResourceOverview.TrendOf(copy, Item(copy, "berries")).Known); // day 2 was entered before the load
        StepToDay(copy, 4);
        copy.Step();
        Assert.Equal(-4, ResourceOverview.TrendOf(copy, Item(copy, "berries")).NetPerDay);
        StepToDay(sim, 4);
        sim.Step();
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
    }

    [Fact]
    [Trait("Req", "FR-UI-01")]
    public void TheOverviewGroupsItemsIntoSevenSlotsAndWarns()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        Fill(sim, storage, "wood", 30);
        Fill(sim, storage, "lumber", 20);
        Fill(sim, storage, "sword", 2);
        Fill(sim, storage, "bow", 1);
        Fill(sim, storage, "ore", 4);
        Fill(sim, storage, "ingot", 3);
        ResourceOverview overview = ResourceOverview.Capture(sim);
        EconomyBalanceDef balance = sim.Content.Economy;

        Assert.Equal(ItemUiGroups.All, overview.Groups.Select(g => g.Id));
        Assert.Equal(sim.Content.Items.Count, overview.Groups.Sum(g => g.Items.Count)); // every item is in a slot's list
        ResourceGroup wood = overview.Group(ItemUiGroups.Wood)!;
        Assert.Equal(Construction.CountAvailable(sim, Item(sim, "wood")), wood.Value); // lumber is listed, not counted
        Assert.Contains(wood.Items, i => i.Id == "lumber" && i.DetailOnly && i.Total == 20);
        Assert.Equal(7, overview.Group(ItemUiGroups.Metal)!.Value); // ore + ingots
        Assert.Equal(3, overview.Group(ItemUiGroups.Weapon)!.Value); // swords + bows
        Assert.Equal(StockLevel.Normal, wood.Level);
        Assert.Equal(-1, wood.DaysToEmpty); // no trend yet
        ResourceGroup stone = overview.Group(ItemUiGroups.Stone)!;
        Assert.Equal(stone.Value == 0 ? StockLevel.None : StockLevel.Normal, stone.Level); // empty is "none"
        Assert.Equal(StockLevel.Normal, overview.Group(ItemUiGroups.Food)!.Level); // nobody eats
        Assert.Equal(-1, overview.Group(ItemUiGroups.Food)!.Value);
        Assert.Null(overview.Group("residents"));

        // Food: 0 days is "none", fewer than lowFoodDays is "low".
        SpawnIdle(sim, "blacksmith");
        Assert.Equal(StockLevel.None, ResourceOverview.Capture(sim).Group(ItemUiGroups.Food)!.Level);
        long need = FoodSupply.DailyNeed(sim);
        int value = sim.Content.Get<ItemDef>(Item(sim, "bread")).FoodValue; // wave 3: a loaf feeds twice
        Fill(sim, storage, "bread", (int)(need * Math.Max(1, balance.LowFoodDays - 1) / value));
        ResourceGroup food = ResourceOverview.Capture(sim).Group(ItemUiGroups.Food)!;
        Assert.Equal(balance.LowFoodDays > 1 ? StockLevel.Low : StockLevel.Normal, food.Level);
        Fill(sim, storage, "bread", (int)(need * balance.LowFoodDays / value));
        Assert.Equal(StockLevel.Normal, ResourceOverview.Capture(sim).Group(ItemUiGroups.Food)!.Level);

        ResidentCounts residents = ResourceOverview.Capture(sim).Residents;
        Assert.Equal(sim.World!.Residents.Count, residents.Count);
        Assert.Equal(Housing.TotalFreePlaces(sim), residents.FreePlaces);
        Assert.Equal(sim.World.Residents.Values.ToArray().Count(r => r.State == ResidentState.Idle), residents.Idle);
    }

    [Fact]
    [Trait("Req", "FR-UI-01")]
    public void AFallingTrendMarksTheSlotLow()
    {
        var falling = new ItemTrend(2, 0, 10, 0); // −5 a day
        Assert.Equal(2, ResourceOverview.DaysToEmpty(12, falling));
        Assert.Equal(-1, ResourceOverview.DaysToEmpty(12, new ItemTrend(2, 10, 0, 0)));
        Assert.Equal(-1, ResourceOverview.DaysToEmpty(12, default));
        Assert.Equal(0, ResourceOverview.DaysToEmpty(-3, falling));

        (Simulation sim, EntityId storage) = NewSettlement();
        Fill(sim, storage, "berries", 2);
        SpawnIdle(sim, "blacksmith");
        SpawnIdle(sim, "blacksmith");
        Fill(sim, storage, "vegetable", 200);
        StepToDay(sim, 2);
        sim.Step();
        ResourceGroup food = ResourceOverview.Capture(sim).Group(ItemUiGroups.Food)!;
        Assert.True(food.Trend.NetPerDay < 0);
        Assert.Equal(FoodSupply.Stored(sim) / -food.Trend.NetPerDay, food.DaysToEmpty);
        Assert.Equal(new ItemTrend(3, 3, 6, 9), new ItemTrend(3, 1, 2, 3).Times(3));
        Assert.Equal(new ItemTrend(3, 2, 4, 6), new ItemTrend(3, 1, 2, 3).Plus(new ItemTrend(0, 1, 2, 3)));
        Assert.Equal(0, default(ItemTrend).InPerDay + default(ItemTrend).OutPerDay + default(ItemTrend).SpentPerDay);
    }
}
