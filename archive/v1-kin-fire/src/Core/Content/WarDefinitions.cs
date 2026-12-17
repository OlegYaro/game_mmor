using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// Step 4, wave 4.18 (A3-28): the titles of the player's regiments, <c>data/war/regiment_titles.json</c>. A regiment gets the first title whose
/// condition it fulfils, in the order of <see cref="Titles"/>, and keeps it (<see cref="Combat.Regiments"/>); a regiment that broke loses its
/// banner and starts its fights <see cref="LostBannerMoralePermille"/> lower until its next won battle. All numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="LostBannerMoralePermille">What a regiment without its banner loses of its start morale, in thousandths.</param>
/// <param name="Titles">The titles, in the order they are tried.</param>
public sealed record RegimentTitlesDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(0, 1000)] [property: Description("Thousandths of its start morale a regiment that lost its banner loses until its next won battle (provisional).")]
    int LostBannerMoralePermille,
    [property: MinLength(1)] [property: Description("The titles in the order they are tried; a regiment gets the first whose condition it fulfils.")]
    IReadOnlyList<RegimentTitleDef> Titles) : IContentDef
{
    /// <summary>Condition: the regiment killed <see cref="RegimentTitleDef.Count"/> fighters of <see cref="RegimentTitleDef.Units"/> in all.</summary>
    public const string Kills = "kills";

    /// <summary>Condition: a won defence of the town in which a gate was struck and still stood.</summary>
    public const string GateHeld = "gate_held";

    /// <summary>Condition: the regiment stood first on the enemy's wall in a won assault.</summary>
    public const string FirstOnWall = "first_on_wall";

    /// <summary>Condition: the regiment fought in the won assault of a stronghold whose hall was won (4.14).</summary>
    public const string HallTaken = "hall_taken";

    /// <summary>Condition: the regiment fought in the won defence against the Great Horde.</summary>
    public const string HordeSurvived = "horde_survived";

    /// <summary>Every condition, in the order of their names.</summary>
    public static IReadOnlyList<string> Conditions { get; } = [Kills, GateHeld, FirstOnWall, HallTaken, HordeSurvived];

    /// <summary>The title <paramref name="id"/>, or null.</summary>
    public RegimentTitleDef? Get(string? id) => id is null ? null : Titles.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.Ordinal));

    /// <summary>The title of the condition <see cref="Kills"/>, or null.</summary>
    [JsonIgnore]
    public RegimentTitleDef? Hunt => Titles.FirstOrDefault(t => string.Equals(t.Condition, Kills, StringComparison.Ordinal));

    /// <summary>Checks the cross-field rules that attributes cannot express (the units are checked by the catalog).</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        int kills = 0;
        for (int i = 0; i < Titles.Count; i++)
        {
            RegimentTitleDef title = Titles[i];
            if (Titles.Take(i).Any(t => string.Equals(t.Id, title.Id, StringComparison.Ordinal)))
            {
                yield return ($"titles[{i}].id", $"The title '{title.Id}' is listed twice.");
            }

            if (!Conditions.Contains(title.Condition, StringComparer.Ordinal))
            {
                yield return ($"titles[{i}].condition", $"Unknown condition '{title.Condition}' (one of {string.Join(", ", Conditions)}).");
            }

            bool hunt = string.Equals(title.Condition, Kills, StringComparison.Ordinal);
            kills += hunt ? 1 : 0;
            if (hunt && (title.Units is not { Count: > 0 } || title.Count < 1))
            {
                yield return ($"titles[{i}]", "A title of kills names its units and a count of at least 1.");
            }

            if (!hunt && (title.Units is { Count: > 0 } || title.Count != 0))
            {
                yield return ($"titles[{i}]", "Only a title of kills names units and a count.");
            }
        }

        if (kills > 1)
        {
            yield return ("titles", "At most one title counts kills.");
        }
    }
}

/// <summary>One title of a regiment (<see cref="RegimentTitlesDef.Titles"/>); its words are <c>regiment.title.&lt;id&gt;</c>.</summary>
/// <param name="Id">Id of the title.</param>
/// <param name="Condition">What earns it (<see cref="RegimentTitlesDef.Conditions"/>).</param>
/// <param name="Icon">The mark on the regiment's banner (the game draws it): <c>wolf</c>, <c>gate</c>, <c>ladder</c>, <c>crown</c> or <c>skull</c>.</param>
/// <param name="Units">For <see cref="RegimentTitlesDef.Kills"/>: the units whose kills count.</param>
/// <param name="Count">For <see cref="RegimentTitlesDef.Kills"/>: how many kills earn it.</param>
public sealed record RegimentTitleDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: RegularExpression(ContentId.Pattern)] [property: Description("What earns the title: kills, gate_held, first_on_wall, hall_taken or horde_survived.")] string Condition,
    [property: RegularExpression(ContentId.Pattern)] [property: Description("The mark on the regiment's banner: wolf, gate, ladder, crown or skull.")] string Icon,
    [property: Description("For kills: the units whose kills count.")] IReadOnlyList<string>? Units = null,
    [property: Range(0, 1000)] [property: Description("For kills: how many kills earn the title (provisional).")] int Count = 0) : IContentSection;

