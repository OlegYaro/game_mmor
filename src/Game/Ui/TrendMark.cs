using Godot;

namespace Game.Ui;

/// <summary>The trend arrow next to a slot's number: up (green), down (red) or nothing; the numbers are in the tooltip.</summary>
public partial class TrendMark : Control
{
    private int _sign;

    /// <summary>Creates an empty mark.</summary>
    public TrendMark()
    {
        CustomMinimumSize = new Vector2(10, 14);
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
    }

    /// <summary>1: growing, -1: falling, 0: nothing drawn.</summary>
    public int Sign
    {
        get => _sign;
        set
        {
            int sign = Math.Sign(value);
            if (_sign != sign)
            {
                _sign = sign;
                QueueRedraw();
            }
        }
    }

    public override void _Draw()
    {
        if (_sign == 0)
        {
            return;
        }

        float w = Size.X;
        float h = Size.Y;
        float mid = h / 2;
        Vector2[] points = _sign > 0
            ? [new(0, mid + 4), new(w, mid + 4), new(w / 2, mid - 4)]
            : [new(0, mid - 4), new(w, mid - 4), new(w / 2, mid + 4)];
        DrawColoredPolygon(points, _sign > 0 ? UiTheme.Good : UiTheme.Bad);
    }
}
