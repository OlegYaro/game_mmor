using System.Globalization;
using Core.Save;
using Core.Sim;
using Game.Gameplay;
using Game.Menu;
using Game.Sim;
using Game.Sound;
using Game.Ui;
using Game.Ui.Kit;
using Game.World;
using Godot;

namespace Game.Smoke;

/// <summary>
/// The entry flow of UI v2 wave 7 (FINAL-SPEC §5.9 screens 10–16): the main menu with saves offers «Продолжить» and the card of the newest
/// save, its keys open the windows (N new game, L saves, O settings; Esc back; Enter loads the chosen save), the new game cards choose; the
/// pause menu's F5 and F9 open its saves window on saving and loading; the credits list every credited work (the fonts of the styles
/// included); the loading screen walks its steps and has the locale's tips. Then readability, as for the Kit windows: every menu window on
/// every tab, in both styles, in Russian and English, on the canvases of 1280×720 and 2560×1440 — no cut text, nothing out of its window
/// sideways, the window inside its canvas. Returns null when everything passed, otherwise the reason.
/// </summary>
public static class MenuSmoke
{
    private const int MapSize = 64;
    private const string Folder = "user://smoke_menu";
    private const float Slack = 1.5f;

    private static readonly (string Name, int Width, int Height, int Percent)[] _screens = [("1280x720", 1920, 1080, 125), ("2560x1440", 1920, 1080, 100)];

    /// <summary>Runs the checks with nodes parented under <paramref name="owner"/> (freed before returning).</summary>
    public static string? Check(Node owner, ulong seed)
    {
        string dir = ProjectSettings.GlobalizePath(Folder);
        if (System.IO.Directory.Exists(dir))
        {
            System.IO.Directory.Delete(dir, recursive: true);
        }

        var host = new SimulationHost();
        owner.AddChild(host);
        host.SetProcess(false);
        host.SetProcessUnhandledInput(false);
        var layer = new CanvasLayer();
        owner.AddChild(layer);
        GameRoot? root = null;
        string previous = TranslationServer.GetLocale();
        try
        {
            if (!host.Initialize(dir))
            {
                return "menu: host did not initialize";
            }

            if (host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Hard)) is { } error)
            {
                return "menu: new game did not start " + error;
            }

            host.Simulation.Step(3);
            if (host.SaveToSlot(new SaveSlotId(SaveSlotKind.Manual, 2)) is not null || !host.Slots.Autosave(host.Simulation).Succeeded)
            {
                return "menu: the saves were not written";
            }

