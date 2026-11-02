using Godot;

namespace Game.Sound;

/// <summary>
/// The music by mood (ADR 0017, <c>data/audio/music.json</c>): each <see cref="MusicMood"/> has a playlist of tracks with
/// silences between them and looping layers under it (the synthesized drone and war drums). A change of mood cross-fades
/// over <see cref="MusicFile.FadeSeconds"/>: layers of the old mood fade out, those of the new fade in, a layer both share
/// moves to its new level; the playing track fades out and the new mood's playlist starts after it. With no tracks in the
/// data (there is no music yet, a question to the owner) only the layers sound, and a mood without layers is silence.
/// </summary>
public partial class MusicDirector : Node
{
    // Level counted as silent for the fades, dB.
    private const float FloorDb = -60f;

    private readonly Dictionary<string, Layer> _layers = new(StringComparer.Ordinal);
    private readonly RandomNumberGenerator _rng = new();
    private SoundBank? _bank;
    private AudioStreamPlayer _track = null!;
    private float _trackDb = FloorDb;
    private bool _trackFading;
    private double _silenceLeft;
    private int _lastTrack = -1;
    private bool _applied;

    /// <summary>The current mood.</summary>
    public MusicMood Mood { get; private set; } = MusicMood.Menu;

    /// <summary>Layers playing now (smoke tests and the tests of the threat).</summary>
    public int PlayingLayers => _layers.Values.Count(l => l.Player.Playing);

    /// <summary>Connects the director to the data and the streams and starts the menu mood.</summary>
    public void Setup(SoundBank bank)
    {
        _bank = bank;
        _track = new AudioStreamPlayer { Name = "Track", Bus = AudioRoot.MusicBus, VolumeDb = FloorDb };
        AddChild(_track);
        _track.Finished += OnTrackFinished;
        SetMood(MusicMood.Menu);
    }

    /// <summary>Changes the mood (nothing when it is the current one).</summary>
    public void SetMood(MusicMood mood)
    {
        if ((mood == Mood && _applied) || _bank?.Config is not { } config)
        {
            return;
        }

        Mood = mood;
        _applied = true;
        MoodDef? def = config.Music.Of(mood);
        foreach (Layer layer in _layers.Values)
        {
            layer.TargetDb = FloorDb;
        }

        foreach (MusicLayer wanted in def?.Layers ?? [])
        {
            if (!_bank.TryGet(wanted.Sound, out SoundDef sound, out AudioStream[] streams))
            {
                continue;
            }

            if (!_layers.TryGetValue(wanted.Sound, out Layer? layer))
            {
                var player = new AudioStreamPlayer { Name = wanted.Sound, Bus = AudioRoot.MusicBus, Stream = streams[0], VolumeDb = FloorDb };
                AddChild(player);
                layer = new Layer(player);
                _layers[wanted.Sound] = layer;
            }

            layer.TargetDb = sound.VolumeDb + wanted.VolumeDb;
            if (!layer.Player.Playing)
            {
                layer.Player.VolumeDb = FloorDb;
                layer.Player.Play();
            }
        }

        // The track of the old mood fades out; the new playlist begins once it is quiet (or at once when nothing plays).
        _trackFading = _track.Playing;
        _silenceLeft = 0;
    }

    // Quitting with a loop still playing (the war drums at the end of a raid) kept its stream alive past the engine's
    // shutdown ("resources still in use at exit"): every player stops and lets go of its stream first.
    public override void _ExitTree()
    {
        foreach (Layer layer in _layers.Values)
        {
            layer.Player.Stop();
            layer.Player.Stream = null;
        }

        _track.Stop();
        _track.Stream = null;
    }

    public override void _Process(double delta)
    {
        if (_bank?.Config is not { } config)
        {
            return;
        }

        float step = -FloorDb * (float)delta / config.Music.FadeSeconds;
        foreach (Layer layer in _layers.Values)
        {
            if (!layer.Player.Playing)
            {
                continue;
            }

            layer.Player.VolumeDb = SoundMath.MoveToward(layer.Player.VolumeDb, layer.TargetDb, step);
            if (layer.TargetDb <= FloorDb && layer.Player.VolumeDb <= FloorDb)
            {
                layer.Player.Stop();
            }
        }

        UpdateTrack(config.Music, step, delta);
    }

    private void UpdateTrack(MusicFile music, float step, double delta)
    {
        if (_trackFading)
        {
            _trackDb = SoundMath.MoveToward(_trackDb, FloorDb, step);
            _track.VolumeDb = _trackDb;
            if (_trackDb <= FloorDb)
            {
                _track.Stop();
                _trackFading = false;
            }

            return;
        }

        if (_track.Playing)
        {
            _trackDb = SoundMath.MoveToward(_trackDb, 0f, step);
            _track.VolumeDb = _trackDb;
            return;
        }

        _silenceLeft -= delta;
        IReadOnlyList<string> tracks = music.Of(Mood)?.Tracks ?? [];
        if (_silenceLeft > 0 || tracks.Count == 0)
        {
            return;
        }

        // Next track at random, never the same twice in a row when there is a choice.
        int next = _rng.RandiRange(0, tracks.Count - 1);
        if (tracks.Count > 1 && next == _lastTrack)
        {
            next = (next + 1) % tracks.Count;
        }

        if (_bank!.Track(tracks[next]) is { } stream)
        {
            _lastTrack = next;
            _track.Stream = stream;
            _trackDb = FloorDb;
            _track.VolumeDb = FloorDb;
            _track.Play();
        }
        else
        {
            _silenceLeft = music.SilenceMaxSeconds;
        }
    }

    // A track ended on its own: a silence before the next one (music all the time tires; the ambience fills the gap).
    private void OnTrackFinished()
    {
        if (_bank?.Config is { } config)
        {
            _silenceLeft = _rng.RandfRange(config.Music.SilenceMinSeconds, config.Music.SilenceMaxSeconds);
        }
    }

    private sealed class Layer(AudioStreamPlayer player)
    {
        public AudioStreamPlayer Player { get; } = player;

        public float TargetDb { get; set; } = FloorDb;
    }
}
