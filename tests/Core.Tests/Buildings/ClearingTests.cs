using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Jobs;
using Core.Sim;
using Core.Tiles;
using Core.WorldGen;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Buildings;

/// <summary>
/// Step 3a wave 3a.1, A1-16 «Ставь прямо на лес»: a building on trees and rocks is placed and its site waits while the residents clear
/// it (the wood and the stone go to the storages, a node gives at most <see cref="ConstructionBalanceDef.ClearingYieldMax"/>); a clearing
/// order marks the trees of an area, whose tiles become cleared land for a few days; a cancelled site leaves cleared land.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class ClearingTests
{
    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void ABuildingOnTheForestIsPlacedAndWaitsForTheClearing()
    {
        (Simulation sim, _) = RevealedSettlement();
        GiveCost(sim, "house", 1);
        (int x, int y, int trees) = ForestSpot(sim, "house");
        Assert.Equal(BuildResult.ResourceInTheWay, Construction.CheckPlacement(sim, "house", x, y, 0).Reason);
        Assert.Equal(PlacementResult.Valid with { Clearing = trees }, Construction.CheckOrder(sim, "house", x, y, 0));

        EntityId house = Place(sim, "house", x, y, give: false);

        // Paid at once (the materials were there), but the countdown waits for the trees.
        Assert.Equal(0, Count(sim, "wood"));
        Assert.Equal([20], sim.World!.BlueprintQueue.Single().Paid);
        BlueprintStatus status = Blueprints.StatusOf(sim, house)!.Value;
        Assert.Equal((1, trees, false), (status.Position, status.Clearing, status.WaitsForMaterials));
        int ticks = BuildingOf(sim, house).TicksLeft;
        sim.Step(50);
        Assert.Equal(ticks, BuildingOf(sim, house).TicksLeft);
        Assert.Equal(trees, Clearing.CountUnder(sim.World, x, y, 2, 2));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    [Trait("Req", "FR-NPC-06")]
    public void ALumberjackClearsTheSiteThenItIsBuilt()
    {
        (Simulation sim, EntityId storage) = RevealedSettlement();
        GiveCost(sim, "house", 1);
        (int x, int y, int trees) = ForestSpot(sim, "house", ResourceKind.Tree);
        EntityId house = Place(sim, "house", x, y, give: false);
        int stored = StoredEverywhere(sim, "wood");
        EntityId lumberjack = Spawn(sim, "lumberjack");

        StepUntil(sim, () => JobOf(sim, lumberjack).Kind == JobKind.Chop);
        Assert.Equal(house, sim.World!.Tiles.GetOccupant(JobOf(sim, lumberjack).TargetTile % sim.World.Size, JobOf(sim, lumberjack).TargetTile / sim.World.Size));
        StepUntil(sim, () => !Blueprints.IsWaiting(sim.World, house), 60_000);

        foreach ((int tx, int ty) in FootprintTiles(x, y, 2, 2))
        {
            Assert.Equal((ResourceKind.None, FloraState.None), (sim.World.Tiles.GetEffectiveResource(tx, ty), sim.World.Tiles.GetFlora(tx, ty)));
        }

        StepUntil(sim, () => JobOf(sim, lumberjack).CarryCount == 0, 5_000);
        int gained = StoredEverywhere(sim, "wood") - stored;
        Assert.InRange(gained, trees, trees * sim.Content.Construction.ClearingYieldMax);
        StepUntilActive(sim, house);
        Assert.True(sim.World.Inventories.Has(storage));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    [Trait("Req", "FR-NPC-06")]
    public void LaborersClearASiteInTheirHandsWork()
    {
        (Simulation sim, EntityId storage) = RevealedSettlement();
        Residents.ResidentTestWorld.StoreFood(sim, storage, 200);
        GiveCost(sim, "house", 1);
        (int x, int y, _) = ForestSpot(sim, "house", ResourceKind.Tree);
        EntityId house = Place(sim, "house", x, y, give: false);
        EntityId laborer = Spawn(sim, sim.Content.Labor.LaborerProfession);

        StepUntil(sim, () => JobOf(sim, laborer).Kind == JobKind.Chop);
        StepUntil(sim, () => !Blueprints.IsWaiting(sim.World!, house), 60_000);
        StepUntil(sim, () => JobOf(sim, laborer).Kind == JobKind.Build && JobOf(sim, laborer).Building == house);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void AClearingOrderMarksTheTreesAndLeavesClearedLand()
    {
        (Simulation sim, _) = RevealedSettlement();
        GameWorld world = sim.World!;
        // An area of trees and rocks only (the lumberjack and the stonemason clear them; bushes would wait for hands work).
        (int tx, int ty) = FindTile(sim, (x, y) => x > 2 && y > 2 && world.Tiles.GetEffectiveResource(x, y) == ResourceKind.Tree && !world.Tiles.IsOccupied(x, y)
            && Construction.IsInTerritory(sim, x, y, 1, 1) && Clearing.Markable(sim, x - 2, y - 2, 5, 5) is { Count: >= 3 } tiles
            && tiles.All(t => world.Tiles.GetEffectiveResource(t % world.Size, t / world.Size) is ResourceKind.Tree or ResourceKind.Stone));
        IReadOnlyList<int> marked = Clearing.Markable(sim, tx - 2, ty - 2, 5, 5);

        BuildingEvent ordered = Order(sim, new ClearAreaCommand(tx - 2, ty - 2, 5, 5));

        Assert.Equal((BuildResult.Ok, marked.Count), (ordered.Result, ordered.Upgraded));
        Assert.Equal(marked, world.ClearOrders);
        Assert.All(marked, tile => Assert.True(Clearing.IsWanted(world, tile % world.Size, tile / world.Size)));
        Assert.Empty(Clearing.Markable(sim, tx - 2, ty - 2, 5, 5)); // marked already
        Assert.Equal(BuildResult.NothingToClear, Order(sim, new ClearAreaCommand(tx - 2, ty - 2, 5, 5)).Result);

        Spawn(sim, "lumberjack");
        Spawn(sim, "stonemason");
        StepUntil(sim, () => world.ClearOrders.Count == 0, 120_000);

        foreach (int tile in marked)
        {
            (int x, int y) = (tile % world.Size, tile / world.Size);
            Assert.Equal((ResourceKind.None, FloraState.Cleared), (world.Tiles.GetEffectiveResource(x, y), world.Tiles.GetFlora(x, y)));
            Assert.False(world.Tiles.CanPlant(x, y));
        }

        // The mark goes after the cleared days, like a stump.
        Assert.Equal(0, world.Tiles.RemoveOldClearings((long)sim.Content.Regrowth.ClearedDays * sim.Calendar.TicksPerDay));
        Assert.Equal(marked.Count, world.Tiles.RemoveOldClearings(0));
        Assert.All(marked, tile => Assert.Equal(FloraState.None, world.Tiles.GetFlora(tile % world.Size, tile / world.Size)));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void AClearingOrderIsTakenBackAndRefusesAnAreaWithoutNodes()
    {
        (Simulation sim, EntityId storage) = RevealedSettlement();
        GameWorld world = sim.World!;
        (int tx, int ty) = FindTile(sim, (x, y) => world.Tiles.GetEffectiveResource(x, y) == ResourceKind.Tree && !world.Tiles.IsOccupied(x, y)
            && Construction.IsInTerritory(sim, x, y, 1, 1));
        Assert.Equal(BuildResult.Ok, Order(sim, new ClearAreaCommand(tx, ty, 3, 3)).Result);
        int count = world.ClearOrders.Count;

        BuildingEvent cancelled = Order(sim, new ClearAreaCommand(tx, ty, 3, 3, Cancel: true));

        Assert.Equal((BuildResult.Ok, count), (cancelled.Result, cancelled.Upgraded));
        Assert.Empty(world.ClearOrders);
        Assert.Equal(BuildResult.NothingToClear, Order(sim, new ClearAreaCommand(tx, ty, 3, 3, Cancel: true)).Result);
        Building building = BuildingOf(sim, storage);
        Assert.Equal(BuildResult.NothingToClear, Order(sim, new ClearAreaCommand(building.X, building.Y, 1, 1)).Result);
        Assert.Equal("nothing_to_clear", Construction.NameOf(BuildResult.NothingToClear));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void TheClearingOrdersStopAtTheirLimit()
    {
        ContentCatalog content = Core.Tests.Sim.SimTestData.WithFiles(("balance/construction.json",
            json => json.Replace("\"clearOrderLimit\": 256", "\"clearOrderLimit\": 2", StringComparison.Ordinal)));
        (Simulation sim, _) = RevealedSettlement(WithoutAutoWants(content));
        GameWorld world = sim.World!;
        (int tx, int ty) = FindTile(sim, (x, y) => Clearing.Markable(sim, x, y, 6, 6).Count >= 3);

        BuildingEvent ordered = Order(sim, new ClearAreaCommand(tx, ty, 6, 6));

        Assert.Equal((BuildResult.Ok, 2), (ordered.Result, ordered.Upgraded));
        Assert.Equal(2, world.ClearOrders.Count);
        Assert.NotEmpty(Clearing.Markable(sim, tx, ty, 6, 6)); // the rest of the area is left
        Assert.Equal(BuildResult.NothingToClear, Order(sim, new ClearAreaCommand(tx, ty, 6, 6)).Result);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-12")]
    public void ACancelledSiteGivesBackItsCostAndLeavesClearedLand()
    {
        (Simulation sim, _) = RevealedSettlement();
        GameWorld world = sim.World!;
        GiveCost(sim, "house", 1);
        (int x, int y, _) = ForestSpot(sim, "house", ResourceKind.Tree);
        EntityId house = Place(sim, "house", x, y, give: false);
        List<(int X, int Y)> felled = [];
        foreach ((int tx, int ty) in FootprintTiles(x, y, 2, 2))
        {
            if (world.Map.GetResource(tx, ty) == ResourceKind.Tree && world.Tiles.GetEffectiveResource(tx, ty) == ResourceKind.Tree)
            {
                world.Tiles.TakeResource(tx, ty, int.MaxValue); // as the lumberjacks would
                Assert.Equal(FloraState.None, world.Tiles.GetFlora(tx, ty)); // no stump under the site
                felled.Add((tx, ty));
            }
        }

        BuildingEvent cancelled = Order(sim, new CancelBuildingCommand(house));

        Assert.Equal(BuildResult.Ok, cancelled.Result);
        Assert.Equal(20, Count(sim, "wood"));
        Assert.NotEmpty(felled);
        Assert.All(felled, t => Assert.Equal(FloraState.Cleared, world.Tiles.GetFlora(t.X, t.Y)));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    [Trait("Req", "FR-BUILD-01")]
    public void AnOrderDigsASaplingUpAndKeepsAGrownTreeForTheClearing()
    {
        (Simulation sim, _) = NewSettlement(OpenPlanting);
        GameWorld world = sim.World!;
        GiveCost(sim, "house", 1); // the cancel gives it back for the second order
        (int x, int y) = FindSpot(sim, "house");
        Assert.True(world.Tiles.Plant(x, y));
        Assert.Equal(BuildResult.SaplingInTheWay, Construction.CheckPlacement(sim, "house", x, y, 0).Reason);
        Assert.Equal(PlacementResult.Valid, Construction.CheckOrder(sim, "house", x, y, 0));

        EntityId dug = Place(sim, "house", x, y, give: false);
        Assert.Equal(FloraState.None, world.Tiles.GetFlora(x, y));
        Assert.False(Blueprints.IsWaiting(world, dug));
        Order(sim, new CancelBuildingCommand(dug));

        // A sapling grown into a tree (a flora tree, not the map's): it stays under the site until a resident fells it.
        Assert.True(world.Tiles.Plant(x, y));
        world.Tiles.GrowFlora(sim.Content.Regrowth with { SaplingGrowDays = 0 }, sim.Content.WorldGen.Resources.Trees, sim.Calendar.TicksPerDay);
        Assert.Equal(FloraState.Tree, world.Tiles.GetFlora(x, y));
        Assert.Equal(PlacementResult.Valid with { Clearing = 1 }, Construction.CheckOrder(sim, "house", x, y, 0));
        EntityId house = Place(sim, "house", x, y, give: false);
        Assert.Equal((FloraState.Tree, house), (world.Tiles.GetFlora(x, y), world.Tiles.GetOccupant(x, y)));

        Spawn(sim, "lumberjack");
        StepUntil(sim, () => !Blueprints.IsWaiting(world, house), 40_000);
        Assert.Equal(FloraState.None, world.Tiles.GetFlora(x, y));
    }

    /// <summary>A game with everything explored and a built campfire and storage near the hero (no residents).</summary>
    internal static (Simulation Sim, EntityId Storage) RevealedSettlement(ContentCatalog? content = null)
    {
        Simulation sim = NewGame(content ?? Quiet);
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        Build(sim, "campfire");
        return (sim, Build(sim, "storage"));
    }

    /// <summary>
    /// The spot nearest to the storage where an order of <paramref name="id"/> waits for the clearing of trees, rocks or bushes (of
    /// <paramref name="only"/> alone when given) — and for its materials too when <paramref name="waits"/>, else they must be there —,
    /// with the number of them.
    /// </summary>
    internal static (int X, int Y, int Clearing) ForestSpot(Simulation sim, string id, ResourceKind only = ResourceKind.None, bool waits = false)
    {
        GameWorld world = sim.World!;
        Building storage = world.Buildings.Values.ToArray().First(b => Construction.IsStorage(Construction.DefOf(sim.Content, b)));
        Assert.True(sim.Content.TryGet(id, out BuildingDef def));
        (int width, int height) = Construction.FootprintOf(def, 0);
        for (int ring = 2; ring < world.Size; ring++)
        {
            for (int y = storage.Y - ring; y <= storage.Y + ring; y++)
            {
                for (int x = storage.X - ring; x <= storage.X + ring; x++)
                {
                    if (Math.Max(Math.Abs(x - storage.X), Math.Abs(y - storage.Y)) != ring
                        || Construction.CheckOrder(sim, id, x, y, 0) is not { IsOk: true, Clearing: > 0 } result || result.Waits != waits)
                    {
                        continue;
                    }

                    if (only == ResourceKind.None || FootprintTiles(x, y, width, height).All(t => world.Tiles.GetEffectiveResource(t.X, t.Y) is ResourceKind.None
                        || world.Tiles.GetEffectiveResource(t.X, t.Y) == only))
                    {
                        return (x, y, result.Clearing);
                    }
                }
            }
        }

        throw new InvalidOperationException($"No forest spot for {id}.");
    }
}
