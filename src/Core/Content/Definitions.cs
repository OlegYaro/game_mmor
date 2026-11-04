using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>Common shape of every content definition.</summary>
public interface IContentDef
{
    /// <summary>String id from the data file.</summary>
    string Id { get; }
}

/// <summary>Time constants of the simulation. All balance numbers are integers (ADR 0005).</summary>
/// <param name="Id">Definition id.</param>
/// <param name="TicksPerSecond">Simulation ticks per real second at speed x1.</param>
/// <param name="RealMinutesPerGameDay">Real minutes (at speed x1) in one game day.</param>
/// <param name="NightPermille">Share of the day that is night, in thousandths.</param>
/// <param name="DaysPerWeek">Days in a week.</param>
/// <param name="DaysPerSeason">Days in a season.</param>
/// <param name="SeasonsPerYear">Seasons in a year.</param>
/// <param name="Seasons">What each season does (wave 3, V3 = A, К15), in calendar order from spring; omitted: no season changes anything.</param>
/// <param name="FirewoodItem">Item the houses burn while a season asks for firewood (<see cref="SeasonDef.FirewoodPerResidentPermille"/>).</param>
public sealed record TimeBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(1, 1000)] int TicksPerSecond,
    [property: Range(1, 1440)] int RealMinutesPerGameDay,
    [property: Range(0, 1000)] int NightPermille,
    [property: Range(1, 100)] int DaysPerWeek,
    [property: Range(1, 1000)] int DaysPerSeason,
    [property: Range(1, 100)] int SeasonsPerYear,
    [property: Description("What each season does (wave 3, V3 = A), in calendar order from spring; one entry per season of the year. Omitted: the seasons are only names.")]
    IReadOnlyList<SeasonDef>? Seasons = null,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Item the houses burn while a season asks for firewood (wave 3). Default wood.")]
    string FirewoodItem = "wood") : IContentDef
{
    // A season that changes nothing (no season data). A field, not a property: the content check walks properties.
    private static readonly SeasonDef _plainSeason = new("plain");

    /// <summary>The season of index <paramref name="season"/> (<see cref="Sim.CalendarDate.Season"/>), or a season that changes nothing.</summary>
    public SeasonDef SeasonAt(int season) =>
        Seasons is { Count: > 0 } list && season >= 0 && season < list.Count ? list[season] : _plainSeason;

    /// <summary>Checks that there is one season entry per season of the year and no id twice.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (Seasons is null)
        {
            yield break;
        }

        if (Seasons.Count != SeasonsPerYear)
        {
            yield return ("seasons", $"{Seasons.Count} season entries for {SeasonsPerYear} seasons a year: give one per season.");
        }

        for (int i = 0; i < Seasons.Count; i++)
        {
            if (Seasons.Take(i).Any(s => string.Equals(s.Id, Seasons[i].Id, StringComparison.Ordinal)))
            {
                yield return ($"seasons[{i}].id", $"Season '{Seasons[i].Id}' is listed twice.");
            }
        }
    }
}

/// <summary>
/// What one season of the calendar does (wave 3, V3 = A, К15, CON-012; <c>data/balance/time.json</c>). Everything follows from
/// the calendar, so nothing of it is saved. The defaults change nothing.
/// </summary>
/// <param name="Id">Season id (the name key is <c>ui.season.{id}</c>).</param>
/// <param name="Winter">True for the cold season: the game greys the picture, plays the wind and names it winter.</param>
/// <param name="FieldsGrow">False: fields give nothing, farmers do hands work instead.</param>
/// <param name="Forage">False: no berries on the bushes (nobody forages them, neither the hero).</param>
/// <param name="FirewoodPerResidentPermille">Firewood each resident's house burns a day, in thousandths of an item (the day's sum is rounded up).</param>
/// <param name="SpoilPermille">Share of each perishable food (<see cref="ItemDef.Perishable"/>) in the storages that spoils at every day's start, in thousandths (rounded up).</param>
/// <param name="TravelPermille">Speed of travel and marches across the map, in thousandths of the usual.</param>
/// <param name="Raids">False: no faction decides a new raid (parties already on their way go on).</param>
/// <param name="ColdSlowdownPermille">Work speed, in thousandths, while the houses have no firewood left.</param>
public sealed record SeasonDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Description("True for the cold season (the game greys the picture and plays the wind).")]
    bool Winter = false,
    [property: Description("False: fields give nothing this season. Default true.")]
    bool FieldsGrow = true,
    [property: Description("False: no berries on the bushes this season. Default true.")]
    bool Forage = true,
    [property: Range(0, 100000)]
    [property: Description("Firewood each resident's house burns a day, in thousandths (rounded up for the whole settlement). Default 0.")]
    int FirewoodPerResidentPermille = 0,
    [property: Range(0, 1000)]
    [property: Description("Share of each perishable food in the storages that spoils at a day's start, in thousandths (rounded up). Default 0.")]
    int SpoilPermille = 0,
    [property: Range(1, 10000)]
    [property: Description("Speed of travel and marches across the map, in thousandths of the usual. Default 1000.")]
    int TravelPermille = 1000,
    [property: Description("False: no faction decides a new raid this season. Default true.")]
    bool Raids = true,
    [property: Range(1, 1000)]
    [property: Description("Work speed in thousandths while the houses have no firewood left. Default 1000.")]
    int ColdSlowdownPermille = 1000) : IContentSection;

