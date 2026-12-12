using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Siege;
using Core.Sim;
using Godot;

namespace Game.World;

/// <summary>
/// Wave 4a (ADR 0035) sights of the siege layer: the wear of the walls and towers (cracks as the health goes, a heap of rubble in place of a
/// breach), and the signs of a camp's intent a scout has seen (<see cref="CampSigns"/>: the engine yard with its scaffold, the bonfire
/// flaring while a war party gathers). Decoration over Core's state: nothing here changes the game. The sprites are children of the
/// objects root so they sort among the buildings and the creatures, a hair in front of the wall they mark.
/// </summary>
public partial class SiegeLayer
{
    /// <summary>Art ids of the wall's crack overlays (ArtGen's <c>EngineArt</c>): slightly, badly damaged.</summary>
    public static readonly IReadOnlyList<string> CrackArtIds = ["wall_cracks_1", "wall_cracks_2"];

    /// <summary>Art id of the rubble a breached wall or tower leaves.</summary>
    public const string RubbleArtId = "wall_rubble";

    /// <summary>Art id of the scaffold of an engine a camp still builds.</summary>
    public const string ScaffoldArtId = "engine_scaffold";

    /// <summary>Art id of the fire the gathering flare is drawn with (the field camp's fire).</summary>
    public const string FlareArtId = "camp_fire";

    /// <summary>Suffix of the engine cell a camp's yard shows (the engine standing, facing south-east).</summary>
    public const string YardCellSuffix = "_idle_se";

    /// <summary>Sim ticks between two looks at the walls and the camps (the state changes slowly; the sprites follow every frame).</summary>
    public const int WorksRefreshTicks = 5;

    /// <summary>Pixels a tower's crack overlay is lifted: the cracks are drawn for a wall one tile wide, the tower's faces are higher.</summary>
    public const float TowerCrackLift = 14f;

    /// <summary>The largest the flare grows, as a multiple of the fire's own size, when the party is about to depart.</summary>
    public const float FlareMaxScale = 2.2f;

    private const float SortNudge = 0.25f;
    private const float YardAlphaFloor = 0.3f;
    private const float YardAlphaSpan = 0.55f;

    private readonly Dictionary<EntityId, WearMark> _wear = [];
    private readonly HashSet<EntityId> _hidden = [];
    private readonly List<EntityId> _wearStale = [];
    private readonly Dictionary<int, YardMark> _yards = [];
    private readonly Dictionary<int, Sprite2D> _flares = [];
    private readonly List<int> _campStale = [];
    private readonly Dictionary<string, (AtlasCell Cell, Texture2D Atlas)> _worksArt = [];
    private IReadOnlyList<CampSign> _signs = [];
    private readonly List<(int Settlement, Vector2 At, ClanHeraldry Arms)> _crestList = [];
    private readonly List<int> _standIds = [];
    private CampCrests? _crests;
    private BuildingLayer? _buildingLayer;

    /// <summary>Q28 (VIS-26): the shields over the camps the player has seen, or null before the layer is bound.</summary>
    public CampCrests? Crests => _crests;
    private long _worksTick = long.MinValue;
    /// <summary>Layer of a wall's crack overlay: above the objects, so the wall's own sprite does not cover it (step 4, wave 4.16, VIS-23).</summary>
    public const int CrackZIndex = 1;

    /// <summary>Walls and towers showing wear (cracks or rubble) now.</summary>
    public int WornCount => _wear.Count;

    /// <summary>Walls and towers shown as rubble now (their own sprite hidden).</summary>
    public int BreachedCount => _hidden.Count;

    /// <summary>Engine yards drawn now.</summary>
    public int YardCount => _yards.Count;

    /// <summary>Gathering flares drawn now.</summary>
    public int FlareCount => _flares.Count;

    /// <summary>The wear of <paramref name="building"/> as drawn, or <see cref="WallWear.Whole"/>.</summary>
    public WallWear WearOf(EntityId building) => _wear.TryGetValue(building, out WearMark? mark) ? mark.Wear : WallWear.Whole;

