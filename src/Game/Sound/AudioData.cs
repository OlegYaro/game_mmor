using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Game.Sound;

// The sound data (ADR 0017): data/audio/{sounds,music,ambience,anim_cues,credits}.json, schemas data/schema/audio_*.schema.json
// (tools/schemagen.sh). Plain C# without Godot on purpose: SchemaGen compiles this file to write the schemas and the tests read
// the data through it. These are presentation numbers, not balance: floats are fine here (Core never sees them), and the
// folder is not content (the content sources skip data/audio, so the content hash and the replays do not depend on sound).

/// <summary>The audio buses (<c>src/Game/default_bus_layout.tres</c>); each has its own volume in the settings.</summary>
public enum AudioBusKind
{
    /// <summary>Music and the procedural threat layers.</summary>
    Music,

    /// <summary>Ambience beds and spot sounds; muffled on pause.</summary>
    Ambient,

    /// <summary>The world: work, fights, steps; fades out on pause.</summary>
    Sfx,

    /// <summary>Interface and signals (clicks, the alarm bell, the horn): never muffled, it is feedback.</summary>
    Ui,
}

/// <summary>The states of the music (<c>MusicMoods</c>).</summary>
public enum MusicMood
{
    /// <summary>The main menu.</summary>
    Menu,

    /// <summary>No threat.</summary>
    Peace,

    /// <summary>A raid is announced or the alarm rings.</summary>
    Threat,

    /// <summary>Enemies are fighting on the map.</summary>
    Battle,

    /// <summary>A short time after a raid was beaten off or a new era came.</summary>
    Triumph,
}

/// <summary>Shared rules of the audio data files: the strict reader and the attribute checks.</summary>
public static class AudioJson
{
    /// <summary>Pattern of a sound id.</summary>
    public const string IdPattern = "^[a-z][a-z0-9_]*$";

    /// <summary>Pattern of a file under <c>src/Game/audio/</c> (<c>res://audio/</c>): a relative path to an .ogg or .wav.</summary>
    public const string FilePattern = "^[a-z0-9_/]+\\.(ogg|wav)$";

    /// <summary>Folder of the audio data files under <c>data/</c>.</summary>
    public const string Folder = "audio";

    /// <summary>Serializer options: the strict rules of the content files (camelCase, no unknown members, required parameters, enums as snake_case strings).</summary>
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        AllowTrailingCommas = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false) },
    };

    /// <summary>Reads <paramref name="json"/> as <typeparamref name="T"/> and checks its attributes; throws on invalid data.</summary>
    public static T Read<T>(string json, string name)
        where T : class
    {
        T file = JsonSerializer.Deserialize<T>(json, Options) ?? throw new InvalidDataException($"The audio file {name} is empty.");
        CheckAttributes(file, name);
        return file;
    }

    /// <summary>Throws when <paramref name="condition"/> is false.</summary>
    public static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidDataException(message);
        }
    }

    // A record of the Game layer's data files (sound, cinema; ADR 0017, 0019): its attributes are checked too.
    private static bool IsDataType(Type type) => !type.IsEnum && type.Namespace is { } ns && ns.StartsWith("Game.", StringComparison.Ordinal);

    // The Range and RegularExpression attributes of `node` and of every record and list under it.
    private static void CheckAttributes(object node, string path)
    {
        var results = new List<ValidationResult>();
        if (!Validator.TryValidateObject(node, new ValidationContext(node), results, validateAllProperties: true))
        {
            throw new InvalidDataException($"{path}: {results[0].ErrorMessage}");
        }

        foreach (PropertyInfo property in node.GetType().GetProperties())
        {
            if (property.GetIndexParameters().Length > 0 || property.GetCustomAttribute<JsonIgnoreAttribute>() is not null)
            {
                continue;
            }

            object? value = property.GetValue(node);
            if (value is System.Collections.IEnumerable items and not string)
            {
                foreach (object? item in items)
                {
                    if (item is string text)
                    {
                        foreach (RegularExpressionAttribute pattern in property.GetCustomAttributes<ItemPatternAttribute>())
                        {
                            Require(pattern.IsValid(text), $"{path}.{property.Name}: '{text}' does not match {pattern.Pattern}.");
                        }
                    }
                    else if (item is not null && IsDataType(item.GetType()))
                    {
                        CheckAttributes(item, $"{path}.{property.Name}");
                    }
                }
            }
            else if (value is not null && IsDataType(value.GetType()))
            {
                CheckAttributes(value, $"{path}.{property.Name}");
            }
        }
    }
}

/// <summary>A pattern every string of a list must match (the list's own attribute cannot say it; the schema does not either).</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class ItemPatternAttribute(string pattern) : RegularExpressionAttribute(pattern)
{
    /// <inheritdoc/>
    public override bool IsValid(object? value) => value is not string text || base.IsValid(text);
}

