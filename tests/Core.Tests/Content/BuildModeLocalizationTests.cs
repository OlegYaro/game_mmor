using Core.Buildings;

namespace Core.Tests.Content;

public sealed class BuildModeLocalizationTests
{
    private static Dictionary<string, string[]> ReadPart() => LocalizationTests.ReadCsv(out _);

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void EveryRefusalReasonHasATooltipKey()
    {
        Dictionary<string, string[]> rows = ReadPart();

        // TooFarFromCenter was retired on 24.10.2026 (P-75): never returned, so it has no strings any more.
        foreach (BuildResult result in Enum.GetValues<BuildResult>().Where(r => r is not (BuildResult.None or BuildResult.Ok or BuildResult.TooFarFromCenter)))
        {
            Assert.Contains("build.reason." + Construction.NameOf(result), rows.Keys);
        }

        Assert.DoesNotContain("build.reason.too_far_from_center", rows.Keys);
        Assert.DoesNotContain("ui.build.result.too_far_from_center", rows.Keys);

        Assert.Contains("build.hint.place", rows.Keys);
        Assert.Contains("build.hint.place_rotate", rows.Keys);
        Assert.Contains("build.hint.move", rows.Keys);
    }
}
