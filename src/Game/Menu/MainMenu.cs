using System.Globalization;
using Core;
using Core.Save;
using Core.Sim;
using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Godot;
using Calendar = Core.Sim.Calendar;

namespace Game.Menu;

/// <summary>
/// The main menu (UI v2 wave 7, FINAL-SPEC §5.9 screen 10) over the living world of <see cref="MenuBackdrop"/> (ADR 0019), darker on
/// the left: a column of 480 at x 120 — the emblem, «Летопись рода» (working title), the chronicler's line; «Продолжить Enter» (the
/// newest readable save, with its day and difficulty), «Новая игра N», «Загрузить L», «Настройки O», «Титры»; «Выход» in red; the
/// build line — and, at the bottom right, the card of the newest save. New game, the saves, the settings and the credits open as
/// windows over the world (the column steps aside). One main action: «Продолжить» while a save exists, else «Новая игра». It only
/// raises events; <c>Main</c> starts games and quits.
/// </summary>
public partial class MainMenu : Control
{
    private SimulationHost? _host;
    private SaveSlots? _slots;
    private Control _column = null!;
    private PanelContainer _lastSave = null!;
    private NewGamePanel _newGame = null!;
    private SlotListPanel _load = null!;
    private SettingsPanel _settings = null!;
    private CreditsPanel _credits = null!;
    private Label _busy = null!;
    private MenuItemButton _continue = null!;
    private MenuItemButton _newPrimary = null!;
    private MenuItemButton _newPlain = null!;
    private MenuItemButton _loadButton = null!;
    private VBoxContainer _buttons = null!;
    private Label _lastName = null!;
    private Label _lastWhen = null!;
    private Label _lastWorld = null!;
    private Label _lastWritten = null!;
    private MenuIcon _lastIcon = null!;
    private Control[] _windows = null!;
    private bool _busyNow;

    /// <summary>The player started a new game from the form.</summary>
    public event Action<NewGameOptions, PartyChoice>? NewGameRequested;

    /// <summary>The player asked to load a slot (Continue picks the newest one).</summary>
    public event Action<SaveSlotId>? LoadRequested;

    /// <summary>The player chose Quit.</summary>
    public event Action? QuitRequested;

    /// <summary>The window open over the menu, or null on the main page (smoke tests and review shots).</summary>
    public Control? OpenWindow => _windows?.FirstOrDefault(w => w.Visible);

    /// <summary>The new game window.</summary>
    public NewGamePanel NewGame => _newGame;

    /// <summary>The saves window.</summary>
    public SlotListPanel Saves => _load;

    /// <summary>The settings window.</summary>
    public SettingsPanel Settings => _settings;

    /// <summary>The credits window.</summary>
    public CreditsPanel Credits => _credits;

    /// <summary>The «Продолжить» button (visible while a save exists).</summary>
    public MenuItemButton ContinueButton => _continue;

    /// <summary>The card of the newest save (visible while one can be read).</summary>
    public Control LastSaveCard => _lastSave;

