using Godot;

namespace Game.World;

/// <summary>
/// The banners of the hall of trophies on the town hall's front (concept rework step 4, wave 4.18, A3-30): a row of small hanging banners under the
/// eaves — the chiefs' banners first, gold with a dark crown band, then the camps' banners, dark red with a pale band — at most
/// <see cref="MostShown"/>. A child of the hall's body sprite, in its pixels.
/// </summary>
public partial class TrophyBanners : Node2D
{
    /// <summary>Most banners hung (the rest stay in the hall's card).</summary>
    public const int MostShown = 6;

    private const float Width = 6f;
    private const float Height = 11f;
    private const float Gap = 2f;

    private static readonly Color _chief = new(0.86f, 0.68f, 0.24f);
    private static readonly Color _camp = new(0.55f, 0.13f, 0.12f);
    private static readonly Color _band = new(0.93f, 0.88f, 0.74f);
    private static readonly Color _rod = new(0.25f, 0.18f, 0.12f);

    private int _camps;
    private int _chiefs;

    /// <summary>The banners hung now (tests and the screenshots).</summary>
    public int Shown => Math.Min(MostShown, _camps + _chiefs);

    /// <summary>Sets how many banners of camps and of chiefs hang.</summary>
    public void Set(int camps, int chiefs)
    {
        if (camps == _camps && chiefs == _chiefs)
        {
            return;
        }

        _camps = Math.Max(0, camps);
        _chiefs = Math.Max(0, chiefs);
        QueueRedraw();
    }

    /// <summary>
    /// Places the row on the front of <paramref name="sprite"/>: under the eaves of the wall that faces the camera (the lower right of the
    /// isometric frame), above the door.
    /// </summary>
    public void PlaceOn(Sprite2D sprite)
    {
        ArgumentNullException.ThrowIfNull(sprite);
        Vector2 size = sprite.RegionRect.Size;
        Position = sprite.Offset + new Vector2(size.X * 0.62f, size.Y * 0.68f);
        ZIndex = 1;
    }

    public override void _Draw()
    {
        int n = Shown;
        if (n == 0)
        {
            return;
        }

        float total = (n * Width) + ((n - 1) * Gap);
        float x0 = -total / 2f;
        DrawLine(new Vector2(x0 - 1, 0), new Vector2(x0 + total + 1, 0), _rod, 1f);
        for (int i = 0; i < n; i++)
        {
            bool chief = i < _chiefs;
            Color cloth = chief ? _chief : _camp;
            float x = x0 + (i * (Width + Gap));
            Vector2[] banner = [new(x, 0), new(x + Width, 0), new(x + Width, Height), new(x + (Width / 2f), Height - 2f), new(x, Height)];
            DrawColoredPolygon(banner, cloth);
            DrawRect(new Rect2(x, 2f, Width, 1.5f), chief ? _rod : _band);
        }
    }
}
