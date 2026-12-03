using Godot;

namespace Game.Ui.Kit;

/// <summary>
/// Drawing helpers of the HUD's small parts (UI v2 wave 3, FINAL-SPEC §5): rounded fills and rings, a vertical gradient, the «not
/// enough» hatching, pills, diamonds and text placed by its box — all in code from the active style's tokens, so the bar, the dock and
/// the tags stay pixel-sharp at every interface scale and follow a style switch on the next redraw. <see cref="Hud"/> names the
/// <c>colors.hud.*</c> tokens of the style in use.
/// </summary>
public static class HudDraw
{
    // Points per rounded corner (radii here are 2 to 8 pixels: four segments are smooth).
    private const int CornerSteps = 4;

    /// <summary>A filled rectangle with rounded corners.</summary>
    public static void Round(CanvasItem item, Rect2 box, Color color, float radius)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (box.Size.X <= 0 || box.Size.Y <= 0 || color.A <= 0)
        {
            return;
        }

        Vector2[] points = Outline(box, radius);
        item.DrawColoredPolygon(points, color);
    }

    /// <summary>A rectangle filled top to bottom from <paramref name="top"/> to <paramref name="bottom"/>.</summary>
    public static void Gradient(CanvasItem item, Rect2 box, Color top, Color bottom, float radius)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (box.Size.X <= 0 || box.Size.Y <= 0)
        {
            return;
        }

        Vector2[] points = Outline(box, radius);
        var colors = new Color[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            colors[i] = top.Lerp(bottom, (points[i].Y - box.Position.Y) / box.Size.Y);
        }

        item.DrawPolygon(points, colors);
    }

    /// <summary>A one-pixel ring just inside the rectangle (the CSS <c>inset 0 0 0 1px</c>).</summary>
    public static void Ring(CanvasItem item, Rect2 box, Color color, float radius, float width = 1f)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (box.Size.X <= width * 2 || box.Size.Y <= width * 2 || color.A <= 0)
        {
            return;
        }

        Rect2 inner = box.Grow(-width / 2);
        Vector2[] points = Outline(inner, Math.Max(0, radius - (width / 2)));
        var closed = new Vector2[points.Length + 1];
        points.CopyTo(closed, 0);
        closed[^1] = points[0];
        item.DrawPolyline(closed, color, width, antialiased: true);
    }

    /// <summary>
    /// The «not enough» fill (FINAL-SPEC §4.1 <c>--hud-bad-hatch</c>): <paramref name="back"/> crossed by stripes of
    /// <paramref name="stripe"/> every <paramref name="step"/> pixels, falling to the right (−45°) or rising (<paramref name="rising"/>, 135°).
    /// </summary>
    public static void Hatch(CanvasItem item, Rect2 box, Color stripe, Color back, float radius, float step = 3f, bool rising = false)
    {
        ArgumentNullException.ThrowIfNull(item);
        Round(item, box, back, radius);
        float w = box.Size.X;
        float h = box.Size.Y;
        for (float c = step; c < w + h; c += step * 2)
        {
            // The stripe x + y = c (falling) or x − y = c − h (rising), cut to the box.
            Vector2 a = rising ? new Vector2(c - h, 0) : new Vector2(c, 0);
            Vector2 b = rising ? new Vector2(c, h) : new Vector2(c - h, h);
            if (Clip(ref a, ref b, w, h))
            {
                item.DrawLine(box.Position + a, box.Position + b, stripe, step, antialiased: true);
            }
        }
    }

    /// <summary>A pill (radius half its height) with an optional ring around it (the badge's ring of FINAL-SPEC §5.2).</summary>
    public static void Pill(CanvasItem item, Rect2 box, Color fill, Color ring, float ringWidth)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (ringWidth > 0)
        {
            Round(item, box.Grow(ringWidth), ring, (box.Size.Y / 2) + ringWidth);
        }

        Round(item, box, fill, box.Size.Y / 2);
    }

    /// <summary>A square diamond of half-diagonal <paramref name="half"/> (the HUD's attention mark).</summary>
    public static void Diamond(CanvasItem item, Vector2 centre, float half, Color color)
    {
        ArgumentNullException.ThrowIfNull(item);
        item.DrawColoredPolygon([centre + new Vector2(0, -half), centre + new Vector2(half, 0), centre + new Vector2(0, half), centre + new Vector2(-half, 0)], color);
    }

    /// <summary>The width of <paramref name="text"/> in <paramref name="font"/> at <paramref name="size"/>.</summary>
    public static float Width(Font? font, int size, string text) =>
        font is null || text.Length == 0 ? 0 : font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;

    /// <summary>Draws <paramref name="text"/> from <paramref name="left"/>, centred on the line <paramref name="middle"/>; returns its width.</summary>
    public static float Text(CanvasItem item, Font? font, int size, string text, float left, float middle, Color color)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (font is null || text.Length == 0)
        {
            return 0;
        }

        float baseline = MathF.Round(middle + ((font.GetAscent(size) - font.GetDescent(size)) / 2));
        item.DrawString(font, new Vector2(MathF.Round(left), baseline), text, HorizontalAlignment.Left, -1, size, color);
        return Width(font, size, text);
    }

    /// <summary>Draws <paramref name="text"/> centred in <paramref name="box"/>.</summary>
    public static void CenteredText(CanvasItem item, Font font, int size, string text, Rect2 box, Color color)
    {
        ArgumentNullException.ThrowIfNull(font);
        float width = Width(font, size, text);
        Text(item, font, size, text, box.Position.X + ((box.Size.X - width) / 2), box.Position.Y + (box.Size.Y / 2), color);
    }

    // The outline of a rounded rectangle, clockwise from the top left corner's end.
    private static Vector2[] Outline(Rect2 box, float radius)
    {
        float r = Math.Clamp(radius, 0, Math.Min(box.Size.X, box.Size.Y) / 2);
        if (r < 0.5f)
        {
            return [box.Position, new Vector2(box.End.X, box.Position.Y), box.End, new Vector2(box.Position.X, box.End.Y)];
        }

        var points = new List<Vector2>(4 * (CornerSteps + 1));
        Vector2[] centres =
        [
            new(box.End.X - r, box.Position.Y + r), new(box.End.X - r, box.End.Y - r),
            new(box.Position.X + r, box.End.Y - r), new(box.Position.X + r, box.Position.Y + r),
        ];
        for (int corner = 0; corner < 4; corner++)
        {
            float start = (-Mathf.Pi / 2) + (corner * Mathf.Pi / 2);
            for (int s = 0; s <= CornerSteps; s++)
            {
                float a = start + (s * Mathf.Pi / 2 / CornerSteps);
                Vector2 point = centres[corner] + new Vector2(MathF.Cos(a) * r, MathF.Sin(a) * r);

                // A full pill makes the end of one corner the start of the next: a repeated point breaks the triangulation.
                if (points.Count == 0 || points[^1].DistanceSquaredTo(point) > 0.01f)
                {
                    points.Add(point);
                }
            }
        }

        if (points.Count > 1 && points[^1].DistanceSquaredTo(points[0]) <= 0.01f)
        {
            points.RemoveAt(points.Count - 1);
        }

        return [.. points];
    }

    // Cuts the segment a–b to the box 0..w × 0..h (Liang–Barsky); false when nothing is left.
    private static bool Clip(ref Vector2 a, ref Vector2 b, float w, float h)
    {
        float t0 = 0;
        float t1 = 1;
        Vector2 d = b - a;
        float[] p = [-d.X, d.X, -d.Y, d.Y];
        float[] q = [a.X, w - a.X, a.Y, h - a.Y];
        for (int i = 0; i < 4; i++)
        {
            if (Math.Abs(p[i]) < 1e-6f)
            {
                if (q[i] < 0)
                {
                    return false;
                }

                continue;
            }

            float t = q[i] / p[i];
            if (p[i] < 0)
            {
                t0 = Math.Max(t0, t);
            }
            else
            {
                t1 = Math.Min(t1, t);
            }
        }

        if (t0 >= t1)
        {
            return false;
        }

        Vector2 start = a + (d * t0);
        b = a + (d * t1);
        a = start;
        return true;
    }

    /// <summary>The HUD's colour tokens of the style in use (<c>colors.hud.*</c>, FINAL-SPEC §4.1).</summary>
    public static class Hud
    {
        private static HudColors C => ThemeConfig.Active.Colors.Hud;

        /// <summary>The bar's background (top of its gradient).</summary>
        public static Color Bg => Tok.Of(C.Bg);

        /// <summary>The bar's background (bottom).</summary>
        public static Color BgEnd => Tok.Of(C.BgEnd);

        /// <summary>The bottom edge of the bar, the dock's frame.</summary>
        public static Color Edge => Tok.Of(C.Edge);

        /// <summary>Hairlines and separators.</summary>
        public static Color Line => Tok.Of(C.Line);

        /// <summary>The ring of a hovered button.</summary>
        public static Color LineStrong => Tok.Of(C.LineStrong);

        /// <summary>Text.</summary>
        public static Color Text => Tok.Of(C.Text);

        /// <summary>Captions.</summary>
        public static Color Muted => Tok.Of(C.Muted);

        /// <summary>The accent (the active hub, «enough»).</summary>
        public static Color Accent => Tok.Of(C.Accent);

        /// <summary>The light end of the accent fill.</summary>
        public static Color AccentLight => Tok.Of(C.AccentLight);

        /// <summary>Text on the accent fill.</summary>
        public static Color AccentInk => Tok.Of(C.AccentInk);

        /// <summary>The tint of the chosen thing and of «enough».</summary>
        public static Color AccentTint => Tok.Of(C.AccentTint);

        /// <summary>Rising.</summary>
        public static Color Good => Tok.Of(C.Good);

        /// <summary>Attention.</summary>
        public static Color Warn => Tok.Of(C.Warn);

        /// <summary>Falling, missing.</summary>
        public static Color Bad => Tok.Of(C.Bad);

        /// <summary>The sunken well (the speed switch, mini bars).</summary>
        public static Color Well => Tok.Of(C.Well);

        /// <summary>The fill under the pointer.</summary>
        public static Color Hover => Tok.Of(C.Hover);

        /// <summary>The fill of a resting button.</summary>
        public static Color Button => Tok.Of(C.Button);

        /// <summary>The key cap's fill.</summary>
        public static Color KeyBg => Tok.Of(C.KeyBg);

        /// <summary>The key cap's line.</summary>
        public static Color KeyLine => Tok.Of(C.KeyLine);

        /// <summary>The key cap's letter.</summary>
        public static Color KeyText => Tok.Of(C.KeyText);

        /// <summary>The attention badge («!»).</summary>
        public static Color Badge => Tok.Of(C.Badge);

        /// <summary>Text on the attention badge.</summary>
        public static Color BadgeText => Tok.Of(C.BadgeText);

        /// <summary>The ring around a badge.</summary>
        public static Color BadgeRing => Tok.Of(C.BadgeRing);

        /// <summary>The information badge («17 ч»).</summary>
        public static Color BadgeInfo => Tok.Of(C.BadgeInfo);

        /// <summary>Text on the information badge.</summary>
        public static Color BadgeInfoText => Tok.Of(C.BadgeInfoText);
    }
}
