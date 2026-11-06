namespace Game.World;

/// <summary>
/// The arithmetic of the world camera's zoom (iteration 2, И8, ADR 0031), without Godot so the tests can check it: the steps
/// in the logarithm of the zoom, the eased glide between them, the world point that stays under the cursor, the settling of a
/// pinch, the rest position on the pixel grid and the map limits that keep the void beyond the edge small. Positions are world
/// pixels, screen points are viewport pixels; each axis is handled on its own.
/// </summary>
public static class CameraZoomMath
{
    /// <summary>Index of the step nearest to <paramref name="zoom"/> in the logarithm (0.7 is nearer to 0.5 than to 1).</summary>
    public static int NearestStep(IReadOnlyList<float> steps, float zoom)
    {
        ArgumentNullException.ThrowIfNull(steps);
        float ln = MathF.Log(Math.Max(zoom, 1e-6f));
        int best = 0;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < steps.Count; i++)
        {
            float distance = MathF.Abs(MathF.Log(steps[i]) - ln);
            if (distance < bestDistance)
            {
                best = i;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>
    /// The step a pinch that began on step <paramref name="startIndex"/> and ended at <paramref name="zoom"/> settles on: the
    /// nearest step, except that a pinch which went at least <paramref name="commitShare"/> of the way (in the logarithm) towards
    /// the next step in its direction lands on that step (a short, deliberate pinch is not undone).
    /// </summary>
    public static int SettleStep(IReadOnlyList<float> steps, int startIndex, float zoom, float commitShare)
    {
        ArgumentNullException.ThrowIfNull(steps);
        int start = Math.Clamp(startIndex, 0, steps.Count - 1);
        int nearest = NearestStep(steps, zoom);
        float ln = MathF.Log(Math.Max(zoom, 1e-6f));
        float from = MathF.Log(steps[start]);
        int direction = ln > from ? 1 : ln < from ? -1 : 0;
        int next = start + direction;
        if (direction == 0 || next < 0 || next >= steps.Count || nearest != start)
        {
            return nearest;
        }

        float share = (ln - from) / (MathF.Log(steps[next]) - from);
        return share >= commitShare ? next : start;
    }

    /// <summary>The zoom <paramref name="t"/> (0..1) of the way from <paramref name="from"/> to <paramref name="to"/> in the logarithm.</summary>
    public static float LogLerp(float from, float to, float t)
    {
        float a = MathF.Log(Math.Max(from, 1e-6f));
        float b = MathF.Log(Math.Max(to, 1e-6f));
        return MathF.Exp(a + ((b - a) * Math.Clamp(t, 0f, 1f)));
    }

    /// <summary>Cubic ease-out of <paramref name="t"/> (0..1): fast at first, gentle on arrival.</summary>
    public static float EaseOut(float t)
    {
        float u = 1f - Math.Clamp(t, 0f, 1f);
        return 1f - (u * u * u);
    }

    /// <summary>
    /// The camera centre (one axis) that puts world point <paramref name="anchorWorld"/> under screen point
    /// <paramref name="anchorScreen"/> at <paramref name="zoom"/> on a viewport <paramref name="viewport"/> pixels long.
    /// </summary>
    public static float CenterForAnchor(float anchorWorld, float anchorScreen, float viewport, float zoom) =>
        anchorWorld - ((anchorScreen - (viewport / 2f)) / zoom);

    /// <summary>The screen point (one axis) of world point <paramref name="world"/> for a camera centred on <paramref name="center"/>.</summary>
    public static float ScreenOf(float world, float center, float viewport, float zoom) => ((world - center) * zoom) + (viewport / 2f);

    /// <summary>
    /// The rest position (one axis) on the grid of <c>1/zoom</c> world pixels: every screen pixel then shows the same texels
    /// whatever the camera passed before (no shimmer of the pixel art below zoom 1).
    /// </summary>
    public static float SnapToPixel(float position, float zoom) => zoom <= 0f ? position : MathF.Round(position * zoom) / zoom;

    /// <summary>
    /// How far from the middle of the map diamond the camera centre may go, as a share of the diamond (1: its rim). Below zoom 1
    /// the visible half of the screen is taken off and a void of at most <paramref name="voidShare"/> of the screen is allowed
    /// where a corner of the screen leaves the map; between the widest step and 1 the limit blends towards the rim so it never
    /// jumps. <paramref name="halfWidth"/> and <paramref name="halfHeight"/> are the diamond's half sizes in world pixels.
    /// </summary>
    public static float CenterLimit(float zoom, float minZoom, float viewportWidth, float viewportHeight, float halfWidth, float halfHeight, float voidShare)
    {
        if (zoom >= 1f || halfWidth <= 0f || halfHeight <= 0f || zoom <= 0f)
        {
            return 1f;
        }

        float hw = viewportWidth / (2f * zoom);
        float hh = viewportHeight / (2f * zoom);

        // Inside 1 - hw/A - hh/B the whole screen is on the map. Beyond it by e (in diamond units) a corner of the screen uncovers
        // a triangle of e²·A·B/2, two corners at a vertex of the diamond e²·A·B, against the screen's 4·hw·hh.
        float slack = MathF.Sqrt(4f * Math.Max(voidShare, 0f) * hw * hh / (halfWidth * halfHeight));
        float limit = Math.Clamp(1f - (hw / halfWidth) - (hh / halfHeight) + slack, 0f, 1f);
        float floor = Math.Min(minZoom, zoom);
        float blend = floor >= 1f ? 1f : Math.Clamp(MathF.Log(zoom / floor) / MathF.Log(1f / floor), 0f, 1f);
        return limit + ((1f - limit) * blend);
    }

    /// <summary>
    /// Clamps a point given relative to the diamond's middle (<paramref name="dx"/>, <paramref name="dy"/> world pixels) into the
    /// diamond of half sizes <paramref name="halfWidth"/> × <paramref name="halfHeight"/> shrunk to <paramref name="limit"/>.
    /// </summary>
    public static (float Dx, float Dy) ClampToDiamond(float dx, float dy, float halfWidth, float halfHeight, float limit)
    {
        // In the turned frame (a = x/A + y/B, b = y/B - x/A) the diamond is the square |a|, |b| <= limit.
        float a = (dx / halfWidth) + (dy / halfHeight);
        float b = (dy / halfHeight) - (dx / halfWidth);
        a = Math.Clamp(a, -limit, limit);
        b = Math.Clamp(b, -limit, limit);
        return ((a - b) * halfWidth / 2f, (a + b) * halfHeight / 2f);
    }
}

/// <summary>
/// Gathers wheel events into whole zoom steps (И8): a classic wheel sends factor 1 per notch, a high-resolution or free-spinning
/// wheel many small ones; ten events of 0.1 make one step. A change of direction or a pause of
/// <see cref="ResetSeconds"/> drops the part gathered so far.
/// </summary>
public sealed class WheelAccumulator(float resetSeconds)
{
    // 0.1 added ten times in floats is 0.99999994: a step is whole within this much.
    private const float Tolerance = 1e-3f;

    private float _sum;
    private float _idle;

    /// <summary>The pause after which a part step is dropped.</summary>
    public float ResetSeconds { get; } = resetSeconds;

    /// <summary>The part step gathered so far (signed: positive zooms in).</summary>
    public float Pending => _sum;

    /// <summary>
    /// Adds a wheel event: <paramref name="direction"/> +1 (in) or −1 (out) with its <paramref name="factor"/> (0, which some
    /// platforms send, counts as a whole notch; more than one counts as one). Returns the whole steps to take now (signed).
    /// </summary>
    public int Add(int direction, float factor)
    {
        int sign = Math.Sign(direction);
        if (sign == 0)
        {
            return 0;
        }

        if (Math.Sign(_sum) == -sign)
        {
            _sum = 0f;
        }

        _idle = 0f;
        _sum += sign * (factor <= 0f ? 1f : Math.Min(factor, 1f));
        int steps = 0;
        while (MathF.Abs(_sum) >= 1f - Tolerance)
        {
            steps += sign;
            _sum -= sign;
        }

        if (MathF.Abs(_sum) < Tolerance)
        {
            _sum = 0f;
        }

        return steps;
    }

    /// <summary>Lets <paramref name="seconds"/> pass: after <see cref="ResetSeconds"/> without an event the part step is dropped.</summary>
    public void Tick(float seconds)
    {
        _idle += Math.Max(seconds, 0f);
        if (_idle >= ResetSeconds)
        {
            _sum = 0f;
        }
    }
}

/// <summary>
/// The zoom of the camera over time (И8): it rests on a step; a change of step glides there in <see cref="EaseSeconds"/>, eased
/// in the logarithm; a pinch moves it freely between the widest and the closest step and, once released, it glides to the step
/// <see cref="CameraZoomMath.SettleStep"/> picks.
/// </summary>
public sealed class ZoomMotion
{
    private readonly IReadOnlyList<float> _steps;
    private float _from;
    private float _elapsed;
    private int _pinchStart;

    /// <summary>A motion resting on step <paramref name="index"/> of <paramref name="steps"/> (widest first).</summary>
    public ZoomMotion(IReadOnlyList<float> steps, int index, float easeSeconds)
    {
        ArgumentNullException.ThrowIfNull(steps);
        if (steps.Count == 0)
        {
            throw new ArgumentException("The camera needs at least one zoom step.", nameof(steps));
        }

        _steps = steps;
        EaseSeconds = Math.Max(easeSeconds, 0.001f);
        Target = Math.Clamp(index, 0, steps.Count - 1);
        Current = steps[Target];
        _from = Current;
        _elapsed = EaseSeconds;
    }

    /// <summary>Seconds a change of step takes.</summary>
    public float EaseSeconds { get; }

    /// <summary>The zoom now.</summary>
    public float Current { get; private set; }

    /// <summary>The step the zoom rests on or glides to.</summary>
    public int Target { get; private set; }

    /// <summary>True while a pinch holds the zoom between the steps.</summary>
    public bool IsPinching { get; private set; }

    /// <summary>True while the zoom glides or is held by a pinch; false at rest exactly on <see cref="Target"/>.</summary>
    public bool IsMoving => IsPinching || _elapsed < EaseSeconds;

    /// <summary>The widest step.</summary>
    public float Widest => _steps[0];

    /// <summary>The closest step.</summary>
    public float Closest => _steps[^1];

    /// <summary>
    /// Glides to step <paramref name="index"/> (clamped) from where the zoom is now; false when it rests on or already glides to
    /// that step (the glide is not started over).
    /// </summary>
    public bool GoTo(int index)
    {
        int target = Math.Clamp(index, 0, _steps.Count - 1);
        if (target == Target && !IsPinching)
        {
            return false;
        }

        IsPinching = false;
        Target = target;
        _from = Current;
        _elapsed = 0f;
        return true;
    }

    /// <summary>
    /// Glides <paramref name="steps"/> steps on from the step the zoom is heading to (from the step nearest to it during a pinch);
    /// false when it cannot go further.
    /// </summary>
    public bool Step(int steps) => GoTo((IsPinching ? CameraZoomMath.NearestStep(_steps, Current) : Target) + steps);

    /// <summary>Jumps to step <paramref name="index"/> at once (no glide).</summary>
    public void Jump(int index)
    {
        Target = Math.Clamp(index, 0, _steps.Count - 1);
        Current = _steps[Target];
        _from = Current;
        _elapsed = EaseSeconds;
        IsPinching = false;
    }

    /// <summary>A pinch multiplies the zoom by <paramref name="factor"/>, held between the widest and the closest step.</summary>
    public void Pinch(float factor)
    {
        if (!IsPinching)
        {
            IsPinching = true;
            _pinchStart = IsMoving ? CameraZoomMath.NearestStep(_steps, Current) : Target;
        }

        Current = Math.Clamp(Current * Math.Max(factor, 0.01f), Widest, Closest);
    }

    /// <summary>Ends a pinch: the zoom glides to the step <see cref="CameraZoomMath.SettleStep"/> picks with <paramref name="commitShare"/>.</summary>
    public void Settle(float commitShare)
    {
        if (!IsPinching)
        {
            return;
        }

        int target = CameraZoomMath.SettleStep(_steps, _pinchStart, Current, commitShare);
        IsPinching = false;
        Target = target;
        _from = Current;
        _elapsed = 0f;
    }

    /// <summary>Lets <paramref name="seconds"/> pass; returns the zoom now (exactly the step on arrival).</summary>
    public float Advance(float seconds)
    {
        if (IsPinching || _elapsed >= EaseSeconds)
        {
            return Current;
        }

        _elapsed = Math.Min(_elapsed + Math.Max(seconds, 0f), EaseSeconds);
        Current = _elapsed >= EaseSeconds ? _steps[Target] : CameraZoomMath.LogLerp(_from, _steps[Target], CameraZoomMath.EaseOut(_elapsed / EaseSeconds));
        return Current;
    }
}
