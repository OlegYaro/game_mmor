using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Logging;
using Core.Sim;

namespace Core.Economy;

/// <summary>One stock limit as the storage window shows it (<see cref="StockLimits.Capture"/>).</summary>
/// <param name="Index">Index in <see cref="LaborBalanceDef.StockLimits"/>.</param>
/// <param name="Def">The limit's data.</param>
/// <param name="Hold">The hold the player set (-1 no limit, 0 gather none); for food in days.</param>
/// <param name="Stored">The stock now: items in the storages, or food units.</param>
/// <param name="Target">The hold in the stock's units (items, or food units of the hold's days); -1 without a limit.</param>
public readonly record struct StockLimitView(int Index, StockLimitDef Def, int Hold, long Stored, long Target)
{
    /// <summary>True when the stock reached the hold: its gathering stops.</summary>
    public bool Reached => Target >= 0 && Stored >= Target;
}

/// <summary>
/// The stock limits "hold N" (wave 1b, ECO-003, CTRL-005, CTRL-006, CTRL-022; replaces the on/off gathering toggles of P-77;
/// step 2 wave 2.3в, CUT-01: the one production knob, one number per good): for every limit of
/// <see cref="LaborBalanceDef.StockLimits"/> the player sets a hold (<see cref="SetStockLimitCommand"/>); while the stock of its
/// items in the storages is at least the hold, nobody starts or continues gathering, farming or mining them,
/// no workshop makes them (<see cref="Missing"/>), and their people do hands work instead (<see cref="Jobs.JobRules"/>). A food
/// limit is days of the settlement's food need. The holds are state (<see cref="GameWorld.StockHolds"/>); everything else is
/// read-only rules.
/// </summary>
public static class StockLimits
{
    /// <summary>The holds of a new game (the data's defaults, in data order).</summary>
    public static int[] DefaultHolds(ContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return content.Labor.StockLimits.Select(l => l.Hold).ToArray();
    }

    /// <summary>The index of the stock limit that counts <paramref name="item"/>, or -1 when no limit does.</summary>
    public static int IndexOf(ContentCatalog content, DefId item)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (item.Value < 1 || item.Value > content.Count)
        {
            return -1;
        }

        string id = content.Get(item).Id;
        IReadOnlyList<StockLimitDef> limits = content.Labor.StockLimits;
        for (int i = 0; i < limits.Count; i++)
        {
            foreach (string listed in limits[i].Items)
            {
                if (string.Equals(listed, id, StringComparison.Ordinal))
                {
                    return i;
                }
            }
        }

