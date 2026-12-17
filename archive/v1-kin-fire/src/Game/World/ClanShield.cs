using Godot;

namespace Game.World;

/// <summary>
/// Draws a clan's shield (Q28, VIS-26) with the canvas's own primitives — no atlas cell, so the art table and the content hash stay as
/// they are: a heater shield of the field colour split by the division into the war paint, rimmed in ink, the totem in the middle.
/// Used over the camps on the map (<see cref="CampCrests"/>), on the raiders' banners and in the letters.
/// </summary>
public static class ClanShield
{
    private const int CurvePoints = 6;

    private static readonly Color _ink = new(0.06f, 0.05f, 0.07f, 0.95f);

    /// <summary>Draws <paramref name="arms"/> on <paramref name="canvas"/> centred at <paramref name="center"/>, <paramref name="height"/> pixels high.</summary>
    public static void Draw(CanvasItem canvas, Vector2 center, float height, ClanHeraldry arms, float alpha = 1f)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        Vector2[] shield = Outline(center, height);
        Color field = Of(ClanCrest.FieldOf(arms.Field), alpha);
        Color paint = Of(ClanCrest.PaintOf(arms.Paint), alpha);
        canvas.DrawColoredPolygon(shield, field);
        foreach (Vector2[] part in Division(shield, center, height, arms.Division))
        {
            if (part.Length >= 3)
            {
                canvas.DrawColoredPolygon(part, paint);
            }
        }

