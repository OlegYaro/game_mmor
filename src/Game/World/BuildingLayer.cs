using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Jobs;
using Core.Siege;
using Core.Sim;
using Game.Ui;
using Godot;

namespace Game.World;

/// <summary>
/// Draws the buildings of the bound simulation (ADR 0010, ADR 0012): one <see cref="Sprite2D"/> per building, a direct child
/// of <see cref="WorldView.ObjectsRoot"/> so the y-sort interleaves it with trees and creatures. The frame comes from the
/// buildings atlas (<c>{building}_l{level}_s{stage}</c>); sprites are created once and only touched when a building's frame
/// or place changes. Reads Core state only. A moving building also gets a translucent marking frame at its target, and an
/// active campfire (<see cref="FireBuildingId"/>, a settlement centre) a looping <see cref="FireArtId"/> flame from the objects
/// atlas over its footprint centre, its frame moved through the region of its own <see cref="AtlasTexture"/>. An active
/// house (<see cref="SmokeBuildingId"/>) of level <see cref="SmokeMinLevel"/> or higher gets a looping <see cref="SmokeArtId"/>
/// puff the same way, standing on the <see cref="ChimneyAnchor"/> anchor of its finished frame.
/// The atmosphere (ADR 0016) adds per building: a shadow on the ground (<see cref="ShadowCanvas"/>), a lit-window sprite over an
/// active finished frame (the same region of the <see cref="EmitAtlasId"/> atlas, additive), and over a burning hearth (the
/// <see cref="GlowAnchor"/> anchor) or campfire a flickering halo, a light pool on the ground and sparks.
/// </summary>
/// <remarks>
/// A plain <see cref="Node"/> on purpose: a <see cref="Node2D"/> parent would hide its sprites from the shared y-sort.
/// Sprites are y-sorted by their position: the lowest pixel of the footprint diamond for a one-tile building, raised by
/// <see cref="SortLift"/> for a larger one (ADR 0010, «Стены, ворота, башня: геометрия и порядок отрисовки»), so a wall,
/// a tree or a creature on a tile next to one of its front faces is drawn over it.
/// </remarks>
public partial class BuildingLayer : Node
{
    /// <summary>Atlas id of the buildings image in <c>art/atlas.json</c>.</summary>
    public const string AtlasId = "buildings";

    /// <summary>Construction stage frames: the staked-out footprint, planks, scaffolding, finished.</summary>
    public const int FinishedStage = 3;

    /// <summary>Building that burns when active.</summary>
    public const string FireBuildingId = "campfire";

    /// <summary>Category the burning building must have.</summary>
    public const string FireCategory = "settlement_center";

    /// <summary>Art id of the flame loop in the objects atlas (origin on the ground centre).</summary>
    public const string FireArtId = "campfire_fire";

    /// <summary>Building whose chimney smokes when active.</summary>
    public const string SmokeBuildingId = "house";

    /// <summary>Lowest level of <see cref="SmokeBuildingId"/> with a smoking chimney.</summary>
    public const int SmokeMinLevel = 2;

    /// <summary>Art id of the chimney smoke loop in the objects atlas (origin where the puff leaves the chimney).</summary>
    public const string SmokeArtId = "chimney_smoke";

    /// <summary>Name of the anchor on a finished building frame the smoke stands on (<see cref="AtlasCell.Anchors"/>).</summary>
    public const string ChimneyAnchor = "chimney";

    /// <summary>Art id of the sandy work dust loop (sawmill, stonecutter, mine).</summary>
    public const string DustArtId = "work_dust";

    /// <summary>Art id of the white flour dust loop (mill).</summary>
    public const string FlourArtId = "work_flour";

    /// <summary>Name of the anchor on a finished building frame the work dust stands on.</summary>
    public const string DustAnchor = "dust";

    // Workshops: building id to the effect shown while a worker is busy inside (a craft or mine job in its Working phase).
    // Smoke leaves the chimney anchor, dust the dust anchor of the finished frame.
    private static readonly Dictionary<string, (string ArtId, string Anchor)> _busyEffects = new()
    {
        ["smelter"] = (SmokeArtId, ChimneyAnchor),
        ["forge"] = (SmokeArtId, ChimneyAnchor),
        ["bakery"] = (SmokeArtId, ChimneyAnchor),
        ["sawmill"] = (DustArtId, DustAnchor),
        ["stonecutter"] = (DustArtId, DustAnchor),
        ["mill"] = (FlourArtId, DustAnchor),
        ["mine"] = (DustArtId, DustAnchor),
    };

    /// <summary>Suffix of a finished frame drawn without its sails (a mill, ADR 0018): the game turns them as a sprite.</summary>
    public const string BareSuffix = "_bare";

    /// <summary>Anchor of the hub of the sails on a bare frame.</summary>
    public const string SailsAnchor = "sails";

    /// <summary>Art id prefix of the turning sails by level (<c>mill_sails_l2</c>, creature atlas).</summary>
    public const string SailsArtPrefix = "mill_sails_l";

    /// <summary>How fast the sails of a mill without a miller at work turn, against a busy one.</summary>
    public const double IdleSailsSpeed = 0.3;

    /// <summary>Atlas id of the light atlas of the buildings (lit windows and fires, same layout as <see cref="AtlasId"/>).</summary>
    public const string EmitAtlasId = "buildings_emit";

    /// <summary>Name of the anchor at a finished frame's hearth or oven fire (its halo, pool and sparks).</summary>
    public const string GlowAnchor = "glow";

    // Height of the campfire's light above the top face of its tile, in pixels.
    private const float CampfireLightLift = 4f;

    // Draws the flame and the smoke in front of the building sprite that sits on the same bottom pixel.
    private const float FireSortNudge = 0.5f;

    /// <summary>Art id prefix of the assault ladder cells in the objects atlas (<c>assault_ladder_{se|sw|ne|nw}</c>).</summary>
    public const string LadderArtPrefix = "assault_ladder_";

    // A ladder still being set up is drawn see-through.
    private static readonly Color _placingTint = new(1f, 1f, 1f, 0.55f);

    // Sort offset (pixels) of a ladder leaning towards the viewer: it must be drawn over the wall face it leans on, whose sprite
    // sorts on its own bottom corner one tile edge further down; a ladder leaning away stays just in front of its tile centre.
    private const int LadderSortNear = 17;
    private const int LadderSortFar = 1;

    private static readonly Color _ghostTint = new(0.75f, 1f, 0.75f, 0.8f);

    private readonly Dictionary<EntityId, Entry> _entries = [];
    private readonly List<EntityId> _stale = [];
    private WorldView? _view;
    private Simulation? _sim;
    private AtlasTable? _table;
    private Texture2D? _texture;
    private AtlasCell? _fireCell;
    private Texture2D? _fireAtlas;
    private readonly Dictionary<string, (AtlasCell Cell, Texture2D Atlas)> _effectArt = [];
    private readonly Dictionary<EntityId, LadderSprite> _ladders = [];
    private readonly List<EntityId> _staleLadders = [];
    private readonly Dictionary<string, AtlasCell> _ladderCells = [];
    private Texture2D? _ladderAtlas;
    private readonly HashSet<EntityId> _busy = [];
    private Texture2D? _emitTexture;
    private Texture2D? _sailsAtlas;
    private ShadowCanvas? _shadows;
    private AtmosphereFile? _shadowData;
    private long _busyTick = -1;
    private long _badgeStep = -1;
    private bool _artFailed;
    private int _pass;
    private BuildingLook? _look;
    private long _eraStep = -1;
    private double _clock;
    private double _waveSeconds;
    private int _waveFarthest;
    private (int X, int Y)? _waveCentre;
    private readonly Dictionary<BuildingLook, ShaderMaterial> _materials = [];

    /// <summary>Path of the shader that recolours the material marks of the building frames (<see cref="BuildingLooks"/>).</summary>
    public const string ShaderPath = "res://World/building.gdshader";

    /// <summary>Ticks between two looks at the era (the simulation runs 10 ticks a second).</summary>
    public const int EraTicks = 10;

    /// <summary>
    /// A look to show whatever the era is, or null for the era's own (screenshots and smoke tests; nothing reads it in the game).
    /// A change of it runs the recolouring wave like a new era does.
    /// </summary>
    public BuildingLook? LookOverride { get; set; }

