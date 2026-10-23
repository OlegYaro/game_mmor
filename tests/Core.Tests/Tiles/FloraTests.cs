using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Tests.Sim;
using Core.Tiles;
using Core.WorldGen;

namespace Core.Tests.Tiles;

/// <summary>
/// Stumps and saplings in the tile layer (FR-WORLD-04, gdd-issues B4, P-70): a felled tree leaves a stump that disappears
/// exactly the stump days later and frees the tile, saplings become young trees and then trees with a stock from the
/// world's range, building clears flora, and the layer saves, loads and hashes canonically.
/// </summary>
public sealed class FloraTests
{
    private const int TicksPerDay = 9000;

    // Neighbourhood radius of the test map searches (geometry of the tests, not balance).
    private const int Radius = 2;

    private static readonly Lazy<WorldMap> _map = new(() => WorldGenerator.Generate(new WorldGenRequest(0xF10_4A, 128, SimTestData.Real.WorldGen)));

    private static WorldMap Map => _map.Value;

    private static RegrowthBalanceDef Regrowth => SimTestData.Real.Regrowth;

    private static long StumpTicks => (long)Regrowth.StumpDays * TicksPerDay;

    private static TreeParams Trees => SimTestData.Real.WorldGen.Resources.Trees;

    private static TileChanges NewTiles() => new(Map, SimTestData.Real.Roads);

    // A map tree whose neighbourhood of the radius holds `trees` other trees (0: isolated; -1: at least one).
    private static (int X, int Y) FindTree(int trees, int skip = 0)
    {
        for (int y = Radius; y < Map.Size - Radius; y++)
        {
            for (int x = Radius; x < Map.Size - Radius; x++)
            {
                if (Map.GetResource(x, y) != ResourceKind.Tree)
                {
                    continue;
                }

                int around = 0;
                for (int dy = -Radius; dy <= Radius; dy++)
                {
                    for (int dx = -Radius; dx <= Radius; dx++)
                    {
                        around += (dx != 0 || dy != 0) && Map.GetResource(x + dx, y + dy) == ResourceKind.Tree ? 1 : 0;
                    }
                }

                if ((trees < 0 ? around > 0 : around == trees) && skip-- == 0)
                {
                    return (x, y);
                }
            }
        }

        throw new InvalidOperationException("No such tree on the test map.");
    }

    // A land tile without a node such that the tiles from it to `width` tiles east, and the radius around them, hold
    // no node, water or river.
    private static (int X, int Y) FindOpenLand(int width = 0)
    {
        for (int y = Radius; y < Map.Size - Radius; y++)
        {
            for (int x = Radius; x < Map.Size - Radius - width; x++)
            {
                bool open = true;
                for (int dy = -Radius; dy <= Radius && open; dy++)
                {
                    for (int dx = -Radius; dx <= width + Radius && open; dx++)
                    {
                        open = Map.GetResource(x + dx, y + dy) == ResourceKind.None && !Map.Terrain.IsWater(x + dx, y + dy) && !Map.Terrain.IsRiver(x + dx, y + dy);
                    }
                }

                if (open)
                {
                    return (x, y);
                }
            }
        }

        throw new InvalidOperationException("No open land on the test map.");
    }

    private static void Fell(TileChanges tiles, int x, int y) => Assert.True(tiles.TakeResource(x, y, int.MaxValue) > 0);

    // Runs the day starts from `fromDay` to `toDay` (both included) like the tile system (old stumps go, then the daily
    // pass) and returns the day each watched tile first held a tree, or -1.
    private static long[] RunDays(TileChanges tiles, long fromDay, long toDay, params (int X, int Y)[] watched)
    {
        long[] grownOn = [.. watched.Select(_ => -1L)];
        for (long day = fromDay; day <= toDay; day++)
        {
            tiles.AdvanceTo(day * TicksPerDay);
            tiles.RemoveOldStumps(StumpTicks);
            tiles.GrowFlora(Regrowth, Trees, TicksPerDay);
            for (int i = 0; i < watched.Length; i++)
            {
                if (grownOn[i] < 0 && tiles.GetEffectiveResource(watched[i].X, watched[i].Y) == ResourceKind.Tree)
                {
                    grownOn[i] = day;
                }
            }
        }

        return grownOn;
    }

