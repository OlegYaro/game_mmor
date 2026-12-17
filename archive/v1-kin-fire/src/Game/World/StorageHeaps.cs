using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Sim;

namespace Game.World;

/// <summary>
/// Step 2 wave 2.3г: the goods of a storage on the map. A storage holds its capacity in units (<see cref="Storages.CapacityOf"/>),
/// not stacks, so its look follows the share it holds: up to <see cref="Slots"/> heaps in the yard in front of it, one per
/// <see cref="Slots"/>-th of its capacity begun (an empty storage shows none, a full one all). Each heap is the load picture of a
/// good it holds (<c>carry_{item}</c>, the existing heap sprites of the loads; <c>carry_bundle</c> for a good without one), the
/// biggest piles first. View only; Godot-free for the tests.
/// </summary>
public static class StorageHeaps
{
    /// <summary>Most heaps in front of one storage (a full one shows them all).</summary>
    public const int Slots = 4;

    /// <summary>Art id prefix of a heap of one good (the load sprites <c>carry_{item}</c>).</summary>
    public const string HeapPrefix = "carry_";

    /// <summary>Art id of a heap of a good without a sprite of its own.</summary>
    public const string BundleId = "carry_bundle";

    // Pixel offsets of the heaps from the bottom corner of the footprint (x right, y down), nearest first. Symmetric pairs, so a
    // mirrored frame (a quarter turn) keeps them in its yard.
    private static readonly (int Dx, int Dy)[] _offsets = [(-10, -4), (10, -4), (-22, -9), (22, -9)];

    /// <summary>
    /// Heaps shown for a storage that holds <paramref name="used"/> of <paramref name="capacity"/> items: none when empty, one per
    /// <see cref="Slots"/>-th of the capacity begun, at most <see cref="Slots"/>.
    /// </summary>
    public static int CountOf(int used, int capacity)
    {
        if (used <= 0 || capacity <= 0)
        {
            return 0;
        }

        long begun = (((long)used * Slots) + capacity - 1) / capacity;
        return (int)Math.Clamp(begun, 1, Slots);
    }

    /// <summary>The pixel offset of heap <paramref name="index"/> (0..<see cref="Slots"/>-1) from the bottom corner of the footprint.</summary>
    public static (int Dx, int Dy) OffsetOf(int index) => _offsets[Math.Clamp(index, 0, Slots - 1)];

    /// <summary>
    /// The goods of the heaps of <paramref name="storage"/>: <see cref="CountOf"/> item ids, the biggest piles first (ties in item
    /// order), starting over from the biggest when it holds fewer goods than heaps. Empty without a stock.
    /// </summary>
    public static IReadOnlyList<string> GoodsOf(Simulation sim, EntityId storage)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Buildings.TryGet(storage, out Core.Buildings.Building building)
            || !world.Inventories.TryGet(storage, out Inventory stock))
        {
            return [];
        }

        int count = CountOf(Storages.TotalStored(world, storage), Storages.CapacityOf(sim.Content, building));
        List<ItemSlot> piles = [.. stock.Backpack.Where(s => !s.IsEmpty).OrderByDescending(s => s.Count).ThenBy(s => s.Item.Value)];
        var goods = new List<string>(count);
        for (int i = 0; i < count && piles.Count > 0; i++)
        {
            goods.Add(sim.Content.Get<ItemDef>(piles[i % piles.Count].Item).Id);
        }

        return goods;
    }
}
