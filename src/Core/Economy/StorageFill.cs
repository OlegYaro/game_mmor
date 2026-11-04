using Core.Buildings;
using Core.Entities;
using Core.Heroes;
using Core.Sim;

namespace Core.Economy;

/// <summary>One storage of <see cref="StorageFill"/>: its stacks in use and its stacks in all.</summary>
/// <param name="Storage">The storage building.</param>
/// <param name="Used">Stacks holding something.</param>
/// <param name="Capacity">Stacks in all (its level's size).</param>
public readonly record struct StorageStacks(EntityId Storage, int Used, int Capacity);

/// <summary>
/// How full the settlement's main storages are, in stacks (wave 1a, UI-006: the top bar shows "stacks X of Y" with a colour by
/// threshold, so the player sees the storage filling up before the residents stand with their loads). Counts every available
/// storage of the player (built and active) except an outpost's own stock (<see cref="StorageScope.Main"/>), in entity order.
/// Read-only; computed on demand.
/// </summary>
/// <param name="Used">Stacks in use over all those storages.</param>
/// <param name="Capacity">Stacks in all; 0 while the settlement has no storage.</param>
/// <param name="Storages">Every storage counted, in entity order.</param>
public sealed record StorageFill(int Used, int Capacity, IReadOnlyList<StorageStacks> Storages)
{
    /// <summary>Thousandths of the stacks in use (0 without a storage; 1000 when every stack holds something).</summary>
    public int Permille => Capacity == 0 ? 0 : (int)((long)Used * 1000 / Capacity);

    /// <summary>Storages whose every stack holds something.</summary>
    public int FullStorages => Storages.Count(s => s.Capacity > 0 && s.Used >= s.Capacity);

    /// <summary>Takes the picture of <paramref name="sim"/> now.</summary>
    public static StorageFill Capture(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return new StorageFill(0, 0, []);
        }

        var list = new List<StorageStacks>();
        int used = 0;
        int capacity = 0;
        StorageScope main = StorageScope.Main;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building building = buildings[i];
            if (!Construction.IsAvailableStorage(world, owners[i], building) || !Construction.IsStorage(Construction.DefOf(sim.Content, building))
                || !main.Covers(sim.Content, building) || !world.Inventories.TryGet(owners[i], out Inventory stock))
            {
                continue;
            }

            list.Add(new StorageStacks(owners[i], stock.UsedStacks, stock.Backpack.Count));
            used += stock.UsedStacks;
            capacity += stock.Backpack.Count;
        }

        return new StorageFill(used, capacity, list);
    }
}
