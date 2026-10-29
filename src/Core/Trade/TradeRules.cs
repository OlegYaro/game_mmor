using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Logging;
using Core.Residents;
using Core.Sim;

namespace Core.Trade;

/// <summary>
/// Deals with the partner (<see cref="TradePartners.Current"/>): the standing caravan (M5 slice C2) or the market of a town on
/// the map at which the hero stands (slice C3; FR-ECO-07, FR-NPC-14): buying its goods, selling the player's, hiring its
/// specialists, all for gold (the tax item, <see cref="FoodSupply.TaxItem"/>; MVP b3: no barter). The player pays like a
/// building cost (<see cref="Construction.CountAvailable"/>): the hero's backpack first, then the available storages in entity
/// order; what the player gets goes into the main storages (no outpost) in entity order. A deal is all or nothing: a check
/// that fails refuses it with a <see cref="TradeEventKind.Refused"/> event and changes nothing. A deal worth at least
/// <see cref="TradeBalanceDef.MinBonusGold"/> adds a <see cref="TradeBalanceDef.TradeReason"/> modifier (+1 in the data) to the
/// relation with the partner's faction, at most <see cref="TradeBalanceDef.BonusesPerDay"/> per game day (FR-FAC-04). No
/// random numbers (a hired specialist's name and skills roll from the events stream like a newcomer's).
/// </summary>
public static class TradeRules
{
    /// <summary>Most items one deal moves (a sanity limit of the command, not a balance number).</summary>
    public const int MaxDealCount = 10000;

    /// <summary>Gold the player can spend now: the hero's backpack and the available storages.</summary>
    public static int GoldOf(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.TryGetId(FoodSupply.TaxItem, out DefId gold) ? Construction.CountAvailable(sim, gold) : 0;
    }

    /// <summary>
    /// Whether the player can buy <paramref name="count"/> <paramref name="item"/> from the partner now, and the price in
    /// <paramref name="total"/> (0 when refused before it is known).
    /// </summary>
    public static TradeRefusal CheckBuy(Simulation sim, string item, int count, out int total)
    {
        ArgumentNullException.ThrowIfNull(sim);
        total = 0;
        if (TradePartners.Current(sim) is not { } partner)
        {
            return TradeRefusal.NoCaravan;
        }

        if (partner.Closed != TradeRefusal.None)
        {
            return partner.Closed;
        }

        if (count < 1 || count > MaxDealCount)
        {
            return TradeRefusal.BadCount;
        }

        if (sim.Content.Trade.GoodOf(item ?? string.Empty) is not { } good || !sim.Content.TryGetId(good.Item, out DefId id))
        {
            return TradeRefusal.NotTraded;
        }

        total = good.Buy * count;
        if (partner.StockOf(id) < count)
        {
            return TradeRefusal.NoStock;
        }

        if (GoldOf(sim) < total)
        {
            return TradeRefusal.NoGold;
        }

        return RoomInMainStorages(sim, id) < count ? TradeRefusal.NoRoom : TradeRefusal.None;
    }

    /// <summary>Whether the player can sell <paramref name="count"/> <paramref name="item"/> to the partner now, and what it brings.</summary>
    public static TradeRefusal CheckSell(Simulation sim, string item, int count, out int total)
    {
        ArgumentNullException.ThrowIfNull(sim);
        total = 0;
        if (TradePartners.Current(sim) is not { } partner)
        {
            return TradeRefusal.NoCaravan;
        }

        if (partner.Closed != TradeRefusal.None)
        {
            return partner.Closed;
        }

        if (count < 1 || count > MaxDealCount)
        {
            return TradeRefusal.BadCount;
        }

        if (sim.Content.Trade.GoodOf(item ?? string.Empty) is not { Sell: > 0 } good || !sim.Content.TryGetId(good.Item, out DefId id))
        {
            return TradeRefusal.NotTraded;
        }

        total = good.Sell * count;
        if (Construction.CountAvailable(sim, id) < count)
        {
            return TradeRefusal.NoItems;
        }

        if (partner.Purse < total)
        {
            return TradeRefusal.CaravanNoGold;
        }

        return !sim.Content.TryGetId(FoodSupply.TaxItem, out DefId gold) || RoomInMainStorages(sim, gold) < total ? TradeRefusal.NoRoom : TradeRefusal.None;
    }

