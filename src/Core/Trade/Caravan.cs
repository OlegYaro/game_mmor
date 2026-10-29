using Core.Content;
using Core.Determinism;

namespace Core.Trade;

/// <summary>Where a caravan is (M5 slice C2). Values are hashed; save names in <see cref="CaravanNames"/>. Append only.</summary>
public enum CaravanState : byte
{
    /// <summary>On its way from the source settlement to the player's center (strategic layer, not on the map).</summary>
    Coming = 0,

    /// <summary>Standing at the player's storage: the player can trade and hire.</summary>
    Standing = 1,
}

/// <summary>Save names of the caravan enums (snake_case, indexed by value, append only).</summary>
public static class CaravanNames
{
    /// <summary>Names of <see cref="CaravanState"/>.</summary>
    public static IReadOnlyList<string> States { get; } = ["coming", "standing"];
}

/// <summary>How many of one item a caravan still has for sale.</summary>
/// <param name="Item">The item (<see cref="ItemDef"/>).</param>
/// <param name="Count">How many are left (0: sold out, the entry stays so the window can say so).</param>
public readonly record struct CaravanGoods(DefId Item, int Count) : IStateHashable
{
    /// <summary>Writes the item and the count.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Item.Value);
        writer.WriteInt32(Count);
    }
}

/// <summary>
/// A caravan (M5 slice C2, FR-ECO-07, FR-EXP-06): a record on the strategic layer, like a party, kept in the factions'
/// table (<see cref="Factions.FactionTable.Caravans"/>), not an entity: while it stands the game draws it at
/// <paramref name="Tile"/>. Immutable: a change replaces the record in the table.
/// </summary>
/// <param name="Id">Caravan number, from 1.</param>
/// <param name="Faction">Its faction (a trading race).</param>
/// <param name="Source">Settlement it comes from (a faction settlement number; 0 for a developer's caravan without one).</param>
/// <param name="Level">Level index of the source settlement when it set out (prices and stock follow it).</param>
/// <param name="State">Coming or standing.</param>
/// <param name="DepartTick">Tick it set out.</param>
/// <param name="ArriveTick">Tick it reaches the center.</param>
/// <param name="LeaveTick">Tick it leaves; -1 while coming.</param>
/// <param name="Tile">Tile index where it stands; -1 while coming.</param>
/// <param name="Purse">Gold it has left to buy the player's goods with.</param>
/// <param name="Goods">What it has for sale, in the order of the trade data.</param>
/// <param name="Specialists">The professions of the specialists it brings for hire, in the order rolled.</param>
public sealed record CaravanRecord(
    int Id,
    byte Faction,
    int Source,
    int Level,
    CaravanState State,
    long DepartTick,
    long ArriveTick,
    long LeaveTick,
    int Tile,
    int Purse,
    IReadOnlyList<CaravanGoods> Goods,
    IReadOnlyList<DefId> Specialists) : IStateHashable
{
    /// <summary>How many <paramref name="item"/> it has for sale (0 when it carries none).</summary>
    public int StockOf(DefId item)
    {
        foreach (CaravanGoods goods in Goods)
        {
            if (goods.Item == item)
            {
                return goods.Count;
            }
        }

        return 0;
    }

    /// <summary>Writes every field in declaration order (the state as one byte, the lists with their count first).</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Id);
        writer.WriteByte(Faction);
        writer.WriteInt32(Source);
        writer.WriteInt32(Level);
        writer.WriteByte((byte)State);
        writer.WriteInt64(DepartTick);
        writer.WriteInt64(ArriveTick);
        writer.WriteInt64(LeaveTick);
        writer.WriteInt32(Tile);
        writer.WriteInt32(Purse);
        writer.WriteInt32(Goods.Count);
        foreach (CaravanGoods goods in Goods)
        {
            goods.WriteState(writer);
        }

        writer.WriteInt32(Specialists.Count);
        foreach (DefId profession in Specialists)
        {
            writer.WriteInt32(profession.Value);
        }
    }

    /// <inheritdoc />
    public bool Equals(CaravanRecord? other) =>
        other is not null && Id == other.Id && Faction == other.Faction && Source == other.Source && Level == other.Level && State == other.State
        && DepartTick == other.DepartTick && ArriveTick == other.ArriveTick && LeaveTick == other.LeaveTick && Tile == other.Tile && Purse == other.Purse
        && Goods.SequenceEqual(other.Goods) && Specialists.SequenceEqual(other.Specialists);

    /// <inheritdoc />
    public override int GetHashCode() => (((Id * 31) + Faction) * 31) + (int)State;
}
