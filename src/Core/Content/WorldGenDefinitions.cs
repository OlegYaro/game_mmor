using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Core.WorldGen;

namespace Core.Content;

/// <summary>
/// Marker for a nested object inside a definition. The catalog validates the DataAnnotations of sections (and of
/// lists of sections) recursively, reporting JSON paths such as <c>$.items[0].height.octaves</c>.
/// </summary>
public interface IContentSection
{
}

/// <summary>
/// Parameters of the world generator (ADR 0006), <c>data/worldgen/*.json</c>. Exactly one definition must exist.
/// All numbers are integers: lengths in tiles, shares and weights in permille (thousandths). The generator turns
/// them into noise settings itself.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Height">Step 1: heightfield.</param>
/// <param name="Climate">Step 2: moisture and temperature.</param>
/// <param name="Biomes">Step 3: biome table and smoothing.</param>
/// <param name="Rivers">Step 4: rivers.</param>
/// <param name="Resources">Step 5: resource nodes (trees, stone, ore, coal, berry bushes) and the ore and coal veins.</param>
/// <param name="PointsOfInterest">Step 6: points of interest.</param>
/// <param name="Start">Step 7: the start location (B1).</param>
/// <param name="Settlements">Step 8: faction settlement sites.</param>
public sealed record WorldGenParamsDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    HeightParams Height,
    ClimateParams Climate,
    BiomeParams Biomes,
    RiverParams Rivers,
    ResourceParams Resources,
    PoiParams PointsOfInterest,
    StartParams Start,
    SettlementParams Settlements) : IContentDef
{
    /// <summary>
    /// Cross-field checks that DataAnnotations cannot express (run in the catalog's reference pass): increasing height
    /// quantiles, ordered rule ranges, a catch-all last biome rule so every tile gets a biome, ordered stock ranges,
    /// unique names in the placement lists, vein sizes and stocks that fit (no touching veins, a vein stock fits the
    /// 16-bit tile stock and gives every tile at least 1), guaranteed veins that stay apart and inside the start zone,
    /// and settlement sites that cannot overlap the start zone.
    /// </summary>
    /// <returns>(JSON path below the definition, message) per problem, in a fixed order.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency() =>
        CheckTerrain().Concat(CheckPlacement());

    private IEnumerable<(string Path, string Message)> CheckPlacement()
    {
        foreach ((string path, int min, int max) in new[]
        {
            ("resources.trees", Resources.Trees.StockMin, Resources.Trees.StockMax),
            ("resources.stone", Resources.Stone.StockMin, Resources.Stone.StockMax),
            ("resources.ore", Resources.Ore.StockMin, Resources.Ore.StockMax),
            ("resources.coal", Resources.Coal.StockMin, Resources.Coal.StockMax),
            ("resources.berries", Resources.Berries.StockMin, Resources.Berries.StockMax),
        })
        {
            if (min > max)
            {
                yield return (path, "stockMin must not exceed stockMax.");
            }
        }

        foreach ((string path, IEnumerable<string> names) in new[]
        {
            ("resources.trees.biomes", Resources.Trees.Biomes.Select(b => b.Biome)),
            ("resources.stone.biomes", Resources.Stone.Biomes.Select(b => b.Biome)),
            ("resources.ore.biomes", Resources.Ore.Biomes.Select(b => b.Biome)),
            ("resources.coal.biomes", Resources.Coal.Biomes.Select(b => b.Biome)),
            ("resources.berries.biomes", Resources.Berries.Biomes.Select(b => b.Biome)),
            ("resources.veins.biomes", Resources.Veins.Biomes.Select(b => b.Biome)),
            ("resources.veins.kinds", Resources.Veins.Kinds.Select(k => k.Kind)),
            ("pointsOfInterest.kinds", PointsOfInterest.Kinds.Select(k => k.Kind)),
            ("settlements.factions", Settlements.Factions.Select(f => f.Faction)),
        })
        {
            List<string> list = names.ToList();
            if (list.Distinct(StringComparer.Ordinal).Count() != list.Count)
            {
                yield return (path, "Every name may appear only once.");
            }
        }

        foreach ((string path, string message) in CheckVeins())
        {
            yield return (path, message);
        }

        if (PointsOfInterest.Kinds.Count == 0)
        {
            yield return ("pointsOfInterest.kinds", "At least one point of interest kind is required.");
        }

        if (Settlements.SiteSize % 2 == 0)
        {
            yield return ("settlements.siteSize", "The site footprint must have an odd side, so it has a centre tile.");
        }

        for (int i = 0; i < Settlements.Factions.Count; i++)
        {
            if (Settlements.Factions[i].MinStartDistance < Start.ZoneRadius + Settlements.SiteSize)
            {
                yield return ($"settlements.factions[{i}].minStartDistance",
                    "Must be at least start.zoneRadius + settlements.siteSize, so no site overlaps the start zone (FR-WORLD-08).");
            }
        }
    }

    private IEnumerable<(string Path, string Message)> CheckVeins()
    {
        VeinParams veins = Resources.Veins;
        if (veins.RadiusMin > veins.RadiusMax)
        {
            yield return ("resources.veins", "radiusMin must not exceed radiusMax.");
        }

        if (veins.MinSpacing <= 2 * veins.RadiusMax)
        {
            yield return ("resources.veins.minSpacing", "Must exceed 2 * radiusMax, so two veins never touch.");
        }

        // A vein has at most this many tiles (its bounding square), each of which needs a stock of at least 1.
        int side = (2 * veins.RadiusMax) + 1;
        for (int i = 0; i < veins.Kinds.Count; i++)
        {
            VeinKindDef kind = veins.Kinds[i];
            ClusterResourceParams? node = kind.Kind switch
            {
                "ore" => Resources.Ore,
                "coal" => Resources.Coal,
                _ => null,
            };
            if (node is null)
            {
                continue;
            }

            if (kind.StockMultiplierMinPermille > kind.StockMultiplierMaxPermille)
            {
                yield return ($"resources.veins.kinds[{i}]", "stockMultiplierMinPermille must not exceed stockMultiplierMaxPermille.");
            }
            else if (VeinParams.TotalStock(node, kind.StockMultiplierMaxPermille) > ushort.MaxValue)
            {
                yield return ($"resources.veins.kinds[{i}]", "The largest vein stock (average node stock * stockMultiplierMaxPermille / 1000) must not exceed 65535.");
            }
            else if (VeinParams.TotalStock(node, kind.StockMultiplierMinPermille) < (long)side * side)
            {
                yield return ($"resources.veins.kinds[{i}]", "The smallest vein stock must cover 1 per tile of the largest vein ((2 * radiusMax + 1)^2 tiles).");
            }
        }

        VeinGuaranteeParams guarantee = veins.Guarantee;
        if (!(guarantee.RadiusMin <= guarantee.RadiusMax && guarantee.RadiusMax <= guarantee.FallbackRadius))
        {
            yield return ("resources.veins.guarantee", "Must hold radiusMin <= radiusMax <= fallbackRadius.");
        }

        if (guarantee.MinSpacing <= (2 * veins.RadiusMax) + guarantee.MineSide)
        {
            yield return ("resources.veins.guarantee.minSpacing", "Must exceed 2 * radiusMax + mineSide, so no mine stands on two veins.");
        }

        if (guarantee.FallbackRadius + veins.RadiusMax > Start.ZoneRadius)
        {
            yield return ("resources.veins.guarantee.fallbackRadius",
                "fallbackRadius + radiusMax must not exceed start.zoneRadius, so no settlement site covers a guaranteed vein.");
        }
    }

    private IEnumerable<(string Path, string Message)> CheckTerrain()
    {
        if (!(Height.WaterPermille < Height.Step1Permille && Height.Step1Permille < Height.Step2Permille
            && Height.Step2Permille < Height.Step3Permille))
        {
            yield return ("height", "Height quantiles must increase: waterPermille < step1Permille < step2Permille < step3Permille.");
        }

        for (int i = 0; i < Biomes.Rules.Count; i++)
        {
            BiomeRuleDef rule = Biomes.Rules[i];
            if (rule.MinHeight > rule.MaxHeight || rule.MinMoisture > rule.MaxMoisture || rule.MinTemperature > rule.MaxTemperature)
            {
                yield return ($"biomes.rules[{i}]", "Every min* must not exceed the matching max*.");
            }
        }

        if (Biomes.Rules.Count == 0 || !Biomes.Rules[^1].IsCatchAll)
        {
            yield return ("biomes.rules", "The last biome rule must match every tile (full height, moisture and temperature ranges).");
        }
    }
}