        DrawTotem(canvas, center + new Vector2(0, -height * 0.04f), height * 0.3f, arms.Totem, Of(ClanCrest.TotemColourOf(arms), alpha), field, alpha);
        Color ink = _ink with { A = _ink.A * alpha };
        canvas.DrawPolyline([.. shield, shield[0]], ink, Math.Max(1f, height / 18f));
        if (arms.Division == ShieldDivision.Plain)
        {
            Vector2[] rim = Outline(center, height * 0.82f);
            canvas.DrawPolyline([.. rim, rim[0]], paint, Math.Max(1f, height / 14f));
        }
    }

    /// <summary>The outline of a heater shield: a flat top, straight sides down to the middle, a curve to the point.</summary>
    public static Vector2[] Outline(Vector2 center, float height)
    {
        float w = height * 0.82f / 2f;
        float h = height / 2f;
        var points = new List<Vector2> { center + new Vector2(-w, -h), center + new Vector2(w, -h), center + new Vector2(w, 0) };
        for (int i = 1; i < CurvePoints; i++)
        {
            float t = (float)i / CurvePoints;
            float a = t * MathF.PI / 2f;
            points.Add(center + new Vector2(w * MathF.Cos(a), h * MathF.Sin(a)));
        }

        points.Add(center + new Vector2(0, h));
        for (int i = CurvePoints - 1; i >= 1; i--)
        {
            float t = (float)i / CurvePoints;
            float a = t * MathF.PI / 2f;
            points.Add(center + new Vector2(-w * MathF.Cos(a), h * MathF.Sin(a)));
        }

        points.Add(center + new Vector2(-w, 0));
        return [.. points];
    }

    private static Color Of((float R, float G, float B) c, float alpha) => new(c.R, c.G, c.B, alpha);

    // The paint's parts of the shield: the shield clipped by a half or a chevron.
    private static IEnumerable<Vector2[]> Division(Vector2[] shield, Vector2 c, float height, ShieldDivision division)
    {
        float s = height;
        Vector2[]? cut = division switch
        {
            ShieldDivision.PerPale => [c + new Vector2(0, -s), c + new Vector2(s, -s), c + new Vector2(s, s), c + new Vector2(0, s)],
            ShieldDivision.PerFess => [c + new Vector2(-s, 0), c + new Vector2(s, 0), c + new Vector2(s, s), c + new Vector2(-s, s)],
            ShieldDivision.Chevron =>
            [
                c + new Vector2(-s, s * 0.32f), c + new Vector2(0, -s * 0.12f), c + new Vector2(s, s * 0.32f),
                c + new Vector2(s, s * 0.52f), c + new Vector2(0, s * 0.1f), c + new Vector2(-s, s * 0.52f),
            ],
            _ => null,
        };
        return cut is null ? [] : Geometry2D.IntersectPolygons(shield, cut).Select(p => p.ToArray());
    }

    private static void DrawTotem(CanvasItem canvas, Vector2 c, float s, ClanTotem totem, Color colour, Color field, float alpha)
    {
        Color ink = _ink with { A = 0.85f * alpha };
        switch (totem)
        {
            case ClanTotem.Skull:
                canvas.DrawCircle(c + new Vector2(0, -s * 0.15f), s * 0.72f, colour);
                canvas.DrawRect(new Rect2(c.X - (s * 0.42f), c.Y + (s * 0.3f), s * 0.84f, s * 0.45f), colour);
                canvas.DrawCircle(c + new Vector2(-s * 0.3f, -s * 0.1f), s * 0.2f, ink);
                canvas.DrawCircle(c + new Vector2(s * 0.3f, -s * 0.1f), s * 0.2f, ink);
                canvas.DrawColoredPolygon([c + new Vector2(0, s * 0.12f), c + new Vector2(-s * 0.1f, s * 0.3f), c + new Vector2(s * 0.1f, s * 0.3f)], ink);
                break;
            case ClanTotem.Wolf:
                canvas.DrawColoredPolygon(
                [
                    c + new Vector2(-s * 0.7f, -s * 0.9f), c + new Vector2(-s * 0.3f, -s * 0.35f), c + new Vector2(s * 0.3f, -s * 0.35f),
                    c + new Vector2(s * 0.7f, -s * 0.9f), c + new Vector2(s * 0.65f, s * 0.05f), c + new Vector2(0, s * 0.95f),
                    c + new Vector2(-s * 0.65f, s * 0.05f),
                ], colour);
                canvas.DrawCircle(c + new Vector2(-s * 0.27f, -s * 0.05f), s * 0.12f, ink);
                canvas.DrawCircle(c + new Vector2(s * 0.27f, -s * 0.05f), s * 0.12f, ink);
                canvas.DrawCircle(c + new Vector2(0, s * 0.7f), s * 0.13f, ink);
                break;
            case ClanTotem.RedHand:
                canvas.DrawRect(new Rect2(c.X - (s * 0.45f), c.Y - (s * 0.1f), s * 0.9f, s * 0.85f), colour);
                for (int i = 0; i < 4; i++)
                {
                    float x = c.X - (s * 0.45f) + (i * s * 0.24f);
                    float top = c.Y - (s * (i is 1 or 2 ? 0.95f : 0.8f));
                    canvas.DrawRect(new Rect2(x, top, s * 0.18f, c.Y - top), colour);
                }

                canvas.DrawColoredPolygon([c + new Vector2(-s * 0.45f, s * 0.2f), c + new Vector2(-s * 0.85f, -s * 0.2f), c + new Vector2(-s * 0.7f, -s * 0.35f), c + new Vector2(-s * 0.45f, -s * 0.05f)], colour);
                break;
            case ClanTotem.Tusks:
                foreach (float side in new[] { -1f, 1f })
                {
                    canvas.DrawColoredPolygon(
                    [
                        c + new Vector2(side * s * 0.15f, s * 0.8f), c + new Vector2(side * s * 0.7f, s * 0.2f), c + new Vector2(side * s * 0.6f, -s * 0.9f),
                        c + new Vector2(side * s * 0.4f, -s * 0.1f), c + new Vector2(side * s * 0.05f, s * 0.45f),
                    ], colour);
                }

                break;
            case ClanTotem.Crow:
                canvas.DrawColoredPolygon(
                [
                    c + new Vector2(-s * 0.8f, s * 0.3f), c + new Vector2(-s * 0.2f, -s * 0.35f), c + new Vector2(s * 0.35f, -s * 0.5f),
                    c + new Vector2(s * 0.9f, -s * 0.35f), c + new Vector2(s * 0.4f, -s * 0.15f), c + new Vector2(s * 0.3f, s * 0.35f),
                    c + new Vector2(-s * 0.1f, s * 0.8f), c + new Vector2(-s * 0.3f, s * 0.35f),
                ], colour);
                canvas.DrawCircle(c + new Vector2(s * 0.35f, -s * 0.38f), s * 0.08f, field);
                break;
            case ClanTotem.Axe:
                canvas.DrawLine(c + new Vector2(-s * 0.55f, s * 0.9f), c + new Vector2(s * 0.45f, -s * 0.85f), colour, Math.Max(1f, s * 0.18f));
                canvas.DrawColoredPolygon(
                [
                    c + new Vector2(s * 0.15f, -s * 0.5f), c + new Vector2(s * 0.85f, -s * 0.7f), c + new Vector2(s * 0.95f, s * 0.05f),
                    c + new Vector2(s * 0.3f, s * 0.05f),
                ], colour);
                break;
            case ClanTotem.Moon:
                Vector2[] outer = Circle(c, s * 0.8f);
                Vector2[] inner = Circle(c + new Vector2(s * 0.38f, -s * 0.2f), s * 0.7f);
                foreach (Vector2[] part in Geometry2D.ClipPolygons(outer, inner).Select(p => p.ToArray()))
                {
                    if (part.Length >= 3)
                    {
                        canvas.DrawColoredPolygon(part, colour);
                    }
                }

                break;
            default:
                canvas.DrawColoredPolygon(
                [
                    c + new Vector2(-s * 0.9f, 0), c + new Vector2(-s * 0.4f, -s * 0.45f), c + new Vector2(s * 0.4f, -s * 0.45f),
                    c + new Vector2(s * 0.9f, 0), c + new Vector2(s * 0.4f, s * 0.45f), c + new Vector2(-s * 0.4f, s * 0.45f),
                ], colour);
                canvas.DrawCircle(c, s * 0.3f, ink);
                canvas.DrawCircle(c + new Vector2(-s * 0.08f, -s * 0.08f), s * 0.08f, field);
                break;
        }
    }

    private static Vector2[] Circle(Vector2 c, float r)
    {
        var points = new Vector2[16];
        for (int i = 0; i < points.Length; i++)
        {
            float a = MathF.Tau * i / points.Length;
            points[i] = c + new Vector2(MathF.Cos(a) * r, MathF.Sin(a) * r);
        }

        return points;
    }
}
