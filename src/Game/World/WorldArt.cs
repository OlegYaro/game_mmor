using Core.Geometry;
using Core.Tiles;
using Core.WorldGen;
using Godot;

namespace Game.World;

/// <summary>Object kinds drawn on the objects layer, in priority order (lower value wins a shared tile).</summary>
public enum WorldObject : byte
{
    /// <summary>Hero start marker.</summary>
    StartMarker = 0,

    /// <summary>Treasure chest point of interest.</summary>
    PoiChest = 1,

    /// <summary>Ruins point of interest.</summary>
    PoiRuins = 2,

    /// <summary>Monster lair point of interest.</summary>
    PoiLair = 3,

    /// <summary>Reserved settlement site (centre tile).</summary>
    SettlementSite = 4,

    /// <summary>Tree resource node.</summary>
    Tree = 5,

    /// <summary>Stone resource node.</summary>
    Rock = 6,

    /// <summary>Berry bush resource node.</summary>
    BerryBush = 7,

    /// <summary>Planted sapling (flora, shown where no special object or node is).</summary>
    Sapling = 8,

    /// <summary>Stump of a felled tree (flora).</summary>
    Stump = 9,

    /// <summary>Grass tuft decor, variant 0 (decor values are drawn on the decor layer only, see <see cref="DecorRules"/>).</summary>
    DecorTuft0 = 10,

    /// <summary>Grass tuft decor, variant 1.</summary>
    DecorTuft1 = 11,

    /// <summary>Grass tuft decor, variant 2.</summary>
    DecorTuft2 = 12,

    /// <summary>Flower decor, variant 0.</summary>
    DecorFlower0 = 13,

    /// <summary>Flower decor, variant 1.</summary>
    DecorFlower1 = 14,

    /// <summary>Flower decor, variant 2.</summary>
    DecorFlower2 = 15,

    /// <summary>Flower decor, variant 3.</summary>
    DecorFlower3 = 16,

    /// <summary>Flower decor, variant 4.</summary>
    DecorFlower4 = 17,

    /// <summary>Pebbles decor, variant 0.</summary>
    DecorPebbles0 = 18,

    /// <summary>Pebbles decor, variant 1.</summary>
    DecorPebbles1 = 19,

    /// <summary>Mushroom decor.</summary>
    DecorMushroom = 20,

    /// <summary>Fallen log decor.</summary>
    DecorLog = 21,

    /// <summary>Small bush decor (no resource).</summary>
    DecorBush = 22,

    /// <summary>Bare dirt patch decor, variant 0.</summary>
    DecorDirt0 = 23,

    /// <summary>Bare dirt patch decor, variant 1.</summary>
    DecorDirt1 = 24,

    /// <summary>Fern decor (forest).</summary>
    DecorFern = 25,

    /// <summary>Dry grass decor (wasteland), variant 0.</summary>
    DecorDryGrass0 = 26,

    /// <summary>Dry grass decor, variant 1.</summary>
    DecorDryGrass1 = 27,

    /// <summary>Drifting sand decor (wasteland), phase copy 0 of the loop.</summary>
    DecorSandDrift0 = 28,

    /// <summary>Drifting sand decor, phase copy 1.</summary>
    DecorSandDrift1 = 29,

    /// <summary>Drifting sand decor, phase copy 2.</summary>
    DecorSandDrift2 = 30,

    /// <summary>Butterfly decor (meadow), variant 0: a fluttering loop over the grass.</summary>
    DecorButterfly0 = 31,

    /// <summary>Butterfly decor, variant 1.</summary>
    DecorButterfly1 = 32,

    /// <summary>A chest the hero has opened (K1): lid up, empty.</summary>
    PoiChestOpen = 33,

    /// <summary>Ruins the hero has searched (K1).</summary>
    PoiRuinsOpen = 34,

    /// <summary>A sapling in its second stage, a young tree (flora <see cref="FloraState.Young"/>, P-70).</summary>
    SaplingYoung = 35,

    /// <summary>Wave 4: a place of power on an ore vein, guarded (the old mine: a timbered adit, orc banners, smoke).</summary>
    PoiLairMine = 36,

    /// <summary>Wave 4: a guarded quarry (cut stone, a wolf den, bones).</summary>
    PoiLairQuarry = 37,

    /// <summary>Wave 4: a guarded sacred grove (a ring of standing stones, a wolf den).</summary>
    PoiLairGrove = 38,

    /// <summary>Wave 4: a guarded ruined farmstead (a burnt hut, an orc banner, a cage, smoke).</summary>
    PoiLairFarmstead = 39,

