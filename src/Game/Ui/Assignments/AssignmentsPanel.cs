using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Game.Sim;
using Game.Ui.Card;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui.Assignments;

/// <summary>
/// «Назначения» (UI v2 wave 4, CONTROLS §4.2, FINAL-SPEC §5.6, mockup 04_assign; FR-NPC-06): the one place where residents are put to
/// work, a panel sliding up from the bottom so the town stays in sight above it (key J, «Сменить» of the building card). Left, the
/// board: a column per workplace (its medal, name, state — green when it works, red with the reason when it stands — the portrait slots
/// of its crew and its free places, the recipe and progress at the foot), filtered «Все / Стоят / Мастерские / Армия» (the old window
/// «Производство» is the filter «Мастерские»). Right, «Свободные и кому лучше»: for the chosen place the best resident with the reasons
/// as chips (free or busy, how far, the skill) and «Поставить», then the free hands and whom to move; for a barracks or a post the roles
/// and whom to recruit; «Нанять у каравана» lists the caravan's masters. A face is dragged onto a place, or a place is clicked and then a
/// face (or a face, then a place). Every move goes through Core: <see cref="AssignResidentCommand"/>, <see cref="RecruitSoldierCommand"/>,
/// <see cref="HireSpecialistCommand"/>; a move that drops work or changes a trade, and every recruit (soldiers are never disbanded), asks
/// first next to the button with what it costs.
/// </summary>
public partial class AssignmentsPanel : ToggleWindow
{
    /// <summary>Node name of the panel.</summary>
    public const string NodeName = "AssignmentsPanel";

    /// <summary>Filter «Все».</summary>
    public const int FilterAll = 0;

    /// <summary>Filter «Стоят»: places that stand for a reason the player can act on.</summary>
    public const int FilterIdle = 1;

    /// <summary>Filter «Мастерские»: the workshops (the old window «Производство»).</summary>
    public const int FilterWorkshops = 2;

    /// <summary>Filter «Армия»: the garrisons.</summary>
    public const int FilterArmy = 3;

    private const int PanelHeight = 600;

    // The slide of the panel from below on opening, in seconds.
    private const float SlideSeconds = 0.18f;

    private static readonly string[] _filterKeys = ["ui.assign.filter.all", "ui.assign.filter.idle", "ui.assign.filter.workshops", "ui.assign.filter.army"];

    private readonly List<WorkColumn> _columns = [];
    private readonly KitButton[] _filters = new KitButton[4];
    private readonly List<Workplace> _places = [];
    private HBoxContainer _board = null!;
    private ScrollContainer _boardScroll = null!;
    private Label _freeHands = null!;
    private Label _empty = null!;
    private KitButton _caravanButton = null!;
    private KitButton _barracksButton = null!;
    private Label _hint = null!;
    private CardPopup _ask = null!;
    private SimulationHost? _watched;
    private int _filter = FilterAll;
    private float _slide;

    // The column to bring into view once the board is laid out.
    private EntityId _scrollTarget = EntityId.None;

    /// <summary>One workplace of the board as computed this refresh.</summary>
    private sealed record Workplace(EntityId Building, BuildingDef Def, JobKind Kind, int Slots, bool Garrison, bool Post, IReadOnlyList<EntityId> Crew,
        string? Reason, bool Stands, RecipeDef? Recipe);

    /// <summary>The place chosen on the board (the right column is about it), or none.</summary>
    public EntityId Chosen { get; private set; }

    /// <summary>The filter of the board.</summary>
    public int Filter => _filter;

    /// <summary>The columns shown, in order.</summary>
    public IReadOnlyList<WorkColumn> Columns => [.. _columns.Where(c => c.Visible)];

    /// <summary>The question asked next to a button (a move, a trade change, a recruit); smoke tests answer it.</summary>
    public CardPopup Question => _ask;

    /// <summary>«Нанять у каравана».</summary>
    public KitButton CaravanButton => _caravanButton;

