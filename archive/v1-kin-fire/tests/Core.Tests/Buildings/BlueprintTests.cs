using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Buildings;

/// <summary>
/// Step 3a wave 3a.1, A1-03 «Чертежи впрок»: a placement without its materials is a blueprint that takes them as they come, in queue
/// order; its cancel is free; it raises the hold of what it lacks; at most <see cref="ConstructionBalanceDef.BlueprintLimit"/> wait for
/// materials; the settlement center keeps the strict rules.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class BlueprintTests
{
    [Fact]
    [Trait("Req", "FR-BUILD-02")]
    public void AnOrderWithoutTheMaterialsWaitsAndTakesThemAsTheyCome()
    {
        Simulation sim = PlacementTests.RevealedWithCenterAt((32, 32), out _);
        (int x, int y) = SpotWithoutMaterials(sim, "house");
        Assert.Equal(PlacementResult.Refuse(BuildResult.NotEnoughMaterials), Construction.CheckPlacement(sim, "house", x, y, 0));
        Assert.Equal(PlacementResult.Valid with { Waits = true }, Construction.CheckOrder(sim, "house", x, y, 0));

        EntityId house = Place(sim, "house", x, y, give: false);

        Assert.True(sim.Content.TryGet("house", out BuildingDef def));
        int buildTicks = def.Levels[0].BuildTicks;
        Assert.True(Blueprints.IsWaiting(sim.World!, house));
        Assert.Equal([new ItemAmountDef("wood", 20)], Blueprints.StatusOf(sim, house)!.Value.Missing);
        sim.Step(30);
        Assert.Equal((BuildingState.Constructing, buildTicks), (BuildingOf(sim, house).State, BuildingOf(sim, house).TicksLeft));

        // Half of it comes: the site takes it at once, the stock is empty again, the countdown still waits.
        Give(sim, "wood", 12);
        sim.Step();
        Assert.Equal(0, Count(sim, "wood"));
        Assert.Equal([12], Blueprints.Of(sim.World!, house)!.Paid);
        Assert.Equal([new ItemAmountDef("wood", 8)], Blueprints.StatusOf(sim, house)!.Value.Missing);
        Assert.Equal(buildTicks, BuildingOf(sim, house).TicksLeft);

        // The rest (and a little more, which stays in the backpack): the site leaves the queue and is built as before.
        Give(sim, "wood", 10);
        sim.Step();
        Assert.Equal(2, Count(sim, "wood"));
        Assert.False(Blueprints.IsWaiting(sim.World!, house));
        Assert.Empty(sim.World!.BlueprintQueue);
        Assert.True(BuildingOf(sim, house).TicksLeft < buildTicks);
        StepUntilActive(sim, house);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-12")]
    public void TheCancelOfABlueprintGivesBackAllItHoldsWhateverTheCancelRefundSays()
    {
        ContentCatalog content = SimTestData.WithFiles(("balance/construction.json",
            json => json.Replace("\"cancelRefundPermille\": 1000", "\"cancelRefundPermille\": 500", StringComparison.Ordinal)));
        Simulation sim = PlacementTests.RevealedWithCenterAt((32, 32), out _, content);
        (int x, int y) = SpotWithoutMaterials(sim, "house");
        EntityId house = Place(sim, "house", x, y, give: false);
        Give(sim, "wood", 7);
        sim.Step();
        Assert.Equal([7], Blueprints.Of(sim.World!, house)!.Paid);

        BuildingEvent cancelled = Order(sim, new CancelBuildingCommand(house));

        Assert.Equal(BuildResult.Ok, cancelled.Result);
        Assert.False(sim.World!.Buildings.Has(house));
        Assert.Empty(sim.World.BlueprintQueue);
        Assert.Equal(7, Count(sim, "wood"));
        Assert.False(sim.World.Tiles.IsOccupied(x, y));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-02")]
    public void TheQueueServesTheSitesInTheOrderTheyWerePlaced()
    {
        Simulation sim = PlacementTests.RevealedWithCenterAt((32, 32), out _);
        (int x, int y) = SpotWithoutMaterials(sim, "house");
        EntityId first = Place(sim, "house", x, y, give: false);
        (int x2, int y2) = SpotWithoutMaterials(sim, "house");
        EntityId second = Place(sim, "house", x2, y2, give: false);
        Assert.Equal([first, second], sim.World!.BlueprintQueue.Select(b => b.Building));

        Give(sim, "wood", 25);
        sim.Step();

        Assert.False(Blueprints.IsWaiting(sim.World, first));
        Assert.Equal([5], Blueprints.Of(sim.World, second)!.Paid);
        Assert.Equal(1, Blueprints.Queue(sim).Single().Position);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void AtMostTheLimitOfBlueprintsWaitForMaterials()
    {
        Simulation sim = PlacementTests.RevealedWithCenterAt((32, 32), out _, Extended);
        int limit = sim.Content.Construction.BlueprintLimit;
        for (int i = 0; i < limit; i++)
        {
            (int x, int y) = SpotWithoutMaterials(sim, "test_depot");
            Place(sim, "test_depot", x, y, give: false);
        }

        Assert.Equal(limit, Blueprints.WaitingForMaterials(sim));
        (int nx, int ny) = SpotWithoutMaterials(sim, "test_depot");
        Assert.Equal(PlacementResult.Refuse(BuildResult.BlueprintLimit), Construction.CheckOrder(sim, "test_depot", nx, ny, 0));
        Assert.Equal(BuildResult.BlueprintLimit, Order(sim, new PlaceBuildingCommand("test_depot", nx, ny)).Result);
        Assert.Equal("blueprint_limit", Construction.NameOf(BuildResult.BlueprintLimit));

        // A site whose materials are there needs no place in the queue. In the next tick the oldest blueprint takes them, starts, and
        // leaves a place for one more blueprint.
        Give(sim, "wood", 3);
        Assert.Equal(PlacementResult.Valid, Construction.CheckOrder(sim, "test_depot", nx, ny, 0));
        sim.Step();
        Assert.Equal(limit - 1, Blueprints.WaitingForMaterials(sim));
        Assert.Equal(PlacementResult.Valid with { Waits = true }, Construction.CheckOrder(sim, "test_depot", nx, ny, 0));
    }

    [Fact]
    [Trait("Req", "FR-ECO-03")]
    public void WhatTheBlueprintsLackRaisesTheHoldOfItsStockLimit()
    {
        Simulation sim = PlacementTests.RevealedWithCenterAt((32, 32), out _);
        int wood = sim.Content.Labor.LimitIndexOf("wood");
        int stone = sim.Content.Labor.LimitIndexOf("stone");
        long hold = StockLimits.Target(sim, wood);
        long stoneHold = StockLimits.Target(sim, stone);
        (int x, int y) = SpotWithoutMaterials(sim, "house");
        EntityId house = Place(sim, "house", x, y, give: false);

        Assert.Equal(hold + 20, StockLimits.Target(sim, wood));
        Assert.Equal(stoneHold, StockLimits.Target(sim, stone));
        Assert.Equal(20, Blueprints.Shortfall(sim, wood));

        Give(sim, "wood", 15);
        sim.Step();
        Assert.Equal(hold + 5, StockLimits.Target(sim, wood));

        Order(sim, new CancelBuildingCommand(house));
        Assert.Equal(hold, StockLimits.Target(sim, wood));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-06")]
    public void TheCenterKeepsTheStrictRules()
    {
        Simulation sim = NewGame();
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        GiveCost(sim, "campfire", 1);
        (int x, int y) = FindSpot(sim, "campfire", minDistance: 0);
        TakeAll(sim, "wood");

        Assert.Equal(PlacementResult.Refuse(BuildResult.NotEnoughMaterials), Construction.CheckOrder(sim, "campfire", x, y, 0));
        Assert.Equal(BuildResult.NotEnoughMaterials, Order(sim, new PlaceBuildingCommand("campfire", x, y)).Result);
        Assert.Empty(sim.World!.BlueprintQueue);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-02")]
    public void NobodyHelpsAtAWaitingSite()
    {
        (Simulation sim, EntityId storage) = Jobs.JobTestWorld.NewSettlement();
        Residents.ResidentTestWorld.StoreFood(sim, storage, 200); // no berry picking first: the food is not short
        (int x, int y) = SpotWithoutMaterials(sim, "house");
        EntityId house = Place(sim, "house", x, y, give: false);
        EntityId laborer = Jobs.JobTestWorld.Spawn(sim, sim.Content.Labor.LaborerProfession);

        for (int i = 0; i < 600; i++)
        {
            sim.Step();
            Assert.NotEqual(house, Jobs.JobTestWorld.JobOf(sim, laborer).Building);
        }

        Give(sim, "wood", 20);
        Jobs.JobTestWorld.StepUntil(sim, () => Jobs.JobTestWorld.JobOf(sim, laborer).Building == house);
    }

    /// <summary>A spot the strict check takes once the cost is there; the cost is taken away again, so the order waits for it.</summary>
    internal static (int X, int Y) SpotWithoutMaterials(Simulation sim, string id)
    {
        GiveCost(sim, id, 1);
        (int x, int y) = FindSpot(sim, id);
        Assert.True(sim.Content.TryGet(id, out BuildingDef def));
        foreach (ItemAmountDef cost in def.Levels[0].Cost)
        {
            TakeAll(sim, cost.Item);
        }

        return (x, y);
    }

    /// <summary>Empties the hero's backpack and every storage of <paramref name="item"/>.</summary>
    internal static void TakeAll(Simulation sim, string item)
    {
        Assert.True(sim.Content.TryGetId(item, out DefId id));
        GameWorld world = sim.World!;
        ref Inventory backpack = ref world.Inventories.Get(world.HeroEntity);
        backpack = backpack.Remove(id, int.MaxValue, out _);
        foreach (EntityId owner in world.Buildings.Entities.ToArray())
        {
            if (world.Inventories.TryGet(owner, out Inventory stock) && stock.Count(id) > 0)
            {
                world.Inventories.Get(owner) = stock.Remove(id, int.MaxValue, out _);
            }
        }

        Assert.Equal(0, Count(sim, item));
    }
}
