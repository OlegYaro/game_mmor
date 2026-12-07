namespace ArtGen;

/// <summary>Composes a sample isometric scene from the atlas, to eyeball the style and the scale.</summary>
public static class Preview
{
    private const int N = 24;
    private const int Scale = 3;
    private static readonly (int X, int Y) CampfireAt = (15, 3);

    // A small village in the open meadow: top-left tile, footprint and frame id (finished frames, some under construction).
    private static readonly (int X, int Y, int W, int H, string Id)[] Village =
    [
        (0, 0, 2, 2, "house_l1_s3"), (3, 0, 2, 2, "house_l2_s3"), (0, 3, 2, 2, "house_l3_s3"), (6, 0, 3, 2, "storage_l2_s3"),
        (0, 6, 3, 2, "sawmill_l1_s3"), (9, 1, 3, 3, "field_l1_s3"), (18, 0, 2, 2, "stonecutter_l1_s3"), (21, 0, 2, 2, "house_l2_s2"),
        (21, 3, 3, 2, "storage_l1_s1"), (13, 0, 3, 3, "field_l1_s2"),
    ];

    private static readonly (int X, int Y, string Id)[] Butterflies = [(7, 4, "decor_butterfly_v0"), (14, 5, "decor_butterfly_v1"), (19, 13, "decor_butterfly_v0")];

    private static bool InVillage(int x, int y) => Village.Any(b => x >= b.X - 1 && x < b.X + b.W + 1 && y >= b.Y - 1 && y < b.Y + b.H + 1);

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

                foreach ((int bx, int by, int bw, int bh, string id) in Village)
                {
                    if (bx + bw - 1 == x && by + bh - 1 == y)
                    {
                        AtlasCell b = byId[id];
                        int bottomY = cy + (th / 2) - 1;
                        BlendRegion(map, art.Buildings, b, cx - b.OriginX, bottomY - b.OriginY);
                        if (b.Anchors is { } anchors)
                        {
                            foreach ((string anchorName, int ax, int ay) in anchors)
                            {
                                AtlasCell smoke = byId[anchorName == "dust" ? (id == "mill_l1_s3" ? "work_flour" : "work_dust") : "chimney_smoke"];
                                Canvas f = new(smoke.W, smoke.H);
                                f.Blit(art.Objects, smoke.X + ((x % 4) * smoke.W), smoke.Y, smoke.W, smoke.H, 0, 0);
                                BlendOnto(map, f, cx + ax - smoke.OriginX, bottomY + ay - smoke.OriginY);
                            }
                        }
                    }
                }

                foreach ((int fx, int fy, string id) in Butterflies)
                {
                    if ((fx, fy) == (x, y))
                    {
                        AtlasCell fly = byId[id];
                        Canvas f = new(fly.W, fly.H);
                        f.Blit(art.Objects, fly.X + ((x % 4) * fly.W), fly.Y, fly.W, fly.H, 0, 0);
                        BlendOnto(map, f, cx - fly.OriginX, cy - fly.OriginY - lift);
                    }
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
                    map.Blit(art.Creatures, hero.X + hero.W, hero.Y, hero.W, hero.H, cx - hero.OriginX, cy - hero.OriginY - lift);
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
        // A prefix "mosaic:<kind>" renders a patch of that ground kind (random variants, a raised step) instead of cells.
        List<Canvas> blocks = [.. prefixes.Where(p => p.StartsWith("mosaic:", StringComparison.Ordinal)).Select(p => Mosaic(art, p["mosaic:".Length..]))];
        AtlasCell[] cells = art.Cells.Where(c => prefixes.Any(p => c.Id.StartsWith(p, StringComparison.Ordinal))).ToArray();
        AtlasCell ground = art.Cells.Single(c => c.Id == groundTile);
        Dictionary<string, Canvas> atlases = new() { ["tiles"] = art.Tiles, ["objects"] = art.Objects, ["buildings"] = art.Buildings, [CreatureArt.AtlasId] = art.Creatures };

        // Flow layout: each cell is a box with all its frames side by side; rows wrap at 640 px.
        const int wrap = 640;
        List<(AtlasCell Cell, int X, int Y)> placed = [];
        int cx = 2;
        int cy = 2;
        int rowH = 0;
        foreach (AtlasCell c in cells)
        {
            int boxW = (c.Frames * (c.W + 4)) + 4;
            if (cx + boxW > wrap && cx > 2)
            {
                cx = 2;
                cy += rowH;
                rowH = 0;
            }

            placed.Add((c, cx, cy));
            cx += boxW;
            rowH = Math.Max(rowH, c.H + 6);
        }

        int cellsH = cy + rowH;
        int width = Math.Max(placed.Count == 0 ? 1 : placed.Max(p => p.X + (p.Cell.Frames * (p.Cell.W + 4)) + 4), blocks.Count == 0 ? 1 : blocks.Max(b => b.Width));
        Canvas sheet = new(width, cellsH + blocks.Sum(b => b.Height) + 2);
        sheet.FillRect(0, 0, sheet.Width, sheet.Height, new Rgba(30, 32, 38));
        foreach ((AtlasCell c, int bx, int by) in placed)
        {
            for (int f = 0; f < c.Frames; f++)
            {
                int x = bx + (f * (c.W + 4));
                if (c.Kind == "object")
                {
                    sheet.Blit(art.Tiles, ground.X, ground.Y, ground.W, ground.H, x + c.OriginX - ground.OriginX, by + c.OriginY - ground.OriginY);
                }

                Canvas frame = new(c.W, c.H);
                frame.Blit(atlases[c.Atlas], c.X + (f * c.W), c.Y, c.W, c.H, 0, 0);
                BlendOnto(sheet, frame, x, by);
            }
        }

        int y0 = cellsH;
        foreach (Canvas b in blocks)
        {
            sheet.Blit(b, 0, 0, b.Width, b.Height, 0, y0);
            y0 += b.Height;
        }

        return sheet;
    }

