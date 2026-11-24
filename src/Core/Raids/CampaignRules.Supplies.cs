using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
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
        return (long)eaters * sim.Content.Campaign.FoodPerFighterPerDay * SupplyDays(sim);
    }

    /// <summary>
    /// The days of supplies a campaign takes now: <see cref="CampaignBalanceDef.SupplyDays"/> and the days of the charter in force (wave 4b,
    /// Г2: «Вольные дружины» 3 → 5).
    /// </summary>
    public static int SupplyDays(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return Math.Max(0, sim.Content.Campaign.SupplyDays + Buildings.CharterRules.Effect(sim, CharterEffects.MarchSupplyDays));
    }

    /// <summary>
    /// The ticks of a trip of the campaign off the map that would take <paramref name="ticks"/>: shorter by the thousandths of speed of the
    /// charter in force (wave 4b, Г2: «Вольные дружины» +20 %), at least one.
    /// </summary>
    public static long MarchTicks(Simulation sim, long ticks)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int speed = Math.Max(0, Buildings.CharterRules.Effect(sim, CharterEffects.MarchSpeedPermille));
        return speed == 0 ? ticks : Math.Max(1, ticks * 1000 / (1000 + speed));
    }

    /// <summary>
    /// The days of food a campaign of <paramref name="eaters"/> residents would carry if it set out now: the food the storages hold for
    /// it, at most <see cref="SupplyDays"/>; the supply days for nobody to feed.
    /// </summary>
    public static int FoodDays(Simulation sim, int eaters)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int days = SupplyDays(sim);
        long perDay = (long)eaters * sim.Content.Campaign.FoodPerFighterPerDay;
        return perDay <= 0 ? days : (int)Math.Min(days, FoodSupply.Stored(sim) / perDay);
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

    // The food for `eaters` residents leaves the storages for the campaign's supplies through the battle port (iteration 2, Б21), item
    // by item in item order as the daily meal takes it; returns the supplies (in item order) and the food units taken.
    private static (IReadOnlyList<CaravanGoods> Supplies, int Food) TakeFood(Simulation sim, int eaters)
    {
        long missing = FoodNeed(sim, eaters);
        var supplies = new List<CaravanGoods>();
        long taken = 0;
        Battle.IBattleCity city = Battle.BattleRules.City(sim);
        IReadOnlyList<IContentDef> defs = sim.Content.All;
        for (int d = 0; d < defs.Count && missing > 0; d++)
        {
            if (defs[d] is not ItemDef { FoodValue: > 0 } food)
            {
                continue;
            }

            var item = new DefId(d + 1);
            long wanted = (missing + food.FoodValue - 1) / food.FoodValue;
            int count = city.TakeSupplies(item, (int)Math.Min(int.MaxValue, wanted));
            missing -= (long)count * food.FoodValue;
            taken += (long)count * food.FoodValue;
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

    // Home: what the campaign still carries goes back to the storages through the battle port (iteration 2, Б21; what finds no room is
    // lost); returns the food units it carried.
    private static int ReturnFood(Simulation sim, PartyRecord party)
    {
        long food = FoodLeft(sim.Content, party);
        Battle.IBattleCity city = Battle.BattleRules.City(sim);
        foreach (CaravanGoods supply in party.SupplyList)
        {
            city.ReturnSupplies(supply.Item, supply.Count);
        }

        return (int)Math.Min(int.MaxValue, food);
    }
}
