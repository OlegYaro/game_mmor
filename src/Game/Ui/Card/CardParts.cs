using Game.Ui.Kit;
using Godot;

namespace Game.Ui.Card;

/// <summary>What the round mark in the card's head shows.</summary>
public enum MarkGlyph
{
    /// <summary>A tick: the building works.</summary>
    Check = 0,

    /// <summary>Two bars: it stands.</summary>
    Pause = 1,

    /// <summary>The building's own icon.</summary>
    Icon = 2,
}

/// <summary>
/// The round state mark left in the card's head (UI v2 wave 4, FINAL-SPEC §5.5, 36 px): a well with a ring in the state's colour and
/// a tick, a pause or the building's icon. Drawn from the active style's tokens.
/// </summary>
public partial class StateMark : Control
{
    private StatusKind _kind = StatusKind.Info;
    private MarkGlyph _glyph = MarkGlyph.Icon;
    private Texture2D? _icon;

    /// <summary>A mark of the card's size.</summary>
    public StateMark()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(Tok.IconL - Tok.SpaceM, Tok.IconL - Tok.SpaceM);
        TextureFilter = TextureFilterEnum.Nearest;
    }

    /// <summary>Shows <paramref name="glyph"/> in the colour of <paramref name="kind"/>.</summary>
    public void Set(StatusKind kind, MarkGlyph glyph, Texture2D? icon)
    {
        if (_kind == kind && _glyph == glyph && _icon == icon)
        {
            return;
        }

        (_kind, _glyph, _icon) = (kind, glyph, icon);
        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 c = Size / 2;
        float r = Math.Min(Size.X, Size.Y) / 2;
        Color ring = CardColors.Of(_kind);
        DrawCircle(c, r, Tok.SurfaceInset);
        DrawCircle(c, r - Tok.SpaceXs, ring with { A = 0.22f });
        DrawArc(c, r - 1, 0, Mathf.Tau, 48, ring, 2f, true);
        switch (_glyph)
        {
            case MarkGlyph.Check:
                DrawPolyline([c + new Vector2(-r * .38f, 0), c + new Vector2(-r * .08f, r * .3f), c + new Vector2(r * .4f, -r * .32f)], ring, 3f, true);
                break;
            case MarkGlyph.Pause:
                DrawRect(new Rect2(c + new Vector2(-r * .32f, -r * .36f), new Vector2(r * .22f, r * .72f)), ring);
                DrawRect(new Rect2(c + new Vector2(r * .1f, -r * .36f), new Vector2(r * .22f, r * .72f)), ring);
                break;
            default:
                if (_icon is not null)
                {
                    float side = Tok.IconM;
                    DrawTextureRect(_icon, new Rect2(c - new Vector2(side / 2, side / 2), new Vector2(side, side)), false);
                }

                break;
        }
    }
}

/// <summary>The colours of the card's states (the active style's tokens).</summary>
public static class CardColors
{
    /// <summary>The colour of <paramref name="kind"/>.</summary>
    public static Color Of(StatusKind kind) => kind switch
    {
        StatusKind.Good => Tok.StateGood,
        StatusKind.Warn => Tok.StateWarn,
        StatusKind.Bad => Tok.StateBad,
        StatusKind.Muted => Tok.TextMuted,
        _ => Tok.AccentGold,
    };
}

/// <summary>
/// The state line over the foot of the scene (FINAL-SPEC §5.5: 40 high, a bar of 3 at the bottom): an icon, what the building does
/// («Куёт меч 2 из 6») or why it stands in red, the percent on the right and the progress bar. When the reason has a remedy the line
/// is a link: a click raises <see cref="Pressed"/> (the card opens «Назначения», the producer or the storage).
/// </summary>
public partial class StatusRibbon : Control
{
    private Texture2D? _icon;
    private string _text = string.Empty;
    private string _detail = string.Empty;
    private string _right = string.Empty;
    private int _permille = -1;
    private StatusKind _kind = StatusKind.Info;
    private bool _link;
    private bool _hover;

