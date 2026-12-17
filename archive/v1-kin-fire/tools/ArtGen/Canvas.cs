namespace ArtGen;

/// <summary>An RGBA colour with 8 bits per channel.</summary>
public readonly record struct Rgba(byte R, byte G, byte B, byte A = 255)
{
    /// <summary>Builds a colour from 0xRRGGBB.</summary>
    public static Rgba Hex(int rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    /// <summary>Multiplies the colour channels by <paramref name="percent"/>/100 (integer math).</summary>
    public Rgba Scale(int percent) => new(Clamp(R * percent / 100), Clamp(G * percent / 100), Clamp(B * percent / 100), A);

    /// <summary>Adds a signed delta to every colour channel.</summary>
    public Rgba Shift(int delta) => new(Clamp(R + delta), Clamp(G + delta), Clamp(B + delta), A);

    /// <summary>Adds separate signed deltas to the colour channels.</summary>
    public Rgba Shift(int dr, int dg, int db) => new(Clamp(R + dr), Clamp(G + dg), Clamp(B + db), A);

    private static byte Clamp(int v) => (byte)Math.Clamp(v, 0, 255);
}

/// <summary>A pixel position.</summary>
public readonly record struct Pt(int X, int Y);

/// <summary>What a pixel gives off besides its colour (ADR 0016): the emit atlas lights windows and fires.</summary>
public enum Glow : byte
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>A window pane, lit warm from inside.</summary>
    Window = 1,

    /// <summary>A hearth or oven fire.</summary>
    Fire = 2,
}

/// <summary>
/// What a building pixel is made of (step 3a, VIS-10): the buildings atlas carries it in the alpha channel as <c>246 + value</c>
/// (247..250 of 255; 251..254 are the dolls' tags, <c>creature.gdshader</c>), and <c>building.gdshader</c> recolours the tagged pixels by era.
/// </summary>
public enum Material : byte
{
    /// <summary>Not tagged: drawn as it is.</summary>
    None = 0,

    /// <summary>Timber: posts, rails, braces.</summary>
    Wood = 1,

    /// <summary>Masonry: the footing, quoins, chimneys, stone walls.</summary>
    Stone = 2,

    /// <summary>The roof: tiles, slate, thatch.</summary>
    Roof = 3,

    /// <summary>Doors and shutters: the cloth and paint of the house.</summary>
    Door = 4,
}

/// <summary>RGBA pixel buffer with integer-only scanline polygon fill and Bresenham lines (no anti-aliasing).</summary>
public sealed class Canvas
{
    // The glow of each pixel, created by the first tagged write (most canvases never have one).
    private byte[]? _glow;

    // The material of each pixel, created by the first tagged write (only the buildings have one).
    private byte[]? _material;

    /// <summary>Creates a fully transparent canvas.</summary>
    public Canvas(int width, int height)
    {
        Width = width;
        Height = height;
        Pixels = new byte[checked(width * height * 4)];
    }

    /// <summary>Width in pixels.</summary>
    public int Width { get; }

    /// <summary>Height in pixels.</summary>
    public int Height { get; }

    /// <summary>RGBA bytes, row-major.</summary>
    public byte[] Pixels { get; }

    /// <summary>The glow every following <see cref="Set"/> gives its pixel (None clears it); drawing code sets it round windows and fires.</summary>
    public Glow Tag { get; set; }

    /// <summary>True when some pixel was ever written with a glow.</summary>
    public bool HasGlow => _glow is not null;

    /// <summary>The glow of a pixel; None outside the canvas.</summary>
    public Glow GlowAt(int x, int y) =>
        _glow is null || (uint)x >= (uint)Width || (uint)y >= (uint)Height ? Glow.None : (Glow)_glow[(y * Width) + x];

    /// <summary>The material every following <see cref="Set"/> gives its pixel (None clears it); drawing code sets it round timber, stone, roofs and doors.</summary>
    public Material Mat { get; set; }

    /// <summary>True when some pixel was ever written with a material.</summary>
    public bool HasMaterial => _material is not null;

    /// <summary>The material of a pixel; None outside the canvas.</summary>
    public Material MaterialAt(int x, int y) =>
        _material is null || (uint)x >= (uint)Width || (uint)y >= (uint)Height ? Material.None : (Material)_material[(y * Width) + x];

