using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Sim;

namespace Core.Economy;

/// <summary>
/// Read-only storage rules (FR-ECO-01): which storage takes an item, how much room it has for a load counting the loads already
/// on their way (<see cref="ReservationLayer.Storage"/> reservations), and the nearest storage with room. Step 2 wave 2.3г: a
/// storage holds <see cref="CapacityOf"/> items in units, whatever the item ("the storage I holds 4000"); its stock is its
/// <see cref="Inventory"/> with one pile per item (<see cref="Inventory.AddPile"/>). Every storage takes every item but gold
/// (no filters, no yards): what finds no room stays where it is (in a resident's hands, in the hero's backpack) or is lost.
/// </summary>
public static class Storages
{
    /// <summary>
    /// The items <paramref name="building"/> stores now, in units: the storage of the level it works at (the previous one while
    /// upgrading), 0 while under construction or for a building that stores nothing.
    /// </summary>
    public static int CapacityOf(ContentCatalog content, Building building)
    {
        ArgumentNullException.ThrowIfNull(content);
        BuildingDef def = Construction.DefOf(content, building);
        return building.State switch
        {
            BuildingState.Constructing => 0,
            BuildingState.Upgrading => def.Levels[building.Level - 2].Storage,
            _ => def.Levels[building.Level - 1].Storage,
        };
    }

