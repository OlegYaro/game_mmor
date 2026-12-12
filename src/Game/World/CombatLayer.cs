using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Heroes;
using Core.Residents;
using Core.Siege.Engines;
using Core.Sim;
using Game.Battle;
using Godot;

namespace Game.World;

/// <summary>
/// The war on the map (M4, ADR 0014 С2; iteration 2, Б3, 03_combat_design §2): enemy fighters (combatants that are neither a
/// resident nor the hero) and the player's own engines, the blows of every fighter and the shots in flight. Reads Core state only.
/// Enemy sprites are y-sorted with the other creatures and interpolated like <see cref="ResidentLayer"/> does: once per Core tick a
/// sprite starts from where it is drawn and moves over the tick duration to where the fighter will be on the next tick
/// (<see cref="WalkPreview.TryNextPosition"/>). The art is <c>enemy_{unit}_walk_{dir}</c> and <c>enemy_{unit}_work_{dir}</c>; units
/// without cells of their own use the orc rider (a wolf rider) or the orc warrior, tinted by faction. Sprites are pooled.
/// </summary>
/// <remarks>
/// Iteration 2 (Б3): what is played comes from Core's channel of hits (<see cref="CombatFeed"/>, read after the last
/// <see cref="CombatHit.Seq"/> seen, so nothing is lost at ×4), for every fighter — enemies here, residents and the hero through
/// <see cref="OffsetOf"/>, <see cref="ModulateOf"/>, <see cref="IsStopped"/> and <see cref="FallOf"/>: a blow lunges the striker
/// <see cref="LifeMath.LungePixels"/> at its foe and plays its strike cell once, in step with the blow; the struck one flashes white
/// for a frame, then red, and is pushed back 3 or 6 px; a parried blow (the lower quarter of the roll) throws sparks; the blow that
/// kills holds both animations <see cref="LifeMath.HitStopSeconds"/> and the body falls away from it (<see cref="Bodies"/>). Arrows
/// fly on an arc of <see cref="LifeMath.ArcHeight"/> with a shadow on the ground, for the flight time Core gave them, and stay in
/// their target <see cref="LifeMath.StuckArrowSeconds"/>; a shot stopped by cover throws splinters; a charge kicks up dust. The
/// shared <see cref="CrowdSolver"/> then keeps the drawn bodies of different sides at least <see cref="CrowdSolver.MinGap"/> apart.
/// Over a squad (the player's squads, a raid's party, the fighters of no squad by block of <see cref="LoneBlockTiles"/>) a plaque of <see cref="PlaqueWidth"/>×<see cref="PlaqueHeight"/>
/// tells who stands, who fell, its health and whether it flees; the bars of their own are left to the hero and the engines. From a
/// zoom of <see cref="OutlineZoom"/> the fighters drawn here get a 1 px outline of their side (<c>creature.gdshader</c>).
/// </remarks>
public partial class CombatLayer : Node2D
{
    /// <summary>Prefix of the art id of an enemy fighter set (<c>enemy_{unit}</c>).</summary>
    public const string ArtPrefix = "enemy_";

    /// <summary>Art id of the set every unit without one of its own falls back to.</summary>
    public const string FallbackArtId = "enemy_orc_warrior";

    /// <summary>Wave 5b-1: prefix of the cells of the player's own siege engines (<c>own_ram_walk_se</c>…), by the unit's engine kind.</summary>
    public const string OwnEnginePrefix = "own_";

    /// <summary>Width of a health bar (the hero's, an engine's) in pixels.</summary>
    public const float BarWidth = 14f;

    /// <summary>Height of a health bar in pixels.</summary>
    public const float BarHeight = 3f;

    /// <summary>Height of an engine's set-up or reload gauge in pixels.</summary>
    public const float GaugeHeight = 2f;

    /// <summary>Pixels from the feet up to the health bar (just above the head of a doll cell).</summary>
    public const float BarRise = 28f;

    /// <summary>Width of a squad's plaque in pixels (03_combat_design §2.6).</summary>
    public const float PlaqueWidth = 28f;

    /// <summary>Step 4 wave 4.8 (VIS-20): height in pixels of each of the two bars (strength, morale) under a banner's cloth.</summary>
    public const float BannerBarHeight = 2f;

    /// <summary>Height of a squad's plaque in pixels.</summary>
    public const float PlaqueHeight = 6f;

    /// <summary>Pixels from the highest feet of a squad up to its plaque.</summary>
    public const float PlaqueRise = 34f;

    /// <summary>Tiles of the square blocks the fighters of no squad are put together by for a plaque.</summary>
    public const int LoneBlockTiles = 8;

    /// <summary>Q18: seconds a squad's banner stays up after its last fighter with a foe (so it does not blink between blows).</summary>
    public const double BannerHoldSeconds = 6.0;

    /// <summary>Zoom from which the fighters drawn here get the outline of their side.</summary>
    public const float OutlineZoom = 2f;

    /// <summary>Pixels above the feet an arrow leaves the bow and strikes (the chest).</summary>
    public const float ChestPixels = 12f;

    /// <summary>Height of a catapult stone's arc in pixels.</summary>
    public const float StoneArcPixels = 40f;

    /// <summary>Height of a ballista bolt's arc in pixels (almost straight).</summary>
    public const float BoltArcPixels = 2f;

    /// <summary>Opacity of a fleeing fighter (03_combat_design §2.5).</summary>
    public const float FleeingAlpha = 0.7f;

    /// <summary>Most particle bursts of one kind on the screen at once (the pool's bound).</summary>
    public const int BurstsPerKind = 8;

    /// <summary>Sparks of a parried blow.</summary>
    public const int SparkParticles = 6;

    /// <summary>Puffs of dust where a charging squad strikes.</summary>
    public const int ChargeDustParticles = 12;

    /// <summary>Seconds the dust of a charge lasts.</summary>
    public const double ChargeDustSeconds = 0.6;

    /// <summary>Splinters of a shot stopped by cover.</summary>
    public const int SplinterParticles = 6;

    // Seconds an effect of a blow is kept after it played out (a fall may still ask for its direction).
    private const double FxKeepSeconds = 2.0;
    private const int HitBatch = 256;

    private static readonly Color _humanTint = new(0.65f, 0.8f, 1.25f);
    private static readonly Color _arrowColor = new(0.93f, 0.85f, 0.6f);
    private static readonly Color _arrowTip = new(0.85f, 0.88f, 0.92f);
    private static readonly Color _shadowColor = new(0f, 0f, 0f, 0.35f);
    private static readonly Color _stoneColor = new(0.45f, 0.42f, 0.38f);
    private static readonly Color _boltTrail = new(1f, 1f, 1f, 0.55f);
    private static readonly Color _plaqueBack = new(0.05f, 0.05f, 0.07f, 0.85f);
    private static readonly Color _pipEmpty = new(0.3f, 0.3f, 0.32f);
    private static readonly Color _setupColor = new(0.45f, 0.72f, 1f);
    private static readonly Color _reloadColor = new(0.95f, 0.75f, 0.3f);

    // The colours of the sides: the player's, a human town's, everyone else (the orcs).
    private static readonly Color[] _sideColors = [new(0.45f, 0.72f, 1f), new(0.4f, 0.85f, 0.45f), new(0.9f, 0.28f, 0.22f)];

