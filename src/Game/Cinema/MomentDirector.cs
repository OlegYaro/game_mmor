using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Factions;
using Core.Geometry;
using Core.Raids;
using Core.Sim;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Game.World;
using Godot;

namespace Game.Cinema;

/// <summary>
/// The director of the moments (ADR 0019, <c>docs/audit/_atm_4_cinema.md</c> §2.1, §5): reads what happened through the
/// <see cref="MomentWatcher"/>, writes it into the <see cref="Chronicle"/>, and shows it as the <see cref="MomentPlanner"/>
/// decides: a line of the <see cref="HeraldBar"/> or a <see cref="LetterCard"/> in the news column on the right (<see cref="Column"/>,
/// step 2 wave 2.6c), or a scene — the game pauses, the HUD hides,
/// the black bars slide in, the camera glides through its shots (<see cref="WorldCamera.PlayShot"/>) under a title, then gives
/// everything back and the scene's letter follows. Scenes: the first dawn (a pull-back from the hero), the horn and the horde
/// out of the mist (a glide to where the raid comes out), the new era (the territory ring spreading, a flight round it, the
/// letter of what opened), the victory (a pull-back over the settlement, the fallen by name). A click or Esc skips a scene at
/// once; none keeps the camera longer than <see cref="CinemaTiming.MaxSceneSeconds"/>. While a raid on the player is announced
/// an arrow at the screen edge points to where it will come out. The horn, the bells and the cheering come from the sound and
/// living-world layers on the same events (ADR 0017, 0018); this node adds the picture and the words. Reads Core only.
/// </summary>
public partial class MomentDirector : Node
{
    private const double SaveEverySeconds = 5;

    // The layer of the director's own news column (a game scene outside the main scene): the main scene's overlay layer.
    private const int ColumnLayer = 100;
    private const float SceneGrace = 0.5f;
    private const float PicturePeakLead = 0.05f;

    // Q29 (VIS-27) [на глаз]: the shot at the clues of a beaten raid — how close, the glide there and the hold before the camera
    // goes home (with the victory's two seconds and the way back it stays inside maxSceneSeconds 4).
    private const float ClueZoom = 2f;
    private const float ClueGlideSeconds = 0.7f;
    private const float ClueHoldSeconds = 0.3f;

    // Step 3b wave 3б.17 (VIS-31) [на глаз]: the share of the map's seconds the scout's way is inked in; the rest it stands finished.
    private const float MapInkShare = 0.75f;

    // [на глаз] The parchment the album's sketch is inked on.
    private static readonly Color SketchPaper = new(0.87f, 0.79f, 0.60f);

    private SubViewport? _sketchPort;
    private long _sketchTick;
    private int _sketchFrames;
    private readonly Dictionary<MomentCard, FoundMap> _foundMaps = new(ReferenceEqualityComparer.Instance);
    private float _sceneMax;
    private float _mapSeconds;
    private readonly MomentWatcher _watcher = new();
    private readonly List<Moment> _moments = [];
    private readonly List<(MomentCard Card, Presentation How)> _pending = [];
    private readonly List<(float At, Action Do)> _steps = [];
    private SimulationHost? _host;
    private GameRoot? _root;
    private CinemaFile? _data;
    private MomentPlanner? _planner;
    private Chronicle _chronicle = new(400);
    private Simulation? _seen;
    private long _lastBreach;
    private string _chroniclePath = string.Empty;
    private bool _dirty;
    private double _sinceSave;
    private double _now;
    private MomentCard? _scene;
    private float _sceneElapsed;
    private float _sceneLength;
    private int _nextStep;
    private bool _endRequested;
    private bool _sceneWasPaused;
    private bool _letterPaused;
    private bool _letterWasPaused;
    private long _pictureDue = -1;

    /// <summary>When false the director does nothing (the smoke test and the review shots, unless a check turns it on).</summary>
    public bool Enabled { get; set; } = !GameSettings.IsAutomatedRun;

    /// <summary>Step 3b wave 3б.17: the scout's way the scene «Лагерь найден» shows instead of the one read from the trip (smoke tests and review screenshots).</summary>
    public FoundMap? ForcedFoundMap { get; set; }

    /// <summary>True while a scene plays.</summary>
    public bool IsPlaying => _scene is not null;

    /// <summary>The scene playing, or null.</summary>
    public MomentKind? CurrentScene => _scene?.Moment.Kind;

    /// <summary>Scenes started so far.</summary>
    public int ScenesPlayed { get; private set; }

    /// <summary>Scenes skipped by a click or Esc.</summary>
    public int ScenesSkipped { get; private set; }

    /// <summary>Letters shown so far.</summary>
    public int LettersShown { get; private set; }

    /// <summary>The chronicle of the running game.</summary>
    public Chronicle Chronicle => _chronicle;

    /// <summary>The scene title and the raid arrow.</summary>
    public CinemaScreen Screen { get; private set; } = null!;

    /// <summary>The letter card.</summary>
    public LetterCard Letter { get; private set; } = null!;

    /// <summary>The herald's line in the news column.</summary>
    public HeraldBar Herald { get; private set; } = null!;

    /// <summary>
    /// The news column the letter and the herald stand in (step 2 wave 2.6c, UX-17): the game's (Main/Overlay/Root/Toasts), or one the
    /// director makes for a game scene outside the main scene (the smoke tests).
    /// </summary>
    public ToastHost Column { get; private set; } = null!;

