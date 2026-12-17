namespace Game.Ui.Kit;

/// <summary>
/// The arithmetic of the interface scale (iteration 2, В1, 04_ui_design.md §A5, ADR 0032), without Godot so the tests check it.
/// The world keeps the project's stretch (<c>canvas_items</c>, base 1920×1080, ADR 0010); only the interface roots
/// (<c>UiRoot</c>) multiply their scale by the chosen step and divide their size by it, so anchors keep working. «Auto» takes the
/// data's step on a low window (125 % up to 800 pixels high: 1280×720 lays out on a 1536×864 canvas) and 100 % above.
/// </summary>
public static class UiScaleMath
{
    /// <summary>The setting value of «Auto».</summary>
    public const int Auto = 0;

    /// <summary>
    /// The step in percent for the player's <paramref name="setting"/> (<see cref="Auto"/> or one of the data's steps) on a window
    /// <paramref name="windowHeight"/> pixels high. A height of 0 or less (no window: headless) counts as a big one; a setting that
    /// is no step any more (the data changed) falls back to «Auto».
    /// </summary>
    public static int Percent(int setting, int windowHeight, ThemeScale scale)
    {
        ArgumentNullException.ThrowIfNull(scale);
        if (setting != Auto && scale.Percents.Contains(setting))
        {
            return setting;
        }

        return windowHeight > 0 && windowHeight <= scale.AutoMaxHeight ? scale.AutoPercent : 100;
    }

    /// <summary>The factor of a step: 125 → 1.25.</summary>
    public static float Factor(int percent) => percent / 100f;

    /// <summary>The size of an interface root on a canvas of <paramref name="width"/> × <paramref name="height"/> at a step.</summary>
    public static (float Width, float Height) RootSize(float width, float height, int percent) =>
        (width * 100f / percent, height * 100f / percent);

    /// <summary>
    /// The stretch of the project on a window (<c>canvas_items</c>, aspect <c>expand</c>): the smaller of the two ratios to the
    /// base size, so the base fits and the longer side gets more canvas.
    /// </summary>
    public static float Stretch(int windowWidth, int windowHeight, int baseWidth, int baseHeight) =>
        Math.Min((float)windowWidth / baseWidth, (float)windowHeight / baseHeight);

    /// <summary>Screen pixels of a font size of the layout after the stretch and the interface step.</summary>
    public static float ScreenPixels(int fontSize, float stretch, int percent) => fontSize * stretch * percent / 100f;
}
