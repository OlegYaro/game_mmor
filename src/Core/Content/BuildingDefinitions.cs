using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// A building type, <c>data/buildings/*.json</c> (ADR 0012, FR-BUILD-13). One definition per building; everything that
/// changes with the level lives in <paramref name="Levels"/>. An entity keeps the definition and its level.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Category">Build menu category.</param>
/// <param name="Footprint">Size on the tile grid, the same for every level.</param>
/// <param name="OutsideTerritory">True when the building may be placed outside the settlement territory (the first settlement center, later outposts).</param>
/// <param name="Placement">Ground rule: <c>flat</c> needs level ground.</param>
/// <param name="Rotatable">True when the player may rotate the building before placing it (swaps width and height).</param>
/// <param name="Provisional">True while the numbers are placeholders to be tuned in the M2 plan.</param>
/// <param name="Levels">Level 1 first; at least one.</param>
public sealed record BuildingDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: RegularExpression("^(housing|storage|settlement_center|food|extraction|crafting)$")] string Category,
    BuildingFootprint Footprint,
    bool OutsideTerritory,
    [property: RegularExpression("^(flat)$")] string Placement,
    bool Rotatable,
    [property: Description("True while the costs, times and capacities are placeholders; balance is tuned in the M2 plan (docs/MVP.md).")]
    bool Provisional,
    IReadOnlyList<BuildingLevelDef> Levels) : IContentDef;

/// <summary>Size of a building in tiles.</summary>
/// <param name="Width">Width in tiles.</param>
/// <param name="Height">Height in tiles.</param>
public sealed record BuildingFootprint(
    [property: Range(1, 32)] int Width,
    [property: Range(1, 32)] int Height) : IContentSection;

/// <summary>One level of a building. The cost is the extra payment over the previous level (ADR 0012).</summary>
/// <param name="Cost">Items paid for this level, in a fixed order.</param>
/// <param name="BuildTicks">Ticks to build or upgrade to this level (100 ticks are 10 seconds at 10 Hz).</param>
/// <param name="MoveTicks">Ticks to move a finished building of this level to another spot (a third of <paramref name="BuildTicks"/>).</param>
/// <param name="Requirements">Conditions to build or upgrade to this level; all must hold.</param>
/// <param name="Capacity">Resident places (housing); 0 when the building has none.</param>
/// <param name="Storage">Item stacks the building stores (storage); 0 when it has none.</param>
/// <param name="Work">Resident work done at this level (workshop buildings); null when residents do not work here.</param>
public sealed record BuildingLevelDef(
    IReadOnlyList<ItemAmountDef> Cost,
    [property: Range(1, 100000)] int BuildTicks,
    [property: Range(1, 100000)] int MoveTicks,
    IReadOnlyList<RequirementDef> Requirements,
    [property: Range(0, 1000)] int Capacity = 0,
    [property: Range(0, 100000)] int Storage = 0,
    WorkDef? Work = null) : IContentSection;

