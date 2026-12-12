using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Logging;
using Core.Pathfinding;
using Core.Residents;
using Core.Sim;
using Core.Trade;
using Core.Travel;

namespace Core.Raids;

/// <summary>
/// What the two stripes of the army's banner show (concept rework step 4, wave 4.10, A3-19, <see cref="WagonRules.StripesOf"/>): the days of
/// food the campaign carries for the army now (in tenths) against the days it was loaded with, and the siege stock left against the stock loaded.
/// </summary>
/// <param name="Size">The train's size.</param>
/// <param name="Wagons">Wagons left (0 at the muster).</param>
/// <param name="FoodTenths">Days of food left for the army, in tenths of a day (at the muster: the size's days).</param>
/// <param name="FoodDays">Days of food the train was loaded with.</param>
/// <param name="Stock">Units of siege stock left (at the muster: the size's stock).</param>
/// <param name="StockMax">Units of siege stock it was loaded with (at the muster: the size's).</param>
/// <param name="HungryHours">Game hours the army has gone without food; -1 while it has food.</param>
public sealed record WagonStripes(WagonSize Size, int Wagons, int FoodTenths, int FoodDays, int Stock, int StockMax, int HungryHours);

/// <summary>
/// The wagon train of the player's campaign (concept rework step 4, wave 4.10, A3-19; <c>campaign.json wagon</c>, <see cref="CampaignWagonDef"/>).
/// </summary>
/// <remarks>
/// <para><b>Size.</b> The campaign is called with a size (<see cref="Sim.CampaignSetCommand.Wagon"/>: small, medium, large); without one it is the
/// campaign of before the wave (<c>supplyDays</c> of food, no stock, no night camps, the hunger of before), so the replays of before do not change.</para>
/// <para><b>Loading.</b> When it sets out the train takes the size's days of food for the army (<see cref="CampaignBalanceDef.FoodPerFighterPerDay"/>
/// each) and up to the size's siege stock, item by item in the order of <see cref="CampaignWagonDef.StockItems"/> at their rates, out of the
/// storages; both are goods of <see cref="PartyRecord.Supplies"/> and what is left goes back home. One wagon for every
/// <see cref="CampaignWagonDef.FightersPerWagon"/> fighters.</para>
/// <para><b>Stock.</b> A catapult's shot and a ladder of a member of the campaign are paid from the train (<see cref="TryPay"/>) at a unit an item
/// (an item of the stock at its rate) instead of from the town's storages.</para>
/// <para><b>Night camps.</b> The march off the map stops <see cref="CampaignWagonDef.MarchCampHours"/> for every day of marching, out and home; once it
/// made one, the regiments of a fed army start <see cref="CampaignWagonDef.MarchCampMoralePermille"/> higher.</para>
/// <para><b>Hunger.</b> Without food the regiments' start morale falls by the steps of <see cref="CampaignWagonDef.Hunger"/>; from
/// <see cref="CampaignWagonDef.DesertFromHours"/> one fighter deserts every <see cref="CampaignWagonDef.DesertEveryHours"/> (it goes home and
/// back to its work); at <see cref="CampaignBalanceDef.HungerWithdrawHours"/> the campaign turns home, as before. The plunder of a camp loads
/// <see cref="CampaignWagonDef.PlunderFoodDays"/> of food onto the train.</para>
/// <para><b>Wagons.</b> When the field camp is pitched the wagons stand in it (units that never fight, nobody orders them; a sortie can burn them).
/// A wagon lost takes its share of the food and the stock with it. They leave the map with the army.</para>
/// <para>Integers only, nothing rolls.</para>
/// </remarks>
public static class WagonRules
{
    /// <summary>Refusal of a campaign called with a size the data has no train for.</summary>
    public const string UnknownSize = "unknown_wagon";

    /// <summary>The save names of the sizes, by value.</summary>
    public static IReadOnlyList<string> Names { get; } = ["none", "small", "medium", "large"];

    /// <summary>The save name of <paramref name="size"/>.</summary>
    public static string NameOf(WagonSize size) => (int)size < Names.Count ? Names[(int)size] : Names[0];

