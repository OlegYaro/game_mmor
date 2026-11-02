using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Fog;
using Core.Geometry;
using Core.Heroes;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Godot;

namespace Game.World;

/// <summary>
/// The residents of the settlement standing on the map (FR-NPC-01), drawn under <see cref="WorldView.ObjectsRoot"/> so they are
/// y-sorted with the chunk objects and the hero. Reads Core state only: once per Core tick every resident sprite starts from
/// where it is drawn and moves over the tick duration to where the resident will be on the next tick
/// (<see cref="WalkPreview.TryNextPosition"/>; its Core position when it stands), lifted by the height of its tile (the same
/// maths as <see cref="EntityLayer"/>, see <see cref="EntityMotion"/>). The sprite is chosen by the profession
/// (<c>resident_{profession}</c> in the objects atlas; specialists share <c>resident_specialist</c>, everything else
/// <c>resident_unemployed</c>). Residents on tiles of unknown fog are not shown, like objects there. A resident that carries
/// something (<see cref="ResidentJob.IsCarrying"/>) shows a small load icon over its head: <c>carry_{item}</c>, or the
/// bundle <see cref="CarryBundleId"/> for an item without an icon (view only, 23.10.2026).
/// </summary>
/// <remarks>
/// Animation (ADR 0010): a walking resident plays <c>{set}_walk_{dir}</c>, one working next to its target (job phase
/// <see cref="JobPhase.Working"/>) plays <c>{set}_work_{dir}</c> facing the target, anyone else shows frame 0 of the walk cell
/// it faces. The direction comes from the move between the last two sampled positions (the mover's current step when that is
/// zero). A worker whose set has a cell for its job (<c>{set}_{job}_{dir}</c>, job names of <see cref="JobKinds.Names"/>: chop,
/// quarry, farm, forage, plant, craft, mine, train) plays that one instead of the generic work cell. A soldier drilling at its
/// garrison (<see cref="JobKind.Train"/>) faces away from the building (a guard cuts at the straw dummy of its train cell,
/// which then stands outside); an archer of a tower's crew stands on the tower's deck (ADR 0010, «Стены, ворота, башня»:
/// <see cref="TryTowerPost"/>, view only while the Core keeps it on its drill tile next to the tower). Craft and mine workers are
/// hidden while they work (they are inside the building); a farmer working a field walks between the cells of the field
/// (<see cref="FieldWalkTicks"/> per move, the cell chosen by a hash of the resident and its work cycle), purely visual. The walk cycle runs at the resident pace (<see cref="CellAnimation.WalkSpeedScale"/>) and turning keeps it going. Each pooled sprite has its own <see cref="AtlasTexture"/> whose region moves; nothing is allocated per frame.
/// </remarks>
/// <remarks>
/// The living world (ADR 0018): a standing resident breathes (<c>{set}_idle_{dir}</c>), every loop starts at its own phase and
/// runs at its own tempo (<see cref="LifeMath"/>), each resident stands at its own spot of the tile (a ring when more than three
/// crowd on one) and has one of three looks (<see cref="CreatureLook"/>). A loaded resident walks with the load in its arms
/// (<c>_carry</c>, the item sprite at the chest or on the shoulder; over the head at the farthest zoom), one running to shelter
/// panics (<c>_panic</c>), one waiting for work by a campfire sits there (<c>_sit</c>), one near the walking hero bows once in a
/// while (<c>_bow</c>), the hero's followers stand facing where the hero faces, everyone cheers (<c>_cheer</c>) at a victory
/// or a new era and the ones near a finished building at it, a fighter strikes (<c>_strike</c>), a hit flashes red and knocks
/// the sprite back, and a killed resident falls (<see cref="Bodies"/>). Shadows under the feet come from <see cref="CreatureShadows"/>.
/// </remarks>
/// <remarks>
/// Sprites are pooled: a slot is created the first time a resident is seen, hidden and kept for the next newcomer when the
/// resident leaves, and nothing is allocated per frame. The layer follows the one simulation it was bound to; the owner calls
/// <see cref="Unbind"/> and <see cref="Bind"/> when the simulation is replaced.
/// </remarks>
public partial class ResidentLayer : Node2D
{
    /// <summary>Prefix of the art id of a profession sprite.</summary>
    public const string ArtPrefix = "resident_";

    /// <summary>Art id shared by all specialist professions without a sprite of their own.</summary>
    public const string SpecialistArtId = "resident_specialist";

    /// <summary>Art id of residents without a profession (or one without a sprite).</summary>
    public const string UnemployedArtId = "resident_unemployed";

    /// <summary>Art id suffix of the walking cells of a set (<c>{set}_walk_{se|sw|ne|nw}</c>; frame 0 is the standing pose).</summary>
    public const string WalkSuffix = "_walk";

    /// <summary>Art id suffix of the working cells of a set (<c>{set}_work_{se|sw|ne|nw}</c>).</summary>
    public const string WorkSuffix = "_work";

    /// <summary>Core ticks a farmer takes to walk to the next cell of its field (visual only).</summary>
    public const int FieldWalkTicks = 6;

    /// <summary>Widest clickable part of a resident sprite, in pixels.</summary>
    public const float HitWidth = 16f;

    /// <summary>Art id prefix of the load icon of an item (<c>carry_{item id}</c>) over a carrying resident.</summary>
    public const string CarryPrefix = "carry_";

    /// <summary>Art id of the generic load icon (a bundle), shown for an item without an icon of its own.</summary>
    public const string CarryBundleId = "carry_bundle";

    /// <summary>
    /// Pixels from the feet up to the load icon's origin (its bottom row): just above the head of the resident cells, whose
    /// head top lies 22 pixels above the origin.
    /// </summary>
    public const float CarryRise = 23f;

    /// <summary>Art id suffixes of the living-world cells of a set (ADR 0018): <c>{set}{suffix}_{dir}</c>.</summary>
    public const string IdleSuffix = "_idle";

    /// <summary>Walking with a load in the arms.</summary>
    public const string CarrySuffix = "_carry";

    /// <summary>Sitting by the campfire.</summary>
    public const string SitSuffix = "_sit";

    /// <summary>Cheering.</summary>
    public const string CheerSuffix = "_cheer";

    /// <summary>Running to shelter in the alarm.</summary>
    public const string PanicSuffix = "_panic";

    /// <summary>Bowing to the hero (one-shot).</summary>
    public const string BowSuffix = "_bow";

    /// <summary>Fighting.</summary>
    public const string StrikeSuffix = "_strike";

    /// <summary>Falling dead (one-shot).</summary>
    public const string DeathSuffix = "_death";

    /// <summary>Seconds everyone cheers at a victory or a new era.</summary>
    public const double CheerSeconds = 3.5;

