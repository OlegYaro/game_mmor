using Core.Content;
using Core.Determinism;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Logging;
using Core.Sim;
using Core.WorldGen;

namespace Core.Loot;

/// <summary>
/// Opening chests and ruins (K1): the loot roll from the point's table (<see cref="LootBalanceDef"/>) on the
/// <see cref="RngStreamId.Loot"/> stream and where the loot goes. Stateless: the opened flags live in
/// <see cref="GameWorld.Pois"/>.
/// </summary>
/// <remarks>
/// Each loot line goes into the hero's backpack first; what does not fit goes into the storages that take it, like the tax
/// (<see cref="Storages.DeliverToStorages"/>); the rest is lost and reported. Every line is an
/// <see cref="EconomyEventKind.Found"/> event. A point opens once: it stays open (and empty) for the rest of the game.
/// </remarks>
internal static class LootRules
{
    /// <summary>Log category of loot events.</summary>
    public const string LogCategory = "loot";

    /// <summary>
    /// Rolls the loot of one opening of <paramref name="table"/>: the gold (<see cref="FoodSupply.TaxItem"/>) first, then
    /// the item chance and, on a hit, the entry by weight and its count. The draws always come in this order, so the same
    /// stream state gives the same loot. Lines with a count of 0 are left out.
    /// </summary>
    public static IReadOnlyList<(string Item, int Count)> Roll(LootTableDef table, Xoshiro256StarStar rng)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(rng);
        List<(string Item, int Count)> lines = [];
        int gold = table.GoldMin + rng.NextInt(table.GoldMax - table.GoldMin + 1);
        if (gold > 0)
        {
            lines.Add((FoodSupply.TaxItem, gold));
        }

        if (table.Items.Count > 0 && rng.ChancePermille(table.ItemChancePermille))
        {
            int roll = rng.NextInt(table.Items.Sum(e => e.Weight));
            int k = 0;
            while (k < table.Items.Count - 1 && roll >= table.Items[k].Weight)
            {
                roll -= table.Items[k].Weight;
                k++;
            }

            LootItemDef entry = table.Items[k];
            lines.Add((entry.Item, entry.Min + rng.NextInt(entry.Max - entry.Min + 1)));
        }

        return lines;
    }

    /// <summary>
    /// Opens the point with index <paramref name="index"/> for <paramref name="hero"/>: marks it opened, rolls its loot and
    /// hands it out (see the class remarks). The caller has checked that the point has a loot table and is closed.
    /// </summary>
    public static void Open(Simulation sim, GameWorld world, EntityId hero, int index)
    {
        PointOfInterest point = world.Pois.Get(index);
        string kind = WorldNames.ToName(point.Kind);
        LootTableDef table = sim.Content.Loot.TableOf(kind)
            ?? throw new InvalidOperationException($"Point of interest kind '{kind}' has no loot table.");
        if (!world.Pois.MarkOpened(index))
        {
            throw new InvalidOperationException($"The {kind} at {point.X},{point.Y} is already open.");
        }

        world.Tiles.TouchTile(point.X, point.Y);
        IReadOnlyList<(string Item, int Count)> lines = Roll(table, sim.Rng[RngStreamId.Loot]);
        if (lines.Count == 0)
        {
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Opened the {kind} at {x},{y}: empty",
                LogField.Of("kind", kind), LogField.Of("x", point.X), LogField.Of("y", point.Y));
        }

        foreach ((string itemId, int count) in lines)
        {
            ItemDef def = sim.Content.TryGet(itemId, out ItemDef found)
                ? found
                : throw new InvalidOperationException($"Loot item '{itemId}' is not in the content.");
            sim.Content.TryGetId(itemId, out DefId item);
            Inventory backpack = world.Inventories.Get(hero).Add(item, count, def.StackSize, out int carried);
            world.Inventories.Get(hero) = backpack;
            int stored = Storages.DeliverToStorages(sim, item, count - carried);
            int lost = count - carried - stored;
            world.Ledger.Add(LedgerFlow.Found, item, carried + stored);
            world.AddEconomyEvent(sim.Tick, EconomyEventKind.Found, itemId, count, lost, 0);
            sim.Log.Write(sim.Tick, lost == 0 ? LogLevel.Info : LogLevel.Warning, LogCategory,
                "Opened the {kind} at {x},{y}: {count} {item} ({carried} to the backpack, {stored} to the storages, {lost} lost)",
                LogField.Of("kind", kind), LogField.Of("x", point.X), LogField.Of("y", point.Y), LogField.Of("count", count),
                LogField.Of("item", itemId), LogField.Of("carried", carried), LogField.Of("stored", stored), LogField.Of("lost", lost));
        }
    }

    /// <summary>
    /// Loads the opened points of a saved world.
    /// </summary>
    /// <exception cref="ArgumentException">A saved tile holds no point of interest, or the tiles are out of order.</exception>
    public static void Restore(Simulation sim, WorldState state) => sim.World!.Pois.Load(state.OpenedPois);
}
