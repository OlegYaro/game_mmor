namespace ArtGen;

/// <summary>Crown shape family of a tree species.</summary>
public enum TreeShape
{
    /// <summary>Deciduous: a round crown of overlapping discs.</summary>
    Round,

    /// <summary>Conifer: narrow stacked triangular tiers.</summary>
    Fir,
}

/// <summary>One tree species: atlas ids, crown shape and palette.</summary>
/// <param name="SwayId">Id of the slow sway loop; the out-of-phase copy is this id plus <c>_p1</c>.</param>
/// <param name="ShakeId">Id of the shake when the tree is hit.</param>
/// <param name="FallId">Id of the fall (64 px wide frames).</param>
/// <param name="Shape">Crown shape family.</param>
/// <param name="Size">Crown size step: 0 is the base size, -1 one pixel smaller on every side.</param>
/// <param name="Dark">Crown underside and shadowed side.</param>
/// <param name="Mid">Crown body.</param>
/// <param name="Light">Lit top of each crown part.</param>
/// <param name="Highlight">A few brightest pixels.</param>
/// <param name="Outline">Thin outline around the crown.</param>
/// <param name="Trunk">Bark colour.</param>
/// <param name="Marks">Bark marks (birch-like dashes); null for plain bark.</param>
/// <param name="Leaf">Leaves flying off in the shake and lying next to the fallen crown.</param>
public sealed record TreeSpecies(string SwayId, string ShakeId, string FallId, TreeShape Shape, int Size,
    Rgba Dark, Rgba Mid, Rgba Light, Rgba Highlight, Rgba Outline, Rgba Trunk, Rgba? Marks, Rgba Leaf)
{
    /// <summary>Id of the sway copy whose frames run two frames ahead, so neighbouring trees sway out of phase.</summary>
    public string SwayPhaseId => SwayId + "_p1";
}

/// <summary>Animated tree and campfire flame frames and the ground decor, all on the 32x32 object grid (origin (16, 24)).</summary>
public static class DecorArt
{
    /// <summary>Frames of the slow crown sway.</summary>
    public const int SwayFrames = 4;

    /// <summary>Milliseconds per sway frame.</summary>
    public const int SwayMs = 450;

    /// <summary>Frames of the shake when the tree is hit.</summary>
    public const int ShakeFrames = 2;

    /// <summary>Milliseconds per shake frame.</summary>
    public const int ShakeMs = 90;

    /// <summary>Frames of the fall to the right.</summary>
    public const int FallFrames = 4;

    /// <summary>Milliseconds per fall frame.</summary>
    public const int FallMs = 110;

    /// <summary>Width of a falling-tree frame: the lying crown reaches far to the right of the 32 px cell.</summary>
    public const int FallWidth = 64;

    /// <summary>Frames of the campfire flame.</summary>
    public const int FireFrames = 4;

    /// <summary>Grass tuft variants.</summary>
    public const int TuftVariants = 3;

    /// <summary>Frames of the grass tuft sway.</summary>
    public const int TuftFrames = 3;

    /// <summary>Milliseconds per tuft frame (same pace as the meadow ground).</summary>
    public const int TuftMs = 400;

    /// <summary>Flower variants (red, yellow, violet, blue, white).</summary>
    public const int FlowerVariants = 5;

    /// <summary>Pebble variants.</summary>
    public const int PebbleVariants = 2;

    /// <summary>Dirt patch variants.</summary>
    public const int DirtVariants = 2;

    /// <summary>Dry grass variants (wasteland).</summary>
    public const int DryGrassVariants = 2;

    /// <summary>Frames of the blowing sand loop: four quiet frames, then a gust.</summary>
    public const int DriftFrames = 6;

    /// <summary>Milliseconds per sand drift frame.</summary>
    public const int DriftMs = 250;

    /// <summary>Phase copies of the sand drift; copy k starts 2k frames later.</summary>
    public const int DriftPhases = 3;

    /// <summary>Green deciduous tree: the base tree of the map.</summary>
    public static readonly TreeSpecies Green = new("tree_sway", "tree_shake", "tree_fall", TreeShape.Round, 0,
        Rgba.Hex(0x2E6B37), Rgba.Hex(0x3E8A44), Rgba.Hex(0x58A94E), Rgba.Hex(0x92D06C), Rgba.Hex(0x183A22), Rgba.Hex(0x6E4A2C), null, Rgba.Hex(0x6BBF6A));

    /// <summary>Light yellow-green deciduous tree with pale bark, a little smaller crown.</summary>
    public static readonly TreeSpecies Birch = new("tree_sway_b", "tree_shake_b", "tree_fall_b", TreeShape.Round, -1,
        Rgba.Hex(0x5F8A2F), Rgba.Hex(0x80AA3C), Rgba.Hex(0xA5C957), Rgba.Hex(0xD8EA8E), Rgba.Hex(0x34501D), Rgba.Hex(0xD9D3C3), Rgba.Hex(0x3A3632), Rgba.Hex(0xC9DB6A));

    /// <summary>Fir: dark needles in narrow tiers.</summary>
    public static readonly TreeSpecies Fir = new("tree_fir_sway", "tree_fir_shake", "tree_fir_fall", TreeShape.Fir, 0,
        Rgba.Hex(0x1D4A31), Rgba.Hex(0x2A6640), Rgba.Hex(0x3F8752), Rgba.Hex(0x74B67C), Rgba.Hex(0x10291C), Rgba.Hex(0x5A3C24), null, Rgba.Hex(0x3F8752));

    /// <summary>All species in atlas order.</summary>
    public static readonly IReadOnlyList<TreeSpecies> Species = [Green, Birch, Fir];

    // Rotation of the falling tree about its foot, in 1/256 units: sin and cos of 0, 20, 50 and 90 degrees.
    private static readonly (int Sin, int Cos)[] FallAngles = [(0, 256), (88, 240), (196, 165), (256, 0)];

    private static readonly Rgba Clear = new(0, 0, 0, 0);

