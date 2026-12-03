using Core.Content;
using Core.DevConsole;
using Core.Logging;
using Core.Save;
using Core.Sim;
using Godot;
using CoreDevConsole = Core.DevConsole.DevConsole;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Sim;

/// <summary>
/// Owns the Core simulation and drives it from the frame clock (ADR 0005): converts frame time to microseconds,
/// asks <see cref="TickScheduler"/> how many ticks to run and steps the simulation. Starts games
/// (<see cref="StartNew"/>, <see cref="LoadSlot"/>), manages save slots and the daily autosave, and handles the speed
/// keys (Space = pause, [ and ] = slower and faster among x1/x2/x4; since wave 1a the digits are the squads'). <see cref="Initialize"/> loads content; no game runs until one is started.
/// Failures of saving or loading are returned as localization keys or raised through <see cref="Toast"/>, never thrown.
/// </summary>
public partial class SimulationHost : Node
{
    private const double MicrosecondsPerSecond = 1_000_000.0;

    /// <summary>
    /// Real time per frame the host may spend on the ticks of a travel across the world map (M5 slice C5, owner's decision
    /// 29.10.2026: the time runs fast without drawing the world). Next to the speeds ×1/×2/×4 of <see cref="TickScheduler"/>:
    /// a travel ignores them and runs as many whole ticks as fit into this budget, in order, so the result is the same as at ×1.
    /// </summary>
    public const long TravelFrameBudgetMicroseconds = 12_000;

    /// <summary>Most ticks of a travel in one frame, whatever the budget (a guard for very fast machines and a stalled clock).</summary>
    public const int TravelMaxTicksPerFrame = 3000;

    /// <summary>
    /// Real time the ticks of one frame may take at ×8 (concept rework step 1, wave 3, UX-19): the tick budget of NFR-02; the ticks
    /// over it are dropped like those over the scheduler's cap, so the frame rate holds and the game runs a little slower.
    /// </summary>
    public const long FastFrameBudgetMicroseconds = 8_000;

    /// <summary>Ticks dropped at ×8 by <see cref="FastFrameBudgetMicroseconds"/> since the start (diagnostics).</summary>
    public long FastTicksDropped { get; private set; }

    private CoreSimulation? _observed;

    /// <summary>Holder of the current simulation (the console's <c>load</c> replaces its content).</summary>
    public SimulationHolder Holder { get; private set; } = null!;

    /// <summary>Speed and pause.</summary>
    public TickScheduler Scheduler { get; private set; } = null!;

    /// <summary>Log shared by every simulation of this run.</summary>
    public SimLog Log { get; private set; } = null!;

    /// <summary>Developer console bound to the current game.</summary>
    public CoreDevConsole Console { get; private set; } = null!;

    /// <summary>Loaded content.</summary>
    public ContentCatalog Content { get; private set; } = null!;

    /// <summary>Save slots in the save directory.</summary>
    public SaveSlots Slots { get; private set; } = null!;

    /// <summary>Daily autosave trigger of the current game.</summary>
    public AutosavePolicy Autosave { get; private set; } = new(0);

    /// <summary>True after a successful <see cref="Initialize"/>: content is loaded and games can be started.</summary>
    public bool IsInitialized { get; private set; }

    /// <summary>True while a game is running (between a start/load and <see cref="Stop"/>).</summary>
    public bool IsRunning { get; private set; }

    /// <summary>The current simulation (valid while <see cref="IsRunning"/>).</summary>
    public CoreSimulation Simulation => Holder.Current;

    /// <summary>When true the speed keys are ignored (a menu is open).</summary>
    public bool InputBlocked { get; set; }

    /// <summary>The share of the frame time, in permille, the scheduler gets (1000: as it is).</summary>
    public const int FullTimeScale = 1000;

    /// <summary>
    /// Iteration 2 (Б22, 03_combat_design §17.3 «×0,5»): the share of real time, in permille, the scheduler is fed with — the battle mode's
    /// slow-down (500 is ×0,5). Only the number of ticks a real second runs changes; the ticks themselves are the same, so the simulation never
    /// sees it. Clamped to 1…1000; a travel ignores it.
    /// </summary>
    public int TimeScalePermille
    {
        get => _timeScale;
        set => _timeScale = Math.Clamp(value, 1, FullTimeScale);
    }

    private int _timeScale = FullTimeScale;

    /// <summary>True while the player's party travels across the world map (M5 slice C5): the ticks run fast, the world is not drawn.</summary>
    public bool IsTravelling => IsRunning && Holder.Current.World?.Factions.Travel is not null;

