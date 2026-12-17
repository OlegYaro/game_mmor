using Game.World;
using Godot;

namespace Game.Sound;

/// <summary>Where the sound is heard from: the screen centre in world pixels, half the screen width in tiles, the zoom step.</summary>
/// <param name="Center">Screen centre, world pixels.</param>
/// <param name="HalfTiles">Tiles from the centre to the left or right screen edge.</param>
/// <param name="ZoomIndex">Camera zoom step (0 far … 3 near).</param>
public readonly record struct Listener(Vector2 Center, float HalfTiles, int ZoomIndex)
{
    /// <summary>The listener of the world camera of <paramref name="viewport"/>, or null when there is none (menus).</summary>
    public static Listener? Of(Viewport viewport)
    {
        if (viewport.GetCamera2D() is not WorldCamera camera || !camera.IsInsideTree())
        {
            return null;
        }

        float zoom = Math.Max(0.01f, camera.Zoom.X);
        float half = viewport.GetVisibleRect().Size.X / 2 / zoom;
        return new Listener(camera.GetScreenCenterPosition(), SoundMath.TileDistance(half, 0), camera.ZoomIndex);
    }
}

/// <summary>
/// The voices (ADR 0017): <see cref="PoolSettings.WorldVoices"/> panned players for sounds at a place on the map and
/// <see cref="PoolSettings.UiVoices"/> flat ones for the rest. <see cref="Play"/> applies each sound's limits (voices,
/// cooldown), its level, a random variant and pitch, and for a world sound the level by distance and zoom
/// (<see cref="SoundMath.PointGainDb"/>; Godot's own distance fall-off is off, it does not know the zoom). When every voice
/// is busy the quietest world voice gives way.
/// </summary>
public partial class SfxPool : Node
{
    private readonly List<Voice> _world = [];
    private readonly List<Voice> _flat = [];
    private readonly Dictionary<string, double> _lastStart = new(StringComparer.Ordinal);
    private readonly RandomNumberGenerator _rng = new();
    private SoundBank? _bank;

    /// <summary>Sounds started since the game started (the smoke test checks the raid makes some).</summary>
    public int PlayCount { get; private set; }

    /// <summary>The id of the last sound started, or null.</summary>
    public string? LastPlayed { get; private set; }

    /// <summary>Raised when a sound that ducks the music starts (bell, horn).</summary>
    public event Action? DuckRequested;

    /// <summary>Creates the voices for <paramref name="bank"/>.</summary>
    public void Setup(SoundBank bank)
    {
        _bank = bank;
        if (bank.Config is not { } config)
        {
            return;
        }

        PoolSettings pool = config.Sounds.Pool;
        for (int i = 0; i < pool.WorldVoices; i++)
        {
            var player = new AudioStreamPlayer2D
            {
                Name = $"World{i}",
                Attenuation = 0f,
                MaxDistance = 1_000_000f,
                PanningStrength = pool.Panning,
                MaxPolyphony = 1,
            };
            AddChild(player);
            _world.Add(new Voice(player, null));
        }

        for (int i = 0; i < pool.UiVoices; i++)
        {
            var player = new AudioStreamPlayer { Name = $"Flat{i}", MaxPolyphony = 1 };
            AddChild(player);
            _flat.Add(new Voice(null, player));
        }
    }

    /// <summary>
    /// Starts sound <paramref name="id"/>; at <paramref name="world"/> (world pixels) when it is positional and a world camera
    /// listens, else flat. <paramref name="cooldownScale"/> stretches its cooldown (fast game speeds), <paramref name="extraDb"/>
    /// adds to its level. False when it is unknown, limited, out of hearing range or no voice is free.
    /// </summary>
    public bool Play(string id, Vector2? world = null, float cooldownScale = 1f, float extraDb = 0f)
    {
        if (_bank?.Config is not { } config || !_bank.TryGet(id, out SoundDef sound, out AudioStream[] streams))
        {
            return false;
        }

        double now = Time.GetTicksMsec() / 1000.0;
        int playing = _world.Concat(_flat).Count(v => v.Id == id && v.IsPlaying);
        if (!SoundMath.CanStart(sound, now, _lastStart.TryGetValue(id, out double last) ? last : null, playing, cooldownScale))
        {
            return false;
        }

        float db = sound.VolumeDb + extraDb;
        Listener? listener = sound.Positional && world is not null ? Listener.Of(GetViewport()) : null;
        Voice? voice;
        if (listener is { } ear)
        {
            Vector2 offset = world!.Value - ear.Center;
            if (SoundMath.PointGainDb(SoundMath.TileDistance(offset.X, offset.Y), ear.HalfTiles, config.Sounds.Pool, ear.ZoomIndex) is not { } gain)
            {
                return false;
            }

            db += gain;
            voice = Free(_world, db);
            if (voice?.World is { } player)
            {
                player.Position = world.Value;
            }
        }
        else
        {
            voice = Free(_flat, db);
        }

        if (voice is null || db <= SoundMath.SilentDb)
        {
            return false;
        }

        voice.Start(streams[_rng.RandiRange(0, streams.Length - 1)], AudioRoot.BusName(sound.Bus), db,
            1f + (sound.PitchJitter * _rng.RandfRange(-1f, 1f)), id);
        _lastStart[id] = now;
        PlayCount++;
        LastPlayed = id;
        if (sound.Duck)
        {
            DuckRequested?.Invoke();
        }

        return true;
    }

    /// <summary>Stops every voice (leaving a game).</summary>
    public void StopAll()
    {
        foreach (Voice voice in _world.Concat(_flat))
        {
            voice.Stop();
        }
    }

    // A free voice, or the quietest playing one when it is quieter than the new sound.
    private static Voice? Free(List<Voice> voices, float db)
    {
        Voice? quietest = null;
        foreach (Voice voice in voices)
        {
            if (!voice.IsPlaying)
            {
                return voice;
            }

            if (quietest is null || voice.Db < quietest.Db)
            {
                quietest = voice;
            }
        }

        return quietest is not null && quietest.Db < db ? quietest : null;
    }

    private sealed class Voice(AudioStreamPlayer2D? world, AudioStreamPlayer? flat)
    {
        public AudioStreamPlayer2D? World { get; } = world;

        public string? Id { get; private set; }

        public float Db { get; private set; }

        public bool IsPlaying => World?.Playing ?? flat!.Playing;

        public void Start(AudioStream stream, string bus, float db, float pitch, string id)
        {
            Id = id;
            Db = db;
            if (World is { } positional)
            {
                positional.Stream = stream;
                positional.Bus = bus;
                positional.VolumeDb = db;
                positional.PitchScale = pitch;
                positional.Play();
            }
            else
            {
                flat!.Stream = stream;
                flat.Bus = bus;
                flat.VolumeDb = db;
                flat.PitchScale = pitch;
                flat.Play();
            }
        }

        public void Stop()
        {
            World?.Stop();
            flat?.Stop();
        }
    }
}
