using Game.Menu;
using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Game.World;
using Godot;

namespace Game.Gameplay;

/// <summary>
/// The running game: the world view and the minimap (from <c>res://World</c>), the HUD, the developer
/// console and the pause menu. It rebinds the views whenever the host swaps the simulation (load, console <c>load</c>).
/// Every panel of the UI layer lives under its <see cref="Ui.Kit.UiRoot"/> (<c>Ui/Root</c>: the shared <see cref="UiTheme"/> and
/// the interface scale; ADR 0032); the minimap slot is sized from <see cref="MinimapLayout"/>.
/// </summary>
public partial class GameRoot : Node
{
    /// <summary>Scene of the world view (owned by the rendering code).</summary>
    public const string WorldViewScene = "res://World/WorldView.tscn";

    /// <summary>Scene of the minimap (owned by the rendering code).</summary>
    public const string MinimapScene = "res://World/MinimapView.tscn";

    private SimulationHost? _host;
    private WorldView? _worldView;
    private MinimapView? _minimapView;
    private Control _errorPanel = null!;
    private EntityLayer? _entities;
    private FloatingText? _floatingText;
    private PlayerInput? _playerInput;
    private ResidentLayer? _residents;
    private CombatLayer? _combat;
    private SiegeLayer? _siege;
    private CampaignLayer? _campaign;
    private CaravanLayer? _caravan;
    private OutpostCartLayer? _outpostCarts;
    private Bodies? _bodies;
    private AmbientLife? _animals;
    private StreetLife? _street;
    private WeatherFx? _weather;
    private LifeFx? _lifeFx;
    private CreatureShadows? _creatureShadows;
    private ResidentPicker? _residentPicker;
    private ResidentMessages? _residentMessages;
    private RaidPanel? _raidPanel;
    private PartyOutcomePanel? _outcome;
    private CommandMode? _commandMode;
    private SelectionBar? _selectionBar;
    private CommandOverlay? _commandOverlay;
    private SquadStrip? _squadStrip;
    private TravelToasts? _travelToasts;
    private ArmyPane? _army;
    private FactionsPane? _factions;
    private HubKeys? _hubKeys;
    private Ui.Assignments.AssignmentsPanel? _assignments;
    private ResidentPlates? _plates;
    private TrailSign? _trailSign;
    private SmokeSign? _smokeSign;
    private RaidReviewCard? _reviewCard;
    private World.RaidReviewOverlay? _reviewOverlay;
    private CampaignNews? _campaignNews;
    private MorningNews? _morningNews;
    private InputMode _modeBeforeMap = InputMode.Hero;
    private FootprintOverlay? _overlay;
    private string? _hoveredBuilding;

    /// <summary>Flags shared by the world input handlers (hero control, build mode, inspector).</summary>
    public GameInputState InputState { get; } = new();

    /// <summary>The building selected on the map.</summary>
    public BuildingSelection Selection { get; } = new();

    /// <summary>The resident selected on the map.</summary>
    public ResidentSelection ResidentSelection { get; } = new();

    /// <summary>The residents drawn on the map, or null when the world view is missing.</summary>
    public ResidentLayer? ResidentLayer => _residents;

    /// <summary>The hero on the map, or null without a world view.</summary>
    public EntityLayer? HeroLayer => _entities;

    /// <summary>The enemy fighters, health bars and arrows drawn on the map, or null when the world view is missing.</summary>
    public CombatLayer? CombatLayer => _combat;

    /// <summary>Wave 5b-1: the layer of the siege's sights (cauldrons, oil, stones, carried ladders).</summary>
    public SiegeLayer? SiegeLayer => _siege;

    /// <summary>Wave 5b-2: the field camp, the war banner and the rubble of burnt camps (smoke tests read it).</summary>
    public CampaignLayer? CampaignLayer => _campaign;

    /// <summary>The raid part of the HUD (alarm, bell, announced raid); null before <see cref="_Ready"/>.</summary>
    public RaidPanel? RaidPanel => _raidPanel;

    /// <summary>The card of the party's outcome (wave 5b), or null before <c>_Ready</c>.</summary>
    public PartyOutcomePanel? Outcome => _outcome;

    /// <summary>The army control (selection, orders, squads; no mode since 30.10.2026); null when the world view is missing.</summary>
    public CommandMode? CommandMode => _commandMode;

    /// <summary>The small line of the selected fighters with the hold, release, follow, shelter and alarm icons; null before <see cref="_Ready"/>.</summary>
    public SelectionBar? SelectionBar => _selectionBar;

    /// <summary>The order markers and selection drawing; null before <see cref="_Ready"/>.</summary>
    public CommandOverlay? CommandOverlay => _commandOverlay;

    /// <summary>The squad badges above the minimap (shown while squads exist); null before <see cref="_Ready"/>.</summary>
    public SquadStrip? SquadStrip => _squadStrip;

    /// <summary>The caravan standing at the storage on the map (M5 slice C2), or null when the world view is missing.</summary>
    public CaravanLayer? CaravanLayer => _caravan;

    /// <summary>Step 2 wave 2.4б: the outposts' carts on the map (smoke tests and the review shots read it).</summary>
    public OutpostCartLayer? OutpostCartLayer => _outpostCarts;

    /// <summary>The falls and bodies of killed creatures (ADR 0018), or null without a world view.</summary>
    public Bodies? Bodies => _bodies;

    /// <summary>The animals of the world (ADR 0018), or null.</summary>
    public AmbientLife? Animals => _animals;

    /// <summary>The street life of the towns (Q21, VIS-16), or null.</summary>
    public StreetLife? Street => _street;
    /// <summary>The weather over the world (Q22, VIS-19), or null.</summary>
    public WeatherFx? Weather => _weather;


    /// <summary>The building-site dust, the pop of a finished building and the confetti (ADR 0018), or null.</summary>
    public LifeFx? LifeFx => _lifeFx;

    /// <summary>The shadows under the creatures (ADR 0018), or null.</summary>
    public CreatureShadows? CreatureShadows => _creatureShadows;

    /// <summary>The world view, or null when its scene is missing.</summary>
    public WorldView? View => _worldView;

    /// <summary>The director of the cinematic moments, letters, herald and chronicle (ADR 0019); null before <see cref="Bind"/>.</summary>
    public Cinema.MomentDirector? Director { get; private set; }

    /// <summary>The minimap, or null when its scene is missing.</summary>
    public MinimapView? Minimap => _minimapView;

