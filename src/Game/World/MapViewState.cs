using Godot;

namespace Game.World;

/// <summary>
/// Zoom and pan of the big map without any node: the zoom factor over the fit-to-view scale, the world point in the middle of
/// the view and the view size. All conversions between the screen and the world go through <see cref="Layout"/>, so a click
/// picks the same tile at any zoom (FR-UI-01).
/// </summary>
public sealed class MapViewState(MinimapView minimap)
{
    /// <summary>Smallest zoom (the whole map fits).</summary>
    public const float MinZoom = 1f;

    /// <summary>Largest zoom.</summary>
    public const float MaxZoom = 12f;

    /// <summary>Zoom multiplier of one wheel step or key press.</summary>
    public const float ZoomStep = 1.25f;

    /// <summary>Zoom factor over the fit-to-view scale.</summary>
    public float Zoom { get; private set; } = MinZoom;

    /// <summary>World point at the middle of the view, or null for the map's middle.</summary>
    public Vector2? Center { get; private set; }

    /// <summary>Size of the view in pixels (set by the window; zoom and pan do nothing while it is empty).</summary>
    public Vector2 ViewSize { get; set; }

    /// <summary>The layout the view draws with now.</summary>
    public MapLayout Layout => minimap.LayoutFor(new Rect2(Vector2.Zero, ViewSize), Zoom, Center);

    /// <summary>Zooms by <paramref name="steps"/> steps (negative: out) keeping the world point under <paramref name="local"/> in place.</summary>
    public void ZoomAt(Vector2 local, int steps) => ZoomBy(local, MathF.Pow(ZoomStep, steps));

    /// <summary>
    /// Multiplies the zoom by <paramref name="factor"/> (a pinch, a part step of a high-resolution wheel, ADR 0031) keeping the
    /// world point under <paramref name="local"/> in place.
    /// </summary>
    public void ZoomBy(Vector2 local, float factor)
    {
        if (ViewSize.X <= 0 || ViewSize.Y <= 0 || !(factor > 0f))
        {
            return;
        }

        Vector2 anchor = Layout.ToWorld(local);
        Zoom = Math.Clamp(Zoom * factor, MinZoom, MaxZoom);
        if (Zoom <= MinZoom)
        {
            Center = null;
            return;
        }

        float scale = minimap.LayoutFor(new Rect2(Vector2.Zero, ViewSize), Zoom, null).Scale;
        Center = Clamp(anchor - ((local - (ViewSize / 2)) / scale));
    }

    /// <summary>Zooms around the middle of the view.</summary>
    public void ZoomCentered(int steps) => ZoomAt(ViewSize / 2, steps);

    /// <summary>Moves the view by <paramref name="delta"/> pixels (the map follows the pointer).</summary>
    public void PanBy(Vector2 delta)
    {
        if (Zoom <= MinZoom || ViewSize.X <= 0)
        {
            return;
        }

        Center = Clamp(Layout.ToWorld((ViewSize / 2) - delta));
    }

    /// <summary>
    /// Shows the world rectangle <paramref name="box"/> as large as the view lets it be, with <paramref name="margin"/> world pixels round it (step 3b
    /// wave 3б.5: the board's «Показать»): the zoom that fits it (at most <see cref="MaxZoom"/>) and its middle in the view's middle; the whole map
    /// when the box needs less than the least zoom.
    /// </summary>
    public void Fit(Rect2 box, float margin)
    {
        if (ViewSize.X <= 0 || ViewSize.Y <= 0)
        {
            return;
        }

        float fit = minimap.LayoutFor(new Rect2(Vector2.Zero, ViewSize), MinZoom, null).Scale;
        Vector2 size = box.Size + new Vector2(2 * margin, 2 * margin);
        float scale = Math.Min(ViewSize.X / size.X, ViewSize.Y / size.Y);
        Zoom = Math.Clamp(scale / Math.Max(0.0001f, fit), MinZoom, MaxZoom);
        Center = Zoom <= MinZoom ? null : Clamp(box.GetCenter());
    }

    /// <summary>Back to the whole map.</summary>
    public void Reset()
    {
        Zoom = MinZoom;
        Center = null;
    }

    private Vector2 Clamp(Vector2 world)
    {
        Rect2 bounds = minimap.WorldBounds();
        return new Vector2(Math.Clamp(world.X, bounds.Position.X, bounds.End.X), Math.Clamp(world.Y, bounds.Position.Y, bounds.End.Y));
    }
}
