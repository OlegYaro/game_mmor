namespace ArtGen;

/// <summary>Animated tree and campfire flame frames and the static ground decor, all on the 32x32 object grid (origin (16, 24)).</summary>
public static class DecorArt
{
    /// <summary>Frames of the slow crown sway.</summary>
    public const int SwayFrames = 4;

    /// <summary>Frames of the shake when the tree is hit.</summary>
    public const int ShakeFrames = 2;

    /// <summary>Frames of the fall to the right.</summary>
    public const int FallFrames = 4;

    /// <summary>Width of a falling-tree frame: the lying crown reaches far to the right of the 32 px cell.</summary>
    public const int FallWidth = 64;

    /// <summary>Frames of the campfire flame.</summary>
    public const int FireFrames = 4;

    /// <summary>Tuft, flower and dirt variant counts.</summary>
    public const int TuftVariants = 3;

    /// <summary>Flower variants.</summary>
    public const int FlowerVariants = 3;

    /// <summary>Pebble variants.</summary>
    public const int PebbleVariants = 2;

    /// <summary>Dirt patch variants.</summary>
    public const int DirtVariants = 2;

    // Rotation of the falling tree about its foot, in 1/256 units: sin and cos of 0, 20, 50 and 90 degrees.
    private static readonly (int Sin, int Cos)[] FallAngles = [(0, 256), (88, 240), (196, 165), (256, 0)];

    /// <summary>Crown shifted in x: lower and upper parts move by different amounts so the crown bends.</summary>
    public static Canvas TreeFrame(int lowerDx, int upperDx)
    {
        Canvas c = new(32, 32);
        Rgba trunk = Rgba.Hex(0x6B4A2B);
        c.FillRect(14, 19, 4, 7, trunk);
        c.Outline([new Pt(14, 19), new Pt(17, 19), new Pt(17, 25), new Pt(14, 25)], trunk.Scale(55));
        Rgba g1 = Rgba.Hex(0x2F6B3F);
        Rgba g2 = Rgba.Hex(0x3F8A50);
        c.FillAndOutline([new Pt(16 + lowerDx, 8), new Pt(27 + lowerDx, 22), new Pt(5 + lowerDx, 22)], g1, g1.Scale(55));
        c.FillAndOutline([new Pt(16 + upperDx, 0), new Pt(25 + upperDx, 14), new Pt(7 + upperDx, 14)], g2, g2.Scale(55));
        return c;
    }

    /// <summary>Slow sway frame.</summary>
    public static Canvas Sway(int frame)
    {
        int[] lower = [0, 0, 1, 1];
        int[] upper = [-1, 1, 2, 0];
        return TreeFrame(lower[frame], upper[frame]);
    }

    /// <summary>Quick shake frame with a few leaves flying off.</summary>
    public static Canvas Shake(int frame)
    {
        Canvas c = frame == 0 ? TreeFrame(-1, -2) : TreeFrame(1, 2);
        Rgba leaf = Rgba.Hex(0x6BBF6A);
        int[,] leaves = frame == 0 ? new[,] { { 3, 14 }, { 29, 18 }, { 6, 24 } } : new[,] { { 4, 18 }, { 28, 12 }, { 26, 25 } };
        for (int i = 0; i < leaves.GetLength(0); i++)
        {
            c.FillRect(leaves[i, 0], leaves[i, 1], 2, 1, leaf);
            c.Set(leaves[i, 0] + 1, leaves[i, 1] + 1, leaf.Scale(70));
        }

        return c;
    }

