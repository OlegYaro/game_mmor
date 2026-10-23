using Core.Combat;
using Core.Entities;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// Raids on the map (FR-WAR-05, FR-WAR-16, ADR 0014). Slice C3 carries them out: the <c>raid</c> system (objectives,
/// ladders through <see cref="Siege.ISiegeHooks.PlanAssault"/>, plunder, retreat), the retreat itself and the console's
/// forced raid. In this build no party reaches the map, so the system has nothing to run.
/// </summary>
public static class RaidRules
{
    /// <summary>The <c>raid</c> system (<see cref="RaidSystem"/>); slice C3. Nothing in this build.</summary>
    internal static void Update(Simulation sim) => ArgumentNullException.ThrowIfNull(sim);

    /// <summary>The number of the party <paramref name="entity"/> fights for, or 0 when it is in none.</summary>
    public static int PartyOf(GameWorld world, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.PartyMembers.TryGet(entity, out PartyMember member) ? member.Party : 0;
    }

    /// <summary>Turns party <paramref name="party"/> to retreat with its loot; true when it did. Slice C3; in this build nothing happens (false).</summary>
    public static bool BeginRetreat(Simulation sim, int party)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return false;
    }

    /// <summary>Executes <see cref="DevForceRaidCommand"/> (slice C3).</summary>
    internal static void DevForce(Simulation sim, string faction, int points) =>
        M4CommandOutcome.NotYet(sim, DevForceRaidCommand.KindName, "C3", $"{faction} {points}");
}
