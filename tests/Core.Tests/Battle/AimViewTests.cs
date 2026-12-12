using Core.Tests.Content;
using Game.Battle;

namespace Core.Tests.Battle;

/// <summary>Step 4, wave 4.16 (VIS-23): the colour rule of the aim circle, the reach squares, the arc and the strength bar's zoom rule.</summary>
public sealed class AimViewTests
{
    private static BattleViewFile View => BattleViewFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, BattleViewFile.Folder, BattleViewFile.FileName)));

    [Fact]
    public void TheDataSaysGreenAboveSixtyAndYellowAboveThirtyPercent()
    {
        Assert.Equal(600, View.AimGreenAbovePermille);
        Assert.Equal(300, View.AimYellowAbovePermille);
        Assert.Equal(2f, View.WallBarMaxZoom);
    }

    [Theory]
    [InlineData(1000, AimQuality.Green)]
    [InlineData(601, AimQuality.Green)]
    [InlineData(600, AimQuality.Yellow)]
    [InlineData(301, AimQuality.Yellow)]
    [InlineData(300, AimQuality.Red)]
    [InlineData(0, AimQuality.Red)]
    public void TheCircleIsGreenAboveTheGreenThresholdYellowAboveTheYellowOneRedOtherwise(int permille, AimQuality expected)
    {
        BattleViewFile view = View;
        Assert.Equal(expected, AimView.QualityOf(permille, view.AimGreenAbovePermille, view.AimYellowAbovePermille));
    }

    [Fact]
    public void TheYellowThresholdMustBeBelowTheGreenOne()
    {
        string json = File.ReadAllText(Path.Combine(TestPaths.Data, BattleViewFile.Folder, BattleViewFile.FileName)).Replace("\"aimYellowAbovePermille\": 300", "\"aimYellowAbovePermille\": 700", StringComparison.Ordinal);
        Assert.ThrowsAny<Exception>(() => BattleViewFile.Parse(json));
    }

    [Theory]
    [InlineData(0.5f, true)]
    [InlineData(2f, true)]
    [InlineData(3f, false)]
    [InlineData(4f, false)]
    public void TheWallBarShowsOnlyAtTheZoomsThatAreNotTooClose(float zoom, bool shown) =>
        Assert.Equal(shown, AimView.WallBarShown(zoom, View.WallBarMaxZoom));

    [Fact]
    public void ARingIsTheSquareOfTilesWithinTheRadiusAroundTheTile()
    {
        (float U, float V)[] ring = AimView.SquareCorners(10, 20, 3);
        Assert.Equal([(6.5f, 16.5f), (13.5f, 16.5f), (13.5f, 23.5f), (6.5f, 23.5f)], ring);
        (float U, float V)[] one = AimView.SquareCorners(5, 5, 0); // a spread of 0: the one tile
        Assert.Equal([(4.5f, 4.5f), (5.5f, 4.5f), (5.5f, 5.5f), (4.5f, 5.5f)], one);
    }

    [Fact]
    public void TheArcStartsAndEndsOnTheEndPointsAndRisesInTheMiddle()
    {
        (float X, float Y)[] arc = AimView.Arc(0f, 100f, 100f, 100f, 30f, 10);
        Assert.Equal(11, arc.Length);
        Assert.Equal((0f, 100f), arc[0]);
        Assert.Equal((100f, 100f), arc[^1]);
        Assert.Equal(70f, arc[5].Y, 0.001f); // the middle: 30 pixels above the chord
        Assert.All(arc, p => Assert.True(p.Y <= 100f + 0.001f));
        Assert.Equal(30f, AimView.RiseOf(100f, 0.35f, 30f)); // capped
        Assert.Equal(10f, AimView.RiseOf(100f, 0.1f, 30f));
    }
}
