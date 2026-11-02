using Godot;

namespace Game.World;

/// <summary>
/// The fall of a killed creature (ADR 0018, UI-038): where a resident or an enemy fighter died, its <c>death</c> cell plays
/// once (reeling, on the knees, falling, lying; no blood), the body lies <see cref="LieSeconds"/> and fades out over
/// <see cref="FadeSeconds"/>. The creature layers start a fall from the last place they drew the creature
/// (<see cref="Start"/>), when Core reports the death. Sprites are y-sorted children of the objects root and pooled.
/// </summary>
/// <remarks>A plain <see cref="Node"/> like <see cref="TreeEffects"/>: a <see cref="Node2D"/> parent would hide its sprites from the shared y-sort.</remarks>
public partial class Bodies : Node
{
    /// <summary>Seconds a body lies after its fall.</summary>
    public const double LieSeconds = 5.0;

    /// <summary>Seconds a body fades out.</summary>
    public const double FadeSeconds = 0.5;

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
    /// (<paramref name="material"/>, <paramref name="tint"/>).
    /// </summary>
    public void Start(AtlasCell death, Texture2D atlas, Vector2 ground, Vector2 sprite, Material? material, Color tint)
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
            body = new Body(node, player);
        }

        body.Player.Play(death, animate: true, loop: false);
        body.Sprite.Position = ground;
        body.Sprite.Offset = sprite - new Vector2(death.Origin.X, death.Origin.Y);
        body.Sprite.Material = material;
        body.Tint = tint;
        body.Sprite.Modulate = tint;
        body.Sprite.Visible = true;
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
            body.Player.Advance(delta);
            double lying = body.Player.Elapsed - CellAnimation.LoopSeconds(body.Player.Cell!);
            float alpha = LifeMath.BodyAlpha(lying, LieSeconds, FadeSeconds);
            if (alpha <= 0f)
            {
                body.Sprite.Visible = false;
                _bodies.RemoveAt(i);
                _free.Push(body);
                continue;
            }

            body.Sprite.Modulate = body.Tint with { A = body.Tint.A * alpha };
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

    private sealed class Body(Sprite2D sprite, CellPlayer player)
    {
        public Sprite2D Sprite { get; } = sprite;

        public CellPlayer Player { get; } = player;

        public Color Tint { get; set; } = Colors.White;
    }
}
