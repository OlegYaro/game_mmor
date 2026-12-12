using System.Globalization;

namespace Game.Smoke;

/// <summary>
/// Metric 4 of the gauge of concept rework step 2 (wave 2.0 «Мерка», docs/concept-rework/_baseline/STEP2-GAUGE.md): the clicks of five
/// typical actions, counted on the real buttons by the smoke checks that do them — a building placed and a worker assigned
/// (<see cref="NewbieClicksSmoke"/>), six soldiers hired (<c>NewbieClicksSmoke.Hire</c>), the alarm raised with the bell
/// (<see cref="NewbieClicksSmoke"/>), somebody sent on the beaten raid's track from its letter (<c>CampaignSmoke.CheckTrack</c>; the card
/// «Итог боя» has the same one button). A window
/// opened by its key is no click; every press and every confirmation is. The bounds are the counts measured before the cuts of step 2
/// (03.12.2026): a click more fails the smoke. The route's goal is five clicks or fewer for every typical action.
/// </summary>
public static class ClickGauge
{
    /// <summary>The route's goal for every typical action (STEP2-PLAN.md §6).</summary>
    public const int RouteGoal = 5;

    /// <summary>The actions in the report's order and their bounds (the count before the cuts).</summary>
    public static readonly IReadOnlyList<(string Action, int Bound)> Actions =
    [
        ("build", 4),   // «Город» on the dock, the tab, the card, the place
        ("assign", 2),  // the building, «+»
        ("hire", 2),    // «Нанять 6», the confirmation
        ("alarm", 1),   // the bell; since step 2 wave 2.6c the announced raid raises it by itself (0)
        ("track", 1),   // «Пойти по следу» in the letter of the beaten raid
        ("interrogate", 3), // step 3b (wave 3б.12): the clan's row, «Допросить ▾», the way (the window opened by its key is none)
        ("burn_stand", 5),  // step 3b (wave 3б.12): the stand's mark, «Сжечь» (step 4 wave 4.13: «Разорить»), «Выступить», the confirmation
        ("take_camp", 5),   // step 4 (wave 4.13, A3-21): the camp's mark, «Взять», «Выступить», «Штурм!» at the field camp
    ];

    private static readonly Dictionary<string, int> _counted = new(StringComparer.Ordinal);

    /// <summary>Records the clicks of <paramref name="action"/>; returns the failure when they are above its bound, otherwise null.</summary>
    public static string? Record(string action, int clicks)
    {
        int bound = Actions.Single(a => a.Action == action).Bound;
        _counted[action] = clicks;
        return clicks > bound ? $"click gauge: «{action}» took {clicks} clicks, the bound is {bound} (the count before step 2)" : null;
    }

    /// <summary>The clicks recorded for <paramref name="action"/>, or null when no check counted it in this run.</summary>
    public static int? Of(string action) => _counted.TryGetValue(action, out int clicks) ? clicks : null;

    /// <summary>The report line: every action with its clicks and bound («–» when no check of this run counted it).</summary>
    public static string Line() => "Smoke click gauge: " + string.Join(", ", Actions.Select(a =>
        string.Create(CultureInfo.InvariantCulture, $"{a.Action} = {(Of(a.Action) is { } c ? c.ToString(CultureInfo.InvariantCulture) : "–")} (≤ {a.Bound})")))
        + string.Create(CultureInfo.InvariantCulture, $"; route goal ≤ {RouteGoal} each");
}
