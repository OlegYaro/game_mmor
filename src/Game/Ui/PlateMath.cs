namespace Game.Ui;

/// <summary>
/// Which plates over the world are drawn (UI v2 wave 4, <c>ResidentPlates</c>), Godot-free so the tests check it: only a plate
/// whose box touches the canvas (with a margin). A resident far from the camera would put its plate tens of thousands of pixels off the
/// screen, where the float coordinates are too coarse for the small rounded health bar: its polygon then cannot be triangulated and
/// Godot reports an error every frame (night check 01.12.2026, the camera at an orc camp in «Мир и войско»).
/// </summary>
public static class PlateMath
{
    /// <summary>
    /// True when the box (<paramref name="left"/>, <paramref name="top"/>, <paramref name="width"/> × <paramref name="height"/>) touches
    /// the canvas of <paramref name="canvasWidth"/> × <paramref name="canvasHeight"/> grown by <paramref name="margin"/> on every side.
    /// False for a box with a coordinate that is not a number (a camera not placed yet).
    /// </summary>
    public static bool OnCanvas(float left, float top, float width, float height, float canvasWidth, float canvasHeight, float margin) =>
        left + width >= -margin && top + height >= -margin && left <= canvasWidth + margin && top <= canvasHeight + margin;
}
