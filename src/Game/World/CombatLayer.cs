using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Fog;
using Core.Heroes;
using Core.Residents;
using Core.Sim;
using Godot;

namespace Game.World;

/// <summary>
/// The war on the map (M4, ADR 0014 С2): enemy fighters (combatants that are neither a resident nor the hero), health bars
/// over every hurt combatant (the hero, residents, enemies) and arrows in flight. Reads Core state only. Enemy sprites are
/// y-sorted with the other creatures and interpolated like <see cref="ResidentLayer"/> does: once per Core tick a sprite starts
/// from where it is drawn and moves over the tick duration to where the fighter will be on the next tick
/// (<see cref="WalkPreview.TryNextPosition"/>). The art is <c>enemy_{unit}_walk_{dir}</c> and <c>enemy_{unit}_work_{dir}</c>
/// (the work cell is shown while the fighter stands and has a target); units without cells of their own use the orc rider
/// (a wolf rider) or the orc warrior, tinted by faction. Sprites are pooled; nothing is allocated per frame. The living world
/// (ADR 0018): a standing fighter or townsperson breathes (<c>_idle</c>, own phase and tempo), one with a target strikes
/// (<c>_strike</c>), a fleeing one panics (<c>_panic</c>), each stands at its own spot of the tile, people of a human town
/// have one of three looks (<see cref="CreatureLook"/>), a hit flashes and knocks back, and a killed fighter falls
/// (<see cref="Bodies"/>).
/// </summary>
public partial class CombatLayer : Node2D
{
    /// <summary>Prefix of the art id of an enemy fighter set (<c>enemy_{unit}</c>).</summary>
    public const string ArtPrefix = "enemy_";

    /// <summary>Art id of the set every unit without one of its own falls back to.</summary>
    public const string FallbackArtId = "enemy_orc_warrior";

    /// <summary>Wave 5b-1: prefix of the cells of the player's own siege engines (<c>own_ram_walk_se</c>…), by the unit's engine kind.</summary>
    public const string OwnEnginePrefix = "own_";

    /// <summary>Width of a health bar in pixels.</summary>
    public const float BarWidth = 14f;

    /// <summary>Height of a health bar in pixels.</summary>
    public const float BarHeight = 3f;

    /// <summary>Pixels from the feet up to the health bar (just above the head of a doll cell).</summary>
    public const float BarRise = 28f;

    private static readonly Color _humanTint = new(0.65f, 0.8f, 1.25f);
    private static readonly Color _arrowColor = new(0.93f, 0.85f, 0.6f);
    private static readonly Color _arrowTip = new(0.85f, 0.88f, 0.92f);

    private readonly Dictionary<EntityId, Slot> _slots = [];
    private readonly Stack<Slot> _free = new();
    private readonly List<EntityId> _gone = [];
    private readonly Dictionary<string, AnimSet?> _sets = [];
    private readonly List<(EntityId Entity, float Fraction)> _bars = [];
    private readonly Dictionary<int, int> _tileCount = [];
    private readonly Dictionary<int, int> _tileRank = [];
    private readonly List<LifeEvent> _events = [];
    private readonly HashSet<EntityId> _killed = [];
    private readonly LifeEvents _lifeEvents = new();
    private double _clock;
    private double _delta;
    private Overlay? _overlay;
    private Texture2D? _atlas;
    private Simulation? _sim;
    private WorldArt? _art;
    private EntityLayer? _hero;
    private ResidentLayer? _residents;
    private long _sampledTick = -1;
    private long _stamp;
    private double _sinceTick;
    private double _tickSeconds = EntityMotion.FallbackTickSeconds;
    private float _alpha;

    /// <summary>Seconds one Core tick lasts at the current game speed (the host knows the speed); null means 1/10 s.</summary>
    public Func<double>? TickSeconds { get; set; }

    /// <summary>Where the falls of killed fighters are played (ADR 0018), or null.</summary>
    public Bodies? Bodies { get; set; }

    /// <summary>Number of enemy fighters shown.</summary>
    public int EnemyCount => _slots.Count;

    /// <summary>Number of pooled enemy sprites, shown or waiting.</summary>
    public int PoolSize => _slots.Count + _free.Count;