    // The slots shown: the review shots' own directory, else the host's.
    private SaveSlots? Slots => _slots ?? (_host is { IsInitialized: true } host ? host.Slots : null);

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);

        // Behind the menu the living world (MenuBackdrop, ADR 0019) shows through the menu's scrim — dark on the left where the column
        // stands, lighter to the right (FINAL-SPEC §4.3 --m-scrim) — and a vignette; without it they are the plain dark backdrop.
        AddChild(Backdrop(Scrim()));
        AddChild(Backdrop(Vignette()));

        _column = BuildColumn();
        AddChild(_column);
        _lastSave = BuildLastSave();
        AddChild(_lastSave);

        _newGame = new NewGamePanel();
        _newGame.StartRequested += (options, party) => NewGameRequested?.Invoke(options, party);
        _newGame.BackPressed += () => ShowWindow(null);
        _load = new SlotListPanel(SlotListMode.Load);
        _load.SlotChosen += id => LoadRequested?.Invoke(id);
        _load.BackPressed += () => ShowWindow(null);
        _settings = new SettingsPanel();
        _settings.BackPressed += () => ShowWindow(null);
        _credits = new CreditsPanel();
        _credits.BackPressed += () => ShowWindow(null);
        _windows = [_newGame, _load, _settings, _credits];
        foreach (Control window in _windows)
        {
            window.Visible = false;
            AddChild(window);
        }

        ShowWindow(null);
        if (_host is not null)
        {
            Bind(_host);
        }
    }

    /// <summary>Connects the menu to the host whose slots it shows.</summary>
    public void Bind(SimulationHost host) => Bind(host, null);

    /// <summary>Connects the menu to the host and shows the slots of <paramref name="slots"/> (review shots), else the host's.</summary>
    public void Bind(SimulationHost host, SaveSlots? slots)
    {
        ArgumentNullException.ThrowIfNull(host);
        _host = host;
        _slots = slots;
        if (_load is not null && host.IsInitialized)
        {
            _load.Bind(Slots!, new Calendar(host.Content.Time), canSave: false);
            RefreshContinue();
        }

        if (_newGame is not null && host.IsInitialized)
        {
            _newGame.SetParty(host.Content.Chief); // wave 5b: the goals and modes of the content
        }
    }

    /// <summary>Shows or hides the "generating" line and blocks the buttons while a game is being made.</summary>
    public void SetBusy(bool busy)
    {
        _busyNow = busy;
        _busy.Visible = busy;
        foreach (Node child in _buttons.GetChildren())
        {
            if (child is Button button)
            {
                button.Disabled = busy;
            }
        }

        ShowWindow(null);
        if (!busy)
        {
            RefreshContinue();
        }
    }

    /// <summary>Opens <paramref name="window"/> over the menu (null: back to the column).</summary>
    public void ShowWindow(Control? window)
    {
        foreach (Control candidate in _windows)
        {
            candidate.Visible = candidate == window;
        }

        _column.Visible = window is null;
        if (window == _load)
        {
            _load.Refresh();
        }
        else if (window == _settings)
        {
            _settings.Refresh();
        }
        else if (window == _credits)
        {
            _credits.Refresh();
        }
        else if (window == _newGame)
        {
            _newGame.FocusSeed();
        }

        RefreshContinue();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_busyNow || !IsVisibleInTree() || @event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        Control? open = OpenWindow;
        bool enter = key.Keycode is Key.Enter or Key.KpEnter;
        if (open is not null)
        {
            if (key.Keycode == Key.Escape)
            {
                ShowWindow(null);
            }
            else if (enter && open == _newGame)
            {
                _newGame.Start();
            }
            else if (enter && open == _load)
            {
                _load.Confirm();
            }
            else
            {
                return;
            }
        }
        else if (enter)
        {
            if (_continue.Visible)
            {
                OnContinue();
            }
            else
            {
                ShowWindow(_newGame);
            }
        }
        else if (key.PhysicalKeycode == Key.N)
        {
            ShowWindow(_newGame);
        }
        else if (key.PhysicalKeycode == Key.L && _loadButton.Visible)
        {
            ShowWindow(_load);
        }
        else if (key.PhysicalKeycode == Key.O)
        {
            ShowWindow(_settings);
        }
        else
        {
            return;
        }

        GetViewport().SetInputAsHandled();
    }

    // The column: the emblem and the name, the buttons, the build line.
    private Control BuildColumn()
    {
        var panel = new PanelContainer { Name = "Column", ThemeTypeVariation = UiTheme.WindowPanel };
        panel.AnchorTop = 0;
        panel.AnchorBottom = 1;
        panel.OffsetLeft = Tok.Menu.ColumnLeft;
        panel.OffsetRight = Tok.Menu.ColumnLeft + Tok.Menu.Column;
        panel.OffsetTop = 0;
        panel.OffsetBottom = 0;
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddChild(MenuKit.Gap(0, Tok.Menu.ColumnTop - Tok.SpaceXxl));
        column.AddChild(new MenuIcon("win_hero", Tok.IconL * 2) { SizeFlagsHorizontal = SizeFlags.ShrinkCenter });
        var title = new TokenLabel("ui.menu.game_title", () => Tok.Logo, () => Tok.TextTitle)
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        column.AddChild(title);
        Label working = UiTheme.Label("ui.menu.working_title", UiTheme.CapsLabel, HorizontalAlignment.Center);
        working.Uppercase = true;
        column.AddChild(working);
        var tagline = new TokenLabel("ui.menu.tagline", () => Tok.Letter, () => Tok.TextMuted)
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        column.AddChild(tagline);
        column.AddChild(MenuKit.Gap(0, Tok.SpaceL));

        _buttons = new VBoxContainer { Name = "Buttons", MouseFilter = MouseFilterEnum.Ignore };
        _continue = Button("MenuContinue", ButtonKind.Primary, "ui.menu.continue", "state_enter", "Enter", OnContinue, tall: true);
        _newPrimary = Button("MenuNewGame", ButtonKind.Primary, "ui.menu.new_game", "order_follow", "N", () => ShowWindow(_newGame));
        _newPlain = Button("MenuNewGameMore", ButtonKind.Secondary, "ui.menu.new_game", "order_follow", "N", () => ShowWindow(_newGame));
        _loadButton = Button("MenuLoad", ButtonKind.Secondary, "ui.menu.load", "win_chronicle", "L", () => ShowWindow(_load));
        _continue.Visible = _loadButton.Visible = _newPlain.Visible = false; // until a save is found
        _buttons.AddChild(_continue);
        _buttons.AddChild(_newPrimary);
        _buttons.AddChild(_newPlain);
        _buttons.AddChild(_loadButton);
        _buttons.AddChild(Button("MenuSettings", ButtonKind.Secondary, "ui.menu.settings", "ui_gear", "O", () => ShowWindow(_settings)));
        _buttons.AddChild(Button("MenuCredits", ButtonKind.Secondary, "ui.menu.credits", "order_rally", null, () => ShowWindow(_credits)));
        _buttons.AddChild(new HSeparator());
        _buttons.AddChild(Button("MenuQuit", ButtonKind.Danger, "ui.menu.quit", null, null, () => QuitRequested?.Invoke()));
        column.AddChild(MenuKit.Pad(_buttons, Tok.SpaceXl, 0));
        _busy = UiTheme.Label("ui.newgame.generating", UiTheme.Title, HorizontalAlignment.Center);
        _busy.Visible = false;
        column.AddChild(_busy);
        column.AddChild(MenuKit.Fill());
        Label build = UiTheme.Label(BuildLine(), UiTheme.Muted, HorizontalAlignment.Center);
        build.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        build.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        build.Name = "BuildLine";
        column.AddChild(build);
        panel.AddChild(column);
        return panel;
    }

    // «Сборка разработки · Core 1.0.0 · Godot 4.7.2»: what this build really is.
    private string BuildLine()
    {
        Godot.Collections.Dictionary info = Engine.GetVersionInfo();
        string godot = string.Create(CultureInfo.InvariantCulture, $"{info["major"].AsInt32()}.{info["minor"].AsInt32()}.{info["patch"].AsInt32()}");
        return string.Format(CultureInfo.InvariantCulture, Tr(OS.IsDebugBuild() ? "ui.menu.build_dev" : "ui.menu.build_release"), CoreInfo.Version.ToString(), godot);
    }

    // The card of the newest save, at the bottom right (64 from the edges).
    private PanelContainer BuildLastSave()
    {
        var card = new PanelContainer { Name = "LastSave", ThemeTypeVariation = UiTheme.WindowPanel, CustomMinimumSize = new Vector2(Tok.Menu.LastSave, 0) };
        card.SetAnchorsPreset(LayoutPreset.BottomRight);
        card.GrowHorizontal = GrowDirection.Begin;
        card.GrowVertical = GrowDirection.Begin;
        card.OffsetLeft = card.OffsetRight = -Tok.SpaceXxl * 2;
        card.OffsetTop = card.OffsetBottom = -Tok.SpaceXxl * 2;
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddChild(MenuKit.Section("ui.menu.last_save"));
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var well = new PanelContainer { ThemeTypeVariation = UiTheme.InsetPanel, MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkBegin };
        _lastIcon = new MenuIcon("state_clock", Tok.IconL);
        well.AddChild(_lastIcon);
        row.AddChild(well);
        var words = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _lastName = Line(UiTheme.Strong);
        _lastWhen = Line(UiTheme.Muted);
        _lastWorld = Line(UiTheme.Muted);
        _lastWritten = Line(UiTheme.Muted);
        words.AddChild(_lastName);
        words.AddChild(_lastWhen);
        words.AddChild(_lastWorld);
        words.AddChild(_lastWritten);
        row.AddChild(words);
        column.AddChild(row);
        card.AddChild(column);
        return card;
    }

    private static Label Line(string variation)
    {
        Label label = UiTheme.Label(string.Empty, variation);
        label.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        return label;
    }

    private static TextureRect Backdrop(Texture2D texture)
    {
        var rect = new TextureRect
        {
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        rect.SetAnchorsPreset(LayoutPreset.FullRect);
        return rect;
    }

    // The menu's scrim: the style's darkening, heavy on the left (.78) and light on the right (.28).
    private static GradientTexture2D Scrim()
    {
        var gradient = new Gradient();
        gradient.SetColor(0, Tok.Scrim with { A = 0.78f });
        gradient.SetColor(1, Tok.Scrim with { A = 0.28f });
        return new GradientTexture2D { Gradient = gradient, FillFrom = Vector2.Zero, FillTo = new Vector2(1, 0), Width = 256, Height = 4 };
    }

    // A radial darkening: clear in the middle, dark at the edges.
    private static GradientTexture2D Vignette()
    {
        var gradient = new Gradient();
        gradient.SetColor(0, Tok.Scrim with { A = 0 });
        gradient.SetColor(1, Tok.Scrim with { A = 0.6f });
        return new GradientTexture2D
        {
            Gradient = gradient,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(1.05f, 1.05f),
            Width = 128,
            Height = 128,
        };
    }

    private static MenuItemButton Button(string id, ButtonKind kind, string key, string? icon, string? cap, Action onPressed, bool tall = false)
    {
        var button = new MenuItemButton(id, kind, key, icon, cap, tall);
        button.Pressed += onPressed;
        return button;
    }

    // «Продолжить» (with the day of the newest save), «Загрузить» and the card of the newest save exist only while a save does; one of
    // the «Новая игра» buttons is the main one.
    private void RefreshContinue()
    {
        if (_continue is null || _host is not { IsInitialized: true } || Slots is not { } directory)
        {
            if (_lastSave is not null)
            {
                _lastSave.Visible = false;
            }

            return;
        }

        IReadOnlyList<SaveSlotEntry> slots = directory.List();
        SaveSlotEntry? newest = SaveSlots.FindNewest(slots);
        bool saves = newest is not null;
        _continue.Visible = saves;
        _loadButton.Visible = slots.Count > 0;
        _newPlain.Visible = saves;
        _newPrimary.Visible = !saves;
        _lastSave.Visible = saves && newest!.Info is not null && OpenWindow is null;
        if (newest?.Info is not { } info)
        {
            _continue.Sub = string.Empty;
            return;
        }

        _continue.Sub = string.Format(CultureInfo.InvariantCulture, Tr("ui.menu.continue_info"), info.Day + 1, Tr("ui.difficulty." + DifficultyNames.ToName(info.Difficulty)));
        var calendar = new Calendar(_host.Content.Time);
        _lastIcon.Id = SaveText.Icon(newest.Id, newest);
        _lastName.Text = SaveText.Name(this, newest.Id);
        _lastWhen.Text = SaveText.When(this, info, calendar) + " · " + Tr("ui.difficulty." + DifficultyNames.ToName(info.Difficulty));
        _lastWorld.Text = SaveText.Size(info) + " · " + BuildingText.Format(this, "ui.saves.seed", info.Seed);
        _lastWritten.Text = BuildingText.Format(this, "ui.saves.written", SaveText.Written(newest));
    }

    private void OnContinue()
    {
        if (Slots is not { } directory)
        {
            return;
        }

        SaveSlotEntry? newest = SaveSlots.FindNewest(directory.List());
        if (newest is not null)
        {
            LoadRequested?.Invoke(newest.Id);
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && _column is not null)
        {
            if (_column.FindChild("BuildLine", recursive: true, owned: false) is Label build)
            {
                build.Text = BuildLine();
            }

            RefreshContinue();
        }
    }
}
