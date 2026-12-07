using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Logging;
using Core.Residents;
using Core.Sim;

namespace Core.Economy;

/// <summary>
/// The settlement's economy rules that change the state (FR-ECO-01, FR-ECO-06, FR-ECO-10, A5): the daily meal and the
/// tax, the food shortage and hungry residents leaving, the hero's deposit, loading the saved economy. Read-only numbers are in
/// <see cref="FoodSupply"/> and <see cref="Storages"/>.
/// </summary>
/// <remarks>
/// <para>At the first tick of every game day (not tick 0): every resident but the leaving ones eats
/// <see cref="EconomyBalanceDef.FoodPerResidentPerDay"/> food units from the available storages. Food items (food value
/// above 0) are eaten in item id order, each from the storages in entity order; an item worth more than the units still
/// missing is eaten whole. When the food ran short, <see cref="GameWorld.DaysWithoutFood"/> grows (work slows down,
/// <see cref="Jobs.JobBoard.WorkSpeedPermille"/>); from <see cref="EconomyBalanceDef.DaysWithoutFoodUntilFirstLeaves"/> days
/// on the resident with the lowest id leaves, and another one every <see cref="EconomyBalanceDef.LeaveIntervalDays"/>
/// days while the shortage lasts. A complete meal ends the shortage; when the rest lasts at most
/// <see cref="EconomyBalanceDef.WarnDaysBeforeEmpty"/> days the player is warned. Then the tax
/// (<see cref="FoodSupply.TaxPerDay"/>) goes into the settlement's treasury (wave 1b, <see cref="Treasury"/>).</para>
/// </remarks>
internal static class EconomyRules
{
    /// <summary>Log category of economy events.</summary>
    public const string LogCategory = "economy";

    /// <summary>
    /// Economy system body: every tick the outposts' carts (step 2 wave 2.4б, <see cref="OutpostCarts"/>); at the start of a day
    /// the meal, a shortage's consequences and the tax.
    /// </summary>
    public static void Update(Simulation sim)
    {
        if (sim.World is not { } world || sim.Tick == 0)
        {
            return;
        }

        OutpostCarts.Update(sim, world);
        CityRequests.Update(sim, world); // step 3a, wave 3а.3 (A1-10): its own hours
        StewardRules.Update(sim, world); // step 3a, wave 3а.6 (UX-09): every hour; «ровно» does nothing
        if (sim.Now.TickOfDay != 0)
        {
            return;
        }

        Eat(sim, world);
        Seasons.OnDayStart(sim, world);
        CollectTax(sim, world);
        PayWages(sim, world);
        EdictRules.PayDay(sim, world); // step 2 wave 2.4b (CUT-08): the decrees that are on take their gold a day
        Masters.RunDay(sim, world); // step 2 wave 2.4б (CUT-13): the blacksmith and the healer learn in their building
    }

    /// <summary>Executes <see cref="DepositHeroItemsCommand"/>.</summary>
    public static void OrderDeposit(Simulation sim, EntityId storage)
    {
        GameWorld? world = sim.World;
        EntityId hero = world?.HeroEntity ?? EntityId.None;
        if (world is null || hero == EntityId.None || !world.Inventories.Has(hero) || !sim.Positions.TryGet(hero, out Position position))
        {
            Log(sim, LogLevel.Warning, $"{DepositHeroItemsCommand.KindName} ignored: there is no hero");
            return;
        }

        if (!world.Buildings.TryGet(storage, out Building building) || !Construction.IsAvailableStorage(world, storage, building)
            || !Construction.IsStorage(Construction.DefOf(sim.Content, building)))
        {
            Log(sim, LogLevel.Warning, $"{DepositHeroItemsCommand.KindName} ignored: {storage} is not an available storage");
            return;
        }

        (int nx, int ny) = Storages.NearestTile(sim.Content, building, position.TileX, position.TileY);
        if (AgentMovement.Distance(position.TileX, position.TileY, nx, ny) > sim.Content.Hero.InteractionRange)
        {
            Log(sim, LogLevel.Warning, $"{DepositHeroItemsCommand.KindName} ignored: the hero is too far from {storage}");
            return;
        }

        int moved = 0;
        int kept = 0;
        ref Inventory backpack = ref world.Inventories.Get(hero);
        foreach (ItemSlot slot in backpack.Backpack.ToArray())
        {
            if (slot.IsEmpty)
            {
                continue;
            }

            int added = Storages.Deposit(sim, storage, slot.Item, slot.Count);
            backpack = backpack.Remove(slot.Item, added, out _);
            moved += added;
            kept += slot.Count - added;
        }

        world.AddEconomyEvent(sim.Tick, EconomyEventKind.HeroDeposit, string.Empty, moved, kept, 0);
        Log(sim, LogLevel.Info, $"The hero stored {moved} items in {storage}; {kept} stay in the backpack");
    }

    /// <summary>Loads the food state after the buildings and residents, validating it.</summary>
    /// <exception cref="ArgumentException">The state is inconsistent.</exception>
    public static void Restore(Simulation sim, WorldState state)
    {
        GameWorld world = sim.World!;
        bool leaveOk = state.LastLeaveDay == GameWorld.NoLeaveDay || (state.DaysWithoutFood > 0 && state.LastLeaveDay >= 0 && state.LastLeaveDay <= sim.Now.Day);
        if (state.DaysWithoutFood < 0 || !leaveOk)
        {
            throw new ArgumentException($"Food state {state.DaysWithoutFood} days without food, last leave day {state.LastLeaveDay} is invalid.", nameof(state));
        }

        world.DaysWithoutFood = state.DaysWithoutFood;
        world.LastLeaveDay = state.LastLeaveDay;
    }