    /// <summary>Sets a pixel (and its glow and material, see <see cref="Tag"/> and <see cref="Mat"/>); positions outside the canvas are ignored.</summary>
    public void Set(int x, int y, Rgba c)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height)
        {
            return;
        }

        if (_material is not null || Mat != Material.None)
        {
            _material ??= new byte[Width * Height];
            _material[(y * Width) + x] = (byte)Mat;
        }

        if (_glow is not null || Tag != Glow.None)
        {
            _glow ??= new byte[Width * Height];
            _glow[(y * Width) + x] = (byte)Tag;
        }

        int i = (y * Width + x) * 4;
        Pixels[i] = c.R;
        Pixels[i + 1] = c.G;
        Pixels[i + 2] = c.B;
        Pixels[i + 3] = c.A;
    }

    /// <summary>Reads a pixel; transparent outside the canvas.</summary>
    public Rgba Get(int x, int y)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height)
        {
            return new Rgba(0, 0, 0, 0);
        }

        int i = (y * Width + x) * 4;
        return new Rgba(Pixels[i], Pixels[i + 1], Pixels[i + 2], Pixels[i + 3]);
    }

    /// <summary>Fills a rectangle of pixels <c>[x, x+w) × [y, y+h)</c>.</summary>
    public void FillRect(int x, int y, int w, int h, Rgba c)
    {
        for (int j = y; j < y + h; j++)
        {
            for (int i = x; i < x + w; i++)
            {
                Set(i, j, c);
            }
        }
    }

    /// <summary>
    /// Even-odd polygon fill. Vertices are in pixel-edge coordinates; a pixel is covered when its centre is inside.
    /// </summary>
    public void FillPolygon(IReadOnlyList<Pt> poly, Rgba c)
    {
        int n = poly.Count;
        int minY = int.MaxValue;
        int maxY = int.MinValue;
        foreach (Pt p in poly)
        {
            minY = Math.Min(minY, p.Y);
            maxY = Math.Max(maxY, p.Y);
        }

        List<int> xs = [];
        for (int y = minY; y < maxY; y++)
        {
            xs.Clear();
            for (int i = 0; i < n; i++)
            {
                Pt a = poly[i];
                Pt b = poly[(i + 1) % n];
                if (a.Y == b.Y)
                {
                    continue;
                }

                if (a.Y > b.Y)
                {
                    (a, b) = (b, a);
                }

                if (y < a.Y || y >= b.Y)
                {
                    continue;
                }

                // x at the pixel row centre (y + 0.5), rounded to the nearest pixel edge: all in integers.
                long dy = b.Y - a.Y;
                long num = (2L * a.X * dy) + ((long)(b.X - a.X) * ((2L * y) + 1 - (2L * a.Y)));
                xs.Add((int)FloorDiv(num + dy, 2 * dy));
            }

            xs.Sort();
            for (int k = 0; k + 1 < xs.Count; k += 2)
            {
                for (int x = xs[k]; x < xs[k + 1]; x++)
                {
                    Set(x, y, c);
                }
            }
        }
    }

    /// <summary>Draws a 1px line between two pixel positions (both included).</summary>
    public void Line(int x0, int y0, int x1, int y1, Rgba c)
    {
        int dx = Math.Abs(x1 - x0);
        int dy = -Math.Abs(y1 - y0);
        int sx = x0 < x1 ? 1 : -1;
        int sy = y0 < y1 ? 1 : -1;
        int err = dx + dy;
        while (true)
        {
            Set(x0, y0, c);
            if (x0 == x1 && y0 == y1)
            {
                break;
            }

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
        }
    }

    /// <summary>Draws a closed 1px outline through the vertices (pixel positions).</summary>
    public void Outline(IReadOnlyList<Pt> poly, Rgba c)
    {
        for (int i = 0; i < poly.Count; i++)
        {
            Pt a = poly[i];
            Pt b = poly[(i + 1) % poly.Count];
            Line(a.X, a.Y, b.X, b.Y, c);
        }
    }

    /// <summary>
    /// Fills a polygon, then outlines it. Outline pixels sit one pixel inside the fill edge: vertices are pulled by
    /// the caller, so this simply draws the same polygon with its extreme edges moved to the last covered pixel.
    /// </summary>
    public void FillAndOutline(IReadOnlyList<Pt> poly, Rgba fill, Rgba outline)
    {
        FillPolygon(poly, fill);
        Pt[] inner = Inset(poly);
        Outline(inner, outline);
    }

    /// <summary>
    /// Fills the ellipse inscribed in the pixel box <c>[left, left+w) × [top, top+h)</c>; a pixel is covered when its centre
    /// lies inside (integer math in doubled coordinates, so odd and even sizes are both symmetric).
    /// </summary>
    public void FillEllipse(int left, int top, int w, int h, Rgba c)
    {
        long cx = (2L * left) + w;
        long cy = (2L * top) + h;
        long rx2 = (long)w * w;
        long ry2 = (long)h * h;
        for (int y = top; y < top + h; y++)
        {
            for (int x = left; x < left + w; x++)
            {
                long dx = (2L * x) + 1 - cx;
                long dy = (2L * y) + 1 - cy;
                if ((dx * dx * ry2) + (dy * dy * rx2) <= rx2 * ry2)
                {
                    Set(x, y, c);
                }
            }
        }
    }

    /// <summary>Recolours every opaque pixel that has a transparent 4-neighbour (or the canvas border) with <paramref name="c"/>: a 1 px outline inside the shape.</summary>
    public void OutlineShape(Rgba c)
    {
        bool[] edge = new bool[Width * Height];
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                edge[(y * Width) + x] = Get(x, y).A != 0
                    && (Get(x - 1, y).A == 0 || Get(x + 1, y).A == 0 || Get(x, y - 1).A == 0 || Get(x, y + 1).A == 0);
            }
        }

        for (int i = 0; i < edge.Length; i++)
        {
            if (edge[i])
            {
                Set(i % Width, i / Width, c);
            }
        }
    }

    /// <summary>True when the pixel is opaque (any alpha).</summary>
    public bool IsSet(int x, int y) => Get(x, y).A != 0;

    /// <summary>Copies the non-transparent pixels of <paramref name="src"/> region onto this canvas.</summary>
    public void Blit(Canvas src, int sx, int sy, int w, int h, int dx, int dy)
    {
        Glow tag = Tag;
        Material mat = Mat;
        for (int j = 0; j < h; j++)
        {
            for (int i = 0; i < w; i++)
            {
                Rgba p = src.Get(sx + i, sy + j);
                if (p.A != 0)
                {
                    Tag = src.GlowAt(sx + i, sy + j);
                    Mat = src.MaterialAt(sx + i, sy + j);
                    Set(dx + i, dy + j, p);
                }
            }
        }

        Tag = tag;
        Mat = mat;
    }

    /// <summary>
    /// Writes the materials of the tagged opaque pixels into their alpha channel (<c>246 + material</c>: 247 timber, 248 stone, 249 roof,
    /// 250 doors and shutters); the game's <c>building.gdshader</c> reads them back, a plain sprite shows them as 97 % opaque.
    /// </summary>
    public void BakeMaterials()
    {
        if (_material is null)
        {
            return;
        }

        for (int i = 0; i < _material.Length; i++)
        {
            if (_material[i] != 0 && Pixels[(i * 4) + 3] == 255)
            {
                Pixels[(i * 4) + 3] = (byte)(MaterialMarkBase + _material[i]);
            }
        }
    }

    /// <summary>Alpha of a pixel of material <see cref="Material.None"/> plus its value: the mark of material <c>m</c> is <c>MaterialMarkBase + m</c>.</summary>
    public const int MaterialMarkBase = 246;

    /// <summary>Returns a copy mirrored horizontally (pixel x becomes Width - 1 - x).</summary>
    public Canvas FlippedX()
    {
        Canvas result = new(Width, Height);
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                result.Tag = GlowAt(x, y);
                result.Mat = MaterialAt(x, y);
                result.Set(Width - 1 - x, y, Get(x, y));
            }
        }

        result.Tag = Glow.None;
        result.Mat = Material.None;

        return result;
    }

    // Pulls vertices on the right/bottom bounding-box edge back by one pixel so the outline lands on covered pixels.
    private static Pt[] Inset(IReadOnlyList<Pt> poly)
    {
        int maxX = poly.Max(p => p.X);
        int maxY = poly.Max(p => p.Y);
        Pt[] result = new Pt[poly.Count];
        for (int i = 0; i < poly.Count; i++)
        {
            int x = poly[i].X == maxX ? poly[i].X - 1 : poly[i].X;
            int y = poly[i].Y == maxY ? poly[i].Y - 1 : poly[i].Y;
            result[i] = new Pt(x, y);
        }

        return result;
    }

    private static long FloorDiv(long a, long b)
    {
        long q = a / b;
        return (a % b != 0 && ((a < 0) != (b < 0))) ? q - 1 : q;
    }
}
