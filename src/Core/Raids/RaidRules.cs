using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// Raids on the map (FR-WAR-05, FR-WAR-16, ADR 0014; slice C3): the <c>raid</c> system, the retreat of a party and the
/// console's forced raid. The decision is <see cref="RaidDecision"/>, the strategic layer <see cref="RaidParty"/>, the
/// party on the map <see cref="RaidTactics"/>, the alarm <see cref="AlarmRules"/>.
/// </summary>
public static class RaidRules
{
    /// <summary>
    /// The <c>raid</c> system (<see cref="RaidSystem"/>): returns at once unless a party is on the map, the alarm is on or the
    /// hero walks to a shelter; then the parties (<see cref="RaidTactics"/>), then the alarm (<see cref="AlarmRules"/>).
    /// </summary>
    internal static void Update(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return;
        }

        bool onMap = RaidTactics.AnyOnMap(world);
        bool playerRaid = PlayerRaidRules.HasParty(world);
        if (!onMap && !playerRaid && !AlarmRules.HasWork(world))
        {
            return;
        }

        if (playerRaid)
        {
            PlayerRaidRules.Update(sim, world); // slice C6: the player's own raid
        }

        if (onMap)
        {
            RaidTactics.Update(sim, world);
        }

        AlarmRules.Update(sim, world);
    }

    /// <summary>The number of the party <paramref name="entity"/> fights for, or 0 when it is in none.</summary>
    public static int PartyOf(GameWorld world, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.PartyMembers.TryGet(entity, out PartyMember member) ? member.Party : 0;
    }

    /// <summary>
    /// Turns party <paramref name="party"/> (engaged on the player's map) to retreat with its loot (<see cref="RaidTactics"/>);
    /// true when it did, false when it is not engaged.
    /// </summary>
    public static bool BeginRetreat(Simulation sim, int party)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && RaidTactics.BeginRetreat(sim, world, party);
    }

    /// <summary>
    /// Executes <see cref="DevForceRaidCommand"/>: <paramref name="faction"/> (empty: the first faction whose race raids)
    /// decides a raid at once, past the grace period, the cooldown and the anger, with <paramref name="points"/> raid points
    /// (0: the formula's). The party gathers, marches and warns as any other (<see cref="RaidParty"/>).
    /// </summary>
    internal static void DevForce(Simulation sim, string faction, int points)
    {
        if (sim.World is not { } world || !world.Factions.IsSetUp)
        {
            Refuse(sim, "the simulation has no world or its factions are not set up");
            return;
        }

        byte id = 0;
        if (string.IsNullOrEmpty(faction))
        {
            for (int f = FactionIds.Player + 1; f < FactionIds.Count(sim.Content) && id == 0; f++)
            {
                id = FactionIds.RaceOf(sim.Content, f).Raids ? (byte)f : (byte)0;
            }
        }
        else if (!FactionIds.TryParse(sim.Content, faction, out id))
        {
            id = 0;
        }

        if (!FactionIds.IsAi(sim.Content, id))
        {
            Refuse(sim, $"'{faction}' is not a faction that can raid");
            return;
        }

        if (!RaidParty.TryLaunch(sim, world, id, PartyKind.Raid, Math.Max(0, points), 0, out _, out string? reason))
        {
            Refuse(sim, reason ?? "no raid is possible");
        }
    }

    private static void Refuse(Simulation sim, string why)
    {
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "{kind} ignored: {why}", LogField.Of("kind", DevForceRaidCommand.KindName),
            LogField.Of("why", why));
        sim.World?.AddCombatEvent(sim.Tick, CombatEventKind.CommandRejected, EntityId.None, EntityId.None, DevForceRaidCommand.KindName,
            AlarmRules.RefusedReason, -1, -1);
    }
}
