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
/// <param name="Replaces">
/// Settlement centers only: the center type this one replaces (the town hall replaces the campfire). It may be placed
/// while the settlement's center is of that type and finished; the old center is then taken down with the demolition
/// refund and the new one is built where the player puts it (<see cref="Buildings.Construction.ReplacedCenter"/>).
/// </param>
/// <param name="PlayerBuildable">
/// False for buildings the player cannot place (faction camp buildings; the M4 walls, gates, towers and barracks until
/// their slice brings rules and art): the build menu hides them and a placement order is refused
/// (<see cref="Buildings.BuildResult.NotBuildable"/>). Default true.
/// </param>
/// <param name="RaceVariantOf">
/// Iteration 2 (I2): the player's building this faction building is the race's variant of; only for a building the player
/// cannot place (<see cref="PlayerBuildable"/> false). Null for none.
/// </param>
public sealed record BuildingDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: RegularExpression("^(housing|storage|settlement_center|food|extraction|crafting|defense|military|trade|luxury)$")] string Category,
    BuildingFootprint Footprint,
    bool OutsideTerritory,
    [property: RegularExpression("^(flat)$")] string Placement,
    bool Rotatable,
    [property: Description("True while the costs, times and capacities are placeholders; balance is tuned in the M2 plan (docs/MVP.md).")]
    bool Provisional,
    IReadOnlyList<BuildingLevelDef> Levels,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Settlement centers only: id of the center type this one replaces (placed while that center stands finished; the old one is taken down with the demolition refund).")]
    string? Replaces = null,
    [property: Description("False for buildings the player cannot place (faction camp buildings, M4 buildings before their slice): hidden in the build menu, placement refused. Default true.")]
    bool PlayerBuildable = true,
    [property: Description("Wave 3 (MOT-003, CON-010): most buildings of this type the player's settlement may have in each era, in era order (camp, village, town, fortress); finished and unfinished ones count. Omitted: no limit.")]
    IReadOnlyList<int>? EraLimits = null,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Iteration 2 (I2): for a faction building the player cannot place, the building the player has that this is the race's variant of (the human hall and the chieftain's hall are town halls, the orc hut is a house, the orc bonfire is a campfire); the inspector names it. Omitted: no such building.")]
    string? RaceVariantOf = null) : IContentDef
{
    /// <summary>Most buildings of this type in the era of order <paramref name="eraOrder"/> (1-based); -1 without a limit.</summary>
    public int LimitIn(int eraOrder) =>
        EraLimits is { Count: > 0 } limits ? limits[Math.Clamp(eraOrder, 1, limits.Count) - 1] : -1;
}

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
/// <param name="Era">
/// Settlement centers only (required there): the highest era this finished level lets the settlement reach. The era is
/// the population's era capped by it (FR-TECH-03: population and key building, <see cref="Buildings.Construction.CurrentEra"/>).
/// </param>
/// <param name="Defense">Fortification of this level (M4: wall, gate, tower, wall stairs, camp hall); null for other buildings.</param>
/// <param name="Garrison">Soldiers assigned to this level (M4: barracks, tower); null when it has none.</param>
/// <param name="TerritoryRadius">
/// Outposts only (P-58): the radius in tiles of the territory disc around the building's middle tile; buildings may stand
/// in it as in the center's territory (<see cref="Buildings.Outposts"/>). 0 for every other building.
/// </param>
public sealed record BuildingLevelDef(
    IReadOnlyList<ItemAmountDef> Cost,
    [property: Range(1, 100000)] int BuildTicks,
    [property: Range(1, 100000)] int MoveTicks,
    IReadOnlyList<RequirementDef> Requirements,
    [property: Range(0, 1000)] int Capacity = 0,
    [property: Range(0, 100000)] int Storage = 0,
    WorkDef? Work = null,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Settlement centers only (required there): the highest era this finished level lets the settlement reach (the population's era is capped by it).")]
    string? Era = null,
    [property: Description("Fortification of this level (M4): kind, height raise, cover, health, Defense, range bonus. Provisional.")]
    DefenseDef? Defense = null,
    [property: Description("Soldiers assigned to this level (M4): their profession and the places. Provisional.")]
    GarrisonDef? Garrison = null,
    [property: Range(0, 4096)]
    [property: Description("Outposts only (P-58): radius in tiles of the territory around the building; other buildings may stand in it. 0 for every other building. Provisional.")]
    int TerritoryRadius = 0,
    [property: Description("Wave 3 (К13): a luxury building (tavern, chapel) at this level: its pull on newcomers and its weekly feast paid in gold. Provisional.")]
    LuxuryDef? Luxury = null,
    [property: Description("Wave 4b (Г4): the tavern's rumour of ruins and its veteran for hire at this level. Provisional.")]
    TavernDef? Tavern = null) : IContentSection;

/// <summary>
/// The tavern's offers (wave 4b, Г4, 05_progression §3.1–3.2 and §9 п. 5, 06_plan Г4; <see cref="Economy.TavernRules"/>): one kind of rumour,
/// «where are ruins with a blueprint», for <paramref name="RumourGold"/> at most once in <paramref name="RumourCooldownDays"/> days, which
/// explores <paramref name="RumourRevealTiles"/> around the nearest ruins not opened and not explored yet; and a veteran, a resident who
/// comes armed as <paramref name="VeteranProfession"/>, for the era's <paramref name="VeteranGoldByEra"/> at most once in
/// <paramref name="VeteranCooldownDays"/> days: he takes a place in a barracks and a weapon out of the storages and does not count towards
/// the population threshold of the eras (critic В2).
/// </summary>
/// <param name="RumourGold">Gold a rumour costs.</param>
/// <param name="RumourCooldownDays">Days after a rumour before the next one.</param>
/// <param name="RumourRevealTiles">Radius in tiles explored around the ruins the rumour names.</param>
/// <param name="VeteranGoldByEra">Gold a veteran costs in each era (camp, village, town, fortress); 0: not offered in that era.</param>
/// <param name="VeteranCooldownDays">Days after a veteran before the next one.</param>
/// <param name="VeteranProfession">The soldier's profession a veteran comes as (a recruit of <see cref="SoldierRulesDef.Recruits"/>).</param>
public sealed record TavernDef(
    [property: Range(0, 100000)] [property: Description("Gold a rumour of ruins costs (provisional).")] int RumourGold,
    [property: Range(1, 365)] [property: Description("Days after a rumour before the next one (provisional).")] int RumourCooldownDays,
    [property: Range(1, 64)] [property: Description("Radius in tiles explored around the ruins the rumour names (provisional).")] int RumourRevealTiles,
    [property: ItemRange(0, 100000)] [property: Description("Gold a veteran costs in each era (camp, village, town, fortress); 0: not offered in that era (provisional).")] IReadOnlyList<int> VeteranGoldByEra,
    [property: Range(1, 365)] [property: Description("Days after a veteran before the next one (provisional).")] int VeteranCooldownDays,
    [property: RegularExpression(ContentId.Pattern)] [property: Description("The soldier's profession a veteran comes as (a recruit of combat.json soldiers).")] string VeteranProfession) : IContentSection
{
    /// <summary>Gold a veteran costs in the era of order <paramref name="eraOrder"/> (1-based; the last entry for a later era); 0: not offered.</summary>
    public int VeteranGoldIn(int eraOrder) =>
        VeteranGoldByEra is { Count: > 0 } gold ? Math.Max(0, gold[Math.Clamp(eraOrder, 1, gold.Count) - 1]) : 0;
}

/// <summary>
/// A range every number of a list must keep (stream 7-F; the list's own <see cref="RangeAttribute"/> cannot say it): checked on loading,
/// and the schema generator writes it as the items' <c>minimum</c> and <c>maximum</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class ItemRangeAttribute(int minimum, int maximum) : ValidationAttribute("Every number must be between {1} and {2}.")
{
    /// <summary>The least number allowed.</summary>
    public int Minimum { get; } = minimum;

    /// <summary>The greatest number allowed.</summary>
    public int Maximum { get; } = maximum;

    /// <inheritdoc/>
    public override bool IsValid(object? value) => value is not IEnumerable<int> numbers || numbers.All(n => n >= Minimum && n <= Maximum);

    /// <inheritdoc/>
    public override string FormatErrorMessage(string name) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, ErrorMessageString, name, Minimum, Maximum);
}

