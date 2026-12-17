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
/// Deals with the caravan standing at the storage (M5 slice C2, FR-ECO-07; <see cref="CaravanRules.Standing"/>): buying its goods
/// and selling the player's, all for gold (the tax item, <see cref="FoodSupply.TaxItem"/>; MVP b3: no barter). Step 2 wave 2.4б
/// (CUT-12): only the caravan trades (no town market), at the constant prices of the trade data per ten items
/// (<see cref="TradeBalanceDef.PriceCount"/>), without a purse, a stock or a market memory, and one command does both
/// (<see cref="TradeCommand"/>: a positive count buys, a negative one sells). Gold is paid from and sold into the settlement's
/// treasury (wave 1b, <see cref="Treasury"/>); goods the player sells come like a building cost (<see cref="CountTradable"/>): the
/// hero's backpack first, then the main storages in entity order (no outpost: ECO-010, its stock is the mine's ore for the
/// outpost's cart); goods the player buys go into the main storages (no outpost) in entity order. A deal is all or nothing: a check that
/// fails refuses it with a <see cref="TradeEventKind.Refused"/> event and changes nothing. A deal worth at least
/// <see cref="TradeBalanceDef.MinBonusGold"/> adds a <see cref="TradeBalanceDef.TradeReason"/> modifier (+1 in the data) to the
/// relation with the caravan's faction, at most <see cref="TradeBalanceDef.BonusesPerDay"/> per game day (FR-FAC-04). No random
/// numbers. Step 2 wave 2.4б (CUT-13): no specialists for hire; the blacksmith and the healer learn in their building
/// (<see cref="Residents.Masters"/>).
/// </summary>
public static class TradeRules
{
    /// <summary>Most items one deal moves either way (a sanity limit of the command, not a balance number).</summary>
    public const int MaxDealCount = 10000;

    private const int Permille = 1000;

    /// <summary>Gold the player can spend now: the settlement's treasury (wave 1b, <see cref="Treasury"/>).</summary>
    public static int GoldOf(Simulation sim) => Treasury.GoldOf(sim);

    /// <summary>The caravan the player trades with now (the one standing at the storage), or null.</summary>
    public static CaravanRecord? Partner(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world ? CaravanRules.Standing(world) : null;
    }

    /// <summary>True while a caravan stands at the storage (the game lights the trade button up).</summary>
    public static bool IsAvailable(Simulation sim) => Partner(sim) is not null;

