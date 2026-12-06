using Game.Cinema;
using Game.Sound;
using Game.Ui.Kit;
using Godot;

namespace Game.Sim;

/// <summary>
/// Player settings in <c>user://settings.cfg</c> (ConfigFile): language, the volumes (master and the music, ambience, effects
/// and interface buses, ADR 0017), the effects quality (ADR 0016), the cinema (level, pause at a raid letter, instant text;
/// ADR 0019, defaults from <c>data/ui/cinema.json</c>), the interface style and the build menu (UI v2 wave 1) and the shown layers
/// of the big map. Loaded and applied at start.
/// Failures never throw: defaults are used and the problem is logged as a warning.
/// </summary>
public static class UserSettings
{
    /// <summary>Supported language codes, in the order of the language selector.</summary>
    public static readonly string[] Languages = ["ru", "en"];

    /// <summary>Default language.</summary>
    public const string DefaultLanguage = "ru";

    /// <summary>Default master volume (0 to 1).</summary>
    public const float DefaultVolume = 0.8f;

    private const string FilePath = "user://settings.cfg";
    private const string Section = "game";
    private const string LanguageKey = "language";
    private const string VolumeKey = "master_volume";
    private const string EffectsKey = "effects";
    private const string CinemaKey = "cinema";
    private const string RaidPauseKey = "raid_auto_pause";
    private const string InstantTextKey = "instant_text";
    private const string BusVolumeSuffix = "_volume";
    private const string ScrollZoomsKey = "trackpad_scroll_zooms";
    private const string UiScaleKey = "ui_scale";
    private const string ColorPresetKey = "color_preset";
    private const string UiThemeKey = "ui_theme";
    private const string BuildMenuKey = "build_menu";
    private const string PlatesKey = "plates_for_all";
    private const string WarpBrakeKey = "warp_brake_construction";
    private const string WeatherKey = "weather";
    private const string ShakeKey = "shake";
    private const string MapSection = "map";
    private const string MapLayerPrefix = "layer_";
    private const string KeysSection = "keys";

    private static readonly bool[] _mapLayers = Enumerable.Repeat(true, MapLayers.All.Length).ToArray();
    private static Dictionary<string, string> _keys = new(StringComparer.Ordinal);

    /// <summary>
    /// Q20 (UX-04): the player's own keys, binding id («city.selection.H») to key name, over <c>data/ui/keys.json</c> (the file
    /// itself never changes; <c>Game.Gameplay.KeyRebind</c> applies them). Empty: the keys of the file.
    /// </summary>
    public static IReadOnlyDictionary<string, string> KeyOverrides => _keys;

    /// <summary>Raised after <see cref="KeyOverrides"/> changed (the key table is built again).</summary>
    public static event Action? KeysChanged;

    /// <summary>Replaces the player's own keys, tells the game and saves.</summary>
    public static void SetKeyOverrides(IReadOnlyDictionary<string, string> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        _keys = new Dictionary<string, string>(keys, StringComparer.Ordinal);
        KeysChanged?.Invoke();
        Save();
    }

    // Volume of each bus (0 to 1), in the order of AudioBusKind; the music a little lower so the signals stand out.
    private static readonly float[] _busDefaults = [0.7f, 0.8f, 0.8f, 0.8f];
    private static readonly float[] _busVolumes = [.. _busDefaults];

    /// <summary>The volume a bus starts at (the settings' «Сбросить вкладку», UI v2 wave 7).</summary>
    public static float DefaultBusVolume(AudioBusKind bus) => _busDefaults[(int)bus];

    /// <summary>Current language code.</summary>
    public static string Language { get; private set; } = DefaultLanguage;

    /// <summary>Current master volume, 0 to 1.</summary>
    public static float MasterVolume { get; private set; } = DefaultVolume;

    /// <summary>Default effects quality.</summary>
    public const EffectsQuality DefaultEffects = EffectsQuality.High;

    /// <summary>Current effects quality (the look of the world: colour grade, clouds, shadows, glow, particles, wind, water, mist).</summary>
    public static EffectsQuality Effects { get; private set; } = DefaultEffects;

    /// <summary>Raised after the effects quality changed.</summary>
    public static event Action? EffectsChanged;

