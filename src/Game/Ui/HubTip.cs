using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The name of a hub beside the dock while the pointer is on its button (UI v2 wave 3, FINAL-SPEC §5.2 «справа подсказка 28 px
/// высотой (x 70) «Люди J»»): the HUD's surface with a stronger hairline, a small arrow to the dock, the name 14 and the key's cap.
/// Drawn in code; never takes the pointer.
/// </summary>
public partial class HubTip : Control
{
    private readonly KeyCap _cap;

    /// <summary>A hidden tip.</summary>
    public HubTip()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _cap = new KeyCap("TipKey", string.Empty);
        AddChild(_cap);
        UiTheme.StyleChanged += QueueRedraw;
    }

    /// <summary>The name shown.</summary>
    public string Text { get; private set; } = string.Empty;

    /// <summary>Shows <paramref name="text"/> with the cap of <paramref name="key"/>.</summary>
    public void Present(string text, string key)
    {
        Text = text;
        _cap.Key = key;
        Vector2 cap = _cap.GetCombinedMinimumSize();
        float width = Tok.SpaceS + 2 + HudDraw.Width(UiTheme.FontOf(Tok.Caption), Tok.Caption.Size, text) + Tok.SpaceS + cap.X + Tok.SpaceXs + 2;
        Size = new Vector2(MathF.Ceiling(width), Tok.HudButton);
        _cap.Size = cap;
        _cap.Position = new Vector2(Size.X - cap.X - Tok.SpaceXs - 2, (Size.Y - cap.Y) / 2);
        QueueRedraw();
    }

    public override void _ExitTree() => UiTheme.StyleChanged -= QueueRedraw;

    public override void _Draw()
    {
        var box = new Rect2(Vector2.Zero, Size);
        float radius = Tok.Grid - 1;
        HudDraw.Diamond(this, new Vector2(0, Size.Y / 2), 4.5f, HudDraw.Hud.LineStrong);
        HudDraw.Gradient(this, box, HudDraw.Hud.Bg, HudDraw.Hud.BgEnd, radius);
        HudDraw.Diamond(this, new Vector2(1, Size.Y / 2), 3.5f, HudDraw.Hud.Bg);
        HudDraw.Ring(this, box, HudDraw.Hud.LineStrong, radius);
        HudDraw.Text(this, UiTheme.FontOf(Tok.Caption), Tok.Caption.Size, Text, Tok.SpaceS + 2, Size.Y / 2, HudDraw.Hud.Text);
    }
}
