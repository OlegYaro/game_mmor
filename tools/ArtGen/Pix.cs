namespace ArtGen;

/// <summary>
/// A four-tone colour ramp of one material (UI v2, docs/ui-redesign/v2/FINAL-SPEC.md §6): index 0 is the outline (the darkest
/// tone), 1 the shadow, 2 the base, 3 the light and 4 the highlight.
/// </summary>
public sealed class Ramp(int outline, int shadow, int mid, int light, int highlight)
{
    private readonly Rgba[] _tones = [Rgba.Hex(outline), Rgba.Hex(shadow), Rgba.Hex(mid), Rgba.Hex(light), Rgba.Hex(highlight)];

    /// <summary>Tone <paramref name="i"/> (0 outline … 4 highlight).</summary>
    public Rgba this[int i] => _tones[i];
}

/// <summary>
/// The material ramps of the pixel sprites, the same values as the mockup rasteriser <c>docs/ui-redesign/v2/shared/sprites.js</c>
/// (its palette <c>C</c>), so the game's icons and portraits match the approved mockups.
/// </summary>
public static class Ramps
{
#pragma warning disable SA1600, CS1591 // One line per material: the name says what it is.
    public static readonly Ramp Bark = new(0x1e1209, 0x4a2c16, 0x6b4423, 0x8d5e33, 0xb07d48);
    public static readonly Ramp Wood = new(0x26170b, 0x6e4521, 0x97622f, 0xc08446, 0xe3ac6a);
    public static readonly Ramp Plank = new(0x2a190b, 0x86562a, 0xb07738, 0xd49c55, 0xf2c886);
    public static readonly Ramp Grain = new(0x3a2410, 0xa8763c, 0xd2a05c, 0xebc488, 0xfbe3b8);
    public static readonly Ramp Stone = new(0x17191e, 0x454a55, 0x6b727f, 0x98a0ac, 0xcfd6de);
    public static readonly Ramp Slate = new(0x121419, 0x353a45, 0x535a69, 0x7a8291, 0xaab3c1);
    public static readonly Ramp Sand = new(0x2b2218, 0x7d6a52, 0xa68f70, 0xc9b292, 0xece0c6);
    public static readonly Ramp Iron = new(0x12151b, 0x3b4352, 0x636e82, 0x97a4b9, 0xe3ecf7);
    public static readonly Ramp Gold = new(0x331d04, 0x8c5a0e, 0xc8901e, 0xf0c03c, 0xfff2a6);
    public static readonly Ramp Amber = new(0x2e1a02, 0xa86a0c, 0xe09a1c, 0xf6c44a, 0xfff0a8);
    public static readonly Ramp Copper = new(0x2a1206, 0x8a3c16, 0xc4622a, 0xe8904a, 0xffcf94);
    public static readonly Ramp Wheat = new(0x3a2806, 0x9a7018, 0xcfa032, 0xecc85a, 0xfbeaa0);
    public static readonly Ramp Straw = new(0x3a2c0c, 0xa07c2c, 0xc9a448, 0xe6c66c, 0xf8e6a6);
    public static readonly Ramp Bread = new(0x341a06, 0x8c4614, 0xbd7330, 0xe0a157, 0xf6d394);
    public static readonly Ramp Crust = new(0x2c1404, 0x6e3410, 0x9a5420, 0xc47c3a, 0xe8b070);
    public static readonly Ramp Sack = new(0x2e271b, 0x93856a, 0xc4b694, 0xe3d8bc, 0xfbf6ea);
    public static readonly Ramp Carrot = new(0x360f04, 0xa3381a, 0xdd6224, 0xf6903f, 0xffc884);
    public static readonly Ramp Leaf = new(0x0d1f0b, 0x2a5420, 0x46802c, 0x72b040, 0xbfe680);
    public static readonly Ramp LeafD = new(0x0b1a0a, 0x1f4019, 0x336426, 0x4f8a32, 0x86bd55);
    public static readonly Ramp Cabb = new(0x10260e, 0x3a6c2a, 0x62a03e, 0x94cc60, 0xd8f4a4);
    public static readonly Ramp Berry = new(0x22060e, 0x6c1026, 0xa81c3a, 0xda3d52, 0xff9aa4);
    public static readonly Ramp Apple = new(0x2a0606, 0x8a1414, 0xc42a1e, 0xec5a36, 0xffb08a);
    public static readonly Ramp Red = new(0x2a0807, 0x7a1a14, 0xb02e22, 0xd8503a, 0xf79a7c);
    public static readonly Ramp Wine = new(0x1e0508, 0x5a1420, 0x82202e, 0xaa3644, 0xd6707a);
    public static readonly Ramp Blue = new(0x0c1426, 0x203e72, 0x2f5ca2, 0x4f84cc, 0xa4c8f4);
    public static readonly Ramp Navy = new(0x080c18, 0x18284a, 0x24396a, 0x355290, 0x6a8cc8);
    public static readonly Ramp Green = new(0x0e1e0c, 0x2c5422, 0x447a30, 0x68a444, 0xa8d878);
    public static readonly Ramp Olive = new(0x14180a, 0x3e4a1e, 0x5a6a2a, 0x7a8c3c, 0xa8b866);
    public static readonly Ramp Cloth = new(0x1c140e, 0x4a3826, 0x6c5338, 0x8f714e, 0xb89a72);
    public static readonly Ramp Linen = new(0x2a2418, 0xa29278, 0xc9b896, 0xe4d6b6, 0xfbf3de);
    public static readonly Ramp Leather = new(0x1e1008, 0x55311a, 0x7c4a26, 0xa26838, 0xc99060);
    public static readonly Ramp White = new(0x2a2a30, 0xa8aab4, 0xcfd2da, 0xeceef2, 0xffffff);
    public static readonly Ramp Purple = new(0x1a0c22, 0x4a2266, 0x6a3592, 0x9058bc, 0xcca4ec);
    public static readonly Ramp Teal = new(0x081c1e, 0x1c5258, 0x2a7c80, 0x46a8a8, 0x9ee4dc);
    public static readonly Ramp Fire = new(0x3a0e02, 0xc2380c, 0xf2731c, 0xffb43a, 0xfff2a0);
    public static readonly Ramp Glass = new(0x0e1a26, 0x2c5a7a, 0x4f8fb4, 0x8cc4e0, 0xe4f6ff);
    public static readonly Ramp Roof = new(0x220a06, 0x7a2818, 0xa83c24, 0xcc5a36, 0xec8a5c);
    public static readonly Ramp Plaster = new(0x2a2418, 0xb3a282, 0xd6c6a2, 0xece0c2, 0xfbf4e2);
    public static readonly Ramp Orc = new(0x0e1a0a, 0x34501c, 0x4e7028, 0x6e9236, 0xa0c060);
    public static readonly Ramp Fur = new(0x1a1008, 0x5a3a1c, 0x86603a, 0xae8a5e, 0xd8bc90);
    public static readonly Ramp Skin = new(0x3a1d12, 0xb46e4c, 0xdc966c, 0xf2b98e, 0xffdcbc);
    public static readonly Ramp SkinT = new(0x2e160c, 0x94573a, 0xbd7a52, 0xd99b6e, 0xf3c296);
    public static readonly Ramp SkinD = new(0x1e0e08, 0x5e3420, 0x83492c, 0xa5643e, 0xc88a5c);
    public static readonly Ramp HairBrown = new(0x140c06, 0x3a2414, 0x5a3820, 0x7c5230, 0x9e7044);
    public static readonly Ramp HairBlack = new(0x08080a, 0x1c1a1e, 0x2e2a30, 0x433e46, 0x5e5862);
    public static readonly Ramp HairBlond = new(0x2e2008, 0x8a6a24, 0xbf9a3e, 0xe2c264, 0xf6e2a0);
    public static readonly Ramp HairRed = new(0x2a0c04, 0x7a2a10, 0xa8441c, 0xcf6a30, 0xee9a5a);
    public static readonly Ramp HairGrey = new(0x1e1e22, 0x6a6a72, 0x94949c, 0xbcbcc4, 0xe2e2e8);
    public static readonly Ramp Soot = new(0x0c0c0e, 0x26262c, 0x3a3a42, 0x50505a, 0x6c6c78);
#pragma warning restore SA1600, CS1591
}

