using Core.Save;
using Core.Sim;
using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.Menu;

/// <summary>
/// Main menu: New Game (form), Continue (newest readable save), Load (slot list), Settings, Credits, Quit, under the title and
/// the chronicler's line, over the living world of <see cref="MenuBackdrop"/> seen through a vignette (ADR 0019). It only raises
/// events; <c>Main</c> starts games and quits.
/// </summary>
public partial class MainMenu : Control
{
    private SimulationHost? _host;
    private VBoxContainer _mainPage = null!;
    private NewGamePanel _newGame = null!;
    private SlotListPanel _load = null!;
    private SettingsPanel _settings = null!;
    private CreditsPanel _credits = null!;
    private Label _busy = null!;
    private KitButton _continue = null!;
    private KitButton _newPrimary = null!;
    private KitButton _newPlain = null!;
    private KitButton _loadButton = null!;
    private Label _continueInfo = null!;
    private readonly Dictionary<Control, CenterContainer> _wrappers = [];
    private Control[] _pages = null!;

    /// <summary>The player started a new game from the form.</summary>
    public event Action<NewGameOptions, PartyChoice>? NewGameRequested;

    /// <summary>The player asked to load a slot (Continue picks the newest one).</summary>
    public event Action<SaveSlotId>? LoadRequested;

    /// <summary>The player chose Quit.</summary>
    public event Action? QuitRequested;

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        // Behind the menu the living world (MenuBackdrop, ADR 0019) shows through a dark vignette; without it the vignette is
        // the plain dark backdrop it always was.
        var backdrop = new TextureRect
        {
            Texture = Vignette(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        backdrop.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        _mainPage = UiKit.Column(12);
        Label title = UiKit.Label("ui.menu.title", 36, HorizontalAlignment.Center);
        title.ThemeTypeVariation = UiTheme.Heading;
        _mainPage.AddChild(title);
        Label tagline = UiTheme.Label("ui.menu.tagline", UiTheme.Muted, HorizontalAlignment.Center);
        tagline.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _mainPage.AddChild(tagline);
        _mainPage.AddChild(new HSeparator());
        // One Primary at a time (В13): «Продолжить» while a save exists, else «Новая игра»; «Загрузить» only with saves; the exit is Danger.
        _continue = Button("MenuContinue", ButtonKind.Primary, "ui.menu.continue", OnContinue);
        _mainPage.AddChild(_continue);
        _continueInfo = UiTheme.Label(string.Empty, UiTheme.Muted, HorizontalAlignment.Center);
        _mainPage.AddChild(_continueInfo);
        _newPrimary = Button("MenuNewGame", ButtonKind.Primary, "ui.menu.new_game", () => ShowPage(_newGame));
        _newPlain = Button("MenuNewGameMore", ButtonKind.Secondary, "ui.menu.new_game", () => ShowPage(_newGame));
        _loadButton = Button("MenuLoad", ButtonKind.Secondary, "ui.menu.load", () => ShowPage(_load));
        _continue.Visible = _loadButton.Visible = _newPlain.Visible = _continueInfo.Visible = false; // until a save is found
        _mainPage.AddChild(_newPrimary);
        _mainPage.AddChild(_newPlain);
        _mainPage.AddChild(_loadButton);
        _mainPage.AddChild(Button("MenuSettings", ButtonKind.Secondary, "ui.menu.settings", () => ShowPage(_settings)));
        _mainPage.AddChild(Button("MenuCredits", ButtonKind.Secondary, "ui.menu.credits", () => ShowPage(_credits)));
        _mainPage.AddChild(new HSeparator());
        _mainPage.AddChild(Button("MenuQuit", ButtonKind.Danger, "ui.menu.quit", () => QuitRequested?.Invoke()));
        _busy = UiKit.Label("ui.newgame.generating", 20, HorizontalAlignment.Center);
        _busy.Visible = false;
        _mainPage.AddChild(_busy);

        _newGame = new NewGamePanel();
        _newGame.StartRequested += (options, party) => NewGameRequested?.Invoke(options, party);
        _newGame.BackPressed += () => ShowPage(_mainPage);
        _load = new SlotListPanel(SlotListMode.Load);
        _load.SlotChosen += id => LoadRequested?.Invoke(id);
        _load.BackPressed += () => ShowPage(_mainPage);
        _settings = new SettingsPanel();
        _settings.BackPressed += () => ShowPage(_mainPage);
        _credits = new CreditsPanel();
        _credits.BackPressed += () => ShowPage(_mainPage);

        _pages = [_mainPage, _newGame, _load, _settings, _credits];
        foreach (Control page in _pages)
        {
            CenterContainer wrapper = UiKit.CenteredPanel(page);
            _wrappers[page] = wrapper;
            AddChild(wrapper);
        }

        ShowPage(_mainPage);
        if (_host is not null)
        {
            Bind(_host);
        }
    }

    /// <summary>Connects the menu to the host whose slots it shows.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        if (_load is not null)
        {
            _load.Bind(host);
            RefreshContinue();
        }

        if (_newGame is not null && host.IsInitialized)
        {
            _newGame.SetParty(host.Content.Chief); // wave 5b: the goals and modes of the content
        }
    }