    /// <summary>Whether the player can hire a specialist of <paramref name="profession"/> from the partner now, and its price.</summary>
    public static TradeRefusal CheckHire(Simulation sim, string profession, out int price)
    {
        ArgumentNullException.ThrowIfNull(sim);
        price = 0;
        if (TradePartners.Current(sim) is not { } partner)
        {
            return TradeRefusal.NoCaravan;
        }

        if (partner.Closed != TradeRefusal.None)
        {
            return partner.Closed;
        }

        if (!sim.Content.TryGetId(profession ?? string.Empty, out DefId id) || !partner.Specialists.Contains(id)
            || sim.Content.Trade.SpecialistOf(profession!) is not { } specialist)
        {
            return TradeRefusal.NoSpecialist;
        }

        price = partner.HirePrice(sim.Content.Trade, specialist);
        if (GoldOf(sim) < price)
        {
            return TradeRefusal.NoGold;
        }

        return Construction.SettlementPopulation(sim) >= sim.Content.Economy.MaxResidents ? TradeRefusal.PopulationCap : TradeRefusal.None;
    }

    /// <summary>Executes <see cref="TradeBuyCommand"/>.</summary>
    internal static void Buy(Simulation sim, string item, int count)
    {
        TradeRefusal refusal = CheckBuy(sim, item, count, out int total);
        if (refusal != TradeRefusal.None)
        {
            Refuse(sim, TradeBuyCommand.KindName, refusal, item, count, total);
            return;
        }

        GameWorld world = sim.World!;
        TradePartner partner = TradePartners.Current(sim)!;
        sim.Content.TryGetId(item, out DefId id);
        Pay(sim, total);
        int put = PutIntoMainStorages(sim, id, count);
        world.Ledger.Add(LedgerFlow.Given, id, put);
        TradePartners.Apply(sim, world, partner, (int)Math.Min(int.MaxValue, (long)partner.Purse + total),
            partner.Goods.Select(g => g.Item == id ? g with { Count = g.Count - count } : g).ToArray(), partner.Specialists);
        Done(sim, world, partner, TradeEventKind.Bought, item, count, total);
    }

    /// <summary>Executes <see cref="TradeSellCommand"/>.</summary>
    internal static void Sell(Simulation sim, string item, int count)
    {
        TradeRefusal refusal = CheckSell(sim, item, count, out int total);
        if (refusal != TradeRefusal.None)
        {
            Refuse(sim, TradeSellCommand.KindName, refusal, item, count, total);
            return;
        }

        GameWorld world = sim.World!;
        TradePartner partner = TradePartners.Current(sim)!;
        sim.Content.TryGetId(item, out DefId id);
        sim.Content.TryGetId(FoodSupply.TaxItem, out DefId gold);
        Take(sim, id, count);
        world.Ledger.Add(LedgerFlow.Spent, id, count);
        int put = PutIntoMainStorages(sim, gold, total);
        world.Ledger.Add(LedgerFlow.Given, gold, put);
        TradePartners.Apply(sim, world, partner, partner.Purse - total, partner.Goods, partner.Specialists);
        Done(sim, world, partner, TradeEventKind.Sold, item, count, total);
    }

    /// <summary>Executes <see cref="HireSpecialistCommand"/>.</summary>
    internal static void Hire(Simulation sim, string profession)
    {
        TradeRefusal refusal = CheckHire(sim, profession, out int price);
        if (refusal != TradeRefusal.None)
        {
            Refuse(sim, HireSpecialistCommand.KindName, refusal, profession, 1, price);
            return;
        }

        GameWorld world = sim.World!;
        TradePartner partner = TradePartners.Current(sim)!;
        sim.Content.TryGetId(profession, out DefId id);
        Pay(sim, price);
        var specialists = partner.Specialists.ToList();
        specialists.RemoveAt(specialists.IndexOf(id));
        TradePartners.Apply(sim, world, partner, (int)Math.Min(int.MaxValue, (long)partner.Purse + price), partner.Goods, specialists.ToArray());
        ResidentRules.SpawnHired(sim, id, partner.Tile);
        // M5 slice C4: the source settlement (the town, or where the caravan came from) has one specialist fewer.
        if (partner.Settlement > 0)
        {
            SettlementSpecialists.Take(sim, world, partner.Settlement, id, poached: false);
        }

        Done(sim, world, partner, TradeEventKind.Hired, profession, 1, price);
    }

    // How many of `item` the main storages (no outpost) can still take.
    private static int RoomInMainStorages(Simulation sim, DefId item)
    {
        GameWorld world = sim.World!;
        long room = 0;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (IsMainStorage(sim, owners[i], buildings[i]))
            {
                room += Storages.RoomFor(sim, owners[i], item);
            }
        }

