using Core.Factions;
using Core.Sim;
using Game.Sim;
using Godot;
using GodotFileAccess = Godot.FileAccess;

namespace Game.World;

/// <summary>What the settlement goes through, as the picture shows it (ADR 0016).</summary>
public enum AtmosphereState
{
    /// <summary>Peace.</summary>
    Normal = 0,

    /// <summary>The bell rang or a raid on the player is announced.</summary>
    Alarm = 1,

    /// <summary>A raid on the player is on the map.</summary>
    Siege = 2,

    /// <summary>A raid on the player was just beaten (for <see cref="AtmosphereFile.VictorySeconds"/>).</summary>
    Victory = 3,

    /// <summary>The storages ran out of food within the last day.</summary>
    Hunger = 4,

    /// <summary>The militia stands at the posts (wave 2b) and no raid is on the map yet: torchlight, warm edges, the fires up.</summary>
    Militia = 5,

    /// <summary>Wave 3 (К15): the winter, when nothing more urgent shows: the northern cold.</summary>
    Winter = 6,
}

/// <summary>
/// The look of the world (ADR 0016): reads <c>data/art/atmosphere.json</c>, follows the effects quality of
/// <see cref="UserSettings"/>, finds the settlement's <see cref="AtmosphereState"/> from the Core snapshot (the alarm and the
/// raids as the raid panel reads them, the food shortage events) and blends its tint in over
/// <see cref="AtmosphereFile.TransitionSeconds"/>. Every frame it pushes the numbers into the passes of the
/// <see cref="WorldView"/>: the colour grade (<see cref="PostFx"/>), the cloud shadows (the fog pass), the morning mist
/// (<see cref="MistOverlay"/>), the glow and halo materials the building layer uses, the wind in crowns and grass, the river
/// shader and the particles (<see cref="AmbientFx"/>). Reads Core state only; it never changes the simulation. Nothing here
/// darkens the world like a night (the owner removed the night, OD-B14).
/// </summary>
public sealed partial class Atmosphere : Node
{
    /// <summary>Z of the ground effects (building shadows, light pools, dust, bird shadows): over every chunk's ground (at most -874 on a 2048 map), under the objects (0).</summary>
    public const int GroundFxZ = -100;

    /// <summary>Z of the effects in the air (halos, sparks, leaves, birds): over the objects, under the combat overlay (50) and the fog (100).</summary>
    public const int AirFxZ = 40;

    /// <summary>Z of the morning mist: just under the fog.</summary>
    public const int MistZ = 99;

    /// <summary>Step 3b (VIS-25): Z of what must show over the unknown land: the parchment of the fog (<see cref="FogPaper.PaperZ"/>, 101) and under the grade (105): the dust and the column of a raid coming.</summary>
    public const int OverFogZ = 103;

    /// <summary>Z of the colour grade: after the fog (100), before the territory (109), footprint and floating text (110) overlays.</summary>
    public const int PostFxZ = 105;

    private const string GlowShaderPath = "res://World/glow.gdshader";

    // The halo texture: a stepped radial gradient (pixel art rings), stretched to a 2:1 ellipse by the sprite's scale.
    private const int HaloTextureSize = 32;

    private static readonly QualityLevel _nothing = new(false, false, false, false, 0f, false, false, false);
    private static AtmosphereFile? _shared;
    private static string _sharedError = string.Empty;

    // Uniforms set every frame (cached names: no string conversion per call).
    private static readonly StringName _cloudOffsetName = "cloud_offset";
    private static readonly StringName _strengthName = "strength";
    private static readonly StringName _offsetName = "offset";
    private static readonly StringName _levelName = "level";
    private static readonly StringName _saturationName = "saturation";
    private static readonly StringName _brightnessName = "brightness";
    private static readonly StringName _stateTintName = "state_tint";
    private static readonly StringName _stateVignetteName = "state_vignette";
    private static readonly StringName _stateVignetteColorName = "state_vignette_color";

    private readonly float[] _weights = new float[7];
    private QualityLevel? _pushedLevel;
    private GradePreset? _pushedPreset;
    private ShaderMaterial? _pushedFog;
    private bool _pulsing;
    private WorldView? _view;
    private Simulation? _sim;
    private long _lastFactionEvent;
    private double _victoryLeft;
    private double _time;
    private Vector2 _cloudOffset;
    private Vector2 _mistOffset;

