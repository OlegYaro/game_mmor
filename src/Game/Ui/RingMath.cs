namespace Game.Ui;

/// <summary>
/// The geometry of the rings at the cursor (UI v2 wave 6: the ring of orders, FINAL-SPEC §5.7, and the build ring, CONTROLS §4.5 B),
/// Godot-free so the tests check it: where the slots stand (the first at the top, then clockwise, as in mockup 09), which slot a point
/// falls in (by its angle, between an inner dead zone and an outer reach), where the arc of a second level spreads around its parent's
/// angle, and where the centre goes so the whole ring stays on the canvas. Angles in radians, 0 to the right, growing clockwise (the
/// screen's y points down).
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

    /// <summary>
    /// The angles of <paramref name="count"/> slots of a second level on an arc of <paramref name="radius"/>, centred on
    /// <paramref name="around"/> and <paramref name="spacing"/> pixels apart along the arc (the medallions never overlap).
    /// </summary>
    public static float[] ArcAngles(float around, int count, float radius, float spacing)
    {
        var angles = new float[Math.Max(0, count)];
        if (count <= 0 || radius <= 0)
        {
            return angles;
        }

        float step = spacing / radius;
        float first = around - (step * (count - 1) / 2);
        for (int i = 0; i < count; i++)
        {
            angles[i] = first + (i * step);
        }

        return angles;
    }

    /// <summary>
    /// The one of <paramref name="points"/> (offsets from the centre) whose disc of <paramref name="radius"/> holds the offset
    /// (<paramref name="dx"/>, <paramref name="dy"/>), the nearest when discs overlap; -1 for none.
    /// </summary>
    public static int DiscAt(float dx, float dy, IReadOnlyList<(float X, float Y)> points, float radius)
    {
        ArgumentNullException.ThrowIfNull(points);
        int best = -1;
        float bestDistance = radius * radius;
        for (int i = 0; i < points.Count; i++)
        {
            float ex = dx - points[i].X;
            float ey = dy - points[i].Y;
            float d = (ex * ex) + (ey * ey);
            if (d <= bestDistance)
            {
                (best, bestDistance) = (i, d);
            }
        }

        return best;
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
