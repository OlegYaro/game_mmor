using Core.Sim;

namespace Core.Combat;

/// <summary>
/// Step 4, wave 4.5 (owner's decision Р1: the hire is reversible): <see cref="UnitOrder.Disband"/> of <see cref="UnitOrderCommand"/>. The order
/// is framed here like the others; who may leave the army and what becomes of him is the army's (<see cref="Army.LevyRules.WhyNotDisband"/>,
/// <see cref="Army.LevyRules.Disband"/>), so the battle module names no type of the city (ADR 0038).
/// </summary>
public static partial class CommandOrders
{
    /// <summary>Rejection of a disband (step 4, wave 4.5): the alarm is on — nobody leaves the army in a fight.</summary>
    public const string DisbandInAlarm = "disband_in_alarm";

    /// <summary>Skip reason of a disband: the fighter marches with the campaign (or is mustered for it).</summary>
    public const string InCampaign = "in_campaign";

    /// <summary>Skip reason of a disband: the fighter is no soldier of the player (the hero, an engine, a militia villager, a spawned fighter).</summary>
    public const string NotASoldier = "not_a_soldier";

    /// <summary>
    /// Executes <see cref="UnitOrder.Disband"/>: every soldier of the selection leaves the army (<see cref="Army.LevyRules.Disband"/>) — a
    /// serviceman of the levy goes home into the pool, a resident back to its former trade; the weapon goes back to the storage. The whole order
    /// is turned down while the alarm is on (<see cref="DisbandInAlarm"/>); a fighter that is no soldier of the player (<see cref="NotASoldier"/>)
    /// or marches with the campaign (<see cref="InCampaign"/>) is skipped. Returns how many left the army.
    /// </summary>
    internal static int Disband(Simulation sim, UnitSelection units)
    {
        const string Kind = UnitOrderCommand.KindName;
        if (!TryBegin(sim, Kind, units, out GameWorld world))
        {
            return 0;
        }

        if (world.Combat.Alarm.On)
        {
            Reject(sim, world, Kind, DisbandInAlarm);
            return 0;
        }

        int given = 0;
        for (int i = 0; i < units.Count; i++)
        {
            Entities.EntityId unit = units[i];
            if (!Check(sim, world, Kind, units, i))
            {
                continue;
            }

            if (Army.LevyRules.WhyNotDisband(sim, unit) is { } why)
            {
                Skip(sim, world, Kind, unit, why);
                continue;
            }

            CombatRules.ClearOrder(sim, unit);
            Army.LevyRules.Disband(sim, unit);
            given++;
        }

        return Done(sim, Kind, units, given);
    }
}
