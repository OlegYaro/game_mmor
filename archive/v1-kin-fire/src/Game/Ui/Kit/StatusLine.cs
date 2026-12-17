using Godot;

namespace Game.Ui.Kit;

/// <summary>The state a <see cref="StatusLine"/> (and a chip, a bar) shows.</summary>
public enum StatusKind
{
    /// <summary>Enough, working, ready.</summary>
    Good = 0,

    /// <summary>Low, near the limit.</summary>
    Warn = 1,

    /// <summary>Stopped, missing: the player has to act.</summary>
    Bad = 2,

    /// <summary>Neutral information.</summary>
    Info = 3,

    /// <summary>Nothing the player can do now (04_ui_design.md §A2, rule 3: not red).</summary>
    Muted = 4,
}

/// <summary>
/// One short line of state (iteration 2, В2): a sign or an icon and a phrase in the state's colour («стоит: нет слитков»). The
/// colour never goes alone: the sign says it too (04_ui_design.md §A2, rule 2).
/// </summary>
public partial class StatusLine : HBoxContainer
{
    private readonly TextureRect _icon;
    private readonly Label _sign;
    private readonly Label _text;

    /// <summary>
    /// A status line with the id <paramref name="id"/>; a <paramref name="wrap"/> line breaks a long phrase into lines (a narrow
    /// panel such as the inspector) instead of cutting it with an ellipsis.
    /// </summary>
    public StatusLine(string id, bool wrap = false)
    {
        KitIds.Set(this, id);
        MouseFilter = MouseFilterEnum.Pass;
        ThemeTypeVariation = UiTheme.TightRow;
        _icon = new TextureRect
        {
            Name = "Icon",
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(Tok.IconS, Tok.IconS),
            Visible = false,
        };
        _sign = UiTheme.Label(string.Empty, UiTheme.Strong);
        _sign.Name = "Sign";
        _text = UiTheme.Label(string.Empty);
        _text.Name = "Text";
        _text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        if (wrap)
        {
            _text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _sign.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        }
        else
        {
            _text.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        }
        AddChild(_icon);
        AddChild(_sign);
        AddChild(_text);
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public StatusLine()
        : this("StatusLine")
    {
    }

    /// <summary>The state shown.</summary>
    public StatusKind Kind { get; private set; } = StatusKind.Muted;

    /// <summary>The phrase shown.</summary>
    public string Text => _text.Text;

    /// <summary>
    /// The sign in front of the phrase of a state; every state has its own, so the shape tells the state without the colour
    /// (Q25, UX-30: «форма важнее цвета»; a warning «!» and a stop «×» no longer look alike).
    /// </summary>
    public static string SignOf(StatusKind kind) => kind switch
    {
        StatusKind.Good => "+",
        StatusKind.Warn => "!",
        StatusKind.Bad => "×",
        StatusKind.Info => "i",
        _ => "·",
    };

    /// <summary>The label variation of a state.</summary>
    public static string VariationOf(StatusKind kind) => kind switch
    {
        StatusKind.Good => UiTheme.GoodText,
        StatusKind.Warn => UiTheme.WarnText,
        StatusKind.Bad => UiTheme.BadText,
        StatusKind.Info => UiTheme.InfoText,
        _ => UiTheme.Muted,
    };

    /// <summary>Shows <paramref name="text"/> (a translation key or a formatted line) in the state <paramref name="kind"/>.</summary>
    public void Set(StatusKind kind, string text, Texture2D? icon = null)
    {
        Kind = kind;
        string variation = VariationOf(kind);
        _text.ThemeTypeVariation = variation;
        _text.Text = text;
        _sign.ThemeTypeVariation = variation;
        _sign.Text = SignOf(kind);
        _sign.Visible = icon is null;
        _icon.Texture = icon;
        _icon.Visible = icon is not null;
        TooltipText = text;
    }
}
