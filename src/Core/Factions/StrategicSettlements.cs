using Core.Content;
using Core.Sim;

namespace Core.Factions;

/// <summary>
/// Read-only questions about the faction settlements of the table (ADR 0014, interfaces between slices). The table is
/// filled at a new game and after loading an old save (<see cref="FactionRules"/>); a game whose map has no sites has none.
/// </summary>
public static class StrategicSettlements
{
    /// <summary>The level definition <paramref name="settlement"/> stands at (population, most garrison, income).</summary>
    public static SettlementLevelDef LevelOf(ContentCatalog content, SettlementRecord settlement)
    {
        ArgumentNullException.ThrowIfNull(content);
        return FactionIds.RaceOf(content, settlement.Faction).SettlementLevels[settlement.Level];
    }

    /// <summary>Most gold the treasury of <paramref name="settlement"/> holds at its level.</summary>
    public static long TreasuryCap(ContentCatalog content, SettlementRecord settlement)
    {
        ArgumentNullException.ThrowIfNull(content);
        return (long)LevelOf(content, settlement).TreasuryPerDay * content.Factions.TreasuryCapDays;
    }

    /// <summary>All faction settlements in number order.</summary>
    public static IReadOnlyList<SettlementRecord> All(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Factions.Settlements;
    }

    /// <summary>True when <paramref name="settlement"/> is a raid's forward stand (step 3b, wave 3б.8, A2-17), standing or left.</summary>
    public static bool IsStand(SettlementRecord settlement) => settlement.IsStand;

    /// <summary>
    /// The camp settlement <paramref name="id"/> belongs to (step 3b, wave 3б.8): a stand's owner, else <paramref name="id"/> itself (the clan, its
    /// character, its might and its crafts are the camp's).
    /// </summary>
    public static int HomeOf(GameWorld world, int id)
    {
        ArgumentNullException.ThrowIfNull(world);
        return TryGet(world, id, out SettlementRecord s) && s.IsStand ? s.Owner : id;
    }

    /// <summary>
    /// The stand of camp <paramref name="camp"/> that still stands (not left: <see cref="SettlementState.Destroyed"/>), or false (step 3b, wave 3б.8;
    /// a camp has at most one).
    /// </summary>
    public static bool TryGetStand(GameWorld world, int camp, out SettlementRecord stand)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (SettlementRecord candidate in world.Factions.Settlements)
        {
            if (candidate.IsStand && candidate.Owner == camp && candidate.State != SettlementState.Destroyed)
            {
                stand = candidate;
                return true;
            }
        }

        stand = default;
        return false;
    }

    /// <summary>The settlement with number <paramref name="id"/>, or false.</summary>
    public static bool TryGet(GameWorld world, int id, out SettlementRecord settlement)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (SettlementRecord candidate in world.Factions.Settlements)
        {
            if (candidate.Id == id)
            {
                settlement = candidate;
                return true;
            }
        }

        settlement = default;
        return false;
    }

    /// <summary>
    /// The settlement of <paramref name="faction"/> nearest to tile (<paramref name="x"/>, <paramref name="y"/>) by squared
    /// distance (ties: the lower number) that <paramref name="filter"/> accepts (all when null), or false.
    /// </summary>
    public static bool TryGetNearest(GameWorld world, int faction, int x, int y, out SettlementRecord settlement, Func<SettlementRecord, bool>? filter = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        long best = long.MaxValue;
        settlement = default;
        foreach (SettlementRecord candidate in world.Factions.Settlements)
        {
            if (candidate.Faction != faction || (filter is not null && !filter(candidate)))
            {
                continue;
            }

            long dx = candidate.X - x;
            long dy = candidate.Y - y;
            long distance = (dx * dx) + (dy * dy);
            if (distance < best)
            {
                best = distance;
                settlement = candidate;
            }
        }

        return best != long.MaxValue;
    }
}
