namespace Game.Ui;

/// <summary>
/// The geometry of the ring of orders at the cursor (UI v2 wave 6, FINAL-SPEC §5.7; the build ring went in step 2 wave 2.7, P-256),
/// Godot-free so the tests check it: where the slots stand (the first at the top, then clockwise, as in mockup 09), which slot a point
/// falls in (by its angle, between an inner dead zone and an outer reach), and where the centre goes so the whole ring stays on the
/// canvas. Angles in radians, 0 to the right, growing clockwise (the screen's y points down).
/// </summary>
public static class RingMath
{
    /// <summary>The angle of the top of the ring.</summary>
    public const float Top = -MathF.PI / 2;

    /// <summary>The angle of slot <paramref name="index"/> of <paramref name="count"/> spread evenly around the ring, the first at the top.</summary>
    public static float SlotAngle(int index, int count) => count <= 0 ? Top : Top + (index * 2 * MathF.PI / count);

    /// <summary>The offset of a point at <paramref name="angle"/> and <paramref name="radius"/> from the centre.</summary>
    public static (float X, float Y) At(float angle, float radius) => (MathF.Cos(angle) * radius, MathF.Sin(angle) * radius);

    /// <summary>
    /// The slot of <paramref name="count"/> evenly spread ones that the offset (<paramref name="dx"/>, <paramref name="dy"/>) from the
    /// centre points into: by its angle, when it lies farther than <paramref name="dead"/> and nearer than <paramref name="reach"/>; -1
    /// otherwise (the centre cancels, far away is no choice).
    /// </summary>
    public static int SlotAt(float dx, float dy, int count, float dead, float reach)
    {
        if (count <= 0)
        {
            return -1;
        }

        float distance = MathF.Sqrt((dx * dx) + (dy * dy));
        if (distance < dead || distance > reach)
        {
            return -1;
        }

        float step = 2 * MathF.PI / count;
        float angle = Normalize(MathF.Atan2(dy, dx) - Top + (step / 2));
        return Math.Min(count - 1, (int)(angle / step));
    }

    /// <summary>The centre moved as little as needed so a ring reaching <paramref name="reach"/> around it stays inside the canvas.</summary>
    public static (float X, float Y) FitCentre(float x, float y, float width, float height, float reach)
    {
        float cx = width <= 2 * reach ? width / 2 : Math.Clamp(x, reach, width - reach);
        float cy = height <= 2 * reach ? height / 2 : Math.Clamp(y, reach, height - reach);
        return (cx, cy);
    }

    // An angle brought into 0 .. 2π.
    private static float Normalize(float angle)
    {
        float full = 2 * MathF.PI;
        angle %= full;
        return angle < 0 ? angle + full : angle;
    }
}
