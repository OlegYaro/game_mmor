using Core.Entities;
using Core.Heroes;
using Core.Pathfinding;
using Core.Residents;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.Heroes.HeroTestWorld;

namespace Core.Tests.Movement;

/// <summary>
/// The one-tick movement preview the renderer draws towards (ADR 0010, FR-HERO-01): it must equal the position the real
/// movement tick produces, step for step, and change nothing.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class WalkPreviewTests
{
    [Fact]
    [Trait("Req", "FR-HERO-01")]
    public void ThePreviewEqualsTheNextTickOnAStraightWalkAndAtThePathEnd()
    {
        Simulation sim = NewGame();
        (int tx, int ty) = StraightTarget(sim, 6);
        sim.Enqueue(new MoveHeroCommand(tx, ty));
        sim.Step();

        int compared = CompareUntilIdle(sim, Hero(sim), out Position last);

        Assert.Equal(6 * sim.Content.Hero.StepTicks - 1, compared);
        Assert.Equal(Simulation.TileCenter(tx, ty), last);
        Assert.False(WalkPreview.TryNextPosition(sim, Hero(sim), out _));
        Assert.False(WalkPreview.TryGetPace(sim, Hero(sim), out _));
    }

    [Fact]
    [Trait("Req", "FR-HERO-01")]
    public void ThePreviewEqualsTheNextTickOnDiagonalSteps()
    {
        Simulation sim = NewGame();
        (int hx, int hy) = HeroTile(sim);
        sim.Enqueue(new MoveHeroCommand(hx + 7, hy + 4));
        sim.Step();
        IReadOnlyList<int> path = MoverOf(sim).Path;
        Assert.Contains(path.Zip(path.Skip(1)), p => p.First % 64 != p.Second % 64 && p.First / 64 != p.Second / 64);

        CompareUntilIdle(sim, Hero(sim), out Position last);

        Assert.Equal(Simulation.TileCenter(hx + 7, hy + 4), last);
    }

    [Fact]
    [Trait("Req", "FR-HERO-01")]
    public void ThePreviewFollowsTheSprintUntilStaminaRunsOutAndReportsThePace()
    {
        Simulation sim = NewGame();
        (int tx, int ty) = StraightTarget(sim, 8);
        ref Hero hero = ref sim.World!.Heroes.Get(Hero(sim));
        hero = hero with { Stamina = 4 * sim.Content.Hero.SprintStaminaDrain };
        sim.Enqueue(new MoveHeroCommand(tx, ty, Sprint: true));
        sim.Step();

        Assert.True(WalkPreview.TryGetPace(sim, Hero(sim), out WalkPace sprinting));
        Assert.Equal(new WalkPace(sim.Content.Hero.StepTicks, sim.Content.Hero.SprintPermille), sprinting);

        CompareUntilIdle(sim, Hero(sim), out Position last);

        Assert.Equal(Simulation.TileCenter(tx, ty), last);
        Assert.Equal(0, HeroOf(sim).Stamina);
    }

    [Fact]
    [Trait("Req", "FR-HERO-01")]
    public void ThePreviewEqualsTheNextTickAcrossRoadTilesWhileSprinting()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        (int hx, int hy) = HeroTile(sim);
        (int tx, int ty) = StraightTarget(sim, 8);
        int dx = Math.Sign(tx - hx);
        int dy = Math.Sign(ty - hy);
        for (int i = 2; i <= 5; i++)
        {
            int x = hx + (dx * i);
            int y = hy + (dy * i);
            int threshold = i % 2 == 0 ? sim.Content.Roads.RoadThreshold : sim.Content.Roads.TrailThreshold;
            while (world.Tiles.GetWalkCounter(x, y) < threshold)
            {
                world.Tiles.Trample(x, y);
            }
        }

        Assert.True(world.Tiles.GetStepPermille(hx + (dx * 2), hy + (dy * 2)) < Core.Tiles.WalkLayer.PermilleBase);
        sim.Enqueue(new MoveHeroCommand(tx, ty, Sprint: true));
        sim.Step();

        CompareUntilIdle(sim, Hero(sim), out Position last);

        Assert.Equal(Simulation.TileCenter(tx, ty), last);
    }

    [Fact]
    [Trait("Req", "FR-NPC-02")]
    public void ThePreviewOfAResidentUsesTheResidentPace()
    {
        Simulation sim = Core.Tests.Residents.ResidentTestWorld.NewResidentGame(Core.Tests.Residents.ResidentTestWorld.Certain);
        Core.Tests.Residents.ResidentTestWorld.Settle(sim, houses: 1);
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, Core.Tests.Residents.ResidentTestWorld.ArrivalTick(sim, 0));
        EntityId newcomer = Core.Tests.Residents.ResidentTestWorld.Newest(sim);
        Assert.Equal(ResidentState.Arriving, sim.World!.Residents.Get(newcomer).State);

        Assert.True(WalkPreview.TryGetPace(sim, newcomer, out WalkPace pace));
        Assert.Equal(new WalkPace(sim.Content.Economy.ResidentStepTicks, Mover.ProgressPerTick), pace);
        Mover mover = sim.World.Movers.Get(newcomer);
        PassabilityGrid grid = sim.World.Pathfinder.Grid;

        CompareUntilIdle(sim, newcomer, out Position last);

        Assert.Equal(Simulation.TileCenter(grid.XOf(mover.Goal), grid.YOf(mover.Goal)), last);
    }

    [Fact]
    [Trait("Req", "FR-HERO-01")]
    public void ThePreviewChangesNothing()
    {
        Simulation a = NewGame();
        Simulation b = NewGame();
        (int tx, int ty) = StraightTarget(a, 6);
        a.Enqueue(new MoveHeroCommand(tx, ty, Sprint: true));
        b.Enqueue(new MoveHeroCommand(tx, ty, Sprint: true));
        for (int t = 0; t < 6; t++)
        {
            a.Step();
            b.Step();
            Assert.True(WalkPreview.TryNextPosition(a, Hero(a), out _));
            Assert.True(WalkPreview.TryGetPace(a, Hero(a), out _));
            Assert.Null(a.ComputeHashes().FindFirstMismatch(b.ComputeHashes()));
        }
    }

    [Fact]
    [Trait("Req", "FR-HERO-01")]
    public void AnEntityWithoutAMoverHasNoPreview()
    {
        Simulation sim = NewGame();
        EntityId stranger = sim.Entities.Create();
        sim.Positions.Add(stranger, Simulation.TileCenter(1, 1));

        Assert.False(WalkPreview.TryNextPosition(sim, stranger, out _));
        Assert.False(WalkPreview.TryGetPace(sim, stranger, out _));
        Assert.False(WalkPreview.TryNextPosition(new Simulation(5, SimTestData.Real), EntityId.None, out _));
    }

    // Before every tick takes the preview, steps and compares it with the real position; returns the number of
    // compared ticks and the last real position once the walker stops.
    private static int CompareUntilIdle(Simulation sim, EntityId entity, out Position last, int limit = 2000)
    {
        for (int ticks = 0; ticks < limit; ticks++)
        {
            if (!WalkPreview.TryNextPosition(sim, entity, out Position next))
            {
                Assert.False(sim.World!.Movers.Get(entity).IsMoving);
                last = sim.Positions.Get(entity);
                return ticks;
            }

            sim.Step();
            Assert.Equal(next, sim.Positions.Get(entity));
        }

        throw new InvalidOperationException($"The walker did not stop in {limit} ticks.");
    }
}
