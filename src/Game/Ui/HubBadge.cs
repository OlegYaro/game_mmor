using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The badge on a hub's button (UI v2 wave 3, FINAL-SPEC §5.2): a pill 16 high, the text 12 / 700, a ring of 2 in the dock's
/// background around it so it stands off the icon; amber with dark ink for attention («!»), the light information colour for
/// a fact («17 ч»). Hidden while its text is empty. Drawn in code.
/// </summary>
public partial class HubBadge : Control
{
    private string _text = string.Empty;
    private bool _info;

    /// <summary>A badge, empty until <see cref="Set"/>.</summary>
    public HubBadge()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        UiTheme.StyleChanged += QueueRedraw;
    }

    /// <summary>The text shown, or empty while hidden.</summary>
    public string Shown => Visible ? _text : string.Empty;

    /// <summary>Shows <paramref name="text"/> (empty: hides) as a fact (<paramref name="info"/>) or as attention.</summary>
    public void Set(string text, bool info)
    {
        text ??= string.Empty;
        if (text == _text && info == _info && Visible == (text.Length > 0))
        {
            return;
        }

        _text = text;
        _info = info;
        Visible = text.Length > 0;
        UpdateMinimumSize();
        QueueRedraw();
    }

    public override void _ExitTree() => UiTheme.StyleChanged -= QueueRedraw;

    public override Vector2 _GetMinimumSize()
    {
        float width = HudDraw.Width(UiTheme.FontOf(Tok.KeyCap), Tok.KeyCap.Size, _text) + Tok.SpaceS;
        return new Vector2(MathF.Ceiling(Math.Max(Tok.BadgeHeight, width)), Tok.BadgeHeight);
    }

    public override void _Draw()
    {
        if (_text.Length == 0 || UiTheme.FontOf(Tok.KeyCap) is not { } font)
        {
            return;
        }

        var box = new Rect2(Vector2.Zero, Size);
        Color fill = _info ? HudDraw.Hud.BadgeInfo : HudDraw.Hud.Badge;
        HudDraw.Pill(this, box, fill, HudDraw.Hud.BadgeRing, 2);
        HudDraw.CenteredText(this, font, Tok.KeyCap.Size, _text, box, _info ? HudDraw.Hud.BadgeInfoText : HudDraw.Hud.BadgeText);
    }
}