/// <summary>The file <c>data/audio/sounds.json</c>: the voices and the levels, every sound and which event plays which sound.</summary>
/// <param name="Pool">Voices, hearing range, panning, ducking and pause.</param>
/// <param name="Sounds">Every sound the game plays.</param>
/// <param name="Events">Which sound an event of the game plays (<see cref="AudioEventKeys"/>); an event not listed is silent.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record SoundsFile(PoolSettings Pool, IReadOnlyList<SoundDef> Sounds, IReadOnlyList<EventSound> Events, [property: JsonPropertyName("$schema")] string? Schema = null)
{
    /// <summary>File name under <c>data/audio/</c>.</summary>
    public const string FileName = "sounds.json";

    /// <summary>File name of the schema under <c>data/schema/</c>.</summary>
    public const string SchemaFileName = "audio_sounds.schema.json";

    /// <summary>The sound with <paramref name="id"/>, or null.</summary>
    public SoundDef? Find(string id) => Sounds.FirstOrDefault(s => s.Id == id);

    /// <summary>Reads and checks the file.</summary>
    public static SoundsFile Parse(string json)
    {
        SoundsFile file = AudioJson.Read<SoundsFile>(json, FileName);
        AudioJson.Require(file.Pool.ZoomGainsDb.Count == PoolSettings.ZoomLevels, $"pool.zoomGainsDb needs {PoolSettings.ZoomLevels} values, one per camera zoom.");
        AudioJson.Require(file.Sounds.Select(s => s.Id).Distinct(StringComparer.Ordinal).Count() == file.Sounds.Count, "Two sounds share an id.");
        foreach (SoundDef sound in file.Sounds)
        {
            AudioJson.Require(sound.Files.Count > 0, $"Sound '{sound.Id}' has no file.");
        }

        foreach (EventSound entry in file.Events)
        {
            AudioJson.Require(AudioEventKeys.All.Contains(entry.Event), $"Unknown event '{entry.Event}'.");
            AudioJson.Require(file.Find(entry.Sound) is not null, $"Event '{entry.Event}' plays the unknown sound '{entry.Sound}'.");
        }

        AudioJson.Require(file.Events.Select(e => e.Event).Distinct(StringComparer.Ordinal).Count() == file.Events.Count, "An event is listed twice.");
        return file;
    }
}

/// <summary>The voice pool and the levels shared by every sound.</summary>
/// <param name="WorldVoices">Players for world sounds (panned by position).</param>
/// <param name="UiVoices">Players for interface sounds and sounds without a position.</param>
/// <param name="HearScreens">A world sound is heard up to this many half-screens from the screen centre (so the range follows the zoom).</param>
/// <param name="FullFraction">Within this fraction of the hearing range a world sound plays at full level.</param>
/// <param name="Panning">Panning strength of world sounds (0 centre, 1 hard left/right).</param>
/// <param name="ZoomGainsDb">Level of world sounds per camera zoom step (far to near: ×0.5, ×1, ×2, ×4), dB.</param>
/// <param name="DuckDb">Music and ambience dip by this much while a ducking sound (bell, horn) plays.</param>
/// <param name="DuckSeconds">How long the dip holds.</param>
/// <param name="DuckFadeSeconds">How fast the dip comes and goes.</param>
/// <param name="PauseFadeSeconds">How fast the world sounds fade on pause.</param>
/// <param name="MusicPauseCutoffHz">Low-pass cut-off of the music on pause ("behind glass").</param>
/// <param name="AmbientPauseCutoffHz">Low-pass cut-off of the ambience on pause.</param>
/// <param name="MuteUnfocused">True mutes everything while the game window has no focus.</param>
public sealed record PoolSettings(
    [property: Range(4, 64)] int WorldVoices,
    [property: Range(2, 32)] int UiVoices,
    [property: Range(0.2, 4.0)] float HearScreens,
    [property: Range(0.0, 1.0)] float FullFraction,
    [property: Range(0.0, 1.0)] float Panning,
    IReadOnlyList<float> ZoomGainsDb,
    [property: Range(-30.0, 0.0)] float DuckDb,
    [property: Range(0.0, 10.0)] float DuckSeconds,
    [property: Range(0.01, 5.0)] float DuckFadeSeconds,
    [property: Range(0.01, 5.0)] float PauseFadeSeconds,
    [property: Range(100.0, 20000.0)] float MusicPauseCutoffHz,
    [property: Range(100.0, 20000.0)] float AmbientPauseCutoffHz,
    bool MuteUnfocused)
{
    /// <summary>Camera zoom steps (<c>WorldCamera.ZoomLevels</c>).</summary>
    public const int ZoomLevels = 4;
}

/// <summary>One sound: its files (a random one plays) and how it is played.</summary>
/// <param name="Id">Id the events and cues use.</param>
/// <param name="Bus">Bus it plays on.</param>
/// <param name="Files">Files under <c>src/Game/audio/</c> (variants; one is picked at random each time).</param>
/// <param name="VolumeDb">Level, dB.</param>
/// <param name="PitchJitter">Random pitch change each time, as a fraction (0.06 = ±6%).</param>
/// <param name="MaxVoices">Most copies playing at once.</param>
/// <param name="CooldownMs">Least real time between two starts, ms.</param>
/// <param name="Positional">True: played at a place on the map (fades with distance, panned).</param>
/// <param name="Loop">True: loops until stopped (ambience, music layers).</param>
/// <param name="Duck">True: music and ambience dip while it plays (bell, horn).</param>
public sealed record SoundDef(
    [property: RegularExpression(AudioJson.IdPattern)] string Id,
    AudioBusKind Bus,
    [property: ItemPattern(AudioJson.FilePattern)] IReadOnlyList<string> Files,
    [property: Range(-40.0, 12.0)] float VolumeDb,
    [property: Range(0.0, 0.5)] float PitchJitter,
    [property: Range(1, 16)] int MaxVoices,
    [property: Range(0, 60000)] int CooldownMs,
    bool Positional,
    bool Loop,
    bool Duck);

