using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Raids;
using Core.Sim;

namespace Game.Battle;

/// <summary>
/// Which camp the general's windows aim at (iteration 2, Б9, И4; before wave 3b the panel «Свой набег» chose it), Godot-free so the tests check
/// it: a settlement that can be attacked at all, the camp the last raid came from while it can be answered, the nearest explored hostile camp
/// to the hero, and the explored settlement whose marker lies near a point of the world map.
/// </summary>
public static class CampaignTargets
{
    /// <summary>True for a settlement of the table that is not destroyed, not subjugated and has a template (a march on it is not refused as no target).</summary>
    public static bool IsAttackable(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return settlement != 0 && sim.World is { } world && StrategicSettlements.TryGet(world, settlement, out SettlementRecord s)
            && s.State != SettlementState.Destroyed && !s.IsSubjugated && SettlementMaterializer.TemplateOf(sim.Content, s) is not null;
    }

    /// <summary>
    /// The camp the last raid on the player came from while it can still be attacked (И4 «Ответный поход»), or 0. Concept rework step 1 (Р5):
    /// only once it is found (its center tile explored: the scout on its track came back, the hunters brought word, easy scouting, or the hero
    /// saw it); until then the answer is «Пойти по следу» (<see cref="TrackTarget"/>).
    /// </summary>
    public static int RetaliationOf(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { Factions.LastRaid: { } last } world && IsAttackable(sim, last.Source) && StrategicSettlements.TryGet(world, last.Source, out SettlementRecord camp)
            && Scouting.IsFound(world, camp) ? last.Source : 0;
    }

    /// <summary>
    /// The camp of the last raid while it is still to be found on its track (concept rework step 1, Р5: «Пойти по следу» is offered, enabled or
    /// with Core's reason), or 0.
    /// </summary>
    public static int TrackTarget(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return Scouting.TrackSource(sim);
    }

    /// <summary>
    /// The nearest camp to the hero whose center the player has explored, that can be attacked and whose faction is hostile (wave 1a, ONB-007:
    /// a peaceful town is a partner, not a target); 0 for none.
    /// </summary>
    public static int NearestCamp(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || world.HeroEntity == EntityId.None || !sim.Positions.TryGet(world.HeroEntity, out Position at))
        {
            return 0;
        }

        int best = 0;
        long bestDistance = long.MaxValue;
        foreach (SettlementRecord s in world.Factions.Settlements)
        {
            if (!IsAttackable(sim, s.Id) || world.Fog.GetState(s.X, s.Y) == FogState.Unknown || !FactionRules.IsHostile(sim, FactionIds.Player, s.Faction))
            {
                continue;
            }

            long dx = s.X - at.TileX;
            long dy = s.Y - at.TileY;
            if ((dx * dx) + (dy * dy) < bestDistance)
            {
                (best, bestDistance) = (s.Id, (dx * dx) + (dy * dy));
            }
        }

        return best;
    }

    /// <summary>The camp «Собрать войско» aims at: the last raid's camp while it can be answered, else the nearest explored hostile camp; 0 for none.</summary>
    public static int DefaultTarget(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int answer = RetaliationOf(sim);
        return answer != 0 ? answer : NearestCamp(sim);
    }

    /// <summary>
    /// The explored settlement with a camp layout whose center tile is nearest to (<paramref name="x"/>, <paramref name="y"/>) within
    /// <paramref name="radius"/> tiles (a click on its marker on the world map), or 0. An unexplored one is never found: it has no marker.
    /// </summary>
    public static int SettlementNear(Simulation sim, int x, int y, int radius)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        int best = 0;
        long bestDistance = ((long)radius * radius) + 1;
        foreach (SettlementRecord s in world.Factions.Settlements)
        {
            if (world.Fog.GetState(s.X, s.Y) == FogState.Unknown || SettlementMaterializer.TemplateOf(sim.Content, s) is null)
            {
                continue;
            }

            long dx = s.X - x;
            long dy = s.Y - y;
            long distance = (dx * dx) + (dy * dy);
            if (distance < bestDistance)
            {
                (best, bestDistance) = (s.Id, distance);
            }
        }

        return best;
    }
}
