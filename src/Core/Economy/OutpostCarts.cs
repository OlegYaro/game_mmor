using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Logging;
using Core.Pathfinding;
using Core.Sim;

namespace Core.Economy;

/// <summary>
/// An outpost's cart on its way (step 2 wave 2.4б, CUT-11, ADR 0041; <see cref="OutpostCarts"/>): the goods it took out of the
/// outpost's stock and the walking path it follows to a main storage. Saved and hashed with the economy.
/// </summary>
/// <param name="Outpost">The outpost that sent it (it may be gone since: the cart still delivers).</param>
/// <param name="Storage">The main storage it heads for (it may be gone by the time it arrives: the cart puts its goods into the nearest others).</param>
/// <param name="DepartTick">The tick it left.</param>
/// <param name="ArriveTick">The tick it reaches the end of <paramref name="Path"/>; from then on it stands there until it is empty.</param>
/// <param name="Path">Tile indices (<c>y * size + x</c>) of its route, start (next to the outpost) first, end (next to the storage) last.</param>
/// <param name="Load">The goods it carries, one entry per item in item order, each count above 0.</param>
public sealed record OutpostCart(EntityId Outpost, EntityId Storage, long DepartTick, long ArriveTick, IReadOnlyList<int> Path, IReadOnlyList<ItemSlot> Load)
{
    /// <summary>The items it carries.</summary>
    public int Count()
    {
        int count = 0;
        foreach (ItemSlot slot in Load)
        {
            count += slot.Count;
        }

        return count;
    }

    /// <summary>Writes the cart for the state hash.</summary>
    internal void WriteState(StateWriter writer)
    {
        Outpost.WriteState(writer);
        Storage.WriteState(writer);
        writer.WriteInt64(DepartTick);
        writer.WriteInt64(ArriveTick);
        writer.WriteInt32(Path.Count);
        foreach (int tile in Path)
        {
            writer.WriteInt32(tile);
        }

        writer.WriteInt32(Load.Count);
        foreach (ItemSlot slot in Load)
        {
            writer.WriteInt32(slot.Item.Value);
            writer.WriteInt32(slot.Count);
        }
    }
}

/// <summary>What an outpost's cart does now, for the outpost's card (<see cref="OutpostCarts.StatusOf"/>).</summary>
public enum OutpostCartState : byte
{
    /// <summary>Not an outpost of the player.</summary>
    None = 0,

    /// <summary>No cart out: the next one leaves at <see cref="OutpostCartStatus.Tick"/> (when the stock holds anything then).</summary>
    Scheduled = 1,

    /// <summary>The cart is on the road and arrives at <see cref="OutpostCartStatus.Tick"/>.</summary>
    OnRoad = 2,

    /// <summary>The cart stands at the storages, which are full; it tries again at <see cref="OutpostCartStatus.Tick"/>.</summary>
    WaitsForRoom = 3,

    /// <summary>No walking path leads from the outpost to a main storage: no cart leaves.</summary>
    NoRoad = 4,
}

/// <summary>The cart of an outpost now.</summary>
/// <param name="State">What it does.</param>
/// <param name="Tick">The tick of the next change (see <see cref="OutpostCartState"/>); 0 for none.</param>
/// <param name="Load">The items on the cart out; 0 without one.</param>
public readonly record struct OutpostCartStatus(OutpostCartState State, long Tick, int Load);

/// <summary>
/// The outposts' carts (step 2 wave 2.4б, CUT-11, ADR 0041, P-272…P-274; they replaced the convoy of ADR 0009/0014): once a day,
/// in the first tick of <see cref="OutpostCartDef.Hour"/>, every finished outpost of the player (<see cref="Outposts.IsOutpost"/>)
/// whose stock holds anything and that has no cart out sends one. It takes up to <see cref="OutpostCartDef.Capacity"/> items out
/// of the stock, in item order, and follows the cheapest walking path (the residents' pathfinder, so roads make it faster) from
/// the outpost to the nearest main storage it can reach; it takes the path's cost times <see cref="OutpostCartDef.TicksPerTile"/>
/// (per straight step of plain ground). Without such a path no cart leaves and the goods stay. No garrison is needed and the
/// player gives no orders.
/// </summary>
/// <remarks>
/// On arrival the cart puts its goods into the main storages nearest to the end of its path first, as far as each has room
/// (<see cref="Storages.RoomFor"/>); what finds none stays on the cart, which stands there and tries again every hour, and is gone
/// once empty. A cart whose outpost or storage is gone goes on the same way. Raids do not attack it. Its goods count as on their
/// way for the stock limits (<see cref="StockLimits.OnTheWay"/>).
/// </remarks>
public static class OutpostCarts
{
    /// <summary>The cart out of <paramref name="outpost"/>, or null.</summary>
    public static OutpostCart? CartOf(GameWorld world, EntityId outpost)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (OutpostCart cart in world.Carts)
        {
            if (cart.Outpost == outpost)
            {
                return cart;
            }
        }

