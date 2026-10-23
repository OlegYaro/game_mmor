namespace Game.Ui;

/// <summary>
/// Where the minimap sits (bottom right) and how big its slot is: 2:1 like the map's diamond, so no half of the slot is empty.
/// The build menu, the inspector and the command panel keep clear of it with these numbers.
/// </summary>
public static class MinimapLayout
{
    /// <summary>Width of the minimap slot in design pixels (1920×1080 space).</summary>
    public const int SlotWidth = 360;

    /// <summary>Height of the minimap slot.</summary>
    public const int SlotHeight = 192;

    /// <summary>Gap between the slot and the screen edges.</summary>
    public const int Margin = 16;

    /// <summary>Space the right column (minimap, inspector) takes from the right edge, gaps included.</summary>
    public const int ColumnClear = SlotWidth + (2 * Margin);
}