/// <summary>
/// A region of the sprite plane: a point test plus a bounding box, and for an ellipse (or a shape cut from one) its centre and
/// radii, which light it as a sphere. Coordinates are in pixel-edge units: pixel (x, y) is covered when its centre is inside.
/// </summary>
public sealed class Shape
{
    private readonly Func<double, double, bool> _in;

    private Shape(Func<double, double, bool> inside, double x0, double y0, double x1, double y1, bool ellipse, double cx, double cy, double rx, double ry)
    {
        _in = inside;
        (X0, Y0, X1, Y1) = (x0, y0, x1, y1);
        (Ellipse, Cx, Cy, Rx, Ry) = (ellipse, cx, cy, rx, ry);
    }

    /// <summary>Bounding box.</summary>
    public double X0 { get; }

    /// <summary>Bounding box.</summary>
    public double Y0 { get; }

    /// <summary>Bounding box.</summary>
    public double X1 { get; }

    /// <summary>Bounding box.</summary>
    public double Y1 { get; }

    /// <summary>True for an ellipse (or a cut of one): lit as a sphere by default.</summary>
    public bool Ellipse { get; }

    /// <summary>Centre and radii of the ellipse (NaN for a polygon).</summary>
    public double Cx { get; }

    /// <summary>Centre and radii of the ellipse (NaN for a polygon).</summary>
    public double Cy { get; }

