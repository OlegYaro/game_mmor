using Core.Determinism;

namespace Core.Sim;

/// <summary>
/// The player buys <paramref name="Count"/> <paramref name="Item"/> from the caravan standing at the storage for gold (M5 slice
/// C2, FR-ECO-07; <see cref="Trade.TradeRules.Buy"/>). Refused, with a <see cref="Trade.TradeEventKind.Refused"/> event, without a
/// caravan, for a bad count or an item caravans do not sell, when the caravan has too few, the player too little gold or the
/// storages too little room. Saved since format v18.
/// </summary>
/// <param name="Item">Item id.</param>
/// <param name="Count">How many, from 1 to <see cref="Trade.TradeRules.MaxDealCount"/>.</param>
public sealed record TradeBuyCommand(string Item, int Count) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "trade_buy";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Trade.TradeRules.Buy(sim, Item, Count);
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
/// The player sells <paramref name="Count"/> <paramref name="Item"/> to the standing caravan for gold (M5 slice C2, FR-ECO-07;
/// <see cref="Trade.TradeRules.Sell"/>). Refused without a caravan, for a bad count or an item caravans do not buy, when the
/// player has too few, the caravan's purse is too small or the storages have no room for the gold. Saved since format v18.
/// </summary>
/// <param name="Item">Item id.</param>
/// <param name="Count">How many, from 1 to <see cref="Trade.TradeRules.MaxDealCount"/>.</param>
public sealed record TradeSellCommand(string Item, int Count) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "trade_sell";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Trade.TradeRules.Sell(sim, Item, Count);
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
/// The player hires a specialist of <paramref name="Profession"/> from the standing caravan for gold (M5 slice C2, FR-NPC-14;
/// <see cref="Trade.TradeRules.Hire"/>): it becomes a resident and walks in from the caravan. Refused without a caravan, when
/// the caravan brings no such specialist, the player has too little gold or the settlement is full. Saved since format v18.
/// </summary>
/// <param name="Profession">Profession id of one of the caravan's specialists.</param>
public sealed record HireSpecialistCommand(string Profession) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "hire_specialist";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Trade.TradeRules.Hire(sim, Profession);
    }

    /// <summary>Writes the profession id.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Profession);
    }
}

/// <summary>
/// The hero, standing at the market of a human town on the map, poaches a specialist of <paramref name="Profession"/> for gold
/// (M5 slice C4, FR-NPC-14, FR-FAC-04; <see cref="Trade.PoachRules.Poach"/>): it becomes a resident and walks in from the
/// market, the town has one fewer and the relation with its faction falls (the poaching modifier). Refused, with a
/// <see cref="Trade.TradeEventKind.Refused"/> event, away from a town's market, while the town is closed or the relation too
/// low, for a profession the town has none of, for its last ones, over the limit, without gold, at the most residents or
/// without a free place in the houses. Saved since format v20.
/// </summary>
/// <param name="Profession">Profession id of a specialist of the trade data.</param>
public sealed record PoachCommand(string Profession) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "poach";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Trade.PoachRules.Poach(sim, Profession);
    }

    /// <summary>Writes the profession id.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Profession);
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