    /// <summary>Wave 4: a place of power the player holds (the player's banner over it).</summary>
    PoiLairTaken = 40,
}

/// <summary>
/// The TileSet built in code from the atlas table (ADR 0010) and the lookups from map data to tiles. One TileSet serves
/// every chunk layer: source <see cref="GroundSource"/> holds the ground cells (one tile per biome × height × variant;
/// the height art already contains the raised block, placed with <c>TextureOrigin</c>), source <see cref="ObjectSource"/>
/// holds the objects with one alternative per height step and jitter offset (<see cref="ObjectAlternative"/>:
/// <c>TextureOrigin</c> lifted by the height step per step and shifted by <see cref="TreeVariant.JitterOffsets"/>). Rivers have
/// no cells: their tiles show the land of the bank biome and <see cref="RiverLayer"/> draws the water on top.
/// </summary>
public sealed class WorldArt
{
    /// <summary>Atlas source id of ground tiles.</summary>
    public const int GroundSource = 0;

    /// <summary>Atlas source id of objects.</summary>
    public const int ObjectSource = 1;

    /// <summary>Number of art variants per ground kind and height.</summary>
    public const int Variants = 12;

    /// <summary>Number of art variants per road overlay kind.</summary>
    public const int OverlayVariants = 4;

    /// <summary>
    /// Art id of the base tree cell (broadleaf, phase copy 0): the swaying loop. A TileSet animation has no per-cell phase, so
    /// the map mixes species and a phase copy per tile (<see cref="TreeVariant"/>) to keep trees from swaying in step.
    /// </summary>
    public const string TreeArtId = "tree_sway";

    private const int LandKinds = 4;
    private const int WaterKind = 4;
    private const int Heights = TerrainMap.MaxHeight + 1;

    private static readonly string[] _landNames = ["meadow", "forest", "mountain", "wasteland"];
    private static readonly string[] _objectIds =
        [
            WorldNames.StartMarkerArtId, "poi_chest", "poi_ruins", "poi_lair", WorldNames.SettlementSiteArtId, TreeArtId, "rock", "berry_bush", "sapling", "stump",
            "decor_tuft_v0", "decor_tuft_v1", "decor_tuft_v2", "decor_flower_v0", "decor_flower_v1", "decor_flower_v2", "decor_flower_v3", "decor_flower_v4",
            "decor_pebbles_v0", "decor_pebbles_v1", "decor_mushroom", "decor_log", "decor_bush", "decor_dirt_v0", "decor_dirt_v1", "decor_fern",
            "decor_drygrass_v0", "decor_drygrass_v1", "decor_sand_drift_p0", "decor_sand_drift_p1", "decor_sand_drift_p2",
            "decor_butterfly_v0", "decor_butterfly_v1", "poi_chest_open", "poi_ruins_open", "sapling_young",
            "poi_lair_old_mine", "poi_lair_quarry", "poi_lair_grove", "poi_lair_farmstead", "poi_lair_taken",
        ];

    // Tree tiles per species (TreeSpecies order) × sway phase copy, and the matching shake and fall cells (sprites).
    private static readonly string[] _treeIds = [TreeArtId, TreeArtId + "_p1", "tree_sway_b", "tree_sway_b_p1", "tree_fir_sway", "tree_fir_sway_p1"];
    private static readonly string[] _treeShakeIds = ["tree_shake", "tree_shake_b", "tree_fir_shake"];
    private static readonly string[] _treeFallIds = ["tree_fall", "tree_fall_b", "tree_fir_fall"];

    // Rock tiles: the art variants of a stone node.
    private static readonly string[] _rockIds = ["rock", "rock_v1", "rock_v2"];

    private static WorldArt? _shared;

    // (source, atlas coords) per land kind × height × variant; index LandKinds is water.
    private readonly (int Source, Vector2I Coords)[] _ground = new (int, Vector2I)[(LandKinds + 1) * Heights * Variants];

    private readonly Vector2I[] _objects = new Vector2I[_objectIds.Length];
    private readonly Vector2I[] _trees = new Vector2I[_treeIds.Length];
    private readonly Vector2I[] _rocks = new Vector2I[_rockIds.Length];
    private readonly AtlasCell[] _treeShakes = new AtlasCell[_treeShakeIds.Length];
    private readonly AtlasCell[] _treeFalls = new AtlasCell[_treeFallIds.Length];