    /// <summary>The toasts of the travel's events (step 4 wave 4.9: the screen «В пути» is gone); null before <see cref="_Ready"/>.</summary>
    public TravelToasts? TravelToasts => _travelToasts;

    /// <summary>The army in the window «Мир» (iteration 2, Б9; key V opens the window); null before <see cref="_Ready"/>.</summary>
    public ArmyPane? Army => _army;

    /// <summary>The embassies in the window «Мир» (key O opens the window); null before <see cref="_Ready"/>.</summary>
    public FactionsPane? Factions => _factions;

    /// <summary>The key of the place that is no window of its own (H, the chronicle); null before <see cref="_Ready"/>.</summary>
    public HubKeys? HubKeys => _hubKeys;

    /// <summary>«Назначения» (UI v2 wave 4, key J); null before <see cref="_Ready"/>.</summary>
    public Ui.Assignments.AssignmentsPanel? Assignments => _assignments;

    /// <summary>The plates of the residents on the map (UI v2 wave 4); null before <see cref="_Ready"/>.</summary>
    public ResidentPlates? Plates => _plates;

    /// <summary>Step 3b wave 3б.3: the sign at the end of the raiders' trail in the town (a click sends the scout on it).</summary>
    public TrailSign? TrailSign => _trailSign;

    /// <summary>Step 3b wave 3б.15 (A2-39): the sign over a camp's smoke (smoke test and screenshots).</summary>
    public SmokeSign? SmokeSign => _smokeSign;

    /// <summary>Step 3b wave 3б.16 (A2-29): the review of a raid laid over the town (smoke test and screenshots); null before <see cref="_Ready"/>.</summary>
    public World.RaidReviewOverlay? ReviewOverlay => _reviewOverlay;

    /// <summary>Step 3b wave 3б.16 (A2-29): the card of the review (smoke test and screenshots); null before <see cref="_Ready"/>.</summary>
    public RaidReviewCard? ReviewCard => _reviewCard;

    /// <summary>The toasts of the player's campaign (iteration 2, wave 3b: once the panel «Свой набег»'s); null before <see cref="_Ready"/>.</summary>
    public CampaignNews? CampaignNews => _campaignNews;

    /// <summary>The morning summary in the news column (step 2 wave 2.6c, UX-18); null before <see cref="_Ready"/>.</summary>
    public MorningNews? MorningNews => _morningNews;

    /// <summary>
    /// Opens the world map on the card of settlement <paramref name="settlement"/> (iteration 2, Б9: «Собрать войско», «Ответный поход»); the
    /// map alone without one. Returns the card, or null when the map cannot open (the battle mode, no minimap).
    /// </summary>
    public World.TargetCard? OpenTarget(int settlement)
    {
        if (_minimapView is null || InputState.BattleActive)
        {
            return null;
        }

        // The window «Мир», the camp's dossier at the right.
        _minimapView.OpenWorld();
        if (_minimapView.Window is not { } map)
        {
            return null;
        }

        map.ShowSettlement(settlement);
        return map.Card;
    }

    /// <summary>
    /// Opens the window «Мир» on the board of the clues of the search for the raiders' camp (step 3b wave 3б.5, A2-04: the letter's «Розыск», the
    /// advisor), of investigation <paramref name="id"/> (0: the newest open one). Returns the board, or null when the map cannot open (the battle
    /// mode, no minimap).
    /// </summary>
    public World.SearchCard? OpenSearch(int id = 0)
    {
        if (_minimapView is null || InputState.BattleActive)
        {
            return null;
        }

        _minimapView.OpenWorld();
        if (_minimapView.Window is not { } map)
        {
            return null;
        }

        map.ShowSearch(id);
        return map.Search;
    }

    /// <summary>Centres the camera on a tile.</summary>
    public void CenterOn(int tileX, int tileY) => CenterCamera(tileX, tileY);

    /// <summary>The interface root of the UI layer (ADR 0032): every panel is under it (<c>Ui/Root/…</c>).</summary>
    public UiRoot UiRoot => GetNode<UiRoot>("Ui/" + Ui.Kit.UiRoot.NodeName);

    /// <summary>The HUD: the top bar (clock, resources, window buttons) and the alerts under it.</summary>
    public Hud Hud => GetNode<Hud>("Ui/Root/Hud");

    /// <summary>The hero's mouse and keyboard input, or null when the world view is missing (smoke tests click through it).</summary>
    public PlayerInput? PlayerInput => _playerInput;

    /// <summary>The click handler that selects residents, or null when the world view is missing.</summary>
    public ResidentPicker? ResidentPicker => _residentPicker;

    /// <summary>The footprint and vein drawings above the fog, or null when the world view is missing.</summary>
    public FootprintOverlay? Overlay => _overlay;

    /// <summary>Build mode: <see cref="BuildMode.Begin"/> / <see cref="BuildMode.BeginMove"/>, <see cref="BuildMode.ToggleRequested"/>.</summary>
    public BuildMode BuildMode { get; } = new() { Name = "BuildMode" };

    /// <summary>The player asked to leave for the main menu.</summary>
    public event Action? ExitToMenuRequested;