    /// <summary>
    /// One tree pose: ground shadow, trunk and crown. The lower and upper crown parts are shifted in x by different amounts so the
    /// crown bends. The crown stays inside the object pick box (x 4..28, y 0..28) for shifts of -1..1 (lower) and -2..2 (upper).
    /// </summary>
    public static Canvas TreeFrame(TreeSpecies sp, int lowerDx, int upperDx, bool shadow = true)
    {
        Canvas c = new(32, 32);
        if (shadow)
        {
            c.FillEllipse(8, 22, 17, 5, new Rgba(14, 34, 18, 96));
        }

        Canvas crown = sp.Shape == TreeShape.Fir ? FirCrown(sp, lowerDx, upperDx) : RoundCrown(sp, lowerDx, upperDx);
        Trunk(c, sp);
        c.Blit(crown, 0, 0, 32, 32, 0, 0);
        return c;
    }

    /// <summary>Slow sway frame.</summary>
    public static Canvas Sway(TreeSpecies sp, int frame)
    {
        int[] lower = [0, 0, 1, 1];
        int[] upper = [-1, 1, 2, 0];
        return TreeFrame(sp, lower[frame], upper[frame]);
    }

    /// <summary>Quick shake frame with a few leaves flying off.</summary>
    public static Canvas Shake(TreeSpecies sp, int frame)
    {
        Canvas c = frame == 0 ? TreeFrame(sp, -1, -2) : TreeFrame(sp, 1, 2);
        int[,] leaves = frame == 0 ? new[,] { { 3, 14 }, { 27, 18 }, { 6, 24 } } : new[,] { { 4, 18 }, { 27, 11 }, { 25, 25 } };
        for (int i = 0; i < leaves.GetLength(0); i++)
        {
            c.FillRect(leaves[i, 0], leaves[i, 1], 2, 1, sp.Leaf);
            c.Set(leaves[i, 0] + 1, leaves[i, 1] + 1, sp.Leaf.Scale(70));
        }

        return c;
    }

    /// <summary>
    /// Fall frame on a 64x32 cell: the standing tree rotated clockwise about its foot (16, 24) by 0, 20, 50 and 90 degrees,
    /// sampled backwards in fixed point so the result has no holes. Frame 3 lies on the ground with the crown to the right.
    /// The ground shadow stays put and fades after the first two frames.
    /// </summary>
    public static Canvas Fall(TreeSpecies sp, int frame)
    {
        Canvas tree = TreeFrame(sp, 0, 0, shadow: false);
        Canvas c = new(FallWidth, 32);
        if (frame < 2)
        {
            c.FillEllipse(8, 22, 17, 5, new Rgba(14, 34, 18, (byte)(96 - (frame * 40))));
        }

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
            c.FillRect(44, 20, 2, 1, sp.Leaf);
            c.FillRect(41, 30, 2, 1, sp.Leaf);
        }