    /// <summary>Shows or hides the "generating" text and blocks the buttons while a game is being created.</summary>
    public void SetBusy(bool busy)
    {
        _busy.Visible = busy;
        foreach (Control page in _pages)
        {
            _wrappers[page].Visible = !busy || page == _mainPage;
        }

        foreach (Node child in _mainPage.GetChildren())
        {
            if (child is Button button)
            {
                button.Disabled = busy;
            }
        }

        if (!busy)
        {
            ShowPage(_mainPage);
            RefreshContinue();
        }
    }

    private void ShowPage(Control page)
    {
        foreach (Control candidate in _pages)
        {
            _wrappers[candidate].Visible = candidate == page;
        }

        if (page == _load)
        {
            _load.Refresh();
        }
        else if (page == _settings)
        {
            _settings.Refresh();
        }
        else if (page == _credits)
        {
            _credits.Refresh();
        }
        else if (page == _newGame)
        {
            _newGame.FocusSeed();
        }
        else
        {
            RefreshContinue();
        }
    }

    // A radial darkening: clear in the middle where the menu stands on the world, dark at the edges.
    private static GradientTexture2D Vignette()
    {
        var gradient = new Gradient();
        gradient.SetColor(0, Tok.SurfaceInset with { A = 0.25f });
        gradient.SetColor(1, Tok.SurfaceInset with { A = 0.85f });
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

    private static KitButton Button(string id, ButtonKind kind, string key, Action onPressed)
    {
        var button = new KitButton(id, kind, key);
        button.Pressed += onPressed;
        return button;
    }

    // «Продолжить» (with the day of the newest save) and «Загрузить» exist only while a save does; one of the «Новая игра» buttons is Primary.
    private void RefreshContinue()
    {
        if (_continue is null || _host is not { IsInitialized: true })
        {
            return;
        }

        SaveSlotEntry? newest = SaveSlots.FindNewest(_host.Slots.List());
        bool saves = newest is not null;
        _continue.Visible = saves;
        _loadButton.Visible = saves;
        _newPlain.Visible = saves;
        _newPrimary.Visible = !saves;
        _continueInfo.Visible = saves && newest!.Info is not null;
        if (newest?.Info is { } info)
        {
            _continueInfo.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture, Tr("ui.menu.continue_info"), info.Day + 1,
                Tr("ui.difficulty." + DifficultyNames.ToName(info.Difficulty)));
        }
    }

    private void OnContinue()
    {
        if (_host is null)
        {
            return;
        }

        SaveSlotEntry? newest = SaveSlots.FindNewest(_host.Slots.List());
        if (newest is not null)
        {
            LoadRequested?.Invoke(newest.Id);
        }
    }
}
