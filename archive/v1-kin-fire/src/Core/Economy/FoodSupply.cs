using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Residents;
using Core.Jobs;
using Core.Sim;

namespace Core.Economy;

/// <summary>
/// Read-only food and tax numbers for the game and the console (FR-ECO-10, FR-ECO-06, MVP "Food" and "Gold"). Food is
/// eaten from the available storages only, once a day; the hero's backpack is the hero's own.
/// </summary>
public static class FoodSupply
{
    /// <summary>Id of the item the tax is paid in.</summary>
    public const string TaxItem = "gold";

    /// <summary>
    /// Residents who eat and pay tax: everyone but those leaving and (step 3b, wave 3б.11, A2-19) those a raid carried off
    /// (<see cref="Raids.AbductionRules.Count"/>: they eat at the clan's fire, if at all).
    /// </summary>
    public static int Eaters(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        int count = 0;
        foreach (Resident resident in world.Residents.Values)
        {
            count += resident.State == ResidentState.Leaving ? 0 : 1;
        }

        return count - Raids.AbductionRules.Count(world);
    }

    /// <summary>
    /// Food units the settlement eats per day: <see cref="EconomyBalanceDef.FoodPerResidentPerDay"/> × <see cref="Eaters"/>; the residents
    /// of a campaign that has set out eat from its supplies instead (wave 5b-2, <see cref="Raids.CampaignRules.AwayEaters"/>); every captive
    /// the player holds eats a resident's ration too (wave 6, <see cref="Raids.CaptiveRules"/>).
    /// </summary>
    public static long DailyNeed(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        int away = Raids.CampaignRules.AwayEaters(sim, out int awaySoldiers);
        return NeedOf(sim, Eaters(world) - away + Raids.CaptiveRules.HeldCount(sim), Soldiers(sim) - awaySoldiers);
    }

    /// <summary>
    /// Food units <paramref name="eaters"/> residents eat a day, <paramref name="soldiers"/> of them soldiers who eat
    /// <see cref="ArmyUpkeepDef.ExtraFoodPerDay"/> more (wave 3, К35).
    /// </summary>
    public static long NeedOf(Simulation sim, int eaters, int soldiers)
    {
        ArgumentNullException.ThrowIfNull(sim);
        EconomyBalanceDef economy = sim.Content.Economy;
        return ((long)economy.FoodPerResidentPerDay * eaters) + ((long)(economy.Army?.ExtraFoodPerDay ?? 0) * soldiers);
    }