    /// <summary>Seconds the residents near a finished building cheer.</summary>
    public const double BuildingCheerSeconds = 2.0;

    /// <summary>Tiles (Chebyshev) from a finished building within which the residents cheer.</summary>
    public const int BuildingCheerRange = 6;

    /// <summary>Camera zoom at or below which a load is shown over the head again (the arms are too small to read).</summary>
    public const float FarZoom = 0.5f;

    /// <summary>Pixels from the feet up to the bottom of a load carried in the arms (at the chest).</summary>
    public const float HandsRise = 7f;

    /// <summary>Pixels from the feet up to the bottom of a load on the shoulder, and how far right of the body it sits.</summary>
    public static readonly Vector2 ShoulderLoad = new(4f, -14f);

    /// <summary>Items carried on the shoulder (logs, planks, sheaves, sacks); the rest is held at the chest.</summary>
    public static readonly IReadOnlySet<string> ShoulderItems = new HashSet<string>(StringComparer.Ordinal) { "wood", "lumber", "wheat", "flour" };

    /// <summary>Building id of a campfire (where idle residents sit).</summary>
    public const string CampfireId = "campfire";

    // How fast a resident's spot follows its target (per second): a step to a new spot takes about a quarter second.
    private const float SpotEase = 8f;

    private const int RingPoints = 16;
    private const float RingRadiusX = IsoProjection.HalfWidth * 0.55f;
    private const float RingRadiusY = IsoProjection.HalfHeight * 0.55f;

    private static readonly Vector2[] _ring = BuildRing();
    private static readonly Color _ringColor = new(1f, 0.9f, 0.35f, 0.95f);

    private readonly Dictionary<EntityId, Slot> _slots = [];
    private readonly Stack<Slot> _free = new();
    private readonly List<EntityId> _gone = [];
    private readonly Dictionary<int, AnimSet> _frames = [];
    private readonly Dictionary<int, AtlasCell> _carryCells = [];
    private readonly HashSet<int> _shoulderItems = [];
    private readonly Dictionary<int, int> _tileCount = [];
    private readonly Dictionary<int, int> _tileRank = [];
    private readonly List<(int X, int Y)> _campfires = [];
    private readonly List<LifeEvent> _events = [];
    private readonly HashSet<EntityId> _killed = [];
    private readonly LifeEvents _lifeEvents = new();
    private AtlasCell? _carryBundle;
    private Texture2D? _carryAtlas;
    private double _clock;
    private double _delta;
    private AnimSet? _unemployed;
    private Texture2D? _atlas;
    private Simulation? _sim;
    private WorldArt? _art;
    private long _sampledTick = -1;
    private long _stamp;
    private double _sinceTick;
    private EntityId _selected;

    /// <summary>Seconds one Core tick lasts at the current game speed (the host knows the speed); null means 1/10 s.</summary>
    public Func<double>? TickSeconds { get; set; }

    /// <summary>The direction the hero faces (its followers stand facing the same way), or null without a hero shown.</summary>
    public Func<Facing?>? HeroFacing { get; set; }

    /// <summary>Where the falls of killed residents are played (ADR 0018), or null.</summary>
    public Bodies? Bodies { get; set; }

    /// <summary>Number of residents shown.</summary>
    public int Count => _slots.Count;

    /// <summary>Number of pooled sprites, shown or waiting for a newcomer.</summary>
    public int PoolSize => _slots.Count + _free.Count;

    /// <summary>True while the layer follows a simulation.</summary>
    public bool IsBound => _sim is not null;

