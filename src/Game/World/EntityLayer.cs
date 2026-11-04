using Core.Combat;
using Core.Entities;
using Core.Geometry;
using Core.Heroes;
using Core.Sim;
using Core.WorldGen;
using Godot;

namespace Game.World;

/// <summary>
/// Creatures standing on the map (M2: the hero), drawn under <see cref="WorldView.ObjectsRoot"/> so they are y-sorted with the
/// chunk object layers. Reads Core state only: once per Core tick the sprite starts from where it is drawn and moves over the
/// tick duration to where the hero will be on the next tick (<see cref="WalkPreview.TryNextPosition"/>; the Core position
/// when it stands), lifted by the height of the tile. So it reaches the Core position of a tick as that tick arrives instead
/// of trailing a tick behind, and a new order bends the motion without a jump. Also draws a marker on the hero's destination
/// tile.
/// </summary>
/// <remarks>
/// Animation (ADR 0010): walking shows <c>hero_walk_{dir}</c> looping, gathering next to the node <c>hero_{chop|quarry|mine|forage}_{dir}</c> by the kind of the node, facing
/// the node, anything else frame 0 of the walk set. The direction comes from the move between the last two sampled Core
/// positions (the mover's current step when that is zero). The walk cycle runs at the walking pace: one pass every two steps
/// (<see cref="CellAnimation.WalkSpeedScale"/>), and turning keeps the cycle going. The frame changes through the region of the
/// sprite's own <see cref="AtlasTexture"/>; nothing is allocated per frame. The living world (ADR 0018): a standing hero
/// breathes and its cape stirs (<c>hero_idle_{dir}</c>), a hero fighting with a target strikes with the sword
/// (<c>hero_strike_{dir}</c>), and a hit flashes it red and knocks it back a moment.
/// </remarks>
public partial class EntityLayer : Node2D
{
    /// <summary>Art id prefix of the walking cells (<c>hero_walk_{se|sw|ne|nw}</c>; frame 0 is the standing pose).</summary>
    public const string WalkPrefix = "hero_walk";

    /// <summary>Art id prefix of the gathering cells (<c>hero_chop_{se|sw|ne|nw}</c>).</summary>
    public const string ChopPrefix = "hero_chop";

    private readonly AtlasCell[] _walk = new AtlasCell[CellAnimation.FacingCount];
    private readonly AtlasCell[] _chop = new AtlasCell[CellAnimation.FacingCount];
    private readonly AtlasCell[] _quarry = new AtlasCell[CellAnimation.FacingCount];
    private readonly AtlasCell[] _mine = new AtlasCell[CellAnimation.FacingCount];
    private readonly AtlasCell[] _forage = new AtlasCell[CellAnimation.FacingCount];
    private AtlasCell[]? _idle;
    private AtlasCell[]? _strike;

    /// <summary>Art id prefix of the quarrying cells (a stone node: hammer).</summary>
    public const string QuarryPrefix = "hero_quarry";

    /// <summary>Art id prefix of the mining cells (an ore node or vein: pickaxe).</summary>
    public const string MinePrefix = "hero_mine";

    /// <summary>Art id prefix of the foraging cells (a berry bush: bending to pick).</summary>
    public const string ForagePrefix = "hero_forage";

    /// <summary>Art id prefix of the standing cells (breathing, the cape stirring; ADR 0018).</summary>
    public const string IdlePrefix = "hero_idle";

    /// <summary>Art id prefix of the fighting cells (a sword cut; ADR 0018).</summary>
    public const string StrikePrefix = "hero_strike";