/// <summary>The sound of one event key.</summary>
/// <param name="Event">Event key (<see cref="AudioEventKeys"/>).</param>
/// <param name="Sound">Sound id.</param>
public sealed record EventSound([property: RegularExpression("^[a-z_]+\\.[a-z_]+$")] string Event, [property: RegularExpression(AudioJson.IdPattern)] string Sound);

/// <summary>The file <c>data/audio/music.json</c>: what plays in each <see cref="MusicMood"/> and how the moods change.</summary>
/// <param name="FadeSeconds">Cross-fade between two moods.</param>
/// <param name="TriumphSeconds">How long the triumph lasts before peace returns.</param>
/// <param name="SilenceMinSeconds">Shortest silence between two tracks of a playlist.</param>
/// <param name="SilenceMaxSeconds">Longest silence between two tracks.</param>
/// <param name="TriumphEvents">Event keys that start a triumph.</param>
/// <param name="Moods">One entry per mood.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record MusicFile(
    [property: Range(0.1, 30.0)] float FadeSeconds,
    [property: Range(1.0, 120.0)] float TriumphSeconds,
    [property: Range(0.0, 600.0)] float SilenceMinSeconds,
    [property: Range(0.0, 600.0)] float SilenceMaxSeconds,
    IReadOnlyList<string> TriumphEvents,
    IReadOnlyList<MoodDef> Moods,
    [property: JsonPropertyName("$schema")] string? Schema = null)
{
    /// <summary>File name under <c>data/audio/</c>.</summary>
    public const string FileName = "music.json";

    /// <summary>File name of the schema under <c>data/schema/</c>.</summary>
    public const string SchemaFileName = "audio_music.schema.json";

    /// <summary>The entry of <paramref name="mood"/>, or null.</summary>
    public MoodDef? Of(MusicMood mood) => Moods.FirstOrDefault(m => m.Mood == mood);

    /// <summary>Reads and checks the file (sound ids are checked against <paramref name="sounds"/>).</summary>
    public static MusicFile Parse(string json, SoundsFile sounds)
    {
        MusicFile file = AudioJson.Read<MusicFile>(json, FileName);
        AudioJson.Require(file.SilenceMinSeconds <= file.SilenceMaxSeconds, "music: the silence range has its minimum above its maximum.");
        AudioJson.Require(file.Moods.Select(m => m.Mood).Distinct().Count() == file.Moods.Count, "music: a mood is listed twice.");
        foreach (string key in file.TriumphEvents)
        {
            AudioJson.Require(AudioEventKeys.All.Contains(key), $"music: unknown triumph event '{key}'.");
        }

        foreach (MoodDef mood in file.Moods)
        {
            foreach (MusicLayer layer in mood.Layers)
            {
                SoundDef? sound = sounds.Find(layer.Sound);
                AudioJson.Require(sound is { Loop: true, Bus: AudioBusKind.Music }, $"music: layer '{layer.Sound}' of {mood.Mood} is not a looping music sound.");
            }
        }

        return file;
    }
}

/// <summary>What plays in one mood: a playlist of tracks (with silences between) and looping layers under it.</summary>
/// <param name="Mood">The mood.</param>
/// <param name="Tracks">Music files under <c>src/Game/audio/</c>, played one after another; may be empty (no music yet).</param>
/// <param name="Layers">Looping music sounds started together (the procedural drums and drone).</param>
public sealed record MoodDef(MusicMood Mood, [property: ItemPattern(AudioJson.FilePattern)] IReadOnlyList<string> Tracks, IReadOnlyList<MusicLayer> Layers);

/// <summary>One looping layer of a mood.</summary>
/// <param name="Sound">Sound id (a looping sound on the music bus).</param>
/// <param name="VolumeDb">Its level in this mood, dB.</param>
public sealed record MusicLayer([property: RegularExpression(AudioJson.IdPattern)] string Sound, [property: Range(-40.0, 12.0)] float VolumeDb);