/// <summary>Heightfield: OpenSimplex2 FBm on domain-warped coordinates, ocean falloff at the map edge, quantile steps.</summary>
/// <param name="Wavelength">Base feature size in tiles (noise frequency = 1 / wavelength).</param>
/// <param name="Octaves">FBm octaves.</param>
/// <param name="LacunarityPermille">Frequency multiplier per octave, in permille (2000 = x2).</param>
/// <param name="GainPermille">Amplitude multiplier per octave, in permille.</param>
/// <param name="WarpWavelength">Feature size of the domain warp noise in tiles.</param>
/// <param name="WarpAmplitude">Largest warp offset in tiles; 0 disables warping.</param>
/// <param name="WarpOctaves">Octaves of the (progressive) domain warp.</param>
/// <param name="OceanMargin">Width in tiles of the falloff that pulls the land down to the sea at the map edge.</param>
/// <param name="WaterPermille">Share of tiles below the water level (quantile of the continuous height).</param>
/// <param name="Step1Permille">Cumulative quantile from which land is step 1.</param>
/// <param name="Step2Permille">Cumulative quantile from which land is step 2.</param>
/// <param name="Step3Permille">Cumulative quantile from which land is step 3.</param>
/// <param name="MinLakeTiles">Inland water bodies smaller than this become land.</param>
/// <param name="MinIslandTiles">Land masses smaller than this become water.</param>
/// <param name="SmoothingPasses">Majority-filter passes over the land steps (removes one-tile bumps).</param>
/// <param name="MajorityThreshold">Votes (of the 3x3 land block, self included) the winning step needs to replace a tile.</param>
public sealed record HeightParams(
    [property: Range(16, 4096)] int Wavelength,
    [property: Range(1, 8)] int Octaves,
    [property: Range(1000, 4000)] int LacunarityPermille,
    [property: Range(100, 900)] int GainPermille,
    [property: Range(16, 4096)] int WarpWavelength,
    [property: Range(0, 512)] int WarpAmplitude,
    [property: Range(1, 6)] int WarpOctaves,
    [property: Range(1, 512)] int OceanMargin,
    [property: Range(1, 900)] int WaterPermille,
    [property: Range(1, 999)] int Step1Permille,
    [property: Range(1, 999)] int Step2Permille,
    [property: Range(1, 999)] int Step3Permille,
    [property: Range(1, 100000)] int MinLakeTiles,
    [property: Range(1, 100000)] int MinIslandTiles,
    [property: Range(0, 4)] int SmoothingPasses,
    [property: Range(5, 9)] int MajorityThreshold) : IContentSection;

