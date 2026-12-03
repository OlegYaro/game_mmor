namespace Game.Ui.Scenes;

/// <summary>How a motion moves between its keyframes (the CSS timing function).</summary>
public enum SceneTiming
{
    /// <summary><c>step-end</c>: each keyframe's value holds until the next.</summary>
    Hold = 0,

    /// <summary><c>steps(n)</c>: a straight move cut into n jumps per keyframe interval.</summary>
    Steps = 1,
}

/// <summary>One keyframe: where in the loop (0–100) and, when given, the opacity and the move in art pixels.</summary>
/// <param name="At">Percent of the loop.</param>
/// <param name="Opacity">The opacity, or null to leave it to the neighbouring keyframes.</param>
/// <param name="Dx">The move, or null.</param>
/// <param name="Dy">The move, or null.</param>
public readonly record struct Keyframe(double At, double? Opacity = null, double? Dx = null, double? Dy = null);

/// <summary>The state of a moving group at one moment.</summary>
/// <param name="Opacity">0 to 1.</param>
/// <param name="Dx">The move in art pixels.</param>
/// <param name="Dy">The move in art pixels.</param>
public readonly record struct MotionState(float Opacity, float Dx, float Dy);

/// <summary>
/// A keyframe motion of the card scenes (UI v2 wave 4, the <c>@keyframes sc-*</c> of <c>shared/scenes.css</c>): opacity and a move
/// in whole art pixels. Each property runs on the keyframes that name it (0 % and 100 % fall back to opacity 1 and no move, as in
/// CSS), held (<see cref="SceneTiming.Hold"/>) or in steps. <see cref="Named"/> holds every motion of the mockups by its name.
/// </summary>
public sealed class SceneMotion
{
    private readonly (double At, double Value)[] _opacity;
    private readonly (double At, double Value)[] _dx;
    private readonly (double At, double Value)[] _dy;

    /// <summary>A motion of <paramref name="frames"/> with <paramref name="timing"/> (<paramref name="steps"/> jumps for <see cref="SceneTiming.Steps"/>).</summary>
    public SceneMotion(SceneTiming timing, int steps, params Keyframe[] frames)
    {
        ArgumentNullException.ThrowIfNull(frames);
        Timing = timing;
        StepCount = Math.Max(1, steps);
        _opacity = Track(frames.Where(f => f.Opacity is not null).Select(f => (f.At, f.Opacity!.Value)), 1);
        _dx = Track(frames.Where(f => f.Dx is not null).Select(f => (f.At, f.Dx!.Value)), 0);
        _dy = Track(frames.Where(f => f.Dy is not null).Select(f => (f.At, f.Dy!.Value)), 0);
    }

    /// <summary>The timing.</summary>
    public SceneTiming Timing { get; }

    /// <summary>The jumps per interval of <see cref="SceneTiming.Steps"/>.</summary>
    public int StepCount { get; }

    /// <summary>The state at <paramref name="progress"/> (0 to 1) of the loop.</summary>
    public MotionState At(double progress)
    {
        double p = progress * 100;
        return new MotionState((float)Value(_opacity, p), (float)Value(_dx, p), (float)Value(_dy, p));
    }

    // The value of one property's keyframes at percent p.
    private double Value((double At, double Value)[] track, double p)
    {
        for (int i = 0; i + 1 < track.Length; i++)
        {
            (double a, double va) = track[i];
            (double b, double vb) = track[i + 1];
            if (p < a || p >= b)
            {
                continue;
            }

            double local = (p - a) / Math.Max(1e-9, b - a);
            double t = Timing == SceneTiming.Hold ? 0 : Math.Floor(local * StepCount) / StepCount;
            return va + ((vb - va) * t);
        }

        return track[^1].Value;
    }

    // The keyframes of one property, with 0 % and 100 % taking the base value when not named.
    private static (double At, double Value)[] Track(IEnumerable<(double At, double Value)> frames, double rest)
    {
        var list = frames.OrderBy(f => f.At).ToList();
        if (list.Count == 0 || list[0].At > 0)
        {
            list.Insert(0, (0, rest));
        }

        if (list[^1].At < 100)
        {
            list.Add((100, rest));
        }

        return [.. list];
    }

