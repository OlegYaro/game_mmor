using System.Globalization;
using Game.Cinema;
using Game.Menu;
using Game.Sim;
using Game.Sound;
using Game.Ui.Kit;
using Game.World;
using Godot;

namespace Game.Ui;

/// <summary>
/// The window «Настройки» (UI v2 wave 7, FINAL-SPEC §5.9 screen 13; iteration 2 В13) with tabs down its left side: «Игра» (the
/// effects quality, the colour preset of the world), «Интерфейс» (the interface style and the build menu as cards with their
/// pictures; the scale, the residents' plates for all, the cinema, the pause at a raid letter, instant text), «Звук» (the master volume
/// and the buses; ADR 0017), «Язык», «Управление» (the trackpad, ADR 0031). Every choice applies at once and is stored in
/// <c>user://settings.cfg</c>, none of it in a save; «Сбросить вкладку» gives the tab its defaults back. Raises
/// <see cref="BackPressed"/>.
/// </summary>
public partial class SettingsPanel : MenuWindow
{
    private static readonly string[] _languageNames = ["Русский", "English"];
    private static readonly string[] _tabKeys = ["ui.settings.tab.game", "ui.settings.tab.interface", "ui.settings.tab.sound", "ui.settings.tab.language", "ui.settings.tab.controls"];
    private static readonly string[] _tabIcons = ["ui_gear", "win_build", "order_rally", "win_chronicle", "state_worker"];

    /// <summary>Translation keys of the effects choices, in the order of <see cref="EffectsQuality"/>.</summary>
    public static readonly string[] EffectsKeys = ["ui.settings.effects.low", "ui.settings.effects.medium", "ui.settings.effects.high"];

    /// <summary>Translation keys of the cinema choices, in the order of <see cref="CinemaLevel"/>.</summary>
    public static readonly string[] CinemaKeys = ["ui.settings.cinema.full", "ui.settings.cinema.letters", "ui.settings.cinema.off"];

    /// <summary>Translation keys of the bus volume sliders, in the order of <see cref="AudioBusKind"/>.</summary>
    public static readonly string[] BusVolumeKeys = ["ui.settings.volume.music", "ui.settings.volume.ambient", "ui.settings.volume.sfx", "ui.settings.volume.ui"];

    private readonly VBoxContainer[] _pages = new VBoxContainer[_tabKeys.Length];
    private readonly MenuItemButton[] _tabs = new MenuItemButton[_tabKeys.Length];
    private readonly HSlider[] _busVolumes = new HSlider[BusVolumeKeys.Length];
    private readonly Label[] _busValues = new Label[BusVolumeKeys.Length];
    private readonly List<ChoiceCard> _styleCards = [];
    private readonly List<ChoiceCard> _buildCards = [];
    private readonly int[] _scaleSteps;
    private readonly ScrollContainer _pageScroll;
    private Segmented _uiScale = null!;
    private Segmented _language = null!;
    private HSlider _volume = null!;
    private Label _volumeValue = null!;
    private Segmented _effects = null!;
    private Segmented _cinema = null!;
    private CheckButton _raidPause = null!;
    private CheckButton _instantText = null!;
    private CheckButton _trackpadZoom = null!;
    private Segmented _uiStyle = null!;
    private Segmented _buildMenu = null!;
    private CheckButton _platesForAll = null!;
    private CheckButton _weather = null!;
    private Segmented _shake = null!;
    private Segmented? _preset;
    private Label? _presetTip;
    private string[] _presetIds = [];
    private int _tab;
    private bool _refreshing;
    private readonly Dictionary<string, MenuItemButton> _keyButtons = new(StringComparer.Ordinal);
    private Label _keyStatus = null!;
    private string? _capturing;