/// <summary>
/// Resident work at a building level (M3a): <paramref name="Slots"/> residents each repeat a cycle that yields items.
/// The <c>craft</c> job (M3b) takes its cycle, inputs and output from the building's recipe
/// (<see cref="RecipeDef"/>), so a workshop gives only the job and the slots. The <c>mine</c> job (M3b) gives the cycle
/// and the yield; its item is the one its vein holds (the item named like the vein kind, <c>ore</c> or <c>coal</c>).
/// Every other job gives the cycle, the item and the yield. Only a <c>farm</c> may have a <paramref name="Bonus"/>.
/// All numbers are provisional.
/// </summary>
/// <param name="Job">Job type, one of the values of <see cref="JobTypes"/>.</param>
/// <param name="Slots">Residents that can work here at once.</param>
/// <param name="CycleTicks">Ticks of one work cycle at base speed; omitted for <c>craft</c>.</param>
/// <param name="Item">Item produced per cycle (item definition id); omitted for <c>craft</c> and <c>mine</c>.</param>
/// <param name="Yield">Items produced per cycle; omitted for <c>craft</c>.</param>
/// <param name="Bonus">A second item every few cycles (a pasture's hides, M3b); only for <c>farm</c>, null without one.</param>
public sealed record WorkDef(
    [property: RegularExpression(JobTypes.Pattern)] string Job,
    [property: Range(1, 100)] int Slots,
    [property: Range(1, 1000000)]
    [property: Description("Ticks of one work cycle at base speed. Required unless the job is craft (the recipe gives it).")]
    int? CycleTicks = null,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Item produced per cycle. Required unless the job is craft (the recipe gives it) or mine (the vein gives it).")]
    string? Item = null,
    [property: Range(1, 100000)]
    [property: Description("Items produced per cycle. Required unless the job is craft (the recipe gives it).")]
    int? Yield = null,
    [property: Description("A second item every few cycles, waiting at the building until a worker with empty hands takes it to a storage. Only for the farm job.")]
    WorkBonusDef? Bonus = null) : IContentSection
{
    /// <summary>True for the workshop job: the recipe, not this section, gives the cycle, the inputs and the output.</summary>
    [JsonIgnore]
    public bool IsCraft => string.Equals(Job, JobTypes.Craft, StringComparison.Ordinal);

    /// <summary>True for the mine job: the vein under the building, not this section, gives the item.</summary>
    [JsonIgnore]
    public bool IsMine => string.Equals(Job, JobTypes.Mine, StringComparison.Ordinal);

    /// <summary>
    /// Checks that the cycle and the yield are given exactly when the job is not <c>craft</c>, the item exactly when it is
    /// neither <c>craft</c> nor <c>mine</c>, and a bonus only for <c>farm</c>, with an item other than the main one.
    /// </summary>
    /// <returns>(JSON path below the section, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        foreach ((string name, bool given, bool wanted, string source) in new[]
        {
            ("cycleTicks", CycleTicks is not null, !IsCraft, "recipe"),
            ("item", Item is not null, !IsCraft && !IsMine, IsCraft ? "recipe" : "vein"),
            ("yield", Yield is not null, !IsCraft, "recipe"),
        })
        {
            if (given && !wanted)
            {
                yield return (name, $"Work of job '{Job}' takes {name} from the building's {source}; remove it.");
            }
            else if (!given && wanted)
            {
                yield return (name, $"Work of job '{Job}' needs {name}.");
            }
        }

        if (Bonus is null)
        {
            yield break;
        }

        if (!string.Equals(Job, JobTypes.Farm, StringComparison.Ordinal))
        {
            yield return ("bonus", $"Work of job '{Job}' cannot have a bonus; only farm work can.");
        }
        else if (string.Equals(Bonus.Item, Item, StringComparison.Ordinal))
        {
            yield return ("bonus.item", $"The bonus of work '{Job}' gives '{Bonus.Item}', the work's own item; a bonus is a second item.");
        }
    }
}

/// <summary>
/// The second item of a farm (a pasture's hides, M3b): every <paramref name="EveryCycles"/>-th finished cycle of the
/// building adds <paramref name="Yield"/> <paramref name="Item"/> to what waits at the building (at most one stack). A
/// worker carries one item at a time, so the bonus is not put into the load of the main item: a farm worker that comes
/// with empty hands takes what waits to a storage first, on its own trip (ADR 0009).
/// </summary>
/// <param name="Item">Item definition id; not the work's own item.</param>
/// <param name="Yield">Items added per bonus, at most the item's stack size.</param>
/// <param name="EveryCycles">The bonus comes with every this many finished cycles of the building.</param>
public sealed record WorkBonusDef(
    [property: RegularExpression(ContentId.Pattern)] string Item,
    [property: Range(1, 100000)] int Yield,
    [property: Range(1, 1000)] int EveryCycles) : IContentSection;

/// <summary>An item and how many of it.</summary>
/// <param name="Item">Item definition id.</param>
/// <param name="Count">Number of items.</param>
public sealed record ItemAmountDef(
    [property: RegularExpression(ContentId.Pattern)] string Item,
    [property: Range(1, 100000)] int Count) : IContentSection;

/// <summary>A condition on a building level.</summary>
/// <param name="Kind"><c>era</c> (value is an era id; the settlement must have reached it) or <c>specialist</c> (value is a specialist profession id).</param>
/// <param name="Value">Id the kind refers to.</param>
public sealed record RequirementDef(
    [property: RegularExpression("^(era|specialist)$")] string Kind,
    [property: RegularExpression(ContentId.Pattern)] string Value) : IContentSection;

/// <summary>File envelope for <c>data/buildings/*.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record BuildingFile(
    IReadOnlyList<BuildingDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
