using Core.Content;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>Widths of the stock table's columns (tokens only): the header and every row of the Storage window use them.</summary>
public static class StockColumns
{
    /// <summary>The item's icon.</summary>
    public static int Icon => Tok.IconM;

    /// <summary>The item's name (takes the space left, at least this).</summary>
    public static int Name => Tok.IconXl * 3;

    /// <summary>"На складах".</summary>
    public static int Stored => Tok.IconXl * 2;

    /// <summary>"За день".</summary>
    public static int PerDay => Tok.IconXl + Tok.IconL;

    /// <summary>"Держать": the stepper, the unit, "∞" and the line that says what stands.</summary>
    public static int Hold => Tok.IconXl * 7;

    /// <summary>"!" (a shortage).</summary>
    public static int Alert => Tok.ButtonHeight;
}

/// <summary>
/// One item of the Storage window's stock table (iteration 2, B3): the icon, the name, how many the storages hold, the net change
/// per day (green +N, red −N, «нет данных» before the first full day), the "hold N" control (adopted from the
/// <see cref="StockLimitList"/>) and "!" when the item is short. The hover tooltip is the Kit tooltip with the item's "from / to"
/// (<see cref="TipSource"/>), so "where do the boards go" costs no click.
/// </summary>
public partial class StockRow : PanelContainer
{
    private readonly Label _name;
    private readonly Label _stored;
    private readonly Label _perDay;
    private readonly HBoxContainer _hold;
    private readonly Badge _alert;
    private int _storedValue = -1;
    private string _perDayText = string.Empty;
    private string _perDayVariation = string.Empty;
    private bool _hover;

    /// <summary>The row of <paramref name="item"/>; <paramref name="nameKey"/> is the translation key of its name.</summary>
    public StockRow(string id, DefId item, string nameKey, Texture2D? icon)
    {
        KitIds.Set(this, id);
        Item = item;
        NameKey = nameKey;
        Icon = icon;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(0, Tok.RowHeight);
        ThemeTypeVariation = UiTheme.RowPanel;
        var cells = new HBoxContainer { Name = "Cells", MouseFilter = MouseFilterEnum.Ignore };
        var picture = new TextureRect
        {
            Name = "Icon",
            Texture = icon,
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(StockColumns.Icon, StockColumns.Icon),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        _name = Cell("Name", string.Empty, null, HorizontalAlignment.Left, StockColumns.Name);
        _name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _stored = Cell("Stored", string.Empty, UiTheme.Strong, HorizontalAlignment.Right, StockColumns.Stored);
        _perDay = Cell("PerDay", string.Empty, UiTheme.Muted, HorizontalAlignment.Right, StockColumns.PerDay);
        _hold = new HBoxContainer { Name = "Hold", MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(StockColumns.Hold, 0) };
        _alert = new Badge("Alert", BadgeKind.Alert) { Visible = false };
        var alertSlot = new CenterContainer { Name = "AlertSlot", MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(StockColumns.Alert, 0) };
        alertSlot.AddChild(_alert);
        cells.AddChild(picture);
        cells.AddChild(_name);
        cells.AddChild(_stored);
        cells.AddChild(_perDay);
        cells.AddChild(_hold);
        cells.AddChild(alertSlot);
        AddChild(cells);
        MouseEntered += () => SetHover(true);
        MouseExited += () => SetHover(false);
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public StockRow()
        : this("StockRow", new DefId(0), string.Empty, null)
    {
    }

    /// <summary>The item the row shows.</summary>
    public DefId Item { get; }

    /// <summary>The translation key of the item's name.</summary>
    public string NameKey { get; }

    /// <summary>The item's icon, or null.</summary>
    public Texture2D? Icon { get; }

    /// <summary>Items in the storages as shown, or -1 before the first <see cref="Set"/>.</summary>
    public int StoredValue => _storedValue;

    /// <summary>Makes the Kit tooltip of the row when the pointer rests on it, or null for none.</summary>
    public Func<TipContent?>? TipSource { get; set; }

    /// <summary>The name as shown (smoke tests).</summary>
    public string NameText => _name.Text;

    /// <summary>The "on the storages" number as shown (smoke tests).</summary>
    public string StoredText => _stored.Text;

    /// <summary>The "per day" cell as shown (smoke tests).</summary>
    public string PerDayText => _perDay.Text;

    /// <summary>True while the "!" is shown.</summary>
    public bool IsShort => _alert.Visible;

    /// <summary>Puts the "hold N" control of the item's limit in the row (null: the item has no limit of its own).</summary>
    public void SetHold(Control? cell)
    {
        if (cell is null)
        {
            return;
        }

        if (cell.GetParent() is { } parent && parent != _hold)
        {
            parent.RemoveChild(cell);
        }

        if (cell.GetParent() is null)
        {
            _hold.AddChild(cell);
        }
    }

    /// <summary>Says in the hold column that the item shares the limit named in <paramref name="text"/> (a row without a control of its own).</summary>
    public void SetHoldNote(string text)
    {
        if (_hold.GetChildCount() == 0)
        {
            _hold.AddChild(UiTheme.Label(text, UiTheme.Muted));
        }
        else if (_hold.GetChild(0) is Label note)
        {
            note.Text = text;
        }
    }

    /// <summary>Shows the name (translated by the caller on a language change).</summary>
    public void SetItemName(string text)
    {
        _name.Text = text;
        TooltipText = text;
    }

    /// <summary>Shows what the row says now.</summary>
    /// <param name="stored">Items in the storages.</param>
    /// <param name="perDay">The per-day text («+12», «−4», «0», «нет данных»).</param>
    /// <param name="perDayVariation">The label variation of that text (green, red, muted).</param>
    /// <param name="alert">True: the item is short.</param>
    public void Set(int stored, string perDay, string perDayVariation, bool alert)
    {
        if (stored != _storedValue)
        {
            _storedValue = stored;
            _stored.Text = stored.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        if (!string.Equals(perDay, _perDayText, StringComparison.Ordinal))
        {
            _perDayText = perDay;
            _perDay.Text = perDay;
        }

        if (!string.Equals(perDayVariation, _perDayVariation, StringComparison.Ordinal))
        {
            _perDayVariation = perDayVariation;
            _perDay.ThemeTypeVariation = perDayVariation;
        }

        _alert.Visible = alert;
    }

    public override GodotObject? _MakeCustomTooltip(string forText) => TipSource?.Invoke() is { } tip ? KitTooltip.Build(tip) : null;

    private static Label Cell(string name, string text, string? variation, HorizontalAlignment align, int width)
    {
        Label label = UiTheme.Label(text, variation, align);
        label.Name = name;
        label.CustomMinimumSize = new Vector2(width, 0);
        label.VerticalAlignment = VerticalAlignment.Center;
        return label;
    }

    private void SetHover(bool hover)
    {
        _hover = hover;
        ThemeTypeVariation = _hover ? UiTheme.RowHoverPanel : UiTheme.RowPanel;
    }
}
