using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// Travel across the world map (M5 slice C5, FR-WORLD-16, FR-WORLD-12; <c>docs/research/world-map-travel.md</c>),
/// <c>data/balance/travel.json</c>: the hero and the companions it picked go to an explored point; the way is planned over a
/// coarse graph of map cells and costs game time by its length at the pace of the slowest member. Exactly one definition; all
/// numbers are provisional ([предложение] P-114…P-119).
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Provisional">True while the numbers are placeholders.</param>
/// <param name="CellTiles">Side in tiles of a cell of the coarse route graph (one node per cell).</param>
/// <param name="TimePermille">Travel time relative to walking the route at the slowest member's pace, in thousandths.</param>
/// <param name="MinTicks">The least travel time in ticks.</param>
/// <param name="MinDistanceTiles">A target nearer than this (Chebyshev, tiles) is refused: walk there.</param>
/// <param name="MaxCompanions">Most companions besides the hero (the MVP party of up to 12 fighters).</param>
/// <param name="CompanionRadiusTiles">A companion must stand at most this far from the hero (Chebyshev, tiles).</param>
/// <param name="CombatRadiusTiles">A living hostile fighter this near the hero (Chebyshev, tiles) means the hero is in a fight: no travel.</param>
/// <param name="PlaceRadiusTiles">How far around the target or the stop point the members' tiles are looked for (Chebyshev, tiles).</param>
public sealed record TravelBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Description("True while the numbers are placeholders.")] bool Provisional,
    [property: Range(4, 64)] [property: Description("Side in tiles of a cell of the coarse route graph (provisional).")] int CellTiles,
    [property: Range(1, 100000)] [property: Description("Travel time relative to walking the route at the slowest member's pace, in thousandths (provisional).")] int TimePermille,
    [property: Range(1, 1000000)] [property: Description("The least travel time in ticks (provisional).")] int MinTicks,
    [property: Range(1, 1000)] [property: Description("A target nearer than this (Chebyshev, tiles) is refused: walk there (provisional).")] int MinDistanceTiles,
    [property: Range(0, 64)] [property: Description("Most companions besides the hero (provisional).")] int MaxCompanions,
    [property: Range(1, 1000)] [property: Description("A companion must stand at most this far from the hero (Chebyshev, tiles; provisional).")] int CompanionRadiusTiles,
    [property: Range(1, 1000)] [property: Description("A living hostile fighter this near the hero (Chebyshev, tiles) means a fight: no travel (provisional).")] int CombatRadiusTiles,
    [property: Range(1, 64)] [property: Description("How far around the target or the stop point the members' tiles are looked for (Chebyshev, tiles; provisional).")] int PlaceRadiusTiles) : IContentDef;

/// <summary>File envelope for <c>data/balance/travel.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record TravelBalanceFile(
    IReadOnlyList<TravelBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
