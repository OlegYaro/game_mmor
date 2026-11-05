using Core.Content;
using Core.Logging;
using Core.Sim;

namespace Core.Factions;

/// <summary>Why a faction settlement gathered might (<see cref="CampGrowth"/>). Presentation and log only; append only.</summary>
public enum CampGrowthReason : byte
{
    /// <summary>Its raid came home with loot or killed residents of the player.</summary>
    Raid = 0,

    /// <summary>It took captives (wave 6).</summary>
    Capture = 1,

    /// <summary>The player paid it tribute (wave 6, К16: the orcs grow rich on it).</summary>
    Tribute = 2,
}

/// <summary>
/// The growth of a faction settlement from events (wave 2, 03.11.2026, ADR 0022; 03_plan §D п. 5, К16, К17): a successful raid
/// (stacks carried home, residents killed), captives and tribute add might (<see cref="SettlementRecord.Might"/>,
/// <see cref="CampGrowthDef"/>); the settlement reaches a level once its might reaches the level's
/// <see cref="SettlementLevelDef.Might"/>, even before the level's day (the calendar remains the floor,
/// <see cref="FactionRules.LevelOf"/>). A camp the player beats back gathers nothing, so a strong defence keeps it small; the
/// raids' size follows its level and garrison (<see cref="Raids.RaidDecision.RaidPoints"/>). Captives and tribute come with
/// wave 6; their entries are here so that wave changes no rule of the camp.
/// </summary>
public static class CampGrowth
{
    /// <summary>
    /// Adds <paramref name="might"/> to settlement <paramref name="settlement"/> (nothing for 0 or less, a missing, destroyed or
    /// subjugated settlement). The level follows in the next hourly part of the factions. True when it was added.
    /// </summary>
    public static bool Add(Simulation sim, GameWorld world, int settlement, long might, CampGrowthReason reason)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        if (might <= 0)
        {
            return false;
        }

        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        for (int i = 0; i < settlements.Count; i++)
        {
            SettlementRecord s = settlements[i];
            if (s.Id != settlement || s.State == SettlementState.Destroyed || s.IsSubjugated)
            {
                continue; // wave 6: a subjugated camp gathers no might
            }

            settlements[i] = s with { Might = (int)Math.Min(int.MaxValue, s.Might + might) };
            sim.Log.Write(sim.Tick, LogLevel.Info, "factions", "Settlement {settlement} gathers {might} might ({reason}): {total}",
                LogField.Of("settlement", settlement), LogField.Of("might", might), LogField.Of("reason", reason.ToString()),
                LogField.Of("total", settlements[i].Might));
            return true;
        }

        return false;
    }

    /// <summary>Captives taken by settlement <paramref name="settlement"/> (wave 6): <see cref="CampGrowthDef.PerCapture"/> each.</summary>
    public static bool AddCaptives(Simulation sim, GameWorld world, int settlement, int captives)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return Add(sim, world, settlement, (long)Math.Max(0, captives) * sim.Content.Raids.CampGrowth.PerCapture, CampGrowthReason.Capture);
    }

    /// <summary>
    /// Tribute of <paramref name="gold"/> paid to settlement <paramref name="settlement"/> (wave 6, К16): one might per
    /// <see cref="CampGrowthDef.TributeGoldPerMight"/> gold, the rest dropped.
    /// </summary>
    public static bool AddTribute(Simulation sim, GameWorld world, int settlement, int gold)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return Add(sim, world, settlement, Math.Max(0, gold) / sim.Content.Raids.CampGrowth.TributeGoldPerMight, CampGrowthReason.Tribute);
    }

    /// <summary>Index of the last level of <paramref name="race"/> whose <see cref="SettlementLevelDef.Might"/> is at most <paramref name="might"/>.</summary>
    public static int LevelOfMight(RaceDef race, long might)
    {
        ArgumentNullException.ThrowIfNull(race);
        int level = 0;
        for (int i = 1; i < race.SettlementLevels.Count; i++)
        {
            if (race.SettlementLevels[i].Might <= might)
            {
                level = i;
            }
        }

        return level;
    }
}
