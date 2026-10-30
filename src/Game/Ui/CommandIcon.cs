using Godot;

namespace Game.Ui;

/// <summary>The pictures of the selection bar's buttons (<see cref="CommandIcon"/>).</summary>
public enum CommandGlyph
{
    /// <summary>A shield: hold the position.</summary>
    Hold = 0,

    /// <summary>Chevrons behind a head: follow the hero.</summary>
    Follow = 1,

    /// <summary>A cross in a circle: release the order (back to duty).</summary>
    Release = 2,

    /// <summary>A house: the hero takes shelter.</summary>
    Shelter = 3,

    /// <summary>A bell: the alarm.</summary>
    Alarm = 4,
}

/// <summary>
/// A small vector picture drawn in code (there are no UI icons in the atlas): the glyph of a command button, in the colour of
/// the button's text. It ignores the mouse, so the button under it takes the clicks. <see cref="Side"/> is the picture's box; the
/// lines are drawn for 26 pixels and scaled to it.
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
        : this(CommandGlyph.Hold)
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
        float scale = Math.Min(Size.X, Size.Y) / 26f;
        DrawSetTransform(Size / 2, 0, new Vector2(scale, scale));
        Vector2 c = Vector2.Zero;
        Color k = _color;
        const float W = 2.4f;
        switch (_glyph)
        {
            case CommandGlyph.Hold:
                DrawPolyline([c + new Vector2(-8, -9), c + new Vector2(8, -9), c + new Vector2(8, 1), c + new Vector2(0, 10), c + new Vector2(-8, 1), c + new Vector2(-8, -9)], k, W);
                DrawLine(c + new Vector2(0, -6), c + new Vector2(0, 6), k, 1.6f);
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
