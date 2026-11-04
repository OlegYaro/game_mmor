using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Sim;

namespace Core.Economy;

/// <summary>
/// Read-only storage rules (FR-ECO-01): which storage takes an item (available, filter), how much room it has for a
/// load counting the loads already on their way (<see cref="ReservationLayer.Storage"/> reservations), and the nearest
/// storage with room. A storage's stock is its <see cref="Inventory"/>: every item shares the stacks of the building
/// level, and one item may fill all of them (the per-item cap of M3a wave 3 was removed in wave 1 of the MVP polish).
/// </summary>
public static class Storages
{
    /// <summary>The categories <paramref name="storage"/> takes: its <see cref="StorageFilter"/>, or every category without one.</summary>
    public static int FilterOf(GameWorld world, EntityId storage)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.StorageFilters.TryGet(storage, out StorageFilter filter) ? filter.Categories : ItemCategories.AllMask;
    }

    /// <summary>
    /// True when <paramref name="storage"/> takes <paramref name="item"/> now: an available storage
    /// (<see cref="Construction.IsAvailableStorage"/>) whose filter allows the item's category.
    /// </summary>
    public static bool Accepts(Simulation sim, EntityId storage, DefId item)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Buildings.TryGet(storage, out Building building) || !Construction.IsAvailableStorage(world, storage, building))
        {
            return false;
        }

        // Wave 1b (ECO-012): gold lives in the treasury, never in a storage.
        return !Treasury.IsGold(sim.Content, item) && (!world.StorageFilters.TryGet(storage, out StorageFilter filter) || filter.Allows(sim.Content.Get<ItemDef>(item)));
    }

    /// <summary>
    /// How many more <paramref name="item"/> <paramref name="storage"/> can take once every load on its way has arrived:
    /// the free room in its shared stacks; 0 when it does not take the item (<see cref="Accepts"/>).
    /// </summary>
    public static int RoomFor(Simulation sim, EntityId storage, DefId item)
    {
        if (!Accepts(sim, storage, item))
        {
            return 0;
        }

        GameWorld world = sim.World!;
        Inventory stock = world.Inventories.Get(storage);
        foreach (Reservation incoming in world.Reservations.IncomingTo(storage))
        {
            stock = stock.Add(incoming.Item, incoming.Amount, sim.Content.Get<ItemDef>(incoming.Item).StackSize, out _);
        }

        return Math.Max(0, stock.SpaceFor(item, sim.Content.Get<ItemDef>(item).StackSize));
    }

    /// <summary>
    /// The storage nearest to tile (<paramref name="x"/>, <paramref name="y"/>) (squared distance to the nearest tile of
    /// its footprint, ties to the lower entity index) with room for at least one <paramref name="item"/>
    /// (<see cref="RoomFor"/>), skipping storages <paramref name="holder"/> is banned from; <see cref="EntityId.None"/>
    /// when there is none. <paramref name="room"/> is that storage's room.
    /// </summary>
    public static EntityId FindNearest(Simulation sim, int x, int y, DefId item, EntityId holder, out int room) =>
        FindNearest(sim, x, y, item, holder, StorageScope.Any, out room);

    /// <summary>
    /// <see cref="FindNearest(Simulation, int, int, DefId, EntityId, out int)"/> among the storages of <paramref name="scope"/>
    /// only (27.10.2026: an outpost's residents deliver on the outpost's land, soldiers haul to the main storages).
    /// </summary>
    public static EntityId FindNearest(Simulation sim, int x, int y, DefId item, EntityId holder, StorageScope scope, out int room)
    {
        ArgumentNullException.ThrowIfNull(sim);
        room = 0;
        EntityId best = EntityId.None;
        if (sim.World is not { } world)
        {
            return best;
        }

        long bestDistance = long.MaxValue;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            // Only the player's own storages (slice C6: a faction camp's building is never one to carry to or from).
            if (buildings[i].Settlement != Building.PlayerSettlement || !world.Inventories.Has(owners[i])
                || !Construction.IsStorage(Construction.DefOf(sim.Content, buildings[i])) || !scope.Covers(sim.Content, buildings[i]))
            {
                continue;
            }

            long distance = DistanceSquared(sim.Content, buildings[i], x, y);
            if (distance >= bestDistance
                || world.Reservations.IsBanned(holder, ReservationTarget.OfBuilding(ReservationLayer.Storage, owners[i]), sim.Tick))
            {
                continue;
            }

            int space = RoomFor(sim, owners[i], item);
            if (space > 0)
            {
                best = owners[i];
                bestDistance = distance;
                room = space;
            }
        }

        return best;
    }

    /// <summary>
    /// How many <paramref name="item"/> a worker may still plan to take from <paramref name="storage"/>: its stock less
    /// the <see cref="ReservationLayer.Stock"/> reservations of that item on it; 0 for anything but an available storage.
    /// </summary>
    public static int AvailableFrom(Simulation sim, EntityId storage, DefId item)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !IsAvailableStorage(sim, storage))
        {
            return 0;
        }

        int reserved = world.Reservations.AmountReserved(ReservationTarget.OfBuilding(ReservationLayer.Stock, storage), item);
        return Math.Max(0, world.Inventories.Get(storage).Count(item) - reserved);
    }

    /// <summary>True when <paramref name="storage"/> is a storage building that items can be put into and taken out of now (<see cref="Construction.IsAvailableStorage"/>).</summary>
    public static bool IsAvailableStorage(Simulation sim, EntityId storage)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Buildings.TryGet(storage, out Building building) && Construction.IsAvailableStorage(world, storage, building)
            && Construction.IsStorage(Construction.DefOf(sim.Content, building));
    }

    /// <summary>
    /// The storage nearest to tile (<paramref name="x"/>, <paramref name="y"/>) (as <see cref="FindNearest"/> measures)
    /// that holds at least one <paramref name="item"/> nobody has planned to take (<see cref="AvailableFrom"/>), skipping
    /// storages <paramref name="holder"/> is banned from taking stock of; <see cref="EntityId.None"/> when there is none.
    /// <paramref name="available"/> is how many that storage has free.
    /// </summary>
    public static EntityId FindNearestHolding(Simulation sim, int x, int y, DefId item, EntityId holder, out int available) =>
        FindNearestHolding(sim, x, y, item, holder, StorageScope.Any, out available);

    /// <summary>
    /// <see cref="FindNearestHolding(Simulation, int, int, DefId, EntityId, out int)"/> among the storages of
    /// <paramref name="scope"/> only (28.10.2026: a workshop's input and a recruit's weapon come from the main storages,
    /// never from an outpost's stock, which only its convoy carries away).
    /// </summary>
    public static EntityId FindNearestHolding(Simulation sim, int x, int y, DefId item, EntityId holder, StorageScope scope, out int available)
    {
        ArgumentNullException.ThrowIfNull(sim);
        available = 0;
        EntityId best = EntityId.None;
        if (sim.World is not { } world)
        {
            return best;
        }

        long bestDistance = long.MaxValue;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            // Only the player's own storages (slice C6: a faction camp's building is never one to carry to or from).
            if (buildings[i].Settlement != Building.PlayerSettlement || !world.Inventories.Has(owners[i])
                || !Construction.IsStorage(Construction.DefOf(sim.Content, buildings[i])) || !scope.Covers(sim.Content, buildings[i]))
            {
                continue;
            }

            long distance = DistanceSquared(sim.Content, buildings[i], x, y);
            if (distance >= bestDistance
                || world.Reservations.IsBanned(holder, ReservationTarget.OfBuilding(ReservationLayer.Stock, owners[i]), sim.Tick))
            {
                continue;
            }

            int free = AvailableFrom(sim, owners[i], item);
            if (free > 0)
            {
                best = owners[i];
                bestDistance = distance;
                available = free;
            }
        }

        return best;
    }

    /// <summary>
    /// Why no storage takes <paramref name="item"/> now (<see cref="StorageRefusal"/>); <see cref="StorageRefusal.None"/>
    /// when some available storage has room for at least one (<see cref="RoomFor"/>). Unlike <see cref="FindNearest"/> it
    /// ignores bans: it answers what the player can change (filters, room, storages), not what one walker can reach.
    /// </summary>
    public static StorageRefusal RefusalOf(Simulation sim, DefId item) => RefusalOf(sim, item, StorageScope.Any);

    /// <summary><see cref="RefusalOf(Simulation, DefId)"/> among the storages of <paramref name="scope"/> only.</summary>
    public static StorageRefusal RefusalOf(Simulation sim, DefId item, StorageScope scope)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return StorageRefusal.NoStorage;
        }

        bool anyStorage = false;
        bool anyAllows = false;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (!Construction.IsAvailableStorage(world, owners[i], buildings[i]) || !Construction.IsStorage(Construction.DefOf(sim.Content, buildings[i]))
                || !scope.Covers(sim.Content, buildings[i]))
            {
                continue;
            }

            anyStorage = true;
            if (!Accepts(sim, owners[i], item))
            {
                continue;
            }

            if (RoomFor(sim, owners[i], item) > 0)
            {
                return StorageRefusal.None;
            }

            anyAllows = true;
        }

        return anyAllows ? StorageRefusal.Full : anyStorage ? StorageRefusal.Filtered : StorageRefusal.NoStorage;
    }

    /// <summary>
    /// The footprint tile of <paramref name="building"/> nearest to (<paramref name="x"/>, <paramref name="y"/>): the
    /// point clamped into the footprint rectangle.
    /// </summary>
    public static (int X, int Y) NearestTile(ContentCatalog content, Building building, int x, int y)
    {
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(content, building), building.Rotation);
        return (Math.Clamp(x, building.X, building.X + width - 1), Math.Clamp(y, building.Y, building.Y + height - 1));
    }

    /// <summary>Squared distance from (<paramref name="x"/>, <paramref name="y"/>) to the nearest footprint tile of <paramref name="building"/>.</summary>
    public static long DistanceSquared(ContentCatalog content, Building building, int x, int y)
    {
        (int nx, int ny) = NearestTile(content, building, x, y);
        long dx = nx - x;
        long dy = ny - y;
        return (dx * dx) + (dy * dy);
    }

    /// <summary>
    /// Puts up to <paramref name="count"/> <paramref name="item"/> into <paramref name="storage"/> if it accepts them, no
    /// more than its stacks hold; returns how many went in.
    /// </summary>
    internal static int Deposit(Simulation sim, EntityId storage, DefId item, int count)
    {
        if (count <= 0 || !Accepts(sim, storage, item))
        {
            return 0;
        }

        ref Inventory stock = ref sim.World!.Inventories.Get(storage);
        stock = stock.Add(item, count, sim.Content.Get<ItemDef>(item).StackSize, out int added);
        return added;
    }

    /// <summary>
    /// Takes up to <paramref name="count"/> <paramref name="item"/> out of <paramref name="storage"/> (an available
    /// storage; nothing otherwise) and returns how many came out. Moving items between holders is not a ledger flow: the
    /// caller counts one when the items leave the economy (<see cref="LedgerFlow.Spent"/>).
    /// </summary>
    internal static int Withdraw(Simulation sim, EntityId storage, DefId item, int count)
    {
        GameWorld world = sim.World!;
        if (count <= 0 || !world.Buildings.TryGet(storage, out Building building) || !Construction.IsAvailableStorage(world, storage, building))
        {
            return 0;
        }

        ref Inventory stock = ref world.Inventories.Get(storage);
        stock = stock.Remove(item, count, out int taken);
        return taken;
    }

    /// <summary>
    /// True when every stack of storage <paramref name="storage"/> holds something (an outpost whose stock is full,
    /// 27.10.2026); false for anything without an inventory.
    /// </summary>
    public static bool IsEveryStackUsed(GameWorld world, EntityId storage)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Inventories.TryGet(storage, out Inventory stock) && stock.Backpack.Count > 0 && stock.UsedStacks == stock.Backpack.Count;
    }

    /// <summary>Items of every kind <paramref name="storage"/> holds; 0 without an inventory.</summary>
    public static int TotalStored(GameWorld world, EntityId storage)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!world.Inventories.TryGet(storage, out Inventory stock))
        {
            return 0;
        }

        int total = 0;
        foreach (ItemSlot slot in stock.Backpack)
        {
            total += slot.Count;
        }

        return total;
    }

    /// <summary>
    /// Puts up to <paramref name="count"/> <paramref name="item"/> into the main storages (<see cref="StorageScope.Main"/>)
    /// that accept it, in entity order; returns how many went in (the rest is the caller's to report). Every item that comes
    /// into the storages without a walk goes this way: the tax, loot and plunder, a refund and a demolished building's stock,
    /// the load of a resident who leaves. An outpost's stock is never one of them (P-120, audit C-5, 30.10.2026): only the
    /// outpost's miners put anything there.
    /// </summary>
    internal static int DeliverToStorages(Simulation sim, DefId item, int count)
    {
        GameWorld world = sim.World!;
        int left = count;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length && left > 0; i++)
        {
            if (StorageScope.Main.Covers(sim.Content, buildings[i]))
            {
                left -= Deposit(sim, owners[i], item, left);
            }
        }

        return count - left;
    }
}

