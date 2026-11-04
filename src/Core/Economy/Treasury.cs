using Core.Content;
using Core.Logging;
using Core.Sim;

namespace Core.Economy;

/// <summary>
/// The settlement's treasury (wave 1b, ECO-012, ECO-047, ECO-050, format v22): gold is no stored item any more. The tax, sales,
/// loot and plunder go straight into <see cref="GameWorld.Treasury"/>; buying, hiring and poaching pay from it. Gold takes no
/// stack, the tax never goes lost for want of room, and a full storage does not stop a sale. The gold item
/// (<see cref="FoodSupply.TaxItem"/>) stays in the content as the unit of prices and of the loot tables; storages never take it
/// (<see cref="Storages.Accepts"/>) and a hero who picks some up puts it into the treasury at once.
/// </summary>
public static class Treasury
{
    /// <summary>Most gold the treasury holds (a sanity bound of the save, not a balance number).</summary>
    public const int MaxGold = 1_000_000_000;

    /// <summary>The settlement's gold now; 0 without a world.</summary>
    public static int GoldOf(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World?.Treasury ?? 0;
    }

    /// <summary>True for the gold item (<see cref="FoodSupply.TaxItem"/>).</summary>
    public static bool IsGold(ContentCatalog content, DefId item)
    {
        ArgumentNullException.ThrowIfNull(content);
        return item.Value >= 1 && item.Value <= content.Count && string.Equals(content.Get(item).Id, FoodSupply.TaxItem, StringComparison.Ordinal);
    }

    /// <summary>The gold item's definition id; false when the content has none.</summary>
    public static bool TryGetGold(ContentCatalog content, out DefId gold)
    {
        ArgumentNullException.ThrowIfNull(content);
        return content.TryGetId(FoodSupply.TaxItem, out gold) && content.Get(gold) is ItemDef;
    }

    /// <summary>
    /// Puts <paramref name="gold"/> into the treasury (up to <see cref="MaxGold"/>) and counts it as <paramref name="flow"/> in the
    /// ledger; returns how much went in.
    /// </summary>
    internal static int Add(Simulation sim, int gold, LedgerFlow flow)
    {
        GameWorld world = sim.World!;
        int added = (int)Math.Clamp((long)MaxGold - world.Treasury, 0, Math.Max(0, gold));
        world.Treasury += added;
        if (added > 0 && TryGetGold(sim.Content, out DefId item))
        {
            world.Ledger.Add(flow, item, added);
        }

        if (added < gold)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, EconomyRules.LogCategory, "{message}",
                LogField.Of("message", $"The treasury is at its bound: {gold - added} gold lost"));
        }

        return added;
    }

    /// <summary>
    /// Takes <paramref name="gold"/> (checked by the caller) out of the treasury into a raider's pack (wave 2, К5): no flow of the
    /// ledger, since the gold is still held; it is lost when the raider leaves the map (<see cref="Raids.RaidTactics.LoseLoot"/>)
    /// or comes back with <see cref="Restore"/> when it dies.
    /// </summary>
    /// <exception cref="InvalidOperationException">The treasury holds less.</exception>
    internal static void Steal(Simulation sim, int gold)
    {
        GameWorld world = sim.World!;
        if (gold < 0 || gold > world.Treasury)
        {
            throw new InvalidOperationException($"Stole {gold} gold from a treasury of {world.Treasury}.");
        }

        world.Treasury -= gold;
    }

    /// <summary>
    /// Puts stolen <paramref name="gold"/> back into the treasury (a thief died, wave 2) up to <see cref="MaxGold"/>, without a
    /// flow of the ledger; returns how much went in.
    /// </summary>
    internal static int Restore(Simulation sim, int gold)
    {
        GameWorld world = sim.World!;
        int added = (int)Math.Clamp((long)MaxGold - world.Treasury, 0, Math.Max(0, gold));
        world.Treasury += added;
        return added;
    }

    /// <summary>
    /// Wave 5b (the setback of the soft mode): <paramref name="gold"/>, at most what the treasury holds, is gone; it is counted as lost.
    /// </summary>
    internal static void Lose(Simulation sim, int gold)
    {
        GameWorld world = sim.World!;
        int lost = Math.Clamp(gold, 0, world.Treasury);
        world.Treasury -= lost;
        if (lost > 0 && TryGetGold(sim.Content, out DefId item))
        {
            world.Ledger.Add(LedgerFlow.Lost, item, lost);
        }
    }

    /// <summary>Takes <paramref name="gold"/> (checked by the caller) out of the treasury and counts it as spent.</summary>
    /// <exception cref="InvalidOperationException">The treasury holds less.</exception>
    internal static void Pay(Simulation sim, int gold)
    {
        GameWorld world = sim.World!;
        if (gold < 0 || gold > world.Treasury)
        {
            throw new InvalidOperationException($"Paid {gold} gold from a treasury of {world.Treasury}.");
        }

        world.Treasury -= gold;
        if (gold > 0 && TryGetGold(sim.Content, out DefId item))
        {
            world.Ledger.Add(LedgerFlow.Spent, item, gold);
        }
    }
}