    /// <summary>The sprite of the yard of camp <paramref name="settlement"/>'s engine, or null.</summary>
    public Sprite2D? YardSpriteOf(int settlement) => _yards.TryGetValue(settlement, out YardMark? yard) ? yard.Engine : null;

    /// <summary>The scaffold sprite of the yard of camp <paramref name="settlement"/> (only while its engine is unfinished), or null.</summary>
    public Sprite2D? ScaffoldSpriteOf(int settlement) => _yards.TryGetValue(settlement, out YardMark? yard) ? yard.Scaffold : null;

    /// <summary>The flare sprite over camp <paramref name="settlement"/>'s bonfire, or null.</summary>
    public Sprite2D? FlareSpriteOf(int settlement) => _flares.TryGetValue(settlement, out Sprite2D? sprite) ? sprite : null;

    /// <summary>The sprite scale of a flare at <paramref name="permille"/> of the party's gathering time gone: 1 at the start, <see cref="FlareMaxScale"/> at the end.</summary>
    public static float FlareScaleOf(int permille) => 1f + ((FlareMaxScale - 1f) * Math.Clamp(permille, 0, 1000) / 1000f);

    /// <summary>The opacity of an unfinished engine standing in its scaffold at <paramref name="permille"/> of its cost saved; a finished one (1000) is whole.</summary>
    public static float YardAlphaOf(int permille) => permille >= 1000 ? 1f : YardAlphaFloor + (YardAlphaSpan * Math.Clamp(permille, 0, 999) / 999f);

    private Node2D? Root => GetParent() as Node2D;

    // Reads the art the works need; any cell that is missing only means that sight is not drawn.
    private void BindWorks(WorldArt art)
    {
        _worksArt.Clear();
        foreach (string id in CrackArtIds.Append(RubbleArtId).Append(FlareArtId))
        {
            if (art.Table.TryGet(id, out AtlasCell cell) && CellAnimation.LoadAtlas(art.Table, cell.Atlas) is { } atlas)
            {
                _worksArt[id] = (cell, atlas);
            }
        }

        BindClans(art);
        _worksTick = long.MinValue;
        if (_crests is null)
        {
            // Over the huts and the creatures, under the plaques and the floating words.
            _crests = new CampCrests { Name = "CampCrests", ZIndex = 45 };
            AddChild(_crests);
        }
    }

    private void UnbindWorks()
    {
        _crestList.Clear();
        _crests?.Show(_crestList);
        UnbindClans();
        foreach (WearMark mark in _wear.Values)
        {
            mark.Free();
        }

        foreach (YardMark yard in _yards.Values)
        {
            yard.Free();
        }

        foreach (Sprite2D flare in _flares.Values)
        {
            if (IsInstanceValid(flare))
            {
                flare.QueueFree();
            }
        }

        ShowHidden();
        FreePlatform();
        _wear.Clear();
        _yards.Clear();
        _flares.Clear();
        _signs = [];
        _worksArt.Clear();
        _buildingLayer = null;
    }

    private void ProcessWorks(GameWorld world)
    {
        if (_sim is null || _art is null || Root is not { } root)
        {
            return;
        }

        BuildingLayerNow();
        if (_worksTick == long.MinValue || _sim.Tick - _worksTick >= WorksRefreshTicks || _sim.Tick < _worksTick)
        {
            _worksTick = _sim.Tick;
            RefreshWear(world, root);
            _signs = CampSigns.Of(_sim);
            RefreshCrests(world);
            RefreshClans(world, root);
        }

        PlaceWear(world);
        UpdateCamps(world, root);
        UpdatePlatform(world, root); // step 4, wave 4.12 (A3-09)
    }