    /// <summary>Centre and radii of the ellipse (NaN for a polygon).</summary>
    public double Rx { get; }

    /// <summary>Centre and radii of the ellipse (NaN for a polygon).</summary>
    public double Ry { get; }

    /// <summary>True when the point lies inside.</summary>
    public bool In(double x, double y) => _in(x, y);

    /// <summary>An ellipse round (<paramref name="cx"/>, <paramref name="cy"/>).</summary>
    public static Shape E(double cx, double cy, double rx, double ry) =>
        new((x, y) => (((x - cx) / rx) * ((x - cx) / rx)) + (((y - cy) / ry) * ((y - cy) / ry)) <= 1, cx - rx, cy - ry, cx + rx, cy + ry, true, cx, cy, rx, ry);

    /// <summary>A polygon through x, y pairs (even-odd rule).</summary>
    public static Shape P(params double[] p)
    {
        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
        for (int i = 0; i < p.Length; i += 2)
        {
            x0 = Math.Min(x0, p[i]);
            x1 = Math.Max(x1, p[i]);
            y0 = Math.Min(y0, p[i + 1]);
            y1 = Math.Max(y1, p[i + 1]);
        }

        double[] pts = (double[])p.Clone();
        return new(
            (x, y) =>
            {
                bool c = false;
                int n = pts.Length / 2;
                for (int k = 0, j = n - 1; k < n; j = k++)
                {
                    double xi = pts[k * 2], yi = pts[(k * 2) + 1], xj = pts[j * 2], yj = pts[(j * 2) + 1];
                    if ((yi > y) != (yj > y) && x < ((xj - xi) * (y - yi) / (yj - yi)) + xi)
                    {
                        c = !c;
                    }
                }

                return c;
            },
            x0,
            y0,
            x1,
            y1,
            false,
            double.NaN,
            double.NaN,
            double.NaN,
            double.NaN);
    }

    /// <summary>A rectangle.</summary>
    public static Shape R(double x, double y, double w, double h) => P(x, y, x + w, y, x + w, y + h, x, y + h);

