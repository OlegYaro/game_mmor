using Core.Geometry;
using Godot;

namespace Game.Cinema;

/// <summary>
/// The border of the territory spreading out to its new radius when a new era comes (ADR 0019, moment 10): a golden ring on the
/// ground (a circle of tiles, an ellipse on screen), drawn over the fog with the territory overlay's z, growing from the old
/// radius to the new one and fading at the end. A view only.
/// </summary>
public partial class TerritoryWave : Node2D
{
    /// <summary>Z of the wave: with the territory overlay (109), under the footprints and floating text (110).</summary>
    public const int WaveZ = 109;

    private const int Segments = 96;

    private readonly Vector2[] _points = new Vector2[Segments + 1];
    private Vector2 _centre;
    private float _from;
    private float _to;
    private float _seconds;
    private float _elapsed;

    /// <summary>True while the ring grows or fades.</summary>
    public bool IsPlaying => _elapsed < _seconds;

    public override void _Ready()
    {
        ZIndex = WaveZ;
        ZAsRelative = false;
    }

    /// <summary>Grows the ring round tile (<paramref name="x"/>, <paramref name="y"/>) from one radius in tiles to another.</summary>
    public void Play(int x, int y, int fromRadius, int toRadius, float seconds)
    {
        _centre = new Vector2(x, y);
        _from = fromRadius;
        _to = toRadius;
        _seconds = Math.Max(0.1f, seconds);
        _elapsed = 0;
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (!IsPlaying)
        {
            return;
        }

        _elapsed += (float)delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!IsPlaying)
        {
            return;
        }

        float t = Math.Clamp(_elapsed / _seconds, 0f, 1f);
        float eased = 1f - ((1f - t) * (1f - t));
        float radius = Mathf.Lerp(_from, _to, eased);
        for (int i = 0; i <= Segments; i++)
        {
            float a = MathF.Tau * i / Segments;
            float tx = _centre.X + (MathF.Cos(a) * radius);
            float ty = _centre.Y + (MathF.Sin(a) * radius);
            // The same projection as the tiles: a circle of tiles is an ellipse twice as wide as high.
            _points[i] = new Vector2((IsoProjection.HalfWidth * (tx - ty)) + IsoProjection.HalfWidth, (IsoProjection.HalfHeight * (tx + ty)) + IsoProjection.HalfHeight);
        }

        float alpha = Math.Clamp((1f - t) * 3f, 0f, 1f);
        DrawPolyline(_points, new Color(0.08f, 0.05f, 0.02f, 0.6f * alpha), 6f);
        DrawPolyline(_points, new Color(1f, 0.82f, 0.42f, 0.95f * alpha), 3f);
    }
}
