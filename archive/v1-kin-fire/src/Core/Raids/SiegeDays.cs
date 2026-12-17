using Core.Determinism;

namespace Core.Raids;

/// <summary>The order of a siege day (concept rework step 4, wave 4.11, A3-05, <see cref="SiegeDayRules"/>). Append only; saved by name.</summary>
public enum SiegeOrder : byte
{
    /// <summary>No order this day: the army only stands in its field camp.</summary>
    None = 0,

    /// <summary>«Обстрел»: the engines go up to the walls with their crews and shoot at them all day.</summary>
    Bombard = 1,

    /// <summary>«Блокада»: nobody gets in or out; the garrison loses a share a day and its morale falls.</summary>
    Blockade = 2,

    /// <summary>«Подкоп»: a day of digging under the wall (the timbering paid from the train's stock when it starts).</summary>
    Mine = 3,

    /// <summary>«Переговоры»: the envoys offer the garrison its surrender, settled at once.</summary>
    Parley = 4,
}

/// <summary>
/// The days of the siege of the player's campaign (concept rework step 4, wave 4.11, A3-05; <see cref="SiegeDayRules"/>): a record on the strategic
/// layer (<see cref="Factions.PartyRecord.Siege"/>), made by the first order of a day and kept while the campaign is out. Immutable: a change
/// replaces the record in the party. Hashed after <see cref="HashMarker"/> and saved only while a party has one (a campaign without an order of the
/// day hashes and saves as before).
/// </summary>
/// <param name="OrderDay">The siege day (counted from the day the field camp was pitched, 0 first) <paramref name="Order"/> was given for.</param>
/// <param name="Order">The order of that day; <see cref="SiegeOrder.None"/> once it was settled.</param>
/// <param name="Mine">Days the mine has been dug (0: no mine).</param>
/// <param name="Morale">The garrison's morale from the orders, in thousandths (1000 at first; its losses lower it further, <see cref="SiegeDayRules.MoraleOf"/>).</param>
/// <param name="Garrison">Fighters of the garrison on the map when the first order was given (the share lost is counted against them).</param>
/// <param name="Starved">Fighters of the garrison the blockade took.</param>
/// <param name="Spotted">Mines the garrison found.</param>
/// <param name="Days">Siege days settled with an order (the report's «дней осады»).</param>
/// <param name="Surrendered">True once the garrison surrendered to the envoys.</param>
public sealed record SiegeDays(int OrderDay, SiegeOrder Order, int Mine, int Morale, int Garrison, int Starved = 0, int Spotted = 0, int Days = 0,
    bool Surrendered = false) : IStateHashable
{
    /// <summary>Opens the parties' sieges in the <c>factions</c> hash (never a list count), only while a party has one.</summary>
    public const int HashMarker = -504;

    /// <inheritdoc />
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(OrderDay);
        writer.WriteByte((byte)Order);
        writer.WriteInt32(Mine);
        writer.WriteInt32(Morale);
        writer.WriteInt32(Garrison);
        writer.WriteInt32(Starved);
        writer.WriteInt32(Spotted);
        writer.WriteInt32(Days);
        writer.WriteBool(Surrendered);
    }
}
