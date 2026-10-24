namespace Core.WorldGen;

/// <summary>
/// Kind of the resource node on a tile (B5: trees, stone, ore and bushes are a tile layer with a stock, not entities).
/// Stored as one byte per tile; values are part of the map hash and of future tile diffs: never renumber or reuse
/// them, only append. Values 5 (a coal outcrop) and 7 (a tile of a coal vein) were retired with coal on 24.10.2026
/// (generator v6, P-74) and are never reused.
/// </summary>
public enum ResourceKind : byte
{
    /// <summary>No resource node.</summary>
    None = 0,

    /// <summary>A tree (wood). Grows back after felling (B4, M3).</summary>
    Tree = 1,

    /// <summary>A stone outcrop.</summary>
    Stone = 2,

    /// <summary>An ore vein; never regrows (FR-WORLD-04).</summary>
    Ore = 3,

    /// <summary>A berry bush.</summary>
    BerryBush = 4,

    // 5 was Coal (a coal outcrop, up to generator v4); retired, never reuse.

    /// <summary>A tile of an ore vein (<see cref="Vein"/>), a large deposit for a mine (P-21); never regrows.</summary>
    OreVein = 6,

    // 7 was CoalVein (a tile of a coal vein, up to generator v5); retired with coal on 24.10.2026 (P-74), never reuse.
}

/// <summary>Kind of a point of interest (FR-WORLD-07, B7: the three MVP kinds from GDD §12). Values are part of the map hash.</summary>
public enum PoiKind : byte
{
    /// <summary>Not assigned. Never present on a generated map.</summary>
    None = 0,

    /// <summary>Treasure chest (сундук с сокровищами).</summary>
    Chest = 1,

    /// <summary>Ruins (руины).</summary>
    Ruins = 2,

    /// <summary>Monster lair (логово монстров).</summary>
    Lair = 3,
}

/// <summary>Faction owning a settlement site (FR-WORLD-09). MVP: humans and orcs. Values are part of the map hash.</summary>
public enum Faction : byte
{
    /// <summary>Not assigned. Never present on a generated map.</summary>
    None = 0,

    /// <summary>Humans (люди): a good faction.</summary>
    Human = 1,

    /// <summary>Orcs (орки): an evil faction, kept at least 240 tiles from the start (FR-WORLD-09, P-07).</summary>
    Orc = 2,
}

/// <summary>
/// How far the start search had to relax the B1 checks. Ordered from strict to lenient; part of the map hash.
/// </summary>
public enum StartRelaxation : byte
{
    /// <summary>Every check passed: forest, stone and water in the zone, flat building area, room for evil sites.</summary>
    None = 0,

    /// <summary>The water requirement was dropped.</summary>
    Water = 1,

    /// <summary>Water and the room for all evil settlement sites were dropped (fewer evil sites may be placed).</summary>
    EvilDistance = 2,

    /// <summary>
    /// No candidate passed even then (beyond B1): the start is the first allowed flat tile, or the land tile nearest
    /// to the map centre.
    /// </summary>
    Fallback = 3,
}

/// <summary>A point of interest on a tile.</summary>
/// <param name="Kind">Kind.</param>
/// <param name="X">Tile column.</param>
/// <param name="Y">Tile row.</param>
public readonly record struct PointOfInterest(PoiKind Kind, int X, int Y);

/// <summary>
/// An ore vein (P-21): a compact group of tiles of <see cref="Kind"/> around a centre tile, within
/// <see cref="Radius"/> of it. Its <see cref="Stock"/> is split over its tiles in the resource layer.
/// </summary>
/// <param name="Kind">A vein tile kind (<see cref="WorldNames.VeinKinds"/>): <see cref="ResourceKind.OreVein"/>.</param>
/// <param name="X">Centre tile column.</param>
/// <param name="Y">Centre tile row.</param>
/// <param name="Radius">Disc radius in tiles; every tile of the vein lies within it.</param>
/// <param name="Tiles">Number of tiles of the vein.</param>
/// <param name="Stock">Stock of the whole vein: the sum of its tiles' stocks.</param>
public readonly record struct Vein(ResourceKind Kind, int X, int Y, int Radius, int Tiles, int Stock);

/// <summary>The start tile of the hero (FR-WORLD-08).</summary>
/// <param name="X">Tile column.</param>
/// <param name="Y">Tile row.</param>
public readonly record struct StartPoint(int X, int Y);

/// <summary>A reserved settlement site: the centre tile of a square footprint (<see cref="Content.SettlementParams.SiteSize"/>).</summary>
/// <param name="Faction">Faction that will settle there (M5).</param>
/// <param name="X">Centre tile column.</param>
/// <param name="Y">Centre tile row.</param>
public readonly record struct SettlementSite(Faction Faction, int X, int Y);

/// <summary>
/// Data names (snake_case, used in <c>data/worldgen</c>) and art ids (<c>data/art/atlas.json</c>) of the world's
/// placed things.
/// </summary>
public static class WorldNames
{
    /// <summary>Pattern of point of interest kind names (also emitted into the JSON schema).</summary>
    public const string PoiKindPattern = "^(chest|ruins|lair)$";

    /// <summary>Pattern of vein kind names: the resource a vein holds (also emitted into the JSON schema).</summary>
    public const string VeinKindPattern = "^(ore)$";

