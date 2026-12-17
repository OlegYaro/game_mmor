using Godot;

namespace Game.World;

/// <summary>
/// The fall of a killed creature (ADR 0018, UI-038): where a resident or an enemy fighter died, its <c>death</c> cell plays
/// once (reeling, on the knees, falling, lying; no blood), the body lies <see cref="LieSeconds"/> and fades out over
/// <see cref="FadeSeconds"/>. The creature layers start a fall from the last place they drew the creature
/// (<see cref="Start"/>), when Core reports the death. Sprites are y-sorted children of the objects root and pooled.
/// Iteration 2 (Б3, 03_combat_design §2.2): the killing blow holds the fall a moment (the hit-stop), the body squashes along the
/// blow for <see cref="SquashSeconds"/>, slides <see cref="SlidePixels"/> away from the striker, kicks up dust at its feet and
/// darkens to <see cref="DarkShade"/> as it falls.
/// </summary>
/// <remarks>A plain <see cref="Node"/> like <see cref="TreeEffects"/>: a <see cref="Node2D"/> parent would hide its sprites from the shared y-sort.</remarks>
public partial class Bodies : Node
{
    /// <summary>Seconds a body lies after its fall.</summary>
    public const double LieSeconds = 8.0;

    /// <summary>Seconds a body fades out.</summary>
    public const double FadeSeconds = 0.5;

    /// <summary>Seconds the body squashes along the killing blow at the start of its fall.</summary>
    public const double SquashSeconds = 0.1;

    /// <summary>How much the squash flattens the body along the blow at its height (a share of its size).</summary>
    public const float SquashShare = 0.18f;

    /// <summary>Pixels the falling body slides away from the striker.</summary>
    public const float SlidePixels = 3f;

    /// <summary>Brightness a fallen body darkens to.</summary>
    public const float DarkShade = 0.62f;

    /// <summary>Puffs of dust at the feet of a falling body.</summary>
    public const int DustParticles = 8;

    private readonly List<Body> _bodies = [];
    private readonly Stack<Body> _free = new();
    private Node2D? _parent;

    /// <summary>Bodies shown now (falling or lying).</summary>
    public int Count => _bodies.Count;

    /// <summary>Falls started since the layer was attached (smoke test).</summary>
    public int Started { get; private set; }

    /// <summary>Raised when a fall starts, with its ground point (the sound or a reaction may follow it).</summary>
    public event Action<Vector2>? FallStarted;

    /// <summary>Puts the bodies under <paramref name="parent"/> (the objects root); clears the old ones.</summary>
    public void Attach(Node2D parent)
    {
        ArgumentNullException.ThrowIfNull(parent);
        Clear();
        _parent = parent;
    }

    /// <summary>The death cell played by the newest body, or null when there is none.</summary>
    public AtlasCell? NewestCell => _bodies.Count == 0 ? null : _bodies[^1].Player.Cell;

    /// <summary>The newest body's sprite, or null.</summary>
    public Sprite2D? NewestSprite => _bodies.Count == 0 ? null : _bodies[^1].Sprite;

    /// <summary>
    /// Starts a fall of <paramref name="death"/> (a one-shot cell of <paramref name="atlas"/>) at the root point
    /// <paramref name="ground"/> with the sprite at <paramref name="sprite"/> from it, in the look of the creature
    /// (<paramref name="material"/>, <paramref name="tint"/>), away from the killing blow along <paramref name="away"/> (a unit screen
    /// direction, zero when unknown) after a hold of <paramref name="hold"/> seconds (the hit-stop).
    /// </summary>
    public void Start(AtlasCell death, Texture2D atlas, Vector2 ground, Vector2 sprite, Material? material, Color tint, Vector2 away = default, double hold = 0)
    {
        ArgumentNullException.ThrowIfNull(death);
        ArgumentNullException.ThrowIfNull(atlas);
        if (_parent is null)
        {
            return;
        }

        if (_free.TryPop(out Body? body) && body.Player.Texture.Atlas != atlas)
        {
            body.Sprite.QueueFree();
            body = null;
        }

        if (body is null)
        {
            var player = new CellPlayer(atlas);
            var node = new Sprite2D { Name = "Body", Texture = player.Texture, Centered = false };
            _parent.AddChild(node);
            var dust = new CpuParticles2D
            {
                Name = "Dust",
                Emitting = false,
                OneShot = true,
                Amount = DustParticles,
                Lifetime = 0.5,
                Explosiveness = 0.9f,
                Direction = new Vector2(0, -1),
                Spread = 80f,
                InitialVelocityMin = 6f,
                InitialVelocityMax = 16f,
                Gravity = new Vector2(0, 14f),
                ScaleAmountMin = 1f,
                ScaleAmountMax = 2f,
                Color = new Color(0.62f, 0.55f, 0.44f, 0.7f),
            };
            node.AddChild(dust);
            body = new Body(node, player, dust);
        }

        body.Player.Play(death, animate: true, loop: false);
        body.Sprite.Position = ground;
        body.Base = sprite - new Vector2(death.Origin.X, death.Origin.Y);
        body.Sprite.Offset = body.Base;
        body.Sprite.Scale = Vector2.One;
        body.Sprite.Material = material;
        body.Tint = tint;
        body.Sprite.Modulate = tint;
        body.Sprite.Visible = true;
        body.Away = away.LengthSquared() > 0.0001f ? away.Normalized() : Vector2.Zero;
        body.Hold = Math.Max(0, hold);
        body.Age = 0;
        body.Dust.Position = sprite;
        body.Dust.Restart();
        body.Dust.Emitting = true;
        _bodies.Add(body);
        Started++;
        FallStarted?.Invoke(ground);
    }

