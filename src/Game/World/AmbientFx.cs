using Core.Buildings;
using Core.Factions;
using Core.Geometry;
using Core.Raids;
using Core.Sim;
using Core.WorldGen;
using Game.Cinema;
using Godot;

namespace Game.World;

/// <summary>
/// The small moving things of the world (ADR 0016): sparks over burning hearths and campfires, dust under walking feet, leaves
/// falling from trees in view, flocks of birds crossing the screen with their shadows on the ground. One fixed pool of
/// particles (no allocations per frame), its size <see cref="ParticleSettings.MaxParticles"/> times the quality's share; all of
/// it drawn as 1–3 pixel rectangles by two nodes: this one in the air at <see cref="Atmosphere.AirFxZ"/> and
/// <see cref="Ground"/> (dust and bird shadows) under the objects at <see cref="Atmosphere.GroundFxZ"/>. Purely decorative:
/// the random numbers are Godot's, nothing comes back to Core.
/// </summary>
public sealed partial class AmbientFx : Node2D
{
    private const byte Spark = 0;
    private const byte Dust = 1;
    private const byte Leaf = 2;
    private const byte Bird = 3;
    private const byte Snow = 4;
    private const byte Smoke = 5;
    private const byte Crow = 6;
    private const byte Plume = 7;
    private const byte Column = 8;
    private const byte Raven = 9;

    // Step 3b wave 3б.15 (A2-39) [на глаз]: the smoke of a camp seen from a tower or the chief, over the fog — puffs a second per column (twice
    // while it gathers a raid), their life, rise and drift (pixels a second), the radius they grow from and to, the colours of a quiet camp and of
    // one gathering; the crows over a fresh trail or a fight's place — seconds between flocks over each place in view, how high over it they
    // circle (pixels) and how many fly.
    private const float ColumnPerSecond = 6f;
    private const float ColumnLife = 10f;
    private const float ColumnRise = 16f;
    private const float ColumnDrift = 3f;
    private const float ColumnRadiusFrom = 3f;
    private const float ColumnRadiusTo = 15f;
    private const double RavensEvery = 11;
    private const float RavenHeight = 26f;
    private const int RavensMin = 3;
    private const int RavensMax = 5;
    private static readonly Color _columnQuiet = new(0.34f, 0.32f, 0.30f, 0.6f);
    private static readonly Color _columnGathering = new(0.13f, 0.12f, 0.12f, 0.72f);
    private static readonly Color _columnRim = new(0.93f, 0.9f, 0.84f, 0.45f);

    // Step 3b wave 3б.3 (VIS-25) [на глаз]: the dust of a raid coming, over the fog — puffs a second per 1000 of the heat, their life,
    // rise and drift (pixels a second), the radius they grow from and to, their colour and most opacity, how far in from the view's edge
    // the plume stands when its place is off screen (share of the view's half size) and how wide it is (pixels either side).
    private const float PlumePerSecond = 14f;
    private const float PlumeLife = 6f;
    private const float PlumeRise = 16f;
    private const float PlumeDrift = 7f;
    private const float PlumeRadiusFrom = 9f;
    private const float PlumeRadiusTo = 34f;
    private const float PlumeInset = 0.3f;
    private const float PlumeSpread = 14f;
    private static readonly Color _plumeColour = new(0.36f, 0.24f, 0.14f, 0.8f);
    private static readonly Color _plumeRim = new(0.9f, 0.78f, 0.56f, 0.5f);

    // Q24 (VIS-37) [на глаз]: seconds between two looks at the raid news; smoke puffs a second per column, their life, rise and
    // drift (pixels a second), the radius they grow from and to, how far in from the edge the columns stand (share of the view's
    // half size) and how far apart (share of the view's diagonal); the colour and the most opacity of the smoke brewing and coming.
    private const double OmenLookSeconds = 1.0;
    private const float SmokePerSecond = 2.5f;
    private const float SmokeLife = 5f;
    private const float SmokeRise = 9f;
    private const float SmokeDrift = 3f;
    private const float SmokeRadiusFrom = 1.5f;
    private const float SmokeRadiusTo = 6f;
    private const float SmokeInset = 0.12f;
    private const float SmokeSpacing = 0.07f;
    private static readonly Color _smokeBrewing = new(0.42f, 0.40f, 0.38f, 0.28f);
    private static readonly Color _smokeComing = new(0.24f, 0.22f, 0.21f, 0.38f);

    // [на глаз] Crows: a flock of 3 to 6 circling over one place for 9 to 14 seconds, 14 to 26 pixels round, 1.1 to 1.6 radians a second.
    private static readonly Color _crowColour = new(0.11f, 0.10f, 0.12f);

    // A leaf spawn tries this many random tiles in view for a tree before giving up.
    private const int LeafTries = 6;

    // Crown height of a tree above its tile centre, in pixels (objects stand on a 32x32 cell with the origin at 24).
    private const float CrownHeight = 18f;

    private readonly List<(Core.Entities.EntityId Id, Vector2 Feet)> _walkers = [];
    private readonly Dictionary<Core.Entities.EntityId, Vector2> _lastPuff = [];
    private readonly List<Core.Entities.EntityId> _gone = [];
    private readonly Dictionary<ulong, Vector2> _fires = [];
    private Particle[] _pool = [];
    private int _count;
    private int _capacity;
    private int _drawn;
    private AtmosphereFile? _data;
    private Color _dustColor;
    private Color _sparkHot;
    private Color _sparkCool;
    private Color _birdColor;
    private Color[] _leafColors = [];
    private double _sparkBudget;
    private double _leafBudget;
    private double _snowBudget;
    private Color _snowColor = Colors.White;
    private double _nextFlock = -1;
    private double _nextCrows = -1;
    private double _omenLeft;
    private double _smokeBudget;
    private double _plumeBudget;
    private ApproachDust? _dust;
    private Vector2 _dustSpot;
    private Vector2 _omenSide = Vector2.Up;
    private WorldView? _view;

    // Q29 (VIS-27) [на глаз]: the trail of the last raid — footprints (dark earth), the shield lying in the grass (its height in
    // pixels, flattened), crows flying off along the trail (pixels a second, seconds between flocks while the trail is in view).
    private static readonly Color _footprint = new(0.16f, 0.12f, 0.09f, 0.55f);
    private const float ClueShieldHeight = 11f;
    private const float ClueShieldFlat = 0.5f;
    private const float ClueCrowSpeed = 24f;
    private const double ClueCrowsEvery = 30;
    private readonly List<(Vector2 At, bool Left)> _clueSteps = [];
    private RaidClueSite? _clues;
    private Vector2 _clueShield;
    private Vector2 _clueGate;
    private ClanHeraldry? _clueArms;
    private long _clueEnd = -1;
    private double _nextClueCrows;

    // Step 3b wave 3б.15 (A2-39): the columns of smoke read once a second with their ground points, the puffs each is owed, the crows' places.
    private readonly List<(SmokeColumn Column, Vector2 At)> _columns = [];
    private readonly List<double> _columnBudgets = [];
    private readonly List<Vector2> _ravenSpots = [];
    private double _nextRavens;