/// <summary>
/// Fog of war sight radii in tiles (FR-WORLD-06, B3), <c>data/balance/fog.json</c>. A tile is seen when its squared
/// distance to the source tile is at most the squared radius. Night radii apply while the calendar says it is night.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="HeroDay">Hero by day.</param>
/// <param name="HeroNight">Hero at night.</param>
/// <param name="VillagerDay">Villager by day.</param>
/// <param name="VillagerNight">Villager at night.</param>
/// <param name="TowerDay">Watch tower by day.</param>
/// <param name="TowerNight">Watch tower at night.</param>
public sealed record FogBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(1, FogBalanceDef.MaxRadius)] int HeroDay,
    [property: Range(1, FogBalanceDef.MaxRadius)] int HeroNight,
    [property: Range(1, FogBalanceDef.MaxRadius)] int VillagerDay,
    [property: Range(1, FogBalanceDef.MaxRadius)] int VillagerNight,
    [property: Range(1, FogBalanceDef.MaxRadius)] int TowerDay,
    [property: Range(1, FogBalanceDef.MaxRadius)] int TowerNight) : IContentDef
{
    /// <summary>Largest allowed radius; keeps one fog update cheap (a circle is at most 129 rows).</summary>
    public const int MaxRadius = 64;
}

/// <summary>An item type.</summary>
/// <param name="Id">Definition id.</param>
/// <param name="StackSize">Maximum items in one stack.</param>
/// <param name="Weight">Weight of one item in grams.</param>
/// <param name="NameKey">Localization key of the name; derived from the id when omitted.</param>
/// <param name="SpoilsInto">Optional id of another item this one turns into when it spoils.</param>
/// <param name="Category">Optional item category: resource, food, material or currency (M3a).</param>
/// <param name="FoodValue">Food units one item gives when eaten (provisional); 0 means not edible. Only food items may have more than 0.</param>
/// <param name="UiGroup">Slot of the top bar the item belongs to (<see cref="ItemUiGroups"/>); the slot's tooltip and the storage window list it there.</param>
/// <param name="UiDetailOnly">Listed in its slot's breakdown but not counted in the slot's number (processed goods next to their raw material).</param>
/// <param name="Perishable">Spoils in a season with <see cref="SeasonDef.SpoilPermille"/> (wave 3, К15: vegetables and berries; bread keeps).</param>
public sealed record ItemDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(1, 100000)] int StackSize,
    [property: Range(0, 1000000)] int Weight,
    string? NameKey = null,
    [property: RegularExpression(ContentId.Pattern)] string? SpoilsInto = null,
    [property: RegularExpression(ItemCategories.Pattern)]
    [property: Description("resource, food, material or currency. Optional.")]
    string? Category = null,
    [property: Range(0, 1000)]
    [property: Description("Food units one item gives when eaten (provisional). A resident needs foodPerResidentPerDay units per day (data/balance/economy.json). 0 means not edible; only food items may be above 0.")]
    int FoodValue = 0,
    [property: RegularExpression(ItemUiGroups.Pattern)]
    [property: Description("Slot of the top bar the item belongs to: food, wood, stone, metal, weapon or money. Its tooltip and the storage window list the item there. Every item of the base content has one.")]
    string? UiGroup = null,
    [property: Description("True: the item is listed in its slot's breakdown but not counted in the slot's number (processed goods next to their raw material, e.g. lumber next to wood). False by default.")]
    bool UiDetailOnly = false,
    [property: Description("True: a season with spoilPermille (data/balance/time.json, winter) spoils a share of it in the storages every day. Only food. False by default (bread keeps).")]
    bool Perishable = false) : IContentDef
{
    /// <summary>The localization key of the name: the explicit one or <c>item.{id}.name</c>.</summary>
    [JsonIgnore]
    public string EffectiveNameKey => NameKey ?? ContentKeys.ItemName(Id);

    /// <summary>Checks that only food items are edible.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (FoodValue > 0 && Category != ItemCategories.Food)
        {
            yield return ("foodValue", $"Item '{Id}' has a foodValue but is not in the food category.");
        }

        if (Perishable && FoodValue <= 0)
        {
            yield return ("perishable", $"Item '{Id}' is perishable but not edible: only food spoils.");
        }
    }
}

