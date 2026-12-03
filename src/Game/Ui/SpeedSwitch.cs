using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The speed switch of the top bar (UI v2 wave 3, FINAL-SPEC §5.1): segments 28 × 24 — pause (two bars 10 × 12), ×1, ×2, ×4 and,
/// since step 1 wave 3 of the concept rework (UX-19), ×8 — in a sunken well with a margin of 2; the chosen one filled with the HUD's
/// accent, the one under the pointer lighter; ×8 muted while <see cref="FastBlocked"/> (no peace: the click is still raised, the
/// owner says why). Drawn in code; a click raises <see cref="Chosen"/> with the segment (0: pause). The owner says which one is on
/// (<see cref="Selected"/>).
/// </summary>
public partial class SpeedSwitch : Control
{
    /// <summary>The segment of ×8.</summary>
    public const int FastSegment = 4;

    private static readonly string[] _labels = ["", "×1", "×2", "×4", "×8"];

    private int _selected = 1;
    private int _hover = -1;
    private bool _fastBlocked;

    /// <summary>True while ×8 is not available (drawn muted, never lit by the pointer).</summary>
    public bool FastBlocked
    {
        get => _fastBlocked;
        set
        {
            if (_fastBlocked != value)
            {
                _fastBlocked = value;
                QueueRedraw();
            }
        }
    }

    /// <summary>A switch with the id <paramref name="id"/>.</summary>
    public SpeedSwitch(string id)
    {
        KitIds.Set(this, id);
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        MouseExited += () => SetHover(-1);
        UiTheme.StyleChanged += QueueRedraw;
    }

    /// <summary>Godot needs a parameterless constructor.</summary>
    public SpeedSwitch()
        : this("Speeds")
    {
    }

    /// <summary>A segment was clicked: 0 pause, 1 to 4 the speeds ×1, ×2, ×4, ×8.</summary>
    public event Action<int>? Chosen;

    /// <summary>The segment shown on (0 pause, 1 to 4 the speeds).</summary>
    public int Selected
    {
        get => _selected;
        set
        {
            if (_selected != value)
            {
                _selected = value;
                QueueRedraw();
            }
        }
    }

    /// <summary>Number of segments.</summary>
    public static int Segments => _labels.Length;

    private static Vector2 Segment => new(Tok.HudButton, Tok.SpaceXl);

    public override void _ExitTree() => UiTheme.StyleChanged -= QueueRedraw;

    public override Vector2 _GetMinimumSize() => new((Segment.X * Segments) + 4, Segment.Y + 4);

    /// <summary>Clicks segment <paramref name="index"/> (smoke tests).</summary>
    public void Click(int index)
    {
        if (index >= 0 && index < Segments)
        {
            Chosen?.Invoke(index);
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion)
        {
            SetHover(SegmentAt(motion.Position));
        }
        else if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click && SegmentAt(click.Position) is >= 0 and var index)
        {
            Click(index);
            AcceptEvent();
        }
    }

    public override void _Draw()
    {
        var well = new Rect2(Vector2.Zero, Size);
        HudDraw.Round(this, well, HudDraw.Hud.Well, Tok.Grid);
        HudDraw.Ring(this, well, HudDraw.Hud.Line, Tok.Grid);
        Font? font = UiTheme.FontOf(Tok.Strong);
        int size = Tok.Caption.Size;
        for (int i = 0; i < Segments; i++)
        {
            var box = new Rect2(2 + (i * Segment.X), 2, Segment.X, Segment.Y);
            Color ink = HudDraw.Hud.Muted;
            if (i == _selected)
            {
                HudDraw.Gradient(this, box, HudDraw.Hud.AccentLight, HudDraw.Hud.Accent, Tok.Grid - 1);
                ink = HudDraw.Hud.AccentInk;
            }
            else if (i == FastSegment && _fastBlocked)
            {
                ink = HudDraw.Hud.LineStrong; // dimmer than the muted captions: not available now
            }
            else if (i == _hover)
            {
                HudDraw.Round(this, box, HudDraw.Hud.Hover, Tok.Grid - 1);
                ink = HudDraw.Hud.Text;
            }

            if (i == 0)
            {
                // Pause: two bars 3 × 10 in a box of 10 × 12.
                Vector2 c = box.GetCenter();
                DrawRect(new Rect2(c.X - 4, c.Y - 5, 3, 10), ink);
                DrawRect(new Rect2(c.X + 1, c.Y - 5, 3, 10), ink);
            }
            else if (font is not null)
            {
                HudDraw.CenteredText(this, font, size, _labels[i], box, ink);
            }
        }
    }

    private int SegmentAt(Vector2 position)
    {
        int index = (int)((position.X - 2) / Segment.X);
        return position.X < 2 || index < 0 || index >= Segments ? -1 : index;
    }

    private void SetHover(int index)
    {
        if (_hover != index)
        {
            _hover = index;
            QueueRedraw();
        }
    }
}
