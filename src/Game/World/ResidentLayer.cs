using Core.Buildings;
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
    private AtlasCell? _carryBundle;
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
        _carryCells.Clear();
        _carryBundle = null;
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

    /// <summary>
    /// The art id of the load icon over a shown resident (<c>carry_{item}</c> or <see cref="CarryBundleId"/>), or null when it
    /// carries nothing, is not shown or the art has no load icons.
    /// </summary>
    public string? CarryIconOf(EntityId resident) =>
        _slots.TryGetValue(resident, out Slot? slot) && slot.Carry.Visible ? slot.CarryCell?.Id : null;

    /// <summary>The load icon sprite over a shown resident (hidden while it carries nothing), or null.</summary>
    public Sprite2D? CarrySpriteOf(EntityId resident) => _slots.TryGetValue(resident, out Slot? slot) ? slot.Carry : null;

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

        // Load icons live in the same atlas as the residents; a missing bundle only means no icons are drawn.
        string objects = fallback.Walk[0].Atlas;
        _carryBundle = art.Table.TryGet(CarryBundleId, out AtlasCell bundle) && bundle.Atlas == objects ? bundle : null;
        foreach (ItemDef item in content.Items)
        {
            if (content.TryGetId(item.Id, out DefId id) && art.Table.TryGet(CarryPrefix + item.Id, out AtlasCell icon) && icon.Atlas == objects)
            {
                _carryCells[id.Value] = icon;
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

            set = new AnimSet(artId, walk, work, jobs);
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
            UpdatePose(_sim, world, _art, slot, position, slot.Fresh);
            UpdateCarry(world, slot);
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
            slot.CarryTexture = new AtlasTexture { Atlas = _atlas };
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
        _slots[entity] = slot;
        return slot;
    }

    // Picks the cell for the sampled tick: walking, working next to the job's target, or standing (frame 0 of the walk set).
    private static void UpdatePose(Simulation sim, GameWorld world, WorldArt art, Slot slot, Core.Entities.Position position, bool fresh)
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
            slot.Player.Play(set.Walk[(int)slot.Facing], animate: true);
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

            slot.Player.Play((moving ? set.Walk : cells)[(int)slot.Facing], animate: true);
        }
        else
        {
            slot.Player.Play(set.Walk[(int)slot.Facing], animate: false);
        }

        AtlasCell cell = slot.Player.Cell!;
        slot.Sprite.Offset = -new Vector2(cell.Origin.X, cell.Origin.Y);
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
    }

    private static void Apply(Slot slot, float alpha)
    {
        float lift = Mathf.Lerp(slot.PrevLift, slot.CurLift, alpha);

        // On a wall top the root sorts lower (in front of the wall sprite) and the sprites are lifted by the same amount back.
        slot.DrawnRaise = Mathf.Lerp(slot.PrevRaise, slot.CurRaise, alpha);
        float bias = EntityMotion.SortBias(slot.DrawnRaise);
        slot.Root.Position = slot.Prev.Lerp(slot.Cur, alpha) + new Vector2(0, bias);
        slot.Sprite.Position = new Vector2(0, -lift - bias);
        slot.Carry.Position = new Vector2(0, -lift - bias - CarryRise);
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
    private sealed record AnimSet(string ArtId, AtlasCell[] Walk, AtlasCell[] Work, AtlasCell[]?[] Jobs);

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
    }

    /// <summary>Ellipse on the ground under the selected resident, drawn before (under) its sprite.</summary>
    private sealed partial class Ring : Node2D
    {
        public override void _Draw() => DrawPolyline(_ring, _ringColor, 2f);
    }
}
