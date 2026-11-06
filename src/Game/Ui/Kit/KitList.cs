using System.Globalization;
using Godot;

namespace Game.Ui.Kit;

/// <summary>
/// A list of the Kit (iteration 2, В2, 04_ui_design.md §A6): a fixed header of columns (a click on a sortable one asks the owner
/// to sort), rows in a scroll, an empty state, group headers. From <c>list.virtualizeFrom</c> rows (60) only the rows in view
/// plus an overscan are built (<see cref="ListWindowMath"/>), with spacers for the rest, so a town of 200 costs the same as 20.
/// The owner gives the count and a fill that puts item <c>i</c> into a row.
/// </summary>
public partial class KitList : VBoxContainer
{
    private readonly IReadOnlyList<KitColumn> _columns;
    private readonly ScrollContainer _scroll;
    private readonly VBoxContainer _body;
    private readonly Control _above;
    private readonly Control _below;
    private readonly Label _empty;
    private readonly List<ListRow> _pool = [];
    private Action<ListRow, int>? _fill;
    private int _count;
    private int _first = -1;
    private int _shown = -1;
    private int _chosen = -1;

    /// <summary>A list with the id <paramref name="id"/>, the columns and the empty-state text (translation key).</summary>
    public KitList(string id, IReadOnlyList<KitColumn> columns, string emptyKey = "ui.kit.empty")
    {
        ArgumentNullException.ThrowIfNull(columns);
        KitIds.Set(this, id);
        _columns = columns;
        ThemeTypeVariation = UiTheme.TightColumn;
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ExpandFill;

        var header = new HBoxContainer { Name = "Header", MouseFilter = MouseFilterEnum.Ignore };
        for (int i = 0; i < columns.Count; i++)
        {
            int column = i;
            KitColumn c = columns[i];
            if (c.Sortable)
            {
                var button = new KitButton("Sort" + i.ToString(CultureInfo.InvariantCulture), ButtonKind.Ghost, c.TitleKey)
                {
                    CustomMinimumSize = new Vector2(c.Width, Tok.ButtonCompactHeight),
                    SizeFlagsHorizontal = c.Expand ? SizeFlags.ExpandFill : SizeFlags.Fill,
                    Alignment = HorizontalAlignment.Left,
                };
                button.Pressed += () => SortRequested?.Invoke(column);
                header.AddChild(button);
            }
            else
            {
                Label label = UiTheme.Label(c.TitleKey, UiTheme.ListHeader);
                label.Name = "Head" + i.ToString(CultureInfo.InvariantCulture);
                label.CustomMinimumSize = new Vector2(c.Width, Tok.ButtonCompactHeight);
                label.SizeFlagsHorizontal = c.Expand ? SizeFlags.ExpandFill : SizeFlags.Fill;
                label.VerticalAlignment = VerticalAlignment.Center;
                header.AddChild(label);
            }
        }

        AddChild(header);
        AddChild(new HSeparator { Name = "HeaderRule", MouseFilter = MouseFilterEnum.Ignore });
        _scroll = new ScrollContainer
        {
            Name = "Scroll",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        _body = new VBoxContainer { Name = "Rows", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _above = new Control { Name = "Above", MouseFilter = MouseFilterEnum.Ignore };
        _below = new Control { Name = "Below", MouseFilter = MouseFilterEnum.Ignore };
        _body.AddChild(_above);
        _body.AddChild(_below);
        _scroll.AddChild(_body);
        AddChild(_scroll);
        _empty = UiTheme.Label(emptyKey, UiTheme.Muted, HorizontalAlignment.Center);
        _empty.Name = "Empty";
        _empty.Visible = false;
        AddChild(_empty);
        _scroll.GetVScrollBar().ValueChanged += _ => Layout();
        _scroll.Resized += Layout;
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public KitList()
        : this("KitList", [])
    {
    }

    /// <summary>Raised with the column whose header was clicked (sortable columns only).</summary>
    public event Action<int>? SortRequested;

    /// <summary>Raised with the item index of a clicked row.</summary>
    public event Action<int>? RowPressed;

    /// <summary>The number of items.</summary>
    public int Count => _count;

    /// <summary>How many rows are built now (all below the threshold, the visible ones plus the overscan from it).</summary>
    public int BuiltRows => _shown;

    /// <summary>The row that shows item <paramref name="index"/> now, or null when it is out of view.</summary>
    public ListRow? RowOf(int index) => _shown > 0 && index >= _first && index < _first + _shown ? _pool[index - _first] : null;

    /// <summary>Shows <paramref name="count"/> items; <paramref name="fill"/> puts item <c>i</c> into a row (cells or a group header).</summary>
    public void SetItems(int count, Action<ListRow, int> fill)
    {
        _count = Math.Max(0, count);
        _fill = fill ?? throw new ArgumentNullException(nameof(fill));
        _first = -1;
        _empty.Visible = _count == 0;
        _scroll.Visible = _count > 0;
        Layout();
    }

    /// <summary>Marks item <paramref name="index"/> chosen (-1 none) and scrolls it into view.</summary>
    public void Choose(int index)
    {
        _chosen = index;
        if (index >= 0)
        {
            int top = index * Tok.RowHeight;
            if (top < _scroll.ScrollVertical || top + Tok.RowHeight > _scroll.ScrollVertical + _scroll.Size.Y)
            {
                _scroll.ScrollVertical = Math.Max(0, top - (int)(_scroll.Size.Y / 2));
            }
        }

        _first = -1;
        Layout();
    }

    // Builds the rows of the window in view and sizes the spacers for the rest.
    private void Layout()
    {
        if (_fill is null)
        {
            return;
        }

        int rowHeight = Tok.RowHeight;
        (int first, int shown) = ListWindowMath.Window(_count, rowHeight, _scroll.ScrollVertical, _scroll.Size.Y, Tok.List);
        if (first == _first && shown == _shown)
        {
            return;
        }

        while (_pool.Count < shown)
        {
            var row = new ListRow("Row" + _pool.Count.ToString(CultureInfo.InvariantCulture), _columns);
            row.Pressed += r => RowPressed?.Invoke(r.Index);
            _pool.Add(row);
            _body.AddChild(row);
            _body.MoveChild(_below, -1);
        }

        for (int i = 0; i < _pool.Count; i++)
        {
            ListRow row = _pool[i];
            bool used = i < shown;
            row.Visible = used;
            if (used)
            {
                row.Index = first + i;
                row.SetGroup(null);
                _fill(row, first + i);
                row.SetChosen(first + i == _chosen);
            }
        }

        _first = first;
        _shown = shown;
        _above.CustomMinimumSize = new Vector2(0, first * rowHeight);
        _below.CustomMinimumSize = new Vector2(0, Math.Max(0, _count - first - shown) * rowHeight);
    }
}
