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

        // Retired values are never returned, so they have no strings any more: TooFarFromCenter on 24.10.2026 (P-75), the
        // disbanding truce and the promotion to an archer on 25.10.2026.
        BuildResult[] retired = [BuildResult.TooFarFromCenter, BuildResult.DisbandForbidden, BuildResult.NotSkilled, BuildResult.LevelTooLow];
        foreach (BuildResult result in Enum.GetValues<BuildResult>().Where(r => r is not (BuildResult.None or BuildResult.Ok) && !retired.Contains(r)))
        {
            Assert.Contains("build.reason." + Construction.NameOf(result), rows.Keys);
        }

        foreach (BuildResult result in retired)
        {
            Assert.DoesNotContain("build.reason." + Construction.NameOf(result), rows.Keys);
            Assert.DoesNotContain("ui.build.result." + Construction.NameOf(result), rows.Keys);
        }

        Assert.Contains("build.hint.place", rows.Keys);
        Assert.Contains("build.hint.place_rotate", rows.Keys);
        Assert.Contains("build.hint.move", rows.Keys);
    }
}
