using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// Captives of a repelled raid (wave 6, plan «pacify_realm»), <c>data/balance/captives.json</c>: a share of the fallen raiders is
/// taken captive instead of dying; the player ransoms them, sets them free for the faction's goodwill or lets them go after
/// <see cref="HoldDays"/>. Exactly one definition; all numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Provisional">True while the numbers are placeholders.</param>
/// <param name="TakeShareStartPermille">Share of the fallen raiders taken captive after a repelled raid, in thousandths.</param>
/// <param name="MaxCaptives">Most captives held at once.</param>
/// <param name="HoldDays">Days a captive is held; then it is released without any bonus.</param>
/// <param name="RansomGoldPerUnit">Gold the faction pays for a captive unit.</param>
/// <param name="ReleasedReason">Relation reason of a captive set free by the player.</param>
/// <param name="RansomedReason">Relation reason of a captive ransomed.</param>
/// <param name="IntimidateAccuracy">
/// Step 3b, wave 3б.6 (A2-20): how true the answer of a captive intimidated is, in thousandths (it answers at once): the distance it names is off
/// by at most <c>1000 − accuracy</c> thousandths, and each of the biome and the fighters is told with this chance.
/// </param>
/// <param name="BribeGold">Gold from the player's treasury a bribe costs.</param>
/// <param name="BribeHours">Game hours before a bribed captive answers.</param>
/// <param name="BribeAccuracy">How true the answer of a captive bribed is, in thousandths (see <paramref name="IntimidateAccuracy"/>).</param>
/// <param name="FeedDays">Game days before a captive fed answers.</param>
/// <param name="FeedAccuracy">How true the answer of a captive fed is, in thousandths (see <paramref name="IntimidateAccuracy"/>).</param>
/// <param name="CunningLiePermille">Chance, in thousandths, that a captive of a cunning clan lies about the distance (its band is shifted off the camp).</param>
/// <param name="ReleasedStrength">«Отпустить и проследить» (A2-21): the strength of the trail a captive set free lays on its way home.</param>
/// <param name="FollowBonusPermille">How much more, in thousandths of the chance, a scout reads the trail of a captive set free.</param>
/// <param name="NoticePermille">Chance, in thousandths, that a captive set free notices the scout behind it and leads him astray.</param>
/// <param name="CunningNoticePermille">The same chance for a captive of a cunning clan.</param>
/// <param name="IntimidatedReason">Relation reason of a captive intimidated.</param>
/// <param name="FedReason">Relation reason of a captive fed.</param>
/// <param name="CunningPersonality">
/// The character of the assault (<c>assault.json personalities</c>) whose camps' captives lie (<paramref name="CunningLiePermille"/>) and notice the tail
/// (<paramref name="CunningNoticePermille"/>); their words are never taken as checked.
/// </param>
public sealed record CaptivesBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    bool Provisional,
    [property: Range(0, 1000)] int TakeShareStartPermille,
    [property: Range(1, 64)] int MaxCaptives,
    [property: Range(1, 1000)] int HoldDays,
    [property: Range(0, 100000)] int RansomGoldPerUnit,
    [property: RegularExpression(ContentId.Pattern)] string ReleasedReason,
    [property: RegularExpression(ContentId.Pattern)] string RansomedReason,
    [property: Range(0, 1000)] int IntimidateAccuracy,
    [property: Range(0, 100000)] int BribeGold,
    [property: Range(1, 240)] int BribeHours,
    [property: Range(0, 1000)] int BribeAccuracy,
    [property: Range(1, 30)] int FeedDays,
    [property: Range(0, 1000)] int FeedAccuracy,
    [property: Range(0, 1000)] int CunningLiePermille,
    [property: Range(0, 1000)] int ReleasedStrength,
    [property: Range(0, 5000)] int FollowBonusPermille,
    [property: Range(0, 1000)] int NoticePermille,
    [property: Range(0, 1000)] int CunningNoticePermille,
    [property: RegularExpression(ContentId.Pattern)] string IntimidatedReason,
    [property: RegularExpression(ContentId.Pattern)] string FedReason,
    [property: RegularExpression(ContentId.Pattern)] string CunningPersonality) : IContentDef;

/// <summary>File envelope for <c>data/balance/captives.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record CaptivesBalanceFile(
    IReadOnlyList<CaptivesBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