    // Step 3b wave 3б.18 (VIS-37): the fires at the edge of the fog at dusk with a raid coming, and the black columns over the camps and stands burnt.
    // [на глаз]: the glow's radii (pixels) and how fast it flickers; the black column's rate (puffs a second at full strength), life, rise (pixels a
    // second, more than the camp's smoke), the radius it grows to and its colour.
    private const float EdgeFireGlow = 20f;
    private const float EdgeFireFlicker = 9f;
    private const float BurntPerSecond = 9f;
    private const float BurntLife = 12f;
    private const float BurntRise = 26f;
    private const float BurntRadiusTo = 18f;
    private static readonly Color _columnBurnt = new(0.05f, 0.05f, 0.06f, 0.82f);
    private static readonly Color _edgeGlow = new(1f, 0.55f, 0.16f, 0.2f);
    private static readonly Color _edgeCore = new(1f, 0.86f, 0.4f, 0.95f);
    private readonly List<Vector2> _edgeFires = [];
    private readonly List<(BurntColumn Column, Vector2 At)> _burnt = [];
    private readonly List<double> _burntBudgets = [];

    /// <summary>Step 3b wave 3б.18: the fires lit at the edge of the fog now, in world pixels of the ground (none by day or without a raid coming).</summary>
    public IReadOnlyList<Vector2> EdgeFires => _edgeFires;

    /// <summary>Step 3b wave 3б.18: the black columns of the camps and stands burnt drawn now, with the ground point each rises from.</summary>
    public IReadOnlyList<(BurntColumn Column, Vector2 At)> BurntColumns => _burnt;

    /// <summary>When set, the tiles the fires at the edge of the fog stand on instead of the ones the raid news gives (smoke tests and review screenshots).</summary>
    public IReadOnlyList<(int X, int Y)>? ForcedEdgeFires { get; set; }

    /// <summary>When set, the burnt camps shown instead of the ones the journals give (smoke tests and review screenshots).</summary>
    public IReadOnlyList<BurntColumn>? ForcedBurnt { get; set; }

    /// <summary>Wave 3б.18: puffs of the black columns alive now.</summary>
    public int BurntPuffs()
    {
        int puffs = 0;
        for (int i = 0; i < _count; i++)
        {
            puffs += _pool[i].Kind == Column && _pool[i].Variant == 2 ? 1 : 0;
        }

        return puffs;
    }

    /// <summary>Step 3b wave 3б.15 (A2-39): the camps' smoke drawn now over the fog, with the ground point each rises from.</summary>
    public IReadOnlyList<(SmokeColumn Column, Vector2 At)> SmokeColumns => _columns;

    /// <summary>Wave 3б.15: the places the crows circle over now (world pixels of the ground).</summary>
    public IReadOnlyList<Vector2> RavenSpots => _ravenSpots;

    /// <summary>When set, the smoke shown instead of the one Core gives (smoke tests and review screenshots).</summary>
    public IReadOnlyList<SmokeColumn>? ForcedColumns { get; set; }

    /// <summary>When set, the crows' places (tiles) instead of the ones the trail and the fight give (smoke tests and review screenshots).</summary>
    public IReadOnlyList<(int X, int Y)>? ForcedRavens { get; set; }

    /// <summary>Wave 3б.15: puffs of the camps' smoke and crows over the trail alive now.</summary>
    public (int Puffs, int Ravens) SmokeCensus()
    {
        int puffs = 0, ravens = 0;
        for (int i = 0; i < _count; i++)
        {
            puffs += _pool[i].Kind == Column ? 1 : 0;
            ravens += _pool[i].Kind == Raven ? 1 : 0;
        }

        return (puffs, ravens);
    }

    /// <summary>Reads the smoke and the crows' places now, not at the next look (smoke tests and review screenshots).</summary>
    public void LookAtSmoke()
    {
        ReadSmoke();
        _nextRavens = 0; // the crows over the places now in view rise at once
    }

    /// <summary>The clues of the last raid on the ground now (Q29), or null.</summary>
    public RaidClueSite? Clues => _clues;

    /// <summary>Footprints drawn now (Q29).</summary>
    public int ClueSteps => _clues is null ? 0 : _clueSteps.Count;

    /// <summary>The arms on the dropped shield (Q29), or null when no shield lies there.</summary>
    public ClanHeraldry? ClueShieldArms => _clues is { Shield: true } ? _clueArms : null;

    /// <summary>
    /// The middle of the trail in world pixels (Q29), where the camera of the victory scene looks at the clues; null without clues.
    /// </summary>
    public Vector2? ClueSpot => _clues is null || _clueSteps.Count == 0 ? null : (_clueGate + _clueSteps[_clueSteps.Count / 2].At) / 2f;

    /// <summary>Step 3b wave 3б.17 (VIS-27): the gate the trail starts at, in world pixels; null without clues.</summary>
    public Vector2? ClueGatePoint => _clues is null ? null : _clueGate;

    /// <summary>Step 3b wave 3б.17: where the dropped shield lies, in world pixels; null when none lies there.</summary>
    public Vector2? ClueShieldPoint => _clues is { Shield: true } ? _clueShield : null;

    /// <summary>Step 3b wave 3б.17: the place <paramref name="tiles"/> tiles along the trail from the gate, in world pixels (where the crows are followed to); null without clues.</summary>
    public Vector2? ClueFlightPoint(int tiles)
    {
        if (_clues is not { } site || _view?.Simulation?.World is not { } world)
        {
            return null;
        }

        (float x, float y) = ClueSceneRules.FlightPoint(site, tiles);
        return GroundAt(world, x, y);
    }

    /// <summary>When set, the raid whose clues are shown instead of the last one Core keeps (smoke tests and review screenshots).</summary>
    public Core.Factions.LastRaidRecord? ForcedRaid { get; set; }

    /// <summary>Smoke and screenshots: the town trail the clues of <see cref="ForcedRaid"/> start from (null: the territory's edge).</summary>
    public TownTrail? ForcedTown { get; set; }

    /// <summary>
    /// Reads the clues of the last raid now, not at the next look (the raid has just ended), and returns <see cref="ClueSpot"/>; null
    /// when the quality draws no small things (nothing would lie there to look at).
    /// </summary>
    public Vector2? LookAtClues()
    {
        if (_data is null || _capacity == 0)
        {
            return null;
        }

        ReadClues(_data.Particles);
        return ClueSpot;
    }

    /// <summary>The omen of a raid shown now (Q24): its stage; tests and the smoke log read it.</summary>
    public OmenStage Omen { get; private set; }

    /// <summary>The side of the screen the omen's smoke rises on (a unit vector, y down).</summary>
    public Vector2 OmenSide => _omenSide;

    /// <summary>When set, the omen shown instead of the one the raid news gives (smoke tests and review screenshots).</summary>
    public (OmenStage Stage, Vector2 Side)? ForcedOmen { get; set; }

    /// <summary>Smoke puffs and crows alive now (Q24).</summary>
    public (int Smoke, int Crows) OmenCensus()
    {
        int smoke = 0, crows = 0;
        for (int i = 0; i < _count; i++)
        {
            smoke += _pool[i].Kind == Smoke ? 1 : 0;
            crows += _pool[i].Kind == Crow ? 1 : 0;
        }

        return (smoke, crows);
    }

