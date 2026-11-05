using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Economy;
using Core.Entities;
using Core.Logging;
using Core.Loot;
using Core.Sim;
using Core.WorldGen;

namespace Core.Factions;

/// <summary>
/// The orders of the neighbours (wave 6, plan «Замирить край» п. 4, §E п. 6, К35; <c>data/balance/orders.json</c>): a good faction
/// whose relation with the player is at least <see cref="OrdersBalanceDef.MinRelation"/> gives one order at a time, for
/// <see cref="OrdersBalanceDef.DurationDays"/> days: goods out of the player's main storages, or a lair near the giver taken. Done, it
/// pays gold, fame and a relation modifier; run out, it costs a relation modifier. The state is the faction table's
/// <see cref="FactionTable.Orders"/> (<see cref="NeighbourOrder"/>, a record per faction from its first order on).
/// </summary>
/// <remarks>
/// <para><b>When</b> (<see cref="RunHour"/>, the first tick of every game hour): a faction of the good side without an open order whose
/// relation reaches the minimum gives its next order at <see cref="NextIssueTick"/> or the first hour after it when it may: the first
/// at the end of the grace period (<see cref="FactionTable.GraceUntilTick"/>, the raids' one) but not before its interval from the
/// start, each next one its interval after the last was given. An interval is <see cref="OrdersBalanceDef.IntervalDaysMin"/> to
/// <see cref="OrdersBalanceDef.IntervalDaysMax"/> whole days, rolled on the world seed, the faction and the order's number (no random
/// stream is touched). In winter, and while a raid against the player marches or is on the map, no order is given; it waits for the
/// first hour after. An order needs a giver: the faction's settlement nearest to the start that is neither destroyed nor subjugated
/// (ties to the lower number).</para>
/// <para><b>What</b>: on the same key a roll below <see cref="OrderClearLairDef.ChancePermille"/> asks for a lair — the nearest lair to the
/// giver within <see cref="OrderClearLairDef.RadiusTiles"/> (squared distance, then the point's index) that is not taken and not named by
/// another open order; without one the order asks for goods. A goods order is one entry of <see cref="OrdersBalanceDef.Goods"/> and an
/// amount in its range, both rolled. A faction that could ask for nothing (no goods in the data and no lair) waits.</para>
/// <para><b>Done</b>: a goods order by <see cref="OrderDeliverCommand"/> — the amount leaves the main storages (no outpost, not the hero's
/// backpack; ledger <see cref="LedgerFlow.Spent"/>) and pays <see cref="OrderRewardsDef.GoldPerItem"/> per item; a lair order in the tick
/// the player takes its lair (<see cref="OnLairTaken"/>) and pays <see cref="OrderRewardsDef.ClearLairGold"/>. The gold goes into the
/// treasury (<see cref="LedgerFlow.Order"/>; the faction's own treasury is not touched), the chief gains <see cref="OrderRewardsDef.Glory"/>
/// fame (<see cref="Heroes.ChiefDeeds.Order"/>), the relation gets <see cref="OrdersBalanceDef.DoneReason"/> about the order's number.</para>
/// <para><b>Failed</b>: an order open at its <see cref="NeighbourOrder.DueTick"/> (checked in the hourly pass before new orders are
/// given) closes with <see cref="OrdersBalanceDef.FailedReason"/> about its number. Either way the next interval counts from the tick the
/// order was given. Integers only.</para>
/// </remarks>
public static class OrderRules
{
    /// <summary>Refusal of the delivery: the faction has no open order.</summary>
    public const string NoOrder = "no_order";

    /// <summary>Refusal of the delivery: the open order asks for a lair, not for goods.</summary>
    public const string NotGoods = "not_goods";

    /// <summary>Refusal of the delivery: the order has run out (its deadline is this tick).</summary>
    public const string Expired = "expired";

    /// <summary>Refusal of the delivery: the main storages hold fewer goods than the order asks for.</summary>
    public const string NotEnough = "not_enough";