    /// <summary>Ticks the latest travel frame ran (the travel screen shows how fast the time runs).</summary>
    public int LastTravelTicks { get; private set; }

    /// <summary>
    /// True once a tick threw: the simulation stopped halfway through its systems, so its state is not saved again (no crash
    /// save, no autosave); the game is about to quit (<see cref="CrashGuard"/>, <see cref="CrashReport"/>).
    /// </summary>
    public bool IsStateTorn { get; private set; }

    /// <summary>Queues a player command on the current simulation (ISimCommand runs on the next tick, ADR 0005).</summary>
    public void Send(ISimCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (IsRunning)
        {
            Simulation.Enqueue(command);
        }
    }

    /// <summary>Raised after the simulation instance was replaced (new game, load, console <c>load</c>). Views rebind here.</summary>
    public event Action? SimulationChanged;

    /// <summary>Raised with a localization key for a short non-fatal message (a failed autosave, for example).</summary>
    public event Action<string>? Toast;

    /// <summary>Directory the slots live in; <see cref="GameSettings.SaveDirectory"/> unless a test overrides it.</summary>
    public string SaveDirectory { get; private set; } = string.Empty;

    /// <summary>
    /// Loads content and prepares the scheduler, log and slots. On failure it reports the error with
    /// <see cref="GD.PushError(string)"/> and quits with exit code 1: the game cannot run without content.
    /// </summary>
    public bool Initialize(string? saveDirectory = null)
    {
        CrashReport.Register(this);
        if (!GameContent.TryLoad(out ContentCatalog content, out string error))
        {
            GD.PushError($"Cannot start: {error}");
            if (DisplayServer.GetName() != "headless")
            {
                OS.Alert(TranslationServer.Translate("ui.crash.content") + "\n\n" + error, TranslationServer.Translate("ui.crash.title"));
            }

            GetTree().Quit(1);
            return false;
        }

        Content = content;
        Log = new SimLog();
        Scheduler = new TickScheduler(content.Time.TicksPerSecond, devSpeedsEnabled: OS.IsDebugBuild());
        SaveDirectory = saveDirectory ?? GameSettings.SaveDirectory;
        Slots = new SaveSlots(SaveDirectory, content.Saves, content.Time);
        IsInitialized = true;
        GD.Print($"Content loaded: {content.Count} definitions, hash {ContentHash.Format(content.ContentHash)}");
        return true;
    }

    /// <summary>
    /// Starts a new game (same path for the menu, <c>--autostart</c> and the smoke test). Returns null on success or a
    /// localization key of the problem.
    /// </summary>
    public string? StartNew(NewGameOptions options) => StartNew(options, null);

    /// <summary>
    /// Starts a new game with the party's choice (wave 5b, Q1, Q2): a goal or a mode other than the content's default is chosen by the
    /// first tick's commands (they go into the replay like any other order). Returns null on success or a localization key.
    /// </summary>
    public string? StartNew(NewGameOptions options, PartyChoice? party)
    {
        ArgumentNullException.ThrowIfNull(options);
        CoreSimulation simulation;
        try
        {
            simulation = CoreSimulation.CreateNewGame(Content, options, Log);
        }
        catch (ArgumentException ex)
        {
            GD.PushWarning($"Cannot start a new game: {ex.Message}");
            return "ui.toast.start_failed";
        }

        return Start(simulation, options, party);
    }

    /// <summary>
    /// Makes the world of a new game on a worker thread (UI v2 wave 7: the loading screen stays alive meanwhile). Core is plain C# and
    /// the new simulation is touched by nothing else until <see cref="Start"/> adopts it on the main thread. Returns the simulation, or
    /// null and the localization key of the problem.
    /// </summary>
    public Task<(CoreSimulation? Simulation, string? Error)> CreateAsync(NewGameOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ContentCatalog content = Content;
        SimLog log = Log;
        return Task.Run<(CoreSimulation?, string?)>(() =>
        {
            try
            {
                return (CoreSimulation.CreateNewGame(content, options, log), null);
            }
            catch (ArgumentException ex)
            {
                GD.PushWarning($"Cannot start a new game: {ex.Message}");
                return (null, "ui.toast.start_failed");
            }
        });
    }