        return null;
    }

    /// <summary>The first tick of <see cref="OutpostCartDef.Hour"/> still ahead, today's or else tomorrow's.</summary>
    public static long NextDepartTick(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int hour = sim.Content.Economy.OutpostCart.Hour;
        long today = sim.Calendar.FirstTickOf(sim.Now.Day, hour);
        return sim.Tick < today ? today : sim.Calendar.FirstTickOf(sim.Now.Day + 1, hour);
    }

    /// <summary>What the cart of <paramref name="outpost"/> does now (read-only; the "no road" check asks the connectivity, not a search).</summary>
    public static OutpostCartStatus StatusOf(Simulation sim, EntityId outpost)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Buildings.TryGet(outpost, out Building building) || building.Settlement != Building.PlayerSettlement
            || !Outposts.IsOutpost(Construction.DefOf(sim.Content, building)))
        {
            return default;
        }

        if (CartOf(world, outpost) is { } cart)
        {
            return sim.Tick < cart.ArriveTick
                ? new OutpostCartStatus(OutpostCartState.OnRoad, cart.ArriveTick, cart.Count())
                : new OutpostCartStatus(OutpostCartState.WaitsForRoom, NextTry(sim, cart), cart.Count());
        }

        return HasRoad(sim, world, building)
            ? new OutpostCartStatus(OutpostCartState.Scheduled, NextDepartTick(sim), 0)
            : new OutpostCartStatus(OutpostCartState.NoRoad, 0, 0);
    }

    /// <summary>
    /// Where <paramref name="cart"/> is at <paramref name="tick"/> along its path: the tile it last passed, the next one and the share
    /// of the step between them in thousandths (the path's tiles are spread evenly over the travel time). At the end once arrived.
    /// </summary>
    public static (int From, int To, int Permille) PlaceOf(OutpostCart cart, long tick)
    {
        ArgumentNullException.ThrowIfNull(cart);
        int steps = cart.Path.Count - 1;
        long travel = cart.ArriveTick - cart.DepartTick;
        if (steps <= 0 || travel <= 0 || tick >= cart.ArriveTick)
        {
            return (cart.Path[^1], cart.Path[^1], 0);
        }

        long done = Math.Max(0, tick - cart.DepartTick) * steps * 1000 / travel;
        int step = (int)(done / 1000);
        return (cart.Path[step], cart.Path[step + 1], (int)(done % 1000));
    }

    /// <summary>
    /// Economy system part, every tick: the carts at their storages unload (on arrival, then every hour), then in the first tick of
    /// the carts' hour the outposts send theirs (see the class summary).
    /// </summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        List<OutpostCart> carts = world.CartsList;
        for (int i = 0; i < carts.Count; i++)
        {
            OutpostCart cart = carts[i];
            if (sim.Tick < cart.ArriveTick || (sim.Tick - cart.ArriveTick) % TicksPerHour(sim) != 0)
            {
                continue;
            }

            OutpostCart rest = Unload(sim, world, cart);
            if (rest.Load.Count == 0)
            {
                carts.RemoveAt(i);
                i--;
            }
            else
            {
                carts[i] = rest;
            }
        }

        if (sim.Tick == sim.Calendar.FirstTickOf(sim.Now.Day, sim.Content.Economy.OutpostCart.Hour))
        {
            Dispatch(sim, world);
        }
    }

    /// <summary>Loads the saved carts after the buildings, validating them.</summary>
    /// <exception cref="ArgumentException">A cart is malformed.</exception>
    internal static void Restore(Simulation sim, WorldState state)
    {
        GameWorld world = sim.World!;
        int tiles = world.Size * world.Size;
        foreach (OutpostCart cart in state.Carts ?? [])
        {
            string? problem = Check(sim, cart, tiles) ?? (CartOf(world, cart.Outpost) is null ? null : "a second cart of its outpost");
            if (problem is not null)
            {
                throw new ArgumentException($"Cart of outpost {cart.Outpost} is invalid: {problem}.", nameof(state));
            }

            world.CartsList.Add(cart);
        }
    }

    // The first problem of a saved cart, or null.
    private static string? Check(Simulation sim, OutpostCart cart, int tiles)
    {
        if (!cart.Outpost.IsValid || !cart.Storage.IsValid || cart.DepartTick < 0 || cart.DepartTick > sim.Tick || cart.ArriveTick <= cart.DepartTick)
        {
            return "its outpost, storage or ticks";
        }

        if (cart.Path is null || cart.Path.Count == 0 || cart.Path.Any(tile => tile < 0 || tile >= tiles))
        {
            return "its path";
        }

        long total = 0;
        var seen = new HashSet<DefId>();
        foreach (ItemSlot slot in cart.Load ?? [])
        {
            if (slot.Count <= 0 || slot.Item.Value < 1 || slot.Item.Value > sim.Content.Count || sim.Content.Get(slot.Item) is not ItemDef
                || Treasury.IsGold(sim.Content, slot.Item) || !seen.Add(slot.Item))
            {
                return "its load";
            }

            total += slot.Count;
        }

        return total == 0 || total > OutpostCartDef.MaxCapacity ? "its load" : null;
    }

    // Every finished outpost of the player with goods and no cart out sends one, in entity order.
    private static void Dispatch(Simulation sim, GameWorld world)
    {
        OutpostCartDef rules = sim.Content.Economy.OutpostCart;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            EntityId outpost = owners[i];
            Building building = buildings[i];
            if (building.Settlement != Building.PlayerSettlement || !Outposts.IsOutpost(Construction.DefOf(sim.Content, building))
                || !Construction.IsAvailableStorage(world, outpost, building) || CartOf(world, outpost) is not null || Storages.TotalStored(world, outpost) == 0)
            {
                continue;
            }

            if (!TryPlanRoute(sim, world, building, out EntityId storage, out List<int> path, out int cost))
            {
                Log(sim, LogLevel.Warning, $"Outpost {outpost} sends no cart: no road leads to a main storage");
                continue;
            }

            List<ItemSlot> load = Take(sim, world, outpost, rules.Capacity);
            long travel = Math.Max(1, (((long)cost * rules.TicksPerTile) + PathCosts.Straight - 1) / PathCosts.Straight);
            var cart = new OutpostCart(outpost, storage, sim.Tick, sim.Tick + travel, path.ToArray(), load);
            world.CartsList.Add(cart);
            Log(sim, LogLevel.Info, $"Outpost {outpost} sends a cart with {cart.Count()} items to storage {storage}, {path.Count} tiles, arrives at tick {cart.ArriveTick}");
        }
    }

    // Up to `capacity` items out of the outpost's stock, in item order.
    private static List<ItemSlot> Take(Simulation sim, GameWorld world, EntityId outpost, int capacity)
    {
        var items = new List<DefId>();
        foreach (ItemSlot slot in world.Inventories.Get(outpost).Backpack)
        {
            if (!slot.IsEmpty && !items.Contains(slot.Item))
            {
                items.Add(slot.Item);
            }
        }

        items.Sort((a, b) => a.Value.CompareTo(b.Value));
        var load = new List<ItemSlot>();
        int left = capacity;
        foreach (DefId item in items)
        {
            int taken = left == 0 ? 0 : Storages.Withdraw(sim, outpost, item, left);
            if (taken > 0)
            {
                load.Add(new ItemSlot(item, taken));
                left -= taken;
            }
        }

        return load;
    }

    // The goods go into the main storages nearest to the cart's end tile first, as far as each has room; the rest stays on the cart.
    private static OutpostCart Unload(Simulation sim, GameWorld world, OutpostCart cart)
    {
        PassabilityGrid grid = world.Pathfinder.Grid;
        List<EntityId> storages = MainStorages(sim, world, grid.XOf(cart.Path[^1]), grid.YOf(cart.Path[^1]));
        var rest = new List<ItemSlot>();
        int stored = 0;
        foreach (ItemSlot slot in cart.Load)
        {
            int left = slot.Count;
            foreach (EntityId storage in storages)
            {
                left -= Storages.Deposit(sim, storage, slot.Item, Math.Min(left, Storages.RoomFor(sim, storage, slot.Item)));
                if (left == 0)
                {
                    break;
                }
            }

            stored += slot.Count - left;
            if (left > 0)
            {
                rest.Add(slot with { Count = left });
            }
        }

        OutpostCart after = cart with { Load = rest };
        if (stored > 0 || rest.Count > 0)
        {
            Log(sim, rest.Count == 0 ? LogLevel.Info : LogLevel.Warning, rest.Count == 0
                ? $"The cart of outpost {cart.Outpost} stored {stored} items and is gone"
                : $"The cart of outpost {cart.Outpost} stored {stored} items; {after.Count()} wait for room");
        }

        return after;
    }

    // The available main storages of the player, nearest to (x, y) first (squared distance to the footprint, ties to the lower index).
    private static List<EntityId> MainStorages(Simulation sim, GameWorld world, int x, int y)
    {
        var found = new List<(long Distance, int Index, EntityId Storage)>();
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building building = buildings[i];
            if (Construction.IsAvailableStorage(world, owners[i], building) && Construction.IsStorage(Construction.DefOf(sim.Content, building))
                && StorageScope.Main.Covers(sim.Content, building))
            {
                found.Add((Storages.DistanceSquared(sim.Content, building, x, y), owners[i].Index, owners[i]));
            }
        }

        found.Sort((a, b) => a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) : a.Index.CompareTo(b.Index));
        return found.ConvertAll(f => f.Storage);
    }

    // The cheapest walking path from a tile next to the outpost to a tile next to the nearest main storage it reaches (the storages
    // nearest to the outpost's middle first; for each, the free tiles around the outpost in row order).
    private static bool TryPlanRoute(Simulation sim, GameWorld world, Building outpost, out EntityId storage, out List<int> path, out int cost)
    {
        (storage, path, cost) = (EntityId.None, [], 0);
        Pathfinder pathfinder = world.Pathfinder;
        (int midX, int midY) = Middle(sim, outpost);
        List<int> starts = StartTiles(sim, world, outpost);
        foreach (EntityId candidate in MainStorages(sim, world, midX, midY))
        {
            Building target = world.Buildings.Get(candidate);
            var tried = new List<int>();
            foreach (int start in starts)
            {
                int component = pathfinder.Connectivity.GetComponent(start);
                if (tried.Contains(component))
                {
                    continue;
                }

                tried.Add(component);
                int goal = JobSearch.ApproachTile(sim.Content, world, target, pathfinder.Grid.XOf(start), pathfinder.Grid.YOf(start), component);
                if (goal < 0)
                {
                    continue;
                }

                PathResult result = AgentMovement.FindPath(pathfinder, start, goal, JobRules.WorkRange, path);
                if (result.Status == PathStatus.Found)
                {
                    (storage, cost) = (candidate, result.Cost);
                    return true;
                }
            }
        }

        path.Clear();
        return false;
    }

    // True when a free tile next to the outpost shares its component with a tile next to some main storage (no search).
    private static bool HasRoad(Simulation sim, GameWorld world, Building outpost)
    {
        List<int> starts = StartTiles(sim, world, outpost);
        (int midX, int midY) = Middle(sim, outpost);
        PassabilityGrid grid = world.Pathfinder.Grid;
        foreach (EntityId candidate in MainStorages(sim, world, midX, midY))
        {
            Building target = world.Buildings.Get(candidate);
            foreach (int start in starts)
            {
                if (JobSearch.ApproachTile(sim.Content, world, target, grid.XOf(start), grid.YOf(start), world.Pathfinder.Connectivity.GetComponent(start)) >= 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // The passable tiles of the ring around the outpost's footprint, in row order.
    private static List<int> StartTiles(Simulation sim, GameWorld world, Building outpost)
    {
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, outpost), outpost.Rotation);
        PassabilityGrid grid = world.Pathfinder.Grid;
        var tiles = new List<int>();
        for (int y = outpost.Y - 1; y <= outpost.Y + height; y++)
        {
            for (int x = outpost.X - 1; x <= outpost.X + width; x++)
            {
                bool inside = x >= outpost.X && x < outpost.X + width && y >= outpost.Y && y < outpost.Y + height;
                if (!inside && grid.Contains(x, y) && world.Pathfinder.Connectivity.GetComponent(grid.Index(x, y)) != ConnectivityMap.NoComponent)
                {
                    tiles.Add(grid.Index(x, y));
                }
            }
        }

        return tiles;
    }

    private static (int X, int Y) Middle(Simulation sim, Building building)
    {
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, building), building.Rotation);
        return (building.X + ((width - 1) / 2), building.Y + ((height - 1) / 2));
    }

    // The tick a cart standing at the storages tries again: the next whole hour after its arrival.
    private static long NextTry(Simulation sim, OutpostCart cart)
    {
        long hour = TicksPerHour(sim);
        long since = sim.Tick - cart.ArriveTick;
        return cart.ArriveTick + (((since / hour) + 1) * hour);
    }

    private static long TicksPerHour(Simulation sim) => Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);

    private static void Log(Simulation sim, LogLevel level, string message) =>
        sim.Log.Write(sim.Tick, level, EconomyRules.LogCategory, "{message}", LogField.Of("message", message));
}