    /// <summary>The resident that gets a ring under its feet, or <see cref="EntityId.None"/>.</summary>
    public EntityId Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            foreach (Slot slot in _slots.Values)
            {
                slot.Ring.Visible = slot.Entity == _selected;
            }
        }
    }

    public override void _Ready() => YSortEnabled = true;

    /// <summary>Starts showing the residents of <paramref name="simulation"/>; replaces any earlier binding.</summary>
    public void Bind(Simulation simulation, WorldArt art)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        ArgumentNullException.ThrowIfNull(art);
        Unbind();
        if (!BuildFrames(simulation.Content, art))
        {
            return;
        }

        _sim = simulation;
        _art = art;
        Sync();
    }

    /// <summary>Removes every sprite and forgets the simulation.</summary>
    public void Unbind()
    {
        foreach (Slot slot in _slots.Values)
        {
            Discard(slot);
        }

        while (_free.Count > 0)
        {
            Discard(_free.Pop());
        }

        _slots.Clear();
        _frames.Clear();
        _carryCells.Clear();
        _shoulderItems.Clear();
        _carryBundle = null;
        _carryAtlas = null;
        _unemployed = null;
        _atlas = null;
        _sim = null;
        _art = null;
        _sampledTick = -1;
    }

    /// <summary>Samples the residents now and shows them exactly there, without interpolation (after binding, tests).</summary>
    public void Sync()
    {
        if (_sim is null)
        {
            return;
        }

        Sample();
        foreach (Slot slot in _slots.Values)
        {
            slot.Prev = slot.Cur = slot.Sampled;
            slot.PrevLift = slot.CurLift = slot.SampledLift;
            slot.PrevRaise = slot.CurRaise = slot.SampledRaise;
            Apply(slot, 1f);
        }

        _sinceTick = double.MaxValue;
    }

    public override void _Process(double delta)
    {
        if (_sim is null)
        {
            return;
        }

        if (_sim.Tick != _sampledTick)
        {
            Sample();
            _sinceTick = 0;
        }
        else
        {
            _sinceTick += delta;
        }

        _clock += delta;
        _delta = delta;
        double tickSeconds = Math.Max(TickSeconds?.Invoke() ?? EntityMotion.FallbackTickSeconds, 0.001);
        float alpha = (float)Math.Clamp(_sinceTick / tickSeconds, 0.0, 1.0);
        bool far = IsInsideTree() && GetViewport()?.GetCamera2D() is { } camera && camera.Zoom.X <= FarZoom;
        foreach (Slot slot in _slots.Values)
        {
            slot.Far = far;
            Apply(slot, alpha);
            slot.Player.SpeedScale = slot.Walking && slot.Player.Cell is { } cell
                ? CellAnimation.WalkSpeedScale(cell, slot.Pace.StepTicks, slot.Pace.Rate, tickSeconds)
                : slot.Tempo;
            slot.Player.Advance(delta);
        }
    }

    /// <summary>The sprite of a shown resident, or null.</summary>
    public Sprite2D? SpriteOf(EntityId resident) => _slots.TryGetValue(resident, out Slot? slot) ? slot.Sprite : null;

    /// <summary>The y-sorted node of a shown resident (its position is the ground point under the feet), or null.</summary>
    public Node2D? NodeOf(EntityId resident) => _slots.TryGetValue(resident, out Slot? slot) ? slot.Root : null;

    /// <summary>The art id of the sprite a shown resident has, or null when it is not shown.</summary>
    public string? ArtIdOf(EntityId resident) => _slots.TryGetValue(resident, out Slot? slot) ? slot.Set.ArtId : null;

    /// <summary>The animated cell a shown resident plays (a walk or work cell of its set), or null when it is not shown.</summary>
    public AtlasCell? CellOf(EntityId resident) => _slots.TryGetValue(resident, out Slot? slot) ? slot.Player.Cell : null;

    /// <summary>Speed scale of a shown resident's animation clock (1 when it is not shown or not walking).</summary>
    public double AnimationScaleOf(EntityId resident) => _slots.TryGetValue(resident, out Slot? slot) ? slot.Player.SpeedScale : 1.0;

    /// <summary>The frame of <see cref="CellOf"/> a shown resident shows (0 when it is not shown).</summary>
    public int FrameOf(EntityId resident) => _slots.TryGetValue(resident, out Slot? slot) ? slot.Player.Frame : 0;

    /// <summary>
    /// The art id of the load icon over a shown resident (<c>carry_{item}</c> or <see cref="CarryBundleId"/>), or null when it
    /// carries nothing, is not shown or the art has no load icons.
    /// </summary>
    public string? CarryIconOf(EntityId resident) =>
        _slots.TryGetValue(resident, out Slot? slot) && slot.Carry.Visible ? slot.CarryCell?.Id : null;

    /// <summary>The load icon sprite over a shown resident (hidden while it carries nothing), or null.</summary>
    public Sprite2D? CarrySpriteOf(EntityId resident) => _slots.TryGetValue(resident, out Slot? slot) ? slot.Carry : null;

    /// <summary>The offset of a shown resident's sprite from its tile point: its own spot in the tile (ADR 0018), or zero.</summary>
    public Vector2 SpotOf(EntityId resident) => _slots.TryGetValue(resident, out Slot? slot) ? slot.Spot : Vector2.Zero;

    /// <summary>The look variant of a shown resident (0 to <see cref="LifeMath.Variants"/> − 1), or -1.</summary>
    public int VariantOf(EntityId resident) => _slots.TryGetValue(resident, out Slot? slot) ? slot.Variant : -1;

    /// <summary>Every shown resident cheers for <paramref name="seconds"/> (a victory, a new era; the review shots call it too).</summary>
    public void Celebrate(double seconds)
    {
        foreach (Slot slot in _slots.Values)
        {
            slot.CheerUntil = _clock + seconds;
        }

        // The poses are picked once per tick: pick them again now, so the cheer starts at once.
        _sampledTick = -1;
    }

    /// <summary>The drawn feet of every shown resident (for the shadows under them).</summary>
    public void CollectFeet(List<Vector2> feet)
    {
        ArgumentNullException.ThrowIfNull(feet);
        foreach (Slot slot in _slots.Values)
        {
            if (slot.Root.Visible)
            {
                feet.Add(slot.Root.Position + slot.Sprite.Position);
            }
        }
    }

    /// <summary>The visible selection ring under a shown resident, or null.</summary>
    public Node2D? RingOf(EntityId resident) => _slots.TryGetValue(resident, out Slot? slot) ? slot.Ring : null;

    /// <summary>
    /// The shown resident whose clickable part covers the world point (the one standing in front when several overlap). False
    /// when there is none. <paramref name="world"/> is in the coordinates of <see cref="WorldView.ObjectsRoot"/>. The clickable
    /// part is the lower two thirds of the sprite, at most <see cref="HitWidth"/> pixels wide around its centre, so a click on
    /// a tree or a rock next to a resident (or on the empty corners of the sprite) is not taken for the resident.
    /// </summary>
    public bool TryPick(Vector2 world, out EntityId resident) => TryPick(world, out resident, out _);

    /// <summary>Same as <see cref="TryPick(Vector2, out EntityId)"/>; also gives the y of the resident's feet (its depth for y-sorting).</summary>
    public bool TryPick(Vector2 world, out EntityId resident, out float footY)
    {
        resident = EntityId.None;
        footY = float.MinValue;
        foreach (Slot slot in _slots.Values)
        {
            if (slot.Hidden)
            {
                continue;
            }

            Vector2 size = slot.Player.Texture.Region.Size;
            Vector2 topLeft = slot.Root.Position + slot.Sprite.Position + slot.Sprite.Offset;
            float width = Math.Min(size.X, HitWidth);
            var hit = new Rect2(topLeft + new Vector2((size.X - width) / 2, size.Y / 3), new Vector2(width, size.Y * 2 / 3));
            if (hit.HasPoint(world) && slot.Root.Position.Y > footY)
            {
                footY = slot.Root.Position.Y;
                resident = slot.Entity;
            }
        }

        return resident != EntityId.None;
    }

    // One animation set per art id; professions map onto them. False when the unemployed set (the fallback) cannot be built.
    private bool BuildFrames(ContentCatalog content, WorldArt art)
    {
        var byArt = new Dictionary<string, AnimSet>();
        if (!TrySet(art, UnemployedArtId, byArt, out AnimSet? fallback))
        {
            GD.PushError($"The art table lacks the '{UnemployedArtId}_walk_*' or '_work_*' cells; residents are not drawn.");
            return false;
        }

        _atlas = CellAnimation.LoadAtlas(art.Table, fallback.Walk[0].Atlas);
        if (_atlas is null)
        {
            return false;
        }

        _unemployed = fallback;

        // Load icons live in the object atlas (the bundle's); a missing bundle only means no loads are drawn.
        if (art.Table.TryGet(CarryBundleId, out AtlasCell bundle) && CellAnimation.LoadAtlas(art.Table, bundle.Atlas) is { } carryAtlas)
        {
            _carryBundle = bundle;
            _carryAtlas = carryAtlas;
            foreach (ItemDef item in content.Items)
            {
                if (content.TryGetId(item.Id, out DefId id) && art.Table.TryGet(CarryPrefix + item.Id, out AtlasCell icon) && icon.Atlas == bundle.Atlas)
                {
                    _carryCells[id.Value] = icon;
                    if (ShoulderItems.Contains(item.Id))
                    {
                        _shoulderItems.Add(id.Value);
                    }
                }
            }
        }

        foreach (ProfessionDef profession in content.Professions)
        {
            string shared = profession.Kind == "specialist" ? SpecialistArtId : UnemployedArtId;
            if (content.TryGetId(profession.Id, out DefId id)
                && (TrySet(art, ArtPrefix + profession.Id, byArt, out AnimSet? set) || TrySet(art, shared, byArt, out set)))
            {
                _frames[id.Value] = set;
            }
        }

        return true;
    }

    private static bool TrySet(WorldArt art, string artId, Dictionary<string, AnimSet> cache, out AnimSet set)
    {
        if (!cache.TryGetValue(artId, out set!))
        {
            var walk = new AtlasCell[CellAnimation.FacingCount];
            var work = new AtlasCell[CellAnimation.FacingCount];
            if (!CellAnimation.TryGetFacingCells(art.Table, artId + WalkSuffix, walk) || !CellAnimation.TryGetFacingCells(art.Table, artId + WorkSuffix, work))
            {
                return false;
            }

            var jobs = new AtlasCell[JobKinds.Count + 1][];
            foreach (JobKind kind in JobKinds.WorkTypes)
            {
                var cells = new AtlasCell[CellAnimation.FacingCount];
                if (CellAnimation.TryGetFacingCells(art.Table, $"{artId}_{JobKinds.NameOf(kind)}", cells))
                {
                    jobs[(int)kind] = cells;
                }
            }

            set = new AnimSet(artId, walk, work, jobs)
            {
                Idle = Optional(art, artId + IdleSuffix),
                Carry = Optional(art, artId + CarrySuffix),
                Sit = Optional(art, artId + SitSuffix),
                Cheer = Optional(art, artId + CheerSuffix),
                Panic = Optional(art, artId + PanicSuffix),
                Bow = Optional(art, artId + BowSuffix),
                Strike = Optional(art, artId + StrikeSuffix),
                Death = Optional(art, artId + DeathSuffix),
            };
            cache[artId] = set;
        }

        return true;
    }

    /// <summary>The four facing cells <c>{prefix}_{dir}</c> when the art has them, else null.</summary>
    internal static AtlasCell[]? Optional(WorldArt art, string prefix)
    {
        var cells = new AtlasCell[CellAnimation.FacingCount];
        return CellAnimation.TryGetFacingCells(art.Table, prefix, cells) ? cells : null;
    }

    // Reads every resident's position at the current tick into the "current" values; adds, updates and recycles slots.
    private void Sample()
    {
        if (_sim?.World is not { } world || _art is null)
        {
            return;
        }

        _sampledTick = _sim.Tick;
        _stamp++;
        ReadEvents(_sim);
        CountTiles(world);
        FindCampfires(_sim, world);
        ReadOnlySpan<EntityId> entities = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < entities.Length; i++)
        {
            // A resident in a shelter (alarm, M4) is off the map.
            if (!_sim.Positions.TryGet(entities[i], out Core.Entities.Position position)
                || world.Fog.GetState(position.TileX, position.TileY) == FogState.Unknown || residents[i].State == ResidentState.Sheltered)
            {
                continue;
            }

            if (!_slots.TryGetValue(entities[i], out Slot? slot))
            {
                slot = Acquire(entities[i]);
                slot.Fresh = true;
            }

            slot.Stamp = _stamp;
            Vector2 ground = EntityMotion.GroundPoint(position);
            float lift = EntityMotion.Lift(world, _art, position.TileX, position.TileY);
            slot.Sampled = ground;
            slot.SampledLift = lift;

            // Start from where the sprite is drawn now (a jump starts at the Core position) and head for the next tick's position.
            float raise = EntityMotion.SiegeRaise(world, position.TileX, position.TileY);
            slot.SampledRaise = raise;
            float drawnBias = EntityMotion.SortBias(slot.DrawnRaise);
            Vector2 drawn = slot.Root.Position - new Vector2(0, drawnBias);
            bool snap = slot.Fresh || !slot.Root.Visible || drawn.DistanceTo(ground) > EntityMotion.SnapDistancePixels;
            slot.Prev = snap ? ground : drawn;
            slot.PrevLift = snap ? lift : -slot.Sprite.Position.Y - drawnBias;
            slot.PrevRaise = snap ? raise : slot.DrawnRaise;
            if (WalkPreview.TryNextPosition(_sim, entities[i], out Core.Entities.Position next))
            {
                slot.Cur = EntityMotion.GroundPoint(next);
                slot.CurLift = EntityMotion.Lift(world, _art, next.TileX, next.TileY);
                slot.CurRaise = EntityMotion.SiegeRaise(world, next.TileX, next.TileY);
            }
            else
            {
                slot.Cur = ground;
                slot.CurLift = lift;
                slot.CurRaise = raise;
            }

            if (TryTowerPost(_sim, world, entities[i], position, out int postX, out int postY))
            {
                // On the deck: the post tile's centre, lifted by the deck (EntityMotion.SiegeRaise of a tower tile).
                var post = new Core.Entities.Position((postX * Core.Entities.Position.UnitsPerTile) + (Core.Entities.Position.UnitsPerTile / 2),
                    (postY * Core.Entities.Position.UnitsPerTile) + (Core.Entities.Position.UnitsPerTile / 2));
                Vector2 deck = EntityMotion.GroundPoint(post);
                float deckLift = EntityMotion.Lift(world, _art, postX, postY);
                float deckRaise = EntityMotion.SiegeRaise(world, postX, postY);
                bool jump = slot.Fresh || slot.PostTile != (postY * world.Size) + postX;
                slot.Prev = jump ? deck : slot.Prev;
                slot.PrevLift = jump ? deckLift : slot.PrevLift;
                slot.PrevRaise = jump ? deckRaise : slot.PrevRaise;
                slot.Cur = slot.Sampled = deck;
                slot.CurLift = slot.SampledLift = deckLift;
                slot.CurRaise = slot.SampledRaise = deckRaise;
                slot.PostTile = (postY * world.Size) + postX;
            }
            else
            {
                slot.PostTile = -1;
            }

            slot.Set = _frames.GetValueOrDefault(residents[i].Profession.Value) ?? _unemployed!;
            slot.State = residents[i].State;
            int tile = (position.TileY * world.Size) + position.TileX;
            int rank = _tileRank.GetValueOrDefault(tile);
            _tileRank[tile] = rank + 1;
            (float sx, float sy) = LifeMath.Place(entities[i].Index, rank, _tileCount.GetValueOrDefault(tile));
            slot.SpotTarget = new Vector2(sx, sy);
            ReadHit(world, slot);
            UpdatePose(_sim, world, _art, slot, position, slot.Fresh);
            UpdateCarry(world, slot);
            if (slot.Fresh)
            {
                slot.Spot = slot.SpotTarget;
            }

            slot.Fresh = false;
        }

        StartFalls();
        Recycle();
    }

    // The events of this tick: cheers and the residents killed (their falls start before their slots are recycled).
    private void ReadEvents(Simulation sim)
    {
        _events.Clear();
        _killed.Clear();
        _lifeEvents.Collect(sim, _events);
        foreach (LifeEvent e in _events)
        {
            switch (e.Kind)
            {
                case LifeEventKind.Killed:
                    _killed.Add(e.Subject);
                    break;
                case LifeEventKind.Victory or LifeEventKind.EraReached:
                    Celebrate(CheerSeconds);
                    break;
                case LifeEventKind.BuildingDone:
                    foreach (Slot slot in _slots.Values)
                    {
                        if (LifeMath.Chebyshev(slot.LastPosition.TileX, slot.LastPosition.TileY, e.X, e.Y) <= BuildingCheerRange)
                        {
                            slot.CheerUntil = _clock + BuildingCheerSeconds;
                        }
                    }

                    break;
            }
        }
    }

    // A killed resident falls where it was drawn last.
    private void StartFalls()
    {
        if (Bodies is null || _atlas is null)
        {
            return;
        }

        foreach (EntityId entity in _killed)
        {
            if (_slots.TryGetValue(entity, out Slot? slot) && slot.Set.Death is { } death && slot.Root.Visible)
            {
                Bodies.Start(death[(int)slot.Facing], _atlas, slot.Root.Position, slot.Sprite.Position, slot.Sprite.Material, Colors.White);
                slot.Root.Visible = false;
            }
        }
    }

    // How many shown residents stand on each tile (a crowd stands in a ring); the ranks restart.
    private void CountTiles(GameWorld world)
    {
        _tileCount.Clear();
        _tileRank.Clear();
        ReadOnlySpan<EntityId> entities = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < entities.Length; i++)
        {
            if (residents[i].State != ResidentState.Sheltered && _sim!.Positions.TryGet(entities[i], out Core.Entities.Position p))
            {
                int tile = (p.TileY * world.Size) + p.TileX;
                _tileCount[tile] = _tileCount.GetValueOrDefault(tile) + 1;
            }
        }
    }

    // The footprint centres of the burning campfires of the player's settlement.
    private void FindCampfires(Simulation sim, GameWorld world)
    {
        _campfires.Clear();
        ReadOnlySpan<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < buildings.Length; i++)
        {
            Building b = buildings[i];
            if (b.State == BuildingState.Active && b.Settlement == Building.PlayerSettlement && Construction.DefOf(sim.Content, b).Id == CampfireId)
            {
                (int w, int h) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
                _campfires.Add((b.X + (w / 2), b.Y + (h / 2)));
            }
        }
    }

    // A hit since the last sample (the fighter's last damage tick moved on): the flash and the knock away from what it fights.
    private void ReadHit(GameWorld world, Slot slot)
    {
        if (!world.Combatants.TryGet(slot.Entity, out Combatant combatant))
        {
            slot.LastDamage = Combatant.NeverDamaged;
            return;
        }

        if (!slot.Fresh && combatant.LastDamageTick > slot.LastDamage)
        {
            slot.HitAt = _clock;
            Vector2 away = -CreatureLook.DirectionOf(slot.Facing);
            if (combatant.Target != EntityId.None && _sim!.Positions.TryGet(combatant.Target, out Core.Entities.Position enemy))
            {
                Vector2 from = EntityMotion.GroundPoint(enemy);
                Vector2 delta = slot.Sampled - from;
                away = delta.LengthSquared() > 0.01f ? delta.Normalized() : away;
            }

            slot.KnockAway = away;
        }

        slot.LastDamage = combatant.LastDamageTick;
    }

    // Hides and pools the slots of residents that were not seen in the last sample (left, gone into the fog).
    private void Recycle()
    {
        _gone.Clear();
        foreach (KeyValuePair<EntityId, Slot> pair in _slots)
        {
            if (pair.Value.Stamp != _stamp)
            {
                _gone.Add(pair.Key);
            }
        }

        foreach (EntityId entity in _gone)
        {
            Slot slot = _slots[entity];
            _slots.Remove(entity);
            slot.Root.Visible = false;
            slot.Entity = EntityId.None;
            _free.Push(slot);
        }
    }

    private Slot Acquire(EntityId entity)
    {
        if (!_free.TryPop(out Slot? slot))
        {
            slot = new Slot { Player = new CellPlayer(_atlas!) };
            slot.Root = new Node2D { Name = "Resident", Visible = false };
            slot.Ring = new Ring { Name = "Ring", Visible = false };
            slot.Sprite = new Sprite2D { Name = "Sprite", Centered = false, Texture = slot.Player.Texture };
            slot.CarryTexture = new AtlasTexture { Atlas = _carryAtlas ?? _atlas };
            slot.Carry = new Sprite2D { Name = "Carry", Centered = false, Texture = slot.CarryTexture, Visible = false };
            slot.Root.AddChild(slot.Ring);
            slot.Root.AddChild(slot.Sprite);
            slot.Root.AddChild(slot.Carry);
            AddChild(slot.Root);
        }

        slot.Entity = entity;
        slot.Ring.Visible = entity == _selected;
        slot.Carry.Visible = false;
        slot.CarryCell = null;
        slot.Variant = LifeMath.Variant(entity.Index);
        slot.Sprite.Material = CreatureLook.MaterialOf(slot.Variant);
        slot.Tempo = LifeMath.Tempo(entity.Index);
        slot.HitAt = double.NegativeInfinity;
        slot.BowAt = double.NegativeInfinity;
        slot.LastBow = -1;
        slot.CheerUntil = 0;
        slot.Spot = Vector2.Zero;
        _slots[entity] = slot;
        return slot;
    }

    // Picks the cell for the sampled tick (ADR 0018): walking (with a load, in panic), working next to the job's target,
    // fighting, or standing: bowing to the hero, cheering, sitting by a campfire, or breathing.
    private void UpdatePose(Simulation sim, GameWorld world, WorldArt art, Slot slot, Core.Entities.Position position, bool fresh)
    {
        long dx = fresh ? 0 : position.X - slot.LastPosition.X;
        long dy = fresh ? 0 : position.Y - slot.LastPosition.Y;
        slot.LastPosition = position;
        if (fresh)
        {
            slot.Facing = Facing.SE;
        }

        EntityId entity = slot.Entity;
        AnimSet set = slot.Set;
        slot.Walking = false;
        slot.Hidden = false;
        slot.Bowing = false;
        if (!(world.Jobs.TryGet(entity, out ResidentJob running) && running.Kind == JobKind.Farm && running.Phase == JobPhase.Working))
        {
            slot.FarmBuilding = EntityId.None;
            slot.FarmMoving = false;
        }

        if (world.Movers.TryGet(entity, out Mover mover) && mover.NextTile >= 0)
        {
            slot.Walking = WalkPreview.TryGetPace(sim, entity, out slot.Pace);
            if (dx == 0 && dy == 0)
            {
                dx = (mover.NextTile % world.Size) - (mover.CurrentTile % world.Size);
                dy = (mover.NextTile / world.Size) - (mover.CurrentTile / world.Size);
            }

            slot.Facing = CellAnimation.FacingOf(dx, dy, slot.Facing);
            bool loaded = world.Jobs.TryGet(entity, out ResidentJob carrying) && carrying.IsCarrying;
            AtlasCell[] walk = slot.State == ResidentState.Sheltering && set.Panic is { } panic ? panic
                : loaded && set.Carry is { } carry ? carry
                : set.Walk;
            slot.Player.Play(walk[(int)slot.Facing], animate: true);
        }
        else if (world.Jobs.TryGet(entity, out ResidentJob job) && job.Phase == JobPhase.Working)
        {
            int target = job.TargetTile >= 0 ? job.TargetTile : job.GoalTile;
            if (job.Kind == JobKind.Train && TryAwayFrom(sim, world, job.Building, position.TileX, position.TileY, out long awayX, out long awayY))
            {
                slot.Facing = CellAnimation.FacingOf(awayX, awayY, slot.Facing);
            }
            else if (target >= 0)
            {
                slot.Facing = CellAnimation.FacingOf((target % world.Size) - position.TileX, (target / world.Size) - position.TileY, slot.Facing);
            }

            AtlasCell[] cells = (int)job.Kind < set.Jobs.Length && set.Jobs[(int)job.Kind] is { } own ? own : set.Work;
            slot.Hidden = job.Kind is JobKind.Craft or JobKind.Mine;
            bool moving = false;
            if (job.Kind == JobKind.Farm && TryFieldCell(sim, world, art, slot, job, out Vector2 from, out Vector2 to, out float fromLift, out float toLift, out moving))
            {
                // Visual only: walk to the next cell of the field, then hoe there.
                slot.Prev = from;
                slot.Cur = to;
                slot.PrevLift = fromLift;
                slot.CurLift = toLift;
            }

            AtlasCell work = (moving ? set.Walk : cells)[(int)slot.Facing];
            slot.Player.Play(work, animate: true, startSeconds: LifeMath.Phase(entity.Index, CellAnimation.LoopSeconds(work)));
        }
        else if (set.Strike is { } strike && TryFoe(world, entity, position, out long foeX, out long foeY))
        {
            slot.Facing = CellAnimation.FacingOf(foeX, foeY, slot.Facing);
            AtlasCell cell = strike[(int)slot.Facing];
            slot.Player.Play(cell, animate: true, startSeconds: LifeMath.Phase(entity.Index, CellAnimation.LoopSeconds(cell)));
        }
        else
        {
            Stand(sim, world, slot, position);
        }

        AtlasCell shown = slot.Player.Cell!;
        slot.Sprite.Offset = -new Vector2(shown.Origin.X, shown.Origin.Y);
    }

    // A standing resident: bowing to the hero walking by (once in a while), cheering, sitting by a campfire while it waits for
    // work, a follower of the hero facing where the hero faces, or breathing.
    private void Stand(Simulation sim, GameWorld world, Slot slot, Core.Entities.Position position)
    {
        AnimSet set = slot.Set;
        int index = slot.Entity.Index;
        if (set.Bow is { } bow && slot.State == ResidentState.Idle && TryHeroWalking(sim, world, out Core.Entities.Position hero)
            && LifeMath.ShouldBow(_clock, slot.LastBow, LifeMath.Chebyshev(position.TileX, position.TileY, hero.TileX, hero.TileY)))
        {
            slot.LastBow = _clock;
            slot.BowAt = _clock;
            slot.Facing = CellAnimation.FacingOf(hero.TileX - position.TileX, hero.TileY - position.TileY, slot.Facing);
            slot.Player.Play(bow[(int)slot.Facing], animate: true, loop: false);
        }

        if (set.Bow is { } bowing && _clock - slot.BowAt < CellAnimation.LoopSeconds(bowing[0]) + 0.3)
        {
            slot.Bowing = true;
            if (!ReferenceEquals(slot.Player.Cell, bowing[(int)slot.Facing]))
            {
                slot.Player.Play(bowing[(int)slot.Facing], animate: true, loop: false);
            }

            return;
        }

        if (set.Cheer is { } cheer && _clock < slot.CheerUntil)
        {
            AtlasCell cell = cheer[(int)slot.Facing];
            slot.Player.Play(cell, animate: true, startSeconds: LifeMath.Phase(index, CellAnimation.LoopSeconds(cell)));
            return;
        }

        if (set.Sit is { } sit && slot.State == ResidentState.Idle && TryCampfire(position, out int fireX, out int fireY))
        {
            slot.Facing = CellAnimation.FacingOf(fireX - position.TileX, fireY - position.TileY, slot.Facing);
            AtlasCell cell = sit[(int)slot.Facing];
            slot.Player.Play(cell, animate: true, startSeconds: LifeMath.Phase(index, CellAnimation.LoopSeconds(cell)));
            return;
        }

        if (world.CombatOrders.TryGet(slot.Entity, out CombatOrder order) && order.Kind == CombatOrderKind.Follow && HeroFacing?.Invoke() is { } leader)
        {
            // In the hero's formation: everyone looks where the leader looks.
            slot.Facing = leader;
        }

        if (set.Idle is { } idle)
        {
            AtlasCell cell = idle[(int)slot.Facing];
            slot.Player.Play(cell, animate: true, startSeconds: LifeMath.Phase(index, CellAnimation.LoopSeconds(cell)));
        }
        else
        {
            slot.Player.Play(set.Walk[(int)slot.Facing], animate: false);
        }
    }

    // The hero's position while it walks (the residents near it bow); false when it stands or there is none.
    private static bool TryHeroWalking(Simulation sim, GameWorld world, out Core.Entities.Position hero)
    {
        hero = default;
        EntityId id = world.HeroEntity;
        return id != EntityId.None && world.Movers.TryGet(id, out Mover mover) && mover.NextTile >= 0 && sim.Positions.TryGet(id, out hero);
    }

    // The campfire within reach of a resident waiting for work (the nearest first in the list).
    private bool TryCampfire(Core.Entities.Position position, out int x, out int y)
    {
        foreach ((int fx, int fy) in _campfires)
        {
            int d = LifeMath.Chebyshev(position.TileX, position.TileY, fx, fy);
            if (d >= 1 && d <= LifeMath.CampfireRange)
            {
                (x, y) = (fx, fy);
                return true;
            }
        }

        x = y = -1;
        return false;
    }

    // The step towards the enemy a resident fights (a soldier, or anyone called to arms); false without one.
    private bool TryFoe(GameWorld world, EntityId entity, Core.Entities.Position position, out long dx, out long dy)
    {
        dx = dy = 0;
        if (!world.Combatants.TryGet(entity, out Combatant combatant) || combatant.Target == EntityId.None
            || !world.Combatants.Has(combatant.Target) || !_sim!.Positions.TryGet(combatant.Target, out Core.Entities.Position foe))
        {
            return false;
        }

        dx = foe.X - position.X;
        dy = foe.Y - position.Y;
        return true;
    }

    /// <summary>
    /// The tower tile a resident is drawn on although the Core keeps it next to the tower (view only, ADR 0010, «Стены, ворота,
    /// башня»): a member of a tower's crew drilling at its post (<see cref="JobKind.Train"/>, working) on a tile outside the
    /// footprint stands on the deck instead, the k-th member of the crew on the k-th tile, front tiles first. False for
    /// anyone else, also once the Core puts the archer on the tower itself.
    /// </summary>
    public static bool TryTowerPost(Simulation sim, GameWorld world, EntityId resident, Core.Entities.Position position, out int x, out int y)
    {
        x = y = -1;
        if (!world.Jobs.TryGet(resident, out ResidentJob job) || job.Kind != JobKind.Train || job.Phase != JobPhase.Working
            || !world.Buildings.TryGet(job.Building, out Building tower) || tower.State is not (BuildingState.Active or BuildingState.Upgrading))
        {
            return false;
        }

        BuildingDef def = Construction.DefOf(sim.Content, tower);
        if (def.Levels[0].Defense?.Kind != "tower")
        {
            return false;
        }

        (int width, int height) = Construction.FootprintOf(def, tower.Rotation);
        if (position.TileX >= tower.X && position.TileX < tower.X + width && position.TileY >= tower.Y && position.TileY < tower.Y + height)
        {
            return false;
        }

        IReadOnlyList<EntityId> crew = Core.Jobs.WorkCrews.Of(world, job.Building);
        int k = 0;
        while (k < crew.Count && crew[k] != resident)
        {
            k++;
        }

        // Front to back: the bottom corner tile first, then its two neighbours, then the back one (and so on for larger ones).
        int tiles = width * height;
        int index = (tiles - 1) - (k % tiles);
        int[] order = Enumerable.Range(0, tiles).OrderBy(t => ((t % width) + (t / width), t % width)).ToArray();
        x = tower.X + (order[index] % width);
        y = tower.Y + (order[index] / width);
        return true;
    }

    // The step from the nearest tile of `building`'s footprint to (x, y): a drilling soldier faces away from its building.
    private static bool TryAwayFrom(Simulation sim, GameWorld world, EntityId building, int x, int y, out long dx, out long dy)
    {
        dx = dy = 0;
        if (!world.Buildings.TryGet(building, out Building b))
        {
            return false;
        }

        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        dx = x - Math.Clamp(x, b.X, b.X + width - 1);
        dy = y - Math.Clamp(y, b.Y, b.Y + height - 1);
        return dx != 0 || dy != 0;
    }

    // The load icon over the head while the resident carries something (ResidentJob.IsCarrying): the item's own icon, else
    // the bundle; hidden with empty hands. Only the view: Core state is read, nothing else.
    private void UpdateCarry(GameWorld world, Slot slot)
    {
        AtlasCell? icon = world.Jobs.TryGet(slot.Entity, out ResidentJob job) && job.IsCarrying
            ? _carryCells.GetValueOrDefault(job.CarryItem.Value) ?? _carryBundle
            : null;
        slot.Carry.Visible = icon is not null;
        if (icon is not null && !ReferenceEquals(icon, slot.CarryCell))
        {
            slot.CarryTexture.Region = new Rect2(icon.Region.Position, icon.Region.Size);
            slot.Carry.Offset = -new Vector2(icon.Origin.X, icon.Origin.Y);
        }

        slot.CarryCell = icon;
        slot.Shoulder = icon is not null && _shoulderItems.Contains(job.CarryItem.Value);

        // Seen from behind, the load in the arms is hidden by the body: the sprite goes behind it.
        bool behind = slot.Facing is Facing.NE or Facing.NW && !slot.Shoulder;
        if (behind != (slot.Carry.GetIndex() < slot.Sprite.GetIndex()))
        {
            slot.Root.MoveChild(slot.Carry, behind ? slot.Sprite.GetIndex() : slot.Sprite.GetIndex() + 1);
        }
    }

    private void Apply(Slot slot, float alpha)
    {
        float lift = Mathf.Lerp(slot.PrevLift, slot.CurLift, alpha);

        // On a wall top the root sorts lower (in front of the wall sprite) and the sprites are lifted by the same amount back.
        slot.DrawnRaise = Mathf.Lerp(slot.PrevRaise, slot.CurRaise, alpha);
        float bias = EntityMotion.SortBias(slot.DrawnRaise);
        slot.Root.Position = slot.Prev.Lerp(slot.Cur, alpha) + new Vector2(0, bias);

        // Its own spot in the tile (none on a wall, a tower deck or a field it hoes), eased so a new spot is walked to; a hit
        // knocks it back a moment and flashes it red.
        Vector2 target = slot.DrawnRaise > 0f || slot.PostTile >= 0 || slot.FarmBuilding != EntityId.None ? Vector2.Zero : slot.SpotTarget;
        slot.Spot = slot.Spot.Lerp(target, Math.Min(1f, (float)_delta * SpotEase));
        double sinceHit = _clock - slot.HitAt;
        Vector2 offset = slot.Spot + CreatureLook.Knock(sinceHit, slot.KnockAway);
        slot.Sprite.Position = offset + new Vector2(0, -lift - bias);
        slot.Sprite.Modulate = CreatureLook.HitModulate(sinceHit, Colors.White);
        Vector2 load = slot.Far ? new Vector2(0, -CarryRise) : slot.Shoulder ? ShoulderLoad : new Vector2(0, -HandsRise);
        if (!slot.Far && slot.Facing is Facing.SW or Facing.NW)
        {
            load.X = -load.X;
        }

        slot.Carry.Position = slot.Sprite.Position + load;
        slot.Ring.Position = slot.Sprite.Position;
        slot.Root.Visible = !slot.Hidden;
    }

    // Visual wandering of a farmer over the cells of its field: the cell comes from a hash of the resident and its work cycle
    // (a new cycle is seen as WorkLeft going up), the move to it takes FieldWalkTicks. False when the job has no field.
    private static bool TryFieldCell(Simulation sim, GameWorld world, WorldArt art, Slot slot, ResidentJob job, out Vector2 from, out Vector2 to, out float fromLift, out float toLift, out bool moving)
    {
        from = to = default;
        fromLift = toLift = 0;
        moving = false;
        slot.FarmMoving = false;
        if (!world.Buildings.TryGet(job.Building, out Building field))
        {
            return false;
        }

        BuildingDef def = Construction.DefOf(sim.Content, field);
        if ((def.Id != "field" && def.Id != "wheat_field"))
        {
            return false;
        }

        (int width, int height) = Construction.FootprintOf(def, field.Rotation);
        if (slot.FarmBuilding != job.Building)
        {
            slot.FarmBuilding = job.Building;
            slot.FarmCycle = 0;
            slot.FarmTo = FieldCell(slot.Entity, 0, width, height, -1);
            slot.FarmFrom = slot.FarmTo;
            slot.FarmStartTick = sim.Tick - FieldWalkTicks;
        }
        else if (job.WorkLeft > slot.FarmLeft)
        {
            slot.FarmCycle++;
            slot.FarmFrom = slot.FarmTo;
            slot.FarmTo = FieldCell(slot.Entity, slot.FarmCycle, width, height, slot.FarmTo);
            slot.FarmStartTick = sim.Tick;
        }

        slot.FarmLeft = job.WorkLeft;
        long elapsed = Math.Max(0, sim.Tick - slot.FarmStartTick);
        Vector2 a = CellCentre(field, width, slot.FarmFrom);
        Vector2 b = CellCentre(field, width, slot.FarmTo);
        Vector2 now = a.Lerp(b, Math.Min(1f, (float)elapsed / FieldWalkTicks));
        Vector2 next = a.Lerp(b, Math.Min(1f, (float)(elapsed + 1) / FieldWalkTicks));
        from = TileToGround(now);
        to = TileToGround(next);
        fromLift = EntityMotion.Lift(world, art, (int)MathF.Floor(now.X), (int)MathF.Floor(now.Y));
        toLift = EntityMotion.Lift(world, art, (int)MathF.Floor(next.X), (int)MathF.Floor(next.Y));
        moving = elapsed < FieldWalkTicks && slot.FarmFrom != slot.FarmTo;
        slot.FarmMoving = moving;
        if (moving)
        {
            slot.Facing = CellAnimation.FacingOf((long)Math.Round((b.X - a.X) * 100), (long)Math.Round((b.Y - a.Y) * 100), slot.Facing);
        }

        return true;
    }

    private static int FieldCell(EntityId entity, int cycle, int width, int height, int avoid)
    {
        int count = Math.Max(1, width * height);
        uint hash = (uint)((entity.Index * 73856093) ^ (cycle * 19349663) ^ 0x2545F491);
        hash ^= hash >> 15;
        hash *= 2246822519u;
        hash ^= hash >> 13;
        int cell = (int)(hash % (uint)count);
        return cell == avoid && count > 1 ? (cell + 1) % count : cell;
    }

    private static Vector2 CellCentre(Building field, int width, int cell) => new(field.X + (cell % width) + 0.5f, field.Y + (cell / width) + 0.5f);

    private static Vector2 TileToGround(Vector2 tile) =>
        EntityMotion.GroundPoint(new Core.Entities.Position((int)(tile.X * Core.Entities.Position.UnitsPerTile), (int)(tile.Y * Core.Entities.Position.UnitsPerTile)));

    private void Discard(Slot slot)
    {
        RemoveChild(slot.Root);
        slot.Root.QueueFree();
    }

    private static Vector2[] BuildRing()
    {
        var ring = new Vector2[RingPoints + 1];
        for (int i = 0; i <= RingPoints; i++)
        {
            float angle = Mathf.Tau * i / RingPoints;
            ring[i] = new Vector2(Mathf.Cos(angle) * RingRadiusX, Mathf.Sin(angle) * RingRadiusY);
        }

        return ring;
    }

    // The walk and work cells of one art set (indexed by Facing).
    // Jobs is indexed by JobKind value; an entry is null when the set has no cell for that job (the generic Work cells are used).
    // The living-world cells (ADR 0018) are null when the art lacks them (the walk and idle fallbacks are used).
    private sealed record AnimSet(string ArtId, AtlasCell[] Walk, AtlasCell[] Work, AtlasCell[]?[] Jobs)
    {
        public AtlasCell[]? Idle { get; init; }

        public AtlasCell[]? Carry { get; init; }

        public AtlasCell[]? Sit { get; init; }

        public AtlasCell[]? Cheer { get; init; }

        public AtlasCell[]? Panic { get; init; }

        public AtlasCell[]? Bow { get; init; }

        public AtlasCell[]? Strike { get; init; }

        public AtlasCell[]? Death { get; init; }
    }

    private sealed class Slot
    {
        public Node2D Root = null!;
        public Sprite2D Sprite = null!;
        public Sprite2D Carry = null!;
        public AtlasTexture CarryTexture = null!;
        public AtlasCell? CarryCell;
        public Ring Ring = null!;
        public CellPlayer Player = null!;
        public AnimSet Set = null!;
        public Core.Entities.Position LastPosition;
        public Facing Facing;
        public EntityId Entity;
        public Vector2 Sampled;
        public float SampledLift;
        public float SampledRaise;
        public float PrevRaise;
        public float CurRaise;
        public float DrawnRaise;
        public Vector2 Prev;
        public Vector2 Cur;
        public float PrevLift;
        public float CurLift;
        public long Stamp;
        public bool Fresh;
        public bool Walking;
        public bool Hidden;
        public WalkPace Pace;
        public EntityId FarmBuilding;
        public int FarmCycle;
        public int FarmFrom;
        public int FarmTo;
        public int FarmLeft;
        public long FarmStartTick;
        public bool FarmMoving;
        public int PostTile = -1;
        public ResidentState State;
        public int Variant;
        public double Tempo = 1.0;
        public Vector2 Spot;
        public Vector2 SpotTarget;
        public long LastDamage = Combatant.NeverDamaged;
        public double HitAt = double.NegativeInfinity;
        public Vector2 KnockAway;
        public double BowAt = double.NegativeInfinity;
        public double LastBow = -1;
        public bool Bowing;
        public double CheerUntil;
        public bool Shoulder;
        public bool Far;
    }

    /// <summary>Ellipse on the ground under the selected resident, drawn before (under) its sprite.</summary>
    private sealed partial class Ring : Node2D
    {
        public override void _Draw() => DrawPolyline(_ring, _ringColor, 2f);
    }
}
