namespace ArtGen;

/// <summary>Composes a sample isometric scene from the atlas, to eyeball the style and the scale.</summary>
public static class Preview
{
    private const int N = 24;
    private const int Scale = 3;
    private static readonly (int X, int Y) CampfireAt = (15, 3);

    /// <summary>Renders the sample scene at 1:1 pixel scale.</summary>
    public static Canvas Render(ArtOutput art)
    {
        Dictionary<string, AtlasCell> byId = art.Cells.ToDictionary(c => c.Id, StringComparer.Ordinal);
        int[,] heights = new int[N, N];
        const int hillX = 12;
        const int hillY = 12;
        for (int x = 0; x < N; x++)
        {
            for (int y = 0; y < N; y++)
            {
                int d = Math.Max(Math.Abs(x - hillX), Math.Abs(y - hillY));
                heights[x, y] = d <= 1 ? 3 : d <= 3 ? 2 : d <= 5 ? 1 : 0;
            }
        }

        int tw = TileArt.TileWidth;
        int th = TileArt.TileHeight;
        int margin = 4 * tw;
        Canvas map = new((tw * N) + margin, (th * N / 2 * 2) + 140);
        map.FillRect(0, 0, map.Width, map.Height, new Rgba(30, 32, 38));
        int originX = (N * tw / 2) + (margin / 2) - (tw / 2);
        int originY = 40;

        List<string> log = [];
        string[,] kinds = new string[N, N];
        for (int x = 0; x < N; x++)
        {
            for (int y = 0; y < N; y++)
            {
                (kinds[x, y], heights[x, y]) = KindOf(x, y, heights[x, y]);
            }
        }

        for (int sum = 0; sum <= 2 * (N - 1); sum++)
        {
            for (int x = 0; x < N; x++)
            {
                int y = sum - x;
                if (y < 0 || y >= N)
                {
                    continue;
                }

                uint h = TileArt.Hash((uint)x, (uint)y, 7);
                int height = heights[x, y];
                string kind = kinds[x, y];
                AtlasCell tile = byId[$"{kind}_h{height}_v{h % TileArt.Variants}"];
                int cx = originX + (tw * (x - y) / 2) + (tw / 2);
                int cy = originY + (th * (x + y) / 2) + (th / 2);
                map.Blit(art.Tiles, tile.X, tile.Y, tile.W, tile.H, cx - tile.OriginX, cy - tile.OriginY);
                int mask = EdgeMask(kinds, heights, x, y);
                if (mask != 0)
                {
                    AtlasCell edge = byId[EdgeArt.CellId(StrongestNeighbour(kinds, heights, x, y), mask, (int)(h % EdgeArt.Variants))];
                    map.Blit(art.Tiles, edge.X, edge.Y, edge.W, edge.H, cx - edge.OriginX, cy - edge.OriginY - (TileArt.HeightStep * height));
                }

                string? obj = Pick(x, y, kind, height, h);
                int lift = TileArt.HeightStep * height;
                string? decor = obj is null ? Decor(x, y, kind, height, h) : null;
                if (decor is not null)
                {
                    AtlasCell d = byId[decor];
                    map.Blit(art.Objects, d.X, d.Y, d.W, d.H, cx - d.OriginX, cy - d.OriginY - lift);
                }

                if ((x, y) == CampfireAt)
                {
                    AtlasCell fire = byId["campfire_l1_s3"];
                    map.Blit(art.Buildings, fire.X, fire.Y, fire.W, fire.H, cx - fire.OriginX, cy + (th / 2) - fire.OriginY);
                    AtlasCell flame = byId["campfire_fire"];
                    map.Blit(art.Objects, flame.X + flame.W, flame.Y, flame.W, flame.H, cx - flame.OriginX, cy - flame.OriginY);
                }

                if (obj is not null)
                {
                    AtlasCell o = byId[obj];
                    map.Blit(art.Objects, o.X, o.Y, o.W, o.H, cx - o.OriginX, cy - o.OriginY - lift);
                }

                if ((x, y) is (6, 5) or (17, 8) or (12, 12))
                {
                    AtlasCell hero = byId["hero_walk_se"];
                    map.Blit(art.Objects, hero.X + hero.W, hero.Y, hero.W, hero.H, cx - hero.OriginX, cy - hero.OriginY - lift);
                }
            }
        }

        _ = log;
        return map;
    }

    /// <summary>Nearest-neighbour enlargement, used for the human-readable preview.</summary>
    public static Canvas Enlarge(Canvas src, int factor = Scale)
    {
        Canvas dst = new(src.Width * factor, src.Height * factor);
        for (int y = 0; y < dst.Height; y++)
        {
            for (int x = 0; x < dst.Width; x++)
            {
                dst.Set(x, y, src.Get(x / factor, y / factor));
            }
        }

        return dst;
    }

