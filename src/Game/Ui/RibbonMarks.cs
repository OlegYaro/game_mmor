using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The marks of the way under the task ribbon (UI v2 wave 3, FINAL-SPEC §5.3 «12 делений 4 px»): one short bar per step of the middle
/// line's chain, 4 high with gaps of 4, the done ones in the HUD's accent, the rest as hairlines. Drawn in code.
/// </summary>
public partial class RibbonMarks : Control
{
    private int _done;
    private int _total;

    /// <summary>Empty marks.</summary>
    public RibbonMarks()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        UiTheme.StyleChanged += QueueRedraw;
    }

    /// <summary>Steps done and steps in all.</summary>
    public void Set(int done, int total)
    {
        if (done != _done || total != _total)
        {
            (_done, _total) = (done, total);
            Visible = total > 0;
            QueueRedraw();
        }
    }

    public override void _ExitTree() => UiTheme.StyleChanged -= QueueRedraw;

    public override Vector2 _GetMinimumSize() => new(0, Tok.SpaceS + Tok.SpaceXs);

    public override void _Draw()
    {
        if (_total <= 0)
        {
            return;
        }

        float gap = Tok.SpaceXs;
        float width = (Size.X - (gap * (_total - 1))) / _total;
        float y = Tok.SpaceS - 2;
        for (int i = 0; i < _total; i++)
        {
            var mark = new Rect2(i * (width + gap), y, width, Tok.SpaceXs);
            HudDraw.Round(this, mark, i < _done ? HudDraw.Hud.Accent : HudDraw.Hud.LineStrong, 2);
        }
    }
}