    /// <summary>The chronicle (H): the page «Хроника» of the window «Летопись».</summary>
    public ChroniclePane Book { get; private set; } = null!;

    /// <summary>The family album (VIS-34): a picture at a new era and at a beaten raid, and the photo mode's pictures.</summary>
    public PhotoAlbum Album { get; private set; } = null!;

    /// <summary>The names the player gave the regiments (step 4, wave 4.18; a companion file like the chronicle).</summary>
    public RegimentNames Names { get; } = new();

    /// <summary>The photo mode (VIS-34, F12).</summary>
    public PhotoMode Photo { get; private set; } = null!;

    /// <summary>Every letter shown since the game started, oldest first (the tab «Письма» of the chronicle).</summary>
    public IReadOnlyList<LetterRecord> Letters => _letters;

    private readonly List<LetterRecord> _letters = [];

    /// <summary>The planner (the editing rules), or null without data.</summary>
    public MomentPlanner? Planner => _planner;

    /// <summary>The director of the running game, or null (none, or it is switched off).</summary>
    public static MomentDirector? Active { get; private set; }

    /// <summary>
    /// True when the running director tells the player about <paramref name="kind"/> itself — by the herald, a letter or a scene
    /// (wave 1a: the toasts of the same event step aside, so nothing is said twice). False without a director, when it is off
    /// or when the data keeps the kind to the chronicle; newcomers past the first few are only chronicled, so the director
    /// toasts them itself (<see cref="Take"/>).
    /// </summary>
    public static bool Covers(MomentKind kind) =>
        Active is { Enabled: true, _data: { } data } && data.LevelOf(kind) >= CinemaFile.HeraldLevel;

    /// <summary>Remembers the host and the game; returns itself, to be added to the game.</summary>
    public MomentDirector Attach(SimulationHost host, GameRoot root)
    {
        _host = host;
        _root = root;
        Name = nameof(MomentDirector);
        return this;
    }

    public override void _Ready()
    {
        _data = CinemaConfig.Shared;
        if (_data is not null)
        {
            _planner = new MomentPlanner(_data) { Level = UserSettings.Cinema, RaidAutoPause = UserSettings.RaidAutoPause };
            _chronicle = new Chronicle(_data.ChronicleLimit);
        }

        UserSettings.CinemaChanged += OnSettingsChanged;
        Active = this;
        Screen = new CinemaScreen();
        AddChild(Screen);
        // Step 2 wave 2.6c (UX-17): the letter and the herald are rows of the one news column on the right — the letter pinned under the
        // critical messages, the herald under it — no strip and no card in the middle of the screen.
        Herald = new HeraldBar();
        Letter = new LetterCard();
        Column = _root?.GetParent()?.GetNodeOrNull<ToastHost>(ToastHost.MainPath) ?? OwnColumn();
        Column.Adopt(Letter, pinned: true);
        Column.Adopt(Herald, pinned: false);

        // The chronicle lives in the window «Летопись»; a game without it keeps a pane of its own, out of sight.
        if (_root?.GetNodeOrNull<HeroWindow>("Ui/Root/HeroWindow") is { } hub)
        {
            Book = hub.Chronicle;
        }
        else
        {
            Book = new ChroniclePane { Name = "Chronicle", Visible = false };
            (_root?.GetNodeOrNull<UiRoot>("Ui/" + UiRoot.NodeName) ?? (Node)Column).AddChild(Book);
        }

        Album = new PhotoAlbum { Name = nameof(PhotoAlbum) };
        AddChild(Album);
        Photo = new PhotoMode().Attach(_host, this, () => Camera, Album);
        AddChild(Photo);
        Book.Album = Album;
        Book.Book = _chronicle;
        Book.Names = Names; // step 4, wave 4.18 (A3-28): the regiments' names of the player
        Book.Letters = () => _letters;
        Book.LetterShowRequested += (x, y) =>
        {
            Book.Close();
            Look(x, y);
        };
        Herald.LookRequested += card => Look(card.Moment.X, card.Moment.Y);
        Letter.Closed += OnLetterClosed;
        Letter.ShowRequested += () =>
        {
            if (Letter.Card?.Moment is { HasPlace: true } m)
            {
                Letter.Close();
                Look(m.X, m.Y);
            }
        };
        Letter.ExtraRequested += OnLetterExtra;
        Book.ShowRequested += entry =>
        {
            Book.Close();
            Look(entry.X, entry.Y);
        };
        if (_host is not null)
        {
            Book.Bind(_host);
        }

        OnSettingsChanged();
        if (_data is not null && Camera is { } camera)
        {
            camera.ConfigureShake(_data.Shake.MaxPixels, _data.Shake.DecayPerSecond, _data.Shake.Frequency);
        }
    }

    // A game scene outside the main scene (the smoke tests) has no news column: the director makes one on a layer over the game, watching
    // the game's windows and minimap.
    private ToastHost OwnColumn()
    {
        var layer = new CanvasLayer { Name = "News", Layer = ColumnLayer };
        AddChild(layer);
        var column = new ToastHost { Name = "Toasts" };
        UiRoot.Attach(layer).AddChild(column);
        if (_root?.GetNodeOrNull("Ui/" + UiRoot.NodeName) is { } ui)
        {
            column.Bind(ui);
        }

        return column;
    }

