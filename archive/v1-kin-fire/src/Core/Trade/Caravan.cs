using Core.Content;
using Core.Determinism;

namespace Core.Trade;

/// <summary>Where a caravan is (M5 slice C2). Values are hashed; save names in <see cref="CaravanNames"/>. Append only.</summary>
public enum CaravanState : byte
{
    /// <summary>On its way from the source settlement to the player's center (strategic layer, not on the map).</summary>
    Coming = 0,

    /// <summary>Standing at the player's storage: the player can trade.</summary>
    Standing = 1,
}

/// <summary>Save names of the caravan enums (snake_case, indexed by value, append only).</summary>
public static class CaravanNames
{
    /// <summary>Names of <see cref="CaravanState"/>.</summary>
    public static IReadOnlyList<string> States { get; } = ["coming", "standing"];
}

/// <summary>
/// How many of one item: a raid party's supplies (<see cref="Factions.PartyRecord.Supplies"/>). The name stays from the time caravans
/// carried a stock (step 2 wave 2.4б, CUT-12: they trade at constant prices without one).
/// </summary>
/// <param name="Item">The item (<see cref="ItemDef"/>).</param>
/// <param name="Count">How many.</param>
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
/// <paramref name="Tile"/>. Immutable: a change replaces the record in the table. Step 2 wave 2.4б (CUT-12): it trades at the
/// constant prices of the trade data (<see cref="TradeRules"/>), so it carries no purse and no stock.
/// </summary>
/// <param name="Id">Caravan number, from 1.</param>
/// <param name="Faction">Its faction (a trading race).</param>
/// <param name="Source">Settlement it comes from (a faction settlement number; 0 for a developer's caravan without one).</param>
/// <param name="State">Coming or standing.</param>
/// <param name="DepartTick">Tick it set out.</param>
/// <param name="ArriveTick">Tick it reaches the center.</param>
/// <param name="LeaveTick">Tick it leaves; -1 while coming.</param>
/// <param name="Tile">Tile index where it stands; -1 while coming.</param>
public sealed record CaravanRecord(
    int Id,
    byte Faction,
    int Source,
    CaravanState State,
    long DepartTick,
    long ArriveTick,
    long LeaveTick,
    int Tile) : IStateHashable
{
    /// <summary>Writes every field in declaration order (the state as one byte).</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Id);
        writer.WriteByte(Faction);
        writer.WriteInt32(Source);
        writer.WriteByte((byte)State);
        writer.WriteInt64(DepartTick);
        writer.WriteInt64(ArriveTick);
        writer.WriteInt64(LeaveTick);
        writer.WriteInt32(Tile);
    }
}
