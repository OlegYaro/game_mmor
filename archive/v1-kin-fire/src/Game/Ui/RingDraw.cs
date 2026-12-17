using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The drawing of the rings at the cursor (UI v2 wave 6, FINAL-SPEC §5.7, mockup 09): round medallions on the HUD's surface with a
/// hairline rim (the accent rim and a soft glow when pointed at, dimmed when the choice is not possible), the picture inside at a whole
/// multiple of 16, a caption pill under it with the key's cap, and the round centre. In code from the active style's HUD tokens, so the
/// rings read the same over the light grass and the dark night in both styles.
/// </summary>
public static class RingDraw
{
    private const int Steps = 48;

    /// <summary>The diameter of a medallion of a ring (FINAL-SPEC §5.7: 76).</summary>
    public static int MedallionSize => Tok.IconXl + Tok.SpaceM;

    /// <summary>The radius of the ring of medallions (FINAL-SPEC §5.7: 150).</summary>
    public static int Radius => (Tok.IconXl * 2) + Tok.SpaceXl;

    /// <summary>The diameter of the ring's centre (FINAL-SPEC §5.7: 132).</summary>
    public static int CentreSize => (Tok.IconXl * 2) + Tok.SpaceXs;

    /// <summary>A medallion at <paramref name="centre"/> with <paramref name="picture"/> (a texture, drawn at 48) inside.</summary>
    public static void Medallion(CanvasItem item, Vector2 centre, float radius, Texture2D? picture, bool lit, bool enabled, bool warn = false)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (lit)
        {
            item.DrawCircle(centre, radius + Tok.SpaceS, HudDraw.Hud.Accent with { A = 0.18f });
            item.DrawCircle(centre, radius + Tok.SpaceXs, HudDraw.Hud.Accent with { A = 0.22f });
        }

        item.DrawCircle(centre, radius, HudDraw.Hud.Bg);
        item.DrawCircle(centre, radius - Tok.SpaceXs, lit ? HudDraw.Hud.AccentTint : HudDraw.Hud.Well);
        Color rim = !enabled ? HudDraw.Hud.Line : warn ? HudDraw.Hud.Bad : lit ? HudDraw.Hud.AccentLight : HudDraw.Hud.Accent with { A = 0.7f };
        item.DrawArc(centre, radius - 1, 0, Mathf.Tau, Steps, rim, lit ? 2.5f : 1.5f, true);
        item.DrawArc(centre, radius - Tok.SpaceXs - 1, 0, Mathf.Tau, Steps, HudDraw.Hud.Line, 1f, true);
        if (picture is null)
        {
            return;
        }

        Vector2 size = picture.GetSize();
        float scale = Math.Max(1, MathF.Floor(Tok.IconL / Math.Max(size.X, size.Y)));
        if (Math.Max(size.X, size.Y) > Tok.IconL)
        {
            scale = Tok.IconL / Math.Max(size.X, size.Y);
        }