    /// <summary>The window and its five tabs.</summary>
    public SettingsPanel()
        : base("SettingsWindow", Tok.Menu.SettingsWidth, Tok.Menu.SettingsHeight, "ui_gear", "ui.settings.title", "O", scroll: false)
    {
        _scaleSteps = [UiScaleMath.Auto, .. ThemeConfig.Shared.Scale.Percents];
        CloseRequested += () => BackPressed?.Invoke();
        var columns = new HBoxContainer { Name = "Columns", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        Body.AddChild(columns);
        var nav = new VBoxContainer { Name = "Tabs", MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(Tok.Menu.SettingsNav, 0) };
        var group = new ButtonGroup { AllowUnpress = false };
        _pageScroll = new ScrollContainer { Name = "Pages", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        var pages = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        for (int i = 0; i < _tabKeys.Length; i++)
        {
            int index = i;
            var tab = new MenuItemButton("SettingsTab" + i.ToString(CultureInfo.InvariantCulture), ButtonKind.Secondary, _tabKeys[i], _tabIcons[i])
            {
                ThemeTypeVariation = UiTheme.FlatButton,
                ToggleMode = true,
                ButtonGroup = group,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            tab.Pressed += () => ShowTab(index);
            _tabs[i] = tab;
            nav.AddChild(tab);
            _pages[i] = new VBoxContainer { Name = "Page" + i.ToString(CultureInfo.InvariantCulture), MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            pages.AddChild(_pages[i]);
        }

        columns.AddChild(nav);
        columns.AddChild(MenuKit.Gap(Tok.SpaceL, 0));
        _pageScroll.AddChild(pages);
        columns.AddChild(_pageScroll);

        BuildGame(_pages[0]);
        BuildInterface(_pages[1]);
        BuildSound(_pages[2]);
        BuildLanguage(_pages[3]);
        BuildControls(_pages[4]);

        var reset = new MenuItemButton("SettingsReset", ButtonKind.Secondary, "ui.settings.reset_tab");
        reset.Pressed += ResetTab;
        Foot.AddChild(reset);
        Foot.AddChild(MenuKit.Fill());
        Label stored = UiTheme.Label("ui.settings.stored", UiTheme.Muted);
        stored.VerticalAlignment = VerticalAlignment.Center;
        Foot.AddChild(stored);
        var done = new MenuItemButton("SettingsBack", ButtonKind.Primary, "ui.settings.done", key: "Esc");
        done.Pressed += () => BackPressed?.Invoke();
        Foot.AddChild(done);
        ShowTab(0);
        Refresh();
        UserSettings.UiThemeChanged += OnExternalChange;
    }

    /// <summary>The effects quality choice, in the order of <see cref="EffectsKeys"/> (smoke tests).</summary>
    public Segmented EffectsSelector => _effects;

    /// <summary>The cinema level choice, in the order of <see cref="CinemaKeys"/> (smoke tests).</summary>
    public Segmented CinemaSelector => _cinema;

    /// <summary>The «Масштаб интерфейса» choice: «Авто», then the steps of the data (<see cref="ScaleSteps"/>).</summary>
    public Segmented UiScaleSelector => _uiScale;

    /// <summary>The scale steps of <see cref="UiScaleSelector"/>: 0 «Авто», then the percent steps.</summary>
    public IReadOnlyList<int> ScaleSteps => _scaleSteps;

    /// <summary>The «Стиль интерфейса» choice, in the order of <see cref="UiPrefs.Styles"/> (smoke tests and review shots).</summary>
    public Segmented UiStyleChoice => _uiStyle;

    /// <summary>The cards of the interface styles, in the order of <see cref="UiPrefs.Styles"/>.</summary>
    public IReadOnlyList<ChoiceCard> StyleCards => _styleCards;

    /// <summary>The «Меню стройки» choice, in the order of <see cref="UiPrefs.BuildMenuModes"/> (smoke tests and review shots).</summary>
    public Segmented BuildMenuChoice => _buildMenu;

    /// <summary>The cards of the build menus, in the order of <see cref="UiPrefs.BuildMenuModes"/>.</summary>
    public IReadOnlyList<ChoiceCard> BuildMenuCards => _buildCards;

    /// <summary>The «Плашки жителей у всех» switch (smoke tests).</summary>
    public CheckButton PlatesForAllBox => _platesForAll;

    /// <summary>The «Погода» switch (Q22; smoke tests).</summary>
    public CheckButton WeatherBox => _weather;

    /// <summary>The «Тряска и вспышки» choice (Q25; smoke tests): «полностью», «мягко», «нет».</summary>
    public Segmented ShakeChoice => _shake;

    /// <summary>The «Трекпад: прокрутка — зум» switch (smoke tests).</summary>
    public CheckButton TrackpadZoomBox => _trackpadZoom;

    /// <summary>The tabs down the left side (smoke tests and review shots).</summary>
    public IReadOnlyList<Button> Tabs => _tabs;

    /// <summary>The tab shown.</summary>
    public int Tab => _tab;

    /// <summary>The choice of the world's colour preset, or null when the atmosphere data is missing (smoke tests).</summary>
    public Segmented? PresetChoice => _preset;

    /// <summary>The ids of the colour presets offered, in the order of <see cref="PresetChoice"/>.</summary>
    public IReadOnlyList<string> PresetIds => _presetIds;

    /// <summary>The slider of a bus volume (smoke tests).</summary>
    public HSlider BusSlider(AudioBusKind bus) => _busVolumes[(int)bus];

    /// <summary>The player pressed «Готово» (or the cross, or Esc).</summary>
    public event Action? BackPressed;

    /// <summary>Shows the tab <paramref name="index"/>.</summary>
    public void ShowTab(int index)
    {
        _tab = Math.Clamp(index, 0, _pages.Length - 1);
        for (int i = 0; i < _pages.Length; i++)
        {
            _pages[i].Visible = i == _tab;
            _tabs[i].SetPressedNoSignal(i == _tab);
            _tabs[i].QueueRedraw();
        }

        _pageScroll.ScrollVertical = 0;
    }

    public override void _ExitTree() => UserSettings.UiThemeChanged -= OnExternalChange;

    public override void _EnterTree()
    {
        base._EnterTree();
        UserSettings.UiThemeChanged -= OnExternalChange;
        UserSettings.UiThemeChanged += OnExternalChange;
    }

    /// <summary>Shows the stored values (call when the window is opened; F2 can change the language meanwhile).</summary>
    public void Refresh()
    {
        _refreshing = true;
        // The style in use (a --ui-theme= run shows the one it asked for).
        int style = Math.Max(0, UiPrefs.Styles.ToList().IndexOf(UiTheme.Style));
        _uiStyle.Select(style);
        for (int i = 0; i < _styleCards.Count; i++)
        {
            _styleCards[i].Chosen = i == style;
        }

        int build = Math.Max(0, UiPrefs.BuildMenuModes.ToList().IndexOf(UserSettings.BuildMenu));
        _buildMenu.Select(build);
        for (int i = 0; i < _buildCards.Count; i++)
        {
            _buildCards[i].Chosen = i == build;
        }

        _platesForAll.ButtonPressed = UserSettings.PlatesForAll;
        _uiScale.Select(Math.Max(0, Array.IndexOf(_scaleSteps, UserSettings.UiScale)));
        ThemeScale scale = ThemeConfig.Shared.Scale;
        _uiScale.TooltipText = string.Format(CultureInfo.InvariantCulture, Tr("ui.settings.ui_scale_tooltip"), scale.AutoPercent, scale.AutoMaxHeight);
        _language.Select(Math.Max(0, Array.IndexOf(UserSettings.Languages, UserSettings.Language)));
        _volume.Value = UserSettings.MasterVolume;
        ShowVolume(_volumeValue, UserSettings.MasterVolume);
        foreach (AudioBusKind bus in Enum.GetValues<AudioBusKind>())
        {
            _busVolumes[(int)bus].Value = UserSettings.BusVolume(bus);
            ShowVolume(_busValues[(int)bus], UserSettings.BusVolume(bus));
        }

        _effects.Select((int)UserSettings.Effects);
        _cinema.Select((int)UserSettings.Cinema);
        _raidPause.ButtonPressed = UserSettings.RaidAutoPause;
        _instantText.ButtonPressed = UserSettings.InstantText;
        _trackpadZoom.ButtonPressed = UserSettings.TrackpadScrollZooms;
        _weather.ButtonPressed = UserSettings.Weather;
        _shake.Select((int)UserSettings.Shake);
        if (_preset is not null && Atmosphere.TryGetShared(out AtmosphereFile data, out _))
        {
            _preset.Select(Math.Max(0, Array.IndexOf(_presetIds, Atmosphere.UserPresetOr(data, data.DefaultPreset))));
            ShowPresetTip();
        }

        if (_capturing is null)
        {
            RefreshKeys();
        }

        _refreshing = false;
    }

    // The look of the world (ADR 0016): the quality and the colour preset.
    private void BuildGame(VBoxContainer page)
    {
        page.AddChild(MenuKit.Section("ui.settings.section.world"));
        _effects = new Segmented("Effects", EffectsKeys);
        _effects.Chosen += index => Apply(() => UserSettings.SetEffects((EffectsQuality)index));
        page.AddChild(MenuKit.Setting("ui.settings.effects", _effects, "ui.settings.effects_hint"));

        // Q22 (VIS-19): rain, thunderstorms and blizzards, only the look.
        _weather = Switch("Weather", on => UserSettings.SetWeather(on));
        page.AddChild(MenuKit.Setting("ui.fx.weather.setting", _weather, "ui.fx.weather.setting_hint"));

        // Q25 (UX-30): the camera's shake, the hold and flash of a blow and the lightning, all, softened or none.
        _shake = new Segmented("Shake", ["ui.fx.shake.full", "ui.fx.shake.soft", "ui.fx.shake.off"]);
        _shake.Chosen += index => Apply(() => UserSettings.SetShake(ShakeRules.FromInt(index)));
        page.AddChild(MenuKit.Setting("ui.fx.shake.setting", _shake, "ui.fx.shake.setting_hint"));

        // The colour of the world: the presets of data/art/atmosphere.json, kept in the user's settings (not in a save).
        if (Atmosphere.TryGetShared(out AtmosphereFile data, out _))
        {
            _presetIds = [.. data.Presets.Select(p => p.Id)];
            _preset = new Segmented("ColorPreset", [.. _presetIds.Select(id => "ui.settings.preset." + id)]);
            _preset.Chosen += index => Apply(() =>
            {
                UserSettings.SetColorPreset(_presetIds[index]);
                ShowPresetTip();
            });
            HBoxContainer row = MenuKit.Setting("ui.settings.preset", _preset);
            _presetTip = row.GetChild<Label>(row.GetChildCount() - 1);
            page.AddChild(row);
        }
    }

    // The interface style (UI v2 wave 1) and the build menu (wave 6) as cards with their pictures; the scale (ADR 0032), the plates,
    // the cinema (ADR 0019): level, the pause at a raid letter, the instant text.
    private void BuildInterface(VBoxContainer page)
    {
        page.AddChild(MenuKit.Section("ui.settings.ui_style"));
        _uiStyle = new Segmented("UiStyle", [.. UiPrefs.Styles.Select(s => "ui.settings.ui_style." + UiPrefs.Id(s))]) { Visible = false };
        _uiStyle.Chosen += index => Apply(() => UserSettings.SetUiTheme(UiPrefs.Styles[index]));
        page.AddChild(_uiStyle);
        var styles = new HBoxContainer { Name = "Styles", MouseFilter = MouseFilterEnum.Ignore };
        for (int i = 0; i < UiPrefs.Styles.Count; i++)
        {
            int index = i;
            string id = UiPrefs.Id(UiPrefs.Styles[i]);
            ChoiceCard card = PictureCard("StyleCard" + id, new StylePreview(UiPrefs.Styles[i]), "ui.settings.ui_style." + id, "ui.settings.ui_style." + id + ".desc");
            card.Pressed += () => _uiStyle.Press(index);
            _styleCards.Add(card);
            styles.AddChild(card);
        }

        styles.AddChild(Aside("ui.settings.ui_style.tip"));
        page.AddChild(styles);

        // UI v2 wave 6 (FINAL-SPEC §5.9): «Меню стройки» — the shelf at the bottom or the ring at the cursor, switched at once.
        page.AddChild(MenuKit.Gap(0, Tok.SpaceS));
        page.AddChild(MenuKit.Section("ui.settings.build_menu"));
        _buildMenu = new Segmented("BuildMenuMode", [.. UiPrefs.BuildMenuModes.Select(m => "ui.settings.build_menu." + UiPrefs.Id(m))]) { Visible = false };
        _buildMenu.Chosen += index => Apply(() => UserSettings.SetBuildMenu(UiPrefs.BuildMenuModes[index]));
        page.AddChild(_buildMenu);
        var builds = new HBoxContainer { Name = "BuildMenus", MouseFilter = MouseFilterEnum.Ignore };
        for (int i = 0; i < UiPrefs.BuildMenuModes.Count; i++)
        {
            int index = i;
            string id = UiPrefs.Id(UiPrefs.BuildMenuModes[i]);
            ChoiceCard card = PictureCard("BuildCard" + id, new BuildMenuPreview(UiPrefs.BuildMenuModes[i]), "ui.settings.build_menu." + id, "ui.settings.build_menu." + id + ".desc");
            card.Pressed += () => _buildMenu.Press(index);
            _buildCards.Add(card);
            builds.AddChild(card);
        }

        builds.AddChild(Aside("ui.settings.build_menu.tip"));
        page.AddChild(builds);

        page.AddChild(MenuKit.Gap(0, Tok.SpaceS));
        page.AddChild(MenuKit.Section("ui.settings.section.screen"));
        _uiScale = new Segmented("UiScale", [.. _scaleSteps.Select(p => p == UiScaleMath.Auto ? "ui.settings.ui_scale.auto" : string.Create(CultureInfo.InvariantCulture, $"{p} %"))]);
        _uiScale.Chosen += index => Apply(() => UserSettings.SetUiScale(_scaleSteps[index]));
        page.AddChild(MenuKit.Setting("ui.settings.ui_scale", _uiScale, "ui.settings.ui_scale_hint"));
        _cinema = new Segmented("Cinema", CinemaKeys) { TooltipText = "ui.settings.cinema_tooltip" };
        _cinema.Chosen += index => Apply(() => UserSettings.SetCinema((CinemaLevel)index));
        page.AddChild(MenuKit.Setting("ui.settings.cinema", _cinema));
        _raidPause = Switch("RaidPause", on => UserSettings.SetRaidAutoPause(on));
        page.AddChild(MenuKit.Setting("ui.settings.raid_pause", _raidPause, "ui.settings.raid_pause_hint"));
        _instantText = Switch("InstantText", on => UserSettings.SetInstantText(on));
        page.AddChild(MenuKit.Setting("ui.settings.instant_text", _instantText, "ui.settings.instant_text_hint"));
        _platesForAll = Switch("PlatesForAll", on => UserSettings.SetPlatesForAll(on));
        page.AddChild(MenuKit.Setting("ui.settings.plates_all", _platesForAll, "ui.settings.plates_all_tip"));
    }

    // The master volume and one slider per bus (ADR 0017): music, ambience, effects, interface.
    private void BuildSound(VBoxContainer page)
    {
        page.AddChild(MenuKit.Section("ui.settings.tab.sound"));
        (_volume, _volumeValue) = Slider("Volume", value => UserSettings.SetVolume(value));
        page.AddChild(MenuKit.Setting("ui.settings.volume", Row(_volume, _volumeValue)));
        foreach (AudioBusKind bus in Enum.GetValues<AudioBusKind>())
        {
            (HSlider slider, Label value) = Slider(bus + "Volume", v => UserSettings.SetBusVolume(bus, v));
            _busVolumes[(int)bus] = slider;
            _busValues[(int)bus] = value;
            page.AddChild(MenuKit.Setting(BusVolumeKeys[(int)bus], Row(slider, value)));
        }
    }

    private void BuildLanguage(VBoxContainer page)
    {
        page.AddChild(MenuKit.Section("ui.settings.tab.language"));
        _language = new Segmented("Language", _languageNames);
        _language.Chosen += index => Apply(() => UserSettings.SetLanguage(UserSettings.Languages[index]));
        page.AddChild(MenuKit.Setting("ui.settings.language", _language, "ui.settings.language_hint"));
    }

    // The trackpad (ADR 0031) and, Q20 (UX-04), every key of data/ui/keys.json by context: the army's orders take another key
    // at a press of their button and the next key; the rest are the game's own and only listed.
    private void BuildControls(VBoxContainer page)
    {
        page.AddChild(MenuKit.Section("ui.settings.tab.controls"));
        _trackpadZoom = Switch("TrackpadZoom", on => UserSettings.SetTrackpadScrollZooms(on));
        page.AddChild(MenuKit.Setting("ui.settings.trackpad_zoom", _trackpadZoom, "ui.settings.trackpad_zoom_tooltip"));
        Label keys = UiTheme.Label("ui.fx.keys.settings.hint", UiTheme.Muted);
        keys.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        page.AddChild(keys);
        _keyStatus = UiTheme.Label(string.Empty, UiTheme.Strong);
        _keyStatus.Name = "KeyStatus";
        _keyStatus.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        page.AddChild(_keyStatus);

        IReadOnlyList<Game.Gameplay.KeyBinding> bindings = Game.Gameplay.KeyTable.Defaults.Keys;
        foreach (Game.Gameplay.KeyContext context in Enum.GetValues<Game.Gameplay.KeyContext>())
        {
            page.AddChild(MenuKit.Gap(0, Tok.SpaceS));
            page.AddChild(MenuKit.Section("ui.fx.keys.settings." + context.ToString().ToLowerInvariant()));
            foreach (Game.Gameplay.KeyBinding binding in bindings.Where(b => b.Context == context))
            {
                string id = Game.Gameplay.KeyRebind.IdOf(binding);
                bool movable = Game.Gameplay.KeyRebind.CanRebind(binding);
                string hint = !movable ? "ui.fx.keys.settings.fixed"
                    : binding.When == Game.Gameplay.KeyWhen.Selection ? "ui.fx.keys.settings.when_selection"
                    : string.Empty;
                Control control;
                if (movable)
                {
                    var button = new MenuItemButton("Key_" + id.Replace('.', '_'), ButtonKind.Secondary, KeySheet.LabelOf(binding.Key)) { FocusMode = FocusModeEnum.None };
                    button.Pressed += () => StartCapture(id);
                    _keyButtons[id] = button;
                    control = button;
                }
                else
                {
                    control = new KeyCap("KeyFixed_" + id.Replace('.', '_'), KeySheet.LabelOf(binding.Key));
                }

                page.AddChild(MenuKit.Setting(KeySheet.ActionPrefix + binding.Action, control, hint));
            }
        }
    }

    /// <summary>Q20: the buttons of the keys that can move, by binding id (<see cref="Game.Gameplay.KeyRebind.IdOf"/>; smoke tests).</summary>
    public IReadOnlyDictionary<string, MenuItemButton> KeyButtons => _keyButtons;

    /// <summary>Q20: the line that tells the outcome of the last key pressed for a binding (smoke tests).</summary>
    public Label KeyStatus => _keyStatus;

    /// <summary>Q20: the binding waiting for its key, or null.</summary>
    public string? Capturing => _capturing;

    /// <summary>Q20: waits for the key of binding <paramref name="id"/> (its button says so); Esc gives up.</summary>
    public void StartCapture(string id)
    {
        CancelCapture();
        if (_keyButtons.TryGetValue(id, out MenuItemButton? button))
        {
            _capturing = id;
            button.Title = "ui.fx.keys.settings.press";
            _keyStatus.Text = string.Empty;
        }
    }

    /// <summary>
    /// Q20: gives binding <paramref name="id"/> the key <paramref name="key"/> (a table name: <c>B</c>, <c>F3</c>) when it may take
    /// it and says the outcome; returns why not, or <see cref="Game.Gameplay.RebindRefusal.None"/>.
    /// </summary>
    public Game.Gameplay.RebindRefusal Bind(string id, string key)
    {
        Game.Gameplay.KeysFile defaults = Game.Gameplay.KeyTable.Defaults;
        Game.Gameplay.RebindRefusal why = Game.Gameplay.KeyRebind.WhyNot(defaults, UserSettings.KeyOverrides, id, key, out string? holder);
        string label = KeySheet.LabelOf(key);
        _keyStatus.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _keyStatus.Text = why switch
        {
            Game.Gameplay.RebindRefusal.None => string.Format(CultureInfo.InvariantCulture, Tr("ui.fx.keys.settings.done"), label),
            Game.Gameplay.RebindRefusal.Taken => string.Format(CultureInfo.InvariantCulture, Tr("ui.fx.keys.settings.taken"), label, Tr(KeySheet.ActionPrefix + holder)),
            Game.Gameplay.RebindRefusal.Reserved => string.Format(CultureInfo.InvariantCulture, Tr("ui.fx.keys.settings.reserved"), label),
            _ => Tr("ui.fx.keys.settings.fixed"),
        };
        if (why == Game.Gameplay.RebindRefusal.None)
        {
            UserSettings.SetKeyOverrides(Game.Gameplay.KeyRebind.With(defaults, UserSettings.KeyOverrides, id, key));
        }

        _capturing = null;
        RefreshKeys();
        return why;
    }

    public override void _Input(InputEvent @event)
    {
        if (_capturing is null || !IsVisibleInTree() || @event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        GetViewport().SetInputAsHandled();
        if (key.PhysicalKeycode == Godot.Key.Escape)
        {
            CancelCapture();
            return;
        }

        Bind(_capturing, Game.Gameplay.KeyTable.NameOf(key.PhysicalKeycode));
    }

    private void CancelCapture()
    {
        _capturing = null;
        RefreshKeys();
    }

    // The buttons show the keys the game plays with now.
    private void RefreshKeys()
    {
        IReadOnlyList<Game.Gameplay.KeyBinding> defaults = Game.Gameplay.KeyTable.Defaults.Keys;
        IReadOnlyList<Game.Gameplay.KeyBinding> now = Game.Gameplay.KeyTable.Shared.Keys;
        for (int i = 0; i < defaults.Count && i < now.Count; i++)
        {
            if (_keyButtons.TryGetValue(Game.Gameplay.KeyRebind.IdOf(defaults[i]), out MenuItemButton? button))
            {
                button.Title = KeySheet.LabelOf(now[i].Key);
            }
        }
    }

    private static ChoiceCard PictureCard(string id, Control picture, string titleKey, string descKey)
    {
        var card = new ChoiceCard(id, null, titleKey, descKey) { SizeFlagsVertical = SizeFlags.ShrinkBegin };
        card.Content.AddChild(picture);
        card.Content.MoveChild(picture, 0);
        card.Content.AddChild(MenuKit.Gap(0, Tok.SpaceXs));
        card.Content.MoveChild(card.Content.GetChild(card.Content.GetChildCount() - 1), 1);
        return card;
    }

    private static Label Aside(string key)
    {
        Label text = UiTheme.Label(key, UiTheme.Muted);
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        text.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        return text;
    }

    private static HBoxContainer Row(Control a, Control b)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddChild(a);
        row.AddChild(b);
        return row;
    }

    private static void ShowVolume(Label label, float value) =>
        label.Text = string.Create(CultureInfo.InvariantCulture, $"{Mathf.RoundToInt(value * 100)} %");

    // Runs a change of the player's (not one made by Refresh).
    private void Apply(Action change)
    {
        if (!_refreshing)
        {
            change();
            Refresh();
        }
    }

    private CheckButton Switch(string id, Action<bool> set)
    {
        var box = new CheckButton { Name = id, FocusMode = FocusModeEnum.None };
        box.Toggled += on => Apply(() => set(on));
        return box;
    }

    private (HSlider Slider, Label Value) Slider(string id, Action<float> set)
    {
        var slider = new HSlider { Name = id, MinValue = 0, MaxValue = 1, Step = 0.01, CustomMinimumSize = new Vector2(Tok.Menu.PreviewWidth, 0), FocusMode = FocusModeEnum.None };
        Label value = UiTheme.Label(string.Empty, UiTheme.Strong);
        value.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        value.CustomMinimumSize = new Vector2(Tok.IconL + Tok.SpaceL, 0);
        value.HorizontalAlignment = HorizontalAlignment.Right;
        slider.ValueChanged += v =>
        {
            ShowVolume(value, (float)v);
            if (!_refreshing)
            {
                set((float)v);
            }
        };
        return (slider, value);
    }

    // «Сбросить вкладку»: the defaults of the tab shown.
    private void ResetTab()
    {
        CinemaDefaults? cinema = CinemaConfig.Shared?.Defaults;
        switch (_tab)
        {
            case 0:
                UserSettings.SetEffects(UserSettings.DefaultEffects);
                UserSettings.SetColorPreset(string.Empty);
                UserSettings.SetWeather(true);
                UserSettings.SetShake(ShakeLevel.Full);
                break;
            case 1:
                UserSettings.SetUiTheme(ThemeConfig.Shared.DefaultStyle);
                UserSettings.SetBuildMenu(BuildMenuMode.Shelf);
                UserSettings.SetUiScale(UiScaleMath.Auto);
                UserSettings.SetPlatesForAll(false);
                UserSettings.SetCinema(cinema?.Level ?? CinemaLevel.Full);
                UserSettings.SetRaidAutoPause(cinema?.RaidAutoPause ?? true);
                UserSettings.SetInstantText(cinema?.InstantText ?? false);
                break;
            case 2:
                UserSettings.SetVolume(UserSettings.DefaultVolume);
                foreach (AudioBusKind bus in Enum.GetValues<AudioBusKind>())
                {
                    UserSettings.SetBusVolume(bus, UserSettings.DefaultBusVolume(bus));
                }

                break;
            case 3:
                UserSettings.SetLanguage(UserSettings.DefaultLanguage);
                break;
            default:
                UserSettings.SetTrackpadScrollZooms(false);
                UserSettings.SetKeyOverrides(new Dictionary<string, string>());
                _capturing = null;
                _keyStatus.Text = string.Empty;
                break;
        }

        Refresh();
    }

    private void OnExternalChange()
    {
        if (!_refreshing && IsInsideTree())
        {
            Refresh();
        }
    }

    // One line beside the choice: what the chosen preset looks like.
    private void ShowPresetTip()
    {
        if (_preset is not null && _presetTip is not null && _preset.Selected >= 0)
        {
            _presetTip.Text = "ui.settings.preset." + _presetIds[_preset.Selected] + ".tip";
        }
    }
}
