using System.Globalization;
using System.Text;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Sim;
using Game.Sim;
using Game.Ui.Card;
using Game.Ui.Kit;
using Game.Ui.Scenes;
using Godot;

namespace Game.Ui;

/// <summary>
/// The building card (UI v2 wave 4, CONTROLS §4.1, FINAL-SPEC §5.5, mockups 01_town and 02_cards; FR-BUILD-09, FR-BUILD-12,
/// FR-BUILD-13): one skeleton for every building, 440 wide at the right under the top bar. The head: a round state mark, the name
/// centred and «Ремесло · уровень 1 из 3 ◆◇◇» under it, the close cross. The scene: a looped pixel animation of the building
/// (<see cref="SceneView"/>; the forge forges a sword or a bow or its smith sleeps), with the state line over its foot — what it does
/// with the progress, or the reason it stands in red, a click on which leads to the remedy. The body: the order of a workshop
/// (<c>InspectorPanel.Work.cs</c>: recipe tiles, the quantity ribbon, three modes), the workers, the garrison or the dwellers with
/// «Сменить J» to «Назначения», and every block of the older inspector in the same skeleton (the siege, the scout lodge, a storage's stock and limits, a mine's vein). The foot:
/// «Улучшить» with its price as chips (the top bar lights what is missing while the pointer is on it) and «⋯» (Перенести, Снести
/// red, after a question with the refund). Whether an order is possible is answered by Core (<see cref="Construction.CheckUpgrade"/>,
/// <see cref="Construction.CheckDemolish"/>); the card only shows the answer and sends commands through <see cref="SimulationHost.Send"/>.
/// Refusals of the commands themselves come back as toasts (<see cref="BuildingMessages"/>).
/// </summary>
public partial class InspectorPanel : Control
{
    private const int FramesPerRefresh = 3;
    private const int PermilleOfWhole = 1000;
    private const int SceneHeight = 220;
    private const int SceneCompactHeight = 110;

    // The least height of the body before the card may cover the minimap.
    private const int BodyLeast = 200;

    private readonly StringBuilder _text = new();
    private SimulationHost? _host;
    private VBoxContainer _column = null!;
    private StateMark _mark = null!;
    private Label _title = null!;
    private Label _info = null!;
    private Control _sceneBox = null!;
    private SceneView _scene = null!;
    private StatusRibbon _ribbon = null!;
    private ScrollContainer _scroll = null!;
    private VBoxContainer _body = null!;
    private HBoxContainer _foot = null!;
    private Label _details = null!;
    private Label _stock = null!;
    private StockLimitList _gather = null!;
    private PanelContainer _upgradeBox = null!;
    private Label _upgradeTime = null!;
    private HFlowContainer _chips = null!;
    private readonly List<CostChip> _chipPool = [];
    private Label _upgradeInfo = null!;
    private Label _upgradeLineInfo = null!;
    private Label _demolishInfo = null!;
    private Label _cancelInfo = null!;
    private Label _topLevel = null!;
    private KitButton _more = null!;
    private CardPopup _menu = null!;
    private CardPopup _ask = null!;
    private Action? _fix;
    private int _frame;

    /// <summary>The player asked to move the building (the owner starts the build mode in move mode).</summary>
    public event Action<EntityId>? MoveRequested;

    /// <summary>«Сменить», «+» without a free laborer, a barracks' recruit: the owner opens «Назначения» on the building.</summary>
    public event Action<EntityId>? AssignmentsRequested;

    /// <summary>A remedy that is another building (the producer of a missing input): the owner selects it.</summary>
    public event Action<EntityId>? SelectRequested;

    /// <summary>A remedy that is the storage (a full store, a stock limit): the owner opens the storage window.</summary>
    public event Action? StorageRequested;

    /// <summary>The shown building, or <see cref="EntityId.None"/> when the card is closed.</summary>
    public EntityId Selected { get; private set; }

    /// <summary>Raised by the close cross; the owner clears the selection, which hides the card.</summary>
    public event Action? CloseRequested;

    /// <summary>The «Улучшить» button.</summary>
    public KitButton UpgradeButton { get; private set; } = null!;

    /// <summary>The «Улучшить линию» button of a wall segment (<see cref="UpgradeWallLineCommand"/>).</summary>
    public Button UpgradeLineButton { get; private set; } = null!;

    /// <summary>The line under the upgrade-the-line button: the whole line's cost and how far the materials go.</summary>
    public string UpgradeLineInfoText => _upgradeLineInfo.Text;

    /// <summary>«Перенести» in the «⋯» menu.</summary>
    public Button MoveButton { get; private set; } = null!;

