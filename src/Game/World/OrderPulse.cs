using Core.Geometry;
using Godot;

namespace Game.World;

/// <summary>
/// The instant answer to a hero order on the map (wave 1a, plan §2.J item 6, the owner's "the click on a tree does not work"): the
/// moment the player clicks, before the next tick and also on the pause, a ring spreads from the clicked tile — gold with a
/// cross-hair for a tree, a stone, a bush or a chest, white for the ground — and fades in <see cref="Seconds"/>. The lasting
/// target marker under the hero's goal comes from the hero layer once Core took the order.
/// </summary>
public partial class OrderPulse : Node2D
{
    /// <summary>Seconds a pulse lives.</summary>
    public const double Seconds = 0.55;

    private const int ZLayer = 111; // over the footprints (110): the answer must not hide behind a crown
    private static readonly Color _target = new(1f, 0.85f, 0.3f);
    private static readonly Color _ground = new(1f, 1f, 1f);

    private Vector2 _at;
    private bool _isTarget;
    private double _age = Seconds;

    /// <summary>Pulses shown so far (smoke test).</summary>
    public int Shown { get; private set; }

    /// <summary>True while a pulse is drawn.</summary>
    public bool Active => _age < Seconds;

    public override void _Ready()
    {
        ZIndex = ZLayer;
        ZAsRelative = false;
    }

    /// <summary>A pulse on tile (<paramref name="x"/>, <paramref name="y"/>) lifted by <paramref name="height"/> steps; <paramref name="target"/>: something the hero will gather or open.</summary>
    public void Show(int x, int y, int height, bool target)
    {
        (int px, int py) = IsoProjection.TileCenter(x, y, height);
        _at = new Vector2(px, py);
        _isTarget = target;
        _age = 0;
        Shown++;
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (_age >= Seconds)
        {
            return;
        }

        _age += delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_age >= Seconds)
        {
            return;
        }

        float t = (float)(_age / Seconds);
        float grow = 0.45f + (1.1f * (1f - ((1f - t) * (1f - t))));
        var color = new Color(_isTarget ? _target : _ground, 0.95f * (1f - t));
        float hw = IsoProjection.HalfWidth * grow;
        float hh = IsoProjection.HalfHeight * grow;
        Vector2[] ring =
        [
            _at + new Vector2(0, -hh), _at + new Vector2(hw, 0), _at + new Vector2(0, hh), _at + new Vector2(-hw, 0), _at + new Vector2(0, -hh),
        ];
        DrawPolyline(ring, color, 2f);
        if (_isTarget)
        {
            // The cross-hair: four short ticks pointing in at the target.
            float r = IsoProjection.HalfWidth * (1.3f - (0.4f * t));
            float s = IsoProjection.HalfHeight * (1.3f - (0.4f * t));
            DrawLine(_at + new Vector2(-r, 0), _at + new Vector2(-r + 6, 0), color, 2f);
            DrawLine(_at + new Vector2(r, 0), _at + new Vector2(r - 6, 0), color, 2f);
            DrawLine(_at + new Vector2(0, -s), _at + new Vector2(0, -s + 4), color, 2f);
            DrawLine(_at + new Vector2(0, s), _at + new Vector2(0, s - 4), color, 2f);
        }
    }
}