    /// <summary>The look the player's buildings are shown in (or are on their way to in the recolouring wave); the village before the first refresh.</summary>
    public BuildingLook Look => _look ?? BuildingLook.Village;

    /// <summary>The look <paramref name="building"/> shows now (it follows <see cref="Look"/> in the wave), or null when it has no sprite.</summary>
    public BuildingLook? LookOf(EntityId building) => _entries.TryGetValue(building, out Entry? entry) ? entry.Look : null;

    /// <summary>Number of buildings still waiting for the recolouring wave to reach them.</summary>
    public int WavePending => _entries.Values.Count(e => e.SwitchAt >= 0);

    /// <summary>Number of building sprites (moving targets not counted).</summary>
    public int SpriteCount => _entries.Count;

    /// <summary>UX-07: on-screen size of the sign over a building that stands still, in world pixels.</summary>
    public const float BadgePixels = 14f;

    // UX-07: gap between the top of the building's frame and the sign, in world pixels.
    private const float BadgeGap = 3f;

    /// <summary>UX-07: the icon id of the sign over <paramref name="building"/> (nobody at work, no input...), or null; public for tests and smoke.</summary>
    public string? BadgeOf(EntityId building) => _entries.TryGetValue(building, out Entry? entry) && entry.Badge is { Visible: true } ? entry.BadgeIcon : null;

    /// <summary>UX-07: how many buildings show a sign now.</summary>
    public int BadgeCount => _entries.Values.Count(e => e.Badge is { Visible: true });

    /// <summary>
    /// Step 2 wave 2.3г: the goods of the heaps shown in front of <paramref name="storage"/> (<see cref="StorageHeaps"/>, by its fill in
    /// units), nearest first; empty when it shows none. Public for the smoke test.
    /// </summary>
    public IReadOnlyList<string> HeapsOf(EntityId storage) =>
        _entries.TryGetValue(storage, out Entry? entry) ? entry.HeapGoods.Take(entry.Heaps.Count(h => h.Visible)).ToArray() : [];

    /// <summary>Starts following <paramref name="view"/>: sprites go under its <see cref="WorldView.ObjectsRoot"/>.</summary>
    public void Attach(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        Clear();
        _view = view;
    }

    /// <summary>Construction stage frame (0..3) for a progress in permille: below 250, 500, 800, then finished.</summary>
    public static int StageOf(int progressPermille) => progressPermille switch
    {
        < 250 => 0,
        < 500 => 1,
        < 800 => 2,
        _ => FinishedStage,
    };

    /// <summary>
    /// The level and stage a building is drawn with. Only a construction shows stages 0..2; an active, upgrading or moving
    /// building looks finished, and an upgrade keeps the previous level's look until it is done.
    /// </summary>
    public static (int Level, int Stage) FrameOf(ContentCatalog content, Building building)
    {
        ArgumentNullException.ThrowIfNull(content);
        int level = building.State == BuildingState.Upgrading ? Math.Max(1, building.Level - 1) : building.Level;
        int stage = building.State == BuildingState.Constructing ? StageOf(Construction.ProgressPermille(content, building)) : FinishedStage;
        return (level, stage);
    }

    /// <summary>The atlas frame id the sprite of <paramref name="building"/> shows, or null when it has none.</summary>
    public string? FrameIdOf(EntityId building) => _entries.TryGetValue(building, out Entry? entry) ? entry.Body.Cell?.Id : null;

    /// <summary>The sprite of <paramref name="building"/>, or null.</summary>
    public Sprite2D? SpriteOf(EntityId building) => _entries.TryGetValue(building, out Entry? entry) ? entry.Body.Sprite : null;

    /// <summary>The flame sprite over an active campfire, or null.</summary>
    public Sprite2D? FireOf(EntityId building) => _entries.TryGetValue(building, out Entry? entry) ? entry.Fire?.Sprite : null;

    /// <summary>The animation player of the flame over an active campfire, or null.</summary>
    public CellPlayer? FirePlayerOf(EntityId building) => _entries.TryGetValue(building, out Entry? entry) ? entry.Fire?.Player : null;

    /// <summary>The chimney smoke sprite over an active house of level 2 or higher, or null.</summary>
    public Sprite2D? SmokeOf(EntityId building) => _entries.TryGetValue(building, out Entry? entry) ? entry.Smoke?.Sprite : null;

    /// <summary>The animation player of the chimney smoke, or null.</summary>
    public CellPlayer? SmokePlayerOf(EntityId building) => _entries.TryGetValue(building, out Entry? entry) ? entry.Smoke?.Player : null;

    /// <summary>The lit-window sprite over <paramref name="building"/> (a child of its sprite), or null.</summary>
    public Sprite2D? EmitOf(EntityId building) => _entries.TryGetValue(building, out Entry? entry) ? entry.Emit : null;

    /// <summary>The halo over the fire of <paramref name="building"/> (a hearth or a campfire), or null.</summary>
    public Sprite2D? HaloOf(EntityId building) => _entries.TryGetValue(building, out Entry? entry) ? entry.Halo : null;

    /// <summary>The building shadows, or null before the first refresh with the atmosphere data.</summary>
    public ShadowCanvas? Shadows => _shadows;

    /// <summary>The turning sails over a finished mill (ADR 0018), or null.</summary>
    public Sprite2D? SailsOf(EntityId building) => _entries.TryGetValue(building, out Entry? entry) ? entry.Sails?.Sprite : null;

    /// <summary>The animation player of the sails over a finished mill, or null.</summary>
    public CellPlayer? SailsPlayerOf(EntityId building) => _entries.TryGetValue(building, out Entry? entry) ? entry.Sails?.Player : null;

    /// <summary>True while a worker of <paramref name="building"/> is busy inside (its smoke, dust or sails go).</summary>
    public bool IsBusy(EntityId building) => _busy.Contains(building);

    /// <summary>The translucent marking sprite at the target of a moving building, or null.</summary>
    public Sprite2D? GhostOf(EntityId building) => _entries.TryGetValue(building, out Entry? entry) ? entry.Ghost?.Sprite : null;

    public override void _Process(double delta) => Refresh(delta);

    public override void _ExitTree() => Clear();

    /// <summary>
    /// Pixels a building sprite of a <paramref name="width"/>×<paramref name="height"/> footprint is sorted above the bottom
    /// corner of its footprint (its sprite drawn back down by as much). Sorting a large footprint by its bottom corner draws it
    /// over the tiles next to the far ends of its front faces (a wall beside the back row of a tower, a tree beside a barracks),
    /// although they stand in front of it. Its sort point is put just above the centres of the nearest tiles in front of it
    /// (depth x + y + min(width, height)) and below the bottom corners of the farthest tiles behind it
    /// (x + y + max(width, height) - 2): 0 for one tile, 7.5 for 2×1 and 2×2, 15.5 for 3×2 and 3×3.
    /// </summary>
    public static float SortLift(int width, int height) =>
        width * height <= 1 ? 0f : (Core.Geometry.IsoProjection.HalfHeight - 0.5f) + (Core.Geometry.IsoProjection.HalfHeight * (Math.Max(width, height) - 2));

    /// <summary>Suffix of the frame drawn over the soldiers on a finished tower's deck (its front parapet): <c>tower_l1_s3_front</c>.</summary>
    public const string FrontSuffix = "_front";

    /// <summary>
    /// Pixels the front parapet sprite of a tower is sorted below the footprint's bottom corner on the flat ground (without the
    /// terrain height, like the creatures): after every creature on its deck (sorted <see cref="EntityMotion.TowerSortBiasPixels"/>
    /// below its tile centre), so they stand inside the parapet.
    /// </summary>
    public const float TowerFrontSortOffset = EntityMotion.TowerSortBiasPixels - (Core.Geometry.IsoProjection.HalfHeight - 1) + 0.5f;

    /// <summary>The front parapet sprite of a finished tower, or null.</summary>
    public Sprite2D? FrontOf(EntityId building) => _entries.TryGetValue(building, out Entry? entry) ? entry.Front?.Sprite : null;