    // Road overlay tiles (ground source, one alternative per height step) per class (trail, road, paved: step 3a) × variant.
    private static readonly string[] _overlayKinds = ["trail", "road", "paved"];
    private readonly Vector2I[] _overlays = new Vector2I[_overlayKinds.Length * OverlayVariants];

    // Vein overlay tiles (ground source, one alternative per height step) per variant (ore only since coal left, 24.10.2026).
    private readonly Vector2I[] _veinOverlays = new Vector2I[OverlayVariants];

    // Step 3a: kerb tiles of the built roads (ground source, one alternative per height step) per mask 1..15 (index 0 unused).
    private readonly Vector2I[] _kerbs = new Vector2I[16];

    // Step 3a: straight packed road tiles with wheel ruts (ground source, one alternative per height step): along x × variant, then along y.
    private readonly Vector2I[] _ruts = new Vector2I[2 * OverlayVariants];

    /// <summary>Shape variants per edge overlay (kind × mask).</summary>
    public const int EdgeVariants = 2;

    /// <summary>Edge overlay kinds in rank order: land kinds 0–3, then water (shore band).</summary>
    public const int EdgeKinds = LandKinds + 1;

    // Edge overlay tiles (ground source, one alternative per height step) per kind × mask (1..15) × variant.
    private readonly Vector2I[] _edges = new Vector2I[EdgeKinds * 16 * EdgeVariants];

    private WorldArt(TileSet tileSet) => TileSet = tileSet;

    /// <summary>The atlas table the art was built from (sprites outside the TileSet, e.g. the hero, read their cells here).</summary>
    public AtlasTable Table { get; private set; } = null!;

    /// <summary>Pixels the tallest object art reaches above its tile's ground centre (from the table's object cells).</summary>
    public int ObjectRise { get; private set; }

    /// <summary>The shared TileSet (isometric, DiamondDown, <see cref="IsoProjection.TileWidth"/>×<see cref="IsoProjection.TileHeight"/>).</summary>
    public TileSet TileSet { get; }

    /// <summary>
    /// Loads the atlas table and builds the TileSet once per process; later calls return the same instance.
    /// </summary>
    public static bool TryGetShared(out WorldArt art, out string error)
    {
        if (_shared is not null)
        {
            art = _shared;
            error = string.Empty;
            return true;
        }

        if (!AtlasTable.TryLoad(out AtlasTable table, out error) || !TryBuild(table, out art, out error))
        {
            art = null!;
            return false;
        }

        _shared = art;
        return true;
    }

