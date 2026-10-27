namespace Core.WorldGen.Placement;

/// <summary>
/// The 4-connected regions of a tile mask, found with an iterative flood fill (a breadth-first queue, no recursion) in
/// O(tiles). Regions are numbered in row-major order of their first tile, so the numbering depends on the mask only.
/// </summary>
/// <remarks>
/// Diagonal neighbours do not join regions: a river or a water tile cuts a mountain range even where it runs
/// diagonally. The queue array doubles as the result: region <c>r</c> holds the tiles
/// <c>Tiles[Start(r) .. Start(r) + Count(r))</c> in the order the fill reached them, its first tile first.
/// </remarks>
internal sealed class MaskRegions
{
    private readonly List<int> _starts = [];

    public MaskRegions(bool[] mask, int size)
    {
        ArgumentNullException.ThrowIfNull(mask);
        if ((long)size * size != mask.Length)
        {
            throw new ArgumentException($"A mask of {mask.Length} tiles is not {size}×{size}.", nameof(mask));
        }

        Labels = new int[mask.Length];
        Array.Fill(Labels, -1);
        int set = 0;
        foreach (bool m in mask)
        {
            set += m ? 1 : 0;
        }

        Tiles = new int[set];
        int tail = 0;
        for (int first = 0; first < mask.Length; first++)
        {
            if (!mask[first] || Labels[first] >= 0)
            {
                continue;
            }

            int region = _starts.Count;
            _starts.Add(tail);
            Labels[first] = region;
            Tiles[tail++] = first;
            for (int head = _starts[region]; head < tail; head++)
            {
                int t = Tiles[head];
                int x = t % size;
                if (x > 0)
                {
                    Visit(t - 1);
                }

                if (x < size - 1)
                {
                    Visit(t + 1);
                }

                if (t >= size)
                {
                    Visit(t - size);
                }

                if (t < mask.Length - size)
                {
                    Visit(t + size);
                }

                void Visit(int n)
                {
                    if (mask[n] && Labels[n] < 0)
                    {
                        Labels[n] = region;
                        Tiles[tail++] = n;
                    }
                }
            }
        }

        _starts.Add(tail);
    }

    /// <summary>Region of every tile, -1 outside the mask.</summary>
    public int[] Labels { get; }

    /// <summary>The mask tiles grouped by region (see the remarks).</summary>
    public int[] Tiles { get; }

    /// <summary>Number of regions.</summary>
    public int Count => _starts.Count - 1;

    /// <summary>Index in <see cref="Tiles"/> of the first tile of region <paramref name="region"/>.</summary>
    public int Start(int region) => _starts[region];

    /// <summary>Tiles in region <paramref name="region"/>.</summary>
    public int Size(int region) => _starts[region + 1] - _starts[region];
}
