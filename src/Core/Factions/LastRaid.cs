using Core.Determinism;

namespace Core.Factions;

/// <summary>How the last raid on the player ended (iteration 2 И4). Append only: saves name it by <see cref="LastRaidNames.Outcomes"/>.</summary>
public enum RaidOutcome : byte
{
    /// <summary>The player broke it: its fallen reached the retreat line (<see cref="Content.RaidBalanceDef.RetreatAtPermille"/>).</summary>
    Repelled = 0,

    /// <summary>It left on its own (time on the map, no defender left, ordered) with its survivors and loot.</summary>
    Retreated = 1,
}

/// <summary>Save names of the last raid (snake_case, indexed by value, append only).</summary>
public static class LastRaidNames
{
    /// <summary>Names of <see cref="RaidOutcome"/>.</summary>
    public static IReadOnlyList<string> Outcomes { get; } = ["repelled", "retreated"];
}

/// <summary>The last raid's part of the <c>factions</c> hash (iteration 2 И4, format v24 without a bump).</summary>
internal static class FactionTableLastRaid
{
    /// <summary>Opens the last raid in the <c>factions</c> hash (never a list count), only once a raid on the player has ended.</summary>
    public const int HashMarker = -290;
}

/// <summary>
/// The last raid on the player that ended on the map (iteration 2 И4, «ответный поход»; a record of the faction table with a natural
/// default, format v24 without a bump): null until the first raid ends, so a game without one saves and hashes as before. It ties the raid
/// to its source camp, so the player's answer aims at the camp the raid came from and not at the nearest one.
/// </summary>
/// <param name="Source">The settlement the raid came from (<see cref="PartyRecord.Source"/>).</param>
/// <param name="Faction">The raid's faction.</param>
/// <param name="EntryTile">Tile the raid came onto the map at (where the player saw it come from).</param>
/// <param name="EndTick">Tick the raid's last fighter left the map or fell.</param>
/// <param name="Outcome">Repelled or retreated.</param>
/// <param name="Fallen">The raid's fighters killed on the map.</param>
/// <param name="Fled">
/// Concept rework step 1 (A2-37): the raid's fighters that left the map alive (walking home); 0 when none got away. Format v25 without a
/// bump: written to the save and the hash only when above 0, so a file without it reads as «none fled».
/// </param>
public sealed record LastRaidRecord(int Source, byte Faction, int EntryTile, long EndTick, RaidOutcome Outcome, int Fallen, int Fled = 0) : IStateHashable
{
    /// <summary>Marks <see cref="Fled"/> in the hash (only when above 0).</summary>
    public const int FledMarker = -291;

    /// <summary>True for a raid the player broke while some of its fighters fled (they show the way home, A2-37).</summary>
    public bool BrokenWithFugitives => Outcome == RaidOutcome.Repelled && Fled > 0;

    /// <summary>Writes every field in declaration order (the outcome as one byte); the fled behind their marker only when above 0.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Source);
        writer.WriteByte(Faction);
        writer.WriteInt32(EntryTile);
        writer.WriteInt64(EndTick);
        writer.WriteByte((byte)Outcome);
        writer.WriteInt32(Fallen);
        if (Fled > 0)
        {
            writer.WriteInt32(FledMarker);
            writer.WriteInt32(Fled);
        }
    }
}