    /// <summary>A thick segment from (x0, y0) to (x1, y1), <paramref name="w"/> wide.</summary>
    public static Shape Seg(double x0, double y0, double x1, double y1, double w)
    {
        double dx = x1 - x0, dy = y1 - y0, l = Math.Sqrt((dx * dx) + (dy * dy));
        l = l == 0 ? 1 : l;
        double nx = -dy / l * w / 2, ny = dx / l * w / 2;
        return P(x0 + nx, y0 + ny, x1 + nx, y1 + ny, x1 - nx, y1 - ny, x0 - nx, y0 - ny);
    }

    /// <summary><paramref name="a"/> without <paramref name="b"/> (keeps the lighting of <paramref name="a"/>).</summary>
    public static Shape Cut(Shape a, Shape b) => new((x, y) => a.In(x, y) && !b.In(x, y), a.X0, a.Y0, a.X1, a.Y1, a.Ellipse, a.Cx, a.Cy, a.Rx, a.Ry);

    /// <summary>The part of <paramref name="a"/> inside <paramref name="b"/> (keeps the lighting of <paramref name="a"/>).</summary>
    public static Shape And(Shape a, Shape b) => new((x, y) => a.In(x, y) && b.In(x, y), a.X0, a.Y0, a.X1, a.Y1, a.Ellipse, a.Cx, a.Cy, a.Rx, a.Ry);

    /// <summary>The union of the shapes (lit as a polygon).</summary>
    public static Shape Or(params Shape[] s)
    {
        Shape[] all = (Shape[])s.Clone();
        return new(
            (x, y) => all.Any(a => a.In(x, y)),
            all.Min(a => a.X0),
            all.Min(a => a.Y0),
            all.Max(a => a.X1),
            all.Max(a => a.Y1),
            false,
            double.NaN,
            double.NaN,
            double.NaN,
            double.NaN);
    }

    /// <summary>A half plane (or any region) given by its test; used to clip with <see cref="And"/>.</summary>
    public static Shape Hp(Func<double, double, bool> inside) => new(inside, -99, -99, 99, 99, false, double.NaN, double.NaN, double.NaN, double.NaN);
}

/// <summary>How <see cref="Pix.F"/> lights a fill.</summary>
public enum Light
{
    /// <summary>Sphere for an ellipse, bevel for a polygon.</summary>
    Auto,

    /// <summary>A sphere lit from the top left.</summary>
    Sphere,

    /// <summary>A flat face: lighter on its top-left edge, darker on its bottom-right edge.</summary>
    Bevel,

    /// <summary>A horizontal cylinder.</summary>
    CylinderH,

    /// <summary>A vertical cylinder.</summary>
    CylinderV,

    /// <summary>One even tone.</summary>
    Flat,
}

