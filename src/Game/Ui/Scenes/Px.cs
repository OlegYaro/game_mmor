namespace Game.Ui.Scenes;

/// <summary>
/// A sparse pixel canvas of the card scenes (UI v2 wave 4, port of <c>Px</c> in <c>docs/ui-redesign/v2/shared/scenes.js</c>): one
/// palette character per art pixel (see <see cref="ScenePalette"/>; '.' and ' ' are empty), drawn with the same small set of tools
/// as the mockups — rectangles, Bresenham lines with a square brush, polygons sampled at pixel centres, discs, sprites from rows of
/// characters, a four-neighbour outline and the lit rim. Art pixels are integers; a scene is 110 × 55 of them.
/// </summary>
public sealed class Px
{
    private const int Bias = 512;
    private const int Stride = 4096;

    private readonly Dictionary<int, char> _pixels = [];

    /// <summary>The number of set pixels.</summary>
    public int Count => _pixels.Count;

    /// <summary>Every set pixel (x, y, palette character).</summary>
    public IEnumerable<(int X, int Y, char C)> Pixels => _pixels.Select(p => (X(p.Key), Y(p.Key), p.Value));

    /// <summary>Sets one pixel; an empty character ('.', ' ' or '\0') leaves it as it is.</summary>
    public Px Set(int x, int y, char c)
    {
        if (c is not ('.' or ' ' or '\0'))
        {
            _pixels[Key(x, y)] = c;
        }

        return this;
    }

    /// <summary>The character at (x, y), or '\0'.</summary>
    public char Get(int x, int y) => _pixels.TryGetValue(Key(x, y), out char c) ? c : '\0';

    /// <summary>True when (x, y) is set.</summary>
    public bool Has(int x, int y) => _pixels.ContainsKey(Key(x, y));

    /// <summary>A filled rectangle.</summary>
    public Px Rect(int x, int y, int w, int h, char c)
    {
        for (int j = 0; j < h; j++)
        {
            for (int i = 0; i < w; i++)
            {
                Set(x + i, y + j, c);
            }
        }

        return this;
    }