    private static (string Kind, int Height) KindOf(int x, int y, int height)
    {
        bool lake = x is >= 3 and <= 6 && y is >= 17 and <= 20;
        bool river = !lake && (y == 9 || (y == 10 && x >= 16));
        if (lake)
        {
            return ("water", 0);
        }

        if (river)
        {
            return ("river", height);
        }

        if (height >= 2)
        {
            return ("mountain", height);
        }

        if (x < 8 && y > 11)
        {
            return ("forest", height);
        }

        if (x > 17 && y > 17)
        {
            return ("wasteland", height);
        }

        return ("meadow", height);
    }

    // The same rule the renderer uses: edge neighbours of the same height whose kind is stronger spill over this tile.
    private static int Rank(string kind) => kind switch { "water" or "river" => 5, "mountain" => 4, "forest" => 3, "wasteland" => 2, _ => 1 };

    private static string EdgeKind(string kind) => kind == "river" ? "water" : kind;

    private static int EdgeMask(string[,] kinds, int[,] heights, int x, int y)
    {
        string strongest = StrongestNeighbour(kinds, heights, x, y);
        if (strongest.Length == 0)
        {
            return 0;
        }

        int mask = 0;
        (int Dx, int Dy, int Bit)[] edges = [(-1, 0, 1), (0, -1, 2), (1, 0, 4), (0, 1, 8)];
        foreach ((int dx, int dy, int bit) in edges)
        {
            int nx = x + dx;
            int ny = y + dy;
            if (nx < 0 || ny < 0 || nx >= N || ny >= N || heights[nx, ny] != heights[x, y])
            {
                continue;
            }

            if (EdgeKind(kinds[nx, ny]) == strongest)
            {
                mask |= bit;
            }
        }

        return mask;
    }

    private static string StrongestNeighbour(string[,] kinds, int[,] heights, int x, int y)
    {
        string best = string.Empty;
        int bestRank = Rank(kinds[x, y]);
        (int Dx, int Dy)[] edges = [(-1, 0), (0, -1), (1, 0), (0, 1)];
        foreach ((int dx, int dy) in edges)
        {
            int nx = x + dx;
            int ny = y + dy;
            if (nx < 0 || ny < 0 || nx >= N || ny >= N || heights[nx, ny] != heights[x, y])
            {
                continue;
            }

            int rank = Rank(kinds[nx, ny]);
            if (rank > bestRank)
            {
                bestRank = rank;
                best = EdgeKind(kinds[nx, ny]);
            }
        }

        return best;
    }

    private static string? Pick(int x, int y, string kind, int height, uint h)
    {
        string? fixedObj = (x, y) switch
        {
            (5, 5) => "start_marker",
            (16, 16) => "poi_chest",
            (20, 6) => "poi_ruins",
            (2, 14) => "poi_lair",
            (9, 20) => "settlement_site",
            (8, 5) => "rock",
            (13, 11) => "ore",
            (14, 7) => "berry_bush",
            (18, 8) => "tree",
            _ => null,
        };
        if (fixedObj is not null)
        {
            return fixedObj;
        }

        // Keep the surroundings of the fixed objects free so their icons and labels can be judged.
        (int, int)[] anchors = [(5, 5), (16, 16), (20, 6), (2, 14), (9, 20), (15, 3)];
        if (anchors.Any(a => Math.Abs(a.Item1 - x) <= 2 && Math.Abs(a.Item2 - y) <= 2))
        {
            return null;
        }

        if (kind is "water" or "river" || height >= 3 || (x, y) is (6, 5) or (17, 8) or (12, 12))
        {
            return null;
        }

        return kind switch
        {
            "forest" => h % 3 != 0 ? "tree" : null,
            "meadow" => h % 11 == 0 ? "tree" : h % 17 == 1 ? "rock" : null,
            "mountain" => h % 5 == 0 ? "rock" : null,
            _ => null,
        };
    }

    // Scattered decor on open ground, chosen by the tile hash; never next to the fixed objects or the campfire.
    private static string? Decor(int x, int y, string kind, int height, uint h)
    {
        (int, int)[] anchors = [(5, 5), (16, 16), (20, 6), (2, 14), (9, 20), (15, 3)];
        if (kind is "water" or "river" || height >= 3 || anchors.Any(a => Math.Abs(a.Item1 - x) <= 1 && Math.Abs(a.Item2 - y) <= 1))
        {
            return null;
        }

        uint r = TileArt.Hash(h, (uint)x, 911) % 40;
        return kind switch
        {
            "meadow" => r switch
            {
                < 6 => $"decor_tuft_v{r % 3}",
                < 10 => $"decor_flower_v{r % 3}",
                11 => "decor_mushroom",
                12 => "decor_log",
                13 => "decor_bush",
                14 or 15 => $"decor_pebbles_v{r % 2}",
                16 => $"decor_dirt_v{r % 2}",
                _ => null,
            },
            "forest" => r switch { < 4 => $"decor_tuft_v{r % 3}", 4 or 5 => "decor_mushroom", 6 => "decor_log", 7 => "decor_bush", _ => null },
            "wasteland" => r switch { < 5 => $"decor_pebbles_v{r % 2}", 5 or 6 => $"decor_dirt_v{r % 2}", _ => null },
            "mountain" => r < 4 ? $"decor_pebbles_v{r % 2}" : null,
            _ => null,
        };
    }
}
