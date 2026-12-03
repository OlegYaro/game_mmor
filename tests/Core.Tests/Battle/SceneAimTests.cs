using Core.Tests.Content;
using Game.Cinema;

namespace Core.Tests.Battle;

// VIS-07: the horn's scene looks at the horde near where the raid comes out, not at the bare edge.
public sealed class SceneAimTests
{
    [Fact]
    public void AimsAtTheMiddleOfTheNearbyEnemies()
    {
        (int X, int Y) aim = SceneAim.Horde((10, 10), [(14, 10), (16, 12), (15, 8)], 8);

        Assert.Equal((15, 10), aim);
    }

    [Fact]
    public void FarEnemiesDoNotPullTheShot()
    {
        (int X, int Y) aim = SceneAim.Horde((10, 10), [(12, 10), (60, 60)], 8);

        Assert.Equal((12, 10), aim);
    }

    [Fact]
    public void WithoutEnemiesOrRadiusTheShotStaysOnThePlace()
    {
        Assert.Equal((10, 10), SceneAim.Horde((10, 10), [], 8));
        Assert.Equal((10, 10), SceneAim.Horde((10, 10), [(12, 10)], 0));
    }

    [Fact]
    public void CinemaDataBringsTheScenesCloser()
    {
        string path = Path.Combine(TestPaths.Data, CinemaFile.Folder, CinemaFile.FileName);
        CinemaFile file = CinemaFile.Parse(File.ReadAllText(path));

        Assert.True(file.Timing.HornZoom > 2f);
        Assert.True(file.Timing.HornAimTiles > 0);
        Assert.True(file.Timing.EraZoom > 1f);
        Assert.True(file.Timing.EraRingFraction < 0.35f);
    }
}