    /// <summary>The size named <paramref name="name"/>, or <see cref="WagonSize.None"/>.</summary>
    public static WagonSize Parse(string? name)
    {
        for (int i = 0; i < Names.Count; i++)
        {
            if (string.Equals(Names[i], name, StringComparison.Ordinal))
            {
                return (WagonSize)i;
            }
        }

        return WagonSize.None;
    }

    /// <summary>Why a campaign with a train of <paramref name="size"/> is refused (<see cref="UnknownSize"/>), or null (none, or a size the data has).</summary>
    public static string? WhyNot(Simulation sim, WagonSize size)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return size == WagonSize.None || sim.Content.Campaign.Wagon?.SizeOf((int)size) is not null ? null : UnknownSize;
    }

    /// <summary>True when <paramref name="unit"/> is the train's wagon (<see cref="CampaignWagonDef.Unit"/>): an engine that fights nobody and no engine of a battle's report.</summary>
    public static bool IsWagon(ContentCatalog content, UnitDef unit)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(unit);
        return string.Equals(unit.Id, content.Campaign.Wagon?.Unit, StringComparison.Ordinal);
    }

    /// <summary>The wagons a train for <paramref name="fighters"/> fighters has: one per <see cref="CampaignWagonDef.FightersPerWagon"/>, at least one.</summary>
    public static int WagonsFor(Simulation sim, int fighters)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int per = Math.Max(1, sim.Content.Campaign.Wagon?.FightersPerWagon ?? 1);
        return Math.Max(1, (Math.Max(0, fighters) + per - 1) / per);
    }

    /// <summary>Units of siege stock <paramref name="cost"/> is worth: each item at its stock rate, one unit for an item the stock is not loaded from.</summary>
    public static int StockCost(Simulation sim, IReadOnlyList<ItemAmountDef> cost)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(cost);
        CampaignWagonDef? rules = sim.Content.Campaign.Wagon;
        long units = 0;
        foreach (ItemAmountDef amount in cost)
        {
            units += (long)amount.Count * Math.Max(1, rules?.UnitsOf(amount.Item) ?? 1);
        }

        return (int)Math.Min(int.MaxValue, units);
    }

    /// <summary>Units of siege stock the campaign <paramref name="party"/> still carries.</summary>
    public static int StockLeft(ContentCatalog content, PartyRecord party)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(party);
        if (content.Campaign.Wagon is not { } rules)
        {
            return 0;
        }

        long units = 0;
        foreach (CaravanGoods supply in party.SupplyList)
        {
            units += (long)supply.Count * rules.UnitsOf(content.Get(supply.Item).Id);
        }

        return (int)Math.Min(int.MaxValue, units);
    }

    /// <summary>
    /// The stripes of the campaign's banner now, or null without a campaign with a train. At the muster the size's numbers (nothing is loaded yet).
    /// </summary>
    public static WagonStripes? StripesOf(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !CampaignRules.TryGet(world, out PartyRecord party) || party.Train is not { } train
            || sim.Content.Campaign.Wagon?.SizeOf((int)train.Size) is not { } size)
        {
            return null;
        }

        if (party.Phase == CampaignPhase.Muster)
        {
            return new WagonStripes(train.Size, 0, size.FoodDays * 10, size.FoodDays, size.Stock, size.Stock, -1);
        }

        long perDay = (long)Math.Max(1, Eaters(sim, world, party)) * sim.Content.Campaign.FoodPerFighterPerDay;
        int tenths = perDay <= 0 ? 0 : (int)Math.Min(int.MaxValue, CampaignRules.FoodLeft(sim.Content, party) * 10 / perDay);
        int hungry = party.HungryTick == FactionTable.Never ? -1 : (int)((sim.Tick - party.HungryTick) / HourTicks(sim));
        return new WagonStripes(train.Size, train.Wagons, tenths, train.FoodDays, StockLeft(sim.Content, party), train.SiegeStock, hungry);
    }

    /// <summary>
    /// The campaign's train pays <paramref name="cost"/> for <paramref name="payer"/> (a catapult's shot, a ladder): null when it does not (the payer
    /// is no member of a campaign with a train that set out; the town's storages pay as before); else whether the stock holds it, and when
    /// <paramref name="spend"/> it is taken.
    /// </summary>
    public static bool? TryPay(Simulation sim, EntityId payer, IReadOnlyList<ItemAmountDef> cost, bool spend) => TryPay(sim, payer, cost, spend, 0);

    /// <summary>
    /// Step 4, wave 4.12 (A3-09): as <see cref="TryPay(Simulation, EntityId, IReadOnlyList{ItemAmountDef}, bool)"/>, but the last
    /// <paramref name="reserve"/> units of the stock are not touched (false when the cost would reach into them).
    /// </summary>
    public static bool? TryPay(Simulation sim, EntityId payer, IReadOnlyList<ItemAmountDef> cost, bool spend, int reserve)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(cost);
        if (sim.World is not { } world || !world.PartyMembers.TryGet(payer, out PartyMember member) || IndexOfTrain(world) is not (>= 0 and var index))
        {
            return null;
        }

        PartyRecord party = world.Factions.PartiesList[index];
        if (member.Party != party.Id)
        {
            return null;
        }

        int units = StockCost(sim, cost);
        if (StockLeft(sim.Content, party) < (long)units + Math.Max(0, reserve))
        {
            return false;
        }

        if (spend)
        {
            List<CaravanGoods> left = Spend(sim, party.SupplyList, units);
            Count(world, party.SupplyList, left, Economy.LedgerFlow.Spent); // the stock leaves the economy as a cost paid from the storages would
            world.Factions.PartiesList[index] = party with { Supplies = left };
        }

        return true;
    }

    /// <summary>
    /// Step 4, wave 4.11 (A3-05): the train of the campaign <paramref name="party"/> pays <paramref name="units"/> units of its siege stock (a mine's
    /// timbering): whether it holds them, and when <paramref name="spend"/> they are taken. False without a train or the campaign.
    /// </summary>
    internal static bool PayStock(Simulation sim, int party, int units, bool spend) => PayStock(sim, party, units, spend, null);

    /// <summary>
    /// Step 4, wave 4.12 (A3-09): as <see cref="PayStock(Simulation, int, int, bool)"/>, the items of <paramref name="first"/> (the platform's timber)
    /// taken before the rest of the stock.
    /// </summary>
    internal static bool PayStock(Simulation sim, int party, int units, bool spend, IReadOnlyList<string>? first)
    {
        if (sim.World is not { } world || IndexOfTrain(world) is not (>= 0 and var index) || world.Factions.PartiesList[index] is not { } record
            || record.Id != party || StockLeft(sim.Content, record) < units)
        {
            return false;
        }

        if (spend && units > 0)
        {
            List<CaravanGoods> left = Spend(sim, record.SupplyList, units, first);
            Count(world, record.SupplyList, left, Economy.LedgerFlow.Spent);
            world.Factions.PartiesList[index] = record with { Supplies = left };
        }

        return true;
    }

    /// <summary>True when any of <paramref name="units"/> is paid for by the campaign's train (<see cref="TryPay"/> would not return null).</summary>
    public static bool PaysFor(Simulation sim, IEnumerable<EntityId> units)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(units);
        return units.Any(u => TryPay(sim, u, [], spend: false) is not null);
    }

    /// <summary>
    /// The thousandths of the start morale the regiment led by <paramref name="leader"/> loses to the hunger of its campaign (positive), or gains
    /// from its night camps while it has food (negative); 0 without a campaign with a train.
    /// </summary>
    internal static int MoralePermille(Simulation sim, EntityId leader)
    {
        if (sim.World is not { } world || sim.Content.Campaign.Wagon is not { } rules || !world.PartyMembers.TryGet(leader, out PartyMember member)
            || IndexOfTrain(world) is not (>= 0 and var index))
        {
            return 0;
        }

        PartyRecord party = world.Factions.PartiesList[index];
        if (member.Party != party.Id || party.Train is not { } train)
        {
            return 0;
        }

        if (party.HungryTick == FactionTable.Never)
        {
            return train.Nights > 0 ? -rules.MarchCampMoralePermille : 0;
        }

        long hours = (sim.Tick - party.HungryTick) / HourTicks(sim);
        int permille = 0;
        foreach (HungerStepDef step in rules.Hunger ?? [])
        {
            permille = hours >= step.Hours ? step.MoralePermille : permille;
        }

        return permille;
    }

    // The campaign is called with a train of `size`: its record without wagons (they are counted when it sets out); null without one.
    internal static WagonTrain? Called(Simulation sim, WagonSize size) =>
        sim.Content.Campaign.Wagon?.SizeOf((int)size) is { } def ? new WagonTrain(size, 0, 0, def.FoodDays, 0) : null;

    // The train sets out with `fighters`: the siege stock leaves the storages (item by item in loading order, never more than the size), the
    // wagons are counted. Returns the stock's goods and the train (the food is the caller's, CampaignRules.TakeFood).
    internal static (List<CaravanGoods> Stock, WagonTrain Train) Load(Simulation sim, WagonTrain called, int fighters)
    {
        CampaignWagonDef rules = sim.Content.Campaign.Wagon!;
        WagonSizeDef size = rules.SizeOf((int)called.Size)!;
        Battle.IBattleCity city = Battle.BattleRules.City(sim);
        var stock = new List<CaravanGoods>();
        int left = size.Stock;
        foreach (StockItemDef item in rules.StockItems)
        {
            if (left <= 0 || !sim.Content.TryGetId(item.Item, out DefId id))
            {
                continue;
            }

            int taken = city.TakeSupplies(id, left / item.Units);
            left -= taken * item.Units;
            if (taken > 0)
            {
                stock.Add(new CaravanGoods(id, taken));
            }
        }

        int wagons = WagonsFor(sim, fighters);
        int hp = sim.Content.TryGetId(rules.Unit, out DefId unit) ? sim.Content.Get<UnitDef>(unit).Hp : 1;
        return (stock, called with { Wagons = wagons, Hp = wagons * hp, SiegeStock = size.Stock - left });
    }

    // The night camps of a march of `trip` ticks off the map with `train`: one for every day of marching (the day less the camp's hours), and
    // the ticks they add. None without a train.
    internal static (int Nights, long Ticks) NightCamps(Simulation sim, WagonTrain? train, long trip)
    {
        if (train is null || sim.Content.Campaign.Wagon is not { MarchCampHours: > 0 } rules || trip <= 0)
        {
            return (0, 0);
        }

        long stop = rules.MarchCampHours * HourTicks(sim);
        long march = Math.Max(1, sim.Calendar.TicksPerDay - stop);
        int nights = (int)Math.Min(1000, trip / march);
        return (nights, nights * stop);
    }

    // The goods of `a` and `b` merged by item, in item order.
    internal static List<CaravanGoods> Merge(IReadOnlyList<CaravanGoods> a, IReadOnlyList<CaravanGoods> b)
    {
        var counts = new SortedDictionary<int, long>();
        foreach (CaravanGoods goods in a.Concat(b))
        {
            counts[goods.Item.Value] = counts.GetValueOrDefault(goods.Item.Value) + goods.Count;
        }

        return [.. counts.Where(c => c.Value > 0).Select(c => new CaravanGoods(new DefId(c.Key), (int)Math.Min(int.MaxValue, c.Value)))];
    }

    // Once an hour from DesertFromHours of hunger on, every DesertEveryHours: the fighter of the latest entity among the campaign's residents (not the
    // hero) deserts — it leaves the party and comes home to its work.
    internal static void UpdateHunger(Simulation sim, GameWorld world, int index)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        if (party.Train is not { } train || party.HungryTick == FactionTable.Never || sim.Content.Campaign.Wagon is not { } rules)
        {
            return;
        }

        long hour = HourTicks(sim);
        long elapsed = sim.Tick - party.HungryTick - (rules.DesertFromHours * hour);
        if (elapsed < 0 || elapsed % (rules.DesertEveryHours * hour) != 0)
        {
            return;
        }

        EntityId deserter = EntityId.None;
        foreach (EntityId member in RaidTactics.MembersOf(world, party.Id))
        {
            if (member != world.HeroEntity && world.Residents.Has(member) && CombatRules.IsAlive(sim, member) && sim.Positions.Has(member)
                && (deserter == EntityId.None || member.Index > deserter.Index))
            {
                deserter = member;
            }
        }

        if (deserter == EntityId.None)
        {
            return;
        }

        world.PartyMembers.Remove(deserter);
        CombatRules.ClearOrder(sim, deserter);
        IReadOnlyList<int> meeting = Arrivals.MeetingTiles(sim);
        Position at = sim.Positions.Get(deserter);
        int home = meeting.Count > 0 ? meeting[0] : (at.TileY * world.Size) + at.TileX;
        TravelRules.PutDownAround(sim, world, [deserter], home, home, home, HeroStopReason.Arrived);
        world.Factions.PartiesList[index] = party with { Train = train with { Deserted = train.Deserted + 1 } };
        world.AddCampaignEvent(sim.Tick, CampaignEventKind.Deserted, party.Target, string.Empty, home, 1);
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "A hungry fighter ({fighter}) of the campaign ({id}) deserts",
            LogField.Of("fighter", deserter.ToString()), LogField.Of("id", party.Id));
    }

    // The camp is plundered: an army with less than a day of food left (hungry or about to be) takes PlunderFoodDays of food out of it (at most up
    // to the days the train was loaded with) and is fed again. A fed army takes none: the camp's food is no extra loot to sell at home.
    internal static void OnPlundered(Simulation sim, GameWorld world)
    {
        if (IndexOfTrain(world) is not (>= 0 and var index) || sim.Content.Campaign.Wagon is not { PlunderFoodDays: > 0 } rules)
        {
            return;
        }

        PartyRecord party = world.Factions.PartiesList[index];
        WagonTrain train = party.Train!;
        long perDay = (long)Eaters(sim, world, party) * sim.Content.Campaign.FoodPerFighterPerDay;
        long left = CampaignRules.FoodLeft(sim.Content, party);
        if (left >= perDay)
        {
            return;
        }

        long room = (perDay * train.FoodDays) - left;
        long food = Math.Min(room, perDay * rules.PlunderFoodDays);
        if (food <= 0 || FirstFood(sim.Content) is not { } item)
        {
            return;
        }

        int value = sim.Content.Get<ItemDef>(item).FoodValue;
        int count = (int)Math.Min(int.MaxValue, (food + value - 1) / value);
        world.Ledger.Add(Economy.LedgerFlow.Found, item, count); // found in the camp, like the plunder's goods
        world.Factions.PartiesList[index] = party with
        {
            Supplies = Merge(party.SupplyList, [new CaravanGoods(item, count)]),
            HungryTick = FactionTable.Never,
        };
        world.AddCampaignEvent(sim.Tick, CampaignEventKind.Resupplied, party.Target, string.Empty, party.CampTile, (long)count * value);
    }

    // The field camp is pitched: the wagons come up and stand around it (their health shared from the train's), once.
    internal static void SetUpCarts(Simulation sim, GameWorld world, int index)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        if (party.Train is not { Wagons: > 0 } train || train.CartList.Count > 0 || party.CampTile < 0 || sim.Content.Campaign.Wagon is not { } rules
            || !sim.Content.TryGetId(rules.Unit, out DefId unit))
        {
            return;
        }

        int component = world.Pathfinder.Connectivity.GetComponent(party.CampTile);
        if (component == ConnectivityMap.NoComponent)
        {
            return;
        }

        List<int> tiles = TravelRoute.FreeTilesAround(world, party.CampTile, component, train.Wagons + 1, sim.Content.Travel.PlaceRadiusTiles);
        int max = sim.Content.Get<UnitDef>(unit).Hp;
        var carts = new List<EntityId>();
        for (int i = 0; i < train.Wagons && tiles.Count > 0; i++)
        {
            // The camp's own tile is the hero's: the wagons stand on the ones around it.
            int tile = tiles[Math.Min(i + 1, tiles.Count - 1)];
            EntityId cart = CombatRules.Spawn(sim, unit, FactionIds.Player, tile);
            if (cart == EntityId.None)
            {
                continue;
            }

            int share = (train.Hp / train.Wagons) + (i < train.Hp % train.Wagons ? 1 : 0);
            ref Combatant c = ref world.Combatants.Get(cart);
            c = c with { Hp = Math.Clamp(share, 1, max) };
            carts.Add(cart);
        }

        world.Factions.PartiesList[index] = party with { Train = train with { Carts = carts } };
    }

    // The field camp moved: the wagons go there.
    internal static void MoveCarts(Simulation sim, GameWorld world, PartyRecord party)
    {
        if (party.Train is not { } train || train.CartList.Count == 0 || party.CampTile < 0)
        {
            return;
        }

        int component = world.Pathfinder.Connectivity.GetComponent(party.CampTile);
        List<int> tiles = component == ConnectivityMap.NoComponent ? []
            : TravelRoute.FreeTilesAround(world, party.CampTile, component, train.CartList.Count + 1, sim.Content.Travel.PlaceRadiusTiles);
        for (int i = 0; i < train.CartList.Count && tiles.Count > 0; i++)
        {
            EntityId cart = train.CartList[i];
            if (CombatRules.IsAlive(sim, cart) && AgentMovement.TryPlan(sim, world, cart, tiles[Math.Min(i + 1, tiles.Count - 1)], 0, sprint: false, out Mover planned))
            {
                world.Movers.Get(cart) = planned;
            }
        }
    }

    // The army leaves the map (or the campaign ends): the wagons leave the field camp, their health goes back into the train's record.
    internal static void PackCarts(Simulation sim, GameWorld world, int index)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        if (party.Train is not { } train || train.CartList.Count == 0)
        {
            return;
        }

        int hp = 0;
        int wagons = 0;
        foreach (EntityId cart in train.CartList)
        {
            if (CombatRules.IsAlive(sim, cart) && world.Combatants.TryGet(cart, out Combatant c))
            {
                hp += c.Hp;
                wagons++;
            }

            if (sim.Entities.IsAlive(cart))
            {
                Projectiles.DropAimedAt(world, cart);
                sim.Entities.Destroy(cart);
            }
        }

        world.Factions.PartiesList[index] = party with { Train = train with { Hp = hp, Wagons = Math.Min(train.Wagons, wagons), Carts = [] } };
    }

    // A wagon of the field camp was destroyed (CombatRules, before its removal): its share of the food and the stock is lost with it. True when it was one.
    internal static bool OnCartKilled(Simulation sim, GameWorld world, EntityId entity)
    {
        if (IndexOfTrain(world) is not (>= 0 and var index))
        {
            return false;
        }

        PartyRecord party = world.Factions.PartiesList[index];
        WagonTrain train = party.Train!;
        if (!train.CartList.Contains(entity))
        {
            return false;
        }

        int before = Math.Max(1, train.Wagons);
        var left = new List<CaravanGoods>();
        foreach (CaravanGoods supply in party.SupplyList)
        {
            int lost = before <= 1 ? supply.Count : supply.Count / before;
            if (supply.Count > lost)
            {
                left.Add(supply with { Count = supply.Count - lost });
            }
        }

        Count(world, party.SupplyList, left, Economy.LedgerFlow.Lost);

        world.Factions.PartiesList[index] = party with
        {
            Supplies = left,
            Train = train with
            {
                Wagons = Math.Max(0, train.Wagons - 1),
                Hp = Math.Max(0, train.Hp - (train.Hp / before)),
                Lost = train.Lost + 1,
                Carts = [.. train.CartList.Where(c => c != entity)],
            },
        };
        world.AddCampaignEvent(sim.Tick, CampaignEventKind.WagonLost, party.Target, string.Empty, party.CampTile, before - 1);
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "A wagon of the campaign ({id}) is lost: {left} left",
            LogField.Of("id", party.Id), LogField.Of("left", before - 1));
        return true;
    }

    // Checks the wagons of a loaded game: every wagon in a field camp is a living fighter of the player of the train's unit. The first problem, or null.
    internal static string? CheckOnLoad(Simulation sim, PartyRecord party)
    {
        if (party.Train is not { } train || train.CartList.Count == 0)
        {
            return null;
        }

        GameWorld world = sim.World!;
        foreach (EntityId cart in train.CartList)
        {
            if (!sim.Entities.IsAlive(cart) || !world.Combatants.TryGet(cart, out Combatant c) || c.Faction != FactionIds.Player
                || !string.Equals(sim.Content.Get(c.Unit).Id, sim.Content.Campaign.Wagon?.Unit, StringComparison.Ordinal) || world.PartyMembers.Has(cart))
            {
                return $"the wagon {cart} of the campaign is no wagon of the player";
            }
        }

        return null;
    }

    // The residents of the campaign alive (they eat from its food).
    private static int Eaters(Simulation sim, GameWorld world, PartyRecord party)
    {
        int eaters = 0;
        foreach (EntityId member in RaidTactics.MembersOf(world, party.Id))
        {
            eaters += world.Residents.Has(member) && sim.Entities.IsAlive(member) ? 1 : 0;
        }

        return eaters;
    }

    // `units` of the siege stock leave the supplies: items of the stock in loading order, an item at its rate (the last one may be worth more than
    // what was owed).
    // Step 4, wave 4.12 (A3-09): the items of `first` (the platform's timber) go before the rest of the stock.
    private static List<CaravanGoods> Spend(Simulation sim, IReadOnlyList<CaravanGoods> supplies, int units, IReadOnlyList<string>? first = null)
    {
        var left = new List<CaravanGoods>(supplies);
        IReadOnlyList<StockItemDef> items = sim.Content.Campaign.Wagon!.StockItems;
        IEnumerable<StockItemDef> order = first is null ? items
            : items.Where(s => first.Contains(s.Item, StringComparer.Ordinal)).Concat(items.Where(s => !first.Contains(s.Item, StringComparer.Ordinal)));
        foreach (StockItemDef stock in order)
        {
            if (units <= 0 || !sim.Content.TryGetId(stock.Item, out DefId id))
            {
                continue;
            }

            int at = left.FindIndex(g => g.Item == id);
            if (at < 0)
            {
                continue;
            }

            int taken = Math.Min(left[at].Count, (units + stock.Units - 1) / stock.Units);
            units -= taken * stock.Units;
            left[at] = left[at] with { Count = left[at].Count - taken };
        }

        return [.. left.Where(g => g.Count > 0)];
    }

    // What left `before` for `after` goes into the economy's ledger as `flow` (item by item).
    private static void Count(GameWorld world, IReadOnlyList<CaravanGoods> before, IReadOnlyList<CaravanGoods> after, Economy.LedgerFlow flow)
    {
        foreach (CaravanGoods goods in before)
        {
            int still = 0;
            foreach (CaravanGoods kept in after)
            {
                still += kept.Item == goods.Item ? kept.Count : 0;
            }

            if (goods.Count > still)
            {
                world.Ledger.Add(flow, goods.Item, goods.Count - still);
            }
        }
    }

    // The first item that is food, in content order (the plunder's food).
    private static DefId? FirstFood(ContentCatalog content)
    {
        IReadOnlyList<IContentDef> defs = content.All;
        for (int d = 0; d < defs.Count; d++)
        {
            if (defs[d] is ItemDef { FoodValue: > 0 })
            {
                return new DefId(d + 1);
            }
        }

        return null;
    }

    // The index of the player's campaign while it has a train, or -1.
    private static int IndexOfTrain(GameWorld world)
    {
        List<PartyRecord> parties = world.Factions.PartiesList;
        for (int i = 0; i < parties.Count; i++)
        {
            if (parties[i].IsCampaign && parties[i].Train is not null)
            {
                return i;
            }
        }

        return -1;
    }

    private static long HourTicks(Simulation sim) => Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
}