    /// <summary>Soldiers (guards, archers: <see cref="Jobs.WorkPriorities.IsSoldier"/>) among the <see cref="Eaters"/> (wave 3).</summary>
    public static int Soldiers(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        int count = 0;
        foreach (Resident resident in world.Residents.Values)
        {
            count += resident.State != ResidentState.Leaving && Jobs.WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession)) ? 1 : 0;
        }

        return count;
    }

    /// <summary>
    /// Step 4, wave 4.5 (A3-22): the servicemen of the levy among the <see cref="Eaters"/> (not leaving): they eat and draw a soldier's pay, but
    /// are no residents and pay no tax.
    /// </summary>
    public static int Servicemen(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        int count = 0;
        foreach (EntityId serviceman in world.Levy.Servicemen)
        {
            count += world.Residents.TryGet(serviceman, out Resident r) && r.State != ResidentState.Leaving ? 1 : 0;
        }

        return count;
    }

    /// <summary>Gold one soldier is paid a day now: <see cref="ArmyUpkeepDef.WageBase"/> + <see cref="ArmyUpkeepDef.WagePerCenterLevel"/> × <see cref="CenterLevel"/> (wave 3, К8).</summary>
    public static int WagePerSoldier(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.Economy.Army is { } army ? army.WageBase + (army.WagePerCenterLevel * CenterLevel(sim)) : 0;
    }

    /// <summary>Gold the soldiers are paid a day now (wave 3).</summary>
    public static int WagesPerDay(Simulation sim) => WagePerSoldier(sim) * Soldiers(sim);

    /// <summary>Food units the soldiers eat a day beyond a resident's share (wave 3; the top bar shows it).</summary>
    public static long ArmyFoodPerDay(Simulation sim) => (long)(sim.Content.Economy.Army?.ExtraFoodPerDay ?? 0) * Soldiers(sim);

    /// <summary>
    /// Food units a day the staffed food fields and bakeries give now at base speed (wave 3, AL9): the farmers (at most the
    /// food fields' slots) times a food field's yield a day, plus each bakery's crew times its food a day; 0 for the fields in a
    /// season without harvest. An estimate of the harvest, not a promise: walking and skills change it.
    /// </summary>
    public static long HarvestPerDay(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        int farmers = 0;
        foreach (Resident resident in world.Residents.Values)
        {
            farmers += resident.State != ResidentState.Leaving && Jobs.WorkPriorities.IsFarmer(sim.Content.Get<ProfessionDef>(resident.Profession)) ? 1 : 0;
        }

        long ticksPerDay = sim.Calendar.TicksPerDay;
        bool grow = Seasons.FieldsGrow(sim);
        long fieldFood = 0;
        int slots = 0;
        long craftFood = 0;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building b = buildings[i];
            if (b.Settlement != Building.PlayerSettlement || b.State == BuildingState.Constructing)
            {
                continue;
            }

            BuildingLevelDef level = Construction.LevelOf(sim.Content, b);
            if (level.Work is not { } work)
            {
                continue;
            }

            if (grow && string.Equals(work.Job, JobTypes.Farm, StringComparison.Ordinal) && work.Item is { } crop
                && sim.Content.TryGet(crop, out ItemDef cropDef) && cropDef.FoodValue > 0 && work.CycleTicks is { } cycle && work.Yield is { } yield)
            {
                // Per worker a day: yield × value per cycle; the best field's rate stands for all (fields of one kind are alike).
                fieldFood = Math.Max(fieldFood, (long)yield * cropDef.FoodValue * ticksPerDay / Math.Max(1, cycle));
                slots += work.Slots;
            }
            else if (work.IsCraft && world.Workshops.TryGet(owners[i], out Workshop shop) && sim.Content.Get(shop.Recipe) is RecipeDef recipe
                && sim.Content.TryGet(recipe.Output.Item, out ItemDef product) && product.FoodValue > 0)
            {
                int crew = Jobs.WorkCrews.Of(world, owners[i]).Count;
                int percent = work.CraftSpeedPercent ?? 100;
                craftFood += (long)crew * recipe.Output.Count * product.FoodValue * ticksPerDay * percent / (100L * recipe.CycleTicks);
            }
        }

        return (Math.Min(farmers, slots) * fieldFood) + craftFood;
    }

    /// <summary>Food units in the available storages: Σ <see cref="ItemDef.FoodValue"/> × count.</summary>
    public static long Stored(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        long food = 0;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (Construction.IsAvailableStorage(world, owners[i], buildings[i]))
            {
                foreach (ItemSlot slot in world.Inventories.Get(owners[i]).Backpack)
                {
                    food += slot.IsEmpty ? 0 : (long)sim.Content.Get<ItemDef>(slot.Item).FoodValue * slot.Count;
                }
            }
        }

        return food;
    }

    /// <summary>Whole days the stored food lasts at today's need; -1 when nobody eats.</summary>
    public static long DaysLeft(Simulation sim)
    {
        long need = DailyNeed(sim);
        return need == 0 ? -1 : Stored(sim) / need;
    }

    /// <summary>
    /// True while the settlement goes hungry (step 2 wave 2.3в, the automatic food priority that replaced the preset «Сначала
    /// еда»): the last meal could not feed everybody (<see cref="GameWorld.DaysWithoutFood"/> above 0, the shortage of FR-ECO-10).
    /// </summary>
    public static bool IsHungry(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { DaysWithoutFood: > 0 };
    }

    /// <summary>
    /// Level of the settlement center for the tax: its level while active or moving, the previous level while upgrading,
    /// 0 while under construction or without a center.
    /// </summary>
    public static int CenterLevel(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        EntityId center = Construction.FindCenter(sim);
        if (center == EntityId.None)
        {
            return 0;
        }

        Building building = sim.World!.Buildings.Get(center);
        return building.State switch
        {
            BuildingState.Constructing => 0,
            BuildingState.Upgrading => building.Level - 1,
            _ => building.Level,
        };
    }

    /// <summary>The daily tax in <see cref="TaxItem"/>: <see cref="EconomyBalanceDef.TaxPerResidentPerDay"/> × <see cref="Eaters"/> × <see cref="CenterLevel"/>.</summary>
    public static int TaxPerDay(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        // Wave 3 (К8): a soldier on service pays no tax. Step 4, wave 4.5 (A3-22): nor does a serviceman of the levy, who is no resident.
        int payers = Eaters(world) - (sim.Content.Economy.Army is { PaysTax: false } ? Soldiers(sim)
            : world.Levy.Servicemen.Count == 0 ? 0 : Servicemen(world));
        // Wave 5a: the steward's levy adds thousandths of a coin a payer whatever the center (rounded down over all payers); wave 5b: a
        // decree may take some off (martial law), never below nothing.
        int paying = Math.Max(0, payers);
        long levy = (long)paying * Heroes.ChiefRules.Effect(sim, TalentEffects.TaxPerResident) / 1000;
        return (int)Math.Clamp(((long)sim.Content.Economy.TaxPerResidentPerDay * paying * CenterLevel(sim)) + levy, 0, int.MaxValue);
    }
}
