using System.Globalization;
using Game.Cinema;
using Game.Sim;
using Game.Sound;
using Game.Ui.Kit;
using Game.World;
using Godot;

namespace Game.Ui;

/// <summary>
/// Settings page on four tabs (iteration 2, В13): «Игра» (the effects quality, the colour preset of the world, the trackpad),
/// «Интерфейс» (the scale, the cinema, the pause at a raid letter, instant text), «Звук» (the master volume and the volumes of
/// music, ambience, effects and interface; ADR 0017) and «Язык». Everything is stored in <c>user://settings.cfg</c>, none of it
/// in a save (the colour preset included). Raises <see cref="BackPressed"/>.
/// </summary>
public partial class SettingsPanel : VBoxContainer
{
    private static readonly string[] _languageNames = ["Русский", "English"];
    private static readonly string[] _tabKeys = ["ui.settings.tab.game", "ui.settings.tab.interface", "ui.settings.tab.sound", "ui.settings.tab.language"];

    /// <summary>Translation keys of the effects choices, in the order of <see cref="EffectsQuality"/>.</summary>
    public static readonly string[] EffectsKeys = ["ui.settings.effects.low", "ui.settings.effects.medium", "ui.settings.effects.high"];

    /// <summary>Translation keys of the cinema choices, in the order of <see cref="CinemaLevel"/>.</summary>
    public static readonly string[] CinemaKeys = ["ui.settings.cinema.full", "ui.settings.cinema.letters", "ui.settings.cinema.off"];

    /// <summary>Translation keys of the bus volume sliders, in the order of <see cref="AudioBusKind"/>.</summary>
    public static readonly string[] BusVolumeKeys = ["ui.settings.volume.music", "ui.settings.volume.ambient", "ui.settings.volume.sfx", "ui.settings.volume.ui"];

    private readonly VBoxContainer[] _pages = new VBoxContainer[_tabKeys.Length];
    private readonly HSlider[] _busVolumes = new HSlider[BusVolumeKeys.Length];
    private OptionButton _uiScale = null!;
    private OptionButton _language = null!;
    private HSlider _volume = null!;
    private OptionButton _effects = null!;
    private OptionButton _cinema = null!;
    private CheckBox _raidPause = null!;
    private CheckBox _instantText = null!;
    private CheckBox _trackpadZoom = null!;
    private KitTabBar _tabs = null!;
    private Segmented? _preset;
    private Label? _presetTip;
    private string[] _presetIds = [];
    private bool _refreshing;

    /// <summary>The effects quality selector (smoke tests).</summary>
    public OptionButton EffectsSelector => _effects;

    /// <summary>The cinema level selector (smoke tests).</summary>
    public OptionButton CinemaSelector => _cinema;

    /// <summary>The «Масштаб интерфейса» selector (smoke tests); item ids are 0 «Авто» or the step in percent.</summary>
    public OptionButton UiScaleSelector => _uiScale;

    /// <summary>The «Трекпад: прокрутка — зум» box (smoke tests).</summary>
    public CheckBox TrackpadZoomBox => _trackpadZoom;

    /// <summary>The tabs of the page (smoke tests and review shots).</summary>
    public KitTabBar Tabs => _tabs;

    /// <summary>The choice of the world's colour preset, or null when the atmosphere data is missing (smoke tests).</summary>
    public Segmented? PresetChoice => _preset;

    /// <summary>The ids of the colour presets offered, in the order of <see cref="PresetChoice"/>.</summary>
    public IReadOnlyList<string> PresetIds => _presetIds;

    /// <summary>The slider of a bus volume (smoke tests).</summary>
    public HSlider BusSlider(AudioBusKind bus) => _busVolumes[(int)bus];

    /// <summary>The player pressed Back.</summary>
    public event Action? BackPressed;

    /// <summary>Shows the tab <paramref name="index"/>.</summary>
    public void ShowTab(int index)
    {
        _tabs.Select(index);
        for (int i = 0; i < _pages.Length; i++)
        {
            _pages[i].Visible = i == index;
        }
    }

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(UiKit.ColumnWidth, 0);
        AddChild(UiKit.Label("ui.settings.title", Tok.Title.Size, HorizontalAlignment.Center));
        _tabs = new KitTabBar("SettingsTabs");
        for (int i = 0; i < _tabKeys.Length; i++)
        {
            _tabs.Add("SettingsTab" + i.ToString(CultureInfo.InvariantCulture), _tabKeys[i]);
            _pages[i] = new VBoxContainer { Name = "Page" + i.ToString(CultureInfo.InvariantCulture), MouseFilter = MouseFilterEnum.Ignore };
            _pages[i].CustomMinimumSize = new Vector2(0, Tok.ButtonHeight * 6);
        }

        _tabs.TabChosen += ShowTab;
        AddChild(_tabs);
        AddChild(new HSeparator());
        foreach (VBoxContainer page in _pages)
        {
            AddChild(page);
        }

