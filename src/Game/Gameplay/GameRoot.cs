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
    private Bodies? _bodies;
    private AmbientLife? _animals;
    private LifeFx? _lifeFx;
    private CreatureShadows? _creatureShadows;
    private ResidentPicker? _residentPicker;
    private ResidentMessages? _residentMessages;
    private OutpostFullPanel? _outpostFull;
    private RaidPanel? _raidPanel;
    private PartyOutcomePanel? _outcome;
    private CommandMode? _commandMode;
    private SelectionBar? _selectionBar;
    private CommandOverlay? _commandOverlay;
    private SquadStrip? _squadStrip;
    private TravelScreen? _travelScreen;
    private ArmyWindow? _army;
    private CampaignNews? _campaignNews;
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

    /// <summary>Wave 5b-2: the field camp, the war banner and the rubble of razed huts (smoke tests read it).</summary>
    public CampaignLayer? CampaignLayer => _campaign;

    /// <summary>The raid part of the HUD (alarm, bell, announced raid); null before <see cref="_Ready"/>.</summary>
    public RaidPanel? RaidPanel => _raidPanel;

    /// <summary>The card of the party's outcome (wave 5b), or null before <c>_Ready</c>.</summary>
    public PartyOutcomePanel? Outcome => _outcome;

    /// <summary>The "outpost full" window (27.10.2026); smoke tests read it.</summary>
    public OutpostFullPanel? OutpostFull => _outpostFull;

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

    /// <summary>The falls and bodies of killed creatures (ADR 0018), or null without a world view.</summary>
    public Bodies? Bodies => _bodies;

    /// <summary>The animals of the world (ADR 0018), or null.</summary>
    public AmbientLife? Animals => _animals;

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

    /// <summary>The screen "В пути" (M5 slice C5); null before <see cref="_Ready"/>.</summary>
    public TravelScreen? TravelScreen => _travelScreen;

    /// <summary>The window «Войско» (iteration 2, Б9, key V); null before <see cref="_Ready"/>.</summary>
    public ArmyWindow? Army => _army;

    /// <summary>The toasts of the player's campaign (iteration 2, wave 3b: once the panel «Свой набег»'s); null before <see cref="_Ready"/>.</summary>
    public CampaignNews? CampaignNews => _campaignNews;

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

        if (!_minimapView.IsExpanded)
        {
            _minimapView.ToggleExpanded();
        }

        if (_minimapView.Window is not { } map)
        {
            return null;
        }

        map.ShowSettlement(settlement);
        return map.Card;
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
            // Added after the hero input: unhandled input reaches the later node first, so a resident is picked before the hero walks.
            _residentPicker = new ResidentPicker { Name = "ResidentPicker" };
            AddChild(_residentPicker);
            // After the resident picker for the same reason: the army control sees the mouse and keys first. A ground click it
            // held back for a box comes back here and goes on to the resident picker, then to the hero.
            _commandMode = new CommandMode { Name = "CommandMode", GroundClick = OnGroundClick };
            _commandMode.HandsOffChanged += ApplyHandsOff;
            AddChild(_commandMode);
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
            _lifeFx = new LifeFx { Name = "LifeFx" };
            _worldView.AddChild(_lifeFx);
            _lifeFx.Attach(_worldView, buildings);
        }

        // Every panel lives under the layer's interface root (ADR 0032): the theme and the interface scale come from it.
        UiRoot ui = UiRoot;
        _residentMessages = new ResidentMessages { Name = "ResidentMessages" };
        ui.AddChild(_residentMessages);
        _outpostFull = new OutpostFullPanel { Name = "OutpostFullPanel" };
        ui.AddChild(_outpostFull);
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
        _travelScreen = new TravelScreen { Name = "TravelScreen" };
        ui.AddChild(_travelScreen);
        _travelScreen.ShownChanged += OnTravelShown;
        // Iteration 2 (Б9, wave 3b): the window «Войско» (key V) and the campaign's toasts, in place of the panel «Свой набег».
        _army = new ArmyWindow { Name = ArmyWindow.NodeName };
        ui.AddChild(_army);
        ui.MoveChild(_army, GetNode<Control>("Ui/Root/HeroWindow").GetIndex() + 1);
        _campaignNews = new CampaignNews { Name = CampaignNews.NodeName };
        AddChild(_campaignNews);
        _errorPanel = GetNode<Control>("Ui/Root/ErrorPanel");
        _errorPanel.Visible = _worldView is null || _minimapView is null;
        GetNode<PauseMenu>("Ui/Root/PauseMenu").ExitToMenuRequested += () => ExitToMenuRequested?.Invoke();

        // Wave 5b: the outcome of the party pauses the game under its card (over the windows, under the pause menu).
        _outcome = new PartyOutcomePanel { Name = PartyOutcomePanel.NodeName };
        ui.AddChild(_outcome);
        ui.MoveChild(_outcome, GetNode<PauseMenu>("Ui/Root/PauseMenu").GetIndex());
        _outcome.LoadRequested += () => GetNode<PauseMenu>("Ui/Root/PauseMenu").OpenLoad();
        _outcome.MenuRequested += () => ExitToMenuRequested?.Invoke();

        // Iteration 2 (Б22): the battle mode's HUD, intro and result card (GameRoot.Battle.cs).
        AddBattleUi(ui, GetNode<PauseMenu>("Ui/Root/PauseMenu"));
    }

    public override void _Process(double delta)
    {
        // A menu (pause, console) blocks the host's speed keys; the world input handlers follow the same flag.
        // The world map (M5 slice C5) and a travel block it too.
        InputState.WorldInputBlocked = (_host?.InputBlocked ?? false) || InputState.WorldMapActive || (_host?.IsTravelling ?? false);

        // Iteration 2 (Б22): the battle mode follows the theatre of Core.
        UpdateBattleMode(delta);

        // The trade button lights up while a caravan stands at the storage or the hero stands at a town's market (M5 slice C3).
        Core.Trade.TradePartner? partner = _host is { IsRunning: true } host && host.Simulation.World is not null ? Core.Trade.TradePartners.Current(host.Simulation) : null;
        int hours = -1;
        if (partner is { Kind: Core.Trade.TradePartnerKind.Caravan } && _host is not null)
        {
            long ticksPerHour = Math.Max(1, _host.Simulation.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
            hours = (int)((partner.TicksLeft + ticksPerHour - 1) / ticksPerHour);
        }

        GetNodeOrNull<Hud>("Ui/Root/Hud")?.Buttons.SetCaravanHere(partner is not null, hours);

        // Wave 5a: the chief's button names his level and glows while a talent waits.
        if (_host is { IsRunning: true } running && running.Simulation.World is not null)
        {
            GetNodeOrNull<Hud>("Ui/Root/Hud")?.Buttons.SetChief(Core.Heroes.ChiefRules.Level(running.Simulation), Core.Heroes.ChiefRules.PendingChoices(running.Simulation) > 0);
        }
    }

    public override void _ExitTree()
    {
        if (_host is not null)
        {
            _host.SimulationChanged -= OnSimulationChanged;
        }

        // The shared look materials of the creatures (ADR 0018) go with the world they were drawn in.
        CreatureLook.Release();
    }

    // A left click on the map the army control held back (no fighter there, no box): a resident gets its card, else the hero
    // walks there when `walk` (with fighters selected the click only dropped them).
    // In the battle mode the ground belongs to the battle: no resident's card, no hero walking (03_combat_design §17.3).
    private void OnGroundClick(Vector2 screen, bool walk)
    {
        if (InputState.BattleActive)
        {
            return;
        }

        if (_residentPicker?.ClickAt(screen) != true && walk)
        {
            _playerInput?.ClickAt(screen);
        }
    }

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

    // The travel screen covers the world: the world view is hidden and stops processing (nothing is drawn); back on arrival.
    private void OnTravelShown(bool shown)
    {
        if (shown && _minimapView is { IsExpanded: true } minimap)
        {
            minimap.ToggleExpanded();
        }

        if (_worldView is not null)
        {
            _worldView.Visible = !shown;
            _worldView.ProcessMode = shown ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
        }

        if (!shown && _worldView is not null && _entities is { HasHero: true } && InputState.Mode == InputMode.Hero)
        {
            _worldView.Camera.Recenter();
        }
    }

    /// <summary>Connects every part to the running host and shows the current simulation.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        if (_travelScreen is not null)
        {
            _travelScreen.Host = host;
        }

        host.SimulationChanged += OnSimulationChanged;
        // Wave 5b-2: a campaign takes the selected fighters; iteration 2 (Б11): and the militia the «Войско» window asks for.
        World.TargetCard.SelectionSource = () => _commandMode?.Selected ?? [];
        World.TargetCard.MilitiaSource = () => _army?.MilitiaWanted ?? 0;
        // Iteration 2 И4: the letter's and the result card's «Ответный поход» open the map on the card of the raid's camp.
        LetterCard.RetaliationTarget = () => _host is { IsRunning: true } h ? Battle.CampaignTargets.RetaliationOf(h.Simulation) : 0;
        LetterCard.Retaliate = settlement => OpenTarget(settlement);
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
        _outpostFull?.Bind(host);
        _raidPanel?.Bind(host);
        _outcome?.Bind(host);
        _campaignNews?.Bind(host);
        if (_commandMode is not null)
        {
            _selectionBar?.Bind(host, _commandMode);
            _commandOverlay?.Bind(_commandMode);
            _squadStrip?.Bind(_commandMode);
            BindBattleOrders(_commandMode);
        }

        WireBuildingUi();
        WireWindows(host);
        DevConsolePanel console = GetNode<DevConsolePanel>("Ui/Root/DevConsolePanel");
        console.Bind(host);
        console.CameraRequested += (x, y) => CenterCamera(x, y);
        OnSimulationChanged();
    }

    // Vein tiles are outlined while a mine is chosen in the build mode or pointed at in the build menu.
    private void UpdateVeinHighlight()
    {
        string? id = BuildMode.BuildingId ?? _hoveredBuilding;
        bool mine = id is not null && _host?.Simulation is { } sim && sim.Content.TryGet(id, out Core.Content.BuildingDef def) && Core.Buildings.Mines.IsMine(def);
        _overlay?.SetVeinHighlight(mine);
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
        inspector.MoveRequested += entity => BuildMode.BeginMove(entity);
        BuildMode.Refused += key => _host?.ShowToast(key);
        inspector.CloseRequested += Selection.Clear;
        BuildMode.ToggleRequested += menu.ToggleVisible;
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
        // A building and a resident are never selected together.
        ResidentSelection.ResidentSelected += resident =>
        {
            if (resident != Core.Entities.EntityId.None)
            {
                Selection.Clear();
            }
        };
        Selection.BuildingSelected += entity =>
        {
            if (entity != Core.Entities.EntityId.None)
            {
                ResidentSelection.Clear();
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

    // The window buttons, the resource slots and the four information windows (residents, storage, factions, trade): one window
    // open at a time.
    private void WireWindows(SimulationHost host)
    {
        var residents = GetNode<ResidentsWindow>("Ui/Root/ResidentsWindow");
        var storage = GetNode<StorageWindow>("Ui/Root/StorageWindow");
        var factions = GetNode<FactionsWindow>("Ui/Root/FactionsWindow");
        var trade = GetNode<TradeWindow>("Ui/Root/TradeWindow");
        var hero = GetNode<HeroWindow>("Ui/Root/HeroWindow");
        var production = GetNode<ProductionWindow>("Ui/Root/ProductionWindow"); // iteration 2 (В5): «Производство», key P
        WindowButtons buttons = Hud.Buttons;
        ResourceBar resources = Hud.Resources;
        residents.Bind(host);
        // A resident selected on the map opens the window on its row; clearing the selection leaves the window as it is.
        ResidentSelection.ResidentSelected += resident =>
        {
            if (resident != Core.Entities.EntityId.None)
            {
                residents.Focus(resident);
            }
        };
        storage.Bind(host);
        factions.Bind(host);
        trade.Bind(host);
        hero.Bind(host);
        production.Bind(host);
        buttons.HeroRequested += hero.Toggle;
        buttons.ResidentsRequested += residents.Toggle;
        buttons.StorageRequested += storage.Toggle;
        buttons.FactionsRequested += factions.Toggle;
        buttons.TradeRequested += trade.Toggle;
        // Wave 1a (ONB-007): the factions window's actions for a friendly faction open the trade window on goods or specialists.
        factions.TradeRequested += specialists =>
        {
            trade.Open();
            trade.ShowTab(specialists);
        };
        // Wave 6: «Показать на карте» of a neighbour's lair order centres the camera on the lair.
        factions.ShowOnMapRequested += CenterCamera;
        buttons.BuildRequested += GetNode<BuildMenu>("Ui/Root/BuildMenu").ToggleVisible;
        buttons.MapRequested += () => _minimapView?.ToggleExpanded();
        // A click on a resource slot opens the storage window (the residents slot: the residents window), never closes it.
        resources.StorageRequested += storage.Open;
        resources.ResidentsRequested += residents.Open;
        residents.Opened += () => { storage.Close(); factions.Close(); trade.Close(); hero.Close(); production.Close(); _army?.Close(); };
        storage.Opened += () => { residents.Close(); factions.Close(); trade.Close(); hero.Close(); production.Close(); _army?.Close(); };
        factions.Opened += () => { residents.Close(); storage.Close(); trade.Close(); hero.Close(); production.Close(); _army?.Close(); };
        trade.Opened += () => { residents.Close(); storage.Close(); factions.Close(); hero.Close(); production.Close(); _army?.Close(); };
        hero.Opened += () => { residents.Close(); storage.Close(); factions.Close(); trade.Close(); production.Close(); _army?.Close(); };
        production.Opened += () => { residents.Close(); storage.Close(); factions.Close(); trade.Close(); hero.Close(); _army?.Close(); };
        if (_army is { } army)
        {
            // Iteration 2 (Б9): «Войско» (V) — «Собрать войско» opens the map on the card of the camp, «К войску» the battle mode again.
            army.Bind(host);
            army.Opened += () => { residents.Close(); storage.Close(); factions.Close(); trade.Close(); hero.Close(); production.Close(); };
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

        // A new game starts with the hero in the player's hands (the army control takes it out again next frame if it shelters).
        _commandMode?.SetHandsOff(false);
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
            // Follow the hero (F returns to it). Wave 1a (CTRL-011): WASD always belong to the hero and never pan; the arrows,
            // the screen edge, the middle button and the wheel move the camera.
            _worldView.Camera.FollowProvider = () => entities.HeroFollowPoint;
            _worldView.Camera.KeyPanEnabled = true;
            _worldView.Camera.WasdPanEnabled = false;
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
        _siege?.Unbind();
        _campaign?.Unbind();
        if (WorldArt.TryGetShared(out WorldArt art, out _))
        {
            _combat.Bind(_host.Simulation, art, _entities, _residents);
            _caravan?.Bind(_host.Simulation, art);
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

    // The hero went out of the player's hands (the shelter, commanding its raid from afar): the camera stops following it and
    // pans with the arrows, the edge and the middle button (wave 1a, CTRL-011: WASD never pan, they wait for the hero); back
    // in the player's hands the camera follows the hero again.
    private void ApplyHandsOff(bool off)
    {
        // In the battle mode the camera is free whatever the hero does (it comes back with the mode's end).
        if (_worldView is null || _entities is not { HasHero: true } || InputState.BattleActive)
        {
            return;
        }

        if (off)
        {
            _worldView.Camera.Release();
        }
        else
        {
            _worldView.Camera.Recenter();
        }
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