    private Simulation? _sim;
    private WorldArt? _art;
    private Node2D? _heroRoot;
    private Sprite2D? _sprite;
    private TargetMarker? _marker;
    private CellPlayer? _player;
    private Facing _facing;
    private Core.Entities.Position _lastPosition;
    private bool _hasLastPosition;
    private long _sampledTick = -1;
    private Vector2 _prevGround;
    private Vector2 _curGround;
    private float _prevLift;
    private float _curLift;
    private float _prevRaise;
    private float _curRaise;
    private float _drawnRaise;
    private double _sinceTick;
    private WalkPace _pace;
    private bool _walking;
    private bool _downed;
    private double _clock;
    private double _hitAt = double.NegativeInfinity;
    private long _lastDamage = Combatant.NeverDamaged;
    private Vector2 _knockAway;
    private bool _damageKnown;

    /// <summary>Seconds one Core tick lasts at the current game speed (the host knows the speed); null means 1/10 s.</summary>
    public Func<double>? TickSeconds { get; set; }

    /// <summary>The hero sprite, or null when nothing is bound or the art lacks it.</summary>
    public Sprite2D? HeroSprite => _sprite;

    /// <summary>The y-sorted node of the hero (its position is the ground point under the feet), or null.</summary>
    public Node2D? HeroNode => _heroRoot;

    /// <summary>The atlas cell the hero sprite plays (a walk or chop cell), or null.</summary>
    public AtlasCell? HeroCell => _player?.Cell;

    /// <summary>The frame of <see cref="HeroCell"/> shown.</summary>
    public int HeroFrame => _player?.Frame ?? 0;

    /// <summary>Speed scale of the hero's animation clock (above 1 while the walk cycle runs faster than its frame time).</summary>
    public double HeroAnimationScale => _player?.SpeedScale ?? 1.0;

    /// <summary>World point (ground plane) the hero sprite moves towards during the current tick.</summary>
    public Vector2 HeroTargetPoint => _curGround;

    /// <summary>The direction the hero faces.</summary>
    public Facing HeroFacing => _facing;

    /// <summary>True while the hero is downed (lying on the ground, greyed out).</summary>
    public bool HeroDowned => _downed;

    /// <summary>True while a hero is shown.</summary>
    public bool HasHero => _heroRoot is { Visible: true };

    /// <summary>World point of the hero's feet on the ground plane (without the height lift), interpolated.</summary>
    public Vector2 HeroGroundPoint => _heroRoot?.Position ?? Vector2.Zero;

    /// <summary>World point the camera should follow: the feet lifted by the height of the tile.</summary>
    public Vector2 HeroFollowPoint => _heroRoot is null ? Vector2.Zero : _heroRoot.Position + (_sprite?.Position ?? Vector2.Zero);

    public override void _Ready() => YSortEnabled = true;

    /// <summary>Starts showing the hero of <paramref name="simulation"/>; replaces any earlier binding.</summary>
    public void Bind(Simulation simulation, WorldArt art)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        ArgumentNullException.ThrowIfNull(art);
        Unbind();
        _sim = simulation;
        _art = art;
        if (!CellAnimation.TryGetFacingCells(art.Table, WalkPrefix, _walk) || !CellAnimation.TryGetFacingCells(art.Table, ChopPrefix, _chop))
        {
            GD.PushError($"The art table lacks the '{WalkPrefix}_*' or '{ChopPrefix}_*' cells; the hero is not drawn.");
            return;
        }

        if (CellAnimation.LoadAtlas(art.Table, _walk[0].Atlas) is not { } atlas)
        {
            return;
        }

        // Gathering cells by resource; a set the art lacks falls back to the chopping cells.
        foreach ((string prefix, AtlasCell[] cells) in new[] { (QuarryPrefix, _quarry), (MinePrefix, _mine), (ForagePrefix, _forage) })
        {
            if (!CellAnimation.TryGetFacingCells(art.Table, prefix, cells))
            {
                Array.Copy(_chop, cells, cells.Length);
            }
        }

