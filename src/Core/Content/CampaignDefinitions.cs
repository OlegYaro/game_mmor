using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// The player's campaign «поход одним действием» (frame K-2 of wave 2, 03.11.2026, ADR 0022; the thin campaign of wave 5b-2,
/// <c>docs/audit/06_siege_research.md</c> §3, <c>07_critic_siege.md</c> С5, С13, С21, С27, С28), <c>data/balance/campaign.json</c>.
/// The shape of the campaign's numbers and of its save record (<see cref="Factions.PartyRecord.Phase"/>,
/// <see cref="Factions.PartyRecord.CampTile"/>, <see cref="Factions.PartyRecord.Supplies"/>) is laid down now, so waves 5b-1
/// and 5b-2 change no save format; the campaign itself is switched off (<see cref="Enabled"/> false) until wave 5b-2 builds
/// it. Exactly one definition; all numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Provisional">True while the numbers are placeholders.</param>
/// <param name="Enabled">False until wave 5b-2: the player's raid is the one of slice C6 (<see cref="FactionBalanceDef.PlayerRaidFighters"/>).</param>
/// <param name="MaxFighters">Most soldiers of one campaign: a technical ceiling of the tick budget (С5), not a scale of growth.</param>
/// <param name="MusterTicks">Ticks the soldiers gather at the banner before the march.</param>
/// <param name="WalkTiles">The last tiles before the target are walked on the map in formation (the rest is a travel).</param>
/// <param name="FoodPerFighterPerDay">Food one soldier eats a day on the campaign: taken from the storages when it sets out (С28: a field of the record, no wagon).</param>
/// <param name="SupplyDays">Days of food the campaign takes.</param>
/// <param name="CampHealPermille">Healing in the field camp, in thousandths of the barracks' rest (С27: at most half, and only while there is food).</param>
/// <param name="AutoRetreatPermille">Share of the soldiers fallen at which the horn sounds by itself (the player may call it off).</param>
/// <param name="RazeTicks">Ticks a squad needs at a hut of the camp to raze it (С13: no fire).</param>
/// <param name="RazeRegenPermille">A razed camp's garrison regrows at this share, in thousandths...</param>
/// <param name="RazeDays">...for this many days; razing again does not add up nor prolong it (С26).</param>
/// <param name="CampSortieHours">The camp's garrison sorties against a field camp within its materialization after this many game hours (С27).</param>
public sealed record CampaignBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    bool Provisional,
    [property: Description("False until wave 5b-2 builds the campaign (frame K-2).")] bool Enabled,
    [property: Range(1, 64)] [property: Description("Most soldiers of one campaign (the tick budget's ceiling, 07_critic_siege С5).")] int MaxFighters,
    [property: Range(0, 100000)] [property: Description("Ticks the soldiers gather at the banner.")] int MusterTicks,
    [property: Range(0, 512)] [property: Description("The last tiles before the target walked on the map in formation.")] int WalkTiles,
    [property: Range(0, 1000)] [property: Description("Food one soldier eats a day on the campaign.")] int FoodPerFighterPerDay,
    [property: Range(0, 100)] [property: Description("Days of food the campaign takes from the storages.")] int SupplyDays,
    [property: Range(0, 1000)] [property: Description("Healing in the field camp, in thousandths of the barracks' rest (at most 500, С27).")] int CampHealPermille,
    [property: Range(0, 1000)] [property: Description("Share of the soldiers fallen at which the horn sounds by itself.")] int AutoRetreatPermille,
    [property: Range(1, 100000)] [property: Description("Ticks a squad needs at a hut to raze it.")] int RazeTicks,
    [property: Range(0, 1000)] [property: Description("A razed camp's garrison regrows at this share, in thousandths.")] int RazeRegenPermille,
    [property: Range(0, 100)] [property: Description("Days the razing slows the regrowth; it neither adds up nor prolongs.")] int RazeDays,
    [property: Range(0, 1000)] [property: Description("Game hours after which the camp sorties against a near field camp.")] int CampSortieHours) : IContentDef
{
    /// <summary>Checks the field camp's healing against the barracks' (07_critic_siege С27).</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (CampHealPermille > 500)
        {
            yield return ("campHealPermille", "A field camp heals at most half as well as a barracks (07_critic_siege С27).");
        }
    }
}

/// <summary>File envelope for <c>data/balance/campaign.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record CampaignBalanceFile(
    IReadOnlyList<CampaignBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