/// <summary>Moisture and temperature fields (both rank-normalized to permille over land).</summary>
/// <param name="MoistureWavelength">Feature size of the moisture noise in tiles.</param>
/// <param name="MoistureOctaves">FBm octaves of the moisture noise.</param>
/// <param name="TemperatureWavelength">Feature size of the temperature noise in tiles.</param>
/// <param name="TemperatureOctaves">FBm octaves of the temperature noise.</param>
/// <param name="TemperatureLapsePermille">
/// How strongly height lowers temperature: the full continuous height range subtracts this share of the full
/// temperature-noise range before normalization.
/// </param>
public sealed record ClimateParams(
    [property: Range(16, 4096)] int MoistureWavelength,
    [property: Range(1, 8)] int MoistureOctaves,
    [property: Range(16, 4096)] int TemperatureWavelength,
    [property: Range(1, 8)] int TemperatureOctaves,
    [property: Range(0, 4000)] int TemperatureLapsePermille) : IContentSection;

/// <summary>Biome lookup table over (height step, moisture, temperature) and the smoothing applied afterwards.</summary>
/// <param name="SmoothingPasses">Majority-filter passes over land biomes (against checkerboard borders).</param>
/// <param name="MajorityThreshold">Votes (of the 3x3 land block, self included) the winning biome needs to replace a tile.</param>
/// <param name="Rules">Rules in priority order; the first match wins and the last one must match everything.</param>
public sealed record BiomeParams(
    [property: Range(0, 4)] int SmoothingPasses,
    [property: Range(5, 9)] int MajorityThreshold,
    IReadOnlyList<BiomeRuleDef> Rules) : IContentSection;