    /// <summary>A line of the card's width.</summary>
    public StatusRibbon()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(0, Tok.ButtonHeight);
        TextureFilter = TextureFilterEnum.Nearest;
        MouseEntered += () => Hover(true);
        MouseExited += () => Hover(false);
    }

    /// <summary>Raised by a click on a line with a remedy.</summary>
    public event Action? Pressed;

    /// <summary>The main text as shown.</summary>
    public string Text => _text;

    /// <summary>The state.</summary>
    public StatusKind Kind => _kind;

    /// <summary>True while a click does something.</summary>
    public bool IsLink => _link;

    /// <summary>Shows a line; <paramref name="permille"/> &lt; 0 hides the bar, <paramref name="link"/> makes it clickable.</summary>
    public void Set(StatusKind kind, Texture2D? icon, string text, string detail, string right, int permille, bool link)
    {
        if (_kind == kind && _icon == icon && _text == text && _detail == detail && _right == right && _permille == permille && _link == link)
        {
            return;
        }

        (_kind, _icon, _text, _detail, _right, _permille, _link) = (kind, icon, text, detail, right, permille, link);
        MouseFilter = link ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
        MouseDefaultCursorShape = link ? CursorShape.PointingHand : CursorShape.Arrow;
        TooltipText = link ? "ui.card.fix" : string.Empty;
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (_link && @event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
        {
            Pressed?.Invoke();
            AcceptEvent();
        }
    }

    public override void _Draw()
    {
        var box = new Rect2(Vector2.Zero, Size);
        Color back = Tok.SurfacePanelEnd;
        HudDraw.Gradient(this, box, back with { A = 0.55f }, back with { A = 0.94f }, 0);
        if (_hover && _link)
        {
            DrawRect(box, Tok.SurfaceHover);
        }

        float x = Tok.SpaceL;
        float middle = (Size.Y - Tok.SpaceXs) / 2;
        if (_icon is not null)
        {
            DrawTextureRect(_icon, new Rect2(x, middle - (Tok.IconM / 2f), Tok.IconM, Tok.IconM), false);
            x += Tok.IconM + Tok.SpaceS;
        }

        Font? strong = UiTheme.FontOf(Tok.Strong);
        Font? small = UiTheme.FontOf(Tok.Caption);
        Color main = _kind is StatusKind.Bad or StatusKind.Warn ? CardColors.Of(_kind) : Tok.TextMain;
        float rightWidth = HudDraw.Width(strong, Tok.Strong.Size, _right);
        float limit = Size.X - Tok.SpaceL - rightWidth - Tok.SpaceS;
        string text = Fit(strong, Tok.Strong.Size, _text, limit - x);
        x += HudDraw.Text(this, strong, Tok.Strong.Size, text, x, middle, main);
        if (_link)
        {
            float w = HudDraw.Width(strong, Tok.Strong.Size, text);
            DrawLine(new Vector2(x - w, middle + (Tok.Strong.Size / 2f) + 1), new Vector2(x, middle + (Tok.Strong.Size / 2f) + 1), main with { A = 0.6f }, 1f);
        }

        if (_detail.Length > 0)
        {
            string detail = Fit(small, Tok.Caption.Size, "  ·  " + _detail, limit - x);
            HudDraw.Text(this, small, Tok.Caption.Size, detail, x, middle, Tok.TextMuted);
        }

        if (_right.Length > 0)
        {
            Color right = _kind == StatusKind.Good ? Tok.StateGood : UiTheme.Style == UiStyleId.Parchment ? Tok.TextTitle : Tok.AccentGoldLight;
            HudDraw.Text(this, strong, Tok.Strong.Size, _right, Size.X - Tok.SpaceL - rightWidth, middle, right);
        }

        if (_permille >= 0)
        {
            float bar = Tok.SpaceXs - 1;
            DrawRect(new Rect2(0, Size.Y - bar, Size.X, bar), Tok.SurfaceInset);
            DrawRect(new Rect2(0, Size.Y - bar, Size.X * Math.Clamp(_permille, 0, 1000) / 1000f, bar), _kind == StatusKind.Good ? Tok.StateGood : Tok.AccentGold);
        }
    }

    // `text` cut with an ellipsis to `width`.
    private static string Fit(Font? font, int size, string text, float width)
    {
        if (font is null || HudDraw.Width(font, size, text) <= width || text.Length == 0)
        {
            return text;
        }

        for (int n = text.Length - 1; n > 0; n--)
        {
            string cut = text[..n] + "…";
            if (HudDraw.Width(font, size, cut) <= width)
            {
                return cut;
            }
        }

        return string.Empty;
    }

    private void Hover(bool on)
    {
        _hover = on;
        QueueRedraw();
    }
}

/// <summary>
/// The quantity ribbon of the card's order (CONTROLS §4.1 п. 4, FINAL-SPEC §5.5): ten slots and a round «∞». A click on slot k orders
/// k, on «∞» endlessly, the wheel adds or takes one; the chosen number stands over its slot. Numbers above ten fill every slot and the
/// number stands over the last one.
/// </summary>
public partial class OrderRibbon : Control
{
    /// <summary>The slots before «∞».</summary>
    public const int Slots = 10;