    /// <summary>«Найм в казарму».</summary>
    public KitButton BarracksButton => _barracksButton;

    /// <summary>The line at the foot (the hint, or why a face cannot go to a place).</summary>
    public string HintText => _hint.Text;

    /// <summary>The panel opened on a place: the owner moves the camera so the place is not under the panel.</summary>
    public event Action<EntityId>? PlaceFocused;

    /// <summary>A second click on the chosen column asks to show its building card.</summary>
    public event Action<EntityId>? BuildingRequested;

    /// <summary>The player asked for the hub «Люди» from the head.</summary>
    public event Action? PeopleRequested;

    /// <inheritdoc/>
    protected override Key ToggleKey => Key.J;

    /// <inheritdoc/>
    protected override Vector2 WindowSize => new(Tok.WindowWidth(WindowClass.L) + Tok.CardWidth * 2, PanelHeight);

    /// <inheritdoc/>
    protected override string TitleKey => "ui.assign.title";

    /// <inheritdoc/>
    protected override bool ScrollsContent => false;

    public override void _Ready()
    {
        Name = NodeName;
        base._Ready();
        Place();
        GetViewport().SizeChanged += Place;
        UiScale.Changed += Place;
        Opened += () =>
        {
            _slide = 1f;
            Place();
        };
    }

    public override void _ExitTree()
    {
        base._ExitTree();
        if (_watched is not null)
        {
            _watched.SimulationChanged -= ForgetWorld;
            _watched = null;
        }

        UiScale.Changed -= Place;
        if (GetViewport() is { } viewport)
        {
            viewport.SizeChanged -= Place;
        }
    }

    /// <inheritdoc/>
    protected override void OnBound()
    {
        if (_watched is not null)
        {
            _watched.SimulationChanged -= ForgetWorld;
        }

        _watched = Host;
        if (_watched is not null)
        {
            _watched.SimulationChanged += ForgetWorld;
        }

        ForgetWorld();
    }

    // A load or a new game: the place chosen and the face in hand are ids of the old world (they may name other entities now).
    private void ForgetWorld()
    {
        Chosen = EntityId.None;
        _held = null;
        _scrollTarget = EntityId.None;
    }

    /// <summary>Opens the panel on <paramref name="building"/> (a workplace) chosen; the board shows it whatever the filter.</summary>
    public void Focus(EntityId building)
    {
        Chosen = building;
        _bestIndex = 0;
        _caravanMode = false;
        _held = null;
        if (_filter != FilterAll && Host is { IsRunning: true } host && host.Simulation.World is { } world && world.Buildings.Has(building))
        {
            ShowFilter(FilterAll);
        }

        if (!IsOpen)
        {
            Open();
        }
        else
        {
            Refresh();
        }

        if (building != EntityId.None)
        {
            PlaceFocused?.Invoke(building);
            _scrollTarget = building;
        }
    }

    /// <summary>Chooses a filter as its tab does.</summary>
    public void ShowFilter(int filter)
    {
        _filter = Math.Clamp(filter, FilterAll, FilterArmy);
        for (int i = 0; i < _filters.Length; i++)
        {
            _filters[i].SetPressedNoSignal(i == _filter);
        }

        Refresh();
    }

    public override void _Process(double delta)
    {
        base._Process(delta);
        if (_scrollTarget != EntityId.None && IsOpen && _boardScroll.Size.X > 0)
        {
            ScrollTo(_scrollTarget);
            _scrollTarget = EntityId.None;
        }

        if (_slide > 0)
        {
            _slide = Math.Max(0, _slide - ((float)delta / SlideSeconds));
            Place();
        }
    }

