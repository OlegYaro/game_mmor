using Godot;

namespace Game.Ui;

/// <summary>One item of a price: the item's content id and how many are needed.</summary>
/// <param name="Item">The item's content id (<c>wood</c>, <c>stone_block</c>, <c>gold</c>).</param>
/// <param name="Count">How many the price asks for (more than 0).</param>
public readonly record struct CostLine(string Item, int Count);

/// <summary>
/// «Чего не хватает» (UI v2 wave 3, CONTROLS §2, FINAL-SPEC §5.1): one service every price on the screen talks to. While the pointer is
/// on something that costs (an «Улучшить» button, a build tile, the build ghost), its owner calls <see cref="Show"/> with the price;
/// the top bar lights the slots of the price's groups — gold tint and «✓ 25» when there is enough, red hatching and «✕ 8 из 15» when
/// not — and <see cref="Clear"/> puts them out. The newest owner wins; clearing an owner that was replaced changes nothing, so a
/// button leaving after another one came does not put out the other's highlight. <see cref="Attach"/> wires a control's hover in
/// one line (a disabled button too: its pointer events still come). The service only holds the price; the top bar counts what
/// there is (<c>Construction.CountAvailable</c>, the treasury) every refresh. Godot-free but for <see cref="Attach"/>.
/// </summary>
public static class CostHighlight
{
    private static object? _owner;
    private static IReadOnlyList<CostLine> _lines = [];

    /// <summary>Raised when the price shown changed (a new one or none).</summary>
    public static event Action? Changed;

    /// <summary>The price shown now (empty: no highlight).</summary>
    public static IReadOnlyList<CostLine> Lines => _lines;

    /// <summary>Who shows the price now, or null.</summary>
    public static object? Owner => _owner;

    /// <summary>True while a price is shown.</summary>
    public static bool Active => _lines.Count > 0;

    /// <summary>
    /// Shows <paramref name="cost"/> for <paramref name="owner"/> (replacing whatever was shown); entries of the same item add up,
    /// entries of no count are left out. An empty price clears the owner's highlight.
    /// </summary>
    public static void Show(object owner, IEnumerable<CostLine> cost)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(cost);
        var merged = new List<CostLine>();
        foreach (CostLine line in cost)
        {
            if (line.Count <= 0 || string.IsNullOrEmpty(line.Item))
            {
                continue;
            }

            int at = merged.FindIndex(l => string.Equals(l.Item, line.Item, StringComparison.Ordinal));
            if (at >= 0)
            {
                merged[at] = merged[at] with { Count = merged[at].Count + line.Count };
            }
            else
            {
                merged.Add(line);
            }
        }

        if (merged.Count == 0)
        {
            Clear(owner);
            return;
        }

        if (ReferenceEquals(_owner, owner) && Same(merged, _lines))
        {
            return;
        }

        _owner = owner;
        _lines = merged;
        Changed?.Invoke();
    }

    /// <summary>Puts out the highlight of <paramref name="owner"/>; another owner's stays.</summary>
    public static void Clear(object owner)
    {
        if (!ReferenceEquals(_owner, owner))
        {
            return;
        }

        _owner = null;
        _lines = [];
        Changed?.Invoke();
    }

    /// <summary>Puts out any highlight (a new game, the battle mode).</summary>
    public static void Reset()
    {
        if (_owner is null && _lines.Count == 0)
        {
            return;
        }

        _owner = null;
        _lines = [];
        Changed?.Invoke();
    }

    /// <summary>
    /// Lights the price <paramref name="cost"/> gives while the pointer is on <paramref name="control"/>, and puts it out when the
    /// pointer leaves, the control hides or leaves the tree. With <paramref name="onlyWhenDisabled"/> a pressable button lights
    /// nothing (only the reason it cannot be pressed is worth showing). <paramref name="cost"/> is asked at each entry, so it may
    /// change with the control.
    /// </summary>
    public static void Attach(Control control, Func<IEnumerable<CostLine>> cost, bool onlyWhenDisabled = false)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(cost);
        control.MouseEntered += () =>
        {
            if (onlyWhenDisabled && control is BaseButton { Disabled: false })
            {
                return;
            }

            Show(control, cost());
        };
        control.MouseExited += () => Clear(control);
        control.VisibilityChanged += () =>
        {
            if (!control.IsVisibleInTree())
            {
                Clear(control);
            }
        };
        control.TreeExiting += () => Clear(control);
    }

    private static bool Same(List<CostLine> a, IReadOnlyList<CostLine> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i])
            {
                return false;
            }
        }

        return true;
    }
}
