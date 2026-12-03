using Game.Ui.Kit;
using Godot;

namespace Game.Ui.Scenes;

/// <summary>
/// The looped pixel scene of a card (UI v2 wave 4, CONTROLS §4.1 and §5, FINAL-SPEC §5.5): a <see cref="SceneArt"/> scene drawn at a
/// whole multiple of its 110 × 55 art pixels (4 in the 440 × 220 card), centred and cut to the control. Every layer of pixels and
/// every gradient is baked once into a texture (pixel layers at one texel per art pixel, drawn with nearest filtering; gradients at
/// the screen's resolution); a frame only moves and fades those textures, so a scene costs a few dozen draw calls. The palette is the
/// active style's (<see cref="ScenePalette"/>): a style switch rebuilds the textures. The scene stays still while the control is
/// hidden; <see cref="Freeze"/> holds one moment (screenshots).
/// </summary>
public partial class SceneView : Control
{
    // Art pixel to texel of a baked gradient: gradients are drawn smooth at the card's scale.
    private const int GradientScale = 4;

    private static readonly Dictionary<string, GroupNode> _cache = new(StringComparer.Ordinal);
    private static UiStyleId? _cacheStyle;

    private GroupNode? _root;
    private ScenePalette? _palette;
    private string _key = string.Empty;
    private double _time;
    private double? _frozen;

    /// <summary>The scene shown («forge», «mill»…).</summary>
    public string SceneId { get; private set; } = string.Empty;

    /// <summary>The state shown («sword», «idle»…).</summary>
    public string State { get; private set; } = string.Empty;

    /// <summary>A building site's progress (0–100) when the scene is <c>construct</c>.</summary>
    public int Progress { get; private set; }