        _idle = ResidentLayer.Optional(art, IdlePrefix);
        _strike = ResidentLayer.Optional(art, StrikePrefix);
        _facing = Facing.SE;
        _hasLastPosition = false;
        _lastDamage = Combatant.NeverDamaged;
        _damageKnown = false;
        _hitAt = double.NegativeInfinity;
        _player = new CellPlayer(atlas);
        _player.Play(_walk[(int)_facing], animate: false);
        _heroRoot = new Node2D { Name = "Hero", Visible = false };
        _sprite = new Sprite2D
        {
            Name = "HeroSprite",
            Texture = _player.Texture,
            Centered = false,
            Offset = -new Vector2(_walk[0].Origin.X, _walk[0].Origin.Y),
        };
        _heroRoot.AddChild(_sprite);
        _marker = new TargetMarker { Name = "TargetMarker", Visible = false };
        AddChild(_marker);
        AddChild(_heroRoot);
        Sync();
    }

    /// <summary>Removes the sprite and forgets the simulation.</summary>
    public void Unbind()
    {
        foreach (Node? node in new Node?[] { _heroRoot, _marker })
        {
            if (node is not null)
            {
                RemoveChild(node);
                node.QueueFree();
            }
        }

        _heroRoot = null;
        _sprite = null;
        _marker = null;
        _player = null;
        _sim = null;
        _art = null;
        _sampledTick = -1;
    }

    /// <summary>Samples the hero now and shows it exactly there, without interpolation (after binding, tests).</summary>
    public void Sync()
    {
        if (!Sample())
        {
            return;
        }

        _prevGround = _curGround;
        _prevLift = _curLift;
        _prevRaise = _curRaise;
        _sinceTick = double.MaxValue;
        Apply(1f);
    }

    public override void _Process(double delta)
    {
        if (_sim is null || _heroRoot is null)
        {
            return;
        }

        _clock += delta;
        if (_sim.Tick != _sampledTick)
        {
            // Start from where the sprite is drawn now; a jump (teleport, first sight) starts at the Core position instead.
            float drawnBias = EntityMotion.SortBias(_drawnRaise);
            Vector2 drawn = _heroRoot.Position - new Vector2(0, drawnBias);
            float drawnLift = -(_sprite?.Position.Y ?? 0f) - drawnBias;
            bool had = _heroRoot.Visible;
            if (Sample())
            {
                bool snap = !had || drawn.DistanceTo(_curGround) > EntityMotion.SnapDistancePixels;
                _prevGround = snap ? _curGround : drawn;
                _prevLift = snap ? _curLift : drawnLift;
                _prevRaise = snap ? _curRaise : _drawnRaise;
                Predict();
                _sinceTick = 0;
            }
        }
        else
        {
            _sinceTick += delta;
        }

        double tickSeconds = Math.Max(TickSeconds?.Invoke() ?? EntityMotion.FallbackTickSeconds, 0.001);
        Apply((float)Math.Clamp(_sinceTick / tickSeconds, 0.0, 1.0));
        if (_player is not null)
        {
            _player.SpeedScale = _walking && _player.Cell is { } cell ? CellAnimation.WalkSpeedScale(cell, _pace.StepTicks, _pace.Rate, tickSeconds) : 1.0;
            _player.Advance(delta);
        }
    }

    // Moves the "current" values from the hero's Core position to where it will be on the next tick, while it walks.
    private void Predict()
    {
        GameWorld? world = _sim?.World;
        if (_sim is null || _art is null || world is null || !WalkPreview.TryNextPosition(_sim, world.HeroEntity, out Core.Entities.Position next))
        {
            return;
        }

        _curGround = EntityMotion.GroundPoint(next);
        _curLift = EntityMotion.Lift(world, _art, next.TileX, next.TileY);
        _curRaise = EntityMotion.SiegeRaise(world, next.TileX, next.TileY);
    }

    // Reads the hero's position and height at the current tick into the "current" values; false without a hero.
    private bool Sample()
    {
        GameWorld? world = _sim?.World;
        if (_sim is null || _art is null || world is null || _heroRoot is null)
        {
            return false;
        }

        _sampledTick = _sim.Tick;
        EntityId hero = world.HeroEntity;
        if (hero == EntityId.None || !_sim.Positions.TryGet(hero, out Core.Entities.Position position))
        {
            _heroRoot.Visible = false;
            return false;
        }

        _curGround = EntityMotion.GroundPoint(position);
        _curLift = EntityMotion.Lift(world, _art, position.TileX, position.TileY);
        _curRaise = EntityMotion.SiegeRaise(world, position.TileX, position.TileY);
        UpdateMarker(world, hero);
        UpdatePose(world, hero, position);
        _downed = world.Heroes.TryGet(hero, out Hero current) && current.Activity == HeroActivity.Downed;
        if (world.Combatants.TryGet(hero, out Combatant combatant))
        {
            if (_damageKnown && combatant.LastDamageTick > _lastDamage)
            {
                _hitAt = _clock;
                _knockAway = -CreatureLook.DirectionOf(_facing);
                if (combatant.Target != EntityId.None && _sim.Positions.TryGet(combatant.Target, out Core.Entities.Position foe))
                {
                    Vector2 delta = _curGround - EntityMotion.GroundPoint(foe);
                    _knockAway = delta.LengthSquared() > 0.01f ? delta.Normalized() : _knockAway;
                }
            }

            _lastDamage = combatant.LastDamageTick;
            _damageKnown = true;
        }

        return true;
    }

    // Picks the cell for the sampled tick: walking, gathering next to the node, or standing (frame 0 of the walk set).
    private void UpdatePose(GameWorld world, EntityId hero, Core.Entities.Position position)
    {
        if (_player is null || _sprite is null)
        {
            return;
        }

        long dx = _hasLastPosition ? position.X - _lastPosition.X : 0;
        long dy = _hasLastPosition ? position.Y - _lastPosition.Y : 0;
        _lastPosition = position;
        _hasLastPosition = true;
        world.Heroes.TryGet(hero, out Hero state);
        _walking = false;
        if (world.Movers.TryGet(hero, out Mover mover) && mover.NextTile >= 0)
        {
            _walking = WalkPreview.TryGetPace(_sim!, hero, out _pace);
            if (dx == 0 && dy == 0)
            {
                dx = (mover.NextTile % world.Size) - (mover.CurrentTile % world.Size);
                dy = (mover.NextTile / world.Size) - (mover.CurrentTile / world.Size);
            }

            _facing = CellAnimation.FacingOf(dx, dy, _facing);
            _player.Play(_walk[(int)_facing], animate: true);
        }
        else if (state.Activity == HeroActivity.Gathering && state.TargetX >= 0)
        {
            _facing = CellAnimation.FacingOf(state.TargetX - position.TileX, state.TargetY - position.TileY, _facing);
            AtlasCell[] gather = world.Tiles.GetEffectiveResource(state.TargetX, state.TargetY) switch
            {
                ResourceKind.Stone => _quarry,
                ResourceKind.Ore or ResourceKind.OreVein => _mine,
                ResourceKind.BerryBush => _forage,
                _ => _chop,
            };
            _player.Play(gather[(int)_facing], animate: true);
        }
        else if (_strike is not null && world.Combatants.TryGet(hero, out Combatant fighter) && fighter.Target != EntityId.None
            && world.Combatants.Has(fighter.Target) && _sim!.Positions.TryGet(fighter.Target, out Core.Entities.Position foe))
        {
            _facing = CellAnimation.FacingOf(foe.X - position.X, foe.Y - position.Y, _facing);
            _player.Play(_strike[(int)_facing], animate: true);
        }
        else if (_idle is not null)
        {
            _player.Play(_idle[(int)_facing], animate: true);
        }
        else
        {
            _player.Play(_walk[(int)_facing], animate: false);
        }

        AtlasCell cell = _player.Cell!;
        _sprite.Offset = -new Vector2(cell.Origin.X, cell.Origin.Y);
    }

    private int HeightAt(GameWorld world, int x, int y) => EntityMotion.HeightAt(world, _art!, x, y);

    private void Apply(float alpha)
    {
        if (_heroRoot is null || _sprite is null)
        {
            return;
        }

        // On a wall top the root sorts lower (in front of the wall sprite) and the sprite is lifted by the same amount back.
        _drawnRaise = Mathf.Lerp(_prevRaise, _curRaise, alpha);
        float bias = EntityMotion.SortBias(_drawnRaise);
        _heroRoot.Position = _prevGround.Lerp(_curGround, alpha) + new Vector2(0, bias);
        double sinceHit = _clock - _hitAt;
        _sprite.Position = new Vector2(0, -Mathf.Lerp(_prevLift, _curLift, alpha) - bias) + CreatureLook.Knock(sinceHit, _knockAway);
        _heroRoot.Visible = true;

        // A downed hero (M4) lies on the ground, greyed out, until it rises; a hit flashes it red a moment (ADR 0018).
        _sprite.Rotation = _downed ? Mathf.Pi / 2f : 0f;
        _sprite.Modulate = _downed ? new Color(0.55f, 0.55f, 0.6f, 0.85f) : CreatureLook.HitModulate(sinceHit, Colors.White);
    }

    private void UpdateMarker(GameWorld world, EntityId hero)
    {
        if (_marker is null || !world.Heroes.TryGet(hero, out Hero state))
        {
            return;
        }

        int tx = -1;
        int ty = -1;
        if (state.Activity is HeroActivity.Gathering or HeroActivity.Opening)
        {
            tx = state.TargetX;
            ty = state.TargetY;
        }
        else if (state.Activity == HeroActivity.Walking && world.Movers.TryGet(hero, out Mover mover) && mover.Goal >= 0)
        {
            tx = mover.Goal % world.Size;
            ty = mover.Goal / world.Size;
        }

        if (tx < 0 || !world.Map.Terrain.Contains(tx, ty))
        {
            _marker.Visible = false;
            return;
        }

        _marker.Mark(tx, ty, HeightAt(world, tx, ty), state.Activity is HeroActivity.Gathering or HeroActivity.Opening);
    }

    /// <summary>Diamond outline on the destination tile.</summary>
    private sealed partial class TargetMarker : Node2D
    {
        private int _x = -1;
        private int _y = -1;
        private int _height;
        private bool _gather;

        public void Mark(int x, int y, int height, bool gather)
        {
            if (_x != x || _y != y || _height != height || _gather != gather || !Visible)
            {
                _x = x;
                _y = y;
                _height = height;
                _gather = gather;
                Visible = true;
                QueueRedraw();
            }
        }

        public override void _Draw()
        {
            (int cx, int cy) = IsoProjection.TileCenter(_x, _y, _height);
            var c = new Vector2(cx, cy);
            Vector2[] ring =
            [
                c + new Vector2(0, -IsoProjection.HalfHeight),
                c + new Vector2(IsoProjection.HalfWidth, 0),
                c + new Vector2(0, IsoProjection.HalfHeight),
                c + new Vector2(-IsoProjection.HalfWidth, 0),
                c + new Vector2(0, -IsoProjection.HalfHeight),
            ];
            if (!_gather)
            {
                DrawPolyline(ring, new Color(1f, 1f, 1f, 0.8f), 1f);
                return;
            }

            // Wave 1a: what the hero goes to gather or open is marked plainly — a gold diamond and a cross-hair around it.
            var gold = new Color(1f, 0.85f, 0.3f, 0.95f);
            DrawPolyline(ring, gold, 2f);
            float r = IsoProjection.HalfWidth + 6;
            float s = IsoProjection.HalfHeight + 4;
            DrawLine(c + new Vector2(-r, 0), c + new Vector2(-r + 7, 0), gold, 2f);
            DrawLine(c + new Vector2(r, 0), c + new Vector2(r - 7, 0), gold, 2f);
            DrawLine(c + new Vector2(0, -s), c + new Vector2(0, -s + 4), gold, 2f);
            DrawLine(c + new Vector2(0, s), c + new Vector2(0, s - 4), gold, 2f);
        }
    }
}
