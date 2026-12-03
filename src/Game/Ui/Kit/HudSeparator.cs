using Godot;

namespace Game.Ui.Kit;

/// <summary>
/// The divider of a HUD row (FINAL-SPEC §2, §5.1): a hairline 1 × 20 in the HUD's line colour with a margin of 8 on each side;
/// vertical in a row (<see cref="Vertical"/> true) or, false, a horizontal hairline across with a margin of 2 above and below and 6
/// at the ends (the dock's).
/// </summary>
public partial class HudSeparator : Control
{
    /// <summary>A divider; <paramref name="vertical"/> for a row, false for a column.</summary>
    public HudSeparator(bool vertical)
    {
        Vertical = vertical;
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = vertical ? SizeFlags.ShrinkCenter : SizeFlags.Fill;
        UiTheme.StyleChanged += QueueRedraw;
    }

    /// <summary>Godot needs a parameterless constructor.</summary>
    public HudSeparator()
        : this(true)
    {
    }

    /// <summary>True: a vertical line in a row.</summary>
    public bool Vertical { get; }

    public override void _ExitTree() => UiTheme.StyleChanged -= QueueRedraw;

    public override Vector2 _GetMinimumSize() => Vertical
        ? new Vector2((2 * Tok.SpaceS) + 1, Tok.SpaceXl - Tok.SpaceXs)
        : new Vector2(0, 1 + Tok.SpaceXs);

    public override void _Draw()
    {
        if (Vertical)
        {
            float x = Tok.SpaceS + 0.5f;
            float half = (Tok.SpaceXl - Tok.SpaceXs) / 2f;
            DrawLine(new Vector2(x, (Size.Y / 2) - half), new Vector2(x, (Size.Y / 2) + half), HudDraw.Hud.Line, 1f);
        }
        else
        {
            float y = 2.5f;
            DrawLine(new Vector2(Tok.SpaceXs + 2, y), new Vector2(Size.X - Tok.SpaceXs - 2, y), HudDraw.Hud.Line, 1f);
        }
    }
}