    /// <summary>The drawer of the ground particles (dust, bird shadows); the world view parents it under its ground effects.</summary>
    public Node2D Ground { get; } = new GroundDrawer { Name = "GroundParticles" };

    /// <summary>
    /// Step 3b wave 3б.3 (VIS-25): the drawer of the dust of a raid coming, over the fog (<see cref="Atmosphere.OverFogZ"/>); the world view
    /// parents it there. The rest of the small things are drawn under the fog, where the unexplored land would hide this one.
    /// </summary>
    public Node2D Haze { get; } = new HazeDrawer { Name = "RaidDust", ZIndex = Atmosphere.OverFogZ, ZAsRelative = false };

    /// <summary>The dust a raid coming raises now (VIS-25), or null: the announced raid's place and how near it is.</summary>
    public ApproachDust? RaidDust => _dust;

    /// <summary>When set, the dust shown instead of the one the raid news gives (smoke tests and review screenshots).</summary>
    public ApproachDust? ForcedDust { get; set; }

    /// <summary>Puffs of the raid's dust alive now (VIS-25).</summary>
    public int PlumeCount()
    {
        int plumes = 0;
        for (int i = 0; i < _count; i++)
        {
            plumes += _pool[i].Kind == Plume ? 1 : 0;
        }

        return plumes;
    }

    /// <summary>Particles alive now.</summary>
    public int Count => _count;

    /// <summary>Particles the pool may hold at the current quality.</summary>
    public int Capacity => _capacity;

    /// <summary>
    /// Fills the list with the drawn feet of everyone walking on the map (residents and the hero); set by the game root, which
    /// knows the creature layers. Null shows no dust.
    /// </summary>
    public Action<List<(Core.Entities.EntityId Id, Vector2 Feet)>>? CollectWalkers { get; set; }

    /// <summary>Particles of each kind alive now (spark, dust, leaf, bird), for tests and the review log.</summary>
    public (int Sparks, int Dust, int Leaves, int Birds) Census()
    {
        int sparks = 0, dust = 0, leaves = 0, birds = 0;
        for (int i = 0; i < _count; i++)
        {
            switch (_pool[i].Kind)
            {
                case Spark: sparks++; break;
                case Dust: dust++; break;
                case Leaf or Snow: leaves++; break;
                case Bird: birds++; break;
            }
        }

        return (sparks, dust, leaves, birds);
    }

    /// <summary>Starts following <paramref name="view"/> (its camera and simulation).</summary>
    public void Attach(WorldView view)
    {
        _view = view;
        ((GroundDrawer)Ground).Source = this;
        ((HazeDrawer)Haze).Source = this;
    }

    /// <summary>Takes the particle numbers and the quality's share of the pool; a smaller pool drops the oldest particles.</summary>
    public void Configure(AtmosphereFile? data, float share)
    {
        int capacity = data is null ? 0 : (int)(data.Particles.MaxParticles * Math.Clamp(share, 0f, 1f));
        if (ReferenceEquals(data, _data) && capacity == _capacity)
        {
            return;
        }

        _data = data;
        _capacity = capacity;
        if (_pool.Length < capacity)
        {
            Array.Resize(ref _pool, capacity);
        }

        _count = Math.Min(_count, capacity);
        if (data is not null)
        {
            ParticleSettings p = data.Particles;
            _dustColor = Color.FromHtml(p.DustColor);
            _sparkHot = Color.FromHtml(p.SparkHot);
            _sparkCool = Color.FromHtml(p.SparkCool);
            _birdColor = Color.FromHtml(p.BirdColor);
            _leafColors = [.. p.LeafColors.Select(c => Color.FromHtml(c))];
            _snowColor = Color.FromHtml(p.SnowColor);
        }

        Visible = capacity > 0;
        Ground.Visible = capacity > 0;
        Haze.Visible = capacity > 0;
        QueueRedraw();
        Ground.QueueRedraw();
        Haze.QueueRedraw();
    }

    /// <summary>Sets (or moves) the fire at <paramref name="key"/> that throws sparks; the building layer keeps them in step with the hearths.</summary>
    public void SetFire(ulong key, Vector2 spot) => _fires[key] = spot;

    /// <summary>Drops the fire at <paramref name="key"/>.</summary>
    public void RemoveFire(ulong key) => _fires.Remove(key);

    /// <summary>Fires throwing sparks now.</summary>
    public int FireCount => _fires.Count;

    /// <summary>Drops every particle and fire (a new game).</summary>
    public void Clear()
    {
        _count = 0;
        _fires.Clear();
        _lastPuff.Clear();
        _nextFlock = -1;
        _nextCrows = -1;
        _omenLeft = 0;
        Omen = OmenStage.None;
        _clues = null;
        _clueEnd = -1;
        _clueSteps.Clear();
        _dust = null;
        _plumeBudget = 0;
        _columns.Clear();
        _columnBudgets.Clear();
        _burnt.Clear();
        _burntBudgets.Clear();
        _edgeFires.Clear();
        _ravenSpots.Clear();
        _nextRavens = 0;
        QueueRedraw();
        Ground.QueueRedraw();
        Haze.QueueRedraw();
    }

    /// <summary>Starts a flock now in the middle of the view (review screenshots; it otherwise comes by the timer from a side).</summary>
    public void LaunchFlock()
    {
        if (_data is not null && _view is not null)
        {
            Rect2 view = _view.Camera.VisibleWorldRect;
            Flock(_data.Particles, new Rect2(view.Position + (view.Size / 4), view.Size / 2));
        }
    }

    public override void _Process(double delta)
    {
        if (_data is null || _capacity == 0 || _view is null || !_view.IsBound)
        {
            return;
        }

        float dt = (float)Math.Min(delta, 0.1);
        ParticleSettings p = _data.Particles;
        Rect2 view = _view.Camera.VisibleWorldRect;
        SpawnSparks(p, view, dt);
        SpawnDust(p, view);
        // Wave 3 (К15): in winter snow falls over the whole view instead of leaves from the crowns, and no flock flies.
        bool winter = _view.Simulation is { } sim && Core.Economy.Seasons.IsWinter(sim);
        Winter = winter;
        if (winter)
        {
            SpawnSnow(p, view, dt);
        }
        else
        {
            SpawnLeaves(p, view, dt);
        }

        // Q24: the omens of a raid; while a raid is coming the songbirds keep away and only the crows fly.
        _omenLeft -= dt;
        if (_omenLeft <= 0)
        {
            _omenLeft = OmenLookSeconds;
            ReadOmen();
            ReadClues(p);
            ReadDust();
            ReadSmoke();
        }

        SpawnPlume(view, dt);
        SpawnColumns(view, dt);
        SpawnBurnt(view, dt);
        SpawnRavens(p, view, dt);
        SpawnSmoke(view, dt);
        SpawnCrows(p, view, dt);
        SpawnClueCrows(p, view, dt);
        if (winter || Omen == OmenStage.Coming)
        {
            _nextFlock = Math.Max(_nextFlock, 1);
        }
        else if (_nextFlock < 0)
        {
            _nextFlock = Mathf.Lerp(p.BirdIntervalMin, p.BirdIntervalMax, GD.Randf()) * 0.3;
        }

        _nextFlock -= dt;
        if (_nextFlock <= 0)
        {
            Flock(p, view);
            _nextFlock = Mathf.Lerp(p.BirdIntervalMin, p.BirdIntervalMax, GD.Randf());
        }

        Step(dt, view);
        // Nothing to draw now and nothing drawn last frame: no redraw (the clues of a raid keep the ground drawn while they fade).
        int drawn = _count + (_clues is null ? 0 : 1) + (_edgeFires.Count > 0 ? 1 : 0);
        if (drawn > 0 || _drawn > 0)
        {
            QueueRedraw();
            Ground.QueueRedraw();
            Haze.QueueRedraw();
        }

        _drawn = drawn;
    }