/// <summary>File envelope for <c>data/war/regiment_titles.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record RegimentTitlesFile(
    IReadOnlyList<RegimentTitlesDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>
/// Step 4, wave 4.18 (A3-30): the trophies of the war, <c>data/war/trophies.json</c> (<see cref="Heroes.WarTrophyRules"/>). The banner of every
/// camp the player plundered, took or destroyed raises the start morale of the player's regiments; the banner of a stronghold's chief who fell
/// or yielded (4.14) raises the chief's level; an engine taken in a camp waits in the arsenal for one free build; a captive master teaches a
/// technology. All numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="CampBannerMoralePermille">Thousandths of their start morale every camp's banner adds to the player's regiments.</param>
/// <param name="CampBannerMoraleMaxPermille">The most the camps' banners add together.</param>
/// <param name="ChiefBannerLevels">Levels of the chief every chief's banner adds.</param>
/// <param name="FreeEngines">True when an engine taken in a camp waits in the arsenal for one free build of its kind.</param>
/// <param name="Apprentice">The captive masters (<see cref="Raids.CaptiveOrder.Apprentice"/>).</param>
public sealed record WarTrophiesDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(0, 1000)] [property: Description("Thousandths of their start morale every camp's banner adds to the player's regiments (provisional).")]
    int CampBannerMoralePermille,
    [property: Range(0, 1000)] [property: Description("The most thousandths the camps' banners add together (provisional).")] int CampBannerMoraleMaxPermille,
    [property: Range(0, 10)] [property: Description("Levels of the chief every banner of a stronghold's chief adds (provisional).")] int ChiefBannerLevels,
    [property: Description("True when an engine taken in a camp waits in the arsenal for one free build of its kind.")] bool FreeEngines,
    [property: Description("The captive masters: who may be made one and what they teach.")] ApprenticeDef Apprentice) : IContentDef
{
    /// <summary>The technology <paramref name="id"/>, or null.</summary>
    public ApprenticeTechDef? Tech(string? id) => id is null ? null : Apprentice.Techs.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.Ordinal));

    /// <summary>Checks the cross-field rules that attributes cannot express (the units are checked by the catalog).</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (CampBannerMoraleMaxPermille < CampBannerMoralePermille)
        {
            yield return ("campBannerMoraleMaxPermille", "The most the banners add is below what one adds.");
        }

        for (int i = 0; i < Apprentice.Techs.Count; i++)
        {
            if (Apprentice.Techs.Take(i).Any(t => string.Equals(t.Id, Apprentice.Techs[i].Id, StringComparison.Ordinal)))
            {
                yield return ($"apprentice.techs[{i}].id", $"The technology '{Apprentice.Techs[i].Id}' is listed twice.");
            }
        }
    }
}

/// <summary>The captive masters (<see cref="WarTrophiesDef.Apprentice"/>).</summary>
/// <param name="Units">The units a captive must be of to be made a master.</param>
/// <param name="Techs">The technologies they teach, one per master, in this order.</param>
public sealed record ApprenticeDef(
    [property: MinLength(1)] [property: Description("The units a captive must be of to be made a master.")] IReadOnlyList<string> Units,
    [property: MinLength(1)] [property: Description("The technologies the masters teach, one per master, in this order.")] IReadOnlyList<ApprenticeTechDef> Techs) : IContentSection;

/// <summary>A technology a captive master teaches (<see cref="ApprenticeDef.Techs"/>); its words are <c>trophy.tech.&lt;id&gt;</c>.</summary>
/// <param name="Id">Id of the technology.</param>
/// <param name="MineDaysPermille">Thousandths of the days of a siege's mine it leaves (1000: no change).</param>
public sealed record ApprenticeTechDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(1, 1000)] [property: Description("Thousandths of the days of a siege's mine the technology leaves, rounded up (provisional).")] int MineDaysPermille = 1000) : IContentSection;

/// <summary>File envelope for <c>data/war/trophies.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record WarTrophiesFile(
    IReadOnlyList<WarTrophiesDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