/// <summary>
/// A luxury building's level (wave 3, К13, plan §2.E п. 5; <see cref="Economy.Luxury"/>): while it stands finished it adds
/// <paramref name="ArrivalPoints"/> to the newcomers' chance; once a week, on <paramref name="FeastDayOfWeek"/>, at the second
/// arrival hour it holds a feast for <paramref name="FeastGoldPerResident"/> × residents gold out of the treasury (not held
/// without the gold), which opens that roll and adds <paramref name="FeastArrivalPoints"/> to it.
/// </summary>
/// <param name="ArrivalPoints">Arrival chance points while it stands.</param>
/// <param name="FeastGoldPerResident">Gold a feast costs per resident.</param>
/// <param name="FeastArrivalPoints">Arrival chance points of the feast's roll.</param>
/// <param name="FeastDayOfWeek">Day of the week of the feast (0-based, <see cref="TimeBalanceDef.DaysPerWeek"/>).</param>
public sealed record LuxuryDef(
    [property: Range(0, 100)] [property: Description("Arrival chance points while the building stands (provisional).")] int ArrivalPoints,
    [property: Range(0, 10000)] [property: Description("Gold a feast costs per resident (provisional).")] int FeastGoldPerResident,
    [property: Range(0, 100)] [property: Description("Arrival chance points of the feast day's second roll, which the feast opens (provisional).")] int FeastArrivalPoints,
    [property: Range(0, 99)] [property: Description("Day of the week (0-based) of the feast (provisional).")] int FeastDayOfWeek) : IContentSection;