    // The daily meal (see the class remarks).
    private static void Eat(Simulation sim, GameWorld world)
    {
        EconomyBalanceDef economy = sim.Content.Economy;
        long need = FoodSupply.DailyNeed(sim);
        if (need == 0)
        {
            world.DaysWithoutFood = 0;
            world.LastLeaveDay = GameWorld.NoLeaveDay;
            return;
        }

        long missing = need;
        IReadOnlyList<IContentDef> defs = sim.Content.All;
        for (int d = 0; d < defs.Count && missing > 0; d++)
        {
            if (defs[d] is not ItemDef { FoodValue: > 0 } food)
            {
                continue;
            }

            var item = new DefId(d + 1);
            ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
            Span<Building> buildings = world.Buildings.Values;
            for (int i = 0; i < owners.Length && missing > 0; i++)
            {
                if (!Construction.IsAvailableStorage(world, owners[i], buildings[i]))
                {
                    continue;
                }

                ref Inventory stock = ref world.Inventories.Get(owners[i]);
                long wanted = (missing + food.FoodValue - 1) / food.FoodValue;
                stock = stock.Remove(item, (int)Math.Min(wanted, stock.Count(item)), out int eaten);
                world.Ledger.Add(LedgerFlow.Eaten, item, eaten);
                missing -= (long)eaten * food.FoodValue;
            }
        }

        int eatenUnits = (int)Math.Min(int.MaxValue, need - Math.Max(0, missing));
        long day = sim.Now.Day;
        if (missing > 0)
        {
            world.DaysWithoutFood++;
            world.AddEconomyEvent(sim.Tick, EconomyEventKind.FoodShortage, string.Empty, eatenUnits, (int)missing, world.DaysWithoutFood);
            Log(sim, LogLevel.Warning, $"Day {day}: only {eatenUnits} of {need} food units eaten; {world.DaysWithoutFood} days without food");
            bool due = world.LastLeaveDay == GameWorld.NoLeaveDay || day - world.LastLeaveDay >= economy.LeaveIntervalDays;
            if (world.DaysWithoutFood >= economy.DaysWithoutFoodUntilFirstLeaves && due && FirstStaying(world) is { } leaving)
            {
                ResidentRules.Leave(sim, leaving);
                world.LastLeaveDay = day;
            }

            return;
        }

        world.DaysWithoutFood = 0;
        world.LastLeaveDay = GameWorld.NoLeaveDay;
        long daysLeft = FoodSupply.Stored(sim) / need;
        if (daysLeft <= economy.WarnDaysBeforeEmpty)
        {
            world.AddEconomyEvent(sim.Tick, EconomyEventKind.FoodLow, string.Empty, eatenUnits, 0, (int)daysLeft);
        }

        Log(sim, daysLeft <= economy.WarnDaysBeforeEmpty ? LogLevel.Warning : LogLevel.Info,
            $"Day {day}: {eatenUnits} food units eaten; the rest lasts {daysLeft} days");
    }

    // The daily tax into the treasury (see the class remarks).
    private static void CollectTax(Simulation sim, GameWorld world)
    {
        int gold = FoodSupply.TaxPerDay(sim);
        if (gold == 0)
        {
            return;
        }

        // Wave 1b (ECO-012): the tax goes into the treasury, so a full storage never loses it.
        int added = Treasury.Add(sim, gold, LedgerFlow.Taxed);
        world.AddEconomyEvent(sim.Tick, EconomyEventKind.Tax, FoodSupply.TaxItem, added, gold - added, 0);
        Log(sim, added == gold ? LogLevel.Info : LogLevel.Warning, $"Tax: {added} {FoodSupply.TaxItem} to the treasury{(added == gold ? string.Empty : $", {gold - added} lost")}");
    }

    // Wave 3 (К8): the soldiers' wages out of the treasury after the tax. What the treasury cannot pay puts the army in debt
    // (ArmyMorale: its squads start a fight with lower morale); nobody leaves the service (P-78, P-79).
    private static void PayWages(Simulation sim, GameWorld world)
    {
        int wages = FoodSupply.WagesPerDay(sim);
        if (wages <= 0)
        {
            return;
        }

        int soldiers = FoodSupply.Soldiers(sim);
        int paid = Math.Min(wages, world.Treasury);
        Treasury.Pay(sim, paid);
        world.AddEconomyEvent(sim.Tick, EconomyEventKind.Wages, FoodSupply.TaxItem, paid, wages - paid, soldiers);
        if (paid == wages)
        {
            Log(sim, LogLevel.Info, $"Wages: {paid} gold to {soldiers} soldiers");
            return;
        }

        world.AddEconomyEvent(sim.Tick, EconomyEventKind.ArmyDebt, FoodSupply.TaxItem, soldiers, wages - paid, 0);
        Log(sim, LogLevel.Warning, $"Wages: only {paid} of {wages} gold paid; the army is in debt");
    }

    // The resident with the lowest id that is not leaving yet.
    private static EntityId? FirstStaying(GameWorld world)
    {
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            // M5 slice C5: a companion travelling with the hero is off the map and does not leave from there.
            if (residents[i].State is not (ResidentState.Leaving or ResidentState.Travelling))
            {
                return owners[i];
            }
        }

        return null;
    }

    private static void Log(Simulation sim, LogLevel level, string message) =>
        sim.Log.Write(sim.Tick, level, LogCategory, "{message}", LogField.Of("message", message));
}
