using Core.Tests.Content;
using Game.Sound;

namespace Core.Tests.Sound;

/// <summary>The arithmetic of the sound layer (ADR 0017): hearing by distance and zoom, ambience weights, voice limits, the strike budget.</summary>
public sealed class SoundMathTests
{
    private static readonly AudioConfig _config = AudioConfig.Parse(name => File.ReadAllText(Path.Combine(TestPaths.Data, AudioJson.Folder, name)));

    private static PoolSettings Pool => _config.Sounds.Pool;

    private static AmbienceLayer Layer(string id) => _config.Ambience.Layers.Single(l => l.Id == id);

    [Fact]
    public void TileDistanceUndoesTheIsometricProjection()
    {
        // One tile east is +16 px right and +8 px down; one tile south is -16 px and +8 px.
        Assert.Equal(1f, SoundMath.TileDistance(16, 8), 3);
        Assert.Equal(1f, SoundMath.TileDistance(-16, 8), 3);
        Assert.Equal(MathF.Sqrt(2), SoundMath.TileDistance(0, 16), 3);
    }

    [Fact]
    public void ASoundIsFullCloseQuieterFurtherAndUnheardBeyondTheRange()
    {
        const float Half = 30;
        float range = Half * Pool.HearScreens;

        float centre = SoundMath.PointGainDb(0, Half, Pool, 2)!.Value;
        float near = SoundMath.PointGainDb(range * Pool.FullFraction, Half, Pool, 2)!.Value;
        float mid = SoundMath.PointGainDb(range * 0.6f, Half, Pool, 2)!.Value;
        float edge = SoundMath.PointGainDb(range * 0.95f, Half, Pool, 2)!.Value;

        Assert.Equal(Pool.ZoomGainsDb[2], centre);
        Assert.Equal(centre, near);
        Assert.True(mid < near && edge < mid, $"{near} {mid} {edge}");
        Assert.Null(SoundMath.PointGainDb(range, Half, Pool, 2));
    }

    [Fact]
    public void CloseUpsAreLouderThanTheOverview()
    {
        // The same sound in the middle of the screen: the overview (×0.5) is quieter than the close-up (×4), like Anno 1800.
        float far = SoundMath.PointGainDb(0, 60, Pool, 0)!.Value;
        float close = SoundMath.PointGainDb(0, 8, Pool, 3)!.Value;

        Assert.True(close > far + 6, $"{far} vs {close}");
    }

    [Fact]
    public void TheMeadowBedFollowsItsShareAndFadesInWinter()
    {
        AmbienceLayer meadow = Layer("meadow");
        var allMeadow = new Dictionary<string, float> { ["meadow"] = 1f };
        var halfMeadow = new Dictionary<string, float> { ["meadow"] = 0.4f };
        var forest = new Dictionary<string, float> { ["forest"] = 1f };

        Assert.Equal(1f, SoundMath.LayerWeight(meadow, allMeadow, 0, 0, season: 0, night: false));
        Assert.Equal(0.48f, SoundMath.LayerWeight(meadow, halfMeadow, 0, 0, season: 1, night: false), 3);
        Assert.Equal(0f, SoundMath.LayerWeight(meadow, forest, 0, 0, season: 1, night: false));
        Assert.True(SoundMath.LayerWeight(meadow, allMeadow, 0, 0, season: 3, night: false) < 0.2f);
        Assert.True(SoundMath.LayerWeight(meadow, allMeadow, 0, 0, season: 0, night: true) < 0.25f);
    }

    [Fact]
    public void TheNightBedIsSilentByDayAndTheWindBlowsEverywhere()
    {
        var meadow = new Dictionary<string, float> { ["meadow"] = 1f };

        Assert.Equal(0f, SoundMath.LayerWeight(Layer("night"), meadow, 0, 0, 1, night: false));
        Assert.True(SoundMath.LayerWeight(Layer("night"), meadow, 0, 0, 1, night: true) > 0.5f);
        Assert.True(SoundMath.LayerWeight(Layer("wind"), meadow, 0, 0, 1, night: false) > 0f);
        Assert.Equal(SoundMath.SilentDb, SoundMath.LayerTargetDb(Layer("night"), 0f, 1));
    }

    [Fact]
    public void TheVillageMurmurGrowsWithTheResidentsInView()
    {
        AmbienceLayer village = Layer("village");
        var none = new Dictionary<string, float>();

        float few = SoundMath.LayerWeight(village, none, 0, 2, 1, false);
        float some = SoundMath.LayerWeight(village, none, 0, 10, 1, false);
        float between = SoundMath.LayerWeight(village, none, 0, 20, 1, false);
        float many = SoundMath.LayerWeight(village, none, 0, 300, 1, false);

        Assert.Equal(0f, few);
        Assert.Equal(0.6f, some, 3);
        Assert.InRange(between, 0.6f, 1f);
        Assert.Equal(1f, many);
    }

    [Fact]
    public void ASoundWaitsForItsCooldownAndItsVoices()
    {
        SoundDef chop = _config.Sounds.Find("chop_wood")!;
        double cooldown = chop.CooldownMs / 1000.0;

        Assert.True(SoundMath.CanStart(chop, 10, null, 0));
        Assert.False(SoundMath.CanStart(chop, 10 + (cooldown / 2), 10, 0));
        Assert.True(SoundMath.CanStart(chop, 10 + cooldown + 0.001, 10, 0));
        Assert.False(SoundMath.CanStart(chop, 10 + cooldown + 0.001, 10, 0, cooldownScale: 2.5f));
        Assert.False(SoundMath.CanStart(chop, 100, 10, chop.MaxVoices));
    }

    [Fact]
    public void FastSpeedsThinTheStrikesOut()
    {
        var budget = new StrikeBudget();
        SpeedLimit x1 = _config.Cues.LimitFor(1);
        SpeedLimit x4 = _config.Cues.LimitFor(4);

        int started = Enumerable.Range(0, 100).Count(i => budget.TryTake(i * 0.005, x1));
        var fast = new StrikeBudget();
        int startedFast = Enumerable.Range(0, 100).Count(i => fast.TryTake(i * 0.005, x4));

        Assert.Equal(x1.MaxPerSecond, started);
        Assert.Equal(x4.MaxPerSecond, startedFast);
        Assert.True(x4.MaxPerSecond < x1.MaxPerSecond && x4.CooldownScale > x1.CooldownScale);
        Assert.True(budget.TryTake(1.01, x1));
    }

    [Fact]
    public void MoveTowardStopsAtTheTarget()
    {
        Assert.Equal(-10f, SoundMath.MoveToward(-20f, -10f, 15f));
        Assert.Equal(-15f, SoundMath.MoveToward(-20f, -10f, 5f));
        Assert.Equal(-25f, SoundMath.MoveToward(-20f, -80f, 5f));
    }
}