    private readonly Dictionary<EntityId, Slot> _slots = [];
    private readonly Stack<Slot> _free = new();
    private readonly List<EntityId> _gone = [];
    private readonly Dictionary<string, AnimSet?> _sets = [];
    private readonly List<(EntityId Entity, float Fraction)> _bars = [];
    private readonly List<(EntityId Entity, float Fraction, bool Setup)> _gauges = [];
    private readonly LifeMath.CrowdPlacer _crowd = new();
    private readonly List<LifeEvent> _events = [];
    private readonly HashSet<EntityId> _killed = [];
    private readonly LifeEvents _lifeEvents = new();
    private readonly Dictionary<EntityId, Fx> _fx = [];
    private readonly CombatHit[] _hits = new CombatHit[HitBatch];
    private readonly List<Flight> _flights = [];
    private readonly List<Stuck> _stuck = [];
    private readonly List<CpuParticles2D>[] _bursts = [[], [], []];
    private readonly int[] _burstNext = new int[3];
    private readonly CrowdSolver _solver = new();
    private readonly List<(EntityId Entity, Vector2 Feet)> _residentBodies = [];
    private readonly List<(int Owner, EntityId Entity)> _solved = [];
    private readonly Dictionary<long, Group> _groups = [];
    private readonly Stack<Group> _freeGroups = new();
    private readonly Dictionary<EntityId, long> _groupOf = [];
    private readonly Dictionary<long, int> _peaks = [];
    private readonly Dictionary<EntityId, int> _squadOf = [];
    private readonly Dictionary<int, int> _partyStart = [];
    private readonly Dictionary<int, ClanHeraldry?> _partyArms = [];
    private readonly Dictionary<(int Variant, int Side, int Colour), ShaderMaterial?> _materials = [];
    private readonly Dictionary<long, Banner> _banners = [];
    private readonly List<long> _droppedBanners = [];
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
    private long _lastSeq;
    private long _lastCombat;
    private bool _outline;
    private int _humanFaction = -1;

    /// <summary>Seconds one Core tick lasts at the current game speed (the host knows the speed); null means 1/10 s.</summary>
    public Func<double>? TickSeconds { get; set; }

    /// <summary>Where the falls of killed fighters are played (ADR 0018), or null.</summary>
    public Bodies? Bodies { get; set; }

    /// <summary>Number of enemy fighters shown.</summary>
    public int EnemyCount => _slots.Count;

    /// <summary>Number of pooled enemy sprites, shown or waiting.</summary>
    public int PoolSize => _slots.Count + _free.Count;

    /// <summary>Number of health bars drawn at the last tick (the hero and the engines below their maximum health).</summary>
    public int BarCount => _bars.Count;

    /// <summary>Wave 4a: number of engine gauges drawn at the last tick (a set-up in progress or a reload under way, under the health bar).</summary>
    public int GaugeCount => _gauges.Count;

    /// <summary>Wave 4a: the gauge of <paramref name="engine"/> as drawn (the share done, and true for a set-up, false for a reload), or null.</summary>
    public (float Fraction, bool Setup)? GaugeOf(EntityId engine)
    {
        foreach ((EntityId entity, float fraction, bool setup) in _gauges)
        {
            if (entity == engine)
            {
                return (fraction, setup);
            }
        }

        return null;
    }

    /// <summary>Number of squad plaques shown at the last tick.</summary>
    public int PlaqueCount => _groups.Values.Count(g => g.Shown);

    /// <summary>Number of projectiles in flight in Core at the last tick.</summary>
    public int ProjectileCount => _sim?.World?.Combat.Projectiles.Count ?? 0;

    /// <summary>Number of shots drawn flying now (arrows, bolts, stones).</summary>
    public int FlightCount => _flights.Count;

    /// <summary>Number of arrows drawn stuck in a target now.</summary>
    public int StuckCount => _stuck.Count;

    /// <summary>Blows and shots read from Core's channel of hits since binding (smoke tests).</summary>
    public int HitsSeen { get; private set; }

    /// <summary>Particle bursts started since binding: sparks, splinters, dust (smoke tests).</summary>
    public int BurstsStarted { get; private set; }

    /// <summary>
    /// Least distance in pixels between the drawn feet of two creatures of different sides at the last frame, among the pairs
    /// closer than twice <see cref="CrowdSolver.MinGap"/>; <see cref="float.PositiveInfinity"/> when none stood that close.
    /// </summary>
    public float MinSideGap => _solver.LastMinGap;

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
        if (hero is not null)
        {
            hero.Combat = this;
        }

        if (residents is not null)
        {
            residents.Combat = this;
        }

        _lastSeq = simulation.CombatFeed.LastSeq;
        _lastCombat = simulation.World?.LastCombatEventSequence ?? 0;
        _humanFaction = FactionIds.TryOfRace(simulation.Content, "human", out byte human) ? human : -1;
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

        foreach (List<CpuParticles2D> pool in _bursts)
        {
            foreach (CpuParticles2D burst in pool)
            {
                burst.QueueFree();
            }

            pool.Clear();
        }

        if (_hero is not null && ReferenceEquals(_hero.Combat, this))
        {
            _hero.Combat = null;
        }

        if (_residents is not null && ReferenceEquals(_residents.Combat, this))
        {
            _residents.Combat = null;
        }