        BuildGame(_pages[0]);
        BuildInterface(_pages[1]);
        BuildSound(_pages[2]);
        BuildLanguage(_pages[3]);
        AddChild(new HSeparator());
        var back = new KitButton("SettingsBack", ButtonKind.Secondary, "ui.menu.back");
        back.Pressed += () => BackPressed?.Invoke();
        AddChild(back);
        ShowTab(0);
        Refresh();
    }

    // The look of the world (ADR 0016): the quality, the colour preset; the trackpad (ADR 0031).
    private void BuildGame(VBoxContainer page)
    {
        page.AddChild(UiKit.Label("ui.settings.effects"));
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
        page.AddChild(_effects);

        // The colour of the world: the presets of data/art/atmosphere.json, kept in the user's settings (not in a save).
        if (Atmosphere.TryGetShared(out AtmosphereFile data, out _))
        {
            _presetIds = [.. data.Presets.Select(p => p.Id)];
            page.AddChild(UiKit.Label("ui.settings.preset"));
            _preset = new Segmented("ColorPreset", [.. _presetIds.Select(id => "ui.settings.preset." + id)]);
            _preset.Chosen += index =>
            {
                if (!_refreshing)
                {
                    UserSettings.SetColorPreset(_presetIds[index]);
                    ShowPresetTip();
                }
            };
            page.AddChild(_preset);
            _presetTip = UiTheme.Label(string.Empty, UiTheme.Muted);
            _presetTip.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            page.AddChild(_presetTip);
        }

        _trackpadZoom = new CheckBox { Name = "TrackpadZoom", Text = "ui.settings.trackpad_zoom", TooltipText = "ui.settings.trackpad_zoom_tooltip", FocusMode = FocusModeEnum.None };
        _trackpadZoom.Toggled += on =>
        {
            if (!_refreshing)
            {
                UserSettings.SetTrackpadScrollZooms(on);
            }
        };
        page.AddChild(_trackpadZoom);
    }

    // The scale (ADR 0032) and the cinema (ADR 0019): level, the pause at a raid letter, the instant text.
    private void BuildInterface(VBoxContainer page)
    {
        page.AddChild(UiKit.Label("ui.settings.ui_scale"));
        _uiScale = new OptionButton { Name = "UiScale" };
        _uiScale.AddItem("ui.settings.ui_scale.auto", UiScaleMath.Auto);
        foreach (int percent in ThemeConfig.Shared.Scale.Percents)
        {
            _uiScale.AddItem(string.Create(CultureInfo.InvariantCulture, $"{percent} %"), percent);
        }

        _uiScale.ItemSelected += index =>
        {
            if (!_refreshing)
            {
                UserSettings.SetUiScale(_uiScale.GetItemId((int)index));
            }
        };
        page.AddChild(_uiScale);

        page.AddChild(UiKit.Label("ui.settings.cinema"));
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
        page.AddChild(_cinema);
        _raidPause = new CheckBox { Name = "RaidPause", Text = "ui.settings.raid_pause", FocusMode = FocusModeEnum.None };
        _raidPause.Toggled += on =>
        {
            if (!_refreshing)
            {
                UserSettings.SetRaidAutoPause(on);
            }
        };
        page.AddChild(_raidPause);
        _instantText = new CheckBox { Name = "InstantText", Text = "ui.settings.instant_text", FocusMode = FocusModeEnum.None };
        _instantText.Toggled += on =>
        {
            if (!_refreshing)
            {
                UserSettings.SetInstantText(on);
            }
        };
        page.AddChild(_instantText);
    }

    // The master volume and one slider per bus (ADR 0017): music, ambience, effects, interface.
    private void BuildSound(VBoxContainer page)
    {
        page.AddChild(UiKit.Label("ui.settings.volume"));
        _volume = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.01 };
        _volume.ValueChanged += value =>
        {
            if (!_refreshing)
            {
                UserSettings.SetVolume((float)value);
            }
        };
        page.AddChild(_volume);
        foreach (AudioBusKind bus in Enum.GetValues<AudioBusKind>())
        {
            page.AddChild(UiKit.Label(BusVolumeKeys[(int)bus]));
            var slider = new HSlider { Name = bus + "Volume", MinValue = 0, MaxValue = 1, Step = 0.01 };
            slider.ValueChanged += value =>
            {
                if (!_refreshing)
                {
                    UserSettings.SetBusVolume(bus, (float)value);
                }
            };
            _busVolumes[(int)bus] = slider;
            page.AddChild(slider);
        }
    }

    private void BuildLanguage(VBoxContainer page)
    {
        page.AddChild(UiKit.Label("ui.settings.language"));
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
        page.AddChild(_language);
    }

    /// <summary>Shows the stored values (call when the page is opened; F2 can change the language meanwhile).</summary>
    public void Refresh()
    {
        _refreshing = true;
        _uiScale.Selected = Math.Max(0, _uiScale.GetItemIndex(UserSettings.UiScale));
        ThemeScale scale = ThemeConfig.Shared.Scale;
        _uiScale.TooltipText = string.Format(CultureInfo.InvariantCulture, Tr("ui.settings.ui_scale_tooltip"), scale.AutoPercent, scale.AutoMaxHeight);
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
        if (_preset is not null && Atmosphere.TryGetShared(out AtmosphereFile data, out _))
        {
            _preset.Select(Math.Max(0, Array.IndexOf(_presetIds, Atmosphere.UserPresetOr(data, data.DefaultPreset))));
            ShowPresetTip();
        }

        _refreshing = false;
    }

    // One line under the choice: what the chosen preset looks like.
    private void ShowPresetTip()
    {
        if (_preset is not null && _presetTip is not null && _preset.Selected >= 0)
        {
            _presetTip.Text = "ui.settings.preset." + _presetIds[_preset.Selected] + ".tip";
        }
    }
}