    /// <summary>Changes the effects quality, tells the world view and saves.</summary>
    public static void SetEffects(EffectsQuality quality)
    {
        if (!Enum.IsDefined(quality) || quality == Effects)
        {
            return;
        }

        Effects = quality;
        EffectsChanged?.Invoke();
        Save();
    }

    /// <summary>
    /// The id of the colour preset of the world (<c>data/art/atmosphere.json</c>), or empty while the player never chose: the
    /// data's default preset is then in use. A user setting, never part of a save.
    /// </summary>
    public static string ColorPreset { get; private set; } = string.Empty;

    /// <summary>Raised after the colour preset changed.</summary>
    public static event Action? ColorPresetChanged;

    /// <summary>Chooses the colour preset of the world (an empty id returns to the data's default), tells the world view and saves.</summary>
    public static void SetColorPreset(string preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        if (preset != ColorPreset)
        {
            ColorPreset = preset;
            ColorPresetChanged?.Invoke();
            Save();
        }
    }

    private static CinemaLevel? _cinema;
    private static bool? _raidAutoPause;
    private static bool? _instantText;

    /// <summary>The player's cinema level («Кино»); the data's default until the player picks one.</summary>
    public static CinemaLevel Cinema => _cinema ?? CinemaConfig.Shared?.Defaults.Level ?? CinemaLevel.Full;

    /// <summary>The game pauses when the letter about a raid comes; the data's default until the player changes it.</summary>
    public static bool RaidAutoPause => _raidAutoPause ?? CinemaConfig.Shared?.Defaults.RaidAutoPause ?? true;

    /// <summary>Letters and the herald show their text at once; the data's default until the player changes it.</summary>
    public static bool InstantText => _instantText ?? CinemaConfig.Shared?.Defaults.InstantText ?? false;

    /// <summary>Raised after a cinema setting changed.</summary>
    public static event Action? CinemaChanged;

    /// <summary>Changes the cinema level and saves.</summary>
    public static void SetCinema(CinemaLevel level)
    {
        if (!Enum.IsDefined(level))
        {
            return;
        }

        _cinema = level;
        CinemaChanged?.Invoke();
        Save();
    }

    /// <summary>Turns the pause at a raid letter on or off and saves.</summary>
    public static void SetRaidAutoPause(bool on)
    {
        _raidAutoPause = on;
        CinemaChanged?.Invoke();
        Save();
    }

    /// <summary>Turns the instant text on or off and saves.</summary>
    public static void SetInstantText(bool on)
    {
        _instantText = on;
        CinemaChanged?.Invoke();
        Save();
    }

    /// <summary>
    /// Concept rework step 1, wave 3 (UX-19): the end of a construction brakes the fast time ×8 to ×1 too (off by default: the
    /// dangers, the letters and the goal of «Ждать до…» always brake).
    /// </summary>
    public static bool WarpBrakeOnConstruction { get; private set; }

    /// <summary>Turns the construction brake of the fast time on or off and saves.</summary>
    public static void SetWarpBrakeOnConstruction(bool on)
    {
        if (on != WarpBrakeOnConstruction)
        {
            WarpBrakeOnConstruction = on;
            Save();
        }
    }

    /// <summary>
    /// «Трекпад: прокрутка — зум» (ADR 0031): a two-finger scroll zooms the map like the wheel; off (the default) it moves the
    /// map, as usual on a Mac, and Ctrl or Cmd with it zooms. A pinch always zooms.
    /// </summary>
    public static bool TrackpadScrollZooms { get; private set; }

    /// <summary>Turns «Трекпад: прокрутка — зум» on or off and saves.</summary>
    public static void SetTrackpadScrollZooms(bool on)
    {
        if (TrackpadScrollZooms != on)
        {
            TrackpadScrollZooms = on;
            Save();
        }
    }

    /// <summary>
    /// «Масштаб интерфейса» (iteration 2, ADR 0032): 0 is «Авто» (the default: 125 % on a window up to 800 pixels high, else
    /// 100 %), otherwise one of the steps of <c>data/ui/theme.json</c> in percent. The world is never scaled.
    /// </summary>
    public static int UiScale { get; private set; }

    /// <summary>Raised when <see cref="UiScale"/> changed.</summary>
    public static event Action? UiScaleChanged;