    /// <summary>Builds the TileSet and lookups from <paramref name="table"/>.</summary>
    public static bool TryBuild(AtlasTable table, out WorldArt art, out string error)
    {
        ArgumentNullException.ThrowIfNull(table);
        art = null!;
        if (table.TileWidth != IsoProjection.TileWidth || table.TileHeight != IsoProjection.TileHeight || table.HeightStep != IsoProjection.HeightStep)
        {
            error = $"Art table geometry {table.TileWidth}x{table.TileHeight}/{table.HeightStep} does not match the projection {IsoProjection.TileWidth}x{IsoProjection.TileHeight}/{IsoProjection.HeightStep}.";
            return false;
        }

        var tileSet = new TileSet
        {
            TileShape = TileSet.TileShapeEnum.Isometric,
            TileLayout = TileSet.TileLayoutEnum.DiamondDown,
            TileOffsetAxis = TileSet.TileOffsetAxisEnum.Horizontal,
            TileSize = new Vector2I(IsoProjection.TileWidth, IsoProjection.TileHeight),
        };
        var built = new WorldArt(tileSet) { Table = table };

        TileSetAtlasSource? ground = CreateSource(table, "tiles", out Vector2I groundUnit, out error);
        if (ground is null)
        {
            return false;
        }

        TileSetAtlasSource? objects = CreateSource(table, "objects", out Vector2I objectUnit, out error);
        if (objects is null)
        {
            return false;
        }

        tileSet.AddSource(ground, GroundSource);
        tileSet.AddSource(objects, ObjectSource);

        // Land: every biome × height × variant. Water exists only at height 0 (its surface is at the lowest land level).
        for (int kind = 0; kind <= LandKinds; kind++)
        {
            for (int h = 0; h < Heights; h++)
            {
                for (int v = 0; v < Variants; v++)
                {
                    string id = kind == WaterKind ? $"water_h0_v{v}" : $"{_landNames[kind]}_h{h}_v{v}";
                    if (!table.TryGet(id, out AtlasCell cell))
                    {
                        error = $"Art table has no ground cell '{id}'.";
                        return false;
                    }

                    built._ground[Index(kind, h, v)] = (GroundSource, AddTile(ground, cell, groundUnit, heights: 1));
                }
            }
        }

        if (!built.AddObjects(table, objects, objectUnit, _objectIds, built._objects, out error)
            || !built.AddObjects(table, objects, objectUnit, _treeIds, built._trees, out error)
            || !built.AddObjects(table, objects, objectUnit, _rockIds, built._rocks, out error)
            || !TryGetCells(table, _treeShakeIds, built._treeShakes, out error)
            || !TryGetCells(table, _treeFallIds, built._treeFalls, out error))
        {
            return false;
        }

        SetWind(table, objects, objectUnit);

        // Overlays live in the tiles atlas next to the ground, so they share its source; alternative h lifts them h steps.
        for (int c = 0; c < _overlayKinds.Length; c++)
        {
            for (int v = 0; v < OverlayVariants; v++)
            {
                string id = $"{_overlayKinds[c]}_v{v}";
                if (!table.TryGet(id, out AtlasCell cell) || cell.Kind != "overlay")
                {
                    error = $"Art table has no overlay cell '{id}'.";
                    return false;
                }

                built._overlays[(c * OverlayVariants) + v] = AddTile(ground, cell, groundUnit, heights: Heights);
            }
        }

        for (int v = 0; v < OverlayVariants; v++)
        {
            string id = $"ore_vein_v{v}";
            if (!table.TryGet(id, out AtlasCell cell) || cell.Kind != "overlay")
            {
                error = $"Art table has no overlay cell '{id}'.";
                return false;
            }

            built._veinOverlays[v] = AddTile(ground, cell, groundUnit, heights: Heights);
        }

        for (int mask = 1; mask < 16; mask++)
        {
            string id = $"kerb_m{mask}";
            if (!table.TryGet(id, out AtlasCell cell) || cell.Kind != "overlay")
            {
                error = $"Art table has no kerb cell '{id}'.";
                return false;
            }

            built._kerbs[mask] = AddTile(ground, cell, groundUnit, heights: Heights);
        }

        for (int r = 0; r < 2 * OverlayVariants; r++)
        {
            string id = $"road_{(r < OverlayVariants ? "x" : "y")}_v{r % OverlayVariants}";
            if (!table.TryGet(id, out AtlasCell cell) || cell.Kind != "overlay")
            {
                error = $"Art table has no road cell '{id}'.";
                return false;
            }

            built._ruts[r] = AddTile(ground, cell, groundUnit, heights: Heights);
        }

        // Edge overlays: a stronger neighbouring kind spills over the shared edge of a tile (ADR 0010).
        for (int k = 0; k < EdgeKinds; k++)
        {
            string kindName = k == WaterKind ? "water" : _landNames[k];
            for (int mask = 1; mask < 16; mask++)
            {
                for (int v = 0; v < EdgeVariants; v++)
                {
                    string id = $"edge_{kindName}_m{mask}_v{v}";
                    if (!table.TryGet(id, out AtlasCell cell) || cell.Kind != "overlay")
                    {
                        error = $"Art table has no edge overlay cell '{id}'.";
                        return false;
                    }

                    built._edges[EdgeIndex(k, mask, v)] = AddTile(ground, cell, groundUnit, heights: Heights);
                }
            }
        }

        art = built;
        error = string.Empty;
        return true;
    }

    /// <summary>Deterministic edge overlay variant 0..1 of tile (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public static int EdgeVariantOf(int x, int y) => (int)((CoordinateHash(x, y) >> 8) % EdgeVariants);

    /// <summary>
    /// Rank of a ground kind for edge overlays: the stronger kind spills over the weaker one along their shared edge.
    /// Water (lakes, ocean) ranks highest (a shore band on the land), then mountain, forest, wasteland, meadow. A river tile
    /// ranks as the land of its biome: the ribbon of <see cref="RiverLayer"/> brings its own banks.
    /// </summary>
    public static int EdgeRankOf(Biome biome, TileFeatures features) => EdgeKindOf(biome, features) switch
    {
        WaterKind => 5,
        2 => 4,
        1 => 3,
        3 => 2,
        _ => 1,
    };

    /// <summary>Edge overlay kind index (0–3 land, 4 water) of a tile; a river tile spills as the land of its biome.</summary>
    public static int EdgeKindOf(Biome biome, TileFeatures features) => IsOpenWater(biome, features) ? WaterKind : LandKind(biome);

