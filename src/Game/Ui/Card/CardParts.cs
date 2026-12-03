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