    /// <summary>The atmosphere data, or null when the file is missing or invalid (the world then shows the plain art).</summary>
    public AtmosphereFile? Data { get; private set; }

    /// <summary>The effects quality in use.</summary>
    public EffectsQuality Quality { get; private set; } = UserSettings.Effects;

    /// <summary>What the quality turns on; everything off without data.</summary>
    public QualityLevel Level => Data?.Quality.All[(int)Quality] ?? _nothing;

    /// <summary>The colour preset in use (the data's default until set).</summary>
    public string PresetId { get; set; } = string.Empty;

    /// <summary>The state the picture heads to.</summary>
    public AtmosphereState State { get; private set; }

    /// <summary>A state shown whatever the simulation says (review screenshots only); null follows the simulation.</summary>
    public AtmosphereState? ForcedState { get; set; }

    /// <summary>
    /// The tone a cinematic scene holds while it plays (ADR 0019: gold for the dawn, the new era and the victory, the cold of the
    /// siege for the horde); null follows the simulation. <see cref="ForcedState"/> wins over it.
    /// </summary>
    public AtmosphereState? SceneState { get; set; }

    /// <summary>How much of each state's tint is in the picture now (they add up to 1).</summary>
    public IReadOnlyList<float> Weights => _weights;

    /// <summary>Additive material of the lit windows and hearths (the emit atlas over each building sprite).</summary>
    public ShaderMaterial EmitMaterial { get; } = new() { Shader = GD.Load<Shader>(GlowShaderPath) };

    /// <summary>Additive material of the halos and ground pools round fires.</summary>
    public ShaderMaterial HaloMaterial { get; } = new() { Shader = GD.Load<Shader>(GlowShaderPath) };

    /// <summary>The halo texture (stepped radial gradient in the halo colour), null without data.</summary>
    public Texture2D? HaloTexture { get; private set; }

    /// <summary>The ground pool texture, null without data.</summary>
    public Texture2D? PoolTexture { get; private set; }

    /// <summary>Glow factor of the current state blend (fires stand out in a cold scene); multiplies the halo strength.</summary>
    public float GlowScale { get; private set; } = 1f;

    /// <summary>Side of the noise texture of the clouds and the mist, in pixels; it spans <see cref="NoiseCells"/> base noise cells.</summary>
    public const int NoiseSize = 256;

    /// <summary>Base noise cells across the noise texture (the shaders divide by it).</summary>
    public const int NoiseCells = 8;

    private static ImageTexture? _noise;

    /// <summary>
    /// The tileable noise of the clouds and the mist (built once): three octaves of value noise on lattices of 8, 16 and 32 cells
    /// that wrap at the texture's edge, weighted 0.57, 0.29 and 0.14.
    /// </summary>
    public static Texture2D Noise => _noise ??= ImageTexture.CreateFromImage(BuildNoise());

    /// <summary>The noise image (see <see cref="Noise"/>); a pure function of the code.</summary>
    public static Image BuildNoise()
    {
        byte[] bytes = new byte[NoiseSize * NoiseSize];
        for (int y = 0; y < NoiseSize; y++)
        {
            for (int x = 0; x < NoiseSize; x++)
            {
                float n = (0.57f * Lattice(x, y, NoiseCells)) + (0.29f * Lattice(x, y, NoiseCells * 2)) + (0.14f * Lattice(x, y, NoiseCells * 4));
                bytes[(y * NoiseSize) + x] = (byte)Math.Clamp((int)(n * 255f + 0.5f), 0, 255);
            }
        }

        return Image.CreateFromData(NoiseSize, NoiseSize, false, Image.Format.L8, bytes);
    }

