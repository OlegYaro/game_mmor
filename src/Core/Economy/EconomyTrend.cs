using Core.Content;

namespace Core.Economy;

/// <summary>
/// One item's regular flows over the last <see cref="Days"/> completed game days (<see cref="EconomyTrend"/>): what came in,
/// what went out and, apart, what was spent. Whole numbers; the per-day values divide by the days rounding toward zero.
/// </summary>
/// <param name="Days">Completed days the sums cover; 0 while no full day has been watched (after a start or a load).</param>
/// <param name="In">Gathered, harvested, taxed, produced and found over those days.</param>
/// <param name="Out">Eaten, consumed and lost over those days.</param>
/// <param name="Spent">Building costs, purchases and weapons handed out over those days (not part of the trend).</param>
public readonly record struct ItemTrend(int Days, long In, long Out, long Spent)
{
    /// <summary>True when at least one full day has been watched.</summary>
    public bool Known => Days > 0;

    /// <summary>True when nothing came in and nothing went out (a known trend of an idle item).</summary>
    public bool Idle => In == 0 && Out == 0;

    /// <summary>Inflow minus outflow per day, rounded toward zero; 0 when unknown.</summary>
    public long NetPerDay => Days > 0 ? (In - Out) / Days : 0;

    /// <summary>Inflow per day, rounded toward zero.</summary>
    public long InPerDay => Days > 0 ? In / Days : 0;

    /// <summary>Outflow per day, rounded toward zero.</summary>
    public long OutPerDay => Days > 0 ? Out / Days : 0;

    /// <summary>Spending per day, rounded toward zero.</summary>
    public long SpentPerDay => Days > 0 ? Spent / Days : 0;

    /// <summary>The sums of two trends over the same days (a slot adds up its items).</summary>
    public ItemTrend Plus(ItemTrend other) => new(Math.Max(Days, other.Days), In + other.In, Out + other.Out, Spent + other.Spent);

    /// <summary>This trend with every sum multiplied by <paramref name="factor"/> (food units per item).</summary>
    public ItemTrend Times(long factor) => new(Days, In * factor, Out * factor, Spent * factor);
}

/// <summary>One source's share of an item's flow over the trend's days (<see cref="EconomyTrend.Buckets"/>).</summary>
/// <param name="Flow">The ledger flow that moved the items: what gathered, harvested, taxed, produced or found them, or what ate, consumed, lost or spent them.</param>
/// <param name="Amount">Items moved over the days (more than 0).</param>
public readonly record struct FlowBucket(LedgerFlow Flow, long Amount)
{
    /// <summary>True for a flow that brings items in (part of <see cref="ItemTrend.In"/>).</summary>
    public bool IsInflow => EconomyTrend.InflowFlows.Contains(Flow);

    /// <summary>True for a flow that takes items out and counts in the trend (part of <see cref="ItemTrend.Out"/>).</summary>
    public bool IsOutflow => EconomyTrend.OutflowFlows.Contains(Flow);

    /// <summary>The amount per day over <paramref name="days"/>, rounded toward zero; 0 for no days.</summary>
    public long PerDay(int days) => days > 0 ? Amount / days : 0;
}

/// <summary>
/// Daily trend of every item for the top bar (FR-UI-01, FR-ECO-08, docs/research/resource-bar.md 5.2): at the first tick of
/// each game day the simulation hands the cumulative <see cref="EconomyLedger"/> to <see cref="Observe"/>, which keeps the
/// regular inflow, the regular outflow and the spending of every item in a ring buffer of <see cref="MaxWindowDays"/> + 1
/// snapshots; a trend is the difference between the newest snapshot and the one <c>days</c> before it. Spending
/// (<see cref="LedgerFlow.Spent"/>: building costs, purchases, weapons) is kept apart, so one building does not paint the
/// slot red for a day; <see cref="Buckets"/> split In, Out and Spent by the ledger flow that moved the items (the storage window's
/// "from / to" tooltip; wave 2-E), kept in the same ring and so never saved or hashed; start items, gifts and refunds (<see cref="LedgerFlow.Given"/>, <see cref="LedgerFlow.Refunded"/>)
/// are left out. Like the ledger it is presentation only: whole numbers, fed by the tick (never by frame time), not part of
/// the state, not saved and not hashed; after a load it starts empty and knows a trend again after one full day. Items in
/// residents' loads and workshop buffers are in the ledger but not in the stock, so the trend is "inflow minus outflow",
/// not "change of the stock".
/// </summary>
public sealed class EconomyTrend
{
    /// <summary>Most days a trend can average over (the buffer holds one snapshot more).</summary>
    public const int MaxWindowDays = 14;

    private const int Capacity = MaxWindowDays + 1;

    // The flows kept apart, in the order the buckets are listed: the inflow ones, the outflow ones, then the spending.
    private static readonly LedgerFlow[] _inflowFlows =
        [LedgerFlow.Gathered, LedgerFlow.Harvested, LedgerFlow.Taxed, LedgerFlow.Produced, LedgerFlow.Found];

    private static readonly LedgerFlow[] _outflowFlows = [LedgerFlow.Eaten, LedgerFlow.Consumed, LedgerFlow.Lost];

    private static readonly LedgerFlow[] _bucketFlows = [.. _inflowFlows, .. _outflowFlows, LedgerFlow.Spent];

    private readonly int _items;

    // One ring of cumulative snapshots per bucket flow (index = Capacity * items): the trend's In, Out and Spent are sums of
    // these, so the buckets of a direction always add up to its total.
    private readonly long[][] _flows;
    private readonly long[] _day = new long[Capacity];
    private int _count;
    private int _newest;

