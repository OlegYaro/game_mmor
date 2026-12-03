using Core.Factions;
using Core.Raids;
using Core.Sim;
using Godot;

namespace Game.World;

/// <summary>
/// The sights of the thin campaign (wave 5b-2, ADR 0029; 06_siege_research §5.1): the war banner at the muster, the field camp before the
/// target — three tents round a fire with the banner flapping by them — while the campaign camps, storms or gathers there, and the rubble of
/// every building of a camp the player burnt down (<see cref="CampaignEventKind.HutBurned"/>). Decoration over Core's state and events:
/// nothing here changes the game. VIS-06: fresh rubble burns with thick smoke, then smoulders with a thin one (<see cref="RuinFire"/>), so a
/// burnt camp reads as burnt.
/// </summary>
public partial class CampaignLayer : Node2D
{
    /// <summary>Tile offsets of the tents around the field camp's tile (the fire sits on it, the banner in front).</summary>
    public static readonly IReadOnlyList<(int Dx, int Dy, int Variant)> TentPlaces = [(-2, -1, 0), (1, -2, 1), (2, 1, 0)];

    /// <summary>Tile offset of the banner from the field camp's tile.</summary>
    public static readonly (int Dx, int Dy) BannerPlace = (-1, 1);

    private readonly List<Sprite2D> _tents = [];
    private readonly Dictionary<int, Ruin> _rubble = [];
    private readonly Dictionary<int, Sprite2D> _tribute = [];
    private AtlasCell? _tributeCell;
    private Sprite2D? _fire;
    private Sprite2D? _banner;
    private Simulation? _sim;
    private WorldArt? _art;
    private Texture2D? _atlas;
    private readonly List<AtlasCell> _tentCells = [];
    private AtlasCell? _fireCell;
    private AtlasCell? _bannerCell;
    private AtlasCell? _rubbleCell;
    private long _lastCampaign;
    private double _clock;

    /// <summary>Tents drawn now.</summary>
    public int TentCount => _tents.Count(t => t.Visible);

    /// <summary>True while the war banner is drawn (the muster or the field camp).</summary>
    public bool BannerShown => _banner is { Visible: true };

    /// <summary>Banners of subjugated camps drawn now (wave 6: one per explored camp that pays tribute).</summary>
    public int TributeBannerCount => _tribute.Count;

    /// <summary>Tile offset of a subjugated camp's banner from the camp's center tile.</summary>
    public static readonly (int Dx, int Dy) TributeBannerPlace = (2, 2);

    /// <summary>Rubble of the buildings of burnt camps drawn now.</summary>
    public int RubbleCount => _rubble.Count;

    /// <summary>Rubble burning now (VIS-06).</summary>
    public int BurningCount => _rubble.Values.Count(r => r.Stage == RuinStage.Burning);

    /// <summary>Rubble smoking now, burning or smouldering (VIS-06).</summary>
    public int SmokingCount => _rubble.Values.Count(r => r.Stage != RuinStage.Cold);

    /// <summary>Starts showing the campaign of <paramref name="simulation"/>; replaces any earlier binding.</summary>
    public void Bind(Simulation simulation, WorldArt art)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        ArgumentNullException.ThrowIfNull(art);
        Unbind();
        if (!art.Table.TryGet(ArtIds.Banner, out AtlasCell banner) || CellAnimation.LoadAtlas(art.Table, banner.Atlas) is not { } atlas)
        {
            GD.PushError($"CampaignLayer: the '{ArtIds.Banner}' cell is missing; the campaign is not drawn.");
            return;
        }

        _sim = simulation;
        _art = art;
        _atlas = atlas;
        _bannerCell = banner;
        _fireCell = art.Table.TryGet(ArtIds.Fire, out AtlasCell fire) ? fire : null;
        _rubbleCell = art.Table.TryGet(ArtIds.Rubble, out AtlasCell rubble) ? rubble : null;
        _tributeCell = art.Table.TryGet(ArtIds.TributeBanner, out AtlasCell tribute) ? tribute : null;
        for (int v = 0; art.Table.TryGet(ArtIds.TentPrefix + v, out AtlasCell tent); v++)
        {
            _tentCells.Add(tent);
        }

