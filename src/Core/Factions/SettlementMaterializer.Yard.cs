using Core.Content;
using Core.Entities;
using Core.Sim;

namespace Core.Factions;

/// <summary>
/// What a camp's engine yard shows (wave 4a, Б17, 03_combat_design §8.3; <see cref="SettlementMaterializer.EngineYardOf"/>): the siege
/// engine it works on and how far, or the one it has finished.
/// </summary>
/// <param name="Engine">The engine unit (<see cref="UnitDef.Engine"/> set).</param>
/// <param name="ProgressPermille">How far its technology is, 0–999 while the camp saves for it; 1000 once learned.</param>
public readonly record struct EngineYard(DefId Engine, int ProgressPermille)
{
    /// <summary>True once the engine is finished (its technology learned).</summary>
    public bool Finished => ProgressPermille >= 1000;
}

/// <summary>The signs of a camp's intent that a scout sees on the map (wave 4a, Б17): the engine yard and the gathering fire.</summary>
public static partial class SettlementMaterializer
{
    private const int FullPermille = 1000;

    /// <summary>
    /// The engine yard of <paramref name="settlement"/> (wave 4a, Б17): while the camp saves its craft points for a technology that brings a
    /// siege engine of its race's army (<see cref="ArmyEntryDef.Technology"/>), that engine unfinished with the share of its cost saved;
    /// otherwise the last engine of the army it knows (<see cref="CampGrowth.Knows"/>), finished; null without either (no yard), for a
    /// destroyed or subjugated camp. Read only; the presentation shows it only for a camp the player has scouted.
    /// </summary>
    public static EngineYard? EngineYardOf(Simulation sim, SettlementRecord settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || settlement.State == SettlementState.Destroyed || settlement.IsSubjugated || settlement.IsStand)
        {
            return null; // step 3b, wave 3б.8: a stand builds no engines (its camp does)
        }

        RaceDef race = FactionIds.RaceOf(sim.Content, settlement.Faction);
        if (CampGrowth.TargetOf(sim, settlement) is { } target && EngineOf(sim.Content, race, target.Id) is { } building)
        {
            int craft = world.Factions.CampGrowth.TryGet(settlement.Id, out CampGrowthRecord record) ? record.Craft : 0;
            return new EngineYard(building, (int)Math.Min(FullPermille - 1, (long)craft * FullPermille / target.Cost));
        }

        EngineYard? finished = null;
        foreach (ArmyEntryDef entry in race.Army)
        {
            if (entry.Technology is { } technology && EngineOf(sim.Content, race, technology) is { } engine
                && CampGrowth.Knows(sim, settlement.Id, race, settlement.Level, technology))
            {
                finished = new EngineYard(engine, FullPermille);
            }
        }

        return finished;
    }

    /// <summary>
    /// How high the gathering fire of <paramref name="settlement"/> burns (wave 4a, Б17, 03 §8.3 «костёр орков разгорается при сборе
    /// набега»), in thousandths: 0 while no war party of the camp gathers; else the share of its gathering time gone, at least 1, so it
    /// flares up as the raid's departure nears. Read only.
    /// </summary>
    public static int GatheringFirePermille(Simulation sim, SettlementRecord settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        int fire = 0;
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Source != settlement.Id || party.Kind == PartyKind.Player || party.State != PartyState.Gathering)
            {
                continue;
            }

            long span = Math.Max(1, party.DepartTick - party.DecisionTick);
            long gone = Math.Clamp(sim.Tick - party.DecisionTick, 0, span);
            fire = Math.Max(fire, (int)Math.Max(1, gone * FullPermille / span));
        }

        return fire;
    }

    // The siege engine of the race's army that the technology brings, or null.
    private static DefId? EngineOf(ContentCatalog content, RaceDef race, string technology)
    {
        foreach (ArmyEntryDef entry in race.Army)
        {
            if (string.Equals(entry.Technology, technology, StringComparison.Ordinal) && content.TryGetId(entry.Unit, out DefId unit)
                && content.Get(unit) is UnitDef { Engine: not null })
            {
                return unit;
            }
        }

        return null;
    }
}
