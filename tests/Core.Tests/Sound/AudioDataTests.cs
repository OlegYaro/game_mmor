using System.Text.Json;
using System.Text.Json.Nodes;
using Core.Tests.Content;
using Game.Sound;
using Json.Schema;

namespace Core.Tests.Sound;

/// <summary>The sound data in data/audio (ADR 0017): the files, their schemas, the checks of the parser and the files they name.</summary>
public sealed class AudioDataTests
{
    private static string AudioData => Path.Combine(TestPaths.Data, AudioJson.Folder);

    private static string Text(string name) => File.ReadAllText(Path.Combine(AudioData, name));

    private static AudioConfig Config => AudioConfig.Parse(Text);

    private static bool Valid(string schemaFile, string json)
    {
        JsonSchema schema = JsonSchema.Build(JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "schema", schemaFile))).RootElement);
        using JsonDocument doc = JsonDocument.Parse(json);
        return schema.Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid;
    }

    // A data file with one change made to its JSON tree.
    private static string Changed(string name, Action<JsonObject> change)
    {
        JsonObject root = JsonNode.Parse(Text(name))!.AsObject();
        change(root);
        return root.ToJsonString();
    }

    [Theory]
    [InlineData(SoundsFile.FileName, SoundsFile.SchemaFileName)]
    [InlineData(MusicFile.FileName, MusicFile.SchemaFileName)]
    [InlineData(AmbienceFile.FileName, AmbienceFile.SchemaFileName)]
    [InlineData(WorkCuesFile.FileName, WorkCuesFile.SchemaFileName)]
    [InlineData(CreditsFile.FileName, CreditsFile.SchemaFileName)]
    public void EveryDataFileMatchesItsSchema(string file, string schema) => Assert.True(Valid(schema, Text(file)), file);

    [Fact]
    public void TheDataParsesWithTheSynthesizedSetAndTheAlarmSounds()
    {
        AudioConfig config = Config;

        Assert.True(config.Sounds.Sounds.Count >= 25, $"only {config.Sounds.Sounds.Count} sounds");
        Assert.Equal("bell_alarm", config.Sounds.Events.Single(e => e.Event == AudioEventKeys.AlarmOn).Sound);
        Assert.Equal("horn_raid", config.Sounds.Events.Single(e => e.Event == AudioEventKeys.RaidWarning).Sound);
        Assert.Equal("fanfare_era", config.Sounds.Events.Single(e => e.Event == AudioEventKeys.EraReached).Sound);
        Assert.Equal(["drone_threat_loop", "drums_war_loop"], config.Music.Of(MusicMood.Battle)!.Layers.Select(l => l.Sound).Order(StringComparer.Ordinal));
        Assert.Empty(config.Music.Of(MusicMood.Peace)!.Layers);
        Assert.All(Enum.GetValues<MusicMood>(), mood => Assert.NotNull(config.Music.Of(mood)));
    }

    [Fact]
    public void TheTownMurmursByItsCrowdAndOurHornIsNotTheFoes()
    {
        // Q23 (VIS-36): our call to arms and the muster of the host are not the low horn of the foe; the crowd of the town is a yard
        // for a handful of people, a market from about ten and a full square only from 25; the cart, its horse and a blaze have sounds.
        AudioConfig config = Config;
        string Of(string key) => config.Sounds.Events.Single(e => e.Event == key).Sound;
        AmbienceLayer Bed(string id) => config.Ambience.Layers.Single(l => l.Id == id);

        Assert.Equal("horn_kin", Of(AudioEventKeys.CallToArms));
        Assert.Equal("horn_muster", Of(AudioEventKeys.CampaignMustered));
        Assert.Equal("horn_raid", Of(AudioEventKeys.RaidWarning));
        Assert.True(SoundMath.PopulationWeight(Bed("crowd_yard").Population, 5) > 0);
        Assert.Equal(0f, SoundMath.PopulationWeight(Bed("crowd_market").Population, 5));
        Assert.Equal(0f, SoundMath.PopulationWeight(Bed("crowd_square").Population, 20));
        Assert.True(SoundMath.PopulationWeight(Bed("crowd_square").Population, 60) > SoundMath.PopulationWeight(Bed("crowd_yard").Population, 60));
        Assert.All(new[] { Game.World.StreetRules.CartCreakSound, Game.World.StreetRules.HorseSnortSound }, id => Assert.True(config.Sounds.Find(id) is { Positional: true, Loop: false }, id));
        Assert.True(config.Sounds.Find("fire_blaze_loop") is { Positional: true, Loop: true });
        List<string> forScenes = ["crowd_cheer", "crowd_wail", "crowd_prayer", "horse_neigh", "hooves_trot"];
        Assert.All(forScenes, id => Assert.NotNull(config.Sounds.Find(id)));
    }

    [Fact]
    public void EveryFileTheDataNamesIsInTheGameFolder()
    {
        string audio = Path.Combine(TestPaths.Root, "src", "Game", "audio");
        List<string> missing = [.. Config.Files.Where(f => !File.Exists(Path.Combine(audio, f)))];

        Assert.Empty(missing);
        Assert.True(Config.Files.Count() >= 60);
    }

    [Fact]
    public void EveryGeneratedFileIsUsed()
    {
        string audio = Path.Combine(TestPaths.Root, "src", "Game", "audio");
        HashSet<string> named = [.. Config.Files];

        Assert.All(Directory.GetFiles(audio, "*.ogg").Select(Path.GetFileName), file => Assert.Contains(file!, named));
    }

    [Fact]
    public void TheContentSourceLeavesTheSoundDataOut()
    {
        // Sound is presentation: not content, not in the content hash, so tuning it never breaks a replay.
        Assert.DoesNotContain(TestPaths.LoadDataSource().GetFiles(), f => f.Path.StartsWith(AudioJson.Folder + "/", StringComparison.Ordinal));
    }

    [Fact]
    public void AnUnknownEventOrSoundIsRefused()
    {
        string unknownEvent = Changed(SoundsFile.FileName, root => root["events"]!.AsArray()[0]!["event"] = "raid.nonsense");
        string unknownSound = Changed(SoundsFile.FileName, root => root["events"]!.AsArray()[0]!["sound"] = "no_such_sound");

        Assert.Throws<InvalidDataException>(() => SoundsFile.Parse(unknownEvent));
        Assert.Throws<InvalidDataException>(() => SoundsFile.Parse(unknownSound));
    }

    [Fact]
    public void TwoSoundsWithOneIdOrABadFileNameAreRefused()
    {
        string twice = Changed(SoundsFile.FileName, root => root["sounds"]!.AsArray()[1]!["id"] = root["sounds"]!.AsArray()[0]!["id"]!.GetValue<string>());
        string badFile = Changed(SoundsFile.FileName, root => root["sounds"]!.AsArray()[0]!["files"] = new JsonArray("../outside.mp3"));

        Assert.Throws<InvalidDataException>(() => SoundsFile.Parse(twice));
        Assert.Throws<InvalidDataException>(() => SoundsFile.Parse(badFile));
        Assert.False(Valid(SoundsFile.SchemaFileName, badFile));
    }

    [Fact]
    public void AnUnknownBusIsRefusedByTheParserAndTheSchema()
    {
        string json = Changed(SoundsFile.FileName, root => root["sounds"]!.AsArray()[0]!["bus"] = "radio");

        Assert.ThrowsAny<JsonException>(() => SoundsFile.Parse(json));
        Assert.False(Valid(SoundsFile.SchemaFileName, json));
    }

    [Fact]
    public void AMusicLayerMustBeALoopOnTheMusicBus()
    {
        SoundsFile sounds = Config.Sounds;
        string json = Changed(MusicFile.FileName, root =>
            root["moods"]!.AsArray().Single(m => m!["mood"]!.GetValue<string>() == "threat")!["layers"]!.AsArray()[0]!["sound"] = "bell_alarm");

        Assert.Throws<InvalidDataException>(() => MusicFile.Parse(json, sounds));
    }

    [Fact]
    public void AnAmbienceBedNeedsFourSeasonsAndGrowingPopulationSteps()
    {
        SoundsFile sounds = Config.Sounds;
        string seasons = Changed(AmbienceFile.FileName, root => root["layers"]!.AsArray()[0]!["seasons"] = new JsonArray(1, 1));
        string steps = Changed(AmbienceFile.FileName, root =>
            root["layers"]!.AsArray().Single(l => l!["id"]!.GetValue<string>() == "village")!["population"] = new JsonArray(
                new JsonObject { ["residents"] = 10, ["weight"] = 0.5 }, new JsonObject { ["residents"] = 5, ["weight"] = 1 }));

        Assert.Throws<InvalidDataException>(() => AmbienceFile.Parse(seasons, sounds));
        Assert.Throws<InvalidDataException>(() => AmbienceFile.Parse(steps, sounds));
    }

    [Fact]
    public void WorkCuesNeedTheFirstSpeedAndOneShotSounds()
    {
        SoundsFile sounds = Config.Sounds;
        string noFirst = Changed(WorkCuesFile.FileName, root => root["speeds"]!.AsArray().RemoveAt(0));
        string loop = Changed(WorkCuesFile.FileName, root => root["treeFall"] = "amb_wind");

        Assert.Throws<InvalidDataException>(() => WorkCuesFile.Parse(noFirst, sounds));
        Assert.Throws<InvalidDataException>(() => WorkCuesFile.Parse(loop, sounds));
        Assert.Equal(4, Config.Cues.LimitFor(4).Speed);
        Assert.Equal(4, Config.Cues.LimitFor(5).Speed);
        Assert.Equal(1, Config.Cues.LimitFor(1).Speed);
    }

    [Fact]
    public void CreditsAllowOnlyFreeLicensesAndNameEveryoneElse()
    {
        string nonCommercial = Changed(CreditsFile.FileName, root => root["entries"]!.AsArray()[1]!["license"] = "CC-BY-NC-4.0");
        string anonymous = Changed(CreditsFile.FileName, root => root["entries"]!.AsArray()[1]!["author"] = string.Empty);
        string noText = Changed(CreditsFile.FileName, root => root["entries"]!.AsArray()[1]!["licenseFile"] = null);

        Assert.Throws<InvalidDataException>(() => CreditsFile.Parse(nonCommercial));
        Assert.Throws<InvalidDataException>(() => CreditsFile.Parse(anonymous));
        Assert.Throws<InvalidDataException>(() => CreditsFile.Parse(noText));
        Assert.All(Config.Credits.Entries.Where(e => e.LicenseFile is not null), e => Assert.True(File.Exists(Path.Combine(TestPaths.Root, e.LicenseFile!)), e.LicenseFile));
    }
}