/// <summary>One row of the biome table. Ranges are inclusive; omitted bounds cover the full range.</summary>
/// <param name="Biome">Land biome name: <c>meadow</c>, <c>forest</c>, <c>mountain</c> or <c>wasteland</c>.</param>
/// <param name="MinHeight">Lowest height step (0–3).</param>
/// <param name="MaxHeight">Highest height step (0–3).</param>
/// <param name="MinMoisture">Lowest moisture, permille.</param>
/// <param name="MaxMoisture">Highest moisture, permille.</param>
/// <param name="MinTemperature">Lowest temperature, permille.</param>
/// <param name="MaxTemperature">Highest temperature, permille.</param>
public sealed record BiomeRuleDef(
    [property: RegularExpression(BiomeNames.LandPattern)] string Biome,
    [property: Range(0, 3)] int MinHeight = 0,
    [property: Range(0, 3)] int MaxHeight = 3,
    [property: Range(0, 1000)] int MinMoisture = 0,
    [property: Range(0, 1000)] int MaxMoisture = 1000,
    [property: Range(0, 1000)] int MinTemperature = 0,
    [property: Range(0, 1000)] int MaxTemperature = 1000) : IContentSection
{
    /// <summary>True when the rule covers every height, moisture and temperature.</summary>
    [JsonIgnore]
    public bool IsCatchAll =>
        MinHeight == 0 && MaxHeight == 3 && MinMoisture == 0 && MaxMoisture == 1000 && MinTemperature == 0 && MaxTemperature == 1000;

    /// <summary>True when the rule matches a tile.</summary>
    public bool Matches(int height, int moisture, int temperature) =>
        height >= MinHeight && height <= MaxHeight
        && moisture >= MinMoisture && moisture <= MaxMoisture
        && temperature >= MinTemperature && temperature <= MaxTemperature;
}

/// <summary>Rivers: priority-flood + D8 flow, sources in the mountains.</summary>
/// <param name="SourcesPerMillionTiles">Target number of river sources per 1 000 000 tiles (at least one on any map).</param>
/// <param name="MinSourceSpacing">Smallest distance in tiles between two river sources.</param>
/// <param name="MinLength">A source is used only when its path to water is at least this many tiles long.</param>
/// <param name="MeanderJitter">
/// Largest random extra rise (in 1/65535 height units) per tile when the flood fills depressions and flats; without
/// it rivers cross filled areas in straight lines.
/// </param>
public sealed record RiverParams(
    [property: Range(0, 1000)] int SourcesPerMillionTiles,
    [property: Range(1, 1024)] int MinSourceSpacing,
    [property: Range(1, 4096)] int MinLength,
    [property: Range(0, 1024)] int MeanderJitter) : IContentSection;

/// <summary>
/// Step 5: resource nodes, one per tile at most, each with a stock (B5). Applied in this order, a later kind never
/// replacing an earlier one: ore, coal, stone, trees, berry bushes. Nothing is placed on water or river tiles. Animals
/// are not placed by the generator (they spawn, M4). The veins are placed right after, over the nodes.
/// </summary>
/// <param name="Trees">Forest and grove density by a cellular automaton over smoothed noise.</param>
/// <param name="Stone">Stone clusters.</param>
/// <param name="Ore">Ore clusters (rarer, higher up).</param>
/// <param name="Coal">Coal clusters (a separate resource in the MVP, also in the mountains).</param>
/// <param name="Berries">Berry bushes along the borders between the listed biomes.</param>
/// <param name="Veins">Ore and coal veins: large deposits for mines (P-21).</param>
public sealed record ResourceParams(
    TreeParams Trees,
    ClusterResourceParams Stone,
    ClusterResourceParams Ore,
    ClusterResourceParams Coal,
    BerryParams Berries,
    VeinParams Veins) : IContentSection;

