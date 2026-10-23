using Core.Entities;
using Core.Heroes;
using Core.Pathfinding;
using Core.Save;
using Core.Sim;
using Core.Tests.Heroes;
using Core.Tests.Sim;
using Core.Tiles;
using Core.WorldGen;

namespace Core.Tests.Tiles;

/// <summary>
/// Flora and walks inside a running game (FR-WORLD-04, FR-WORLD-15, P-70): the tile system removes a stump exactly a day
/// after the felling and grows saplings, a save in the middle of a timer continues exactly like the uninterrupted game,
/// walkers trample the tiles they step on, and a step onto a trail or a road is quicker by the class's permille.
/// </summary>
public sealed class TileSimulationTests
{
    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void TheTileSystemRemovesAStumpADayLaterAndASaveInTheMiddleContinuesIdentically()
    {
        Simulation sim = HeroTestWorld.NewGame();
        GameWorld world = sim.World!;
        (int x, int y) = HeroTestWorld.NearestNode(sim, ResourceKind.Tree);
        sim.Step(1234);
        Assert.True(world.Tiles.TakeResource(x, y, int.MaxValue) > 0);
        Assert.Equal(FloraState.Stump, world.Tiles.GetFlora(x, y));
        Assert.Equal(1234, world.Tiles.GetFloraTick(x, y));
        long gone = 1234 + ((long)SimTestData.Real.Regrowth.StumpDays * sim.Calendar.TicksPerDay);

        // In the middle of the stump's day, save; load and run both past the tick it goes.
        Residents.ResidentTestWorld.StepTo(sim, gone - 3000);
        Simulation loaded = SaveGame.Read(SaveGame.ToBytes(sim), SimTestData.Real).Simulation!;
        Assert.Equal(sim.ComputeHashes().Combined, loaded.ComputeHashes().Combined);
        Assert.Equal(FloraState.Stump, loaded.World!.Tiles.GetFlora(x, y));

        while (sim.Tick < gone - 1)
        {
            sim.Step();
            loaded.Step();
        }

        Assert.Equal(FloraState.Stump, world.Tiles.GetFlora(x, y));
        sim.Step();
        loaded.Step();
        Assert.Equal(gone, sim.Tick);
        Assert.Equal(FloraState.None, world.Tiles.GetFlora(x, y));
        Assert.Equal(FloraState.None, loaded.World.Tiles.GetFlora(x, y));
        Assert.Equal(ResourceKind.None, world.Tiles.GetEffectiveResource(x, y));
        Assert.Equal(sim.ComputeHashes().Combined, loaded.ComputeHashes().Combined);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    [Trait("Req", "FR-SAVE-04")]
    public void TheDailySystemGrowsASaplingThroughItsStagesAndASaveContinuesIdentically()
    {
        Simulation sim = HeroTestWorld.NewGame();
        GameWorld world = sim.World!;
        (int x, int y) = Buildings.BuildingTestWorld.FindTile(sim, (tx, ty) => world.Tiles.CanPlant(tx, ty));
        sim.Step(10);
        Assert.True(world.Tiles.Plant(x, y));
        int ticksPerDay = sim.Calendar.TicksPerDay;
        Residents.ResidentTestWorld.StepTo(sim, (2L * ticksPerDay) + 5);
        Assert.Equal(FloraState.Young, world.Tiles.GetFlora(x, y));
        Simulation loaded = SaveGame.Read(SaveGame.ToBytes(sim), SimTestData.Real).Simulation!;

        long last = (SimTestData.Real.Regrowth.SaplingGrowDays + 1L) * ticksPerDay;
        while (sim.Tick < last)
        {
            sim.Step();
            loaded.Step();
        }

        Assert.Equal(ResourceKind.Tree, world.Tiles.GetEffectiveResource(x, y));
        Assert.Equal(ResourceKind.Tree, loaded.World!.Tiles.GetEffectiveResource(x, y));
        Assert.Equal(sim.ComputeHashes().Combined, loaded.ComputeHashes().Combined);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-15")]
    [Trait("Req", "FR-HERO-01")]
    public void WalkersTrampleTheirTilesAndRoadsMakeThemQuicker()
    {
        Simulation sim = HeroTestWorld.NewGame();
        GameWorld world = sim.World!;
        const int Steps = 8;
        (int hx, int hy) = HeroTestWorld.HeroTile(sim);
        (int tx, int ty) = HeroTestWorld.StraightTarget(sim, Steps);
        int stepTicks = sim.Content.Hero.StepTicks;

        sim.Enqueue(new MoveHeroCommand(tx, ty));
        int plain = HeroTestWorld.StepUntil(sim, () => !HeroTestWorld.MoverOf(sim).IsMoving && HeroTestWorld.HeroTile(sim) == (tx, ty));
        Assert.Equal(Steps * stepTicks, plain); // the order runs and the first step starts in the first tick

        // Every tile stepped onto got one step's worth; the start tile none.
        int dx = Math.Sign(tx - hx);
        int dy = Math.Sign(ty - hy);
        for (int i = 1; i <= Steps; i++)
        {
            Assert.Equal(sim.Content.Roads.StepIncrement, world.Tiles.GetWalkCounter(hx + (i * dx), hy + (i * dy)));
        }

        Assert.Equal(0, world.Tiles.GetWalkCounter(hx, hy));
        Assert.True(world.Tiles.IsUniform);

        // Make the way back a road (steps onto the tiles between) and walk it: each step takes the road permille.
        for (int i = 0; i < Steps; i++)
        {
            while (world.Tiles.GetRoadClass(hx + (i * dx), hy + (i * dy)) != RoadClass.Road)
            {
                world.Tiles.Trample(hx + (i * dx), hy + (i * dy));
            }
        }

        sim.Enqueue(new MoveHeroCommand(hx, hy));
        int road = HeroTestWorld.StepUntil(sim, () => !HeroTestWorld.MoverOf(sim).IsMoving && HeroTestWorld.HeroTile(sim) == (hx, hy));
        int expected = (int)(((long)Steps * stepTicks * sim.Content.Roads.RoadCostPermille + 999) / 1000);
        Assert.Equal(expected, road);
        Assert.True(road < plain);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-15")]
    [Trait("Req", "FR-NPC-02")]
    public void AStepTakesTheTrailOrRoadShareOfItsPlainTime()
    {
        Simulation sim = HeroTestWorld.NewGame();
        GameWorld world = sim.World!;
        PassabilityGrid grid = world.Pathfinder.Grid;
        (int hx, int hy) = HeroTestWorld.HeroTile(sim);
        (int tx, int ty) = HeroTestWorld.StraightTarget(sim, 2);
        int from = grid.Index(hx, hy);
        int to = grid.Index(hx + Math.Sign(tx - hx), hy + Math.Sign(ty - hy));
        int stepTicks = sim.Content.Economy.ResidentStepTicks;

        Assert.Equal(Mover.StepCost(stepTicks, diagonal: false), AgentMovement.StepCost(world, stepTicks, from, to));
        while (world.Tiles.GetRoadClass(grid.XOf(to), grid.YOf(to)) != RoadClass.Trail)
        {
            world.Tiles.Trample(grid.XOf(to), grid.YOf(to));
        }

        Assert.Equal(Mover.StepCost(stepTicks, diagonal: false) * sim.Content.Roads.TrailCostPermille / 1000, AgentMovement.StepCost(world, stepTicks, from, to));
        while (world.Tiles.GetRoadClass(grid.XOf(to), grid.YOf(to)) != RoadClass.Road)
        {
            world.Tiles.Trample(grid.XOf(to), grid.YOf(to));
        }

        Assert.Equal(Mover.StepCost(stepTicks, diagonal: false) * sim.Content.Roads.RoadCostPermille / 1000, AgentMovement.StepCost(world, stepTicks, from, to));
        Assert.Equal(PathCosts.Straight * sim.Content.Roads.RoadCostPermille / 1000, world.Pathfinder.Grid.TileCost(grid.XOf(to), grid.YOf(to)));
    }

    [Fact]
    [Trait("Req", "FR-HERO-01")]
    [Trait("Req", "FR-WORLD-15")]
    public void TheHeroWadesARiverThreeTimesSlowerAndLeavesNoTrailInIt()
    {
        WorldMap map = Core.Tests.WorldGen.WorldGenTestData.GoldenWorld(0);
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(map.Seed, map.Size, Difficulty.Normal), null, map);
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        GameWorld world = sim.World!;
        PassabilityGrid grid = world.Pathfinder.Grid;

        // A land tile with a river tile east of it and land west of it, all one step apart in height.
        (int x, int y) = Enumerable.Range(0, grid.TileCount).Select(i => (X: i % grid.Size, Y: i / grid.Size))
            .First(t => t.X > 0 && t.X < grid.Size - 1 && !map.Terrain.IsRiver(t.X, t.Y) && map.Terrain.IsRiver(t.X + 1, t.Y)
                && !map.Terrain.IsRiver(t.X - 1, t.Y) && grid.CanStep(t.X, t.Y, 0) && grid.CanStep(t.X, t.Y, 2));
        int stepTicks = sim.Content.Economy.ResidentStepTicks;
        Assert.Equal(3 * Mover.StepCost(stepTicks, diagonal: false),
            AgentMovement.StepCost(world, stepTicks, grid.Index(x, y), grid.Index(x + 1, y)));
        Assert.Equal(Mover.StepCost(stepTicks, diagonal: false), AgentMovement.StepCost(world, stepTicks, grid.Index(x, y), grid.Index(x - 1, y)));

        int land = Walk(sim, (x, y), (x - 1, y));
        int river = Walk(sim, (x, y), (x + 1, y));
        Assert.InRange(river, (3 * land) - 1, (3 * land) + 1);
        Assert.Equal(0, world.Tiles.GetWalkCounter(x + 1, y));
        Assert.True(world.Tiles.GetWalkCounter(x - 1, y) > 0);
    }

    // Puts the idle hero on `from`, orders it to `to` and returns the ticks until it stands there.
    private static int Walk(Simulation sim, (int X, int Y) from, (int X, int Y) to)
    {
        sim.Positions.Get(sim.World!.HeroEntity) = Simulation.TileCenter(from.X, from.Y);
        sim.Enqueue(new MoveHeroCommand(to.X, to.Y));
        sim.Step();
        int ticks = 1 + HeroTestWorld.StepUntil(sim, () => !HeroTestWorld.MoverOf(sim).IsMoving);
        Assert.Equal(to, HeroTestWorld.HeroTile(sim));
        return ticks;
    }
}