    /// <summary>Godot needs a parameterless constructor.</summary>
    public SceneView()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ClipContents = true;
        TextureFilter = TextureFilterEnum.Nearest;
    }

    public override void _EnterTree() => UiTheme.StyleChanged += OnStyleChanged;

    public override void _ExitTree() => UiTheme.StyleChanged -= OnStyleChanged;

    /// <summary>Shows scene <paramref name="id"/> in <paramref name="state"/> (a site at <paramref name="progress"/> percent, in steps of 5).</summary>
    public void Show(string id, string state, int progress = 0)
    {
        int step = Math.Clamp(progress, 0, 100) / 5 * 5;
        string key = id + "/" + state + "/" + step.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (key == _key && _root is not null)
        {
            return;
        }

        SceneId = id;
        State = state;
        Progress = step;
        _key = key;
        _root = null;
        QueueRedraw();
    }

    /// <summary>Holds the scene at <paramref name="seconds"/> of its loops (null: runs again).</summary>
    public void Freeze(double? seconds)
    {
        _frozen = seconds;
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || _frozen is not null)
        {
            return;
        }

        _time += delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_key.Length == 0)
        {
            return;
        }

        if (_root is null || _palette is null)
        {
            Load();
        }

        // A whole multiple of the art pixel, the scene centred and cut (the mockups' xMidYMid slice).
        float scale = Math.Max(1, MathF.Floor(Math.Max(Size.X / SceneArt.Width, Size.Y / SceneArt.Height) + 0.01f));
        var origin = new Vector2(MathF.Round((Size.X - (SceneArt.Width * scale)) / 2), MathF.Round((Size.Y - (SceneArt.Height * scale)) / 2));
        DrawRect(new Rect2(Vector2.Zero, Size), _palette!.Of('o'));
        var draw = new Drawing(this, _palette, _frozen ?? _time, scale, origin);
        draw.Group(_root!, 0, 0, false, 1f, null);
        DrawSetTransformMatrix(Transform2D.Identity);
    }

    private void OnStyleChanged()
    {
        _root = null;
        _palette = null;
        QueueRedraw();
    }

    private void Load()
    {
        _palette = ScenePalette.Active();
        if (_cacheStyle != UiTheme.Style)
        {
            _cache.Clear();
            _cacheStyle = UiTheme.Style;
        }

        if (!_cache.TryGetValue(_key, out GroupNode? root))
        {
            root = SceneArt.Build(SceneId, State, Progress);
            _cache[_key] = root;
        }

        _root = root;
    }

    // One pass of drawing: the time, the scale and the palette, and the group walk.
    private readonly struct Drawing(SceneView view, ScenePalette palette, double time, float scale, Vector2 origin)
    {
        // Draws group `g` whose origin is at art (x, y) of the scene, mirrored when `flip`, at `alpha`, cut above `clip`.
        public void Group(GroupNode g, float x, float y, bool flip, float alpha, int? clip)
        {
            float a = alpha * g.Opacity;
            float gx = x + ((flip ? -1 : 1) * g.X);
            float gy = y + g.Y;
            bool f = flip ^ g.FlipX;
            int? c = g.ClipTop ?? clip;
            if (g.Motion is { } motion)
            {
                double elapsed = time - g.Delay;
                double progress = elapsed < 0 ? 0 : (elapsed % g.Seconds) / g.Seconds;
                MotionState m = motion.At(progress);
                a *= m.Opacity;
                gx += (f ? -1 : 1) * m.Dx;
                gy += m.Dy;
            }

            if (a <= 0.004f)
            {
                return;
            }

            if (g.CycleSeconds > 0 && g.Children.Count > 0)
            {
                double phase = (time - g.CycleDelay) / g.CycleSeconds;
                phase -= Math.Floor(phase);
                int index = Math.Clamp((int)Math.Floor(phase * g.Children.Count), 0, g.Children.Count - 1);
                Node(g.Children[index], gx, gy, f, a, c);
                return;
            }

            foreach (SceneNode child in g.Children)
            {
                Node(child, gx, gy, f, a, c);
            }
        }

        private void Node(SceneNode node, float x, float y, bool flip, float alpha, int? clip)
        {
            switch (node)
            {
                case GroupNode group:
                    Group(group, x, y, flip, alpha, clip);
                    break;
                case PixelNode pixels:
                    Pixels(pixels, x, y, flip, alpha, clip);
                    break;
                case FillNode fill:
                    Fill(fill, x, y, flip, alpha);
                    break;
            }
        }

        private void Pixels(PixelNode node, float x, float y, bool flip, float alpha, int? clip)
        {
            if (node.Baked.Texture is null)
            {
                node.Baked = BakePixels(node.Pixels, palette);
            }

            (ImageTexture? texture, int bx, int by, int w, int h) = node.Baked;
            if (texture is null)
            {
                return;
            }

            // The box in scene art pixels (a mirrored layer runs left from its origin).
            float left = flip ? x - bx - w : x + bx;
            float top = y + by;
            var src = new Rect2(0, 0, w, h);
            if (clip is int cut && top < cut)
            {
                float hidden = Math.Min(h, cut - top);
                if (hidden >= h)
                {
                    return;
                }

                src = new Rect2(0, hidden, w, h - hidden);
                top += hidden;
            }

            var dest = new Rect2(origin.X + (left * scale), origin.Y + (top * scale), w * scale, src.Size.Y * scale);
            Color modulate = Colors.White with { A = alpha };
            if (flip)
            {
                // Mirror the texture: a negative width draws it right to left.
                dest = new Rect2(dest.Position.X + dest.Size.X, dest.Position.Y, -dest.Size.X, dest.Size.Y);
            }

            view.DrawTextureRectRegion(texture, dest, src, modulate);
        }

        private void Fill(FillNode node, float x, float y, bool flip, float alpha)
        {
            if (node.Baked.Texture is null)
            {
                node.Baked = BakeFill(node, palette);
            }

            (ImageTexture? texture, int bx, int by, int w, int h) = node.Baked;
            if (texture is null)
            {
                return;
            }

            float left = flip ? x - bx - w : x + bx;
            var dest = new Rect2(origin.X + (left * scale), origin.Y + ((y + by) * scale), w * scale, h * scale);
            view.DrawTextureRect(texture, dest, false, Colors.White with { A = alpha });
        }
    }

    // A layer of pixels as a texture of its bounding box, one texel per art pixel.
    private static (ImageTexture?, int, int, int, int) BakePixels(Px pixels, ScenePalette palette)
    {
        if (pixels.Count == 0)
        {
            return (null, 0, 0, 0, 0);
        }

        int minX = int.MaxValue;
        int minY = int.MaxValue;
        int maxX = int.MinValue;
        int maxY = int.MinValue;
        foreach ((int x, int y, char _) in pixels.Pixels)
        {
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }

        int w = maxX - minX + 1;
        int h = maxY - minY + 1;
        byte[] data = new byte[w * h * 4];
        foreach ((int x, int y, char c) in pixels.Pixels)
        {
            Color color = palette.Of(c);
            int at = (((y - minY) * w) + (x - minX)) * 4;
            data[at] = (byte)color.R8;
            data[at + 1] = (byte)color.G8;
            data[at + 2] = (byte)color.B8;
            data[at + 3] = (byte)color.A8;
        }

        Image image = Image.CreateFromData(w, h, false, Image.Format.Rgba8, data);
        return (ImageTexture.CreateFromImage(image), minX, minY, w, h);
    }

    // A gradient poured into its shape, baked at GradientScale texels per art pixel.
    private static (ImageTexture?, int, int, int, int) BakeFill(FillNode node, ScenePalette palette)
    {
        double minX = node.Shape.Min(p => p[0]);
        double minY = node.Shape.Min(p => p[1]);
        double maxX = node.Shape.Max(p => p[0]);
        double maxY = node.Shape.Max(p => p[1]);
        int bx = (int)Math.Floor(minX);
        int by = (int)Math.Floor(minY);
        int w = (int)Math.Ceiling(maxX) - bx;
        int h = (int)Math.Ceiling(maxY) - by;
        if (w <= 0 || h <= 0)
        {
            return (null, 0, 0, 0, 0);
        }

        int tw = w * GradientScale;
        int th = h * GradientScale;
        byte[] data = new byte[tw * th * 4];
        Paint paint = node.Paint;
        var stops = paint.Stops.Select(s => (s.At, Color: palette.Named(s.Color) with { A = (float)s.Alpha })).ToArray();
        bool rect = node.Shape.Length == 4 && node.Shape[0][1] == node.Shape[1][1] && node.Shape[1][0] == node.Shape[2][0]
            && node.Shape[2][1] == node.Shape[3][1] && node.Shape[0][0] == node.Shape[3][0];
        for (int ty = 0; ty < th; ty++)
        {
            double y = by + ((ty + 0.5) / GradientScale);
            for (int tx = 0; tx < tw; tx++)
            {
                double x = bx + ((tx + 0.5) / GradientScale);
                if ((rect && (x < minX || x > maxX || y < minY || y > maxY)) || (!rect && !Inside(node.Shape, x, y)))
                {
                    continue;
                }

                Color color = At(stops, Offset(paint, x, y));
                int at = ((ty * tw) + tx) * 4;
                data[at] = (byte)color.R8;
                data[at + 1] = (byte)color.G8;
                data[at + 2] = (byte)color.B8;
                data[at + 3] = (byte)color.A8;
            }
        }

        Image image = Image.CreateFromData(tw, th, false, Image.Format.Rgba8, data);
        return (ImageTexture.CreateFromImage(image), bx, by, w, h);
    }

    // Where (x, y) falls along the gradient, 0 to 1 (beyond the ends the end colours spread).
    private static double Offset(Paint paint, double x, double y)
    {
        if (paint.Kind == PaintKind.Linear)
        {
            double dx = paint.X2 - paint.X1;
            double dy = paint.Y2 - paint.Y1;
            double length = (dx * dx) + (dy * dy);
            return length <= 0 ? 0 : Math.Clamp((((x - paint.X1) * dx) + ((y - paint.Y1) * dy)) / length, 0, 1);
        }

        double rx = paint.R * paint.Sx;
        double ry = paint.R * paint.Sy;
        double ox = (x - paint.X1) / rx;
        double oy = (y - paint.Y1) / ry;
        return Math.Clamp(Math.Sqrt((ox * ox) + (oy * oy)), 0, 1);
    }

    private static Color At((double At, Color Color)[] stops, double t)
    {
        if (t <= stops[0].At)
        {
            return stops[0].Color;
        }

        for (int i = 0; i + 1 < stops.Length; i++)
        {
            if (t <= stops[i + 1].At)
            {
                double span = Math.Max(1e-9, stops[i + 1].At - stops[i].At);
                return stops[i].Color.Lerp(stops[i + 1].Color, (float)((t - stops[i].At) / span));
            }
        }

        return stops[^1].Color;
    }

    // Even-odd point-in-polygon.
    private static bool Inside(double[][] poly, double x, double y)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            if ((poly[i][1] > y) != (poly[j][1] > y) && x < poly[i][0] + ((y - poly[i][1]) * (poly[j][0] - poly[i][0]) / (poly[j][1] - poly[i][1])))
            {
                inside = !inside;
            }
        }

        return inside;
    }
}
