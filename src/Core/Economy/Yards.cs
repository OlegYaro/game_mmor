using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Logging;
using Core.Sim;

namespace Core.Economy;

/// <summary>
/// The storages' yards (wave 1b, ECO-053, CTRL-007, format v22): a resident whose load does not fit into the stacks of a main
/// storage leaves it in the storage's yard instead of standing with it in its hands, and takes other work. The goods "wait at
/// the storage": they go into its stacks by themselves as soon as there is room (<see cref="Update"/>), laborers carry them to
/// another storage with room (hands work "unload", <see cref="Jobs.JobKind.Tidy"/>), and they count for the stock limits. A
/// filter that refuses them later does not throw them out: they wait, and laborers carry them to a storage that takes them. They
/// are not used to pay, eat or trade until they are in a stack. An outpost has no yard: its miners wait for the convoy, as the
/// owner decided (28.10.2026). The state is <see cref="GameWorld.Yard"/>.
/// </summary>
public static class Yards
{
    /// <summary>Most items one yard entry may hold in a save (a sanity bound, not a balance number).</summary>
    public const int MaxSavedCount = 1_000_000;

    /// <summary>True when <paramref name="storage"/> has a yard: an available main storage of the player whose filter takes <paramref name="item"/>.</summary>
    public static bool TakesIntoYard(Simulation sim, EntityId storage, DefId item)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Buildings.TryGet(storage, out Building building) && building.Settlement == Building.PlayerSettlement
            && StorageScope.Main.Covers(sim.Content, building) && Storages.Accepts(sim, storage, item);
    }

    /// <summary>Items waiting in every yard.</summary>
    public static int TotalWaiting(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        int total = 0;
        foreach (YardEntry entry in world.Yard)
        {
            total += entry.Count;
        }

        return total;
    }

    /// <summary>
    /// The main storage nearest to (<paramref name="x"/>, <paramref name="y"/>) whose filter takes <paramref name="item"/>, room
    /// or not (a load that fits nowhere goes to its yard), skipping storages <paramref name="holder"/> is banned from.
    /// </summary>
    public static EntityId FindNearest(Simulation sim, int x, int y, DefId item, EntityId holder)
    {
        ArgumentNullException.ThrowIfNull(sim);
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
            if (buildings[i].Settlement != Building.PlayerSettlement || !Construction.IsStorage(Construction.DefOf(sim.Content, buildings[i]))
                || !StorageScope.Main.Covers(sim.Content, buildings[i]) || !Storages.Accepts(sim, owners[i], item))
            {
                continue;
            }

            long distance = Storages.DistanceSquared(sim.Content, buildings[i], x, y);
            if (distance < bestDistance
                && !world.Reservations.IsBanned(holder, Jobs.ReservationTarget.OfBuilding(Jobs.ReservationLayer.Storage, owners[i]), sim.Tick))
            {
                best = owners[i];
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>
    /// Every tick: a yard whose storage is gone (demolished, no storage of the player any more) delivers its goods to the main
    /// storages (what fits nowhere goes to the yard of the first main storage that takes it, else it is lost); every other yard
    /// puts what fits into its own storage's stacks while the storage takes the item. Goods its filter refuses wait until a
    /// laborer carries them off (<see cref="Jobs.JobKind.Tidy"/>) or the filter allows them again.
    /// </summary>
    internal static void Update(Simulation sim)
    {
        if (sim.World is not { Yard.Count: > 0 } world)
        {
            return;
        }

        foreach (YardEntry entry in world.Yard.ToArray())
        {
            if (IsYardOf(sim, world, entry.Storage))
            {
                int stored = Storages.Deposit(sim, entry.Storage, entry.Item, Math.Min(entry.Count, Storages.RoomFor(sim, entry.Storage, entry.Item)));
                world.AddToYard(entry.Storage, entry.Item, -stored);
                continue;
            }

            world.AddToYard(entry.Storage, entry.Item, -entry.Count);
            int left = entry.Count - Storages.DeliverToStorages(sim, entry.Item, entry.Count);
            EntityId other = left > 0 ? FirstYard(sim, world, entry.Item) : EntityId.None;
            if (other != EntityId.None)
            {
                world.AddToYard(other, entry.Item, left);
            }
            else if (left > 0)
            {
                world.Ledger.Add(LedgerFlow.Lost, entry.Item, left);
                sim.Log.Write(sim.Tick, LogLevel.Warning, EconomyRules.LogCategory, "{message}",
                    LogField.Of("message", $"{left} {sim.Content.Get(entry.Item).Id} waiting at {entry.Storage} are lost: no storage takes them"));
            }
        }
    }

    /// <summary>True while <paramref name="storage"/> is a main storage building of the player (built or not): its yard stays.</summary>
    internal static bool IsYardOf(Simulation sim, GameWorld world, EntityId storage) =>
        world.Buildings.TryGet(storage, out Building building) && building.Settlement == Building.PlayerSettlement
        && Construction.IsStorage(Construction.DefOf(sim.Content, building)) && StorageScope.Main.Covers(sim.Content, building);

    /// <summary>
    /// Puts <paramref name="count"/> <paramref name="item"/> into the yard of <paramref name="storage"/> (checked by the caller with
    /// <see cref="TakesIntoYard"/>).
    /// </summary>
    internal static void Leave(GameWorld world, EntityId storage, DefId item, int count)
    {
        if (count > 0)
        {
            world.AddToYard(storage, item, count);
        }
    }

    /// <summary>
    /// Takes up to <paramref name="count"/> <paramref name="item"/> out of the yard of <paramref name="storage"/>; returns how many
    /// came out.
    /// </summary>
    internal static int Take(GameWorld world, EntityId storage, DefId item, int count)
    {
        int taken = Math.Min(Math.Max(0, count), world.YardCount(storage, item));
        world.AddToYard(storage, item, -taken);
        return taken;
    }

    /// <summary>Loads the saved yards: storages of the player, items, counts 1..<see cref="MaxSavedCount"/>, strictly ascending.</summary>
    /// <exception cref="ArgumentException">An entry is inconsistent or out of order.</exception>
    internal static void Restore(Simulation sim, IReadOnlyList<YardEntry> yard)
    {
        GameWorld world = sim.World!;
        YardEntry? previous = null;
        foreach (YardEntry entry in yard)
        {
            bool storageOk = world.Buildings.TryGet(entry.Storage, out Building building) && building.Settlement == Building.PlayerSettlement
                && Construction.IsStorage(Construction.DefOf(sim.Content, building));
            bool itemOk = entry.Item.Value >= 1 && entry.Item.Value <= sim.Content.Count && sim.Content.Get(entry.Item) is ItemDef
                && !Treasury.IsGold(sim.Content, entry.Item);
            bool ordered = previous is not { } p || p.Storage.Index < entry.Storage.Index
                || (p.Storage.Index == entry.Storage.Index && p.Storage.Generation < entry.Storage.Generation)
                || (p.Storage == entry.Storage && p.Item.Value < entry.Item.Value);
            if (!storageOk || !itemOk || entry.Count < 1 || entry.Count > MaxSavedCount || !ordered)
            {
                throw new ArgumentException($"Yard entry {entry} is no player storage's, has no item or count, or is out of order.", nameof(yard));
            }

            world.AddToYard(entry.Storage, entry.Item, entry.Count);
            previous = entry;
        }
    }

    /// <summary>The first main storage (entity order) whose yard takes <paramref name="item"/>; <see cref="EntityId.None"/> when none does.</summary>
    internal static EntityId FirstYard(Simulation sim, GameWorld world, DefId item)
    {
        foreach (EntityId owner in world.Buildings.Entities)
        {
            if (TakesIntoYard(sim, owner, item) && Construction.IsStorage(Construction.DefOf(sim.Content, world.Buildings.Get(owner))))
            {
                return owner;
            }
        }

        return EntityId.None;
    }
}
