using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Logging;
using Core.Sim;

namespace Core.Economy;

/// <summary>
/// Luxury buildings (wave 3, К13, plan §2.E п. 5: the tavern and the chapel; <see cref="LuxuryDef"/>): a weak pull on
/// newcomers while they stand, and a weekly feast paid in gold out of the treasury that calls one more wanderer. Nothing of it
/// is saved: the feast day follows from the calendar, the feast is paid and counted in the same arrival roll.
/// </summary>
/// <remarks>
/// <para><b>Pull.</b> Every finished luxury building (active, or upgrading at its old level) adds its level's
/// <see cref="LuxuryDef.ArrivalPoints"/> to the arrival chance (<see cref="Residents.Arrivals.ComputeOdds"/>).</para>
/// <para><b>Feast.</b> On a building's <see cref="LuxuryDef.FeastDayOfWeek"/>, at the day's second arrival roll
/// (<see cref="EconomyBalanceDef.ArrivalExtraHour"/>), each such building in entity order holds its feast when the treasury has
/// <see cref="FeastCost"/>: the gold is paid, the second roll happens whatever the population and the chance (it is otherwise
/// only for small, well-off settlements; a roll only the feast opened has the feast's own weak chance,
/// <see cref="Residents.Arrivals.FeastChancePermille"/>) and gets the feast's <see cref="LuxuryDef.FeastArrivalPoints"/>. Without the gold there
/// is no feast (an event says so). A settlement without a center or residents holds none.</para>
/// </remarks>
public static class Luxury
{
    /// <summary>The finished luxury buildings of the player's settlement and their level's definition, in entity order.</summary>
    public static IReadOnlyList<(EntityId Building, BuildingDef Def, LuxuryDef Luxury)> Buildings(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var found = new List<(EntityId, BuildingDef, LuxuryDef)>();
        if (sim.World is not { } world)
        {
            return found;
        }

        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building b = buildings[i];
            if (b.Settlement != Building.PlayerSettlement || b.State == BuildingState.Constructing)
            {
                continue;
            }

            BuildingDef def = Construction.DefOf(sim.Content, b);
            int level = b.State == BuildingState.Upgrading ? b.Level - 1 : b.Level;
            if (level >= 1 && def.Levels[level - 1].Luxury is { } luxury)
            {
                found.Add((owners[i], def, luxury));
            }
        }

        return found;
    }

    /// <summary>Arrival chance points of the luxury buildings that stand (see the class remarks).</summary>
    public static int ArrivalPoints(Simulation sim)
    {
        int points = 0;
        foreach ((_, _, LuxuryDef luxury) in Buildings(sim))
        {
            points += luxury.ArrivalPoints;
        }

        return points;
    }

    /// <summary>Gold one feast of <paramref name="luxury"/> costs now: <see cref="LuxuryDef.FeastGoldPerResident"/> × the residents.</summary>
    public static int FeastCost(Simulation sim, LuxuryDef luxury)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(luxury);
        return sim.World is { } world ? luxury.FeastGoldPerResident * FoodSupply.Eaters(world) : 0;
    }

    /// <summary>True when <paramref name="day"/> is the feast day of <paramref name="luxury"/>.</summary>
    public static bool IsFeastDay(Simulation sim, LuxuryDef luxury, long day)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(luxury);
        return day % sim.Content.Time.DaysPerWeek == luxury.FeastDayOfWeek;
    }

    /// <summary>True when a standing luxury building holds its feast on game day <paramref name="day"/> (wave 3; the gold is not checked).</summary>
    public static bool FeastDue(Simulation sim, long day)
    {
        foreach ((_, _, LuxuryDef luxury) in Buildings(sim))
        {
            if (IsFeastDay(sim, luxury, day))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whole days from today to the next feast day of <paramref name="luxury"/> (0: today).</summary>
    public static int DaysToFeast(Simulation sim, LuxuryDef luxury)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(luxury);
        int week = sim.Content.Time.DaysPerWeek;
        return (int)((((luxury.FeastDayOfWeek - sim.Now.Day) % week) + week) % week);
    }

    /// <summary>
    /// Holds today's feasts at the second arrival roll (see the class remarks) and returns the arrival points they add.
    /// </summary>
    internal static int HoldFeasts(Simulation sim, GameWorld world)
    {
        if (FoodSupply.Eaters(world) == 0 || Construction.FindCenter(sim) == EntityId.None)
        {
            return 0;
        }

        int points = 0;
        long day = sim.Now.Day;
        foreach ((EntityId building, BuildingDef def, LuxuryDef luxury) in Buildings(sim))
        {
            if (!IsFeastDay(sim, luxury, day))
            {
                continue;
            }

            int cost = FeastCost(sim, luxury);
            if (world.Treasury < cost)
            {
                world.AddEconomyEvent(sim.Tick, EconomyEventKind.Feast, def.Id, 0, cost, 0, building);
                sim.Log.Write(sim.Tick, LogLevel.Info, EconomyRules.LogCategory, "{message}",
                    LogField.Of("message", $"No feast at {building} ({def.Id}): {cost} gold needed, {world.Treasury} in the treasury"));
                continue;
            }

            Treasury.Pay(sim, cost);
            points += luxury.FeastArrivalPoints;
            world.AddEconomyEvent(sim.Tick, EconomyEventKind.Feast, def.Id, cost, 0, luxury.FeastArrivalPoints, building);
            sim.Log.Write(sim.Tick, LogLevel.Info, EconomyRules.LogCategory, "{message}",
                LogField.Of("message", $"Feast at {building} ({def.Id}): {cost} gold, +{luxury.FeastArrivalPoints} arrival points"));
        }

        return points;
    }
}
