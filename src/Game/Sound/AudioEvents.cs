using Core.Geometry;
using Game.Sim;
using Godot;

namespace Game.Sound;

/// <summary>
/// Plays the events of the running game (ADR 0017): every frame the <see cref="AudioRouter"/> turns what happened in the
/// simulation into cues, and the data (<c>data/audio/sounds.json</c>, <c>events</c>) says which sound each cue plays, at its
/// tile when the sound is positional. A separate node from <c>ResidentMessages</c> on purpose: one file, one concern.
/// </summary>
public partial class AudioEvents : Node
{
    private readonly AudioRouter _router = new();
    private readonly List<AudioCue> _cues = [];
    private SimulationHost? _host;
    private AudioRoot? _audio;

    /// <summary>Sounds this node started (smoke test).</summary>
    public int Played { get; private set; }

    /// <summary>Cues read so far, sounding or not (smoke test).</summary>
    public int CuesSeen { get; private set; }

    /// <summary>Raised for every cue (the game audio starts a triumph on some).</summary>
    public event Action<AudioCue>? CueHeard;

    /// <summary>Connects the node to the host and the game's audio.</summary>
    public void Setup(SimulationHost host, AudioRoot audio)
    {
        _host = host;
        _audio = audio;
    }

    public override void _Process(double delta) => Poll();

    /// <summary>Reads the new cues and plays their sounds (every frame; smoke tests call it directly).</summary>
    public void Poll()
    {
        if (_host is not { IsRunning: true } || _audio is null)
        {
            return;
        }

        _router.Collect(_host.Simulation, _cues);
        foreach (AudioCue cue in _cues)
        {
            CuesSeen++;
            CueHeard?.Invoke(cue);
            if (_audio.Bank.SoundFor(cue.Key, cue.Timbre) is { } sound && _audio.Pool.Play(sound, cue.HasPlace ? TileWorld(cue.X, cue.Y) : null))
            {
                Played++;
            }
        }

        _cues.Clear();
    }

    /// <summary>The centre of a tile in world pixels (ground level: the height of the art does not matter for the ear).</summary>
    public static Vector2 TileWorld(int x, int y)
    {
        (int px, int py) = IsoProjection.TileCenter(x, y);
        return new Vector2(px, py);
    }
}
