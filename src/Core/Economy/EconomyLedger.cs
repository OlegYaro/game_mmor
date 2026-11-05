using Core.Content;

namespace Core.Economy;

/// <summary>A way items enter or leave the settlement's economy (<see cref="EconomyLedger"/>). Append only.</summary>
public enum LedgerFlow : byte
{
    /// <summary>In: taken from a resource node by a resident or the hero.</summary>
    Gathered = 0,

    /// <summary>In: the yield of a work cycle put into a building's output (a field's harvest).</summary>
    Harvested = 1,

    /// <summary>In: the daily tax that went into the storages.</summary>
    Taxed = 2,

    /// <summary>In: start items and console gifts that went into the hero's backpack.</summary>
    Given = 3,

    /// <summary>In: a refund of a demolished or cancelled building (also the part that then found no room, see <see cref="Lost"/>).</summary>
    Refunded = 4,

    /// <summary>Out: food eaten at the daily meal.</summary>
    Eaten = 5,

    /// <summary>Out: building costs paid.</summary>
    Spent = 6,

    /// <summary>Out: items that found no room and vanished (a refund, the load of a resident who left).</summary>
    Lost = 7,

    /// <summary>Out: recipe inputs taken from a workshop's buffer by a finished cycle (M3b).</summary>
    Consumed = 8,

    /// <summary>In: the output of a finished workshop cycle put into the worker's load (M3b).</summary>
    Produced = 9,

    /// <summary>In: loot of an opened chest or ruins that went into the hero's backpack or the storages (K1).</summary>
    Found = 10,

    /// <summary>In: the daily tribute of the subjugated camps that went into the treasury (wave 6).</summary>
    Tribute = 11,

    /// <summary>In: the ransom a faction paid for a captive into the treasury (wave 6).</summary>
    Ransom = 12,

    /// <summary>In: the gold a neighbour paid for a done order into the treasury (wave 6).</summary>
    Order = 13,
}

/// <summary>
/// Cumulative item flows of the economy per item since the simulation object was created (FR-ECO-01, FR-ECO-10; the
/// "production per chain" metric of docs/research/economy-six-chains.md): what was gathered, harvested, taxed, given,
/// refunded and produced, and what was eaten, spent, lost and consumed. Items only move between places otherwise (node
/// to load, load to storage, storage to load, load to workshop buffer, backpack to storage), so the items held anywhere
/// (storages, the hero's backpack, residents' loads, workshop buffers) always equal the stock at the start plus
/// <see cref="Inflow"/> minus <see cref="Outflow"/>: the conservation check of the bot simulation. Presentation only,
/// like the events: not part of the state, not saved, not hashed; after a load it starts from zero.
/// </summary>
public sealed class EconomyLedger
{
    private const int FlowCount = 14;

    private readonly long[] _amounts;
    private readonly int _items;

    /// <summary>Creates an empty ledger for item ids 1..<paramref name="contentCount"/>.</summary>
    public EconomyLedger(int contentCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(contentCount);
        _items = contentCount + 1;
        _amounts = new long[FlowCount * _items];
    }

    /// <summary>How many <paramref name="item"/> moved by <paramref name="flow"/> so far.</summary>
    public long Get(LedgerFlow flow, DefId item) => (uint)item.Value < (uint)_items ? _amounts[((int)flow * _items) + item.Value] : 0;

    /// <summary>Everything that brought <paramref name="item"/> in: gathered, harvested, taxed, given, refunded, produced, found, tribute, ransom, orders.</summary>
    public long Inflow(DefId item) =>
        Get(LedgerFlow.Gathered, item) + Get(LedgerFlow.Harvested, item) + Get(LedgerFlow.Taxed, item) + Get(LedgerFlow.Given, item)
        + Get(LedgerFlow.Refunded, item) + Get(LedgerFlow.Produced, item) + Get(LedgerFlow.Found, item) + Get(LedgerFlow.Tribute, item)
        + Get(LedgerFlow.Ransom, item) + Get(LedgerFlow.Order, item);

    /// <summary>Everything that took <paramref name="item"/> out: eaten, spent, lost, consumed.</summary>
    public long Outflow(DefId item) =>
        Get(LedgerFlow.Eaten, item) + Get(LedgerFlow.Spent, item) + Get(LedgerFlow.Lost, item) + Get(LedgerFlow.Consumed, item);

    /// <summary>Counts <paramref name="amount"/> (0 or more) of <paramref name="item"/> moved by <paramref name="flow"/>.</summary>
    internal void Add(LedgerFlow flow, DefId item, int amount)
    {
        if (amount > 0)
        {
            _amounts[((int)flow * _items) + item.Value] += amount;
        }
    }
}
