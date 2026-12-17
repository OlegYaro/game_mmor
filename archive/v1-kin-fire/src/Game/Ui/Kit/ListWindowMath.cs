namespace Game.Ui.Kit;

/// <summary>
/// Which rows of a long list are built (iteration 2, В2, 04_ui_design.md §A6): below the data's threshold every row is; from it
/// on only the rows in view plus an overscan above and below, so a town of 200 residents costs as much as one of 20. Plain C#
/// without Godot: the tests check it.
/// </summary>
public static class ListWindowMath
{
    /// <summary>
    /// The first row built and how many, for <paramref name="total"/> rows of <paramref name="rowHeight"/> pixels scrolled by
    /// <paramref name="scroll"/> in a view <paramref name="viewHeight"/> high.
    /// </summary>
    public static (int First, int Count) Window(int total, int rowHeight, float scroll, float viewHeight, ThemeList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (total <= 0)
        {
            return (0, 0);
        }

        if (total < list.VirtualizeFrom || rowHeight <= 0)
        {
            return (0, total);
        }

        int first = Math.Max(0, (int)MathF.Floor(Math.Max(0f, scroll) / rowHeight) - list.Overscan);
        int end = Math.Min(total, (int)MathF.Ceiling((Math.Max(0f, scroll) + Math.Max(0f, viewHeight)) / rowHeight) + list.Overscan);
        return first >= end ? (Math.Min(first, total - 1), 1) : (first, end - first);
    }
}
