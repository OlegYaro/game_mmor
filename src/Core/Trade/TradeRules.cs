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
/// specialists, all for gold (the tax item, <see cref="FoodSupply.TaxItem"/>; MVP b3: no barter). Gold is paid from and sold
/// into the settlement's treasury (wave 1b, <see cref="Treasury"/>); goods the player sells come like a building cost
/// (<see cref="CountTradable"/>): the hero's backpack first, then the main storages in entity order (no outpost: ECO-010, its
/// stock is the mine's ore for the convoy); goods the player buys go into the main storages (no outpost) in entity order. Since
/// wave 3 the price follows the market's memory (<see cref="MarketMemory"/>). A deal is all or nothing: a check
/// that fails refuses it with a <see cref="TradeEventKind.Refused"/> event and changes nothing. A deal worth at least
/// <see cref="TradeBalanceDef.MinBonusGold"/> adds a <see cref="TradeBalanceDef.TradeReason"/> modifier (+1 in the data) to the
/// relation with the partner's faction, at most <see cref="TradeBalanceDef.BonusesPerDay"/> per game day (FR-FAC-04). No
/// random numbers (a hired specialist's name and skills roll from the events stream like a newcomer's).
/// </summary>
public static class TradeRules
{
    /// <summary>Most items one deal moves (a sanity limit of the command, not a balance number).</summary>
    public const int MaxDealCount = 10000;

    /// <summary>Gold the player can spend now: the settlement's treasury (wave 1b, <see cref="Treasury"/>).</summary>
    public static int GoldOf(Simulation sim) => Treasury.GoldOf(sim);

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

        // Wave 3: swords and bows wait for the town (era), the rest for a source of their level.
        if (good.MinLevel <= partner.Level && !MarketMemory.Offered(sim, good, partner.Level))
        {
            return TradeRefusal.NotYet;
        }

        int stock = MarketMemory.Offered(sim, good, partner.Level) ? partner.StockOf(id) : 0;
        total = BuyPrice(sim, partner, good, id, count);
        if (stock < count)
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

        total = SellPrice(sim, partner, good, id, count);
        if (CountTradable(sim, id) < count)
        {
            return TradeRefusal.NoItems;
        }

        if (partner.Purse < total)
        {
            return TradeRefusal.CaravanNoGold;
        }

        // Wave 1b (ECO-050): the gold goes into the treasury, so a full storage never refuses a sale.
        return TradeRefusal.None;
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

        if (Construction.SettlementPopulation(sim) >= Construction.PopulationLimit(sim))
        {
            return TradeRefusal.PopulationCap;
        }

        // Wave 2, BUG-1: a hired specialist needs a place in the houses, as a poached one does (PoachRules).
        return Housing.TotalFreePlaces(sim) - Housing.CountHomeless(sim.World!) <= 0 ? TradeRefusal.NoHousing : TradeRefusal.None;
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
        TradePartners.Apply(sim, world, partner, (int)Math.Min(int.MaxValue, (long)partner.Purse + total), Moved(sim, partner.Goods, id, -count), partner.Specialists);
        Done(sim, world, partner, TradeEventKind.Bought, item, count, total);
        Heroes.ChiefRules.OnDeal(sim, total); // wave 5a: a big deal is fame (at most BigDealsPerDay a day)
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
        Take(sim, id, count);
        world.Ledger.Add(LedgerFlow.Spent, id, count);
        Treasury.Add(sim, total, LedgerFlow.Given);
        // Wave 3 (К11): what the player sells stays at the market (its price falls) until the days wear the surplus off.
        TradePartners.Apply(sim, world, partner, partner.Purse - total, Moved(sim, partner.Goods, id, count), partner.Specialists);
        Done(sim, world, partner, TradeEventKind.Sold, item, count, total);
        Heroes.ChiefRules.OnDeal(sim, total);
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

