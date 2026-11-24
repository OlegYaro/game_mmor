using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// The charters of the town hall (wave 4b, Г2, 05_progression §2.3 and §9 п. 4, 06_plan Г2 and critic В1), <c>data/balance/charters.json</c>:
/// one pair of charters at the town hall of the second level, the player holds one. Only lasting effects, no one-off discounts. The first
/// choice is free; a change costs <see cref="SwitchGold"/>, the new charter's effects start <see cref="DelayDays"/> days later and the old one's
/// stop at once (so «take the strong walls, build, switch» pays nothing). Exactly one definition; all numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Provisional">True while the numbers are placeholders.</param>
/// <param name="Era">The era the settlement must have reached to choose a charter (the town hall of the second level).</param>
/// <param name="FirstFree">True when the first choice costs nothing.</param>
/// <param name="SwitchGold">Gold a change of charter costs.</param>
/// <param name="DelayDays">Days after a change before the new charter's effects start.</param>
/// <param name="Charters">The charters on offer, at least two.</param>
public sealed record CharterBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    bool Provisional,
    [property: RegularExpression(ContentId.Pattern)] [property: Description("The era the settlement must have reached to choose a charter.")] string Era,
    [property: Description("True when the first choice costs nothing.")] bool FirstFree,
    [property: Range(0, 100000)] [property: Description("Gold a change of charter costs.")] int SwitchGold,
    [property: Range(0, 365)] [property: Description("Days after a change before the new charter's effects start; the old charter's stop at once.")] int DelayDays,
    [property: Description("The charters on offer, at least two.")] IReadOnlyList<CharterDef> Charters) : IContentDef
{
    /// <summary>The charter <paramref name="id"/>, or null.</summary>
    public CharterDef? CharterOf(string? id) => Charters.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.Ordinal));

    /// <summary>The value of the effect <paramref name="kind"/> of the charter <paramref name="id"/>; 0 when it has none.</summary>
    public int EffectOf(string? id, string kind)
    {
        foreach (CharterEffectDef effect in CharterOf(id)?.Effects ?? [])
        {
            if (string.Equals(effect.Kind, kind, StringComparison.Ordinal))
            {
                return effect.Value;
            }
        }

        return 0;
    }

    /// <summary>Checks that there are at least two charters, each named once and each with an effect, none of them repeating a kind.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (Charters.Count < 2)
        {
            yield return ("charters", "A choice needs at least two charters.");
        }

        for (int i = 0; i < Charters.Count; i++)
        {
            if (Charters.Take(i).Any(c => c.Id == Charters[i].Id))
            {
                yield return ($"charters[{i}].id", $"Duplicate charter '{Charters[i].Id}'.");
            }

            if (Charters[i].Effects.Count == 0)
            {
                yield return ($"charters[{i}].effects", $"Charter '{Charters[i].Id}' changes nothing.");
            }

            for (int e = 0; e < Charters[i].Effects.Count; e++)
            {
                if (Charters[i].Effects.Take(e).Any(x => x.Kind == Charters[i].Effects[e].Kind))
                {
                    yield return ($"charters[{i}].effects[{e}].kind", $"Charter '{Charters[i].Id}' has the effect '{Charters[i].Effects[e].Kind}' twice.");
                }
            }
        }
    }
}

/// <summary>One charter: its id (its name is <c>charter.{id}.name</c>) and its lasting effects.</summary>
/// <param name="Id">Charter id.</param>
/// <param name="Effects">What it does while it is in force, each kind once.</param>
public sealed record CharterDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    IReadOnlyList<CharterEffectDef> Effects) : IContentSection;

/// <summary>The kinds of charter effects (their values are read by the rules that name them, wave 4a-1 and 4b-1).</summary>
public static class CharterEffects
{
    /// <summary>
    /// Pattern of an effect kind: <c>wall_hp_permille</c> and <c>tower_hp_permille</c> add thousandths to the health of walls and towers;
    /// <c>cauldron_free</c> (1) fits a cauldron to a gate without materials;<c>ballista_fit_ticks_permille</c> multiplies the time of fitting a
    /// ballista (500: half); <c>garrison_morale_start</c> adds morale at the start of a garrison behind a wall;
    /// <c>march_supply_days</c> adds days of supplies to a march; <c>march_speed_permille</c> adds thousandths to a march's speed;
    /// <c>intel_age_permille</c> multiplies the speed at which a scouting record ages (500: half as fast).
    /// </summary>
    public const string Pattern = "^(wall_hp_permille|tower_hp_permille|cauldron_free|ballista_fit_ticks_permille|garrison_morale_start|march_supply_days|march_speed_permille|intel_age_permille)$";

    /// <summary>Thousandths added to the health of the player's walls.</summary>
    public const string WallHpPermille = "wall_hp_permille";

    /// <summary>Thousandths added to the health of the player's towers.</summary>
    public const string TowerHpPermille = "tower_hp_permille";

    /// <summary>1: fitting a cauldron to a gate costs no materials (wave 4b-1 reads «без досок» as the whole fit cost).</summary>
    public const string CauldronFree = "cauldron_free";

    /// <summary>The time of fitting a ballista in thousandths of the data's (500: half).</summary>
    public const string BallistaFitTicksPermille = "ballista_fit_ticks_permille";

    /// <summary>Morale added at the start of a squad of the player behind its wall.</summary>
    public const string GarrisonMoraleStart = "garrison_morale_start";

    /// <summary>Days of supplies added to the player's campaign.</summary>
    public const string MarchSupplyDays = "march_supply_days";

    /// <summary>Thousandths added to the speed of the player's campaign on its trips off the map.</summary>
    public const string MarchSpeedPermille = "march_speed_permille";

    /// <summary>The ageing speed of the player's intel in thousandths (500: half as fast).</summary>
    public const string IntelAgePermille = "intel_age_permille";
}

/// <summary>One lasting effect of a charter.</summary>
/// <param name="Kind">One of <see cref="CharterEffects"/>.</param>
/// <param name="Value">Its value (thousandths, days, points or 1, see the kind).</param>
public sealed record CharterEffectDef(
    [property: RegularExpression(CharterEffects.Pattern)] string Kind,
    [property: Range(-100000, 100000)] int Value) : IContentSection;

/// <summary>File envelope for <c>data/balance/charters.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record CharterBalanceFile(
    IReadOnlyList<CharterBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