    /// <summary>True when <paramref name="good"/> is offered for sale now: the player's era reaches its <see cref="TradeGoodDef.MinEra"/>.</summary>
    public static bool Offered(Simulation sim, TradeGoodDef good)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(good);
        return good.MinEra is not { } era || !sim.Content.TryGet(era, out EraDef min) || Construction.CurrentEra(sim).Order >= min.Order;
    }

    /// <summary>
    /// Whether the deal can happen now: buying <paramref name="count"/> <paramref name="item"/> when the count is positive, selling
    /// −<paramref name="count"/> when it is negative; the gold it costs or brings in <paramref name="total"/> (0 when refused before
    /// it is known).
    /// </summary>
    public static TradeRefusal Check(Simulation sim, string item, int count, out int total)
    {
        ArgumentNullException.ThrowIfNull(sim);
        total = 0;
        if (Partner(sim) is not { } caravan)
        {
            return TradeRefusal.NoCaravan;
        }

        if (count == 0 || count < -MaxDealCount || count > MaxDealCount)
        {
            return TradeRefusal.BadCount;
        }

        if (sim.Content.Trade.GoodOf(item ?? string.Empty) is not { } good || !sim.Content.TryGetId(good.Item, out DefId id))
        {
            return TradeRefusal.NotTraded;
        }

        if (count > 0)
        {
            // Wave 3: swords, bows and ingots wait for the town (era), ore for the village.
            if (!Offered(sim, good))
            {
                return TradeRefusal.NotYet;
            }

            total = BuyPrice(sim, caravan, good, count);
            if (GoldOf(sim) < total)
            {
                return TradeRefusal.NoGold;
            }

            return RoomInMainStorages(sim, id) < count ? TradeRefusal.NoRoom : TradeRefusal.None;
        }

        if (good.Sell <= 0)
        {
            return TradeRefusal.NotTraded;
        }

        total = SellPrice(sim, good, -count);

        // Wave 1b (ECO-050): the gold goes into the treasury, so a full storage never refuses a sale.
        return CountTradable(sim, id) < -count ? TradeRefusal.NoItems : TradeRefusal.None;
    }

    /// <summary>Executes <see cref="TradeCommand"/>: the deal of <see cref="Check"/>, or a refusal event.</summary>
    internal static void Deal(Simulation sim, string item, int count)
    {
        TradeRefusal refusal = Check(sim, item, count, out int total);
        if (refusal != TradeRefusal.None)
        {
            Refuse(sim, refusal, item, count, total);
            return;
        }

        GameWorld world = sim.World!;
        CaravanRecord caravan = Partner(sim)!;
        sim.Content.TryGetId(item, out DefId id);
        if (count > 0)
        {
            Pay(sim, total);
            int put = PutIntoMainStorages(sim, id, count);
            world.Ledger.Add(LedgerFlow.Given, id, put);
            Done(sim, world, caravan, TradeEventKind.Bought, item, count, total);
        }
        else
        {
            Take(sim, id, -count);
            world.Ledger.Add(LedgerFlow.Spent, id, -count);
            Treasury.Add(sim, total, LedgerFlow.Given);
            Done(sim, world, caravan, TradeEventKind.Sold, item, -count, total);
        }

        Heroes.ChiefRules.OnDeal(sim, total); // wave 5a: a big deal is fame (at most BigDealsPerDay a day)
    }

    /// <summary>
    /// Gold <paramref name="count"/> of <paramref name="good"/> cost at <paramref name="caravan"/> now: the price per ten times the count,
    /// less the friend's discount (<see cref="FriendDiscountPermille"/>), rounded up once, then the trader's talent (wave 5a).
    /// </summary>
    public static int BuyPrice(Simulation sim, CaravanRecord caravan, TradeGoodDef good, int count)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(caravan);
        ArgumentNullException.ThrowIfNull(good);
        long milli = (long)good.Buy * count * Permille / TradeBalanceDef.PriceCount;
        long discounted = FriendPerks.Discounted(milli, FriendDiscountPermille(sim, caravan));
        long gold = (discounted + Permille - 1) / Permille;
        return (int)Math.Min(int.MaxValue, Heroes.ChiefRules.Scale(sim, TalentEffects.BuyPermille, gold, up: true));
    }

    /// <summary>
    /// The friend's discount on buying from <paramref name="caravan"/> now, in thousandths (wave 6, <see cref="FriendPerks"/>; since step 2
    /// wave 2.4б the caravan of a friendly faction). It never touches what the player sells.
    /// </summary>
    public static int FriendDiscountPermille(Simulation sim, CaravanRecord caravan)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(caravan);
        return FriendPerks.MarketDiscountPermille(sim, caravan.Faction);
    }

    /// <summary>Gold selling <paramref name="count"/> of <paramref name="good"/> brings now: the price per ten times the count, rounded down once, then the trader's talent.</summary>
    public static int SellPrice(Simulation sim, TradeGoodDef good, int count)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(good);
        long gold = (long)good.Sell * count / TradeBalanceDef.PriceCount;
        return (int)Math.Min(int.MaxValue, Heroes.ChiefRules.Scale(sim, TalentEffects.SellPermille, gold, up: false));
    }

    /// <summary>
    /// How many of <paramref name="item"/> the player can sell: the hero's backpack and the main storages (ECO-010: an
    /// outpost's storage holds its mine's ore for its cart, not goods for sale).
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

    /// <summary>How many of <paramref name="item"/> the main storages (no outpost) can still take: the most the player can buy.</summary>
    public static int RoomInMainStorages(Simulation sim, DefId item)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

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

    // A storage of the settlement that is no outpost (ECO-010).
    private static bool IsMainStorage(Simulation sim, EntityId owner, Building building) =>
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
    private static void Done(Simulation sim, GameWorld world, CaravanRecord caravan, TradeEventKind kind, string item, int count, int gold)
    {
        world.AddTradeEvent(sim.Tick, kind, caravan.Faction, caravan.Source, item, count, gold, string.Empty, caravan.Tile);
        sim.Log.Write(sim.Tick, LogLevel.Info, CaravanRules.LogCategory, "{kind}: {count} {item} for {gold} gold at caravan {id}",
            LogField.Of("kind", kind.ToString()), LogField.Of("count", count), LogField.Of("item", item), LogField.Of("gold", gold),
            LogField.Of("id", caravan.Id));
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
            RelationRules.Add(sim, FactionIds.Player, caravan.Faction, reason, caravan.Source);
        }
    }

    private static void Refuse(Simulation sim, TradeRefusal refusal, string item, int count, int gold)
    {
        string name = TradeRefusals.NameOf(refusal);
        if (sim.World is { } world)
        {
            CaravanRecord? caravan = Partner(sim);
            world.AddTradeEvent(sim.Tick, TradeEventKind.Refused, caravan?.Faction ?? 0, caravan?.Source ?? 0, item ?? string.Empty, count, gold, name,
                caravan?.Tile ?? -1);
        }

        sim.Log.Write(sim.Tick, LogLevel.Warning, CaravanRules.LogCategory, "{command} {item} x{count} refused: {why}",
            LogField.Of("command", TradeCommand.KindName), LogField.Of("item", item ?? string.Empty), LogField.Of("count", count), LogField.Of("why", name));
    }
}
