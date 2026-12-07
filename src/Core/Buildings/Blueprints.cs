using Core.Content;
using Core.Determinism;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Logging;
using Core.Sim;

namespace Core.Buildings;

/// <summary>
/// A site waiting to start (step 3a «Стройка без отказов», A1-03, A1-16; <see cref="Blueprints"/>): a building of the player under
/// construction whose countdown waits for its materials, for the trees and rocks under it to be cleared, or for both.
/// </summary>
/// <param name="Building">The site: a building of the player in <see cref="BuildingState.Constructing"/> (level 1).</param>
/// <param name="Paid">What the site holds of its level-1 cost, per cost entry in the data's order (0 up to the entry's count).</param>
/// <param name="Ring">
/// Step 3a, wave 3а.5 (A1-27): the wall ring the site belongs to (<see cref="Rings"/>, from 1; the sites of one ring share it), 0 for a
/// site placed alone. A ring counts as one blueprint against <see cref="ConstructionBalanceDef.BlueprintLimit"/>.
/// </param>
public sealed record Blueprint(EntityId Building, IReadOnlyList<int> Paid, int Ring = 0)
{
    /// <summary>Writes the site, what it holds and its ring for the state hash.</summary>
    internal void WriteState(StateWriter writer)
    {
        Building.WriteState(writer);
        writer.WriteInt32(Paid.Count);
        foreach (int paid in Paid)
        {
            writer.WriteInt32(paid);
        }

        writer.WriteInt32(Ring);
    }
}

/// <summary>What a waiting site waits for (the game's card, ghost and queue list; <see cref="Blueprints.Queue"/>).</summary>
/// <param name="Building">The site.</param>
/// <param name="Position">Its place in the queue, from 1 (the order it takes the materials in).</param>
/// <param name="Clearing">Trees, rocks and bushes still under it (<see cref="Clearing"/>).</param>
/// <param name="Missing">The materials it still lacks, in cost order; empty once it holds them all.</param>
public readonly record struct BlueprintStatus(EntityId Building, int Position, int Clearing, IReadOnlyList<ItemAmountDef> Missing)
{
    /// <summary>True while it lacks materials (a blueprint in the sense of <see cref="ConstructionBalanceDef.BlueprintLimit"/>).</summary>
    public bool WaitsForMaterials => Missing.Count > 0;
}

/// <summary>
/// Step 3a «Стройка без отказов» (A1-03 «Чертежи впрок», A1-16 «Ставь прямо на лес»): the queue of sites that wait before their
/// construction starts (<see cref="GameWorld.BlueprintQueue"/>, saved and hashed).
/// </summary>
/// <remarks>
/// <para>A placement order (<see cref="Construction.CheckOrder"/>) no longer fails for want of materials or for the trees under it.
/// When the materials are there they are paid at once as before; when they are not, the site is a blueprint that holds nothing yet.
/// Every tick (the construction system, before the countdown) the sites take what they lack in queue order: the first one takes all
/// it can of an item before the next sees any (the hero's backpack first, then the storages in entity order, gold from the
/// treasury; booked as spent). A site starts its countdown in the tick it holds its whole cost and nothing clearable is left under it
/// (<see cref="Clearing"/>); then it leaves the queue and is an ordinary construction (the builders help, it finishes as before).</para>
/// <para>The materials a blueprint still lacks raise the hold "держать" of their stock limits (<see cref="StockLimits.Target"/>), so the
/// gatherers and the workshops make them although the stock stands at its hold. A cancelled waiting site gives back everything it
/// holds, whatever <see cref="ConstructionBalanceDef.CancelRefundPermille"/> says (the cancel of a blueprint is free).</para>
/// <para>The integer model is simple on purpose: no reservation of the stock, no carrying; the material moves from the storages to
/// the site when it is there, in queue order.</para>
/// </remarks>
public static class Blueprints
{
    /// <summary>The waiting site <paramref name="building"/>, or null when it is none.</summary>
    public static Blueprint? Of(GameWorld world, EntityId building)
    {
        ArgumentNullException.ThrowIfNull(world);
        int index = IndexOf(world, building);
        return index < 0 ? null : world.BlueprintList[index];
    }