    /// <summary>
    /// Fall frame on a 64x32 cell: the standing tree rotated clockwise about its foot (16, 24) by 0, 20, 50 and 90 degrees,
    /// sampled backwards in fixed point so the result has no holes. Frame 3 lies on the ground with the crown to the right.
    /// </summary>
    public static Canvas Fall(int frame)
    {
        Canvas tree = TreeFrame(0, 0);
        Canvas c = new(FallWidth, 32);
        (int sin, int cos) = FallAngles[frame];
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < FallWidth; x++)
            {
                int dx = x - 16;
                int dy = y - 24;
                int sx = FloorDiv((dx * cos) + (dy * sin) + 128, 256) + 16;
                int sy = FloorDiv((-dx * sin) + (dy * cos) + 128, 256) + 24;
                Rgba p = tree.Get(sx, sy);
                if (p.A != 0)
                {
                    c.Set(x, y, p);
                }
            }
        }

        if (frame == 3)
        {
            // Dust at the stump foot and a few leaves scattered next to the lying crown.
            Rgba dust = new(196, 170, 120, 255);
            c.Set(12, 26, dust);
            c.Set(13, 27, dust);
            c.Set(10, 25, dust);
            Rgba leaf = Rgba.Hex(0x6BBF6A);
            c.FillRect(44, 20, 2, 1, leaf);
            c.FillRect(41, 30, 2, 1, leaf);
        }

        return c;
    }

    /// <summary>Campfire flame with smoke; drawn over a building and anchored on the ground centre.</summary>
    public static Canvas Fire(int frame)
    {
        Canvas c = new(32, 32);
        int[] tipDx = [0, 1, 0, -1];
        int[] height = [11, 13, 10, 12];
        int[] sideHeight = [6, 4, 7, 5];
        int o = tipDx[frame];
        int h = height[frame];
        Rgba red = Rgba.Hex(0xD9381E);
        Rgba orange = Rgba.Hex(0xF08A24);
        Rgba yellow = Rgba.Hex(0xFFD84A);
        c.FillAndOutline([new Pt(11, 24), new Pt(11, 24 - sideHeight[frame]), new Pt(13, 24 - (sideHeight[frame] / 2) - 3), new Pt(15 + o, 24 - h), new Pt(18, 24 - 8), new Pt(21, 24 - sideHeight[(frame + 2) % 4]), new Pt(21, 24)], red, red.Scale(60));
        c.FillPolygon([new Pt(13, 23), new Pt(13, 22 - (sideHeight[frame] / 2)), new Pt(16 + o, 24 - h + 3), new Pt(19, 22 - (sideHeight[(frame + 2) % 4] / 2)), new Pt(19, 23)], orange);
        c.FillPolygon([new Pt(14, 23), new Pt(16 + (o / 2), 24 - (h / 2) - 1), new Pt(18, 23)], yellow);

        // Smoke: three puffs rising and fading; the phase of each puff is shifted by the frame.
        for (int i = 0; i < 3; i++)
        {
            int step = (frame + (i * 4 / 3)) % 4;
            int y = 8 - (step * 2) + (i % 2);
            int x = 15 + (i * 2) - 2 + (((frame + i) % 2) * 1);
            byte alpha = (byte)(190 - (step * 40));
            Rgba smoke = new(190, 190, 196, alpha);
            c.FillRect(x, y, 2, 2, smoke);
            c.Set(x + 2, y + 1, new Rgba(190, 190, 196, (byte)(alpha / 2)));
        }

        return c;
    }

    /// <summary>Grass tuft (3 variants): blades of three greens leaning in hashed directions.</summary>
    public static Canvas Tuft(int variant)
    {
        Canvas c = new(32, 32);
        int blades = 5 + variant;
        for (int i = 0; i < blades; i++)
        {
            uint h = TileArt.Hash(100 + (uint)variant, (uint)i, 1);
            int bx = 16 + (int)(h % 9) - 4;
            int by = 24 + (int)((h >> 4) % 3) - 1;
            int len = 3 + (int)((h >> 8) % 4);
            int lean = (int)((h >> 12) % 3) - 1;
            Rgba green = ((h >> 16) % 3) switch { 0 => Rgba.Hex(0x4C9A4F), 1 => Rgba.Hex(0x6BBF6A), _ => Rgba.Hex(0x3A7D44) };
            c.Line(bx, by, bx + lean, by - len, green);
            c.Set(bx + lean, by - len, green.Shift(24));
        }

        return c;
    }

    /// <summary>Flower cluster (3 variants, one flower colour each).</summary>
    public static Canvas Flower(int variant)
    {
        Canvas c = new(32, 32);
        Rgba[] petals = [Rgba.Hex(0xE04B5A), Rgba.Hex(0xF4D03F), Rgba.Hex(0x9B6BE0)];
        Rgba stem = Rgba.Hex(0x3A7D44);
        for (int i = 0; i < 3; i++)
        {
            uint h = TileArt.Hash(200 + (uint)variant, (uint)i, 1);
            int fx = 12 + (i * 4) + (int)(h % 3) - 1;
            int fy = 25 + (int)((h >> 4) % 2) - (i % 2);
            int len = 4 + (int)((h >> 8) % 3);
            c.Line(fx, fy, fx, fy - len, stem);
            c.Set(fx + 1, fy - 2, stem.Shift(20));
            Rgba petal = i == 1 ? Rgba.Hex(0xF4F1E8) : petals[variant];
            c.FillRect(fx - 1, fy - len - 1, 3, 3, petal);
            c.Set(fx, fy - len, Rgba.Hex(0xF2C230));
        }

        return c;
    }

    /// <summary>Small stone group (2 variants).</summary>
    public static Canvas Pebbles(int variant)
    {
        Canvas c = new(32, 32);
        Rgba grey = Rgba.Hex(0x9A9DA3);
        int count = 3 + variant;
        for (int i = 0; i < count; i++)
        {
            uint h = TileArt.Hash(300 + (uint)variant, (uint)i, 1);
            int x = 10 + (int)(h % 11);
            int y = 23 + (int)((h >> 4) % 4);
            int w = 3 + (int)((h >> 8) % 2);
            Rgba tone = grey.Shift((int)((h >> 12) % 5 * 6) - 10);
            c.FillRect(x, y, w, 2, tone);
            c.FillRect(x, y - 1, w - 1, 1, tone.Shift(22));
            c.FillRect(x + 1, y + 2, w, 1, tone.Scale(55));
        }

        return c;
    }

    /// <summary>Red-capped mushroom with a pale stem.</summary>
    public static Canvas Mushroom()
    {
        Canvas c = new(32, 32);
        Rgba stem = Rgba.Hex(0xEDE3CF);
        Rgba cap = Rgba.Hex(0xD7263D);
        c.FillRect(15, 20, 3, 5, stem);
        c.FillRect(17, 20, 1, 5, stem.Scale(80));
        c.FillAndOutline([new Pt(11, 21), new Pt(12, 17), new Pt(15, 15), new Pt(19, 15), new Pt(22, 17), new Pt(23, 21)], cap, cap.Scale(50));
        c.FillRect(14, 17, 2, 2, new Rgba(250, 250, 250));
        c.FillRect(19, 18, 2, 1, new Rgba(250, 250, 250));
        c.FillRect(11, 26, 3, 1, Rgba.Hex(0x3A7D44));
        return c;
    }

    /// <summary>Fallen log lying across the ground, end ring to the left.</summary>
    public static Canvas Log()
    {
        Canvas c = new(32, 32);
        Rgba bark = Rgba.Hex(0x6B4A2B);
        Rgba ring = Rgba.Hex(0xC8A06A);
        c.FillAndOutline([new Pt(7, 21), new Pt(24, 19), new Pt(26, 22), new Pt(26, 26), new Pt(24, 28), new Pt(7, 27)], bark, bark.Scale(50));
        c.FillRect(10, 22, 13, 1, bark.Scale(75));
        c.FillRect(12, 25, 12, 1, bark.Scale(75));
        c.FillRect(18, 20, 1, 3, bark.Shift(14));
        c.FillAndOutline([new Pt(5, 22), new Pt(8, 20), new Pt(10, 23), new Pt(10, 26), new Pt(8, 28), new Pt(5, 26)], ring, bark.Scale(55));
        c.FillRect(7, 23, 2, 2, ring.Scale(65));
        return c;
    }

    /// <summary>Small bush without berries.</summary>
    public static Canvas Bush()
    {
        Canvas c = new(32, 32);
        Rgba green = Rgba.Hex(0x4C9A4F);
        c.FillAndOutline([new Pt(10, 25), new Pt(11, 21), new Pt(15, 18), new Pt(20, 19), new Pt(22, 23), new Pt(20, 27), new Pt(15, 28), new Pt(11, 27)], green, green.Scale(50));
        c.FillPolygon([new Pt(12, 22), new Pt(15, 19), new Pt(18, 20), new Pt(15, 23)], green.Shift(18));
        c.FillRect(17, 24, 3, 2, green.Scale(80));
        return c;
    }

    /// <summary>Flat patch of bare earth drawn inside the ground diamond (rows 16..31 of the cell).</summary>
    public static Canvas Dirt(int variant)
    {
        Canvas c = new(32, 32);
        Rgba soil = Rgba.Hex(0x7A5C3E);
        for (int y = 0; y < TileArt.TileHeight; y++)
        {
            for (int x = 0; x < TileArt.TileWidth; x++)
            {
                if (!TileArt.InDiamond(x, y))
                {
                    continue;
                }

                // Diamond-normalised coordinates: |ex| + |ey| < 32 inside the diamond; the patch is a wobbly disc in them.
                int ex = (2 * x) + 1 - TileArt.TileWidth;
                int ey = 2 * ((2 * y) + 1 - TileArt.TileHeight);
                int wobble = (int)(TileArt.Hash(400 + (uint)variant, (uint)(x / 3), (uint)(y / 2)) % 9) - 4;
                int radius = 18 + (variant * 2) + wobble;
                if ((ex * ex) + (ey * ey) >= radius * radius)
                {
                    continue;
                }

                uint h = TileArt.Hash(410 + (uint)variant, (uint)x, (uint)y);
                int shade = (int)(h % 7) - 3;
                Rgba p = soil.Shift(shade);
                if (h % 11 == 0)
                {
                    p = p.Scale(78);
                }
                else if (h % 13 == 0)
                {
                    p = p.Shift(14);
                }

                c.Set(x, y + 16, p);
            }
        }

        return c;
    }

    private static int FloorDiv(int a, int b)
    {
        int q = a / b;
        return (a % b != 0 && ((a < 0) != (b < 0))) ? q - 1 : q;
    }
}
