using Core.Geometry;
using Core.Sim;
using Core.WorldGen;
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
    private WorldView? _view;

    /// <summary>The drawer of the ground particles (dust, bird shadows); the world view parents it under its ground effects.</summary>
    public Node2D Ground { get; } = new GroundDrawer { Name = "GroundParticles" };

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
                default: birds++; break;
            }
        }

        return (sparks, dust, leaves, birds);
    }

    /// <summary>Starts following <paramref name="view"/> (its camera and simulation).</summary>
    public void Attach(WorldView view)
    {
        _view = view;
        ((GroundDrawer)Ground).Source = this;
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
        QueueRedraw();
        Ground.QueueRedraw();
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
        QueueRedraw();
        Ground.QueueRedraw();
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

        if (winter)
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
        // Nothing to draw now and nothing drawn last frame: no redraw.
        if (_count > 0 || _drawn > 0)
        {
            QueueRedraw();
            Ground.QueueRedraw();
        }

        _drawn = _count;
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
            }
        }
    }

    // The ground half: dust puffs and bird shadows (drawn by GroundDrawer, which sits under the objects).
    private void DrawGround(Node2D canvas)
    {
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
            else if (q.Kind == Bird && _data is not null)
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
    }

    // Draws the ground half of the particles under the objects.
    private sealed partial class GroundDrawer : Node2D
    {
        public AmbientFx? Source { get; set; }

        public override void _Draw() => Source?.DrawGround(this);
    }
}
