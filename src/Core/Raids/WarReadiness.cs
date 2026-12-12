using Core.Buildings;
using Core.Content;
using Core.Factions;
using Core.Logging;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// The parts of the player's readiness for war (<see cref="WarReadiness.PartsOf"/>): the points of the era, the residents, the soldiers, the stone
/// walls and the towers, and their sum capped at <see cref="WarReadiness.Max"/>.
/// </summary>
/// <param name="Era">Points of the player's era.</param>
/// <param name="Residents">Points of the residents.</param>
/// <param name="Soldiers">Points of the soldiers.</param>
/// <param name="Walls">Points of the stone walls.</param>
/// <param name="Towers">Points of the towers.</param>
public readonly record struct ReadinessParts(int Era, int Residents, int Soldiers, int Walls, int Towers)
{
    /// <summary>The readiness: the sum of the parts, at most <see cref="WarReadiness.Max"/>.</summary>
    public int Total => Math.Min(WarReadiness.Max, Era + Residents + Soldiers + Walls + Towers);
}

/// <summary>
/// The player's readiness for war (concept rework step 4, wave 4.4, A3-01, CUT-22; <see cref="WarReadinessDef"/>): the orcs' camps grow and learn
/// their engines by how far the player's town has come, not by the calendar alone.
/// </summary>
/// <remarks>
/// <para><b>The number</b> (<see cref="Of"/>) is a pure function of the state: the points of the player's era, of its residents and soldiers (each up to
/// a most), of a stone wall and of its towers, capped at 1000. Without <see cref="RaidBalanceDef.WarReadiness"/> the player is always ready (1000).</para>
/// <para><b>Levels.</b> A settlement reaches a level by points only once the readiness reached the level's <see cref="SettlementLevelDef.MinReadiness"/>
/// (<see cref="CampGrowth.LevelOfPoints"/>); the calendar (<see cref="SettlementLevelDef.FromDay"/>, the peaceful player's insurance) lifts it at most
/// one level above the last level whose readiness has come (<see cref="CalendarCap"/>). <b>Technologies</b> (<see cref="Allows"/>): a technology of
/// the order with a <see cref="TechOrderDef.MinPlayerEra"/> or <see cref="TechOrderDef.MinReadiness"/> is neither learned nor fielded in a raid
/// before them — the rams, mantlets and wolves wait for the player's town (CUT-22).</para>
/// <para><b>Letters.</b> Each hour (<see cref="Hour"/>) the readiness is compared with the steps of the data; when it first reaches a step above the
/// last one told, the step is told (<see cref="FactionEventKind.WarReadinessStep"/>, the highest step reached) and kept
/// (<see cref="WarReadinessState"/>): a readiness that falls back tells nothing, a step is told once a game.</para>
/// <para>Integers only, nothing rolls.</para>
/// </remarks>
public static class WarReadiness
{
    /// <summary>The highest readiness.</summary>
    public const int Max = 1000;

    // The first level of the walls is the wooden palisade; every level above it is of stone (buildings.json wall).
    private const int FirstStoneWallLevel = 2;

    /// <summary>The player's readiness for war now, 0…<see cref="Max"/>; <see cref="Max"/> without the data block.</summary>
    public static int Of(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.Raids.WarReadiness is null ? Max : PartsOf(sim).Total;
    }

    /// <summary>The parts of the player's readiness now (all 0 without the data block or a world).</summary>
    public static ReadinessParts PartsOf(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.Content.Raids.WarReadiness is not { } def || sim.World is not { } world)
        {
            return default;
        }

        string era = Construction.CurrentEra(sim).Id;
        int eraPoints = 0;
        foreach (ReadinessEraDef e in def.Eras)
        {
            eraPoints = string.Equals(e.Era, era, StringComparison.Ordinal) ? e.Points : eraPoints;
        }