    // Smoothly interpolated value noise at pixel (x, y) on a lattice of `cells` cells across the texture, wrapping at its edge.
    private static float Lattice(int x, int y, int cells)
    {
        float fx = (x + 0.5f) * cells / NoiseSize;
        float fy = (y + 0.5f) * cells / NoiseSize;
        int ix = (int)fx;
        int iy = (int)fy;
        float tx = fx - ix;
        float ty = fy - iy;
        tx = tx * tx * (3f - (2f * tx));
        ty = ty * ty * (3f - (2f * ty));
        float a = Corner(ix, iy, cells), b = Corner(ix + 1, iy, cells), c = Corner(ix, iy + 1, cells), d = Corner(ix + 1, iy + 1, cells);
        return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
    }

    // A lattice value 0..1 from an integer hash of the wrapped corner and the lattice size.
    private static float Corner(int x, int y, int cells)
    {
        uint h = (uint)(x % cells) * 374761393u + (uint)(y % cells) * 668265263u + (uint)cells * 2246822519u;
        h = (h ^ (h >> 13)) * 1274126177u;
        h ^= h >> 16;
        return (h & 0xFFFF) / 65535f;
    }

    /// <summary>Reads the shared atmosphere file once; later calls return the same object.</summary>
    public static bool TryGetShared(out AtmosphereFile file, out string error)
    {
        if (_shared is null && _sharedError.Length == 0)
        {
            string path = $"{GodotContentSource.ResolveDataRoot()}/{AtmosphereFile.DataPath}";
            using GodotFileAccess? stream = GodotFileAccess.Open(path, GodotFileAccess.ModeFlags.Read);
            if (stream is null)
            {
                _sharedError = $"Cannot read the atmosphere file '{path}': {GodotFileAccess.GetOpenError()}.";
            }
            else
            {
                try
                {
                    _shared = AtmosphereFile.Parse(stream.GetAsText());
                }
                catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException or NotSupportedException)
                {
                    _sharedError = $"The atmosphere file '{path}' is invalid: {e.Message}";
                }
            }
        }

