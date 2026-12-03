using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Jobs;
using Core.Pathfinding;
using Core.Save;
using Core.Sim;
using Core.Tiles;
using Core.WorldGen;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Jobs;

/// <summary>
/// The planting job (FR-WORLD-04, FR-NPC-06, FR-NPC-07, P-70): a resident that felled a tree owes a sapling and plants it
/// near that tree before anything else of the tier; the tile is free meadow or forest land inside the territory, off
/// roads and away from buildings, trees and saplings; it is reserved; without a debt nothing is planted; a tile taken on
/// the way ends the job; the lumberjack chops trees that grew from saplings; and a save in the middle of the planting
/// continues identically.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class PlantJobTests
{
    // The tree nearest to the hero (next to the settlement), felled straight in the tile layer; its tile.
    private static int Fell(Simulation sim)
    {
        (int x, int y) = Heroes.HeroTestWorld.NearestNode(sim, ResourceKind.Tree);
        Assert.True(sim.World!.Tiles.TakeResource(x, y, int.MaxValue) > 0);
        return TileIndex(sim, x, y);
    }

    // A lumberjack that only plants, owing `owed` saplings for the tree felled on `felled`.
    private static EntityId Planter(Simulation sim, int felled, int owed = 1)
    {
        EntityId lumberjack = SpawnIdle(sim, "lumberjack");
        SetPriorities(sim, lumberjack, (JobKind.Plant, 1));
        Owe(sim, lumberjack, felled, owed * sim.Content.Regrowth.TreesPerSapling);
        return lumberjack;
    }

    private static void Owe(Simulation sim, EntityId resident, int felled, int trees)
    {
        ref ResidentJob job = ref sim.World!.Jobs.Get(resident);
        job = job with { FelledTrees = trees, ReplantTile = felled };
    }

    private static (int X, int Y) TileOf(Simulation sim, int index) => (index % sim.World!.Size, index / sim.World.Size);

    // Every rule of a planting tile (JobSearch.FindPlantTile) at this moment, the reservation of the tile itself aside.
    private static void AssertPlantable(Simulation sim, int tile, int felled)
    {
        GameWorld world = sim.World!;
        RegrowthBalanceDef regrowth = sim.Content.Regrowth;
        (int x, int y) = TileOf(sim, tile);
        (int fx, int fy) = TileOf(sim, felled);
        Assert.True(world.Tiles.CanPlant(x, y));
        Assert.True(Construction.GetTerritory(sim)!.Value.Contains(x, y));
        Assert.InRange(Math.Max(Math.Abs(x - fx), Math.Abs(y - fy)), 0, regrowth.PlantRadius);
        Assert.Contains(world.Map.Terrain.GetBiome(x, y), new[] { Biome.Meadow, Biome.Forest });
        Assert.Equal(RoadClass.None, world.Tiles.GetRoadClass(x, y));
        Assert.False(world.Tiles.HasTreeWithin(x, y, regrowth.PlantMinTreeDistance - 1));
        Assert.DoesNotContain(Around(x, y, 1), t => world.Map.Terrain.Contains(t.X, t.Y) && world.Tiles.IsOccupied(t.X, t.Y));
        Assert.True(world.Tiles.CountTreesWithin(x, y, regrowth.PlantEdgeRadius, regrowth.PlantEdgeTrees) >= regrowth.PlantEdgeTrees);
        Assert.True(DistanceToBuildings(sim, x, y) >= regrowth.PlantBuildingDistance);
    }

    // Chebyshev distance from (x, y) to the nearest footprint tile of any building (int.MaxValue without one).
    private static int DistanceToBuildings(Simulation sim, int x, int y)
    {
        int best = int.MaxValue;
        foreach (Building b in sim.World!.Buildings.Values.ToArray())
        {
            (int w, int h) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
            best = Math.Min(best, Math.Max(Math.Max(b.X - x, x - (b.X + w - 1)), Math.Max(Math.Max(b.Y - y, y - (b.Y + h - 1)), 0)));
        }

        return best;
    }

    /// <summary>
    /// Step 1 of the concept rework (A1-17, P0-20): a sapling goes only to the forest's edge (at least
    /// <see cref="RegrowthBalanceDef.PlantEdgeTrees"/> trees within <see cref="RegrowthBalanceDef.PlantEdgeRadius"/>) and at least
    /// <see cref="RegrowthBalanceDef.PlantBuildingDistance"/> from every building; next to the settlement, where iteration 2 planted
    /// on the cleared land, there is no such tile and the planter forgets its debt.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    [Trait("Req", "FR-BUILD-01")]
    public void ASaplingGoesOnlyToTheForestEdgeAwayFromTheBuildingsOrTheDebtIsForgiven()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        GameWorld world = sim.World!;
        RegrowthBalanceDef regrowth = sim.Content.Regrowth;
        Assert.True(regrowth.PlantEdgeTrees > 0 && regrowth.PlantBuildingDistance > regrowth.PlantRadius);
        Territory territory = Construction.GetTerritory(sim)!.Value;
        Building store = world.Buildings.Get(storage);
        int beside = TileIndex(sim, store.X - 1, store.Y);
        int checkedTiles = 0;

        // Beside the storage: the rule of iteration 2 found a free tile there (the cleared land grew over); now there is none.
        (Simulation open, EntityId openStorage) = NewSettlement(OpenPlanting);
        Building openStore = open.World!.Buildings.Get(openStorage);
        Assert.Equal((store.X, store.Y), (openStore.X, openStore.Y));
        Assert.True(JobSearch.FindPlantTile(open, open.World, Spawn(open, "lumberjack"), beside, territory, ConnectivityOf(open, beside), ref checkedTiles) >= 0);
        EntityId planter = Planter(sim, beside);
        Assert.Equal(-1, JobSearch.FindPlantTile(sim, world, planter, beside, territory, ConnectivityOf(sim, beside), ref checkedTiles));

        // The planter forgets the debt and plants nothing.
        StepUntil(sim, () => JobOf(sim, planter).FelledTrees == 0);
        sim.Step(200);
        var saplings = new List<int>();
        world.Tiles.CollectFlora(FloraState.Sapling, saplings);
        Assert.Empty(saplings);
        Assert.NotEqual(JobKind.Plant, JobOf(sim, planter).Kind);

        // A tree at the forest's edge far from the settlement: the sapling goes next to the forest, away from the buildings.
        int edge = NodesByRing(sim, ResourceKind.Tree, TileOf(sim, beside))
            .First(t => JobSearch.FindPlantTile(sim, world, planter, t, territory, ConnectivityOf(sim, t), ref checkedTiles) >= 0);
        int tile = JobSearch.FindPlantTile(sim, world, planter, edge, territory, ConnectivityOf(sim, edge), ref checkedTiles);
        AssertPlantable(sim, tile, edge);
        Assert.True(DistanceToBuildings(sim, TileOf(sim, tile).X, TileOf(sim, tile).Y) >= regrowth.PlantBuildingDistance);
    }

    /// <summary>
    /// Step 1 of the concept rework (P0-20 check): two lumberjacks fell and replant around the settlement for three days; no sapling
    /// stands closer to a building than <see cref="RegrowthBalanceDef.PlantBuildingDistance"/>.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    public void LumberjacksLeaveTheLandAroundTheBuildingsClearForDays()
    {
        (Simulation sim, _) = NewSettlement();
        GameWorld world = sim.World!;
        Spawn(sim, "lumberjack");
        Spawn(sim, "lumberjack");
        sim.Enqueue(new SetStockLimitCommand("wood", LaborBalanceDef.Unlimited));
        var saplings = new List<int>();
        var stumps = new HashSet<int>();
        const int Look = 1000;
        for (long until = sim.Tick + (3L * sim.Calendar.TicksPerDay); sim.Tick < until;)
        {
            sim.Step(Look);
            var now = new List<int>();
            world.Tiles.CollectFlora(FloraState.Stump, now);
            stumps.UnionWith(now);
            saplings.Clear();
            world.Tiles.CollectFlora(FloraState.Sapling, saplings);
            world.Tiles.CollectFlora(FloraState.Young, saplings);
            Assert.All(saplings, s => Assert.True(DistanceToBuildings(sim, TileOf(sim, s).X, TileOf(sim, s).Y) >= sim.Content.Regrowth.PlantBuildingDistance));
        }

        Assert.True(stumps.Count >= 2, $"the lumberjacks felled {stumps.Count} trees");
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-NPC-07")]
    public void ALumberjackPlantsTheSaplingItOwesNearTheTreeItFelled()
    {
        (Simulation sim, _) = NewSettlement(OpenPlanting);
        GameWorld world = sim.World!;
        EntityId lumberjack = Spawn(sim, "lumberjack");

        // It fells a tree by its own work: it owes one sapling for it, near that tree.
        StepUntil(sim, () => JobOf(sim, lumberjack).FelledTrees > 0, 200_000);
        int felled = JobOf(sim, lumberjack).ReplantTile;
        Assert.Equal((1, FloraState.Stump), (JobOf(sim, lumberjack).FelledTrees, world.Tiles.GetFlora(felled % world.Size, felled / world.Size)));
        StepUntil(sim, () => JobOf(sim, lumberjack).Kind == JobKind.Plant);

        ResidentJob job = JobOf(sim, lumberjack);
        Assert.Equal((JobPhase.ToTarget, EntityId.None, EntityId.None, 0), (job.Phase, job.Building, job.Storage, job.CarryCount));
        AssertPlantable(sim, job.TargetTile, felled);
        Assert.Contains(world.Reservations.HeldBy(lumberjack), r => r.Target == ReservationTarget.OfTile(job.TargetTile));

        // It walks there, works the planting ticks and leaves a sapling; the reservation and the debt end with the job.
        (int x, int y) = TileOf(sim, job.TargetTile);
        StepUntil(sim, () => JobOf(sim, lumberjack).Phase == JobPhase.Working);
        long started = sim.Tick;
        StepUntil(sim, () => world.Tiles.GetFlora(x, y) == FloraState.Sapling);
        Assert.InRange(sim.Tick - started, 1, sim.Content.Regrowth.PlantActionTicks);
        Assert.Equal(sim.Tick, world.Tiles.GetFloraTick(x, y));
        Assert.DoesNotContain(world.Reservations.Reservations, r => r.Target == ReservationTarget.OfTile(job.TargetTile));
        Assert.Equal(0, JobOf(sim, lumberjack).FelledTrees);

        // Nothing owed: back to felling.
        StepUntil(sim, () => JobOf(sim, lumberjack).Kind != JobKind.None);
        Assert.Equal(JobKind.Chop, JobOf(sim, lumberjack).Kind);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    [Trait("Req", "FR-NPC-07")]
    public void NothingIsPlantedWithoutADebtOrWithPlantingAtZero()
    {
        (Simulation sim, _) = NewSettlement(OpenPlanting);
        Fell(sim);

        // Only planting allowed, but nothing felled by it: it does not plant (a stump nearby is no reason to plant). Since wave 3 the
        // food hold is ten days, so the settlement is short and it may pick berries meanwhile (hands work), never plant.
        EntityId planter = SpawnIdle(sim, "lumberjack");
        SetPriorities(sim, planter, (JobKind.Plant, 1));
        for (int i = 0; i < 2000; i++)
        {
            sim.Step();
            Assert.NotEqual(JobKind.Plant, JobOf(sim, planter).Kind);
        }

        Assert.Equal(1, sim.World!.Tiles.FloraTiles); // the stump alone

        // A lumberjack whose planting is at 0 fells and fells again: it counts the trees but never plants.
        EntityId feller = Spawn(sim, "lumberjack");
        sim.Enqueue(new SetWorkPriorityCommand(feller, "plant", 0));
        StepUntil(sim, () => JobOf(sim, feller).FelledTrees >= 2, 400_000);
        Assert.NotEqual(JobKind.Plant, JobOf(sim, feller).Kind);
        var saplings = new List<int>();
        sim.World.Tiles.CollectFlora(FloraState.Sapling, saplings);
        Assert.Empty(saplings);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    public void TheDebtIsCappedAndEachPlantingPaysOneSapling()
    {
        (Simulation sim, _) = NewSettlement(OpenPlanting);
        RegrowthBalanceDef regrowth = sim.Content.Regrowth;
        int felled = Fell(sim);
        EntityId lumberjack = Planter(sim, felled, owed: 2);

        StepUntil(sim, () => JobOf(sim, lumberjack).FelledTrees < 2 * regrowth.TreesPerSapling);
        Assert.Equal(regrowth.TreesPerSapling, JobOf(sim, lumberjack).FelledTrees);
        Assert.Equal(1, sim.World!.Tiles.FloraTiles - 1); // the stump and one sapling
        StepUntil(sim, () => JobOf(sim, lumberjack).FelledTrees == 0);
        var saplings = new List<int>();
        sim.World!.Tiles.CollectFlora(FloraState.Sapling, saplings);
        Assert.Equal(2, saplings.Count);
        (int ax, int ay) = TileOf(sim, saplings[0]);
        (int bx, int by) = TileOf(sim, saplings[1]);
        Assert.True(Math.Max(Math.Abs(ax - bx), Math.Abs(ay - by)) >= regrowth.PlantMinTreeDistance);

        // A feller far over the cap counts no more than the cap.
        EntityId feller = Spawn(sim, "lumberjack");
        sim.Enqueue(new SetWorkPriorityCommand(feller, "plant", 0));
        Owe(sim, feller, felled, regrowth.MaxFelledTrees);
        StepUntil(sim, () => JobOf(sim, feller).ReplantTile != felled, 400_000);
        Assert.Equal(regrowth.MaxFelledTrees, JobOf(sim, feller).FelledTrees);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    public void PlantingAvoidsBuildingsSaplingsAndTheStump()
    {
        (Simulation sim, _) = NewSettlement(OpenPlanting);
        GameWorld world = sim.World!;
        int felled = Fell(sim);
        Territory territory = Construction.GetTerritory(sim)!.Value;
        EntityId holder = Spawn(sim, "lumberjack");
        int checkedTiles = 0;

        int first = JobSearch.FindPlantTile(sim, world, holder, felled, territory, ConnectivityOf(sim, felled), ref checkedTiles);
        Assert.True(first >= 0);
        Assert.NotEqual(felled, first); // the stump stands there
        AssertPlantable(sim, first, felled);
        Assert.True(checkedTiles > 0);

        // A building next to that tile, then a sapling on the next pick: every new pick keeps away from both.
        (int x, int y) = TileOf(sim, first);
        EntityId marker = sim.Entities.Create();
        Assert.True(world.Tiles.TryOccupy(x, y, marker));
        int second = JobSearch.FindPlantTile(sim, world, holder, felled, territory, ConnectivityOf(sim, felled), ref checkedTiles);
        Assert.True(second >= 0);
        AssertPlantable(sim, second, felled);
        Assert.True(world.Tiles.Plant(TileOf(sim, second).X, TileOf(sim, second).Y));
        int third = JobSearch.FindPlantTile(sim, world, holder, felled, territory, ConnectivityOf(sim, felled), ref checkedTiles);
        Assert.True(third >= 0);
        AssertPlantable(sim, third, felled);
    }

    // The connectivity component a resident next to `tile` stands in (any passable neighbour's).
    private static int ConnectivityOf(Simulation sim, int tile)
    {
        GameWorld world = sim.World!;
        (int x, int y) = TileOf(sim, tile);
        (int nx, int ny) = Around(x, y, 1).First(t => world.Pathfinder.Grid.IsPassable(t.X, t.Y));
        return world.Pathfinder.Connectivity.GetComponent(world.Pathfinder.Grid.Index(nx, ny));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    [Trait("Req", "FR-NPC-07")]
    public void TwoPlantersNeverShareATileAndATileTakenOnTheWayEndsTheJob()
    {
        (Simulation sim, _) = NewSettlement(OpenPlanting);
        GameWorld world = sim.World!;
        int felled = Fell(sim);
        EntityId first = Planter(sim, felled);
        EntityId second = Planter(sim, felled);
        StepUntil(sim, () => JobOf(sim, first).Kind == JobKind.Plant && JobOf(sim, second).Kind == JobKind.Plant);
        (int ax, int ay) = TileOf(sim, JobOf(sim, first).TargetTile);
        (int bx, int by) = TileOf(sim, JobOf(sim, second).TargetTile);
        Assert.True(Math.Max(Math.Abs(ax - bx), Math.Abs(ay - by)) >= sim.Content.Regrowth.PlantMinTreeDistance);

        // Something occupies the first planter's tile before it gets there: the job ends, nothing is planted, the debt stays.
        EntityId marker = sim.Entities.Create();
        Assert.True(world.Tiles.TryOccupy(ax, ay, marker));
        sim.Step();
        Assert.False(JobOf(sim, first).Kind == JobKind.Plant && JobOf(sim, first).TargetTile == TileIndex(sim, ax, ay));
        Assert.DoesNotContain(world.Reservations.Reservations, r => r.Target == ReservationTarget.OfTile(TileIndex(sim, ax, ay)));
        Assert.Equal(FloraState.None, world.Tiles.GetFlora(ax, ay));
        Assert.Equal(sim.Content.Regrowth.TreesPerSapling, JobOf(sim, first).FelledTrees);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    [Trait("Req", "FR-NPC-06")]
    public void ALumberjackChopsATreeThatGrewFromASapling()
    {
        (Simulation sim, _) = NewSettlement(OpenPlanting);
        GameWorld world = sim.World!;
        (int cx, int cy) = Residents.ResidentTestWorld.CenterTile(sim);

        // A sapling on the nearest free tile around the center grows into a tree (the growth pass with one-tick days).
        (int x, int y) = Enumerable.Range(1, 6)
            .SelectMany(r => Around(cx, cy, r).Where(t => Math.Max(Math.Abs(t.X - cx), Math.Abs(t.Y - cy)) == r))
            .First(t => world.Tiles.CanPlant(t.X, t.Y) && world.Pathfinder.Grid.IsPassable(t.X, t.Y));
        Assert.True(world.Tiles.Plant(x, y));
        sim.Step(sim.Content.Regrowth.SaplingGrowDays + 1);
        world.Tiles.GrowFlora(sim.Content.Regrowth, sim.Content.WorldGen.Resources.Trees, ticksPerDay: 1);
        Assert.Equal(FloraState.Tree, world.Tiles.GetFlora(x, y));

        EntityId lumberjack = Spawn(sim, "lumberjack");
        Assert.Equal((JobKind.Chop, TileIndex(sim, x, y)), (JobOf(sim, lumberjack).Kind, JobOf(sim, lumberjack).TargetTile));
        StepUntil(sim, () => world.Tiles.GetFlora(x, y) == FloraState.Stump);
        Assert.Equal(ResourceKind.None, world.Tiles.GetEffectiveResource(x, y));
        Assert.Equal((1, TileIndex(sim, x, y)), (JobOf(sim, lumberjack).FelledTrees, JobOf(sim, lumberjack).ReplantTile));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    [Trait("Req", "FR-BUILD-01")]
    public void ASaplingKeepsBuildingsOffAndAStumpDoesNot()
    {
        (Simulation sim, _) = NewSettlement(OpenPlanting);
        GameWorld world = sim.World!;
        Buildings.BuildingTestWorld.GiveCost(sim, "house", 1);
        (int x, int y) = Buildings.BuildingTestWorld.FindSpot(sim, "house");
        Assert.Equal(BuildResult.Ok, Construction.CheckPlacement(sim, "house", x, y, 0).Reason);

        // A sapling, then a young tree: refused with its own reason on that tile.
        Assert.True(world.Tiles.Plant(x, y));
        Assert.Equal(new PlacementResult(BuildResult.SaplingInTheWay, x, y), Construction.CheckPlacement(sim, "house", x, y, 0));
        Assert.Equal("sapling_in_the_way", Construction.NameOf(BuildResult.SaplingInTheWay));
        sim.Step(sim.Content.Regrowth.SaplingGrowDays);
        world.Tiles.GrowFlora(sim.Content.Regrowth, sim.Content.WorldGen.Resources.Trees, ticksPerDay: 2);
        Assert.Equal(FloraState.Young, world.Tiles.GetFlora(x, y));
        Assert.Equal(BuildResult.SaplingInTheWay, Construction.CheckPlacement(sim, "house", x, y, 0).Reason);

        // Grown, it is a tree in the way; felled, its stump is no obstacle, and the building clears it.
        sim.Step(sim.Content.Regrowth.SaplingGrowDays);
        world.Tiles.GrowFlora(sim.Content.Regrowth, sim.Content.WorldGen.Resources.Trees, ticksPerDay: 1);
        Assert.Equal(BuildResult.ResourceInTheWay, Construction.CheckPlacement(sim, "house", x, y, 0).Reason);
        Assert.True(world.Tiles.TakeResource(x, y, int.MaxValue) > 0);
        Assert.Equal(FloraState.Stump, world.Tiles.GetFlora(x, y));
        Assert.Equal(BuildResult.Ok, Construction.CheckPlacement(sim, "house", x, y, 0).Reason);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void ASaveInTheMiddleOfPlantingContinuesLikeTheUninterruptedGame()
    {
        (Simulation sim, _) = NewSettlement(OpenPlanting);
        int felled = Fell(sim);
        EntityId lumberjack = Planter(sim, felled, owed: 2);
        Spawn(sim, "farmer");
        StepUntil(sim, () => JobOf(sim, lumberjack).Phase == JobPhase.Working && JobOf(sim, lumberjack).Kind == JobKind.Plant);

        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, OpenPlanting);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        Assert.Equal(JobOf(sim, lumberjack), JobOf(copy, lumberjack));
        for (int tick = 0; tick < 600; tick++)
        {
            sim.Step();
            copy.Step();
            Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        }

        Assert.True(sim.World!.Tiles.FloraTiles >= 3);
        Assert.True(sim.World.Tiles.WalkedTiles > 0);
    }

    private static IEnumerable<(int X, int Y)> Around(int x, int y, int radius)
    {
        for (int dy = -radius; dy <= radius; dy++)
        {
            for (int dx = -radius; dx <= radius; dx++)
            {
                if (dx != 0 || dy != 0)
                {
                    yield return (x + dx, y + dy);
                }
            }
        }
    }
}