    public override void _Draw()
    {
        for (int i = 0; i < _count; i++)
        {
            ref Particle q = ref _pool[i];
            float t = q.Age / q.Life;
            Vector2 at = q.Position.Floor();
            switch (q.Kind)
            {
                case Spark:
                    DrawRect(new Rect2(at, Vector2.One), _sparkHot.Lerp(_sparkCool, t) with { A = 1f - (t * t) });
                    break;
                case Leaf:
                    Color leaf = _leafColors[q.Variant % _leafColors.Length] with { A = t > 0.8f ? (1f - t) * 5f : 1f };
                    bool flat = Mathf.Sin(q.Phase + (q.Age * 5f)) > 0f;
                    DrawRect(new Rect2(at, flat ? new Vector2(2, 1) : Vector2.One), leaf);
                    break;
                case Bird:
                    DrawBird(this, at, q, _birdColor);
                    break;
                case Snow:
                    // A flake: two pixels square, one for the far ones (a third), fading in and out.
                    float alpha = Mathf.Min(1f, Mathf.Min(t * 6f, (1f - t) * 4f)) * 0.95f;
                    DrawRect(new Rect2(at, q.Variant % 3 == 2 ? Vector2.One : new Vector2(2, 2)), _snowColor with { A = alpha });
                    break;
                case Smoke:
                    // A puff: grows as it rises, comes in fast and thins out slowly.
                    Color smoke = q.Variant == 1 ? _smokeComing : _smokeBrewing;
                    float fade = Mathf.Min(1f, Mathf.Min(t * 6f, (1f - t) * 1.4f));
                    DrawCircle(q.Position, Mathf.Lerp(SmokeRadiusFrom, SmokeRadiusTo, t), smoke with { A = smoke.A * fade });
                    break;
                case Crow:
                    DrawBird(this, at, q, _crowColour with { A = Mathf.Min(1f, Mathf.Min(t * 5f, (1f - t) * 5f)) });
                    break;
            }
        }
    }

    // The ground half: dust puffs and bird shadows (drawn by GroundDrawer, which sits under the objects).
    private void DrawGround(Node2D canvas)
    {
        DrawClues(canvas);
        for (int i = 0; i < _count; i++)
        {
            ref Particle q = ref _pool[i];
            float t = q.Age / q.Life;
            if (q.Kind == Dust)
            {
                float size = 2f + (t * 2f);
                canvas.DrawRect(new Rect2((q.Position - new Vector2(size / 2f, size / 4f)).Floor(), new Vector2(size, Mathf.Max(1f, size / 2f)).Floor()),
                    _dustColor with { A = 0.55f * (1f - t) });
            }
            else if (q.Kind is Bird or Crow && _data is not null)
            {
                DrawBird(canvas, (q.Position + new Vector2(0, q.Height)).Floor(), q, new Color(0, 0, 0, _data.Particles.BirdShadowAlpha));
            }
        }
    }

    // A bird: a 3x2 chevron, wings up or down by its flap phase.
    private static void DrawBird(Node2D canvas, Vector2 at, in Particle q, Color colour)
    {
        bool up = Mathf.Sin(q.Phase + (q.Age * 12f)) > 0f;
        canvas.DrawRect(new Rect2(at, Vector2.One), colour);
        canvas.DrawRect(new Rect2(at + new Vector2(-1, up ? -1 : 0), Vector2.One), colour);
        canvas.DrawRect(new Rect2(at + new Vector2(1, up ? -1 : 0), Vector2.One), colour);
        if (!up)
        {
            canvas.DrawRect(new Rect2(at + new Vector2(-2, 1), Vector2.One), colour);
            canvas.DrawRect(new Rect2(at + new Vector2(2, 1), Vector2.One), colour);
        }
    }

    // Moves every particle on and drops the dead ones (and those far out of view) by swapping the last one in.
    private void Step(float dt, Rect2 view)
    {
        Rect2 keep = view.Grow(Math.Max(view.Size.X, view.Size.Y));
        for (int i = 0; i < _count; i++)
        {
            ref Particle q = ref _pool[i];
            q.Age += dt;
            if (q.Kind == Leaf)
            {
                // Falling and swaying from side to side.
                q.Position += new Vector2(Mathf.Sin(q.Phase + (q.Age * 2.2f)) * 9f * dt, q.Velocity.Y * dt);
            }
            else if (q.Kind == Snow)
            {
                // Drifting down with the wind, wavering a little.
                q.Position += new Vector2(q.Velocity.X + (Mathf.Sin(q.Phase + (q.Age * 1.6f)) * 6f), q.Velocity.Y) * dt;
            }
            else if (q.Kind is Smoke or Plume or Column)
            {
                // Rising, leaning with the wind, wavering as it goes.
                q.Position += new Vector2(q.Velocity.X + (Mathf.Sin(q.Phase + (q.Age * 1.3f)) * 2f), q.Velocity.Y) * dt;
            }
            else if (q.Kind is Crow or Raven)
            {
                // Circling round a place that drifts slowly (the ring is flattened, seen from above at an angle).
                q.Center += q.Velocity * dt;
                float angle = q.Phase + (q.Spin * q.Age);
                q.Position = q.Center + new Vector2(Mathf.Cos(angle) * q.Radius, Mathf.Sin(angle) * q.Radius * 0.5f);
            }
            else
            {
                q.Position += q.Velocity * dt;
                if (q.Kind == Spark)
                {
                    q.Velocity = new Vector2(q.Velocity.X * (1f - dt), q.Velocity.Y + (6f * dt));
                }
            }

            if (q.Age >= q.Life || !keep.HasPoint(q.Position))
            {
                _pool[i] = _pool[--_count];
                i--;
            }
        }
    }

    private void SpawnSparks(ParticleSettings p, Rect2 view, float dt)
    {
        if (_fires.Count == 0)
        {
            return;
        }

        _sparkBudget += p.SparksPerSecond * dt * _fires.Count;
        foreach (Vector2 fire in _fires.Values)
        {
            if (_sparkBudget < 1)
            {
                break;
            }

            if (!view.HasPoint(fire) || GD.Randf() > 1f / Math.Max(1, _fires.Count / 4))
            {
                continue;
            }

            _sparkBudget -= 1;
            Add(new Particle
            {
                Kind = Spark,
                Position = fire + new Vector2(GD.RandRange(-2, 2), 0),
                Velocity = new Vector2((float)GD.RandRange(-6.0, 6.0), (float)GD.RandRange(-26.0, -14.0)),
                Life = p.SparkLife * (0.6f + (0.4f * GD.Randf())),
            });
        }

        _sparkBudget = Math.Min(_sparkBudget, 4);
    }

