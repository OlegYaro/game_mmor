using Game.Cinema;
using Game.Sim;
using Game.Sound;
using Godot;

namespace Game.Ui;

/// <summary>
/// Settings page: language, the master volume, the volumes of music, ambience, effects and interface (ADR 0017), the
/// effects quality and the cinema: level, pause at a raid letter, instant text (ADR 0019; stored in <c>user://settings.cfg</c>).
/// Raises <see cref="BackPressed"/>.
/// </summary>
public partial class SettingsPanel : VBoxContainer
{
    private static readonly string[] _languageNames = ["Русский", "English"];

    /// <summary>Translation keys of the effects choices, in the order of <see cref="EffectsQuality"/>.</summary>
    public static readonly string[] EffectsKeys = ["ui.settings.effects.low", "ui.settings.effects.medium", "ui.settings.effects.high"];

    /// <summary>Translation keys of the cinema choices, in the order of <see cref="CinemaLevel"/>.</summary>
    public static readonly string[] CinemaKeys = ["ui.settings.cinema.full", "ui.settings.cinema.letters", "ui.settings.cinema.off"];

    /// <summary>Translation keys of the bus volume sliders, in the order of <see cref="AudioBusKind"/>.</summary>
    public static readonly string[] BusVolumeKeys = ["ui.settings.volume.music", "ui.settings.volume.ambient", "ui.settings.volume.sfx", "ui.settings.volume.ui"];

    private OptionButton _language = null!;
    private HSlider _volume = null!;
    private OptionButton _effects = null!;
    private OptionButton _cinema = null!;
    private CheckBox _raidPause = null!;
    private CheckBox _instantText = null!;
    private CheckBox _trackpadZoom = null!;
    private readonly HSlider[] _busVolumes = new HSlider[BusVolumeKeys.Length];
    private bool _refreshing;

    /// <summary>The effects quality selector (smoke tests).</summary>
    public OptionButton EffectsSelector => _effects;

    /// <summary>The cinema level selector (smoke tests).</summary>
    public OptionButton CinemaSelector => _cinema;

    /// <summary>The «Трекпад: прокрутка — зум» box (smoke tests).</summary>
    public CheckBox TrackpadZoomBox => _trackpadZoom;

    /// <summary>The slider of a bus volume (smoke tests).</summary>
    public HSlider BusSlider(AudioBusKind bus) => _busVolumes[(int)bus];

    /// <summary>The player pressed Back.</summary>
    public event Action? BackPressed;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(UiKit.ColumnWidth, 0);
        AddThemeConstantOverride("separation", 12);
        AddChild(UiKit.Label("ui.settings.title", 28, HorizontalAlignment.Center));

        AddChild(UiKit.Label("ui.settings.language"));
        _language = new OptionButton();
        foreach (string name in _languageNames)
        {
            _language.AddItem(name);
        }

        _language.ItemSelected += index =>
        {
            if (!_refreshing)
            {
                UserSettings.SetLanguage(UserSettings.Languages[(int)index]);
            }
        };
        AddChild(_language);

        AddChild(UiKit.Label("ui.settings.volume"));
        _volume = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.01 };
        _volume.ValueChanged += value =>
        {
            if (!_refreshing)
            {
                UserSettings.SetVolume((float)value);
            }
        };
        AddChild(_volume);

        // One slider per bus (ADR 0017): music, ambience, effects, interface.
        foreach (AudioBusKind bus in Enum.GetValues<AudioBusKind>())
        {
            AddChild(UiKit.Label(BusVolumeKeys[(int)bus]));
            var slider = new HSlider { Name = bus + "Volume", MinValue = 0, MaxValue = 1, Step = 0.01 };
            slider.ValueChanged += value =>
            {
                if (!_refreshing)
                {
                    UserSettings.SetBusVolume(bus, (float)value);
                }
            };
            _busVolumes[(int)bus] = slider;
            AddChild(slider);
        }

        // The look of the world (ADR 0016): low, medium, high.
        AddChild(UiKit.Label("ui.settings.effects"));
        _effects = new OptionButton { Name = "Effects" };
        foreach (string key in EffectsKeys)
        {
            _effects.AddItem(key);
        }

        _effects.ItemSelected += index =>
        {
            if (!_refreshing)
            {
                UserSettings.SetEffects((EffectsQuality)(int)index);
            }
        };
        AddChild(_effects);

        // The cinema (ADR 0019): full, letters only, off; the pause at a raid letter; the instant text.
        AddChild(UiKit.Label("ui.settings.cinema"));
        _cinema = new OptionButton { Name = "Cinema", TooltipText = "ui.settings.cinema_tooltip" };
        foreach (string key in CinemaKeys)
        {
            _cinema.AddItem(key);
        }

        _cinema.ItemSelected += index =>
        {
            if (!_refreshing)
            {
                UserSettings.SetCinema((CinemaLevel)(int)index);
            }
        };
        AddChild(_cinema);
        _raidPause = new CheckBox { Name = "RaidPause", Text = "ui.settings.raid_pause", FocusMode = FocusModeEnum.None };
        _raidPause.Toggled += on =>
        {
            if (!_refreshing)
            {
                UserSettings.SetRaidAutoPause(on);
            }
        };
        AddChild(_raidPause);
        _instantText = new CheckBox { Name = "InstantText", Text = "ui.settings.instant_text", FocusMode = FocusModeEnum.None };
        _instantText.Toggled += on =>
        {
            if (!_refreshing)
            {
                UserSettings.SetInstantText(on);
            }
        };
        AddChild(_instantText);

        // The trackpad (ADR 0031): a two-finger scroll moves the map, or zooms it like the wheel.
        _trackpadZoom = new CheckBox { Name = "TrackpadZoom", Text = "ui.settings.trackpad_zoom", TooltipText = "ui.settings.trackpad_zoom_tooltip", FocusMode = FocusModeEnum.None };
        _trackpadZoom.Toggled += on =>
        {
            if (!_refreshing)
            {
                UserSettings.SetTrackpadScrollZooms(on);
            }
        };
        AddChild(_trackpadZoom);

        AddChild(UiKit.Button("ui.menu.back", () => BackPressed?.Invoke()));
        Refresh();
    }

    /// <summary>Shows the stored values (call when the page is opened; F2 can change the language meanwhile).</summary>
    public void Refresh()
    {
        _refreshing = true;
        _language.Selected = Math.Max(0, Array.IndexOf(UserSettings.Languages, UserSettings.Language));
        _volume.Value = UserSettings.MasterVolume;
        foreach (AudioBusKind bus in Enum.GetValues<AudioBusKind>())
        {
            _busVolumes[(int)bus].Value = UserSettings.BusVolume(bus);
        }
        _effects.Selected = (int)UserSettings.Effects;
        _cinema.Selected = (int)UserSettings.Cinema;
        _raidPause.ButtonPressed = UserSettings.RaidAutoPause;
        _instantText.ButtonPressed = UserSettings.InstantText;
        _trackpadZoom.ButtonPressed = UserSettings.TrackpadScrollZooms;
        _refreshing = false;
    }
}
