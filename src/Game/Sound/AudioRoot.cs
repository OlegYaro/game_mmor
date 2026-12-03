using Godot;

namespace Game.Sound;

/// <summary>
/// The sound of the whole game (ADR 0017), an autoload (<c>Audio</c> in <c>project.godot</c>) so the music does not break off
/// between the menu and the game. It owns the <see cref="SoundBank"/>, the voices (<see cref="SfxPool"/>) and the music
/// (<see cref="MusicDirector"/>); it keeps the buses in shape (limiter on Master, the pause filters and the dip of the music
/// under a bell), clicks every button and mutes the game while its window has no focus. A running game adds its own
/// <see cref="GameAudio"/> (events, ambience, work). Without data or files it stays silent and never fails the game.
/// </summary>
public partial class AudioRoot : Node
{
    /// <summary>Bus of the music.</summary>
    public const string MusicBus = "Music";

    /// <summary>Bus of the ambience.</summary>
    public const string AmbientBus = "Ambient";

    /// <summary>Bus of the world sounds.</summary>
    public const string SfxBus = "SFX";

    /// <summary>Bus of the interface and signals.</summary>
    public const string UiBus = "UI";

    private const string MasterBus = "Master";

    private float _pauseDb;
    private float _duckDb;
    private double _duckLeft;
    private bool _paused;

    /// <summary>The running instance (the autoload), or null before it is ready or in a test without it.</summary>
    public static AudioRoot? Instance { get; private set; }

    /// <summary>The data and the streams.</summary>
    public SoundBank Bank { get; private set; } = null!;

    /// <summary>The voices.</summary>
    public SfxPool Pool { get; private set; } = null!;

    /// <summary>The music.</summary>
    public MusicDirector Music { get; private set; } = null!;

    /// <summary>True while the world sounds are paused (the game is paused or a menu is open over it).</summary>
    public bool IsPaused => _paused;

    /// <summary>The bus name of a <see cref="AudioBusKind"/>.</summary>
    public static string BusName(AudioBusKind kind) => kind switch
    {
        AudioBusKind.Music => MusicBus,
        AudioBusKind.Ambient => AmbientBus,
        AudioBusKind.Sfx => SfxBus,
        _ => UiBus,
    };

    public override void _Ready()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
        EnsureLayout();
        Bank = SoundBank.Load();
        Pool = new SfxPool { Name = "SfxPool" };
        AddChild(Pool);
        Pool.Setup(Bank);
        Pool.DuckRequested += Duck;
        Music = new MusicDirector { Name = "MusicDirector" };
        AddChild(Music);
        Music.Setup(Bank);
        if (Bank.Config is { } config)
        {
            SetCutoff(MusicBus, config.Sounds.Pool.MusicPauseCutoffHz);
            SetCutoff(AmbientBus, config.Sounds.Pool.AmbientPauseCutoffHz);
        }

        if (Bank.Missing.Count > 0)
        {
            GD.PushWarning($"Audio: {Bank.Missing.Count} file(s) missing, first {Bank.Missing[0]}; run tools/sfxgen.sh.");
        }