        file = _shared!;
        error = _sharedError;
        return _shared is not null;
    }

    /// <summary>
    /// The state of <paramref name="sim"/> without the timed victory: a raid on the player on the map is a siege; a militia at the
    /// posts (wave 2b) is the muster; the alarm or an announced raid is an alarm; a food shortage within the last game day is
    /// hunger; anything else is peace.
    /// </summary>
    public static AtmosphereState StateOf(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return AtmosphereState.Normal;
        }

        bool announced = false;
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target != Core.Buildings.Building.PlayerSettlement)
            {
                continue;
            }

            if (party.State == PartyState.Engaged)
            {
                return AtmosphereState.Siege;
            }

            announced |= party.State == PartyState.Retreating
                || (party.State is PartyState.Gathering or PartyState.Marching && sim.Tick >= party.WarnTick);
        }

        // Wave 2b: the people with pitchforks at the posts before the raid comes.
        if (world.Combat.Militia is not null)
        {
            return AtmosphereState.Militia;
        }

        if (world.Combat.Alarm.On || announced)
        {
            return AtmosphereState.Alarm;
        }

        long dayAgo = sim.Tick - sim.Calendar.TicksPerDay;
        IReadOnlyList<Core.Economy.EconomyEvent> events = world.EconomyEvents;
        for (int i = events.Count - 1; i >= 0 && events[i].Tick >= dayAgo; i--)
        {
            if (events[i].Kind == Core.Economy.EconomyEventKind.FoodShortage)
            {
                return AtmosphereState.Hunger;
            }
        }

        return Core.Economy.Seasons.IsWinter(sim) ? AtmosphereState.Winter : AtmosphereState.Normal;
    }

    /// <summary>Mist strength 0..1 at <paramref name="hour"/> (fractional): rises from the start hour to the peak, burns off by the end.</summary>
    public static float MistAt(MistSettings mist, float hour)
    {
        ArgumentNullException.ThrowIfNull(mist);
        if (hour <= mist.StartHour || hour >= mist.EndHour)
        {
            return 0f;
        }

        return hour <= mist.PeakHour
            ? (hour - mist.StartHour) / (mist.PeakHour - mist.StartHour)
            : (mist.EndHour - hour) / (mist.EndHour - mist.PeakHour);
    }

    /// <summary>Starts driving the passes of <paramref name="view"/>.</summary>
    public void Attach(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        _view = view;
        if (TryGetShared(out AtmosphereFile data, out string error))
        {
            Data = data;
            PresetId = UserPresetOr(data, data.DefaultPreset);
            HaloTexture = Rings(Color.FromHtml(data.Glow.HaloColor), data.Glow.Steps);
            PoolTexture = Rings(Color.FromHtml(data.Glow.PoolColor), data.Glow.Steps);
        }
        else
        {
            GD.PushError($"Atmosphere: {error}; the world is shown without it.");
        }

        _weights[(int)AtmosphereState.Normal] = 1f;
        UserSettings.EffectsChanged += OnEffectsChanged;
        UserSettings.ColorPresetChanged += OnColorPresetChanged;
        Apply(0);
    }

    /// <summary>The preset the player chose in the settings when the data knows it, else <paramref name="fallback"/>.</summary>
    public static string UserPresetOr(AtmosphereFile data, string fallback)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data.PresetOf(UserSettings.ColorPreset) is not null ? UserSettings.ColorPreset : fallback;
    }

    /// <summary>Uses another effects quality (the settings page does it through <see cref="UserSettings"/>; review shots directly).</summary>
    public void SetQuality(EffectsQuality quality)
    {
        Quality = quality;
        Apply(0);
        if (Data is { } data)
        {
            PushState(data, Level);
        }
    }

    /// <summary>Jumps to the target state at once (no blend; review screenshots).</summary>
    public void Settle()
    {
        Apply(0);
        Array.Clear(_weights);
        _weights[(int)State] = 1f;
        if (Data is { } data)
        {
            PushState(data, Level);
        }
    }

    public override void _ExitTree()
    {
        UserSettings.EffectsChanged -= OnEffectsChanged;
        UserSettings.ColorPresetChanged -= OnColorPresetChanged;
    }

    public override void _Process(double delta) => Apply(delta);

    private void OnEffectsChanged() => SetQuality(UserSettings.Effects);

    // The settings page chose another colour preset: the next Apply pushes its numbers (an empty choice is the data's default).
    private void OnColorPresetChanged()
    {
        if (Data is { } data)
        {
            PresetId = UserPresetOr(data, data.DefaultPreset);
        }
    }

    // Finds the state, moves the blend on by `delta` seconds and pushes the numbers into the passes: the fixed ones only after a
    // change of data, quality or preset; the moving ones (state blend, drift, flicker strength) when they move.
    private void Apply(double delta)
    {
        if (_view is null)
        {
            return;
        }

        _time += delta;
        Simulation? sim = _view.Simulation;
        TrackVictory(sim, delta);
        AtmosphereState found = sim is null ? AtmosphereState.Normal : StateOf(sim);
        State = ForcedState ?? SceneState ?? (found == AtmosphereState.Normal && _victoryLeft > 0 ? AtmosphereState.Victory : found);
        AtmosphereFile? data = Data;
        QualityLevel level = Level;
        bool moved = data is not null && Blend((float)(delta / data.TransitionSeconds));
        GradePreset? preset = data?.PresetOf(PresetId) ?? data?.PresetOf(data.DefaultPreset);
        // The fog pass makes its material on its first binding: the cloud numbers go in then.
        bool full = !ReferenceEquals(_pushedLevel, level) || !ReferenceEquals(_pushedPreset, preset) || !ReferenceEquals(_pushedFog, _view.Fog.FogMaterial);
        if (full)
        {
            _pushedLevel = level;
            _pushedPreset = preset;
            _pushedFog = _view.Fog.FogMaterial;
            PushFixed(data, level, preset);
        }

        if (data is not null && (full || moved || _pulsing))
        {
            PushState(data, level);
        }

        if (data is not null && level.Clouds && _view.Fog.FogMaterial is { } fog)
        {
            CloudSettings c = data.Clouds;
            // The offset wraps far beyond any noise period that matters, so float precision never runs out on long sessions.
            _cloudOffset = new Vector2((float)((_cloudOffset.X - (c.SpeedX * delta)) % 1e6), (float)((_cloudOffset.Y - (c.SpeedY * 2.0 * delta)) % 1e6));
            fog.SetShaderParameter(_cloudOffsetName, _cloudOffset);
        }

        ApplyMist(data, level, sim, delta);
    }

    // The numbers that change only with the data, the quality or the preset.
    private void PushFixed(AtmosphereFile? data, QualityLevel level, GradePreset? preset)
    {
        WorldView view = _view!;
        view.PostFx.Visible = level.ColorGrade && preset is not null;
        if (data is not null && preset is not null)
        {
            ShaderMaterial m = view.PostFx.GradeMaterial;
            m.SetShaderParameter("contrast", preset.Contrast);
            m.SetShaderParameter("shadow_tint", Rgb(preset.ShadowTint));
            m.SetShaderParameter("shadow_strength", preset.ShadowStrength);
            m.SetShaderParameter("highlight_tint", Rgb(preset.HighlightTint));
            m.SetShaderParameter("highlight_strength", preset.HighlightStrength);
            m.SetShaderParameter("vignette", preset.Vignette);
            m.SetShaderParameter("vignette_color", Rgb(preset.VignetteColor));
        }

        if (view.Fog.FogMaterial is { } fog)
        {
            bool clouds = data is not null && level.Clouds;
            fog.SetShaderParameter("noise_tex", Noise);
            fog.SetShaderParameter("cloud_strength", clouds ? data!.Clouds.Strength : 0f);
            if (clouds)
            {
                CloudSettings c = data!.Clouds;
                fog.SetShaderParameter("cloud_scale", c.Scale);
                fog.SetShaderParameter("cloud_coverage", c.Coverage);
                fog.SetShaderParameter("cloud_softness", c.Softness);
                fog.SetShaderParameter("cloud_tint", Rgb(c.Tint));
                fog.SetShaderParameter("cloud_pixel", c.Pixel);
            }
        }

        if (data is not null)
        {
            MistSettings mist = data.Mist;
            ShaderMaterial material = view.Mist.MistMaterial;
            material.SetShaderParameter("noise_tex", Noise);
            material.SetShaderParameter("mist_color", Rgb(mist.Color));
            material.SetShaderParameter("max_height", (float)mist.MaxHeight);
            material.SetShaderParameter("scale", mist.Scale);
        }

        bool glow = data is not null && level.Glow;
        view.Lights.Visible = glow;
        view.Pools.Visible = glow;
        EmitMaterial.SetShaderParameter("flicker", glow ? data!.Glow.Flicker * 0.5f : 0f);
        EmitMaterial.SetShaderParameter("flicker_hz", data?.Glow.FlickerHz ?? 1f);
        HaloMaterial.SetShaderParameter("flicker", glow ? data!.Glow.Flicker : 0f);
        HaloMaterial.SetShaderParameter("flicker_hz", data?.Glow.FlickerHz ?? 1f);
        view.Shadows.Visible = level.Shadows;
        view.Ambient.Configure(data, level.Particles);
        WorldArt.ApplyWind(data?.Wind, level.Wind);
        RiverLayer.ApplyWater(data?.Water, level.Water);
    }

    // The blended state tone: the grade's state uniforms and the glow strength (fires stand out in a cold scene).
    private void PushState(AtmosphereFile data, QualityLevel level)
    {
        Vector3 tint = Vector3.Zero;
        Vector3 vignetteColor = Vector3.Zero;
        float saturation = 0f, brightness = 0f, vignette = 0f, glow = 0f, vignetteWeight = 0f;
        _pulsing = false;
        IReadOnlyList<StateTone> tones = data.States.All;
        for (int i = 0; i < tones.Count; i++)
        {
            StateTone tone = tones[i];
            float w = _weights[i];
            float breath = tone.Pulse <= 0f ? 1f : 1f - (tone.Pulse * 0.5f * (1f + Mathf.Sin((float)(_time * Math.Tau / tone.PulseSeconds))));
            _pulsing |= tone.Pulse > 0f && w > 0f;
            tint += Rgb(tone.Tint) * w;
            vignetteColor += Rgb(tone.VignetteColor) * w * tone.Vignette;
            saturation += tone.Saturation * w;
            brightness += tone.Brightness * w;
            vignette += tone.Vignette * breath * w;
            glow += tone.GlowScale * w;
            vignetteWeight += tone.Vignette * w;
        }

        GlowScale = glow;
        bool on = level.Glow;
        EmitMaterial.SetShaderParameter(_levelName, on ? data.Glow.WindowLevel * glow : 0f);
        HaloMaterial.SetShaderParameter(_levelName, on ? glow : 0f);
        if (_pushedPreset is not { } preset || !_view!.PostFx.Visible)
        {
            return;
        }

        ShaderMaterial m = _view.PostFx.GradeMaterial;
        m.SetShaderParameter(_saturationName, preset.Saturation * saturation);
        m.SetShaderParameter(_brightnessName, preset.Brightness * brightness);
        m.SetShaderParameter(_stateTintName, tint);
        m.SetShaderParameter(_stateVignetteName, vignette);
        m.SetShaderParameter(_stateVignetteColorName, vignetteWeight > 0f ? vignetteColor / vignetteWeight : Vector3.Zero);
    }

    private void ApplyMist(AtmosphereFile? data, QualityLevel level, Simulation? sim, double delta)
    {
        MistOverlay mist = _view!.Mist;
        float strength = 0f;
        if (data is not null && level.Mist && sim is not null)
        {
            CalendarDate now = sim.Now;
            strength = MistAt(data.Mist, now.Hour + (now.Minute / 60f)) * data.Mist.Alpha;
        }

        mist.Visible = strength > 0.001f && _view.IsBound;
        if (!mist.Visible || data is null)
        {
            return;
        }

        _mistOffset = new Vector2((float)((_mistOffset.X - (data.Mist.Speed * delta)) % 1e6), _mistOffset.Y);
        mist.MistMaterial.SetShaderParameter(_strengthName, strength);
        mist.MistMaterial.SetShaderParameter(_offsetName, _mistOffset);
    }

    // A new beaten raid on the player starts the golden tint; a new simulation forgets the old events.
    private void TrackVictory(Simulation? sim, double delta)
    {
        _victoryLeft = Math.Max(0, _victoryLeft - delta);
        if (!ReferenceEquals(sim, _sim))
        {
            _sim = sim;
            _victoryLeft = 0;
            _lastFactionEvent = sim?.World?.LastFactionEventSequence ?? 0;
            return;
        }

        if (sim?.World is not { } world || world.LastFactionEventSequence == _lastFactionEvent)
        {
            return;
        }

        foreach (FactionEvent e in world.FactionEvents)
        {
            if (e.Sequence > _lastFactionEvent && e.Kind == FactionEventKind.RaidDefeated && Data is { } data)
            {
                _victoryLeft = data.VictorySeconds;
            }
        }

        _lastFactionEvent = world.LastFactionEventSequence;
    }

    // Moves every state weight towards 1 for the target and 0 for the others by `step`, keeping the sum at 1; true when one moved.
    private bool Blend(float step)
    {
        int target = (int)State;
        if (_weights[target] >= 1f)
        {
            return false;
        }

        float total = 0f;
        for (int i = 0; i < _weights.Length; i++)
        {
            _weights[i] = i == target ? Math.Min(1f, _weights[i] + step) : Math.Max(0f, _weights[i] - step);
            total += _weights[i];
        }

        for (int i = 0; i < _weights.Length; i++)
        {
            _weights[i] = total > 0f ? _weights[i] / total : (i == target ? 1f : 0f);
        }

        return true;
    }

    private static Vector3 Rgb(string hex)
    {
        Color c = Color.FromHtml(hex);
        return new Vector3(c.R, c.G, c.B);
    }

    // A square texture of `steps` concentric rings in `colour`, full in the middle and fading to nothing at the edge.
    private static ImageTexture Rings(Color colour, int steps)
    {
        Image image = Image.CreateEmpty(HaloTextureSize, HaloTextureSize, false, Image.Format.Rgba8);
        float half = HaloTextureSize / 2f;
        for (int y = 0; y < HaloTextureSize; y++)
        {
            for (int x = 0; x < HaloTextureSize; x++)
            {
                float r = new Vector2(x + 0.5f - half, y + 0.5f - half).Length() / half;
                float a = r >= 1f ? 0f : Mathf.Ceil((1f - r) * steps) / steps;
                image.SetPixel(x, y, new Color(colour, a * a));
            }
        }

        return ImageTexture.CreateFromImage(image);
    }
}
