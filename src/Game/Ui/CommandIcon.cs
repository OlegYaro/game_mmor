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
/// The picture of a command button, cut from the icon atlas (<see cref="IconAtlas"/>); <see cref="Color"/> only says whether the
/// button is on (its text colour) or off (muted: the picture is tinted grey). It ignores the mouse, so the button under it takes
/// the clicks. <see cref="Side"/> is the picture's box.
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
        // The glyph's icon from the icon atlas (data/ui/icons.json, section "orders"), full colour; a button that is off tints it grey.
        float side = Math.Min(Size.X, Size.Y);
        Color tint = _color == UiTheme.Ink ? Colors.White : new Color(0.6f, 0.6f, 0.6f, _color.A);
        IconAtlas.Draw(this, IconAtlas.OrderIcon(_glyph.ToString().ToLowerInvariant()), new Rect2((Size - new Vector2(side, side)) / 2, new Vector2(side, side)), tint);
    }
}
