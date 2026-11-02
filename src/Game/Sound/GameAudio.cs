using Game.Gameplay;
using Game.Sim;
using Game.World;
using Godot;

namespace Game.Sound;

/// <summary>
/// The sound of one running game (ADR 0017), added to <see cref="GameRoot"/> by a single line in its <c>Bind</c>: the event
/// sounds (<see cref="AudioEvents"/>), the ambience (<see cref="AmbienceMixer"/>) and the work (<see cref="WorkSounds"/>). Every
/// frame it tells the <see cref="AudioRoot"/> whether the world is paused and which <see cref="MusicMood"/> the game is in;
/// leaving the game returns the music to the menu. Without the audio autoload it does nothing.
/// </summary>
public partial class GameAudio : Node
{
    private SimulationHost? _host;
    private GameRoot? _root;
    private AudioRoot? _audio;
    private double _triumphLeft;

    /// <summary>The event sounds, or null without the audio autoload.</summary>
    public AudioEvents? Events { get; private set; }

    /// <summary>The ambience, or null without the audio autoload.</summary>
    public AmbienceMixer? Ambience { get; private set; }

    /// <summary>The work sounds, or null without the audio autoload.</summary>
    public WorkSounds? Work { get; private set; }

    /// <summary>Remembers the host and the game whose sound this is; returns itself, to be added to the game.</summary>
    public GameAudio Attach(SimulationHost host, GameRoot root)
    {
        _host = host;
        _root = root;
        Name = nameof(GameAudio);
        return this;
    }

    public override void _Ready()
    {
        if (AudioRoot.Instance is not { Bank.Config: not null } audio || _host is null)
        {
            return;
        }

        _audio = audio;
        Events = new AudioEvents { Name = nameof(AudioEvents) };
        Events.Setup(_host, audio);
        Events.CueHeard += OnCue;
        AddChild(Events);
        Ambience = new AmbienceMixer { Name = nameof(AmbienceMixer) };
        Ambience.Setup(_host, audio);
        AddChild(Ambience);
        Work = new WorkSounds { Name = nameof(WorkSounds) };
        Work.Setup(_host, audio, _root?.ResidentLayer, _root?.GetNodeOrNull<TreeEffects>("TreeEffects"));
        AddChild(Work);
    }

    public override void _Process(double delta)
    {
        if (_audio is null || _host is not { IsRunning: true } host)
        {
            return;
        }

        _triumphLeft = Math.Max(0, _triumphLeft - delta);
        _audio.SetPaused(host.Scheduler.IsPaused);
        _audio.Music.SetMood(MusicMoods.Of(host.Simulation, _triumphLeft));
    }

    public override void _ExitTree()
    {
        if (_audio is not null && AudioRoot.Instance == _audio)
        {
            _audio.SetPaused(false);
            _audio.Pool.StopAll();
            _audio.Music.SetMood(MusicMood.Menu);
        }
    }

    // A raid beaten off, a new era: a short triumph holds the drums back.
    private void OnCue(AudioCue cue)
    {
        if (_audio?.Bank.Config is { } config && config.Music.TriumphEvents.Contains(cue.Key))
        {
            _triumphLeft = config.Music.TriumphSeconds;
        }
    }
}