    /// <summary>The bottom corner of the footprint the sprite of <paramref name="building"/> stands on (its frame origin), or null.</summary>
    public Vector2? BottomOf(EntityId building) => _entries.TryGetValue(building, out Entry? entry) && entry.Body.Sprite is not null ? entry.Body.Bottom : null;

    /// <summary>Brings the sprites in line with the simulation without moving animations on; public for tests.</summary>
    public void Refresh() => Refresh(0);

    /// <summary>Brings the sprites in line with the simulation and moves the flames and smoke on by <paramref name="delta"/> seconds. Runs every frame.</summary>
    public void Refresh(double delta)
    {
        Simulation? sim = _view?.Simulation;
        if (!ReferenceEquals(sim, _sim))
        {
            Clear();
            _sim = sim;
        }

        if (_view is null || sim?.World is not { } world || !EnsureArt(out WorldArt art, out AtlasTable table, out Texture2D texture))
        {
            return;
        }

        _pass++;
        _clock += delta;
        UpdateEra(sim, world);
        CollectBusy(world, sim.Tick);
        long badgeStep = sim.Tick / BuildingBadges.CheckTicks;
        bool recheck = badgeStep != _badgeStep;
        _badgeStep = badgeStep;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        ReadOnlySpan<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building building = buildings[i];
            if (!_entries.TryGetValue(owners[i], out Entry? entry))
            {
                entry = new Entry { Owner = owners[i] };
                _entries.Add(owners[i], entry);
            }

            entry.Seen = _pass;
            BuildingDef def = Construction.DefOf(sim.Content, building);
            (int level, int stage) = FrameOf(sim.Content, building);
            BuildingLook look = LookFor(entry, building);
            ShaderMaterial material = MaterialOf(look);
            Show(entry.Body, _view.ObjectsRoot, texture, table, art, world, def, level, stage, building.X, building.Y, building.Rotation, ghost: false,
                JoinOf(sim, def, building.X, building.Y), look, material);

            if (building.State == BuildingState.Moving)
            {
                entry.Ghost ??= new Slot();
                Show(entry.Ghost, _view.ObjectsRoot, texture, table, art, world, def, level, 0, building.TargetX, building.TargetY, building.TargetRotation, ghost: true, join: -1, look, material);
            }
            else if (entry.Ghost is not null)
            {
                entry.Ghost.Free();
                entry.Ghost = null;
            }

            UpdateFront(entry, _view.ObjectsRoot, texture, table, def, building);
            UpdateFire(entry, art, world, def, building, delta);
            UpdateSmoke(entry, def, building, delta);
            UpdateSails(entry, art, building, delta);
            UpdateShadow(entry, def, building, world, art);
            UpdateLight(entry, def, building, world, art);
            UpdateFlag(entry, def, building);
            UpdateTrophies(entry, world, def, building);
            UpdateBadge(entry, sim, building, recheck);
            UpdateHeaps(entry, sim, art, def, building, recheck);
            UpdateJuice(entry, def, building, stage, delta);
        }

        UpdateLadders(world, art);

        _stale.Clear();
        foreach ((EntityId id, Entry entry) in _entries)
        {
            if (entry.Seen != _pass)
            {
                _stale.Add(id);
            }
        }

