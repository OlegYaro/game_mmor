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

            }
        }

        // River ribbons over the finished ground, one stroke kind at a time (banks, water, glints), as the game's RiverLayer.
        foreach ((int width, Rgba colour) in new[] { (14, Rgba.Hex(0x6B5A3A)), (10, Rgba.Hex(0x4A88CC)), (2, Rgba.Hex(0x8FC3EC)) })
        {
            for (int x = 0; x < N; x++)
            {
                for (int y = 0; y < N; y++)
                {
                    if (IsRiver(x, y))
                    {
                        int cx = originX + (tw * (x - y) / 2) + (tw / 2);
                        int cy = originY + (th * (x + y) / 2) + (th / 2) - (TileArt.HeightStep * heights[x, y]);
                        DrawRiver(map, x, y, cx, cy, width, colour);
                    }
                }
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
                int cx = originX + (tw * (x - y) / 2) + (tw / 2);
                int cy = originY + (th * (x + y) / 2) + (th / 2);
                string? obj = Pick(x, y, kind, height, h);
                int lift = TileArt.HeightStep * height;
                string? decor = obj is null ? Decor(x, y, kind, height, h) : null;
                if (decor is not null)
                {
                    AtlasCell d = byId[decor];
                    BlendRegion(map, art.Objects, d, cx - d.OriginX, cy - d.OriginY - lift);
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
                    BlendRegion(map, art.Objects, o, cx - o.OriginX, cy - o.OriginY - lift);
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

    /// <summary>
    /// A contact sheet of object cells whose id starts with one of <paramref name="prefixes"/>: one row per cell with all its
    /// frames, each on a ground diamond of <paramref name="groundTile"/> so the colours are judged against the terrain.
    /// </summary>
    public static Canvas Sheet(ArtOutput art, IReadOnlyList<string> prefixes, string groundTile = "meadow_h0_v0")
    {
        AtlasCell[] cells = art.Cells.Where(c => c.Kind == "object" && prefixes.Any(p => c.Id.StartsWith(p, StringComparison.Ordinal))).ToArray();
        AtlasCell ground = art.Cells.Single(c => c.Id == groundTile);
        int cols = cells.Length == 0 ? 1 : cells.Max(c => c.Frames * c.W / 32);
        Canvas sheet = new(Math.Max(1, cols) * 36, Math.Max(1, cells.Length) * 36);
        sheet.FillRect(0, 0, sheet.Width, sheet.Height, new Rgba(30, 32, 38));
        for (int i = 0; i < cells.Length; i++)
        {
            AtlasCell c = cells[i];
            for (int f = 0; f < c.Frames; f++)
            {
                int x = 2 + (f * (c.W + 4));
                int y = 2 + (i * 36);
                sheet.Blit(art.Tiles, ground.X, ground.Y, ground.W, ground.H, x + c.OriginX - ground.OriginX, y + c.OriginY - ground.OriginY);
                Canvas frame = new(c.W, c.H);
                frame.Blit(art.Objects, c.X + (f * c.W), c.Y, c.W, c.H, 0, 0);
                BlendOnto(sheet, frame, x, y);
            }
        }

        return sheet;
    }

    // Alpha-blends src onto dst at (dx, dy), so semi-transparent shadows and sand show as they would in the game.
    private static void BlendOnto(Canvas dst, Canvas src, int dx, int dy)
    {
        for (int y = 0; y < src.Height; y++)
        {
            for (int x = 0; x < src.Width; x++)
            {
                Rgba s = src.Get(x, y);
                if (s.A == 0)
                {
                    continue;
                }

                Rgba d = dst.Get(dx + x, dy + y);
                int a = s.A;
                dst.Set(dx + x, dy + y, new Rgba((byte)(((s.R * a) + (d.R * (255 - a))) / 255), (byte)(((s.G * a) + (d.G * (255 - a))) / 255), (byte)(((s.B * a) + (d.B * (255 - a))) / 255)));
            }
        }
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
        if (lake)
        {
            return ("water", 0);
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
    private static int Rank(string kind) => kind switch { "water" => 5, "mountain" => 4, "forest" => 3, "wasteland" => 2, _ => 1 };

    // The sample river: a band along y = 9 that widens at x >= 16; its tiles keep their land kind and get a ribbon on top.
    private static bool IsRiver(int x, int y) => !(x is >= 3 and <= 6 && y is >= 17 and <= 20) && (y == 9 || (y == 10 && x >= 16));

    // One stroke of the half-ribbons from the tile centre towards each orthogonal river neighbour (like the game's RiverLayer).
    private static void DrawRiver(Canvas map, int x, int y, int cx, int cy, int width, Rgba colour)
    {
        (int Dx, int Dy)[] links = [(1, 0), (-1, 0), (0, 1), (0, -1)];
        int tall = Math.Max(1, width / 2);
        map.FillEllipse(cx - (width / 2), cy - (tall / 2), width, tall, colour);
        foreach ((int dx, int dy) in links)
        {
            if (x + dx < 0 || y + dy < 0 || x + dx >= N || y + dy >= N || !IsRiver(x + dx, y + dy))
            {
                continue;
            }

            int ex = cx + (TileArt.TileWidth * (dx - dy) / 4);
            int ey = cy + (TileArt.TileHeight * (dx + dy) / 4);
            for (int t = 0; t <= 8; t++)
            {
                int px = cx + ((ex - cx) * t / 8);
                int py = cy + ((ey - cy) * t / 8);
                map.FillEllipse(px - (width / 2), py - (tall / 2), width, tall, colour);
            }
        }
    }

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

            if (kinds[nx, ny] == strongest)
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
                best = kinds[nx, ny];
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

        if (kind is "water" || IsRiver(x, y) || height >= 3 || (x, y) is (6, 5) or (17, 8) or (12, 12))
        {
            return null;
        }

        return kind switch
        {
            "forest" => h % 3 != 0 ? Tree(h, (h >> 8) % 3 == 0 ? 2 : (int)((h >> 10) % 2)) : null,
            "meadow" => h % 11 == 0 ? Tree(h, (int)((h >> 8) % 2)) : h % 17 == 1 ? Rock(h) : null,
            "mountain" => h % 5 == 0 ? Rock(h) : null,
            _ => null,
        };
    }

    // Tree species 0 green, 1 light, 2 fir; odd hashes take the out-of-phase copy (frame 0 of it shows another pose).
    private static string Tree(uint h, int species) => (species switch { 1 => "tree_sway_b", 2 => "tree_fir_sway", _ => "tree_sway" }) + ((h >> 4) % 2 == 0 ? string.Empty : "_p1");

    private static string Rock(uint h) => ((h >> 6) % 3) switch { 1 => "rock_v1", 2 => "rock_v2", _ => "rock" };

    private static void BlendRegion(Canvas dst, Canvas atlas, AtlasCell cell, int dx, int dy)
    {
        Canvas frame = new(cell.W, cell.H);
        frame.Blit(atlas, cell.X, cell.Y, cell.W, cell.H, 0, 0);
        BlendOnto(dst, frame, dx, dy);
    }

    // Scattered decor on open ground, chosen by the tile hash; never next to the fixed objects or the campfire.
    private static string? Decor(int x, int y, string kind, int height, uint h)
    {
        (int, int)[] anchors = [(5, 5), (16, 16), (20, 6), (2, 14), (9, 20), (15, 3)];
        if (kind is "water" || IsRiver(x, y) || height >= 3 || anchors.Any(a => Math.Abs(a.Item1 - x) <= 1 && Math.Abs(a.Item2 - y) <= 1))
        {
            return null;
        }

        uint r = TileArt.Hash(h, (uint)x, 911) % 40;
        return kind switch
        {
            "meadow" => r switch
            {
                < 6 => $"decor_tuft_v{r % 3}",
                < 10 => $"decor_flower_v{r % 5}",
                11 => "decor_mushroom",
                12 => "decor_log",
                13 => "decor_bush",
                14 or 15 => $"decor_pebbles_v{r % 2}",
                16 => $"decor_dirt_v{r % 2}",
                _ => null,
            },
            "forest" => r switch { < 4 => $"decor_tuft_v{r % 3}", 4 or 5 => "decor_mushroom", 6 => "decor_log", 7 => "decor_bush", 8 or 9 or 10 => "decor_fern", _ => null },
            "wasteland" => r switch { < 3 => $"decor_pebbles_v{r % 2}", 5 or 6 => $"decor_dirt_v{r % 2}", 7 or 8 or 9 => $"decor_drygrass_v{r % 2}", _ => null },
            "mountain" => r < 4 ? $"decor_pebbles_v{r % 2}" : null,
            _ => null,
        };
    }
}
