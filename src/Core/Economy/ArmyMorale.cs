using Core.Content;
using Core.Entities;
using Core.Residents;
using Core.Sim;

namespace Core.Economy;

/// <summary>
/// The soldiers' grumbling (wave 3, К8, P-78, P-79): a soldier serves for good, so unpaid wages or an empty larder never make
/// one leave. Instead the soldiers grumble while the treasury and the next morning's tax cannot pay the next day's wages, or
/// while the settlement has no food (<see cref="GameWorld.DaysWithoutFood"/>), from the first payday on (day 1): they take no alarm posts and no tower, the hero's
/// own raid does not set out, and in a fight they lose <see cref="ArmyUpkeepDef.GrumbleAttackMalus"/> Attack and
/// <see cref="ArmyUpkeepDef.GrumbleDefenseMalus"/> Defense. Gold or food ends it at once. A pure function of the saved state
/// (the treasury, the residents, the days without food), cached for the tick, so the save format is unchanged.
/// </summary>
public static class ArmyMorale
{
    /// <summary>True while the soldiers grumble (see the class remarks); false without soldiers or army rules.</summary>
    public static bool IsGrumbling(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || sim.Content.Economy.Army is null)
        {
            return false;
        }

        if (world.GrumbleTick == sim.Tick)
        {
            return world.GrumbleNow;
        }

        bool grumbling = FoodSupply.Soldiers(sim) > 0 && (world.DaysWithoutFood > 0 || Unpaid(sim, world));
        world.GrumbleTick = sim.Tick;
        world.GrumbleNow = grumbling;
        return grumbling;
    }

    /// <summary>True when <paramref name="entity"/> is a soldier of the settlement and the soldiers grumble.</summary>
    public static bool IsGrumblingSoldier(Simulation sim, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Residents.TryGet(entity, out Resident resident)
            && Jobs.WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession)) && IsGrumbling(sim);
    }

    /// <summary>
    /// Days until the soldiers grumble for want of gold at today's tax and wages: 0 when they already do, -1 when the tax covers
    /// the wages (or there are no soldiers). The top bar warns <see cref="ArmyUpkeepDef.WarnDays"/> days ahead.
    /// </summary>
    public static int DaysUntilUnpaid(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || sim.Content.Economy.Army is null || FoodSupply.Soldiers(sim) == 0)
        {
            return -1;
        }

        if (Unpaid(sim, world))
        {
            return 0;
        }

        long tax = FoodSupply.TaxPerDay(sim);
        long wages = FoodSupply.WagesPerDay(sim);
        long net = tax - wages;
        if (net >= 0)
        {
            return -1;
        }

        // The day d when treasury + d × net + tax < wages first holds.
        long margin = world.Treasury + tax - wages;
        return (int)Math.Min(int.MaxValue, (margin / -net) + 1);
    }

    // The treasury and the next morning's tax cannot pay the next day's wages, once the first payday (the morning of day 1) is
    // past: before it nobody has missed a wage.
    private static bool Unpaid(Simulation sim, GameWorld world) =>
        sim.Now.Day >= 1 && (long)world.Treasury + FoodSupply.TaxPerDay(sim) < FoodSupply.WagesPerDay(sim);
}
