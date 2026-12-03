using System.Globalization;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>What a <see cref="HudButton"/> shows besides its text.</summary>
public enum HudGlyph
{
    /// <summary>Only the text.</summary>
    None = 0,

    /// <summary>The menu's three lines (a square button).</summary>
    Menu = 1,
}

/// <summary>
/// A button of the top bar's right end (UI v2 wave 3, FINAL-SPEC §5.1): 28 high, the caption 14 with a margin of 10, the HUD's
/// resting fill and hairline, the hover fill and a stronger line; a count in an accent pill (16 high, 12 / 700) after the caption
/// while it is above zero; square 28 × 28 for «?» and the menu's lines. Drawn in code from the HUD tokens.
/// </summary>
public partial class HudButton : BaseButton
{
    private string _caption;
    private int _count;
    private bool _hover;

    /// <summary>A button with the id <paramref name="id"/>, a caption (a translation key or text) and an optional glyph.</summary>
    public HudButton(string id, string caption, HudGlyph glyph = HudGlyph.None)
    {
        KitIds.Set(this, id);
        _caption = caption;
        Glyph = glyph;
        FocusMode = FocusModeEnum.None;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        MouseEntered += () => SetHover(true);
        MouseExited += () => SetHover(false);
        UiTheme.StyleChanged += OnStyleChanged;
    }

    /// <summary>Godot needs a parameterless constructor.</summary>
    public HudButton()
        : this("HudButton", string.Empty)
    {
    }

    /// <summary>The glyph drawn instead of or before the caption.</summary>
    public HudGlyph Glyph { get; }

    /// <summary>The caption as shown (translated).</summary>
    public string Caption => Tr(_caption);

    /// <summary>Changes the caption (a translation key or text); the button resizes to it.</summary>
    public void SetCaption(string caption)
    {
        ArgumentNullException.ThrowIfNull(caption);
        if (caption != _caption)
        {
            _caption = caption;
            UpdateMinimumSize();
            QueueRedraw();
        }
    }

    /// <summary>The count in the pill (0: no pill).</summary>
    public int Count
    {
        get => _count;
        set
        {
            if (_count != value)
            {
                _count = Math.Max(0, value);
                UpdateMinimumSize();
                QueueRedraw();
            }
        }
    }

    /// <summary>True: the button stands over the world, not on the bar, and lays the bar's surface under itself.</summary>
    public bool Opaque { get; set; }

    /// <summary>True: the page shown now (the accent's tint and ring), in a hub's row of pages.</summary>
    public bool Selected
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

    private bool _selected;

    public override void _ExitTree() => UiTheme.StyleChanged -= OnStyleChanged;

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged)
        {
            UpdateMinimumSize();
            QueueRedraw();
        }
    }

    private string CountText => _count > 99 ? "99+" : _count.ToString(CultureInfo.InvariantCulture);

    private bool Square => Glyph != HudGlyph.None || Caption.Length <= 1;

    public override Vector2 _GetMinimumSize()
    {
        int side = Tok.HudButton;
        if (Square)
        {
            return new Vector2(side, side);
        }

        Font? font = UiTheme.FontOf(Tok.Caption);
        float width = (2 * (Tok.SpaceS + 2)) + HudDraw.Width(font, Tok.Caption.Size, Caption);
        if (_count > 0)
        {
            width += Tok.SpaceXs + 2 + PillWidth();
        }

        return new Vector2(MathF.Ceiling(width), side);
    }

    private float PillWidth()
    {
        Font? font = UiTheme.FontOf(Tok.KeyCap);
        return Math.Max(Tok.BadgeHeight, HudDraw.Width(font, Tok.KeyCap.Size, CountText) + Tok.SpaceS);
    }

    public override void _Draw()
    {
        var box = new Rect2(Vector2.Zero, Size);
        float radius = Tok.Grid - 1;
        bool hot = _hover || ButtonPressed;
        if (_selected)
        {
            HudDraw.Round(this, box, HudDraw.Hud.Bg, radius);
            HudDraw.Round(this, box, HudDraw.Hud.AccentTint, radius);
            HudDraw.Ring(this, box, HudDraw.Hud.Accent, radius);
        }
        else
        {
            HudDraw.Round(this, box, Opaque ? HudDraw.Hud.Bg : Colors.Transparent, radius);
            HudDraw.Round(this, box, hot ? HudDraw.Hud.Hover : HudDraw.Hud.Button, radius);
            HudDraw.Ring(this, box, hot ? HudDraw.Hud.LineStrong : HudDraw.Hud.Line, radius);
        }
        Color ink = Disabled ? HudDraw.Hud.Muted : HudDraw.Hud.Text;
        Font? font = UiTheme.FontOf(Tok.Caption);
        if (Glyph == HudGlyph.Menu)
        {
            // Three lines 14 × 1.6, 4.2 apart, centred.
            float w = Tok.SpaceM + 2;
            float x = (Size.X - w) / 2;
            float y = (Size.Y / 2) - 4.2f;
            for (int i = 0; i < 3; i++)
            {
                DrawRect(new Rect2(x, y + (i * 4.2f) - 0.8f, w, 1.6f), ink);
            }

            return;
        }

        if (Square)
        {
            if (font is not null)
            {
                HudDraw.CenteredText(this, font, Tok.Caption.Size, Caption, box, ink);
            }

            return;
        }

        float left = Tok.SpaceS + 2;
        float textWidth = HudDraw.Text(this, font, Tok.Caption.Size, Caption, left, Size.Y / 2, ink);
        if (_count > 0 && UiTheme.FontOf(Tok.KeyCap) is { } small)
        {
            var pill = new Rect2(left + textWidth + Tok.SpaceXs + 2, (Size.Y - Tok.BadgeHeight) / 2, PillWidth(), Tok.BadgeHeight);
            HudDraw.Gradient(this, pill, HudDraw.Hud.AccentLight, HudDraw.Hud.Accent, Tok.BadgeHeight / 2f);
            HudDraw.CenteredText(this, small, Tok.KeyCap.Size, CountText, pill, HudDraw.Hud.AccentInk);
        }
    }

    private void SetHover(bool hover)
    {
        _hover = hover;
        QueueRedraw();
    }

    private void OnStyleChanged()
    {
        UpdateMinimumSize();
        QueueRedraw();
    }
}