    // A 10x10 patch of one ground kind with hashed variants (as the renderer picks them) and a raised plateau with steps,
    // so variant features and side faces are judged together.
    private static Canvas Mosaic(ArtOutput art, string kind)
    {
        const int n = 10;
        Dictionary<string, AtlasCell> byId = art.Cells.ToDictionary(c => c.Id, StringComparer.Ordinal);
        int tw = TileArt.TileWidth;
        int th = TileArt.TileHeight;
        Canvas map = new((tw * n) + 8, (th * n) + 40);
        map.FillRect(0, 0, map.Width, map.Height, new Rgba(30, 32, 38));
        int originX = (n * tw / 2) + 4 - (tw / 2);
        int originY = 32;
        for (int sum = 0; sum <= 2 * (n - 1); sum++)
        {
            for (int x = 0; x < n; x++)
            {
                int y = sum - x;
                if (y < 0 || y >= n)
                {
                    continue;
                }

                int height = kind == "water" ? 0 : x is >= 5 and <= 8 && y is >= 1 and <= 4 ? (x is >= 6 and <= 7 && y is >= 2 and <= 3 ? 2 : 1) : 0;
                uint h = TileArt.Hash((uint)x + 3, (uint)y + 5, 7);
                AtlasCell tile = byId[$"{kind}_h{height}_v{h % TileArt.Variants}"];
                int px = originX + (tw * (x - y) / 2) + (tw / 2);
                int py = originY + (th * (x + y) / 2) + (th / 2);
                map.Blit(art.Tiles, tile.X, tile.Y, tile.W, tile.H, px - tile.OriginX, py - tile.OriginY);
            }
        }

        return map;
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

    /// <summary>
    /// A review sheet of the UI sprites (UI v2 wave 2): every icon at ×2 and every portrait at ×2, once over the dark glass of
    /// «Хрусталь» and once over the paper of «Пергамент», so both backgrounds can be judged side by side.
    /// </summary>
    public static Canvas Sprites()
    {
        const int pad = 4;
        int iconStep = (Game.Ui.IconAtlasLayout.Logical * 2) + pad;
        int faceStep = (Game.Ui.PortraitAtlasLayout.Logical * 2) + pad;
        int iconRows = (Game.Ui.IconAtlasLayout.Ids.Count + 15) / 16;
        int faceRows = (Game.Ui.PortraitAtlasLayout.Entries.Count + 11) / 12;
        int panelW = Math.Max(16 * iconStep, 12 * faceStep) + pad;
        int panelH = (iconRows * iconStep) + (faceRows * faceStep) + (2 * pad);
        Canvas sheet = new(panelW * 2, panelH);
        (Rgba Bg, int X)[] panels = [(Rgba.Hex(0x161a21), 0), (Rgba.Hex(0xe9dcc0), panelW)];
        foreach ((Rgba bg, int px) in panels)
        {
            sheet.FillRect(px, 0, panelW, panelH, bg);
            for (int i = 0; i < Game.Ui.IconAtlasLayout.Ids.Count; i++)
            {
                BlendOnto(sheet, Enlarge(IconArt.Draw(Game.Ui.IconAtlasLayout.Ids[i]), 2), px + pad + (i % 16 * iconStep), pad + (i / 16 * iconStep));
            }

            int top = pad + (iconRows * iconStep) + pad;
            for (int i = 0; i < Game.Ui.PortraitAtlasLayout.Entries.Count; i++)
            {
                Canvas face = PortraitArt.Draw(Game.Ui.PortraitAtlasLayout.Entries[i].Id).ToCanvas();
                BlendOnto(sheet, Enlarge(face, 2), px + pad + (i % 12 * faceStep), top + (i / 12 * faceStep));
            }
        }

        return sheet;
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

        if (kind is "water" || IsRiver(x, y) || height >= 3 || (x, y) is (6, 5) or (17, 8) or (12, 12) || InVillage(x, y))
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
        if (kind is "water" || IsRiver(x, y) || height >= 3 || InVillage(x, y) || anchors.Any(a => Math.Abs(a.Item1 - x) <= 1 && Math.Abs(a.Item2 - y) <= 1))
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

    /// <summary>
    /// A contact sheet of building frames: one row per (building, level), the construction stages side by side, each on
    /// its footprint tile in the meadow colour. An entry is <c>id</c> (all four stages) or <c>id:stage</c> (one stage, for a
    /// closer look); no entries means every building. For eyeballing new building art.
    /// </summary>
    public static Canvas Buildings(IReadOnlyList<string> entries)
    {
        Dictionary<string, int?> wanted = entries.Select(e => e.Split(':')).ToDictionary(p => p[0], p => p.Length > 1 ? int.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture) : (int?)null);
        List<(BuildingSpec Spec, int Level)> rows = [];
        foreach (BuildingSpec b in BuildingArt.All.Where(b => wanted.Count == 0 || wanted.ContainsKey(b.Id)))
        {
            for (int level = 1; level <= b.Levels; level++)
            {
                rows.Add((b, level));
            }
        }

        const int gap = 4;
        int cellW = rows.Max(r => BuildingArt.FrameWidth(r.Spec)) + gap;
        int columns = wanted.Values.Any(v => v is not null) ? 1 : BuildingArt.Stages;
        int height = rows.Sum(r => BuildingArt.FrameHeight(r.Spec) + gap);
        Canvas sheet = new((cellW * columns) + gap, height + gap);
        sheet.FillRect(0, 0, sheet.Width, sheet.Height, new Rgba(76, 122, 66));
        int y = gap;
        foreach ((BuildingSpec spec, int level) in rows)
        {
            int[] stages = wanted.TryGetValue(spec.Id, out int? only) && only is int one ? [one] : Enumerable.Range(0, BuildingArt.Stages).ToArray();
            for (int i = 0; i < stages.Length; i++)
            {
                Canvas frame = BuildingArt.Draw(spec, level, stages[i]);
                sheet.Blit(frame, 0, 0, frame.Width, frame.Height, gap + (i * cellW), y);
            }

            y += BuildingArt.FrameHeight(spec) + gap;
        }

        return sheet;
    }

    /// <summary>
    /// A contact sheet of the house in its three eras (VIS-11): one row per level, the village, town and fortress look side by side
    /// on meadow. For eyeballing the era frames.
    /// </summary>
    public static Canvas HouseEras()
    {
        BuildingSpec house = BuildingArt.All.First(b => b.Id == "house");
        const int gap = 4;
        int cellW = BuildingArt.FrameWidth(house) + gap;
        int cellH = BuildingArt.FrameHeight(house) + gap;
        int columns = BuildingArt.HouseEras.Count + 1;
        Canvas sheet = new((cellW * columns) + gap, (cellH * house.Levels) + gap);
        sheet.FillRect(0, 0, sheet.Width, sheet.Height, new Rgba(76, 122, 66));
        for (int level = 1; level <= house.Levels; level++)
        {
            Canvas[] frames = [BuildingArt.Draw(house, level, BuildingArt.Stages - 1), .. BuildingArt.HouseEras.Select(era => BuildingArt.DrawEra(house, level, era))];
            for (int i = 0; i < frames.Length; i++)
            {
                sheet.Blit(frames[i], 0, 0, frames[i].Width, frames[i].Height, gap + (i * cellW), gap + ((level - 1) * cellH));
            }
        }

        return sheet;
    }

    /// <summary>
    /// A small scene of fortifications on meadow tiles, for eyeballing how the pieces join. Each row is a string over the
    /// tiles: <c>.</c> empty, <c>w</c>/<c>W</c> wood/stone wall, <c>g</c>/<c>G</c> a gate (two equal letters in a row, along x),
    /// <c>h</c>/<c>H</c> a gate along y (equal letters in two rows), <c>t</c>/<c>T</c> a 2x2 tower (the top-left tile is its
    /// letter, the other three equal letters), <c>s</c> wall stairs. Walls join walls, towers and the ends of gates; stairs
    /// lean on a wall or tower.
    /// </summary>
    public static Canvas Walls(IReadOnlyList<string> rows)
    {
        int h = rows.Count;
        int w = rows.Max(r => r.Length);
        char At(int x, int y) => y >= 0 && y < h && x >= 0 && x < rows[y].Length ? rows[y][x] : '.';
        bool IsTower(char c) => c is 't' or 'T';
        bool IsGateX(char c) => c is 'g' or 'G';
        bool IsGateY(char c) => c is 'h' or 'H';
        bool Connects(int x, int y, int dx, int dy)
        {
            char c = At(x + dx, y + dy);
            return c is 'w' or 'W' || IsTower(c) || (IsGateX(c) && dx != 0) || (IsGateY(c) && dy != 0);
        }

        int[] sdx = [1, 0, -1, 0];
        int[] sdy = [0, 1, 0, -1];
        int Mask(int x, int y) => Enumerable.Range(0, 4).Where(d => Connects(x, y, sdx[d], sdy[d])).Sum(d => 1 << d);

        BuildingSpec Spec(string id) => BuildingArt.All.Single(b => b.Id == id);
        List<(int X, int Y, int W, int H, Canvas Frame)> pieces = [];
        bool[,] used = new bool[w, h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                char c = At(x, y);
                if (c == '.' || used[x, y])
                {
                    continue;
                }

                int level = char.IsUpper(c) ? 2 : 1;
                switch (char.ToLowerInvariant(c))
                {
                    case 'w':
                        int mask = Mask(x, y);
                        pieces.Add((x, y, 1, 1, mask == 0 ? BuildingArt.Draw(Spec("wall"), level, 3) : BuildingArt.DrawWall(Spec("wall"), level, 3, mask)));
                        break;
                    case 'g':
                        pieces.Add((x, y, 2, 1, BuildingArt.Draw(Spec("gate"), level, 3)));
                        used[x + 1, y] = true;
                        break;
                    case 'h':
                        pieces.Add((x, y, 1, 2, BuildingArt.Draw(Spec("gate"), level, 3).FlippedX()));
                        used[x, y + 1] = true;
                        break;
                    case 't':
                        pieces.Add((x, y, 2, 2, BuildingArt.Draw(Spec("tower"), level, 3)));
                        used[x + 1, y] = used[x, y + 1] = used[x + 1, y + 1] = true;
                        break;
                    case 's':
                        int side = new[] { 2, 3, 0, 1 }.FirstOrDefault(d => Connects(x, y, sdx[d], sdy[d]), 2);
                        pieces.Add((x, y, 1, 1, BuildingArt.DrawStairs(Spec("wall_stairs"), 1, 3, side)));
                        break;
                }
            }
        }

        // Screen position of tile corner (cx, cy) in tile units, with room above for tall frames.
        const int margin = 70;
        int width = (w + h) * 16;
        Canvas sheet = new(width + 16, ((w + h) * 8) + margin + 24);
        sheet.FillRect(0, 0, sheet.Width, sheet.Height, new Rgba(76, 122, 66));
        int ox = (h * 16) + 8;
        int oy = margin;
        Pt Corner(int cx, int cy) => new(ox + ((cx - cy) * 16), oy + ((cx + cy) * 8));
        Rgba grass = new(88, 136, 74);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                Pt top = Corner(x, y);
                sheet.FillAndOutline([top, new Pt(top.X + 16, top.Y + 8), new Pt(top.X, top.Y + 16), new Pt(top.X - 16, top.Y + 8)], (x + y) % 2 == 0 ? grass : grass.Shift(-6), grass.Shift(-14));
            }
        }

        foreach ((int x, int y, int fw, int fh, Canvas frame) in pieces.OrderBy(p => p.X + p.W + p.Y + p.H).ThenBy(p => p.X))
        {
            Pt bottom = Corner(x + fw, y + fh);
            sheet.Blit(frame, 0, 0, frame.Width, frame.Height, bottom.X - (frame.Width / 2), bottom.Y - frame.Height);
        }

        return sheet;
    }
}