    /// <summary>Runs a new game made by <see cref="CreateAsync"/> with the party's choice. Returns null on success or a localization key.</summary>
    public string? Start(CoreSimulation simulation, NewGameOptions options, PartyChoice? party)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        ArgumentNullException.ThrowIfNull(options);
        Replace(simulation);
        if (party is not null)
        {
            if (party.Mode.Length > 0 && party.Mode != PartyChoice.DefaultMode)
            {
                Send(new ChooseModeCommand(party.Mode));
            }

            if (party.Goal.Length > 0 && party.Goal != Content.Chief.DefaultGoal)
            {
                Send(new ChooseGoalCommand(party.Goal));
            }

            if (party.EasyScouting)
            {
                Send(new ChooseScoutingCommand(true)); // concept rework step 1 (A2-38)
            }
        }

        GD.Print($"Game started: seed {simulation.Seed}, map {options.MapSize}, difficulty {DifficultyNames.ToName(options.Difficulty)}, goal {(party?.Goal is { Length: > 0 } g ? g : Content.Chief.DefaultGoal)}, mode {party?.Mode ?? PartyChoice.DefaultMode}, scouting {(party?.EasyScouting == true ? "easy" : "track")}");
        return null;
    }

    /// <summary>Loads the game of a slot. Returns null on success or a localization key of the problem.</summary>
    public string? LoadSlot(SaveSlotId id) => Adopt(id, Slots.Load(id, Content, Log)); // never throws: SaveGame.Read has one barrier for any failure

    /// <summary>Reads a slot on a worker thread (UI v2 wave 7, the loading screen); <see cref="Adopt(SaveSlotId, SaveLoadResult)"/> runs it.</summary>
    public Task<SaveLoadResult> ReadSlotAsync(SaveSlotId id)
    {
        SaveSlots slots = Slots;
        ContentCatalog content = Content;
        SimLog log = Log;
        return Task.Run(() => slots.Load(id, content, log));
    }

    /// <summary>Runs the game read from slot <paramref name="id"/>. Returns null on success or a localization key of the problem.</summary>
    public string? Adopt(SaveSlotId id, SaveLoadResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Simulation is null)
        {
            GD.PushWarning($"Cannot load {id}: {result.Error?.Kind}{(result.Error?.Unexpected == true ? " (unexpected)" : string.Empty)}: {result.Error?.Message}");
            return result.Error?.Kind switch
            {
                SaveErrorKind.UnsupportedVersion => "ui.toast.load_version",
                SaveErrorKind.OldFormat => "ui.toast.load_old_format", // ADR 0040: a file of a build before the format reset
                SaveErrorKind.UnsupportedWorldGenVersion or SaveErrorKind.WorldGenMismatch => "ui.toast.load_worldgen",
                _ => "ui.toast.load_failed",
            };
        }

        Replace(result.Simulation);
        GD.Print($"Game loaded from {id}: tick {result.Simulation.Tick}");
        return null;
    }

    /// <summary>Saves the running game to a manual slot. Returns null on success or a localization key.</summary>
    public string? SaveToSlot(SaveSlotId id)
    {
        if (!IsRunning)
        {
            return "ui.toast.save_failed";
        }

        SaveSlotResult result = Slots.SaveManual(Simulation, id);
        if (!result.Succeeded)
        {
            GD.PushWarning($"Cannot save to {id}: {result.Error}");
            return "ui.toast.save_failed";
        }

        return null;
    }

    /// <summary>Writes the daily autosave when a new game day began since the last one; failures become a toast.</summary>
    public void AutosaveIfDue()
    {
        if (!IsRunning || IsStateTorn || !Autosave.Poll(Simulation.Now.Day))
        {
            return;
        }

        SaveSlotResult result = Slots.Autosave(Simulation);
        if (!result.Succeeded)
        {
            GD.PushWarning($"Autosave failed: {result.Error}");
            Toast?.Invoke("ui.toast.autosave_failed");
        }
    }

    /// <summary>Shows a toast with the translation <paramref name="key"/>.</summary>
    public void ShowToast(string key) => Toast?.Invoke(key);

    /// <summary>Ends the running game (back to the menu). The state is dropped; nothing is saved.</summary>
    public void Stop()
    {
        IsRunning = false;
        InputBlocked = false;
        _observed = null;
    }

    public override void _Process(double delta)
    {
        if (!IsRunning)
        {
            return;
        }

        // The console's "load" swaps the simulation inside the holder.
        if (!ReferenceEquals(_observed, Holder.Current))
        {
            Adopt();
        }

        // A travel runs its ticks in batches within the frame budget, until the party arrives or is stopped (pause holds it).
        if (IsTravelling)
        {
            if (!Scheduler.IsPaused)
            {
                RunTravelFrame(TravelFrameBudgetMicroseconds);
            }

            return;
        }

        int ticks = Scheduler.Advance((long)(delta * MicrosecondsPerSecond) * _timeScale / FullTimeScale);
        ulong started = Time.GetTicksUsec();
        for (int i = 0; i < ticks; i++)
        {
            Step(Holder.Current);

            // Concept rework step 1, wave 3 (UX-19): at ×8 the ticks of a frame stop at the budget, the rest is dropped (the game
            // runs slower than ×8 on a slow machine instead of dropping frames); the result is the same as at ×1.
            if (Scheduler.Speed == TimeWarp.FastSpeed && i + 1 < ticks && (long)(Time.GetTicksUsec() - started) >= FastFrameBudgetMicroseconds)
            {
                FastTicksDropped += ticks - i - 1;
                break;
            }
        }

        if (ticks > 0)
        {
            AutosaveIfDue();
        }
    }

    /// <summary>
    /// One frame of a travel: whole ticks one after another while the party travels, until <paramref name="budgetMicroseconds"/>
    /// of real time are spent or <see cref="TravelMaxTicksPerFrame"/> ran. Ticks are never skipped and the queued commands run in
    /// their ticks as always, so a travel ends exactly as it would at ×1. Returns the ticks run.
    /// </summary>
    public int RunTravelFrame(long budgetMicroseconds)
    {
        if (!IsRunning)
        {
            return 0;
        }

        CoreSimulation sim = Holder.Current;
        ulong start = Time.GetTicksUsec();
        int ran = 0;
        while (sim.World?.Factions.Travel is not null && ran < TravelMaxTicksPerFrame)
        {
            Step(sim);
            ran++;
            if ((long)(Time.GetTicksUsec() - start) >= budgetMicroseconds)
            {
                break;
            }
        }

        // The scheduler must not catch up afterwards with the frame time it did not get.
        Scheduler.ResetAccumulator();
        LastTravelTicks = ran;
        if (ran > 0)
        {
            AutosaveIfDue();
        }

        return ran;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!IsRunning || InputBlocked || @event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        // Wave 1a (CTRL-009): the digits belong to the squads; the speed steps down with [ and up with ] (physical keys, so the
        // Russian layout works the same), Space pauses. A step of speed also lifts the pause, like the HUD's speed buttons.
        if (key.Keycode == Key.Space)
        {
            Scheduler.TogglePause();
        }
        else if (key.PhysicalKeycode is Key.Bracketleft or Key.Bracketright && !key.CtrlPressed && !key.MetaPressed && !key.AltPressed)
        {
            Scheduler.IsPaused = false;
            Scheduler.TrySetSpeed(Game.Gameplay.InputRules.StepSpeed(Scheduler.Speed, key.PhysicalKeycode == Key.Bracketleft ? -1 : 1));
        }
        else
        {
            return;
        }

        GetViewport().SetInputAsHandled();
    }

    // One tick. An exception inside it leaves the state torn: it is marked (nothing saves it any more) and goes on to Godot,
    // whose report reaches CrashGuard (the dialog, the report, the quit), as before.
    private void Step(CoreSimulation sim)
    {
        try
        {
            sim.Step();
        }
        catch
        {
            IsStateTorn = true;
            throw;
        }
    }

    private void Replace(CoreSimulation simulation)
    {
        if (Holder is null)
        {
            Holder = new SimulationHolder(simulation);
        }
        else
        {
            Holder.Current = simulation;
        }

        Console = new CoreDevConsole(new DevConsoleContext(Holder, Scheduler, Log, Content, SaveDirectory));
        Scheduler.IsPaused = false;
        Scheduler.TrySetSpeed(GameSpeed.X1);
        TimeScalePermille = FullTimeScale;
        IsStateTorn = false;
        IsRunning = true;
        Adopt();
    }

    // Called whenever Holder.Current is a simulation this host has not seen yet.
    private void Adopt()
    {
        _observed = Holder.Current;
        Scheduler.ResetAccumulator();
        Autosave.Reset(_observed.Now.Day);
        SimulationChanged?.Invoke();
    }
}

/// <summary>
/// The party chosen on the new game form (wave 5b, Q1, Q2): the goal id and the mode id (empty goal: the content's default); concept rework
/// step 1 (A2-38): «лёгкая разведка».
/// </summary>
/// <param name="Goal">Goal id.</param>
/// <param name="Mode">Mode id.</param>
/// <param name="EasyScouting">True: a raid's camp is explored when the raid ends (no track to follow).</param>
public sealed record PartyChoice(string Goal, string Mode, bool EasyScouting = false)
{
    /// <summary>The mode of a party that chose none (Q2: the soft catastrophe).</summary>
    public const string DefaultMode = Core.Content.PartyModeDef.DefaultId;
}