    private long _value;
    private bool _unlimited;
    private bool _enabled = true;
    private int _hover = -1;

    /// <summary>A ribbon of the card's width.</summary>
    public OrderRibbon()
    {
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(0, Tok.ButtonHeight + Tok.Caption.Size + Tok.SpaceXs);
        MouseExited += () =>
        {
            _hover = -1;
            QueueRedraw();
        };
    }

    /// <summary>A number was chosen (a slot or the wheel).</summary>
    public event Action<long>? AmountChosen;

    /// <summary>«∞» was chosen.</summary>
    public event Action? UnlimitedChosen;

    /// <summary>The number shown (0: none).</summary>
    public long Value => _value;

    /// <summary>True while «∞» is lit.</summary>
    public bool Unlimited => _unlimited;

    /// <summary>Shows <paramref name="value"/> (or «∞»); a disabled ribbon is drawn dim and takes no clicks.</summary>
    public void Set(long value, bool unlimited, bool enabled)
    {
        if (_value == value && _unlimited == unlimited && _enabled == enabled)
        {
            return;
        }

        (_value, _unlimited, _enabled) = (value, unlimited, enabled);
        MouseFilter = enabled ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
        QueueRedraw();
    }

    /// <summary>Chooses slot <paramref name="slot"/> (1–10; 11 is «∞») as a click does.</summary>
    public void Press(int slot)
    {
        if (slot > Slots)
        {
            UnlimitedChosen?.Invoke();
        }
        else if (slot >= 1)
        {
            AmountChosen?.Invoke(slot);
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (!_enabled)
        {
            return;
        }

        switch (@event)
        {
            case InputEventMouseMotion motion:
                int at = SlotAt(motion.Position);
                if (at != _hover)
                {
                    _hover = at;
                    QueueRedraw();
                }

                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click:
                Press(SlotAt(click.Position));
                AcceptEvent();
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel:
                long now = _unlimited ? Slots : Math.Max(0, _value);
                long next = Math.Clamp(now + (wheel.ButtonIndex == MouseButton.WheelUp ? 1 : -1), 1, WorkshopUi.MaxAmount);
                AmountChosen?.Invoke(next);
                AcceptEvent();
                break;
        }
    }

    public override void _Draw()
    {
        (float slot, float gap, float top, float round) = Geometry();
        Font? strong = UiTheme.FontOf(Tok.Strong);
        long lit = _unlimited ? 0 : Math.Min(_value, Slots);
        float alpha = _enabled ? 1f : 0.45f;
        for (int i = 1; i <= Slots; i++)
        {
            var box = new Rect2((i - 1) * (slot + gap), top + (Tok.SpaceS * 1.5f), slot, Tok.ButtonHeight - (Tok.SpaceS * 1.5f));
            bool on = i <= lit;
            Color fill = on ? Tok.AccentGold : Tok.SurfaceInset;
            if (on && i == lit && _value <= Slots)
            {
                fill = Tok.AccentGoldLight;
            }

            HudDraw.Round(this, box, fill with { A = fill.A * alpha }, 3);
            HudDraw.Ring(this, box, (i == _hover ? Tok.AccentGold : Tok.LineStrong) with { A = alpha }, 3);
        }

        // «∞»: a round button after the slots.
        var centre = new Vector2(Size.X - round, top + (Tok.ButtonHeight / 2f));
        DrawCircle(centre, round - 1, (_unlimited ? Tok.AccentGold : Tok.SurfaceInset) with { A = alpha });
        DrawArc(centre, round - 1, 0, Mathf.Tau, 40, (_hover == Slots + 1 || _unlimited ? Tok.AccentGold : Tok.LineStrong) with { A = alpha }, 1.5f, true);
        DrawInfinity(centre, round * .5f, (_unlimited ? Tok.AccentOnGold : Tok.TextMuted) with { A = alpha });

        if (!_unlimited && _value > 0 && strong is not null)
        {
            string number = _value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            long at = Math.Min(_value, Slots);
            float cx = ((at - 1) * (slot + gap)) + (slot / 2);
            float w = HudDraw.Width(strong, Tok.Strong.Size, number);
            Color ink = UiTheme.Style == UiStyleId.Parchment ? Tok.TextTitle : Tok.AccentGoldLight;
            HudDraw.Text(this, strong, Tok.Strong.Size, number, cx - (w / 2), top - (Tok.Strong.Size / 2f) + 2, ink with { A = alpha });
        }
    }

    // A lying eight of two loops.
    private void DrawInfinity(Vector2 c, float r, Color color)
    {
        const int steps = 32;
        var points = new Vector2[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            float t = i * Mathf.Tau / steps;
            float d = 1 + (MathF.Sin(t) * MathF.Sin(t));
            points[i] = c + new Vector2(r * MathF.Cos(t) / d, r * MathF.Sin(t) * MathF.Cos(t) / d);
        }

        DrawPolyline(points, color, 2f, true);
    }

    // The slot's width, the gap, the slots' top (under the number) and the radius of «∞».
    private (float Slot, float Gap, float Top, float Round) Geometry()
    {
        float round = Tok.ButtonHeight / 2f;
        float gap = Tok.SpaceXs + 1;
        float room = Size.X - (2 * round) - Tok.SpaceL;
        float slot = (room - ((Slots - 1) * gap)) / Slots;
        return (slot, gap, Tok.Caption.Size + Tok.SpaceXs, round);
    }

    // The slot under `p`: 1–10, 11 for «∞», -1 for none.
    private int SlotAt(Vector2 p)
    {
        (float slot, float gap, float top, float round) = Geometry();
        if (p.DistanceTo(new Vector2(Size.X - round, top + (Tok.ButtonHeight / 2f))) <= round)
        {
            return Slots + 1;
        }

        if (p.Y < top - Tok.SpaceXs || p.X < 0)
        {
            return -1;
        }

        int i = (int)(p.X / (slot + gap)) + 1;
        return i is >= 1 and <= Slots ? i : -1;
    }
}

/// <summary>The three order modes of the card, as glyphs.</summary>
public enum ModeGlyph
{
    /// <summary>«Сделать N»: an arrow to a bar.</summary>
    Make = 0,