/// <summary>The file <c>data/audio/ambience.json</c>: the beds mixed by what the camera shows, the spot sounds and the fires.</summary>
/// <param name="UpdateSeconds">How often the view is sampled.</param>
/// <param name="SampleGrid">The view is sampled on a grid of this many points per side.</param>
/// <param name="FadeDbPerSecond">How fast a bed's level follows its target.</param>
/// <param name="Layers">The beds.</param>
/// <param name="Spots">Single sounds at random places of the view (birds).</param>
/// <param name="Fire">The crackle of the nearest fire on screen.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record AmbienceFile(
    [property: Range(0.05, 5.0)] float UpdateSeconds,
    [property: Range(2, 32)] int SampleGrid,
    [property: Range(1.0, 120.0)] float FadeDbPerSecond,
    IReadOnlyList<AmbienceLayer> Layers,
    IReadOnlyList<SpotDef> Spots,
    FireSettings Fire,
    [property: JsonPropertyName("$schema")] string? Schema = null)
{
    /// <summary>File name under <c>data/audio/</c>.</summary>
    public const string FileName = "ambience.json";

    /// <summary>File name of the schema under <c>data/schema/</c>.</summary>
    public const string SchemaFileName = "audio_ambience.schema.json";

    /// <summary>Seasons of the calendar (spring, summer, autumn, winter).</summary>
    public const int Seasons = 4;

    /// <summary>Reads and checks the file (sound ids are checked against <paramref name="sounds"/>).</summary>
    public static AmbienceFile Parse(string json, SoundsFile sounds)
    {
        AmbienceFile file = AudioJson.Read<AmbienceFile>(json, FileName);
        foreach (AmbienceLayer layer in file.Layers)
        {
            AudioJson.Require(sounds.Find(layer.Sound) is { Loop: true, Bus: AudioBusKind.Ambient }, $"ambience: '{layer.Sound}' is not a looping ambient sound.");
            AudioJson.Require(layer.Seasons.Count == Seasons && layer.ZoomGainsDb.Count == PoolSettings.ZoomLevels, $"ambience: layer '{layer.Id}' needs {Seasons} seasons and {PoolSettings.ZoomLevels} zoom gains.");
            AudioJson.Require(layer.Population.Zip(layer.Population.Skip(1)).All(p => p.First.Residents < p.Second.Residents), $"ambience: the population steps of '{layer.Id}' must grow.");
        }

        AudioJson.Require(file.Layers.Select(l => l.Id).Distinct(StringComparer.Ordinal).Count() == file.Layers.Count, "ambience: two layers share an id.");
        foreach (SpotDef spot in file.Spots)
        {
            AudioJson.Require(sounds.Find(spot.Sound) is { Loop: false }, $"ambience: spot '{spot.Sound}' is not a one-shot sound.");
            AudioJson.Require(spot.MinSeconds <= spot.MaxSeconds && spot.Seasons.Count == Seasons, $"ambience: spot '{spot.Sound}' has a bad interval or season list.");
        }

        AudioJson.Require(sounds.Find(file.Fire.Sound) is { Loop: true, Positional: true }, $"ambience: the fire '{file.Fire.Sound}' is not a looping positional sound.");
        return file;
    }
}

/// <summary>One ambience bed: its weight is its base plus the share of its biomes and water in view, then season, day or night and zoom.</summary>
/// <param name="Id">Layer id.</param>
/// <param name="Sound">Looping ambient sound.</param>
/// <param name="VolumeDb">Level at full weight, dB.</param>
/// <param name="Base">Weight it has anywhere (0 none).</param>
/// <param name="Biomes">Weight per share of a biome in view.</param>
/// <param name="Water">Weight per share of water tiles (river, lake, sea) in view.</param>
/// <param name="Seasons">Factor per season (spring, summer, autumn, winter).</param>
/// <param name="Day">Factor by day.</param>
/// <param name="Night">Factor at night (the night is off in the data now, P-40; kept for when it returns).</param>
/// <param name="ZoomGainsDb">Level per zoom step (far to near), dB.</param>
/// <param name="Population">When not empty: weight by residents in view (steps, interpolated) instead of the biomes.</param>
public sealed record AmbienceLayer(
    [property: RegularExpression(AudioJson.IdPattern)] string Id,
    [property: RegularExpression(AudioJson.IdPattern)] string Sound,
    [property: Range(-40.0, 12.0)] float VolumeDb,
    [property: Range(0.0, 1.0)] float Base,
    IReadOnlyList<BiomeWeight> Biomes,
    [property: Range(0.0, 4.0)] float Water,
    IReadOnlyList<float> Seasons,
    [property: Range(0.0, 2.0)] float Day,
    [property: Range(0.0, 2.0)] float Night,
    IReadOnlyList<float> ZoomGainsDb,
    IReadOnlyList<PopulationStep> Population);

/// <summary>Weight of one biome's share in view.</summary>
/// <param name="Biome">Land biome name (<c>meadow</c>, <c>forest</c>, <c>mountain</c>, <c>wasteland</c>).</param>
/// <param name="Weight">Weight per share (1 = the full bed when the whole view is this biome).</param>
public sealed record BiomeWeight([property: RegularExpression("^(meadow|forest|mountain|wasteland)$")] string Biome, [property: Range(0.0, 4.0)] float Weight);

/// <summary>A step of the settlement murmur: at <paramref name="Residents"/> residents in view the weight is <paramref name="Weight"/>.</summary>
/// <param name="Residents">Residents in view.</param>
/// <param name="Weight">Weight there.</param>
public sealed record PopulationStep([property: Range(0, 10000)] int Residents, [property: Range(0.0, 1.0)] float Weight);

/// <summary>Single sounds at random places of the view: birds over forest and meadow.</summary>
/// <param name="Sound">One-shot sound.</param>
/// <param name="Biomes">Biomes it belongs to.</param>
/// <param name="MinShare">Least share of these biomes in view for it to play.</param>
/// <param name="MinSeconds">Shortest wait between two.</param>
/// <param name="MaxSeconds">Longest wait.</param>
/// <param name="Seasons">Chance factor per season (0 never).</param>
public sealed record SpotDef(
    [property: RegularExpression(AudioJson.IdPattern)] string Sound,
    [property: ItemPattern("^(meadow|forest|mountain|wasteland)$")] IReadOnlyList<string> Biomes,
    [property: Range(0.0, 1.0)] float MinShare,
    [property: Range(0.5, 600.0)] float MinSeconds,
    [property: Range(0.5, 600.0)] float MaxSeconds,
    IReadOnlyList<float> Seasons);

/// <summary>The crackle of the nearest fire in view.</summary>
/// <param name="Buildings">Building ids that burn (campfire, the orcs' bonfire).</param>
/// <param name="Sound">Looping positional sound.</param>
public sealed record FireSettings([property: ItemPattern(AudioJson.IdPattern)] IReadOnlyList<string> Buildings, [property: RegularExpression(AudioJson.IdPattern)] string Sound);

