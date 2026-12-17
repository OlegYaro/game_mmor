using Godot;

namespace Game.World;

/// <summary>
/// Draws the arms of the player's family (step 4 wave 4.8, VIS-15) with the canvas's own primitives, like <see cref="ClanShield"/>, so the
/// art table and the content hash stay as they are: a heater shield of the field tincture, split by the division into the second colour,
/// a figure in the middle; and the swallow-tailed flag of the family (16×12 design pixels, four frames of its wave) that flies over the
/// town hall, the towers and the gates.
/// </summary>
public static class FamilyShield
{
    /// <summary>Width of the flag in pixels.</summary>
    public const int FlagWidth = 16;

    /// <summary>Height of the flag in pixels.</summary>
    public const int FlagHeight = 12;

    /// <summary>Number of frames of the flag's wave.</summary>
    public const int FlagFrames = 4;

    private static readonly Color _ink = new(0.06f, 0.05f, 0.07f, 0.95f);

    /// <summary>Draws <paramref name="arms"/> centred at <paramref name="center"/>, <paramref name="height"/> pixels high.</summary>
    public static void Draw(CanvasItem canvas, Vector2 center, float height, FamilyArms arms, float alpha = 1f)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        Vector2[] shield = ClanShield.Outline(center, height);
        Color field = Of(FamilyCrest.PrimaryOf(arms), alpha);
        Color second = Of(FamilyCrest.SecondOf(arms), alpha);
        canvas.DrawColoredPolygon(shield, field);
        foreach (Vector2[] part in Division(shield, center, height, arms.Division))
        {
            if (part.Length >= 3)
            {
                canvas.DrawColoredPolygon(part, second);
            }
        }