        return c;
    }

    // Trunk 4 px wide with a lit left column and a dark right side, a small root flare at the foot (row 25).
    private static void Trunk(Canvas c, TreeSpecies sp)
    {
        Rgba t = sp.Trunk;
        int top = sp.Shape == TreeShape.Fir ? 18 : 14;
        int left = sp.Shape == TreeShape.Fir ? 15 : 14;
        int width = sp.Shape == TreeShape.Fir ? 3 : 4;
        Rgba[] columns = width == 4 ? [t.Shift(16), t, t.Scale(78), t.Scale(58)] : [t.Shift(10), t.Scale(85), t.Scale(60)];
        for (int i = 0; i < width; i++)
        {
            c.FillRect(left + i, top, 1, 26 - top, columns[i]);
        }

        c.Set(left - 1, 25, t.Scale(60));
        c.Set(left + width, 25, t.Scale(50));
        if (sp.Marks is Rgba m)
        {
            c.FillRect(16, 20, 2, 1, m);
            c.FillRect(14, 23, 2, 1, m.Shift(24));
        }
    }

    // Round crown: back-to-front discs (back centre, lower left, lower right, top), each with a dark rim at the bottom and right,
    // a mid body, a lit patch at its upper left and two highlight pixels; one outline around the whole silhouette.
    private static Canvas RoundCrown(TreeSpecies sp, int lowerDx, int upperDx)
    {
        Canvas crown = new(32, 32);
        int s = sp.Size;
        (int L, int T, int W, int H, int Dx)[] blobs =
        [
            (8, 10, 16, 11, lowerDx),
            (5, 7, 13, 12, lowerDx),
            (15, 7, 13, 12, lowerDx),
            (9, 1, 15, 12, upperDx),
        ];
        foreach ((int l0, int t0, int w0, int h0, int dx) in blobs)
        {
            int l = l0 - s + dx;
            int t = t0 - s;
            int w = w0 + (2 * s);
            int h = h0 + s;
            crown.FillEllipse(l, t, w, h, sp.Dark);
            crown.FillEllipse(l, t, w - 1, h - 2, sp.Mid);
            crown.FillEllipse(l + 2, t + 1, (w / 2) + 1, h / 2, sp.Light);
            int hx = l + 2 + (w / 4);
            int hy = t + 1 + (h / 4) - 1;
            crown.Set(hx, hy, sp.Highlight);
            crown.Set(hx + 1, hy, sp.Highlight);
            crown.Set(hx - 1, hy + 1, sp.Highlight);

            // Leaf clumps: a few dark pixels in the body.
            crown.Set(l + (w * 2 / 3), t + (h / 2), sp.Dark);
            crown.Set(l + (w * 2 / 3) + 1, t + (h / 2) + 1, sp.Dark);
            crown.Set(l + (w / 3), t + (h * 2 / 3) + 1, sp.Dark);
        }

        crown.OutlineShape(sp.Outline);
        return crown;
    }

    // Fir crown: three narrow tiers, each lit on the left and shadowed on the right, with a light edge, a needle-serrated base
    // and a dark band where the tier above overhangs it.
    private static Canvas FirCrown(TreeSpecies sp, int lowerDx, int upperDx)
    {
        Canvas crown = new(32, 32);
        (int Apex, int Base, int Half, int Dx)[] tiers =
        [
            (8, 22, 10, lowerDx),
            (3, 16, 8, (lowerDx + upperDx) / 2),
            (0, 10, 6, upperDx),
        ];
        foreach ((int apex, int bottom, int half, int dx) in tiers)
        {
            int cx = 16 + dx;
            Canvas tier = new(32, 32);
            tier.FillPolygon([new Pt(cx, apex), new Pt(cx + half, bottom), new Pt(cx - half, bottom)], sp.Dark);
            tier.FillPolygon([new Pt(cx, apex), new Pt(cx, bottom), new Pt(cx - half, bottom)], sp.Mid);
            tier.FillPolygon([new Pt(cx - 1, apex + 3), new Pt(cx - 1, bottom - 3), new Pt(cx - half + 3, bottom - 3)], sp.Light);
            tier.Line(cx - 1, apex + 1, cx - half + 1, bottom - 1, sp.Light);
            tier.Set(cx - 2, apex + 3, sp.Highlight);
            tier.Set(cx - 4, apex + 6, sp.Highlight);
            tier.Set(cx - half + 3, bottom - 2, sp.Highlight);

            // Needle tips: every third pixel of the base row is cut away, the ones next to the cut are darker.
            for (int x = cx - half; x <= cx + half; x++)
            {
                if ((x - cx + 30) % 3 == 0)
                {
                    tier.Set(x, bottom - 1, Clear);
                    if (tier.IsSet(x, bottom - 2))
                    {
                        tier.Set(x, bottom - 2, sp.Dark);
                    }
                }
            }

            // The tier above casts a dark band on the one below.
            for (int x = cx - half; x <= cx + half; x++)
            {
                if (tier.IsSet(x, bottom - 1) && crown.IsSet(x, bottom))
                {
                    crown.Set(x, bottom, sp.Outline);
                }
            }

            crown.Blit(tier, 0, 0, 32, 32, 0, 0);
        }

        crown.OutlineShape(sp.Outline);
        return crown;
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

    /// <summary>
    /// Grass tuft (3 variants, 3 frames): a dark clump at the base and 9-11 blades of three greens, 5-11 px tall, back blades
    /// darker. The upper half of each blade leans by -1..1 px per frame; odd blades run one frame ahead, so the tuft ripples.
    /// </summary>
    public static Canvas Tuft(int variant, int frame)
    {
        Canvas c = new(32, 32);
        Rgba dark = Rgba.Hex(0x2F6B36);
        Rgba mid = Rgba.Hex(0x4C9A4F);
        Rgba light = Rgba.Hex(0x7CC46A);
        c.FillEllipse(12, 23, 9, 3, dark.Scale(85));
        int[] sway = [-1, 0, 1];
        int blades = 9 + variant;
        for (int i = 0; i < blades; i++)
        {
            uint h = TileArt.Hash(100 + (uint)variant, (uint)i, 1);
            int spread = (i * 12 / (blades - 1)) - 6;
            int bx = 16 + spread + (int)(h % 3) - 1;
            int by = 24 + (int)((h >> 4) % 2);
            int centre = 6 - Math.Abs(spread);
            int len = 5 + (centre * 5 / 6) + (int)((h >> 8) % 2);
            int lean = spread < -2 ? -1 : spread > 2 ? 1 : (int)((h >> 12) % 3) - 1;
            int off = sway[(frame + (i % 2)) % TuftFrames];
            bool back = i % 3 == 1;
            Rgba blade = back ? dark : ((h >> 16) % 2 == 0 ? mid : light);
            int mx = bx + (lean / 2);
            int my = by - (len / 2);
            int tx = bx + lean + off;
            int ty = by - len;
            c.Line(bx, by, mx, my, back ? dark.Scale(85) : dark);
            c.Line(mx, my, tx, ty, blade);
            c.Set(tx, ty, blade.Shift(20));
        }

        return c;
    }

    /// <summary>Flower cluster (5 variants: red, yellow, violet, blue, white).</summary>
    public static Canvas Flower(int variant)
    {
        Canvas c = new(32, 32);
        Rgba[] petals = [Rgba.Hex(0xE04B5A), Rgba.Hex(0xF4D03F), Rgba.Hex(0x9B6BE0), Rgba.Hex(0x4A86E8), Rgba.Hex(0xF7F5EE)];
        Rgba stem = Rgba.Hex(0x3A7D44);
        for (int i = 0; i < 3; i++)
        {
            uint h = TileArt.Hash(200 + (uint)variant, (uint)i, 1);
            int fx = 12 + (i * 4) + (int)(h % 3) - 1;
            int fy = 25 + (int)((h >> 4) % 2) - (i % 2);
            int len = 4 + (int)((h >> 8) % 3);
            c.Line(fx, fy, fx, fy - len, stem);
            c.Set(fx + 1, fy - 2, stem.Shift(20));
            Rgba accent = variant == 4 ? Rgba.Hex(0xF2D86A) : Rgba.Hex(0xF4F1E8);
            Rgba petal = i == 1 ? accent : petals[variant];
            c.FillRect(fx - 1, fy - len - 1, 3, 3, petal);
            c.Set(fx + 1, fy - len + 1, petal.Scale(80));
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

    // Q17 (VIS-12): the soft shadow under a yard item.
    private static readonly Rgba YardShade = new(20, 22, 26, 60);

    /// <summary>
    /// Q17 (VIS-12): a wattle fence across the tile's middle — posts and woven bands. <paramref name="alongX"/> runs it along the map's x
    /// axis (down to the right on the screen), else along y (down to the left).
    /// </summary>
    public static Canvas YardFence(bool alongX)
    {
        Canvas c = new(32, 32);
        Rgba wattle = Rgba.Hex(0x8B6A3E);
        Rgba post = Rgba.Hex(0x5E4426);
        int X(int x) => alongX ? x : 31 - x;

        // The base line through the tile centre (16, 24), half a pixel down per pixel across.
        c.Line(X(5), 19, X(27), 30, YardShade);
        for (int band = 2; band <= 6; band += 2)
        {
            c.Line(X(5), 19 - band, X(27), 30 - band, band == 4 ? wattle.Shift(18) : wattle);
        }

        for (int x = 5; x <= 27; x += 5)
        {
            int y = 19 + ((x - 5) / 2);
            c.Line(X(x), y, X(x), y - 8, post);
            c.Set(X(x), y - 8, post.Shift(30));
        }

        return c;
    }

    /// <summary>Q17 (VIS-12): a garden bed — dark soil in plank edging with three rows of sprouts.</summary>
    public static Canvas YardBed()
    {
        Canvas c = new(32, 32);
        Rgba soil = Rgba.Hex(0x5A3F2A);
        Rgba plank = Rgba.Hex(0x8B6A3E);
        Rgba leaf = Rgba.Hex(0x5FA84F);
        c.FillAndOutline([new Pt(5, 24), new Pt(16, 18), new Pt(27, 24), new Pt(16, 30)], soil, plank);
        for (int row = 0; row < 3; row++)
        {
            int x0 = 9 + (row * 4);
            int y0 = 23 - (row * 2);
            for (int k = 0; k < 4; k++)
            {
                int x = x0 + (k * 3);
                int y = y0 + ((k * 3) / 2);
                c.Set(x, y, leaf);
                c.Set(x, y - 1, leaf.Shift(24));
                c.Set(x + 1, y - 1, leaf.Scale(80));
            }
        }

        return c;
    }

    /// <summary>Q17 (VIS-12): a woodpile — split logs stacked three, two and one, their pale ends to the viewer.</summary>
    public static Canvas YardWoodpile()
    {
        Canvas c = new(32, 32);
        Rgba bark = Rgba.Hex(0x6B4A2B);
        Rgba end = Rgba.Hex(0xC8A06A);
        c.FillEllipse(6, 24, 20, 6, YardShade);
        foreach ((int x, int y) in new[] { (8, 23), (14, 23), (20, 23), (11, 19), (17, 19), (14, 15) })
        {
            // The log runs back up to the right; its cut end faces down to the left.
            c.FillAndOutline([new Pt(x, y), new Pt(x + 5, y - 3), new Pt(x + 8, y - 1), new Pt(x + 3, y + 2)], bark, bark.Scale(55));
            c.FillEllipse(x - 1, y - 1, 5, 4, end);
            c.Set(x + 1, y, end.Scale(70));
        }

        return c;
    }

    // Step 3a, wave 3а.4 (A1-20): the yards by prosperity. Thirteen more yard items on the same 32 px tile (the base near (16, 24)): the poor
    // yard has a trough, a haystack and a chopping block, the middling one a barrel, a hen house, a laundry line, the rich one white
    // pickets, a flower bed, a well with its bucket, a woodshed, a beehive and a bench.
    private static readonly Rgba Straw = Rgba.Hex(0xC9A94E);
    private static readonly Rgba YardWood = Rgba.Hex(0x7A5632);
    private static readonly Rgba YardStone = Rgba.Hex(0x9A978F);

    // A soft shadow ellipse under a standing item.
    private static void YardGround(Canvas c, int left, int top, int w, int h) => c.FillEllipse(left, top, w, h, YardShade);

    /// <summary>A wooden trough of water on the ground, a few stalks of hay beside it.</summary>
    public static Canvas YardTrough()
    {
        Canvas c = new(32, 32);
        YardGround(c, 5, 22, 22, 8);
        Rgba water = Rgba.Hex(0x4F7FA6);
        c.FillAndOutline([new Pt(6, 24), new Pt(18, 18), new Pt(26, 24), new Pt(14, 30)], YardWood, YardWood.Scale(55));
        c.FillPolygon([new Pt(9, 24), new Pt(18, 20), new Pt(23, 24), new Pt(14, 28)], water);
        c.Line(11, 24, 17, 22, water.Shift(40));
        c.Line(4, 27, 6, 25, Straw);
        c.Line(5, 28, 8, 26, Straw.Scale(80));
        return c;
    }

    /// <summary>A conical haystack, bound with a band.</summary>
    public static Canvas YardHaystack()
    {
        Canvas c = new(32, 32);
        YardGround(c, 6, 24, 20, 7);
        c.FillAndOutline([new Pt(6, 27), new Pt(10, 20), new Pt(14, 13), new Pt(16, 9), new Pt(19, 13), new Pt(23, 20), new Pt(27, 27), new Pt(16, 31)], Straw, Straw.Scale(55));
        c.FillPolygon([new Pt(17, 11), new Pt(19, 13), new Pt(23, 20), new Pt(26, 27), new Pt(17, 30)], Straw.Scale(82));
        c.Line(9, 22, 22, 22, Straw.Scale(62));
        c.Line(9, 23, 22, 23, Straw.Shift(26));
        for (int x = 10; x < 24; x += 3)
        {
            c.Line(x, 25, x + 1, 28, Straw.Shift(18));
        }

        return c;
    }

    /// <summary>A chopping block with an axe stuck in it and a few chips.</summary>
    public static Canvas YardChoppingBlock()
    {
        Canvas c = new(32, 32);
        YardGround(c, 6, 24, 20, 7);
        Rgba bark = Rgba.Hex(0x6B4A2B);
        Rgba end = Rgba.Hex(0xC8A06A);
        c.FillAndOutline([new Pt(9, 21), new Pt(9, 27), new Pt(16, 31), new Pt(23, 27), new Pt(23, 21)], bark, bark.Scale(55));
        c.FillEllipse(9, 18, 14, 7, end);
        c.FillEllipse(12, 20, 8, 3, end.Scale(80));
        c.Line(16, 21, 16, 21, end.Scale(60));
        c.Line(19, 22, 24, 12, YardWood);
        c.FillRect(22, 11, 4, 3, Rgba.Hex(0xB8BEC6));
        c.Set(22, 13, Rgba.Hex(0x6E747C));
        c.Set(5, 28, end);
        c.Set(26, 28, end.Scale(80));
        c.Set(7, 29, end.Scale(70));
        return c;
    }

    /// <summary>A hooped barrel.</summary>
    public static Canvas YardBarrel()
    {
        Canvas c = new(32, 32);
        YardGround(c, 8, 23, 18, 8);
        Rgba hoop = Rgba.Hex(0x4A4F58);
        c.FillAndOutline([new Pt(10, 17), new Pt(9, 22), new Pt(10, 27), new Pt(22, 27), new Pt(23, 22), new Pt(22, 17)], YardWood, YardWood.Scale(50));
        c.FillEllipse(10, 25, 13, 5, YardWood.Scale(80));
        c.FillEllipse(10, 14, 13, 6, YardWood.Shift(26));
        c.FillEllipse(12, 15, 9, 4, YardWood.Scale(70));
        c.FillRect(10, 19, 13, 1, hoop);
        c.FillRect(10, 24, 13, 1, hoop);
        c.FillRect(19, 18, 2, 8, YardWood.Scale(72));
        return c;
    }

    /// <summary>A small hen house with a hen in front.</summary>
    public static Canvas YardCoop()
    {
        Canvas c = new(32, 32);
        YardGround(c, 4, 22, 24, 9);
        Rgba roof = Rgba.Hex(0x8C4A36);
        c.FillAndOutline([new Pt(7, 19), new Pt(15, 23), new Pt(15, 29), new Pt(7, 25)], YardWood.Shift(10), YardWood.Scale(50));
        c.FillAndOutline([new Pt(15, 23), new Pt(24, 19), new Pt(24, 25), new Pt(15, 29)], YardWood.Scale(78), YardWood.Scale(45));
        c.FillPolygon([new Pt(18, 24), new Pt(21, 22), new Pt(21, 26), new Pt(18, 28)], Rgba.Hex(0x2A1E16));
        c.FillAndOutline([new Pt(5, 19), new Pt(15, 13), new Pt(26, 19), new Pt(15, 25)], roof, roof.Scale(55));
        c.Line(8, 19, 15, 15, roof.Shift(24));
        c.Line(8, 20, 15, 24, roof.Scale(75));
        c.FillRect(25, 27, 4, 3, Rgba.Hex(0xF2EEE4));
        c.Set(28, 26, Rgba.Hex(0xD7263D));
        c.Set(29, 27, Rgba.Hex(0xE2B13C));
        c.Set(24, 28, Rgba.Hex(0xD9D4C6));
        c.FillRect(26, 30, 1, 1, Rgba.Hex(0xE2B13C));
        return c;
    }

    /// <summary>A laundry line between two poles along the map's x axis, three cloths hanging.</summary>
    public static Canvas YardLaundry()
    {
        Canvas c = new(32, 32);
        int Y(int x) => 19 + ((x - 5) / 2);
        c.Line(5, Y(5) + 1, 27, Y(27) + 1, YardShade);
        foreach (int x in new[] { 5, 27 })
        {
            c.Line(x, Y(x), x, Y(x) - 15, YardWood.Scale(80));
            c.Set(x, Y(x) - 15, YardWood.Shift(30));
        }

        c.Line(5, Y(5) - 14, 27, Y(27) - 14, Rgba.Hex(0xCFC8B8));
        (int X0, int Width, Rgba Color)[] cloths = [(8, 4, Rgba.Hex(0xF0EDE4)), (14, 5, Rgba.Hex(0x4E78B8)), (21, 4, Rgba.Hex(0xC2503E))];
        foreach ((int x0, int width, Rgba color) in cloths)
        {
            for (int x = x0; x < x0 + width; x++)
            {
                for (int dy = 1; dy <= 6; dy++)
                {
                    c.Set(x, Y(x) - 14 + dy, dy == 6 ? color.Scale(78) : x == x0 + width - 1 ? color.Scale(86) : color);
                }
            }
        }

        return c;
    }

    /// <summary>A white-washed picket fence across the tile's middle, pointed boards on two rails; <paramref name="alongX"/> as the wattle one.</summary>
    public static Canvas YardPicketFence(bool alongX)
    {
        Canvas c = new(32, 32);
        Rgba board = Rgba.Hex(0xEDE7D6);
        Rgba rail = Rgba.Hex(0xB5AE9C);
        int X(int x) => alongX ? x : 31 - x;
        c.Line(X(5), 19, X(27), 30, YardShade);
        foreach (int up in new[] { 3, 7 })
        {
            c.Line(X(5), 19 - up, X(27), 30 - up, rail);
        }

        for (int x = 5; x <= 27; x += 3)
        {
            int y = 19 + ((x - 5) / 2);
            c.Line(X(x), y, X(x), y - 9, board);
            c.Set(X(x), y - 10, board);
            c.Set(X(x), y - 11, board.Shift(10));
            c.Set(X(x), y, rail);
        }

        return c;
    }

    /// <summary>A bed of flowers in a stone edging: red, yellow, violet and white heads on green stems.</summary>
    public static Canvas YardFlowers()
    {
        Canvas c = new(32, 32);
        Rgba soil = Rgba.Hex(0x4D3826);
        Rgba leaf = Rgba.Hex(0x4C9A4F);
        Rgba[] heads = [Rgba.Hex(0xD7263D), Rgba.Hex(0xF2C94C), Rgba.Hex(0x8A5CD0), Rgba.Hex(0xF4F0E6)];
        c.FillAndOutline([new Pt(5, 24), new Pt(16, 18), new Pt(27, 24), new Pt(16, 30)], soil, YardStone);
        for (int y = 21; y <= 27; y += 2)
        {
            for (int x = 8; x <= 24; x += 3)
            {
                if ((Math.Abs(x - 16) * 6) + (Math.Abs(y - 24) * 11) > 46)
                {
                    continue;
                }

                Rgba head = heads[(int)(TileArt.Hash(307, (uint)x, (uint)y) % 4)];
                c.Set(x, y + 1, leaf);
                c.Set(x - 1, y + 1, leaf.Scale(80));
                c.Set(x, y, head);
                c.Set(x + 1, y, head.Scale(82));
                c.Set(x, y - 1, head.Shift(34));
            }
        }

        return c;
    }

    /// <summary>A stone well with a little wooden roof and a bucket on its rope.</summary>
    public static Canvas YardWellBucket()
    {
        Canvas c = new(32, 32);
        YardGround(c, 5, 22, 22, 9);
        Rgba roof = Rgba.Hex(0x8C4A36);
        c.FillAndOutline([new Pt(9, 23), new Pt(9, 28), new Pt(16, 31), new Pt(23, 28), new Pt(23, 23)], YardStone, YardStone.Scale(55));
        c.FillPolygon([new Pt(16, 31), new Pt(23, 28), new Pt(23, 23), new Pt(16, 26)], YardStone.Scale(80));
        c.FillEllipse(9, 20, 14, 7, YardStone.Shift(22));
        c.FillEllipse(11, 21, 10, 5, Rgba.Hex(0x2B4C66));
        c.Line(9, 23, 9, 12, YardWood);
        c.Line(22, 23, 22, 12, YardWood.Scale(80));
        c.Line(9, 11, 22, 11, YardWood.Shift(14));
        c.FillAndOutline([new Pt(7, 12), new Pt(15, 5), new Pt(24, 12)], roof, roof.Scale(55));
        c.Line(15, 12, 15, 17, Rgba.Hex(0xCFC8B8));
        c.FillRect(13, 17, 4, 3, YardWood.Shift(10));
        c.FillRect(13, 17, 4, 1, Rgba.Hex(0x4A4F58));
        return c;
    }

    /// <summary>A woodshed: a lean-to roof of planks on posts over a stack of split logs.</summary>
    public static Canvas YardWoodshed()
    {
        Canvas c = new(32, 32);
        YardGround(c, 3, 22, 26, 9);
        Rgba bark = Rgba.Hex(0x6B4A2B);
        Rgba end = Rgba.Hex(0xC8A06A);
        c.FillRect(6, 17, 21, 11, Rgba.Hex(0x3A2A1E));
        for (int row = 0; row < 3; row++)
        {
            for (int k = 0; k < 5; k++)
            {
                int x = 7 + (k * 4) + ((row % 2) * 2);
                int y = 19 + (row * 3);
                c.FillEllipse(x, y, 4, 3, row % 2 == 0 ? end : end.Scale(88));
                c.Set(x + 1, y + 1, bark.Shift(20));
            }
        }

        foreach (int x in new[] { 5, 27 })
        {
            c.Line(x, 14, x, 29, YardWood.Scale(86));
            c.Line(x + 1, 14, x + 1, 29, YardWood.Scale(66));
        }

        c.FillAndOutline([new Pt(2, 15), new Pt(8, 9), new Pt(30, 9), new Pt(30, 15), new Pt(24, 18), new Pt(2, 18)], YardWood.Scale(88), YardWood.Scale(48));
        c.Line(9, 11, 28, 11, YardWood.Shift(18));
        c.Line(5, 15, 28, 14, YardWood.Scale(70));
        return c;
    }

    /// <summary>A straw skep beehive on a wooden stand, three bees about it.</summary>
    public static Canvas YardBeehive()
    {
        Canvas c = new(32, 32);
        YardGround(c, 8, 24, 16, 7);
        c.FillRect(11, 25, 2, 4, YardWood);
        c.FillRect(19, 25, 2, 4, YardWood.Scale(80));
        c.FillRect(10, 23, 12, 2, YardWood.Shift(14));
        c.FillAndOutline([new Pt(10, 23), new Pt(11, 17), new Pt(14, 12), new Pt(18, 12), new Pt(21, 17), new Pt(22, 23)], Straw, Straw.Scale(52));
        c.FillPolygon([new Pt(18, 13), new Pt(21, 17), new Pt(22, 23), new Pt(17, 23)], Straw.Scale(82));
        foreach (int y in new[] { 15, 18, 21 })
        {
            c.Line(11, y, 21, y, Straw.Scale(64));
        }

        c.FillRect(14, 21, 3, 2, Rgba.Hex(0x2A1E16));
        foreach ((int x, int y) in new[] { (7, 17), (24, 20), (25, 14) })
        {
            c.Set(x, y, Rgba.Hex(0xF2C94C));
            c.Set(x + 1, y, Rgba.Hex(0x2A1E16));
        }

        return c;
    }

    /// <summary>A bench along the map's x axis: a seat, a backrest and two legs.</summary>
    public static Canvas YardBench()
    {
        Canvas c = new(32, 32);
        int Y(int x) => 19 + ((x - 5) / 2);
        c.Line(6, Y(6) + 2, 27, Y(27) + 2, YardShade);
        foreach (int x in new[] { 8, 24 })
        {
            c.Line(x, Y(x) + 1, x, Y(x) - 5, YardWood.Scale(70));
            c.Line(x + 1, Y(x) + 1, x + 1, Y(x) - 5, YardWood.Scale(55));
        }

        for (int x = 6; x <= 27; x++)
        {
            int y = Y(x);
            c.Set(x, y - 6, YardWood.Shift(30));
            c.Set(x, y - 5, YardWood.Shift(14));
            c.Set(x, y - 4, YardWood.Scale(70));
            c.Set(x, y - 10, YardWood.Shift(8));
            c.Set(x, y - 9, YardWood.Scale(84));
        }

        foreach (int x in new[] { 8, 24 })
        {
            c.Line(x, Y(x) - 5, x, Y(x) - 10, YardWood.Scale(60));
        }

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

    /// <summary>Forest fern: three arching fronds with alternating leaflets.</summary>
    public static Canvas Fern()
    {
        Canvas c = new(32, 32);
        Rgba dark = Rgba.Hex(0x3C7E36);
        Rgba mid = Rgba.Hex(0x56A84A);
        Rgba light = Rgba.Hex(0x80CC64);

        // Each frond: points of its rib from the root up to the drooping tip, back fronds first.
        Pt[][] fronds =
        [
            [new Pt(16, 25), new Pt(16, 21), new Pt(17, 17), new Pt(18, 14), new Pt(20, 12), new Pt(22, 12), new Pt(23, 13)],
            [new Pt(15, 25), new Pt(13, 22), new Pt(11, 19), new Pt(9, 17), new Pt(7, 17), new Pt(6, 18)],
            [new Pt(17, 25), new Pt(20, 22), new Pt(23, 20), new Pt(25, 20), new Pt(26, 21)],
        ];
        Rgba[] tones = [dark, mid, light];
        for (int f = 0; f < fronds.Length; f++)
        {
            Pt[] rib = fronds[f];
            Rgba leaf = tones[f];
            for (int i = 0; i + 1 < rib.Length; i++)
            {
                c.Line(rib[i].X, rib[i].Y, rib[i + 1].X, rib[i + 1].Y, leaf.Scale(80));
            }

            // Leaflets on both sides of every second rib pixel, shorter towards the tip.
            List<Pt> pixels = RibPixels(rib);
            for (int j = 2; j + 1 < pixels.Count; j += 2)
            {
                Pt p = pixels[j];
                int remaining = pixels.Count - j;
                int len = remaining > 6 ? 3 : remaining > 3 ? 2 : 1;
                Pt next = pixels[j + 1];
                bool steep = Math.Abs(next.Y - p.Y) >= Math.Abs(next.X - p.X);
                if (steep)
                {
                    c.Line(p.X - 1, p.Y, p.X - len, p.Y - 1, leaf);
                    c.Line(p.X + 1, p.Y, p.X + len, p.Y - 1, leaf.Shift(-12));
                }
                else
                {
                    c.Line(p.X, p.Y - 1, p.X - 1, p.Y - len, leaf.Shift(10));
                    c.Line(p.X, p.Y + 1, p.X + 1, p.Y + len - 1, leaf.Shift(-12));
                }
            }

            c.Set(rib[^1].X, rib[^1].Y, leaf.Shift(18));
        }

        c.FillRect(15, 25, 3, 1, dark.Scale(80));
        return c;
    }

    /// <summary>Dry grass tuft for the wasteland (2 variants): pale yellow-brown blades, some bent over at the top.</summary>
    public static Canvas DryGrass(int variant)
    {
        Canvas c = new(32, 32);
        Rgba[] tones = [Rgba.Hex(0xD8BE78), Rgba.Hex(0x9C7A42), Rgba.Hex(0xB89452)];
        int blades = 6 + (variant * 2);
        for (int i = 0; i < blades; i++)
        {
            uint h = TileArt.Hash(500 + (uint)variant, (uint)i, 1);
            int spread = (i * 10 / (blades - 1)) - 5;
            int bx = 16 + spread + (int)(h % 3) - 1;
            int by = 24 + (int)((h >> 4) % 2);
            int len = 5 + (int)((h >> 8) % 4) + (Math.Abs(spread) < 3 ? 1 : 0);
            int lean = spread < -1 ? -1 : spread > 1 ? 1 : 0;
            Rgba tone = tones[(h >> 12) % 3];
            c.Line(bx, by, bx + lean, by - len, tone);
            if ((h >> 16) % 4 == 0)
            {
                // A broken blade bends over sideways.
                int side = lean == 0 ? 1 : lean;
                c.Line(bx + lean, by - len, bx + lean + (2 * side), by - len + 1, tone.Shift(-14));
            }
            else
            {
                c.Set(bx + lean, by - len, tone.Shift(18));
            }

            c.Set(bx, by, tone.Scale(70));
        }

        return c;
    }

    /// <summary>
    /// Blowing sand loop frame (6 frames): frames 0-3 show one or two faint specks, frames 4-5 a short semi-transparent streak
    /// of sand blowing to the right (2-3 px high, 8-12 px long). Stays inside the ground diamond.
    /// </summary>
    public static Canvas SandDrift(int frame)
    {
        Canvas c = new(32, 32);
        Rgba sand = new(248, 236, 200, 255);
        Rgba Faint(int a) => sand with { A = (byte)a };
        switch (frame)
        {
            case 0:
                c.Set(12, 25, Faint(110));
                break;
            case 1:
                c.Set(13, 24, Faint(120));
                c.Set(19, 27, Faint(80));
                break;
            case 2:
                c.Set(20, 26, Faint(110));
                break;
            case 3:
                c.Set(9, 24, Faint(90));
                c.Set(21, 25, Faint(120));
                break;
            case 4:
                // Gust: a tapered streak, thick in the middle, faint at both ends.
                c.FillRect(10, 23, 9, 1, Faint(90));
                c.FillRect(12, 24, 8, 1, Faint(150));
                c.FillRect(15, 25, 4, 1, Faint(110));
                c.Set(9, 23, Faint(50));
                c.Set(20, 24, Faint(80));
                break;
            default:
                // The streak has moved on to the right and thins out.
                c.FillRect(14, 24, 11, 1, Faint(80));
                c.FillRect(17, 25, 7, 1, Faint(120));
                c.Set(25, 24, Faint(50));
                c.Set(13, 24, Faint(40));
                break;
        }

        return c;
    }

    /// <summary>
    /// Chimney smoke loop frame (4 frames): three soft puffs rise from just above the origin (the chimney opening, the
    /// <c>chimney</c> anchor of a house frame) and drift a little to the right, growing and fading as they climb. Puff k is
    /// <c>(frame + k) % 4</c> steps up, so each puff moves one step per frame and the top one is reborn at the bottom.
    /// </summary>
    public static Canvas ChimneySmoke(int frame)
    {
        Canvas c = new(32, 32);
        int[] rise = [2, 8, 14, 20];
        int[] drift = [0, 1, 3, 5];
        int[] width = [3, 4, 5, 6];
        int[] height = [2, 3, 4, 4];
        int[] alpha = [210, 170, 120, 70];

        // Highest (oldest) puff first, so younger puffs lie over it.
        for (int step = SmokeFrames - 1; step >= 0; step--)
        {
            bool present = false;
            for (int k = 0; k < 3; k++)
            {
                present |= (frame + k) % SmokeFrames == step;
            }

            if (!present)
            {
                continue;
            }

            int w = width[step];
            int h = height[step];
            int left = 16 + drift[step] - (w / 2);
            int top = 24 - rise[step] - h;
            byte a = (byte)alpha[step];
            c.FillEllipse(left, top, w, h, new Rgba(176, 176, 184, a));
            c.FillEllipse(left, top, w - 1, h - 1, new Rgba(206, 206, 212, a));
            c.Set(left + 1, top + (h > 2 ? 1 : 0), new Rgba(232, 232, 236, a));
        }

        return c;
    }

    /// <summary>
    /// Work dust loop frame (4 frames, origin at the foot of the cell): a low cloud near the origin whose puffs spread sideways
    /// and rise a few pixels while they fade. <paramref name="flour"/> makes it white (a mill), otherwise it is sandy grey.
    /// </summary>
    public static Canvas WorkDust(int frame, bool flour)
    {
        Canvas c = new(32, 32);
        Rgba body = flour ? new Rgba(244, 242, 232, 0) : new Rgba(188, 176, 150, 0);
        Rgba light = flour ? new Rgba(255, 255, 250, 0) : new Rgba(220, 210, 184, 0);
        int[] rise = [1, 4, 7, 10];
        int[] spread = [3, 5, 7, 9];
        int[] alpha = [235, 210, 160, 100];
        for (int k = 0; k < 3; k++)
        {
            int step = (frame + k) % SmokeFrames;
            int side = k - 1;
            int w = 5 + step;
            int h = 3 + (step / 2);
            int left = 16 + (side * spread[step]) - (w / 2);
            int top = 24 - rise[step] - h - (k == 1 ? 1 : 0);
            byte a = (byte)alpha[step];
            c.FillEllipse(left, top, w, h, body with { A = a });
            c.Set(left + 1, top, light with { A = a });
        }

        return c;
    }

    /// <summary>Milliseconds per work dust frame.</summary>
    public const int DustMs = 220;

    /// <summary>Frames of the chimney smoke loop.</summary>
    public const int SmokeFrames = 4;

    /// <summary>Milliseconds per chimney smoke frame.</summary>
    public const int SmokeMs = 300;

    /// <summary>Butterfly colour variants (pale yellow, orange).</summary>
    public const int ButterflyVariants = 2;

    /// <summary>Frames of the butterfly flutter.</summary>
    public const int ButterflyFrames = 4;

    /// <summary>Milliseconds per butterfly frame.</summary>
    public const int ButterflyMs = 180;

    /// <summary>
    /// Butterfly frame (2 variants, 4 frames): wings open, half, folded up, half while the body drifts ±2 px sideways and
    /// bobs; it flies about 11 px above a faint ground shadow at the origin.
    /// </summary>
    public static Canvas Butterfly(int variant, int frame)
    {
        Canvas c = new(32, 32);
        int[] dx = [0, 2, 0, -2];
        int[] dy = [0, -1, -2, -1];
        int bx = 16 + dx[frame];
        int by = 13 + dy[frame];
        Rgba wing = variant == 0 ? Rgba.Hex(0xF4E68C) : Rgba.Hex(0xEC8A34);
        Rgba edge = variant == 0 ? Rgba.Hex(0xB89A3A) : Rgba.Hex(0x5A2C18);
        Rgba spot = variant == 0 ? Rgba.Hex(0x4A4030) : Rgba.Hex(0xF6E2B0);
        Rgba body = Rgba.Hex(0x2A2420);

        c.FillRect(15 + (dx[frame] / 2), 24, 3, 1, new Rgba(20, 34, 20, 70));
        switch (frame)
        {
            case 0:
                // Open: upper wings 3x2 with dark tips, lower wings 2x2.
                foreach (int side in new[] { -1, 1 })
                {
                    int x0 = side < 0 ? bx - 3 : bx + 1;
                    c.FillRect(x0, by - 2, 3, 2, wing);
                    c.Set(side < 0 ? bx - 3 : bx + 3, by - 2, edge);
                    c.Set(side < 0 ? bx - 2 : bx + 2, by - 1, spot);
                    c.FillRect(side < 0 ? bx - 2 : bx + 1, by, 2, 2, wing.Scale(90));
                    c.Set(side < 0 ? bx - 2 : bx + 2, by + 1, edge);
                }

                break;
            case 1:
            case 3:
                // Half: wings tilted up, seen narrower.
                foreach (int side in new[] { -1, 1 })
                {
                    c.FillRect(side < 0 ? bx - 2 : bx + 1, by - 3, 2, 2, wing);
                    c.Set(side < 0 ? bx - 2 : bx + 2, by - 3, edge);
                    c.Set(side < 0 ? bx - 1 : bx + 1, by - 1, wing.Scale(88));
                }

                break;
            default:
                // Folded: both wings straight up over the body.
                c.FillRect(bx - 1, by - 4, 1, 3, wing.Scale(92));
                c.FillRect(bx + 1, by - 4, 1, 3, wing);
                c.Set(bx + 1, by - 4, edge);
                c.Set(bx - 1, by - 4, edge);
                break;
        }

        c.FillRect(bx, by - 1, 1, 3, body);
        c.Set(bx - 1, by - 2, body.Shift(30));
        c.Set(bx + 1, by - 2, body.Shift(30));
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

    // The pixels of a polyline in order (Bresenham per segment, shared vertices once).
    private static List<Pt> RibPixels(Pt[] rib)
    {
        List<Pt> result = [rib[0]];
        for (int i = 0; i + 1 < rib.Length; i++)
        {
            int x0 = rib[i].X;
            int y0 = rib[i].Y;
            int x1 = rib[i + 1].X;
            int y1 = rib[i + 1].Y;
            int dx = Math.Abs(x1 - x0);
            int dy = -Math.Abs(y1 - y0);
            int sx = x0 < x1 ? 1 : -1;
            int sy = y0 < y1 ? 1 : -1;
            int err = dx + dy;
            while (x0 != x1 || y0 != y1)
            {
                int e2 = 2 * err;
                if (e2 >= dy)
                {
                    err += dy;
                    x0 += sx;
                }

                if (e2 <= dx)
                {
                    err += dx;
                    y0 += sy;
                }

                result.Add(new Pt(x0, y0));
            }
        }

        return result;
    }

    private static int FloorDiv(int a, int b)
    {
        int q = a / b;
        return (a % b != 0 && ((a < 0) != (b < 0))) ? q - 1 : q;
    }
}