    /// <summary>Edge overlay cell of a stronger neighbour kind over the edges in <paramref name="mask"/> (bits: upper-left, upper-right, lower-right, lower-left).</summary>
    public Vector2I EdgeTile(int edgeKind, int mask, int variant) => _edges[EdgeIndex(edgeKind, mask, variant)];

    private static int EdgeIndex(int kind, int mask, int variant) => (((kind * 16) + mask) * EdgeVariants) + variant;

    /// <summary>Deterministic art variant 0..<see cref="Variants"/>-1 of tile (<paramref name="x"/>, <paramref name="y"/>): a coordinate hash, no RNG state.</summary>
    public static int VariantOf(int x, int y) => (int)(CoordinateHash(x, y) % Variants);

    /// <summary>Deterministic road overlay variant 0..3 of tile (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public static int OverlayVariantOf(int x, int y) => (int)(CoordinateHash(x, y) % OverlayVariants);

    /// <summary>
    /// Overlay cell of a trail or road (source <see cref="GroundSource"/>; the alternative is the height step), or null for
    /// plain ground.
    /// </summary>
    public Vector2I? OverlayTile(RoadClass road, int variant) => road switch
    {
        RoadClass.Trail => _overlays[variant],
        RoadClass.Road => _overlays[OverlayVariants + variant],
        RoadClass.Paved => _overlays[(2 * OverlayVariants) + variant],
        _ => null,
    };

    /// <summary>
    /// Step 3a: the kerb cell of a built road (source <see cref="GroundSource"/>; the alternative is the height step) — a dark line
    /// along the edges in <paramref name="mask"/> (bits as <see cref="EdgeTile"/>: upper-left, upper-right, lower-right, lower-left),
    /// or null for mask 0.
    /// </summary>
    public Vector2I? KerbTile(int mask) => mask is > 0 and < 16 ? _kerbs[mask] : null;

    /// <summary>
    /// Step 3a: the overlay of a road tile as it runs (<see cref="RoadKerbs.RunOf"/>): a packed road running straight gets its wheel ruts
    /// along the street; any other tile its plain cell (<see cref="OverlayTile"/>).
    /// </summary>
    public Vector2I? RoadTile(RoadClass road, RoadRun run, int variant) => (road, run) switch
    {
        (RoadClass.Road, RoadRun.AlongX) => _ruts[variant],
        (RoadClass.Road, RoadRun.AlongY) => _ruts[OverlayVariants + variant],
        _ => OverlayTile(road, variant),
    };

    /// <summary>
    /// Vein streak overlay of a resource kind (source <see cref="GroundSource"/>; the alternative is the height step), or
    /// null when the kind is no vein.
    /// </summary>
    public Vector2I? VeinTile(ResourceKind kind, int variant) => kind switch
    {
        ResourceKind.OreVein => _veinOverlays[variant],
        _ => null,
    };

    /// <summary>Deterministic hash of a tile coordinate (art variants, decor); no RNG state.</summary>
    public static uint CoordinateHash(int x, int y)
    {
        uint h = unchecked(((uint)x * 0x9E3779B1u) ^ ((uint)y * 0x85EBCA77u));
        h ^= h >> 15;
        h = unchecked(h * 0x2C1B3C6Du);
        h ^= h >> 12;
        return h;
    }

    /// <summary>Minimap/biome colour class of a tile: land biomes 0–3, water 4, river 5.</summary>
    public static int GroundKindOf(Biome biome, TileFeatures features)
    {
        if ((features & TileFeatures.Water) != 0 || biome == Biome.Water)
        {
            return WaterKind;
        }

        return (features & TileFeatures.River) != 0 ? WaterKind + 1 : LandKind(biome);
    }

    /// <summary>
    /// Height step the tile is drawn at: water (lakes, ocean) lies at 0, land and river tiles at their height. The fog mask,
    /// screen picking, creature lift and the river ribbons use the same value.
    /// </summary>
    public int VisualHeight(Biome biome, TileFeatures features, int height) => IsOpenWater(biome, features) ? 0 : height;

    /// <summary>
    /// Ground cell of a map tile: atlas source and coordinates (alternative 0). A river tile shows the land of its bank
    /// biome at its height; <see cref="RiverLayer"/> draws the water over it.
    /// </summary>
    public (int Source, Vector2I Coords) GroundCell(Biome biome, TileFeatures features, int height, int variant) =>
        IsOpenWater(biome, features) ? _ground[Index(WaterKind, 0, variant)] : _ground[Index(LandKind(biome), height, variant)];

