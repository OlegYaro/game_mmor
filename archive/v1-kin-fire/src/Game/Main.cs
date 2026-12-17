using System.Globalization;
using Core;
using Core.Save;
using Core.Sim;
using Game.Gameplay;
using Game.Menu;
using Game.Sim;
using Game.Ui;
using Godot;
using Calendar = Core.Sim.Calendar;
using CoreSimulation = Core.Sim.Simulation;

namespace Game;

/// <summary>
/// Entry scene. Routes to the smoke test when launched with <c>-- --smoke</c>; otherwise loads the settings and content,
/// then runs the flow main menu to game and back. A new game or a load from the menu goes through the loading screen
/// (<see cref="LoadingScreen"/>, UI v2 wave 7): the world is made or the save read on a worker thread, then the game scene is
/// built, bound and drawn once, each a step of the screen. <c>-- --autostart</c> (with optional <c>--seed</c>, <c>--size</c>,
/// <c>--difficulty</c>) skips the menu; <c>--ui-shots=DIR</c> then saves UI review screenshots (<see cref="UiShots"/>).
/// </summary>
public partial class Main : Node2D
{
    private const string SmokeArg = "--smoke";
    private const string SmokeScenePath = "res://Smoke/SmokeTest.tscn";
    private const string MenuScenePath = "res://Menu/MainMenu.tscn";
    private const string GameScenePath = "res://Gameplay/GameRoot.tscn";

    /// <summary>The steps of the loading screen for a new game, in the order they run.</summary>
    public static readonly string[] NewGameSteps = ["ui.loading.step.world", "ui.loading.step.party", "ui.loading.step.scene", "ui.loading.step.view", "ui.loading.step.frame"];

    /// <summary>The steps of the loading screen for a save, in the order they run.</summary>
    public static readonly string[] LoadSteps = ["ui.loading.step.read", "ui.loading.step.scene", "ui.loading.step.view", "ui.loading.step.frame"];

    private SimulationHost _host = null!;
    private Ui.Kit.UiRoot _screens = null!;
    private Ui.Kit.UiRoot _overlay = null!;
    private MainMenu? _menu;
    private MenuBackdrop? _backdrop;
    private GameRoot? _game;
    private LoadingScreen? _loading;
    private int _tips;
    private bool _busy;

    public override void _Ready()
    {
        GD.Print($"{CoreInfo.Name} {CoreInfo.Version}");

        if (OS.GetCmdlineUserArgs().Contains(SmokeArg))
        {
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, SmokeScenePath);
            return;
        }

        UserSettings.LoadAndApply();
        UiTheme.ApplyCursors();
        _host = GetNode<SimulationHost>("SimulationHost");
        _screens = GetNode<Ui.Kit.UiRoot>("Screens/Root");
        _overlay = GetNode<Ui.Kit.UiRoot>("Overlay/Root");
        if (!_host.Initialize())
        {
            return;
        }

        var toasts = GetNode<ToastHost>("Overlay/Root/Toasts");
        _host.Toast += toasts.Show;

        if (GameSettings.AutoStart)
        {
            string? error = _host.StartNew(GameSettings.ResolveNewGameOptions());
            if (error is null)
            {
                ShowGame();
                return;
            }

            toasts.Show(error);
        }