        Color figure = Of(FamilyCrest.FigureColourOf(arms), alpha);
        Figure(canvas, center + new Vector2(0, -height * 0.04f), height * 0.3f, arms.Figure, figure, field, alpha);
        Color ink = _ink with { A = _ink.A * alpha };
        canvas.DrawPolyline([.. shield, shield[0]], ink, Math.Max(1f, height / 18f));
        if (arms.Division == FamilyDivision.Plain)
        {
            Vector2[] rim = ClanShield.Outline(center, height * 0.82f);
            canvas.DrawPolyline([.. rim, rim[0]], second, Math.Max(1f, height / 14f));
        }
    }

    /// <summary>
    /// Draws the flag of the family with its pole foot at <paramref name="foot"/> (the pole stands <paramref name="pole"/> pixels over it),
    /// in wave <paramref name="frame"/> of <see cref="FlagFrames"/>.
    /// </summary>
    public static void DrawFlag(CanvasItem canvas, Vector2 foot, float pole, FamilyArms arms, int frame)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        var wood = new Color(0.36f, 0.24f, 0.13f);
        canvas.DrawRect(new Rect2(foot.X - 0.5f, foot.Y - pole, 1, pole), wood);
        Color field = Of(FamilyCrest.PrimaryOf(arms), 1f);
        Color second = Of(FamilyCrest.SecondOf(arms), 1f);
        Color ink = _ink;
        float x0 = foot.X + 1f;
        float top = foot.Y - pole;
        int f = ((frame % FlagFrames) + FlagFrames) % FlagFrames;

        // The cloth is cut in columns, each lifted by the wave: the halves of the division give its look at this size.
        int columns = FlagWidth - 4;
        for (int c = 0; c < columns; c++)
        {
            float wave = MathF.Round(MathF.Sin((MathF.Tau * ((float)c / columns)) + (MathF.PI / 2f * f)) * (c / (float)columns) * 1.5f);
            bool onSecond = arms.Division switch
            {
                FamilyDivision.PerPale => c >= columns / 2,
                FamilyDivision.PerFess => false,
                FamilyDivision.Chevron => c % 6 >= 4,
                FamilyDivision.Bend => c >= columns - 3,
                _ => false,
            };
            canvas.DrawRect(new Rect2(x0 + c, top + wave, 1, FlagHeight), onSecond ? second : field);
            if (arms.Division == FamilyDivision.PerFess)
            {
                canvas.DrawRect(new Rect2(x0 + c, top + wave + (FlagHeight / 2f), 1, FlagHeight / 2f), second);
            }

            if (arms.Division == FamilyDivision.Plain && (c == 0 || c == columns - 1))
            {
                canvas.DrawRect(new Rect2(x0 + c, top + wave, 1, FlagHeight), second);
            }
        }

        // The swallow tail: a notch cut into the fly.
        float tailWave = MathF.Round(MathF.Sin(MathF.PI / 2f * f) * 1.5f);
        canvas.DrawColoredPolygon(
            [new Vector2(x0 + columns, top + tailWave), new Vector2(x0 + columns + 4, top + tailWave), new Vector2(x0 + columns + 1, top + tailWave + (FlagHeight / 2f)),
                new Vector2(x0 + columns + 4, top + tailWave + FlagHeight), new Vector2(x0 + columns, top + tailWave + FlagHeight)],
            field);
        canvas.DrawRect(new Rect2(x0 + (columns / 2f) - 1, top + (FlagHeight / 2f) - 1 + (tailWave / 2f), 3, 3), Of(FamilyCrest.FigureColourOf(arms), 1f));
        canvas.DrawPolyline([new Vector2(x0, top), new Vector2(x0 + columns + 4, top + tailWave), new Vector2(x0 + columns + 1, top + tailWave + (FlagHeight / 2f)),
            new Vector2(x0 + columns + 4, top + tailWave + FlagHeight), new Vector2(x0, top + FlagHeight)], ink with { A = 0.7f }, 1f);
        canvas.DrawRect(new Rect2(foot.X - 1.5f, foot.Y - pole - 2, 3, 2), new Color(0.91f, 0.79f, 0.35f));
    }

    private static Color Of((float R, float G, float B) c, float alpha) => new(c.R, c.G, c.B, alpha);

    private static IEnumerable<Vector2[]> Division(Vector2[] shield, Vector2 c, float height, FamilyDivision division)
    {
        float s = height;
        Vector2[]? cut = division switch
        {
            FamilyDivision.PerPale => [c + new Vector2(0, -s), c + new Vector2(s, -s), c + new Vector2(s, s), c + new Vector2(0, s)],
            FamilyDivision.PerFess => [c + new Vector2(-s, 0), c + new Vector2(s, 0), c + new Vector2(s, s), c + new Vector2(-s, s)],
            FamilyDivision.Chevron =>
            [
                c + new Vector2(-s, s * 0.32f), c + new Vector2(0, -s * 0.12f), c + new Vector2(s, s * 0.32f),
                c + new Vector2(s, s * 0.52f), c + new Vector2(0, s * 0.1f), c + new Vector2(-s, s * 0.52f),
            ],
            FamilyDivision.Bend =>
            [
                c + new Vector2(-s, -s), c + new Vector2(-s * 0.35f, -s), c + new Vector2(s, s * 0.65f), c + new Vector2(s, s), c + new Vector2(s * 0.35f, s), c + new Vector2(-s, -s * 0.35f),
            ],
            _ => null,
        };
        return cut is null ? [] : Geometry2D.IntersectPolygons(shield, cut).Select(p => p.ToArray());
    }

    private static void Figure(CanvasItem canvas, Vector2 c, float s, FamilyFigure figure, Color colour, Color field, float alpha)
    {
        Color ink = _ink with { A = 0.85f * alpha };
        switch (figure)
        {
            case FamilyFigure.Tower:
                canvas.DrawRect(new Rect2(c.X - (s * 0.5f), c.Y - (s * 0.4f), s, s * 1.25f), colour);
                for (int i = 0; i < 3; i++)
                {
                    canvas.DrawRect(new Rect2(c.X - (s * 0.5f) + (i * s * 0.4f), c.Y - (s * 0.8f), s * 0.2f, s * 0.4f), colour);
                }

                canvas.DrawRect(new Rect2(c.X - (s * 0.12f), c.Y + (s * 0.35f), s * 0.24f, s * 0.5f), ink);
                break;
            case FamilyFigure.Oak:
                canvas.DrawCircle(c + new Vector2(0, -s * 0.3f), s * 0.75f, colour);
                canvas.DrawCircle(c + new Vector2(-s * 0.45f, -s * 0.05f), s * 0.45f, colour);
                canvas.DrawCircle(c + new Vector2(s * 0.45f, -s * 0.05f), s * 0.45f, colour);
                canvas.DrawRect(new Rect2(c.X - (s * 0.12f), c.Y + (s * 0.1f), s * 0.24f, s * 0.8f), ink);
                break;
            case FamilyFigure.Sun:
                canvas.DrawCircle(c, s * 0.45f, colour);
                for (int i = 0; i < 8; i++)
                {
                    float a = MathF.Tau * i / 8f;
                    canvas.DrawLine(c + (new Vector2(MathF.Cos(a), MathF.Sin(a)) * s * 0.6f), c + (new Vector2(MathF.Cos(a), MathF.Sin(a)) * s * 0.95f), colour, Math.Max(1f, s * 0.14f));
                }

                break;
            case FamilyFigure.Wheat:
                canvas.DrawLine(c + new Vector2(0, s * 0.9f), c + new Vector2(0, -s * 0.7f), colour, Math.Max(1f, s * 0.12f));
                for (int i = 0; i < 4; i++)
                {
                    float y = c.Y - (s * 0.7f) + (i * s * 0.32f);
                    canvas.DrawColoredPolygon([new Vector2(c.X, y), new Vector2(c.X - (s * 0.5f), y - (s * 0.25f)), new Vector2(c.X - (s * 0.4f), y + (s * 0.1f))], colour);
                    canvas.DrawColoredPolygon([new Vector2(c.X, y), new Vector2(c.X + (s * 0.5f), y - (s * 0.25f)), new Vector2(c.X + (s * 0.4f), y + (s * 0.1f))], colour);
                }

                break;
            case FamilyFigure.Hammer:
                canvas.DrawLine(c + new Vector2(0, s * 0.95f), c + new Vector2(0, -s * 0.3f), colour, Math.Max(1f, s * 0.2f));
                canvas.DrawRect(new Rect2(c.X - (s * 0.7f), c.Y - (s * 0.85f), s * 1.4f, s * 0.6f), colour);
                break;
            case FamilyFigure.Star:
                var star = new Vector2[10];
                for (int i = 0; i < 10; i++)
                {
                    float a = (MathF.Tau * i / 10f) - (MathF.PI / 2f);
                    float r = (i % 2 == 0 ? 0.95f : 0.4f) * s;
                    star[i] = c + new Vector2(MathF.Cos(a) * r, MathF.Sin(a) * r);
                }

                canvas.DrawColoredPolygon(star, colour);
                break;
            case FamilyFigure.Stag:
                canvas.DrawColoredPolygon([c + new Vector2(-s * 0.4f, -s * 0.2f), c + new Vector2(s * 0.4f, -s * 0.2f), c + new Vector2(s * 0.25f, s * 0.4f), c + new Vector2(0, s * 0.9f), c + new Vector2(-s * 0.25f, s * 0.4f)], colour);
                foreach (float side in new[] { -1f, 1f })
                {
                    canvas.DrawLine(c + new Vector2(side * s * 0.3f, -s * 0.2f), c + new Vector2(side * s * 0.75f, -s * 0.95f), colour, Math.Max(1f, s * 0.14f));
                    canvas.DrawLine(c + new Vector2(side * s * 0.5f, -s * 0.55f), c + new Vector2(side * s * 0.95f, -s * 0.5f), colour, Math.Max(1f, s * 0.12f));
                }

                canvas.DrawCircle(c + new Vector2(-s * 0.18f, s * 0.05f), s * 0.07f, ink);
                canvas.DrawCircle(c + new Vector2(s * 0.18f, s * 0.05f), s * 0.07f, ink);
                break;
            case FamilyFigure.Key:
                canvas.DrawArc(c + new Vector2(0, -s * 0.5f), s * 0.4f, 0f, MathF.Tau, 14, colour, Math.Max(1f, s * 0.2f));
                canvas.DrawLine(c + new Vector2(0, -s * 0.1f), c + new Vector2(0, s * 0.95f), colour, Math.Max(1f, s * 0.2f));
                canvas.DrawRect(new Rect2(c.X, c.Y + (s * 0.5f), s * 0.4f, s * 0.15f), colour);
                canvas.DrawRect(new Rect2(c.X, c.Y + (s * 0.8f), s * 0.3f, s * 0.15f), colour);
                break;
            case FamilyFigure.Crown:
                canvas.DrawColoredPolygon(
                [
                    c + new Vector2(-s * 0.85f, s * 0.6f), c + new Vector2(-s * 0.85f, -s * 0.5f), c + new Vector2(-s * 0.4f, 0), c + new Vector2(0, -s * 0.8f),
                    c + new Vector2(s * 0.4f, 0), c + new Vector2(s * 0.85f, -s * 0.5f), c + new Vector2(s * 0.85f, s * 0.6f),
                ], colour);
                canvas.DrawRect(new Rect2(c.X - (s * 0.85f), c.Y + (s * 0.35f), s * 1.7f, s * 0.15f), ink);
                break;
            default:
                canvas.DrawColoredPolygon(
                [
                    c + new Vector2(-s * 0.9f, 0), c + new Vector2(-s * 0.3f, -s * 0.5f), c + new Vector2(s * 0.5f, -s * 0.4f), c + new Vector2(s * 0.95f, -s * 0.8f),
                    c + new Vector2(s * 0.95f, s * 0.8f), c + new Vector2(s * 0.5f, s * 0.4f), c + new Vector2(-s * 0.3f, s * 0.5f),
                ], colour);
                canvas.DrawCircle(c + new Vector2(-s * 0.5f, -s * 0.08f), s * 0.09f, field);
                break;
        }
    }
}