    /// <summary>
    /// Gold <paramref name="count"/> of <paramref name="good"/> cost at <paramref name="partner"/> now (wave 3,
    /// <see cref="MarketMemory"/>: each unit at the price of the stock before it, rounded up once; wave 6: less the friend's discount at a
    /// friendly town's market, <see cref="FriendDiscountPermille"/>).
    /// </summary>
    public static int BuyPrice(Simulation sim, TradePartner partner, TradeGoodDef good, DefId item, int count)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(partner);
        ArgumentNullException.ThrowIfNull(good);
        int normal = MarketMemory.NormalStock(sim, good, partner.Level);
        long milli = MarketMemory.BuyMilli(sim.Content.Trade, partner.Settlement, good, normal, partner.StockOf(item), count);
        int gold = MarketMemory.BuyGold(FriendPerks.Discounted(milli, FriendDiscountPermille(sim, partner)));
        return (int)Math.Min(int.MaxValue, Heroes.ChiefRules.Scale(sim, TalentEffects.BuyPermille, gold, up: true)); // wave 5a: the trader's talent
    }

    /// <summary>
    /// The friend's discount on buying from <paramref name="partner"/> now, in thousandths (wave 6, <see cref="FriendPerks"/>): the market of a
    /// town of a friendly faction; 0 for a caravan and for a town that is no friend. It never touches what the player sells.
    /// </summary>
    public static int FriendDiscountPermille(Simulation sim, TradePartner partner)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(partner);
        return partner.Kind == TradePartnerKind.Town ? FriendPerks.MarketDiscountPermille(sim, partner.Faction) : 0;
    }

    /// <summary>Gold selling <paramref name="count"/> of <paramref name="good"/> to <paramref name="partner"/> brings now (rounded down once).</summary>
    public static int SellPrice(Simulation sim, TradePartner partner, TradeGoodDef good, DefId item, int count)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(partner);
        ArgumentNullException.ThrowIfNull(good);
        int normal = MarketMemory.NormalStock(sim, good, partner.Level);
        int gold = MarketMemory.SellGold(MarketMemory.SellMilli(sim.Content.Trade, partner.Settlement, good, normal, partner.StockOf(item), count));
        return (int)Math.Min(int.MaxValue, Heroes.ChiefRules.Scale(sim, TalentEffects.SellPermille, gold, up: false));
    }

    /// <summary>
    /// How many of <paramref name="item"/> the player can sell: the hero's backpack and the main storages (ECO-010: an
    /// outpost's storage holds its mine's ore for the convoy, not goods for sale).
    /// </summary>
    public static int CountTradable(Simulation sim, DefId item)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        long total = 0;
        if (world.HeroEntity != EntityId.None && world.Inventories.TryGet(world.HeroEntity, out Inventory backpack))
        {
            total += backpack.Count(item);
        }

        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (IsMainStorage(sim, owners[i], buildings[i]))
            {
                total += world.Inventories.Get(owners[i]).Count(item);
            }
        }

        return (int)Math.Min(int.MaxValue, total);
    }

    // The goods with `delta` more of `item` (an entry added in the trade data's order when missing; none below 0).
    private static CaravanGoods[] Moved(Simulation sim, IReadOnlyList<CaravanGoods> goods, DefId item, int delta)
    {
        var moved = new List<CaravanGoods>(goods.Count + 1);
        bool found = false;
        foreach (CaravanGoods g in goods)
        {
            if (g.Item == item)
            {
                moved.Add(g with { Count = Math.Max(0, g.Count + delta) });
                found = true;
            }
            else
            {
                moved.Add(g);
            }
        }

        if (!found && delta > 0)
        {
            moved.Add(new CaravanGoods(item, delta));
            moved.Sort((a, b) => OrderOf(sim, a.Item).CompareTo(OrderOf(sim, b.Item)));
        }

        return [.. moved];
    }

    // The index of `item` in the trade data's goods (unknown items last).
    private static int OrderOf(Simulation sim, DefId item)
    {
        IReadOnlyList<TradeGoodDef> goods = sim.Content.Trade.Goods;
        string id = sim.Content.Get(item).Id;
        for (int i = 0; i < goods.Count; i++)
        {
            if (string.Equals(goods[i].Item, id, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return int.MaxValue;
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

    // A storage of the settlement that is no outpost (ECO-010); also where a neighbour's goods order is taken from (wave 6, OrderRules).
    internal static bool IsMainStorage(Simulation sim, EntityId owner, Building building) =>
        Construction.IsAvailableStorage(sim.World!, owner, building) && Construction.IsStorage(Construction.DefOf(sim.Content, building))
        && !Outposts.IsOutpost(Construction.DefOf(sim.Content, building));

    // Pays `gold` (checked) out of the treasury (wave 1b).
    internal static void Pay(Simulation sim, int gold) => Treasury.Pay(sim, gold);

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
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length && left > 0; i++)
        {
            if (IsMainStorage(sim, owners[i], buildings[i]))
            {
                left -= Storages.Withdraw(sim, owners[i], item, left);
            }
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
