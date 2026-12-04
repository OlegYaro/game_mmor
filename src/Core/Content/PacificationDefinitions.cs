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
public sealed record CaptivesBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    bool Provisional,
    [property: Range(0, 1000)] int TakeShareStartPermille,
    [property: Range(1, 64)] int MaxCaptives,
    [property: Range(1, 1000)] int HoldDays,
    [property: Range(0, 100000)] int RansomGoldPerUnit,
    [property: RegularExpression(ContentId.Pattern)] string ReleasedReason,
    [property: RegularExpression(ContentId.Pattern)] string RansomedReason) : IContentDef;

/// <summary>File envelope for <c>data/balance/captives.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record CaptivesBalanceFile(
    IReadOnlyList<CaptivesBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
