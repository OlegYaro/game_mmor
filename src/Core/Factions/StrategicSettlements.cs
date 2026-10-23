using Core.Sim;

namespace Core.Factions;

/// <summary>
/// Read-only questions about the faction settlements of the table (ADR 0014, interfaces between slices). Slice C1 fills
/// the table; until then there are none and every lookup finds nothing.
/// </summary>
public static class StrategicSettlements
{
    /// <summary>All faction settlements in number order.</summary>
    public static IReadOnlyList<SettlementRecord> All(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Factions.Settlements;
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