/// <summary>The file <c>data/audio/anim_cues.json</c>: strikes of work in step with the animation, steps, the building site.</summary>
/// <param name="StrikeFrame">Frame of a work animation the strike lands on (the cells have 2 frames, ADR 0010).</param>
/// <param name="MinZoomIndex">Work strikes play from this zoom step on (0 far … 3 near).</param>
/// <param name="Jobs">The sound of each job kind (Core <c>JobKinds</c> names).</param>
/// <param name="Workshops">The sound of a craft job by its workshop building (overrides the <c>craft</c> job).</param>
/// <param name="Construction">The hammering of building sites.</param>
/// <param name="TreeFall">Sound of a falling tree.</param>
/// <param name="Steps">The hero's steps close up.</param>
/// <param name="Speeds">Limits per game speed (×1, ×2, ×4, the developer's ×20): at high speed the strikes thin out instead of rattling.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record WorkCuesFile(
    [property: Range(0, 15)] int StrikeFrame,
    [property: Range(0, 3)] int MinZoomIndex,
    IReadOnlyList<JobCue> Jobs,
    IReadOnlyList<WorkshopCue> Workshops,
    ConstructionCue Construction,
    [property: RegularExpression(AudioJson.IdPattern)] string TreeFall,
    StepSettings Steps,
    IReadOnlyList<SpeedLimit> Speeds,
    [property: JsonPropertyName("$schema")] string? Schema = null)
{
    /// <summary>File name under <c>data/audio/</c>.</summary>
    public const string FileName = "anim_cues.json";

    /// <summary>File name of the schema under <c>data/schema/</c>.</summary>
    public const string SchemaFileName = "audio_cues.schema.json";

    /// <summary>The limit for <paramref name="speed"/> (the nearest lower listed speed, or the first).</summary>
    public SpeedLimit LimitFor(int speed) => Speeds.Where(s => s.Speed <= speed).OrderByDescending(s => s.Speed).FirstOrDefault() ?? Speeds[0];

    /// <summary>Reads and checks the file (sound ids are checked against <paramref name="sounds"/>).</summary>
    public static WorkCuesFile Parse(string json, SoundsFile sounds)
    {
        WorkCuesFile file = AudioJson.Read<WorkCuesFile>(json, FileName);
        AudioJson.Require(file.Speeds.Count > 0 && file.Speeds.Any(s => s.Speed == 1), "anim_cues: the speeds need an entry for ×1.");
        IEnumerable<string> ids = file.Jobs.Select(j => j.Sound).Concat(file.Workshops.Select(w => w.Sound))
            .Concat([file.Construction.Sound, file.TreeFall, file.Steps.Grass, file.Steps.Stone, file.Steps.Wood]);
        foreach (string id in ids)
        {
            AudioJson.Require(sounds.Find(id) is { Loop: false }, $"anim_cues: '{id}' is not a one-shot sound.");
        }

        AudioJson.Require(file.Jobs.Select(j => j.Job).Distinct(StringComparer.Ordinal).Count() == file.Jobs.Count, "anim_cues: a job is listed twice.");
        return file;
    }
}

/// <summary>The sound of a job kind's strike.</summary>
/// <param name="Job">Job kind name (<c>chop</c>, <c>quarry</c>, <c>farm</c>, …).</param>
/// <param name="Sound">Sound id.</param>
public sealed record JobCue([property: RegularExpression("^[a-z_]+$")] string Job, [property: RegularExpression(AudioJson.IdPattern)] string Sound);

/// <summary>The sound of crafting in one workshop.</summary>
/// <param name="Building">Workshop building id.</param>
/// <param name="Sound">Sound id.</param>
public sealed record WorkshopCue([property: RegularExpression(AudioJson.IdPattern)] string Building, [property: RegularExpression(AudioJson.IdPattern)] string Sound);

/// <summary>The hammering of the building sites in view.</summary>
/// <param name="Sound">Sound id.</param>
/// <param name="IntervalSeconds">Mean time between two knocks of one site.</param>
/// <param name="MaxSites">Most sites heard at once (the nearest).</param>
public sealed record ConstructionCue([property: RegularExpression(AudioJson.IdPattern)] string Sound, [property: Range(0.2, 30.0)] float IntervalSeconds, [property: Range(1, 16)] int MaxSites);

/// <summary>The hero's footsteps.</summary>
/// <param name="Grass">On meadow and forest.</param>
/// <param name="Stone">On rock, waste and roads.</param>
/// <param name="Wood">On a building's floor, walls and bridges.</param>
/// <param name="IntervalSeconds">Time between two steps while walking.</param>
/// <param name="MinZoomIndex">Steps play from this zoom step on.</param>
public sealed record StepSettings(
    [property: RegularExpression(AudioJson.IdPattern)] string Grass,
    [property: RegularExpression(AudioJson.IdPattern)] string Stone,
    [property: RegularExpression(AudioJson.IdPattern)] string Wood,
    [property: Range(0.1, 2.0)] float IntervalSeconds,
    [property: Range(0, 3)] int MinZoomIndex);

/// <summary>Work-sound limits at one game speed.</summary>
/// <param name="Speed">Game speed (1, 2, 4, 20).</param>
/// <param name="CooldownScale">The sounds' own cooldowns are multiplied by this.</param>
/// <param name="MaxPerSecond">Most work strikes started in one second.</param>
public sealed record SpeedLimit([property: Range(1, 64)] int Speed, [property: Range(1.0, 10.0)] float CooldownScale, [property: Range(1, 60)] int MaxPerSecond);