    // Looks at every wall and tower with a durability: a new wear is drawn, a healed one is taken down.
    private void RefreshWear(GameWorld world, Node2D root)
    {
        _wearStale.Clear();
        _wearStale.AddRange(_wear.Keys);
        ReadOnlySpan<EntityId> owners = world.Durabilities.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            EntityId id = owners[i];
            WallWear wear = WallDamage.Of(_sim!, world, id);
            if (wear == WallWear.Whole || !world.Buildings.TryGet(id, out Building building) || world.Fog.GetState(building.X, building.Y) == FogState.Unknown)
            {
                continue;
            }

            _wearStale.Remove(id);
            if (!_wear.TryGetValue(id, out WearMark? mark))
            {
                mark = new WearMark();
                _wear[id] = mark;
            }

            if (mark.Wear != wear)
            {
                mark.Free();
                mark.Wear = wear;
                mark.Owner = id;
                Build(mark, building, root);
            }
        }

        foreach (EntityId id in _wearStale)
        {
            _wear[id].Free();
            _wear.Remove(id);
            _hidden.Remove(id);
            Show(id, visible: true);
        }
    }

    // The sprites of one wear: the crack overlay of the tile in the middle of the footprint, or the rubble on every tile of it.
    private void Build(WearMark mark, Building building, Node2D root)
    {
        BuildingDef def = Construction.DefOf(_sim!.Content, building);
        (int width, int height) = Construction.FootprintOf(def, building.Rotation);
        mark.Tower = width * height > 1;
        if (mark.Wear == WallWear.Breached)
        {
            if (_worksArt.TryGetValue(RubbleArtId, out (AtlasCell Cell, Texture2D Atlas) rubble))
            {
                for (int y = building.Y; y < building.Y + height; y++)
                {
                    for (int x = building.X; x < building.X + width; x++)
                    {
                        mark.Add(NewWorksSprite(root, "Rubble", rubble.Atlas), rubble.Cell, x, y);
                    }
                }
            }

            _hidden.Add(mark.Owner);
            return;
        }

        _hidden.Remove(mark.Owner);
        Show(mark.Owner, visible: true);
        if (_worksArt.TryGetValue(CrackArtIds[(int)mark.Wear - 1], out (AtlasCell Cell, Texture2D Atlas) cracks))
        {
            // Step 4, wave 4.16 (VIS-23): the cracks were drawn behind the wall's own sprite (the pictures of the wave found them missing at every
            // zoom); a layer above the objects puts them on the wall, where the eye of the siege looks for the damage.
            Sprite2D overlay = NewWorksSprite(root, "Cracks", cracks.Atlas);
            overlay.ZIndex = CrackZIndex;
            mark.Add(overlay, cracks.Cell, building.X + ((width - 1) / 2), building.Y + ((height - 1) / 2));
        }
    }

    // Follows the body sprite of every worn wall: the overlay a hair in front of it, the breached wall's own sprite hidden.
    private void PlaceWear(GameWorld world)
    {
        foreach ((EntityId id, WearMark mark) in _wear)
        {
            if (_buildingLayer?.SpriteOf(id) is not { } body || !world.Buildings.TryGet(id, out Building building))
            {
                mark.Hide();
                continue;
            }

            foreach (WearSprite part in mark.Parts)
            {
                Vector2 centre = BuildingGeometry.TileTop(_art!, world, part.X, part.Y);
                float sortY = body.Position.Y + SortNudge;
                part.Sprite.RegionRect = CellAnimation.FrameRegion(part.Cell, 0);
                part.Sprite.Position = new Vector2(centre.X, sortY);
                part.Sprite.Offset = new Vector2(-part.Cell.Origin.X, centre.Y - sortY - part.Cell.Origin.Y - (mark.Tower && mark.Wear != WallWear.Breached ? TowerCrackLift : 0f));
                part.Sprite.Visible = true;
            }

            if (_hidden.Contains(id))
            {
                Show(id, visible: false);
            }
        }
    }

    // Hides or shows the body and the front parapet of a building through the building layer.
    private void Show(EntityId id, bool visible)
    {
        if (_buildingLayer?.SpriteOf(id) is { } body)
        {
            body.Visible = visible;
        }

        if (_buildingLayer?.FrontOf(id) is { } front)
        {
            front.Visible = visible;
        }
    }

    private void ShowHidden()
    {
        foreach (EntityId id in _hidden)
        {
            Show(id, visible: true);
        }

        _hidden.Clear();
    }

    private Sprite2D NewWorksSprite(Node2D root, string name, Texture2D atlas)
    {
        var sprite = new Sprite2D { Name = name, Texture = atlas, Centered = false, RegionEnabled = true, TextureFilter = TextureFilterEnum.Nearest };
        root.AddChild(sprite);
        return sprite;
    }

    // Q28 (VIS-26): a shield over every active orc camp the player has seen (its centre in sight, or known from intel).
    private void RefreshCrests(GameWorld world)
    {
        _crestList.Clear();
        _standIds.Clear();
        foreach (Core.Factions.SettlementRecord s in world.Factions.Settlements)
        {
            if (CampSigns.Stands(s) && !s.IsSubjugated && ClanCrest.IsRaidingCamp(_sim!, s.Faction) && CampSigns.Known(_sim!, world, s))
            {
                Vector2 at = BuildingGeometry.TileTop(_art!, world, s.X, s.Y) + new Vector2(0, Core.Geometry.IsoProjection.HalfHeight);
                _crestList.Add((s.Id, at - Position, ClanCrest.Of(_sim!.Seed, s.IsStand ? s.Owner : s.Id))); // step 3b, wave 3б.8: a stand bears its camp's arms
                if (s.IsStand)
                {
                    _standIds.Add(s.Id); // wave 3б.10: smaller, on a lower pole, with a pennant — a stand is not mistaken for its camp
                }
            }
        }

        _crests?.Show(_crestList, _standIds);
    }

    // The yards and the flares of the camps whose signs the player has seen.
    private void UpdateCamps(GameWorld world, Node2D root)
    {
        _campStale.Clear();
        _campStale.AddRange(_yards.Keys);
        foreach (CampSign sign in _signs)
        {
            if (sign.Yard is { } yard)
            {
                _campStale.Remove(sign.Settlement);
                ShowYard(world, root, sign, yard);
            }
        }

        foreach (int id in _campStale)
        {
            _yards[id].Free();
            _yards.Remove(id);
        }

        _campStale.Clear();
        _campStale.AddRange(_flares.Keys);
        foreach (CampSign sign in _signs)
        {
            if (sign.FirePermille > 0 && sign.BonfireX >= 0 && _worksArt.TryGetValue(FlareArtId, out (AtlasCell Cell, Texture2D Atlas) fire))
            {
                _campStale.Remove(sign.Settlement);
                if (!_flares.TryGetValue(sign.Settlement, out Sprite2D? flare))
                {
                    flare = NewWorksSprite(root, "Flare", fire.Atlas);
                    _flares[sign.Settlement] = flare;
                }

                Vector2 at = BuildingGeometry.TileTop(_art!, world, sign.BonfireX, sign.BonfireY);
                float scale = FlareScaleOf(sign.FirePermille);
                flare.RegionRect = CellAnimation.FrameRegion(fire.Cell, CellAnimation.FrameAt(fire.Cell, _clock));
                flare.Scale = new Vector2(scale, scale);
                flare.Position = at + new Vector2(0, Core.Geometry.IsoProjection.HalfHeight + SortNudge);
                flare.Offset = new Vector2(-fire.Cell.Origin.X, -Core.Geometry.IsoProjection.HalfHeight - fire.Cell.Origin.Y);
                flare.Modulate = new Color(1f, 0.85f + (0.15f * sign.FirePermille / 1000f), 0.7f, 0.8f);
                flare.Visible = true;
            }
        }

        foreach (int id in _campStale)
        {
            if (IsInstanceValid(_flares[id]))
            {
                _flares[id].QueueFree();
            }

            _flares.Remove(id);
        }
    }

    // The engine standing in a camp's yard: finished, or faint inside its scaffold by how much of it is paid for.
    private void ShowYard(GameWorld world, Node2D root, CampSign sign, EngineYard yard)
    {
        if (!_yards.TryGetValue(sign.Settlement, out YardMark? mark))
        {
            mark = new YardMark();
            _yards[sign.Settlement] = mark;
        }

        string unit = _sim!.Content.Get(yard.Engine).Id;
        if (mark.Unit != unit || mark.Finished != yard.Finished)
        {
            mark.Free();
            mark.Unit = unit;
            mark.Finished = yard.Finished;
            if (_art!.Table.TryGet(CombatLayer.ArtPrefix + unit + YardCellSuffix, out AtlasCell engine) && CellAnimation.LoadAtlas(_art.Table, engine.Atlas) is { } engineAtlas)
            {
                mark.EngineCell = engine;
                mark.Engine = NewWorksSprite(root, "YardEngine", engineAtlas);
            }

            if (!yard.Finished && _art.Table.TryGet(ScaffoldArtId, out AtlasCell scaffold) && CellAnimation.LoadAtlas(_art.Table, scaffold.Atlas) is { } scaffoldAtlas)
            {
                mark.ScaffoldCell = scaffold;
                mark.Scaffold = NewWorksSprite(root, "YardScaffold", scaffoldAtlas);
            }
        }

        Vector2 at = BuildingGeometry.TileTop(_art!, world, sign.YardX, sign.YardY) + new Vector2(0, Core.Geometry.IsoProjection.HalfHeight - 1);
        if (mark.Engine is not null && mark.EngineCell is { } cell)
        {
            mark.Engine.RegionRect = CellAnimation.FrameRegion(cell, 0);
            mark.Engine.Position = at;
            mark.Engine.Offset = -new Vector2(cell.Origin.X, cell.Origin.Y);
            mark.Engine.Modulate = new Color(1f, 1f, 1f, YardAlphaOf(yard.ProgressPermille));
            mark.Engine.Visible = true;
        }

        if (mark.Scaffold is not null && mark.ScaffoldCell is { } frame)
        {
            mark.Scaffold.RegionRect = CellAnimation.FrameRegion(frame, 0);
            mark.Scaffold.Position = at + new Vector2(0, SortNudge);
            mark.Scaffold.Offset = -new Vector2(frame.Origin.X, frame.Origin.Y);
            mark.Scaffold.Visible = true;
        }
    }

    private sealed record WearSprite(Sprite2D Sprite, AtlasCell Cell, int X, int Y);

    private sealed class WearMark
    {
        public WallWear Wear { get; set; }

        public bool Tower { get; set; }

        public EntityId Owner { get; set; }

        public List<WearSprite> Parts { get; } = [];

        public void Add(Sprite2D sprite, AtlasCell cell, int x, int y) => Parts.Add(new WearSprite(sprite, cell, x, y));

        public void Hide()
        {
            foreach (WearSprite part in Parts)
            {
                part.Sprite.Visible = false;
            }
        }

        public void Free()
        {
            foreach (WearSprite part in Parts)
            {
                if (IsInstanceValid(part.Sprite))
                {
                    part.Sprite.QueueFree();
                }
            }

            Parts.Clear();
        }
    }

    private sealed class YardMark
    {
        public string Unit { get; set; } = string.Empty;

        public bool Finished { get; set; }

        public Sprite2D? Engine { get; set; }

        public AtlasCell? EngineCell { get; set; }

        public Sprite2D? Scaffold { get; set; }

        public AtlasCell? ScaffoldCell { get; set; }

        public void Free()
        {
            foreach (Sprite2D? sprite in new[] { Engine, Scaffold })
            {
                if (sprite is not null && IsInstanceValid(sprite))
                {
                    sprite.QueueFree();
                }
            }

            Engine = null;
            Scaffold = null;
        }
    }
}