/// <summary>
/// Fortification of a building level (M4, ADR 0014, <c>docs/research/siege-walls.md</c>). A raised tile is a surface
/// the fighters walk on (<paramref name="Raise"/> steps above the ground); a gate is passable for its own side and a
/// breach tile for the other; a tower or a wall gives cover against shots from below. Provisional.
/// </summary>
/// <param name="Kind"><c>wall</c>, <c>gate</c>, <c>tower</c>, <c>stairs</c> (stairs onto the wall) or <c>hall</c> (a camp's center).</param>
/// <param name="Raise">Height steps added to the ground of the footprint, 0..3 (wall and tower 2, stairs 1, gate and hall 0).</param>
/// <param name="CoverPermille">Chance in thousandths that a shot from below hits the battlements instead of a fighter on it.</param>
/// <param name="Hp">Health (a gate's strength; walls are not damaged in the MVP, a hall falls when it reaches 0).</param>
/// <param name="Defense">Defense against blows (a gate).</param>
/// <param name="RangeBonus">Tiles of range added to a shooter standing on it (a tower).</param>
public sealed record DefenseDef(
    [property: RegularExpression("^(wall|gate|tower|stairs|hall)$")] string Kind,
    [property: Range(0, 3)] int Raise,
    [property: Range(0, 1000)] int CoverPermille,
    [property: Range(0, 1000000)] int Hp,
    [property: Range(0, 100)] int Defense,
    [property: Range(0, 16)] int RangeBonus) : IContentSection;

/// <summary>
/// Soldiers of a building level (M4): residents assigned to it (<c>assign_worker</c>, <c>recruit_soldier</c>) are of one of
/// these professions. A barracks takes guards and archers (25.10.2026, owner's decision: the archer belongs to the barracks
/// and drills there), a tower archers, an outpost guards.
/// </summary>
/// <param name="Professions">
/// The soldiers' profession ids it takes (<c>guard</c>, <c>archer</c>), at least one; the first is the one <c>assign_worker</c>
/// +1 and the automatic recruiting make (<see cref="Jobs.GarrisonOrder.AutoRecruit"/>).
/// </param>
/// <param name="Slots">Places, shared by all its professions.</param>
public sealed record GarrisonDef(
    [property: Description("The soldiers' professions it takes (at least one); the first is the one assign_worker +1 and the automatic recruiting make.")]
    IReadOnlyList<string> Professions,
    [property: Range(1, 100)] int Slots) : IContentSection
{
    /// <summary>The first of <see cref="Professions"/> (empty when the list is, which the content check refuses).</summary>
    public string Profession => Professions is { Count: > 0 } list ? list[0] : string.Empty;

    /// <summary>True when the garrison takes soldiers of <paramref name="profession"/>.</summary>
    public bool Takes(string profession) => (Professions ?? []).Contains(profession, StringComparer.Ordinal);
}