    /// <summary>Sets «Масштаб интерфейса» (0 «Авто», or a step in percent) and saves.</summary>
    public static void SetUiScale(int percent)
    {
        int value = Math.Max(0, percent);
        if (UiScale != value)
        {
            UiScale = value;
            UiScaleChanged?.Invoke();
            Save();
        }
    }

    private static UiStyleId? _uiTheme;

    /// <summary>
    /// «Стиль интерфейса» (UI v2 wave 1, FINAL-SPEC §1): «Хрусталь и золото» or «Пергамент и чернила»; the default of
    /// <c>data/ui/theme.json</c> (crystal) until the player picks one. Stored as its id (<see cref="UiPrefs.Id(UiStyleId)"/>).
    /// </summary>
    public static UiStyleId UiTheme => _uiTheme ?? ThemeConfig.Shared.DefaultStyle;

    /// <summary>Raised after <see cref="UiTheme"/> changed (the interface switches at once, without a restart).</summary>
    public static event Action? UiThemeChanged;

    /// <summary>Chooses the interface style, tells the interface and saves.</summary>
    public static void SetUiTheme(UiStyleId style)
    {
        if (!Enum.IsDefined(style) || (_uiTheme is not null && style == UiTheme))
        {
            return;
        }

        _uiTheme = style;
        UiThemeChanged?.Invoke();
        Save();
    }

    /// <summary>«Меню стройки» (FINAL-SPEC §1, §5.9): the shelf at the bottom (the default) or the ring at the cursor.</summary>
    public static BuildMenuMode BuildMenu { get; private set; } = BuildMenuMode.Shelf;

    /// <summary>Raised after <see cref="BuildMenu"/> changed.</summary>
    public static event Action? BuildMenuChanged;

    /// <summary>Chooses the build menu, tells the game and saves.</summary>
    public static void SetBuildMenu(BuildMenuMode mode)
    {
        if (Enum.IsDefined(mode) && mode != BuildMenu)
        {
            BuildMenu = mode;
            BuildMenuChanged?.Invoke();
            Save();
        }
    }

    /// <summary>
    /// «Плашки жителей у всех» (UI v2 wave 6, CONTROLS §4.3): every resident carries its plate on the map; off (the default) only those
    /// who need a look do (soldiers, the hurt, the idle, the selected and the pointed one).
    /// </summary>
    public static bool PlatesForAll { get; private set; }

    /// <summary>Raised after <see cref="PlatesForAll"/> changed.</summary>
    public static event Action? PlatesChanged;

    /// <summary>Turns «Плашки жителей у всех» on or off and saves.</summary>
    public static void SetPlatesForAll(bool on)
    {
        if (PlatesForAll != on)
        {
            PlatesForAll = on;
            PlatesChanged?.Invoke();
            Save();
        }
    }

    /// <summary>«Погода» (Q22, VIS-19): rain, thunderstorms and blizzards over the world, only the look; on by default.</summary>
    public static bool Weather { get; private set; } = true;

    /// <summary>Raised after <see cref="Weather"/> changed.</summary>
    public static event Action? WeatherChanged;

    /// <summary>Turns «Погода» on or off and saves.</summary>
    public static void SetWeather(bool on)
    {
        if (Weather != on)
        {
            Weather = on;
            WeatherChanged?.Invoke();
            Save();
        }
    }

    /// <summary>«Тряска и вспышки» (Q25, UX-30): the camera's shake, the hold and flash of a blow, the lightning; all of it by default.</summary>
    public static Game.World.ShakeLevel Shake { get; private set; } = Game.World.ShakeLevel.Full;

    /// <summary>Raised after <see cref="Shake"/> changed.</summary>
    public static event Action? ShakeChanged;

    /// <summary>Sets «Тряска и вспышки» and saves.</summary>
    public static void SetShake(Game.World.ShakeLevel level)
    {
        if (Shake != level)
        {
            Shake = level;
            ShakeChanged?.Invoke();
            Save();
        }
    }

    /// <summary>The volume (0 to 1) of a bus: music, ambience, effects or interface.</summary>
    public static float BusVolume(AudioBusKind bus) => _busVolumes[(int)bus];

    /// <summary>Changes the volume (0 to 1) of a bus, applies it and saves.</summary>
    public static void SetBusVolume(AudioBusKind bus, float volume)
    {
        _busVolumes[(int)bus] = Math.Clamp(float.IsNaN(volume) ? 0f : volume, 0f, 1f);
        Apply();
        Save();
    }

