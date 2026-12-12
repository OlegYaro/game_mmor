using Game.Sim;
using Godot;
using GodotFileAccess = Godot.FileAccess;

namespace Game.Sound;

/// <summary>
/// The sound data (<c>data/audio/*.json</c>, ADR 0017) and the loaded streams (<c>res://audio/</c>, made by
/// <c>tools/sfxgen.sh</c>). A sound whose file is missing stays silent and is listed in <see cref="Missing"/> (the smoke test
/// fails on it); a broken data file leaves the bank empty with <see cref="Error"/> set, and the game runs silent.
/// </summary>
public sealed class SoundBank
{
    /// <summary>Folder of the audio files in the Godot project.</summary>
    public const string AudioFolder = "res://audio/";

    private readonly Dictionary<string, AudioStream[]> _streams = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AudioStream> _tracks = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _events = new(StringComparer.Ordinal);
    private readonly List<string> _missing = [];

    private SoundBank(AudioConfig? config, string? error)
    {
        Config = config;
        Error = error;
    }

    /// <summary>The data, or null when it could not be read.</summary>
    public AudioConfig? Config { get; }

    /// <summary>Why the data could not be read, or null.</summary>
    public string? Error { get; }

    /// <summary>Files the data names that could not be loaded.</summary>
    public IReadOnlyList<string> Missing => _missing;

    /// <summary>Sound ids with at least one loaded stream.</summary>
    public int LoadedIds => _streams.Count;

    /// <summary>Reads the data from the content folder and loads every stream.</summary>
    public static SoundBank Load()
    {
        string root = $"{GodotContentSource.ResolveDataRoot()}/{AudioJson.Folder}/";
        AudioConfig config;
        try
        {
            config = AudioConfig.Parse(name =>
            {
                string text = GodotFileAccess.GetFileAsString(root + name);
                return text.Length > 0 ? text : throw new InvalidDataException($"{root}{name} cannot be read ({GodotFileAccess.GetOpenError()}).");
            });
        }
        catch (Exception e) when (e is InvalidDataException or System.Text.Json.JsonException)
        {
            GD.PushWarning("Audio data: " + e.Message + " The game runs without sound.");
            return new SoundBank(null, e.Message);
        }

        var bank = new SoundBank(config, null);
        bank.LoadStreams();
        return bank;
    }

    /// <summary>The sound <paramref name="id"/> and its streams, when it is known and loaded.</summary>
    public bool TryGet(string id, out SoundDef sound, out AudioStream[] streams)
    {
        if (Config?.Sounds.Find(id) is { } found && _streams.TryGetValue(id, out AudioStream[]? loaded))
        {
            sound = found;
            streams = loaded;
            return true;
        }

        sound = null!;
        streams = [];
        return false;
    }

    /// <summary>The sound an event key plays, or null (not listed: silent).</summary>
    public string? SoundFor(string eventKey) => _events.TryGetValue(eventKey, out string? id) ? id : null;

    /// <summary>The sound an event key plays in the voice of <paramref name="timbre"/> (wave 3б.18: the camp's horn), or null (not listed: silent).</summary>
    public string? SoundFor(string eventKey, string timbre) => SoundFor(eventKey) is { } id && Config is { } config ? config.Sounds.InVoice(id, timbre) : SoundFor(eventKey);

    /// <summary>A loaded music track (a file of <see cref="MoodDef.Tracks"/>), or null.</summary>
    public AudioStream? Track(string file) => _tracks.TryGetValue(file, out AudioStream? stream) ? stream : null;

    private void LoadStreams()
    {
        foreach (EventSound entry in Config!.Sounds.Events)
        {
            _events[entry.Event] = entry.Sound;
        }

        foreach (SoundDef sound in Config.Sounds.Sounds)
        {
            var loaded = new List<AudioStream>();
            foreach (string file in sound.Files)
            {
                if (LoadFile(file, sound.Loop) is { } stream)
                {
                    loaded.Add(stream);
                }
            }

            if (loaded.Count > 0)
            {
                _streams[sound.Id] = [.. loaded];
            }
        }

        foreach (string track in Config.Music.Moods.SelectMany(m => m.Tracks).Distinct(StringComparer.Ordinal))
        {
            if (LoadFile(track, loop: false) is { } stream)
            {
                _tracks[track] = stream;
            }
        }
    }

    private AudioStream? LoadFile(string file, bool loop)
    {
        string path = AudioFolder + file;
        if (!ResourceLoader.Exists(path) || ResourceLoader.Load<AudioStream>(path) is not { } stream)
        {
            _missing.Add(file);
            return null;
        }

        // The loop flag lives in the data, not in the import settings: one place to change it.
        switch (stream)
        {
            case AudioStreamOggVorbis ogg:
                ogg.Loop = loop;
                break;
            case AudioStreamWav wav:
                wav.LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled;
                wav.LoopBegin = 0;
                wav.LoopEnd = loop ? (int)Math.Round(wav.GetLength() * wav.MixRate) : 0;
                break;
        }

        return stream;
    }
}