    /// <summary>«Снести» in the «⋯» menu.</summary>
    public Button DemolishButton { get; private set; } = null!;

    /// <summary>«Отменить» (construction, upgrade, move).</summary>
    public Button CancelButton { get; private set; } = null!;

    /// <summary>The «⋯» button.</summary>
    public Button MoreButton => _more;

    /// <summary>The «⋯» menu.</summary>
    public CardPopup Menu => _menu;

    /// <summary>The question next to a button (the demolition's), for the smoke tests.</summary>
    public CardPopup Question => _ask;

    /// <summary>The gathering toggles shown for a storage (24.10.2026, P-77).</summary>
    public StockLimitList LimitList => _gather;

    /// <summary>The translated title (building name).</summary>
    public string TitleText => _title.Text;

    /// <summary>The subtitle and the details: the kind and level, the owner of a foreign building.</summary>
    public string InfoText => _details.Visible && _details.Text.Length > 0 ? _info.Text + "\n" + _details.Text : _info.Text;

    /// <summary>The line under the upgrade: the reason it is shut, or its cost.</summary>
    public string UpgradeInfoText => _upgradeInfo.Text;

    /// <summary>The refund of a demolition, or the reason it is shut.</summary>
    public string DemolishInfoText => _demolishInfo.Text;

    /// <summary>The scene of the card.</summary>
    public SceneView Scene => _scene;

    /// <summary>The state line over the scene.</summary>
    public StatusRibbon Ribbon => _ribbon;

    /// <summary>UX-32: «Улучшить» is in the foot pinned under the scrolling body (it never scrolls out of sight); for smoke.</summary>
    public bool UpgradePinned => !_scroll.IsAncestorOf(UpgradeButton) && _foot.IsAncestorOf(UpgradeButton);

    /// <summary>The chips of the upgrade's price as shown.</summary>
    public IReadOnlyList<CostChip> PriceChips => [.. _chipPool.Where(c => c.Visible)];

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        SetAnchorsPreset(LayoutPreset.TopRight);
        GrowHorizontal = GrowDirection.Begin;
        int edge = Tok.SpaceXs;
        _column = new VBoxContainer { Name = "Column", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, Position = new Vector2(edge, edge) };
        AddChild(_column);
        _column.AddChild(BuildHead());
        _column.AddChild(BuildScene());

        _scroll = new ScrollContainer { Name = "Scroll", HorizontalScrollMode = ScrollContainer.ScrollMode.ShowNever, MouseFilter = MouseFilterEnum.Pass };
        var inner = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        inner.AddChild(Gap());
        _body = new VBoxContainer { Name = "Body", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, ThemeTypeVariation = UiTheme.TightColumn };
        inner.AddChild(_body);
        inner.AddChild(Gap());
        _scroll.AddChild(inner);
        _column.AddChild(_scroll);