/// <summary>
/// Trees: every eligible tile gets a value mixing OpenSimplex2 FBm with per-tile white noise, minus a second, short
/// OpenSimplex2 noise (one octave) scaled by <c>ClearingPermille</c> that cuts clearings and ragged edges into the
/// forests; tiles whose rank among eligible tiles is below their biome's share start as trees. Then a cellular automaton
/// (B/S rule over the 8 neighbours) turns that into dense forests with clearings and small groves.
/// </summary>
/// <param name="NoiseWavelength">Feature size of the density noise in tiles.</param>
/// <param name="NoiseOctaves">FBm octaves of the density noise.</param>
/// <param name="NoisePermille">Weight of the smooth noise against per-tile white noise (1000 = noise only).</param>
/// <param name="ClearingWavelength">Feature size of the clearing noise in tiles.</param>
/// <param name="ClearingPermille">Weight of the clearing noise subtracted from the density, against the full density range (0 = no clearings).</param>
/// <param name="AutomatonPasses">Cellular automaton passes.</param>
/// <param name="BirthNeighbours">A treeless tile grows a tree with at least this many tree neighbours (9 = never).</param>
/// <param name="SurviveNeighbours">A tree stays with at least this many tree neighbours (0 = always).</param>
/// <param name="StockMin">Smallest wood stock of a tree.</param>
/// <param name="StockMax">Largest wood stock of a tree.</param>
/// <param name="Biomes">Biomes that grow trees and the initial tree share in each, permille.</param>
public sealed record TreeParams(
    [property: Range(4, 1024)] int NoiseWavelength,
    [property: Range(1, 8)] int NoiseOctaves,
    [property: Range(0, 1000)] int NoisePermille,
    [property: Range(2, 1024)] int ClearingWavelength,
    [property: Range(0, 1000)] int ClearingPermille,
    [property: Range(0, 16)] int AutomatonPasses,
    [property: Range(0, 9)] int BirthNeighbours,
    [property: Range(0, 9)] int SurviveNeighbours,
    [property: Range(1, 65535)] int StockMin,
    [property: Range(1, 65535)] int StockMax,
    IReadOnlyList<BiomeShareDef> Biomes) : IContentSection;

/// <summary>A land biome with a share or chance in permille.</summary>
/// <param name="Biome">Land biome name.</param>
/// <param name="Permille">Share or chance, permille.</param>
public sealed record BiomeShareDef(
    [property: RegularExpression(BiomeNames.LandPattern)] string Biome,
    [property: Range(0, 1000)] int Permille) : IContentSection;

/// <summary>
/// Clustered resources (cellular noise): the map is cut into square cells; each cell has one random feature point,
/// and around it a cluster of three overlapping discs. A tile can belong to a cluster when it lies in a disc of a cell
/// whose roll is below the chance of the tile's biome, using that biome's radius. Inside a disc the tile's falloff
/// <c>1000 - 1000 * d² / r²</c> (1000 at the centre, 0 at the rim) is averaged with per-tile white noise (0..999); the
/// tile is taken when that average reaches <c>1000 - fillPermille</c>, so clusters thin out towards ragged edges and
/// get holes (fill 1000 keeps the whole discs). Outside clusters single nodes are scattered with the biome's
/// <c>scatterPermille</c>.
/// </summary>
/// <param name="CellSize">Side of a cell in tiles: on average at most one cluster per cell.</param>
/// <param name="MinHeight">Lowest height step (0–3) that can hold the resource.</param>
/// <param name="StockMin">Smallest stock of a node.</param>
/// <param name="StockMax">Largest stock of a node.</param>
/// <param name="Biomes">Biomes that can hold clusters; others never do.</param>
public sealed record ClusterResourceParams(
    [property: Range(4, 256)] int CellSize,
    [property: Range(0, 3)] int MinHeight,
    [property: Range(1, 65535)] int StockMin,
    [property: Range(1, 65535)] int StockMax,
    IReadOnlyList<ClusterBiomeDef> Biomes) : IContentSection;