        _lastCampaign = simulation.World?.LastCampaignEventSequence ?? 0;
    }

    /// <summary>Removes every sprite and forgets the simulation.</summary>
    public void Unbind()
    {
        foreach (Sprite2D sprite in _tents.Concat(_tribute.Values).Append(_fire).Append(_banner).OfType<Sprite2D>())
        {
            if (IsInstanceValid(sprite))
            {
                sprite.QueueFree();
            }
        }

        foreach (Ruin ruin in _rubble.Values)
        {
            ruin.Free();
        }

        _tents.Clear();
        _rubble.Clear();
        _tribute.Clear();
        _tentCells.Clear();
        _fire = null;
        _banner = null;
        _sim = null;
        _art = null;
        _atlas = null;
    }

    public override void _Process(double delta)
    {
        if (_sim?.World is not { } world || _art is null || _atlas is null)
        {
            return;
        }

        _clock += delta;
        UpdateCamp(world);
        UpdateRubble(world);
        UpdateTribute(world);
    }

    // Wave 6: a camp that pays tribute flies the gold and blue banner of the player by its center — drawn from the record, so it also marks
    // a subjugated camp that is far away (strategic), once the player has seen its center; released, the banner goes.
    private void UpdateTribute(GameWorld world)
    {
        if (_tributeCell is null)
        {
            return;
        }

        var paying = new HashSet<int>();
        foreach (SettlementRecord s in world.Factions.Settlements)
        {
            if (!s.IsSubjugated || world.Fog.GetState(s.X, s.Y) == Core.Fog.FogState.Unknown)
            {
                continue;
            }

            paying.Add(s.Id);
            if (!_tribute.TryGetValue(s.Id, out Sprite2D? sprite))
            {
                sprite = NewSprite("TributeBanner" + s.Id);
                sprite.ZIndex = 1; // above the camp's huts and the soldiers: the banner must be seen on a camp that stands on the map
                _tribute[s.Id] = sprite;
            }

            sprite.Visible = true;
            Place(sprite, _tributeCell, CellAnimation.FrameAt(_tributeCell, _clock + s.Id), Top(world, s.X + TributeBannerPlace.Dx, s.Y + TributeBannerPlace.Dy));
        }

        foreach (int id in _tribute.Keys.Where(id => !paying.Contains(id)).ToArray())
        {
            _tribute[id].QueueFree();
            _tribute.Remove(id);
        }
    }

    // The banner at the muster; the camp (tents, fire, banner) while it stands before the target and the soldiers are on the map.
    private void UpdateCamp(GameWorld world)
    {
        bool shown = false;
        bool camp = false;
        int tile = -1;
        if (CampaignRules.TryGet(world, out PartyRecord party) && !CampaignRules.IsOffMap(_sim!, party))
        {
            camp = party.Phase is CampaignPhase.Camp or CampaignPhase.Assault or CampaignPhase.Withdraw && party.CampTile >= 0;
            tile = party.Phase == CampaignPhase.Muster ? party.EntryTile : camp ? party.CampTile : -1;
            shown = tile >= 0 && world.Fog.GetState(tile % world.Size, tile / world.Size) != Core.Fog.FogState.Unknown;
        }

        int x = tile % Math.Max(1, world.Size);
        int y = tile / Math.Max(1, world.Size);
        _banner ??= NewSprite("WarBanner");
        _banner.Visible = shown;
        if (shown)
        {
            (int bx, int by) = camp ? (x + BannerPlace.Dx, y + BannerPlace.Dy) : (x, y);
            Place(_banner, _bannerCell!, CellAnimation.FrameAt(_bannerCell!, _clock), Top(world, bx, by));
        }

        while (_tents.Count < TentPlaces.Count && _tentCells.Count > 0)
        {
            _tents.Add(NewSprite("Tent"));
        }

        for (int i = 0; i < _tents.Count; i++)
        {
            (int dx, int dy, int variant) = TentPlaces[i];
            _tents[i].Visible = shown && camp;
            if (_tents[i].Visible)
            {
                Place(_tents[i], _tentCells[variant % _tentCells.Count], 0, Top(world, x + dx, y + dy));
            }
        }

        if (_fireCell is not null)
        {
            _fire ??= NewSprite("CampFire");
            _fire.Visible = shown && camp;
            if (_fire.Visible)
            {
                Place(_fire, _fireCell, CellAnimation.FrameAt(_fireCell, _clock), Top(world, x, y));
            }
        }
    }

    // A building of a camp burnt down leaves rubble on its tile (step 2, CUT-24: the fire of the razed huts moved here); fresh rubble burns,
    // then smoulders (VIS-06). The rubble stays while the camp is gone and nothing has been built on its tile.
    private void UpdateRubble(GameWorld world)
    {
        foreach (CampaignEvent e in world.CampaignEvents)
        {
            if (e.Sequence > _lastCampaign && e.Kind == CampaignEventKind.HutBurned && e.Tile >= 0 && _rubbleCell is not null && !_rubble.ContainsKey(e.Tile))
            {
                Sprite2D sprite = NewSprite("HutRubble");
                Vector2 at = Top(world, e.Tile % world.Size, e.Tile / world.Size);
                Place(sprite, _rubbleCell, 0, at);
                sprite.Visible = true;
                _rubble[e.Tile] = new Ruin(e.Settlement, e.Tick, at, sprite);
            }
        }

        _lastCampaign = world.LastCampaignEventSequence;
        foreach (int tile in _rubble.Keys.ToArray())
        {
            Ruin ruin = _rubble[tile];
            bool burnt = StrategicSettlements.TryGet(world, ruin.Settlement, out SettlementRecord camp) && camp.State == SettlementState.Destroyed;
            if (!burnt || world.Tiles.IsOccupied(tile % world.Size, tile / world.Size))
            {
                ruin.Free();
                _rubble.Remove(tile);
                continue;
            }

            ShowFire(ruin, RuinFire.StageAt(ruin.Tick, _sim!.Tick, _sim.Calendar.TicksPerDay));
        }
    }

    // The flame over burning rubble and the smoke over burning and smouldering rubble; made when first needed, freed when cold.
    private void ShowFire(Ruin ruin, RuinStage stage)
    {
        ruin.Stage = stage;
        if (stage == RuinStage.Burning && _fireCell is not null)
        {
            ruin.Flame ??= NewSprite("RuinFlame");
            ruin.Flame.Visible = true;
            Place(ruin.Flame, _fireCell, CellAnimation.FrameAt(_fireCell, _clock + ruin.Settlement), ruin.At);
        }
        else if (ruin.Flame is not null)
        {
            ruin.Flame.QueueFree();
            ruin.Flame = null;
        }

        if (stage == RuinStage.Cold)
        {
            ruin.Smoke?.QueueFree();
            ruin.Smoke = null;
            return;
        }

        if (ruin.Smoke is null)
        {
            ruin.Smoke = new CpuParticles2D
            {
                Name = "RuinSmoke", ZIndex = 2, Amount = 14, Lifetime = 2.6, Preprocess = 1.0, Position = ruin.At + new Vector2(0, -10),
                Direction = new Vector2(0.15f, -1), Spread = 14f, Gravity = new Vector2(3f, -6f), InitialVelocityMin = 6f, InitialVelocityMax = 11f,
                ScaleAmountMin = 2f, ScaleAmountMax = 4f, EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere, EmissionSphereRadius = 4f,
            };
            AddChild(ruin.Smoke);
        }

        // Burning: thick and dark; smouldering: half as much, pale and thin.
        // Written only when it changes: Godot's CpuParticles2D.Amount setter reallocates and restarts the particles, so setting it every frame
        // would wipe the smoke before it could rise.
        bool burning = stage == RuinStage.Burning;
        int amount = burning ? 14 : 6;
        if (ruin.Smoke.Amount != amount)
        {
            ruin.Smoke.Amount = amount;
        }

        Color color = burning ? new Color(0.22f, 0.2f, 0.19f, 0.55f) : new Color(0.55f, 0.55f, 0.55f, 0.3f);
        if (ruin.Smoke.Color != color)
        {
            ruin.Smoke.Color = color;
        }

        if (!ruin.Smoke.Emitting)
        {
            ruin.Smoke.Emitting = true;
        }
    }

    private Vector2 Top(GameWorld world, int x, int y) =>
        BuildingGeometry.TileTop(_art!, world, Math.Clamp(x, 0, world.Size - 1), Math.Clamp(y, 0, world.Size - 1));

    private Sprite2D NewSprite(string name)
    {
        var sprite = new Sprite2D
        {
            Name = name,
            Texture = _atlas,
            Centered = false,
            RegionEnabled = true,
            TextureFilter = TextureFilterEnum.Nearest,
            Visible = false,
        };
        AddChild(sprite);
        return sprite;
    }

    private static void Place(Sprite2D sprite, AtlasCell cell, int frame, Vector2 at)
    {
        sprite.RegionRect = CellAnimation.FrameRegion(cell, frame);
        sprite.Position = at;
        sprite.Offset = -new Vector2(cell.Origin.X, cell.Origin.Y);
    }

    // The rubble of one burnt building: its camp, when it burnt, where it lies, and its flame and smoke while it burns.
    private sealed class Ruin(int settlement, long tick, Vector2 at, Sprite2D rubble)
    {
        public int Settlement { get; } = settlement;

        public long Tick { get; } = tick;

        public Vector2 At { get; } = at;

        public Sprite2D Rubble { get; } = rubble;

        public RuinStage Stage { get; set; } = RuinStage.Burning;

        public Sprite2D? Flame { get; set; }

        public CpuParticles2D? Smoke { get; set; }

        public void Free()
        {
            foreach (Node node in new Node?[] { Rubble, Flame, Smoke }.OfType<Node>())
            {
                if (IsInstanceValid(node))
                {
                    node.QueueFree();
                }
            }
        }
    }

    /// <summary>The art ids the layer draws (ArtGen's <c>CampaignArt</c> cells in the objects atlas).</summary>
    public static class ArtIds
    {
        public const string TentPrefix = "camp_tent_v";
        public const string Fire = "camp_fire";
        public const string Banner = "war_banner";
        public const string Rubble = "hut_rubble";
        public const string TributeBanner = "tribute_banner";
    }
}
