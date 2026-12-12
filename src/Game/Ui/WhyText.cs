using System.Globalization;
using Core.Sim;

namespace Game.Ui;

/// <summary>
/// Step 4, wave 4.7 (UX-40): the words of a «почему не работает» card, Godot-free so the tests check them. A line of a diagnosis
/// (<see cref="DiagnosisItem"/>) reads <c>ui.why.{key}</c> with its numbers filled in; its fix link reads <c>ui.why.fix.{fix}</c>; its sign is
/// ✓, ◆ or ✕ by the state.
/// </summary>
public static class WhyText
{
    /// <summary>The sign of a state: ✓ holds, ◆ holds in part or by itself, ✕ stops the thing.</summary>
    public static string Sign(DiagnosisState state) => state switch
    {
        DiagnosisState.Ok => "✓",
        DiagnosisState.Warn => "◆",
        _ => "✕",
    };

    /// <summary>The translation key of a line's words.</summary>
    public static string LineKey(DiagnosisItem item) => "ui.why." + item.Key;

    /// <summary>The translation key of a fix link's label, or null for a line without one.</summary>
    public static string? FixKey(DiagnosisItem item) => item.Fix is { Length: > 0 } fix ? "ui.why.fix." + fix : null;

    /// <summary>The line's words: its translation (<paramref name="translate"/>) with {0} the line's value and {1} the value it needs.</summary>
    public static string Line(DiagnosisItem item, Func<string, string> translate)
    {
        ArgumentNullException.ThrowIfNull(translate);
        string text = translate(LineKey(item));
        return text.Contains('{', StringComparison.Ordinal) ? string.Format(CultureInfo.InvariantCulture, text, item.Value, item.Need) : text;
    }

    /// <summary>The line with its sign in front («✕ Расчёт: 1 из 3»).</summary>
    public static string WithSign(DiagnosisItem item, Func<string, string> translate) => Sign(item.State) + " " + Line(item, translate);
}
