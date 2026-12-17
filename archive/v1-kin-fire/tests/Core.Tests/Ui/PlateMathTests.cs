using Game.Ui;

namespace Core.Tests.Ui;

/// <summary>
/// Which resident plates are drawn (night check 01.12.2026): a plate far off the screen — the camera at an orc camp, the town's
/// residents tens of thousands of pixels away — is not drawn, since its small rounded health bar could not be triangulated there.
/// </summary>
public sealed class PlateMathTests
{
    private const float Width = 1280;
    private const float Height = 720;
    private const float Margin = 16;

    [Theory]
    [InlineData(600, 300)] // in the middle
    [InlineData(-60, 300)] // sticks out of the left edge
    [InlineData(1270, 715)] // sticks out of the bottom right corner
    [InlineData(-90, -40)] // just outside the top left corner, within the margin
    public void APlateThatTouchesTheCanvasIsDrawn(float left, float top) =>
        Assert.True(PlateMath.OnCanvas(left, top, 80, 28, Width, Height, Margin));

    [Theory]
    [InlineData(-38400, 300)] // the camera at a camp 150 tiles to the right, zoom 4
    [InlineData(600, 52000)]
    [InlineData(1300, 300)] // right of the canvas beyond the margin
    [InlineData(600, -50)] // above it beyond the margin
    public void APlateOffTheCanvasIsNotDrawn(float left, float top) =>
        Assert.False(PlateMath.OnCanvas(left, top, 80, 28, Width, Height, Margin));

    [Fact]
    public void APlateWithoutANumberIsNotDrawn() =>
        Assert.False(PlateMath.OnCanvas(float.NaN, 300, 80, 28, Width, Height, Margin));
}
