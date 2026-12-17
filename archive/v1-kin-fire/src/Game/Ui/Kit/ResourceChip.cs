using System.Globalization;
using Godot;

namespace Game.Ui.Kit;

/// <summary>What a <see cref="ResourceChip"/> shows.</summary>
public enum ChipKind
{
    /// <summary>A stock: the number, an optional «/max» and trend.</summary>
    Stock = 0,

    /// <summary>A price: red when the stores hold less, with «не хватает N» in the tooltip.</summary>
    Cost = 1,

    /// <summary>A change: + green, − red.</summary>
    Delta = 2,
}

/// <summary>
/// An icon and a number (iteration 2, В2, 04_ui_design.md §A6): the top bar, prices, recipes, trade. The icon is small or middle
/// (size.iconS / iconM), the number in type.strong with table figures; a stock can show «/max» and a trend («+12» green, «−4» red)
/// and a state badge; a price shows red when the stores hold less than it.
/// </summary>
public partial class ResourceChip : HBoxContainer
{
    private readonly TextureRect _icon;
    private readonly Label _amount;
    private readonly Label _max;
    private readonly Label _trend;
    private readonly Badge _badge;

    /// <summary>A chip with the id <paramref name="id"/>; <paramref name="large"/> takes the middle icon.</summary>
    public ResourceChip(string id, ChipKind kind = ChipKind.Stock, bool large = false)
    {
        KitIds.Set(this, id);
        Kind = kind;
        ThemeTypeVariation = UiTheme.TightRow;
        MouseFilter = MouseFilterEnum.Pass;
        int side = large ? Tok.IconM : Tok.IconS;
        _icon = new TextureRect
        {
            Name = "Icon",
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(side, side),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        _amount = UiTheme.Label(string.Empty, UiTheme.Strong);
        _amount.Name = "Amount";
        _max = UiTheme.Label(string.Empty, UiTheme.Muted);
        _max.Name = "Max";
        _max.Visible = false;
        _trend = UiTheme.Label(string.Empty, UiTheme.Muted);
        _trend.Name = "Trend";
        _trend.Visible = false;
        _badge = new Badge("State", BadgeKind.Alert) { Visible = false };
        AddChild(_icon);
        AddChild(_amount);
        AddChild(_max);
        AddChild(_trend);
        AddChild(_badge);
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public ResourceChip()
        : this("ResourceChip")
    {
    }

    /// <summary>What the chip shows.</summary>
    public ChipKind Kind { get; }

    /// <summary>The number as shown (smoke tests).</summary>
    public string AmountText => _amount.Text;

    /// <summary>True when the chip is red (a price the stores cannot pay, a falling change).</summary>
    public bool IsShort { get; private set; }

    /// <summary>The icon (from the icon atlas of 2-B, or any texture).</summary>
    public void SetIcon(Texture2D? icon) => _icon.Texture = icon;

    /// <summary>A stock: <paramref name="amount"/>, «/max» when <paramref name="max"/> is set, the change per day when <paramref name="trend"/> is set.</summary>
    public void SetStock(long amount, long? max = null, long? trend = null)
    {
        IsShort = false;
        _amount.ThemeTypeVariation = UiTheme.Strong;
        _amount.Text = amount.ToString(CultureInfo.InvariantCulture);
        _max.Visible = max is not null;
        _max.Text = max is { } m ? "/" + m.ToString(CultureInfo.InvariantCulture) : string.Empty;
        _trend.Visible = trend is not null;
        if (trend is { } t)
        {
            _trend.Text = Signed(t);
            _trend.ThemeTypeVariation = t > 0 ? UiTheme.GoodText : t < 0 ? UiTheme.BadText : UiTheme.Muted;
        }
    }

    /// <summary>A price of <paramref name="need"/> while the stores hold <paramref name="have"/>: red with «не хватает N» when short.</summary>
    public void SetCost(long need, long have)
    {
        IsShort = have < need;
        _amount.Text = need.ToString(CultureInfo.InvariantCulture);
        _amount.ThemeTypeVariation = IsShort ? UiTheme.BadText : UiTheme.Strong;
        _badge.Visible = IsShort;
        TooltipText = IsShort ? string.Format(CultureInfo.InvariantCulture, Tr("ui.kit.short"), need - have) : string.Empty;
    }

    /// <summary>A change: + green, − red, 0 muted.</summary>
    public void SetDelta(long delta)
    {
        IsShort = delta < 0;
        _amount.Text = Signed(delta);
        _amount.ThemeTypeVariation = delta > 0 ? UiTheme.GoodText : delta < 0 ? UiTheme.BadText : UiTheme.Muted;
    }

    /// <summary>Shows or hides the «!» state badge (a stock running out).</summary>
    public void SetAlert(bool on) => _badge.Visible = on;

    // «+12», «−4» (a true minus sign), «0».
    private static string Signed(long value) => value switch
    {
        > 0 => "+" + value.ToString(CultureInfo.InvariantCulture),
        < 0 => "−" + (-value).ToString(CultureInfo.InvariantCulture),
        _ => "0",
    };
}
