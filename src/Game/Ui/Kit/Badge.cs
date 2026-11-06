using Godot;

namespace Game.Ui.Kit;

/// <summary>The kinds of <see cref="Badge"/>.</summary>
public enum BadgeKind
{
    /// <summary>A number (a counter on a tab, «3/4 в эпохе»).</summary>
    Count = 0,

    /// <summary>A key in the corner of a button.</summary>
    Key = 1,

    /// <summary>«!»: something needs the player.</summary>
    Alert = 2,

    /// <summary>Locked: not yet open (an icon when one is given, else the word).</summary>
    Lock = 3,
}

/// <summary>
/// A small badge of the Kit (iteration 2, В2): a count, a key, «!» or a lock laid on another control. Gold for counts and keys,
/// red for «!», quiet for the lock; the word or sign always goes with the colour (04_ui_design.md §A2, rule 2).
/// </summary>
public partial class Badge : PanelContainer
{
    private readonly Label _text;
    private readonly TextureRect _icon;

    /// <summary>A badge of <paramref name="kind"/> with the id <paramref name="id"/>.</summary>
    public Badge(string id, BadgeKind kind, string text = "", Texture2D? icon = null)
    {
        KitIds.Set(this, id);
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        _icon = new TextureRect
        {
            Name = "Icon",
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(Tok.IconS, Tok.IconS),
            Visible = false,
        };
        _text = UiTheme.Label(text, UiTheme.BadgeText, HorizontalAlignment.Center);
        _text.Name = "Text";
        row.AddChild(_icon);
        row.AddChild(_text);
        AddChild(row);
        Kind = kind;
        SetIcon(icon);
        if (kind == BadgeKind.Alert && text.Length == 0)
        {
            _text.Text = "!";
        }
        else if (kind == BadgeKind.Lock && text.Length == 0 && icon is null)
        {
            _text.Text = "ui.kit.locked";
        }
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public Badge()
        : this("Badge", BadgeKind.Count)
    {
    }

    /// <summary>The kind; setting it changes the colours.</summary>
    public BadgeKind Kind
    {
        get => _kind;
        set
        {
            _kind = value;
            ThemeTypeVariation = value switch
            {
                BadgeKind.Alert => UiTheme.BadgeBadPanel,
                BadgeKind.Lock => UiTheme.BadgeMutedPanel,
                _ => UiTheme.BadgePanel,
            };
            _text.ThemeTypeVariation = value == BadgeKind.Lock ? UiTheme.Muted : UiTheme.BadgeText;
        }
    }

    private BadgeKind _kind;

    /// <summary>The text shown (a number, a key, a translation key).</summary>
    public string Text
    {
        get => _text.Text;
        set => _text.Text = value;
    }

    /// <summary>Shows a picture in front of the text (the lock of the icon atlas), or none.</summary>
    public void SetIcon(Texture2D? icon)
    {
        _icon.Texture = icon;
        _icon.Visible = icon is not null;
    }

    /// <summary>Shows <paramref name="count"/>; hides the badge at 0 when <paramref name="hideZero"/>.</summary>
    public void SetCount(int count, bool hideZero = true)
    {
        _text.Text = count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Visible = !hideZero || count != 0;
    }
}