        int residents = Math.Min(def.MaxResidents, Construction.SettlementPopulation(sim));
        int soldiers = Math.Min(def.MaxSoldiers, Economy.FoodSupply.Soldiers(sim));
        (_, byte wall, byte towers, _) = Intel.TownFortifications(sim, world);
        return new ReadinessParts(eraPoints, residents * def.PerResident, soldiers * def.PerSoldier, wall >= FirstStoneWallLevel ? def.StoneWalls : 0,
            Math.Min(def.MaxTowers, (int)towers) * def.PerTower);
    }

    /// <summary>Index of the last level of <paramref name="race"/> whose <see cref="SettlementLevelDef.MinReadiness"/> <paramref name="readiness"/> has reached.</summary>
    public static int LevelOf(RaceDef race, int readiness)
    {
        ArgumentNullException.ThrowIfNull(race);
        int level = 0;
        for (int i = 1; i < race.SettlementLevels.Count; i++)
        {
            if (race.SettlementLevels[i].MinReadiness <= readiness)
            {
                level = i;
            }
        }

        return level;
    }

    /// <summary>The highest level of <paramref name="race"/> the calendar may lift a settlement to at <paramref name="readiness"/>: one above <see cref="LevelOf"/>.</summary>
    public static int CalendarCap(RaceDef race, int readiness)
    {
        ArgumentNullException.ThrowIfNull(race);
        return Math.Min(race.SettlementLevels.Count - 1, LevelOf(race, readiness) + 1);
    }

    /// <summary>
    /// True when <paramref name="tech"/> may be learned or fielded with the player's era of order <paramref name="eraOrder"/> and readiness
    /// <paramref name="readiness"/>: its <see cref="TechOrderDef.MinPlayerEra"/> (an unknown era never) and its <see cref="TechOrderDef.MinReadiness"/>.
    /// </summary>
    public static bool Allows(ContentCatalog content, TechOrderDef tech, int eraOrder, int readiness)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(tech);
        if (tech.MinReadiness > readiness)
        {
            return false;
        }

        return tech.MinPlayerEra is not { } eraId || (content.TryGet(eraId, out EraDef era) && era.Order <= eraOrder);
    }

    /// <summary>
    /// True when the technology tag <paramref name="technology"/> of <paramref name="race"/> may be learned or fielded now (<see cref="Allows(ContentCatalog,
    /// TechOrderDef, int, int)"/> for its entry of the order; a tag outside the order always may).
    /// </summary>
    public static bool Allows(ContentCatalog content, RaceDef race, string technology, int eraOrder, int readiness)
    {
        ArgumentNullException.ThrowIfNull(race);
        foreach (TechOrderDef tech in race.TechOrderList)
        {
            if (string.Equals(tech.Id, technology, StringComparison.Ordinal))
            {
                return Allows(content, tech, eraOrder, readiness);
            }
        }

        return true;
    }

    /// <summary>The steps of <paramref name="def"/> that <paramref name="readiness"/> has reached (they rise, so the count from the lowest).</summary>
    public static int StepsReached(WarReadinessDef def, int readiness)
    {
        ArgumentNullException.ThrowIfNull(def);
        int reached = 0;
        while (reached < def.Steps.Count && def.Steps[reached].Readiness <= readiness)
        {
            reached++;
        }

        return reached;
    }

    /// <summary>The next step the readiness has not reached yet, or null when every step is reached or there is no data block.</summary>
    public static ReadinessStepDef? NextStep(Simulation sim, int readiness)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.Raids.WarReadiness is { } def && StepsReached(def, readiness) is var reached && reached < def.Steps.Count ? def.Steps[reached] : null;
    }

    /// <summary>
    /// The hourly part (called by <see cref="RaidDecision.RunHour"/>): when the readiness reached a step above the last one told, the highest step
    /// reached is told (<see cref="FactionEventKind.WarReadinessStep"/>: <see cref="FactionEvent.Reason"/> its id, <see cref="FactionEvent.Total"/> the
    /// readiness, <see cref="FactionEvent.Shift"/> its number from 1) and kept.
    /// </summary>
    internal static void Hour(Simulation sim, GameWorld world)
    {
        if (sim.Content.Raids.WarReadiness is not { } def || def.Steps.Count == 0)
        {
            return;
        }

        int readiness = PartsOf(sim).Total;
        int reached = StepsReached(def, readiness);
        WarReadinessState state = world.Factions.Readiness;
        if (reached <= state.Told)
        {
            return;
        }

        state.Tell(reached);
        ReadinessStepDef step = def.Steps[reached - 1];
        byte faction = FirstRaider(sim.Content);
        world.AddFactionEvent(sim.Tick, FactionEventKind.WarReadinessStep, faction, 0, step.Id, reached, readiness, CompassDirection.North, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The player's readiness for war reaches {readiness}: step {step} told",
            LogField.Of("readiness", readiness), LogField.Of("step", step.Id));
    }

    // The first AI faction whose race raids (the orcs): the letters speak of it; 0 without one.
    private static byte FirstRaider(ContentCatalog content)
    {
        for (int faction = FactionIds.Player + 1; faction < FactionIds.Count(content); faction++)
        {
            if (FactionIds.IsAi(content, faction) && FactionIds.RaceOf(content, faction).Raids)
            {
                return (byte)faction;
            }
        }

        return 0;
    }
}
