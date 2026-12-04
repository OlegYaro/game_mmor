using Core.Content;
using Core.Sim;

namespace Core.Economy;

/// <summary>
/// The settlement's gold and food balance a day as the top bar shows it (wave 3, К8): the tax in, the soldiers' wages and the decrees
/// out, the net of these; the army's extra food, the harvest of the staffed fields and bakeries, and the firewood the houses burn in this or the
/// coming winter. Read-only; trade and building costs come on top (the top bar's trend shows what really came in and went out).
/// </summary>
/// <param name="Tax">Gold the tax brings a day (<see cref="FoodSupply.TaxPerDay"/>).</param>
/// <param name="Wages">Gold the soldiers are paid a day (<see cref="FoodSupply.WagesPerDay"/>).</param>
/// <param name="Soldiers">Soldiers paid and fed (<see cref="FoodSupply.Soldiers"/>).</param>
/// <param name="ArmyFood">Food units the soldiers eat a day beyond a resident's share.</param>
/// <param name="Harvest">Food units a day the staffed fields and bakeries give now (<see cref="FoodSupply.HarvestPerDay"/>).</param>
/// <param name="Firewood">Firewood a day of this winter, or of the coming one (0 without a winter).</param>
/// <param name="DaysToWinter">Days to the next winter (0 in winter, -1 without one).</param>
/// <param name="Edicts">Gold the decrees that are on take a day (step 2 wave 2.4b, <see cref="Heroes.EdictRules.GoldPerDay"/>).</param>
public sealed record DailyBalance(int Tax, int Wages, int Soldiers, long ArmyFood, long Harvest, long Firewood, int DaysToWinter, int Edicts = 0)
{
    /// <summary>Tax less wages and the decrees.</summary>
    public int Net => Tax - Wages - Edicts;

    /// <summary>The balance now.</summary>
    public static DailyBalance Of(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int toWinter = Seasons.DaysUntilWinter(sim);
        SeasonDef winter = toWinter < 0 ? Seasons.Current(sim) : Seasons.OfDay(sim, sim.Now.Day + toWinter);
        return new DailyBalance(FoodSupply.TaxPerDay(sim), FoodSupply.WagesPerDay(sim), FoodSupply.Soldiers(sim), FoodSupply.ArmyFoodPerDay(sim),
            FoodSupply.HarvestPerDay(sim), toWinter < 0 ? 0 : Seasons.FirewoodPerDay(sim, winter), toWinter, Heroes.EdictRules.GoldPerDay(sim));
    }
}