    private static ulong Hash(TileChanges tiles) => new StateHasher().Hash(tiles);

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    public void AFelledTreeLeavesAStumpThatDisappearsExactlyTheStumpDaysLater()
    {
        TileChanges tiles = NewTiles();
        (int x, int y) = FindTree(-1);
        int stock = Map.GetResourceAmount(x, y);
        long felled = (2 * TicksPerDay) + 4321; // felled in the middle of day 2
        tiles.AdvanceTo(felled);

        Assert.Equal(stock - 1, tiles.TakeResource(x, y, stock - 1));
        Assert.Equal(FloraState.None, tiles.GetFlora(x, y)); // a lowered tree is still a tree
        long version = tiles.Version;
        Fell(tiles, x, y);

        Assert.Equal(FloraState.Stump, tiles.GetFlora(x, y));
        Assert.Equal(felled, tiles.GetFloraTick(x, y));
        Assert.Equal(ResourceKind.None, tiles.GetEffectiveResource(x, y));
        Assert.Equal(0, tiles.GetEffectiveAmount(x, y));
        Assert.Equal(0, tiles.TakeResource(x, y, 5));
        Assert.False(tiles.CanPlant(x, y)); // a stump takes no sapling
        Assert.Equal(1, tiles.FloraTiles);
        Assert.True(tiles.Version > version);

        // The daily pass leaves it alone; one tick short of the stump days it still stands.
        RunDays(tiles, 3, 3);
        tiles.AdvanceTo(felled + StumpTicks - 1);
        Assert.Equal(0, tiles.RemoveOldStumps(StumpTicks));
        Assert.Equal(FloraState.Stump, tiles.GetFlora(x, y));

        // Exactly the stump days after the felling it is gone: free land, the map's tree stays used up, and the chunk is redrawn.
        version = tiles.Version;
        tiles.AdvanceTo(felled + StumpTicks);
        Assert.Equal(1, tiles.RemoveOldStumps(StumpTicks));
        Assert.Equal(FloraState.None, tiles.GetFlora(x, y));
        Assert.Equal(-1, tiles.GetFloraTick(x, y));
        Assert.Equal(0, tiles.FloraTiles);
        Assert.True(tiles.Version > version);
        Assert.True(tiles.IsResourceChanged(x, y));
        Assert.Equal(ResourceKind.None, tiles.GetEffectiveResource(x, y));
        Assert.True(tiles.CanPlant(x, y));
        Assert.Equal(0, tiles.RemoveOldStumps(StumpTicks));

        // No stump ever grows back by itself.
        Assert.Equal([-1L], RunDays(tiles, 4, 40, (x, y)));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    public void StumpsDisappearInFellingOrderAndAClearedStumpIsSkipped()
    {
        TileChanges tiles = NewTiles();
        (int ax, int ay) = FindTree(-1);
        (int bx, int by) = FindTree(-1, skip: 1);
        (int lx, int ly) = FindOpenLand();
        var owner = new EntityId(3, 1);
        tiles.AdvanceTo(100);
        Fell(tiles, ax, ay);
        tiles.AdvanceTo(200);
        Fell(tiles, bx, by);

        // A building clears the first stump and goes; a sapling is planted where it stood.
        Assert.True(tiles.TryOccupy(ax, ay, owner));
        Assert.True(tiles.Release(ax, ay, owner));
        tiles.AdvanceTo(250);
        Assert.True(tiles.Plant(ax, ay));
        Assert.True(tiles.Plant(lx, ly));

        tiles.AdvanceTo(100 + StumpTicks);
        Assert.Equal(0, tiles.RemoveOldStumps(StumpTicks)); // the queued stump is gone already: the sapling stays
        Assert.Equal(FloraState.Sapling, tiles.GetFlora(ax, ay));
        Assert.Equal(FloraState.Stump, tiles.GetFlora(bx, by));
        tiles.AdvanceTo(200 + StumpTicks);
        Assert.Equal(1, tiles.RemoveOldStumps(StumpTicks));
        Assert.Equal(FloraState.None, tiles.GetFlora(bx, by));
        Assert.Equal(2, tiles.FloraTiles);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    public void ASaplingGrowsIntoATreeWithAStockFromTheWorldRange()
    {
        TileChanges tiles = NewTiles();
        (int x, int y) = FindOpenLand();
        tiles.AdvanceTo(123);
        long version = tiles.Version;

        Assert.True(tiles.CanPlant(x, y));
        Assert.True(tiles.Plant(x, y));
        Assert.True(tiles.Version > version);
        Assert.Equal(FloraState.Sapling, tiles.GetFlora(x, y));
        Assert.True(tiles.IsSapling(x, y));
        Assert.Equal(123, tiles.GetFloraTick(x, y));
        Assert.Equal(ResourceKind.None, tiles.GetEffectiveResource(x, y));
        Assert.False(tiles.CanPlant(x, y));
        Assert.False(tiles.Plant(x, y));

        // A sprout until half of the days have passed at a day start, then a young tree (same planting tick), a tree at
        // the first day start after all of them (planted at tick 123 of day 0).
        long half = ((Regrowth.SaplingGrowDays * (long)TicksPerDay) + (2 * 123) + (2 * TicksPerDay) - 1) / (2 * TicksPerDay);
        Assert.Equal([-1L], RunDays(tiles, 1, half - 1, (x, y)));
        Assert.Equal(FloraState.Sapling, tiles.GetFlora(x, y));
        version = tiles.Version;
        RunDays(tiles, half, half);
        Assert.Equal(FloraState.Young, tiles.GetFlora(x, y));
        Assert.True(tiles.IsSapling(x, y));
        Assert.True(tiles.Version > version);
        Assert.Equal(123, tiles.GetFloraTick(x, y));
        Assert.Equal(ResourceKind.None, tiles.GetEffectiveResource(x, y));
        long[] grown = RunDays(tiles, half + 1, Regrowth.SaplingGrowDays + 1, (x, y));
        Assert.Equal(Regrowth.SaplingGrowDays + 1L, grown[0]);
        Assert.Equal(FloraState.Tree, tiles.GetFlora(x, y));
        Assert.False(tiles.IsSapling(x, y));
        Assert.Equal(ResourceKind.Tree, tiles.GetEffectiveResource(x, y));
        int stock = tiles.GetEffectiveAmount(x, y);
        Assert.InRange(stock, Trees.StockMin, Trees.StockMax);

        // The stock depends only on the seed and the tile.
        TileChanges other = NewTiles();
        other.AdvanceTo(5 * TicksPerDay);
        Assert.True(other.Plant(x, y));
        RunDays(other, 6, 6 + Regrowth.SaplingGrowDays);
        Assert.Equal(stock, other.GetEffectiveAmount(x, y));

        // A grown tree gives wood like any other and leaves a stump, which goes like any other.
        Assert.Equal(3, tiles.TakeResource(x, y, 3));
        Assert.Equal(stock - 3, tiles.GetEffectiveAmount(x, y));
        Assert.Equal(stock - 3, tiles.TakeResource(x, y, 1000));
        Assert.Equal(FloraState.Stump, tiles.GetFlora(x, y));
        Assert.Equal(tiles.Tick, tiles.GetFloraTick(x, y));
        tiles.AdvanceTo(tiles.Tick + StumpTicks);
        Assert.Equal(1, tiles.RemoveOldStumps(StumpTicks));
        Assert.Equal(0, tiles.FloraTiles);
        Assert.Equal(Hash(NewTiles()), Hash(tiles)); // nothing differs from the map any more
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    public void TreesAndSaplingsAreCountedWithinARadius()
    {
        TileChanges tiles = NewTiles();
        (int x, int y) = FindOpenLand(4);
        (int tx, int ty) = FindTree(-1);
        tiles.AdvanceTo(10);

        Assert.False(tiles.HasTreeWithin(x, y, 2));
        Assert.True(tiles.HasTreeWithin(tx, ty, 2)); // a grove: other map trees around
        Assert.True(tiles.Plant(x + 2, y));
        Assert.True(tiles.HasTreeWithin(x, y, 2));
        Assert.False(tiles.HasTreeWithin(x, y, 1));
        Assert.False(tiles.HasTreeWithin(x + 2, y, 1)); // the tile itself does not count
        Assert.Throws<ArgumentOutOfRangeException>(() => tiles.HasTreeWithin(-1, 0, 1));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    public void SaplingsGoOnlyOnFreeLandAndBuildingsClearFlora()
    {
        TileChanges tiles = NewTiles();
        (int tx, int ty) = FindTree(-1);
        (int lx, int ly) = FindOpenLand();
        var owner = new EntityId(3, 1);
        int water = Enumerable.Range(0, Map.Size * Map.Size).First(i => Map.Terrain.IsWater(i % Map.Size, i / Map.Size));

        Assert.False(tiles.CanPlant(tx, ty)); // a node
        Assert.False(tiles.CanPlant(water % Map.Size, water / Map.Size));
        Assert.True(tiles.TryOccupy(lx, ly, owner));
        Assert.False(tiles.CanPlant(lx, ly)); // a building
        Assert.True(tiles.Release(lx, ly, owner));
        Assert.Throws<ArgumentOutOfRangeException>(() => tiles.CanPlant(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => tiles.GetFlora(0, Map.Size));

        // A felled tree's tile takes no sapling (its stump is there) until a building clears the stump.
        Fell(tiles, tx, ty);
        Assert.False(tiles.CanPlant(tx, ty));
        Assert.True(tiles.TryOccupy(tx, ty, owner));
        Assert.Equal(FloraState.None, tiles.GetFlora(tx, ty));
        Assert.True(tiles.Plant(lx, ly));
        Assert.True(tiles.TryOccupy(lx, ly, owner));
        Assert.Equal(FloraState.None, tiles.GetFlora(lx, ly));
        Assert.Equal(0, tiles.FloraTiles);

        // Once the building is gone, the felled map tree's tile is free land: a sapling there grows into the map's tree.
        Assert.True(tiles.Release(tx, ty, owner));
        Assert.True(tiles.CanPlant(tx, ty));
        Assert.True(tiles.Plant(tx, ty));
        RunDays(tiles, 1, Regrowth.SaplingGrowDays + 1);
        Assert.Equal(FloraState.None, tiles.GetFlora(tx, ty));
        Assert.Equal(Map.GetResourceAmount(tx, ty), tiles.GetEffectiveAmount(tx, ty));
        Assert.False(tiles.IsResourceChanged(tx, ty));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    public void NoSaplingGoesOnAVeinTile()
    {
        // The map of the mine tests: one ore vein.
        WorldMap map = WorldGenerator.Generate(new WorldGenRequest(Jobs.MineJobTests.VeinSeed, 64, SimTestData.Real.WorldGen));
        var tiles = new TileChanges(map, SimTestData.Real.Roads);
        (int vx, int vy) = (map.Veins[0].X, map.Veins[0].Y);
        Assert.True(WorldNames.IsVein(map.GetResource(vx, vy)));

        // Even mined out (the node is gone) a vein tile stays no place for a tree.
        tiles.TakeResource(vx, vy, int.MaxValue);
        Assert.Equal(ResourceKind.None, tiles.GetEffectiveResource(vx, vy));
        Assert.False(tiles.CanPlant(vx, vy));
        Assert.False(tiles.Plant(vx, vy));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-04")]
    [Trait("Req", "FR-SAVE-04")]
    public void FloraSavesLoadsAndContinuesLikeTheOriginal()
    {
        TileChanges tiles = NewTiles();
        (int ax, int ay) = FindTree(-1);
        (int bx, int by) = FindOpenLand(6);
        (int sx, int sy) = (bx + 3, by);
        (int yx, int yy) = (bx + 6, by);
        tiles.AdvanceTo(0);
        Assert.True(tiles.Plant(bx, by));
        RunDays(tiles, 1, Regrowth.SaplingGrowDays + 1);
        Assert.Equal(FloraState.Tree, tiles.GetFlora(bx, by));

        // A stump of a map tree, a stump of a grown tree, a young tree and a sprout, saved in the middle of the stumps' day.
        long day = Regrowth.SaplingGrowDays + 1L;
        tiles.AdvanceTo((day * TicksPerDay) + 77);
        Assert.True(tiles.Plant(yx, yy));
        RunDays(tiles, day + 1, day + 2);
        long felled = ((day + 2) * TicksPerDay) + 500;
        tiles.AdvanceTo(felled);
        Fell(tiles, ax, ay);
        Fell(tiles, bx, by);
        Assert.True(tiles.Plant(sx, sy));
        tiles.AdvanceTo(felled + 4000);
        Assert.Equal(FloraState.Young, tiles.GetFlora(yx, yy));

        TileChangesState state = tiles.CaptureState();
        Assert.Equal(4, state.Flora.Sum(c => c.States.Count));
        Assert.All(state.Flora, c => Assert.Equal(TileChanges.MaskWords, c.Mask.Count));
        TileChanges restored = NewTiles();
        restored.AdvanceTo(tiles.Tick);
        restored.Load(state, new EntityRegistry());
        Assert.Equal(Hash(tiles), Hash(restored));
        Assert.Equal(FloraState.Stump, restored.GetFlora(bx, by));
        Assert.Equal(FloraState.Young, restored.GetFlora(yx, yy));
        Assert.Equal(tiles.GetFloraTick(sx, sy), restored.GetFloraTick(sx, sy));

        // Both lose their stumps in the same tick (the queue is rebuilt on load) and grow the same.
        foreach (TileChanges layer in new[] { tiles, restored })
        {
            layer.AdvanceTo(felled + StumpTicks - 1);
            Assert.Equal(0, layer.RemoveOldStumps(StumpTicks));
            layer.AdvanceTo(felled + StumpTicks);
            Assert.Equal(2, layer.RemoveOldStumps(StumpTicks));
        }

        long last = day + 2 + Regrowth.SaplingGrowDays + 2;
        long[] original = RunDays(tiles, day + 4, last, (sx, sy), (yx, yy));
        long[] loaded = RunDays(restored, day + 4, last, (sx, sy), (yx, yy));
        Assert.Equal(original, loaded);
        Assert.Equal([day + 2 + Regrowth.SaplingGrowDays + 1, day + Regrowth.SaplingGrowDays + 1], original);
        Assert.Equal(Hash(tiles), Hash(restored));

        // The same changes in another order give the same hash: the layer is canonical.
        TileChanges first = NewTiles();
        TileChanges second = NewTiles();
        first.AdvanceTo(50);
        second.AdvanceTo(50);
        Fell(first, ax, ay);
        Assert.True(first.Plant(sx, sy));
        Assert.True(second.Plant(sx, sy));
        Fell(second, ax, ay);
        Assert.Equal(Hash(first), Hash(second));
        Assert.NotEqual(Hash(NewTiles()), Hash(first));
    }

    [Theory]
    [Trait("Req", "FR-WORLD-04")]
    [Trait("Req", "FR-SAVE-04")]
    [InlineData("state")]
    [InlineData("future")]
    [InlineData("tree-on-map-tree")]
    [InlineData("stump-with-stock")]
    [InlineData("tree-without-stock")]
    [InlineData("on-a-node")]
    [InlineData("occupied")]
    [InlineData("water")]
    [InlineData("counts")]
    public void InvalidFloraIsRejected(string damage)
    {
        (int tx, int ty) = FindTree(-1);
        (int lx, int ly) = FindOpenLand();
        int water = Enumerable.Range(0, Map.Size * Map.Size).First(i => Map.Terrain.IsWater(i % Map.Size, i / Map.Size));
        var registry = new EntityRegistry();
        EntityId owner = registry.Create();
        FloraChunkState sapling = OneTile(lx, ly, FloraState.Sapling, 50, 0);
        var felledTree = new ResourceChunkState(tx / 32, ty / 32, OneTile(tx, ty, FloraState.Stump, 0, 0).Mask, [0]);
        TileChangesState state = damage switch
        {
            "state" => new([], [], [sapling with { States = [FloraState.None] }], []),
            "future" => new([], [], [sapling with { Ticks = [101] }], []),
            "tree-on-map-tree" => new([felledTree], [], [OneTile(tx, ty, FloraState.Tree, 50, 5)], []),
            "stump-with-stock" => new([], [], [sapling with { States = [FloraState.Stump], Stocks = [3] }], []),
            "tree-without-stock" => new([], [], [sapling with { States = [FloraState.Tree] }], []),
            "on-a-node" => new([], [], [OneTile(tx, ty, FloraState.Stump, 50, 0)], []),
            "occupied" => new([], [new OccupancyChunkState(sapling.ChunkX, sapling.ChunkY, sapling.Mask, [owner])], [sapling], []),
            "water" => new([], [], [OneTile(water % Map.Size, water / Map.Size, FloraState.Sapling, 50, 0)], []),
            "counts" => new([], [], [sapling with { Ticks = [] }], []),
            _ => throw new ArgumentOutOfRangeException(nameof(damage)),
        };
        TileChanges target = NewTiles();
        target.AdvanceTo(100);
        TileChanges empty = NewTiles();
        empty.AdvanceTo(100);

        Assert.Throws<ArgumentException>(() => target.Load(state, registry));
        Assert.Equal(0, target.FloraTiles);
        Assert.Equal(0, target.OccupiedTiles);
        Assert.Equal(Hash(empty), Hash(target));

        // The undamaged state loads.
        target.Load(new([], [], [sapling], []), registry);
        Assert.Equal(FloraState.Sapling, target.GetFlora(lx, ly));
        Assert.Equal(50, target.GetFloraTick(lx, ly));
    }

    // A flora chunk holding one tile.
    private static FloraChunkState OneTile(int x, int y, FloraState state, long tick, int stock)
    {
        ulong[] mask = new ulong[TileChanges.MaskWords];
        int local = ((y % 32) * 32) + (x % 32);
        mask[local >> 6] = 1UL << (local & 63);
        return new FloraChunkState(x / 32, y / 32, mask, [state], [tick], [stock]);
    }
}
