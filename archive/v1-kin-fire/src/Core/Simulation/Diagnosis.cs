namespace Core.Sim;

/// <summary>How one condition of a diagnosis stands (step 4, wave 4.7, UX-40). The card shows ✓, ◆ and ✕.</summary>
public enum DiagnosisState : byte
{
    /// <summary>The condition holds (✓).</summary>
    Ok = 0,

    /// <summary>The condition holds in part or will hold by itself (◆).</summary>
    Warn = 1,

    /// <summary>The condition fails and stops the thing (✕).</summary>
    Fail = 2,
}

/// <summary>
/// One line of a «почему не работает» card (step 4, wave 4.7, UX-40): a condition by its string key (<c>ui.why.{key}</c> in the locale), how it
/// stands, and what the player may do about it (a key of the fix the game knows how to offer, or null when waiting is the only answer).
/// </summary>
/// <param name="Key">The condition's key, e.g. <c>engine.crew</c>; the game's line is <c>ui.why.</c> + the key.</param>
/// <param name="State">How the condition stands.</param>
/// <param name="Fix">The fix link's key (<c>assign</c>, <c>barracks</c>, <c>houses</c>…), or null.</param>
/// <param name="Value">A number the line may show (crew present, days of food…); 0 when the line has none.</param>
/// <param name="Need">The number the condition wants beside <paramref name="Value"/>; 0 when the line has none.</param>
public readonly record struct DiagnosisItem(string Key, DiagnosisState State, string? Fix = null, int Value = 0, int Need = 0)
{
    /// <summary>True for a line that is not a ✓.</summary>
    public bool Blocks => State != DiagnosisState.Ok;
}

/// <summary>Helpers over the ordered list of conditions the <c>Diagnose</c> functions return.</summary>
public static class Diagnoses
{
    /// <summary>True when no condition of <paramref name="items"/> fails (a ◆ is a warning, not a stop).</summary>
    public static bool Works(IReadOnlyList<DiagnosisItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return items.All(i => i.State != DiagnosisState.Fail);
    }

    /// <summary>The first condition that fails, else the first that warns, or null: what the advisor lights up.</summary>
    public static DiagnosisItem? First(IReadOnlyList<DiagnosisItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        foreach (DiagnosisItem item in items)
        {
            if (item.State == DiagnosisState.Fail)
            {
                return item;
            }
        }

        foreach (DiagnosisItem item in items)
        {
            if (item.State == DiagnosisState.Warn)
            {
                return item;
            }
        }

        return null;
    }

    /// <summary>The conditions of <paramref name="items"/> that are not ✓, in order (at most <paramref name="max"/>).</summary>
    public static IReadOnlyList<DiagnosisItem> Problems(IReadOnlyList<DiagnosisItem> items, int max)
    {
        ArgumentNullException.ThrowIfNull(items);
        return [.. items.Where(i => i.Blocks).OrderByDescending(i => i.State).Take(Math.Max(0, max))];
    }
}
