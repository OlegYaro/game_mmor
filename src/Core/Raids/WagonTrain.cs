using Core.Determinism;
using Core.Entities;

namespace Core.Raids;

/// <summary>The size of a campaign's wagon train (concept rework step 4, wave 4.10, A3-19). Append only; saved by name.</summary>
public enum WagonSize : byte
{
    /// <summary>No train: the campaign takes <c>supplyDays</c> of food and no siege stock, as before the wave.</summary>
    None = 0,

    /// <summary>The first size of <c>campaign.json wagon.sizes</c>.</summary>
    Small = 1,

    /// <summary>The second size.</summary>
    Medium = 2,

    /// <summary>The third size.</summary>
    Large = 3,
}

/// <summary>
/// The wagon train of the player's campaign (concept rework step 4, wave 4.10, A3-19; <see cref="WagonRules"/>): a record on the strategic
/// layer (<see cref="Factions.PartyRecord.Train"/>), wagons as entities only in the field camp (<paramref name="Carts"/>). The food and the siege
/// stock it carries are goods in <see cref="Factions.PartyRecord.Supplies"/>; here are the numbers the two stripes of the army's banner are
/// measured against. Immutable: a change replaces the record in the party. Hashed after <see cref="HashMarker"/> and saved only while a party has
/// one (a game without a train hashes and saves as before).
/// </summary>
/// <param name="Size">The size the player picked.</param>
/// <param name="Wagons">Wagons left (0 at the muster, before it set out).</param>
/// <param name="Hp">Health of the wagons left, all together (their entities' while in the field camp, written back when they leave it).</param>
/// <param name="FoodDays">Days of food for the army the train was loaded with (the size's).</param>
/// <param name="SiegeStock">Units of siege stock it was loaded with (the size's, or less when the storages held less).</param>
/// <param name="Nights">Night camps the march made on the way out (the morale of a rested army).</param>
/// <param name="Deserted">Fighters that deserted for hunger.</param>
/// <param name="Lost">Wagons lost in the field camp.</param>
/// <param name="Carts">The wagons standing in the field camp, in the order they were set up; empty off it.</param>
/// <param name="Hungry">True once the army's food ran out on this campaign (even when the plunder fed it again).</param>
public sealed record WagonTrain(WagonSize Size, int Wagons, int Hp, int FoodDays, int SiegeStock, int Nights = 0, int Deserted = 0, int Lost = 0,
    IReadOnlyList<EntityId>? Carts = null, bool Hungry = false) : IStateHashable
{
    /// <summary>Opens the parties' trains in the <c>factions</c> hash (never a list count), only while a party has one.</summary>
    public const int HashMarker = -502;

    /// <summary>The wagons in the field camp, never null.</summary>
    public IReadOnlyList<EntityId> CartList => Carts ?? [];

    /// <inheritdoc />
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteByte((byte)Size);
        writer.WriteInt32(Wagons);
        writer.WriteInt32(Hp);
        writer.WriteInt32(FoodDays);
        writer.WriteInt32(SiegeStock);
        writer.WriteInt32(Nights);
        writer.WriteInt32(Deserted);
        writer.WriteInt32(Lost);
        writer.WriteInt32(CartList.Count);
        foreach (EntityId cart in CartList)
        {
            cart.WriteState(writer);
        }

        writer.WriteBool(Hungry);
    }

    /// <inheritdoc />
    public bool Equals(WagonTrain? other) =>
        other is not null && Size == other.Size && Wagons == other.Wagons && Hp == other.Hp && FoodDays == other.FoodDays && SiegeStock == other.SiegeStock
        && Nights == other.Nights && Deserted == other.Deserted && Lost == other.Lost && CartList.SequenceEqual(other.CartList)
        && Hungry == other.Hungry;

    /// <inheritdoc />
    public override int GetHashCode() => (((((int)Size * 31) + Wagons) * 31) + Hp) * 31 + SiegeStock;
}