        _overlay?.QueueFree();
        _overlay = null;
        _slots.Clear();
        _sets.Clear();
        _bars.Clear();
        _fx.Clear();
        _flights.Clear();
        _stuck.Clear();
        _groups.Clear();
        _groupOf.Clear();
        _peaks.Clear();
        _materials.Clear();
        _banners.Clear();
        _atlas = null;
        _sim = null;
        _art = null;
        _hero = null;
        _residents = null;
        _sampledTick = -1;
        HitsSeen = 0;
        BurstsStarted = 0;
    }

    /// <summary>Samples now and shows everything exactly there, without interpolation (after binding, tests).</summary>
    public void Sync()
    {
        if (_sim is null)
        {
            return;
        }

        ReadFeed();
        Sample();
        foreach (Slot slot in _slots.Values)
        {
            slot.Motion.Jump();
            Apply(slot, 1f);
        }

        _sinceTick = double.MaxValue;
        _alpha = 1f;
        Separate();
        _overlay?.QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (_sim is null)
        {
            return;
        }

        _clock += delta;
        _delta = delta;
        _tickSeconds = Math.Max(TickSeconds?.Invoke() ?? EntityMotion.FallbackTickSeconds, 0.001);
        ReadFeed();
        if (_sim.Tick != _sampledTick)
        {
            Sample();
            _sinceTick = 0;
        }
        else
        {
            _sinceTick += delta;
        }

        _alpha = (float)Math.Clamp(_sinceTick / _tickSeconds, 0.0, 1.0);
        UpdateOutline();
        foreach ((long key, Banner banner) in _banners)
        {
            bool fleeing = _groups.TryGetValue(key, out Group? group) && group.Fleeing * 2 > group.Alive;
            banner.Tilt = SquadColors.Tilt(banner.Tilt, fleeing, delta);
        }

        foreach (Slot slot in _slots.Values)
        {
            Apply(slot, _alpha);
            slot.Player.SpeedScale = slot.Walking && slot.Player.Cell is { } cell
                ? CellAnimation.WalkSpeedScale(cell, slot.Pace.StepTicks, slot.Pace.Rate, _tickSeconds)
                : slot.Tempo;
            if (!IsStopped(slot.Entity))
            {
                slot.Player.Advance(delta);
            }
        }

        Separate();
        Expire();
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

    /// <summary>True when a health bar is drawn over <paramref name="entity"/> (the hero or an engine, hurt, alive and shown).</summary>
    public bool HasBar(EntityId entity)
    {
        foreach ((EntityId bar, _) in _bars)
        {
            if (bar == entity && TryFeet(entity, out _))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when the plaque of the squad <paramref name="entity"/> stands in is shown (a member hurt or fallen, one drawn).</summary>
    public bool HasPlaque(EntityId entity) => _groupOf.TryGetValue(entity, out long key) && _groups.TryGetValue(key, out Group? group) && group.Shown;

    /// <summary>The fighters standing and fallen of the squad of <paramref name="entity"/> as its plaque counts them, or (0, 0).</summary>
    public (int Alive, int Total) PlaqueCountOf(EntityId entity) =>
        _groupOf.TryGetValue(entity, out long key) && _groups.TryGetValue(key, out Group? group) ? (group.Alive, group.Total) : (0, 0);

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

    /// <summary>True when the fighters drawn here show the outline of their side (from a zoom of <see cref="OutlineZoom"/>).</summary>
    public bool OutlineShown => _outline;

    /// <summary>Q18: number of squad banners up now (a squad or party with a foe in the last <see cref="BannerHoldSeconds"/>).</summary>
    public int BannerCount => _banners.Count;

    /// <summary>Q18: how far the banner of the squad of <paramref name="entity"/> has fallen (0 up, 1 down), or null without a banner.</summary>
    public float? BannerTiltOf(EntityId entity) =>
        _groupOf.TryGetValue(entity, out long key) && _banners.TryGetValue(key, out Banner? banner) ? banner.Tilt : null;

    /// <summary>Q18: the colour index of the tunic of a shown enemy fighter (<see cref="SquadColors.IndexOf"/>), or -1.</summary>
    public int ColourOf(EntityId enemy) => _slots.TryGetValue(enemy, out Slot? slot) ? slot.Colour : -1;

    /// <summary>Q28 (VIS-26): the clan arms on the banner of <paramref name="fighter"/>'s group (a raid from an orc camp), or null.</summary>
    public ClanHeraldry? ArmsOf(EntityId fighter) =>
        _groupOf.TryGetValue(fighter, out long key) && _groups.TryGetValue(key, out Group? group) ? group.Arms : null;

    /// <summary>
    /// Q18: the material of a resident of the player in look variant <paramref name="variant"/>: the tunic of its squad's
    /// colour and the outline of the player's side, or null when it is in no squad (it keeps its plain look).
    /// </summary>
    public Material? LookOf(EntityId resident, int variant)
    {
        if (_sim is null)
        {
            return null;
        }

        // Step 4 wave 4.8 (VIS-20): a regiment wears its colour of the family's palette, the garrison (a soldier of no regiment)
        // the family's field tincture, the militia linen; anyone else keeps the plain look.
        _squadOf.TryGetValue(resident, out int number);
        bool militia = Core.Raids.AlarmRules.IsMilitia(_sim, resident);
        bool soldier = _sim.World is { } world && world.Residents.TryGet(resident, out Resident r) && Game.Ui.ResidentFaces.IsSoldier(_sim, r);
        if (number <= 0 && !militia && !soldier)
        {
            return null;
        }

        return MaterialOf(variant, SquadColors.PlayerSide, FamilyCrest.WornIndex(FamilyArmsStore.Current, number, militia, soldier));
    }

    /// <summary>The ids of the enemy fighters shown, in no particular order.</summary>
    public IEnumerable<EntityId> Enemies => _slots.Keys.Where(IsForeign);

    /// <summary>
    /// Where the blows put <paramref name="entity"/> now, in pixels from where it stands: the lunge of its own blow at its foe and the
    /// push of a blow it took (zero without either). Any creature: an enemy here, a resident, the hero.
    /// </summary>
    public Vector2 OffsetOf(EntityId entity)
    {
        ReadFeed();
        if (!_fx.TryGetValue(entity, out Fx? fx))
        {
            return Vector2.Zero;
        }

        double now = Now(fx);
        return (fx.LungeDir * LifeMath.Lunge(now - fx.LungeAt)) + (fx.RecoilDir * LifeMath.Knock(now - fx.HitAt, LifeMath.RecoilSeconds, fx.RecoilPixels));
    }

    /// <summary>The modulate of <paramref name="entity"/> now: white for one frame after a blow that hurt it, then fading red, times <paramref name="tint"/>.</summary>
    public Color ModulateOf(EntityId entity, Color tint)
    {
        ReadFeed();
        if (!_fx.TryGetValue(entity, out Fx? fx) || !fx.Hurt)
        {
            return tint;
        }

        double since = Now(fx) - fx.HitAt;
        // Q25: at «Тряска и вспышки: нет» a blow keeps its red tint but never flashes white.
        return since >= 0 && since < LifeMath.WhiteFlashSeconds && ShakeRules.WhiteFlash(Sim.UserSettings.Shake)
            ? new Color(2.5f, 2.5f, 2.5f) * tint
            : CreatureLook.HitModulate(since - LifeMath.WhiteFlashSeconds, tint);
    }

    /// <summary>True while the blow that killed holds the animation of <paramref name="entity"/> (the hit-stop of the striker and the struck).</summary>
    public bool IsStopped(EntityId entity)
    {
        ReadFeed();
        return _fx.TryGetValue(entity, out Fx? fx) && _clock < fx.StopUntil;
    }

    /// <summary>How <paramref name="entity"/> falls: away from the blow that killed it (a unit screen direction) after the hit-stop; zero and 0 when unknown.</summary>
    public (Vector2 Away, double Hold) FallOf(EntityId entity)
    {
        ReadFeed();
        return _fx.TryGetValue(entity, out Fx? fx) && fx.Killed ? (fx.FallAway, Math.Max(0, fx.StopUntil - _clock)) : (Vector2.Zero, 0.0);
    }

    // Reads the hits Core wrote since the last one seen: blows, shots leaving and landing, and the charges of the combat events.
    private void ReadFeed()
    {
        if (_sim?.World is not { } world || _art is null
            || (_sim.CombatFeed.LastSeq == _lastSeq && world.LastCombatEventSequence == _lastCombat))
        {
            return; // nothing new: the residents and the hero ask once per creature and frame
        }

        CombatFeed feed = _sim.CombatFeed;
        while (feed.LastSeq > _lastSeq)
        {
            int count = feed.ReadSince(_lastSeq, _hits);
            if (count == 0)
            {
                _lastSeq = feed.LastSeq;
                break;
            }

            for (int i = 0; i < count; i++)
            {
                Take(world, _hits[i]);
            }

            _lastSeq = _hits[count - 1].Seq;
        }

        foreach (CombatEvent e in world.CombatEvents)
        {
            if (e.Sequence > _lastCombat && e.Kind == CombatEventKind.SquadCharged && TryFeet(e.Subject, out Vector2 a) && TryFeet(e.Other, out Vector2 b))
            {
                Burst(BurstKind.Dust, (a + b) / 2);
            }
        }

        _lastCombat = world.LastCombatEventSequence;
    }

    private void Take(GameWorld world, in CombatHit hit)
    {
        HitsSeen++;
        Vector2 from = FeetOf(world, hit.Attacker, hit.FromTile);
        Vector2 to = FeetOf(world, hit.Target, hit.ToTile);
        Vector2 way = to - from;
        Vector2 dir = way.LengthSquared() > 0.01f ? way.Normalized() : new Vector2(2, 1).Normalized();
        if (hit.FlightTicks > 0 && hit.Kind is HitKind.Arrow or HitKind.Bolt or HitKind.Stone)
        {
            // A shot leaves: it flies the ticks Core gave it, on its arc.
            int tiles = TileDistance(world, hit.FromTile, hit.ToTile);
            float height = hit.Kind switch
            {
                HitKind.Stone => StoneArcPixels,
                HitKind.Bolt => BoltArcPixels,
                _ => LifeMath.ArcHeight(tiles),
            };
            _flights.Add(new Flight(hit.Kind, hit.Target, from, to, height, _clock, hit.FlightTicks * _tickSeconds));
            return;
        }

        if (hit.Kind == HitKind.Covered)
        {
            Burst(BurstKind.Splinters, to - new Vector2(0, ChestPixels));
            return;
        }

        if (hit.Kind is HitKind.Melee or HitKind.Ram && hit.Attacker != EntityId.None)
        {
            Fx striker = FxOf(hit.Attacker);
            striker.LungeAt = _clock;
            striker.LungeDir = dir;
            Strike(hit.Attacker);
        }

        if (hit.Target == EntityId.None)
        {
            return;
        }

        Fx struck = FxOf(hit.Target);
        if (hit.Damage > 0)
        {
            struck.HitAt = _clock;
            struck.Hurt = true;
            struck.RecoilDir = dir;
            struck.RecoilPixels = LifeMath.RecoilPixels(hit.Damage, _sim!.World!.Combatants.Has(hit.Target) ? Combatants.MaxHp(_sim, hit.Target) : hit.Damage);
        }

        if (hit.Kind == HitKind.Melee && !hit.Killed && LifeMath.IsParry(hit.Damage, hit.RollMin, hit.RollMax))
        {
            Burst(BurstKind.Sparks, ((from + to) / 2) - new Vector2(0, ChestPixels));
        }

        if (hit.Kind == HitKind.Arrow && hit.Damage > 0 && !hit.Killed)
        {
            uint h = LifeMath.Hash((int)(hit.Seq & 0x7FFFFFFF), 7);
            var offset = new Vector2((int)(h % 7) - 3, -8 - (int)((h / 7) % 8));
            _stuck.Add(new Stuck(hit.Target, offset, dir, _clock + LifeMath.StuckArrowSeconds));
        }

        if (hit.Killed)
        {
            // The hit-stop: the striker and the struck hold a moment; the body then falls away from the blow.
            struck.Killed = true;
            struck.FallAway = dir;
            Stop(struck);
            if (hit.Attacker != EntityId.None)
            {
                Stop(FxOf(hit.Attacker));
            }
        }
    }

    private void Stop(Fx fx)
    {
        fx.StopAt = _clock;
        fx.StopUntil = _clock + (LifeMath.HitStopSeconds * ShakeRules.HitStop(Sim.UserSettings.Shake)); // Q25: «Тряска и вспышки».
    }

    // A shown enemy strikes: its strike cell plays once from the start, in step with the blow (not round and round).
    private void Strike(EntityId attacker)
    {
        if (!_slots.TryGetValue(attacker, out Slot? slot))
        {
            return;
        }

        slot.StrikeAt = _clock;
        AtlasCell strike = (slot.Set.Strike ?? slot.Set.Work)[(int)slot.Facing];
        slot.Player.Play(slot.Set.Walk[(int)slot.Facing], animate: false);
        slot.Player.Play(strike, animate: true, loop: false);
        slot.Sprite.Offset = -new Vector2(strike.Origin.X, strike.Origin.Y);
    }

    private Fx FxOf(EntityId entity)
    {
        if (!_fx.TryGetValue(entity, out Fx? fx))
        {
            fx = new Fx();
            _fx[entity] = fx;
        }

        fx.Touched = _clock;
        return fx;
    }

    // The clock of an effect: frozen while its hit-stop holds.
    private double Now(Fx fx) => _clock < fx.StopUntil ? fx.StopAt : _clock;

    // Forgets the effects that played out, the arrows that landed or fell out, the bursts that finished.
    private void Expire()
    {
        _gone.Clear();
        foreach (KeyValuePair<EntityId, Fx> pair in _fx)
        {
            if (_clock - pair.Value.Touched > FxKeepSeconds)
            {
                _gone.Add(pair.Key);
            }
        }

        foreach (EntityId entity in _gone)
        {
            _fx.Remove(entity);
        }

        _flights.RemoveAll(f => _clock - f.Start >= f.Seconds);
        _stuck.RemoveAll(s => _clock >= s.Until || _sim?.World?.Combatants.Has(s.Target) != true);
    }

    // The point the feet of a fighter are drawn at, else the middle of the tile it struck from or at (lifted by the ground there).
    private Vector2 FeetOf(GameWorld world, EntityId entity, int tile)
    {
        if (entity != EntityId.None && TryFeet(entity, out Vector2 feet))
        {
            return feet;
        }

        if (tile < 0 || _art is null)
        {
            return entity != EntityId.None && _sim!.Positions.TryGet(entity, out Position at) ? EntityMotion.GroundPoint(at) : Vector2.Zero;
        }

        int x = tile % world.Size;
        int y = tile / world.Size;
        const int Units = Core.Entities.Position.UnitsPerTile;
        var middle = new Core.Entities.Position((x * Units) + (Units / 2), (y * Units) + (Units / 2));
        return EntityMotion.GroundPoint(middle) - new Vector2(0, EntityMotion.Lift(world, _art, x, y));
    }

    private static int TileDistance(GameWorld world, int from, int to) =>
        from < 0 || to < 0 ? 0 : LifeMath.Chebyshev(from % world.Size, from / world.Size, to % world.Size, to / world.Size);

    // Reads every combatant at the current tick: enemy fighters get (or keep) a slot, squads their plaques, the hero and engines bars.
    private void Sample()
    {
        if (_sim?.World is not { } world || _art is null)
        {
            return;
        }

        _sampledTick = _sim.Tick;
        _stamp++;
        _bars.Clear();
        _gauges.Clear();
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

        // Only the fighters that stand count for a crowd: one walking by moves nobody.
        _crowd.Begin();
        for (int i = 0; i < entities.Length; i++)
        {
            if (!world.Residents.Has(entities[i]) && !world.Heroes.Has(entities[i]) && _sim.Positions.TryGet(entities[i], out Position p)
                && world.Fog.GetState(p.TileX, p.TileY) != FogState.Unknown
                && !(world.Movers.TryGet(entities[i], out Mover mover) && mover.NextTile >= 0))
            {
                _crowd.Stand((p.TileY * world.Size) + p.TileX, entities[i].Index);
            }
        }

        _crowd.Resolve();

        for (int i = 0; i < entities.Length; i++)
        {
            EntityId entity = entities[i];
            if (world.Residents.Has(entity) || world.Heroes.Has(entity))
            {
                continue;
            }

            SampleEnemy(world, entity, combatants[i]);
        }

        if (Bodies is not null && _atlas is not null)
        {
            foreach (EntityId dead in _killed)
            {
                if (_slots.TryGetValue(dead, out Slot? slot) && slot.Set.Death is { } death && slot.Root.Visible)
                {
                    (Vector2 away, double hold) = FallOf(dead);
                    Bodies.Start(death[(int)slot.Facing], _atlas, slot.Root.Position, slot.Sprite.Position, slot.Sprite.Material, slot.Tint, away, hold);
                    slot.Root.Visible = false;
                }
            }
        }

        Recycle();
        SampleGroups(world, entities, combatants);
    }

    // The plaques of the squads (the player's squads, a raid's party, a lone fighter) and the bars of the hero and the engines.
    private void SampleGroups(GameWorld world, ReadOnlySpan<EntityId> entities, Span<Combatant> combatants)
    {
        foreach (Group group in _groups.Values)
        {
            group.Members.Clear();
            _freeGroups.Push(group);
        }

        _groups.Clear();
        _groupOf.Clear();
        _squadOf.Clear();
        foreach (SquadRecord squad in Squads.Of(_sim!))
        {
            foreach (EntityId unit in squad.Members)
            {
                _squadOf[unit] = squad.Number;
            }
        }

        _partyStart.Clear();
        _partyArms.Clear();
        foreach (PartyRecord party in world.Factions.Parties)
        {
            _partyStart[party.Id] = party.InitialCount;
            _partyArms[party.Id] = ClanCrest.OfParty(_sim!, party.Id); // Q28: the camp a raid set out from
        }

        for (int i = 0; i < entities.Length; i++)
        {
            EntityId entity = entities[i];
            Combatant combatant = combatants[i];
            if (combatant.Hp <= 0)
            {
                continue;
            }

            int max = Combatants.MaxHp(_sim!, entity);
            if (world.Heroes.Has(entity) || _sim!.Content.Get<UnitDef>(combatant.Unit).Engine is not null)
            {
                if (EngineReadouts.Of(_sim!, entity) is { } engine && engine.State is EngineState.SettingUp or EngineState.Reloading && engine.Shoots)
                {
                    _gauges.Add((entity, engine.ProgressPermille / 1000f, engine.State == EngineState.SettingUp));
                }

                if (combatant.Hp < max)
                {
                    _bars.Add((entity, Math.Clamp((float)combatant.Hp / max, 0f, 1f)));
                }

                continue;
            }

            long key;
            int total;
            int colour = 0;
            ClanHeraldry? arms = null;
            if (_squadOf.TryGetValue(entity, out int number))
            {
                key = (1L << 40) | (uint)number;
                total = 0;
                colour = FamilyCrest.WornIndex(FamilyArmsStore.Current, number, Core.Raids.AlarmRules.IsMilitia(_sim!, entity), soldier: false);
            }
            else if (world.PartyMembers.TryGet(entity, out PartyMember member))
            {
                key = (2L << 40) | (uint)member.Party;
                total = _partyStart.GetValueOrDefault(member.Party);
                arms = _partyArms.GetValueOrDefault(member.Party);
                colour = arms?.Paint ?? SquadColors.IndexOf(SideOf(combatant.Faction), member.Party + 1);
            }
            else
            {
                // Fighters of no squad (a camp's garrison, the guards at their posts) stand together by side and block of the map,
                // so a wall of them gets one plaque, not one each; nobody is counted fallen there (a block keeps no roll).
                int block = _sim!.Positions.TryGet(entity, out Core.Entities.Position at)
                    ? ((at.TileY / LoneBlockTiles) * ((world.Size / LoneBlockTiles) + 1)) + (at.TileX / LoneBlockTiles)
                    : 0;
                key = (3L << 40) | ((long)SideOf(combatant.Faction) << 32) | (uint)block;
                total = 0;
                colour = combatant.Faction == FactionIds.Player ? FamilyCrest.PrimaryColour : 0; // the garrison wears the family's colour
            }

            if (!_groups.TryGetValue(key, out Group? group))
            {
                group = _freeGroups.Count > 0 ? _freeGroups.Pop() : new Group();
                group.Alive = 0;
                group.Hp = 0;
                group.MaxHp = 0;
                group.Fleeing = 0;
                group.Total = total;
                group.Side = SideOf(combatant.Faction);
                group.Colour = colour;
                group.Arms = arms;
                group.Engaged = false;
                group.Shown = false;
                _groups[key] = group;
            }

            bool fleeing = (combatant.Flags & CombatantConditions.Fleeing) != 0;
            group.Members.Add(entity);
            group.Alive++;
            group.Hp += combatant.Hp;
            group.MaxHp += max;
            group.Fleeing += fleeing ? 1 : 0;
            group.Engaged |= fleeing || combatant.Target != EntityId.None;
            _groupOf[entity] = key;
        }

        UpdateBanners();

        foreach ((long key, Group group) in _groups)
        {
            // A squad of the player remembers how many it had (Core keeps only the living): the fallen are the difference.
            if (key >> 40 == 1)
            {
                int peak = Math.Max(_peaks.GetValueOrDefault(key), group.Alive);
                _peaks[key] = peak;
                group.Total = peak;
            }

            group.Total = Math.Max(group.Total, group.Alive);
            group.Shown = (group.Alive < group.Total || group.Hp < group.MaxHp) && group.Members.Exists(m => TryFeet(m, out _));
        }
    }

    // 0: the player's side; 1: a human town; 2: everyone else (the orcs).
    private int SideOf(byte faction) => faction == FactionIds.Player ? 0 : faction == _humanFaction ? 1 : 2;

    // Q18: a squad of the player or a party raises its banner while a fighter of it has a foe or flees, and keeps it up
    // BannerHoldSeconds after; a banner whose squad is gone (all fallen, dissolved) is dropped at once.
    private void UpdateBanners()
    {
        foreach ((long key, Group group) in _groups)
        {
            if (group.Engaged && key >> 40 is 1 or 2)
            {
                if (!_banners.TryGetValue(key, out Banner? banner))
                {
                    banner = new Banner();
                    _banners[key] = banner;
                }

                banner.Until = _clock + BannerHoldSeconds;
            }
        }

        _droppedBanners.Clear();
        foreach ((long key, Banner banner) in _banners)
        {
            if (!_groups.ContainsKey(key) || _clock > banner.Until)
            {
                _droppedBanners.Add(key);
            }
        }

        foreach (long key in _droppedBanners)
        {
            _banners.Remove(key);
        }
    }

    private void SampleEnemy(GameWorld world, EntityId entity, Combatant combatant)
    {
        if (_sim is null || _art is null
            || !_sim.Positions.TryGet(entity, out Position position)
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
        float raise = EntityMotion.SiegeRaise(world, position.TileX, position.TileY);
        slot.Motion.Sample(ground.X, ground.Y, lift, raise, slot.Fresh || !slot.Root.Visible, EntityMotion.SnapDistancePixels);
        if (WalkPreview.TryNextPosition(_sim, entity, out Position next))
        {
            Vector2 nextGround = EntityMotion.GroundPoint(next);
            slot.Motion.Aim(nextGround.X, nextGround.Y, EntityMotion.Lift(world, _art, next.TileX, next.TileY), EntityMotion.SiegeRaise(world, next.TileX, next.TileY));
        }

        slot.Set = SetOf(combatant, out Color tint, out bool human);
        slot.Tint = tint;
        int side = SideOf(combatant.Faction);
        slot.Fleeing = (combatant.Flags & CombatantConditions.Fleeing) != 0;
        int variant = human ? LifeMath.Variant(entity.Index) : 0;

        // Q18: the tunic takes the colour of its party (a raid, a garrison sent out) in its side's family, else the side's first;
        // Q28 (VIS-26): a raid from an orc camp wears its clan's war paint, so every party of one camp looks alike.
        int colour = world.PartyMembers.TryGet(entity, out PartyMember party)
            ? _partyArms.GetValueOrDefault(party.Party)?.Paint ?? SquadColors.IndexOf(side, party.Party + 1)
            : 0;
        if (variant != slot.Variant || side != slot.Side || colour != slot.Colour || slot.Fresh)
        {
            slot.Variant = variant;
            slot.Side = side;
            slot.Colour = colour;
            slot.Sprite.Material = MaterialOf(variant, side, colour);
        }

        (float sx, float sy) = _crowd.PlaceOf(entity.Index);
        slot.SpotTarget = new Vector2(sx, sy);
        UpdatePose(world, slot, position, combatant);
        if (slot.Fresh)
        {
            slot.Spot = slot.SpotTarget;
        }

        slot.Fresh = false;
    }

    // Wave 5b-1: a fighter drawn here that is no enemy — the player's own siege engine (a ram is no resident).
    private bool IsForeign(EntityId entity) =>
        _sim?.World is not { } world || !world.Combatants.TryGet(entity, out Combatant c) || c.Faction != FactionIds.Player;

    // The animation set of a unit: its own cells, the orc rider for a wolf rider, the player's own engine (wave 5b-1), else the orc warrior.
    private AnimSet SetOf(Combatant combatant, out Color tint, out bool isHuman)
    {
        UnitDef unit = _sim!.Content.Get<UnitDef>(combatant.Unit);
        isHuman = combatant.Faction == _humanFaction;
        tint = isHuman ? _humanTint : Colors.White;
        string id = ArtPrefix + unit.Id;
        if (unit.Id == "wolf_rider")
        {
            id = ArtPrefix + "orc_rider";
        }
        else if (unit.Engine is { } engine && combatant.Faction == FactionIds.Player)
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

    // The material of a look variant with the outline of a side (Б3) and the tunic of a squad's colour (Q18): the variant's
    // tints, the side's colour, on from the zoom, the colour of the side's family at `colour`.
    private ShaderMaterial? MaterialOf(int variant, int side, int colour)
    {
        if (_materials.TryGetValue((variant, side, colour), out ShaderMaterial? cached))
        {
            return cached;
        }

        ShaderMaterial? material = CreatureLook.MaterialOf(variant)?.Duplicate() as ShaderMaterial;
        if (material is null && ResourceLoader.Exists(CreatureLook.ShaderPath))
        {
            material = new ShaderMaterial { Shader = GD.Load<Shader>(CreatureLook.ShaderPath) };
        }

        material?.SetShaderParameter("outline_color", _sideColors[side]);
        material?.SetShaderParameter("outline_on", _outline ? 1f : 0f);
        (float r, float g, float b) = FamilyCrest.ColourOf(FamilyArmsStore.Current, side, colour);
        material?.SetShaderParameter("tunic_color", new Vector3(r, g, b));
        if (side == SquadColors.OtherSide)
        {
            // Step 4 wave 4.8 (VIS-20): an orc's skin is 15 % lighter than a man's, so the sides read apart at a glance.
            material?.SetShaderParameter("skin_tint", new Vector3(FamilyCrest.OrcSkinLift, FamilyCrest.OrcSkinLift, FamilyCrest.OrcSkinLift));
        }
        material?.SetShaderParameter("tunic_on", 1f);
        _materials[(variant, side, colour)] = material;
        return material;
    }

    private void UpdateOutline()
    {
        bool on = IsInsideTree() && GetViewport()?.GetCamera2D() is { } camera && camera.Zoom.X >= OutlineZoom;
        if (on == _outline)
        {
            return;
        }

        _outline = on;
        foreach (ShaderMaterial? material in _materials.Values)
        {
            material?.SetShaderParameter("outline_on", on ? 1f : 0f);
        }
    }

    private void UpdatePose(GameWorld world, Slot slot, Position position, Combatant combatant)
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
            AtlasCell[] walk = slot.Fleeing && set.Panic is { } panic ? panic : set.Walk;
            slot.Player.Play(walk[(int)slot.Facing], animate: true);
        }
        else if (_sim!.Content.Get<UnitDef>(combatant.Unit) is { PackTicks: > 0 } && !EngineRules.IsSetUp(_sim, slot.Entity))
        {
            // Wave 4a: a packed engine stands limbered; while it is set up its working cells play (the winding, the loading).
            AtlasCell limber = EngineRules.SetUpTick(world, slot.Entity) >= 0 ? set.Work[(int)slot.Facing] : set.Walk[(int)slot.Facing];
            slot.Player.Play(limber, animate: EngineRules.SetUpTick(world, slot.Entity) >= 0);
        }
        else if (combatant.Target != EntityId.None && world.Combatants.Has(combatant.Target))
        {
            // Standing and fighting: face the target; the strike cell plays once per blow (Strike), the idle breath between them.
            if (_sim!.Positions.TryGet(combatant.Target, out Position target))
            {
                slot.Facing = CellAnimation.FacingOf(target.X - position.X, target.Y - position.Y, slot.Facing);
            }

            AtlasCell strike = (set.Strike ?? set.Work)[(int)slot.Facing];
            if (_clock - slot.StrikeAt < CellAnimation.LoopSeconds(strike))
            {
                slot.Player.Play(strike, animate: true, loop: false);
            }
            else if (set.Idle is { } idle)
            {
                AtlasCell standing = idle[(int)slot.Facing];
                slot.Player.Play(standing, animate: true, startSeconds: LifeMath.Phase(slot.Entity.Index, CellAnimation.LoopSeconds(standing)));
            }
            else
            {
                slot.Player.Play(strike, animate: true, startSeconds: LifeMath.Phase(slot.Entity.Index, CellAnimation.LoopSeconds(strike)));
            }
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
        slot.StrikeAt = double.NegativeInfinity;
        slot.Spot = Vector2.Zero;
        slot.Variant = -1;
        _slots[entity] = slot;
        return slot;
    }

    private void Apply(Slot slot, float alpha)
    {
        // On a wall top the root sorts lower (in front of the wall sprite) and the sprites are lifted by the same amount back.
        slot.Motion.Evaluate(alpha);
        float bias = EntityMotion.SortBias(slot.Motion.DrawnRaise);
        slot.Root.Position = new Vector2(slot.Motion.DrawnX, slot.Motion.DrawnY + bias);

        // Its own spot in the tile (none on a wall), the lunge and the recoil of the blows, the flash of a hit (Б3).
        slot.Spot = slot.Spot.Lerp(slot.Motion.DrawnRaise > 0f ? Vector2.Zero : slot.SpotTarget, Math.Min(1f, (float)_delta * 8f));
        slot.Sprite.Position = slot.Spot + OffsetOf(slot.Entity) + new Vector2(0, -slot.Motion.DrawnLift - bias);
        Color look = ModulateOf(slot.Entity, slot.Tint);
        slot.Sprite.Modulate = slot.Fleeing ? look with { A = look.A * FleeingAlpha } : look;
        slot.Root.Visible = true;
    }

    // The shared crowd of the fight: every shown creature with its side; different sides drawn closer than the gap move apart.
    private void Separate()
    {
        _solver.Begin();
        _solved.Clear();
        bool foes = false;
        foreach (Slot slot in _slots.Values)
        {
            if (slot.Root.Visible)
            {
                Vector2 feet = slot.Root.Position + slot.Sprite.Position;
                _solver.Add(feet.X, feet.Y, slot.Side);
                _solved.Add((0, slot.Entity));
                foes |= slot.Side != 0;
            }
        }

        if (!foes)
        {
            _solver.Solve();
            return;
        }

        _residentBodies.Clear();
        _residents?.CollectBodies(_residentBodies);
        foreach ((EntityId entity, Vector2 feet) in _residentBodies)
        {
            _solver.Add(feet.X, feet.Y, 0);
            _solved.Add((1, entity));
        }

        if (_hero is { HasHero: true, HeroNode: { } node, HeroSprite: { } sprite })
        {
            Vector2 feet = node.Position + sprite.Position;
            _solver.Add(feet.X, feet.Y, 0);
            _solved.Add((2, EntityId.None));
        }

        _solver.Solve();
        for (int i = 0; i < _solved.Count; i++)
        {
            (float x, float y) = _solver.PushOf(i);
            if (x == 0f && y == 0f)
            {
                continue;
            }

            var push = new Vector2(x, y);
            (int owner, EntityId entity) = _solved[i];
            switch (owner)
            {
                case 0:
                    _slots[entity].Sprite.Position += push;
                    break;
                case 1:
                    _residents?.Nudge(entity, push);
                    break;
                default:
                    _hero?.Nudge(push);
                    break;
            }
        }
    }

    private void Discard(Slot slot)
    {
        RemoveChild(slot.Root);
        slot.Root.QueueFree();
    }

    // Where the feet of a combatant are drawn (in the coordinates of this layer, which share ObjectsRoot's): the ground point
    // lifted by the tile height, the same value the sprites use. False when it is not shown.
    private bool TryFeet(EntityId entity, out Vector2 feet)
    {
        feet = default;
        if (_slots.TryGetValue(entity, out Slot? slot))
        {
            feet = slot.Root.Position + slot.Sprite.Position;
            return slot.Root.Visible;
        }

        if (_hero is { HasHero: true, HeroNode: { } heroNode } && _sim?.World?.HeroEntity == entity)
        {
            feet = heroNode.Position + (_hero.HeroSprite?.Position ?? Vector2.Zero);
            return true;
        }

        if (_residents?.NodeOf(entity) is { Visible: true } node)
        {
            feet = node.Position + (_residents.SpriteOf(entity)?.Position ?? Vector2.Zero);
            return true;
        }

        return false;
    }

    // Starts a one-shot burst of particles at a point (in this layer's coordinates) from the pool of its kind.
    private void Burst(BurstKind kind, Vector2 at)
    {
        List<CpuParticles2D> pool = _bursts[(int)kind];
        CpuParticles2D particles;
        if (pool.Count < BurstsPerKind)
        {
            particles = NewBurst(kind);
            pool.Add(particles);
            AddChild(particles);
        }
        else
        {
            particles = pool[_burstNext[(int)kind]];
            _burstNext[(int)kind] = (_burstNext[(int)kind] + 1) % BurstsPerKind;
        }

        particles.Position = at;
        particles.Restart();
        particles.Emitting = true;
        BurstsStarted++;
    }

    private static CpuParticles2D NewBurst(BurstKind kind) => kind switch
    {
        BurstKind.Sparks => new CpuParticles2D
        {
            Name = "Sparks", ZIndex = 50, Emitting = false, OneShot = true, Amount = SparkParticles, Lifetime = 0.25, Explosiveness = 1f,
            Spread = 180f, InitialVelocityMin = 30f, InitialVelocityMax = 60f, Gravity = new Vector2(0, 60f), Color = new Color(1f, 0.9f, 0.5f),
        },
        BurstKind.Splinters => new CpuParticles2D
        {
            Name = "Splinters", ZIndex = 50, Emitting = false, OneShot = true, Amount = SplinterParticles, Lifetime = 0.4, Explosiveness = 1f,
            Direction = new Vector2(0, -1), Spread = 70f, InitialVelocityMin = 20f, InitialVelocityMax = 45f, Gravity = new Vector2(0, 90f),
            ScaleAmountMin = 1f, ScaleAmountMax = 2f, Color = new Color(0.55f, 0.4f, 0.25f),
        },
        _ => new CpuParticles2D
        {
            Name = "ChargeDust", ZIndex = 50, Emitting = false, OneShot = true, Amount = ChargeDustParticles, Lifetime = ChargeDustSeconds,
            Explosiveness = 0.8f, Spread = 180f, InitialVelocityMin = 8f, InitialVelocityMax = 20f, Gravity = new Vector2(0, -4f),
            ScaleAmountMin = 2f, ScaleAmountMax = 3f, Color = new Color(0.65f, 0.58f, 0.46f, 0.6f),
        },
    };

    private void DrawOverlay(CanvasItem canvas)
    {
        if (_sim?.World is null)
        {
            return;
        }

        foreach (Flight flight in _flights)
        {
            DrawFlight(canvas, flight);
        }

        foreach (Stuck stuck in _stuck)
        {
            if (TryFeet(stuck.Target, out Vector2 feet))
            {
                Vector2 at = feet + stuck.Offset;
                canvas.DrawLine(at - (stuck.Direction * 5f), at, _arrowColor, 1f);
            }
        }

        foreach ((EntityId entity, float fraction) in _bars)
        {
            if (TryFeet(entity, out Vector2 feet))
            {
                var back = new Rect2(feet.X - (BarWidth / 2) - 1, feet.Y - BarRise - 1, BarWidth + 2, BarHeight + 2);
                canvas.DrawRect(back, _plaqueBack);
                var fill = new Rect2(feet.X - (BarWidth / 2), feet.Y - BarRise, Mathf.Max(1f, BarWidth * fraction), BarHeight);
                canvas.DrawRect(fill, HealthColor(fraction));
            }
        }

        // Wave 4a: under an engine's health bar the share of its set-up (blue) or of its reload (amber).
        foreach ((EntityId entity, float fraction, bool setup) in _gauges)
        {
            if (TryFeet(entity, out Vector2 feet))
            {
                float y = feet.Y - BarRise + BarHeight + 2f;
                canvas.DrawRect(new Rect2(feet.X - (BarWidth / 2) - 1, y - 1, BarWidth + 2, GaugeHeight + 2), _plaqueBack);
                canvas.DrawRect(new Rect2(feet.X - (BarWidth / 2), y, Mathf.Max(1f, BarWidth * fraction), GaugeHeight), setup ? _setupColor : _reloadColor);
            }
        }

        // Q18: the banners under the plaques, so a plaque is never hidden by its cloth.
        foreach ((long key, Banner banner) in _banners)
        {
            if (_groups.TryGetValue(key, out Group? group))
            {
                DrawBanner(canvas, group, banner.Tilt);
            }
        }

        // Step 4 wave 4.8 (VIS-20): a squad with its banner up shows its strength and morale on the cloth; the plaque is for the rest.
        foreach ((long key, Group group) in _groups)
        {
            if (group.Shown && !_banners.ContainsKey(key))
            {
                DrawPlaque(canvas, group);
            }
        }
    }

    // Q18 (VIS-20): a squad's banner on a pole held by its highest fighter: a swallow-tailed cloth of the squad's colour with
    // the side's colour at the hoist and a gold finial, twice the plaque's area. A fleeing squad lets it fall (tilt 0 to 1)
    // and its cloth fades.
    private void DrawBanner(CanvasItem canvas, Group group, float tilt)
    {
        Vector2 bearer = default;
        bool found = false;
        foreach (EntityId member in group.Members)
        {
            if (TryFeet(member, out Vector2 feet) && (!found || feet.Y < bearer.Y))
            {
                bearer = feet;
                found = true;
            }
        }

        if (!found)
        {
            return;
        }

        const float W = SquadColors.BannerWidth;
        const float H = SquadColors.BannerHeight;
        const float Pole = SquadColors.PoleHeight + 6f;
        var foot = new Vector2(MathF.Round(bearer.X + 4f), MathF.Round(bearer.Y - SquadColors.HandRise + 6f));
        float alpha = Mathf.Lerp(1f, SquadColors.FallenAlpha, tilt);
        FamilyArms? family = group.Side == SquadColors.PlayerSide ? FamilyArmsStore.Current : null;
        (float r, float g, float b) = FamilyCrest.ColourOf(family, group.Side, group.Colour);
        var cloth = new Color(r, g, b, alpha);
        Color shade = new(cloth.R * 0.78f, cloth.G * 0.78f, cloth.B * 0.78f, alpha);
        Color side = _sideColors[group.Side] with { A = alpha };
        if (family is { } own)
        {
            // Step 4 wave 4.8 (VIS-15): the hoist of the player's banners is the family's second colour.
            (float sr, float sg, float sb) = FamilyCrest.SecondOf(own);
            side = new Color(sr, sg, sb, alpha);
        }
        Color ink = new(0.06f, 0.05f, 0.07f, 0.9f * alpha);

        canvas.DrawSetTransform(foot, Mathf.DegToRad(SquadColors.AngleOf(tilt)), Vector2.One);
        canvas.DrawRect(new Rect2(-1, -Pole, 2, Pole), new Color(0.36f, 0.24f, 0.13f));
        float top = -Pole + 2;
        Vector2[] flag =
        [
            new(1, top), new(1 + W, top), new(1 + W - 6, top + (H / 2)), new(1 + W, top + H), new(1, top + H),
        ];
        canvas.DrawColoredPolygon(flag, cloth);
        canvas.DrawRect(new Rect2(1, top + (H / 2), W - 6, H / 2), shade);
        canvas.DrawRect(new Rect2(1, top, 3, H), side);
        canvas.DrawPolyline([.. flag, flag[0]], ink, 1f);
        if (group.Arms is { } arms)
        {
            // Q28 (VIS-26): the clan's shield on the cloth of a raid from an orc camp.
            ClanShield.Draw(canvas, new Vector2(1 + ((W - 6) / 2) + 1, top + (H / 2)), H - 2, arms, alpha);
        }
        else if (family is { } crest && group.Colour != FamilyCrest.LinenColour)
        {
            // Step 4 wave 4.8 (VIS-15): the family's shield on the cloth of a regiment.
            FamilyShield.Draw(canvas, new Vector2(1 + ((W - 6) / 2) + 1, top + (H / 2)), H - 2, crest, alpha);
        }

        // Step 4 wave 4.8 (VIS-20): under the cloth the strength (the squad's health) and the morale (the share not fleeing) of the
        // regiment, which the banner shows instead of the plaque.
        float strength = group.MaxHp <= 0 ? 0f : Math.Clamp((float)group.Hp / group.MaxHp, 0f, 1f);
        float steady = group.Alive <= 0 ? 0f : 1f - ((float)group.Fleeing / group.Alive);
        float barTop = top + H + 1;
        canvas.DrawRect(new Rect2(0, barTop - 1, W + 2, (2 * BannerBarHeight) + 1), _plaqueBack with { A = _plaqueBack.A * alpha });
        canvas.DrawRect(new Rect2(1, barTop, Mathf.Max(1f, W * strength), BannerBarHeight), HealthColor(strength) with { A = alpha });
        canvas.DrawRect(new Rect2(1, barTop + BannerBarHeight, Mathf.Max(1f, W * steady), BannerBarHeight), MoraleColor(steady) with { A = alpha });

        canvas.DrawRect(new Rect2(-2, -Pole - 3, 4, 3), new Color(0.91f, 0.79f, 0.35f));
        canvas.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    // An arrow (a bolt, a stone) on its arc, turned along it, and its shadow on the ground under it.
    private void DrawFlight(CanvasItem canvas, Flight flight)
    {
        double t = flight.Seconds <= 0 ? 1.0 : Math.Clamp((_clock - flight.Start) / flight.Seconds, 0.0, 1.0);
        Vector2 to = flight.Target != EntityId.None && TryFeet(flight.Target, out Vector2 feet) ? feet : flight.To;
        Vector2 ground = flight.From.Lerp(to, (float)t);
        Vector2 chest = new(0, -ChestPixels);
        Vector2 tip = ground + chest - new Vector2(0, LifeMath.ArcLift(t, flight.Height));
        Vector2 direction = (to - flight.From) - new Vector2(0, LifeMath.ArcSlope(t, flight.Height));
        canvas.DrawRect(new Rect2(ground.X - 1, ground.Y - 0.5f, 2, 1), _shadowColor);
        if (direction.LengthSquared() < 0.01f)
        {
            return;
        }

        direction = direction.Normalized();
        switch (flight.Kind)
        {
            case HitKind.Stone:
                canvas.DrawRect(new Rect2(tip.X - 1.5f, tip.Y - 1.5f, 3, 3), _stoneColor);
                break;
            case HitKind.Bolt:
                canvas.DrawLine(tip - (direction * 14f), tip, _boltTrail, 1f);
                canvas.DrawLine(tip - (direction * 8f), tip, _arrowTip, 1.5f);
                break;
            default:
                canvas.DrawLine(tip - (direction * 7f), tip, _arrowColor, 1.5f);
                canvas.DrawRect(new Rect2(tip.X - 1, tip.Y - 1, 2, 2), _arrowTip);
                break;
        }
    }

    // The plaque of a squad over its highest head: a pip for each fighter (filled: stands, hollow: fell), its health, its morale dot.
    private void DrawPlaque(CanvasItem canvas, Group group)
    {
        float sumX = 0;
        float top = float.MaxValue;
        int shown = 0;
        foreach (EntityId member in group.Members)
        {
            if (TryFeet(member, out Vector2 feet))
            {
                sumX += feet.X;
                top = Math.Min(top, feet.Y);
                shown++;
            }
        }

        if (shown == 0)
        {
            return;
        }

        float left = MathF.Round((sumX / shown) - (PlaqueWidth / 2));
        float y = MathF.Round(top - PlaqueRise);
        canvas.DrawRect(new Rect2(left - 1, y - 1, PlaqueWidth + 2, PlaqueHeight + 2), _plaqueBack);
        Color side = _sideColors[group.Side];
        int total = Math.Max(1, group.Total);
        float pipsWidth = PlaqueWidth - 4;
        float step = pipsWidth / total;
        float pip = Math.Max(1f, MathF.Floor(step) - (step >= 3 ? 1 : 0));
        for (int i = 0; i < total; i++)
        {
            canvas.DrawRect(new Rect2(left + MathF.Floor(i * step), y, pip, 2), i < group.Alive ? side : _pipEmpty);
        }

        float fraction = group.MaxHp <= 0 ? 0f : Math.Clamp((float)group.Hp / group.MaxHp, 0f, 1f);
        canvas.DrawRect(new Rect2(left, y + 3, Mathf.Max(1f, pipsWidth * fraction), 2), HealthColor(fraction));
        Color morale = group.Fleeing * 2 > group.Alive ? Colors.White : group.Fleeing > 0 ? new Color(0.95f, 0.85f, 0.25f) : new Color(0.35f, 0.85f, 0.35f);
        canvas.DrawRect(new Rect2(left + PlaqueWidth - 3, y + 1, 3, 3), morale);
    }

    // Step 4 wave 4.8: green while the regiment holds, amber as it wavers, white when it breaks.
    private static Color MoraleColor(float steady) => steady > 0.75f ? new Color(0.35f, 0.85f, 0.35f) : steady > 0.5f ? new Color(0.95f, 0.85f, 0.25f) : Colors.White;

    private static Color HealthColor(float fraction) => new(Mathf.Clamp(2f * (1f - fraction), 0f, 1f), Mathf.Clamp(2f * fraction, 0f, 1f), 0.15f);

    private enum BurstKind
    {
        Sparks = 0,
        Splinters = 1,
        Dust = 2,
    }

    // A shot drawn in flight (in this layer's coordinates, the feet of the shooter and of where it lands).
    private readonly record struct Flight(HitKind Kind, EntityId Target, Vector2 From, Vector2 To, float Height, double Start, double Seconds);

    // An arrow that struck and stays in its target until a moment.
    private readonly record struct Stuck(EntityId Target, Vector2 Offset, Vector2 Direction, double Until);

    // The walk and work cells of one enemy set (indexed by Facing).
    // The living-world cells (ADR 0018) are null when the art lacks them.
    private sealed record AnimSet(string ArtId, AtlasCell[] Walk, AtlasCell[] Work)
    {
        public AtlasCell[]? Idle { get; init; }

        public AtlasCell[]? Strike { get; init; }

        public AtlasCell[]? Death { get; init; }

        public AtlasCell[]? Panic { get; init; }
    }

    // What the blows do to one creature now (any layer's): its lunge, the recoil and flash of a blow it took, its hit-stop, its fall.
    private sealed class Fx
    {
        public double LungeAt = double.NegativeInfinity;
        public Vector2 LungeDir;
        public double HitAt = double.NegativeInfinity;
        public Vector2 RecoilDir;
        public float RecoilPixels;
        public bool Hurt;
        public double StopAt;
        public double StopUntil = double.NegativeInfinity;
        public bool Killed;
        public Vector2 FallAway;
        public double Touched;
    }

    // A squad as its plaque counts it.
    private sealed class Group
    {
        public readonly List<EntityId> Members = [];
        public int Alive;
        public int Total;
        public int Hp;
        public int MaxHp;
        public int Fleeing;
        public int Side;
        public int Colour;
        public ClanHeraldry? Arms;
        public bool Engaged;
        public bool Shown;
    }

    // Q18: a squad's banner that is up: until when it stays without a foe, and how far it has fallen.
    private sealed class Banner
    {
        public double Until;
        public float Tilt;
    }

    private sealed class Slot
    {
        public Node2D Root = null!;
        public Sprite2D Sprite = null!;
        public CellPlayer Player = null!;
        public AnimSet Set = null!;
        public Position LastPosition;
        public Facing Facing;
        public EntityId Entity;
        public CreatureMotion Motion;
        public long Stamp;
        public bool Fresh;
        public bool Walking;
        public bool Fleeing;
        public WalkPace Pace;
        public Color Tint = Colors.White;
        public int Variant = -1;
        public int Side;
        public int Colour = -1;
        public double Tempo = 1.0;
        public Vector2 Spot;
        public Vector2 SpotTarget;
        public double StrikeAt = double.NegativeInfinity;
    }

    /// <summary>The child that draws the shots, the bars and the plaques above the sprites.</summary>
    private sealed partial class Overlay : Node2D
    {
        public CombatLayer Host { get; set; } = null!;

        public override void _Draw() => Host.DrawOverlay(this);
    }
}