/// <summary>The file <c>data/audio/credits.json</c>: everything the game ships that is not its own code (the «Титры» screen).</summary>
/// <param name="Entries">Credited works.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record CreditsFile(IReadOnlyList<CreditEntry> Entries, [property: JsonPropertyName("$schema")] string? Schema = null)
{
    /// <summary>File name under <c>data/audio/</c>.</summary>
    public const string FileName = "credits.json";

    /// <summary>File name of the schema under <c>data/schema/</c>.</summary>
    public const string SchemaFileName = "audio_credits.schema.json";

    /// <summary>Licenses allowed in the repository (ADR 0017): our own work, CC0, CC BY (credited), and the engine's and fonts' licenses.</summary>
    public static IReadOnlyList<string> AllowedLicenses { get; } = ["own", "CC0-1.0", "CC-BY-3.0", "CC-BY-4.0", "MIT", "OFL-1.1"];

    /// <summary>Reads and checks the file: only allowed licenses, and an author, a source and a license text for everything not ours.</summary>
    public static CreditsFile Parse(string json)
    {
        CreditsFile file = AudioJson.Read<CreditsFile>(json, FileName);
        foreach (CreditEntry entry in file.Entries)
        {
            AudioJson.Require(AllowedLicenses.Contains(entry.License), $"credits: '{entry.Title}' has the license '{entry.License}', which is not allowed in the repository.");
            if (entry.License != "own")
            {
                AudioJson.Require(entry.Author.Length > 0 && entry.Source.StartsWith("https://", StringComparison.Ordinal) && entry.LicenseFile is not null,
                    $"credits: '{entry.Title}' needs an author, an https source and a license file under licenses/.");
            }
        }

        return file;
    }
}

/// <summary>One credited work.</summary>
/// <param name="Title">What it is.</param>
/// <param name="Kind">Sounds, music, engine, font.</param>
/// <param name="Author">Author or owner.</param>
/// <param name="Source">Where it comes from (URL, or the generator in this repository).</param>
/// <param name="License">License id (<see cref="CreditsFile.AllowedLicenses"/>).</param>
/// <param name="LicenseFile">The license text under <c>licenses/</c> in the repository, or null for our own work.</param>
/// <param name="Files">Files it covers: sounds under <c>src/Game/audio/</c>, fonts under <c>src/Game/</c> (<c>art/fonts/…</c>, ADR 0019); empty for the engine or a whole folder.</param>
/// <param name="Downloaded">Date it was downloaded (YYYY-MM-DD), or null.</param>
public sealed record CreditEntry(
    string Title,
    [property: RegularExpression("^(sounds|music|engine|font)$")] string Kind,
    string Author,
    string Source,
    string License,
    [property: RegularExpression("^licenses/[A-Za-z0-9_.-]+$")] string? LicenseFile,
    IReadOnlyList<string> Files,
    [property: RegularExpression("^[0-9]{4}-[0-9]{2}-[0-9]{2}$")] string? Downloaded);

/// <summary>Every event key the router (<c>AudioRouter</c>) can emit; <c>data/audio/sounds.json</c> maps them to sounds.</summary>
public static class AudioEventKeys
{
    public const string RaidWarning = "raid.warning";
    public const string RaidArrived = "raid.arrived";
    public const string RaidDefeated = "raid.defeated";
    public const string RaidRetreated = "raid.retreated";
    public const string PlayerRaidStarted = "player_raid.started";
    public const string PlayerRaidWon = "player_raid.won";
    public const string PlayerRaidLost = "player_raid.lost";
    public const string AlarmOn = "alarm.on";
    public const string AlarmOff = "alarm.off";
    public const string CallToArms = "alarm.call_to_arms";
    public const string ResidentArrived = "resident.arrived";
    public const string ResidentLeft = "resident.left";
    public const string ResidentKilled = "resident.killed";

    /// <summary>Wave 1b: a resident changed its trade (the player's want, "+", a pick by hand).</summary>
    public const string ResidentTrade = "resident.trade";
    public const string HeroDowned = "combat.hero_downed";
    public const string EnemyKilled = "combat.enemy_killed";
    public const string GateBroken = "combat.gate_broken";
    public const string LadderPlaced = "combat.ladder_placed";
    public const string CommandRejected = "combat.command_rejected";
    public const string Hit = "combat.hit";
    public const string ArrowShot = "combat.arrow_shot";
    public const string FoodLow = "economy.food_low";
    public const string Tax = "economy.tax";
    public const string Found = "economy.found";
    public const string CaravanArrived = "trade.caravan_arrived";
    public const string Deal = "trade.deal";
    public const string TradeRefused = "trade.refused";
    public const string BuildingPlaced = "building.placed";
    public const string BuildingRemoved = "building.removed";
    public const string BuildingRefused = "building.refused";
    public const string BuildingDone = "building.done";
    public const string EraReached = "era.reached";
    public const string UiClick = "ui.click";
    public const string GoalStep = "goal.step";
    public const string GoalDone = "goal.done";
    public const string OrderTarget = "order.target";
    public const string StorageWarning = "storage.warning";
    public const string RaidRumour = "raid.rumour";

    /// <summary>Wave 2: a killed thief's loot went back to the storages (coins on the spot).</summary>
    public const string LootReturned = "raid.loot_returned";

