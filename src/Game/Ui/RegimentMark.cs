using Godot;

namespace Game.Ui;

/// <summary>
/// The marks of the regiments' titles (concept rework step 4, wave 4.18, A3-28; <c>data/war/regiment_titles.json</c> <c>icon</c>): small vector
/// glyphs drawn into a box on any canvas item — the wolf's head, the gate, the ladder, the crown, the skull. An unknown mark draws a dot.
/// </summary>
public static class RegimentMark
{
    /// <summary>The marks this drawing knows.</summary>
    public static IReadOnlyList<string> Known { get; } = ["wolf", "gate", "ladder", "crown", "skull"];

    /// <summary>Draws the mark <paramref name="icon"/> into <paramref name="box"/> in <paramref name="colour"/>.</summary>
    public static void Draw(CanvasItem canvas, string icon, Rect2 box, Color colour)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        float s = Math.Min(box.Size.X, box.Size.Y);
        Vector2 o = box.Position + ((box.Size - new Vector2(s, s)) / 2);
        Vector2 P(float x, float y) => o + new Vector2(x * s, y * s);
        float w = Math.Max(1f, s / 8);
        switch (icon)
        {
            case "wolf":
                // A head with two ears and a muzzle.
                canvas.DrawColoredPolygon([P(0.1f, 0.05f), P(0.35f, 0.3f), P(0.65f, 0.3f), P(0.9f, 0.05f), P(0.85f, 0.55f), P(0.5f, 0.95f), P(0.15f, 0.55f)], colour);
                break;
            case "gate":
                // An arch with its bars.
                canvas.DrawColoredPolygon([P(0.1f, 0.95f), P(0.1f, 0.35f), P(0.3f, 0.1f), P(0.7f, 0.1f), P(0.9f, 0.35f), P(0.9f, 0.95f), P(0.7f, 0.95f), P(0.7f, 0.45f),
                    P(0.3f, 0.45f), P(0.3f, 0.95f)], colour);
                canvas.DrawLine(P(0.5f, 0.45f), P(0.5f, 0.95f), colour, w);
                break;
            case "ladder":
                canvas.DrawLine(P(0.25f, 0.05f), P(0.25f, 0.95f), colour, w);
                canvas.DrawLine(P(0.75f, 0.05f), P(0.75f, 0.95f), colour, w);
                for (int i = 0; i < 4; i++)
                {
                    float y = 0.2f + (i * 0.22f);
                    canvas.DrawLine(P(0.25f, y), P(0.75f, y), colour, w);
                }

                break;
            case "crown":
                canvas.DrawColoredPolygon([P(0.05f, 0.85f), P(0.05f, 0.25f), P(0.3f, 0.55f), P(0.5f, 0.15f), P(0.7f, 0.55f), P(0.95f, 0.25f), P(0.95f, 0.85f)], colour);
                break;
            case "skull":
                canvas.DrawCircle(P(0.5f, 0.42f), s * 0.36f, colour);
                canvas.DrawColoredPolygon([P(0.3f, 0.6f), P(0.7f, 0.6f), P(0.65f, 0.95f), P(0.35f, 0.95f)], colour);
                Color hole = colour.Inverted() with { A = colour.A };
                canvas.DrawCircle(P(0.36f, 0.45f), s * 0.09f, hole);
                canvas.DrawCircle(P(0.64f, 0.45f), s * 0.09f, hole);
                break;
            default:
                canvas.DrawCircle(P(0.5f, 0.5f), s * 0.2f, colour);
                break;
        }
    }
}
