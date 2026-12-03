using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// The pool of laborers, the player's "want N" per trade and the stock limits "hold N" (wave 1b, 02.11.2026, ADR 0021;
/// plan <c>docs/audit/03_plan.md</c> §2.B, К12), <c>data/balance/labor.json</c>. A newcomer joins the pool unless a trade
/// the player wants is short; a trade whose stock reached its limit stops gathering, and its people do hands work
/// (construction, unloading the storages' yards, planting, helping on a field while food is short) instead of digging
/// another resource. All numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="LaborerProfession">
/// The profession of the pool (an ordinary profession without job types of its own; <c>builder</c>, shown as "laborer"):
/// newcomers, residents taken off a building with "−", and the surplus of a trade when the player lowers its want.
/// </param>
/// <param name="Wants">The trades the player sets "want N" for, in the order that breaks ties between equal shortages.</param>
/// <param name="MaxWant">Largest "want N" the player may set for one trade.</param>
/// <param name="StockLimits">The stock limits, in the order the storage window lists them; every item at most once.</param>
/// <param name="BuildHelpersPerSite">Laborers that may help at one construction site at once.</param>
/// <param name="BuildActionTicks">Work ticks (at base speed) of one helper's action at a site.</param>
/// <param name="BuildHelpPermille">Construction ticks one finished action takes off the site, in thousandths of <paramref name="BuildActionTicks"/>.</param>
/// <param name="FieldHelp">
/// True: laborers help on the food fields while the food is below its hold (К12). False keeps every field to its farmers, as
/// the owner decided on 27.10.2026 ("поля обрабатывают только фермеры"); open question AL2.
/// </param>
/// <param name="WorkshopMinLaborers">
/// Step 1 of the concept rework (A1-05, 02.12.2026): a finished workshop of the player that would work but has nobody takes a
/// free laborer by itself (<see cref="Jobs.JobBoard"/>), while that leaves at least this many free laborers. -1: workshops never
/// take anybody by themselves ("+" only).
/// </param>
public sealed record LaborBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: RegularExpression(ContentId.Pattern)] [property: Description("Profession of the laborers' pool: an ordinary profession without job types of its own.")] string LaborerProfession,
    [property: Description("Trades the player sets 'want N' for, in tie order; every profession at most once.")] IReadOnlyList<WantDef> Wants,
    [property: Range(1, 1000)] [property: Description("Largest 'want N' of one trade.")] int MaxWant,
    [property: Description("Stock limits 'hold N', in the storage window's order; every item in at most one limit.")] IReadOnlyList<StockLimitDef> StockLimits,
    [property: Range(1, 16)] [property: Description("Laborers that may help at one construction site at once (provisional).")] int BuildHelpersPerSite,
    [property: Range(1, 100000)] [property: Description("Work ticks at base speed of one helper's action at a construction site (provisional).")] int BuildActionTicks,
    [property: Range(1, 100000)] [property: Description("Construction ticks one finished helper's action takes off the site, in thousandths of buildActionTicks (provisional).")] int BuildHelpPermille,
    [property: Description("Laborers help on the food fields while the food is below its hold (false: fields are the farmers' only).")] bool FieldHelp,
    [property: Range(-1, 1000)] [property: Description("A workshop that would work but has nobody takes a free laborer by itself while that leaves at least this many free laborers; -1: never, only '+' (provisional).")] int WorkshopMinLaborers = -1) : IContentDef
{
    /// <summary>A stock limit that never stops anybody ("no limit").</summary>
    public const int Unlimited = -1;

    /// <summary>A want that follows the trade's <see cref="WantDef.PerResidents"/> rule instead of a number.</summary>
    public const int AutoWant = -1;

    /// <summary>Checks the cross-field rules that attributes cannot express (references are checked by the catalog).</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        var professions = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < Wants.Count; i++)
        {
            if (!professions.Add(Wants[i].Profession))
            {
                yield return ($"wants[{i}].profession", $"Profession '{Wants[i].Profession}' has two wants.");
            }

            if (string.Equals(Wants[i].Profession, LaborerProfession, StringComparison.Ordinal))
            {
                yield return ($"wants[{i}].profession", "The laborers' own profession has no want.");
            }

            if (Wants[i].Default > MaxWant)
            {
                yield return ($"wants[{i}].default", "A default want must not exceed maxWant.");
            }

            if (Wants[i].Default == AutoWant && Wants[i].PerResidents == 0)
            {
                yield return ($"wants[{i}].default", "An automatic default want (-1) needs perResidents.");
            }

            if (Wants[i].MinLaborers > 0 && Wants[i].PerResidents == 0)
            {
                yield return ($"wants[{i}].minLaborers", "minLaborers bounds an automatic want only; it needs perResidents.");
            }
        }

        var limits = new HashSet<string>(StringComparer.Ordinal);
        var items = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < StockLimits.Count; i++)
        {
            StockLimitDef limit = StockLimits[i];
            if (!limits.Add(limit.Id))
            {
                yield return ($"stockLimits[{i}].id", $"Stock limit '{limit.Id}' is listed twice.");
            }

            if (limit.Items.Count == 0)
            {
                yield return ($"stockLimits[{i}].items", "A stock limit needs at least one item.");
            }

            for (int k = 0; k < limit.Items.Count; k++)
            {
                if (!items.Add(limit.Items[k]))
                {
                    yield return ($"stockLimits[{i}].items[{k}]", $"Item '{limit.Items[k]}' is in two stock limits.");
                }
            }

            if (limit.Hold != Unlimited && (limit.Hold < 0 || limit.Hold > limit.Max))
            {
                yield return ($"stockLimits[{i}].hold", "The default hold must be -1 (no limit) or 0..max.");
            }
        }

        for (int i = 0; i < Wants.Count; i++)
        {
            if (Wants[i].Limit is { Length: > 0 } limit && !limits.Contains(limit))
            {
                yield return ($"wants[{i}].limit", $"Stock limit '{limit}' is not listed in stockLimits.");
            }
        }
    }

    /// <summary>The index of stock limit <paramref name="id"/> in <see cref="StockLimits"/>, or -1.</summary>
    public int LimitIndexOf(string id)
    {
        for (int i = 0; i < StockLimits.Count; i++)
        {
            if (string.Equals(StockLimits[i].Id, id, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The index of the want of profession <paramref name="profession"/> in <see cref="Wants"/>, or -1.</summary>
    public int WantIndexOf(string profession)
    {
        for (int i = 0; i < Wants.Count; i++)
        {
            if (string.Equals(Wants[i].Profession, profession, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}

/// <summary>A trade the player sets "want N" for (wave 1b).</summary>
/// <param name="Profession">The trade's profession (an ordinary profession with job types, no soldier, no craftsman).</param>
/// <param name="Limit">
/// The stock limit of what the trade brings in (<see cref="LaborBalanceDef.StockLimits"/>), or empty: a trade whose stock is
/// furthest below its limit gets a free laborer first.
/// </param>
/// <param name="Default">
/// The want of a new game; <see cref="LaborBalanceDef.AutoWant"/> (-1) for the automatic want of <paramref name="PerResidents"/>.
/// </param>
/// <param name="PerResidents">
/// The automatic want (wave 1b, the owner's rule of 27.10.2026 "about six residents per farmer"): one of the trade per this many
/// residents, rounded up; 0 for none. The player sees it in the residents window and may set a number instead (or go back to
/// the automatic one); while it is automatic it is a floor, so a resident the player put into the trade by hand stays.
/// </param>
/// <param name="MinLaborers">
/// Step 1 of the concept rework (P0-01, 02.12.2026): while the want is automatic, the trade never takes a free laborer that
/// would leave fewer than this many free laborers, and a newcomer joins the laborers instead while they are fewer; so the
/// automatic wants, rounded up and half as large again while their stock is short, never take the last hands of a small camp
/// off its construction sites. 0: no floor. A number the player sets is obeyed as it is.
/// </param>
public sealed record WantDef(
    [property: RegularExpression(ContentId.Pattern)] string Profession,
    [property: RegularExpression("^([a-z][a-z0-9_]*)?$")] [property: Description("Stock limit id of what the trade brings in, or empty.")] string Limit,
    [property: Range(-1, 1000)] [property: Description("The want of a new game, -1 for the automatic one of perResidents (provisional).")] int Default,
    [property: Range(0, 1000)] [property: Description("Automatic want: one of the trade per this many residents, rounded up; 0 for none (provisional).")] int PerResidents,
    [property: Range(0, 1000)] [property: Description("While the want is automatic: free laborers the trade always leaves to the construction sites; 0 for none (provisional).")] int MinLaborers = 0);

/// <summary>A stock limit "hold N" (wave 1b, ECO-003, CTRL-006): gathering of its items stops while the stock reaches the hold.</summary>
/// <param name="Id">Stable id (saved).</param>
/// <param name="Items">The items it counts and stops; each item in at most one limit.</param>
/// <param name="Unit">
/// <c>items</c>: the hold counts the items in the storages; <c>food_days</c>: the hold is days of the settlement's food need and
/// the stock is the food units of its items (<see cref="ItemDef.FoodValue"/>).
/// </param>
/// <param name="Hold">The hold of a new game: <see cref="LaborBalanceDef.Unlimited"/> (-1) for no limit, 0 to gather none.</param>
/// <param name="Step">Step of the "−"/"+" buttons.</param>
/// <param name="Max">Largest hold the player may set.</param>
public sealed record StockLimitDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    IReadOnlyList<string> Items,
    [property: RegularExpression("^(items|food_days)$")] [property: Description("items: the hold counts items; food_days: the hold is days of the settlement's food need.")] string Unit,
    [property: Range(-1, 1000000)] [property: Description("The hold of a new game: -1 no limit, 0 gather none (provisional).")] int Hold,
    [property: Range(1, 100000)] [property: Description("Step of the window's - and + buttons.")] int Step,
    [property: Range(1, 1000000)] [property: Description("Largest hold the player may set.")] int Max)
{
    /// <summary>Unit name of item counts.</summary>
    public const string ItemsUnit = "items";

    /// <summary>Unit name of days of food.</summary>
    public const string FoodDaysUnit = "food_days";

    /// <summary>True when the hold is days of food.</summary>
    [JsonIgnore]
    public bool IsFoodDays => string.Equals(Unit, FoodDaysUnit, StringComparison.Ordinal);
}

/// <summary>File envelope for <c>data/balance/labor.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record LaborBalanceFile(
    IReadOnlyList<LaborBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