    // A puff under everyone who walked DustEvery pixels since their last one; forgets those no longer listed.
    private void SpawnDust(ParticleSettings p, Rect2 view)
    {
        if (CollectWalkers is null)
        {
            return;
        }

        _walkers.Clear();
        CollectWalkers(_walkers);
        foreach ((Core.Entities.EntityId id, Vector2 feet) in _walkers)
        {
            if (!_lastPuff.TryGetValue(id, out Vector2 last))
            {
                _lastPuff[id] = feet;
                continue;
            }

            float moved = last.DistanceTo(feet);
            if (moved < p.DustEvery)
            {
                continue;
            }

            _lastPuff[id] = feet;
            // A jump (a teleport, a building entered) is not a step.
            if (moved < p.DustEvery * 4f && view.HasPoint(feet))
            {
                Add(new Particle { Kind = Dust, Position = feet + new Vector2(0, -1), Velocity = new Vector2(0, -2f), Life = p.DustLife });
            }
        }

        if (_lastPuff.Count > _walkers.Count + 32)
        {
            _gone.Clear();
            var listed = new HashSet<Core.Entities.EntityId>(_walkers.Select(w => w.Id));
            _gone.AddRange(_lastPuff.Keys.Where(k => !listed.Contains(k)));
            foreach (Core.Entities.EntityId id in _gone)
            {
                _lastPuff.Remove(id);
            }
        }
    }

    /// <summary>True while the season is winter (snow instead of leaves; the review log reads it).</summary>
    public bool Winter { get; private set; }

    // Wave 3: snowflakes start over the view and a little above it, drift down and sideways with the wind.
    private void SpawnSnow(ParticleSettings p, Rect2 view, float dt)
    {
        _snowBudget += p.SnowPerSecond * dt * Math.Clamp(view.Size.X * view.Size.Y / (1920f * 1080f), 0.1f, 4f);
        while (_snowBudget >= 1)
        {
            _snowBudget -= 1;
            Add(new Particle
            {
                Kind = Snow,
                Position = view.Position + new Vector2(GD.Randf() * view.Size.X, (GD.Randf() * view.Size.Y * 0.9f) - 40f),
                Velocity = new Vector2(p.SnowDrift * (0.6f + (0.4f * GD.Randf())), (float)GD.RandRange(10.0, 22.0)),
                Life = p.SnowLife * (0.6f + (0.4f * GD.Randf())),
                Phase = GD.Randf() * Mathf.Tau,
                Variant = (byte)GD.RandRange(0, 255),
            });
        }
    }

    // Leaves fall from trees in view: each due leaf tries a few random tiles in the view for a tree.
    private void SpawnLeaves(ParticleSettings p, Rect2 view, float dt)
    {
        if (_view!.Simulation?.World is not { } world || _view.Chunks.Art is not { } art)
        {
            return;
        }

        // The rate is per screen at zoom 1 (1920x1080 world pixels); a wider view has more trees to drop leaves.
        _leafBudget += p.LeavesPerSecond * dt * Math.Clamp(view.Size.X * view.Size.Y / (1920f * 1080f), 0.1f, 4f);
        while (_leafBudget >= 1)
        {
            _leafBudget -= 1;
            for (int t = 0; t < LeafTries; t++)
            {
                Vector2 probe = view.Position + new Vector2(GD.Randf() * view.Size.X, GD.Randf() * view.Size.Y);
                (int x, int y) = IsoProjection.TileAtPixel((int)probe.X, (int)probe.Y);
                if (!world.Map.Terrain.Contains(x, y) || world.Tiles.GetEffectiveResource(x, y) != ResourceKind.Tree
                    || world.Fog.GetState(x, y) == Core.Fog.FogState.Unknown)
                {
                    continue;
                }

                int height = art.VisualHeight(world.Map.Terrain.GetBiome(x, y), world.Map.Terrain.GetFeatures(x, y), world.Map.Terrain.GetHeight(x, y));
                (int px, int py) = IsoProjection.TileCenter(x, y, height);
                Add(new Particle
                {
                    Kind = Leaf,
                    Position = new Vector2(px + GD.RandRange(-6, 6), py - CrownHeight + GD.RandRange(-4, 4)),
                    Velocity = new Vector2(0, (float)GD.RandRange(5.0, 9.0)),
                    Life = p.LeafLife * (0.5f + (0.5f * GD.Randf())),
                    Phase = GD.Randf() * Mathf.Tau,
                    Variant = (byte)GD.RandRange(0, 255),
                });
                break;
            }
        }
    }

    // Q24: the stage and the side of the omens from the raid news the game already gives (read only; once a second).
    private void ReadOmen()
    {
        ReadOmenNews();
        if (ForcedEdgeFires is { } forcedFires && _view?.Simulation?.World is { } fireWorld)
        {
            _edgeFires.Clear();
            foreach ((int fx, int fy) in forcedFires)
            {
                _edgeFires.Add(GroundAt(fireWorld, Math.Clamp(fx, 0, fireWorld.Size - 1), Math.Clamp(fy, 0, fireWorld.Size - 1)));
            }
        }
    }