        foreach (EntityId id in _stale)
        {
            Forget(id);
        }
    }

    private BuildingLook _eraLook = BuildingLook.Village;

    // Step 3a (VIS-11): the look of the player's town follows the era (asked once a second of game time). When it changes, a wave of
    // recolouring goes out from the town's centre: every building changes its look when the wave reaches it (LookFor). On the low
    // effects setting the change is at once.
    private void UpdateEra(Simulation sim, GameWorld world)
    {
        long step = sim.Tick / EraTicks;
        if (step != _eraStep)
        {
            _eraStep = step;
            _eraLook = BuildingLooks.OfEra(Construction.CurrentEra(sim).Id);
        }

        BuildingLook target = LookOverride ?? _eraLook;
        if (_look is not { } shown)
        {
            _look = target;
            return;
        }

        if (target == shown)
        {
            return;
        }

        _look = target;
        _waveSeconds = Game.Sim.UserSettings.Effects == Game.Sim.EffectsQuality.Low ? 0 : BuildingLooks.WaveSeconds;
        ReadOnlySpan<Building> buildings = world.Buildings.Values;
        if (Construction.GetTerritory(sim) is { } territory)
        {
            _waveCentre = (territory.CenterX, territory.CenterY);
        }
        else
        {
            // No settlement centre standing: the middle of the player's buildings.
            (long sumX, long sumY, int count) = (0, 0, 0);
            for (int i = 0; i < buildings.Length; i++)
            {
                if (buildings[i].Settlement == Building.PlayerSettlement)
                {
                    (sumX, sumY, count) = (sumX + buildings[i].X, sumY + buildings[i].Y, count + 1);
                }
            }

            _waveCentre = count == 0 ? null : ((int)(sumX / count), (int)(sumY / count));
        }

        _waveFarthest = 0;
        for (int i = 0; i < buildings.Length; i++)
        {
            if (buildings[i].Settlement == Building.PlayerSettlement)
            {
                _waveFarthest = Math.Max(_waveFarthest, DistanceFromCentre(buildings[i]));
            }
        }
    }

    private int DistanceFromCentre(Building building) =>
        _waveCentre is { } centre ? (int)MathF.Round(MathF.Sqrt(((building.X - centre.X) * (building.X - centre.X)) + ((building.Y - centre.Y) * (building.Y - centre.Y)))) : 0;

    // The look a building shows now: the player's buildings follow the era (in the wave: when it reaches them, with a little bounce),
    // every other settlement's stay village. A building first seen shows the look at once.
    private BuildingLook LookFor(Entry entry, Building building)
    {
        BuildingLook wanted = building.Settlement == Building.PlayerSettlement ? Look : BuildingLook.Village;
        if (!entry.LookSet || entry.Look == wanted || _waveSeconds <= 0)
        {
            entry.Look = wanted;
            entry.LookSet = true;
            entry.SwitchAt = -1;
            return wanted;
        }

        if (entry.SwitchAt < 0)
        {
            entry.SwitchAt = _clock + BuildingLooks.DelayOf(DistanceFromCentre(building), _waveFarthest, _waveSeconds);
        }

        if (_clock >= entry.SwitchAt)
        {
            entry.Look = wanted;
            entry.SwitchAt = -1;
            entry.PopAge = 0;
            entry.PopAmplitude = BuildJuice.StageAmplitude;
        }

        return entry.Look;
    }

    // One shared material per look (building.gdshader with the look's tints on the material marks), made on first use.
    private ShaderMaterial MaterialOf(BuildingLook look)
    {
        if (_materials.TryGetValue(look, out ShaderMaterial? made))
        {
            return made;
        }

        var material = new ShaderMaterial { Shader = GD.Load<Shader>(ShaderPath) };
        IReadOnlyList<(int R, int G, int B)> tints = BuildingLooks.TintsOf(look);
        for (int i = 0; i < BuildingLooks.MarkCount; i++)
        {
            material.SetShaderParameter(BuildingLooks.UniformOf(i), new Vector3(tints[i].R / 1000f, tints[i].G / 1000f, tints[i].B / 1000f));
        }

        _materials[look] = material;
        return material;
    }

    // UX-07: the sign over a finished building of the player that stands still (BuildingBadges), a child of the body sprite above the
    // top of its frame, drawn over the world like floating text. The reason is asked again every BuildingBadges.CheckTicks ticks.
    private static void UpdateBadge(Entry entry, Simulation sim, Building building, bool recheck)
    {
        Sprite2D? body = entry.Body.Sprite;
        if (body is null || entry.Body.Cell is not { } cell)
        {
            return;
        }

        if (recheck || entry.BadgeCell != cell)
        {
            string? icon = building.State == BuildingState.Active
                ? BuildingBadges.IconOf(BuildingStatuses.Of(sim, entry.Owner), IconAtlasLayout.Has, s => IconAtlas.Icons is { } icons ? IconsFile.Lookup(icons.States, s) : null)
                : null;
            if (icon is null || IconTextures.Of(icon) is not { } texture)
            {
                if (entry.Badge is not null)
                {
                    entry.Badge.Visible = false;
                }

                entry.BadgeIcon = null;
                entry.BadgeCell = cell;
                return;
            }

            if (entry.Badge is null)
            {
                entry.Badge = new Sprite2D
                {
                    Name = "StatusBadge",
                    Centered = true,
                    TextureFilter = CanvasItem.TextureFilterEnum.Linear,
                    ZIndex = FloatingText.ZLayer,
                    ZAsRelative = false,
                };
                body.AddChild(entry.Badge);
            }

            if (entry.BadgeIcon != icon)
            {
                entry.Badge.Texture = texture;
                float side = Math.Max(1f, Math.Max(texture.GetWidth(), texture.GetHeight()));
                entry.Badge.Scale = Vector2.One * (BadgePixels / side);
                entry.BadgeIcon = icon;
            }

            entry.Badge.Position = new Vector2(body.Offset.X + (cell.Region.Size.X / 2f), body.Offset.Y - BadgeGap - (BadgePixels / 2f));
            entry.Badge.Visible = true;
            entry.BadgeCell = cell;
        }
    }

    // Step 2 wave 2.3г: the goods of a finished storage as heaps in its yard, by the share of its capacity in units it holds
    // (StorageHeaps), children of the body sprite standing on the ground in front of the footprint's bottom corner. Asked again with
    // the signs, every BuildingBadges.CheckTicks ticks, or when the frame changed.
    private static void UpdateHeaps(Entry entry, Simulation sim, WorldArt art, BuildingDef def, Building building, bool recheck)
    {
        Sprite2D? body = entry.Body.Sprite;
        if (body is null || entry.Body.Cell is not { } cell || !Construction.IsStorage(def))
        {
            return;
        }

        if (!recheck && ReferenceEquals(entry.HeapCell, cell))
        {
            return;
        }

        entry.HeapCell = cell;
        IReadOnlyList<string> goods = building.State == BuildingState.Constructing ? [] : StorageHeaps.GoodsOf(sim, entry.Owner);
        float lift = body.Offset.Y + cell.Origin.Y;
        for (int i = 0; i < StorageHeaps.Slots; i++)
        {
            AtlasCell? heap = i >= goods.Count ? null
                : art.Table.TryGet(StorageHeaps.HeapPrefix + goods[i], out AtlasCell own) ? own
                : art.Table.TryGet(StorageHeaps.BundleId, out AtlasCell bundle) ? bundle
                : null;
            Texture2D? atlas = heap is null ? null : CellAnimation.LoadAtlas(art.Table, heap.Atlas);
            if (heap is null || atlas is null)
            {
                if (i < entry.Heaps.Count)
                {
                    entry.Heaps[i].Visible = false;
                }

                continue;
            }

            if (i == entry.Heaps.Count)
            {
                var sprite = new Sprite2D { Name = "Heap" + i, Centered = false, RegionEnabled = true, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
                body.AddChild(sprite);
                entry.Heaps.Add(sprite);
            }

            Sprite2D shown = entry.Heaps[i];
            (int dx, int dy) = StorageHeaps.OffsetOf(i);
            shown.Texture = atlas;
            shown.RegionRect = new Rect2(heap.Region.Position, heap.Region.Size);
            shown.Offset = new Vector2(-heap.Origin.X, -heap.Origin.Y);
            shown.Position = new Vector2(dx, lift + dy);
            shown.Visible = true;
        }

        entry.HeapGoods = goods;
    }

    /// <summary>Q14: finished constructions and upgrades seen since the layer was bound (smoke tests read it).</summary>
    public int PopCount { get; private set; }

    /// <summary>Q14: the words of the last pop over a finished building of the player («+2 места»), or empty.</summary>
    public string LastPopText { get; private set; } = string.Empty;

    // Q14 (A1-36): a construction or upgrade that just ended bounces its sprite from the ground and throws a ring of dust with the
    // words of what it gave; a new stage of a construction (stakes, planks, scaffolding) bounces a little. A building first seen
    // (a loaded game) does not pop.
    private void UpdateJuice(Entry entry, BuildingDef def, Building building, int stage, double delta)
    {
        BuildingState? was = entry.LastState;
        int wasStage = entry.LastStage;
        entry.LastState = building.State;
        entry.LastStage = stage;
        if (entry.Body.Sprite is not { } body)
        {
            return;
        }

        if (was is BuildingState.Constructing or BuildingState.Upgrading && building.State == BuildingState.Active)
        {
            entry.PopAge = 0;
            entry.PopAmplitude = BuildJuice.FinishAmplitude;
            SpawnPop(entry, def, building);
        }
        else if (was == BuildingState.Constructing && building.State == BuildingState.Constructing && stage != wasStage)
        {
            entry.PopAge = 0;
            entry.PopAmplitude = BuildJuice.StageAmplitude;
        }

        if (entry.PopAge < 0)
        {
            return;
        }

        (double x, double y) = BuildJuice.Scale(entry.PopAge, entry.PopAmplitude);
        entry.PopAge += delta;
        Vector2 scale = entry.PopAge >= BuildJuice.PopSeconds ? Vector2.One : new Vector2((float)x, (float)y);
        body.Scale = scale;
        if (entry.Front?.Sprite is { } front)
        {
            front.Scale = scale;
        }

        if (entry.PopAge >= BuildJuice.PopSeconds)
        {
            entry.PopAge = -1;
        }
    }

    private void SpawnPop(Entry entry, BuildingDef def, Building building)
    {
        PopCount++;
        if (_view is null || entry.Body.Cell is not { } cell)
        {
            return;
        }

        (int width, int height) = Construction.FootprintOf(def, building.Rotation);
        float sink = (width + height) * Core.Geometry.IsoProjection.HalfHeight / 2f;
        float half = (width + height) * Core.Geometry.IsoProjection.HalfWidth / 2f;
        string text = string.Empty;
        if (building.Settlement == Building.PlayerSettlement)
        {
            (string key, int count) = BuildJuice.GainOf(def, building.Level);
            text = string.Format(System.Globalization.CultureInfo.InvariantCulture, Tr(key), count);
            LastPopText = text;
        }

        var pop = new BuildPopFx(half, Math.Max(8f, cell.Origin.Y - sink), text) { Position = entry.Body.Bottom - new Vector2(0, sink) };
        _view.ObjectsRoot.AddChild(pop);
    }

    // Frees everything of a building that is gone: its sprites, shadow and fire.
    private void Forget(EntityId id)
    {
        _entries[id].Free();
        _entries.Remove(id);
        _shadows?.Remove(id);
        _view?.Ambient.RemoveFire(FireKey(id));
    }

    private static ulong FireKey(EntityId id) => ((ulong)(uint)id.Index << 32) | (uint)id.Generation;

    // The shadow on the ground (ADR 0016): the footprint's contact rim and its cast away from the light by the frame's height.
    private void UpdateShadow(Entry entry, BuildingDef def, Building building, GameWorld world, WorldArt art)
    {
        if (_view?.Atmosphere.Data is not { } data)
        {
            return;
        }

        if (_shadows is null)
        {
            _shadows = new ShadowCanvas { Name = "BuildingShadows" };
            _view.Shadows.AddChild(_shadows);
        }

        if (!ReferenceEquals(_shadowData, data))
        {
            _shadowData = data;
            _shadows.Configure(data.Shadows);
        }

        AtlasCell? cell = entry.Body.Cell;
        if (cell is null || entry.Body.Sprite is not { Visible: true })
        {
            _shadows.Remove(entry.Owner);
            entry.ShadowCell = null;
            return;
        }

        if (ReferenceEquals(entry.ShadowCell, cell) && entry.ShadowBottom == entry.Body.Bottom)
        {
            return;
        }

        (int width, int height) = Construction.FootprintOf(def, building.Rotation);
        Vector2[] foot = Footprint(art, world, building.X, building.Y, width, height);
        // The frame rises above the top corner of its footprint diamond by its origin height less the diamond's own height.
        float rise = Math.Max(0, cell.Origin.Y - (Core.Geometry.IsoProjection.HalfHeight * (width + height)));
        ShadowSettings shadow = data.Shadows;
        // Step 3a (A1-20): a frame on its own patch of earth (the dark outline of that patch is its contact) needs no rim round the footprint,
        // which printed a second dark diamond under a finished house; a wall or a gate stands on the bare tile and keeps it.
        bool bareTile = def.Levels[0].Defense?.Kind is "wall" or "gate";
        _shadows.Set(entry.Owner, ShadowCanvas.Cast(foot, rise, new Vector2(shadow.DirectionX, shadow.DirectionY) * shadow.Length),
            bareTile ? ShadowCanvas.Grown(foot, shadow.ContactGrow) : []);
        entry.ShadowCell = cell;
        entry.ShadowBottom = entry.Body.Bottom;
    }

    /// <summary>The ground outline (top, right, bottom, left corner) of a footprint whose top-left tile is (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public static Vector2[] Footprint(WorldArt art, GameWorld world, int x, int y, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(art);
        ArgumentNullException.ThrowIfNull(world);
        int h = BuildingGeometry.VisualHeightAt(art, world, x + width - 1, y + height - 1);
        Vector2 Centre(int tx, int ty)
        {
            (int px, int py) = Core.Geometry.IsoProjection.TileCenter(tx, ty, h);
            return new Vector2(px, py);
        }

        float hw = Core.Geometry.IsoProjection.TileWidth / 2f;
        float hh = Core.Geometry.IsoProjection.HalfHeight;
        return
        [
            Centre(x, y) - new Vector2(0, hh),
            Centre(x + width - 1, y) + new Vector2(hw, 0),
            Centre(x + width - 1, y + height - 1) + new Vector2(0, hh),
            Centre(x, y + height - 1) - new Vector2(hw, 0),
        ];
    }

    // The light of a building (ADR 0016): lit windows over an active finished frame, and over its fire (a hearth's glow anchor or
    // a burning campfire) a halo, a light pool and sparks.
    private void UpdateLight(Entry entry, BuildingDef def, Building building, GameWorld world, WorldArt art)
    {
        Atmosphere atmosphere = _view!.Atmosphere;
        AtlasCell? cell = entry.Body.Cell;
        Sprite2D? body = entry.Body.Sprite;
        bool finished = building.State == BuildingState.Active && cell is not null && cell.Variant == FinishedStage && body is { Visible: true };
        if (finished && atmosphere.Data is not null && HasEmit(cell!))
        {
            if (entry.Emit is null)
            {
                entry.Emit = new Sprite2D
                {
                    Name = "Glow",
                    Texture = _emitTexture,
                    Centered = false,
                    RegionEnabled = true,
                    TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                    Material = atmosphere.EmitMaterial,
                };
                body!.AddChild(entry.Emit);
            }

            if (!ReferenceEquals(entry.EmitCell, cell) || entry.Emit.FlipH != body!.FlipH || entry.Emit.Offset != body.Offset)
            {
                entry.Emit.RegionRect = body!.RegionRect;
                entry.Emit.Offset = body.Offset;
                entry.Emit.FlipH = body.FlipH;
                entry.EmitCell = cell;
            }
        }
        else if (entry.Emit is not null)
        {
            entry.Emit.QueueFree();
            entry.Emit = null;
        }

        Vector2? spot = null;
        if (entry.Fire is not null)
        {
            (int width, int height) = Construction.FootprintOf(def, building.Rotation);
            spot = ((BuildingGeometry.TileTop(art, world, building.X, building.Y) + BuildingGeometry.TileTop(art, world, building.X + width - 1, building.Y + height - 1)) / 2)
                - new Vector2(0, CampfireLightLift);
        }
        else if (finished && cell!.AnchorOf(GlowAnchor) is { } anchor)
        {
            // A flipped sprite draws region pixel px at width - 1 - px, so the anchor pixel moves to the mirrored column.
            int anchorX = body!.FlipH ? cell.Region.Size.X - 1 - (2 * cell.Origin.X) - anchor.X : anchor.X;
            spot = entry.Body.Bottom + new Vector2(anchorX, anchor.Y);
        }

        ulong key = FireKey(entry.Owner);
        if (spot is not { } at || atmosphere.HaloTexture is null || atmosphere.Data is not { } data)
        {
            entry.FreeLight();
            _view.Ambient.RemoveFire(key);
            return;
        }

        if (entry.Halo is null)
        {
            // Placed below on the first refresh (a new halo sits at the origin until then).
            entry.Halo = Light(_view.Lights, "Halo", atmosphere.HaloTexture, atmosphere.HaloMaterial, data.Glow.HaloRadius, data.Glow.HaloAlpha);
            entry.Pool = Light(_view.Pools, "LightPool", atmosphere.PoolTexture!, atmosphere.HaloMaterial, data.Glow.PoolRadius, data.Glow.PoolAlpha);
        }

        if (entry.Halo.Position != at)
        {
            entry.Halo.Position = at;
            entry.Pool!.Position = at + new Vector2(0, data.Glow.PoolRadius / 4f);
            _view.Ambient.SetFire(key, at);
        }
    }

    /// <summary>Ids of the buildings that fly the flag of the family (step 4 wave 4.8, VIS-15): the hall, the towers, the gates.</summary>
    public static readonly string[] FlagBuildings = ["town_hall", "tower", "gate"];

    /// <summary>The flag of the family over a finished building, or null.</summary>
    public FamilyFlag? FlagOf(EntityId building) => _entries.TryGetValue(building, out Entry? entry) ? entry.Flag : null;

    // The flag of the family on a finished hall, tower or gate: a child of the body sprite on its top edge.
    private static void UpdateFlag(Entry entry, BuildingDef def, Building building)
    {
        Sprite2D? body = entry.Body.Sprite;
        bool flies = FamilyArmsStore.Current is not null && Array.IndexOf(FlagBuildings, def.Id) >= 0 && building.State == BuildingState.Active
            && entry.Body.Cell is { } cell && cell.Variant == FinishedStage && body is { Visible: true };
        if (!flies)
        {
            if (entry.Flag is not null)
            {
                entry.Flag.QueueFree();
                entry.Flag = null;
            }

            return;
        }

        if (entry.Flag is null || !GodotObject.IsInstanceValid(entry.Flag))
        {
            entry.Flag = new FamilyFlag { Name = "FamilyFlag" };
            body!.AddChild(entry.Flag);
        }

        entry.Flag.Arms = FamilyArmsStore.Current!.Value;
        entry.Flag.PlaceOn(body!);
    }

    /// <summary>The trophy banners on the town hall's walls, or null (step 4, wave 4.18).</summary>
    public TrophyBanners? TrophiesOf(EntityId building) => _entries.TryGetValue(building, out Entry? entry) ? entry.Trophies : null;

    // Step 4, wave 4.18 (A3-30): the banners of the hall of trophies hang on the finished town hall's front.
    private static void UpdateTrophies(Entry entry, GameWorld world, BuildingDef def, Building building)
    {
        Sprite2D? body = entry.Body.Sprite;
        int camps = world.Chief.CampBanners.Count;
        int chiefs = world.Chief.ChiefBanners;
        bool hangs = def.Id == "town_hall" && building.State == BuildingState.Active && camps + chiefs > 0 && entry.Body.Cell is { } cell
            && cell.Variant == FinishedStage && body is { Visible: true };
        if (!hangs)
        {
            if (entry.Trophies is not null)
            {
                entry.Trophies.QueueFree();
                entry.Trophies = null;
            }

            return;
        }

        if (entry.Trophies is null || !GodotObject.IsInstanceValid(entry.Trophies))
        {
            entry.Trophies = new TrophyBanners { Name = "TrophyBanners" };
            body!.AddChild(entry.Trophies);
        }

        entry.Trophies.Set(camps, chiefs);
        entry.Trophies.PlaceOn(body!);
    }

    // A light sprite: the ring texture stretched to a 2:1 ellipse of `radius`, additive, at `alpha` strength.
    private static Sprite2D Light(Node2D parent, string name, Texture2D texture, Material material, float radius, float alpha)
    {
        var sprite = new Sprite2D
        {
            Name = name,
            Texture = texture,
            Centered = true,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            Material = material,
            Modulate = new Color(1, 1, 1, alpha),
            Scale = new Vector2(2f * radius / texture.GetWidth(), radius / texture.GetHeight()),
        };
        parent.AddChild(sprite);
        return sprite;
    }

    /// <summary>Name of the anchor ArtGen puts on a finished frame with lit windows or a fire in the light atlas.</summary>
    public const string LitAnchor = "lit";

    // True when a frame has lit pixels in the light atlas (ArtGen marks such frames with the lit anchor).
    private bool HasEmit(AtlasCell cell) => _emitTexture is not null && cell.AnchorOf(LitAnchor) is not null;

    /// <summary>Number of assault ladder sprites.</summary>
    public int LadderCount => _ladders.Count;

    /// <summary>The sprite of an assault ladder entity, or null.</summary>
    public Sprite2D? LadderSpriteOf(EntityId ladder) => _ladders.TryGetValue(ladder, out LadderSprite? entry) ? entry.Sprite : null;

    /// <summary>
    /// The lean direction cell suffix of a ladder whose foot is tile <paramref name="foot"/> and whose wall is tile
    /// <paramref name="wall"/> (tile index y * size + x): the way the wall lies on screen, +x is south east, +y south west.
    /// </summary>
    public static string LadderDirection(int size, int foot, int wall)
    {
        int dx = (wall % size) - (foot % size);
        int dy = (wall / size) - (foot / size);
        return Math.Abs(dx) >= Math.Abs(dy) ? (dx >= 0 ? "se" : "nw") : (dy >= 0 ? "sw" : "ne");
    }

    // One sprite per standing or rising assault ladder: at the foot tile, leaning towards the wall tile.
    private void UpdateLadders(GameWorld world, WorldArt art)
    {
        if (_ladderAtlas is null && art.Table.TryGet(LadderArtPrefix + "se", out AtlasCell any))
        {
            _ladderAtlas = CellAnimation.LoadAtlas(art.Table, any.Atlas);
            foreach (string dir in new[] { "se", "sw", "ne", "nw" })
            {
                if (art.Table.TryGet(LadderArtPrefix + dir, out AtlasCell cell))
                {
                    _ladderCells[dir] = cell;
                }
            }
        }

        _staleLadders.Clear();
        _staleLadders.AddRange(_ladders.Keys);
        if (_ladderAtlas is not null && _view is not null)
        {
            ReadOnlySpan<EntityId> owners = world.Ladders.Entities;
            ReadOnlySpan<Ladder> ladders = world.Ladders.Values;
            for (int i = 0; i < owners.Length; i++)
            {
                ShowLadder(world, art, owners[i], ladders[i]);
                _staleLadders.Remove(owners[i]);
            }
        }

        foreach (EntityId id in _staleLadders)
        {
            if (GodotObject.IsInstanceValid(_ladders[id].Sprite))
            {
                _ladders[id].Sprite.QueueFree();
            }

            _ladders.Remove(id);
        }
    }

    private void ShowLadder(GameWorld world, WorldArt art, EntityId id, Ladder ladder)
    {
        string dir = LadderDirection(world.Size, ladder.FootTile, ladder.WallTile);
        if (!_ladderCells.TryGetValue(dir, out AtlasCell? cell))
        {
            return;
        }

        if (!_ladders.TryGetValue(id, out LadderSprite? entry))
        {
            var sprite = new Sprite2D
            {
                Name = "AssaultLadder",
                Texture = _ladderAtlas,
                Centered = false,
                RegionEnabled = true,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            };
            _view!.ObjectsRoot.AddChild(sprite);
            entry = new LadderSprite(sprite);
            _ladders.Add(id, entry);
        }

        int fx = ladder.FootTile % world.Size;
        int fy = ladder.FootTile / world.Size;
        Vector2 centre = BuildingGeometry.TileTop(art, world, fx, fy);
        int sort = dir is "se" or "sw" ? LadderSortNear : LadderSortFar;
        entry.Sprite.RegionRect = new Rect2(cell.Region.Position, cell.Region.Size);
        entry.Sprite.Position = centre + new Vector2(0, sort);
        entry.Sprite.Offset = -new Vector2(cell.Origin.X, cell.Origin.Y + sort);
        entry.Sprite.Modulate = ladder.State == LadderState.Up ? Colors.White : _placingTint;
        entry.Sprite.Visible = true;
    }

    private sealed class LadderSprite(Sprite2D sprite)
    {
        public Sprite2D Sprite { get; } = sprite;
    }

    // Buildings with a worker busy inside (a craft or mine job working), gathered once per Core tick.
    private void CollectBusy(GameWorld world, long tick)
    {
        if (tick == _busyTick)
        {
            return;
        }

        _busyTick = tick;
        _busy.Clear();
        ReadOnlySpan<ResidentJob> jobs = world.Jobs.Values;
        for (int i = 0; i < jobs.Length; i++)
        {
            if (jobs[i].Phase == JobPhase.Working && jobs[i].Kind is JobKind.Craft or JobKind.Mine && jobs[i].Building != EntityId.None)
            {
                _busy.Add(jobs[i].Building);
            }
        }
    }

    // The front parapet of a finished tower (frame "{body frame}_front"), drawn over the creatures on its deck.
    private static void UpdateFront(Entry entry, Node2D parent, Texture2D texture, AtlasTable table, BuildingDef def, Building building)
    {
        (int width, int height) = Construction.FootprintOf(def, building.Rotation);
        (int fx, int fy) = Core.Geometry.IsoProjection.TileCenter(building.X + width - 1, building.Y + height - 1, 0);
        var flatBottom = new Vector2(fx, fy + Core.Geometry.IsoProjection.HalfHeight - 1);
        AtlasCell? body = entry.Body.Cell;
        if (body is null || entry.Body.Sprite is not { Visible: true } bodySprite || !table.TryGet(body.Id + FrontSuffix, out AtlasCell front) || front.Kind != "building")
        {
            entry.Front?.Free();
            entry.Front = null;
            return;
        }

        entry.Front ??= new Slot();
        if (ReferenceEquals(entry.Front.Cell, front) && entry.Front.Bottom == entry.Body.Bottom)
        {
            // The parapet is tinted with the tower (the era's look, VIS-10).
            entry.Front.Sprite!.Material = bodySprite.Material;
            return;
        }

        // Sorted against the creatures on the deck, whose sort point is their ground point without the terrain height.
        Sprite2D sprite = entry.Front.Sprite ?? entry.Front.Create(parent, texture, Colors.White);
        sprite.Material = bodySprite.Material;
        sprite.Name = "TowerFront";
        sprite.RegionRect = new Rect2(front.Region.Position, front.Region.Size);
        sprite.Position = flatBottom + new Vector2(0, TowerFrontSortOffset);
        sprite.Offset = entry.Body.Bottom - sprite.Position - new Vector2(front.Origin.X, front.Origin.Y);
        sprite.FlipH = bodySprite.FlipH;
        sprite.Visible = true;
        entry.Front.Cell = front;
        entry.Front.Bottom = entry.Body.Bottom;
    }

    // The flame of an active campfire: centred on the footprint's top face, sorted just in front of the building sprite.
    private void UpdateFire(Entry entry, WorldArt art, GameWorld world, BuildingDef def, Building building, double delta)
    {
        bool burns = building.State == BuildingState.Active && def.Id == FireBuildingId && def.Category == FireCategory && _fireCell is not null;
        if (!burns)
        {
            entry.Fire?.Free();
            entry.Fire = null;
            return;
        }

        if (entry.Fire is null)
        {
            var player = new CellPlayer(_fireAtlas!);
            var sprite = new Sprite2D { Name = "CampfireFire", Texture = player.Texture, Centered = false };
            player.Play(_fireCell!, animate: true);
            _view!.ObjectsRoot.AddChild(sprite);
            entry.Fire = new Effect(sprite, player);
        }

        (int width, int height) = Construction.FootprintOf(def, building.Rotation);
        if (entry.Fire.X != building.X || entry.Fire.Y != building.Y)
        {
            Vector2 bottom = BuildingGeometry.BottomPixel(art, world, building.X, building.Y, width, height);
            Vector2 centre = (BuildingGeometry.TileTop(art, world, building.X, building.Y)
                + BuildingGeometry.TileTop(art, world, building.X + width - 1, building.Y + height - 1)) / 2;
            Vector2 position = bottom + new Vector2(0, FireSortNudge);
            entry.Fire.Sprite.Position = position;
            entry.Fire.Sprite.Offset = centre - position - new Vector2(_fireCell!.Origin.X, _fireCell.Origin.Y);
            entry.Fire.X = building.X;
            entry.Fire.Y = building.Y;
        }

        entry.Fire.Player.Advance(delta);
    }

    // The effect over a building: chimney smoke over an active house of level 2+ and over a workshop with a busy worker, work
    // dust or flour over a sawmill, stonecutter, mill or mine with one. Its origin stands on the matching anchor of the shown
    // frame (mirrored with a quarter-turned sprite), sorted just in front of the building sprite. Constructing, upgrading and
    // moving buildings show none.
    private void UpdateSmoke(Entry entry, BuildingDef def, Building building, double delta)
    {
        Sprite2D? body = entry.Body.Sprite;
        string? artId = null;
        string anchorName = ChimneyAnchor;
        if (building.State == BuildingState.Active)
        {
            if (def.Id == SmokeBuildingId)
            {
                artId = building.Level >= SmokeMinLevel ? SmokeArtId : null;
            }
            else if (_busyEffects.TryGetValue(def.Id, out (string ArtId, string Anchor) busyEffect) && _busy.Contains(entry.Owner))
            {
                (artId, anchorName) = busyEffect;
            }
        }

        Vector2I? anchor = entry.Body.Cell?.AnchorOf(anchorName);
        if (artId is null || !_effectArt.TryGetValue(artId, out (AtlasCell Cell, Texture2D Atlas) art) || body is not { Visible: true } || anchor is null)
        {
            entry.Smoke?.Free();
            entry.Smoke = null;
            return;
        }

        if (entry.Smoke is not null && entry.Smoke.ArtId != artId)
        {
            entry.Smoke.Free();
            entry.Smoke = null;
        }

        if (entry.Smoke is null)
        {
            var player = new CellPlayer(art.Atlas);
            var sprite = new Sprite2D { Name = "BuildingEffect", Texture = player.Texture, Centered = false };
            player.Play(art.Cell, animate: true);
            _view!.ObjectsRoot.AddChild(sprite);
            entry.Smoke = new Effect(sprite, player) { ArtId = artId };
        }

        if (!ReferenceEquals(entry.Smoke.Cell, entry.Body.Cell) || entry.Smoke.X != building.X || entry.Smoke.Y != building.Y || entry.Smoke.Flip != body.FlipH)
        {
            // A flipped sprite draws region pixel px at width - 1 - px, so the anchor pixel moves to the mirrored column.
            AtlasCell frame = entry.Body.Cell!;
            int anchorX = body.FlipH ? frame.Region.Size.X - 1 - (2 * frame.Origin.X) - anchor.Value.X : anchor.Value.X;
            Vector2 bottom = entry.Body.Bottom;
            Vector2 spot = bottom + new Vector2(anchorX, anchor.Value.Y);
            Vector2 position = bottom + new Vector2(0, FireSortNudge);
            entry.Smoke.Sprite.Position = position;
            entry.Smoke.Sprite.Offset = spot - position - new Vector2(art.Cell.Origin.X, art.Cell.Origin.Y);
            entry.Smoke.Cell = entry.Body.Cell;
            entry.Smoke.X = building.X;
            entry.Smoke.Y = building.Y;
            entry.Smoke.Flip = body.FlipH;
        }

        entry.Smoke.Player.Advance(delta);
    }

    // The turning sails over a finished mill whose frame is the bare one: on its sails anchor (mirrored with the sprite), sorted
    // just in front of it, quick while the miller works and slow otherwise.
    private void UpdateSails(Entry entry, WorldArt art, Building building, double delta)
    {
        Sprite2D? body = entry.Body.Sprite;
        AtlasCell? frame = entry.Body.Cell;
        Vector2I? anchor = frame?.AnchorOf(SailsAnchor);
        int level = building.State == BuildingState.Upgrading ? Math.Max(1, building.Level - 1) : building.Level;
        AtlasCell? sails = null;
        for (int l = level; l >= 1 && sails is null; l--)
        {
            sails = art.Table.TryGet(SailsArtPrefix + l, out AtlasCell found) ? found : null;
        }

        if (frame is null || !frame.Id.EndsWith(BareSuffix, StringComparison.Ordinal) || anchor is null || body is not { Visible: true } || sails is null
            || (_sailsAtlas ??= CellAnimation.LoadAtlas(art.Table, sails.Atlas)) is not { } atlas)
        {
            entry.Sails?.Free();
            entry.Sails = null;
            return;
        }

        if (entry.Sails is null)
        {
            var player = new CellPlayer(atlas);
            var sprite = new Sprite2D { Name = "MillSails", Texture = player.Texture, Centered = false };
            _view!.ObjectsRoot.AddChild(sprite);
            entry.Sails = new Effect(sprite, player);
        }

        Effect effect = entry.Sails;
        if (!ReferenceEquals(effect.Player.Cell, sails))
        {
            effect.Player.Play(sails, animate: true);
        }

        if (!ReferenceEquals(effect.Cell, frame) || effect.X != building.X || effect.Y != building.Y || effect.Flip != body.FlipH)
        {
            int anchorX = body.FlipH ? frame.Region.Size.X - 1 - (2 * frame.Origin.X) - anchor.Value.X : anchor.Value.X;
            Vector2 bottom = entry.Body.Bottom;
            Vector2 hub = bottom + new Vector2(anchorX, anchor.Value.Y);
            Vector2 position = bottom + new Vector2(0, FireSortNudge);
            effect.Sprite.Position = position;
            effect.Sprite.FlipH = body.FlipH;
            effect.Sprite.Offset = hub - position - new Vector2(body.FlipH ? sails.Region.Size.X - 1 - sails.Origin.X : sails.Origin.X, sails.Origin.Y);
            effect.Cell = frame;
            effect.X = building.X;
            effect.Y = building.Y;
            effect.Flip = body.FlipH;
        }

        effect.Player.SpeedScale = _busy.Contains(entry.Owner) ? 1.0 : IdleSailsSpeed;
        effect.Player.Advance(delta);
    }

    private bool EnsureArt(out WorldArt art, out AtlasTable table, out Texture2D texture)
    {
        art = null!;
        table = null!;
        texture = null!;
        if (_artFailed || !WorldArt.TryGetShared(out art, out string error))
        {
            return false;
        }

        if (_table is null)
        {
            if (!AtlasTable.TryLoad(out AtlasTable loaded, out error))
            {
                return Fail(error);
            }

            AtlasImage? image = loaded.Images.FirstOrDefault(i => i.Id == AtlasId);
            Texture2D? loadedTexture = image is not null && ResourceLoader.Exists(image.ResourcePath) ? GD.Load<Texture2D>(image.ResourcePath) : null;
            if (loadedTexture is null)
            {
                return Fail($"the '{AtlasId}' atlas image cannot be loaded");
            }

            _table = loaded;
            _texture = loadedTexture;
            if (art.Table.TryGet(FireArtId, out AtlasCell fire) && CellAnimation.LoadAtlas(art.Table, fire.Atlas) is { } fireAtlas)
            {
                _fireCell = fire;
                _fireAtlas = fireAtlas;
            }
            else
            {
                GD.PushError($"BuildingLayer: the '{FireArtId}' cell is missing; campfires burn without a flame.");
            }

            _emitTexture = CellAnimation.LoadAtlas(loaded, EmitAtlasId);

            foreach (string effectId in new[] { SmokeArtId, DustArtId, FlourArtId })
            {
                if (art.Table.TryGet(effectId, out AtlasCell cell) && CellAnimation.LoadAtlas(art.Table, cell.Atlas) is { } effectAtlas)
                {
                    _effectArt[effectId] = (cell, effectAtlas);
                }
                else
                {
                    GD.PushError($"BuildingLayer: the '{effectId}' cell is missing; its effect is not shown.");
                }
            }
        }

        table = _table;
        texture = _texture!;
        return true;
    }

    private bool Fail(string reason)
    {
        _artFailed = true;
        GD.PushError($"BuildingLayer: {reason}; buildings are not drawn.");
        return false;
    }

    /// <summary>
    /// What joins a fortification piece to its surroundings (ADR 0010, «Стены: автосоединение»): the neighbour mask of a wall tile
    /// (<see cref="FortificationConnections.MaskAt"/>), the side wall stairs lean on, or -1 for any other building.
    /// </summary>
    public static int JoinOf(Simulation sim, BuildingDef def, int x, int y) => def.Levels[0].Defense?.Kind switch
    {
        "wall" => FortificationConnections.MaskAt(sim, x, y),
        "stairs" => FortificationConnections.StairsSide(sim, x, y),
        _ => -1,
    };

    /// <summary>The atlas frame of a building piece: the plain frame, or the joined one for a wall (mask) or wall stairs (side).</summary>
    public static bool TryGetFrame(AtlasTable table, BuildingDef def, int level, int stage, int join, out AtlasCell cell) =>
        def.Levels[0].Defense?.Kind switch
        {
            "wall" => table.TryGetBuildingFrame(def.Id, level, stage, Math.Max(0, join), out cell!),
            "stairs" => table.TryGetStairsFrame(def.Id, level, stage, join, out cell!),
            _ => table.TryGetBuildingFrame(def.Id, level, stage, out cell!),
        };

    private static void Show(Slot slot, Node2D parent, Texture2D texture, AtlasTable table, WorldArt art, GameWorld world, BuildingDef def, int level, int stage, int x, int y, int rotation, bool ghost, int join,
        BuildingLook look, ShaderMaterial material)
    {
        // A level the art does not have yet falls back to the highest lower level.
        AtlasCell cell = null!;
        bool found = false;
        int foundLevel = level;
        for (int l = level; l >= 1 && !found; l--)
        {
            found = TryGetFrame(table, def, l, stage, join, out cell!);
            foundLevel = l;
        }

        if (!found)
        {
            slot.Hide();
            return;
        }

        // Step 3a (VIS-11): a finished house stands in the look of the era (the village look is the plain frame).
        if (stage == FinishedStage && def.Id == BuildingLooks.HouseId && look != BuildingLook.Village
            && table.TryGet(BuildingLooks.HouseFrameId(foundLevel, look), out AtlasCell eraFrame) && eraFrame.Kind == "building")
        {
            cell = eraFrame;
        }

        // A finished mill on the map stands without its sails: they turn as a sprite of their own (ADR 0018, UpdateSails).
        if (!ghost && stage == FinishedStage && table.TryGet(cell.Id + BareSuffix, out AtlasCell bare) && bare.Kind == "building")
        {
            cell = bare;
        }

        if (ReferenceEquals(slot.Cell, cell) && slot.X == x && slot.Y == y && slot.Rotation == rotation && ReferenceEquals(slot.Sprite?.Material, material))
        {
            return;
        }

        (int width, int height) = Construction.FootprintOf(def, rotation);
        Sprite2D sprite = slot.Sprite ?? slot.Create(parent, texture, ghost ? _ghostTint : Colors.White);
        sprite.Material = material;
        sprite.RegionRect = new Rect2(cell.Region.Position, cell.Region.Size);
        float lift = SortLift(width, height);
        sprite.Offset = new Vector2(-cell.Origin.X, lift - cell.Origin.Y);

        // The art is drawn for the unrotated footprint; a quarter turn mirrors it (a 3x2 becomes a 2x3).
        sprite.FlipH = (rotation & 1) == 1;
        slot.Bottom = BuildingGeometry.BottomPixel(art, world, x, y, width, height);
        sprite.Position = slot.Bottom - new Vector2(0, lift);
        sprite.Visible = true;
        slot.Cell = cell;
        slot.X = x;
        slot.Y = y;
        slot.Rotation = rotation;
    }

    private void Clear()
    {
        foreach (EntityId id in _entries.Keys.ToList())
        {
            Forget(id);
        }

        _entries.Clear();
        foreach (LadderSprite ladder in _ladders.Values)
        {
            if (GodotObject.IsInstanceValid(ladder.Sprite))
            {
                ladder.Sprite.QueueFree();
            }
        }

        _ladders.Clear();
        _ladderAtlas = null;
        _ladderCells.Clear();
    }

    private sealed class Slot
    {
        public Sprite2D? Sprite { get; private set; }

        public AtlasCell? Cell { get; set; }

        public int X { get; set; }

        public int Y { get; set; }

        public int Rotation { get; set; }

        // The bottom corner of the footprint (the frame origin); the sprite itself sorts SortLift above it.
        public Vector2 Bottom { get; set; }

        public Sprite2D Create(Node2D parent, Texture2D texture, Color modulate)
        {
            Sprite = new Sprite2D
            {
                Texture = texture,
                Centered = false,
                RegionEnabled = true,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                Modulate = modulate,
            };
            parent.AddChild(Sprite);
            return Sprite;
        }

        public void Hide()
        {
            Sprite?.Hide();
            Cell = null;
        }

        public void Free()
        {
            if (Sprite is not null && GodotObject.IsInstanceValid(Sprite))
            {
                Sprite.QueueFree();
            }

            Sprite = null;
            Cell = null;
        }
    }

    private sealed class Entry
    {
        public EntityId Owner { get; set; }

        public Slot Body { get; } = new();

        public Slot? Ghost { get; set; }

        public Slot? Front { get; set; }

        public Effect? Fire { get; set; }

        public Effect? Smoke { get; set; }

        public FamilyFlag? Flag { get; set; }

        public TrophyBanners? Trophies { get; set; }

        public Effect? Sails { get; set; }

        public Sprite2D? Emit { get; set; }

        public AtlasCell? EmitCell { get; set; }

        public Sprite2D? Halo { get; set; }

        public Sprite2D? Pool { get; set; }

        public AtlasCell? ShadowCell { get; set; }

        public Vector2 ShadowBottom { get; set; }

        public int Seen { get; set; }

        // Step 3a (VIS-11): the look shown (set at the first sight), and when the recolouring wave reaches this building (-1: not waiting).
        public BuildingLook Look { get; set; }

        public bool LookSet { get; set; }

        public double SwitchAt { get; set; } = -1;

        // UX-07: the sign over a building that stands still (a child of the body sprite), its icon id and the frame it was placed on.
        public Sprite2D? Badge { get; set; }

        public string? BadgeIcon { get; set; }

        public AtlasCell? BadgeCell { get; set; }

        // Step 2 wave 2.3г: the heaps of a storage's goods (children of the body sprite), their goods and the frame they stand on.
        public List<Sprite2D> Heaps { get; } = [];

        public IReadOnlyList<string> HeapGoods { get; set; } = [];

        public AtlasCell? HeapCell { get; set; }

        // Q14: the state and stage seen last frame (null before the first), and the bounce under way (-1: none).
        public BuildingState? LastState { get; set; }

        public int LastStage { get; set; }

        public double PopAge { get; set; } = -1;

        public double PopAmplitude { get; set; }

        public void FreeLight()
        {
            foreach (Sprite2D? sprite in new[] { Halo, Pool })
            {
                if (sprite is not null && GodotObject.IsInstanceValid(sprite))
                {
                    sprite.QueueFree();
                }
            }

            Halo = null;
            Pool = null;
        }

        public void Free()
        {
            // The lit windows, the status sign and the heaps are children of the body sprite and go with it.
            Emit = null;
            Badge = null;
            BadgeIcon = null;
            BadgeCell = null;
            Heaps.Clear();
            HeapGoods = [];
            HeapCell = null;
            FreeLight();
            Body.Free();
            Ghost?.Free();
            Front?.Free();
            Front = null;
            Fire?.Free();
            Fire = null;
            Smoke?.Free();
            Smoke = null;
            Sails?.Free();
            Sails = null;
        }
    }

    // A looping effect sprite over a building (campfire flame, chimney smoke) and where it was last placed.
    private sealed class Effect(Sprite2D sprite, CellPlayer player)
    {
        public Sprite2D Sprite { get; } = sprite;

        public CellPlayer Player { get; } = player;

        public int X { get; set; } = int.MinValue;

        public int Y { get; set; } = int.MinValue;

        public AtlasCell? Cell { get; set; }

        public string ArtId { get; set; } = "";

        public bool Flip { get; set; }

        public void Free()
        {
            if (GodotObject.IsInstanceValid(Sprite))
            {
                Sprite.QueueFree();
            }
        }
    }
}
