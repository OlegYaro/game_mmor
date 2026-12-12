namespace Game.Battle;

/// <summary>How good an engine's shot at the aimed place is, as the colour of its circle tells it (step 4, wave 4.16, VIS-23).</summary>
public enum AimQuality
{
    /// <summary>More than the green threshold of the shots land: green.</summary>
    Green = 0,

    /// <summary>More than the yellow threshold, no more than the green one: yellow.</summary>
    Yellow = 1,

    /// <summary>No more than the yellow threshold, or the target is out of reach: red.</summary>
    Red = 2,
}

/// <summary>
/// The rules of the aim view of a siege engine that need no Godot (step 4, wave 4.16, VIS-23): the colour of the circle by the hit chance,
/// the corners of a reach square in tile space, the dashed arc of a stone, and when the strength bar of a wall under the cursor shows.
/// The numbers (<c>aimGreenAbovePermille</c>, <c>aimYellowAbovePermille</c>, <c>wallBarMaxZoom</c>) are in <c>data/ui/battle.json</c>.
/// </summary>
public static class AimView
{
    /// <summary>The quality of a shot with <paramref name="hitPermille"/> thousandths of landing: above <paramref name="greenAbove"/> green, above <paramref name="yellowAbove"/> yellow, else red.</summary>
    public static AimQuality QualityOf(int hitPermille, int greenAbove, int yellowAbove) =>
        hitPermille > greenAbove ? AimQuality.Green : hitPermille > yellowAbove ? AimQuality.Yellow : AimQuality.Red;

    /// <summary>True when the strength bar of the wall under the cursor shows at <paramref name="zoom"/> (the zoom is at most <paramref name="maxZoom"/>).</summary>
    public static bool WallBarShown(float zoom, float maxZoom) => zoom <= maxZoom + 0.0001f;

    /// <summary>
    /// The four outer corners, in tile coordinates (tile (x, y) spans x-0.5..x+0.5), of the square of tiles within <paramref name="radius"/>
    /// (Chebyshev) of tile (<paramref name="x"/>, <paramref name="y"/>): the reach of an engine or the splash of its stone, going round.
    /// </summary>
    public static (float U, float V)[] SquareCorners(int x, int y, int radius)
    {
        float r = Math.Max(0, radius) + 0.5f;
        return [(x - r, y - r), (x + r, y - r), (x + r, y + r), (x - r, y + r)];
    }

    /// <summary>
    /// Points of a parabola from (<paramref name="x0"/>, <paramref name="y0"/>) to (<paramref name="x1"/>, <paramref name="y1"/>) that rises
    /// <paramref name="rise"/> above the chord in the middle (screen y grows downward, so the rise is subtracted), <paramref name="segments"/> + 1 points.
    /// </summary>
    public static (float X, float Y)[] Arc(float x0, float y0, float x1, float y1, float rise, int segments)
    {
        int n = Math.Max(1, segments);
        var points = new (float X, float Y)[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float t = (float)i / n;
            points[i] = (x0 + ((x1 - x0) * t), y0 + ((y1 - y0) * t) - (4f * rise * t * (1f - t)));
        }

        return points;
    }

    /// <summary>The rise of the arc of a stone or bolt that flies <paramref name="pixels"/> on the screen: a share of the flight, at most <paramref name="cap"/>.</summary>
    public static float RiseOf(float pixels, float share, float cap) => Math.Min(cap, Math.Max(0f, pixels) * share);
}
