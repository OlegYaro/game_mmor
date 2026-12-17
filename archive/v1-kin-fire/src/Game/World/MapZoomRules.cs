namespace Game.World;

/// <summary>What a step of the zoom does about the world map (<see cref="MapZoomRules"/>).</summary>
public enum MapZoomAction : byte
{
    /// <summary>Nothing: the zoom goes on as before.</summary>
    None = 0,

    /// <summary>The world camera went past its widest step: the window «Мир» opens (the world dissolves into the paper).</summary>
    OpenMap = 1,

    /// <summary>The map went past its closest zoom: the window closes and the city comes back at the point looked at.</summary>
    CloseMap = 2,
}

/// <summary>
/// The rules of the map as a step of the zoom (step 4, wave 4.9, UX-28, P-337): the window «Мир» is the camera's farthest step. Zooming out
/// from the widest step of <c>camera.json</c> opens it, zooming in from its closest zoom closes it again; the key «M» does the same as before.
/// No Godot: the camera and the window only ask.
/// </summary>
public static class MapZoomRules
{
    /// <summary>
    /// What a step of the world camera does: out (<paramref name="direction"/> below 0) from the widest step (index 0) while the map is shut
    /// opens it; every other step is the camera's own.
    /// </summary>
    public static MapZoomAction OnCameraStep(int stepIndex, int direction, bool mapOpen) =>
        !mapOpen && direction < 0 && stepIndex <= 0 ? MapZoomAction.OpenMap : MapZoomAction.None;

    /// <summary>
    /// What a step of the zoom of the open map does: in (<paramref name="direction"/> above 0) when the zoom already stands at
    /// <paramref name="maxZoom"/> closes it; zooming out never leaves the map.
    /// </summary>
    public static MapZoomAction OnMapZoom(float zoom, float maxZoom, int direction, bool mapOpen) =>
        mapOpen && direction > 0 && zoom >= maxZoom - 0.001f ? MapZoomAction.CloseMap : MapZoomAction.None;

    /// <summary>The opacity of the window <paramref name="elapsed"/> seconds after it opened by the zoom, over <paramref name="fadeSeconds"/> (0 to 1).</summary>
    public static float FadeAlpha(float elapsed, float fadeSeconds) =>
        fadeSeconds <= 0f ? 1f : Math.Clamp(elapsed / fadeSeconds, 0f, 1f);
}