    // Lakes and ocean: flat water tiles at height 0 (rivers are land tiles with a ribbon on top).
    private static bool IsOpenWater(Biome biome, TileFeatures features) => (features & TileFeatures.Water) != 0 || biome == Biome.Water;

    /// <summary>
    /// Atlas coordinates of an object (source <see cref="ObjectSource"/>; the alternative is the height step, see
    /// <see cref="ObjectAlternative"/>). Trees and rocks give their base cell (<see cref="TreeArtId"/>, <c>rock</c>); the map
    /// draws them through <see cref="ObjectCell"/>.
    /// </summary>
    public Vector2I ObjectTile(WorldObject obj) => _objects[(int)obj];

    /// <summary>Atlas coordinates of the tree tile of <paramref name="species"/> in sway phase copy <paramref name="phase"/> (0 or 1).</summary>
    public Vector2I TreeTile(TreeSpecies species, int phase) => _trees[((int)species * TreeVariant.Phases) + phase];

    /// <summary>The shaking loop (a sprite cell) of a tree of <paramref name="species"/>.</summary>
    public AtlasCell TreeShakeCell(TreeSpecies species) => _treeShakes[(int)species];

    /// <summary>The one-shot fall (a sprite cell) of a tree of <paramref name="species"/>.</summary>
    public AtlasCell TreeFallCell(TreeSpecies species) => _treeFalls[(int)species];

    /// <summary>Number of rock art variants (<see cref="RockTile"/>).</summary>
    public static int RockVariants => _rockIds.Length;

    /// <summary>Atlas coordinates of rock art variant <paramref name="variant"/> (0..<see cref="RockVariants"/>-1).</summary>
    public Vector2I RockTile(int variant) => _rocks[variant];

    /// <summary>
    /// Alternative tile of an object cell: <paramref name="height"/> lifts it that many height steps, <paramref name="jitter"/>
    /// shifts it by <see cref="TreeVariant.JitterOffsets"/>[jitter]: <c>height + 4 × jitter</c> (4 = height steps 0..3).
    /// </summary>
    public static int ObjectAlternative(int height, int jitter) => height + (Heights * jitter);

    /// <summary>
    /// The cell and alternative an object on tile (<paramref name="x"/>, <paramref name="y"/>) of <paramref name="biome"/> is
    /// drawn with at <paramref name="height"/>: trees by <see cref="TreeVariant.Of"/>, rocks by <see cref="TreeVariant.RockOf"/>
    /// (art variant and jitter), anything else <see cref="ObjectTile"/> unshifted.
    /// </summary>
    public (Vector2I Coords, int Alternative) ObjectCell(WorldObject obj, Biome biome, int x, int y, int height)
    {
        switch (obj)
        {
            case WorldObject.Tree:
                TreeVariant tree = TreeVariant.Of(biome, x, y);
                return (TreeTile(tree.Species, tree.Phase), ObjectAlternative(height, tree.Jitter));
            case WorldObject.Rock:
                (int variant, int jitter) = TreeVariant.RockOf(x, y, RockVariants);
                return (RockTile(variant), ObjectAlternative(height, jitter));
            default:
                return (ObjectTile(obj), height);
        }
    }

    /// <summary>
    /// Object drawn for a resource node, or null for none. Ore veins (and the legacy Ore node) have no object:
    /// veins are streaks painted over the ground (<see cref="VeinTile"/>), ADR 0010.
    /// </summary>
    public static WorldObject? ObjectOf(ResourceKind kind) => kind switch
    {
        ResourceKind.Tree => WorldObject.Tree,
        ResourceKind.Stone => WorldObject.Rock,
        ResourceKind.BerryBush => WorldObject.BerryBush,
        _ => null,
    };

    /// <summary>Object drawn for a point of interest.</summary>
    public static WorldObject ObjectOf(PoiKind kind) => kind switch
    {
        PoiKind.Ruins => WorldObject.PoiRuins,
        PoiKind.Lair => WorldObject.PoiLair,
        _ => WorldObject.PoiChest,
    };

    /// <summary>
    /// Object drawn for a place of power of kind <paramref name="kindId"/> (wave 4, <see cref="Core.Loot.LairSites.KindOf"/>);
    /// an unknown kind is drawn as the plain lair.
    /// </summary>
    public static WorldObject LairObjectOf(string kindId) => kindId switch
    {
        "old_mine" => WorldObject.PoiLairMine,
        "quarry" => WorldObject.PoiLairQuarry,
        "grove" => WorldObject.PoiLairGrove,
        "farmstead" => WorldObject.PoiLairFarmstead,
        _ => WorldObject.PoiLair,
    };