    public override void _ExitTree()
    {
        UserSettings.CinemaChanged -= OnSettingsChanged;
        if (Active == this)
        {
            Active = null;
        }

        if (_scene is not null)
        {
            FinishScene(skipped: true);
        }

        SaveChronicle();
    }

    public override void _Process(double delta)
    {
        PumpSketch();
        Advance(delta);
    }

    // Step 3b wave 3б.17 (VIS-31): the sketch of a camp found goes to the family album, drawn in ink on a sheet of parchment in a viewport of its own
    // (the picture of the letter's sketch, a page of the album). Nothing in a window without a screen to draw to (the headless smoke).
    private void KeepSketch(Moment m)
    {
        if (!PhotoAlbum.CanCapture || m.Numbers.Count == 0 || LetterCard.SketchOf?.Invoke((int)m.Numbers[0]) is not { } sketch || _sketchPort is not null)
        {
            return;
        }

        var port = new SubViewport
        {
            Name = "SketchPort",
            Size = new Vector2I(AlbumRules.Width, AlbumRules.Height),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            TransparentBg = false,
        };
        var view = new CampSketchView { Paper = SketchPaper, Sketch = sketch, Size = new Vector2(AlbumRules.Width, AlbumRules.Height) };
        port.AddChild(view);
        AddChild(port);
        _sketchPort = port;
        _sketchTick = m.Tick;
        _sketchFrames = 3;
    }

    private void PumpSketch()
    {
        if (_sketchPort is null || --_sketchFrames > 0)
        {
            return;
        }

        Album.Save(_sketchPort.GetTexture().GetImage(), _sketchTick);
        _sketchPort.QueueFree();
        _sketchPort = null;
    }

    /// <summary>
    /// One frame (smoke tests call it directly): reads the new moments, runs the scene or starts the next one, shows the next
    /// letter, points the raid arrow and writes the chronicle now and then.
    /// </summary>
    public void Advance(double delta)
    {
        if (!Enabled || _host is not { IsRunning: true } host || host.Simulation.World is null || _data is null || _planner is null)
        {
            return;
        }

        _now += delta;
        Simulation sim = host.Simulation;
        if (!ReferenceEquals(sim, _seen))
        {
            Adopt(sim);
        }

        _moments.Clear();
        _watcher.Collect(sim, _moments);
        foreach (Moment m in _moments)
        {
            Take(sim, m);
        }

        if (_scene is not null)
        {
            StepScene((float)delta);
        }
        else if (_pending.Count > 0 && !Photo.IsOn && !Album.IsCapturing && (!Letter.Visible || _pending[0].How == Presentation.Scene))
        {
            // A scene does not wait behind an open letter: the letter closes (its words are in the chronicle) and gives the
            // pause back before the scene takes it.
            Letter.Close();
            ShowNext();
        }

        ShakeOnBreach(sim);
        PointRaidArrow(sim);
        _sinceSave += delta;
        if (_dirty && _sinceSave >= SaveEverySeconds)
        {
            SaveChronicle();
        }
    }

    /// <summary>
    /// Shows <paramref name="m"/> as if the simulation had just reported it (review shots and smoke tests: a new era or a victory
    /// cannot be waited for there). Does nothing without data or a running game.
    /// </summary>
    public void Show(Moment m)
    {
        ArgumentNullException.ThrowIfNull(m);
        if (_host is { IsRunning: true } host && _planner is not null)
        {
            if (!ReferenceEquals(host.Simulation, _seen))
            {
                Adopt(host.Simulation);
                _moments.Clear();
                _watcher.Collect(host.Simulation, _moments);
            }

            Take(host.Simulation, m);
        }
    }

    /// <summary>Skips the scene playing (a click or Esc): the camera, the HUD, the pause and the input come back at once.</summary>
    public void Skip()
    {
        if (_scene is not null)
        {
            ScenesSkipped++;
            FinishScene(skipped: true);
        }
    }