    /// <summary>
    /// True when <paramref name="storage"/> takes <paramref name="item"/> now: an available storage
    /// (<see cref="Construction.IsAvailableStorage"/>) and not gold (wave 1b, ECO-012: gold lives in the treasury).
    /// </summary>
    public static bool Accepts(Simulation sim, EntityId storage, DefId item)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Buildings.TryGet(storage, out Building building) && Construction.IsAvailableStorage(world, storage, building)
            && !Treasury.IsGold(sim.Content, item);
    }

    /// <summary>
    /// How many more <paramref name="item"/> <paramref name="storage"/> can take once every load on its way has arrived: its
    /// capacity less its stock and the loads reserved into it; 0 when it does not take the item (<see cref="Accepts"/>).
    /// </summary>
    public static int RoomFor(Simulation sim, EntityId storage, DefId item)
    {
        if (!Accepts(sim, storage, item))
        {
            return 0;
        }

        GameWorld world = sim.World!;
        long incoming = world.Reservations.AmountReserved(ReservationTarget.OfBuilding(ReservationLayer.Storage, storage));
        long free = (long)CapacityOf(sim.Content, world.Buildings.Get(storage)) - TotalStored(world, storage) - incoming;
        return (int)Math.Clamp(free, 0, int.MaxValue);
    }

    /// <summary>
    /// True when <paramref name="storage"/> holds as many items as it stores (<see cref="CapacityOf"/>): an available storage with
    /// no room left, loads on their way not counted. False for anything else.
    /// </summary>
    public static bool IsFull(Simulation sim, EntityId storage)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Buildings.TryGet(storage, out Building building) && Construction.IsAvailableStorage(world, storage, building)
            && TotalStored(world, storage) >= CapacityOf(sim.Content, building);
    }

    /// <summary>
    /// True when some storage of <paramref name="scope"/> has room for at least one item (<see cref="RoomFor"/>; every storage takes
    /// every item but gold, so the item does not matter). Unlike <see cref="FindNearest(Simulation, int, int, DefId, EntityId, StorageScope, out int)"/>
    /// it ignores bans: it answers what the player can change (room, storages), not what one walker can reach.
    /// </summary>
    public static bool HasRoom(Simulation sim, StorageScope scope)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return false;
        }

        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (Construction.IsAvailableStorage(world, owners[i], buildings[i]) && Construction.IsStorage(Construction.DefOf(sim.Content, buildings[i]))
                && scope.Covers(sim.Content, buildings[i]) && FreeOf(sim, world, owners[i], buildings[i]) > 0)
            {
                return true;
            }
        }

        return false;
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
    /// only (27.10.2026: an outpost's miners deliver on the outpost's land, everybody else to the main storages).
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
    /// The storage nearest to tile (<paramref name="x"/>, <paramref name="y"/>) (as <see cref="FindNearest(Simulation, int, int, DefId, EntityId, out int)"/>
    /// measures) that holds at least one <paramref name="item"/> nobody has planned to take (<see cref="AvailableFrom"/>), skipping
    /// storages <paramref name="holder"/> is banned from taking stock of; <see cref="EntityId.None"/> when there is none.
    /// <paramref name="available"/> is how many that storage has free.
    /// </summary>
    public static EntityId FindNearestHolding(Simulation sim, int x, int y, DefId item, EntityId holder, out int available) =>
        FindNearestHolding(sim, x, y, item, holder, StorageScope.Any, out available);

    /// <summary>
    /// <see cref="FindNearestHolding(Simulation, int, int, DefId, EntityId, out int)"/> among the storages of
    /// <paramref name="scope"/> only (28.10.2026: a workshop's input and a recruit's weapon come from the main storages,
    /// never from an outpost's stock, which only its cart carries away, <see cref="OutpostCarts"/>).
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
    /// Puts up to <paramref name="count"/> <paramref name="item"/> into <paramref name="storage"/> if it accepts them, no more than
    /// fit into its capacity (the stock now; the loads on their way are the walkers' to fit); returns how many went in.
    /// </summary>
    internal static int Deposit(Simulation sim, EntityId storage, DefId item, int count)
    {
        if (count <= 0 || !Accepts(sim, storage, item))
        {
            return 0;
        }

        GameWorld world = sim.World!;
        int added = (int)Math.Clamp(Math.Min(count, (long)CapacityOf(sim.Content, world.Buildings.Get(storage)) - TotalStored(world, storage)), 0, int.MaxValue);
        ref Inventory stock = ref world.Inventories.Get(storage);
        stock = stock.AddPile(item, added);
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

    /// <summary>Items of every kind <paramref name="storage"/> holds; 0 without an inventory.</summary>
    public static int TotalStored(GameWorld world, EntityId storage)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!world.Inventories.TryGet(storage, out Inventory stock))
        {
            return 0;
        }

        long total = 0;
        foreach (ItemSlot slot in stock.Backpack)
        {
            total += slot.Count;
        }

        return (int)Math.Min(int.MaxValue, total);
    }

    /// <summary>
    /// Puts up to <paramref name="count"/> <paramref name="item"/> into the main storages (<see cref="StorageScope.Main"/>)
    /// that accept it, in entity order; returns how many went in (the rest is the caller's to report). Every item that comes
    /// into the storages without a walk goes this way: loot and plunder, a refund and a demolished building's stock, the load
    /// of a resident who leaves. An outpost's stock is never one of them (P-120, audit C-5, 30.10.2026): only the outpost's
    /// miners put anything there.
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

    /// <summary>
    /// Checks the stock of a loaded storage building (or of a building without storage): a storage working at a level holds an
    /// inventory without equipment whose piles are distinct items (no gold), together at most its capacity; a building under
    /// construction or without storage holds none. The first problem, or null.
    /// </summary>
    internal static string? CheckStock(Simulation sim, GameWorld world, EntityId entity, Building building)
    {
        int capacity = CapacityOf(sim.Content, building);
        bool hasStock = world.Inventories.TryGet(entity, out Inventory stock);
        if (capacity == 0)
        {
            return hasStock ? $"Building {entity} stores nothing but has a stock." : null;
        }

        if (!hasStock || stock.Equipment.Count != 0)
        {
            return $"Storage {entity} must have a stock without equipment.";
        }

        var seen = new HashSet<DefId>();
        long total = 0;
        foreach (ItemSlot slot in stock.Backpack)
        {
            if (slot.IsEmpty)
            {
                continue;
            }

            if (Treasury.IsGold(sim.Content, slot.Item) || !seen.Add(slot.Item))
            {
                return $"Storage {entity} holds gold or two piles of {slot.Item}.";
            }

            total += slot.Count;
        }

        return total > capacity ? $"Storage {entity} holds {total} items, more than its {capacity}." : null;
    }

    // The room of an available storage (its capacity less its stock and the loads reserved into it).
    private static long FreeOf(Simulation sim, GameWorld world, EntityId storage, Building building) =>
        (long)CapacityOf(sim.Content, building) - TotalStored(world, storage)
        - world.Reservations.AmountReserved(ReservationTarget.OfBuilding(ReservationLayer.Storage, storage));
}

/// <summary>
/// Which storages a search covers (27.10.2026, ADR 0014 «Аванпост: вывоз»): every storage of the player
/// (<see cref="Any"/>), the main storages only (<see cref="Main"/>: never an outpost's stock; where an outpost's cart unloads), or the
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
