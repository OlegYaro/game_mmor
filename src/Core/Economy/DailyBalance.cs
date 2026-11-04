using Core.Content;
using Core.Sim;

namespace Core.Economy;

/// <summary>
/// The settlement's gold and food balance a day as the top bar shows it (wave 3, К8, К13): the tax in, the soldiers' wages and the
/// luxury buildings' feasts (a week's cost spread over its days) out, the net of these; the army's extra food, the harvest of
/// the staffed fields and bakeries, and the firewood the houses burn in this or the coming winter. Read-only; trade and building
/// costs come on top (the top bar's trend shows what really came in and went out).
/// </summary>
/// <param name="Tax">Gold the tax brings a day (<see cref="FoodSupply.TaxPerDay"/>).</param>
/// <param name="Wages">Gold the soldiers are paid a day (<see cref="FoodSupply.WagesPerDay"/>).</param>
/// <param name="Soldiers">Soldiers paid and fed (<see cref="FoodSupply.Soldiers"/>).</param>
/// <param name="FeastsPerWeek">Gold the luxury buildings' feasts cost a week at today's population.</param>
/// <param name="ArmyFood">Food units the soldiers eat a day beyond a resident's share.</param>
/// <param name="Harvest">Food units a day the staffed fields and bakeries give now (<see cref="FoodSupply.HarvestPerDay"/>).</param>
/// <param name="Firewood">Firewood a day of this winter, or of the coming one (0 without a winter).</param>
/// <param name="DaysToWinter">Days to the next winter (0 in winter, -1 without one).</param>
/// <param name="Places">Wave 4: gold the places of power the player holds pay this morning (<see cref="Loot.LairSites.Yield"/>).</param>
public sealed record DailyBalance(int Tax, int Wages, int Soldiers, int FeastsPerWeek, long ArmyFood, long Harvest, long Firewood, int DaysToWinter, int Places = 0)
{
    /// <summary>Tax and the places' income less wages less the feasts' share of a day (rounded towards a loss).</summary>
    public int Net => Tax + Places - Wages - ((FeastsPerWeek + 6) / 7);

    /// <summary>The balance now.</summary>
    public static DailyBalance Of(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int feasts = 0;
        foreach ((_, _, LuxuryDef luxury) in Luxury.Buildings(sim))
        {
            feasts += Luxury.FeastCost(sim, luxury);
        }

        int toWinter = Seasons.DaysUntilWinter(sim);
        SeasonDef winter = toWinter < 0 ? Seasons.Current(sim) : Seasons.OfDay(sim, sim.Now.Day + toWinter);
        return new DailyBalance(FoodSupply.TaxPerDay(sim), FoodSupply.WagesPerDay(sim), FoodSupply.Soldiers(sim), feasts, FoodSupply.ArmyFoodPerDay(sim),
            FoodSupply.HarvestPerDay(sim), toWinter < 0 ? 0 : Seasons.FirewoodPerDay(sim, winter), toWinter, Loot.LairSites.Yield(sim).Gold);
    }
}