        GetTree().NodeAdded += OnNodeAdded;
    }

    public override void _ExitTree()
    {
        if (Instance == this)
        {
            Instance = null;
        }

        if (IsInsideTree())
        {
            GetTree().NodeAdded -= OnNodeAdded;
        }
    }

    /// <summary>Pauses or resumes the world: on pause the world sounds fade out and the music and ambience sound muffled.</summary>
    public void SetPaused(bool paused)
    {
        if (_paused == paused)
        {
            return;
        }

        _paused = paused;
        SetEffectEnabled<AudioEffectLowPassFilter>(MusicBus, paused);
        SetEffectEnabled<AudioEffectLowPassFilter>(AmbientBus, paused);
    }

    /// <summary>Dips the music and the ambience for a while (a bell or a horn must be heard).</summary>
    public void Duck() => _duckLeft = Bank.Config?.Sounds.Pool.DuckSeconds ?? 0;

    public override void _Process(double delta)
    {
        if (Bank.Config is not { } config)
        {
            return;
        }

        PoolSettings pool = config.Sounds.Pool;
        float step = (float)delta;
        _pauseDb = SoundMath.MoveToward(_pauseDb, _paused ? SoundMath.SilentDb : 0f, -SoundMath.SilentDb * step / pool.PauseFadeSeconds);
        SetAmplify(SfxBus, _pauseDb);
        _duckLeft = Math.Max(0, _duckLeft - delta);
        _duckDb = SoundMath.MoveToward(_duckDb, _duckLeft > 0 ? pool.DuckDb : 0f, Math.Max(0.01f, -pool.DuckDb) * step / pool.DuckFadeSeconds);
        SetAmplify(MusicBus, _duckDb);
        SetAmplify(AmbientBus, _duckDb);
    }

    public override void _Notification(int what)
    {
        if (Bank?.Config is not { Sounds.Pool.MuteUnfocused: true })
        {
            return;
        }

        if (what == NotificationApplicationFocusOut)
        {
            AudioServer.SetBusMute(AudioServer.GetBusIndex(MasterBus), true);
        }
        else if (what == NotificationApplicationFocusIn)
        {
            AudioServer.SetBusMute(AudioServer.GetBusIndex(MasterBus), false);
        }
    }

    // Every button of every screen clicks (the data maps "ui.click" to a sound). A button that moves to another parent (UI v2 wave 5: the
    // panes a hub window adopts while open) enters the tree again: it keeps its one connection.
    private void OnNodeAdded(Node node)
    {
        if (node is BaseButton button && !button.HasMeta(ClickMeta))
        {
            button.SetMeta(ClickMeta, true);
            button.Pressed += OnButtonPressed;
        }
    }

    private static readonly StringName ClickMeta = "audio_click";

    private void OnButtonPressed()
    {
        if (Bank.SoundFor(AudioEventKeys.UiClick) is { } click)
        {
            Pool.Play(click);
        }
    }

    // The buses and effects of src/Game/default_bus_layout.tres; recreated if that file is missing or out of date, so the
    // volumes in the settings always find their bus.
    private static void EnsureLayout()
    {
        foreach (string name in new[] { MusicBus, AmbientBus, SfxBus, UiBus })
        {
            if (AudioServer.GetBusIndex(name) < 0)
            {
                AudioServer.AddBus();
                int index = AudioServer.BusCount - 1;
                AudioServer.SetBusName(index, name);
                AudioServer.SetBusSend(index, MasterBus);
            }
        }

        Ensure<AudioEffectHardLimiter>(MasterBus, enabled: true);
        Ensure<AudioEffectLowPassFilter>(MusicBus, enabled: false);
        Ensure<AudioEffectAmplify>(MusicBus, enabled: true);
        Ensure<AudioEffectLowPassFilter>(AmbientBus, enabled: false);
        Ensure<AudioEffectAmplify>(AmbientBus, enabled: true);
        Ensure<AudioEffectAmplify>(SfxBus, enabled: true);
    }

    private static void Ensure<T>(string bus, bool enabled)
        where T : AudioEffect, new()
    {
        int index = AudioServer.GetBusIndex(bus);
        if (Find<T>(index) < 0)
        {
            AudioServer.AddBusEffect(index, new T());
            AudioServer.SetBusEffectEnabled(index, AudioServer.GetBusEffectCount(index) - 1, enabled);
        }
    }

    private static int Find<T>(int bus)
        where T : AudioEffect
    {
        for (int i = 0; i < AudioServer.GetBusEffectCount(bus); i++)
        {
            if (AudioServer.GetBusEffect(bus, i) is T)
            {
                return i;
            }
        }

        return -1;
    }

    private static void SetEffectEnabled<T>(string bus, bool enabled)
        where T : AudioEffect
    {
        int index = AudioServer.GetBusIndex(bus);
        int effect = index < 0 ? -1 : Find<T>(index);
        if (effect >= 0)
        {
            AudioServer.SetBusEffectEnabled(index, effect, enabled);
        }
    }

    private static void SetAmplify(string bus, float db)
    {
        int index = AudioServer.GetBusIndex(bus);
        int effect = index < 0 ? -1 : Find<AudioEffectAmplify>(index);
        if (effect >= 0 && AudioServer.GetBusEffect(index, effect) is AudioEffectAmplify amplify && !Mathf.IsEqualApprox(amplify.VolumeDb, db))
        {
            amplify.VolumeDb = db;
        }
    }

    private static void SetCutoff(string bus, float hz)
    {
        int index = AudioServer.GetBusIndex(bus);
        int effect = index < 0 ? -1 : Find<AudioEffectLowPassFilter>(index);
        if (effect >= 0 && AudioServer.GetBusEffect(index, effect) is AudioEffectLowPassFilter filter)
        {
            filter.CutoffHz = hz;
        }
    }
}