    private void ReadOmenNews()
    {
        if (ForcedOmen is { } forced)
        {
            Omen = forced.Stage;
            _omenSide = forced.Side.LengthSquared() > 0f ? forced.Side.Normalized() : Vector2.Up;
            _edgeFires.Clear();
            return;
        }

        if (_view?.Simulation is not { World: { } world } sim || Construction.GetTerritory(sim) is not { } home)
        {
            Omen = OmenStage.None;
            _edgeFires.Clear();
            return;
        }

        RaidForecast forecast = RaidForecast.Of(sim);
        long rumourTicks = (Cinema.CinemaConfig.Shared?.RaidRumourHours ?? 0) * Math.Max(1L, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        Omen = RaidOmenRules.StageOf(forecast.Outlook, forecast.ArrivalTick, sim.Tick, rumourTicks);
        _edgeFires.Clear();
        // Step 3b, wave 3б.18 (VIS-37): the omens take the side of the real source (a camp or a stand that still stands), and at dusk with the raid
        // coming, fires are lit at the edge of the known land on that side.
        if (Omen != OmenStage.None && RaidOmenRules.SourceOf(world, forecast, home.CenterX, home.CenterY) is (int x, int y))
        {
            (float sx, float sy) = RaidOmenRules.ScreenDirection(x - home.CenterX, y - home.CenterY);
            _omenSide = new Vector2(sx, sy);
            if (Omen == OmenStage.Coming && RaidOmenRules.IsDusk(sim.Calendar, sim.Calendar.At(sim.Tick).Hour)
                && RaidOmenRules.FogEdgeOf((tx, ty) => world.Fog.GetState(tx, ty) != Core.Fog.FogState.Unknown, home.CenterX, home.CenterY, x, y) is (int ex, int ey))
            {
                foreach ((int fx, int fy) in RaidOmenRules.EdgeFireTiles(ex, ey, x - home.CenterX, y - home.CenterY))
                {
                    _edgeFires.Add(GroundAt(world, Math.Clamp(fx, 0, world.Size - 1), Math.Clamp(fy, 0, world.Size - 1)));
                }
            }
        }
    }

    // Thin columns of smoke at the edge of the view on the side of the raid, side by side along that edge.
    private void SpawnSmoke(Rect2 view, float dt)
    {
        int columns = RaidOmenRules.ColumnsOf(Omen);
        if (columns == 0)
        {
            _smokeBudget = 0;
            return;
        }

        Vector2 half = view.Size / 2f;
        (float ex, float ey) = RaidOmenRules.EdgePoint(half.X, half.Y, _omenSide.X, _omenSide.Y, Math.Min(half.X, half.Y) * SmokeInset * 2f);
        Vector2 edge = view.GetCenter() + new Vector2(ex, ey);
        Vector2 along = new Vector2(-_omenSide.Y, _omenSide.X) * view.Size.Length() * SmokeSpacing;
        _smokeBudget += SmokePerSecond * columns * dt;
        while (_smokeBudget >= 1)
        {
            _smokeBudget -= 1;
            int column = GD.RandRange(0, columns - 1);
            Vector2 at = edge + (along * (column - ((columns - 1) / 2f))) + new Vector2(GD.RandRange(-1, 1), 0);
            Add(new Particle
            {
                Kind = Smoke,
                Variant = (byte)(Omen == OmenStage.Coming ? 1 : 0),
                Position = at,
                Velocity = new Vector2(SmokeDrift * (0.6f + (0.4f * GD.Randf())), -SmokeRise * (0.8f + (0.4f * GD.Randf()))),
                Life = SmokeLife * (0.7f + (0.3f * GD.Randf())),
                Phase = GD.Randf() * Mathf.Tau,
            });
        }
    }

    // Step 3b wave 3б.3 (VIS-25): the dust of the raid coming, from the news the game already gives (read only; once a second): where the
    // raiders will appear and how near they are.
    private void ReadDust()
    {
        _dust = ForcedDust ?? (_view?.Simulation is { } sim ? RaidApproachRules.DustOf(sim) : null);
        if (_dust is { } dust && _view?.Simulation?.World is { } world)
        {
            int size = world.Size;
            _dustSpot = GroundAt(world, dust.Tile % size, dust.Tile / size);
        }
    }

    // A column of dust over the fog where the raid will appear: at that spot when it is in view, else at the view's edge on its side
    // (the unexplored land lies under the parchment, so the dust is all the player sees of the raid coming); it thickens as the raid nears.
    private void SpawnPlume(Rect2 view, float dt)
    {
        if (_dust is not { } dust)
        {
            _plumeBudget = 0;
            return;
        }

        Vector2 half = view.Size / 2f;
        float inset = Math.Min(half.X, half.Y) * PlumeInset;
        Vector2 at = _dustSpot;
        if (!view.Grow(-inset).HasPoint(at))
        {
            Vector2 toward = (at - view.GetCenter()).Normalized();
            (float ex, float ey) = RaidOmenRules.EdgePoint(half.X, half.Y, toward.X, toward.Y, inset);
            at = view.GetCenter() + new Vector2(ex, ey);
        }

        float heat = dust.HeatPermille / 1000f;
        _plumeBudget += PlumePerSecond * (0.4f + heat) * dt;
        while (_plumeBudget >= 1)
        {
            _plumeBudget -= 1;
            Add(new Particle
            {
                Kind = Plume,
                Position = at + new Vector2((float)GD.RandRange(-PlumeSpread, PlumeSpread), (float)GD.RandRange(-3.0, 3.0)),
                Velocity = new Vector2(PlumeDrift * (0.6f + (0.4f * GD.Randf())), -PlumeRise * (0.8f + (0.4f * GD.Randf()))),
                Life = PlumeLife * (0.7f + (0.3f * GD.Randf())),
                Phase = GD.Randf() * Mathf.Tau,
                Height = heat,
            });
        }
    }

    // Step 3b wave 3б.15 (A2-39): the camps' smoke Core says is seen and the crows' places, read once a second (or forced), with their ground points.
    private void ReadSmoke()
    {
        bool none = _ravenSpots.Count == 0;
        _columns.Clear();
        _ravenSpots.Clear();
        _burnt.Clear();
        if (_view?.Simulation is not { World: { } world } sim)
        {
            _columnBudgets.Clear();
            _burntBudgets.Clear();
            return;
        }

        foreach (SmokeColumn column in ForcedColumns ?? SmokeCrowRules.ColumnsOf(sim))
        {
            _columns.Add((column, GroundAt(world, column.X, column.Y)));
        }

        foreach (BurntColumn burnt in ForcedBurnt ?? SmokeCrowRules.BurntColumnsOf(sim))
        {
            _burnt.Add((burnt, GroundAt(world, burnt.X, burnt.Y)));
        }

        while (_burntBudgets.Count < _burnt.Count)
        {
            _burntBudgets.Add(0);
        }

        while (_columnBudgets.Count < _columns.Count)
        {
            _columnBudgets.Add(0);
        }

        foreach ((int x, int y) in ForcedRavens ?? SmokeCrowRules.CrowSpotsOf(sim))
        {
            _ravenSpots.Add(GroundAt(world, x, y));
        }

        // Crows that have just come to a place rise at once, not at the next flock's time.
        if (none && _ravenSpots.Count > 0)
        {
            _nextRavens = 0;
        }
    }

    // A thin column of smoke rising over the fog from every camp seen whose place is in view (or a little off it, the column leaning in); a camp
    // gathering a raid smokes twice as thick and darker.
    private void SpawnColumns(Rect2 view, float dt)
    {
        Rect2 near = view.Grow(Math.Max(view.Size.X, view.Size.Y) * 0.15f);
        for (int c = 0; c < _columns.Count; c++)
        {
            (SmokeColumn column, Vector2 at) = _columns[c];
            if (!near.HasPoint(at))
            {
                _columnBudgets[c] = 0;
                continue;
            }

            _columnBudgets[c] += ColumnPerSecond * (column.Gathering ? 2f : 1f) * dt;
            while (_columnBudgets[c] >= 1)
            {
                _columnBudgets[c] -= 1;
                Add(new Particle
                {
                    Kind = Column,
                    Variant = (byte)(column.Gathering ? 1 : 0),
                    Position = at + new Vector2((float)GD.RandRange(-1.5, 1.5), 0),
                    Velocity = new Vector2(ColumnDrift * (0.6f + (0.4f * GD.Randf())), -ColumnRise * (0.85f + (0.3f * GD.Randf()))),
                    Life = ColumnLife * (0.75f + (0.25f * GD.Randf())),
                    Phase = GD.Randf() * Mathf.Tau,
                });
            }
        }
    }

    // Step 3b wave 3б.18 (VIS-37): over every camp or stand burnt, a tall black column that thins as the hours pass: fewer puffs and a lower rise as
    // its strength falls to nothing.
    private void SpawnBurnt(Rect2 view, float dt)
    {
        Rect2 near = view.Grow(Math.Max(view.Size.X, view.Size.Y) * 0.25f);
        for (int c = 0; c < _burnt.Count; c++)
        {
            (BurntColumn column, Vector2 at) = _burnt[c];
            if (!near.HasPoint(at))
            {
                _burntBudgets[c] = 0;
                continue;
            }

            float strength = column.Permille / 1000f;
            _burntBudgets[c] += BurntPerSecond * strength * dt;
            while (_burntBudgets[c] >= 1)
            {
                _burntBudgets[c] -= 1;
                Add(new Particle
                {
                    Kind = Column,
                    Variant = 2,
                    Position = at + new Vector2((float)GD.RandRange(-2.5, 2.5), 0),
                    Velocity = new Vector2(ColumnDrift * (0.6f + (0.4f * GD.Randf())), -BurntRise * (0.5f + (0.5f * strength)) * (0.85f + (0.3f * GD.Randf()))),
                    Life = BurntLife * (0.75f + (0.25f * GD.Randf())),
                    Phase = GD.Randf() * Mathf.Tau,
                    Height = strength,
                });
            }
        }
    }

    // Crows circling over the fresh trail and the place of a fight: a small flock over every such place in view now and then.
    private void SpawnRavens(ParticleSettings p, Rect2 view, float dt)
    {
        if (_ravenSpots.Count == 0)
        {
            return;
        }

        _nextRavens -= dt;
        if (_nextRavens > 0)
        {
            return;
        }

        _nextRavens = RavensEvery;
        Rect2 near = view.Grow(Math.Max(view.Size.X, view.Size.Y) * 0.25f);
        foreach (Vector2 spot in _ravenSpots)
        {
            if (!near.HasPoint(spot))
            {
                continue;
            }

            Vector2 centre = spot - new Vector2(0, RavenHeight);
            float spin = (GD.Randf() < 0.5f ? -1f : 1f) * (1.1f + (0.5f * GD.Randf()));
            int ravens = GD.RandRange(RavensMin, RavensMax);
            for (int i = 0; i < ravens; i++)
            {
                Add(new Particle
                {
                    Kind = Raven,
                    Position = centre,
                    Center = centre + new Vector2(GD.RandRange(-3, 3), GD.RandRange(-2, 2)),
                    Velocity = new Vector2(GD.Randf() - 0.5f, GD.Randf() - 0.5f) * 2f,
                    Life = (float)RavensEvery + 2f + GD.Randf(),
                    Phase = (Mathf.Tau * i / ravens) + (GD.Randf() * 0.6f),
                    Spin = spin * (0.9f + (0.2f * GD.Randf())),
                    Radius = 9f + (8f * GD.Randf()),
                    Height = p.BirdHeight + RavenHeight,
                });
            }
        }
    }

    // The dust over the fog: a puff comes in fast, grows as it rises and thins out slowly; the nearer the raid, the denser. Wave 3б.15: the camps'
    // smoke and the crows over the trail are drawn here too, over the parchment of the unexplored land.
    private void DrawHaze(Node2D canvas)
    {
        // Step 3b wave 3б.18 (VIS-37): the fires at the edge of the fog — a warm glow that flickers, a bright core.
        double clock = Time.GetTicksMsec() / 1000.0;
        for (int f = 0; f < _edgeFires.Count; f++)
        {
            float flicker = 0.78f + (0.22f * Mathf.Sin((float)(clock * EdgeFireFlicker) + (f * 2.1f)));
            Vector2 spot = _edgeFires[f];
            canvas.DrawCircle(spot, EdgeFireGlow * flicker, _edgeGlow);
            canvas.DrawCircle(spot, EdgeFireGlow * 0.55f * flicker, _edgeGlow with { A = _edgeGlow.A * 1.6f });
            canvas.DrawCircle(spot + new Vector2(0, -1f), 3.6f * flicker, _edgeCore);
        }

        for (int i = 0; i < _count; i++)
        {
            ref Particle q = ref _pool[i];
            if (q.Kind == Column)
            {
                float ct = q.Age / q.Life;
                Color colour = q.Variant == 2 ? _columnBurnt : q.Variant == 1 ? _columnGathering : _columnQuiet;
                float thin = Mathf.Min(1f, Mathf.Min(ct * 5f, (1f - ct) * 1.5f));
                float puff = Mathf.Lerp(ColumnRadiusFrom, q.Variant == 2 ? BurntRadiusTo * (0.5f + (0.5f * q.Height)) : ColumnRadiusTo, ct);
                // A pale rim under a grey core, as the raid's dust: the smoke reads on the parchment and on the grass alike.
                canvas.DrawCircle(q.Position, puff + 1.5f, _columnRim with { A = _columnRim.A * thin * 0.5f });
                canvas.DrawCircle(q.Position, puff, colour with { A = colour.A * thin });
                continue;
            }

            if (q.Kind == Raven)
            {
                float rt = q.Age / q.Life;
                DrawBird(canvas, q.Position.Floor(), q, _crowColour with { A = Mathf.Min(1f, Mathf.Min(rt * 5f, (1f - rt) * 5f)) });
                continue;
            }

            if (q.Kind != Plume)
            {
                continue;
            }

            float t = q.Age / q.Life;
            float fade = Mathf.Min(1f, Mathf.Min(t * 5f, (1f - t) * 1.3f));
            float radius = Mathf.Lerp(PlumeRadiusFrom, PlumeRadiusTo, t);
            float density = fade * (0.6f + (0.4f * q.Height));
            // A pale rim under a dark core: the plume reads on the parchment of the unexplored land and on grass alike.
            canvas.DrawCircle(q.Position, radius, _plumeRim with { A = _plumeRim.A * density * 0.5f });
            canvas.DrawCircle(q.Position, radius * 0.86f, _plumeRim with { A = _plumeRim.A * density * 0.5f });
            canvas.DrawCircle(q.Position, radius * 0.7f, _plumeColour with { A = _plumeColour.A * density * 0.6f });
            canvas.DrawCircle(q.Position, radius * 0.45f, _plumeColour with { A = _plumeColour.A * density * 0.5f });
        }
    }

    // Q29: the clues of the last raid from the record Core keeps (read only; once a second). A new raid lays a new trail and sends
    // its crows off at once.
    private void ReadClues(ParticleSettings p)
    {
        if (_view?.Simulation is not { World: { } world } sim || Construction.GetTerritory(sim) is not { } home)
        {
            _clues = null;
            return;
        }

        long ticksPerHour = Math.Max(1L, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        // Step 3b wave 3б.3 (A2-12): the clues go on from where the town trail Core kept ends (a forced raid of a review has none).
        _clues = RaidClueRules.Of(ForcedRaid ?? world.Factions.LastRaid, world.Size, home.CenterX, home.CenterY, home.Radius, sim.Tick, ticksPerHour,
            ForcedRaid is null ? RaidTrailRules.Of(sim) : ForcedTown);
        if (_clues is not { } site || site.EndTick == _clueEnd)
        {
            return;
        }

        _clueEnd = site.EndTick;
        _clueSteps.Clear();
        foreach (ClueStep step in RaidClueRules.StepsOf(site, sim.Seed))
        {
            _clueSteps.Add((GroundAt(world, step.X, step.Y), step.Left));
        }

        (float sx, float sy) = RaidClueRules.ShieldOf(site, sim.Seed);
        _clueShield = GroundAt(world, sx, sy);
        _clueGate = GroundAt(world, site.GateX, site.GateY);
        _clueArms = ClanCrest.OfSettlement(sim, site.Source);
        LaunchClueCrows(p, site);
    }

    // The ground point of a place given in tile units (between tile centres), at the height of the tile it lies on.
    private Vector2 GroundAt(GameWorld world, float x, float y) => EntityMotion.PointOfTileUnits(world, _view?.Chunks.Art, x, y);

    // Footprints: two dark pixels each (toe and heel), and the clan's shield lying flat by the trail.
    private void DrawClues(Node2D canvas)
    {
        if (_clues is not { } site)
        {
            return;
        }

        Color mark = _footprint with { A = _footprint.A * site.Strength };
        (float dx, float dy) = RaidClueRules.ScreenDirection(site);
        Vector2 ahead = new Vector2(dx, dy) * 1.5f;
        foreach ((Vector2 at, bool _) in _clueSteps)
        {
            canvas.DrawRect(new Rect2(at.Floor(), new Vector2(2, 1)), mark);
            canvas.DrawRect(new Rect2((at + ahead).Floor(), Vector2.One), mark);
        }

        if (site.Shield && _clueArms is { } arms)
        {
            canvas.DrawSetTransform(_clueShield.Floor(), 0.35f, new Vector2(1f, ClueShieldFlat));
            ClanShield.Draw(canvas, Vector2.Zero, ClueShieldHeight, arms, site.Strength);
            canvas.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }
    }

    // The crows of the trail: a loose flock that rises at the gate and flies off the way the raid went, low and fast.
    private void LaunchClueCrows(ParticleSettings p, in RaidClueSite site)
    {
        (float dx, float dy) = RaidClueRules.ScreenDirection(site);
        Vector2 velocity = new Vector2(dx, dy) * ClueCrowSpeed;
        _nextClueCrows = ClueCrowsEvery;
        for (int i = 0; i < site.Crows; i++)
        {
            Vector2 start = _clueGate + new Vector2(GD.RandRange(-10, 10), GD.RandRange(-6, 6)) - (velocity * 0.3f * i);
            Add(new Particle
            {
                Kind = Crow,
                Position = start,
                Center = start,
                Velocity = velocity * (0.85f + (0.3f * GD.Randf())),
                Life = 10f + (3f * GD.Randf()),
                Phase = GD.Randf() * Mathf.Tau,
                Spin = (GD.Randf() < 0.5f ? -1f : 1f) * (2.5f + GD.Randf()),
                Radius = 2f + (3f * GD.Randf()),
                Height = p.BirdHeight * 1.5f,
            });
        }
    }

    // While the trail is fresh and in view, a flock flies off it now and then.
    private void SpawnClueCrows(ParticleSettings p, Rect2 view, float dt)
    {
        if (_clues is not { } site)
        {
            return;
        }

        _nextClueCrows -= dt;
        if (_nextClueCrows <= 0)
        {
            _nextClueCrows = ClueCrowsEvery;
            if (view.Grow(view.Size.X * 0.25f).HasPoint(_clueGate))
            {
                LaunchClueCrows(p, site);
            }
        }
    }

    // Crows over the fields while a raid brews or comes: a small flock circling over one place in the view.
    private void SpawnCrows(ParticleSettings p, Rect2 view, float dt)
    {
        if (Omen == OmenStage.None)
        {
            _nextCrows = -1;
            return;
        }

        if (_nextCrows < 0)
        {
            _nextCrows = 1;
        }

        _nextCrows -= dt;
        if (_nextCrows > 0)
        {
            return;
        }

        _nextCrows = Mathf.Lerp(p.BirdIntervalMin, p.BirdIntervalMax, GD.Randf()) / RaidOmenRules.CrowsFaster;
        Vector2 centre = view.Position + new Vector2(view.Size.X * (0.2f + (0.6f * GD.Randf())), view.Size.Y * (0.2f + (0.6f * GD.Randf())));
        Vector2 drift = new Vector2(GD.Randf() - 0.5f, GD.Randf() - 0.5f) * 6f;
        float life = 9f + (5f * GD.Randf());
        float spin = (GD.Randf() < 0.5f ? -1f : 1f) * (1.1f + (0.5f * GD.Randf()));
        int crows = GD.RandRange(3, 6);
        for (int i = 0; i < crows; i++)
        {
            Add(new Particle
            {
                Kind = Crow,
                Position = centre,
                Center = centre + new Vector2(GD.RandRange(-4, 4), GD.RandRange(-3, 3)),
                Velocity = drift,
                Life = life * (0.9f + (0.1f * GD.Randf())),
                Phase = (Mathf.Tau * i / crows) + (GD.Randf() * 0.6f),
                Spin = spin * (0.9f + (0.2f * GD.Randf())),
                Radius = 14f + (12f * GD.Randf()),
                Height = p.BirdHeight * 1.5f,
            });
        }
    }

    // A flock enters at one side of the view and crosses it in a loose V.
    private void Flock(ParticleSettings p, Rect2 view)
    {
        int birds = GD.RandRange(p.FlockMin, p.FlockMax);
        bool leftToRight = GD.Randf() < 0.5f;
        float y = view.Position.Y + (view.Size.Y * (0.15f + (0.6f * GD.Randf())));
        float x = leftToRight ? view.Position.X - 20f : view.End.X + 20f;
        var velocity = new Vector2(leftToRight ? p.BirdSpeed : -p.BirdSpeed, p.BirdSpeed * (GD.Randf() - 0.5f) * 0.3f);
        float life = (view.Size.X + 80f) / p.BirdSpeed;
        for (int i = 0; i < birds; i++)
        {
            int row = (i + 1) / 2;
            float side = i % 2 == 0 ? 1f : -1f;
            Add(new Particle
            {
                Kind = Bird,
                Position = new Vector2(x - (Math.Sign(velocity.X) * row * 7f), y + (side * row * 4f)),
                Velocity = velocity,
                Life = life,
                Phase = GD.Randf() * Mathf.Tau,
                Height = p.BirdHeight,
            });
        }
    }

    private void Add(in Particle particle)
    {
        if (_count < _capacity)
        {
            _pool[_count++] = particle;
        }
    }

    private struct Particle
    {
        public byte Kind;
        public byte Variant;
        public Vector2 Position;
        public Vector2 Velocity;
        public float Age;
        public float Life;
        public float Phase;
        public float Height;

        // Crows (Q24): the place they circle, radians a second and the ring's radius.
        public Vector2 Center;
        public float Spin;
        public float Radius;
    }

    // Draws the ground half of the particles under the objects.
    private sealed partial class GroundDrawer : Node2D
    {
        public AmbientFx? Source { get; set; }

        public override void _Draw() => Source?.DrawGround(this);
    }

    // Draws the dust of a raid coming over the fog.
    private sealed partial class HazeDrawer : Node2D
    {
        public AmbientFx? Source { get; set; }

        public override void _Draw() => Source?.DrawHaze(this);
    }
}
