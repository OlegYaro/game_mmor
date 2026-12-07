using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Sim;

namespace Game.Ui;

/// <summary>One stock limit the steward's course holds otherwise than the default (<see cref="StewardText.Holds"/>).</summary>
/// <param name="Limit">The limit's id.</param>
/// <param name="Hold">The hold the course gives it.</param>
/// <param name="Pinned">True when the player pinned it (the steward leaves it at the player's hold).</param>
public readonly record struct StewardHold(string Limit, int Hold, bool Pinned);

/// <summary>
/// Step 3a, wave 3а.6 (UX-09 «Староста»): the words and choices of the steward in the window «Город» — the four courses (page «Люди»), what
/// the chosen one holds, and the pin of a stock limit (page «Склад») or a workplace (page «Назначения»). Godot-free (tested); the windows
/// translate the keys and send <see cref="SetStewardCourseCommand"/> and <see cref="PinCommand"/>.
/// </summary>
public static class StewardText
{
    /// <summary>The key of a course's name: <c>steward.course.&lt;id&gt;</c>.</summary>
    public static string NameKey(string course) => "steward.course." + course;

    /// <summary>The key of a course's explanation: <c>steward.course.&lt;id&gt;.tip</c>.</summary>
    public static string TipKey(string course) => NameKey(course) + ".tip";

    /// <summary>The name keys of the courses in the data's order (the options of the switch).</summary>
    public static IReadOnlyList<string> CourseKeys(ContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return [.. content.Steward.Courses.Select(c => NameKey(c.Id))];
    }

    /// <summary>The index of the course now (the option the switch shows).</summary>
    public static int CourseIndex(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World?.StewardCourse ?? StewardRules.DefaultCourse;
    }

    /// <summary>The command of option <paramref name="index"/> of the switch, or null for the course already on or an index out of range.</summary>
    public static SetStewardCourseCommand? Choose(Simulation sim, int index)
    {
        ArgumentNullException.ThrowIfNull(sim);
        IReadOnlyList<StewardCourseDef> courses = sim.Content.Steward.Courses;
        return (uint)index >= (uint)courses.Count || index == CourseIndex(sim) ? null : new SetStewardCourseCommand(courses[index].Id);
    }

    /// <summary>
    /// The limits the course now holds otherwise than their defaults, and those the player pinned away from their defaults, in the data's
    /// order (empty under «ровно»): the hold that stands — the course's, or the player's own for a pinned one — and whether he pinned it.
    /// </summary>
    public static IReadOnlyList<StewardHold> Holds(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !StewardRules.IsActive(sim))
        {
            return [];
        }

        var holds = new List<StewardHold>();
        IReadOnlyList<StockLimitDef> limits = sim.Content.Labor.StockLimits;
        for (int i = 0; i < limits.Count; i++)
        {
            // A pinned limit shows the player's own hold; the others the course's.
            bool pinned = world.IsPinned(i);
            int hold = pinned && i < world.StockHolds.Count ? world.StockHolds[i] : StewardRules.HoldFor(sim, i);
            if (StewardRules.HoldFor(sim, i) != limits[i].Hold || hold != limits[i].Hold)
            {
                holds.Add(new StewardHold(limits[i].Id, hold, pinned));
            }
        }

        return holds;
    }

    /// <summary>True when the player pinned stock limit <paramref name="limitId"/>.</summary>
    public static bool IsPinned(Simulation sim, string limitId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int index = sim.Content.Labor.LimitIndexOf(limitId ?? string.Empty);
        return index >= 0 && sim.World is { } world && world.IsPinned(index);
    }

    /// <summary>True when the player pinned workplace <paramref name="building"/>.</summary>
    public static bool IsPinned(Simulation sim, EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.IsPinned(building);
    }

    /// <summary>The command a press of a pin sends: it pins what is free and gives back what is pinned.</summary>
    public static PinCommand Toggle(Simulation sim, string limitId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return new PinCommand(limitId, EntityId.None, !IsPinned(sim, limitId));
    }

    /// <summary>The command a press of a workplace's pin sends.</summary>
    public static PinCommand Toggle(Simulation sim, EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return new PinCommand(string.Empty, building, !IsPinned(sim, building));
    }

    /// <summary>
    /// The tooltip key of a pin: pinned — «закреплено вами» (of a hold or of a crew); free — the steward leads it, or under «ровно» the
    /// player leads everything anyway and the pin only keeps it for a later course.
    /// </summary>
    public static string PinTipKey(bool pinned, bool stewardActive, bool building) =>
        (pinned, stewardActive, building) switch
        {
            (true, _, false) => "ui.steward.pin.limit_on",
            (true, _, true) => "ui.steward.pin.building_on",
            (false, true, false) => "ui.steward.pin.limit_off",
            (false, true, true) => "ui.steward.pin.building_off",
            (false, false, false) => "ui.steward.pin.limit_quiet",
            _ => "ui.steward.pin.building_quiet",
        };
}
