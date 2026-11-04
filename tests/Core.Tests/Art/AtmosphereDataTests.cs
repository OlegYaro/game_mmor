using System.Text.Json;
using System.Text.Json.Nodes;
using Core.Tests.Content;
using Game.World;
using Json.Schema;

namespace Core.Tests.Art;

/// <summary>The look of the world in data/art/atmosphere.json (ADR 0016): the file, its schema and the checks of the parser.</summary>
public sealed class AtmosphereDataTests
{
    private static string DataText => File.ReadAllText(Path.Combine(TestPaths.Data, AtmosphereFile.DataPath));

    private static JsonSchema Schema =>
        JsonSchema.Build(JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "schema", AtmosphereFile.SchemaFileName))).RootElement);

    private static bool Valid(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        return Schema.Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid;
    }

    // The data file with one change made to its JSON tree.
    private static string Changed(Action<JsonObject> change)
    {
        JsonObject root = JsonNode.Parse(DataText)!.AsObject();
        change(root);
        return root.ToJsonString();
    }

    [Fact]
    public void TheDataFileParsesWithTheThreePresetsAndWarmFilmFirst()
    {
        AtmosphereFile file = AtmosphereFile.Parse(DataText);

        Assert.Equal(["warm_film", "northern_cold", "heroic_bright"], file.Presets.Select(p => p.Id));
        Assert.Equal("warm_film", file.DefaultPreset);
        Assert.Equal(7, file.States.All.Count); // wave 2b: the militia's muster; wave 3: the winter
        Assert.True(file.States.Militia.GlowScale > file.States.Normal.GlowScale, "the torches of the muster burn brighter");
        Assert.True(file.States.Winter is { } winter && winter.Saturation < file.States.Normal.Saturation, "the winter is paler");
        Assert.True(file.Particles.SnowPerSecond > 0, "snow falls in winter");
        Assert.Equal(3, file.Quality.All.Count);
    }

    [Fact]
    public void TheDataFileMatchesItsSchema() => Assert.True(Valid(DataText));

    [Fact]
    public void HighQualityTurnsEverythingOnAndLowDropsTheCostlyPasses()
    {
        AtmosphereFile file = AtmosphereFile.Parse(DataText);
        QualityLevel high = file.Quality.High;
        QualityLevel low = file.Quality.Low;

        Assert.True(high is { ColorGrade: true, Clouds: true, Shadows: true, Glow: true, Wind: true, Water: true, Mist: true, Particles: 1f });
        Assert.True(low is { ColorGrade: false, Clouds: false, Glow: false, Wind: false, Water: false, Mist: false, Particles: 0f });
        Assert.True(file.Quality.Medium.Particles is > 0f and < 1f);
    }

    [Fact]
    public void NoStateDarkensTheWorldLikeANight()
    {
        // The owner removed the night (OD-B14): a state may cool or grey the picture, never black it out.
        AtmosphereFile file = AtmosphereFile.Parse(DataText);

        Assert.All(file.States.All, s => Assert.InRange(s.Brightness, 0.85f, 1.2f));
        Assert.All(file.Presets, p => Assert.InRange(p.Brightness, 0.85f, 1.2f));
        Assert.Equal("#FFFFFF", file.States.Normal.Tint);
        Assert.Equal(0f, file.States.Normal.Vignette);
    }

    [Theory]
    [InlineData("unknown member")]
    [InlineData("missing member")]
    [InlineData("bad colour")]
    [InlineData("out of range")]
    public void TheSchemaRejectsBadData(string kind)
    {
        string json = kind switch
        {
            "unknown member" => Changed(r => r["clouds"]!.AsObject()["thunder"] = 1),
            "missing member" => Changed(r => r.Remove("wind")),
            "bad colour" => Changed(r => r["shadows"]!.AsObject()["color"] = "red"),
            _ => Changed(r => r["clouds"]!.AsObject()["strength"] = 5.0),
        };

        Assert.False(Valid(json), kind);
        Assert.ThrowsAny<Exception>(() => AtmosphereFile.Parse(json));
    }

    [Theory]
    [InlineData("missing default")]
    [InlineData("two presets")]
    [InlineData("twin ids")]
    [InlineData("mist hours")]
    [InlineData("flock range")]
    [InlineData("leaf colour")]
    public void TheParserRejectsWhatTheSchemaCannotSee(string kind)
    {
        string json = kind switch
        {
            "missing default" => Changed(r => r["defaultPreset"] = "noir"),
            "two presets" => Changed(r => r["presets"]!.AsArray().RemoveAt(2)),
            "twin ids" => Changed(r => r["presets"]![1]!.AsObject()["id"] = "warm_film"),
            "mist hours" => Changed(r => r["mist"]!.AsObject()["peakHour"] = 11.0),
            "flock range" => Changed(r => r["particles"]!.AsObject()["flockMin"] = 12),
            _ => Changed(r => r["particles"]!.AsObject()["leafColors"]!.AsArray().Add("green")),
        };

        Assert.Throws<InvalidDataException>(() => AtmosphereFile.Parse(json));
    }
}