        return (int)Math.Min(int.MaxValue, room);
    }

    // Puts `count` of `item` into the main storages in entity order; returns how many went in (all of them after a check).
    private static int PutIntoMainStorages(Simulation sim, DefId item, int count)
    {
        GameWorld world = sim.World!;
        int left = count;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length && left > 0; i++)
        {
            if (IsMainStorage(sim, owners[i], buildings[i]))
            {
                left -= Storages.Deposit(sim, owners[i], item, left);
            }
        }

        if (left > 0)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, CaravanRules.LogCategory, "{lost} {item} found no room after the check and are lost",
                LogField.Of("lost", left), LogField.Of("item", sim.Content.Get(item).Id));
        }

        return count - left;
    }

    private static bool IsMainStorage(Simulation sim, EntityId owner, Building building) =>
        Construction.IsAvailableStorage(sim.World!, owner, building) && Construction.IsStorage(Construction.DefOf(sim.Content, building))
        && !Outposts.IsOutpost(Construction.DefOf(sim.Content, building));

    // Pays `gold` (checked): the backpack first, then the storages in entity order, like a building cost.
    internal static void Pay(Simulation sim, int gold)
    {
        sim.Content.TryGetId(FoodSupply.TaxItem, out DefId item);
        Take(sim, item, gold);
        sim.World!.Ledger.Add(LedgerFlow.Spent, item, gold);
    }

    // Takes `count` of `item` (checked): the backpack first, then the available storages in entity order.
    private static void Take(Simulation sim, DefId item, int count)
    {
        GameWorld world = sim.World!;
        int left = count;
        EntityId hero = world.HeroEntity;
        if (hero != EntityId.None && world.Inventories.Has(hero))
        {
            ref Inventory backpack = ref world.Inventories.Get(hero);
            backpack = backpack.Remove(item, left, out int removed);
            left -= removed;
        }

        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        for (int i = 0; i < owners.Length && left > 0; i++)
        {
            left -= Storages.Withdraw(sim, owners[i], item, left);
        }

        if (left > 0)
        {
            throw new InvalidOperationException($"Took a checked amount that is not there: {left} {sim.Content.Get(item).Id} missing.");
        }
    }

    // The event, the log and, for a deal worth enough, the trade modifier (at most BonusesPerDay a game day).
    private static void Done(Simulation sim, GameWorld world, TradePartner partner, TradeEventKind kind, string item, int count, int gold)
    {
        world.AddTradeEvent(sim.Tick, kind, partner.Faction, partner.Settlement, item, count, gold, string.Empty, partner.Tile);
        sim.Log.Write(sim.Tick, LogLevel.Info, CaravanRules.LogCategory, "{kind}: {count} {item} for {gold} gold at {partner} {id}",
            LogField.Of("kind", kind.ToString()), LogField.Of("count", count), LogField.Of("item", item), LogField.Of("gold", gold),
            LogField.Of("partner", partner.Kind == TradePartnerKind.Town ? "town" : "caravan"),
            LogField.Of("id", partner.Kind == TradePartnerKind.Town ? partner.Settlement : partner.CaravanId));
        TradeBalanceDef trade = sim.Content.Trade;
        FactionTable table = world.Factions;
        long day = sim.Now.Day;
        if (table.TradeBonusDay != day)
        {
            table.TradeBonusDay = day;
            table.TradeBonusCount = 0;
        }

        if (gold >= trade.MinBonusGold && table.TradeBonusCount < trade.BonusesPerDay && sim.Content.TryGetId(trade.TradeReason, out DefId reason))
        {
            table.TradeBonusCount++;
            RelationRules.Add(sim, FactionIds.Player, partner.Faction, reason, partner.Settlement);
        }
    }

    internal static void Refuse(Simulation sim, string command, TradeRefusal refusal, string item, int count, int gold)
    {
        string name = TradeRefusals.NameOf(refusal);
        if (sim.World is { } world)
        {
            TradePartner? partner = TradePartners.Current(sim);
            world.AddTradeEvent(sim.Tick, TradeEventKind.Refused, partner?.Faction ?? 0, partner?.Settlement ?? 0, item ?? string.Empty, count, gold, name,
                partner?.Tile ?? -1);
        }

        sim.Log.Write(sim.Tick, LogLevel.Warning, CaravanRules.LogCategory, "{command} {item} x{count} refused: {why}",
            LogField.Of("command", command), LogField.Of("item", item ?? string.Empty), LogField.Of("count", count), LogField.Of("why", name));
    }
}
