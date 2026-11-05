using Core.Determinism;
using Core.Entities;

namespace Core.Factions;

/// <summary>Where an ally's help stands (wave 6, <see cref="Raids.AllyHelpRules"/>). Append only: saves name it by <see cref="AllyHelpNames.States"/>.</summary>
public enum AllyHelpState : byte
{
    /// <summary>No help is out: the record only keeps the tick the last one was sent (the cooldown's clock).</summary>
    Home = 0,

    /// <summary>The guards are on their way from the town to the entry tile; they appear at <see cref="AllyHelp.ArriveTick"/>.</summary>
    Coming = 1,

    /// <summary>The guards are on the map and defend the settlement while the raid they answered goes on.</summary>
    Here = 2,

    /// <summary>The raid is over: the guards walk back to the entry tile and leave the map there.</summary>
    Leaving = 3,
}

/// <summary>Save names of the ally's help (snake_case, indexed by value, append only).</summary>
public static class AllyHelpNames
{
    /// <summary>Names of <see cref="AllyHelpState"/>.</summary>
    public static IReadOnlyList<string> States { get; } = ["home", "coming", "here", "leaving"];
}

/// <summary>The allies' part of the <c>factions</c> hash (wave 6, format v24 without a bump).</summary>
internal static class FactionTableAllyHelp
{
    /// <summary>Opens the allies' help in the <c>factions</c> hash (never a list count), only once an ally has sent help.</summary>
    public const int HashMarker = -280;
}

/// <summary>
/// The help of one allied faction (wave 6, <see cref="Raids.AllyHelpRules"/>; a record of the faction table with a natural default, format
/// v24 without a bump): a faction has a record only from the first help it sent on, so a game that never reached an alliance saves and
/// hashes as before. While help is out the fields describe it; back home only <see cref="SentTick"/> stays, the clock of the cooldown.
/// </summary>
/// <param name="Faction">The allied faction.</param>
/// <param name="State">Home, coming, here or leaving.</param>
/// <param name="SentTick">Tick the last help was sent (the cooldown runs from it).</param>
/// <param name="Settlement">The town that sent the help out; 0 at home.</param>
/// <param name="Raid">The number of the party against the player the help answers; 0 at home.</param>
/// <param name="ArriveTick">Tick the guards appear at <paramref name="EntryTile"/>; <see cref="FactionTable.Never"/> at home.</param>
/// <param name="EntryTile">Tile the guards come onto the map at and leave it from; -1 at home.</param>
/// <param name="Sent">Guards that came onto the map (here and leaving); 0 coming and at home.</param>
/// <param name="Fallen">Guards of this help killed on the map so far; 0 at home.</param>
/// <param name="Guards">The guards on the map (here and leaving), in the order they appeared; empty otherwise.</param>
public sealed record AllyHelp(
    byte Faction,
    AllyHelpState State,
    long SentTick,
    int Settlement,
    int Raid,
    long ArriveTick,
    int EntryTile,
    int Sent,
    int Fallen,
    IReadOnlyList<EntityId> Guards) : IStateHashable
{
    /// <summary>True while help is out (coming, here or leaving).</summary>
    public bool IsOut => State != AllyHelpState.Home;

    /// <summary>The record once the help is back home: only the faction and the tick it was sent stay.</summary>
    internal AllyHelp AtHome() => new(Faction, AllyHelpState.Home, SentTick, 0, 0, FactionTable.Never, -1, 0, 0, []);

    /// <summary>Writes every field in declaration order (the state as one byte, the guards with their count first).</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteByte(Faction);
        writer.WriteByte((byte)State);
        writer.WriteInt64(SentTick);
        writer.WriteInt32(Settlement);
        writer.WriteInt32(Raid);
        writer.WriteInt64(ArriveTick);
        writer.WriteInt32(EntryTile);
        writer.WriteInt32(Sent);
        writer.WriteInt32(Fallen);
        writer.WriteInt32(Guards.Count);
        foreach (EntityId guard in Guards)
        {
            guard.WriteState(writer);
        }
    }

    /// <inheritdoc />
    public bool Equals(AllyHelp? other) =>
        other is not null && Faction == other.Faction && State == other.State && SentTick == other.SentTick && Settlement == other.Settlement
        && Raid == other.Raid && ArriveTick == other.ArriveTick && EntryTile == other.EntryTile && Sent == other.Sent && Fallen == other.Fallen && Guards.SequenceEqual(other.Guards);

    /// <inheritdoc />
    public override int GetHashCode() => (int)((Faction * 31) + SentTick);
}
