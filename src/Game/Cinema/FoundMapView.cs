using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.Cinema;

/// <summary>
/// Step 3b wave 3б.17 (VIS-31): the first frame of the scene «Лагерь найден» — a sheet of parchment on which the scout's way is inked as the scene runs:
/// a dotted line from the town, a circle where he went round the same ground, the place where an earlier scout lost the track (named), and the camp at
/// the end. The map of the window «Мир» is not used (it would show the whole world; the sheet shows only the way). Nothing takes the mouse.
/// </summary>
public partial class FoundMapView : Control
{
    // [на глаз] The look of the sheet: parchment, brown border, ink, the red of the camp and of the lost track.
    private static readonly Color _paper = new(0.87f, 0.79f, 0.60f, 0.96f);
    private static readonly Color _edge = new(0.36f, 0.25f, 0.14f);
    private static readonly Color _ink = new(0.20f, 0.14f, 0.09f);
    private static readonly Color _red = new(0.65f, 0.14f, 0.10f);
    private const float Pad = 22f;
    private const float DashEvery = 9f;

    private FoundMap? _map;
    private string _lostWord = string.Empty;
    private float _progress;

    /// <summary>The way shown, or null.</summary>
    public FoundMap? Map => _map;

    /// <summary>How much of the way is inked, 0 to 1.</summary>
    public float Progress
    {
        get => _progress;
        set
        {
            _progress = Math.Clamp(value, 0f, 1f);
            QueueRedraw();
        }
    }

    public override void _Ready()
    {
        Name = nameof(FoundMapView);
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        AutoTranslateMode = AutoTranslateModeEnum.Disabled;
    }

    /// <summary>Shows <paramref name="map"/> with the words «здесь потерял след» (<paramref name="lostWord"/>), nothing inked yet.</summary>
    public void Present(FoundMap map, string lostWord)
    {
        _map = map;
        _lostWord = lostWord;
        Progress = 0f;
        Visible = true;
    }

    /// <summary>Hides the sheet.</summary>
    public void Clear()
    {
        _map = null;
        Visible = false;
    }

    public override void _Draw()
    {
        if (_map is not { } map)
        {
            return;
        }

        DrawRect(new Rect2(Vector2.Zero, Size), _paper);
        DrawRect(new Rect2(Vector2.Zero, Size), _edge, filled: false, width: 3f);
        float side = Math.Min(Size.X, Size.Y) - (2f * Pad);
        Vector2 origin = new((Size.X - side) / 2f, (Size.Y - side) / 2f);
        Vector2 P(MapPoint p) => origin + new Vector2(p.X * side, p.Y * side);

        int shown = Math.Max(1, (int)MathF.Ceiling(map.Way.Count * _progress));
        DrawHome(P(map.Home));
        // The way: dashes along each stretch, up to what is inked now.
        for (int i = 1; i < shown && i < map.Way.Count; i++)
        {
            Vector2 a = P(map.Way[i - 1]);
            Vector2 b = P(map.Way[i]);
            float length = a.DistanceTo(b);
            int dashes = Math.Max(1, (int)(length / DashEvery));
            for (int d = 0; d < dashes; d += 2)
            {
                DrawLine(a.Lerp(b, d / (float)dashes), a.Lerp(b, Math.Min(1f, (d + 1) / (float)dashes)), _ink, 2f);
            }
        }

        foreach (MapLoop loop in map.Loops)
        {
            if (loop.Index < shown)
            {
                DrawArc(P(new MapPoint(loop.X, loop.Y)), Math.Max(6f, loop.Radius * side), 0f, Mathf.Tau, 28, _ink, 2f);
            }
        }

        if (map.LostAt is >= 0 and var lost && lost < map.Way.Count && lost < shown)
        {
            Vector2 at = P(map.Way[lost]);
            DrawLine(at + new Vector2(-6, -6), at + new Vector2(6, 6), _red, 3f);
            DrawLine(at + new Vector2(-6, 6), at + new Vector2(6, -6), _red, 3f);
            if (GetThemeDefaultFont() is { } font && _lostWord.Length > 0)
            {
                DrawString(font, at + new Vector2(10, -8), _lostWord, HorizontalAlignment.Left, -1, 15, _red);
            }
        }

        if (_progress >= 1f)
        {
            DrawCamp(P(map.Camp));
        }
        else if (shown >= map.Way.Count)
        {
            DrawCamp(P(map.Camp));
        }
    }

    // The town: a small square roof.
    private void DrawHome(Vector2 at)
    {
        DrawRect(new Rect2(at - new Vector2(6, 6), new Vector2(12, 12)), _ink, filled: false, width: 2f);
        DrawLine(at + new Vector2(-8, -6), at + new Vector2(0, -13), _ink, 2f);
        DrawLine(at + new Vector2(0, -13), at + new Vector2(8, -6), _ink, 2f);
    }

    // The camp: a tent with a red pennant.
    private void DrawCamp(Vector2 at)
    {
        DrawLine(at + new Vector2(-9, 7), at + new Vector2(0, -9), _ink, 2f);
        DrawLine(at + new Vector2(0, -9), at + new Vector2(9, 7), _ink, 2f);
        DrawLine(at + new Vector2(-9, 7), at + new Vector2(9, 7), _ink, 2f);
        DrawLine(at + new Vector2(0, -9), at + new Vector2(0, -20), _ink, 2f);
        DrawColoredPolygon([at + new Vector2(0, -20), at + new Vector2(10, -16), at + new Vector2(0, -12)], _red);
    }
}