    /// <summary>Creates an empty trend for content ids 1..<paramref name="contentCount"/> (the ids of the ledger).</summary>
    public EconomyTrend(int contentCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(contentCount);
        _items = contentCount + 1;
        _flows = new long[_bucketFlows.Length][];
        for (int f = 0; f < _flows.Length; f++)
        {
            _flows[f] = new long[Capacity * _items];
        }
    }

    /// <summary>The flows that make up <see cref="ItemTrend.In"/>, in bucket order.</summary>
    public static IReadOnlyList<LedgerFlow> InflowFlows => _inflowFlows;

    /// <summary>The flows that make up <see cref="ItemTrend.Out"/>, in bucket order.</summary>
    public static IReadOnlyList<LedgerFlow> OutflowFlows => _outflowFlows;

    /// <summary>Snapshots held (0 after a start or a load until the first day boundary).</summary>
    public int Snapshots => _count;

    /// <summary>Day of the newest snapshot, or -1 when there is none.</summary>
    public long NewestDay => _count == 0 ? -1 : _day[_newest];

    /// <summary>Regular inflow of <paramref name="item"/>: gathered, harvested, taxed, produced and found.</summary>
    public static long RegularInflow(EconomyLedger ledger, DefId item)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        return ledger.Get(LedgerFlow.Gathered, item) + ledger.Get(LedgerFlow.Harvested, item) + ledger.Get(LedgerFlow.Taxed, item)
            + ledger.Get(LedgerFlow.Produced, item) + ledger.Get(LedgerFlow.Found, item);
    }

    /// <summary>Regular outflow of <paramref name="item"/>: eaten, consumed and lost.</summary>
    public static long RegularOutflow(EconomyLedger ledger, DefId item)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        return ledger.Get(LedgerFlow.Eaten, item) + ledger.Get(LedgerFlow.Consumed, item) + ledger.Get(LedgerFlow.Lost, item);
    }

    /// <summary>
    /// Takes the day's snapshot of <paramref name="ledger"/> when <paramref name="tick"/> (the ticks completed so far) is a day
    /// boundary; does nothing otherwise or when that day was taken already. A skipped day starts the buffer again.
    /// </summary>
    public void Observe(long tick, int ticksPerDay, EconomyLedger ledger)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        if (ticksPerDay <= 0 || tick < 0 || tick % ticksPerDay != 0)
        {
            return;
        }

        long day = tick / ticksPerDay;
        if (_count > 0 && day == _day[_newest])
        {
            return;
        }

        if (_count > 0 && day != _day[_newest] + 1)
        {
            _count = 0;
        }

        _newest = _count == 0 ? 0 : (_newest + 1) % Capacity;
        _day[_newest] = day;
        int row = _newest * _items;
        for (int f = 0; f < _flows.Length; f++)
        {
            long[] ring = _flows[f];
            for (int i = 1; i < _items; i++)
            {
                ring[row + i] = ledger.Get(_bucketFlows[f], new DefId(i));
            }
        }

        _count = Math.Min(_count + 1, Capacity);
    }

    /// <summary>Completed days a trend over <paramref name="window"/> days covers now: at most the window and the snapshots held minus one.</summary>
    public int CompletedDays(int window) => Math.Min(Math.Max(0, _count - 1), Math.Clamp(window, 1, MaxWindowDays));

    /// <summary>The trend of <paramref name="item"/> over the last <paramref name="window"/> completed days (fewer while the buffer fills).</summary>
    public ItemTrend Get(DefId item, int window)
    {
        int days = CompletedDays(window);
        if (days == 0 || item.Value <= 0 || item.Value >= _items)
        {
            return new ItemTrend(days, 0, 0, 0);
        }

        long inflow = 0;
        long outflow = 0;
        for (int f = 0; f < _inflowFlows.Length; f++)
        {
            inflow += Over(f, item, days);
        }

        for (int f = 0; f < _outflowFlows.Length; f++)
        {
            outflow += Over(_inflowFlows.Length + f, item, days);
        }

        return new ItemTrend(days, inflow, outflow, Over(_bucketFlows.Length - 1, item, days));
    }

    /// <summary>
    /// What each source brought in or took out of <paramref name="item"/> over the last <paramref name="window"/> completed days
    /// (the same days as <see cref="Get"/>): the non-empty buckets in a fixed order, inflow flows first, then the outflow flows,
    /// then <see cref="LedgerFlow.Spent"/>. The inflow buckets add up to <see cref="ItemTrend.In"/>, the outflow ones to
    /// <see cref="ItemTrend.Out"/> and the spending bucket is <see cref="ItemTrend.Spent"/>. Empty while no full day is known.
    /// </summary>
    public IReadOnlyList<FlowBucket> Buckets(DefId item, int window)
    {
        int days = CompletedDays(window);
        if (days == 0 || item.Value <= 0 || item.Value >= _items)
        {
            return [];
        }

        var buckets = new List<FlowBucket>(_bucketFlows.Length);
        for (int f = 0; f < _bucketFlows.Length; f++)
        {
            long amount = Over(f, item, days);
            if (amount > 0)
            {
                buckets.Add(new FlowBucket(_bucketFlows[f], amount));
            }
        }

        return buckets;
    }

    // The change of bucket flow `flow` of `item` between the snapshot `days` before the newest one and the newest.
    private long Over(int flow, DefId item, int days)
    {
        long[] ring = _flows[flow];
        int newest = (_newest * _items) + item.Value;
        int oldest = ((((_newest - days) % Capacity) + Capacity) % Capacity * _items) + item.Value;
        return ring[newest] - ring[oldest];
    }

    /// <summary>Forgets every snapshot.</summary>
    public void Clear() => _count = 0;
}