            UiRoot ui = UiRoot.Attach(layer);
            ui.Size = new Vector2(1920, 1080);
            root = GD.Load<PackedScene>("res://Gameplay/GameRoot.tscn").Instantiate<GameRoot>();
            owner.AddChild(root);
            root.Bind(host);
            return CheckMainMenu(ui, host) ?? CheckPause(root, host) ?? CheckWeather(root) ?? CheckShake(root) ?? CheckCredits(ui) ?? CheckLoading(ui) ?? Readability(ui, host, root);
        }
        finally
        {
            TranslationServer.SetLocale(previous);
            owner.GetTree().Root.PropagateNotification((int)Node.NotificationTranslationChanged);
            root?.QueueFree();
            layer.QueueFree();
            host.QueueFree();
            if (System.IO.Directory.Exists(dir))
            {
                System.IO.Directory.Delete(dir, recursive: true);
            }
        }
    }

    private static string? CheckMainMenu(UiRoot ui, SimulationHost host)
    {
        MainMenu menu = GD.Load<PackedScene>("res://Menu/MainMenu.tscn").Instantiate<MainMenu>();
        ui.AddChild(menu);
        try
        {
            menu.Bind(host);
            if (!menu.ContinueButton.Visible || !menu.LastSaveCard.Visible || menu.ContinueButton.Sub.Length == 0)
            {
                return "menu: with saves the menu shows no «Продолжить» with its day or no card of the newest save";
            }

            SaveSlotId? loaded = null;
            menu.LoadRequested += id => loaded = id;
            Press(menu, Key.N);
            if (menu.OpenWindow != menu.NewGame)
            {
                return "menu: N did not open the new game window";
            }

            menu.NewGame.DifficultyCards[0].Press();
            menu.NewGame.SizeCards[0].Press();
            // Step 2 wave 2.5: no goal to choose (one arc); the mode starts on the default.
            if (menu.NewGame.ChosenDifficulty != Difficulty.Peaceful || menu.NewGame.ChosenSize != NewGamePanel.MenuSizes[0] || menu.NewGame.ChosenMode != PartyChoice.DefaultMode)
            {
                return "menu: the new game cards do not choose, or the mode does not start on the default";
            }

            // Concept rework step 1 (A2-38): «Разведка» starts on the track and turns to «Лёгкая разведка».
            bool track = !menu.NewGame.EasyScouting;
            menu.NewGame.ChooseScouting(true);
            bool easy = menu.NewGame.EasyScouting;
            menu.NewGame.ChooseScouting(false);
            if (!track || !easy || menu.NewGame.EasyScouting)
            {
                return "menu: the new game's «Разведка» does not start on the track or does not turn to «Лёгкая разведка»";
            }

            Press(menu, Key.Escape);
            Press(menu, Key.L);
            if (menu.OpenWindow != menu.Saves || menu.Saves.Shown.Count != host.Slots.List().Count || menu.Saves.Shown.Count < 2)
            {
                return $"menu: L did not open the saves with every save ({menu.Saves.Shown.Count} of {host.Slots.List().Count})";
            }

            menu.Saves.Choose(new SaveSlotId(SaveSlotKind.Manual, 2));
            Press(menu, Key.Enter);
            if (loaded != new SaveSlotId(SaveSlotKind.Manual, 2))
            {
                return "menu: Enter on the saves did not load the chosen save";
            }

            Press(menu, Key.Escape);
            Press(menu, Key.O);
            if (menu.OpenWindow != menu.Settings || menu.Settings.Tabs.Count != 5)
            {
                return "menu: O did not open the settings with their five tabs";
            }

            // «Сбросить вкладку» on «Управление» gives the trackpad its default back.
            bool trackpad = UserSettings.TrackpadScrollZooms;
            UserSettings.SetTrackpadScrollZooms(true);
            menu.Settings.ShowTab(4);
            KitIds.Find<Button>(menu.Settings, "SettingsReset")!.EmitSignal(BaseButton.SignalName.Pressed);
            bool reset = !UserSettings.TrackpadScrollZooms && !menu.Settings.TrackpadZoomBox.ButtonPressed;
            UserSettings.SetTrackpadScrollZooms(trackpad);
            if (!reset)
            {
                return "menu: «Сбросить вкладку» did not give the trackpad its default";
            }

            if (CheckRebind(menu.Settings) is { } rebind)
            {
                return "menu: " + rebind;
            }

            Press(menu, Key.Escape);
            if (menu.OpenWindow is not null)
            {
                return "menu: Esc did not close the window";
            }

            GD.Print("Smoke menu: «Продолжить» and the newest save's card, N / L / O / Esc / Enter, the new game cards, the saves, the settings' reset, a rebound key");
            return null;
        }
        finally
        {
            menu.QueueFree();
        }
    }

    // F5 and F9 open the pause menu's saves on saving and loading; Esc goes back, then closes.
    private static string? CheckPause(GameRoot root, SimulationHost host)
    {
        var pause = root.GetNode<PauseMenu>("Ui/Root/PauseMenu");
        Press(pause, Key.F5);
        bool save = pause.IsOpen && pause.Saves.Visible && pause.Saves.Mode == SlotListMode.Save && pause.Saves.Shown.Count > 0;
        Press(pause, Key.Escape);
        bool back = pause.IsOpen && pause.OnMainPage;
        Press(pause, Key.Escape);
        Press(pause, Key.F9);
        bool load = pause.IsOpen && pause.Saves.Visible && pause.Saves.Mode == SlotListMode.Load;
        if (pause.Saves.Shown.Count > 0)
        {
            pause.Saves.Choose(pause.Saves.Shown[0]);
        }

        pause.Close();
        if (!save || !back || !load || pause.IsOpen)
        {
            return $"menu: F5 / F9 / Esc of the pause menu (save {save}, back {back}, load {load})";
        }

        // Closed on its saves page with a slot chosen, the menu answers neither Enter (it loaded that slot again in the middle of the
        // game) nor Space (the host's pause): night check 01.12.2026.
        Core.Sim.Simulation? before = host.IsRunning ? host.Simulation : null;
        Press(pause, Key.Enter);
        Press(pause, Key.Space);
        if (pause.IsOpen || (before is not null && !ReferenceEquals(before, host.Simulation)))
        {
            return "menu: Enter or Space reached the closed pause menu (its saves page loaded a slot or it opened)";
        }

        GD.Print("Smoke menu: F5 and F9 open the pause menu's saves on saving and loading, Esc goes back, a closed menu ignores Enter and Space");
        return null;
    }

    // Q22 (VIS-19): a storm fades in, rains with as many streaks as its strength asks and strikes lightning; «Погода» off clears the
    // sky (the forced weather aside, the day's is clear then); a blizzard follows the storm only after the storm has faded.
    private static string? CheckWeather(GameRoot root)
    {
        if (root.Weather is not { } weather)
        {
            return "menu: no weather layer";
        }

        bool kept = UserSettings.Weather;
        try
        {
            weather.Forced = new WeatherNow(WeatherKind.Storm, 1f);
            weather.Advance(0.5);
            if (weather.Current.Kind != WeatherKind.Storm || weather.Current.Strength is <= 0f or >= 1f)
            {
                return $"menu: the storm did not fade in ({weather.Current})";
            }

            for (int i = 0; i < 1200 && weather.Strikes == 0; i++)
            {
                weather.Advance(0.05);
            }

            if (weather.Strikes == 0 || weather.Drops == 0 || !weather.Visible)
            {
                return $"menu: the storm drew {weather.Drops} streaks and struck {weather.Strikes} times";
            }

            weather.Forced = new WeatherNow(WeatherKind.Blizzard, 1f);
            weather.Advance(0.5);
            if (weather.Current.Kind != WeatherKind.Storm)
            {
                return "menu: the blizzard came in before the storm faded";
            }

            for (int i = 0; i < 200; i++)
            {
                weather.Advance(0.05);
            }

            if (weather.Current != new WeatherNow(WeatherKind.Blizzard, 1f))
            {
                return $"menu: the blizzard did not settle ({weather.Current})";
            }

            weather.Forced = null;
            UserSettings.SetWeather(false);
            for (int i = 0; i < 200; i++)
            {
                weather.Advance(0.05);
            }

            if (weather.Target != WeatherNow.Clear || weather.Current.Strength > 0f || weather.Drops != 0 || weather.Visible)
            {
                return $"menu: «Погода» off left {weather.Current} with {weather.Drops} streaks";
            }
        }
        finally
        {
            weather.Forced = null;
            UserSettings.SetWeather(kept);
        }

        GD.Print("Smoke menu: a storm fades in and strikes lightning, a blizzard waits for it to fade, «Погода» off clears the sky");
        return null;
    }

    // Q25 (UX-30): «Тряска и вспышки: нет» leaves the camera still and the storm without lightning; «мягко» shakes less than «полностью».
    private static string? CheckShake(GameRoot root)
    {
        if (root.Weather is not { } weather || root.View?.Camera is not { } camera)
        {
            return "menu: no weather layer or camera for the shake check";
        }

        ShakeLevel kept = UserSettings.Shake;
        float before = camera.Trauma;
        try
        {
            UserSettings.SetShake(ShakeLevel.Off);
            camera.AddTrauma(0.5f);
            float off = camera.Trauma - before;
            weather.Forced = new WeatherNow(WeatherKind.Storm, 1f);
            int strikes = weather.Strikes;
            for (int i = 0; i < 600; i++)
            {
                weather.Advance(0.05);
            }

            int struck = weather.Strikes - strikes;
            UserSettings.SetShake(ShakeLevel.Soft);
            float soft0 = camera.Trauma;
            camera.AddTrauma(0.1f);
            float soft = camera.Trauma - soft0;
            UserSettings.SetShake(ShakeLevel.Full);
            float full0 = camera.Trauma;
            camera.AddTrauma(0.1f);
            float full = camera.Trauma - full0;
            if (off != 0f || struck != 0 || soft <= 0f || soft >= full)
            {
                return $"menu: shake «нет» added trauma {off} and struck {struck} times; «мягко» {soft}, «полностью» {full}";
            }
        }
        finally
        {
            weather.Forced = null;
            UserSettings.SetShake(kept);
        }

        GD.Print("Smoke menu: «Тряска и вспышки: нет» keeps the camera still and the storm dark without lightning, «мягко» shakes less");
        return null;
    }

    private static string? CheckCredits(UiRoot ui)
    {
        var credits = new CreditsPanel();
        ui.AddChild(credits);
        try
        {
            CreditsFile? file = AudioRoot.Instance?.Bank.Config?.Credits;
            int expected = file?.Entries.Count ?? credits.EntryCount;
            if (credits.EntryCount == 0 || credits.EntryCount != expected || FindText(credits, "Inter") is null || FindText(credits, "Marck Script") is null)
            {
                return $"menu: the credits show {credits.EntryCount} of {expected} works, or the fonts of the styles are missing";
            }

            return null;
        }
        finally
        {
            credits.QueueFree();
        }
    }

    private static string? CheckLoading(UiRoot ui)
    {
        var loading = new LoadingScreen();
        ui.AddChild(loading);
        try
        {
            loading.Begin("ui.loading.new", "seed", Main.NewGameSteps, 0);
            loading.SetStep(2);
            (int tip, int tips) = loading.Tip;
            loading.NextTip();
            if (loading.Step != 2 || loading.StepCount != Main.NewGameSteps.Length || tips < 10 || loading.Tip.Index != (tip + 1) % tips)
            {
                return $"menu: the loading screen is on step {loading.Step} of {loading.StepCount} with {tips} tips";
            }

            GD.Print($"Smoke menu: the loading screen walks {loading.StepCount} steps, {tips} tips from the locale");
            return null;
        }
        finally
        {
            loading.QueueFree();
        }
    }

    // Every menu window, every tab, both styles, both languages, both canvases.
    private static string? Readability(UiRoot ui, SimulationHost host, GameRoot root)
    {
        var newGame = new NewGamePanel();
        var saves = new SlotListPanel(SlotListMode.Load);
        var settings = new SettingsPanel();
        var credits = new CreditsPanel();
        Control[] windows = [newGame, saves, settings, credits];
        foreach (Control window in windows)
        {
            window.Visible = false;
            ui.AddChild(window);
        }

        newGame.SetParty(host.Content.Chief);
        saves.Bind(host);
        var pause = root.GetNode<PauseMenu>("Ui/Root/PauseMenu");
        int views = 0;
        UiStyleId before = UiTheme.Style;
        try
        {
            foreach (UiStyleId style in UiPrefs.Styles)
            {
                UiTheme.Use(style);
                foreach (string locale in new[] { "ru", "en" })
                {
                    TranslationServer.SetLocale(locale);
                    ui.GetTree().Root.PropagateNotification((int)Node.NotificationTranslationChanged);
                    foreach ((string name, int width, int height, int percent) in _screens)
                    {
                        (float rootWidth, float rootHeight) = UiScaleMath.RootSize(width, height, percent);
                        ui.Size = new Vector2(rootWidth, rootHeight);
                        string where = $"{UiPrefs.Id(style)}, {locale}, {name}";
                        foreach (Control window in windows)
                        {
                            int pages = window == settings ? settings.Tabs.Count : window == saves ? 2 : 1;
                            window.Visible = true;
                            for (int page = 0; page < pages; page++)
                            {
                                if (window == settings)
                                {
                                    settings.ShowTab(page);
                                }
                                else if (window == saves)
                                {
                                    saves.Bind(host.Slots, new Core.Sim.Calendar(host.Content.Time), canSave: true);
                                    saves.SetMode(page == 0 ? SlotListMode.Load : SlotListMode.Save);
                                }

                                ((MenuWindow)window).Fit(ui.Size);
                                if (Inspect(ui, window) is { } problem)
                                {
                                    return $"menu readability: {window.Name} page {page} [{where}]: {problem}";
                                }

                                views++;
                            }

                            window.Visible = false;
                        }

                        root.UiRoot.Size = ui.Size;
                        pause.Open();
                        string? paused = Inspect(root.UiRoot, pause.GetNode<Control>("PauseWindow"));
                        pause.Close();
                        if (paused is not null)
                        {
                            return $"menu readability: pause [{where}]: {paused}";
                        }

                        views++;
                    }
                }
            }
        }
        finally
        {
            UiTheme.Use(before);
            foreach (Control window in windows)
            {
                window.QueueFree();
            }
        }

        GD.Print($"Smoke menu readability: {views} views of the menu windows (crystal and parchment, ru and en, 1280x720 and 2560x1440): no cut text, nothing out of its window");
        return null;
    }

    // Q20 (UX-04): on «Управление» the city's «hold» takes another key from a press of its button and the next key; a key another
    // order has is refused; the game plays with the new key at once; «Сбросить вкладку» brings the file's keys back. The player's
    // own keys are put back as they were.
    private static string? CheckRebind(Game.Ui.SettingsPanel settings)
    {
        const string Hold = "city.selection.H";
        var kept = new Dictionary<string, string>(UserSettings.KeyOverrides, StringComparer.Ordinal);
        try
        {
            UserSettings.SetKeyOverrides(new Dictionary<string, string>());
            settings.ShowTab(4);
            if (!settings.KeyButtons.TryGetValue(Hold, out Game.Menu.MenuItemButton? button) || settings.KeyButtons.Count < 10)
            {
                return $"«Управление» lists {settings.KeyButtons.Count} keys that can move, without the city's «hold»";
            }

            button.EmitSignal(BaseButton.SignalName.Pressed);
            if (settings.Capturing != Hold)
            {
                return "pressing the button of «hold» did not wait for a key";
            }

            settings._Input(new InputEventKey { Pressed = true, Keycode = Key.Q, PhysicalKeycode = Key.Q });
            if (Game.Gameplay.KeyTable.Shared.ActionOf(Game.Gameplay.KeyContext.City, "Q", selection: true) != "attack" || settings.KeyStatus.Text.Length == 0)
            {
                return "Q, the key of «attack», was given to «hold» or nothing said why not";
            }

            button.EmitSignal(BaseButton.SignalName.Pressed);
            settings._Input(new InputEventKey { Pressed = true, Keycode = Key.U, PhysicalKeycode = Key.U });
            if (Game.Gameplay.KeyTable.Shared.ActionOf(Game.Gameplay.KeyContext.City, "U", selection: true) != "hold"
                || UserSettings.KeyOverrides.GetValueOrDefault(Hold) != "U" || button.Title != "U")
            {
                return $"U did not become the key of «hold» (button {button.Title}, stored {UserSettings.KeyOverrides.GetValueOrDefault(Hold)})";
            }

            KitIds.Find<Button>(settings, "SettingsReset")!.EmitSignal(BaseButton.SignalName.Pressed);
            if (UserSettings.KeyOverrides.Count != 0 || Game.Gameplay.KeyTable.Shared.ActionOf(Game.Gameplay.KeyContext.City, "H", selection: true) != "hold" || button.Title != "H")
            {
                return "«Сбросить вкладку» did not bring the keys of the file back";
            }

            return null;
        }
        finally
        {
            UserSettings.SetKeyOverrides(kept);
        }
    }

    private static void Press(Node target, Key key)
    {
        target._UnhandledInput(new InputEventKey { Pressed = true, Keycode = key, PhysicalKeycode = key });
    }

    private static Label? FindText(Node node, string text)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is Label label && label.Text == text)
            {
                return label;
            }

            if (FindText(child, text) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    // The layout is run by hand (the smoke has no frames), then every shown control is checked against the window's box.
    private static string? Inspect(UiRoot ui, Control window)
    {
        for (int pass = 0; pass < 3; pass++)
        {
            Layout(window);

            // A wrapped label asks for its height once it has its width; the window then takes its size again (the engine's idle does both).
            (window as MenuWindow)?.Fit(ui.Size);
        }

        Layout(window);

        Rect2 box = window.GetGlobalRect();
        Rect2 canvas = ui.GetGlobalRect();
        float scale = window.GetGlobalTransform().Scale.X;
        if (box.Position.X < canvas.Position.X - (Slack * scale) || box.End.X > canvas.End.X + (Slack * scale) || box.Position.Y < canvas.Position.Y - (Slack * scale)
            || box.End.Y > canvas.End.Y + (Slack * scale))
        {
            return $"the window {box} is outside its canvas {canvas}";
        }

        return Walk(window, window, box);
    }

    private static string? Walk(Control window, Control control, Rect2 box)
    {
        foreach (Node child in control.GetChildren())
        {
            if (child is not Control { Visible: true } c)
            {
                continue;
            }

            if (c is Label label && label.Text.Length > 0 && label.TextOverrunBehavior == TextServer.OverrunBehavior.NoTrimming && !label.ClipText)
            {
                string shown = label.AutoTranslateMode == Node.AutoTranslateModeEnum.Disabled ? label.Text : label.Tr(label.Text);
                if (label.Uppercase)
                {
                    shown = shown.ToUpper(CultureInfo.CurrentCulture);
                }

                Font font = label.LabelSettings?.Font ?? label.GetThemeFont("font");
                int size = label.LabelSettings?.FontSize ?? label.GetThemeFontSize("font_size");
                if (label.AutowrapMode == TextServer.AutowrapMode.Off)
                {
                    float text = font.GetMultilineStringSize(shown, HorizontalAlignment.Left, -1, size).X;
                    if (text > label.Size.X + Slack && label.Size.X > 0)
                    {
                        return $"{window.GetPathTo(c)}: the text '{shown}' is {text:0} px wide in a label of {label.Size.X:0}";
                    }
                }
                else if (label.GetLineCount() > label.GetVisibleLineCount())
                {
                    return $"{window.GetPathTo(c)}: the text '{shown}' lost lines";
                }
            }

            Rect2 global = c.GetGlobalRect();
            float slack = Slack * c.GetGlobalTransform().Scale.X;
            if (global.Size.X > 0 && (global.End.X > box.End.X + slack || global.Position.X < box.Position.X - slack))
            {
                return $"{window.GetPathTo(c)}: sticks out of the window sideways ({global.Position.X:0}..{global.End.X:0} against {box.Position.X:0}..{box.End.X:0})";
            }

            if (Walk(window, c, box) is { } deeper)
            {
                return deeper;
            }
        }

        return null;
    }

    private static void Layout(Control control)
    {
        if (!control.Visible)
        {
            return;
        }

        if (control is Container)
        {
            control.Notification((int)Container.NotificationSortChildren);
        }

        if (control is Label { AutowrapMode: not TextServer.AutowrapMode.Off })
        {
            control.UpdateMinimumSize();
        }

        foreach (Node child in control.GetChildren())
        {
            if (child is Control c)
            {
                Layout(c);
            }
        }
    }
}
