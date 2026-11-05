using Core.Content;
using Core.Determinism;

namespace Core.Factions;

/// <summary>What a neighbour's order asks for (wave 6, <see cref="OrderRules"/>). Append only: saves name it by <see cref="OrderNames.Kinds"/>.</summary>
public enum NeighbourOrderKind : byte
{
    /// <summary>No order is open.</summary>
    None = 0,

    /// <summary>Goods out of the player's main storages (<see cref="NeighbourOrder.Item"/>, <see cref="NeighbourOrder.Amount"/>).</summary>
    Goods = 1,

    /// <summary>A lair near the giver taken by the player (<see cref="NeighbourOrder.Point"/>).</summary>
    ClearLair = 2,
}

/// <summary>Save names of the orders (snake_case, indexed by value, append only).</summary>
public static class OrderNames
{
    /// <summary>Names of <see cref="NeighbourOrderKind"/>.</summary>
    public static IReadOnlyList<string> Kinds { get; } = ["none", "goods", "clear_lair"];
}

/// <summary>The orders' part of the <c>factions</c> hash (wave 6, format v24 without a bump).</summary>
internal static class FactionTableOrders
{
    /// <summary>Opens the orders in the <c>factions</c> hash (never a list count), only once a faction has given one.</summary>
    public const int HashMarker = -270;
}

/// <summary>
/// The orders of one AI faction (wave 6, <see cref="OrderRules"/>; a record of the faction table with a natural default, format v24
/// without a bump): a faction has a record only from its first order on, so a game in which none was given saves and hashes as before.
/// While an order is open its fields describe it; after it was done or failed only <see cref="Number"/> and <see cref="IssuedTick"/> stay,
/// the clock of the next one.
/// </summary>
/// <param name="Faction">The faction that gives the orders.</param>
/// <param name="Number">Orders the faction has given so far (the open one's number while one is open), from 1.</param>
/// <param name="Kind">What the open order asks for; <see cref="NeighbourOrderKind.None"/> while none is open.</param>
/// <param name="Settlement">The settlement that gave the open order; 0 while none is open.</param>
/// <param name="Item">The good of an open goods order; <c>default</c> (value 0) otherwise.</param>
/// <param name="Amount">How many of <paramref name="Item"/>; 0 otherwise.</param>
/// <param name="Point">Point of interest index of the lair of an open lair order; -1 otherwise.</param>
/// <param name="IssuedTick">Tick the last order was given.</param>
/// <param name="DueTick">Tick the open order runs out; <see cref="FactionTable.Never"/> while none is open.</param>
public readonly record struct NeighbourOrder(
    byte Faction,
    int Number,
    NeighbourOrderKind Kind,
    int Settlement,
    DefId Item,
    int Amount,
    int Point,
    long IssuedTick,
    long DueTick) : IStateHashable
{
    /// <summary>True while an order is open.</summary>
    public bool IsOpen => Kind != NeighbourOrderKind.None;

    /// <summary>The record after its open order was done or failed: only the number and the issue tick stay.</summary>
    internal NeighbourOrder Closed() => this with
    {
        Kind = NeighbourOrderKind.None,
        Settlement = 0,
        Item = default,
        Amount = 0,
        Point = -1,
        DueTick = FactionTable.Never,
    };

    /// <summary>Writes every field in declaration order.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteByte(Faction);
        writer.WriteInt32(Number);
        writer.WriteByte((byte)Kind);
        writer.WriteInt32(Settlement);
        writer.WriteInt32(Item.Value);
        writer.WriteInt32(Amount);
        writer.WriteInt32(Point);
        writer.WriteInt64(IssuedTick);
        writer.WriteInt64(DueTick);
    }
}