        Vector2 shown = size * scale;
        item.DrawTextureRect(picture, new Rect2((centre - (shown / 2)).Round(), shown), false, enabled ? Colors.White : Colors.White with { A = 0.45f });
    }

    /// <summary>The caption pill of a medallion, its top at <paramref name="top"/> (centre x), with the key's cap at its right.</summary>
    public static Rect2 Caption(CanvasItem item, Vector2 top, string text, string key, bool lit, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(item);
        Font? font = UiTheme.FontOf(Tok.Strong);
        Font? keyFont = UiTheme.FontOf(Tok.KeyCap);
        int size = Tok.Caption.Size + 1;
        float textWidth = HudDraw.Width(font, size, text);
        float keyWidth = key.Length > 0 ? Math.Max(Tok.KeyCapSize, HudDraw.Width(keyFont, Tok.KeyCap.Size, key) + Tok.SpaceS) : 0;
        float height = Tok.SpaceXl + 2;
        float width = textWidth + (key.Length > 0 ? keyWidth + Tok.SpaceS : 0) + (2 * Tok.SpaceS);
        var box = new Rect2(MathF.Round(top.X - (width / 2)), MathF.Round(top.Y), MathF.Round(width), height);
        HudDraw.Round(item, box, lit ? HudDraw.Hud.Accent : HudDraw.Hud.Bg, 3);
        HudDraw.Ring(item, box, lit ? HudDraw.Hud.AccentLight : HudDraw.Hud.Line, 3);
        Color ink = lit ? HudDraw.Hud.AccentInk : enabled ? HudDraw.Hud.Text : HudDraw.Hud.Muted;
        float x = box.Position.X + Tok.SpaceS;
        float middle = box.Position.Y + (height / 2);
        HudDraw.Text(item, font, size, text, x, middle, ink);
        if (key.Length > 0)
        {
            var cap = new Rect2(MathF.Round(box.End.X - Tok.SpaceS - keyWidth), MathF.Round(middle - (Tok.KeyCapSize / 2f)), MathF.Round(keyWidth), Tok.KeyCapSize);
            HudDraw.Round(item, cap, lit ? HudDraw.Hud.AccentInk with { A = 0.25f } : HudDraw.Hud.KeyBg, 2);
            HudDraw.Ring(item, cap, lit ? HudDraw.Hud.AccentInk with { A = 0.35f } : HudDraw.Hud.KeyLine, 2);
            if (keyFont is not null)
            {
                HudDraw.CenteredText(item, keyFont, Tok.KeyCap.Size, key, cap, lit ? HudDraw.Hud.AccentInk : HudDraw.Hud.KeyText);
            }
        }

        return box;
    }

    /// <summary>The round centre of a ring: the surface, a rim, and up to three lines of text (the first big).</summary>
    public static void Hub(CanvasItem item, Vector2 centre, float radius, string big, string small, string strong)
    {
        ArgumentNullException.ThrowIfNull(item);
        item.DrawCircle(centre, radius + Tok.SpaceXs, HudDraw.Hud.Accent with { A = 0.12f });
        item.DrawCircle(centre, radius, HudDraw.Hud.Bg);
        item.DrawArc(centre, radius - 1, 0, Mathf.Tau, Steps * 2, HudDraw.Hud.Accent with { A = 0.8f }, 2f, true);
        item.DrawArc(centre, radius - Tok.SpaceS, 0, Mathf.Tau, Steps * 2, HudDraw.Hud.Line, 1f, true);
        Font? title = UiTheme.FontOf(Tok.Subtitle);
        Font? body = UiTheme.FontOf(Tok.Caption);
        Font? bold = UiTheme.FontOf(Tok.Strong);
        float y = centre.Y - Tok.SpaceL;
        if (title is not null && big.Length > 0)
        {
            HudDraw.CenteredText(item, title, Tok.Subtitle.Size, big, new Rect2(centre.X - radius, y - Tok.SpaceM, radius * 2, Tok.SpaceXl), HudDraw.Hud.AccentLight);
        }

        y += Tok.SpaceXl;
        if (body is not null && small.Length > 0)
        {
            HudDraw.CenteredText(item, body, Tok.Caption.Size, small, new Rect2(centre.X - radius, y - Tok.SpaceS, radius * 2, Tok.SpaceL), HudDraw.Hud.Muted);
        }

        y += Tok.SpaceL + Tok.SpaceXs;
        if (bold is not null && strong.Length > 0)
        {
            HudDraw.CenteredText(item, bold, Tok.Strong.Size, strong, new Rect2(centre.X - radius, y - Tok.SpaceS, radius * 2, Tok.SpaceL), HudDraw.Hud.Text);
        }
    }

    /// <summary>The pointed sector behind a medallion: a soft wedge from the centre's rim to beyond the medallion.</summary>
    public static void Sector(CanvasItem item, Vector2 centre, float angle, float halfWidth, float inner, float outer)
    {
        ArgumentNullException.ThrowIfNull(item);
        const int Arc = 12;
        var points = new Vector2[(Arc + 1) * 2];
        for (int i = 0; i <= Arc; i++)
        {
            float a = angle - halfWidth + (2 * halfWidth * i / Arc);
            points[i] = centre + new Vector2(MathF.Cos(a), MathF.Sin(a)) * outer;
            points[(Arc * 2) + 1 - i] = centre + new Vector2(MathF.Cos(a), MathF.Sin(a)) * inner;
        }

        item.DrawColoredPolygon(points, HudDraw.Hud.Accent with { A = 0.14f });
        item.DrawPolyline([.. points.Take(Arc + 1)], HudDraw.Hud.Accent with { A = 0.45f }, 1.5f, true);
    }
}