    /// <summary>Object drawn for a point of interest the hero has opened (K1); wave 4: a place of power the player holds.</summary>
    public static WorldObject OpenedObjectOf(WorldObject closed) => closed switch
    {
        WorldObject.PoiChest => WorldObject.PoiChestOpen,
        WorldObject.PoiRuins => WorldObject.PoiRuinsOpen,
        WorldObject.PoiLair or WorldObject.PoiLairMine or WorldObject.PoiLairQuarry or WorldObject.PoiLairGrove or WorldObject.PoiLairFarmstead
            => WorldObject.PoiLairTaken,
        _ => closed,
    };

    private static int Index(int kind, int height, int variant) => (((kind * Heights) + height) * Variants) + variant;

    private static int LandKind(Biome biome) => biome switch
    {
        Biome.Forest => 1,
        Biome.Mountain => 2,
        Biome.Wasteland => 3,
        _ => 0,
    };

    // One source per atlas image. The region unit is the GCD of all cell positions and sizes, so differently sized
    // cells (flat diamonds, tall blocks, 32x32 objects) are tiles spanning several units.
    private static TileSetAtlasSource? CreateSource(AtlasTable table, string atlasId, out Vector2I unit, out string error)
    {
        unit = default;
        AtlasImage? image = table.Images.FirstOrDefault(i => i.Id == atlasId);
        if (image is null)
        {
            error = $"Art table has no atlas '{atlasId}'.";
            return null;
        }

        Texture2D? texture = ResourceLoader.Exists(image.ResourcePath) ? GD.Load<Texture2D>(image.ResourcePath) : null;
        if (texture is null)
        {
            error = $"Atlas image '{image.ResourcePath}' cannot be loaded.";
            return null;
        }

        int gx = 0;
        int gy = 0;
        foreach (AtlasCell cell in table.Cells.Where(c => c.Atlas == atlasId))
        {
            gx = Gcd(Gcd(gx, cell.Region.Position.X), cell.Region.Size.X);
            gy = Gcd(Gcd(gy, cell.Region.Position.Y), cell.Region.Size.Y);
        }

        if (gx == 0 || gy == 0)
        {
            error = $"Atlas '{atlasId}' has no cells.";
            return null;
        }

        unit = new Vector2I(gx, gy);
        error = string.Empty;
        return new TileSetAtlasSource { Texture = texture, TextureRegionSize = unit, UseTexturePadding = false };
    }

    // Creates the tile of `cell` and its alternatives: alternative `heights × j + h` is lifted by h steps and shifted by jitter
    // offset j (ground and edge sources have one jitter, so alternative h); returns its atlas coords.
    private static Vector2I AddTile(TileSetAtlasSource source, AtlasCell cell, Vector2I unit, int heights, int jitters = 1)
    {
        var coords = new Vector2I(cell.Region.Position.X / unit.X, cell.Region.Position.Y / unit.Y);
        if (source.HasTile(coords))
        {
            return coords;
        }

        source.CreateTile(coords, new Vector2I(cell.Region.Size.X / unit.X, cell.Region.Size.Y / unit.Y));
        if (cell.Frames > 1)
        {
            // Frames lie to the right of the cell in the atlas; the tile animates by itself in every layer that shows it.
            source.SetTileAnimationColumns(coords, cell.Frames);
            source.SetTileAnimationFramesCount(coords, cell.Frames);
            for (int f = 0; f < cell.Frames; f++)
            {
                source.SetTileAnimationFrameDuration(coords, f, cell.FrameMs / 1000f);
            }
        }

        // The region is drawn centred on the cell centre, minus TextureOrigin: shift so that the art's origin pixel
        // lands on the ground centre of the cell.
        var baseOrigin = new Vector2I(cell.Origin.X - (cell.Region.Size.X / 2), cell.Origin.Y - (cell.Region.Size.Y / 2));
        source.GetTileData(coords, 0).TextureOrigin = baseOrigin;
        for (int j = 0; j < jitters; j++)
        {
            for (int h = j == 0 ? 1 : 0; h < heights; h++)
            {
                // TextureOrigin moves the art the other way: a larger origin draws it higher (lift) or further left.
                int alternative = source.CreateAlternativeTile(coords, (heights * j) + h);
                source.GetTileData(coords, alternative).TextureOrigin = baseOrigin + new Vector2I(0, IsoProjection.HeightStep * h) - TreeVariant.JitterOffsets[j];
            }
        }

        return coords;
    }