/// <summary>
/// Which storages a search covers (27.10.2026, ADR 0014 «Аванпост: вывоз»): every storage of the player
/// (<see cref="Any"/>), the main storages only (<see cref="Main"/>: never an outpost's stock; the soldiers' haul), or the
/// storages whose middle tile lies on one outpost's land and outside the center's territory (<see cref="In"/>: the outpost's
/// residents deliver there and wait when they are full instead of walking to the far storages; a storage the two discs
/// share counts as the center's).
/// </summary>
/// <param name="Within">The disc the storage must stand in, or null for anywhere.</param>
/// <param name="Except">The disc the storage must not stand in (the center's territory), or null.</param>
/// <param name="MainOnly">True to skip outposts.</param>
public readonly record struct StorageScope(Territory? Within, Territory? Except, bool MainOnly)
{
    /// <summary>Every storage.</summary>
    public static StorageScope Any => default;

    /// <summary>The main storages (no outpost's stock).</summary>
    public static StorageScope Main => new(null, null, true);

    /// <summary>The storages on the land of one outpost (<paramref name="disc"/>) outside the center's territory (<paramref name="center"/>), the outpost's own stock among them.</summary>
    public static StorageScope In(Territory disc, Territory? center) => new(disc, center, false);

    /// <summary>True when <paramref name="building"/> (a storage of the player) is in the scope.</summary>
    public bool Covers(ContentCatalog content, Building building)
    {
        ArgumentNullException.ThrowIfNull(content);
        BuildingDef def = Construction.DefOf(content, building);
        if (MainOnly && Outposts.IsOutpost(def))
        {
            return false;
        }

        if (Within is not { } disc)
        {
            return true;
        }

        (int width, int height) = Construction.FootprintOf(def, building.Rotation);
        int x = building.X + ((width - 1) / 2);
        int y = building.Y + ((height - 1) / 2);
        return disc.Contains(x, y) && (Except is not { } center || !center.Contains(x, y) || Outposts.IsOutpost(def));
    }
}
