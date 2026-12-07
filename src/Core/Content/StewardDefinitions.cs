using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// Step 3a, wave 3а.6 (UX-09 «Староста», cut down to the routine and the pins): the steward's courses, <c>data/balance/steward.json</c>. Every
/// <see cref="EveryHours"/> game hours the steward of a course other than the first («ровно») sets the stock limits «держать N» that no pin
/// holds, from the data's defaults and the course's shares, and sends idle hands back to the laborers (<see cref="Economy.StewardRules"/>).
/// The course's trades want more residents while it is on (<see cref="Residents.Wants"/>). All numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="EveryHours">Game hours between two looks of the steward (from midnight on).</param>
/// <param name="ReportHour">The game hour of the day's report in the chronicle (one line a day at most, only when the steward did something).</param>
/// <param name="ReleasesPerLook">Residents the steward sends back to the laborers in one look at most.</param>
/// <param name="Courses">
/// The courses in the order the game shows them; the first is the default of a new game and does nothing (<see cref="StewardCourseDef.IsQuiet"/>).
/// </param>
public sealed record StewardBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(1, 24)] [property: Description("Game hours between two looks of the steward, from midnight on (provisional).")] int EveryHours,
    [property: Range(0, 23)] [property: Description("The game hour of the steward's daily line in the chronicle (provisional).")] int ReportHour,
    [property: Range(0, 100)] [property: Description("Residents the steward sends back to the laborers in one look at most (provisional).")] int ReleasesPerLook,
    [property: MinLength(1)] [property: Description("The courses in the order the game shows them; the first is the default and does nothing.")]
    IReadOnlyList<StewardCourseDef> Courses) : IContentDef
{
    /// <summary>The number of courses the game offers (UX-09: one knob of four positions).</summary>
    public const int CourseCount = 4;

    /// <summary>The index of course <paramref name="id"/> in <see cref="Courses"/>, or -1.</summary>
    public int IndexOf(string id)
    {
        for (int i = 0; i < Courses.Count; i++)
        {
            if (string.Equals(Courses[i].Id, id, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Checks the cross-field rules that attributes cannot express (the limits and trades are checked by the catalog).</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (Courses.Count != CourseCount)
        {
            yield return ("courses", $"The steward has {CourseCount} courses, not {Courses.Count}.");
        }

        for (int i = 0; i < Courses.Count; i++)
        {
            StewardCourseDef course = Courses[i];
            if (IndexOf(course.Id) != i)
            {
                yield return ($"courses[{i}].id", $"The course '{course.Id}' is listed twice.");
            }

            if (i == 0 && !course.IsQuiet)
            {
                yield return ($"courses[{i}]", "The first course is the default of a new game and must do nothing (no holds, trades or reserve).");
            }

            for (int h = 0; h < course.Holds.Count; h++)
            {
                if (course.Holds.Take(h).Any(o => string.Equals(o.Limit, course.Holds[h].Limit, StringComparison.Ordinal)))
                {
                    yield return ($"courses[{i}].holds[{h}].limit", $"The limit '{course.Holds[h].Limit}' is listed twice.");
                }
            }

            for (int t = 0; t < course.Trades.Count; t++)
            {
                if (course.Trades.Take(t).Any(o => string.Equals(o.Profession, course.Trades[t].Profession, StringComparison.Ordinal)))
                {
                    yield return ($"courses[{i}].trades[{t}].profession", $"The trade '{course.Trades[t].Profession}' is listed twice.");
                }
            }
        }
    }
}

/// <summary>One course of the steward (<see cref="StewardBalanceDef.Courses"/>).</summary>
/// <param name="Id">Id (also the text keys <c>steward.course.&lt;id&gt;</c> and <c>.tip</c>).</param>
/// <param name="Holds">
/// The stock limits the course holds otherwise than the data's defaults: the hold becomes the default times the share; every other limit no
/// pin holds goes back to its default.
/// </param>
/// <param name="Trades">The trades that want more residents while the course is on: the automatic want times the share.</param>
/// <param name="UpgradeReserve">
/// True when the course also keeps the town's next center in store (its next level, or the building that replaces it): what it costs of a
/// limit's items is added to the hold (the waiting blueprints add their shortfall on top as always, <see cref="Buildings.Blueprints.Shortfall"/>).
/// </param>
public sealed record StewardCourseDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Description("The stock limits the course holds otherwise than the defaults.")] IReadOnlyList<StewardHoldDef> Holds,
    [property: Description("The trades that want more residents while the course is on.")] IReadOnlyList<StewardTradeDef> Trades,
    [property: Description("True when the course keeps the town's next center (its next level, or the building that replaces it) in store on top of the holds (provisional).")] bool UpgradeReserve = false) : IContentSection
{
    /// <summary>True for a course that changes nothing: no holds, no trades, no reserve.</summary>
    [JsonIgnore]
    public bool IsQuiet => Holds.Count == 0 && Trades.Count == 0 && !UpgradeReserve;
}

/// <summary>A stock limit a course holds otherwise (<see cref="StewardCourseDef.Holds"/>).</summary>
/// <param name="Limit">The stock limit id (<see cref="LaborBalanceDef.StockLimits"/>).</param>
/// <param name="Permille">The hold in thousandths of the limit's default (its days for a food limit).</param>
public sealed record StewardHoldDef(
    [property: RegularExpression(ContentId.Pattern)] string Limit,
    [property: Range(0, 10000)] [property: Description("The hold in thousandths of the limit's default hold (provisional).")] int Permille) : IContentSection;

/// <summary>A trade that wants more residents while a course is on (<see cref="StewardCourseDef.Trades"/>).</summary>
/// <param name="Profession">The trade's profession (one of <see cref="LaborBalanceDef.Wants"/>).</param>
/// <param name="Permille">The want in thousandths of the automatic want (rounded up).</param>
public sealed record StewardTradeDef(
    [property: RegularExpression(ContentId.Pattern)] string Profession,
    [property: Range(0, 10000)] [property: Description("The trade's want in thousandths of the automatic want, rounded up (provisional).")] int Permille) : IContentSection;

/// <summary>File envelope for <c>data/balance/steward.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record StewardBalanceFile(
    IReadOnlyList<StewardBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
