using Core.Combat;

namespace Game.World;

/// <summary>
/// Q16 (VIS-24): how a broken gate or a breached wall or tower falls, plain C# without Godot (the tests link it). A copy of its sprite
/// leans to one side from its foot, sinks into the dust and fades out in <see cref="Seconds"/>; the rubble stays where it stood. Only
/// the look: the break itself is Core's, the timing is the drawing's own.
/// </summary>
public static class CollapseFx
{
    /// <summary>Seconds the fall lasts.</summary>
    public const double Seconds = 0.9;

    /// <summary>Degrees the building leans by the end of its fall.</summary>
    public const double MaxTiltDegrees = 9;

    /// <summary>Pixels it sinks by the end of its fall.</summary>
    public const double SinkPixels = 12;

    /// <summary>Share of the fall after which it starts to fade.</summary>
    public const double FadeFrom = 0.55;

    /// <summary>Dust bursts thrown at the fall (each a burst of the siege layer's debris).</summary>
    public const int DustBursts = 3;

    /// <summary>True for the events that bring a building down: a broken gate, a breached wall or tower.</summary>
    public static bool Falls(CombatEventKind kind) => kind is CombatEventKind.GateBroken or CombatEventKind.WallBreached;

    /// <summary>The side the building at (<paramref name="x"/>, <paramref name="y"/>) falls to: 1 right, -1 left, the same every time.</summary>
    public static int SideOf(int x, int y) => (((x * 31) + (y * 17)) & 1) == 0 ? 1 : -1;

    /// <summary>
    /// The lean (degrees, signed by <paramref name="side"/>), the sink (pixels down) and the opacity <paramref name="age"/> seconds into
    /// the fall: slow at first, faster as it goes (it falls), fading over the last part.
    /// </summary>
    public static (double TiltDegrees, double Sink, double Alpha) At(double age, int side)
    {
        double t = Math.Clamp(age / Seconds, 0, 1);
        double fall = t * t;
        double alpha = t < FadeFrom ? 1 : 1 - ((t - FadeFrom) / (1 - FadeFrom));
        return (Math.Sign(side) * MaxTiltDegrees * fall, SinkPixels * fall, alpha);
    }
}
