using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Logging;
using Core.Sim;

namespace Core.Economy;

/// <summary>
/// What the seasons do (wave 3, V3 = A, К15, CON-012; <see cref="SeasonDef"/> in <c>data/balance/time.json</c>). Everything
/// follows from the calendar and the stocks: nothing of it is saved (format v23 unchanged).
/// </summary>
/// <remarks>
/// <para><b>The day's start</b> (<see cref="OnDayStart"/>, after the meal): a season that spoils food takes
/// <see cref="SeasonDef.SpoilPermille"/> of each perishable food (<see cref="ItemDef.Perishable"/>, rounded up) from the
/// storages in entity order; a season that asks for firewood burns <see cref="FirewoodPerDay"/> of
/// <see cref="TimeBalanceDef.FirewoodItem"/> from the storages (no outpost, entity order). What is short is not owed.</para>
/// <para><b>Cold.</b> While a firewood season has residents and no firewood is left in the storages
/// (<see cref="IsCold"/>), the residents work at <see cref="SeasonDef.ColdSlowdownPermille"/>
/// (<see cref="Jobs.JobBoard.SkillSpeedPermille"/>) and no newcomer comes (<see cref="Residents.Arrivals"/>). The answer is
/// cached for the tick it was asked in (a pure function of the state at the tick's first question).</para>
/// <para><b>Fields and berries.</b> A season without <see cref="SeasonDef.FieldsGrow"/> starts no field work and ends the
/// running one (the farmers do hands work); one without <see cref="SeasonDef.Forage"/> has no berries for the residents nor
/// the hero. Raids (<see cref="RaidsAllowed"/>) and travel speed (<see cref="TravelPermille"/>) follow the season too.</para>
/// </remarks>
public static class Seasons
{
    /// <summary>The season now.</summary>
    public static SeasonDef Current(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.Time.SeasonAt(sim.Now.Season);
    }

