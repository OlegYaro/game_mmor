using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Residents;
using Core.Sim;

namespace Core.Economy;

/// <summary>How a top bar slot stands: normal, low (amber, "!") or none left (red, "!").</summary>
public enum StockLevel : byte
{
    /// <summary>Enough, or nothing to warn about.</summary>
    Normal = 0,

    /// <summary>Food lasts fewer than <see cref="EconomyBalanceDef.LowFoodDays"/>, or the trend empties the slot in fewer than <see cref="EconomyBalanceDef.LowStockDays"/>.</summary>
    Low = 1,

    /// <summary>Nothing left (0 days of food, 0 items).</summary>
    None = 2,
}

/// <summary>One item of a slot: how many the hero carries, how many are available in all and its trend.</summary>
/// <param name="Item">The item.</param>
/// <param name="Id">The item's content id.</param>
/// <param name="Backpack">Items in the hero's backpack.</param>
/// <param name="Total">Items available for building (<see cref="Construction.CountAvailable"/>: backpack plus available storages).</param>
/// <param name="DetailOnly">Listed in the slot's breakdown but not counted in its number (<see cref="ItemDef.UiDetailOnly"/>).</param>
/// <param name="Trend">The item's daily trend.</param>
public readonly record struct ItemStock(DefId Item, string Id, int Backpack, int Total, bool DetailOnly, ItemTrend Trend)
{
    /// <summary>Items in the available storages.</summary>
    public int Storages => Total - Backpack;
}

/// <summary>One slot of the top bar.</summary>
/// <param name="Id">Group id (<see cref="ItemUiGroups"/>).</param>
/// <param name="Value">The slot's number: days of food for the food slot (-1 when nobody eats), else the sum of the counted items.</param>
/// <param name="Trend">Daily trend of the counted items; food in food units.</param>
/// <param name="DaysToEmpty">Days until the trend empties the slot, or -1 when the trend does not fall (or is unknown).</param>
/// <param name="Level">Warning level.</param>
/// <param name="Items">Every item of the group, in content order.</param>
public sealed record ResourceGroup(string Id, long Value, ItemTrend Trend, long DaysToEmpty, StockLevel Level, IReadOnlyList<ItemStock> Items);

/// <summary>Residents for the top bar.</summary>
/// <param name="Count">Residents.</param>
/// <param name="Places">Places in houses (residents with a home plus the free places).</param>
/// <param name="FreePlaces">Free places in houses.</param>
/// <param name="Idle">Residents waiting for work.</param>
public readonly record struct ResidentCounts(int Count, int Places, int FreePlaces, int Idle);

/// <summary>
/// Read-only picture of the settlement's stock for the top bar and the storage window (FR-UI-01, FR-ECO-01,
/// docs/research/resource-bar.md variant A): one <see cref="ResourceGroup"/> per <see cref="ItemUiGroups.All"/> group (and
/// <see cref="ItemUiGroups.Other"/> when an item names none), the food supply and the residents. Computed from the state and
/// <see cref="GameWorld.Trend"/> on demand; it changes nothing. Thresholds come from <see cref="EconomyBalanceDef"/>.
/// </summary>
public sealed class ResourceOverview
{
    private readonly Dictionary<string, ResourceGroup> _byId;

    private ResourceOverview(IReadOnlyList<ResourceGroup> groups, long foodStored, long foodNeed, int taxPerDay, ResidentCounts residents, int trendDays)
    {
        Groups = groups;
        FoodStored = foodStored;
        FoodNeed = foodNeed;
        TaxPerDay = taxPerDay;
        Residents = residents;
        TrendDays = trendDays;
        _byId = new Dictionary<string, ResourceGroup>(groups.Count, StringComparer.Ordinal);
        foreach (ResourceGroup group in groups)
        {
            _byId[group.Id] = group;
        }
    }

    /// <summary>The slots in <see cref="ItemUiGroups.All"/> order, then <see cref="ItemUiGroups.Other"/> when there are such items.</summary>
    public IReadOnlyList<ResourceGroup> Groups { get; }

    /// <summary>Food units in the available storages (<see cref="FoodSupply.Stored"/>).</summary>
    public long FoodStored { get; }

    /// <summary>Food units eaten per day (<see cref="FoodSupply.DailyNeed"/>).</summary>
    public long FoodNeed { get; }

    /// <summary>Gold the tax brings per day (<see cref="FoodSupply.TaxPerDay"/>).</summary>
    public int TaxPerDay { get; }

    /// <summary>Residents and places.</summary>
    public ResidentCounts Residents { get; }

    /// <summary>Completed days the trends cover (0: not known yet).</summary>
    public int TrendDays { get; }

    /// <summary>The slot of <paramref name="group"/>, or null.</summary>
    public ResourceGroup? Group(string group) => _byId.GetValueOrDefault(group);

