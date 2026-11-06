using System.Globalization;
using Godot;

namespace Game.Ui.Kit;

/// <summary>A column of a <see cref="KitList"/>.</summary>
/// <param name="TitleKey">The header (translation key).</param>
/// <param name="Width">The width in layout pixels (a token or a multiple of the grid); 0 with <paramref name="Expand"/> takes the rest.</param>
/// <param name="Expand">The column takes the space left.</param>
/// <param name="Sortable">A click on the header asks the owner to sort by it.</param>
public sealed record KitColumn(string TitleKey, int Width, bool Expand = false, bool Sortable = false);

/// <summary>
/// One row of a <see cref="KitList"/> (iteration 2, В2): cells of text in the list's column widths, the hover and chosen frames,
/// or a group header across the row. The list reuses rows, so a row only shows what <see cref="KitList"/>'s fill puts in it.
/// </summary>
public partial class ListRow : PanelContainer
{
    private readonly HBoxContainer _cells;
    private readonly Label _group;
    private bool _hover;
    private bool _chosen;

    /// <summary>A row with the id <paramref name="id"/> and one cell per column.</summary>
    public ListRow(string id, IReadOnlyList<KitColumn> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        KitIds.Set(this, id);
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(0, Tok.RowHeight);
        ThemeTypeVariation = UiTheme.RowPanel;
        _cells = new HBoxContainer { Name = "Cells", MouseFilter = MouseFilterEnum.Ignore };
        for (int i = 0; i < columns.Count; i++)
        {
            Label cell = UiTheme.Label(string.Empty);
            cell.Name = "Cell" + i.ToString(CultureInfo.InvariantCulture);
            cell.CustomMinimumSize = new Vector2(columns[i].Width, 0);
            cell.SizeFlagsHorizontal = columns[i].Expand ? SizeFlags.ExpandFill : SizeFlags.Fill;
            cell.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            cell.ClipText = true;
            cell.VerticalAlignment = VerticalAlignment.Center;
            _cells.AddChild(cell);
        }

        _group = UiTheme.Label(string.Empty, UiTheme.ListHeader);
        _group.Name = "Group";
        _group.Visible = false;
        AddChild(_cells);
        AddChild(_group);
        MouseEntered += () => SetHover(true);
        MouseExited += () => SetHover(false);
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public ListRow()
        : this("ListRow", [])
    {
    }

    /// <summary>Raised when the row is clicked (not for a group header).</summary>
    public event Action<ListRow>? Pressed;

    /// <summary>The index of the item the row shows now (set by the list).</summary>
    public int Index { get; internal set; } = -1;

    /// <summary>True while the row is a group header.</summary>
    public bool IsGroup => _group.Visible;

    /// <summary>The text of a cell (smoke tests).</summary>
    public string CellText(int column) => _cells.GetChild<Label>(column).Text;

    /// <summary>Sets a cell's text and its label variation (null: body text).</summary>
    public void SetCell(int column, string text, string? variation = null)
    {
        Label cell = _cells.GetChild<Label>(column);
        cell.Text = text;
        cell.ThemeTypeVariation = variation ?? string.Empty;
    }

    /// <summary>Shows the row as an item (cells) or as a group header with <paramref name="title"/>.</summary>
    public void SetGroup(string? title)
    {
        _group.Visible = title is not null;
        _group.Text = title ?? string.Empty;
        _cells.Visible = title is null;
        MouseDefaultCursorShape = title is null ? CursorShape.PointingHand : CursorShape.Arrow;
    }

    /// <summary>Marks the row chosen.</summary>
    public void SetChosen(bool chosen)
    {
        _chosen = chosen;
        Restyle();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (!IsGroup && @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            Pressed?.Invoke(this);
            AcceptEvent();
        }
    }

    private void SetHover(bool hover)
    {
        _hover = hover;
        Restyle();
    }

    private void Restyle() =>
        ThemeTypeVariation = _chosen ? UiTheme.RowChosenPanel : _hover && !IsGroup ? UiTheme.RowHoverPanel : UiTheme.RowPanel;
}
