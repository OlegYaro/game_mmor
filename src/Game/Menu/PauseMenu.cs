using Core.Save;
using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.Menu;

/// <summary>
/// The in-game menu (UI v2 wave 7, FINAL-SPEC §5.9 screen 14), opened with Esc or «≡» of the top bar: over the darkened game a window
/// of 480 — the pause sign, «Пауза», «Игра остановлена · Пробел продолжить», then «Продолжить игру Esc» (the main action), «Сохранить
/// игру F5», «Загрузить игру F9», «Настройки», «В главное меню», «Выйти из игры» (red, asks first) and the line of the newest save; a
/// «ПАУЗА» plate under the top bar. F5 and F9 open the window straight on saving or loading (they never save or load on their own).
/// While open it pauses the simulation and restores the previous pause state on close.
/// </summary>
public partial class PauseMenu : Control
{
    private SimulationHost? _host;
    private PanelContainer _main = null!;
    private SlotListPanel _saves = null!;
    private SettingsPanel _settings = null!;
    private Label _lastSave = null!;
    private KeyCap? _spaceKey;
    private bool _wasPaused;

    /// <summary>The player chose "to main menu".</summary>
    public event Action? ExitToMenuRequested;

    /// <summary>True while the menu is shown.</summary>
    public bool IsOpen => Visible;

    /// <summary>The window of the saves (smoke tests and review shots).</summary>
    public SlotListPanel Saves => _saves;

    /// <summary>The settings window.</summary>
    public SettingsPanel Settings => _settings;

    /// <summary>True while the pause window itself (not the saves or the settings) is shown.</summary>
    public bool OnMainPage => _main.Visible;

