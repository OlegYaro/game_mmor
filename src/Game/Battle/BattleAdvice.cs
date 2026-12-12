using System.Globalization;
using Core.Sim;
using Game.Ui;

namespace Game.Battle;

/// <summary>One line of the advisor of a paused battle: who is stuck and why (the words of <see cref="WhyText"/>), or a regiment waiting for the sign.</summary>
/// <param name="Subject">The translation key of the engine's name, or empty for a line about the regiments.</param>
/// <param name="Item">The condition that holds it up; for the sign — the key <c>advice.sign</c> with the regiments waiting as its value.</param>
public readonly record struct AdviceLine(string Subject, DiagnosisItem Item)
{
    /// <summary>The line as the HUD shows it («Катапульта: нет камней»).</summary>
    public string Text(Func<string, string> translate)
    {
        ArgumentNullException.ThrowIfNull(translate);
        string why = WhyText.Line(Item, translate);
        return Subject.Length == 0 ? why : string.Create(CultureInfo.InvariantCulture, $"{translate(Subject)}: {why}");
    }
}

/// <summary>
/// Step 4, wave 4.7 (A3-24): the advisor of a paused battle lights up one or two things that hold the army up — the first condition of an
/// engine's diagnosis that fails (a catapult without stones, without its crew), else one that warns, and the regiments that wait for the
/// player's sign. Godot-free: the HUD gives the diagnoses, the tests check the pick.
/// </summary>
public static class BattleAdvice
{
    /// <summary>Most lines the advisor shows at once.</summary>
    public const int MaxLines = 2;

    /// <summary>The key of the line about the regiments waiting for the sign.</summary>
    public const string SignKey = "advice.sign";

    /// <summary>
    /// Up to <see cref="MaxLines"/> lines: the regiments waiting for the sign first (the player can do it with one button), then the engines in
    /// the given order, each with the first condition of its diagnosis that is not a ✓ (failing before warning), an engine that works skipped.
    /// </summary>
    public static IReadOnlyList<AdviceLine> Pick(IEnumerable<(string Subject, IReadOnlyList<DiagnosisItem> Items)> engines, int waitingForSign)
    {
        ArgumentNullException.ThrowIfNull(engines);
        var lines = new List<AdviceLine>();
        if (waitingForSign > 0)
        {
            lines.Add(new AdviceLine(string.Empty, new DiagnosisItem(SignKey, DiagnosisState.Warn, "sign", waitingForSign)));
        }

        foreach ((string subject, IReadOnlyList<DiagnosisItem> items) in engines)
        {
            if (lines.Count >= MaxLines)
            {
                break;
            }

            if (Diagnoses.First(items) is { } first)
            {
                lines.Add(new AdviceLine(subject, first));
            }
        }

        return lines;
    }
}