/// <summary>
/// A small pixel-art rasteriser, a port of the mockup's <c>Pix</c> (docs/ui-redesign/v2/shared/sprites.js): shapes are filled with
/// a four-tone ramp lit from the top left, ordered (Bayer 4×4) dithering only where tones meet, optional inner part lines, and a
/// selective outline at the end (the darkest tone of the neighbouring part, softened on the lit side). Pixels written by hex
/// colour have no ramp. Double arithmetic without transcendental functions, so the output is the same on every platform.
/// </summary>
public sealed class Pix
{
    private static readonly int[] Bayer = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5];
    private static readonly (double X, double Y, double Z) LightDir = Normal(-0.55, -0.68, 0.62);

    private readonly Rgba?[] _col;
    private readonly Ramp?[] _ramp;
    private readonly int[] _layer;
    private readonly bool[] _noOutline;
    private int _n;

    /// <summary>An empty sprite of <paramref name="w"/> × <paramref name="h"/> pixels.</summary>
    public Pix(int w, int h)
    {
        W = w;
        H = h;
        _col = new Rgba?[w * h];
        _ramp = new Ramp?[w * h];
        _layer = new int[w * h];
        _noOutline = new bool[w * h];
        Array.Fill(_layer, -1);
    }

    /// <summary>Width.</summary>
    public int W { get; }

    /// <summary>Height.</summary>
    public int H { get; }

    /// <summary>Mixes two colours, <paramref name="t"/> of the way from <paramref name="a"/> to <paramref name="b"/> (rounded half up).</summary>
    public static Rgba Mix(Rgba a, Rgba b, double t)
    {
        static byte Ch(int x, int y, double t) => (byte)Math.Clamp(Math.Floor(x + ((y - x) * t) + 0.5), 0, 255);
        return new Rgba(Ch(a.R, b.R, t), Ch(a.G, b.G, t), Ch(a.B, b.B, t));
    }

    /// <summary>True when the pixel is inside and drawn.</summary>
    public bool Filled(int x, int y) => Ok(x, y) && _col[(y * W) + x] is not null;

    /// <summary>The colour of a drawn pixel (null when empty).</summary>
    public Rgba? At(int x, int y) => Ok(x, y) ? _col[(y * W) + x] : null;

    /// <summary>Sets pixel (x, y) to tone <paramref name="i"/> of <paramref name="r"/>; <paramref name="noOutline"/> keeps the outline off it (sparks).</summary>
    public Pix P(int x, int y, Ramp r, int i = 2, bool noOutline = false)
    {
        Set(x, y, r[i], r, noOutline);
        return this;
    }

    /// <summary>Sets pixel (x, y) to a plain colour (no ramp: its outline is the colour darkened).</summary>
    public Pix P(int x, int y, Rgba c, bool noOutline = false)
    {
        Set(x, y, c, null, noOutline);
        return this;
    }

    /// <summary>Sets every (x, y) pair of <paramref name="pts"/> to tone <paramref name="i"/> of <paramref name="r"/>.</summary>
    public Pix Ps(Ramp r, int i, params int[] pts)
    {
        for (int k = 0; k + 1 < pts.Length; k += 2)
        {
            P(pts[k], pts[k + 1], r, i);
        }

        return this;
    }

    /// <summary>A 1 px line in tone <paramref name="i"/> of <paramref name="r"/> (both ends included).</summary>
    public Pix Ln(int x0, int y0, int x1, int y1, Ramp r, int i, bool noOutline = false)
    {
        int dx = Math.Abs(x1 - x0), dy = -Math.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, e = dx + dy;
        while (true)
        {
            P(x0, y0, r, i, noOutline);
            if (x0 == x1 && y0 == y1)
            {
                break;
            }

            int e2 = 2 * e;
            if (e2 >= dy)
            {
                e += dy;
                x0 += sx;
            }

            if (e2 <= dx)
            {
                e += dx;
                y0 += sy;
            }
        }

        return this;
    }

    /// <summary>Hand-drawn rows: each character of <paramref name="rows"/> is looked up in <paramref name="pal"/> ('.' and unknown are empty).</summary>
    public Pix Map(int x0, int y0, string[] rows, IReadOnlyDictionary<char, (Ramp R, int I)> pal)
    {
        _n++;
        for (int y = 0; y < rows.Length; y++)
        {
            for (int x = 0; x < rows[y].Length; x++)
            {
                if (pal.TryGetValue(rows[y][x], out (Ramp R, int I) v))
                {
                    Set(x0 + x, y0 + y, v.R[v.I], v.R, false);
                }
            }
        }

        return this;
    }

    /// <summary>
    /// Fills <paramref name="s"/> with ramp <paramref name="r"/>. <paramref name="tone"/> fixes one tone (0 shadow … 3 highlight)
    /// instead of lighting; <paramref name="b"/> biases the light; <paramref name="dz"/> is the dither strength; <paramref name="ol"/>
    /// draws an inner line where the fill meets earlier parts (<paramref name="olDown"/>: only on its right and bottom);
    /// <paramref name="g"/> scales the vertical gradient of a bevel; <paramref name="cx"/>…<paramref name="ry"/> override the lit body.
    /// </summary>
    public Pix F(
        Shape s,
        Ramp r,
        Light sh = Light.Auto,
        int? tone = null,
        double b = 0,
        double dz = 0.14,
        bool ol = false,
        bool olDown = false,
        double g = 1,
        double? cx = null,
        double? cy = null,
        double? rx = null,
        double? ry = null,
        int? max = null,
        int? min = null,
        bool noOutline = false,
        double t = 0.5)
    {
        _n++;
        int x0 = Math.Max(0, (int)Math.Floor(s.X0)), y0 = Math.Max(0, (int)Math.Floor(s.Y0));
        int x1 = Math.Min(W - 1, (int)Math.Ceiling(s.X1)), y1 = Math.Min(H - 1, (int)Math.Ceiling(s.Y1));
        Light light = sh != Light.Auto ? sh : s.Ellipse ? Light.Sphere : Light.Bevel;
        double ccx = cx ?? (s.Ellipse ? s.Cx : (s.X0 + s.X1) / 2);
        double ccy = cy ?? (s.Ellipse ? s.Cy : (s.Y0 + s.Y1) / 2);
        double crx = rx ?? (s.Ellipse ? s.Rx : (s.X1 - s.X0) / 2);
        double cry = ry ?? (s.Ellipse ? s.Ry : (s.Y1 - s.Y0) / 2);
        crx = crx == 0 ? 1 : crx;
        cry = cry == 0 ? 1 : cry;
        bool line = ol || olDown;
        var pend = new List<(int X, int Y, Rgba C)>();
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                if (!Ins(s, x, y))
                {
                    continue;
                }

                int tn;
                if (tone is int fixedTone)
                {
                    tn = fixedTone;
                }
                else
                {
                    double tt;
                    if (light == Light.Flat)
                    {
                        tt = t + b;
                    }
                    else if (light == Light.Bevel)
                    {
                        tt = 0.52 + b - (0.22 * g * (((y + 0.5 - s.Y0) / Math.Max(1, s.Y1 - s.Y0)) - 0.5));
                        if (!Ins(s, x - 1, y) || !Ins(s, x, y - 1))
                        {
                            tt += 0.28;
                        }

                        if (!Ins(s, x + 1, y) || !Ins(s, x, y + 1))
                        {
                            tt -= 0.3;
                        }
                    }
                    else
                    {
                        double nx = (x + 0.5 - ccx) / crx, ny = (y + 0.5 - ccy) / cry;
                        nx = light == Light.CylinderH ? 0.25 * nx : nx;
                        ny = light == Light.CylinderV ? 0.25 * ny : ny;
                        double d = (nx * nx) + (ny * ny);
                        if (d > 1)
                        {
                            double sq = Math.Sqrt(d);
                            nx /= sq;
                            ny /= sq;
                            d = 1;
                        }

                        double nz = Math.Sqrt(1 - d);
                        tt = 0.5 + (0.6 * ((nx * LightDir.X) + (ny * LightDir.Y) + (nz * LightDir.Z))) - 0.08 + b;
                    }

                    tt += ((Bayer[((y & 3) * 4) + (x & 3)] / 16.0) - 0.47) * dz;
                    tn = tt < 0.3 ? 0 : tt < 0.6 ? 1 : tt < 0.86 ? 2 : 3;
                    tn = max is int mx && tn > mx ? mx : tn;
                    tn = min is int mn && tn < mn ? mn : tn;
                }

                bool edge = false;
                if (line)
                {
                    foreach ((int ax, int ay) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
                    {
                        if (!Ins(s, x + ax, y + ay) && Filled(x + ax, y + ay) && (!olDown || ay == 1 || ax == 1))
                        {
                            edge = true;
                            break;
                        }
                    }
                }

                pend.Add((x, y, edge ? r[0] : r[1 + tn]));
            }
        }

        foreach ((int x, int y, Rgba c) in pend)
        {
            Set(x, y, c, r, noOutline);
        }

        return this;
    }

    /// <summary>Runs <paramref name="fn"/> for every drawn pixel inside <paramref name="s"/>.</summary>
    public Pix Each(Shape s, Action<int, int> fn)
    {
        for (int y = 0; y < H; y++)
        {
            for (int x = 0; x < W; x++)
            {
                if (Filled(x, y) && s.In(x + 0.5, y + 0.5))
                {
                    fn(x, y);
                }
            }
        }

        return this;
    }

    /// <summary>Recolours a drawn pixel to tone <paramref name="i"/> (0 outline … 4 highlight) of its own ramp.</summary>
    public Pix Tone(int x, int y, int i)
    {
        if (Filled(x, y) && _ramp[(y * W) + x] is { } r)
        {
            _col[(y * W) + x] = r[i];
        }

        return this;
    }

    /// <summary>The selective outline: every empty pixel next to a part takes that part's darkest tone, softer on the lit side.</summary>
    public Pix Outline()
    {
        Rgba?[] src = (Rgba?[])_col.Clone();
        Ramp?[] rm = (Ramp?[])_ramp.Clone();
        int[] ly = (int[])_layer.Clone();
        for (int y = 0; y < H; y++)
        {
            for (int x = 0; x < W; x++)
            {
                int i = (y * W) + x;
                if (src[i] is not null)
                {
                    continue;
                }

                int best = -1, bc = -1;
                bool lit = false;
                foreach ((int dx, int dy, bool l) in new[] { (1, 0, true), (0, 1, true), (-1, 0, false), (0, -1, false) })
                {
                    int ax = x + dx, ay = y + dy;
                    if (!Ok(ax, ay))
                    {
                        continue;
                    }

                    int j = (ay * W) + ax;
                    if (src[j] is null || _noOutline[j])
                    {
                        continue;
                    }

                    if (ly[j] > best)
                    {
                        best = ly[j];
                        lit = l;
                        bc = j;
                    }
                }

                if (bc < 0)
                {
                    continue;
                }

                Ramp? r = rm[bc];
                Rgba c = r is null ? Mix(src[bc]!.Value, new Rgba(0, 0, 0), 0.7) : lit ? Mix(r[0], r[1], 0.38) : r[0];
                _col[i] = c;
                _ramp[i] = r;
                _layer[i] = -2;
            }
        }

        return this;
    }

    /// <summary>Copies the drawn pixels of <paramref name="src"/> with its top left at (<paramref name="ox"/>, <paramref name="oy"/>).</summary>
    public Pix Blit(Pix src, int ox, int oy)
    {
        for (int y = 0; y < src.H; y++)
        {
            for (int x = 0; x < src.W; x++)
            {
                int i = (y * src.W) + x;
                if (src._col[i] is not Rgba c || !Ok(x + ox, y + oy))
                {
                    continue;
                }

                int j = ((y + oy) * W) + x + ox;
                _col[j] = c;
                _ramp[j] = src._ramp[i];
                _layer[j] = 0;
            }
        }

        return this;
    }

    /// <summary>The sprite as a canvas (empty pixels transparent).</summary>
    public Canvas ToCanvas()
    {
        var c = new Canvas(W, H);
        for (int y = 0; y < H; y++)
        {
            for (int x = 0; x < W; x++)
            {
                if (_col[(y * W) + x] is Rgba p)
                {
                    c.Set(x, y, p);
                }
            }
        }

        return c;
    }

    private static (double X, double Y, double Z) Normal(double x, double y, double z)
    {
        double n = Math.Sqrt((x * x) + (y * y) + (z * z));
        return (x / n, y / n, z / n);
    }

    private static bool Ins(Shape s, int x, int y) => s.In(x + 0.5, y + 0.5);

    private bool Ok(int x, int y) => x >= 0 && y >= 0 && x < W && y < H;

    private void Set(int x, int y, Rgba c, Ramp? r, bool noOutline)
    {
        if (!Ok(x, y))
        {
            return;
        }

        int i = (y * W) + x;
        _col[i] = c;
        _ramp[i] = r;
        _layer[i] = _n;
        _noOutline[i] = noOutline;
    }
}