    public override void _Process(double delta) => Advance(delta);

    public override void _ExitTree() => Clear();

    /// <summary>Moves the falls on by <paramref name="delta"/> seconds and fades and frees the old bodies; public for tests.</summary>
    public void Advance(double delta)
    {
        for (int i = _bodies.Count - 1; i >= 0; i--)
        {
            Body body = _bodies[i];
            double step = delta;
            if (body.Hold > 0)
            {
                // The hit-stop of the killing blow: the body waits a moment before it falls, then falls for the rest of the step.
                if (body.Hold >= step)
                {
                    body.Hold -= step;
                    continue;
                }

                step -= body.Hold;
                body.Hold = 0;
            }

            body.Age += step;
            body.Player.Advance(step);
            double fall = CellAnimation.LoopSeconds(body.Player.Cell!);
            double lying = body.Player.Elapsed - fall;
            float alpha = LifeMath.BodyAlpha(lying, LieSeconds, FadeSeconds);
            if (alpha <= 0f)
            {
                body.Sprite.Visible = false;
                body.Sprite.Scale = Vector2.One;
                _bodies.RemoveAt(i);
                _free.Push(body);
                continue;
            }

            // The squash along the blow, the slide away from it and the darkening as it falls.
            float squash = LifeMath.Flash(body.Age, SquashSeconds) * SquashShare;
            bool across = Math.Abs(body.Away.X) >= Math.Abs(body.Away.Y);
            body.Sprite.Scale = body.Away == Vector2.Zero ? Vector2.One : across ? new Vector2(1f - squash, 1f + (squash / 3f)) : new Vector2(1f + (squash / 3f), 1f - squash);
            float progress = fall <= 0 ? 1f : (float)Math.Clamp(body.Player.Elapsed / fall, 0.0, 1.0);
            body.Sprite.Offset = body.Base + (body.Away * SlidePixels * progress);
            float shade = Mathf.Lerp(1f, DarkShade, progress);
            body.Sprite.Modulate = new Color(body.Tint.R * shade, body.Tint.G * shade, body.Tint.B * shade, body.Tint.A * alpha);
        }
    }

    /// <summary>The ground points of the bodies shown (for tests and the review log).</summary>
    public IEnumerable<Vector2> Places => _bodies.Select(b => b.Sprite.Position);

    private void Clear()
    {
        foreach (Body body in _bodies.Concat(_free))
        {
            if (GodotObject.IsInstanceValid(body.Sprite))
            {
                body.Sprite.QueueFree();
            }
        }

        _bodies.Clear();
        _free.Clear();
        Started = 0;
    }

    private sealed class Body(Sprite2D sprite, CellPlayer player, CpuParticles2D dust)
    {
        public Sprite2D Sprite { get; } = sprite;

        public CellPlayer Player { get; } = player;

        public CpuParticles2D Dust { get; } = dust;

        public Color Tint { get; set; } = Colors.White;

        public Vector2 Base { get; set; }

        public Vector2 Away { get; set; }

        public double Hold { get; set; }

        public double Age { get; set; }
    }
}