    /// <summary>A Bresenham line with a <paramref name="t"/> × <paramref name="t"/> brush.</summary>
    public Px Line(int x0, int y0, int x1, int y1, char c, int t = 1)
    {
        int dx = Math.Abs(x1 - x0);
        int dy = -Math.Abs(y1 - y0);
        int sx = x0 < x1 ? 1 : -1;
        int sy = y0 < y1 ? 1 : -1;
        int e = dx + dy;
        while (true)
        {
            Rect(x0, y0, t, t, c);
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

    /// <summary>Lines through the points in turn.</summary>
    public Px Path(int[][] points, char c, int t = 1)
    {
        for (int i = 0; i + 1 < points.Length; i++)
        {
            Line(points[i][0], points[i][1], points[i + 1][0], points[i + 1][1], c, t);
        }

        return this;
    }

    /// <summary>A polygon filled at the pixel centres (even-odd).</summary>
    public Px Poly(double[][] points, char c)
    {
        double minY = points.Min(p => p[1]);
        double maxY = points.Max(p => p[1]);
        var xs = new List<double>();
        for (int y = (int)Math.Floor(minY); y <= (int)Math.Ceiling(maxY); y++)
        {
            double cy = y + 0.5;
            xs.Clear();
            for (int i = 0, j = points.Length - 1; i < points.Length; j = i++)
            {
                double[] a = points[i];
                double[] b = points[j];
                if ((a[1] > cy) != (b[1] > cy))
                {
                    xs.Add(a[0] + ((cy - a[1]) * (b[0] - a[0]) / (b[1] - a[1])));
                }
            }

            xs.Sort();
            for (int k = 0; k + 1 < xs.Count; k += 2)
            {
                for (int x = (int)Math.Ceiling(xs[k] - 0.5); x + 0.5 < xs[k + 1]; x++)
                {
                    Set(x, y, c);
                }
            }
        }

        return this;
    }

    /// <summary>A disc of radius <paramref name="r"/> around (cx, cy), pixel centres inside.</summary>
    public Px Disc(double cx, double cy, double r, char c)
    {
        for (int y = (int)Math.Floor(cy - r); y <= (int)Math.Ceiling(cy + r); y++)
        {
            for (int x = (int)Math.Floor(cx - r); x <= (int)Math.Ceiling(cx + r); x++)
            {
                double ox = x + 0.5 - cx;
                double oy = y + 0.5 - cy;
                if ((ox * ox) + (oy * oy) <= r * r)
                {
                    Set(x, y, c);
                }
            }
        }

        return this;
    }

    /// <summary>A sprite from rows of characters; <paramref name="flip"/> mirrors it, <paramref name="map"/> renames characters.</summary>
    public Px Spr(string[] rows, int x, int y, bool flip = false, IReadOnlyDictionary<char, char>? map = null)
    {
        int w = rows.Max(r => r.Length);
        for (int j = 0; j < rows.Length; j++)
        {
            for (int i = 0; i < rows[j].Length; i++)
            {
                char c = rows[j][i];
                if (map is not null && map.TryGetValue(c, out char mapped))
                {
                    c = mapped;
                }

                Set(flip ? x + w - 1 - i : x + i, y + j, c);
            }
        }

        return this;
    }

    /// <summary>A four-neighbour outline of <paramref name="c"/> around every other pixel (<paramref name="noBottom"/>: none below).</summary>
    public Px Outline(char c = 'K', bool noBottom = false)
    {
        var add = new List<(int, int)>();
        foreach ((int x, int y, char ch) in Pixels.ToArray())
        {
            if (ch == c)
            {
                continue;
            }

            Try(x + 1, y);
            Try(x - 1, y);
            if (!noBottom)
            {
                Try(x, y + 1);
            }

            Try(x, y - 1);
        }

        foreach ((int x, int y) in add)
        {
            Set(x, y, c);
        }

        return this;

        void Try(int x, int y)
        {
            if (!Has(x, y))
            {
                add.Add((x, y));
            }
        }
    }

    /// <summary>Copies every pixel of <paramref name="other"/> over this canvas.</summary>
    public Px Add(Px other)
    {
        foreach ((int x, int y, char c) in other.Pixels)
        {
            Set(x, y, c);
        }

        return this;
    }

    /// <summary>The first non-outline pixel of every row from the <paramref name="right"/> or left side, painted <paramref name="c"/>.</summary>
    public Px Rim(bool right, char c)
    {
        var rows = new SortedDictionary<int, List<(int X, char C)>>();
        foreach ((int x, int y, char ch) in Pixels)
        {
            if (!rows.TryGetValue(y, out List<(int X, char C)>? row))
            {
                row = [];
                rows[y] = row;
            }

            row.Add((x, ch));
        }

        var rim = new Px();
        foreach ((int y, List<(int X, char C)> row) in rows)
        {
            foreach ((int x, char ch) in right ? row.OrderByDescending(r => r.X) : row.OrderBy(r => r.X))
            {
                if (ch != 'K')
                {
                    rim.Set(x, y, c);
                    break;
                }
            }
        }

        return rim;
    }

    /// <summary>A copy moved by (dx, dy); with <paramref name="flipWidth"/> &gt; 0 mirrored inside that width first.</summary>
    public Px Move(int dx, int dy, int flipWidth = 0)
    {
        var moved = new Px();
        foreach ((int x, int y, char c) in Pixels)
        {
            moved.Set((flipWidth > 0 ? flipWidth - 1 - x : x) + dx, y + dy, c);
        }

        return moved;
    }

    /// <summary>A new copy.</summary>
    public Px Copy() => new Px().Add(this);

    private static int Key(int x, int y) => ((y + Bias) * Stride) + x + Bias;

    private static int X(int key) => (key % Stride) - Bias;

    private static int Y(int key) => (key / Stride) - Bias;
}