    /// <summary>
    /// Object cells that bend in the wind (ADR 0016): tree crowns, bushes, grass, flowers, ferns, saplings. Rocks, stumps, logs,
    /// pebbles, mushrooms, sand drifts, butterflies and points of interest stay still.
    /// </summary>
    public static IReadOnlyList<string> WindIds { get; } =
    [
        .. _treeIds, "berry_bush", "sapling", "sapling_young", "decor_bush", "decor_fern", "decor_tuft_v0", "decor_tuft_v1", "decor_tuft_v2",
        "decor_flower_v0", "decor_flower_v1", "decor_flower_v2", "decor_flower_v3", "decor_flower_v4", "decor_drygrass_v0", "decor_drygrass_v1",
    ];

    /// <summary>
    /// The wind material of every chunk's object and decor layer (parameters in <c>wind.gdshader</c>); its mask lets only the
    /// cells of <see cref="WindIds"/> bend.
    /// </summary>
    public static ShaderMaterial WindMaterial { get; } = new() { Shader = GD.Load<Shader>("res://World/wind.gdshader") };

    /// <summary>Sets the wind (null data or <paramref name="on"/> false: still).</summary>
    public static void ApplyWind(WindSettings? wind, bool on)
    {
        WindMaterial.SetShaderParameter("amplitude", on && wind is not null ? wind.Amplitude : 0f);
        if (wind is not null)
        {
            WindMaterial.SetShaderParameter("gust_speed", wind.GustSpeed);
            WindMaterial.SetShaderParameter("gust_length", wind.GustLength);
            WindMaterial.SetShaderParameter("calm", wind.Calm);
        }
    }

    /// <summary>The wind mask: one texel per 32 px slot of the objects atlas, 255 where a cell of <see cref="WindIds"/> (any frame) lies.</summary>
    public static Image? WindMask { get; private set; }

    // Marks the slots of the bending object cells in the wind mask and hands it to the wind material.
    private static void SetWind(AtlasTable table, TileSetAtlasSource objects, Vector2I unit)
    {
        if (objects.Texture is not { } atlas || !table.TryGet(TreeArtId, out AtlasCell tree))
        {
            return;
        }

        int slot = tree.Region.Size.X;
        var mask = Image.CreateEmpty(Math.Max(1, atlas.GetWidth() / slot), Math.Max(1, atlas.GetHeight() / slot), false, Image.Format.L8);
        foreach (string id in WindIds)
        {
            if (!table.TryGet(id, out AtlasCell cell))
            {
                continue;
            }

            for (int x = cell.Region.Position.X; x < cell.Region.Position.X + (cell.Region.Size.X * cell.Frames); x += slot)
            {
                mask.SetPixel(x / slot, cell.Region.Position.Y / slot, Colors.White);
            }
        }

        WindMask = mask;
        WindMaterial.SetShaderParameter("cell", (float)slot);
        WindMaterial.SetShaderParameter("root", (float)tree.Origin.Y);
        WindMaterial.SetShaderParameter("wind_mask", ImageTexture.CreateFromImage(mask));
    }

    // Adds the object cells `ids` (every height and jitter alternative) into `coords`; false with an error when one is missing.
    private bool AddObjects(AtlasTable table, TileSetAtlasSource objects, Vector2I unit, string[] ids, Vector2I[] coords, out string error)
    {
        for (int i = 0; i < ids.Length; i++)
        {
            if (!table.TryGet(ids[i], out AtlasCell cell))
            {
                error = $"Art table has no object cell '{ids[i]}'.";
                return false;
            }

            ObjectRise = Math.Max(ObjectRise, cell.Origin.Y);
            coords[i] = AddTile(objects, cell, unit, heights: Heights, jitters: TreeVariant.JitterOffsets.Count);
        }

        error = string.Empty;
        return true;
    }

    private static bool TryGetCells(AtlasTable table, string[] ids, AtlasCell[] cells, out string error)
    {
        for (int i = 0; i < ids.Length; i++)
        {
            if (!table.TryGet(ids[i], out cells[i]))
            {
                error = $"Art table has no sprite cell '{ids[i]}'.";
                return false;
            }
        }

        error = string.Empty;
        return true;
    }

    private static int Gcd(int a, int b)
    {
        while (b != 0)
        {
            (a, b) = (b, a % b);
        }

        return Math.Abs(a);
    }
}
