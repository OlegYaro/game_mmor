using Core.Buildings;
using Core.Entities;
using Core.Sim;

namespace Core.Economy;

/// <summary>One storage of <see cref="StorageFill"/>: the items it holds and the items it stores, in units.</summary>
/// <param name="Storage">The storage building.</param>
/// <param name="Used">Items it holds.</param>
/// <param name="Capacity">Items it stores (<see cref="Storages.CapacityOf"/>).</param>
public readonly record struct StorageUnits(EntityId Storage, int Used, int Capacity);

/// <summary>
/// How full the settlement's main storages are, in units (wave 1a, UI-006; step 2 wave 2.3г: units, not stacks): the top bar
/// shows "storage N of M" with a colour by threshold, so the player sees the storage filling up before the residents stand with
/// their loads. Counts every available storage of the player (built and active) except an outpost's own stock
/// (<see cref="StorageScope.Main"/>), in entity order. Read-only; computed on demand.
/// </summary>
/// <param name="Used">Items held over all those storages.</param>
/// <param name="Capacity">Items they store in all; 0 while the settlement has no storage.</param>
/// <param name="Storages">Every storage counted, in entity order.</param>
public sealed record StorageFill(int Used, int Capacity, IReadOnlyList<StorageUnits> Storages)
{
    /// <summary>Thousandths of the capacity in use (0 without a storage; 1000 when the storages hold all they store).</summary>
    public int Permille => Capacity == 0 ? 0 : (int)Math.Min(1000, (long)Used * 1000 / Capacity);

    /// <summary>Storages that hold all they store.</summary>
    public int FullStorages => Storages.Count(s => s.Capacity > 0 && s.Used >= s.Capacity);

    /// <summary>Takes the picture of <paramref name="sim"/> now.</summary>
    public static StorageFill Capture(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return new StorageFill(0, 0, []);
        }

        var list = new List<StorageUnits>();
        long used = 0;
        long capacity = 0;
        StorageScope main = StorageScope.Main;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building building = buildings[i];
            if (!Construction.IsAvailableStorage(world, owners[i], building) || !Construction.IsStorage(Construction.DefOf(sim.Content, building))
                || !main.Covers(sim.Content, building))
            {
                continue;
            }

            int stored = Economy.Storages.TotalStored(world, owners[i]);
            int size = Economy.Storages.CapacityOf(sim.Content, building);
            list.Add(new StorageUnits(owners[i], stored, size));
            used += stored;
            capacity += size;
        }

        return new StorageFill((int)Math.Min(int.MaxValue, used), (int)Math.Min(int.MaxValue, capacity), list);
    }
}