/// <summary>How a clustered resource appears in one biome.</summary>
/// <param name="Biome">Land biome name.</param>
/// <param name="ChancePermille">Chance that a cell holds a cluster, permille.</param>
/// <param name="Radius">Largest disc radius in tiles (each disc gets a random radius from half of it up to it).</param>
/// <param name="FillPermille">How full a cluster is, permille: 1000 fills the whole discs, lower values thin the rim out and leave holes (0 = no cluster tiles).</param>
/// <param name="ScatterPermille">Chance of a lone node on an eligible tile of the biome outside the clusters, permille.</param>
public sealed record ClusterBiomeDef(
    [property: RegularExpression(BiomeNames.LandPattern)] string Biome,
    [property: Range(0, 1000)] int ChancePermille,
    [property: Range(1, 64)] int Radius,
    [property: Range(0, 1000)] int FillPermille,
    [property: Range(0, 1000)] int ScatterPermille) : IContentSection;

/// <summary>
/// Veins (P-21): compact deposits of ore or coal for mines, placed after the resource nodes like the points of interest.
/// One candidate per square cell (a jittered grid point) whose tile lies in a listed biome at its height and wins the
/// biome's chance roll; candidates are tried in seeded order and accepted when no accepted vein lies closer than the
/// minimum spacing. A vein is a disc of tiles of its biome mask with a ragged outer ring; it replaces the nodes there.
/// Its whole stock is the average node stock of its resource (<c>(stockMin + stockMax) / 2</c>) times a multiplier
/// rolled per vein, split evenly over its tiles.
/// </summary>
/// <param name="CellSize">Side of a grid cell in tiles: at most one candidate per cell.</param>
/// <param name="MinSpacing">Smallest distance in tiles between the centres of two veins (more than 2 * radiusMax).</param>
/// <param name="RadiusMin">Smallest disc radius of a vein in tiles.</param>
/// <param name="RadiusMax">Largest disc radius of a vein in tiles.</param>
/// <param name="MinTiles">A candidate whose disc holds fewer tiles of the biome mask is skipped.</param>
/// <param name="EdgeJitterPermille">Chance that a tile of the outer ring of the disc is left out (ragged edge), permille.</param>
/// <param name="Biomes">Biomes that hold veins, with the chance per candidate and the lowest height step.</param>
/// <param name="Kinds">Vein kinds with their weights and stock multipliers; an empty list places no veins.</param>
/// <param name="Guarantee">Where the veins of the guaranteed kinds go when none lies near the start (M3).</param>
public sealed record VeinParams(
    [property: Range(16, 256)] int CellSize,
    [property: Range(1, 512)] int MinSpacing,
    [property: Range(1, 8)] int RadiusMin,
    [property: Range(1, 8)] int RadiusMax,
    [property: Range(1, 289)] int MinTiles,
    [property: Range(0, 1000)] int EdgeJitterPermille,
    IReadOnlyList<VeinBiomeDef> Biomes,
    IReadOnlyList<VeinKindDef> Kinds,
    VeinGuaranteeParams Guarantee) : IContentSection
{
    /// <summary>Whole stock of a vein: the average stock of a <paramref name="node"/> times a multiplier in permille.</summary>
    public static long TotalStock(ClusterResourceParams node, int multiplierPermille)
    {
        ArgumentNullException.ThrowIfNull(node);
        return (long)((node.StockMin + node.StockMax) / 2) * multiplierPermille / 1000;
    }
}

/// <summary>How veins appear in one biome.</summary>
/// <param name="Biome">Land biome name.</param>
/// <param name="ChancePermille">Chance that a candidate in this biome becomes a vein, permille.</param>
/// <param name="MinHeight">Lowest height step (0–3) of a vein tile in this biome.</param>
public sealed record VeinBiomeDef(
    [property: RegularExpression(BiomeNames.LandPattern)] string Biome,
    [property: Range(0, 1000)] int ChancePermille,
    [property: Range(0, 3)] int MinHeight) : IContentSection;

/// <summary>A vein kind: the resource it holds, its weight and the range of its stock multiplier.</summary>
/// <param name="Kind">Resource of the vein: <c>ore</c> or <c>coal</c>.</param>
/// <param name="Weight">Relative weight.</param>
/// <param name="StockMultiplierMinPermille">Smallest multiplier of the average node stock, permille (5000 = x5).</param>
/// <param name="StockMultiplierMaxPermille">Largest multiplier of the average node stock, permille (10000 = x10).</param>
/// <param name="Guaranteed">
/// True when every world has a vein of this kind near the start (M3, <see cref="VeinGuaranteeParams"/>), so the
/// chains that need it work on every map.
/// </param>
public sealed record VeinKindDef(
    [property: RegularExpression(WorldNames.VeinKindPattern)] string Kind,
    [property: Range(1, 1000)] int Weight,
    [property: Range(1000, 50000)] int StockMultiplierMinPermille,
    [property: Range(1000, 50000)] int StockMultiplierMaxPermille,
    bool Guaranteed) : IContentSection;

