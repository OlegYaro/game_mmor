using Core.Determinism;

namespace Core.Sim;

/// <summary>
/// The player trades with the caravan standing at the storage for gold (M5 slice C2, FR-ECO-07; step 2 wave 2.4б, CUT-12: one
/// command for both ways, <see cref="Trade.TradeRules.Deal"/>): a positive <paramref name="Count"/> buys that many
/// <paramref name="Item"/>, a negative one sells them. Refused, with a <see cref="Trade.TradeEventKind.Refused"/> event, without a
/// caravan, for a bad count or an item caravans do not trade, when the player has too little gold, too few of the item or the
/// storages too little room, and for goods not offered in the settlement's era yet.
/// </summary>
/// <param name="Item">Item id.</param>
/// <param name="Count">How many to buy (positive) or sell (negative), at most <see cref="Trade.TradeRules.MaxDealCount"/> either way.</param>
public sealed record TradeCommand(string Item, int Count) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "trade";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Trade.TradeRules.Deal(sim, Item, Count);
    }

    /// <summary>Writes the item id and the count.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Item);
        writer.WriteInt32(Count);
    }
}

/// <summary>
/// Developer: a caravan stands at the storage at once (console <c>caravan now</c>; <see cref="Trade.CaravanRules.DevArrive"/>).
/// The schedule of the real caravans is not touched. Saved since format v18.
/// </summary>
public sealed record DevCaravanCommand : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "dev_caravan";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Trade.CaravanRules.DevArrive(sim);
    }

    /// <summary>No payload.</summary>
    public void WriteState(StateWriter writer) => ArgumentNullException.ThrowIfNull(writer);
}
