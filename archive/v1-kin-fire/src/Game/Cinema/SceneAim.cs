namespace Game.Cinema;

/// <summary>
/// VIS-07: where the horn's scene looks — at the middle of the enemy fighters near where the raid comes out, so the horde is in the shot,
/// and at the place itself while none is there yet. Godot-free for the tests.
/// </summary>
public static class SceneAim
{
    /// <summary>
    /// The middle of the <paramref name="enemies"/> within <paramref name="radius"/> tiles (each way) of <paramref name="place"/>, or
    /// <paramref name="place"/> when none is (or the radius is 0).
    /// </summary>
    public static (int X, int Y) Horde((int X, int Y) place, IEnumerable<(int X, int Y)> enemies, int radius)
    {
        ArgumentNullException.ThrowIfNull(enemies);
        if (radius <= 0)
        {
            return place;
        }

        long sumX = 0;
        long sumY = 0;
        int count = 0;
        foreach ((int x, int y) in enemies)
        {
            if (Math.Abs(x - place.X) <= radius && Math.Abs(y - place.Y) <= radius)
            {
                sumX += x;
                sumY += y;
                count++;
            }
        }

        return count == 0 ? place : ((int)(sumX / count), (int)(sumY / count));
    }
}