/// <summary>
/// Guaranteed veins at the start (M3, P-29; ADR 0006): placed after the start (step 7), before the settlement sites. For
/// every guaranteed kind with no usable vein centred within <see cref="RadiusMax"/> of the start, one vein of that kind
/// is placed with its centre between <see cref="RadiusMin"/> and <see cref="RadiusMax"/> tiles from the start, or, when
/// no tile there fits, up to <see cref="FallbackRadius"/>. A vein is usable when a walker can reach it from the start
/// and a <see cref="MineSide"/> square mine fits on it. It takes only open tiles without a node and is sized, stocked
/// and edged like a natural vein.
/// </summary>
/// <param name="RadiusMin">Nearest distance in tiles from the start to the centre of a placed vein (keeps it off the camp).</param>
/// <param name="RadiusMax">Farthest distance of a vein that counts, and of a placed one in the first pass.</param>
/// <param name="FallbackRadius">Farthest distance of a placed vein in the second pass; inside the first era's territory.</param>
/// <param name="MinSpacing">Smallest distance in tiles between a placed vein and any other vein.</param>
/// <param name="MineSide">Side of the square a mine needs (the mine footprint in <c>data/buildings</c>).</param>
/// <param name="Biomes">Where a vein may be placed, in order of preference: a tile takes the rank of the first entry it matches; tiles matching none are never used.</param>
public sealed record VeinGuaranteeParams(
    [property: Range(1, 256)] int RadiusMin,
    [property: Range(1, 256)] int RadiusMax,
    [property: Range(1, 256)] int FallbackRadius,
    [property: Range(1, 512)] int MinSpacing,
    [property: Range(1, 8)] int MineSide,
    IReadOnlyList<VeinGuaranteeBiomeDef> Biomes) : IContentSection;

/// <summary>A biome (from a height step) where a guaranteed vein may be placed.</summary>
/// <param name="Biome">Land biome name.</param>
/// <param name="MinHeight">Lowest height step (0–3) of the vein centre.</param>
public sealed record VeinGuaranteeBiomeDef(
    [property: RegularExpression(BiomeNames.LandPattern)] string Biome,
    [property: Range(0, 3)] int MinHeight) : IContentSection;

/// <summary>Berry bushes: on tiles of a listed biome within <c>EdgeDistance</c> of a tile of another listed biome.</summary>
/// <param name="EdgeDistance">Largest Chebyshev distance in tiles to the other biome.</param>
/// <param name="StockMin">Smallest berry stock of a bush.</param>
/// <param name="StockMax">Largest berry stock of a bush.</param>
/// <param name="Biomes">Biomes whose borders hold bushes, with the chance per border tile, permille.</param>
public sealed record BerryParams(
    [property: Range(1, 16)] int EdgeDistance,
    [property: Range(1, 65535)] int StockMin,
    [property: Range(1, 65535)] int StockMax,
    IReadOnlyList<BiomeShareDef> Biomes) : IContentSection;

/// <summary>
/// Step 6: points of interest (FR-WORLD-07, B7), placed Poisson-disk style (dart throwing in seeded order with a
/// minimum spacing) on flat land until the target count is reached.
/// </summary>
/// <param name="TilesPerPoi">
/// Target density: one point per this many land tiles (6400 = one per 80x80, i.e. FR-WORLD-07's one per 40x40 tiles of
/// the former 64x32 grid, P-07).
/// </param>
/// <param name="MinSpacing">Smallest distance in tiles between two points.</param>
/// <param name="EdgeMargin">Points keep this many tiles from the map edge.</param>
/// <param name="Kinds">Kinds with their relative weights.</param>
public sealed record PoiParams(
    [property: Range(100, 1000000)] int TilesPerPoi,
    [property: Range(1, 512)] int MinSpacing,
    [property: Range(0, 256)] int EdgeMargin,
    IReadOnlyList<PoiKindDef> Kinds) : IContentSection;