    // A click or Esc during a scene skips it and goes no further (the world does not get the click).
    public override void _Input(InputEvent @event)
    {
        if (_scene is null)
        {
            return;
        }

        if (@event is InputEventMouseButton { Pressed: true } or InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape or Key.Space or Key.Enter })
        {
            Skip();
            GetViewport().SetInputAsHandled();
        }
    }

    private WorldCamera? Camera => _root?.View?.Camera;

    /// <summary>
    /// Iteration 2 (Б3, 03_combat_design §2.4): a wall or a tower broken through shakes the camera as hard as a broken gate of the
    /// town (the trauma of <see cref="MomentKind.GateBroken"/> in <c>cinema.json</c>; none with the cinema off, so the shake can be
    /// turned off). The breach is no moment of its own: the gate that follows it is.
    /// </summary>
    private void ShakeOnBreach(Simulation sim)
    {
        GameWorld world = sim.World!;
        foreach (CombatEvent e in world.CombatEvents)
        {
            if (e.Sequence > _lastBreach && e.Kind == CombatEventKind.WallBreached && _planner!.TraumaOf(MomentKind.GateBroken) is > 0 and var trauma)
            {
                Camera?.AddTrauma(trauma);
            }
        }

        _lastBreach = world.LastCombatEventSequence;
    }

    // A new simulation (a new game, a load): the chronicle of that game is read and cut to its tick; nothing old is replayed.
    private void Adopt(Simulation sim)
    {
        if (_scene is not null)
        {
            FinishScene(skipped: true);
        }

        SaveChronicle();
        _seen = sim;
        _lastBreach = sim.World?.LastCombatEventSequence ?? 0;
        _watcher.RumourTicks = (_data?.RaidRumourHours ?? 0) * TicksPerHour(sim);
        _watcher.Lesson = Ui.AdvisorConfig.Shared?.FirstRaid; // step 4, wave 4.3 (A2-28): the lesson's letter says whether the storage stood walled
        _pending.Clear();
        Letter.Close();
        Herald.Clear();
        _chronicle.Clear();
        _letters.Clear();
        _chroniclePath = _host is { SaveDirectory.Length: > 0 } host && sim.World is { } world
            ? System.IO.Path.Combine(host.SaveDirectory, Chronicle.FileName(sim.Seed, world.Size))
            : string.Empty;
        _pictureDue = -1;
        Names.Open(_chroniclePath.Length > 0 ? System.IO.Path.Combine(_host!.SaveDirectory, RegimentNames.FileName(sim.Seed, sim.World!.Size)) : string.Empty);
        Album.Open(_chroniclePath.Length > 0 ? System.IO.Path.Combine(_host!.SaveDirectory, AlbumRules.FolderName(sim.Seed, sim.World!.Size)) : string.Empty, sim.Tick);
        if (sim.Tick > 0 && _chroniclePath.Length > 0 && System.IO.File.Exists(_chroniclePath))
        {
            try
            {
                _chronicle.Load(System.IO.File.ReadAllText(_chroniclePath));
                _chronicle.TrimAfter(sim.Tick);
            }
            catch (Exception e) when (e is IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
            {
                GD.PushWarning($"Cinema: the chronicle {_chroniclePath} could not be read ({e.Message}); a new one begins.");
                _chronicle.Clear();
            }
        }

        _dirty = false;
    }

    // One moment: into the chronicle, a shake, and the herald, a letter or a scene.
    private void Take(Simulation sim, Moment m)
    {
        MomentCard card = MomentText.For(m, Construction.CurrentEra(sim).Id, TicksPerHour(sim), sim.Content);
        if (card.Chronicle is not null)
        {
            CalendarDate date = sim.Calendar.At(Math.Max(0, m.Tick));
            _chronicle.Add(new ChronicleEntry(m.Tick, date.Year, date.Season, date.DayOfSeason, card.Chronicle, card.Mark, m.X, m.Y));
            _dirty = true;
        }

        float trauma = _planner!.TraumaOf(m.Kind);
        if (trauma > 0 && m.Kind != MomentKind.RaidArrived)
        {
            Camera?.AddTrauma(trauma);
        }

        Presentation how = _planner.Plan(card, _now);
        if (Pictured(m.Kind) && (how != Presentation.Scene || Camera is null))
        {
            // VIS-34: without a scene the picture is the world as it is now; a scene takes it at its peak (StartScene).
            Album.Request(m.Tick);
        }

        if (m.Kind == MomentKind.RaidRumour && how >= Presentation.Herald)
        {
            Sound.UiSounds.Play(Sound.AudioEventKeys.RaidRumour); // far war drums under the rumour (wave 1a)
        }
        else if (m.Kind == MomentKind.ResidentArrived && how == Presentation.Chronicle)
        {
            // Past the first newcomers the herald keeps quiet; the toast still says somebody came (the toasts step aside for the director).
            _host!.ShowToast(ResidentMessages.ArrivedKey);
        }

        switch (how)
        {
            case Presentation.Herald:
                Herald.Say(card);
                if (_planner.Pauses(card, how))
                {
                    _host!.Scheduler.IsPaused = true;
                }

                break;
            case Presentation.Letter:
                _pending.Add((card, how));
                break;
            case Presentation.Scene:
                if (MomentText.IsCampFound(m) && (ForcedFoundMap ?? FoundMapOf(sim, m)) is { } way)
                {
                    // The scout's way is read now, while he is still on it: by the time the scene plays he may be home.
                    _foundMaps[card] = way;
                }

                // A scene goes before the letters waiting (the horde does not wait behind a caravan).
                int at = _pending.FindIndex(p => p.How != Presentation.Scene);
                _pending.Insert(at < 0 ? _pending.Count : at, (card, how));
                break;
        }
    }

    private void ShowNext()
    {
        (MomentCard card, Presentation how) = _pending[0];
        _pending.RemoveAt(0);
        // Step 3b wave 3б.17: the quiet scenes of the search never take the screen in a battle: its letter comes at once instead.
        bool inBattle = _root?.InputState.BattleActive == true && card.Moment.Kind is MomentKind.RaidRetreated or MomentKind.CampaignReport;
        if (how == Presentation.Scene && Camera is not null && !inBattle)
        {
            StartScene(card);
        }
        else if (card.HasLetter)
        {
            ShowLetter(card, _planner!.Pauses(card, Presentation.Letter));
        }
    }

    private void ShowLetter(MomentCard card, bool pause)
    {
        // Step 2 wave 2.6c (CUT-33): no bell in the raid's letter — the warning raises the alarm by itself.
        string extra = card.Moment.Kind == MomentKind.CaravanArrived ? "letter.button.trade" : string.Empty;
        _letterPaused = pause;
        if (pause)
        {
            _letterWasPaused = _host!.Scheduler.IsPaused;
            _host.Scheduler.IsPaused = true;
        }

        // Q28 (VIS-26): a letter about a raid on the player carries the shield of the camp it comes from.
        Letter.Crest.Arms = card.Moment.Kind is MomentKind.RaidRumour or MomentKind.RaidWarning or MomentKind.RaidArrived or MomentKind.RaidDefeated
            or MomentKind.RaidRetreated && _host?.Simulation is { } raidSim
            ? ClanCrest.OfRaidOnPlayer(raidSim, card.Moment.Tick, card.Moment.AtTick)
            : null;
        Letter.Crest.Family = FamilyArmsStore.Current; // step 4 wave 4.8 (VIS-15): the seal of the family on every letter
        Letter.Present(card, extra, UserSettings.InstantText, _data!.Timing.TypeCharsPerSecond);
        LettersShown++;
        if (MomentText.IsCampFound(card.Moment))
        {
            KeepSketch(card.Moment);
        }

        if (_host?.Simulation is { } sim)
        {
            CalendarDate date = sim.Calendar.At(Math.Max(0, card.Moment.Tick));
            _letters.Add(new LetterRecord(date.Year, date.Season, date.DayOfSeason, card));
        }
    }

    private void OnLetterClosed()
    {
        if (_letterPaused && _host is not null)
        {
            _host.Scheduler.IsPaused = _letterWasPaused;
        }

        _letterPaused = false;
    }

    private void OnLetterExtra()
    {
        if (Letter.Card?.Moment.Kind == MomentKind.CaravanArrived)
        {
            _root?.Hubs.Open(GameRoot.StoragePage); // the caravan's exchange is on «Склад» of «Город»
        }

        Letter.Close();
    }

    // The scene: pause, hide the HUD, bars in, title, then the shots of its kind on a timeline.
    private void StartScene(MomentCard card)
    {
        WorldCamera camera = Camera!;
        CinemaTiming t = _data!.Timing;
        SimulationHost host = _host!;
        Simulation sim = host.Simulation;
        _scene = card;
        _sceneElapsed = 0;
        _nextStep = 0;
        _endRequested = false;
        _sceneMax = t.MaxSceneSeconds;
        _mapSeconds = 0f;
        _steps.Clear();
        ScenesPlayed++;
        _sceneWasPaused = host.Scheduler.IsPaused;
        host.Scheduler.IsPaused = true;
        host.InputBlocked = true;
        SetHudHidden(true);
        camera.BeginShots();
        camera.SetLetterbox(true, t.LetterboxFraction, t.LetterboxSeconds);
        Moment m = card.Moment;
        Vector2 place = m.HasPlace ? TileWorld(m.X, m.Y) : camera.Position;
        Atmosphere? atmosphere = _root?.View?.Atmosphere;
        float? pictureAt = null;
        switch (m.Kind)
        {
            case MomentKind.FirstDawn:
                // Close on the hero, then a slow pull-back while the warm light of the morning fades to the day's.
                Vector2 hero = camera.FollowProvider?.Invoke() ?? place;
                camera.CenterOnWorld(hero);
                camera.SetZoom(WorldCamera.Steps[^1]);
                _steps.Add((0f, () => camera.PlayShot(hero, 2f, t.DawnSeconds)));
                _sceneLength = t.DawnSeconds;
                SetSceneTone(atmosphere, AtmosphereState.Victory);
                break;
            case MomentKind.RaidArrived:
                // VIS-07: closer, and at the horde itself when it is already out of the mist.
                camera.AddTrauma(_planner!.TraumaOf(m.Kind));
                Vector2 horde = m.HasPlace ? TileWorld(SceneAim.Horde((m.X, m.Y), EnemyTiles(sim), t.HornAimTiles)) : place;
                _steps.Add((0f, () => camera.PlayShot(horde, t.HornZoom, t.ShotInSeconds)));
                _steps.Add((t.ShotInSeconds + t.ShotHoldSeconds, () => camera.EndShots(t.ShotOutSeconds)));
                _sceneLength = t.ShotInSeconds + t.ShotHoldSeconds + t.ShotOutSeconds;
                SetSceneTone(atmosphere, AtmosphereState.Siege);
                break;
            case MomentKind.RaidRetreated:
                // Step 3b wave 3б.17 (VIS-27): the clues of the raid that went away — the gate and its footprints, the dropped shield, the crows.
                PlayClues(card, camera, t);
                SetSceneTone(atmosphere, AtmosphereState.Victory);
                break;
            case MomentKind.CampaignReport:
                // Step 3b wave 3б.17 (VIS-31): the camp is found — the scout's way on a sheet, then the camp at dawn.
                PlayFound(card, camera, t, place);
                SetSceneTone(atmosphere, AtmosphereState.Victory);
                break;
            case MomentKind.ChiefDuel:
                // Step 4, wave 4.14 (A3-33): close on the hall where the two chiefs fight, held to the scene's length, then back (a click skips it).
                CinemaScenes duel = _data!.Scenes;
                _sceneMax = duel.DuelSeconds;
                float hold = duel.DuelSeconds - duel.DuelGlideSeconds - t.ShotOutSeconds;
                _steps.Add((0f, () => camera.PlayShot(place, duel.DuelZoom, duel.DuelGlideSeconds)));
                _steps.Add((duel.DuelGlideSeconds + hold, () => camera.EndShots(t.ShotOutSeconds)));
                _sceneLength = duel.DuelSeconds;
                camera.AddTrauma(_planner!.TraumaOf(m.Kind));
                SetSceneTone(atmosphere, m.Reason == Core.Factions.ChiefHallRules.WonReason ? AtmosphereState.Victory : AtmosphereState.Siege);
                break;
            case MomentKind.EraReached:
                float orbit = t.OrbitPoints * t.OrbitSecondsPerPoint;
                if (Construction.GetTerritory(sim) is { } territory)
                {
                    int before = PreviousRadius(sim.Content, m.EraId, territory.Radius);
                    PlayWave(territory.CenterX, territory.CenterY, before, territory.Radius, orbit + t.ShotOutSeconds);
                    // VIS-07: the flight keeps close to the town (cinema.json eraRingFraction, eraZoom).
                    float ring = Math.Max(4f, territory.Radius * t.EraRingFraction);
                    for (int i = 0; i < t.OrbitPoints; i++)
                    {
                        float a = (MathF.Tau * i / t.OrbitPoints) + (MathF.PI / 4);
                        Vector2 point = TileWorld((int)(territory.CenterX + (MathF.Cos(a) * ring)), (int)(territory.CenterY + (MathF.Sin(a) * ring)));
                        _steps.Add((i * t.OrbitSecondsPerPoint, () => camera.PlayShot(point, t.EraZoom, t.OrbitSecondsPerPoint)));
                    }
                }

                _steps.Add((orbit, () => camera.EndShots(t.ShotOutSeconds)));
                _sceneLength = orbit + t.ShotOutSeconds;
                SetSceneTone(atmosphere, AtmosphereState.Victory);
                break;
            default:
                // The victory: a pull-back over the settlement in the gold of the day.
                float glide = Math.Max(0.2f, t.VictorySeconds - t.ShotOutSeconds);
                _steps.Add((0f, () => camera.PlayShot(place, 1f, glide)));
                _sceneLength = glide;
                // Q29 (VIS-27): then down to the clues of the raid — the trail into the forest, the dropped shield, the crows going.
                if (m.Kind == MomentKind.RaidDefeated && _root?.View?.Ambient.LookAtClues() is { } clues)
                {
                    pictureAt = glide - PicturePeakLead;
                    _steps.Add((glide, () => camera.PlayShot(clues, ClueZoom, ClueGlideSeconds)));
                    _sceneLength += ClueGlideSeconds + ClueHoldSeconds;
                }

                _steps.Add((_sceneLength, () => camera.EndShots(t.ShotOutSeconds)));
                _sceneLength += t.ShotOutSeconds;
                SetSceneTone(atmosphere, AtmosphereState.Victory);
                break;
        }

        if (Pictured(m.Kind))
        {
            // VIS-34: the picture at the scene's peak — the last shot before the camera glides home (the ring round the town, the
            // pull-back over the settlement; with the clues of a raid, before the camera leaves the settlement for them); a skipped
            // scene takes it as it ends.
            _pictureDue = m.Tick;
            float peak = pictureAt ?? Math.Max(0f, (_steps.Count > 0 ? _steps[^1].At : _sceneLength) - PicturePeakLead);
            int at = _steps.FindIndex(s => s.At > peak);
            _steps.Insert(at < 0 ? _steps.Count : at, (peak, TakeScenePicture));
        }

        Screen.CharsPerSecond = t.TypeCharsPerSecond;
        Screen.Instant = UserSettings.InstantText;
        Screen.ShowTitle(LineText.Of(card.Title), LineText.Of(card.Subtitle), _sceneLength + t.TitleSeconds);
        StepScene(0f);
    }

    // Step 3b wave 3б.17 (VIS-27): the clues scene. The camera goes to the footprints at the gate (the title says which way they lead), to the dropped
    // shield (when one lies there) and after the crows, a line of its own over each; then home. Without clues to look at (the lowest quality draws no
    // small things) it stays on the town for as long as the gate would have been held.
    private void PlayClues(MomentCard card, WorldCamera camera, CinemaTiming t)
    {
        CinemaScenes s = _data!.Scenes;
        _sceneMax = s.ClueSeconds;
        AmbientFx? ambient = _root?.View?.Ambient;
        ambient?.LookAtClues();
        Moment m = card.Moment;
        TextLine heading = TextLine.Of("title.clues.sub", TextArg.Key(MomentText.ToKey(ambient?.Clues is { } at ? ClueSceneRules.Heading(at) : m.Direction)));
        if (ambient?.ClueGatePoint is not { } gate || ambient.Clues is not { } site)
        {
            Vector2 town = m.HasPlace ? TileWorld(m.X, m.Y) : camera.Position;
            _steps.Add((0f, () => camera.PlayShot(town, 1f, s.ClueGlideSeconds)));
            _steps.Add((s.ClueGlideSeconds + s.ClueGateSeconds, () => camera.EndShots(t.ShotOutSeconds)));
            _sceneLength = s.ClueGlideSeconds + s.ClueGateSeconds + t.ShotOutSeconds;
            return;
        }

        bool shield = ambient.ClueShieldPoint is not null;
        IReadOnlyList<ClueShot> shots = ClueSceneRules.Shots(s, shield);
        foreach (ClueShot shot in shots)
        {
            (Vector2 target, TextLine line) = shot.Frame switch
            {
                ClueFrame.Gate => (gate, heading),
                ClueFrame.Shield => (ambient.ClueShieldPoint!.Value, m.Clan.Length > 0
                    ? TextLine.Of("title.clues.shield", TextArg.Key(MomentText.ClanKey(m.Clan))) : TextLine.Of("title.clues.shield_plain")),
                _ => (ambient.ClueFlightPoint(s.ClueFlightTiles) ?? gate, TextLine.Of("title.clues.crows")),
            };
            _steps.Add((shot.At, () =>
            {
                camera.PlayShot(target, s.ClueZoom, shot.Glide);
                Screen.ShowTitle(LineText.Of(card.Title), LineText.Of(line), shot.Glide + shot.Stay);
            }));
        }

        float end = ClueSceneRules.EndOfShots(shots);
        _steps.Add((end, () => camera.EndShots(t.ShotOutSeconds)));
        _sceneLength = end + t.ShotOutSeconds;
        _ = site;
    }

    // Step 3b wave 3б.17 (VIS-31): the scene «Лагерь найден». First the sheet with the way of the scout (when his way was read when the word came),
    // inked in while the title stands; then the camera glides to the camp, whose shield stands over it, in the gold of the morning.
    private void PlayFound(MomentCard card, WorldCamera camera, CinemaTiming t, Vector2 camp)
    {
        CinemaScenes s = _data!.Scenes;
        _sceneMax = s.FoundSeconds;
        float at = 0f;
        if (_foundMaps.Remove(card, out FoundMap? way))
        {
            _mapSeconds = s.FoundMapSeconds;
            at = s.FoundMapSeconds;
            _steps.Add((0f, () => Screen.Map.Present(way, Tr("title.found.lost"))));
            _steps.Add((at, Screen.Map.Clear));
        }

        _steps.Add((at, () =>
        {
            camera.PlayShot(camp, s.FoundZoom, s.FoundGlideSeconds);
            Screen.ShowTitle(LineText.Of(card.Title), LineText.Of(card.Subtitle), s.FoundGlideSeconds + s.FoundCampSeconds);
        }));
        float end = at + s.FoundGlideSeconds + s.FoundCampSeconds;
        _steps.Add((end, () => camera.EndShots(t.ShotOutSeconds)));
        _sceneLength = end + t.ShotOutSeconds;
    }

    // The scout's way for the map: his tiles from where he walks on the track, home and the camp; null when his trip is gone or has no way.
    private static FoundMap? FoundMapOf(Simulation sim, Moment m)
    {
        if (sim.World is not { } world || m.Numbers.Count == 0)
        {
            return null;
        }

        int camp = (int)m.Numbers[0];
        ScoutTrip? trip = world.Scouting.Trips.FirstOrDefault(x => x.Settlement == camp && x.PathTiles.Count > 0);
        if (trip is null || !StrategicSettlements.TryGet(world, camp, out SettlementRecord record))
        {
            return null;
        }

        int size = world.Size;
        int home = Construction.GetTerritory(sim) is { } territory ? (territory.CenterY * size) + territory.CenterX : trip.PathTiles[0];
        bool lost = world.FactionEvents.Any(e => e.Kind == FactionEventKind.RaidTrack && e.Reason == Scouting.TrackLostTrail && e.Settlement == camp);
        return FoundSceneRules.Layout(trip.PathTiles, home, (record.Y * size) + record.X, size, lost);
    }

    private void StepScene(float delta)
    {
        _sceneElapsed += delta;
        while (_nextStep < _steps.Count && _steps[_nextStep].At <= _sceneElapsed)
        {
            _steps[_nextStep++].Do();
        }

        if (_mapSeconds > 0f && Screen.Map.Visible)
        {
            Screen.Map.Progress = _sceneElapsed / (_mapSeconds * MapInkShare);
        }

        WorldCamera? camera = Camera;
        bool done = _sceneElapsed >= _sceneLength && (camera is null || !camera.IsShotPlaying);
        if (done && camera is { InScene: true } && !_endRequested)
        {
            // The last step glided back already or the scene had none: give the camera back now.
            _endRequested = true;
            camera.EndShots(0.01f);
            return;
        }

        if (done || _sceneElapsed >= _sceneMax + SceneGrace)
        {
            FinishScene(skipped: false);
        }
    }

    // Gives everything back: the camera (at once if a shot still runs), the bars, the HUD, the pause, the input, the tone; the
    // scene's letter comes next.
    private void FinishScene(bool skipped)
    {
        MomentCard card = _scene!;
        _scene = null;
        _steps.Clear();
        _mapSeconds = 0f;
        Screen.Map.Clear();
        if (Camera is { } camera)
        {
            if (camera.InScene || camera.IsShotPlaying)
            {
                camera.CancelShots();
            }

            camera.SetLetterbox(false, _data?.Timing.LetterboxFraction ?? 0f, skipped ? 0f : _data?.Timing.LetterboxSeconds ?? 0f);
        }

        if (skipped)
        {
            Screen.HideTitle();
        }

        SetHudHidden(false);
        SetSceneTone(_root?.View?.Atmosphere, null);
        TakeScenePicture();
        if (_host is not null)
        {
            _host.InputBlocked = false;
            _host.Scheduler.IsPaused = _sceneWasPaused;
        }

        if (card.HasLetter && _data is not null)
        {
            _pending.Insert(0, (card, Presentation.Letter));
        }
    }

    // VIS-34: the moments the family album keeps a picture of.
    private static bool Pictured(MomentKind kind) => kind is MomentKind.EraReached or MomentKind.RaidDefeated;

    // The scene's picture, once: at its peak, or as it ends when it was skipped before.
    private void TakeScenePicture()
    {
        if (_pictureDue >= 0)
        {
            Album.Request(_pictureDue);
            _pictureDue = -1;
        }
    }

    private static void SetSceneTone(Atmosphere? atmosphere, AtmosphereState? state)
    {
        if (atmosphere is not null)
        {
            atmosphere.SceneState = state;
        }
    }

    private void SetHudHidden(bool hidden)
    {
        if (_root?.GetNodeOrNull<CanvasLayer>("Ui") is { } ui)
        {
            ui.Visible = !hidden;
        }

        Column.Visible = !hidden;
    }

    private void PlayWave(int x, int y, int from, int to, float seconds)
    {
        if (_root?.View is not { } view)
        {
            return;
        }

        TerritoryWave wave = view.GetNodeOrNull<TerritoryWave>(nameof(TerritoryWave)) ?? new TerritoryWave { Name = nameof(TerritoryWave) };
        if (wave.GetParent() is null)
        {
            view.AddChild(wave);
        }

        wave.Play(x, y, from, to, seconds);
    }

    // The arrow at the edge while a raid on the player is announced and not yet on the map (hidden during a scene).
    private void PointRaidArrow(Simulation sim)
    {
        PartyRecord? next = null;
        foreach (PartyRecord party in sim.World!.Factions.Parties)
        {
            if (party.Target == Building.PlayerSettlement && party.State is PartyState.Gathering or PartyState.Marching
                && sim.Tick >= party.WarnTick && party.EntryTile >= 0)
            {
                next = party;
                break;
            }
        }

        if (next is null || _scene is not null || Camera is not { } camera)
        {
            Screen.PointAt(null, 0, 0);
            return;
        }

        int size = sim.World.Size;
        Vector2 screen = camera.WorldToScreen(TileWorld(next.EntryTile % size, next.EntryTile / size));
        long minutes = Math.Max(0, next.ArriveTick - sim.Tick) * 60 / Math.Max(1, TicksPerHour(sim));
        Screen.PointAt(screen, minutes, _data!.Timing.EdgeArrowMargin);
    }

    private void Look(int x, int y)
    {
        if (x >= 0 && y >= 0)
        {
            Camera?.CenterOnTile(x, y);
        }
    }

    private void OnSettingsChanged()
    {
        if (_planner is not null)
        {
            _planner.Level = UserSettings.Cinema;
            _planner.RaidAutoPause = UserSettings.RaidAutoPause;
        }

        if (_data is not null && Herald is not null)
        {
            Herald.Instant = UserSettings.InstantText;
            Herald.CharsPerSecond = _data.Timing.TypeCharsPerSecond;
            Herald.HoldSeconds = _data.Timing.HeraldSeconds;
        }
    }

    private void SaveChronicle()
    {
        _sinceSave = 0;
        if (!_dirty || _chroniclePath.Length == 0)
        {
            return;
        }

        _dirty = false;
        try
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_chroniclePath)!);
            System.IO.File.WriteAllText(_chroniclePath, _chronicle.ToJson());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"Cinema: the chronicle {_chroniclePath} could not be written ({e.Message}).");
        }
    }

    // The territory radius of the era before `eraId` (the ring starts there); the current radius when there is none.
    private static int PreviousRadius(ContentCatalog content, string eraId, int current)
    {
        EraDef? era = content.Eras.FirstOrDefault(e => e.Id == eraId);
        EraDef? before = era is null ? null : content.Eras.LastOrDefault(e => e.Order < era.Order);
        return before?.TerritoryRadius ?? Math.Max(1, current / 2);
    }

    private static long TicksPerHour(Simulation sim) => Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);

    // VIS-07: the tiles of the living enemy fighters the player can see (the mist hides the rest from the shot as well).
    private static List<(int X, int Y)> EnemyTiles(Simulation sim)
    {
        List<(int X, int Y)> tiles = [];
        if (sim.World is not { } world)
        {
            return tiles;
        }

        ReadOnlySpan<Core.Entities.EntityId> entities = world.Combatants.Entities;
        Span<Combatant> fighters = world.Combatants.Values;
        for (int i = 0; i < entities.Length; i++)
        {
            if (fighters[i].Hp > 0 && FactionRules.IsHostile(sim, FactionIds.Player, fighters[i].Faction)
                && sim.Positions.TryGet(entities[i], out Core.Entities.Position p) && world.Fog.GetState(p.TileX, p.TileY) != Core.Fog.FogState.Unknown)
            {
                tiles.Add((p.TileX, p.TileY));
            }
        }

        return tiles;
    }

    private static Vector2 TileWorld((int X, int Y) tile) => TileWorld(tile.X, tile.Y);

    private static Vector2 TileWorld(int x, int y)
    {
        (int px, int py) = IsoProjection.TileCenter(x, y);
        return new Vector2(px, py);
    }
}
