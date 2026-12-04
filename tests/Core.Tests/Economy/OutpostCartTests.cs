using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Save;
using Core.Sim;
using Core.Tests.Buildings;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Economy;

/// <summary>
/// The outpost's cart (step 2 wave 2.4б, CUT-11, ADR 0041, P-272…P-274; <see cref="OutpostCarts"/>): once a day at the carts' hour a
/// finished outpost with goods sends a cart along a walking path to the nearest main storage, without a garrison and without an order;
/// it arrives after the path's time, puts the goods in, waits at full storages and tries again every hour. The settlement of
/// <see cref="OutpostTests"/>: a campfire and a storage near the hero, the outpost next to the far vein.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class OutpostCartTests
{
    private static OutpostCartDef Rules(Simulation sim) => sim.Content.Economy.OutpostCart;

    private static long Hour(Simulation sim) => sim.Calendar.TicksPerDay / Calendar.HoursPerDay;

    // The settlement with its storage and a finished outpost (no mine: the outpost may be demolished).
    private static (Simulation Sim, EntityId Storage, EntityId Outpost) NewOutpost()
    {
        (Simulation sim, EntityId storage) = OutpostTests.NewSettlement();
        EntityId outpost = OutpostTests.PlaceOutpost(sim);
        StepUntilActive(sim, outpost);
        return (sim, storage, outpost);
    }

    // Steps to the first tick of the carts' hour still ahead (the cart leaves in it).
    private static long StepToDeparture(Simulation sim)
    {
        long departs = OutpostCarts.NextDepartTick(sim);
        Residents.ResidentTestWorld.StepTo(sim, departs);
        Assert.Equal(departs, sim.Tick);
        return departs;
    }

    // The Chebyshev distance from a tile to the nearest footprint tile of a building.
    private static int DistanceTo(Simulation sim, EntityId building, int tile)
    {
        GameWorld world = sim.World!;
        (int x, int y) = (tile % world.Size, tile / world.Size);
        (int nx, int ny) = Storages.NearestTile(sim.Content, world.Buildings.Get(building), x, y);
        return AgentMovement.Distance(x, y, nx, ny);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-ECO-01")]
    public void TheCartLeavesAtTheHourWithTheStockAndDeliversToTheMainStorageAfterThePathTime()
    {
        (Simulation sim, EntityId storage, EntityId outpost, _) = OutpostTests.NewOutpostMine();
        GameWorld world = sim.World!;
        Assert.Equal((6, 500, 6), (Rules(sim).Hour, Rules(sim).Capacity, Rules(sim).TicksPerTile)); // P-272…P-274
        Fill(sim, outpost, "ore", 120);
        Fill(sim, outpost, "stone", 30);
        int before = Stored(sim, storage, "ore");
        Assert.Empty(WorkCrews.Of(world, outpost)); // no garrison: the cart needs none
        long departs = OutpostCarts.NextDepartTick(sim);
        Assert.Equal(new OutpostCartStatus(OutpostCartState.Scheduled, departs, 0), OutpostCarts.StatusOf(sim, outpost));
        Assert.Equal(Rules(sim).Hour, sim.Calendar.At(departs).Hour);

        // The tick before the hour nothing moves; in the hour's first tick the cart leaves with everything, in item order.
        Residents.ResidentTestWorld.StepTo(sim, departs - 1);
        Assert.Empty(world.Carts);
        sim.Step();
        OutpostCart cart = Assert.Single(world.Carts);
        Assert.Equal((outpost, storage, departs), (cart.Outpost, cart.Storage, cart.DepartTick));
        Assert.Equal(cart.Load.OrderBy(s => s.Item.Value), cart.Load);
        Assert.Equal(new Dictionary<DefId, int> { [Item(sim, "ore")] = 120, [Item(sim, "stone")] = 30 }, cart.Load.ToDictionary(s => s.Item, s => s.Count));
        Assert.Equal(0, Storages.TotalStored(world, outpost));

        // Its path leads from the outpost to the storage, and the time follows it (a straight plain step takes ticksPerTile).
        Assert.True(cart.Path.Count > 2);
        Assert.Equal(1, DistanceTo(sim, outpost, cart.Path[0]));
        Assert.Equal(1, DistanceTo(sim, storage, cart.Path[^1]));
        long travel = cart.ArriveTick - cart.DepartTick;
        Assert.InRange(travel, 1, (cart.Path.Count - 1) * (long)Rules(sim).TicksPerTile * PathCostsDiagonal / Core.Pathfinding.PathCosts.Straight + 1);
        Assert.Equal(new OutpostCartStatus(OutpostCartState.OnRoad, cart.ArriveTick, 150), OutpostCarts.StatusOf(sim, outpost));

        // On the road the goods count for the stock limits as on their way.
        Assert.Equal(120, StockLimits.OnTheWay(sim, StockLimits.IndexOf(sim.Content, Item(sim, "ore"))));
        (int from, int to, int permille) = OutpostCarts.PlaceOf(cart, cart.DepartTick + (travel / 2));
        Assert.Contains(from, cart.Path);
        Assert.Contains(to, cart.Path);
        Assert.InRange(permille, 0, 999);

        Residents.ResidentTestWorld.StepTo(sim, cart.ArriveTick - 1);
        Assert.Equal(before, Stored(sim, storage, "ore"));
        sim.Step();
        Assert.Empty(world.Carts);
        Assert.Equal(before + 120, Stored(sim, storage, "ore"));
        Assert.Equal(30, Stored(sim, storage, "stone"));
    }

    // The most a step costs on plain ground against a straight one (a diagonal step), for the bound of the travel time.
    private const int PathCostsDiagonal = Core.Pathfinding.PathCosts.DiagonalBase;

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    public void AnEmptyOutpostSendsNothingAndACartTakesAtMostItsCapacity()
    {
        (Simulation sim, _, EntityId outpost) = NewOutpost();
        GameWorld world = sim.World!;
        long departs = StepToDeparture(sim);
        Assert.Empty(world.Carts);
        Assert.Equal(new OutpostCartStatus(OutpostCartState.Scheduled, departs + sim.Calendar.TicksPerDay, 0), OutpostCarts.StatusOf(sim, outpost));

        // A full outpost (500 units) fills one cart of 500.
        FillUp(sim, outpost, "ore");
        Assert.Equal(500, Storages.TotalStored(world, outpost));
        StepToDeparture(sim);
        Assert.Equal(Rules(sim).Capacity, Assert.Single(world.Carts).Count());
        Assert.Equal(500 - Rules(sim).Capacity, Storages.TotalStored(world, outpost));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-ECO-01")]
    public void FullStoragesKeepTheCartWaitingItTriesEveryHourAndAnOutpostHasOneCart()
    {
        (Simulation sim, EntityId storage, EntityId outpost) = NewOutpost();
        GameWorld world = sim.World!;
        FillUp(sim, storage, "stone");
        Fill(sim, outpost, "ore", 50);
        StepToDeparture(sim);
        OutpostCart cart = Assert.Single(world.Carts);
        Residents.ResidentTestWorld.StepTo(sim, cart.ArriveTick);

        // At the storage: nothing fits, the cart stands there with its load.
        Assert.Equal(50, Assert.Single(world.Carts).Count());
        OutpostCartStatus waits = OutpostCarts.StatusOf(sim, outpost);
        Assert.Equal((OutpostCartState.WaitsForRoom, cart.ArriveTick + Hour(sim), 50), (waits.State, waits.Tick, waits.Load));

        // The next day the outpost has goods again but sends no second cart.
        Fill(sim, outpost, "ore", 30);
        StepToDeparture(sim);
        Assert.Single(world.Carts);
        Assert.Equal(30, Stored(sim, outpost, "ore"));

        // Room for 40: in the next whole hour since its arrival 40 go in, 10 wait; room for the rest: the cart is gone.
        Assert.Equal(40, Storages.Withdraw(sim, storage, Item(sim, "stone"), 40));
        long next = OutpostCarts.StatusOf(sim, outpost).Tick;
        Assert.Equal(0, (next - cart.ArriveTick) % Hour(sim));
        Residents.ResidentTestWorld.StepTo(sim, next);
        Assert.Equal(10, Assert.Single(world.Carts).Count());
        Assert.Equal(40, Stored(sim, storage, "ore"));
        Storages.Withdraw(sim, storage, Item(sim, "stone"), 100);
        Residents.ResidentTestWorld.StepTo(sim, next + Hour(sim));
        Assert.Empty(world.Carts);
        Assert.Equal(50, Stored(sim, storage, "ore"));

        // The outpost's own 30 leave with the next day's cart.
        StepToDeparture(sim);
        Assert.Equal(30, Assert.Single(world.Carts).Count());
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    public void WithoutAMainStorageToReachNoCartLeavesAndTheGoodsStay()
    {
        (Simulation sim, EntityId storage, EntityId outpost) = NewOutpost();
        GameWorld world = sim.World!;
        Fill(sim, outpost, "ore", 20);
        Assert.Equal(BuildResult.Ok, Order(sim, new DemolishBuildingCommand(storage)).Result);
        Assert.Equal(new OutpostCartStatus(OutpostCartState.NoRoad, 0, 0), OutpostCarts.StatusOf(sim, outpost));
        StepToDeparture(sim);
        Assert.Empty(world.Carts);
        Assert.Equal(20, Stored(sim, outpost, "ore"));

        // A storage again: the next day the cart goes.
        EntityId again = Build(sim, "storage");
        Assert.Equal(OutpostCartState.Scheduled, OutpostCarts.StatusOf(sim, outpost).State);
        StepToDeparture(sim);
        Assert.Equal(again, Assert.Single(world.Carts).Storage);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-BUILD-05")]
    public void ACartOnTheRoadStillDeliversWhenItsOutpostIsDemolished()
    {
        (Simulation sim, EntityId storage, EntityId outpost) = NewOutpost();
        GameWorld world = sim.World!;
        Fill(sim, outpost, "ore", 40);
        StepToDeparture(sim);
        OutpostCart cart = Assert.Single(world.Carts);
        Assert.Equal(BuildResult.Ok, Order(sim, new DemolishBuildingCommand(outpost)).Result);
        Assert.False(world.Buildings.Has(outpost));
        Assert.Equal(OutpostCartState.None, OutpostCarts.StatusOf(sim, outpost).State);

        Residents.ResidentTestWorld.StepTo(sim, cart.ArriveTick);
        Assert.Empty(world.Carts);
        Assert.Equal(40, Stored(sim, storage, "ore"));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-BUILD-05")]
    public void ACartWhoseStorageIsDemolishedUnloadsIntoTheNearestOther()
    {
        (Simulation sim, EntityId first, EntityId outpost) = NewOutpost();
        GameWorld world = sim.World!;
        EntityId second = Build(sim, "storage");
        Fill(sim, outpost, "ore", 40);
        StepToDeparture(sim);
        OutpostCart cart = Assert.Single(world.Carts);
        EntityId other = cart.Storage == first ? second : first;
        Assert.Equal(BuildResult.Ok, Order(sim, new DemolishBuildingCommand(cart.Storage)).Result);
        int before = Stored(sim, other, "ore");

        Residents.ResidentTestWorld.StepTo(sim, cart.ArriveTick);
        Assert.Empty(world.Carts);
        Assert.Equal(before + 40, Stored(sim, other, "ore"));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void ASaveOnTheRoadLoadsWithTheCartAndRunsOnTickForTick()
    {
        (Simulation sim, EntityId storage, EntityId outpost, _) = OutpostTests.NewOutpostMine();
        Fill(sim, outpost, "ore", 25);
        StepToDeparture(sim);
        sim.Step(3);
        OutpostCart cart = Assert.Single(sim.World!.Carts);

        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, OutpostTests.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        OutpostCart saved = Assert.Single(copy.World!.Carts);
        Assert.Equal((cart.Outpost, cart.Storage, cart.DepartTick, cart.ArriveTick), (saved.Outpost, saved.Storage, saved.DepartTick, saved.ArriveTick));
        Assert.Equal(cart.Path, saved.Path);
        Assert.Equal(cart.Load, saved.Load);
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));

        while (sim.Tick <= cart.ArriveTick + 1)
        {
            sim.Step();
            copy.Step();
            Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        }

        Assert.Empty(copy.World.Carts);
        Assert.Equal(Stored(sim, storage, "ore"), Stored(copy, storage, "ore"));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void AMalformedSavedCartIsRefused()
    {
        (Simulation sim, _, EntityId outpost) = NewOutpost();
        Fill(sim, outpost, "ore", 25);
        StepToDeparture(sim);
        OutpostCart cart = Assert.Single(sim.World!.Carts);
        SimulationState state = sim.CaptureState();
        OutpostCart[] broken =
        [
            cart with { Path = [] },
            cart with { Path = [-1] },
            cart with { Load = [] },
            cart with { Load = [new ItemSlot(Item(sim, "ore"), 0)] },
            cart with { Load = [new ItemSlot(Item(sim, "gold"), 5)] },
            cart with { ArriveTick = cart.DepartTick },
            cart with { DepartTick = sim.Tick + 1, ArriveTick = sim.Tick + 50 },
        ];
        foreach (OutpostCart bad in broken)
        {
            Assert.Throws<ArgumentException>(() => Simulation.Restore(OutpostTests.Content, state with { World = state.World! with { Carts = [bad] } }));
        }

        Assert.Throws<ArgumentException>(() => Simulation.Restore(OutpostTests.Content, state with { World = state.World! with { Carts = [cart, cart] } }));
        Assert.Single(Simulation.Restore(OutpostTests.Content, state).World!.Carts);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-ECO-02")]
    public void TheMineKeepsDeliveringIntoTheOutpostWhoseStockNeverPassesItsCapacity()
    {
        (Simulation sim, EntityId storage, EntityId outpost, _) = OutpostTests.NewOutpostMine();
        GameWorld world = sim.World!;
        int capacity = Storages.CapacityOf(sim.Content, world.Buildings.Get(outpost));
        sim.Enqueue(new SetStockLimitCommand("ore", -1)); // no hold: the miners mine whatever the stock
        Fill(sim, storage, "vegetable", 200); // food for the miners' days
        EntityId[] miners = [Jobs.MineJobTests.SpawnMiner(sim), Jobs.MineJobTests.SpawnMiner(sim)];
        StepUntil(sim, () => Stored(sim, outpost, "ore") > 0, 20_000);
        StepToDeparture(sim);
        Fill(sim, outpost, "ore", RoomLeft(sim, outpost) - 20);

        // Until the cart's hour the miners fill the outpost to its capacity and wait for the cart, never beyond it.
        long departs = OutpostCarts.NextDepartTick(sim);
        int most = 0;
        bool waited = false;
        while (sim.Tick < departs - 1)
        {
            sim.Step();
            most = Math.Max(most, Storages.TotalStored(world, outpost));
            waited |= miners.Any(m => JobBoard.IdleReasonOf(sim, m).Cause == IdleCause.OutpostFull);
        }

        Assert.Equal(capacity, most);
        Assert.True(waited, "a miner waited for the cart at the full outpost");

        // The cart takes the full stock; the miners go on filling the outpost, the cart puts the ore into the main storage.
        int before = Stored(sim, storage, "ore");
        sim.Step();
        Assert.Equal(Rules(sim).Capacity, Assert.Single(world.Carts).Count());
        long end = departs + (sim.Calendar.TicksPerDay / 2);
        while (sim.Tick < end)
        {
            sim.Step();
            Assert.True(Storages.TotalStored(world, outpost) <= capacity);
        }

        Assert.Empty(world.Carts);
        Assert.Equal(before + Rules(sim).Capacity, Stored(sim, storage, "ore"));
        Assert.True(Stored(sim, outpost, "ore") > 0, "the miners went on after the cart left");
    }
}