    /// <summary>Wave 2: a raid was broken and left trophies (the herald's chime; the victory stinger is the raid's end).</summary>
    public const string Trophies = "raid.trophies";

    /// <summary>Wave 2b: the militia is called to the posts (the village horn and the gathering drum).</summary>
    public const string MilitiaCalled = "militia.called";

    /// <summary>Wave 2b: the militia goes home (one long falling note of the horn).</summary>
    public const string MilitiaDismissed = "militia.dismissed";

    /// <summary>Wave 3 (К15): the winter came (a cold gust with a crack of frost).</summary>
    public const string WinterCame = "season.winter";

    /// <summary>Wave 3: the houses had no firewood this morning (a low gust, an ember going out).</summary>
    public const string ColdHouses = "season.cold";

    /// <summary>Wave 3 (К13): a luxury building's feast (a frame drum and a pipe).</summary>
    public const string Feast = "luxury.feast";

    /// <summary>Wave 3 (К8): an unpaid soldier left.</summary>
    public const string Grumbling = "army.grumbling";

    /// <summary>Wave 3 (К10): an archer has no arrows (boards) in the storages.</summary>
    public const string NoArrows = "army.no_arrows";

    /// <summary>Wave 4: a place of power's guard came onto the map (a wolf's howl or the orcs' far drums).</summary>
    public const string LairGuard = "lair.guard";

    /// <summary>Wave 4: the player took a place of power (a short horn call over a drum).</summary>
    public const string LairTaken = "lair.taken";

    /// <summary>Wave 4: a captive freed at a place of power joins the settlement.</summary>
    public const string LairCaptive = "lair.captive";

    /// <summary>Wave 4: the herald's word of the orcs coming for a held place, and their arrival.</summary>
    public const string LairThreat = "lair.threat";

    /// <summary>Wave 4: the band at a held place was beaten.</summary>
    public const string LairDefended = "lair.defended";

    /// <summary>Wave 4: the band went home with the place's gold.</summary>
    public const string LairPlundered = "lair.plundered";

    /// <summary>Wave 5a: the chief rose to a new level (a fanfare of two horns over a deep bell).</summary>
    public const string ChiefRose = "chief.rose";

    /// <summary>Wave 5a: the hero put on a piece of gear (a buckle, a clink of mail).</summary>
    public const string GearWorn = "chief.gear";

    /// <summary>Wave 5a: a blueprint or a piece for the armory was found.</summary>
    public const string ChiefFound = "chief.found";

    /// <summary>Wave 5a: a talent was taken.</summary>
    public const string TalentChosen = "chief.talent";

    /// <summary>Wave 5b: a decree was proclaimed (the seal pressed, a herald's horn).</summary>
    public const string EdictIssued = "party.edict";

    /// <summary>Wave 5b: a milestone of the party's goal was reached.</summary>
    public const string Milestone = "party.milestone";

    /// <summary>Wave 5b: the goal of the party is reached (the long fanfare; the triumph mood).</summary>
    public const string PartyWon = "party.won";

    /// <summary>Wave 5b: the party is lost (a slow knell).</summary>
    public const string PartyLost = "party.lost";

    /// <summary>Wave 5b: the soft mode set the settlement back (timbers falling, a dull bell).</summary>
    public const string Setback = "party.setback";

    /// <summary>Wave 5b: the settlement has no resident left (the knell, softer).</summary>
    public const string Deserted = "party.deserted";

    /// <summary>Wave 5b-1: a gate took a blow (a ram's dull thud).</summary>
    public const string RamHit = "combat.ram_hit";

    /// <summary>Wave 5b-1: a defender dropped a stone on a climber.</summary>
    public const string StoneDropped = "combat.stone";

    /// <summary>Wave 5b-1: a cauldron poured boiling oil.</summary>
    public const string OilPoured = "combat.oil";

    /// <summary>Wave 5b-1: a ladder was pushed off or broke.</summary>
    public const string LadderPushed = "combat.ladder_pushed";

    /// <summary>Wave 5b-1: a siege engine of the player stands ready.</summary>
    public const string EngineBuilt = "combat.engine_built";

    /// <summary>Wave 5b-1: a siege engine was smashed.</summary>
    public const string EngineDestroyed = "combat.engine_destroyed";

    /// <summary>Wave 5b-1: a camp sortied against the player's ram.</summary>
    public const string Sortie = "combat.sortie";

    /// <summary>Wave 5b-1: the cauldron over the player's gate is ready.</summary>
    public const string CauldronReady = "combat.cauldron_ready";

    /// <summary>Wave 5b-2: the soldiers are called to the banner (the war horn).</summary>
    public const string CampaignMustered = "campaign.muster";

    /// <summary>Wave 5b-2: the campaign sets out (the marching drums).</summary>
    public const string CampaignSetOut = "campaign.set_out";

    /// <summary>Wave 5b-2: the field camp is pitched.</summary>
    public const string CampaignCamped = "campaign.camped";

    /// <summary>Wave 5b-2: «Штурм!».</summary>
    public const string CampaignAssault = "campaign.assault";

    /// <summary>Wave 5b-2: the horn of the withdrawal.</summary>
    public const string CampaignWithdraw = "campaign.withdraw";

    /// <summary>Wave 5b-2: the campaign is home (the report).</summary>
    public const string CampaignHome = "campaign.home";

    /// <summary>Wave 5b-2: a hut of a camp was razed.</summary>
    public const string HutRazed = "campaign.hut_razed";