        return -1;
    }

    /// <summary>
    /// The stock of limit <paramref name="index"/> now: its items in every available storage of the player; for a food limit their
    /// food units.
    /// </summary>
    public static long Stored(Simulation sim, int index)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        StockLimitDef def = sim.Content.Labor.StockLimits[index];
        long stock = 0;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (buildings[i].Settlement != Building.PlayerSettlement || !Construction.IsAvailableStorage(world, owners[i], buildings[i])
                || !Construction.IsStorage(Construction.DefOf(sim.Content, buildings[i])))
            {
                continue;
            }

            foreach (ItemSlot slot in world.Inventories.Get(owners[i]).Backpack)
            {
                stock += slot.IsEmpty ? 0 : Units(sim.Content, def, slot.Item, slot.Count, index);
            }
        }

        return stock;
    }

    /// <summary>
    /// The hold of limit <paramref name="index"/> in the stock's units: the hold for an item limit — raised by what the sites waiting
    /// for their materials still lack of its items (step 3a, A1-03, <see cref="Blueprints.Shortfall"/>: the sawmill does not stop at
    /// its hold while the town hall waits for its boards) —, the hold's days times the settlement's daily food need (at least one
    /// eater's) for a food limit; -1 without a limit.
    /// </summary>
    public static long Target(Simulation sim, int index)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int hold = HoldOf(sim, index);
        if (hold < 0)
        {
            return -1;
        }

        StockLimitDef def = sim.Content.Labor.StockLimits[index];
        if (!def.IsFoodDays)
        {
            return hold + Blueprints.Shortfall(sim, index);
        }

        long need = Math.Max(FoodSupply.DailyNeed(sim), sim.Content.Economy.FoodPerResidentPerDay);
        return hold * need;
    }

    /// <summary>The hold the player set for limit <paramref name="index"/> (the data's default without a world).</summary>
    public static int HoldOf(Simulation sim, int index)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && index < world.StockHolds.Count ? world.StockHolds[index] : sim.Content.Labor.StockLimits[index].Hold;
    }

    /// <summary>
    /// How many units the stock of <paramref name="item"/>'s limit still lacks to reach its hold (items, or food units for a food
    /// limit): the target minus the stock (<see cref="Stored"/>) minus the loads of the limit's items on their way to a storage
    /// (<see cref="OnTheWay"/>), so the workshops of a good never overshoot its hold by the loads their workers carry. 0 or less
    /// once the hold is reached; <see cref="long.MaxValue"/> when no limit counts the item or its limit is "no limit".
    /// </summary>
    public static long Missing(Simulation sim, DefId item)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int index = IndexOf(sim.Content, item);
        long target = index < 0 ? -1 : Target(sim, index);
        return target < 0 ? long.MaxValue : target - Stored(sim, index) - OnTheWay(sim, index);
    }

    /// <summary>
    /// The units of limit <paramref name="index"/> in loads on their way to a storage: being delivered, held by a craft worker
    /// while it runs the next cycle (an input carried to a workshop is not stock), or on an outpost's cart (step 2 wave 2.4б:
    /// they left the outpost's stock and are not in a main storage yet, <see cref="OutpostCarts"/>).
    /// </summary>
    public static long OnTheWay(Simulation sim, int index)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        StockLimitDef def = sim.Content.Labor.StockLimits[index];
        long units = 0;
        foreach (ResidentJob job in world.Jobs.Values)
        {
            if (job.CarryCount > 0 && (job.Kind == JobKind.Deliver || job is { Kind: JobKind.Craft, Phase: JobPhase.Working }))
            {
                units += Units(sim.Content, def, job.CarryItem, job.CarryCount, index);
            }
        }

        foreach (OutpostCart cart in world.Carts)
        {
            foreach (ItemSlot slot in cart.Load)
            {
                units += Units(sim.Content, def, slot.Item, slot.Count, index);
            }
        }

        return units;
    }

    /// <summary>The units <paramref name="count"/> of <paramref name="item"/> add to its limit: items, or food units for a food limit (0 without a limit).</summary>
    public static long UnitsOf(ContentCatalog content, DefId item, int count)
    {
        ArgumentNullException.ThrowIfNull(content);
        int index = IndexOf(content, item);
        return index < 0 ? 0 : Units(content, content.Labor.StockLimits[index], item, count, index);
    }

    /// <summary>
    /// True while the settlement still wants <paramref name="item"/>: no limit counts it, the limit is "no limit", or its stock
    /// is below the hold. Gathering, farming and mining of an item that is not wanted neither starts nor goes on, and no
    /// workshop makes it.
    /// </summary>
    public static bool IsWanted(Simulation sim, DefId item)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int index = IndexOf(sim.Content, item);
        if (index < 0)
        {
            return true;
        }

        long target = Target(sim, index);
        return target < 0 || Stored(sim, index) < target;
    }

    /// <summary>
    /// True while the food stock is below the food limit (the limit whose unit is days of food, or, without one, while any
    /// food item is wanted): laborers then help on the fields and gather berries (wave 1b, К12).
    /// </summary>
    public static bool IsFoodShort(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        IReadOnlyList<StockLimitDef> limits = sim.Content.Labor.StockLimits;
        for (int i = 0; i < limits.Count; i++)
        {
            if (limits[i].IsFoodDays)
            {
                long target = Target(sim, i);
                return target < 0 || Stored(sim, i) < target;
            }
        }

        return false;
    }

    /// <summary>
    /// How full limit <paramref name="index"/> is, in thousandths of its hold (0 for an empty stock, 1000 and more at the
    /// hold); <see cref="int.MaxValue"/> for a hold of 0, 500 for "no limit" (it never asks for people first).
    /// </summary>
    public static int FillPermille(Simulation sim, int index)
    {
        long target = Target(sim, index);
        if (target < 0)
        {
            return 500;
        }

        return target == 0 ? int.MaxValue : (int)Math.Min(int.MaxValue - 1, Stored(sim, index) * 1000 / target);
    }

    /// <summary>Every limit as the storage window shows it.</summary>
    public static IReadOnlyList<StockLimitView> Capture(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        IReadOnlyList<StockLimitDef> limits = sim.Content.Labor.StockLimits;
        var views = new StockLimitView[limits.Count];
        for (int i = 0; i < limits.Count; i++)
        {
            views[i] = new StockLimitView(i, limits[i], HoldOf(sim, i), Stored(sim, i), Target(sim, i));
        }

        return views;
    }

    /// <summary>
    /// Executes <see cref="SetStockLimitCommand"/>: the hold of limit <paramref name="limitId"/> becomes <paramref name="hold"/>
    /// (-1 no limit, 0 make none, up to the limit's <see cref="StockLimitDef.Max"/>). When the stock now reaches it, every job
    /// gathering its items ends at once: a worker with a load delivers it, one without looks for other work; otherwise the idle
    /// crews of the workshops that make its goods look for work at once. Ignored (logged) without a world, for an unknown limit
    /// or a hold out of range.
    /// </summary>
    public static void OrderSet(Simulation sim, string limitId, int hold)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int index = sim.Content.Labor.LimitIndexOf(limitId ?? string.Empty);
        if (sim.World is not { } world || index < 0)
        {
            Log(sim, LogLevel.Warning, $"{SetStockLimitCommand.KindName} ignored: '{limitId}' is not a stock limit");
            return;
        }

        if (hold < LaborBalanceDef.Unlimited || hold > sim.Content.Labor.StockLimits[index].Max)
        {
            Log(sim, LogLevel.Warning, $"{SetStockLimitCommand.KindName} ignored: hold {hold} of '{limitId}' is not -1 or 0..{sim.Content.Labor.StockLimits[index].Max}");
            return;
        }

        Apply(sim, world, index, hold);

        // Step 3a, wave 3а.6 (UX-09): a hold set by hand is the player's; the steward leaves it alone until he unpins it.
        StewardRules.Pin(world, index, on: true);
        Log(sim, LogLevel.Info, $"stock limit {limitId}: hold {(hold < 0 ? "no limit" : hold.ToString(System.Globalization.CultureInfo.InvariantCulture))}");
    }

    /// <summary>
    /// Sets the hold of limit <paramref name="index"/> to <paramref name="hold"/> (checked by the caller) as <see cref="OrderSet"/> does, without a
    /// pin: when the stock now reaches it, every job gathering its items ends at once; otherwise the idle crews of the workshops that make its
    /// goods look for work at once. The steward sets its holds through here (step 3a, wave 3а.6).
    /// </summary>
    internal static void Apply(Simulation sim, GameWorld world, int index, int hold)
    {
        StockLimitDef def = sim.Content.Labor.StockLimits[index];
        world.SetHold(index, hold);
        if (Target(sim, index) >= 0 && Stored(sim, index) >= Target(sim, index))
        {
            foreach (string item in def.Items)
            {
                if (sim.Content.TryGetId(item, out DefId id))
                {
                    Jobs.JobRules.StopGathering(sim, world, id);
                }
            }
        }
        else
        {
            // Step 2 wave 2.3в: the hold is the workshops' only order; the idle crews of those that make its goods look for work at once.
            foreach (EntityId workshop in world.Workshops.Entities)
            {
                if (sim.Content.Get(world.Workshops.Get(workshop).Recipe) is RecipeDef recipe && IndexOf(sim.Content, WorkshopRules.OutputOf(sim.Content, recipe)) == index)
                {
                    Jobs.JobRules.WakeCrew(sim, world, workshop);
                }
            }
        }
    }

    /// <summary>
    /// Loads the saved holds (<see cref="WorldState.Labor"/>): one hold per limit of the data (-1 or 0..max), or none for the
    /// data's defaults; the treasury at least 0.
    /// </summary>
    /// <exception cref="ArgumentException">A count or a value does not fit the data.</exception>
    internal static void Restore(Simulation sim, WorldState state)
    {
        GameWorld world = sim.World!;
        LaborBalanceDef labor = sim.Content.Labor;
        LaborState saved = state.Labor ?? LaborState.Empty;
        IReadOnlyList<int> holds = saved.Holds.Count == 0 ? DefaultHolds(sim.Content) : saved.Holds;
        if (holds.Count != labor.StockLimits.Count || saved.Treasury < 0)
        {
            throw new ArgumentException(
                $"The settlement has {holds.Count} stock limits, the data {labor.StockLimits.Count}; treasury {saved.Treasury}.", nameof(state));
        }

        for (int i = 0; i < holds.Count; i++)
        {
            if (holds[i] < LaborBalanceDef.Unlimited || holds[i] > labor.StockLimits[i].Max)
            {
                throw new ArgumentException($"Hold {holds[i]} of stock limit '{labor.StockLimits[i].Id}' is out of range.", nameof(state));
            }
        }

        world.SetHolds(holds);
        world.Treasury = saved.Treasury;
    }

    // Units of `count` of `item` for limit `def` (index `index`): items of the limit count, food counts in food units.
    private static long Units(ContentCatalog content, StockLimitDef def, DefId item, int count, int index)
    {
        if (IndexOf(content, item) != index)
        {
            return 0;
        }

        return def.IsFoodDays ? (long)content.Get<ItemDef>(item).FoodValue * count : count;
    }

    private static void Log(Simulation sim, LogLevel level, string message) =>
        sim.Log.Write(sim.Tick, level, EconomyRules.LogCategory, "{message}", LogField.Of("message", message));
}
