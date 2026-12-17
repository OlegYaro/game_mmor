using Core.Determinism;
using Core.Pathfinding;

namespace Core.Tests.Pathfinding;

/// <summary>
/// The raise of tiles (slice C4, ADR 0014 b, <c>docs/research/siege-walls.md</c> option D): a wall top two steps above the
/// ground is a surface one walks along but not onto from the ground; stairs one step up join both; a diagonal wall cannot
/// be walked; the incremental mask and connectivity updates equal a full rebuild (ADR 0014 risk 3); the twin grid of the
/// other path side shares the raise and the connectivity.
/// </summary>
public sealed class RaiseTests
{
    private const int East = 0;
    private const int South = 1;
    private const int North = 3;
    private const int SouthEast = 4;

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void AWallTopIsWalkedAlongAndReachedOnlyOverTheStairs()
    {
        TestMap map = PathTestMaps.Open(16);
        for (int x = 2; x <= 12; x++)
        {
            map.Pathfinder.SetRaise(x, 5, 2);
        }

        map.Pathfinder.SetRaise(2, 6, 1); // stairs inside, under the wall's west end
        PassabilityGrid grid = map.Grid;

        Assert.Equal(2, grid.HeightAt(7, 5));
        Assert.Equal(2, grid.RaiseAt(7, 5));
        Assert.False(grid.CanStep(7, 6, North)); // from the ground inside
        Assert.False(grid.CanStep(7, 4, South)); // from the ground outside
        Assert.True(grid.CanStep(7, 5, East)); // along the top
        Assert.True(grid.CanStep(2, 7, North)); // ground -> stairs
        Assert.True(grid.CanStep(2, 6, North)); // stairs -> top

        var path = new List<int>();
        PathResult result = map.Pathfinder.FindPath(grid.Index(7, 8), grid.Index(10, 5), path, 10_000);
        Assert.Equal(PathStatus.Found, result.Status);
        Assert.Contains(grid.Index(2, 6), path);

        // Without the stairs the top is cut off from the ground.
        map.Pathfinder.SetRaise(2, 6, 0);
        Assert.False(map.Pathfinder.IsReachable(7, 8, 10, 5));
        Assert.True(map.Pathfinder.IsReachable(7, 8, 7, 2)); // around the wall's end
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void ADiagonalWallCannotBeWalked()
    {
        TestMap map = PathTestMaps.Open(12);
        for (int i = 2; i <= 6; i++)
        {
            map.Pathfinder.SetRaise(i, i, 2);
        }

        Assert.False(map.Grid.CanStep(3, 3, SouthEast));
        Assert.False(map.Pathfinder.IsReachable(3, 3, 4, 4));

        // Joined by a straight step (a 4-connected line), it is walkable.
        map.Pathfinder.SetRaise(4, 3, 2);
        Assert.True(map.Pathfinder.IsReachable(3, 3, 4, 4));
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void RaiseIsCheckedAndUnchangedRaiseChangesNothing()
    {
        TestMap map = PathTestMaps.Open(8);
        Assert.Throws<ArgumentOutOfRangeException>(() => map.Grid.SetRaise(1, 1, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => map.Grid.SetRaise(1, 1, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => map.Grid.SetRaise(8, 1, 1));
        Assert.True(map.Pathfinder.SetRaise(1, 1, 2));
        Assert.False(map.Pathfinder.SetRaise(1, 1, 2));
        Assert.Equal(1, map.Grid.RaisedTiles);
        Assert.True(map.Pathfinder.SetRaise(1, 1, 0));
        Assert.Equal(0, map.Grid.RaisedTiles);
        Assert.Equal(0, map.Grid.RaiseAt(-1, 0));
    }

    // ADR 0014 risk 3: a mistake in the neighbours' update would break the connectivity silently. Random raises on random
    // maps, updated tile by tile, must give exactly the masks of a full recomputation and the components of a fresh map.
    [Theory]
    [Trait("Req", "FR-WAR-06")]
    [InlineData(11UL, 48)]
    [InlineData(23UL, 64)]
    [InlineData(37UL, 40)]
    public void IncrementalRaiseUpdatesEqualAFullRebuild(ulong seed, int size)
    {
        TestMap map = PathTestMaps.Random(seed, size, waterPermille: 40, blockedPermille: 80);
        var rng = new Xoshiro256StarStar(seed * 7919);
        _ = map.Pathfinder.IsReachable(0, 0, size - 1, size - 1); // build the connectivity first, then update it piecemeal
        for (int round = 0; round < 6; round++)
        {
            for (int i = 0; i < 120; i++)
            {
                int x = rng.NextInt(size);
                int y = rng.NextInt(size);
                map.Pathfinder.SetRaise(x, y, rng.ChancePermille(300) ? 0 : rng.NextInt(1, 4));
                if (rng.ChancePermille(100))
                {
                    _ = map.Pathfinder.Connectivity.GetComponent(0); // rebuild some of the way through
                }
            }

            int[] masks = AllMasks(map.Grid);
            int[] components = [.. Enumerable.Range(0, size * size).Select(i => map.Pathfinder.Connectivity.GetComponent(i))];

            map.Grid.RecomputeAllMasks();
            Assert.Equal(masks, AllMasks(map.Grid));
            var fresh = new ConnectivityMap(map.Grid);
            int[] expected = [.. Enumerable.Range(0, size * size).Select(i => fresh.GetComponent(i))];
            AssertSamePartition(expected, components);
        }
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    public void TheTwinGridSharesRaiseAndConnectivityButNotCosts()
    {
        var cost = new TestCost(16, 1);
        TestMap map = PathTestMaps.Parse(cost, [.. Enumerable.Repeat(new string('.', 16), 16)]);
        var otherCost = new TestCost(16, 1);
        otherCost.Set(8, 8, 900);
        var twinGrid = new PassabilityGrid(map.Grid, otherCost);
        var twin = new Pathfinder(twinGrid, map.Pathfinder);

        Assert.Same(map.Pathfinder.Connectivity, twin.Connectivity);
        map.Pathfinder.SetRaise(4, 4, 2);
        Assert.Equal(2, twinGrid.RaiseAt(4, 4));
        Assert.Equal(map.Grid.StepMask(4, 5), twinGrid.StepMask(4, 5));

        // Same search arrays, different costs: the twin goes around its dear tile, the original straight through.
        var path = new List<int>();
        map.Pathfinder.FindPath(map.Grid.Index(8, 6), map.Grid.Index(8, 10), path, 10_000);
        Assert.Contains(map.Grid.Index(8, 8), path);
        twin.FindPath(map.Grid.Index(8, 6), map.Grid.Index(8, 10), path, 10_000);
        Assert.DoesNotContain(map.Grid.Index(8, 8), path);
        map.Pathfinder.FindPath(map.Grid.Index(8, 6), map.Grid.Index(8, 10), path, 10_000);
        Assert.Contains(map.Grid.Index(8, 8), path);
    }

    private static int[] AllMasks(PassabilityGrid grid)
    {
        int[] masks = new int[grid.TileCount];
        for (int i = 0; i < masks.Length; i++)
        {
            masks[i] = grid.StepMask(i % grid.Size, i / grid.Size);
        }

        return masks;
    }

    // The same tiles are passable and two tiles share a component in one labelling exactly when they do in the other.
    private static void AssertSamePartition(int[] expected, int[] actual)
    {
        var forward = new Dictionary<int, int>();
        var backward = new Dictionary<int, int>();
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i] == ConnectivityMap.NoComponent, actual[i] == ConnectivityMap.NoComponent);
            if (expected[i] == ConnectivityMap.NoComponent)
            {
                continue;
            }

            Assert.Equal(forward.TryAdd(expected[i], actual[i]) ? actual[i] : forward[expected[i]], actual[i]);
            Assert.Equal(backward.TryAdd(actual[i], expected[i]) ? expected[i] : backward[actual[i]], expected[i]);
        }
    }
}
