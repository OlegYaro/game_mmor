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
/// <c>resident_unemployed</c>). Residents on tiles of unknown fog are not shown, like objects there.
/// </summary>
/// <remarks>
/// Animation (ADR 0010): a walking resident plays <c>{set}_walk_{dir}</c>, one working next to its target (job phase
/// <see cref="JobPhase.Working"/>) plays <c>{set}_work_{dir}</c> facing the target, anyone else shows frame 0 of the walk cell
/// it faces. The direction comes from the move between the last two sampled positions (the mover's current step when that is
/// zero). The walk cycle runs at the resident pace (<see cref="CellAnimation.WalkSpeedScale"/>) and turning keeps it going. Each pooled sprite has its own <see cref="AtlasTexture"/> whose region moves; nothing is allocated per frame.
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

    /// <summary>Widest clickable part of a resident sprite, in pixels.</summary>
    public const float HitWidth = 16f;

    private const int RingPoints = 16;
    private const float RingRadiusX = IsoProjection.HalfWidth * 0.55f;
    private const float RingRadiusY = IsoProjection.HalfHeight * 0.55f;

    private static readonly Vector2[] _ring = BuildRing();
    private static readonly Color _ringColor = new(1f, 0.9f, 0.35f, 0.95f);

    private readonly Dictionary<EntityId, Slot> _slots = [];
    private readonly Stack<Slot> _free = new();
    private readonly List<EntityId> _gone = [];
    private readonly Dictionary<int, AnimSet> _frames = [];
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

        double tickSeconds = Math.Max(TickSeconds?.Invoke() ?? EntityMotion.FallbackTickSeconds, 0.001);
        float alpha = (float)Math.Clamp(_sinceTick / tickSeconds, 0.0, 1.0);
        foreach (Slot slot in _slots.Values)
        {
            Apply(slot, alpha);
            slot.Player.SpeedScale = slot.Walking && slot.Player.Cell is { } cell
                ? CellAnimation.WalkSpeedScale(cell, slot.Pace.StepTicks, slot.Pace.Rate, tickSeconds)
                : 1.0;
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

            set = new AnimSet(artId, walk, work);
            cache[artId] = set;
        }

        return true;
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
        ReadOnlySpan<EntityId> entities = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < entities.Length; i++)
        {
            if (!_sim.Positions.TryGet(entities[i], out Core.Entities.Position position)
                || world.Fog.GetState(position.TileX, position.TileY) == FogState.Unknown)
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
            Vector2 drawn = slot.Root.Position;
            bool snap = slot.Fresh || !slot.Root.Visible || drawn.DistanceTo(ground) > EntityMotion.SnapDistancePixels;
            slot.Prev = snap ? ground : drawn;
            slot.PrevLift = snap ? lift : -slot.Sprite.Position.Y;
            if (WalkPreview.TryNextPosition(_sim, entities[i], out Core.Entities.Position next))
            {
                slot.Cur = EntityMotion.GroundPoint(next);
                slot.CurLift = EntityMotion.Lift(world, _art, next.TileX, next.TileY);
            }
            else
            {
                slot.Cur = ground;
                slot.CurLift = lift;
            }

            slot.Set = _frames.GetValueOrDefault(residents[i].Profession.Value) ?? _unemployed!;
            UpdatePose(_sim, world, slot, position, slot.Fresh);
            slot.Fresh = false;
        }

        Recycle();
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
            slot.Root.AddChild(slot.Ring);
            slot.Root.AddChild(slot.Sprite);
            AddChild(slot.Root);
        }

        slot.Entity = entity;
        slot.Ring.Visible = entity == _selected;
        _slots[entity] = slot;
        return slot;
    }

    // Picks the cell for the sampled tick: walking, working next to the job's target, or standing (frame 0 of the walk set).
    private static void UpdatePose(Simulation sim, GameWorld world, Slot slot, Core.Entities.Position position, bool fresh)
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
        if (world.Movers.TryGet(entity, out Mover mover) && mover.NextTile >= 0)
        {
            slot.Walking = WalkPreview.TryGetPace(sim, entity, out slot.Pace);
            if (dx == 0 && dy == 0)
            {
                dx = (mover.NextTile % world.Size) - (mover.CurrentTile % world.Size);
                dy = (mover.NextTile / world.Size) - (mover.CurrentTile / world.Size);
            }

            slot.Facing = CellAnimation.FacingOf(dx, dy, slot.Facing);
            slot.Player.Play(set.Walk[(int)slot.Facing], animate: true);
        }
        else if (world.Jobs.TryGet(entity, out ResidentJob job) && job.Phase == JobPhase.Working)
        {
            int target = job.TargetTile >= 0 ? job.TargetTile : job.GoalTile;
            if (target >= 0)
            {
                slot.Facing = CellAnimation.FacingOf((target % world.Size) - position.TileX, (target / world.Size) - position.TileY, slot.Facing);
            }

            slot.Player.Play(set.Work[(int)slot.Facing], animate: true);
        }
        else
        {
            slot.Player.Play(set.Walk[(int)slot.Facing], animate: false);
        }

        AtlasCell cell = slot.Player.Cell!;
        slot.Sprite.Offset = -new Vector2(cell.Origin.X, cell.Origin.Y);
    }

    private static void Apply(Slot slot, float alpha)
    {
        float lift = Mathf.Lerp(slot.PrevLift, slot.CurLift, alpha);
        slot.Root.Position = slot.Prev.Lerp(slot.Cur, alpha);
        slot.Sprite.Position = new Vector2(0, -lift);
        slot.Ring.Position = slot.Sprite.Position;
        slot.Root.Visible = true;
    }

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
    private sealed record AnimSet(string ArtId, AtlasCell[] Walk, AtlasCell[] Work);

    private sealed class Slot
    {
        public Node2D Root = null!;
        public Sprite2D Sprite = null!;
        public Ring Ring = null!;
        public CellPlayer Player = null!;
        public AnimSet Set = null!;
        public Core.Entities.Position LastPosition;
        public Facing Facing;
        public EntityId Entity;
        public Vector2 Sampled;
        public float SampledLift;
        public Vector2 Prev;
        public Vector2 Cur;
        public float PrevLift;
        public float CurLift;
        public long Stamp;
        public bool Fresh;
        public bool Walking;
        public WalkPace Pace;
    }

    /// <summary>Ellipse on the ground under the selected resident, drawn before (under) its sprite.</summary>
    private sealed partial class Ring : Node2D
    {
        public override void _Draw() => DrawPolyline(_ring, _ringColor, 2f);
    }
}