    /// <summary>Wave 6: a faction camp was subjugated (a low drum, a settling horn, the banner snapping up).</summary>
    public const string CampSubjugated = "faction.camp_subjugated";

    /// <summary>Wave 6: the day's tribute came in (a purse set down, coins counted).</summary>
    public const string TributePaid = "faction.tribute_paid";

    /// <summary>Wave 6: a captive was set free, ransomed, or a camp released (shackles falling, a rising phrase).</summary>
    public const string CaptiveFreed = "faction.captive_freed";

    /// <summary>Wave 6: a neighbour gave an order (a seal pressed, a small bell).</summary>
    public const string OrderNew = "faction.order_new";

    /// <summary>Wave 6: a neighbour's order was done (coins).</summary>
    public const string OrderDone = "faction.order_done";

    /// <summary>Wave 6: a neighbour's order ran out undone.</summary>
    public const string OrderFailed = "faction.order_failed";

    /// <summary>Wave 6: the ally's guards came onto the map (a column's tramp, a bright horn).</summary>
    public const string AllyArrive = "faction.ally_arrive";

    /// <summary>Iteration 2 (Б3): a blow was parried (the clang of blades instead of the thud of <see cref="Hit"/>).</summary>
    public const string Parry = "combat.parry";

    /// <summary>Iteration 2 (Б3): the din of a big melee (a wall of clangs), in place of single blows from a dense fight.</summary>
    public const string Din = "combat.din";

    /// <summary>Iteration 2 (Б3): several shooters loosed in one tick (one volley instead of every string).</summary>
    public const string Volley = "combat.volley";

    /// <summary>Iteration 2 (Б3): a squad charged (the battle cry).</summary>
    public const string BattleCry = "combat.battle_cry";

    /// <summary>Iteration 2 (Б3): a squad broke and flees (the horn of the rout).</summary>
    public const string Rout = "combat.rout";

    /// <summary>Wave 4a: a ballista's bolt landed (the string's twang and the bite in the timber).</summary>
    public const string BoltShot = "combat.bolt";

    /// <summary>Wave 4a: a catapult's stone struck a building (a deep boom of masonry).</summary>
    public const string CatapultHit = "combat.catapult_hit";

    /// <summary>Wave 4a: a wall or a tower lost its last health and gave way.</summary>
    public const string WallBreached = "combat.wall_breached";

    /// <summary>All keys.</summary>
    public static IReadOnlySet<string> All { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        RaidWarning, RaidArrived, RaidDefeated, RaidRetreated, PlayerRaidStarted, PlayerRaidWon, PlayerRaidLost, AlarmOn, AlarmOff,
        CallToArms, ResidentArrived, ResidentLeft, ResidentKilled, HeroDowned, EnemyKilled, GateBroken, LadderPlaced, CommandRejected,
        Hit, ArrowShot, FoodLow, Tax, Found, CaravanArrived, Deal, TradeRefused, BuildingPlaced, BuildingRemoved, BuildingRefused,
        BuildingDone, EraReached, UiClick, GoalStep, GoalDone, OrderTarget, StorageWarning, RaidRumour, ResidentTrade, LootReturned, Trophies,
        MilitiaCalled, MilitiaDismissed, WinterCame, ColdHouses, Feast, Grumbling, NoArrows, LairGuard, LairTaken, LairCaptive, LairThreat,
        LairDefended, LairPlundered, ChiefRose, GearWorn, ChiefFound, TalentChosen, EdictIssued, Milestone, PartyWon, PartyLost, Setback,
        Deserted, RamHit, StoneDropped, OilPoured, LadderPushed, EngineBuilt, EngineDestroyed, Sortie, CauldronReady, CampaignMustered,
        CampaignSetOut, CampaignCamped, CampaignAssault, CampaignWithdraw, CampaignHome, HutRazed, CampSubjugated, TributePaid, CaptiveFreed,
        OrderNew, OrderDone, OrderFailed, AllyArrive, Parry, Din, Volley, BattleCry, Rout, BoltShot, CatapultHit, WallBreached,
    };
}

/// <summary>All the audio data files, read and checked against each other.</summary>
/// <param name="Sounds">sounds.json.</param>
/// <param name="Music">music.json.</param>
/// <param name="Ambience">ambience.json.</param>
/// <param name="Cues">anim_cues.json.</param>
/// <param name="Credits">credits.json.</param>
public sealed record AudioConfig(SoundsFile Sounds, MusicFile Music, AmbienceFile Ambience, WorkCuesFile Cues, CreditsFile Credits)
{
    /// <summary>Reads the five files through <paramref name="read"/> (given a file name under <c>data/audio/</c>, returns its text).</summary>
    public static AudioConfig Parse(Func<string, string> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        SoundsFile sounds = SoundsFile.Parse(read(SoundsFile.FileName));
        return new AudioConfig(sounds, MusicFile.Parse(read(MusicFile.FileName), sounds), AmbienceFile.Parse(read(AmbienceFile.FileName), sounds),
            WorkCuesFile.Parse(read(WorkCuesFile.FileName), sounds), CreditsFile.Parse(read(CreditsFile.FileName)));
    }

    /// <summary>Every audio file the data names (sounds and music tracks), relative to <c>src/Game/audio/</c>.</summary>
    public IEnumerable<string> Files => Sounds.Sounds.SelectMany(s => s.Files).Concat(Music.Moods.SelectMany(m => m.Tracks)).Distinct(StringComparer.Ordinal);
}