    /// <summary>Pattern of faction names (also emitted into the JSON schema).</summary>
    public const string FactionPattern = "^(human|orc)$";

    /// <summary>Art id of a reserved settlement site.</summary>
    public const string SettlementSiteArtId = "settlement_site";

    /// <summary>Art id of the start marker.</summary>
    public const string StartMarkerArtId = "start_marker";

    // Indexed by the ResourceKind value; null for the retired values (5 and 7, coal).
    private static readonly string?[] _resourceNames = ["none", "tree", "stone", "ore", "berry_bush", null, "ore_vein"];
    private static readonly string?[] _resourceArtIds = ["", "tree", "rock", "ore", "berry_bush", null, "ore_vein"];
    private static readonly string[] _poiNames = ["none", "chest", "ruins", "lair"];
    private static readonly string[] _factionNames = ["none", "human", "orc"];

    /// <summary>Resource kinds that can appear on a generated map, in numeric order.</summary>
    public static IReadOnlyList<ResourceKind> Resources { get; } =
        [ResourceKind.Tree, ResourceKind.Stone, ResourceKind.Ore, ResourceKind.BerryBush, ResourceKind.OreVein];

    /// <summary>Length of an array indexed by the <see cref="ResourceKind"/> value (the largest value plus one).</summary>
    public const int ResourceKindSlots = (int)ResourceKind.OreVein + 1;

    /// <summary>Point of interest kinds that can appear on a generated map, in numeric order.</summary>
    public static IReadOnlyList<PoiKind> PoiKinds { get; } = [PoiKind.Chest, PoiKind.Ruins, PoiKind.Lair];

    /// <summary>Factions that can own sites, in numeric order.</summary>
    public static IReadOnlyList<Faction> Factions { get; } = [Faction.Human, Faction.Orc];

    /// <summary>Data name of a resource kind, e.g. <c>berry_bush</c>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Unknown kind.</exception>
    public static string ToName(ResourceKind kind) => Lookup(_resourceNames, (int)kind, kind);

    /// <summary>Data name of a point of interest kind, e.g. <c>ruins</c>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Unknown kind.</exception>
    public static string ToName(PoiKind kind) => Lookup(_poiNames, (int)kind, kind);

    /// <summary>Data name of a faction, e.g. <c>orc</c>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Unknown faction.</exception>
    public static string ToName(Faction faction) => Lookup(_factionNames, (int)faction, faction);

    /// <summary>Art id (atlas object cell) of a resource node, e.g. <c>rock</c> for stone.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="ResourceKind.None"/> or an unknown kind.</exception>
    public static string ArtId(ResourceKind kind) =>
        kind == ResourceKind.None ? throw new ArgumentOutOfRangeException(nameof(kind), kind, "No art for an empty tile.") : Lookup(_resourceArtIds, (int)kind, kind);

    /// <summary>Art id (atlas object cell) of a point of interest, e.g. <c>poi_chest</c>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PoiKind.None"/> or an unknown kind.</exception>
    public static string ArtId(PoiKind kind) =>
        kind == PoiKind.None ? throw new ArgumentOutOfRangeException(nameof(kind), kind, "No art for an unassigned point.") : "poi_" + ToName(kind);

    /// <summary>True for the tiles of a vein (<see cref="ResourceKind.OreVein"/>; coal veins were retired on 24.10.2026).</summary>
    public static bool IsVein(ResourceKind kind) => kind is ResourceKind.OreVein;

    /// <summary>The vein tile kinds, in numeric order.</summary>
    public static IReadOnlyList<ResourceKind> VeinKinds { get; } = [ResourceKind.OreVein];

    /// <summary>
    /// Data name of a vein tile kind (<c>ore</c>, as in <c>data/worldgen</c>); it is also the id of the item a mine takes
    /// from such a vein (the content check makes sure the item exists).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Not a vein kind.</exception>
    public static string VeinName(ResourceKind kind) => kind switch
    {
        ResourceKind.OreVein => "ore",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a vein kind."),
    };

    /// <summary>Parses a vein kind name (<c>ore</c>) into the vein tile kind; false for unknown names (<c>coal</c> is gone).</summary>
    public static bool TryParseVein(string? name, out ResourceKind kind)
    {
        kind = name switch
        {
            "ore" => ResourceKind.OreVein,
            _ => ResourceKind.None,
        };
        return kind != ResourceKind.None;
    }

    /// <summary>True for factions hostile to the player (kept away from the start, FR-WORLD-09).</summary>
    public static bool IsEvil(Faction faction) => faction == Faction.Orc;

    /// <summary>Parses a point of interest kind name; false for unknown names.</summary>
    public static bool TryParse(string? name, out PoiKind kind)
    {
        int index = Array.IndexOf(_poiNames, name);
        kind = index <= 0 ? PoiKind.None : (PoiKind)index;
        return index > 0;
    }

    /// <summary>Parses a faction name; false for unknown names.</summary>
    public static bool TryParse(string? name, out Faction faction)
    {
        int index = Array.IndexOf(_factionNames, name);
        faction = index <= 0 ? Faction.None : (Faction)index;
        return index > 0;
    }

    private static string Lookup<T>(string?[] names, int index, T value) =>
        (uint)index < (uint)names.Length && names[index] is { } name ? name : throw new ArgumentOutOfRangeException(nameof(value), value, $"Unknown {typeof(T).Name}.");
}