/// <summary>
/// Resident work at a building level (M3a): <paramref name="Slots"/> residents each repeat a cycle that yields items.
/// The <c>craft</c> job (M3b) takes its cycle, inputs and output from the building's recipe
/// (<see cref="RecipeDef"/>), so a workshop gives only the job and the slots. The <c>mine</c> job (M3b) gives the cycle
/// and the yield; its item is the one its vein holds (the item named like the vein kind, <c>ore</c>).
/// Every other job gives the cycle, the item and the yield. All numbers are provisional.
/// </summary>
/// <remarks>
/// A workshop (25.10.2026, owner's decision) has exactly one worker at every level (<paramref name="Slots"/> 1, checked by
/// the content check); an upgrade makes it faster at the same recipes (<paramref name="CraftSpeedPercent"/>, never lower
/// than the level before).
/// </remarks>
/// <param name="Job">Job type, one of the values of <see cref="JobTypes"/>.</param>
/// <param name="Slots">Residents that can work here at once (1 for <c>craft</c>).</param>
/// <param name="CycleTicks">Ticks of one work cycle at base speed; omitted for <c>craft</c>.</param>
/// <param name="Item">Item produced per cycle (item definition id); omitted for <c>craft</c> and <c>mine</c>.</param>
/// <param name="Yield">Items produced per cycle; omitted for <c>craft</c>.</param>
/// <param name="CraftSpeedPercent">
/// <c>craft</c> only (required there): the work speed at this level in percent of the worker's own (100: a cycle takes the
/// recipe's ticks at the worker's skill speed, 150: one and a half times as fast; <see cref="Economy.WorkshopRules.SpeedPermille"/>).
/// </param>
/// <param name="KeepDefault">
/// <c>craft</c> only, read at level 1 (iteration 2, В5, ONB-010): the «держать N» a new workshop starts with
/// (<see cref="Economy.Workshop.Keep"/>); omitted, it starts with the settlement's hold of its product
/// (<see cref="Economy.WorkshopKeepState.StartingKeep"/>, step 1 of the concept rework: one hold per good), or without an order when
/// no item limit counts its product.
/// </param>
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
    [property: Range(1, 1000)]
    [property: Description("Craft only (required there): work speed at this level in percent of the worker's own (100 normal, 150 one and a half times as fast); an upgrade never lowers it. Provisional.")]
    int? CraftSpeedPercent = null,
    [property: Range(1, 100000)]
    [property: Description("Craft only, read at level 1 (iteration 2, В5): the «keep N» of a new workshop — it makes its product while the main storages hold fewer than N. Omitted: the settlement's stock limit hold of its product (labor.json, one hold per good), or no order when no item limit counts it. Provisional.")]
    int? KeepDefault = null) : IContentSection
{
    /// <summary>True for the workshop job: the recipe, not this section, gives the cycle, the inputs and the output.</summary>
    [JsonIgnore]
    public bool IsCraft => string.Equals(Job, JobTypes.Craft, StringComparison.Ordinal);

    /// <summary>True for the mine job: the vein under the building, not this section, gives the item.</summary>
    [JsonIgnore]
    public bool IsMine => string.Equals(Job, JobTypes.Mine, StringComparison.Ordinal);

    /// <summary>
    /// Checks that the cycle and the yield are given exactly when the job is not <c>craft</c>, the item exactly when it
    /// is neither <c>craft</c> nor <c>mine</c>, and the craft speed exactly when it is <c>craft</c>.
    /// </summary>
    /// <returns>(JSON path below the section, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (CraftSpeedPercent is null && IsCraft)
        {
            yield return ("craftSpeedPercent", $"Work of job '{Job}' needs craftSpeedPercent.");
        }
        else if (CraftSpeedPercent is not null && !IsCraft)
        {
            yield return ("craftSpeedPercent", $"Work of job '{Job}' has no craft speed (only craft work has); remove craftSpeedPercent.");
        }

        if (KeepDefault is not null && !IsCraft)
        {
            yield return ("keepDefault", $"Work of job '{Job}' keeps no stock (only craft work does); remove keepDefault.");
        }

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
    }
}

/// <summary>An item and how many of it.</summary>
/// <param name="Item">Item definition id.</param>
/// <param name="Count">Number of items.</param>
public sealed record ItemAmountDef(
    [property: RegularExpression(ContentId.Pattern)] string Item,
    [property: Range(1, 100000)] int Count) : IContentSection;

/// <summary>A condition on a building level.</summary>
/// <param name="Kind">
/// <c>era</c> (value is an era id; the settlement must have reached it), <c>population</c> (value is an era id; the
/// settlement must have at least that era's minimum population, whatever its center), <c>specialist</c> (value is a
/// specialist profession id) or <c>building</c> (M4, question P6: value is a building id, <paramref name="Count"/> of
/// them must stand finished; evaluated from slice C4 on, no data uses it before) or <c>hero_level</c> (wave 5a, the fame
/// gate of an era: value is the hero balance id, the chief must have reached level <paramref name="Count"/>).
/// </param>
/// <param name="Value">Id the kind refers to.</param>
/// <param name="Count">For <c>building</c> and <c>hero_level</c> only (required there): how many finished buildings of that type, or the chief's level.</param>
public sealed record RequirementDef(
    [property: RegularExpression("^(era|population|specialist|building|hero_level)$")] string Kind,
    [property: RegularExpression(ContentId.Pattern)] string Value,
    [property: Range(1, 10000)]
    [property: Description("For kinds building and hero_level only (required there): finished buildings of the type named by value, or the chief's level.")]
    int? Count = null) : IContentSection;

/// <summary>File envelope for <c>data/buildings/*.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record BuildingFile(
    IReadOnlyList<BuildingDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
