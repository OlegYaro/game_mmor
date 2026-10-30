using Core.Entities;
using Core.Heroes;
using Core.Logging;
using Core.Pathfinding;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.Heroes.HeroTestWorld;

namespace Core.Tests.Save;

/// <summary>
/// No entity may stand off the map in a game with a world: the load refuses such a save (robustness audit 4.1), so
/// neither hero orders nor markers may put one there. Regression for the world golden, whose random script spawned
/// markers at negative tiles and so produced an unloadable save.
/// </summary>
public sealed class OffMapPositionTests
{
    private const int Size = 64;

    [Theory]
    [InlineData(-1, 5)]
    [InlineData(5, -1)]
    [InlineData(-2, 0)]
    [InlineData(Size, 5)]
    [InlineData(5, Size)]
    [InlineData(int.MinValue, int.MinValue)]
    [InlineData(int.MaxValue, int.MaxValue)]
    [Trait("Req", "FR-HERO-01")]
    [Trait("Req", "FR-SAVE-04")]
    public void MoveHeroOffTheMapIsRejectedAndTheSaveStillLoads(int x, int y)
    {
        Simulation sim = NewGame();
        (int hx, int hy) = HeroTile(sim);

        sim.Enqueue(new MoveHeroCommand(x, y, Sprint: true));
        sim.Step();
        Assert.Equal(HeroOrderResult.OutsideMap, HeroOf(sim).LastOrder);
        Assert.False(MoverOf(sim).IsMoving);

        sim.Step(50);
        Assert.Equal((hx, hy), HeroTile(sim));
        AssertAllOnMap(sim);
        AssertSaveLoads(sim);
    }

    [Fact]
    [Trait("Req", "FR-HERO-01")]
    [Trait("Req", "FR-SAVE-04")]
    public void HeroWalkingToTheMapEdgeStaysOnTheMap()
    {
        Simulation sim = NewGame();
        sim.Enqueue(new RevealAllCommand());
        sim.Step();

        // The reachable passable tile closest to the map edge (the generator may keep the outermost ring impassable).
        (int hx, int hy) = HeroTile(sim);
        Pathfinder pathfinder = sim.World!.Pathfinder;
        var path = new List<int>();
        (int X, int Y)? accepted = Enumerable.Range(0, Size * Size)
            .Select(i => (X: i % Size, Y: i / Size))
            .OrderBy(t => Math.Min(Math.Min(t.X, t.Y), Math.Min(Size - 1 - t.X, Size - 1 - t.Y)))
            .ThenBy(t => Math.Abs(t.X - hx) + Math.Abs(t.Y - hy))
            .ThenBy(t => t.Y)
            .ThenBy(t => t.X)
            .Cast<(int X, int Y)?>()
            .FirstOrDefault(t => pathfinder.Grid.IsPassable(t!.Value.X, t.Value.Y)
                && pathfinder.FindPath(pathfinder.Grid.Index(hx, hy), pathfinder.Grid.Index(t.Value.X, t.Value.Y), path, 100_000).Status == PathStatus.Found);
        Assert.NotNull(accepted);
        sim.Enqueue(new MoveHeroCommand(accepted.Value.X, accepted.Value.Y, Sprint: true));
        sim.Step();
        Assert.Equal(HeroOrderResult.Accepted, HeroOf(sim).LastOrder);
        for (int i = 0; i < 5000 && MoverOf(sim).IsMoving; i++)
        {
            sim.Step();
            AssertAllOnMap(sim);
        }

        Assert.Equal(accepted.Value, HeroTile(sim));

        // An order past the nearest edge is refused; the hero stays where it is.
        (int ex, int ey) = accepted.Value;
        (int ox, int oy) = new[] { (ex, -1, ey), (Size - 1 - ex, Size, ey), (ey, ex, -1), (Size - 1 - ey, ex, Size) }
            .OrderBy(s => s.Item1)
            .Select(s => (s.Item2, s.Item3))
            .First();
        sim.Enqueue(new MoveHeroCommand(ox, oy));
        sim.Step(20);
        Assert.Equal(HeroOrderResult.OutsideMap, HeroOf(sim).LastOrder);
        Assert.Equal(accepted.Value, HeroTile(sim));
        AssertSaveLoads(sim);
    }

    [Theory]
    [InlineData(-271, 144)] // the first marker of the world golden: tile (-2, 0)
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    [InlineData(Size * Position.UnitsPerTile, 0)]
    [InlineData(0, Size * Position.UnitsPerTile)]
    [InlineData(int.MinValue, int.MaxValue)]
    [Trait("Req", "FR-SAVE-04")]
    public void OffMapMarkerIsIgnoredInAWorldGame(int x, int y)
    {
        Simulation sim = NewGame();
        int entities = sim.Entities.Registry.AliveEntities().Count();

        sim.Enqueue(new SpawnMarkerCommand(new Position(x, y)));
        sim.Step();

        Assert.Equal(entities, sim.Entities.Registry.AliveEntities().Count());
        Assert.Contains(sim.Log.GetEvents(), e => e.Level == LogLevel.Warning && e.Render().Contains("spawn_marker ignored", StringComparison.Ordinal));
        AssertSaveLoads(sim);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData((Size * Position.UnitsPerTile) - 1, (Size * Position.UnitsPerTile) - 1)]
    [Trait("Req", "FR-SAVE-04")]
    public void MarkerOnTheMapEdgeIsSpawned(int x, int y)
    {
        Simulation sim = NewGame();
        int entities = sim.Entities.Registry.AliveEntities().Count();

        sim.Enqueue(new SpawnMarkerCommand(new Position(x, y)));
        sim.Step();

        Assert.Equal(entities + 1, sim.Entities.Registry.AliveEntities().Count());
        AssertSaveLoads(sim);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void WithoutAWorldMarkersMayStandAnywhere()
    {
        var sim = new Simulation(7, SimTestData.Real);
        sim.Enqueue(new SpawnMarkerCommand(new Position(-271, 144)));
        sim.Step();

        Assert.Equal(1, sim.Positions.Count);
        AssertSaveLoads(sim);
    }

    private static void AssertAllOnMap(Simulation sim)
    {
        int size = sim.World!.Size;
        ReadOnlySpan<EntityId> entities = sim.Positions.Entities;
        Span<Position> values = sim.Positions.Values;
        for (int i = 0; i < entities.Length; i++)
        {
            Assert.True((uint)values[i].TileX < (uint)size && (uint)values[i].TileY < (uint)size,
                $"{entities[i]} at ({values[i].TileX}, {values[i].TileY}) is off the {size}² map.");
        }
    }

    private static void AssertSaveLoads(Simulation sim)
    {
        SaveLoadResult loaded = SaveGame.Read(SaveGame.ToBytes(sim), SimTestData.Real);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.Null(loaded.Simulation!.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
    }
}
