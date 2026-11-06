using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Sim;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Economy;

/// <summary>
/// The sources behind the trend (wave 2-E, B3, 04_ui_design.md "from / to"): <see cref="EconomyTrend.Buckets"/> split an item's
/// inflow, outflow and spending by ledger flow without changing what is saved or hashed, and the buckets of a direction always
/// add up to its total in <see cref="ItemTrend"/>; <see cref="ItemRoutes"/> names the buildings that make and use an item.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class EconomyTrendSourceTests
{
    private const int TicksPerDay = 100;
    private const int Items = 3;

    private static readonly LedgerFlow[] _allFlows = Enum.GetValues<LedgerFlow>();

    private static void Day(EconomyTrend trend, EconomyLedger ledger, long day) => trend.Observe(day * TicksPerDay, TicksPerDay, ledger);

    // A small linear congruential generator: the same numbers on every run and machine.
    private static uint Next(ref uint state)
    {
        state = unchecked((state * 1664525u) + 1013904223u);
        return state >> 8;
    }

    private static long SumOf(IReadOnlyList<FlowBucket> buckets, Func<FlowBucket, bool> pick) => buckets.Where(pick).Sum(b => b.Amount);

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void TheBucketsOfADirectionAddUpToItsTotalForAnyFlowsAndWindow()
    {
        var ledger = new EconomyLedger(Items);
        var trend = new EconomyTrend(Items);
        uint state = 12345;
        Day(trend, ledger, 0);
        for (int day = 1; day <= 40; day++)
        {
            int adds = (int)(Next(ref state) % 12);
            for (int a = 0; a < adds; a++)
            {
                LedgerFlow flow = _allFlows[(int)(Next(ref state) % (uint)_allFlows.Length)];
                var item = new DefId(1 + (int)(Next(ref state) % Items));
                ledger.Add(flow, item, (int)(Next(ref state) % 50));
            }

            Day(trend, ledger, day);
            for (int window = 1; window <= EconomyTrend.MaxWindowDays + 2; window++)
            {
                for (int i = 1; i <= Items; i++)
                {
                    var item = new DefId(i);
                    ItemTrend total = trend.Get(item, window);
                    IReadOnlyList<FlowBucket> buckets = trend.Buckets(item, window);
                    Assert.Equal(total.In, SumOf(buckets, b => b.IsInflow));
                    Assert.Equal(total.Out, SumOf(buckets, b => b.IsOutflow));
                    Assert.Equal(total.Spent, SumOf(buckets, b => b.Flow == LedgerFlow.Spent));
                    Assert.All(buckets, b => Assert.True(b.Amount > 0));
                }
            }
        }
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void EachFlowLandsInItsOwnBucketInAFixedOrderAndGiftsAndRefundsStayOut()
    {
        var ledger = new EconomyLedger(Items);
        var trend = new EconomyTrend(Items);
        var item = new DefId(1);
        Day(trend, ledger, 0);
        ledger.Add(LedgerFlow.Lost, item, 1);
        ledger.Add(LedgerFlow.Found, item, 2);
        ledger.Add(LedgerFlow.Spent, item, 3);
        ledger.Add(LedgerFlow.Gathered, item, 4);
        ledger.Add(LedgerFlow.Eaten, item, 5);
        ledger.Add(LedgerFlow.Given, item, 6);
        ledger.Add(LedgerFlow.Refunded, item, 7);
        ledger.Add(LedgerFlow.Tribute, item, 8);
        Day(trend, ledger, 1);

        IReadOnlyList<FlowBucket> buckets = trend.Buckets(item, 1);
        Assert.Equal(
            [
                new FlowBucket(LedgerFlow.Gathered, 4),
                new FlowBucket(LedgerFlow.Found, 2),
                new FlowBucket(LedgerFlow.Eaten, 5),
                new FlowBucket(LedgerFlow.Lost, 1),
                new FlowBucket(LedgerFlow.Spent, 3),
            ],
            buckets);
        Assert.True(buckets[0].IsInflow && !buckets[0].IsOutflow);
        Assert.True(buckets[2].IsOutflow && !buckets[2].IsInflow);
        Assert.False(buckets[4].IsInflow || buckets[4].IsOutflow);
        Assert.Equal(2, buckets[0].PerDay(2));
        Assert.Equal(0, buckets[0].PerDay(0));
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void NoBucketsWithoutAFullDayForAnUnknownItemOrAfterClear()
    {
        var ledger = new EconomyLedger(Items);
        var trend = new EconomyTrend(Items);
        Day(trend, ledger, 0);
        ledger.Add(LedgerFlow.Gathered, new DefId(1), 9);
        Assert.Empty(trend.Buckets(new DefId(1), 3)); // one snapshot is no day yet
        Day(trend, ledger, 1);
        Assert.Single(trend.Buckets(new DefId(1), 3));
        Assert.Empty(trend.Buckets(new DefId(2), 3)); // idle item
        Assert.Empty(trend.Buckets(new DefId(0), 3));
        Assert.Empty(trend.Buckets(new DefId(Items + 5), 3));
        trend.Clear();
        Assert.Empty(trend.Buckets(new DefId(1), 3));
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void TheBucketsFollowTheRingWhenOldDaysFallOut()
    {
        var ledger = new EconomyLedger(Items);
        var trend = new EconomyTrend(Items);
        var item = new DefId(2);
        for (int d = 0; d <= 30; d++)
        {
            Day(trend, ledger, d);
            ledger.Add(LedgerFlow.Harvested, item, 2);
            ledger.Add(LedgerFlow.Consumed, item, d % 2);
        }

        IReadOnlyList<FlowBucket> buckets = trend.Buckets(item, 3);
        Assert.Equal(6, buckets.Single(b => b.Flow == LedgerFlow.Harvested).Amount); // the last three days, 2 each
        Assert.Equal(trend.Get(item, 3).Out, buckets.Where(b => b.IsOutflow).Sum(b => b.Amount));
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    [Trait("Req", "NFR-02")]
    public void ASimulationGivesTheSameBucketsTwiceAndTheyAddUp()
    {
        static (ItemTrend Total, FlowBucket[] Buckets) Run()
        {
            (Simulation sim, EntityId storage) = NewSettlement();
            Spawn(sim, "lumberjack");
            SpawnIdle(sim, "blacksmith");
            Fill(sim, storage, "berries", 40);
            StepToDay(sim, 4);
            sim.Step();
            DefId wood = Item(sim, "wood");
            int window = sim.Content.Economy.TrendWindowDays;
            FlowBucket[] buckets = [.. sim.World!.Trend.Buckets(wood, window)];
            ItemTrend total = ResourceOverview.TrendOf(sim, wood);
            Assert.Equal(total.In, SumOf(buckets, b => b.IsInflow));
            Assert.Equal(total.Out, SumOf(buckets, b => b.IsOutflow));
            Assert.Equal(total.Spent, SumOf(buckets, b => b.Flow == LedgerFlow.Spent));
            return (total, buckets);
        }

        (ItemTrend total, FlowBucket[] buckets) = Run();
        Assert.True(total.Known);
        Assert.Contains(buckets, b => b.Flow == LedgerFlow.Gathered); // the lumberjack's wood is a gathering bucket
        (ItemTrend again, FlowBucket[] bucketsAgain) = Run();
        Assert.Equal(total, again);
        Assert.Equal(buckets, bucketsAgain);
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void TheRoutesNameTheBuildingsThatMakeAndUseAnItem()
    {
        (Simulation sim, _) = NewSettlement();
        ContentCatalog content = sim.Content;

        ItemRoutes lumber = ItemRoutes.Of(content, Item(sim, "lumber"));
        Assert.Contains("sawmill", lumber.MadeBy);
        Assert.True(lumber.Built); // buildings cost boards
        Assert.NotEmpty(lumber.ShotBy); // archers shoot them
        Assert.False(lumber.Edible);

        ItemRoutes wood = ItemRoutes.Of(content, Item(sim, "wood"));
        Assert.Contains("sawmill", wood.UsedBy);
        Assert.Empty(wood.MadeBy); // wood is gathered from trees by residents, no building makes it
        Assert.Empty(wood.ShotBy);

        Assert.NotEmpty(ItemRoutes.Of(content, Item(sim, "vegetable")).MadeBy); // a field's yield
        Assert.True(ItemRoutes.Of(content, Item(sim, "berries")).Edible);
        Assert.NotEmpty(ItemRoutes.Of(content, Item(sim, "ore")).MadeBy); // a mine's ore comes from its vein
        Assert.Equal(lumber.MadeBy.Distinct().Count(), lumber.MadeBy.Count);
    }
}