/// <summary>Item categories (M3a); the pattern is also emitted into the JSON schema.</summary>
public static class ItemCategories
{
    /// <summary>Pattern of an item category.</summary>
    public const string Pattern = "^(resource|food|material|currency)$";

    /// <summary>Category of edible items (<see cref="ItemDef.FoodValue"/> above 0).</summary>
    public const string Food = "food";

    /// <summary>Category of money (the tax is paid in it).</summary>
    public const string Currency = "currency";

    /// <summary>
    /// The categories in <see cref="Pattern"/> order. Category <c>i</c> is bit <c>1 &lt;&lt; i</c> of a storage filter
    /// mask (FR-ECO-01), so the order is append only.
    /// </summary>
    public static IReadOnlyList<string> All { get; } = ["resource", "food", "material", "currency"];

    /// <summary>Mask with every category's bit set.</summary>
    public static int AllMask => (1 << All.Count) - 1;

    /// <summary>
    /// The filter bit of <paramref name="category"/>, or 0 for an item without a category (such items pass every
    /// filter: a filter can only exclude what it can name).
    /// </summary>
    public static int BitOf(string? category)
    {
        for (int i = 0; i < All.Count; i++)
        {
            if (string.Equals(All[i], category, StringComparison.Ordinal))
            {
                return 1 << i;
            }
        }

        return 0;
    }
}

/// <summary>
/// Groups of the top bar (FR-UI-01, docs/research/resource-bar.md variant A): one slot per group, in <see cref="All"/> order.
/// An item names its group in <see cref="ItemDef.UiGroup"/>; the pattern is also emitted into the JSON schema.
/// </summary>
public static class ItemUiGroups
{
    /// <summary>Pattern of a group id.</summary>
    public const string Pattern = "^(food|wood|stone|metal|weapon|money)$";

    /// <summary>Food: the slot shows the days the stored food lasts.</summary>
    public const string Food = "food";

    /// <summary>Wood and what is made of it.</summary>
    public const string Wood = "wood";

    /// <summary>Stone and what is made of it.</summary>
    public const string Stone = "stone";

    /// <summary>Ore and ingots.</summary>
    public const string Metal = "metal";

    /// <summary>Weapons (swords, bows).</summary>
    public const string Weapon = "weapon";

    /// <summary>Money (gold).</summary>
    public const string Money = "money";

    /// <summary>Items without a group (content of a mod that names none); listed last in the storage window, in no slot.</summary>
    public const string Other = "other";

    /// <summary>The groups in slot order (left to right).</summary>
    public static IReadOnlyList<string> All { get; } = [Food, Wood, Stone, Metal, Weapon, Money];

    /// <summary>Position of <paramref name="group"/> in <see cref="All"/>; items without a known group come after all of them.</summary>
    public static int IndexOf(string? group)
    {
        for (int i = 0; i < All.Count; i++)
        {
            if (string.Equals(All[i], group, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return All.Count;
    }
}

/// <summary>Builds localization keys from content ids (FR-UI-09).</summary>
public static class ContentKeys
{
    /// <summary>Name key of an item, e.g. <c>item.wood.name</c>; a mod prefix separator becomes a dot.</summary>
    public static string ItemName(string id) => "item." + id.Replace(':', '.') + ".name";
}

/// <summary>File envelope for <c>data/balance/*.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record TimeBalanceFile(
    IReadOnlyList<TimeBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>File envelope for <c>data/balance/fog.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record FogBalanceFile(
    IReadOnlyList<FogBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>File envelope for <c>data/items/*.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record ItemFile(
    IReadOnlyList<ItemDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
