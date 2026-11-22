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
/// Opening chests and ruins (K1; the lairs are fought for, <see cref="LairRules"/>): the loot roll from the point's table (<see cref="LootBalanceDef"/>) on the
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
    /// hands it out (see the class remarks). The caller has checked that the point has a loot table and is closed. Wave 4
    /// (ECO-029): the gold grows with the distance from the settlement center (<see cref="LootTableDef.GoldPerHundredTiles"/>).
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
        List<(string Item, int Count)> lines = [.. Roll(table, sim.Rng[RngStreamId.Loot])];
        int bonus = DistanceBonus(sim, table, point.X, point.Y);
        if (bonus > 0)
        {
            int at = lines.FindIndex(l => l.Item == FoodSupply.TaxItem);
            if (at < 0)
            {
                lines.Insert(0, (FoodSupply.TaxItem, bonus));
            }
            else
            {
                lines[at] = (FoodSupply.TaxItem, lines[at].Count + bonus);
            }
        }

        // Wave 5a: the treasure seeker finds more gold; a blueprint maybe; opening is exploration and brings fame.
        int gold = lines.FindIndex(l => l.Item == FoodSupply.TaxItem);
        if (gold >= 0)
        {
            lines[gold] = (FoodSupply.TaxItem, (int)Math.Min(int.MaxValue, Heroes.ChiefRules.Scale(sim, TalentEffects.FindPermille, lines[gold].Count, up: false)));
        }

        bool blueprintRolled = table.BlueprintChancePermille > 0 && sim.Rng[RngStreamId.Loot].ChancePermille(table.BlueprintChancePermille);
        string? blueprint = blueprintRolled ? Heroes.GearRules.NextBlueprint(sim, table.Blueprints) : null;
        Grant(sim, world, hero, lines, kind, point.X, point.Y);
        if (blueprint is not null)
        {
            Heroes.GearRules.LearnBlueprint(sim, blueprint, kind);
        }
        else if (blueprintRolled)
        {
            // Iteration 2 (I5): every blueprint of the list is known, so the roll pays gold instead of getting lost.
            Heroes.GearRules.BlueprintExhausted(sim, kind);
        }

        if (point.Kind == PoiKind.Ruins)
        {
            Heroes.GearRules.RollEngineBlueprint(sim, kind); // wave 4a (Б14): the catapult's blueprint from the ruins
        }

        Heroes.ChiefRules.OnDeed(sim, Heroes.ChiefDeeds.Point);
    }

    /// <summary>
    /// Gold a table adds for a point at (<paramref name="x"/>, <paramref name="y"/>): <see cref="LootTableDef.GoldPerHundredTiles"/>
    /// per 100 tiles (Chebyshev) from the settlement center, or from the hero without one; 0 without either.
    /// </summary>
    public static int DistanceBonus(Simulation sim, LootTableDef table, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(table);
        if (table.GoldPerHundredTiles <= 0 || sim.World is not { } world)
        {
            return 0;
        }

        int cx;
        int cy;
        if (Buildings.Construction.GetTerritory(sim) is { } territory)
        {
            (cx, cy) = (territory.CenterX, territory.CenterY);
        }
        else if (world.HeroEntity != EntityId.None && sim.Positions.TryGet(world.HeroEntity, out Position p))
        {
            (cx, cy) = (p.TileX, p.TileY);
        }
        else
        {
            return 0;
        }

        long distance = Math.Max(Math.Abs((long)x - cx), Math.Abs((long)y - cy));
        return (int)Math.Min(100000, distance * table.GoldPerHundredTiles / 100);
    }

    /// <summary>
    /// Hands out <paramref name="lines"/> found at a point of <paramref name="kind"/> at (<paramref name="x"/>, <paramref name="y"/>):
    /// gold into the treasury, every other item into the backpack of <paramref name="hero"/> (none: straight to the storages),
    /// what does not fit into the storages that take it, the rest lost; every line an <see cref="EconomyEventKind.Found"/>
    /// event. An empty list is logged as such.
    /// </summary>
    internal static void Grant(Simulation sim, GameWorld world, EntityId hero, IReadOnlyList<(string Item, int Count)> lines, string kind, int x, int y)
    {
        if (lines.Count == 0)
        {
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "Opened the {kind} at {x},{y}: empty",
                LogField.Of("kind", kind), LogField.Of("x", x), LogField.Of("y", y));
        }

        foreach ((string itemId, int count) in lines)
        {
            // Wave 5a (MOT-009): a piece of gear goes to the hero, never to the storages (its own chief event tells of it).
            if (Heroes.GearRules.TryGive(sim, itemId, kind))
            {
                continue;
            }

            ItemDef def = sim.Content.TryGet(itemId, out ItemDef found)
                ? found
                : throw new InvalidOperationException($"Loot item '{itemId}' is not in the content.");
            sim.Content.TryGetId(itemId, out DefId item);
            int carried = 0;
            int stored;
            if (Treasury.IsGold(sim.Content, item))
            {
                // Wave 1b (ECO-012): found gold goes into the treasury at once.
                stored = Treasury.Add(sim, count, LedgerFlow.Found);
            }
            else
            {
                if (hero != EntityId.None && world.Inventories.Has(hero))
                {
                    Inventory backpack = world.Inventories.Get(hero).Add(item, count, def.StackSize, out carried);
                    world.Inventories.Get(hero) = backpack;
                }

                stored = Storages.DeliverToStorages(sim, item, count - carried);
                world.Ledger.Add(LedgerFlow.Found, item, carried + stored);
            }

            int lost = count - carried - stored;
            world.AddEconomyEvent(sim.Tick, EconomyEventKind.Found, itemId, count, lost, 0);
            sim.Log.Write(sim.Tick, lost == 0 ? LogLevel.Info : LogLevel.Warning, LogCategory,
                "Opened the {kind} at {x},{y}: {count} {item} ({carried} to the backpack, {stored} to the storages, {lost} lost)",
                LogField.Of("kind", kind), LogField.Of("x", x), LogField.Of("y", y), LogField.Of("count", count),
                LogField.Of("item", itemId), LogField.Of("carried", carried), LogField.Of("stored", stored), LogField.Of("lost", lost));
        }
    }

    /// <summary>
    /// Loads the opened points of a saved world.
    /// </summary>
    /// <exception cref="ArgumentException">A saved tile holds no point of interest, or the tiles are out of order.</exception>
    public static void Restore(Simulation sim, WorldState state) => sim.World!.Pois.Load(state.OpenedPois);
}