    private static SceneMotion Hold(params Keyframe[] frames) => new(SceneTiming.Hold, 1, frames);

    private static SceneMotion Steps(int n, params Keyframe[] frames) => new(SceneTiming.Steps, n, frames);

    private static Keyframe O(double at, double opacity) => new(at, opacity);

    private static Keyframe T(double at, double dx, double dy) => new(at, null, dx, dy);

    private static Keyframe OT(double at, double opacity, double dx, double dy) => new(at, opacity, dx, dy);

    /// <summary>Every motion of the mockups by its CSS name (<c>a-flick</c> is <c>flick</c>).</summary>
    public static IReadOnlyDictionary<string, SceneMotion> Named { get; } = new Dictionary<string, SceneMotion>(StringComparer.Ordinal)
    {
        ["flick"] = Hold(O(0, 1), O(12, .84), O(22, .96), O(37, .78), O(49, 1), O(61, .88), O(74, .95), O(86, .8), O(100, 1)),
        ["pulse"] = Steps(3, O(0, .5), O(50, 1), O(100, .5)),
        ["twinkle"] = Hold(O(0, 1), O(40, .25), O(55, 1), O(80, .6), O(100, 1)),
        ["hamR"] = Hold(O(0, 0), O(10, 1), O(44, 0), O(100, 0)),
        ["hamM"] = Hold(O(0, 1), O(10, 0), O(44, 1), O(52, 0), O(76, 1), O(100, 1)),
        ["hamS"] = Hold(O(0, 0), O(52, 1), O(76, 0), O(100, 0)),
        ["flash"] = Hold(O(0, 0), O(52, 1), O(56, .65), O(61, .35), O(67, .12), O(72, 0), O(100, 0)),
        ["hot"] = Steps(2, O(0, .35), O(50, .55), O(52, 1), O(75, .7), O(100, .35)),
        ["spk1"] = Hold(OT(0, 0, 0, 0), OT(52, 1, -1, -2), T(55, -3, -4), T(58, -5, -6), T(61, -7, -7), T(64, -9, -7), T(67, -11, -6), T(70, -12, -4),
            T(73, -13, -2), OT(76, 1, -14, 1), O(79, 0), OT(100, 0, -14, 1)),
        ["spk2"] = Hold(OT(0, 0, 0, 0), OT(52, 1, 0, -2), T(55, -1, -5), T(58, -1, -8), T(61, -2, -10), T(64, -2, -11), T(67, -3, -11), T(70, -3, -10),
            OT(73, 1, -4, -8), O(76, 0), OT(100, 0, -4, -8)),
        ["spk3"] = Hold(OT(0, 0, 0, 0), OT(52, 1, -2, -1), T(55, -5, -2), T(58, -8, -3), T(61, -11, -3), T(64, -14, -2), T(67, -16, 0), T(70, -17, 2),
            OT(73, 1, -18, 5), O(76, 0), OT(100, 0, -18, 5)),
        ["spk4"] = Hold(OT(0, 0, 0, 0), OT(52, 1, -1, -1), T(56, -2, -3), T(60, -4, -3), T(64, -5, -2), OT(68, 1, -6, 0), O(71, 0), OT(100, 0, -6, 0)),
        ["wisp"] = Hold(OT(0, 0, 0, 0), OT(58, .8, 0, 0), T(66, 0, -2), OT(74, .6, 1, -4), OT(82, .35, 1, -6), OT(90, 0, 2, -7), O(100, 0)),
        ["rev1"] = Hold(O(0, 0), O(13, 1), O(96, 0), O(100, 0)),
        ["rev2"] = Hold(O(0, 0), O(38, 1), O(96, 0), O(100, 0)),
        ["rev3"] = Hold(O(0, 0), O(63, 1), O(96, 0), O(100, 0)),
        ["rev4"] = Hold(O(0, 0), O(88, 1), O(96, 0), O(100, 0)),
        ["done"] = Hold(OT(0, 0, 0, 0), OT(89, 1, 0, 0), T(90, 3, 0), T(91, 6, 0), T(92, 9, 0), T(93, 12, 0), T(94, 15, 0), O(95, 0), O(100, 0)),
        ["puff"] = Hold(OT(0, 0, 0, 0), O(6, .85), T(20, 0, -2), T(34, 1, -4), OT(48, .7, 1, -6), T(62, 2, -8), OT(76, .4, 3, -10), OT(90, .2, 4, -12),
            OT(100, 0, 5, -13)),
        ["steam"] = Hold(OT(0, 0, 0, 0), O(10, .7), T(30, 1, -2), OT(50, .5, 0, -4), OT(70, .3, 1, -6), OT(90, 0, 2, -7), O(100, 0)),
        ["mote"] = Hold(OT(0, 0, 0, 0), O(12, .9), T(25, 1, 1), T(40, 1, 2), T(55, 2, 2), T(70, 2, 4), OT(85, .9, 3, 5), OT(100, 0, 3, 6)),
        ["z"] = Hold(OT(0, 0, 0, 0), O(6, 1), T(20, 1, -2), T(34, 2, -4), T(48, 2, -6), OT(62, .8, 3, -8), OT(76, .45, 4, -10), OT(88, 0, 4, -11), O(100, 0)),
        ["zl"] = Hold(OT(0, 0, 0, 0), O(6, 1), T(20, -1, -2), T(34, -2, -4), T(48, -2, -6), OT(62, .8, -3, -8), OT(76, .45, -4, -10), OT(88, 0, -4, -11), O(100, 0)),
        ["fall"] = Hold(OT(0, 0, 0, 0), OT(30, 1, 0, 0), T(40, 1, 2), T(50, 0, 4), T(60, 1, 6), T(70, 0, 8), T(80, 1, 10), OT(90, 1, 1, 11), OT(100, 0, 1, 11)),
        ["glint"] = Hold(O(0, 0), O(70, 1), O(73, .5), O(76, 0), O(100, 0)),
        ["bowPlane"] = Hold(O(0, 1), O(55, 0), O(100, 0)),
        ["bowD1"] = Hold(O(0, 0), O(55, 1), O(65, 0), O(84, 1), O(100, 1)),
        ["bowD2"] = Hold(O(0, 0), O(65, 1), O(84, 0), O(100, 0)),
        ["twang"] = Hold(O(0, 0), O(84, 1), O(85.5, 0), O(87, 1), O(88.5, 0), O(90, 1), O(91, 0), O(100, 0)),
        ["drift"] = Steps(6, OT(0, 0, 0, 0), O(15, 1), O(85, 1), OT(100, 0, 12, 0)),
        ["fly"] = Steps(30, OT(0, 0, 0, 0), O(6, 1), T(50, 30, -3), O(94, 1), OT(100, 0, 60, 0)),
        ["walk"] = Steps(40, OT(0, 0, 0, 0), O(5, 1), O(95, 1), OT(100, 0, 40, 0)),
        ["walkback"] = Steps(20, T(0, 0, 0), T(50, 20, 0), T(100, 0, 0)),
        ["bob"] = Hold(T(0, 0, 0), T(50, 0, -1), T(100, 0, 0)),
        ["hop"] = Hold(T(0, 0, 0), T(60, 0, -2), T(66, 1, -2), T(72, 2, 0), T(100, 2, 0)),
        ["saw"] = Hold(T(0, 0, 0), T(12.5, -2, 0), T(25, -4, 0), T(37.5, -6, 0), T(50, -6, 0), T(62.5, -4, 0), T(75, -2, 0), T(87.5, 0, 0), T(100, 0, 0)),
        ["lift"] = Steps(12, T(0, 0, 0), T(40, 0, -12), T(55, 0, -12), T(95, 0, 0), T(100, 0, 0)),
        ["dust"] = Hold(OT(0, 0, 0, 0), OT(50, 0, 0, 0), O(52, .8), T(64, -1, -1), OT(76, .5, -2, -2), OT(88, .2, -3, -2), O(96, 0), O(100, 0)),
        ["firefly"] = Hold(OT(0, 0, 0, 0), O(10, 1), T(25, 2, -1), OT(40, .3, 3, -3), OT(55, 1, 2, -4), T(70, 0, -3), OT(85, .6, -1, -1), OT(100, 0, 0, 0)),
        ["rise"] = Hold(OT(0, 0, 0, 0), O(10, 1), T(35, 0, -1), OT(60, .7, 1, -2), OT(85, .3, 1, -3), OT(100, 0, 1, -4)),
    };
}