    /// <summary>Log category of the orders.</summary>
    public const string LogCategory = "orders";

    private const string GoodSide = "good";
    private const int Permille = 1000;
    private const ulong Salt = 0x4F52444552534E42UL; // "ORDERSNB"

    // The slots of an order's rolls.
    private const int IntervalSlot = 0;
    private const int KindSlot = 1;
    private const int GoodSlot = 2;
    private const int AmountSlot = 3;

    /// <summary>The order record of <paramref name="faction"/>; false while it has given none.</summary>
    public static bool TryGet(GameWorld world, int faction, out NeighbourOrder order)
    {
        ArgumentNullException.ThrowIfNull(world);
        int index = IndexOf(world, faction);
        order = index >= 0 ? world.Factions.OrdersList[index] : default;
        return index >= 0;
    }

    /// <summary>The open order of <paramref name="faction"/>; false without a world or while none is open.</summary>
    public static bool TryGetOpen(Simulation sim, int faction, out NeighbourOrder order)
    {
        ArgumentNullException.ThrowIfNull(sim);
        order = default;
        return sim.World is { } world && TryGet(world, faction, out order) && order.IsOpen;
    }

    /// <summary>True for a faction of the good side (only those give orders).</summary>
    public static bool IsGiver(ContentCatalog content, int faction)
    {
        ArgumentNullException.ThrowIfNull(content);
        return FactionIds.IsAi(content, faction) && string.Equals(FactionIds.RaceOf(content, faction).Side, GoodSide, StringComparison.Ordinal);
    }

    /// <summary>The whole days between order <paramref name="number"/> of <paramref name="faction"/> and the next (0: before the first).</summary>
    public static int IntervalDays(Simulation sim, int faction, int number)
    {
        ArgumentNullException.ThrowIfNull(sim);
        OrdersBalanceDef rules = sim.Content.Orders;
        int span = rules.IntervalDaysMax - rules.IntervalDaysMin + 1;
        return rules.IntervalDaysMin + (int)(Roll(sim, faction, number, IntervalSlot) % (ulong)span);
    }