        ShowMenu();
    }

    public override void _ExitTree() => UiTheme.Release();

    private void ShowMenu()
    {
        _host.Stop();
        _game?.QueueFree();
        _game = null;
        _backdrop = new MenuBackdrop().Attach(_host.Content);
        AddChild(_backdrop);
        MoveChild(_backdrop, 0);
        _menu = LoadScene<MainMenu>(MenuScenePath, _screens);
        _menu.Bind(_host);
        _menu.NewGameRequested += (options, party) => _ = StartNewAsync(options, party);
        _menu.LoadRequested += id => _ = LoadAsync(id);
        _menu.QuitRequested += () => GetTree().Quit();
    }

    private void ShowGame()
    {
        DropMenu();
        _game = LoadScene<GameRoot>(GameScenePath, this);
        _game.Bind(_host);
        _game.ExitToMenuRequested += ShowMenu;
        StartShots();
    }

    // The menu and its world go (the backdrop out of the tree first, so its camera is gone before the game's camera enters and
    // becomes the current one).
    private void DropMenu()
    {
        _menu?.QueueFree();
        _menu = null;
        if (_backdrop is not null)
        {
            RemoveChild(_backdrop);
            _backdrop.QueueFree();
            _backdrop = null;
        }
    }

    private void StartShots()
    {
        if (GameSettings.UiShotsDir is { } shots)
        {
            var run = new UiShots { Name = "UiShots" };
            AddChild(run);
            run.Start(_game!, _host, shots);
        }
        else if (GameSettings.DevSiege)
        {
            var scenario = new DevSiegeScenario { Name = "DevSiegeScenario" };
            AddChild(scenario);
            scenario.Start(_game!, _host);
        }
    }

    // A new game through the loading screen: the world on a worker thread, the party, then the game scene.
    private async Task StartNewAsync(NewGameOptions options, PartyChoice party)
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        try
        {
            LoadingScreen loading = ShowLoading("ui.loading.new", DescribeNew(options, party), NewGameSteps);
            loading.ShowFamily(Game.World.FamilyArmsStore.Pending ?? Game.World.FamilyCrest.Of(options.Seed)); // step 4 wave 4.8 (VIS-15)
            await Frames(2);
            (CoreSimulation? simulation, string? error) = await _host.CreateAsync(options);
            string? failed = simulation is null ? error ?? "ui.toast.start_failed" : _host.Start(simulation, options, party);
            if (failed is not null)
            {
                Fail(failed);
                return;
            }

            loading.SetStep(1);
            await Frames(1);
            loading.SetStep(2);
            await EnterGame(loading, 2);
        }
        catch (Exception e)
        {
            GD.PushError("New game: " + e);
            Fail("ui.toast.start_failed");
        }
        finally
        {
            _busy = false;
        }
    }

    // A save from the menu through the loading screen: the file read on a worker thread, then the game scene.
    private async Task LoadAsync(SaveSlotId id)
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        try
        {
            SaveSlotEntry? entry = _host.Slots.List().FirstOrDefault(e => e.Id == id);
            LoadingScreen loading = ShowLoading("ui.loading.save", DescribeSave(id, entry), LoadSteps);
            await Frames(2);
            SaveLoadResult result = await _host.ReadSlotAsync(id);
            if (_host.Adopt(id, result) is { } error)
            {
                Fail(error);
                return;
            }

            loading.SetStep(1);
            await EnterGame(loading, 1);
        }
        catch (Exception e)
        {
            GD.PushError("Load: " + e);
            Fail("ui.toast.load_failed");
        }
        finally
        {
            _busy = false;
        }
    }

    // The scene, the view and the first frame (steps `scene`, `scene + 1`, `scene + 2` of the screen), then the screen goes.
    private async Task EnterGame(LoadingScreen loading, int scene)
    {
        await Frames(1);
        DropMenu();
        _game = LoadScene<GameRoot>(GameScenePath, this);
        _game.ExitToMenuRequested += ShowMenu;
        loading.SetStep(scene + 1);
        await Frames(1);
        _game.Bind(_host);
        loading.SetStep(scene + 2);
        await Frames(2);
        loading.SetStep(loading.StepCount);
        await Frames(1);
        loading.QueueFree();
        _loading = null;
        StartShots();
    }

    // Back to the menu with the reason in a toast (the world could not be made, the save not read, or the game scene failed to build).
    private void Fail(string error)
    {
        _loading?.QueueFree();
        _loading = null;
        if (_menu is not null)
        {
            _menu.Visible = true;
            _menu.SetBusy(false);
        }
        else
        {
            // The menu was already dropped (the failure came while the game scene was built or bound): a half-made game must not
            // run on an empty screen — the host stops, the scene goes and the menu comes back.
            ShowMenu();
        }

        _host.ShowToast(error);
    }

    private LoadingScreen ShowLoading(string titleKey, string detail, IReadOnlyList<string> steps)
    {
        if (_menu is not null)
        {
            _menu.Visible = false;
        }

        _loading = new LoadingScreen();
        _overlay.AddChild(_loading);
        _overlay.MoveChild(_loading, 0);
        _loading.Begin(titleKey, detail, steps, _tips++);
        return _loading;
    }

    // «Зерно 8413207 · 1024 × 1024 · Обычная · Мягкий» (step 2 wave 2.5: one arc for every party, so the mode instead of a goal).
    private string DescribeNew(NewGameOptions options, PartyChoice party) =>
        string.Join(" · ", BuildingText.Format(this, "ui.saves.seed", options.Seed),
            string.Create(CultureInfo.InvariantCulture, $"{options.MapSize} × {options.MapSize}"),
            Tr("ui.difficulty." + DifficultyNames.ToName(options.Difficulty)), Tr("party.mode." + party.Mode + ".name"));

    // «Автосохранение 1 · день 23, 14:05 · Обычная · 1024 × 1024».
    private string DescribeSave(SaveSlotId id, SaveSlotEntry? entry)
    {
        string name = SaveText.Name(this, id);
        return entry?.Info is { } info
            ? string.Join(" · ", name, SaveText.When(this, info, new Calendar(_host.Content.Time)), SaveText.Rules(this, info))
            : name;
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private static T LoadScene<T>(string path, Node parent)
        where T : Node
    {
        var node = (T)GD.Load<PackedScene>(path).Instantiate();
        parent.AddChild(node);
        return node;
    }
}
