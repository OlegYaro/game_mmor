using Godot;

namespace Game.Ui.Kit;

/// <summary>The kinds of <see cref="KitButton"/>.</summary>
public enum ButtonKind
{
    /// <summary>Gold: the one main action of a screen.</summary>
    Primary = 0,

    /// <summary>A plank: every other action.</summary>
    Secondary = 1,

    /// <summary>Red: demolish, dismiss, change the party's goal.</summary>
    Danger = 2,

    /// <summary>A square icon (size.iconL) with its key in a badge in the corner.</summary>
    Icon = 3,

    /// <summary>A text link.</summary>
    Ghost = 4,
}

/// <summary>
/// A button of the Kit (iteration 2, В2, 04_ui_design.md §A6): five kinds, five states (normal, hover, pressed, disabled, focus
/// from the theme), no keyboard focus (Space stays the pause). A disabled button always says why: <see cref="Disable"/> takes the
/// reason, which goes in the tooltip and, when <see cref="ReasonLine"/> is placed under the button, in a line under it. A
/// <see cref="Tip"/> turns the tooltip into a Kit tooltip with numbers and icons.
/// </summary>
public partial class KitButton : Button
{
    private Badge? _key;
    private string _reason = string.Empty;

    /// <summary>A button with the id <paramref name="id"/> and the translation key or text <paramref name="text"/>.</summary>
    public KitButton(string id, ButtonKind kind, string text = "", Texture2D? icon = null)
    {
        KitIds.Set(this, id);
        Kind = kind;
        Text = text;
        Icon = icon;
        FocusMode = FocusModeEnum.None;
        ThemeTypeVariation = VariationOf(kind);
        int height = kind == ButtonKind.Ghost ? Tok.ButtonCompactHeight : Tok.ButtonHeight;
        CustomMinimumSize = kind == ButtonKind.Icon ? new Vector2(Tok.ButtonHeight, Tok.ButtonHeight) : new Vector2(0, height);
        if (kind == ButtonKind.Icon)
        {
            ExpandIcon = true;
            IconAlignment = HorizontalAlignment.Center;
        }
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public KitButton()
        : this("KitButton", ButtonKind.Secondary)
    {
    }

    /// <summary>The kind.</summary>
    public ButtonKind Kind { get; }

    /// <summary>
    /// The line that repeats the reason of a disabled button; the owner places it under the button when the reason matters
    /// (it stays hidden while the button works). Made on first use; a line never placed goes with the button.
    /// </summary>
    public Label ReasonLine
    {
        get
        {
            if (_reasonLine is null)
            {
                _reasonLine = UiTheme.Label(_reason, UiTheme.Muted);
                _reasonLine.Name = Name + "Reason";
                _reasonLine.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                _reasonLine.Visible = _reason.Length > 0;
            }

            return _reasonLine;
        }
    }

    private Label? _reasonLine;

    /// <summary>Why the button does not work now (empty while it works).</summary>
    public string Reason => _reason;

    /// <summary>The Kit tooltip, or null for the plain text one.</summary>
    public TipContent? Tip
    {
        get => _tip;
        set
        {
            _tip = value;
            if (value is not null && _reason.Length == 0)
            {
                TooltipText = value.Title;
            }
        }
    }

    private TipContent? _tip;

    /// <summary>The theme variation of a kind.</summary>
    public static string VariationOf(ButtonKind kind) => kind switch
    {
        ButtonKind.Primary => UiTheme.AccentButton,
        ButtonKind.Danger => UiTheme.DangerButton,
        ButtonKind.Icon => UiTheme.IconButton,
        ButtonKind.Ghost => UiTheme.GhostButton,
        _ => string.Empty,
    };

    /// <summary>Shows <paramref name="key"/> in a badge in the corner (Icon buttons; a key name such as «B»), or none for null.</summary>
    public void SetKey(string? key)
    {
        if (key is null)
        {
            if (_key is not null)
            {
                _key.Visible = false;
            }

            return;
        }

        if (_key is null)
        {
            _key = new Badge("Key", BadgeKind.Key);
            AddChild(_key);
            _key.SetAnchorsPreset(LayoutPreset.TopRight);
            _key.GrowHorizontal = GrowDirection.Begin;
        }

        _key.Text = key;
        _key.Visible = true;
    }

    /// <summary>Makes the button work.</summary>
    public void Enable()
    {
        Disabled = false;
        _reason = string.Empty;
        if (_reasonLine is not null)
        {
            _reasonLine.Visible = false;
        }

        TooltipText = _tip?.Title ?? string.Empty;
    }

    /// <summary>Disables the button with the reason (a translation key or a formatted line; required).</summary>
    public void Disable(string reason)
    {
        ArgumentException.ThrowIfNullOrEmpty(reason);
        Disabled = true;
        _reason = reason;
        TooltipText = reason;
        if (_reasonLine is not null)
        {
            _reasonLine.Text = reason;
            _reasonLine.Visible = true;
        }
    }

    public override void _Notification(int what)
    {
        // A reason line the owner never placed has no parent to free it.
        if (what == NotificationPredelete && _reasonLine is { } line && GodotObject.IsInstanceValid(line) && line.GetParent() is null)
        {
            line.Free();
        }
    }

    public override GodotObject? _MakeCustomTooltip(string forText) =>
        _tip is { } tip && _reason.Length == 0 ? KitTooltip.Build(tip) : null;
}