    /// <inheritdoc/>
    protected override void BuildHead(HBoxContainer head)
    {
        ArgumentNullException.ThrowIfNull(head);
        head.AddChild(new TextureRect
        {
            Texture = WorkshopUi.WindowIcon("residents"),
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            CustomMinimumSize = new Vector2(Tok.IconM, Tok.IconM),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        });
        Label title = UiTheme.Label(TitleKey, UiTheme.WindowTitle);
        title.Name = "Title";
        title.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(title);
        head.AddChild(new KeyCap("AssignKey", "J") { SizeFlagsVertical = SizeFlags.ShrinkCenter });
        head.AddChild(new Control { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(Tok.SpaceXl, 0) });
        for (int i = 0; i < _filters.Length; i++)
        {
            int filter = i;
            _filters[i] = new KitButton("AssignFilter" + i.ToString(CultureInfo.InvariantCulture), ButtonKind.Secondary, _filterKeys[i])
            {
                ToggleMode = true,
                ThemeTypeVariation = UiTheme.TabButton,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
            };
            _filters[i].SetPressedNoSignal(i == _filter);
            _filters[i].Pressed += () => ShowFilter(filter);
            head.AddChild(_filters[i]);
        }

        head.AddChild(new Control { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _freeHands = UiTheme.Label(string.Empty, UiTheme.Muted);
        _freeHands.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _freeHands.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(_freeHands);

        // UI v2 wave 5: the hub «Люди» (the trades and the residents) one press away.
        var people = new KitButton("AssignPeople", ButtonKind.Secondary, "ui.assign.people") { TooltipText = "ui.assign.people.tip", SizeFlagsVertical = SizeFlags.ShrinkCenter };
        people.SetKey("P");
        people.Pressed += () => PeopleRequested?.Invoke();
        head.AddChild(people);
    }

    /// <inheritdoc/>
    protected override void BuildContent(VBoxContainer column)
    {
        ArgumentNullException.ThrowIfNull(column);
        var main = new HBoxContainer { Name = "Main", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        _boardScroll = new ScrollContainer
        {
            Name = "Board",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
        };
        _board = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        _boardScroll.AddChild(_board);
        _empty = UiTheme.Label("ui.assign.empty", UiTheme.Muted);
        _empty.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _empty.CustomMinimumSize = new Vector2(Tok.TooltipWidth, 0);
        _board.AddChild(_empty);
        main.AddChild(_boardScroll);
        main.AddChild(new VSeparator { MouseFilter = MouseFilterEnum.Ignore });
        main.AddChild(BuildSide());
        column.AddChild(main);

        column.AddChild(new HSeparator { MouseFilter = MouseFilterEnum.Ignore });
        var foot = new HBoxContainer { Name = "Foot", MouseFilter = MouseFilterEnum.Ignore };
        _caravanButton = new KitButton("AssignCaravan", ButtonKind.Secondary) { TooltipText = "ui.assign.caravan.tip" };
        _caravanButton.Pressed += ToggleCaravan;
        _barracksButton = new KitButton("AssignBarracks", ButtonKind.Secondary) { TooltipText = "ui.assign.barracks.tip" };
        _barracksButton.Pressed += ChooseBarracks;
        foot.AddChild(FootIcon(WorkshopUi.WindowIcon("trade")));
        foot.AddChild(_caravanButton);
        foot.AddChild(FootIcon(WorkshopUi.BuildingIcon("barracks")));
        foot.AddChild(_barracksButton);
        _hint = UiTheme.Label("ui.assign.hint", UiTheme.Muted, HorizontalAlignment.Right);
        _hint.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _hint.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _hint.ClipText = true;
        foot.AddChild(_hint);
        foot.AddChild(new KeyCap("AssignEsc", "Esc") { SizeFlagsVertical = SizeFlags.ShrinkCenter });
        column.AddChild(foot);

        _ask = new CardPopup { Name = "Question" };
        AddChild(_ask);
    }

    /// <inheritdoc/>
    protected override void Update(SimulationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        Simulation sim = host.Simulation;
        if (sim.World is not { } world)
        {
            return;
        }

        CollectPlaces(sim, world);
        int idle = _places.Count(p => p.Stands);
        int shops = _places.Count(p => p.Kind == JobKind.Craft);
        int army = _places.Count(p => p.Garrison);
        int[] counts = [_places.Count, idle, shops, army];
        for (int i = 0; i < _filters.Length; i++)
        {
            string text = Tr(_filterKeys[i]) + "  " + counts[i].ToString(CultureInfo.InvariantCulture);
            if (_filters[i].Text != text)
            {
                _filters[i].Text = text;
            }
        }

        if (Chosen != EntityId.None && !_places.Any(p => p.Building == Chosen))
        {
            Chosen = EntityId.None;
        }

        int shown = 0;
        foreach (Workplace place in _places)
        {
            bool pass = _filter switch
            {
                FilterIdle => place.Stands,
                FilterWorkshops => place.Kind == JobKind.Craft,
                FilterArmy => place.Garrison,
                _ => true,
            };
            if (!pass && place.Building != Chosen)
            {
                continue;
            }

            ShowColumn(sim, ColumnAt(shown++), place);
        }

        for (int i = shown; i < _columns.Count; i++)
        {
            _columns[i].Visible = false;
        }

        _empty.Visible = shown == 0;
        SetText(_freeHands, BuildingText.Format(this, "ui.assign.free_hands", FreeHands(sim, world).Count));
        UpdateSide(sim, world);
        UpdateFoot(sim, world);
    }

    private static TextureRect FootIcon(Texture2D? icon) => new()
    {
        Texture = icon,
        MouseFilter = MouseFilterEnum.Ignore,
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        TextureFilter = TextureFilterEnum.Nearest,
        CustomMinimumSize = new Vector2(Tok.IconM, Tok.IconM),
        SizeFlagsVertical = SizeFlags.ShrinkCenter,
    };

    // Every finished workplace and garrison of the player, in the order of the trades (gathering, crafts, food, then the army).
    private void CollectPlaces(Simulation sim, GameWorld world)
    {
        _places.Clear();
        ContentCatalog content = sim.Content;
        foreach (EntityId entity in world.Buildings.Entities)
        {
            Building b = world.Buildings.Get(entity);
            if (b.Settlement != Building.PlayerSettlement || b.State != BuildingState.Active)
            {
                continue;
            }

            bool garrison = false;
            if (!WorkCrews.TryGetWork(content, b, out JobKind kind, out int slots) && !(garrison = WorkCrews.TryGetGarrison(content, b, out _, out slots)))
            {
                continue;
            }

            IReadOnlyList<EntityId> crew = WorkCrews.Of(world, entity);
            bool post = garrison && JobBoard.IsPostGarrison(sim, entity);
            if (garrison && !post)
            {
                crew = [.. crew, .. JobBoard.SoldiersAway(sim, entity)];
            }

            Workshop shop = world.Workshops.TryGet(entity, out Workshop s) ? s : default;
            RecipeDef? recipe = kind == JobKind.Craft && world.Workshops.Has(entity) ? content.Get<RecipeDef>(shop.Recipe) : null;
            string? reason = garrison ? null : WorkshopUi.IdleReason(sim, entity, b, kind, crew.Count, recipe, shop);

            // A workshop whose product is at its «держать N» does not stand: it waits on purpose.
            bool stands = reason is not null && !(recipe is not null && reason == "limit_reached");
            _places.Add(new Workplace(entity, Construction.DefOf(content, b), kind, slots, garrison, post, crew, reason, stands, recipe));
        }

        _places.Sort((a, b) => Order(a).CompareTo(Order(b)) is var c and not 0 ? c : a.Building.Index.CompareTo(b.Building.Index));

        static int Order(Workplace p) => p.Garrison ? 4 : p.Def.Category switch
        {
            "extraction" => 0,
            "crafting" => 1,
            "food" => 2,
            _ => 3,
        };
    }

    private WorkColumn ColumnAt(int index)
    {
        while (_columns.Count <= index)
        {
            var column = new WorkColumn { Name = "Column" + _columns.Count.ToString(CultureInfo.InvariantCulture) };
            column.Chosen += OnColumn;
            column.FacePressed += OnFace;
            column.Dropped += (c, face) => Move(face.Resident, c.Building, c);
            _columns.Add(column);
            _board.AddChild(column);
        }

        _columns[index].Visible = true;
        return _columns[index];
    }

    // One column: the medal, the name, two short lines of state, the faces and free places, the recipe and the progress.
    private void ShowColumn(Simulation sim, WorkColumn column, Workplace place)
    {
        ContentCatalog content = sim.Content;
        string name = Tr(BuildingText.NameKey(place.Def.Id));
        (string state, StatusKind kind) = StateOf(sim, place);
        string foot = string.Empty;
        int permille = -1;
        string percent = string.Empty;
        if (place.Recipe is { } recipe)
        {
            foot = string.Join(" + ", recipe.Inputs.Select(i => i.Count.ToString(CultureInfo.InvariantCulture))) + " → "
                + recipe.Output.Count.ToString(CultureInfo.InvariantCulture) + " " + BuildingText.ItemName(this, content, recipe.Output.Item);
            permille = WorkshopProgress.Of(sim, place.Building)?.Permille ?? 0;
            percent = (permille / 10).ToString(CultureInfo.InvariantCulture) + " %";
        }
        else if (place.Garrison)
        {
            foot = Tr("ui.assign.foot.garrison");
            permille = place.Slots == 0 ? 0 : place.Crew.Count * 1000 / place.Slots;
            percent = (permille / 10).ToString(CultureInfo.InvariantCulture) + " %";
        }
        else if (Construction.LevelOf(content, sim.World!.Buildings.Get(place.Building)).Work?.Item is { } item)
        {
            foot = BuildingText.ItemName(this, content, item);
            permille = place.Slots == 0 ? 0 : place.Crew.Count * 1000 / place.Slots;
            percent = place.Crew.Count.ToString(CultureInfo.InvariantCulture) + "/" + place.Slots.ToString(CultureInfo.InvariantCulture);
        }

        column.Show(place.Building, WorkshopUi.BuildingIcon(place.Def.Id), name, state, kind, foot, permille, percent, place.Building == Chosen);
        int slot = 0;
        foreach (EntityId member in place.Crew)
        {
            DragFace face = column.Slot(slot++);
            face.Resident = member;
            face.PortraitId = ResidentFaces.PortraitOf(sim, member);
            bool held = _held?.Resident == member;
            face.Show(face.PortraitId, ResidentFaces.NameOf(sim, member), ResidentFaces.SkillAt(sim, member, place.Building), held);
        }

        for (int i = place.Crew.Count; i < place.Slots; i++)
        {
            DragFace face = column.Slot(slot++);
            face.Resident = EntityId.None;
            face.PortraitId = null;
            face.ShowEmpty(Tr(place.Garrison ? "ui.assign.slot.hire" : "ui.assign.slot.here"), place.Building == Chosen);
        }

        column.HideFrom(slot);
    }

    // The two short lines of a column's state and their colour.
    private (string Text, StatusKind Kind) StateOf(Simulation sim, Workplace place)
    {
        ContentCatalog content = sim.Content;
        if (place.Garrison)
        {
            return (BuildingText.Format(this, "ui.assign.state.garrison", place.Crew.Count, place.Slots), place.Crew.Count >= place.Slots ? StatusKind.Good : StatusKind.Info);
        }

        if (place.Reason is { } reason && place.Stands)
        {
            string text = reason == "no_inputs" && WorkshopUi.WaitedItem(sim, place.Building) is { } item
                ? BuildingText.Format(this, "ui.assign.reason.no_input_item", BuildingText.ItemName(this, content, item))
                : Tr("ui.assign.reason." + reason);
            return (text, reason == "limit_reached" ? StatusKind.Warn : StatusKind.Bad);
        }

        if (place.Recipe is { } recipe)
        {
            string item = BuildingText.ItemName(this, content, recipe.Output.Item);
            int limit = content.TryGetId(recipe.Output.Item, out DefId output) ? StockLimits.IndexOf(content, output) : -1;
            int hold = limit < 0 ? LaborBalanceDef.Unlimited : StockLimits.HoldOf(sim, limit);
            if (hold == 0)
            {
                // «Держать 0»: the player switched the workshop off without pulling it down.
                return (item + "\n" + Tr("ui.assign.state.off"), StatusKind.Info);
            }

            string mode = hold < 0 ? Tr("ui.assign.state.unlimited") : BuildingText.Format(this, "ui.assign.state.keep", hold);
            return ("✓ " + item + "\n" + mode, StatusKind.Good);
        }

        return ("✓ " + BuildingText.Format(this, "ui.assign.state.crew", place.Crew.Count, place.Slots), StatusKind.Good);
    }

    // The panel's box: from the dock to the minimap's column, at the foot of the canvas (all the width when the canvas is narrow).
    private void Place()
    {
        Vector2 canvas = UiRoot.Of(this) is { } root ? root.Size : GetViewportRect().Size;
        float left = Hud.SatelliteLeft;
        float width = canvas.X - left - MinimapLayout.ColumnClear + Tok.SpaceS;
        if (width < Tok.WindowWidth(WindowClass.L))
        {
            width = canvas.X - left - Tok.SpaceM;
        }

        float height = Math.Min(PanelHeight, canvas.Y - Tok.TopBarHeight - (canvas.Y * 0.3f));
        SetAnchorsPreset(LayoutPreset.BottomLeft);
        GrowHorizontal = GrowDirection.End;
        GrowVertical = GrowDirection.Begin;
        float drop = height * _slide * _slide;
        OffsetLeft = left;
        OffsetRight = left + width;
        OffsetBottom = -Tok.SpaceM + drop;
        OffsetTop = OffsetBottom - height;
        CustomMinimumSize = new Vector2(width, height);
    }

    // Brings the column of `building` into view.
    private void ScrollTo(EntityId building)
    {
        // Deferred: the panel may be gone by now (a new game, a smoke test's root freed).
        if (!IsInstanceValid(this) || !IsInsideTree())
        {
            return;
        }

        WorkColumn? column = _columns.FirstOrDefault(c => IsInstanceValid(c) && c.Visible && c.Building == building);
        if (column is not null)
        {
            // Only sideways: the column's head stays in view.
            float left = column.Position.X;
            float right = left + column.Size.X;
            float view = _boardScroll.Size.X;
            if (left < _boardScroll.ScrollHorizontal)
            {
                _boardScroll.ScrollHorizontal = (int)left;
            }
            else if (right > _boardScroll.ScrollHorizontal + view)
            {
                _boardScroll.ScrollHorizontal = (int)(right - view);
            }

            _boardScroll.ScrollVertical = 0;
        }
    }

    // The residents who hold no place: not in a crew, no soldier, not leaving; the idle first.
    private static List<EntityId> FreeHands(Simulation sim, GameWorld world)
    {
        var free = new List<(EntityId Id, bool Idle)>();
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (residents[i].State == ResidentState.Leaving || ResidentFaces.IsSoldier(sim, residents[i]) || WorkCrews.WorkplaceOf(world, owners[i]) != EntityId.None)
            {
                continue;
            }

            free.Add((owners[i], world.Jobs.Get(owners[i]).Kind == JobKind.None));
        }

        return [.. free.OrderByDescending(f => f.Idle).ThenBy(f => f.Id.Index).Select(f => f.Id)];
    }

    private static void SetText(Label label, string text)
    {
        if (label.Text != text)
        {
            label.Text = text;
        }
    }

    private static void SetText(Button button, string text)
    {
        if (button.Text != text)
        {
            button.Text = text;
        }
    }
}
