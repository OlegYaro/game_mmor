using Core.Content;
using Core.Logging;
using Core.Sim;

namespace Core.Economy;

/// <summary>
/// The settlement's gathering toggles (24.10.2026, P-77, the storage's "Gathering" list): the player switches off the
/// gathering of a resource item, and no resident chops, quarries, forages, farms or mines it until it is switched on again.
/// The state is the set of switched-off items (<see cref="GameWorld.DisabledGather"/>, saved in format v13 and hashed with
/// the food state); everything else is read-only rules. The job board refuses the work (<see cref="Jobs.JobRules"/>), and
/// a resident idle for it names the reason (<see cref="StorageRefusal.GatherDisabled"/>).
/// </summary>
public static class GatherToggles
{
    /// <summary>
    /// The items the settlement gathers, in id order: the items of the resident gathering jobs (chop, quarry, forage: the
    /// hero's gathering rules), the items of the fields (building work with an item of its own, not craft) and the items of
    /// the vein kinds (the mines). Only these can be switched off.
    /// </summary>
    public static IReadOnlyList<string> Items(ContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var items = new SortedSet<string>(StringComparer.Ordinal);
        foreach (Jobs.JobKind kind in Jobs.JobKinds.WorkTypes)
        {
            if (Jobs.JobKinds.IsGathering(kind) && HeroRules.FindGatherDef(content.Hero, Jobs.JobKinds.ResourceOf(kind)) is { } gather)
            {
                items.Add(gather.Item);
            }
        }

        bool mines = false;
        foreach (BuildingDef building in content.Buildings)
        {
            foreach (BuildingLevelDef level in building.Levels)
            {
                if (level.Work is { IsCraft: false, IsMine: false, Item: { } item })
                {
                    items.Add(item);
                }

                mines |= level.Work is { IsMine: true };
            }
        }

        if (mines)
        {
            foreach (WorldGen.ResourceKind vein in WorldGen.WorldNames.VeinKinds)
            {
                items.Add(WorldGen.WorldNames.VeinName(vein));
            }
        }

        return items.Where(id => content.TryGet(id, out ItemDef _)).ToArray();
    }

    /// <summary>True unless the player switched off the gathering of <paramref name="item"/> (every item is on in a new game).</summary>
    public static bool IsEnabled(GameWorld world, DefId item)
    {
        ArgumentNullException.ThrowIfNull(world);
        return !world.IsGatherDisabled(item);
    }

    /// <summary>
    /// Executes <see cref="SetGatherEnabledCommand"/>: switches the gathering of <paramref name="itemId"/> on or off. Off,
    /// every chop, quarry, forage, farm and mine job of the item in hand ends at once: a worker with a load delivers it,
    /// one without looks for other work. Ignored (logged) without a world or for an item the settlement does not gather.
    /// </summary>
    public static void OrderSet(Simulation sim, string itemId, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || itemId is null || !Items(sim.Content).Contains(itemId, StringComparer.Ordinal)
            || !sim.Content.TryGetId(itemId, out DefId item))
        {
            Log(sim, LogLevel.Warning, $"{SetGatherEnabledCommand.KindName} ignored: '{itemId}' is not an item the settlement gathers");
            return;
        }

        if (world.IsGatherDisabled(item) != enabled)
        {
            return;
        }

        world.SetGatherDisabled(item, !enabled);
        if (!enabled)
        {
            Jobs.JobRules.StopGathering(sim, world, item);
        }

        Log(sim, LogLevel.Info, $"gathering of {itemId}: {(enabled ? "on" : "off")}");
    }

    /// <summary>
    /// Loads the saved toggles (<see cref="WorldState.DisabledGather"/>): items the settlement gathers, ascending by
    /// definition value, no repeats.
    /// </summary>
    /// <exception cref="ArgumentException">An item is not gathered, repeated or out of order.</exception>
    internal static void Restore(Simulation sim, WorldState state)
    {
        GameWorld world = sim.World!;
        IReadOnlyList<string> items = Items(sim.Content);
        int previous = 0;
        foreach (DefId item in state.DisabledGather ?? [])
        {
            if (item.Value <= previous || item.Value > sim.Content.Count || !items.Contains(sim.Content.Get(item).Id, StringComparer.Ordinal))
            {
                throw new ArgumentException($"Gathering toggle {item} is not a gathered item, repeated or out of order.", nameof(state));
            }

            world.SetGatherDisabled(item, true);
            previous = item.Value;
        }
    }

    private static void Log(Simulation sim, LogLevel level, string message) =>
        sim.Log.Write(sim.Tick, level, EconomyRules.LogCategory, "{message}", LogField.Of("message", message));
}