    /// <summary>Number of health bars drawn at the last tick (combatants below their maximum health).</summary>
    public int BarCount => _bars.Count;

    /// <summary>Number of arrows in flight at the last tick.</summary>
    public int ProjectileCount => _sim?.World?.Combat.Projectiles.Count ?? 0;

    /// <summary>True while the layer follows a simulation.</summary>
    public bool IsBound => _sim is not null;

    public override void _Ready() => YSortEnabled = true;

    /// <summary>Starts showing the war of <paramref name="simulation"/>; replaces any earlier binding.</summary>
    public void Bind(Simulation simulation, WorldArt art, EntityLayer hero, ResidentLayer residents)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        ArgumentNullException.ThrowIfNull(art);
        Unbind();
        if (!art.Table.TryGet(FallbackArtId + ResidentLayer.WalkSuffix + "_se", out AtlasCell probe) || CellAnimation.LoadAtlas(art.Table, probe.Atlas) is not { } atlas)
        {
            GD.PushError($"The art table lacks the '{FallbackArtId}_*' cells; enemy fighters are not drawn.");
            return;
        }

        _atlas = atlas;
        _sim = simulation;
        _art = art;
        _hero = hero;
        _residents = residents;
        _overlay = new Overlay { Name = "Overlay", ZIndex = 50, Host = this };
        AddChild(_overlay);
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