    /// <summary>«Держать на складе N»: a stack.</summary>
    Keep = 1,

    /// <summary>«Бесконечно»: the lying eight.</summary>
    Unlimited = 2,
}

/// <summary>A square toggle of an order mode (38 × 36 in the mockups) with its glyph drawn in code.</summary>
public partial class ModeButton : Button
{
    private readonly ModeGlyph _glyph;

    /// <summary>A mode button of <paramref name="glyph"/>.</summary>
    public ModeButton(ModeGlyph glyph, string tooltip)
    {
        _glyph = glyph;
        ToggleMode = true;
        FocusMode = FocusModeEnum.None;
        TooltipText = tooltip;
        ThemeTypeVariation = UiTheme.CardButton;
        CustomMinimumSize = new Vector2(Tok.ButtonHeight - Tok.SpaceXs, Tok.ButtonHeight - Tok.SpaceS);
    }

    /// <summary>Godot needs a parameterless constructor.</summary>
    public ModeButton()
        : this(ModeGlyph.Make, string.Empty)
    {
    }

    public override void _Draw()
    {
        Color lit = UiTheme.Style == UiStyleId.Parchment ? Tok.AccentChosen : Tok.AccentGoldLight;
        Color ink = ButtonPressed ? lit : Disabled ? Tok.TextDisabled : Tok.TextMuted;
        Vector2 c = Size / 2;
        float r = Math.Min(Size.X, Size.Y) * .28f;
        switch (_glyph)
        {
            case ModeGlyph.Make:
                DrawLine(c + new Vector2(-r, 0), c + new Vector2(r * .6f, 0), ink, 2f, true);
                DrawPolyline([c + new Vector2(r * .1f, -r * .5f), c + new Vector2(r * .6f, 0), c + new Vector2(r * .1f, r * .5f)], ink, 2f, true);
                DrawLine(c + new Vector2(r, -r * .8f), c + new Vector2(r, r * .8f), ink, 2f, true);
                break;
            case ModeGlyph.Keep:
                for (int i = -1; i <= 1; i++)
                {
                    DrawLine(c + new Vector2(-r, i * r * .6f), c + new Vector2(r, i * r * .6f), ink, 2f, true);
                }

                break;
            default:
                const int steps = 32;
                var points = new Vector2[steps + 1];
                for (int i = 0; i <= steps; i++)
                {
                    float t = i * Mathf.Tau / steps;
                    float d = 1 + (MathF.Sin(t) * MathF.Sin(t));
                    points[i] = c + new Vector2(r * 1.2f * MathF.Cos(t) / d, r * 1.2f * MathF.Sin(t) * MathF.Cos(t) / d);
                }

                DrawPolyline(points, ink, 2f, true);
                break;
        }
    }
}