    /// <summary>The season of game day <paramref name="day"/>.</summary>
    public static SeasonDef OfDay(Simulation sim, long day)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.Time.SeasonAt(SeasonIndexOf(sim, day));
    }

    /// <summary>The season index (0 spring … 3 winter) of game day <paramref name="day"/>.</summary>
    public static int SeasonIndexOf(Simulation sim, long day)
    {
        ArgumentNullException.ThrowIfNull(sim);
        TimeBalanceDef time = sim.Content.Time;
        long dayOfYear = Math.Max(0, day) % ((long)time.DaysPerSeason * time.SeasonsPerYear);
        return (int)(dayOfYear / time.DaysPerSeason);
    }

    /// <summary>True in a winter season now.</summary>
    public static bool IsWinter(Simulation sim) => Current(sim).Winter;

    /// <summary>True while fields give their harvest now.</summary>
    public static bool FieldsGrow(Simulation sim) => Current(sim).FieldsGrow;

    /// <summary>True while the bushes carry berries now.</summary>
    public static bool CanForage(Simulation sim) => Current(sim).Forage;

    /// <summary>True while a faction may decide a new raid at <paramref name="tick"/>.</summary>
    public static bool RaidsAllowed(Simulation sim, long tick)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return OfDay(sim, Math.Max(0, tick) / sim.Calendar.TicksPerDay).Raids;
    }

    /// <summary>Travel and march speed across the map now, in thousandths of the usual.</summary>
    public static int TravelPermille(Simulation sim) => Current(sim).TravelPermille;

    /// <summary>Game days left in the current season, today included (1 on its last day).</summary>
    public static int DaysLeft(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.Time.DaysPerSeason - sim.Now.DayOfSeason;
    }

    /// <summary>
    /// Whole days from today to the first day of the next winter season (0 in winter; -1 when no season is winter).
    /// </summary>
    public static int DaysUntilWinter(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        TimeBalanceDef time = sim.Content.Time;
        int year = time.DaysPerSeason * time.SeasonsPerYear;
        for (int ahead = 0; ahead <= year; ahead++)
        {
            if (OfDay(sim, sim.Now.Day + ahead).Winter)
            {
                return ahead;
            }
        }

        return -1;
    }

    /// <summary>Firewood the houses burn a day now: residents × the season's thousandths, rounded up; 0 outside such a season.</summary>
    public static long FirewoodPerDay(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return FirewoodPerDay(sim, Current(sim));
    }

    /// <summary>Firewood the houses burn a day in <paramref name="season"/> at today's population.</summary>
    public static long FirewoodPerDay(Simulation sim, SeasonDef season)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(season);
        int eaters = sim.World is { } world ? FoodSupply.Eaters(world) : 0;
        long firewood = ((long)eaters * season.FirewoodPerResidentPermille + 999) / 1000;
        return Heroes.ChiefRules.Scale(sim, TalentEffects.FirewoodPermille, firewood, up: true); // wave 5a: the steward's stores
    }

    /// <summary>
    /// True while a firewood season has residents and the storages hold no firewood (see the class remarks). Cached for the tick.
    /// </summary>
    public static bool IsCold(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return false;
        }

        if (world.ColdTick == sim.Tick)
        {
            return world.ColdNow;
        }

        bool cold = FirewoodPerDay(sim) > 0 && sim.Content.TryGetId(sim.Content.Time.FirewoodItem, out DefId wood) && InStorages(sim, world, wood) == 0;
        world.ColdTick = sim.Tick;
        world.ColdNow = cold;
        return cold;
    }

    /// <summary>The work speed factor of the cold now, in thousandths (1000 when warm).</summary>
    public static int WorkPermille(Simulation sim) => IsCold(sim) ? Current(sim).ColdSlowdownPermille : 1000;

    /// <summary>The daily part of the seasons at a day's start (see the class remarks); after the meal, before the tax.</summary>
    internal static void OnDayStart(Simulation sim, GameWorld world)
    {
        long day = sim.Now.Day;
        SeasonDef season = Current(sim);
        if (day > 0 && SeasonIndexOf(sim, day - 1) != sim.Now.Season)
        {
            world.AddEconomyEvent(sim.Tick, EconomyEventKind.SeasonBegan, season.Id, sim.Now.Season, 0, sim.Content.Time.DaysPerSeason);
            sim.Log.Write(sim.Tick, LogLevel.Info, EconomyRules.LogCategory, "{message}", LogField.Of("message", $"Day {day}: {season.Id} begins"));
        }

        if (season.SpoilPermille > 0)
        {
            Spoil(sim, world, season);
        }

        long firewood = FirewoodPerDay(sim, season);
        if (firewood > 0 && sim.Content.TryGetId(sim.Content.Time.FirewoodItem, out DefId wood))
        {
            int burnt = TakeFromStorages(sim, world, wood, (int)Math.Min(int.MaxValue, firewood), LedgerFlow.Consumed);
            int missing = (int)(firewood - burnt);
            world.AddEconomyEvent(sim.Tick, EconomyEventKind.Firewood, sim.Content.Time.FirewoodItem, burnt, missing, 0);
            sim.Log.Write(sim.Tick, missing > 0 ? LogLevel.Warning : LogLevel.Info, EconomyRules.LogCategory, "{message}",
                LogField.Of("message", missing > 0 ? $"Firewood: {burnt} of {firewood} burnt, the houses are cold" : $"Firewood: {burnt} burnt"));
        }

        world.ColdTick = -1;
    }

    // Each perishable food in the storages loses the season's share (rounded up), in entity order.
    private static void Spoil(Simulation sim, GameWorld world, SeasonDef season)
    {
        IReadOnlyList<IContentDef> defs = sim.Content.All;
        for (int d = 0; d < defs.Count; d++)
        {
            if (defs[d] is not ItemDef { Perishable: true, FoodValue: > 0 } food)
            {
                continue;
            }

            var item = new DefId(d + 1);
            long stored = InStorages(sim, world, item);
            int share = (int)Math.Min(int.MaxValue, Heroes.ChiefRules.Scale(sim, TalentEffects.SpoilPermille, ((stored * season.SpoilPermille) + 999) / 1000, up: true));
            if (share <= 0)
            {
                continue;
            }

            int spoilt = TakeFromStorages(sim, world, item, share, LedgerFlow.Lost);
            world.AddEconomyEvent(sim.Tick, EconomyEventKind.Spoiled, food.Id, spoilt, 0, 0);
        }
    }

    // Count of `item` in the settlement's available storages, outposts left out (they hold the mine's ore only).
    internal static long InStorages(Simulation sim, GameWorld world, DefId item)
    {
        long total = 0;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (IsMainStorage(sim, world, owners[i], buildings[i]))
            {
                total += world.Inventories.Get(owners[i]).Count(item);
            }
        }

        return total;
    }

    // Takes up to `count` of `item` from the main storages in entity order; returns how many it took (ledger: `flow`).
    private static int TakeFromStorages(Simulation sim, GameWorld world, DefId item, int count, LedgerFlow flow)
    {
        int left = count;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length && left > 0; i++)
        {
            if (!IsMainStorage(sim, world, owners[i], buildings[i]))
            {
                continue;
            }

            ref Inventory stock = ref world.Inventories.Get(owners[i]);
            stock = stock.Remove(item, left, out int removed);
            left -= removed;
        }

        world.Ledger.Add(flow, item, count - left);
        return count - left;
    }

    private static bool IsMainStorage(Simulation sim, GameWorld world, EntityId owner, Building building) =>
        Construction.IsAvailableStorage(world, owner, building) && !Outposts.IsOutpost(Construction.DefOf(sim.Content, building));
}