        _overlay?.QueueFree();
        _overlay = null;
        _slots.Clear();
        _sets.Clear();
        _bars.Clear();
        _atlas = null;
        _sim = null;
        _art = null;
        _hero = null;
        _residents = null;
        _sampledTick = -1;
    }

    /// <summary>Samples now and shows everything exactly there, without interpolation (after binding, tests).</summary>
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
        _alpha = 1f;
        _overlay?.QueueRedraw();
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
        _tickSeconds = Math.Max(TickSeconds?.Invoke() ?? EntityMotion.FallbackTickSeconds, 0.001);
        _alpha = (float)Math.Clamp(_sinceTick / _tickSeconds, 0.0, 1.0);
        foreach (Slot slot in _slots.Values)
        {
            Apply(slot, _alpha);
            slot.Player.SpeedScale = slot.Walking && slot.Player.Cell is { } cell
                ? CellAnimation.WalkSpeedScale(cell, slot.Pace.StepTicks, slot.Pace.Rate, _tickSeconds)
                : slot.Tempo;
            slot.Player.Advance(delta);
        }

        _overlay?.QueueRedraw();
    }

    /// <summary>The sprite of a shown enemy fighter, or null.</summary>
    public Sprite2D? SpriteOf(EntityId enemy) => _slots.TryGetValue(enemy, out Slot? slot) ? slot.Sprite : null;

    /// <summary>The y-sorted node of a shown enemy fighter (its position is the ground point under the feet), or null.</summary>
    public Node2D? NodeOf(EntityId enemy) => _slots.TryGetValue(enemy, out Slot? slot) ? slot.Root : null;

    /// <summary>The art id of the set a shown enemy fighter plays, or null when it is not shown.</summary>
    public string? ArtIdOf(EntityId enemy) => _slots.TryGetValue(enemy, out Slot? slot) ? slot.Set.ArtId : null;

    /// <summary>The animated cell a shown enemy fighter plays, or null.</summary>
    public AtlasCell? CellOf(EntityId enemy) => _slots.TryGetValue(enemy, out Slot? slot) ? slot.Player.Cell : null;

    /// <summary>True when a health bar is drawn over <paramref name="entity"/> (hurt, alive and shown).</summary>
    public bool HasBar(EntityId entity)
    {
        foreach ((EntityId bar, _) in _bars)
        {
            if (bar == entity && TryHead(entity, out _))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The drawn feet of every shown fighter (for the shadows under them).</summary>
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

    /// <summary>The look variant of a shown fighter (0 for orcs and the drawn look), or -1.</summary>
    public int VariantOf(EntityId enemy) => _slots.TryGetValue(enemy, out Slot? slot) ? slot.Variant : -1;

    /// <summary>The ids of the enemy fighters shown, in no particular order.</summary>
    public IEnumerable<EntityId> Enemies => _slots.Keys.Where(IsForeign);

    // Reads every combatant at the current tick: enemy fighters get (or keep) a slot, hurt ones get a bar.
    private void Sample()
    {
        if (_sim?.World is not { } world || _art is null)
        {
            return;
        }

        _sampledTick = _sim.Tick;
        _stamp++;
        _bars.Clear();
        _events.Clear();
        _killed.Clear();
        _lifeEvents.Collect(_sim, _events);
        foreach (LifeEvent e in _events)
        {
            if (e.Kind == LifeEventKind.Killed)
            {
                _killed.Add(e.Subject);
            }
        }

        ReadOnlySpan<EntityId> entities = world.Combatants.Entities;
        Span<Combatant> combatants = world.Combatants.Values;
        _tileCount.Clear();
        _tileRank.Clear();
        for (int i = 0; i < entities.Length; i++)
        {
            if (!world.Residents.Has(entities[i]) && !world.Heroes.Has(entities[i]) && _sim.Positions.TryGet(entities[i], out Core.Entities.Position p))
            {
                int tile = (p.TileY * world.Size) + p.TileX;
                _tileCount[tile] = _tileCount.GetValueOrDefault(tile) + 1;
            }
        }

        for (int i = 0; i < entities.Length; i++)
        {
            EntityId entity = entities[i];
            Combatant combatant = combatants[i];
            if (combatant.Hp > 0 && combatant.Hp < Combatants.MaxHp(_sim, entity))
            {
                _bars.Add((entity, Math.Clamp((float)combatant.Hp / Combatants.MaxHp(_sim, entity), 0f, 1f)));
            }

            if (world.Residents.Has(entity) || world.Heroes.Has(entity))
            {
                continue;
            }

            SampleEnemy(world, entity, combatant);
        }

        if (Bodies is not null && _atlas is not null)
        {
            foreach (EntityId dead in _killed)
            {
                if (_slots.TryGetValue(dead, out Slot? slot) && slot.Set.Death is { } death && slot.Root.Visible)
                {
                    Bodies.Start(death[(int)slot.Facing], _atlas, slot.Root.Position, slot.Sprite.Position, slot.Sprite.Material, slot.Tint);
                    slot.Root.Visible = false;
                }
            }
        }

        Recycle();
    }

    private void SampleEnemy(GameWorld world, EntityId entity, Combatant combatant)
    {
        if (_sim is null || _art is null
            || !_sim.Positions.TryGet(entity, out Core.Entities.Position position)
            || world.Fog.GetState(position.TileX, position.TileY) == FogState.Unknown)
        {
            return;
        }

        if (!_slots.TryGetValue(entity, out Slot? slot))
        {
            slot = Acquire(entity);
            slot.Fresh = true;
        }

        slot.Stamp = _stamp;
        Vector2 ground = EntityMotion.GroundPoint(position);
        float lift = EntityMotion.Lift(world, _art, position.TileX, position.TileY);
        slot.Sampled = ground;
        slot.SampledLift = lift;
        float raise = EntityMotion.SiegeRaise(world, position.TileX, position.TileY);
        slot.SampledRaise = raise;
        float drawnBias = EntityMotion.SortBias(slot.DrawnRaise);
        Vector2 drawn = slot.Root.Position - new Vector2(0, drawnBias);
        bool snap = slot.Fresh || !slot.Root.Visible || drawn.DistanceTo(ground) > EntityMotion.SnapDistancePixels;
        slot.Prev = snap ? ground : drawn;
        slot.PrevLift = snap ? lift : -slot.Sprite.Position.Y - drawnBias;
        slot.PrevRaise = snap ? raise : slot.DrawnRaise;
        if (WalkPreview.TryNextPosition(_sim, entity, out Core.Entities.Position next))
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

        slot.Set = SetOf(combatant, out Color tint, out bool human);
        slot.Tint = tint;
        int variant = human ? LifeMath.Variant(entity.Index) : 0;
        if (variant != slot.Variant || slot.Fresh)
        {
            slot.Variant = variant;
            slot.Sprite.Material = CreatureLook.MaterialOf(variant);
        }

        int tile = (position.TileY * world.Size) + position.TileX;
        int rank = _tileRank.GetValueOrDefault(tile);
        _tileRank[tile] = rank + 1;
        (float sx, float sy) = LifeMath.Place(entity.Index, rank, _tileCount.GetValueOrDefault(tile));
        slot.SpotTarget = new Vector2(sx, sy);
        if (!slot.Fresh && combatant.LastDamageTick > slot.LastDamage)
        {
            slot.HitAt = _clock;
            Vector2 away = -CreatureLook.DirectionOf(slot.Facing);
            if (combatant.Target != EntityId.None && _sim.Positions.TryGet(combatant.Target, out Core.Entities.Position foe))
            {
                Vector2 delta = ground - EntityMotion.GroundPoint(foe);
                away = delta.LengthSquared() > 0.01f ? delta.Normalized() : away;
            }

            slot.KnockAway = away;
        }

        slot.LastDamage = combatant.LastDamageTick;
        UpdatePose(world, slot, position, combatant);
        if (slot.Fresh)
        {
            slot.Spot = slot.SpotTarget;
        }

        slot.Fresh = false;
    }

    // Wave 5b-1: a fighter drawn here that is no enemy — the player's own siege engine (a ram is no resident).
    private bool IsForeign(EntityId entity) =>
        _sim?.World is not { } world || !world.Combatants.TryGet(entity, out Combatant c) || c.Faction != Core.Factions.FactionIds.Player;

    // The animation set of a unit: its own cells, the orc rider for a wolf rider, the player's own engine (wave 5b-1), else the orc warrior.
    private AnimSet SetOf(Combatant combatant, out Color tint, out bool isHuman)
    {
        UnitDef unit = _sim!.Content.Get<UnitDef>(combatant.Unit);
        isHuman = Core.Factions.FactionIds.TryOfRace(_sim.Content, "human", out byte human) && combatant.Faction == human;
        tint = isHuman ? _humanTint : Colors.White;
        string id = ArtPrefix + unit.Id;
        if (unit.Id == "wolf_rider")
        {
            id = ArtPrefix + "orc_rider";
        }
        else if (unit.Engine is { } engine && combatant.Faction == Core.Factions.FactionIds.Player)
        {
            id = OwnEnginePrefix + engine;
        }

        return TrySet(id) ?? TrySet(FallbackArtId)!;
    }

    private AnimSet? TrySet(string artId)
    {
        if (_sets.TryGetValue(artId, out AnimSet? cached))
        {
            return cached;
        }

        var walk = new AtlasCell[CellAnimation.FacingCount];
        var work = new AtlasCell[CellAnimation.FacingCount];
        AnimSet? set = CellAnimation.TryGetFacingCells(_art!.Table, artId + ResidentLayer.WalkSuffix, walk)
            && CellAnimation.TryGetFacingCells(_art.Table, artId + ResidentLayer.WorkSuffix, work)
            ? new AnimSet(artId, walk, work)
            {
                Idle = ResidentLayer.Optional(_art, artId + ResidentLayer.IdleSuffix),
                Strike = ResidentLayer.Optional(_art, artId + ResidentLayer.StrikeSuffix),
                Death = ResidentLayer.Optional(_art, artId + ResidentLayer.DeathSuffix),
                Panic = ResidentLayer.Optional(_art, artId + ResidentLayer.PanicSuffix),
            }
            : null;
        _sets[artId] = set;
        return set;
    }

    private void UpdatePose(GameWorld world, Slot slot, Core.Entities.Position position, Combatant combatant)
    {
        long dx = slot.Fresh ? 0 : position.X - slot.LastPosition.X;
        long dy = slot.Fresh ? 0 : position.Y - slot.LastPosition.Y;
        slot.LastPosition = position;
        if (slot.Fresh)
        {
            slot.Facing = Facing.SE;
        }

        slot.Walking = false;
        AnimSet set = slot.Set;
        if (world.Movers.TryGet(slot.Entity, out Mover mover) && mover.NextTile >= 0)
        {
            slot.Walking = WalkPreview.TryGetPace(_sim!, slot.Entity, out slot.Pace);
            if (dx == 0 && dy == 0)
            {
                dx = (mover.NextTile % world.Size) - (mover.CurrentTile % world.Size);
                dy = (mover.NextTile / world.Size) - (mover.CurrentTile / world.Size);
            }

            slot.Facing = CellAnimation.FacingOf(dx, dy, slot.Facing);
            AtlasCell[] walk = (combatant.Flags & CombatantConditions.Fleeing) != 0 && set.Panic is { } panic ? panic : set.Walk;
            slot.Player.Play(walk[(int)slot.Facing], animate: true);
        }
        else if (combatant.Target != EntityId.None && world.Combatants.Has(combatant.Target))
        {
            // Standing and fighting: face the target and play the strike cell (the old work cell without one).
            if (_sim!.Positions.TryGet(combatant.Target, out Core.Entities.Position target))
            {
                slot.Facing = CellAnimation.FacingOf(target.X - position.X, target.Y - position.Y, slot.Facing);
            }

            AtlasCell strike = (set.Strike ?? set.Work)[(int)slot.Facing];
            slot.Player.Play(strike, animate: true, startSeconds: LifeMath.Phase(slot.Entity.Index, CellAnimation.LoopSeconds(strike)));
        }
        else if (set.Idle is { } idle)
        {
            AtlasCell standing = idle[(int)slot.Facing];
            slot.Player.Play(standing, animate: true, startSeconds: LifeMath.Phase(slot.Entity.Index, CellAnimation.LoopSeconds(standing)));
        }
        else
        {
            slot.Player.Play(set.Walk[(int)slot.Facing], animate: false);
        }

        AtlasCell cell = slot.Player.Cell!;
        slot.Sprite.Offset = -new Vector2(cell.Origin.X, cell.Origin.Y);
    }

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
            slot.Root = new Node2D { Name = "Enemy", Visible = false };
            slot.Sprite = new Sprite2D { Name = "Sprite", Centered = false, Texture = slot.Player.Texture };
            slot.Root.AddChild(slot.Sprite);
            AddChild(slot.Root);
        }

        slot.Entity = entity;
        slot.Tempo = LifeMath.Tempo(entity.Index);
        slot.HitAt = double.NegativeInfinity;
        slot.Spot = Vector2.Zero;
        slot.Variant = -1;
        _slots[entity] = slot;
        return slot;
    }

    private void Apply(Slot slot, float alpha)
    {
        // On a wall top the root sorts lower (in front of the wall sprite) and the sprites are lifted by the same amount back.
        slot.DrawnRaise = Mathf.Lerp(slot.PrevRaise, slot.CurRaise, alpha);
        float bias = EntityMotion.SortBias(slot.DrawnRaise);
        slot.Root.Position = slot.Prev.Lerp(slot.Cur, alpha) + new Vector2(0, bias);

        // Its own spot in the tile (none on a wall), a knock-back and a red flash after a hit (ADR 0018).
        slot.Spot = slot.Spot.Lerp(slot.DrawnRaise > 0f ? Vector2.Zero : slot.SpotTarget, Math.Min(1f, (float)_delta * 8f));
        double sinceHit = _clock - slot.HitAt;
        slot.Sprite.Position = slot.Spot + CreatureLook.Knock(sinceHit, slot.KnockAway) + new Vector2(0, -Mathf.Lerp(slot.PrevLift, slot.CurLift, alpha) - bias);
        slot.Sprite.Modulate = CreatureLook.HitModulate(sinceHit, slot.Tint);
        slot.Root.Visible = true;
    }

    private void Discard(Slot slot)
    {
        RemoveChild(slot.Root);
        slot.Root.QueueFree();
    }

    // Where the head of a combatant is drawn (in the coordinates of this layer, which share ObjectsRoot's): the ground point
    // lifted by the tile height, the same value the sprites use. False when it is not shown.
    private bool TryHead(EntityId entity, out Vector2 head)
    {
        head = default;
        if (_slots.TryGetValue(entity, out Slot? slot))
        {
            head = slot.Root.Position + slot.Sprite.Position;
            return slot.Root.Visible;
        }

        if (_hero is { HasHero: true, HeroNode: { } heroNode } && _sim?.World?.HeroEntity == entity)
        {
            head = heroNode.Position + (_hero.HeroSprite?.Position ?? Vector2.Zero);
            return true;
        }

        if (_residents?.NodeOf(entity) is { Visible: true } node)
        {
            head = node.Position + (_residents.SpriteOf(entity)?.Position ?? Vector2.Zero);
            return true;
        }

        return false;
    }

    private void DrawOverlay(CanvasItem canvas)
    {
        if (_sim?.World is not { } world)
        {
            return;
        }

        foreach ((EntityId entity, float fraction) in _bars)
        {
            if (!TryHead(entity, out Vector2 head))
            {
                continue;
            }

            var back = new Rect2(head.X - (BarWidth / 2) - 1, head.Y - BarRise - 1, BarWidth + 2, BarHeight + 2);
            canvas.DrawRect(back, new Color(0.05f, 0.05f, 0.07f, 0.85f));
            var fill = new Rect2(head.X - (BarWidth / 2), head.Y - BarRise, Mathf.Max(1f, BarWidth * fraction), BarHeight);
            canvas.DrawRect(fill, new Color(Mathf.Clamp(2f * (1f - fraction), 0f, 1f), Mathf.Clamp(2f * fraction, 0f, 1f), 0.15f));
        }

        IReadOnlyList<Projectile> arrows = world.Combat.Projectiles;
        for (int i = 0; i < arrows.Count; i++)
        {
            DrawArrow(canvas, world, arrows[i]);
        }
    }

    // A short line from the shooter's tile towards where the target is now; progress is the share of the flight time gone.
    private void DrawArrow(CanvasItem canvas, GameWorld world, Projectile arrow)
    {
        if (_sim is null || !_sim.Positions.TryGet(arrow.Target, out Core.Entities.Position targetPosition))
        {
            return;
        }

        int fromX = arrow.FromTile % world.Size;
        int fromY = arrow.FromTile / world.Size;
        int distance = Math.Max(1, Math.Max(Math.Abs(targetPosition.TileX - fromX), Math.Abs(targetPosition.TileY - fromY)));
        float progress = Mathf.Clamp(1f - ((float)(arrow.ImpactTick - _sim.Tick - _alpha) / distance), 0f, 1f);
        Vector2 from = EntityMotion.GroundPoint(new Core.Entities.Position((int)((fromX + 0.5f) * Core.Entities.Position.UnitsPerTile), (int)((fromY + 0.5f) * Core.Entities.Position.UnitsPerTile)));
        Vector2 to = EntityMotion.GroundPoint(targetPosition);
        Vector2 lift = new(0, -12f);
        Vector2 tip = from.Lerp(to, progress) + lift;
        Vector2 direction = (to - from).Normalized();
        if (direction == Vector2.Zero)
        {
            return;
        }

        canvas.DrawLine(tip - (direction * 7f), tip, _arrowColor, 1.5f);
        canvas.DrawRect(new Rect2(tip.X - 1, tip.Y - 1, 2, 2), _arrowTip);
    }

    // The walk and work cells of one enemy set (indexed by Facing).
    // The living-world cells (ADR 0018) are null when the art lacks them.
    private sealed record AnimSet(string ArtId, AtlasCell[] Walk, AtlasCell[] Work)
    {
        public AtlasCell[]? Idle { get; init; }

        public AtlasCell[]? Strike { get; init; }

        public AtlasCell[]? Death { get; init; }

        public AtlasCell[]? Panic { get; init; }
    }

    private sealed class Slot
    {
        public Node2D Root = null!;
        public Sprite2D Sprite = null!;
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
        public WalkPace Pace;
        public Color Tint = Colors.White;
        public int Variant = -1;
        public double Tempo = 1.0;
        public Vector2 Spot;
        public Vector2 SpotTarget;
        public long LastDamage = Combatant.NeverDamaged;
        public double HitAt = double.NegativeInfinity;
        public Vector2 KnockAway;
    }

    /// <summary>The child that draws the health bars and the arrows above the sprites.</summary>
    private sealed partial class Overlay : Node2D
    {
        public CombatLayer Host { get; set; } = null!;

        public override void _Draw() => Host.DrawOverlay(this);
    }
}
