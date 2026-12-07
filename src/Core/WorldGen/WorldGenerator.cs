using Core.Content;
using Core.WorldGen.Placement;
using Core.WorldGen.Terrain;

namespace Core.WorldGen;

/// <summary>Input of the generator: the pure function's arguments <c>{Seed, Size, Version}</c> plus the data parameters.</summary>
/// <param name="Seed">World seed.</param>
/// <param name="Size">Side of the square map in tiles: a multiple of 32 from <see cref="MinSize"/> to <see cref="MaxSize"/>.</param>
/// <param name="Params">Generator parameters from <c>data/worldgen</c> (<see cref="ContentCatalog.WorldGen"/>).</param>
/// <param name="Version">Generator version to reproduce; only <see cref="WorldGenerator.Version"/> is supported.</param>
public sealed record WorldGenRequest(ulong Seed, int Size, WorldGenParamsDef Params, int Version = WorldGenerator.Version)
{
    /// <summary>Smallest supported map side (tests use small maps; the game uses <see cref="StandardSizes"/>).</summary>
    public const int MinSize = 64;

    /// <summary>Largest supported map side.</summary>
    public const int MaxSize = 2048;

    /// <summary>
    /// Standard map sizes (FR-WORLD-02). Players get 1024 and 2048 (the default, P-07); 512 stays valid for tests and
    /// <c>--size</c>.
    /// </summary>
    public static IReadOnlyList<int> StandardSizes { get; } = [512, 1024, 2048];

    /// <summary>Throws when the request cannot be generated.</summary>
    /// <exception cref="ArgumentException">Bad size or missing parameters.</exception>
    /// <exception cref="NotSupportedException">The version is not the one this build implements.</exception>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Params, nameof(Params));
        if (Size < MinSize || Size > MaxSize || Size % ChunkCoord.Size != 0)
        {
            throw new ArgumentException($"Map size {Size} must be a multiple of {ChunkCoord.Size} between {MinSize} and {MaxSize}.", nameof(Size));
        }

        if (!WorldGenerator.IsSupportedVersion(Version))
        {
            throw new NotSupportedException(
                $"World generator v{Version} is not available in this build (it implements v{WorldGenerator.Version}); the same seed would give a different world.");
        }
    }
}

/// <summary>
/// The world generator (ADR 0006): a pipeline of pure functions of <see cref="WorldGenRequest"/>. Same request,
/// same bytes, on every platform (FR-WORLD-01).
/// </summary>
/// <remarks>
/// Numbers: noise is sampled with FastNoiseLite (double coordinates, float internals) using only + − × ÷ √, and is
/// converted to 16-bit fixed point right after sampling. Everything after that (quantiles, climate, biome table,
/// smoothing, priority-flood, river tracing) is integer arithmetic.
/// </remarks>
public static class WorldGenerator
{
    /// <summary>
    /// Version of the whole generation algorithm, <see cref="Generate"/> (steps 1–9), not only of the terrain stage.
    /// Stored in saves (<see cref="Save.SaveFormat.WorldGenVersion"/>), which rebuild the world from the seed with it.
    /// Bump it on any change that alters the <see cref="WorldMap"/> of some seed once that version has been released,
    /// and regenerate the golden terrain and world hashes. The terrain hash includes the version, so a bump also changes
    /// every terrain golden.
    /// </summary>
    /// <remarks>
    /// <para>v1 (M1, M1.1): terrain, resources, points of interest, start and settlement sites on the 32×16 grid (P-07).
    /// It was never released to players, so the placement steps and the 32×16 rescale went in without a bump.</para>
    /// <para>v2 (P-21, phase 3): ore and coal veins (<see cref="Placement.VeinStep"/>), coal nodes, the resource density
    /// cut to about a quarter after the 32×16 rescale and the start thresholds raised to match (research #10). It is a
    /// bump, not an in-place change, because it alters every world: a save of a v1 world is rejected at the header with
    /// <see cref="Save.SaveErrorKind.UnsupportedWorldGenVersion"/> before the map is rebuilt
    /// (<see cref="IsSupportedVersion"/> knows only the current version; no world migration before the first release).
    /// <see cref="Sim.WorldGenMismatchException"/> stays for a changed map under the same version, i.e. a forgotten bump.</para>
    /// <para>v3 (MVP wave 1, FR-WORLD-04): ragged stone, ore and coal clusters (a radial falloff against the biome's fill),
    /// lone stones scattered outside the clusters and clearings in the forests (<see cref="Placement.ResourceStep"/>).
    /// The terrain is the same as in v2, but the resources (and with them the start and the settlement sites) change in
    /// every world, so a save of a v2 world is rejected at the header the same way.</para>
    /// <para>v4 (M3, P-29): an ore and a coal vein near the start of every world (a step after the start),
    /// and a "guaranteed" flag of a vein in the hash. Terrain, nodes, natural veins, points of interest, the start
    /// and the settlement sites stay as in v3; only the tiles of the placed veins change. A save of a v3 world is
    /// rejected at the header the same way.</para>
    /// <para>v5 (M3, owner's decision of 22.10.2026): ore and coal only as veins in the mountains. The lone ore and coal
    /// nodes are gone (stone takes some of their mountain tiles, which moves the start and the settlement sites on some
    /// maps), the guaranteed veins near the start and their flag in the hash are gone (some maps have no ore or coal near
    /// the start), and a vein's stock is rolled from its kind's own range. A save of a v4 world is rejected at the header
    /// the same way.</para>
    /// <para>v6 (owner's decision of 24.10.2026, P-74): no coal. Every vein is an ore vein: the veins keep their places,
    /// sizes and stock ranges (the kind roll no longer picks coal), so only the kind of the former coal veins changes, and
    /// with it the map hash. A save of a v5 world is rejected at the header the same way.</para>
    /// <para>v7 (P-93): every mountain region (a 4-connected region of the vein mask) of at least
    /// <c>veins.minGuaranteedRegionTiles</c> tiles without a vein gets one after the main vein pass. The veins of that
    /// pass stay, but the new veins replace nodes and move the points of interest, the start and the settlement sites
    /// on some maps (most 2048² maps get a few). A save of a v6 world is rejected at the header the same way.</para>
    /// <para>v8 (wave 1b, frame K-1 with save format v22, SIM-009): on a map of at least <c>veins.startMinMapSize</c> (512) the
    /// start prefers a candidate with ore within <c>veins.startRadius</c> (100) tiles (a vein, or vein land for one), which moves
    /// the start on some maps; when the start has no vein centre that close, one more vein goes on the vein land nearest to it
    /// (<see cref="Placement.VeinStep.PlaceNearStart"/>), as the last step. Smaller maps (the test maps and the save samples) keep their worlds; a save of a v7 world is rejected at the
    /// header the same way (the one break of old saves the plan allows).</para>
    /// <para>v9 (step 3a, wave 3а.5, A1-25 «Угодья»): the layer of good land (<see cref="Placement.FertilityStep"/>, <see cref="WorldMap.IsGoodLand"/>)
    /// as the last step, in the map hash. It reads only the terrain: heights, biomes, rivers, nodes, veins, points of interest, the start and the
    /// settlement sites are those of v8, but a field on good land gives more, so every game plays differently. A save of a v8 world is rejected at
    /// the header the same way (before the first public build the save format is reset, ADR 0040).</para>
    /// </remarks>
    public const int Version = 9;