    public override void _Ready()
    {
        _worldView = Instance(WorldViewScene, GetNode<Node>("World")) as WorldView;
        var slot = GetNode<Control>("Ui/Root/MinimapSlot");
        slot.OffsetLeft = -MinimapLayout.Margin - MinimapLayout.SlotWidth;
        slot.OffsetTop = -MinimapLayout.Margin - MinimapLayout.SlotHeight;
        slot.OffsetRight = -MinimapLayout.Margin;
        slot.OffsetBottom = -MinimapLayout.Margin;
        _minimapView = Instance(MinimapScene, slot) as MinimapView;
        if (_minimapView is Control minimap)
        {
            minimap.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        }

        if (_minimapView is not null)
        {
            // M5 slice C5: the open big map is the world map mode; its travel panel sends commands through the host.
            _minimapView.ExpandedChanged += OnMapExpanded;
            _minimapView.Send = command => _host?.Send(command);
        }

        if (_worldView is not null)
        {
            // Step 4 wave 4.9 (UX-28): zooming out past the widest step opens the window «Мир» (the camera's farthest step).
            _worldView.Camera.MapRequested += () => _minimapView?.OpenWorldByZoom();
            _entities = new EntityLayer { Name = "Entities" };
            _worldView.ObjectsRoot.AddChild(_entities);
            _playerInput = new PlayerInput { Name = "PlayerInput" };
            AddChild(_playerInput);
            _residents = new ResidentLayer { Name = "Residents" };
            _worldView.ObjectsRoot.AddChild(_residents);
            _combat = new CombatLayer { Name = "Combat" };
            _worldView.ObjectsRoot.AddChild(_combat);
            _siege = new SiegeLayer { Name = "Siege", DrawnFeet = DrawnFeet };
            _worldView.ObjectsRoot.AddChild(_siege);
            _campaign = new CampaignLayer { Name = "Campaign" };
            _worldView.ObjectsRoot.AddChild(_campaign);
            _caravan = new CaravanLayer { Name = "Caravan" };
            _worldView.ObjectsRoot.AddChild(_caravan);
            _outpostCarts = new OutpostCartLayer { Name = "OutpostCarts" };
            _worldView.ObjectsRoot.AddChild(_outpostCarts);
            // Added after the hero input: unhandled input reaches the later node first, so a resident is picked before the hero walks.
            _residentPicker = new ResidentPicker { Name = "ResidentPicker" };
            AddChild(_residentPicker);
            // After the resident picker for the same reason: the army control sees the mouse and keys first. A ground click it
            // held back for a box comes back here and goes on to the resident picker; the right click without fighters selected is the
            // chief's (step 2 wave 2.7, P-257: the left button selects, the right one does).
            _commandMode = new CommandMode { Name = "CommandMode", GroundClick = OnGroundClick, ChiefAct = OnChiefClick };
            AddChild(_commandMode);
            if (_minimapView is not null)
            {
                // Q19 (UX-27): a right click on the minimap orders the selected fighters there.
                _minimapView.OrderAt = _commandMode.OrderToTile;
            }

            var buildings = new BuildingLayer { Name = "BuildingLayer" };
            var overlay = new FootprintOverlay();
            _overlay = overlay;
            var trees = new TreeEffects { Name = "TreeEffects" };
            _floatingText = new FloatingText { Name = "FloatingText" };
            var pulse = new OrderPulse { Name = "OrderPulse" };
            AddChild(buildings);
            AddChild(trees);
            _worldView.AddChild(overlay);
            _worldView.AddChild(_floatingText);
            _worldView.AddChild(pulse);
            // Wave 1a: a click on a tree is answered at once (the ring, the shake, the knock).
            _playerInput.Pulse = pulse;
            _playerInput.Trees = trees;
            buildings.Attach(_worldView);
            var yards = new YardLayer { Name = "YardLayer" };
            AddChild(yards);
            yards.Attach(_worldView);
            trees.Attach(_worldView);
            overlay.Attach(_worldView, Selection);
            _worldView.AddChild(new TerritoryOverlay().Attach(_worldView, BuildMode, Selection, overlay));
            AddChild(BuildMode);
            BuildMode.Attach(_worldView, InputState, Selection, overlay, command => _host?.Send(command));
            BuildMode.ResidentInFront = (screen, footY) => _residentPicker?.IsResidentInFront(screen, footY) == true;
            // Dust under walking feet (ADR 0016): the atmosphere asks where everyone's feet are drawn.
            _worldView.Ambient.CollectWalkers = CollectWalkers;

            // The living world (ADR 0018): bodies of the killed, shadows under the creatures, the animals, site dust and confetti.
            _bodies = new Bodies { Name = "Bodies" };
            AddChild(_bodies);
            _bodies.Attach(_worldView.ObjectsRoot);
            _residents.Bodies = _bodies;
            _combat.Bodies = _bodies;
            EntityLayer hero = _entities;
            _residents.HeroFacing = () => hero.HasHero ? hero.HeroFacing : null;
            _creatureShadows = new CreatureShadows { Name = "CreatureShadows", CollectFeet = CollectCreatureFeet };
            _worldView.GroundFx.AddChild(_creatureShadows);
            _animals = new AmbientLife { Name = "AmbientLife", CollectFeet = CollectWalkerFeet };
            AddChild(_animals);
            _animals.Attach(_worldView);
            _street = new StreetLife
            {
                Name = "StreetLife",
                CollectFeet = CollectWalkerFeet,
                PlaySound = (id, at) => Sound.AudioRoot.Instance is { IsPaused: false } audio && audio.Pool.Play(id, at), // Q23
            };
            AddChild(_street);
            _street.Attach(_worldView);
            _weather = new WeatherFx { Name = "Weather" };
            _worldView.AddChild(_weather);
            _weather.Attach(_worldView);
            _lifeFx = new LifeFx { Name = "LifeFx" };
            _worldView.AddChild(_lifeFx);
            _lifeFx.Attach(_worldView, buildings);
        }

        // Every panel lives under the layer's interface root (ADR 0032): the theme and the interface scale come from it.
        UiRoot ui = UiRoot;
        _residentMessages = new ResidentMessages { Name = "ResidentMessages" };
        ui.AddChild(_residentMessages);
        _raidPanel = new RaidPanel { Name = "RaidPanel" };
        // The raid block stacks under the HUD strip (the player's own raid follows it, added by the HUD's Bind).
        GetNode<Hud>("Ui/Root/Hud").AlertColumn.AddChild(_raidPanel);
        // The army's order markers are drawn on the world's screen positions: an unscaled root under the scaled one.
        UiRoot screen = Ui.Kit.UiRoot.Attach(GetNode<CanvasLayer>("Ui"), scaled: false, Ui.Kit.UiRoot.ScreenNodeName);
        GetNode<CanvasLayer>("Ui").MoveChild(screen, 0);
        _commandOverlay = new CommandOverlay { Name = "CommandOverlay" };
        screen.AddChild(_commandOverlay);
        _selectionBar = new SelectionBar { Name = "SelectionBar" };
        ui.AddChild(_selectionBar);
        _squadStrip = new SquadStrip { Name = "SquadStrip" };
        ui.AddChild(_squadStrip);
        // Step 4 wave 4.9 (A3-17, UX-28): no screen «В пути»; the travel's events are toasts, its picture is the map's banner.
        _travelToasts = new TravelToasts { Name = "TravelToasts" };
        ui.AddChild(_travelToasts);
        // UI v2 wave 5: the army and the embassies are panes of the window «Мир»; they wait in a hidden parking while it is closed and the
        // window adopts them while it is open. The keys of the places without a window of their own (H, T, O, V).
        var parking = new Control { Name = "WorldHubParking", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        ui.AddChild(parking);
        _army = new ArmyPane { Name = ArmyPane.NodeName };
        parking.AddChild(_army);
        parking.AddChild(_army.Squads);
        _factions = new FactionsPane { Name = FactionsPane.NodeName };
        parking.AddChild(_factions);
        if (_minimapView is not null)
        {
            _minimapView.Parts = new World.WorldHubParts(parking, _army, _factions);
        }

        _hubKeys = new HubKeys { Name = "HubKeys" };
        ui.AddChild(_hubKeys);

        // UI v2 wave 4: «Назначения» (J) slides up from the bottom; it replaced the worker and recruit pickers and «Производство».
        _assignments = new Ui.Assignments.AssignmentsPanel { Name = Ui.Assignments.AssignmentsPanel.NodeName };
        ui.AddChild(_assignments);
        ui.MoveChild(_assignments, GetNode<Control>("Ui/Root/HeroWindow").GetIndex() + 1);

        // UI v2 wave 4: the plates under the residents and over them on the map (the unscaled screen root, like the order markers).
        _plates = new ResidentPlates { Name = ResidentPlates.NodeName };
        screen.AddChild(_plates);

        // Step 3b wave 3б.16 (A2-29): the review of a raid — the diagram over the town and its card at the left. Step 4 wave 4.1 (P-324):
        // added before the signs, so the card never covers the trail's sign.
        _reviewCard = new RaidReviewCard();
        screen.AddChild(_reviewCard);
        if (_worldView is not null)
        {
            _reviewOverlay = new RaidReviewOverlay().Attach(_worldView, _reviewCard);
            _worldView.AddChild(_reviewOverlay);
        }

        _trailSign = new TrailSign();
        screen.AddChild(_trailSign);
        _smokeSign = new SmokeSign();
        screen.AddChild(_smokeSign);

        _campaignNews = new CampaignNews { Name = CampaignNews.NodeName };
        AddChild(_campaignNews);
        _morningNews = new MorningNews { Name = MorningNews.NodeName };
        AddChild(_morningNews);
        _errorPanel = GetNode<Control>("Ui/Root/ErrorPanel");
        _errorPanel.Visible = _worldView is null || _minimapView is null;
        GetNode<PauseMenu>("Ui/Root/PauseMenu").ExitToMenuRequested += () => ExitToMenuRequested?.Invoke();

        // Wave 5b: the outcome of the party pauses the game under its card (over the windows, under the pause menu).
        _outcome = new PartyOutcomePanel { Name = PartyOutcomePanel.NodeName };
        ui.AddChild(_outcome);
        ui.MoveChild(_outcome, GetNode<PauseMenu>("Ui/Root/PauseMenu").GetIndex());
        _outcome.LoadRequested += () => GetNode<PauseMenu>("Ui/Root/PauseMenu").OpenLoad();
        _outcome.MenuRequested += () => ExitToMenuRequested?.Invoke();

        // UI v2 wave 6: the ring of orders and the resident's mini-card (GameRoot.Rings.cs).
        AddRings(ui);

        // Iteration 2 (Б22): the battle mode's HUD, intro and result card (GameRoot.Battle.cs).
        AddBattleUi(ui, GetNode<PauseMenu>("Ui/Root/PauseMenu"));
    }

    public override void _Process(double delta)
    {
        // A menu (pause, console) blocks the host's speed keys; the world input handlers follow the same flag.
        // The world map (M5 slice C5) and a travel block it too.
        InputState.WorldInputBlocked = (_host?.InputBlocked ?? false) || InputState.WorldMapActive;

        // Iteration 2 (Б22): the battle mode follows the theatre of Core.
        UpdateBattleMode(delta);

        // The trade button lights up while a caravan stands at the storage (step 2 wave 2.4б, CUT-12: the only trade partner).
        Core.Trade.CaravanRecord? partner = _host is { IsRunning: true } host && host.Simulation.World is not null ? Core.Trade.TradeRules.Partner(host.Simulation) : null;
        int hours = -1;
        if (partner is not null && _host is not null)
        {
            long ticksPerHour = Math.Max(1, _host.Simulation.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
            hours = (int)((Math.Max(0, partner.LeaveTick - _host.Simulation.Tick) + ticksPerHour - 1) / ticksPerHour);
        }

        Hud? hud = GetNodeOrNull<Hud>("Ui/Root/Hud");
        if (hud is null)
        {
            return;
        }

        hud.Dock.SetCaravanHere(partner is not null, hours);

        // Wave 5a: the chief's hub names his level and carries a «!» while a talent waits.
        if (_host is { IsRunning: true } running && running.Simulation.World is not null)
        {
            hud.Dock.SetChief(Core.Heroes.ChiefRules.Level(running.Simulation), Core.Heroes.ChiefRules.PendingChoices(running.Simulation) > 0);
        }

        FollowHud(hud);
    }

    // UI v2 wave 3: the task ribbon steps left of the open building card, the squads' banners stand over the selection's line,
    // «Вести» counts what came since the chronicle was last opened.
    private void FollowHud(Hud hud)
    {
        var inspector = GetNode<InspectorPanel>("Ui/Root/InspectorPanel");
        float canvas = UiRoot.Size.X;
        hud.TaskShift = inspector.Visible && inspector.Position.Y < Hud.SatelliteTop + Tok.IconXl
            ? Math.Max(0, canvas - inspector.Position.X - Tok.SpaceL + Tok.SpaceM)
            : 0;

        // UI v2 wave 6: the resident's mini-card stands where the building card does; in a battle or on the world map it goes away.
        if (_residentCard is { Visible: true } card)
        {
            if (InputState.BattleActive || InputState.WorldMapActive)
            {
                ResidentSelection.Clear();
            }
            else
            {
                hud.TaskShift = Math.Max(hud.TaskShift, canvas - card.Position.X - Tok.SpaceL + Tok.SpaceM);
            }
        }
        if (_squadStrip is not null)
        {
            float lift = _selectionBar is { Visible: true } bar ? bar.Size.Y + Tok.SpaceXs : 0;
            _squadStrip.Lift = lift;
        }

        // Step 2 wave 2.6c (CUT-33): «Вести» counts the news and the letters not yet read (one entry, «Письма» merged into it).
        hud.Bar.News.Count = (GetNodeOrNull<ToastHost>("../" + ToastHost.MainPath)?.Unread ?? 0) + UnreadLetters;

        // UI v2 wave 5: a window stands over the task ribbon's corner; the ribbon steps away while one is open («Назначения» stays at the
        // bottom).
        bool hub = hud.Router.OpenPage is { } page && page.Id != AssignPage;

        // Step 2 wave 2.6c (UX-17): the news column grows up from the minimap; where it reaches the advisor (a letter on a small screen) the
        // advisor steps away until the column is short again, so neither lies on the other.
        bool news = Director?.Column is { } column && column.IsVisibleInTree()
            && column.FeedRegion.Intersects(new Rect2(hud.TaskColumn.Position, hud.TaskColumn.Size));
        hud.TaskColumn.Visible = !hud.InBattle && !hub && !news;
        if (hud.Router.Page(ChroniclePage)?.IsOpen() == true)
        {
            MarkChronicleRead();
        }
    }

    // Letters counted as read when the chronicle was last opened (Director.LettersShown then).
    private int _lettersSeen;

    // Letters shown since the chronicle was last opened.
    private int UnreadLetters => Director is { } director ? Math.Max(0, director.LettersShown - _lettersSeen) : 0;

    private void MarkChronicleRead()
    {
        _lettersSeen = Director?.LettersShown ?? 0;
        GetNodeOrNull<ToastHost>("../" + ToastHost.MainPath)?.MarkRead();
    }

    public override void _ExitTree()
    {
        if (_host is not null)
        {
            _host.SimulationChanged -= OnSimulationChanged;
        }

        // The price lit in the top bar is static and its owner (the build ghost, the shelf) goes with this scene.
        CostHighlight.Reset();

        // The shared look materials of the creatures (ADR 0018) go with the world they were drawn in.
        CreatureLook.Release();
    }

    // A left click on the map the army control held back (no fighter or chief there, no box): a resident gets its card. It never walks
    // anybody (step 2 wave 2.7, P-257). In the battle mode the ground belongs to the battle: no resident's card (03_combat_design §17.3).
    private void OnGroundClick(Vector2 screen)
    {
        if (!InputState.BattleActive)
        {
            _residentPicker?.ClickAt(screen);
        }
    }

    // The right click without fighters selected (the chief selected, or nobody): the chief gathers, opens or walks there. Never in the
    // battle mode, where the hero input is switched off and the ground belongs to the battle.
    private bool OnChiefClick(Vector2 screen) => !InputState.BattleActive && _playerInput?.ClickAt(screen) == true;

    // The big map opened (the world map mode) or closed (back to the mode before, unless the alarm changed it meanwhile).
    private void OnMapExpanded(bool open)
    {
        if (open && InputState.BattleActive)
        {
            // Iteration 2 (Б22, 03_combat_design §17.3): the world map stays closed in a defence.
            Callable.From(() =>
            {
                if (_minimapView is { IsExpanded: true } map && InputState.BattleActive)
                {
                    map.ToggleExpanded();
                }
            }).CallDeferred();
            return;
        }

        if (open)
        {
            if (InputState.Mode != InputMode.WorldMap)
            {
                _modeBeforeMap = InputState.Mode;
                InputState.Mode = InputMode.WorldMap;
            }
        }
        else if (InputState.Mode == InputMode.WorldMap)
        {
            InputState.Mode = _modeBeforeMap;
        }
    }

    /// <summary>Connects every part to the running host and shows the current simulation.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        if (_travelToasts is not null)
        {
            _travelToasts.Host = host;
        }

        host.SimulationChanged += OnSimulationChanged;
        // Wave 5b-2: a campaign takes the selected fighters; iteration 2 (Б11): and the militia the «Войско» window asks for.
        World.TargetCard.SelectionSource = () => _commandMode?.Selected ?? [];
        World.TargetCard.MilitiaSource = () => _army?.MilitiaWanted ?? 0;
        // Iteration 2 И4: the letter's and the result card's «Ответный поход» open the map on the card of the raid's camp.
        LetterCard.RetaliationTarget = () => _host is { IsRunning: true } h ? Battle.CampaignTargets.RetaliationOf(h.Simulation) : 0;
        LetterCard.Retaliate = settlement => OpenTarget(settlement);
        // Concept rework step 1 (Р5): «Пойти по следу» in the letters and the result card sends somebody on the last raid's track.
        LetterCard.TrackTarget = () => _host is { IsRunning: true } h ? Battle.CampaignTargets.TrackTarget(h.Simulation) : 0;
        LetterCard.TrackRefusal = () => _host is { IsRunning: true } h ? TrackText.Refusal(h.Simulation, key => Tr(key)) : null;
        LetterCard.Track = () => _host?.Send(new Core.Raids.TrackRaidCommand());
        LetterCard.TrackNote = () => _host is { IsRunning: true } h ? TrackText.Who(h.Simulation, key => Tr(key)) : string.Empty;

        // Step 3b, wave 3б.14 (A2-07): the fork's letter answers the scout waiting at it.
        LetterCard.ForkOpen = () => _host is { IsRunning: true, Simulation.World: { } w } && Core.Raids.TrackFork.Waiting(w) is not null;
        LetterCard.AnswerFork = way =>
        {
            if (_host is { IsRunning: true, Simulation.World: { } w } h && Core.Raids.TrackFork.Waiting(w) is { } trip)
            {
                h.Send(new Core.Raids.ScoutOrderCommand(trip.Scout, Core.Raids.ScoutOrder.Branch, way));
            }
        };

        // Step 3b wave 3б.5 (A2-04): «Розыск» in the letters opens the board of the clues in the window «Мир».
        LetterCard.SearchAvailable = () => _host is { IsRunning: true } h && SearchText.HasAny(h.Simulation);
        LetterCard.Search = () => OpenSearch();

        // Step 3b wave 3б.17 (VIS-31): the letter of a camp found carries its sketch (the layout of its template) and «Собрать войско» (the camp's card).
        LetterCard.SketchOf = camp => _host is { IsRunning: true, Simulation: { World: { } w } s }
            && Core.Factions.StrategicSettlements.TryGet(w, camp, out Core.Factions.SettlementRecord record)
            && Core.Factions.SettlementMaterializer.TemplateOf(s.Content, record) is { } template
            ? Cinema.FoundSceneRules.SketchOf(template)
            : null;
        LetterCard.Muster = camp => OpenTarget(camp);
        if (_worldView is not null)
        {
            _playerInput?.Bind(host, _worldView, InputState);
            _commandMode?.Bind(host, _worldView, InputState, _combat);
            if (_commandMode is not null)
            {
                _commandMode.DrawnFeet = DrawnFeet;
            }
            if (_entities is not null)
            {
                _entities.TickSeconds = () => 1.0 / (host.Scheduler.TicksPerSecond * (int)host.Scheduler.Speed);
            }

            if (_combat is not null)
            {
                _combat.TickSeconds = () => 1.0 / (host.Scheduler.TicksPerSecond * (int)host.Scheduler.Speed);
            }

            if (_residents is not null && _residentPicker is not null)
            {
                _residents.TickSeconds = () => 1.0 / (host.Scheduler.TicksPerSecond * (int)host.Scheduler.Speed);
                _residentPicker.Bind(host, _worldView, _residents, ResidentSelection, InputState);
            }
        }

        GetNode<Hud>("Ui/Root/Hud").Bind(host);
        GetNode<PauseMenu>("Ui/Root/PauseMenu").Bind(host);
        GetNode<BuildMenu>("Ui/Root/BuildMenu").Bind(host);
        GetNode<InspectorPanel>("Ui/Root/InspectorPanel").Bind(host);
        GetNode<BuildingMessages>("Ui/Root/BuildingMessages").Bind(host);
        _residentMessages?.Bind(host);
        AddChild(new Sound.GameAudio().Attach(host, this)); // The sound of the game: events, ambience, work, music mood (ADR 0017).
        Director = new Cinema.MomentDirector().Attach(host, this); // Scenes, letters, the herald, the chronicle (ADR 0019).
        AddChild(Director);

        // Concept rework step 1, wave 3 (UX-19): a letter brakes the fast time; «Ждать до следующей вести» watches the feed.
        Hud warpHud = GetNode<Hud>("Ui/Root/Hud");
        warpHud.Warp.Letters = () => Director?.LettersShown ?? 0;
        warpHud.Warp.News = () => GetNodeOrNull<ToastHost>("../" + ToastHost.MainPath)?.ImportantShown ?? 0;
        _raidPanel?.Bind(host);
        if (_raidPanel is not null)
        {
            // UI v2 wave 3: «Взглянуть» on the urgent banner shows where the announced raid enters.
            _raidPanel.LookRequested += CenterCamera;
            WireSmallRaid(_raidPanel); // step 4, wave 4.3 (CUT-20): «К бою» and «Подробнее» of a small raid
        }

        _outcome?.Bind(host);
        _campaignNews?.Bind(host);
        if (_morningNews is not null)
        {
            // The morning card goes to the news column the director's letters stand in (the game's, or the director's own).
            _morningNews.Bind(host);
            _morningNews.Say = (key, text, tooltip) => Director?.Column.Show(key, text, tooltip);
        }
        if (_commandOverlay is { } overlay)
        {
            // Step 2 wave 2.6c (CUT-33): «?» of the top bar shows the key sheet of F1 while the pointer is on it, no key list of its own.
            Hud.Bar.Help.MouseEntered += () => overlay.HelpHovered = true;
            Hud.Bar.Help.MouseExited += () => overlay.HelpHovered = false;
        }

        if (_commandMode is not null)
        {
            _selectionBar?.Bind(host, _commandMode);
            _commandOverlay?.Bind(_commandMode);
            _squadStrip?.Bind(_commandMode);
            BindBattleOrders(_commandMode);
        }

        WireBuildingUi();
        WireWindows(host);
        WireRings(host);
        DevConsolePanel console = GetNode<DevConsolePanel>("Ui/Root/DevConsolePanel");
        console.Bind(host);
        console.CameraRequested += (x, y) => CenterCamera(x, y);
        OnSimulationChanged();
    }

    // Vein tiles are outlined while a mine is chosen in the build mode or pointed at in the build menu; step 3a, wave 3а.5 (A1-25): the good
    // land is lit while a field is.
    private void UpdateVeinHighlight()
    {
        string? id = BuildMode.BuildingId ?? _hoveredBuilding;
        Core.Content.BuildingDef? def = id is not null && _host?.Simulation is { } sim && sim.Content.TryGet(id, out Core.Content.BuildingDef found) ? found : null;
        _overlay?.SetVeinHighlight(def is not null && Core.Buildings.Mines.IsMine(def));
        _overlay?.SetGoodLandHighlight(def is not null && Core.Economy.GoodLand.IsField(def));
    }

    // Connects the build menu, the inspector and the build mode through their events (only the Game layer knows all three).
    private void WireBuildingUi()
    {
        var menu = GetNode<BuildMenu>("Ui/Root/BuildMenu");
        var inspector = GetNode<InspectorPanel>("Ui/Root/InspectorPanel");
        menu.BuildingChosen += id =>
        {
            if (BuildMode.Begin(id))
            {
                // The quarter turns asked with the menu's Rotate button.
                for (int i = 0; i < menu.PendingRotation; i++)
                {
                    BuildMode.RotateStep();
                }
            }

            menu.PendingRotation = 0;
        };
        menu.CancelRequested += BuildMode.Cancel;
        menu.ClearChosen += () => BuildMode.BeginClear(); // step 3a (A1-16): «Расчистить участок»
        menu.RoadChosen += area => BuildMode.BeginRoad(area); // step 3a (A1-18, A1-19): «Дорога», «Площадь»
        menu.RingChosen += () => BuildMode.BeginRing(); // step 3a, wave 3а.5 (A1-27): «Кольцо»
        inspector.MoveRequested += entity => BuildMode.BeginMove(entity);

        // UI v2 wave 4: the card's remedies — «Назначения» on the building, the maker of a missing input, the storage window.
        inspector.AssignmentsRequested += entity => _assignments?.Focus(entity);
        inspector.SelectRequested += Selection.Select;
        inspector.StorageRequested += () => GetNode<StorageWindow>("Ui/Root/StorageWindow").Open();

        // Step 2 wave 2.5: the advisor's «Исправить» — the build mode with a building, a building's card, the hero to gather with.
        if (GetNode<Hud>("Ui/Root/Hud").Advisor is { } advisor)
        {
            advisor.PlaceRequested += id => BuildMode.Begin(id);
            advisor.SelectRequested += Selection.Select;
            advisor.SearchRequested += () => OpenSearch();
            advisor.HeroRequested += FocusHero;
        }
        BuildMode.Refused += key => _host?.ShowToast(key);
        inspector.CloseRequested += Selection.Clear;
        // B opens the build shelf (step 2 wave 2.7, P-256: the one build menu).
        BuildMode.ToggleRequested += ToggleBuildMenu;
        menu.BuildingHovered += id =>
        {
            _hoveredBuilding = id;
            UpdateVeinHighlight();
        };
        BuildMode.ActiveChanged += () =>
        {
            if (BuildMode.IsActive)
            {
                Selection.Clear();
            }

            UpdateVeinHighlight();
        };
        // A building and a resident are never selected together, nor with the chief (step 2 wave 2.7: a card that opens takes the selection).
        ResidentSelection.ResidentSelected += resident =>
        {
            if (resident != Core.Entities.EntityId.None)
            {
                Selection.Clear();
                _commandMode?.DeselectChief();
            }
        };
        Selection.BuildingSelected += entity =>
        {
            if (entity != Core.Entities.EntityId.None)
            {
                ResidentSelection.Clear();
                _commandMode?.DeselectChief();
            }

            if (entity == Core.Entities.EntityId.None)
            {
                inspector.Hide();
            }
            else
            {
                inspector.Show(entity);
            }
        };
    }

    // The dock, the resource slots and the windows' pages: the router knows which page belongs to which window and keeps one
    // big window open at a time (UI v2 wave 3: it replaces the six hand-written exclusion lists).
    private void WireWindows(SimulationHost host)
    {
        var residents = GetNode<ResidentsWindow>("Ui/Root/ResidentsWindow");
        var storage = GetNode<StorageWindow>("Ui/Root/StorageWindow");
        var hero = GetNode<HeroWindow>("Ui/Root/HeroWindow");
        ResourceBar resources = Hud.Resources;
        residents.Bind(host);

        // UI v2 wave 4 (CONTROLS §4.3): a resident has no window of its own any more — the map's plate shows what it does, health and
        // fighting; its red dot leads to the card of its workplace (the plates pick it).
        storage.Bind(host);
        hero.Bind(host);
        Ui.Assignments.AssignmentsPanel assignments = _assignments!;
        assignments.Bind(host);
        assignments.PlaceFocused += NudgeCamera;
        assignments.BuildingRequested += Selection.Select;
        if (_plates is not null && _residents is not null && _worldView is not null)
        {
            _plates.Bind(host, _worldView, _residents, ResidentSelection);
            _plates.HiddenWhen = () => InputState.BattleActive || InputState.WorldMapActive;
            _plates.BuildingRequested += Selection.Select;
            _plates.AssignmentsRequested += () => assignments.Focus(Core.Entities.EntityId.None);
        }

        if (_trailSign is not null && _worldView is not null)
        {
            // Step 3b wave 3б.3 (A2-12): the sign at the end of the raiders' trail in the town sends the scout on it.
            _trailSign.Bind(host, _worldView);
            _trailSign.HiddenWhen = () => InputState.BattleActive || InputState.WorldMapActive;
        }

        if (_smokeSign is not null && _worldView is not null)
        {
            // Step 3b wave 3б.15 (A2-39): the sign over a camp's smoke shows it on the board of the clues.
            _smokeSign.Bind(host, _worldView);
            _smokeSign.HiddenWhen = () => InputState.BattleActive || InputState.WorldMapActive;
            _smokeSign.OpenBoard = id => OpenSearch(id) is not null;
        }

        if (_reviewOverlay is not null)
        {
            // Step 3b wave 3б.16 (A2-29): «Построить здесь» shows the place and opens the build shelf on the building.
            _reviewOverlay.HiddenWhen = () => InputState.BattleActive || InputState.WorldMapActive;
            _reviewOverlay.DeferWhen = () => _trailSign?.StandsOnScreen() == true;
            _reviewOverlay.BuildRequested += tip =>
            {
                CenterOn(tip.Tile % host.Simulation.World!.Size, tip.Tile / host.Simulation.World.Size);
                GetNode<BuildMenu>("Ui/Root/BuildMenu").OpenOn(tip.BuildingId);
            };
            LetterCard.ReviewAvailable = () => _reviewOverlay is { HasLast: true };
            LetterCard.Review = () => _reviewOverlay?.ShowLast();
        }
        if (_factions is { } factions)
        {
            // Wave 1a (ONB-007): the embassies' action for a friendly faction opens «Город» on «Склад» with its exchange.
            factions.Bind(host);
            factions.TradeRequested += () =>
            {
                storage.Open();
                storage.ShowTab(StorageWindow.StockTab);
            };
        }
        // A click on a resource slot opens the storage window (the residents slot: the residents window), never closes it.
        resources.StorageRequested += storage.Open;
        // A click on a group's chip (raised right after StorageRequested) lands the window on that group's items.
        resources.GroupRequested += storage.OpenOn;
        resources.ResidentsRequested += residents.Open;
        RouteHubs(host, residents, assignments, storage, hero);
        if (_army is { } army)
        {
            // Iteration 2 (Б9): the army in «Мир» (V) — «Собрать войско» opens the dossier on the card of the camp, «К войску» the battle
            // mode again.
            army.Bind(host);
            army.MusterRequested += settlement => OpenTarget(settlement);
            army.ResumeRequested += ResumeBattle;
            army.BattleDismissed = () => _dismissedTheatre != Core.Battle.BattleSetup.None && _host?.Simulation.World is { } w
                && Core.Battle.BattleRules.AssaultTheatre(w) is { } assault && assault.Id == _dismissedTheatre;
        }
    }

    private void OnSimulationChanged()
    {
        if (_host is not { IsRunning: true })
        {
            return;
        }

        // Iteration 2 (Б22): a load or a new game ends the battle mode of the old one (the new one's theatre opens it again).
        LeaveBattle();
        _dismissedTheatre = Core.Battle.BattleSetup.None;
        if (_worldView is not null)
        {
            _worldView.Unbind();
            _worldView.Bind(_host.Simulation);
        }

        if (_minimapView is not null)
        {
            _minimapView.Unbind();
            _minimapView.Bind(_host.Simulation, _worldView?.Camera);
        }

        BindHero();
        BindResidents();
        BindCombat();
        Core.WorldGen.StartPoint? start = _host.Simulation.World?.Map.Start;
        if (start is { } point)
        {
            CenterCamera(point.X, point.Y);
        }

        if (_entities is { HasHero: true } entities && _worldView is not null)
        {
            // The camera starts on the chief and follows him until the player moves it; F returns to him. The owner's rule of 12.12.2026
            // (P-348, ADR 0041): outside the battle W, A, S and D walk the chief while he is in the player's hands and pan the camera
            // otherwise (PlayerInput decides every frame); the arrows, the screen edge and the middle button always pan; the wheel zooms.
            _worldView.Camera.FollowProvider = () => entities.HeroFollowPoint;
            _worldView.Camera.KeyPanEnabled = true;
            _worldView.Camera.WasdPanEnabled = true;
            _playerInput?.RefreshWasd();
            _worldView.Camera.Recenter();
        }
    }

    // Shows the hero of the bound simulation, or nothing (and restores key panning) when the game has none.
    private void BindHero()
    {
        if (_entities is null || _worldView is null || _host is null)
        {
            return;
        }

        _entities.Unbind();
        _floatingText?.Unbind();
        _worldView.Camera.FollowProvider = null;
        _worldView.Camera.KeyPanEnabled = true;
        _worldView.Camera.WasdPanEnabled = true;
        if (WorldArt.TryGetShared(out WorldArt art, out _))
        {
            _entities.Bind(_host.Simulation, art);
            EntityLayer entities = _entities;
            _floatingText?.Bind(_host.Simulation, () => entities.HeroFollowPoint);
        }
    }

    // Shows the residents of the bound simulation (the layer is emptied first, so nothing of the old game stays).
    private void BindResidents()
    {
        if (_residents is null || _host is null)
        {
            return;
        }

        _residents.Unbind();
        ResidentSelection.Clear();
        if (WorldArt.TryGetShared(out WorldArt art, out _))
        {
            _residents.Bind(_host.Simulation, art);
        }
    }

    // Shows the enemy fighters, health bars and arrows of the bound simulation (after the hero and resident layers it reads from).
    private void BindCombat()
    {
        if (_combat is null || _entities is null || _residents is null || _host is null)
        {
            return;
        }

        _combat.Unbind();
        _caravan?.Unbind();
        _outpostCarts?.Unbind();
        _siege?.Unbind();
        _campaign?.Unbind();
        if (WorldArt.TryGetShared(out WorldArt art, out _))
        {
            _combat.Bind(_host.Simulation, art, _entities, _residents);
            _caravan?.Bind(_host.Simulation, art);
            _outpostCarts?.Bind(_host.Simulation, art);
            _siege?.Bind(_host.Simulation, art);
            _campaign?.Bind(_host.Simulation, art);
        }
    }

    // The drawn feet of the hero and every shown resident (for the dust under walking feet).
    private void CollectWalkers(List<(Core.Entities.EntityId Id, Vector2 Feet)> walkers)
    {
        if (_host?.Simulation.World is not { } world)
        {
            return;
        }

        if (_entities is { HasHero: true } hero)
        {
            walkers.Add((world.HeroEntity, hero.HeroFollowPoint));
        }

        foreach (Core.Entities.EntityId resident in world.Residents.Entities)
        {
            if (_residents?.NodeOf(resident) is { Visible: true } node)
            {
                walkers.Add((resident, node.Position + (_residents.SpriteOf(resident)?.Position ?? Vector2.Zero)));
            }
        }
    }

    // The drawn feet of every creature shown: the hero, the residents and the other fighters (the shadows under them).
    private void CollectCreatureFeet(List<Vector2> feet)
    {
        CollectWalkerFeet(feet);
        _combat?.CollectFeet(feet);
    }

    // The drawn feet of the hero and the residents (the animals flee from them).
    private void CollectWalkerFeet(List<Vector2> feet)
    {
        if (_entities is { HasHero: true } hero)
        {
            feet.Add(hero.HeroFollowPoint);
        }

        _residents?.CollectFeet(feet);
    }

    // Where a fighter's feet are drawn now (the layers glide between ticks): the hero, a resident, another fighter; null when hidden.
    private Vector2? DrawnFeet(Core.Entities.EntityId entity)
    {
        if (_host?.Simulation.World is { } world && entity == world.HeroEntity)
        {
            return _entities is { HasHero: true } hero ? hero.HeroFollowPoint : null;
        }

        if (_residents?.NodeOf(entity) is { Visible: true } resident)
        {
            return resident.Position + (_residents.SpriteOf(entity)?.Position ?? Vector2.Zero);
        }

        return _combat?.NodeOf(entity) is { Visible: true } other ? other.Position + (_combat.SpriteOf(entity)?.Position ?? Vector2.Zero) : null;
    }

    // UI v2 wave 4 (FINAL-SPEC §5.6): «Назначения» opened on a place that would sit under the panel: the camera moves the place up
    // into the strip of the town left above the panel.
    private void NudgeCamera(Core.Entities.EntityId building)
    {
        if (_worldView is null || _assignments is null || _host?.Simulation.World is not { } world || !world.Buildings.TryGet(building, out Core.Buildings.Building b))
        {
            return;
        }

        (int px, int py) = Core.Geometry.IsoProjection.TileCenter(b.X, b.Y);
        WorldCamera camera = _worldView.Camera;
        Vector2 screen = camera.WorldToScreen(new Vector2(px, py));
        // The panel's top when it has slid in (it may still be sliding now), in the viewport's pixels.
        float panelTop = GetViewport().GetVisibleRect().Size.Y - ((_assignments.CustomMinimumSize.Y + Tok.SpaceM) * UiRoot.Scale.Y);
        float want = Math.Max(Tok.TopBarHeight * 3, panelTop - (Tok.IconXl * 2));
        if (screen.Y > want)
        {
            camera.CenterOnWorld(camera.DrawnCenter + new Vector2(0, (screen.Y - want) / Math.Max(0.01f, camera.CurrentZoom)));
        }
    }

    // Step 2 wave 2.5 (the advisor's «Исправить» of a problem that asks to gather): the chief is selected (step 2 wave 2.7), so a right
    // click orders him, and the camera follows him again.
    private void FocusHero()
    {
        BuildMode.Cancel();
        Selection.Clear();
        ResidentSelection.Clear();
        _commandMode?.SelectChief();
        _worldView?.Camera.Recenter();
    }

    private void CenterCamera(int tileX, int tileY)
    {
        if (_worldView is not null)
        {
            _worldView.Camera.CenterOnTile(tileX, tileY);
        }
    }

    // Loads and adds a scene when it exists. A missing scene is not fatal: the error panel tells the player and the log.
    private static Node? Instance(string path, Node parent)
    {
        if (!ResourceLoader.Exists(path))
        {
            GD.Print($"Scene {path} does not exist yet; the game runs without it.");
            return null;
        }

        if (ResourceLoader.Load(path) is not PackedScene scene)
        {
            GD.PushWarning($"Scene {path} could not be loaded.");
            return null;
        }

        Node node = scene.Instantiate();
        parent.AddChild(node);
        return node;
    }
}