    /// <summary>The daily trend of <paramref name="item"/> over <see cref="EconomyBalanceDef.TrendWindowDays"/>; unknown without a world.</summary>
    public static ItemTrend TrendOf(Simulation sim, DefId item)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world ? world.Trend.Get(item, sim.Content.Economy.TrendWindowDays) : default;
    }

    /// <summary>Takes the picture of <paramref name="sim"/> now.</summary>
    public static ResourceOverview Capture(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ContentCatalog content = sim.Content;
        EconomyBalanceDef balance = content.Economy;
        GameWorld? world = sim.World;
        Inventory backpack = default;
        bool hasBackpack = world is not null && world.HeroEntity != EntityId.None && world.Inventories.TryGet(world.HeroEntity, out backpack);

        int groupCount = ItemUiGroups.All.Count + 1;
        var items = new List<ItemStock>[groupCount];
        for (int g = 0; g < groupCount; g++)
        {
            items[g] = [];
        }

        var foodTrend = default(ItemTrend);
        foreach (ItemDef def in content.Items)
        {
            if (!content.TryGetId(def.Id, out DefId id))
            {
                continue;
            }

            ItemTrend trend = TrendOf(sim, id);
            int carried = hasBackpack ? backpack.Count(id) : 0;
            // Wave 1b (ECO-012): gold is the treasury's, never a stored item.
            int total = world is null ? 0 : Treasury.IsGold(content, id) ? world.Treasury : Construction.CountAvailable(sim, id);
            items[ItemUiGroups.IndexOf(def.UiGroup)].Add(new ItemStock(id, def.Id, carried, total, def.UiDetailOnly, trend));
            if (def.FoodValue > 0)
            {
                foodTrend = foodTrend.Plus(trend.Times(def.FoodValue));
            }
        }

        long need = FoodSupply.DailyNeed(sim);
        long stored = FoodSupply.Stored(sim);
        var groups = new List<ResourceGroup>(groupCount);
        for (int g = 0; g < groupCount; g++)
        {
            string id = g < ItemUiGroups.All.Count ? ItemUiGroups.All[g] : ItemUiGroups.Other;
            if (g == ItemUiGroups.All.Count && items[g].Count == 0)
            {
                continue;
            }

            groups.Add(id == ItemUiGroups.Food
                ? FoodGroup(items[g], foodTrend, stored, need, balance)
                : StockGroup(id, items[g], balance));
        }

        int trendDays = world?.Trend.CompletedDays(balance.TrendWindowDays) ?? 0;
        return new ResourceOverview(groups, stored, need, FoodSupply.TaxPerDay(sim), CountResidents(sim), trendDays);
    }

    /// <summary>Days until a stock of <paramref name="value"/> runs out at <paramref name="trend"/>, or -1 when it does not fall.</summary>
    public static long DaysToEmpty(long value, ItemTrend trend)
    {
        long net = trend.NetPerDay;
        return trend.Known && net < 0 ? Math.Max(0, value) / -net : -1;
    }

    private static ResourceGroup FoodGroup(List<ItemStock> items, ItemTrend trend, long stored, long need, EconomyBalanceDef balance)
    {
        long days = need == 0 ? -1 : stored / need;
        StockLevel level = days switch
        {
            < 0 => StockLevel.Normal,
            0 => StockLevel.None,
            _ when days < balance.LowFoodDays => StockLevel.Low,
            _ => StockLevel.Normal,
        };
        return new ResourceGroup(ItemUiGroups.Food, days, trend, DaysToEmpty(stored, trend), level, items);
    }

    private static ResourceGroup StockGroup(string id, List<ItemStock> items, EconomyBalanceDef balance)
    {
        long value = 0;
        var trend = default(ItemTrend);
        foreach (ItemStock item in items)
        {
            if (!item.DetailOnly)
            {
                value += item.Total;
                trend = trend.Plus(item.Trend);
            }
        }

        long empty = DaysToEmpty(value, trend);
        StockLevel level = value == 0 ? StockLevel.None : empty >= 0 && empty < balance.LowStockDays ? StockLevel.Low : StockLevel.Normal;
        return new ResourceGroup(id, value, trend, empty, level, items);
    }

    private static ResidentCounts CountResidents(Simulation sim)
    {
        if (sim.World is not { } world)
        {
            return default;
        }

        // Step 4, wave 4.5 (A3-22): the servicemen of the levy are no residents of the town.
        bool levy = world.Levy.Servicemen.Count > 0;
        int housed = 0;
        int idle = 0;
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (levy && world.Levy.IsServiceman(owners[i]))
            {
                continue;
            }

            housed += residents[i].Home != EntityId.None ? 1 : 0;
            idle += residents[i].State == ResidentState.Idle ? 1 : 0;
        }

        int free = Housing.TotalFreePlaces(sim);
        return new ResidentCounts(Construction.SettlementPopulation(sim), housed + free, free, idle);
    }
}
