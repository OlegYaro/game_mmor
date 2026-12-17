using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The trend next to a chip's number (iteration 2, В7, 04_ui_design.md §B4): an arrow (rise or fall, from the icon atlas) and the net
/// change per day in small type («+40» green, «−6» red). A group without a known or a moving trend shows nothing. When the bar is
/// narrow the number is dropped and the arrow stays (<see cref="Compact"/>); the numbers are in the chip's tooltip either way.
/// </summary>
public partial class TrendMark : HBoxContainer
{
    private readonly TextureRect _arrow;
    private readonly Label _number;
    private int _sign;
    private bool _compact;

    /// <summary>Creates an empty mark.</summary>
    public TrendMark()
    {
        ThemeTypeVariation = UiTheme.TightRow;
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _arrow = new TextureRect
        {
            Name = "Arrow",
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(Tok.IconS, Tok.IconS),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        _number = UiTheme.Label(string.Empty, UiTheme.Muted);
        _number.Name = "Number";
        AddChild(_arrow);
        AddChild(_number);
        Visible = false;
    }

    /// <summary>1: growing, -1: falling, 0: nothing shown.</summary>
    public int Sign => _sign;

    /// <summary>The number shown (empty when only the arrow is, or nothing).</summary>
    public string Text => _number.Visible ? _number.Text : string.Empty;

    /// <summary>The width the number adds when shown (0 while nothing is shown), counted also while it is hidden.</summary>
    public float NumberWidth => _sign == 0 ? 0 : _number.GetCombinedMinimumSize().X + GetThemeConstant("separation");

    /// <summary>True: the arrow only, without the number.</summary>
    public bool Compact
    {
        get => _compact;
        set
        {
            _compact = value;
            _number.Visible = !value && _sign != 0;
        }
    }

    /// <summary>Shows the net change <paramref name="netPerDay"/> when the trend is <paramref name="known"/> and not zero, else nothing.</summary>
    public void Set(long netPerDay, bool known)
    {
        _sign = known ? Math.Sign(netPerDay) : 0;
        Visible = _sign != 0;
        if (_sign == 0)
        {
            _number.Text = string.Empty;
            return;
        }

        _arrow.Texture = IconTextures.State(_sign > 0 ? "rise" : "fall");
        _number.Text = ResourceBar.Signed(netPerDay);
        _number.ThemeTypeVariation = _sign > 0 ? UiTheme.GoodText : UiTheme.BadText;
        _number.Visible = !_compact;
    }
}