    public override void _Ready()
    {
        Visible = false;
        SetAnchorsPreset(LayoutPreset.FullRect);
        ProcessMode = ProcessModeEnum.Always;
        var shade = new Panel { Name = "Shade", ThemeTypeVariation = UiTheme.ScrimPanel };
        shade.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(shade);
        var plate = new PausePlate { Name = "PausePlate" };
        plate.SetAnchorsPreset(LayoutPreset.CenterTop);
        plate.GrowHorizontal = GrowDirection.Both;
        plate.OffsetTop = Tok.TopBarHeight + Tok.SpaceM;
        AddChild(plate);

        _main = new PanelContainer { Name = "PauseWindow", ThemeTypeVariation = UiTheme.WindowPanel, CustomMinimumSize = new Vector2(Tok.Menu.Pause, 0) };
        _main.SetAnchorsPreset(LayoutPreset.Center);
        _main.GrowHorizontal = GrowDirection.Both;
        _main.GrowVertical = GrowDirection.Both;
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var icon = new MenuIcon("state_pause", Tok.IconL) { SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        column.AddChild(icon);
        column.AddChild(UiTheme.Label("ui.pause.title", UiTheme.Heading, HorizontalAlignment.Center));
        var sub = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        sub.AddChild(UiTheme.Label("ui.pause.stopped", UiTheme.Muted));
        _spaceKey = new KeyCap("PauseSpaceKey", Tr("ui.pause.space_key")) { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        sub.AddChild(_spaceKey);
        sub.AddChild(UiTheme.Label("ui.pause.resume_hint", UiTheme.Muted));
        column.AddChild(sub);
        column.AddChild(MenuKit.Gap(0, Tok.SpaceXs));

        // One Primary (resume); leaving the game is Danger and asks first (В13).
        column.AddChild(Button("PauseResume", ButtonKind.Primary, "ui.pause.resume", "state_enter", "Esc", Close));
        column.AddChild(Button("PauseSave", ButtonKind.Secondary, "ui.pause.save", "state_check", "F5", () => ShowSaves(SlotListMode.Save)));
        column.AddChild(Button("PauseLoad", ButtonKind.Secondary, "ui.pause.load", "win_chronicle", "F9", () => ShowSaves(SlotListMode.Load)));
        column.AddChild(Button("PauseSettings", ButtonKind.Secondary, "ui.pause.settings", "ui_gear", null, ShowSettings));
        column.AddChild(Button("PauseToMenu", ButtonKind.Secondary, "ui.pause.to_menu", "state_home", null, () =>
        {
            Close();
            ExitToMenuRequested?.Invoke();
        }));
        column.AddChild(new HSeparator());
        column.AddChild(Button("PauseQuit", ButtonKind.Danger, "ui.pause.quit", null, null, () => UiKit.Ask(this, "ui.pause.quit_confirm", () => GetTree().Quit())));
        var last = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        last.AddChild(new MenuIcon("state_clock", Tok.IconS));
        _lastSave = UiTheme.Label(string.Empty, UiTheme.Muted);
        _lastSave.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        last.AddChild(_lastSave);
        column.AddChild(last);
        _main.AddChild(column);
        AddChild(_main);

        _saves = new SlotListPanel(SlotListMode.Save) { Visible = false };
        _saves.SlotChosen += OnSlotChosen;
        _saves.BackPressed += ShowMain;
        AddChild(_saves);
        _settings = new SettingsPanel { Visible = false };
        _settings.BackPressed += ShowMain;
        AddChild(_settings);
        ShowMain();
    }

    /// <summary>Connects the menu to the host it saves and loads through.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        _saves.Bind(host);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && _spaceKey is not null)
        {
            _spaceKey.Key = Tr("ui.pause.space_key");
            ShowLastSave();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        // A hidden menu still gets the unhandled keys: closed, it answers only Esc (open) and F5 / F9, never Space (the host's pause)
        // nor Enter (the saves page it was closed on would load its slot again).
        switch (key.Keycode)
        {
            case Key.Escape when !Visible:
                Open();
                break;
            case Key.Escape when _main.Visible:
            case Key.Space when Visible && _main.Visible:
                Close();
                break;
            case Key.Escape:
                ShowMain();
                break;
            case Key.Enter or Key.KpEnter when Visible && _saves.Visible:
                _saves.Confirm();
                break;
            // F5 / F9 open the saves on top of the game, not over another window that holds the input (a letter, the outcome card).
            case Key.F5 when Visible || _host is { InputBlocked: false }:
                OpenSaves(SlotListMode.Save);
                break;
            case Key.F9 when Visible || _host is { InputBlocked: false }:
                OpenSaves(SlotListMode.Load);
                break;
            default:
                return;
        }

        GetViewport().SetInputAsHandled();
    }

    /// <summary>Opens the menu and pauses the game.</summary>
    public void Open()
    {
        if (Visible || _host is not { IsRunning: true })
        {
            return;
        }

        _wasPaused = _host.Scheduler.IsPaused;
        _host.Scheduler.IsPaused = true;
        _host.InputBlocked = true;
        ShowMain();
        Visible = true;
    }

    /// <summary>Opens the menu on its load page (wave 5b: «load a save» on the card of a lost party).</summary>
    public void OpenLoad() => OpenSaves(SlotListMode.Load);

    /// <summary>Opens the menu straight on the saves window in <paramref name="mode"/> (F5, F9).</summary>
    public void OpenSaves(SlotListMode mode)
    {
        Open();
        if (Visible)
        {
            ShowSaves(mode);
        }
    }

    /// <summary>Closes the menu and restores the pause state from before it opened.</summary>
    public void Close()
    {
        if (!Visible)
        {
            return;
        }

        Visible = false;
        if (_host is not null)
        {
            _host.InputBlocked = false;
            _host.Scheduler.IsPaused = _wasPaused;
        }
    }

    private static MenuItemButton Button(string id, ButtonKind kind, string key, string? icon, string? cap, Action onPressed)
    {
        var button = new MenuItemButton(id, kind, key, icon, cap);
        button.Pressed += onPressed;
        return button;
    }

    private void ShowMain()
    {
        _main.Visible = true;
        _saves.Visible = false;
        _settings.Visible = false;
        ShowLastSave();
    }

    private void ShowSaves(SlotListMode mode)
    {
        _main.Visible = false;
        _settings.Visible = false;
        if (_host is not null)
        {
            _saves.Bind(_host);
        }

        _saves.SetMode(mode);
        _saves.Visible = true;
    }

    private void ShowSettings()
    {
        _main.Visible = false;
        _saves.Visible = false;
        _settings.Refresh();
        _settings.Visible = true;
    }

    // «Последнее сохранение: Автосохранение 1 · день 23, 14:05», or that there is none yet.
    private void ShowLastSave()
    {
        if (_host is not { IsInitialized: true } host || _lastSave is null)
        {
            return;
        }

        SaveSlotEntry? newest = SaveSlots.FindNewest(host.Slots.List());
        _lastSave.Text = newest?.Info is { } info
            ? BuildingText.Format(this, "ui.pause.last_save", SaveText.Name(this, newest.Id), SaveText.When(this, info, host.Simulation.Calendar))
            : Tr("ui.pause.no_save");
    }

    private void OnSlotChosen(SaveSlotId id)
    {
        if (_saves.Mode == SlotListMode.Save)
        {
            string? error = _host?.SaveToSlot(id);
            _host?.ShowToast(error ?? "ui.toast.saved");
            _saves.Refresh();
            return;
        }

        string? loadError = _host?.LoadSlot(id);
        if (loadError is not null)
        {
            _host?.ShowToast(loadError);
            return;
        }

        // The menu goes on its main page: the next Esc opens it there, and the saves page holds no slot ready for Enter.
        ShowMain();
        Visible = false;
        _host!.InputBlocked = false;
    }
}

/// <summary>
/// The «ПАУЗА» plate under the top bar while the pause menu is open (FINAL-SPEC §5.9 screen 14): a pill in the HUD's accent with the
/// pause sign and the word in small capitals, drawn from the HUD tokens.
/// </summary>
public partial class PausePlate : Control
{
    public PausePlate()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(Tok.Menu.Pause / 4, Tok.ButtonCompactHeight);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged)
        {
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        var box = new Rect2(Vector2.Zero, Size);
        HudDraw.Pill(this, box, HudDraw.Hud.AccentLight, HudDraw.Hud.BadgeRing, 1);
        Font? font = UiTheme.FontOf(Tok.Label);
        string word = Tr("ui.pause.plate").ToUpperInvariant();
        float text = HudDraw.Width(font, Tok.Label.Size, word);
        float bars = Tok.SpaceS + Tok.SpaceXs;
        float left = (Size.X - (bars + Tok.SpaceS + text)) / 2;
        float h = Tok.SpaceM;
        float top = (Size.Y - h) / 2;
        DrawRect(new Rect2(left, top, Tok.SpaceXs - 1, h), HudDraw.Hud.AccentInk);
        DrawRect(new Rect2(left + Tok.SpaceS - 1, top, Tok.SpaceXs - 1, h), HudDraw.Hud.AccentInk);
        HudDraw.Text(this, font, Tok.Label.Size, word, left + bars + Tok.SpaceXs, Size.Y / 2, HudDraw.Hud.AccentInk);
    }
}
