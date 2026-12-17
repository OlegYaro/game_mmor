using Godot;

namespace Game.Cinema;

/// <summary>
/// Step 3b wave 3б.17 (VIS-31): the sketch of a camp in ink — the palisade as a line round the hall, towers as squares, huts as tents, fires as small
/// crosses — drawn from the layout of the camp's template (<see cref="FoundSceneRules.SketchOf"/>). The pen wanders a little, the same way each time (a
/// hash of the tile), so the sketch looks drawn and not printed. It lies on the letter of the found camp and, drawn into a viewport on a sheet of its own,
/// is the picture that goes to the family album. Nothing takes the mouse.
/// </summary>
public partial class CampSketchView : Control
{
    private static readonly Color _ink = new(0.20f, 0.14f, 0.09f);
    private static readonly Color _red = new(0.65f, 0.14f, 0.10f);

    // [на глаз] How far the pen wanders off a tile's place, in tiles.
    private const float Wander = 0.22f;

    private CampSketch? _sketch;

    /// <summary>The sketch shown, or null.</summary>
    public CampSketch? Sketch
    {
        get => _sketch;
        set
        {
            _sketch = value;
            Visible = value is not null;
            QueueRedraw();
        }
    }

    /// <summary>The colour of the paper behind the ink (transparent on the letter, which has its own sheet).</summary>
    public Color Paper { get; set; } = Colors.Transparent;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AutoTranslateMode = AutoTranslateModeEnum.Disabled;
    }

    public override void _Draw()
    {
        if (Paper.A > 0f)
        {
            DrawRect(new Rect2(Vector2.Zero, Size), Paper);
        }

        if (_sketch is not { } sketch || sketch.Marks.Count == 0)
        {
            return;
        }

        float scale = Math.Min(Size.X, Size.Y) / ((2f * sketch.Half) + 2f);
        Vector2 centre = Size / 2f;
        Vector2 P(float x, float y) => centre + new Vector2((x + Pen(x, y, 0)) * scale, (y + Pen(x, y, 1)) * scale);

        foreach ((int x1, int y1, int x2, int y2) in sketch.Links)
        {
            DrawLine(P(x1, y1), P(x2, y2), _ink, Math.Max(1.5f, scale * 0.28f));
        }

        float unit = Math.Max(2f, scale * 0.9f);
        foreach (SketchMark mark in sketch.Marks)
        {
            Vector2 at = P(mark.X, mark.Y);
            switch (mark.Kind)
            {
                case SketchKind.Tower:
                    DrawRect(new Rect2(at - new Vector2(unit, unit), new Vector2(2f * unit, 2f * unit)), _ink, filled: false, width: 2f);
                    break;
                case SketchKind.Hut:
                    DrawLine(at + new Vector2(-unit, unit * 0.7f), at + new Vector2(0, -unit), _ink, 1.6f);
                    DrawLine(at + new Vector2(0, -unit), at + new Vector2(unit, unit * 0.7f), _ink, 1.6f);
                    DrawLine(at + new Vector2(-unit, unit * 0.7f), at + new Vector2(unit, unit * 0.7f), _ink, 1.6f);
                    break;
                case SketchKind.Hall:
                    DrawRect(new Rect2(at - new Vector2(unit * 1.6f, unit * 1.6f), new Vector2(unit * 3.2f, unit * 3.2f)), _ink, filled: false, width: 2.4f);
                    DrawLine(at + new Vector2(0, -unit * 1.6f), at + new Vector2(0, -unit * 3f), _ink, 2f);
                    DrawColoredPolygon([at + new Vector2(0, -unit * 3f), at + new Vector2(unit * 1.6f, -unit * 2.4f), at + new Vector2(0, -unit * 1.8f)], _red);
                    break;
                case SketchKind.Fire:
                    DrawLine(at + new Vector2(-unit * 0.8f, 0), at + new Vector2(unit * 0.8f, 0), _red, 2f);
                    DrawLine(at + new Vector2(0, -unit * 0.8f), at + new Vector2(0, unit * 0.8f), _red, 2f);
                    break;
                case SketchKind.Gate:
                    // The gate is a gap in the line: two short ticks across it.
                    DrawLine(at + new Vector2(-unit * 0.6f, -unit), at + new Vector2(-unit * 0.6f, unit), _red, 2f);
                    DrawLine(at + new Vector2(unit * 0.6f, -unit), at + new Vector2(unit * 0.6f, unit), _red, 2f);
                    break;
                case SketchKind.Other:
                    DrawRect(new Rect2(at - new Vector2(unit * 0.6f, unit * 0.6f), new Vector2(unit * 1.2f, unit * 1.2f)), _ink, filled: false, width: 1.6f);
                    break;
            }
        }
    }

    // A wander of ±Wander tiles for the tile (x, y), the same each time.
    private static float Pen(float x, float y, int axis)
    {
        ulong h = Core.Determinism.SplitMix64.Mix(((ulong)(uint)(int)(x * 4f) << 32) ^ (uint)(int)(y * 4f) ^ ((ulong)axis << 62));
        return ((((h & 0xFFFF) / 65535f) - 0.5f) * 2f) * Wander;
    }
}
