using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Logging;
using Core.Sim;
using Core.Trade;

namespace Core.Raids;

/// <summary>The campaign's food (07_critic_siege С28: a field of the record, no wagon; see <see cref="CampaignRules"/>).</summary>
public static partial class CampaignRules
{
    /// <summary>
    /// Food units a campaign of <paramref name="eaters"/> residents takes when it sets out
    /// (<see cref="CampaignBalanceDef.FoodPerFighterPerDay"/> × <see cref="CampaignBalanceDef.SupplyDays"/> each).
    /// </summary>
    public static long FoodNeed(Simulation sim, int eaters)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CampaignBalanceDef rules = sim.Content.Campaign;
        return (long)eaters * rules.FoodPerFighterPerDay * rules.SupplyDays;
    }

    /// <summary>
    /// The days of food a campaign of <paramref name="eaters"/> residents would carry if it set out now: the food the storages hold for
    /// it, at most <see cref="CampaignBalanceDef.SupplyDays"/>; the supply days for nobody to feed.
    /// </summary>
    public static int FoodDays(Simulation sim, int eaters)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CampaignBalanceDef rules = sim.Content.Campaign;
        long perDay = (long)eaters * rules.FoodPerFighterPerDay;
        return perDay <= 0 ? rules.SupplyDays : (int)Math.Min(rules.SupplyDays, FoodSupply.Stored(sim) / perDay);
    }

    /// <summary>The food units the campaign <paramref name="party"/> still carries.</summary>
    public static long FoodLeft(ContentCatalog content, PartyRecord party)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(party);
        long food = 0;
        foreach (CaravanGoods supply in party.SupplyList)
        {
            food += (long)supply.Count * content.Get<ItemDef>(supply.Item).FoodValue;
        }

        return food;
    }

    // The food for `eaters` residents leaves the storages for the campaign's supplies, item by item in item order as the daily meal
    // takes it; returns the supplies (in item order) and the food units taken.
    private static (IReadOnlyList<CaravanGoods> Supplies, int Food) TakeFood(Simulation sim, GameWorld world, int eaters)
    {
        long missing = FoodNeed(sim, eaters);
        var supplies = new List<CaravanGoods>();
        long taken = 0;
        IReadOnlyList<IContentDef> defs = sim.Content.All;
        for (int d = 0; d < defs.Count && missing > 0; d++)
        {
            if (defs[d] is not ItemDef { FoodValue: > 0 } food)
            {
                continue;
            }

            var item = new DefId(d + 1);
            int count = 0;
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
                stock = stock.Remove(item, (int)Math.Min(wanted, stock.Count(item)), out int removed);
                count += removed;
                missing -= (long)removed * food.FoodValue;
                taken += (long)removed * food.FoodValue;
            }

            if (count > 0)
            {
                supplies.Add(new CaravanGoods(item, count));
            }
        }

        return (supplies, (int)Math.Min(int.MaxValue, taken));
    }

    // Once a day after setting out the campaign's residents eat from its supplies (item order); what is missing makes it hungry.
    private static void EatOnTheWay(Simulation sim, GameWorld world, int index)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        long day = sim.Calendar.TicksPerDay;
        if (party.DepartTick == FactionTable.Never || sim.Tick <= party.DepartTick || (sim.Tick - party.DepartTick) % day != 0)
        {
            return;
        }

        int eaters = 0;
        foreach (EntityId member in RaidTactics.MembersOf(world, party.Id))
        {
            eaters += world.Residents.Has(member) && sim.Entities.IsAlive(member) ? 1 : 0;
        }

        long missing = (long)eaters * sim.Content.Campaign.FoodPerFighterPerDay;
        var left = new List<CaravanGoods>();
        foreach (CaravanGoods supply in party.SupplyList)
        {
            int value = sim.Content.Get<ItemDef>(supply.Item).FoodValue;
            int eaten = missing > 0 ? (int)Math.Min(supply.Count, (missing + value - 1) / value) : 0;
            missing -= (long)eaten * value;
            if (eaten > 0)
            {
                world.Ledger.Add(LedgerFlow.Eaten, supply.Item, eaten);
            }

            if (supply.Count > eaten)
            {
                left.Add(supply with { Count = supply.Count - eaten });
            }
        }

        bool hungry = missing > 0 && party.HungryTick == FactionTable.Never;
        world.Factions.PartiesList[index] = party with { Supplies = left, HungryTick = hungry ? sim.Tick : party.HungryTick };
        if (hungry)
        {
            world.AddCampaignEvent(sim.Tick, CampaignEventKind.Hungry, party.Target, string.Empty, party.CampTile, 0);
            sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "The campaign ({id}) has eaten its last food", LogField.Of("id", party.Id));
        }
    }

    // Home: what the campaign still carries goes back to the storages (what finds no room is lost); returns the food units it carried.
    private static int ReturnFood(Simulation sim, GameWorld world, PartyRecord party)
    {
        long food = FoodLeft(sim.Content, party);
        foreach (CaravanGoods supply in party.SupplyList)
        {
            int stored = Storages.DeliverToStorages(sim, supply.Item, supply.Count);
            if (stored < supply.Count)
            {
                world.Ledger.Add(LedgerFlow.Lost, supply.Item, supply.Count - stored);
            }
        }

        return (int)Math.Min(int.MaxValue, food);
    }
}