    /// <summary>
    /// The tick from which <paramref name="faction"/> may give its next order (see the class remarks); meaningful while it has none open.
    /// <see cref="FactionTable.Never"/> without a world or before the table is set up.
    /// </summary>
    public static long NextIssueTick(Simulation sim, int faction)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Factions.IsSetUp)
        {
            return FactionTable.Never;
        }

        long ticksPerDay = sim.Calendar.TicksPerDay;
        return TryGet(world, faction, out NeighbourOrder order)
            ? order.IssuedTick + ((long)IntervalDays(sim, faction, order.Number) * ticksPerDay)
            : Math.Max(world.Factions.GraceUntilTick, (long)IntervalDays(sim, faction, 0) * ticksPerDay);
    }

    /// <summary>
    /// The settlement of <paramref name="faction"/> that gives its orders: the one nearest to the start that is neither destroyed nor
    /// subjugated (ties to the lower number); false when it has none.
    /// </summary>
    public static bool TryGetGiver(GameWorld world, int faction, out SettlementRecord giver)
    {
        ArgumentNullException.ThrowIfNull(world);
        giver = default;
        long best = long.MaxValue;
        foreach (SettlementRecord s in world.Factions.Settlements)
        {
            if (s.Faction != faction || s.State == SettlementState.Destroyed || s.IsSubjugated)
            {
                continue;
            }

            long dx = s.X - world.Map.Start.X;
            long dy = s.Y - world.Map.Start.Y;
            long distance = (dx * dx) + (dy * dy);
            if (distance < best)
            {
                best = distance;
                giver = s;
            }
        }

        return best != long.MaxValue;
    }

    /// <summary>How many of <paramref name="item"/> the player's main storages hold (no outpost, not the hero's backpack); 0 without a world.</summary>
    public static int Have(Simulation sim, DefId item)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        long total = 0;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (Trade.TradeRules.IsMainStorage(sim, owners[i], buildings[i]))
            {
                total += world.Inventories.Get(owners[i]).Count(item);
            }
        }

        return (int)Math.Min(int.MaxValue, total);
    }

    /// <summary>The gold order <paramref name="order"/> pays when done (by its kind); 0 for no open order.</summary>
    public static int RewardGold(ContentCatalog content, NeighbourOrder order)
    {
        ArgumentNullException.ThrowIfNull(content);
        OrderRewardsDef rewards = content.Orders.Rewards;
        return order.Kind switch
        {
            NeighbourOrderKind.Goods => (int)Math.Min(int.MaxValue, (long)rewards.GoldPerItem * order.Amount),
            NeighbourOrderKind.ClearLair => rewards.ClearLairGold,
            _ => 0,
        };
    }

    /// <summary>
    /// Why <see cref="OrderDeliverCommand"/> for <paramref name="faction"/> would be refused now, or null (read only; the game greys its
    /// button out and tells why).
    /// </summary>
    public static string? WhyNotDeliver(Simulation sim, int faction)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (!TryGetOpen(sim, faction, out NeighbourOrder order))
        {
            return NoOrder;
        }

        if (order.Kind != NeighbourOrderKind.Goods)
        {
            return NotGoods;
        }

        if (sim.Tick >= order.DueTick)
        {
            return Expired;
        }

        return Have(sim, order.Item) < order.Amount ? NotEnough : null;
    }

    /// <summary>True while no new order is given (see the class remarks): in winter, or while a raid against the player marches or is on the map.</summary>
    public static bool IsQuiet(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return true;
        }

        if (Seasons.IsWinter(sim))
        {
            return true;
        }

        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Kind != PartyKind.Player && party.Target == Building.PlayerSettlement
                && party.State is PartyState.Marching or PartyState.Engaged or PartyState.Retreating)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The hourly pass (see the class remarks): open orders at their deadline fail, then the factions that may give one do.</summary>
    internal static void RunHour(Simulation sim, GameWorld world)
    {
        List<NeighbourOrder> orders = world.Factions.OrdersList;
        for (int i = 0; i < orders.Count; i++)
        {
            if (orders[i].IsOpen && sim.Tick >= orders[i].DueTick)
            {
                Fail(sim, world, i);
            }
        }

        if (IsQuiet(sim))
        {
            return;
        }

        ContentCatalog content = sim.Content;
        for (int faction = FactionIds.Player + 1; faction < FactionIds.Count(content); faction++)
        {
            if (IsGiver(content, faction) && !TryGetOpen(sim, faction, out _) && sim.Tick >= NextIssueTick(sim, faction)
                && RelationRules.Get(sim, FactionIds.Player, faction) >= content.Orders.MinRelation && TryGetGiver(world, faction, out SettlementRecord giver))
            {
                Issue(sim, world, (byte)faction, giver);
            }
        }
    }

    /// <summary>Executes <see cref="OrderDeliverCommand"/> (see the class remarks), or refuses it with an event.</summary>
    internal static void Deliver(Simulation sim, string factionName)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int faction = FactionIds.TryParse(sim.Content, factionName, out byte parsed) ? parsed : -1;
        string? why = faction > FactionIds.Player ? WhyNotDeliver(sim, faction) : NoOrder;
        if (why is not null)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "{kind} ({faction}) ignored: {why}",
                LogField.Of("kind", OrderDeliverCommand.KindName), LogField.Of("faction", factionName), LogField.Of("why", why));
            sim.World?.AddCombatEvent(sim.Tick, CombatEventKind.CommandRejected, EntityId.None, EntityId.None, OrderDeliverCommand.KindName, why, -1, -1);
            return;
        }

        GameWorld world = sim.World!;
        int index = IndexOf(world, faction);
        NeighbourOrder order = world.Factions.OrdersList[index];
        TakeFromMainStorages(sim, world, order.Item, order.Amount);
        world.Ledger.Add(LedgerFlow.Spent, order.Item, order.Amount);
        Complete(sim, world, index);
    }

    /// <summary>The player took lair <paramref name="point"/> (called by the lairs' rules in that tick): every open order naming it is done.</summary>
    internal static void OnLairTaken(Simulation sim, GameWorld world, int point)
    {
        List<NeighbourOrder> orders = world.Factions.OrdersList;
        for (int i = 0; i < orders.Count; i++)
        {
            if (orders[i].Kind == NeighbourOrderKind.ClearLair && orders[i].Point == point)
            {
                Complete(sim, world, i);
            }
        }
    }

    /// <summary>Checks the orders of a loaded game against its map: the point of an open lair order is a lair. The first problem, or null.</summary>
    internal static string? CheckOnLoad(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        foreach (NeighbourOrder order in sim.World!.Factions.Orders)
        {
            if (order.Kind == NeighbourOrderKind.ClearLair && !LairSites.IsLair(sim, order.Point))
            {
                return $"the lair order of faction {order.Faction} names point {order.Point}, which is no lair";
            }
        }

        return null;
    }

    // Gives order number `Number + 1` of `faction` from `giver` (see the class remarks).
    private static void Issue(Simulation sim, GameWorld world, byte faction, SettlementRecord giver)
    {
        OrdersBalanceDef rules = sim.Content.Orders;
        int index = IndexOf(world, faction);
        int number = (index >= 0 ? world.Factions.OrdersList[index].Number : 0) + 1;
        int point = -1;
        bool lair = rules.Goods.Count == 0 || (long)(Roll(sim, faction, number, KindSlot) % Permille) < rules.ClearLair.ChancePermille;
        if (lair && !TryFindLair(sim, world, giver, out point))
        {
            lair = false;
        }

        if (!lair && rules.Goods.Count == 0)
        {
            return; // nothing to ask for: wait for a lair
        }

        DefId item = default;
        int amount = 0;
        if (!lair)
        {
            OrderGoodDef good = rules.Goods[(int)(Roll(sim, faction, number, GoodSlot) % (ulong)rules.Goods.Count)];
            sim.Content.TryGetId(good.Item, out item);
            amount = good.Min + (int)(Roll(sim, faction, number, AmountSlot) % (ulong)(good.Max - good.Min + 1));
        }

        long due = sim.Tick + ((long)rules.DurationDays * sim.Calendar.TicksPerDay);
        var order = new NeighbourOrder(faction, number, lair ? NeighbourOrderKind.ClearLair : NeighbourOrderKind.Goods, giver.Id, item, amount, point,
            sim.Tick, due);
        List<NeighbourOrder> orders = world.Factions.OrdersList;
        if (index >= 0)
        {
            orders[index] = order;
        }
        else
        {
            int at = orders.FindIndex(o => o.Faction > faction);
            orders.Insert(at < 0 ? orders.Count : at, order);
        }

        string kind = OrderNames.Kinds[(int)order.Kind];
        world.AddFactionEvent(sim.Tick, FactionEventKind.OrderGiven, faction, giver.Id, kind, lair ? 0 : amount, number, Raids.CompassDirection.North, due);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Settlement {id} of {faction} gives order {number}: {kind} {what} until tick {due}",
            LogField.Of("id", giver.Id), LogField.Of("faction", FactionIds.NameOf(sim.Content, faction)), LogField.Of("number", number),
            LogField.Of("kind", kind), LogField.Of("what", lair ? $"lair {point}" : $"{amount} {sim.Content.Get(item).Id}"), LogField.Of("due", due));
    }

    // The nearest lair to `giver` within the radius that is not taken and not named by another open order (see the class remarks).
    private static bool TryFindLair(Simulation sim, GameWorld world, SettlementRecord giver, out int point)
    {
        point = -1;
        long radius = sim.Content.Orders.ClearLair.RadiusTiles;
        long best = (radius * radius) + 1;
        foreach (int p in LairSites.All(sim))
        {
            if (world.Pois.IsOpened(p) || world.Factions.OrdersList.Exists(o => o.Kind == NeighbourOrderKind.ClearLair && o.Point == p))
            {
                continue;
            }

            PointOfInterest poi = world.Pois.Get(p);
            long dx = poi.X - giver.X;
            long dy = poi.Y - giver.Y;
            long distance = (dx * dx) + (dy * dy);
            if (distance < best)
            {
                best = distance;
                point = p;
            }
        }

        return point >= 0;
    }

    // The order at `index` is done: gold, fame, the relation, the event; the record closes.
    private static void Complete(Simulation sim, GameWorld world, int index)
    {
        OrdersBalanceDef rules = sim.Content.Orders;
        NeighbourOrder order = world.Factions.OrdersList[index];
        int gold = Treasury.Add(sim, RewardGold(sim.Content, order), LedgerFlow.Order);
        Heroes.ChiefRules.AddFame(sim, rules.Rewards.Glory, Heroes.ChiefDeeds.Order);
        int shift = AddRelation(sim, order, rules.DoneReason);
        world.Factions.OrdersList[index] = order.Closed();
        world.AddFactionEvent(sim.Tick, FactionEventKind.OrderDone, order.Faction, order.Settlement, rules.DoneReason, shift, gold, Raids.CompassDirection.North, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Order {number} of {faction} is done: {gold} gold, relation {shift}",
            LogField.Of("number", order.Number), LogField.Of("faction", FactionIds.NameOf(sim.Content, order.Faction)), LogField.Of("gold", gold),
            LogField.Of("shift", shift));
    }

    // The order at `index` ran out: the relation, the event; the record closes.
    private static void Fail(Simulation sim, GameWorld world, int index)
    {
        OrdersBalanceDef rules = sim.Content.Orders;
        NeighbourOrder order = world.Factions.OrdersList[index];
        int shift = AddRelation(sim, order, rules.FailedReason);
        world.Factions.OrdersList[index] = order.Closed();
        world.AddFactionEvent(sim.Tick, FactionEventKind.OrderFailed, order.Faction, order.Settlement, rules.FailedReason, shift, order.Number,
            Raids.CompassDirection.North, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Order {number} of {faction} ran out: relation {shift}",
            LogField.Of("number", order.Number), LogField.Of("faction", FactionIds.NameOf(sim.Content, order.Faction)), LogField.Of("shift", shift));
    }

    // Takes `count` of `item` (checked) out of the main storages in entity order.
    private static void TakeFromMainStorages(Simulation sim, GameWorld world, DefId item, int count)
    {
        int left = count;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length && left > 0; i++)
        {
            if (Trade.TradeRules.IsMainStorage(sim, owners[i], buildings[i]))
            {
                left -= Storages.Withdraw(sim, owners[i], item, left);
            }
        }

        if (left > 0)
        {
            throw new InvalidOperationException($"Took a checked amount that is not there: {left} {sim.Content.Get(item).Id} missing.");
        }
    }

    // The modifier of `reasonId` with the order's faction (about the order's number); its shift, or 0 when none was added.
    private static int AddRelation(Simulation sim, NeighbourOrder order, string reasonId) =>
        sim.Content.TryGetId(reasonId, out DefId reason) && RelationRules.Add(sim, FactionIds.Player, order.Faction, reason, order.Number)
            ? sim.Content.Get<RelationModifierDef>(reason).Delta
            : 0;

    private static int IndexOf(GameWorld world, int faction) => world.Factions.OrdersList.FindIndex(o => o.Faction == faction);

    private static ulong Roll(Simulation sim, int faction, int number, int slot) =>
        SplitMix64.Mix(sim.Seed ^ SplitMix64.Mix(Salt ^ SplitMix64.Mix(((ulong)(uint)faction * SplitMix64.Gamma)
            ^ SplitMix64.Mix(((ulong)(uint)number << 8) ^ ((ulong)(uint)slot + 0x632BE59BD9B4E019UL)))));
}