/// <summary>A point of interest kind and its weight.</summary>
/// <param name="Kind">Kind name: <c>chest</c>, <c>ruins</c> or <c>lair</c>.</param>
/// <param name="Weight">Relative weight.</param>
public sealed record PoiKindDef(
    [property: RegularExpression(WorldNames.PoiKindPattern)] string Kind,
    [property: Range(1, 1000)] int Weight) : IContentSection;

/// <summary>
/// Step 7: the start location (FR-WORLD-08, B1). Candidates on a grid are tried in seeded order; the first one that
/// passes every check wins. When none does, the checks are relaxed step by step (water first, then the room for evil
/// settlements) and the result carries a warning.
/// </summary>
/// <param name="Biome">Land biome the start tile must have.</param>
/// <param name="ZoneRadius">Radius of the start zone in tiles.</param>
/// <param name="MinTreeTiles">Tree tiles the zone needs.</param>
/// <param name="MinStoneTiles">Stone tiles the zone needs.</param>
/// <param name="MinWaterTiles">Water or river tiles the zone needs.</param>
/// <param name="FlatRadius">Radius of the building area around the start (B2).</param>
/// <param name="MinFlatPermille">Share of buildable tiles the building area needs, permille.</param>
/// <param name="PoiClearance">No point of interest may lie closer to the start than this.</param>
/// <param name="EdgeMargin">The start keeps this many tiles from the map edge.</param>
/// <param name="CandidateSpacing">Grid step of the start candidates in tiles.</param>
public sealed record StartParams(
    [property: RegularExpression(BiomeNames.LandPattern)] string Biome,
    [property: Range(1, 256)] int ZoneRadius,
    [property: Range(0, 100000)] int MinTreeTiles,
    [property: Range(0, 100000)] int MinStoneTiles,
    [property: Range(0, 100000)] int MinWaterTiles,
    [property: Range(1, 64)] int FlatRadius,
    [property: Range(0, 1000)] int MinFlatPermille,
    [property: Range(0, 256)] int PoiClearance,
    [property: Range(0, 1024)] int EdgeMargin,
    [property: Range(1, 64)] int CandidateSpacing) : IContentSection;

/// <summary>
/// Step 8: reserved settlement sites of factions (FR-WORLD-09): square clearings of flat land, no river, no point of
/// interest. Evil factions are placed first and only on clearings outside their start distance, so the distance is
/// guaranteed by construction. Resources inside a placed footprint are removed.
/// </summary>
/// <param name="SiteSize">Side of the square footprint in tiles (odd).</param>
/// <param name="MinSpacing">Smallest distance in tiles between the centres of two sites.</param>
/// <param name="EdgeMargin">Footprints keep this many tiles from the map edge.</param>
/// <param name="PoiClearance">No point of interest within this many tiles of a footprint.</param>
/// <param name="Factions">Factions with sites.</param>
public sealed record SettlementParams(
    [property: Range(3, 31)] int SiteSize,
    [property: Range(1, 1024)] int MinSpacing,
    [property: Range(0, 256)] int EdgeMargin,
    [property: Range(0, 256)] int PoiClearance,
    IReadOnlyList<FactionSitesDef> Factions) : IContentSection;

/// <summary>Sites of one faction.</summary>
/// <param name="Faction">Faction name: <c>human</c> or <c>orc</c>.</param>
/// <param name="PerMillionTiles">Target number of sites per 1 000 000 map tiles (at least one on any map when positive).</param>
/// <param name="MinStartDistance">
/// Smallest distance in tiles from the start to a site centre (at least 240 for evil factions: FR-WORLD-09's 120 tiles of
/// the former 64x32 grid, P-07).
/// </param>
/// <param name="PreferredBiome">Clearings in this biome are tried first.</param>
public sealed record FactionSitesDef(
    [property: RegularExpression(WorldNames.FactionPattern)] string Faction,
    [property: Range(0, 1000)] int PerMillionTiles,
    [property: Range(0, 4096)] int MinStartDistance,
    [property: RegularExpression(BiomeNames.LandPattern)] string PreferredBiome) : IContentSection;

/// <summary>File envelope for <c>data/worldgen/*.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record WorldGenFile(
    IReadOnlyList<WorldGenParamsDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
