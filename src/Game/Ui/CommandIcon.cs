using Godot;

namespace Game.Ui;

/// <summary>The pictures of the command panel's buttons (<see cref="CommandIcon"/>).</summary>
public enum CommandGlyph
{
    /// <summary>An arrow: go there.</summary>
    Move = 0,

    /// <summary>Two crossed swords: attack.</summary>
    Attack = 1,

    /// <summary>A shield: hold the position.</summary>
    Hold = 2,

    /// <summary>A flag on a pole: guard a building or a post.</summary>
    Guard = 3,

    /// <summary>Chevrons behind a head: follow the hero.</summary>
    Follow = 4,

    /// <summary>A cross in a circle: cancel the order.</summary>
    Release = 5,

    /// <summary>A house: the hero takes shelter.</summary>
    Shelter = 6,

    /// <summary>A bell: the alarm.</summary>
    Alarm = 7,
}

/// <summary>
/// A small vector picture drawn in code (there are no UI icons in the atlas): the glyph of a command button, in the colour of
/// the button's text. It ignores the mouse, so the button under it takes the clicks.
/// </summary>
public partial class CommandIcon : Control
{
    /// <summary>Side of the picture in pixels.</summary>
    public const int Side = 26;

    private CommandGlyph _glyph;
    private Color _color = UiTheme.Ink;

    /// <summary>A picture of <paramref name="glyph"/>.</summary>
    public CommandIcon(CommandGlyph glyph)
    {
        _glyph = glyph;
        CustomMinimumSize = new Vector2(Side, Side);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    /// <summary>Godot needs a parameterless constructor.</summary>
    public CommandIcon()
        : this(CommandGlyph.Move)
    {
    }

    /// <summary>The colour of the lines (muted for a disabled button).</summary>
    public Color Color
    {
        get => _color;
        set
        {
            if (_color != value)
            {
                _color = value;
                QueueRedraw();
            }
        }
    }

    /// <summary>The glyph shown.</summary>
    public CommandGlyph Glyph
    {
        get => _glyph;
        set
        {
            _glyph = value;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        Vector2 c = Size / 2;
        Color k = _color;
        const float W = 2.4f;
        switch (_glyph)
        {
            case CommandGlyph.Move:
                DrawLine(c + new Vector2(-9, 7), c + new Vector2(6, -6), k, W + 0.6f);
                DrawColoredPolygon([c + new Vector2(10, -10), c + new Vector2(0, -8), c + new Vector2(8, 0)], k);
                DrawArc(c + new Vector2(-8, 8), 3f, 0, Mathf.Tau, 12, k, 1.6f);
                break;
            case CommandGlyph.Attack:
                DrawLine(c + new Vector2(-9, -9), c + new Vector2(8, 8), k, W);
                DrawLine(c + new Vector2(9, -9), c + new Vector2(-8, 8), k, W);
                DrawLine(c + new Vector2(2, 9), c + new Vector2(9, 2), k, W);
                DrawLine(c + new Vector2(-2, 9), c + new Vector2(-9, 2), k, W);
                break;
            case CommandGlyph.Hold:
                DrawPolyline([c + new Vector2(-8, -9), c + new Vector2(8, -9), c + new Vector2(8, 1), c + new Vector2(0, 10), c + new Vector2(-8, 1), c + new Vector2(-8, -9)], k, W);
                DrawLine(c + new Vector2(0, -6), c + new Vector2(0, 6), k, 1.6f);
                break;
            case CommandGlyph.Guard:
                DrawLine(c + new Vector2(-6, 11), c + new Vector2(-6, -11), k, W);
                DrawColoredPolygon([c + new Vector2(-5, -11), c + new Vector2(9, -6), c + new Vector2(-5, -1)], k);
                DrawLine(c + new Vector2(-11, 11), c + new Vector2(0, 11), k, W);
                break;
            case CommandGlyph.Follow:
                DrawArc(c + new Vector2(6, -5), 4f, 0, Mathf.Tau, 14, k, W);
                DrawLine(c + new Vector2(6, 0), c + new Vector2(6, 9), k, W);
                DrawPolyline([c + new Vector2(-11, -5), c + new Vector2(-6, 1), c + new Vector2(-11, 7)], k, W);
                DrawPolyline([c + new Vector2(-5, -5), c + new Vector2(0, 1), c + new Vector2(-5, 7)], k, W);
                break;
            case CommandGlyph.Release:
                DrawArc(c, 10f, 0, Mathf.Tau, 24, k, W);
                DrawLine(c + new Vector2(-5, -5), c + new Vector2(5, 5), k, W);
                DrawLine(c + new Vector2(5, -5), c + new Vector2(-5, 5), k, W);
                break;
            case CommandGlyph.Shelter:
                DrawPolyline([c + new Vector2(-10, 0), c + new Vector2(0, -10), c + new Vector2(10, 0)], k, W);
                DrawPolyline([c + new Vector2(-7, -2), c + new Vector2(-7, 10), c + new Vector2(7, 10), c + new Vector2(7, -2)], k, W);
                DrawRect(new Rect2(c + new Vector2(-2, 3), new Vector2(4, 7)), k);
                break;
            case CommandGlyph.Alarm:
                DrawPolyline([c + new Vector2(-8, 6), c + new Vector2(-6, -4), c + new Vector2(0, -9), c + new Vector2(6, -4), c + new Vector2(8, 6)], k, W);
                DrawLine(c + new Vector2(-10, 6), c + new Vector2(10, 6), k, W);
                DrawCircle(c + new Vector2(0, 10), 2.5f, k);
                break;
        }
    }
}
