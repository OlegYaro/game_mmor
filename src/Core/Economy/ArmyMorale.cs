using Core.Content;
using Core.Entities;
using Core.Residents;
using Core.Sim;

namespace Core.Economy;

/// <summary>
/// The army's debt (wave 3, К8, P-78, P-79; step 2 wave 2.4a, CUT-15 «одна мораль»): a soldier serves for good, so unpaid wages or an
/// empty larder never make one leave. The army is in debt while the treasury and the next morning's tax cannot pay the next day's
/// wages, or while the settlement has no food (<see cref="GameWorld.DaysWithoutFood"/>), from the first payday on (day 1). The debt
/// refuses nothing and weakens no blow: the soldiers stand on their posts and towers, march and fight with their full Attack and
/// Defense. It lowers the battle morale instead: a squad led by a soldier in debt begins a fight with at most its start less
/// <see cref="MoraleDef.DebtStartPenalty"/> (<c>Combat.Morale.OnFightBegins</c>, through <c>IBattleCity.IsSoldierInDebt</c>). Gold or food ends it at once. A pure
/// function of the saved state (the treasury, the residents, the days without food), cached for the tick, so the save format is
/// unchanged.
/// </summary>
public static class ArmyMorale
{
    /// <summary>True while the army is in debt (see the class remarks); false without soldiers or army rules.</summary>
    public static bool InDebt(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || sim.Content.Economy.Army is null)
        {
            return false;
        }

        if (world.DebtTick == sim.Tick)
        {
            return world.DebtNow;
        }

        bool debt = FoodSupply.Soldiers(sim) > 0 && (world.DaysWithoutFood > 0 || Unpaid(sim, world));
        world.DebtTick = sim.Tick;
        world.DebtNow = debt;
        return debt;
    }

    /// <summary>
    /// True when <paramref name="entity"/> is a paid soldier of the settlement (a resident whose profession is a soldier; not a villager
    /// of the militia) and the army is in debt.
    /// </summary>
    public static bool IsSoldierInDebt(Simulation sim, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Residents.TryGet(entity, out Resident resident)
            && Jobs.WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession)) && InDebt(sim);
    }

    /// <summary>
    /// Days until the army falls into debt for want of gold at today's tax and wages: 0 when it already is, -1 when the tax covers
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
