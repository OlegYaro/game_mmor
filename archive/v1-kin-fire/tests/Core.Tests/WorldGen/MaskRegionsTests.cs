using Core.WorldGen.Placement;

namespace Core.Tests.WorldGen;

/// <summary>The 4-connected regions behind the vein guarantee (P-93).</summary>
public sealed class MaskRegionsTests
{
    [Fact]
    [Trait("Req", "FR-WORLD-14")]
    public void RegionsAreFourConnectedAndNumberedByTheirFirstTile()
    {
        // Row-major 5×5: tile 9 (last column of row 1) must not join tile 10 (first column of row 2), the next index;
        // tile 16 touches tiles 10 and 12 only diagonally.
        bool[] mask = Parse(
            "#...#",
            "....#",
            "#.#..",
            ".#...",
            "...##");
        var regions = new MaskRegions(mask, 5);

        Assert.Equal(6, regions.Count);
        Assert.Equal([1, 2, 1, 1, 1, 2], Enumerable.Range(0, regions.Count).Select(regions.Size));
        Assert.Equal([0, 4, 10, 12, 16, 23], Enumerable.Range(0, regions.Count).Select(r => regions.Tiles[regions.Start(r)]));
        Assert.Equal(1, regions.Labels[9]);
        Assert.Equal(2, regions.Labels[10]);
        Assert.Equal(-1, regions.Labels[11]);
        Assert.Equal(4, regions.Labels[16]);
        Assert.Equal(5, regions.Labels[24]);
        Assert.Equal(mask.Count(m => m), regions.Tiles.Length);
        for (int r = 0; r < regions.Count; r++)
        {
            for (int k = regions.Start(r); k < regions.Start(r) + regions.Size(r); k++)
            {
                Assert.Equal(r, regions.Labels[regions.Tiles[k]]);
            }
        }
    }

    [Fact]
    [Trait("Req", "FR-WORLD-14")]
    public void ARingIsOneRegionAndItsHoleStaysOutside()
    {
        bool[] mask = Parse(
            "#####",
            "#...#",
            "#.#.#",
            "#...#",
            "#####");
        var regions = new MaskRegions(mask, 5);

        Assert.Equal(2, regions.Count);
        Assert.Equal(16, regions.Size(0));
        Assert.Equal(1, regions.Size(1));
        Assert.Equal(1, regions.Labels[12]);
        Assert.Equal(-1, regions.Labels[6]);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-14")]
    public void AWholeMapIsOneRegionWithoutRecursion()
    {
        // 2048² in one region: an iterative fill, so no stack overflow on the largest map.
        const int Size = 2048;
        bool[] mask = new bool[Size * Size];
        Array.Fill(mask, true);
        var regions = new MaskRegions(mask, Size);

        Assert.Equal(1, regions.Count);
        Assert.Equal(Size * Size, regions.Size(0));
        Assert.Empty(new MaskRegions(new bool[16], 4).Tiles);
        Assert.Throws<ArgumentException>(() => new MaskRegions(new bool[15], 4));
    }

    private static bool[] Parse(params string[] rows) => [.. rows.SelectMany(r => r.Select(c => c == '#'))];
}