        _body.AddChild(new Control { MouseFilter = MouseFilterEnum.Ignore });
        _details = Wrapped(small: true);
        _details.Name = "Details";
        _body.AddChild(_details);
        _stock = Wrapped();
        _body.AddChild(_stock);
        // Step 4, wave 4.7 (UX-40): «почему не работает» of the building and, on the town hall, of the newcomers.
        _why = new WhyNotCard("BuildingWhy") { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _why.FixPressed += OnWhyFix;
        _body.AddChild(_why);
        _whyArrivals = new WhyNotCard("ArrivalsWhy") { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _whyArrivals.FixPressed += OnWhyFix;
        _body.AddChild(_whyArrivals);
        _body.AddChild(BuildTrophies()); // step 4, wave 4.18 (A3-30): the hall of trophies on the town hall
        _gather = StockLimitList.Create(() => _host);
        _body.AddChild(_gather);
        _body.AddChild(BuildWork());
        _body.AddChild(BuildSiege());
        _body.AddChild(BuildLadder());
        _body.AddChild(new Control { MouseFilter = MouseFilterEnum.Ignore });

        // UX-32: the foot («Улучшить», its price, «Отменить», «⋯») is pinned under the scrolling body, so on a short canvas
        // (1280×720) the main button never scrolls out of sight; only the body above it scrolls.
        _foot = new HBoxContainer { Name = "FootRow", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _foot.AddChild(Gap());
        Control foot = BuildFoot();
        foot.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _foot.AddChild(foot);
        _foot.AddChild(Gap());
        _column.AddChild(_foot);

        _menu = new CardPopup { Name = "MoreMenu" };
        AddChild(_menu);
        _ask = new CardPopup { Name = "Question" };
        AddChild(_ask);
        BuildMenu();
        Layout();
        GetViewport().SizeChanged += Layout;
        UiScale.Changed += Layout;
    }

    /// <summary>Connects the card to the host. The card closes when the simulation is replaced.</summary>
    public void Bind(SimulationHost host)
    {
        if (_host is not null)
        {
            _host.SimulationChanged -= OnSimulationChanged;
        }

        _host = host;
        host.SimulationChanged += OnSimulationChanged;
        Hide();
    }

    public override void _ExitTree()
    {
        if (_host is not null)
        {
            _host.SimulationChanged -= OnSimulationChanged;
        }

        UiScale.Changed -= Layout;
        if (GetViewport() is { } viewport)
        {
            viewport.SizeChanged -= Layout;
        }
    }

    private void OnSimulationChanged() => Hide();

    /// <summary>Opens the card for <paramref name="building"/>. Does nothing for an entity that is not a building.</summary>
    public void Show(EntityId building)
    {
        if (_host is not { IsRunning: true } || _host.Simulation.World is not { } world || !world.Buildings.Has(building))
        {
            Hide();
            return;
        }

        if (building != Selected)
        {
            _menu.Close();
            _ask.Close();
            _scroll.ScrollVertical = 0;
        }

        Selected = building;
        Visible = true;
        Refresh();
    }

    /// <summary>Closes the card and forgets the building.</summary>
    public new void Hide()
    {
        Selected = EntityId.None;
        Visible = false;
        _menu?.Close();
        _ask?.Close();
    }

    public override void _Process(double delta)
    {
        if (Visible && ++_frame % FramesPerRefresh == 0)
        {
            Refresh();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && Visible)
        {
            Refresh();
        }
    }

    public override void _Draw()
    {
        // The card's frame: the windows' panel (gold ticks on glass, leather corners on paper).
        DrawStyleBox(GetThemeStylebox("panel", UiTheme.WindowPanel), new Rect2(Vector2.Zero, Size));
    }

    /// <summary>Recomputes the whole card from the simulation now.</summary>
    public void Refresh()
    {
        if (_host is not { IsRunning: true } || _host.Simulation.World is not { } world || !world.Buildings.TryGet(Selected, out Building building))
        {
            Hide();
            return;
        }

        Simulation sim = _host.Simulation;
        ContentCatalog content = sim.Content;
        BuildingDef def = Construction.DefOf(content, building);

        // Wave 3 (CON-010): a level may have its own name (the town hall III is the castle of the fortress).
        string levelKey = BuildingText.NameKey(def.Id) + ".l" + building.Level.ToString(CultureInfo.InvariantCulture);
        string levelName = Tr(levelKey);
        SetText(_title, levelName != levelKey ? levelName : Tr(BuildingText.NameKey(def.Id)));
        bool own = building.Settlement == Building.PlayerSettlement;
        SetText(_info, Subtitle(def, building));
        ShowDetails(sim, world, def, building, own);
        ShowStock(world, content, def, building);
        ShowWork(sim, world, def, building);
        ShowWhy(sim, def, building, own);
        ShowTrophies(sim, def, building, own);
        ShowSiege(sim, world, def, building, own);
        ShowLadder(sim, def, building, own);

        bool constructing = building.State == BuildingState.Constructing;
        bool active = building.State == BuildingState.Active;
        ShowUpgrade(sim, def, building, constructing);
        ShowUpgradeLine(sim, def);
        MoveButton.Visible = own && !constructing;
        MoveButton.Disabled = !active;
        ShowDemolish(sim, def, building, constructing);
        ShowCancel(world, content, def, building, active);
        if (!own)
        {
            _work.Visible = false;
            _upgradeBox.Visible = false;
            UpgradeButton.Visible = false;
            _upgradeInfo.Visible = false;
            UpgradeLineButton.Visible = false;
            _upgradeLineInfo.Visible = false;
            DemolishButton.Visible = false;
            _demolishInfo.Visible = false;
            CancelButton.Visible = false;
            _cancelInfo.Visible = false;
        }

        _more.Visible = own && (MoveButton.Visible || DemolishButton.Visible);
        _topLevel.Visible = own && !constructing && !_upgradeBox.Visible && building.Level >= def.Levels.Count;
        ShowScene(sim, world, def, building);
        Layout();
    }

    /// <summary>The «почему не работает» card of the building (wave 4.7, UX-40; smoke tests read it).</summary>
    public WhyNotCard Why => _why;

    /// <summary>The same card of the newcomers, shown on the town hall.</summary>
    public WhyNotCard ArrivalsWhy => _whyArrivals;

    private WhyNotCard _why = null!;
    private WhyNotCard _whyArrivals = null!;

    // Step 4, wave 4.7 (UX-40): a building of the player that stands finished and does not do its work says why, line by line, with a fix link;
    // the town hall also says why newcomers do not come. A working building shows no card.
    private void ShowWhy(Simulation sim, BuildingDef def, Building building, bool own)
    {
        bool shown = own && building.State == BuildingState.Active;
        if (!shown)
        {
            _why.Show(string.Empty, []);
            _whyArrivals.Show(string.Empty, []);
            return;
        }

        _why.Show(Tr("ui.why.building.title"), BuildingDiagnosis.Of(sim, Selected));
        if (Construction.IsCenter(def))
        {
            _whyArrivals.Show(Tr("ui.why.arrivals.title"), Core.Residents.Arrivals.Diagnose(sim));
        }
        else
        {
            _whyArrivals.Show(string.Empty, []);
        }
    }

    // A fix link of a card: «assign» puts a worker on the building as «+» does, the others tell what to do.
    private void OnWhyFix(string fix)
    {
        if (fix == "assign")
        {
            SendAssign(1);
            return;
        }

        _host?.ShowToast(Tr("ui.why.hint." + fix));
    }

    // «Ремесло · уровень 1 из 3 ◆◇◇».
    private string Subtitle(BuildingDef def, Building building)
    {
        string kind = Tr(BuildingText.CategoryKey(def.Category));
        string level = BuildingText.Format(this, "ui.card.level", building.Level, def.Levels.Count);
        string marks = new string('◆', Math.Clamp(building.Level, 0, def.Levels.Count)) + new string('◇', Math.Max(0, def.Levels.Count - building.Level));
        return kind + " · " + level + " " + marks;
    }

    // The lines under the scene that are not blocks of their own: a foreign building's owner.
    private void ShowDetails(Simulation sim, GameWorld world, BuildingDef def, Building building, bool own)
    {
        ContentCatalog content = sim.Content;
        _text.Clear();
        if (!own)
        {
            string owner = StrategicSettlements.TryGet(world, building.Settlement, out SettlementRecord record)
                ? Tr("faction." + FactionIds.NameOf(content, record.Faction) + ".name")
                : "?";
            _text.Append(BuildingText.Format(this, "ui.inspector.foreign", owner));
            if (def.RaceVariantOf is { } variantOf)
            {
                _text.Append('\n').Append(BuildingText.Format(this, "ui.inspector.variant", Tr(BuildingText.NameKey(variantOf))));
            }
        }

        // Step 2 wave 2.4б: a school building (the forge, the barracks) says whether its master is here or who learns the trade.
        if (own && Core.Residents.Masters.SchoolOf(sim, Selected) is { } school)
        {
            string trade = Tr("profession." + school.Profession + ".name");
            string line = school.HasMaster
                ? BuildingText.Format(this, "ui.building.school.master", trade)
                : school.Apprentice != EntityId.None
                    ? BuildingText.Format(this, "ui.building.school.apprentice", ResidentFaces.NameOf(sim, school.Apprentice), trade, school.Day, school.LearnDays)
                    : Tr("ui.building.school.none");
            if (_text.Length > 0)
            {
                _text.Append('\n');
            }

            _text.Append(line);
        }

        SetText(_details, _text.ToString());
        _details.Visible = _text.Length > 0;
    }

    // The head: the state mark, the name and the subtitle centred, the close cross.
    private Control BuildHead()
    {
        var head = new HBoxContainer { Name = "Head", MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, Tok.IconXl + Tok.SpaceS + Tok.SpaceXs) };
        head.AddChild(Gap());
        _mark = new StateMark { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        head.AddChild(_mark);
        var titles = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, ThemeTypeVariation = UiTheme.TightColumn, Alignment = BoxContainer.AlignmentMode.Center };
        _title = UiTheme.Label(string.Empty, UiTheme.Heading, HorizontalAlignment.Center);
        _title.Name = "Title";
        _title.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _title.ClipText = true;
        _info = UiTheme.Label(string.Empty, UiTheme.Muted, HorizontalAlignment.Center);
        _info.Name = "Subtitle";
        _info.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        titles.AddChild(_title);
        titles.AddChild(_info);
        head.AddChild(titles);
        var close = new KitButton("InspectorClose", ButtonKind.Icon, "×") { TooltipText = "ui.inspector.close", SizeFlagsVertical = SizeFlags.ShrinkCenter };
        close.Pressed += () => CloseRequested?.Invoke();
        head.AddChild(close);
        head.AddChild(Gap());
        return head;
    }

    // The scene and the state line over its foot.
    private Control BuildScene()
    {
        _sceneBox = new Control { Name = "SceneBox", MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, SceneHeight), ClipContents = true };
        _scene = new SceneView { Name = "Scene" };
        _sceneBox.AddChild(_scene);
        _scene.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _ribbon = new StatusRibbon { Name = "State" };
        _sceneBox.AddChild(_ribbon);
        _ribbon.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
        _ribbon.OffsetTop = -Tok.ButtonHeight;
        _ribbon.Pressed += () => _fix?.Invoke();
        return _sceneBox;
    }