    /// <summary>True when the big map shows the markers and names of <paramref name="layer"/> (all on by default).</summary>
    public static bool IsMapLayerShown(MapLayer layer) => _mapLayers[(int)layer];

    /// <summary>Shows or hides a big map layer and saves.</summary>
    public static void SetMapLayerShown(MapLayer layer, bool shown)
    {
        if (_mapLayers[(int)layer] != shown)
        {
            _mapLayers[(int)layer] = shown;
            Save();
        }
    }

    /// <summary>Reads the file (if any) and applies the values.</summary>
    public static void LoadAndApply()
    {
        var config = new ConfigFile();
        Error error = config.Load(FilePath);
        if (error == Error.Ok)
        {
            string language = config.GetValue(Section, LanguageKey, DefaultLanguage).AsString();
            Language = Array.IndexOf(Languages, language) >= 0 ? language : DefaultLanguage;
            float volume = config.GetValue(Section, VolumeKey, DefaultVolume).AsSingle();
            MasterVolume = float.IsNaN(volume) ? DefaultVolume : Math.Clamp(volume, 0f, 1f);
            int effects = config.GetValue(Section, EffectsKey, (int)DefaultEffects).AsInt32();
            Effects = Enum.IsDefined((EffectsQuality)effects) ? (EffectsQuality)effects : DefaultEffects;
            TrackpadScrollZooms = config.GetValue(Section, ScrollZoomsKey, false).AsBool();
            UiScale = Math.Max(0, config.GetValue(Section, UiScaleKey, 0).AsInt32());
            ColorPreset = config.GetValue(Section, ColorPresetKey, string.Empty).AsString();
            // A style the player never chose is absent: the data's default stays in charge of it.
            _uiTheme = config.HasSectionKey(Section, UiThemeKey)
                ? UiPrefs.StyleOr(config.GetValue(Section, UiThemeKey, string.Empty).AsString(), ThemeConfig.Shared.DefaultStyle)
                : null;
            BuildMenu = UiPrefs.BuildMenuOr(config.GetValue(Section, BuildMenuKey, UiPrefs.Id(BuildMenuMode.Shelf)).AsString());
            PlatesForAll = config.GetValue(Section, PlatesKey, false).AsBool();
            WarpBrakeOnConstruction = config.GetValue(Section, WarpBrakeKey, false).AsBool();
            Weather = config.GetValue(Section, WeatherKey, true).AsBool();
            Shake = Game.World.ShakeRules.FromInt(config.GetValue(Section, ShakeKey, 0).AsInt32());
            foreach (AudioBusKind bus in Enum.GetValues<AudioBusKind>())
            {
                float value = config.GetValue(Section, BusKey(bus), _busDefaults[(int)bus]).AsSingle();
                _busVolumes[(int)bus] = float.IsNaN(value) ? _busDefaults[(int)bus] : Math.Clamp(value, 0f, 1f);
            }
            foreach (MapLayer layer in MapLayers.All)
            {
                _mapLayers[(int)layer] = config.GetValue(MapSection, MapLayerPrefix + MapLayers.Name(layer), true).AsBool();
            }

            _keys = new Dictionary<string, string>(StringComparer.Ordinal);
            if (config.HasSection(KeysSection))
            {
                foreach (string id in config.GetSectionKeys(KeysSection))
                {
                    _keys[id] = config.GetValue(KeysSection, id, string.Empty).AsString();
                }
            }

            // A cinema value the player never chose is absent: the data's default stays in charge of it.
            if (config.HasSectionKey(Section, CinemaKey))
            {
                int cinema = config.GetValue(Section, CinemaKey, 0).AsInt32();
                _cinema = Enum.IsDefined((CinemaLevel)cinema) ? (CinemaLevel)cinema : null;
            }

            _raidAutoPause = config.HasSectionKey(Section, RaidPauseKey) ? config.GetValue(Section, RaidPauseKey, true).AsBool() : null;
            _instantText = config.HasSectionKey(Section, InstantTextKey) ? config.GetValue(Section, InstantTextKey, false).AsBool() : null;
        }
        else if (error != Error.FileNotFound)
        {
            GD.PushWarning($"Cannot read {FilePath}: {error}. Using defaults.");
        }

        Apply();
    }