    /// <summary>True when this build can reproduce worlds of generator <paramref name="version"/>.</summary>
    public static bool IsSupportedVersion(int version) => version == Version;

    /// <summary>
    /// Terrain stage, ADR 0006 steps 1–4: heightfield, climate, biomes, rivers. Later stages (resources, points of
    /// interest, start, settlements) take the returned map as input.
    /// </summary>
    /// <exception cref="ArgumentException">Invalid request.</exception>
    /// <exception cref="NotSupportedException">Unsupported generator version.</exception>
    public static TerrainMap GenerateTerrain(WorldGenRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.Validate();
        var map = new TerrainMap(request.Seed, request.Size, request.Version);
        HeightStep.Run(map, request.Seed, request.Params.Height);
        ClimateStep.Run(map, request.Seed, request.Params.Climate);
        BiomeStep.Run(map, request.Params.Biomes);
        RiverStep.Run(map, request.Params.Rivers);
        return map;
    }

    /// <summary>
    /// The whole pipeline, ADR 0006 steps 1–9: the terrain (<see cref="GenerateTerrain"/>, unchanged), then resources,
    /// veins, points of interest, the start, the settlement sites, the vein near the start (v8) and the good land (v9). Hash the result with
    /// <see cref="WorldMap.ComputeHash"/>.
    /// </summary>
    /// <exception cref="ArgumentException">Invalid request or placement parameters (unknown names).</exception>
    /// <exception cref="NotSupportedException">Unsupported generator version.</exception>
    public static WorldMap Generate(WorldGenRequest request)
    {
        TerrainMap terrain = GenerateTerrain(request);
        WorldGenParamsDef p = request.Params;
        var world = new WorldMap(terrain);
        bool[] buildable = PlacementOps.Buildable(terrain);
        ResourceStep.Run(world, p.Resources);
        VeinStep.Run(world, p.Resources);
        PoiStep.Run(world, p.PointsOfInterest, buildable);
        var settlements = new SettlementStep(world, p.Settlements, buildable);
        StartStep.Run(world, p.Start, p.Resources.Veins, buildable, settlements);
        settlements.Run(world.Start);
        VeinStep.PlaceNearStart(world, p.Resources, p.Settlements.SiteSize);
        FertilityStep.Run(world, p.Fertility); // v9: the good land
        return world;
    }
}