    // «Улучшить» with its price, the reason, «Отменить», the wall line, «⋯».
    private Control BuildFoot()
    {
        var foot = new VBoxContainer { Name = "Foot", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        UpgradeLineButton = new KitButton("UpgradeLine", ButtonKind.Secondary, "ui.inspector.upgrade_line");
        UpgradeLineButton.Pressed += OnUpgradeLine;
        _upgradeLineInfo = Wrapped(small: true);
        foot.AddChild(UpgradeLineButton);
        foot.AddChild(_upgradeLineInfo);

        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _upgradeBox = new PanelContainer { Name = "Upgrade", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TilePanel, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        UpgradeButton = new KitButton("Upgrade", ButtonKind.Ghost, "ui.inspector.upgrade") { Alignment = HorizontalAlignment.Left, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        UpgradeButton.Pressed += OnUpgrade;
        CostHighlight.Attach(UpgradeButton, UpgradePrice);
        _upgradeTime = UiTheme.Label(string.Empty, UiTheme.Muted, HorizontalAlignment.Right);
        _upgradeTime.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _upgradeTime.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(UpgradeButton);
        head.AddChild(_upgradeTime);
        box.AddChild(head);
        _chips = new HFlowContainer { Name = "Price", MouseFilter = MouseFilterEnum.Ignore };
        box.AddChild(_chips);
        _upgradeBox.AddChild(box);
        row.AddChild(_upgradeBox);

        _topLevel = UiTheme.Label("ui.card.top_level", UiTheme.Muted);
        _topLevel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _topLevel.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(_topLevel);
        _more = new KitButton("InspectorMore", ButtonKind.Secondary, "…") { TooltipText = "ui.card.more", SizeFlagsVertical = SizeFlags.ShrinkBegin };
        _more.CustomMinimumSize = new Vector2(Tok.ButtonHeight, Tok.ButtonHeight);
        _more.Pressed += () =>
        {
            if (_menu.Visible)
            {
                _menu.Close();
            }
            else
            {
                _menu.Open(_more);
            }
        };
        row.AddChild(_more);
        foot.AddChild(row);
        _upgradeInfo = Wrapped(small: true);
        _upgradeInfo.Name = "UpgradeReason";
        foot.AddChild(_upgradeInfo);
        CancelButton = new KitButton("Cancel", ButtonKind.Danger, "ui.inspector.cancel");
        CancelButton.Pressed += OnCancel;
        _cancelInfo = Wrapped(small: true);
        foot.AddChild(CancelButton);
        foot.AddChild(_cancelInfo);
        return foot;
    }

    // The «⋯» menu: move, demolish (red) and what a demolition gives back.
    private void BuildMenu()
    {
        MoveButton = new KitButton("Move", ButtonKind.Secondary, "ui.inspector.move") { Alignment = HorizontalAlignment.Left };
        MoveButton.Pressed += () =>
        {
            _menu.Close();
            MoveRequested?.Invoke(Selected);
        };
        DemolishButton = new KitButton("Demolish", ButtonKind.Danger, "ui.inspector.demolish") { Alignment = HorizontalAlignment.Left };
        DemolishButton.Pressed += OnDemolish;
        _demolishInfo = Wrapped(small: true);
        _demolishInfo.CustomMinimumSize = new Vector2(Tok.TooltipWidth, 0);
        _menu.Box.AddChild(MoveButton);
        _menu.Box.AddChild(DemolishButton);
        _menu.Box.AddChild(_demolishInfo);
    }

    // The card's place and size: right under the top bar, the body scrolling when the canvas is short; the scene halves first.
    private void Layout()
    {
        if (_column is null)
        {
            return;
        }

        int width = Tok.BuildingCardWidth;
        int edge = Tok.SpaceXs;
        Vector2 canvas = UiRoot.Of(this) is { } root ? root.Size : GetViewportRect().Size;
        float top = Hud.SatelliteTop;
        OffsetTop = top;
        OffsetRight = -Tok.SpaceL;
        OffsetLeft = OffsetRight - width - (2 * edge);

        // The pinned foot (UX-32) counts as part of the head: what is left goes to the scene and the scrolling body.
        float head = _column.GetChild<Control>(0).GetCombinedMinimumSize().Y + (_foot.Visible ? _foot.GetCombinedMinimumSize().Y : 0);
        _scroll.CustomMinimumSize = Vector2.Zero;
        float body = _body.GetCombinedMinimumSize().Y;
        float aboveMap = canvas.Y - top - MinimapLayout.SlotHeight - (2 * MinimapLayout.Margin);
        float room = aboveMap - head - SceneHeight - (2 * edge) >= BodyLeast ? aboveMap : canvas.Y - top - MinimapLayout.Margin;
        float scene = room - head - SceneHeight - (2 * edge) >= Math.Min(body, BodyLeast) ? SceneHeight : SceneCompactHeight;
        if (Math.Abs(_sceneBox.CustomMinimumSize.Y - scene) > 0.5f)
        {
            _sceneBox.CustomMinimumSize = new Vector2(0, scene);
        }

        float bodyRoom = Math.Max(Tok.ButtonHeight, room - head - scene - (2 * edge));
        _scroll.CustomMinimumSize = new Vector2(0, Math.Min(body, bodyRoom));
        _column.Size = new Vector2(width, 0);
        _column.ResetSize();
        _column.Size = new Vector2(width, _column.GetCombinedMinimumSize().Y);
        float height = _column.Size.Y + (2 * edge);
        OffsetBottom = OffsetTop + height;
        CustomMinimumSize = new Vector2(width + (2 * edge), height);
        Size = new Vector2(width + (2 * edge), height);
        QueueRedraw();
    }

    private static Control Gap() => new() { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(Tok.SpaceL, 0) };

    private static Label Wrapped(bool small = false)
    {
        var label = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore, AutoTranslateMode = AutoTranslateModeEnum.Disabled };
        label.CustomMinimumSize = new Vector2(Tok.BuildingCardWidth - (2 * Tok.SpaceL) - Tok.SpaceL, 0);
        if (small)
        {
            label.ThemeTypeVariation = UiTheme.Muted;
        }

        return label;
    }

    private static void SetText(Label label, string text)
    {
        if (label.Text != text)
        {
            label.Text = text;
        }
    }

    private void ShowStock(GameWorld world, ContentCatalog content, BuildingDef def, Building building)
    {
        bool isStorage = Construction.IsStorage(def) && world.Inventories.Has(Selected);
        _stock.Visible = isStorage;
        _gather.Visible = isStorage && building.Settlement == Building.PlayerSettlement;
        if (!isStorage)
        {
            return;
        }

        if (_gather.Visible && _host is { IsRunning: true } host)
        {
            _gather.Update(host.Simulation);
        }

        Core.Heroes.Inventory stock = world.Inventories.Get(Selected);
        _text.Clear();
        _text.Append(Tr("ui.inspector.stock")).Append(": ");
        bool any = false;
        foreach (ItemDef item in content.Items)
        {
            if (content.TryGetId(item.Id, out DefId id) && stock.Count(id) is int count and > 0)
            {
                _text.Append(any ? ", " : string.Empty).Append(Tr(item.EffectiveNameKey)).Append(' ').Append(count.ToString(CultureInfo.InvariantCulture));
                any = true;
            }
        }

        if (!any)
        {
            _text.Append(Tr("ui.inspector.stock_empty"));
        }

        // Step 2 wave 2.3г: "Storage: N of M" in units, and a warning from the top bar's warning share (90 %).
        int stored = Storages.TotalStored(world, Selected);
        int capacity = Storages.CapacityOf(content, building);
        _text.Append('\n').Append(BuildingText.Format(this, StorageFillKey, stored, capacity));
        if (StorageWarning(stored, capacity) is { } warning)
        {
            _text.Append('\n').Append(Tr(warning));
        }

        SetText(_stock, _text.ToString());
    }

    // The price of the next level (the top bar lights it while the pointer is on «Улучшить»).
    private IEnumerable<CostLine> UpgradePrice()
    {
        if (_host is not { IsRunning: true } host || host.Simulation.World is not { } world || !world.Buildings.TryGet(Selected, out Building building))
        {
            return [];
        }

        BuildingDef def = Construction.DefOf(host.Simulation.Content, building);
        return building.Level < def.Levels.Count ? def.Levels[building.Level].Cost.Select(c => new CostLine(c.Item, c.Count)) : [];
    }

    private void ShowUpgrade(Simulation sim, BuildingDef def, Building building, bool constructing)
    {
        bool hasNext = building.Level < def.Levels.Count;
        bool shown = hasNext && !constructing;
        _upgradeBox.Visible = shown;
        UpgradeButton.Visible = shown;
        _upgradeInfo.Visible = shown;
        if (!shown)
        {
            return;
        }

        BuildingLevelDef next = def.Levels[building.Level];
        BuildResult check = Construction.CheckUpgrade(sim, Selected);
        bool upgrading = building.State == BuildingState.Upgrading;
        string label = "▲ " + BuildingText.Format(this, "ui.card.upgrade_to", building.Level + 1);
        if (UpgradeButton.Text != label)
        {
            UpgradeButton.Text = label;
        }

        SetText(_upgradeTime, BuildingText.Format(this, "ui.card.seconds", BuildingText.Seconds(sim.Content, next.BuildTicks)));
        ShowPrice(sim, next.Cost);

        string reason = check == BuildResult.Ok ? string.Empty
            : check == BuildResult.RequirementNotMet && Construction.FirstUnmetRequirement(sim, next) is { } requirement
                ? BuildingText.RequirementText(this, sim, requirement)
                : ReasonText(sim, check, next.Cost);
        if (check == BuildResult.Ok)
        {
            UpgradeButton.Enable();
        }
        else
        {
            UpgradeButton.Disable(reason);
        }

        string extra = next.Work?.CraftSpeedPercent is int speed && def.Levels[building.Level - 1].Work?.CraftSpeedPercent != speed
            ? BuildingText.Format(this, "ui.inspector.upgrade_speed", speed)
            : string.Empty;
        string text = upgrading ? string.Empty : check == BuildResult.Ok ? extra : "▲ " + reason;
        SetText(_upgradeInfo, text);
        _upgradeInfo.Visible = text.Length > 0;
        _upgradeInfo.ThemeTypeVariation = check == BuildResult.Ok ? UiTheme.Muted : UiTheme.BadText;
        _upgradeBox.Visible = !upgrading;
    }

    // The chips of a price: one per item, «25 ✓» or «8/15 −7».
    private void ShowPrice(Simulation sim, IReadOnlyList<ItemAmountDef> cost)
    {
        while (_chipPool.Count < cost.Count)
        {
            var chip = new CostChip();
            _chipPool.Add(chip);
            _chips.AddChild(chip);
        }

        for (int i = 0; i < _chipPool.Count; i++)
        {
            CostChip chip = _chipPool[i];
            chip.Visible = i < cost.Count;
            if (!chip.Visible)
            {
                continue;
            }

            ItemAmountDef entry = cost[i];
            long have = sim.Content.TryGetId(entry.Item, out DefId id)
                ? Treasury.IsGold(sim.Content, id) ? sim.World!.Treasury : Construction.CountAvailable(sim, id)
                : 0;
            string name = BuildingText.ItemName(this, sim.Content, entry.Item);
            chip.Set(entry.Item, WorkshopUi.ItemIcon(entry.Item), entry.Count, have, BuildingText.Format(this, "ui.card.chip", name, have, entry.Count));
        }
    }

    // A wall segment that has a line of two or more segments to upgrade (Core's plan): the button names the number of
    // segments, the line below the whole line's cost and, when the materials do not reach, how many they pay for.
    private void ShowUpgradeLine(Simulation sim, BuildingDef def)
    {
        WallLinePlan? plan = WallLines.IsWall(def) ? WallLines.Plan(sim, Selected) : null;
        bool shown = plan is { Count: >= 2 };
        UpgradeLineButton.Visible = shown;
        _upgradeLineInfo.Visible = shown;
        if (!shown)
        {
            return;
        }

        UpgradeLineButton.Disabled = plan!.Upgradable == 0;
        string text = BuildingText.Format(this, "ui.inspector.upgrade_line", plan.Count);
        if (UpgradeLineButton.Text != text)
        {
            UpgradeLineButton.Text = text;
        }

        string info = BuildingText.Format(this, "ui.inspector.upgrade_line_cost", BuildingText.FormatItems(this, sim.Content, plan.TotalCost),
            BuildingText.Seconds(sim.Content, plan.SegmentTicks));
        if (plan.Result is not (BuildResult.Ok or BuildResult.NotEnoughMaterials))
        {
            info += "\n" + Tr(BuildingText.ResultKey(plan.Result));
        }
        else if (plan.Missing > 0)
        {
            info += "\n" + BuildingText.Format(this, "ui.inspector.upgrade_line_short", plan.Upgradable, plan.Count);
        }

        SetText(_upgradeLineInfo, info);
    }

    private void ShowDemolish(Simulation sim, BuildingDef def, Building building, bool constructing)
    {
        DemolishButton.Visible = !constructing;
        _demolishInfo.Visible = DemolishButton.Visible;
        if (constructing)
        {
            return;
        }

        BuildResult check = Construction.CheckDemolish(sim, Selected);
        DemolishButton.Disabled = check != BuildResult.Ok;
        SetText(_demolishInfo, check == BuildResult.Ok
            ? BuildingText.Format(this, "ui.inspector.refund", BuildingText.FormatItems(this, sim.Content, DemolishRefund(sim.Content, def, building)))
            : ReasonText(sim, check, []));
    }

    private void ShowCancel(GameWorld world, ContentCatalog content, BuildingDef def, Building building, bool active)
    {
        CancelButton.Visible = !active;
        _cancelInfo.Visible = CancelButton.Visible;
        if (active)
        {
            return;
        }

        // Step 3a: a site waiting to start gives back all it holds (the cancel of a blueprint is free).
        IReadOnlyList<ItemAmountDef> refund = building.State == BuildingState.Moving ? []
            : Blueprints.Of(world, Selected) is { } waiting ? Blueprints.PaidItems(def, waiting)
            : Construction.Refund(def, building.Level, building.Level, content.Construction.CancelRefundPermille, building.Discount);
        SetText(_cancelInfo, BuildingText.Format(this, "ui.inspector.refund", BuildingText.FormatItems(this, content, refund)));
    }

    private static IReadOnlyList<ItemAmountDef> DemolishRefund(ContentCatalog content, BuildingDef def, Building building) =>
        Construction.Refund(def, 1, building.Level, content.Construction.DemolishRefundPermille, building.Discount);

    // The localized reason for a refused check; for missing materials the missing amounts are listed.
    private string ReasonText(Simulation sim, BuildResult result, IReadOnlyList<ItemAmountDef> cost)
    {
        if (result != BuildResult.NotEnoughMaterials)
        {
            return Tr(BuildingText.ResultKey(result));
        }

        _text.Clear();
        foreach (ItemAmountDef entry in cost)
        {
            long have = sim.Content.TryGetId(entry.Item, out DefId item)
                ? Treasury.IsGold(sim.Content, item) ? sim.World!.Treasury : Construction.CountAvailable(sim, item)
                : 0;
            if (have < entry.Count)
            {
                _text.Append(_text.Length > 0 ? ", " : string.Empty)
                    .Append(BuildingText.Format(this, "ui.card.short_of", BuildingText.ItemName(this, sim.Content, entry.Item), entry.Count - have, have, entry.Count));
            }
        }

        return BuildingText.Format(this, "ui.build.reason.materials", _text.ToString());
    }

    private void OnUpgrade()
    {
        if (Selected != EntityId.None)
        {
            _host?.Send(new UpgradeBuildingCommand(Selected));
        }
    }

    private void OnUpgradeLine()
    {
        if (Selected != EntityId.None)
        {
            _host?.Send(new UpgradeWallLineCommand(Selected));
        }
    }

    private void OnCancel()
    {
        if (Selected != EntityId.None)
        {
            _host?.Send(new CancelBuildingCommand(Selected));
        }
    }

    // «Снести»: a question next to the button with what comes back, the answer red.
    private void OnDemolish()
    {
        if (_host is not { IsRunning: true } || Selected == EntityId.None || _host.Simulation.World is not { } world
            || !world.Buildings.TryGet(Selected, out Building building))
        {
            return;
        }

        ContentCatalog content = _host.Simulation.Content;
        BuildingDef def = Construction.DefOf(content, building);
        EntityId target = Selected;
        _menu.Close();
        var chips = new List<string> { BuildingText.Format(this, "ui.inspector.refund", BuildingText.FormatItems(this, content, DemolishRefund(content, def, building))) };
        int crew = Core.Jobs.WorkCrews.Of(world, target).Count;
        if (crew > 0)
        {
            chips.Add(BuildingText.Format(this, "ui.card.lose_workers", crew));
        }

        _ask.Ask(_more, BuildingText.Format(this, "ui.card.demolish_question", Tr(BuildingText.NameKey(def.Id))), chips, "ui.inspector.demolish", true,
            () => _host?.Send(new DemolishBuildingCommand(target)));
    }
}