    /// <summary>Changes the language, applies it and saves.</summary>
    public static void SetLanguage(string language)
    {
        if (Array.IndexOf(Languages, language) < 0)
        {
            return;
        }

        Language = language;
        Apply();
        Save();
    }

    /// <summary>Switches to the other language (F2).</summary>
    public static void ToggleLanguage() =>
        SetLanguage(Language == Languages[0] ? Languages[1] : Languages[0]);

    /// <summary>Changes the master volume (0 to 1), applies it and saves.</summary>
    public static void SetVolume(float volume)
    {
        MasterVolume = Math.Clamp(volume, 0f, 1f);
        Apply();
        Save();
    }

    /// <summary>Pushes the stored values into the engine.</summary>
    public static void Apply()
    {
        TranslationServer.SetLocale(Language);
        SetBusDb("Master", MasterVolume);
        foreach (AudioBusKind bus in Enum.GetValues<AudioBusKind>())
        {
            SetBusDb(AudioRoot.BusName(bus), _busVolumes[(int)bus]);
        }
    }

    // A bus missing from the layout is skipped (the audio autoload recreates the layout at start).
    private static void SetBusDb(string name, float volume)
    {
        int index = AudioServer.GetBusIndex(name);
        if (index >= 0)
        {
            AudioServer.SetBusVolumeDb(index, volume <= 0.0001f ? -80f : Mathf.LinearToDb(volume));
        }
    }

    // The settings key of a bus volume: music_volume, ambient_volume, sfx_volume, ui_volume.
    private static string BusKey(AudioBusKind bus) => bus.ToString().ToLowerInvariant() + BusVolumeSuffix;

    /// <summary>Writes the file. Failures are logged, never thrown.</summary>
    public static void Save()
    {
        var config = new ConfigFile();
        config.SetValue(Section, LanguageKey, Language);
        config.SetValue(Section, VolumeKey, MasterVolume);
        config.SetValue(Section, EffectsKey, (int)Effects);
        config.SetValue(Section, ScrollZoomsKey, TrackpadScrollZooms);
        config.SetValue(Section, UiScaleKey, UiScale);
        config.SetValue(Section, ColorPresetKey, ColorPreset);
        config.SetValue(Section, BuildMenuKey, UiPrefs.Id(BuildMenu));
        config.SetValue(Section, PlatesKey, PlatesForAll);
        config.SetValue(Section, WarpBrakeKey, WarpBrakeOnConstruction);
        config.SetValue(Section, WeatherKey, Weather);
        config.SetValue(Section, ShakeKey, (int)Shake);
        if (_uiTheme is { } style)
        {
            config.SetValue(Section, UiThemeKey, UiPrefs.Id(style));
        }

        foreach (AudioBusKind bus in Enum.GetValues<AudioBusKind>())
        {
            config.SetValue(Section, BusKey(bus), _busVolumes[(int)bus]);
        }
        foreach (MapLayer layer in MapLayers.All)
        {
            config.SetValue(MapSection, MapLayerPrefix + MapLayers.Name(layer), _mapLayers[(int)layer]);
        }

        foreach ((string id, string key) in _keys)
        {
            config.SetValue(KeysSection, id, key);
        }

        if (_cinema is { } cinema)
        {
            config.SetValue(Section, CinemaKey, (int)cinema);
        }

        if (_raidAutoPause is { } pause)
        {
            config.SetValue(Section, RaidPauseKey, pause);
        }

        if (_instantText is { } instant)
        {
            config.SetValue(Section, InstantTextKey, instant);
        }

        Error error = config.Save(FilePath);
        if (error != Error.Ok)
        {
            GD.PushWarning($"Cannot write {FilePath}: {error}.");
        }
    }
}

/// <summary>The «Эффекты» setting (ADR 0016); what each level turns on is in <c>data/art/atmosphere.json</c>.</summary>
public enum EffectsQuality
{
    /// <summary>Cheapest: building shadows only.</summary>
    Low = 0,

    /// <summary>Colour grade, clouds, glow, wind, water and some particles.</summary>
    Medium = 1,

    /// <summary>Everything.</summary>
    High = 2,
}