    /// <summary>True while <paramref name="building"/> is a site waiting to start (its countdown does not run, nobody helps there).</summary>
    public static bool IsWaiting(GameWorld world, EntityId building)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.BlueprintList.Count != 0 && IndexOf(world, building) >= 0;
    }

    /// <summary>
    /// The waiting sites that still lack materials: what <see cref="ConstructionBalanceDef.BlueprintLimit"/> counts. Step 3a, wave 3а.5
    /// (A1-27): the sites of one wall ring count once together (a ring is one blueprint of many sites).
    /// </summary>
    public static int WaitingForMaterials(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || world.BlueprintList.Count == 0)
        {
            return 0;
        }

        int count = 0;
        List<int>? rings = null;
        foreach (Blueprint blueprint in world.BlueprintList)
        {
            if (IsPaid(CostOf(sim.Content, world, blueprint), blueprint.Paid))
            {
                continue;
            }

            if (blueprint.Ring == 0)
            {
                count++;
            }
            else if (!(rings ??= []).Contains(blueprint.Ring))
            {
                rings.Add(blueprint.Ring);
                count++;
            }
        }

        return count;
    }

    /// <summary>Step 3a, wave 3а.5 (A1-27): the ring of the waiting site <paramref name="building"/>, 0 when it is none or not in a ring.</summary>
    public static int RingOf(GameWorld world, EntityId building)
    {
        ArgumentNullException.ThrowIfNull(world);
        int index = IndexOf(world, building);
        return index < 0 ? 0 : world.BlueprintList[index].Ring;
    }

    /// <summary>Step 3a, wave 3а.5 (A1-27): the waiting sites of ring <paramref name="ring"/> in queue order (empty for 0).</summary>
    public static IReadOnlyList<EntityId> SitesOfRing(GameWorld world, int ring)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (ring <= 0)
        {
            return [];
        }

        var sites = new List<EntityId>();
        foreach (Blueprint blueprint in world.BlueprintList)
        {
            if (blueprint.Ring == ring)
            {
                sites.Add(blueprint.Building);
            }
        }

        return sites;
    }

    /// <summary>Step 3a, wave 3а.5: the number a new ring takes — one above the highest ring in the queue (the rings that left it are done).</summary>
    internal static int NextRing(GameWorld world)
    {
        int max = 0;
        foreach (Blueprint blueprint in world.BlueprintList)
        {
            max = Math.Max(max, blueprint.Ring);
        }

        return max + 1;
    }

    /// <summary>The materials <paramref name="blueprint"/> still lacks, in cost order (items with nothing missing left out).</summary>
    public static IReadOnlyList<ItemAmountDef> MissingOf(ContentCatalog content, GameWorld world, Blueprint blueprint)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(blueprint);
        IReadOnlyList<ItemAmountDef> cost = CostOf(content, world, blueprint);
        var missing = new List<ItemAmountDef>();
        for (int i = 0; i < cost.Count; i++)
        {
            if (cost[i].Count > blueprint.Paid[i])
            {
                missing.Add(new ItemAmountDef(cost[i].Item, cost[i].Count - blueprint.Paid[i]));
            }
        }

        return missing;
    }

    /// <summary>The trees, rocks and bushes still under the footprint of <paramref name="building"/> (<see cref="Clearing.IsClearable"/>).</summary>
    public static int ClearingLeft(ContentCatalog content, GameWorld world, Building building)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(world);
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(content, building), building.Rotation);
        return Clearing.CountUnder(world, building.X, building.Y, width, height);
    }

    /// <summary>
    /// The units of stock limit <paramref name="index"/> the waiting sites still lack (items of an item limit; 0 for a food limit):
    /// what <see cref="StockLimits.Target"/> adds to the hold.
    /// </summary>
    public static long Shortfall(Simulation sim, int index)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || world.BlueprintList.Count == 0 || sim.Content.Labor.StockLimits[index].IsFoodDays)
        {
            return 0;
        }

        long units = 0;
        foreach (Blueprint blueprint in world.BlueprintList)
        {
            IReadOnlyList<ItemAmountDef> cost = CostOf(sim.Content, world, blueprint);
            for (int i = 0; i < cost.Count; i++)
            {
                int missing = cost[i].Count - blueprint.Paid[i];
                if (missing > 0 && sim.Content.TryGetId(cost[i].Item, out DefId item) && StockLimits.IndexOf(sim.Content, item) == index)
                {
                    units += missing;
                }
            }
        }

        return units;
    }

    /// <summary>Every waiting site in queue order with what it waits for (the game's queue list).</summary>
    public static IReadOnlyList<BlueprintStatus> Queue(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return [];
        }

        var queue = new List<BlueprintStatus>(world.BlueprintList.Count);
        for (int i = 0; i < world.BlueprintList.Count; i++)
        {
            queue.Add(StatusAt(sim.Content, world, i));
        }

        return queue;
    }

    /// <summary>What the site <paramref name="building"/> waits for, or null when it waits for nothing (not a waiting site).</summary>
    public static BlueprintStatus? StatusOf(Simulation sim, EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return null;
        }

        int index = IndexOf(world, building);
        return index < 0 ? null : StatusAt(sim.Content, world, index);
    }

    /// <summary>The paid items of <paramref name="blueprint"/> (what a cancel gives back), in cost order, items with nothing paid left out.</summary>
    public static IReadOnlyList<ItemAmountDef> PaidItems(BuildingDef def, Blueprint blueprint)
    {
        ArgumentNullException.ThrowIfNull(def);
        ArgumentNullException.ThrowIfNull(blueprint);
        IReadOnlyList<ItemAmountDef> cost = def.Levels[0].Cost;
        var paid = new List<ItemAmountDef>();
        for (int i = 0; i < cost.Count; i++)
        {
            if (blueprint.Paid[i] > 0)
            {
                paid.Add(new ItemAmountDef(cost[i].Item, blueprint.Paid[i]));
            }
        }

        return paid;
    }

    /// <summary>Queues the new site <paramref name="building"/> holding <paramref name="paid"/> of its cost.</summary>
    internal static void Add(GameWorld world, EntityId building, IReadOnlyList<int> paid, int ring = 0) => world.BlueprintList.Add(new Blueprint(building, paid, ring));

    /// <summary>Takes <paramref name="building"/> out of the queue (cancelled or removed); returns its entry, or null when it was none.</summary>
    internal static Blueprint? Remove(GameWorld world, EntityId building)
    {
        int index = IndexOf(world, building);
        if (index < 0)
        {
            return null;
        }

        Blueprint blueprint = world.BlueprintList[index];
        world.BlueprintList.RemoveAt(index);
        return blueprint;
    }

    /// <summary>
    /// The queue's tick (the construction system, before the countdown): every site takes what it lacks in queue order, and a site
    /// that holds its whole cost with nothing clearable under it leaves the queue: its construction starts. A site that is no longer
    /// a construction of the player leaves it too.
    /// </summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        List<Blueprint> list = world.BlueprintList;

        // Step 3a, wave 3а.5: an item that ran short for one site is short for the later ones of this tick too (a ring queues many sites).
        List<DefId>? exhausted = null;
        for (int i = 0; i < list.Count; i++)
        {
            Blueprint blueprint = list[i];
            if (!world.Buildings.TryGet(blueprint.Building, out Building building) || building.State != BuildingState.Constructing
                || building.Settlement != Building.PlayerSettlement)
            {
                list.RemoveAt(i--);
                continue;
            }

            IReadOnlyList<ItemAmountDef> cost = Construction.FirstCost(sim.Content, building);
            int[]? paid = null;
            for (int k = 0; k < cost.Count; k++)
            {
                int missing = cost[k].Count - blueprint.Paid[k];
                if (missing <= 0 || !sim.Content.TryGetId(cost[k].Item, out DefId item) || (exhausted?.Contains(item) ?? false))
                {
                    continue;
                }

                int taken = Take(sim, world, item, missing);
                if (taken < missing)
                {
                    (exhausted ??= []).Add(item);
                }

                if (taken > 0)
                {
                    paid ??= [.. blueprint.Paid];
                    paid[k] += taken;
                }
            }

            if (paid is not null)
            {
                blueprint = blueprint with { Paid = paid };
                list[i] = blueprint;
            }

            if (IsPaid(cost, blueprint.Paid) && ClearingLeft(sim.Content, world, building) == 0)
            {
                list.RemoveAt(i--);
                sim.Log.Write(sim.Tick, LogLevel.Info, BuildingRules.LogCategory, "{building} at {x},{y}: the site is ready, construction starts",
                    LogField.Of("building", blueprint.Building.ToString()), LogField.Of("x", building.X), LogField.Of("y", building.Y));
            }
        }
    }

    /// <summary>Loads the saved queue after the buildings: every entry a construction of the player, once, holding 0..cost per entry.</summary>
    /// <exception cref="ArgumentException">An entry is inconsistent.</exception>
    internal static void Restore(Simulation sim, WorldState state)
    {
        GameWorld world = sim.World!;
        foreach (Blueprint? blueprint in state.Blueprints ?? [])
        {
            ArgumentNullException.ThrowIfNull(blueprint, nameof(state));
            string? problem = Check(sim, world, blueprint);
            if (problem is not null)
            {
                throw new ArgumentException($"Blueprint of {blueprint.Building} is invalid: {problem}.", nameof(state));
            }

            world.BlueprintList.Add(blueprint with { Paid = blueprint.Paid.ToArray() });
        }
    }

    private static string? Check(Simulation sim, GameWorld world, Blueprint blueprint)
    {
        if (blueprint.Paid is null)
        {
            return "no paid list";
        }

        if (!sim.Entities.IsAlive(blueprint.Building) || !world.Buildings.TryGet(blueprint.Building, out Building building))
        {
            return "not a building";
        }

        if (building.Settlement != Building.PlayerSettlement || building.State != BuildingState.Constructing)
        {
            return "not a construction of the player";
        }

        if (IndexOf(world, blueprint.Building) >= 0)
        {
            return "queued twice";
        }

        if (blueprint.Ring < 0)
        {
            return $"ring {blueprint.Ring}";
        }

        IReadOnlyList<ItemAmountDef> cost = Construction.FirstCost(sim.Content, building);
        if (blueprint.Paid.Count != cost.Count)
        {
            return $"{blueprint.Paid.Count} paid entries for a cost of {cost.Count}";
        }

        for (int i = 0; i < cost.Count; i++)
        {
            if (blueprint.Paid[i] < 0 || blueprint.Paid[i] > cost[i].Count)
            {
                return $"{blueprint.Paid[i]} of {cost[i].Count} {cost[i].Item} paid";
            }
        }

        return null;
    }

    // Takes up to `max` of `item` for a site: gold out of the treasury, anything else out of the hero's backpack and then the
    // available storages in entity order (like BuildingRules.Spend); booked as spent. Returns how many were taken.
    private static int Take(Simulation sim, GameWorld world, DefId item, int max)
    {
        if (Treasury.IsGold(sim.Content, item))
        {
            int gold = Math.Min(max, world.Treasury);
            if (gold > 0)
            {
                Treasury.Pay(sim, gold);
            }

            return gold;
        }

        int taken = 0;
        EntityId hero = world.HeroEntity;
        if (hero != EntityId.None && world.Inventories.Has(hero))
        {
            ref Inventory backpack = ref world.Inventories.Get(hero);
            backpack = backpack.Remove(item, max, out int removed);
            taken += removed;
        }

        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        for (int i = 0; i < owners.Length && taken < max; i++)
        {
            taken += Storages.Withdraw(sim, owners[i], item, max - taken);
        }

        if (taken > 0)
        {
            world.Ledger.Add(LedgerFlow.Spent, item, taken);
        }

        return taken;
    }

    private static BlueprintStatus StatusAt(ContentCatalog content, GameWorld world, int index)
    {
        Blueprint blueprint = world.BlueprintList[index];
        Building building = world.Buildings.Get(blueprint.Building);
        return new BlueprintStatus(blueprint.Building, index + 1, ClearingLeft(content, world, building), MissingOf(content, world, blueprint));
    }

    // What the site was placed for: the level-1 cost, less the posad's discount it was placed with (step 3a, A1-26).
    private static IReadOnlyList<ItemAmountDef> CostOf(ContentCatalog content, GameWorld world, Blueprint blueprint) =>
        Construction.FirstCost(content, world.Buildings.Get(blueprint.Building));

    private static bool IsPaid(IReadOnlyList<ItemAmountDef> cost, IReadOnlyList<int> paid)
    {
        for (int i = 0; i < cost.Count; i++)
        {
            if (paid[i] < cost[i].Count)
            {
                return false;
            }
        }

        return true;
    }

    private static int IndexOf(GameWorld world, EntityId building)
    {
        List<Blueprint> list = world.BlueprintList;
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Building == building)
            {
                return i;
            }
        }

        return -1;
    }
}
