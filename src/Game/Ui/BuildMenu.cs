using System.Globalization;
using System.Text;
using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Sim;
using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The build shelf (FR-BUILD-01, FR-UI-02; UI v2 wave 6, CONTROLS §4.5 A, FINAL-SPEC §1, mockup 03_build): a narrow panel at the bottom
/// centre — on top the seven categories of <c>data/ui/build_menu.json</c> as icons (keys 1 to 7; the chosen one also says its name), under
/// them one row of tiles (<see cref="BuildingCard"/>: the art, the name, the price as chips). Pointing at a tile lifts it, lights its price
/// in the top bar (<see cref="BuildingHovered"/>, <see cref="CostHighlight"/>) and shows the hover card over it (<see cref="BuildTipCard"/>:
/// the name, the building site rising, what it gives, what it needs); a click chooses the building (<see cref="BuildingChosen"/>), the
/// panel closes and the build mode puts the ghost on the map. The tiles that are not open yet are folded at the row's end into one group
/// «Откроется: Ратуша ур. 2 · 3 здания»; a click on the group unfolds them (dimmed, with their reason) and folds them back. The panel does
/// not handle B: <see cref="ToggleVisible"/> is called by the owner. Since step 2 wave 2.7 (P-256) it is the one build menu: the build
/// ring at the cursor is gone.
/// </summary>
public partial class BuildMenu : Control
{
    private const int FramesPerRefresh = 6;

    /// <summary>Distance kept from the left edge of the canvas.</summary>
    public const int EdgeLeft = UiTheme.SpaceL;

    /// <summary>Right offset that keeps the panel clear of the minimap column.</summary>
    public const int EdgeRight = MinimapLayout.ColumnClear;

    /// <summary>Margin between the panel border and its content.</summary>
    public const int ContentMargin = UiTheme.SpaceM;

    private readonly Dictionary<string, Entry> _entries = [];
    private readonly List<string> _tabIds = [];
    private readonly StringBuilder _text = new();
    private BuildMenuFile _layout = null!;
    private SimulationHost? _host;
    private PanelContainer _panel = null!;
    private KitTabBar _tabs = null!;
    private ScrollContainer _scroll = null!;
    private HBoxContainer _openRow = null!;
    private HBoxContainer _laterRow = null!;
    private LockedGroup _group = null!;
    private BuildTipCard _card = null!;
    private KitButton _clear = null!;
    private KitButton _road = null!;
    private KitButton _square = null!;
    private KitButton _ring = null!;
    private Label _queue = null!;
    private string _category = string.Empty;
    private string? _previewId;
    private string _arranged = string.Empty;
    private bool _laterOpen;
    private int _frame;

    /// <summary>The player chose a building type (its id). The owner starts the build mode with it.</summary>
    public event Action<string>? BuildingChosen;

    /// <summary>The pointer entered the tile of a building type (its id), or left it (null). Lights its price; a mine lights the veins.</summary>
    public event Action<string?>? BuildingHovered;

    /// <summary>The panel closed by Esc on it: the owner also leaves the build mode.</summary>
    public event Action? CancelRequested;

    /// <summary>Step 3a (A1-16): the player chose «Расчистить участок»; the owner turns the clearing tool of the build mode on.</summary>
    public event Action? ClearChosen;

    /// <summary>Step 3a: the «Расчистить» button of the header.</summary>
    public Button ClearButton => _clear;

    /// <summary>
    /// Step 3a (A1-18, A1-19): the player chose «Дорога» (false) or «Площадь» (true, a paved rectangle); the owner turns the road tool of
    /// the build mode on.
    /// </summary>
    public event Action<bool>? RoadChosen;

    /// <summary>Step 3a: the «Дорога» button of the header.</summary>
    public Button RoadButton => _road;

    /// <summary>Step 3a: the «Площадь» button of the header.</summary>
    public Button SquareButton => _square;

    /// <summary>Step 3a, wave 3а.5 (A1-27): the player chose «Кольцо»; the owner turns the ring tool of the build mode on.</summary>
    public event Action? RingChosen;

    /// <summary>Step 3a, wave 3а.5: the «Кольцо» button of the header.</summary>
    public Button RingButton => _ring;

    /// <summary>
    /// Step 3a (A1-03, A1-16): the queue line of the header («Чертежи: 2 из 8»; empty and hidden while no site waits); its tooltip lists
    /// the waiting sites in queue order with what each waits for (<see cref="QueueList"/>).
    /// </summary>
    public string QueueText => _queue.Visible ? _queue.Text : string.Empty;

    /// <summary>The list of the waiting sites (the queue line's tooltip), one line each; empty while none waits.</summary>
    public string QueueList => _queue.Visible ? _queue.TooltipText : string.Empty;

    /// <summary>True while the panel is open.</summary>
    public bool IsOpen => Visible;

    /// <summary>The row of the tiles that are open (buildable now or short of materials).</summary>
    public HBoxContainer OpenRow => _openRow;

    /// <summary>The row of the locked tiles behind their group tile (shown while <see cref="LaterOpen"/>).</summary>
    public HBoxContainer LaterRow => _laterRow;

    /// <summary>The group tile of the locked buildings of the shown category.</summary>
    public Button LaterGroup => _group;

    /// <summary>True while the locked tiles of the category are unfolded.</summary>
    public bool LaterOpen => _laterOpen;

    /// <summary>The category bar.</summary>
    public KitTabBar Tabs => _tabs;

    /// <summary>The hover card over the pointed tile.</summary>
    public BuildTipCard Card => _card;

    /// <summary>Id of the shown category (empty before <see cref="Bind"/>).</summary>
    public string Category => _category;

    /// <summary>The categories, in order.</summary>
    public IReadOnlyList<string> Categories => _tabIds;

    /// <summary>The building whose hover card shows, or null.</summary>
    public string? PreviewId => _previewId;

    /// <summary>The description of the hover card (smoke tests read it).</summary>
    public string DetailsText => _card.DescriptionText;

    /// <summary>The category that holds the campfire: the one the shelf opens on while the settlement has no center.</summary>
    public string CenterTab => _layout.CenterTab;

    /// <summary>Quarter turns asked for the next placement (0..3); the owner applies and clears it.</summary>
    public int PendingRotation { get; set; }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        SetAnchorsPreset(LayoutPreset.BottomWide);
        GrowVertical = GrowDirection.Begin;
        _layout = LoadLayout();

        _panel = new PanelContainer { Name = "Shelf", MouseFilter = MouseFilterEnum.Stop, ThemeTypeVariation = UiTheme.AlertPanel };
        _panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_panel);
        var root = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        _panel.AddChild(root);

        // The categories on the left, the keys on the right.
        var header = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _tabs = new KitTabBar("Tabs") { NumberKeys = true };
        _tabs.TabChosen += index => SelectCategory(_tabIds[index]);
        foreach (BuildTabDef tab in _layout.Tabs)
        {
            _tabIds.Add(tab.Id);
            KitTab added = _tabs.Add(tab.Id, string.Empty, BuildIcons.Icon(tab.Icon, Tok.IconM));
            added.TooltipText = "ui.build.tab." + tab.Id;
        }

        header.AddChild(_tabs);

        // Step 3a: the clearing tool and the queue of the sites waiting to start (the list in the tooltip).
        _clear = new KitButton("ClearArea", ButtonKind.Secondary, "ui.build.clear", BuildIcons.Icon("job_chop", Tok.IconS))
        {
            TooltipText = "ui.build.clear.tip",
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        _clear.Pressed += ChooseClear;
        header.AddChild(_clear);

        // Step 3a (A1-18, A1-19): the road tool — a road along a line, a square as a paved rectangle.
        _road = new KitButton("Road", ButtonKind.Secondary, "ui.build.road", BuildIcons.Icon("order_march", Tok.IconS))
        {
            TooltipText = "ui.build.road.tip",
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        _road.Pressed += () => ChooseRoad(area: false);
        header.AddChild(_road);
        _square = new KitButton("Square", ButtonKind.Secondary, "ui.build.square", BuildIcons.Icon("group_stone", Tok.IconS))
        {
            TooltipText = "ui.build.square.tip",
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        _square.Pressed += () => ChooseRoad(area: true);
        header.AddChild(_square);

        // Step 3a, wave 3а.5 (A1-27): the wall ring — drag a rectangle, the walls, towers and gates go up together.
        _ring = new KitButton("Ring", ButtonKind.Secondary, "ui.build.ring", BuildIcons.Icon("order_tower", Tok.IconS))
        {
            TooltipText = "ui.build.ring.tip",
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        _ring.Pressed += ChooseRing;
        header.AddChild(_ring);
        _queue = UiTheme.Label(string.Empty, UiTheme.Muted);
        _queue.Name = "Queue";
        _queue.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _queue.MouseFilter = MouseFilterEnum.Pass;
        _queue.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _queue.Visible = false;
        header.AddChild(_queue);
        header.AddChild(new Control { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill });
        header.AddChild(Keys(string.Create(CultureInfo.InvariantCulture, $"1–{_tabIds.Count}"), "ui.build.keys.category"));
        header.AddChild(Keys("B", "ui.build.keys.close"));
        header.AddChild(Keys("Shift", "ui.build.keys.repeat"));
        root.AddChild(header);

        // The tiles: a row that scrolls sideways on a narrow canvas; the margin on top leaves room for a lifted tile.
        _scroll = new ScrollContainer
        {
            Name = "Tiles",
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
            CustomMinimumSize = new Vector2(0, BuildingCard.TileHeight + Tok.SpaceS + Tok.SpaceXs),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        var lift = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        lift.AddChild(new Control { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, Tok.SpaceXs) });
        var row = new HBoxContainer { Name = "Row", MouseFilter = MouseFilterEnum.Ignore };
        _openRow = new HBoxContainer { Name = "OpenRow", MouseFilter = MouseFilterEnum.Ignore };
        _group = new LockedGroup { Name = "LaterGroup" };
        _group.Pressed += () => SetLaterOpen(!_laterOpen);
        _laterRow = new HBoxContainer { Name = "LaterRow", MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        row.AddChild(_openRow);
        row.AddChild(_group);
        row.AddChild(_laterRow);
        lift.AddChild(row);
        _scroll.AddChild(lift);
        root.AddChild(_scroll);

        // The hover card stands over the shelf, outside its rectangle; it never takes the mouse.
        _card = new BuildTipCard { Name = "HoverCard" };
        AddChild(_card);
    }

    /// <summary>Builds the tiles from the loaded content.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        foreach (Entry entry in _entries.Values)
        {
            entry.Card.GetParent()?.RemoveChild(entry.Card);
            entry.Card.QueueFree();
        }

        _entries.Clear();
        _arranged = string.Empty;
        _previewId = null;

        // Buildings the player cannot place (faction camps, buildings before their slice) are not offered; a building the layout does
        // not list lands on the last category, so none is lost.
        BuildingDef[] defs = [.. host.Content.Buildings.Where(d => d.PlayerBuildable)];
        string last = _tabIds[^1];
        foreach (BuildTabDef tab in _layout.Tabs)
        {
            foreach (string id in tab.Buildings)
            {
                if (defs.FirstOrDefault(d => d.Id == id) is { } def)
                {
                    AddEntry(def, tab.Id, _entries.Count(e => e.Value.Tab == tab.Id));
                }
            }
        }

        foreach (BuildingDef def in defs.Where(d => !_entries.ContainsKey(d.Id)))
        {
            AddEntry(def, last, _entries.Count(e => e.Value.Tab == last));
        }

        SelectCategory(_layout.CenterTab);
    }

    /// <summary>Opens the shelf when closed, closes it when open (key B and the dock's «Город», wired by the owner).</summary>
    public void ToggleVisible()
    {
        if (Visible)
        {
            Visible = false;
            HideCard();
            return;
        }

        if (_host is not { IsRunning: true })
        {
            return;
        }

        // Without a center only the center can be placed: open on its category. Otherwise the category last used stays.
        if (Construction.FindCenter(_host.Simulation) == EntityId.None)
        {
            SelectCategory(_layout.CenterTab);
        }

        Visible = true;
        PendingRotation = 0;
        Refresh();
        Fit();
    }

    /// <summary>
    /// Opens the shelf on the tab of building <paramref name="buildingId"/> and shows its hover card (step 3b wave 3б.16, A2-29: «Построить здесь» of the raid's
    /// review); false when the shelf cannot open or the building is not on it.
    /// </summary>
    public bool OpenOn(string buildingId)
    {
        if (TabOf(buildingId) is not { } tab)
        {
            return false;
        }

        if (!Visible)
        {
            ToggleVisible();
        }

        if (!Visible)
        {
            return false;
        }

        SelectCategory(tab);
        Preview(buildingId);
        return true;
    }

    /// <summary>Shows the buildings of <paramref name="category"/> (an unknown one changes nothing); the locked ones fold again.</summary>
    public void SelectCategory(string category)
    {
        if (!_tabIds.Contains(category))
        {
            return;
        }

        bool changed = _category != category;
        _category = category;
        _tabs.Select(_tabIds.IndexOf(category));
        for (int i = 0; i < _tabs.Tabs.Count; i++)
        {
            // The chosen category also says its name (mockup 03_build); the others are icons with their name in the tooltip.
            _tabs.Tabs[i].Text = i == _tabIds.IndexOf(category) ? "ui.build.tab." + _tabIds[i] : string.Empty;
        }

        if (changed)
        {
            _laterOpen = false;
        }

        foreach (Entry entry in _entries.Values)
        {
            entry.Card.Visible = entry.Tab == category;
        }

        ShowGroup();
        if (_previewId is not null && (!_entries.TryGetValue(_previewId, out Entry? shown) || shown.Tab != category))
        {
            Preview(null);
        }

        Fit();
    }

    /// <summary>Shows the hover card of the first tile of the shown category (as arranged).</summary>
    public void PreviewFirst()
    {
        Preview(OrderedIds().FirstOrDefault());
    }

    /// <summary>
    /// Shows the hover card of <paramref name="buildingId"/> over its tile and marks the tile (null hides the card); the category of the
    /// building is shown first, a locked one unfolds its group.
    /// </summary>
    public void Preview(string? buildingId)
    {
        if (buildingId is not null && !_entries.ContainsKey(buildingId))
        {
            return;
        }

        if (buildingId is not null && _entries[buildingId].Tab != _category)
        {
            SelectCategory(_entries[buildingId].Tab);
        }

        if (buildingId is not null && _entries[buildingId].Locked && !_laterOpen)
        {
            SetLaterOpen(true);
        }

        if (buildingId != _previewId)
        {
            PendingRotation = 0;
        }

        _previewId = buildingId;
        foreach ((string id, Entry entry) in _entries)
        {
            entry.Card.SetPressedNoSignal(id == buildingId && !entry.Locked);
        }

        ShowCard();
    }

    /// <summary>Unfolds (or folds) the locked tiles of the shown category.</summary>
    public void SetLaterOpen(bool open)
    {
        _laterOpen = open;
        ShowGroup();
        Fit();
    }

    /// <summary>True when the category exists.</summary>
    public bool HasTab(string category) => _tabIds.Contains(category);

    /// <summary>The category of the tile of <paramref name="buildingId"/>, or null when the type is unknown.</summary>
    public string? TabOf(string buildingId) => _entries.TryGetValue(buildingId, out Entry? entry) ? entry.Tab : null;

    /// <summary>The tile of a building type, or null when the type is unknown.</summary>
    public BuildingCard? ButtonOf(string buildingId) => _entries.TryGetValue(buildingId, out Entry? entry) ? entry.Card : null;

    /// <summary>Why a building type cannot be placed or is short of materials (the full reason); empty when it is available.</summary>
    public string ReasonOf(string buildingId) => _entries.TryGetValue(buildingId, out Entry? entry) ? entry.FullReason : string.Empty;

    /// <summary>The short line of a locked tile («Нужна ратуша ур. 2»); empty otherwise.</summary>
    public string CardReasonOf(string buildingId) => _entries.TryGetValue(buildingId, out Entry? entry) && entry.Locked ? entry.Brief : string.Empty;

    /// <summary>True when the building type is not open yet.</summary>
    public bool IsLocked(string buildingId) => _entries.TryGetValue(buildingId, out Entry? entry) && entry.Locked;

    /// <summary>The line of a mine («Руда из жилы»); empty for other types.</summary>
    public string HintOf(string buildingId) =>
        _entries.TryGetValue(buildingId, out Entry? entry) && Mines.IsMine(entry.Def) ? Tr("ui.build.short.vein") : string.Empty;

    /// <summary>The building types of <paramref name="category"/> as arranged: open ones first, then the short ones, the locked last.</summary>
    public IReadOnlyList<string> IdsOf(string category) =>
        BuildMenuRules.Arrange([.. _entries.Values.Where(e => e.Tab == category).OrderBy(e => e.Index).Select(e => e.Def.Id)], id => _entries[id].Group);

    /// <summary>The group line of the locked tiles of the shown category («Откроется: Ратуша ур. 2»), empty when none is locked.</summary>
    public string GroupText => _group.Title;

    /// <summary>Chooses a building as a click on its tile does (a locked one is refused); true when it was chosen.</summary>
    public bool Choose(string id)
    {
        if (!_entries.TryGetValue(id, out Entry? entry) || entry.Locked)
        {
            return false;
        }

        BuildingChosen?.Invoke(id);
        Visible = false;
        HideCard();
        return true;
    }

    /// <summary>Raises <see cref="BuildingHovered"/> as pointing at a tile does (review shots light a price through it).</summary>
    public void Hover(string? id) => BuildingHovered?.Invoke(id);

    /// <summary>Chooses the clearing tool as a click on «Расчистить» does: the shelf closes, the owner turns the tool on.</summary>
    public void ChooseClear()
    {
        ClearChosen?.Invoke();
        Visible = false;
        HideCard();
    }

    /// <summary>Step 3a: chooses the road tool as a click on «Дорога» (or «Площадь» with <paramref name="area"/>) does: the shelf closes.</summary>
    public void ChooseRoad(bool area)
    {
        RoadChosen?.Invoke(area);
        Visible = false;
        HideCard();
    }

    /// <summary>Step 3a, wave 3а.5: chooses the ring tool as a click on «Кольцо» does: the shelf closes.</summary>
    public void ChooseRing()
    {
        RingChosen?.Invoke();
        Visible = false;
        HideCard();
    }

    /// <summary>Recomputes every tile now.</summary>
    public void Refresh()
    {
        if (_host is not { IsRunning: true })
        {
            return;
        }

        Simulation sim = _host.Simulation;
        foreach (Entry entry in _entries.Values)
        {
            Evaluate(sim, entry);
        }

        Arrange();
        foreach (Entry entry in _entries.Values)
        {
            Fill(sim, entry);
        }

        ShowQueue(sim);
        ShowGroup();
        if (Visible)
        {
            ShowCard();
        }
    }

    public override void _Process(double delta)
    {
        if (Visible && ++_frame % FramesPerRefresh == 0)
        {
            Refresh();
            Fit();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        // Esc on the open shelf closes it (the build mode, when on, takes Esc first in its own input).
        if (Visible && @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            ToggleVisible();
            CancelRequested?.Invoke();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && Visible)
        {
            _arranged = string.Empty;
            Refresh();
        }
    }

    // The layout file from the data folder (the root data/ in a dev run, res://data in an export). It ships with the game and the
    // tests check it, so a missing or broken file is a bug and throws with the reason.
    private static BuildMenuFile LoadLayout()
    {
        string path = $"{GodotContentSource.ResolveDataRoot()}/{BuildMenuFile.Folder}/{BuildMenuFile.FileName}";
        string text = Godot.FileAccess.GetFileAsString(path);
        if (text.Length == 0)
        {
            throw new InvalidDataException($"The build menu layout {path} cannot be read.");
        }

        return BuildMenuFile.Parse(text);
    }

    // A key cap and its word («B закрыть»).
    private static HBoxContainer Keys(string key, string word)
    {
        var box = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        var cap = new KeyCap("Key" + key, key) { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        box.AddChild(cap);
        Label label = UiTheme.Label(word, UiTheme.Muted);
        label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        box.AddChild(label);
        return box;
    }

    // The shelf sits at the bottom centre between the news column and the minimap column (FINAL-SPEC §5.3), as wide as its content and
    // never wider than that strip; on a narrow canvas it takes the whole strip and its tiles scroll.
    private void Fit()
    {
        if (!IsInsideTree() || _panel is null)
        {
            return;
        }

        Vector2 canvas = GetParentAreaSize();
        float right = canvas.X - EdgeRight;
        float news = Hud.SatelliteLeft + Tok.TooltipWidth + Tok.SpaceM;
        float content = Math.Max(_panel.GetCombinedMinimumSize().X, RowWidth() + (2 * ContentMargin));
        float left = right - news >= content ? news : EdgeLeft;
        float width = Math.Min(content, right - left);
        float x = left + ((right - left - width) / 2);
        OffsetLeft = MathF.Round(x);
        OffsetRight = -MathF.Round(canvas.X - x - width);
        OffsetBottom = -UiTheme.SpaceM;
        OffsetTop = OffsetBottom - _panel.GetCombinedMinimumSize().Y;
        ShowCard();
    }

    // The width of the tiles' row as laid out (the open tiles, the group, the unfolded locked tiles).
    private float RowWidth()
    {
        float sep = _openRow.GetThemeConstant("separation");
        float width = 0;
        int count = 0;
        foreach (Control c in _openRow.GetChildren().Concat(_laterOpen ? _laterRow.GetChildren() : []).OfType<Control>().Where(c => c.Visible))
        {
            width += c.GetCombinedMinimumSize().X;
            count++;
        }

        if (_group.Visible)
        {
            width += _group.GetCombinedMinimumSize().X;
            count++;
        }

        return width + (Math.Max(0, count + 1) * sep);
    }

    // Step 3a: «Чертежи: 2 из 8» (the blueprints short of materials against the limit) while a site waits, and the list of the waiting
    // sites in queue order in the tooltip («1. Дом — расчистка: 3 · ждёт: Дерево 8»).
    private void ShowQueue(Simulation sim)
    {
        IReadOnlyList<BlueprintStatus> queue = Blueprints.Queue(sim);
        _queue.Visible = queue.Count > 0;
        if (queue.Count == 0)
        {
            return;
        }

        _queue.Text = BuildingText.Format(this, "ui.build.queue", Blueprints.WaitingForMaterials(sim), sim.Content.Construction.BlueprintLimit);
        _text.Clear();
        foreach (BlueprintStatus site in queue)
        {
            string id = Construction.DefOf(sim.Content, sim.World!.Buildings.Get(site.Building)).Id;
            _text.Append(BuildingText.Format(this, "ui.build.queue.line", site.Position, Tr(BuildingText.NameKey(id)),
                BuildingText.WaitingText(this, sim.Content, site.Clearing, site.Missing))).Append('\n');
        }

        _queue.TooltipText = _text.ToString().TrimEnd('\n');
    }

    // The group tile of the locked buildings of the category: its words, and whether the locked tiles show behind it.
    private void ShowGroup()
    {
        if (_group is null)
        {
            return;
        }

        List<Entry> locked = [.. _entries.Values.Where(e => e.Tab == _category && e.Locked).OrderBy(e => e.Index)];
        _group.Visible = locked.Count > 0;
        _laterRow.Visible = locked.Count > 0 && _laterOpen;
        if (locked.Count == 0)
        {
            return;
        }

        // The nearest opening: the lowest town hall level among them, else the first one's reason.
        Entry first = locked.OrderBy(e => e.HallLevel <= 0 ? int.MaxValue : e.HallLevel).First();
        string title = first.HallLevel > 0
            ? BuildingText.Format(this, "ui.build.group.hall", first.HallLevel)
            : BuildingText.Format(this, "ui.build.group.other", first.Brief);
        string names = string.Join(", ", locked.Select(e => Tr(BuildingText.NameKey(e.Def.Id))));
        string line = BuildingText.Format(this, _laterOpen ? "ui.build.group.fold" : "ui.build.group.unfold", locked.Count);
        _group.Set(title, names, line, [.. locked.Select(e => BuildingArt.Frame(e.Def.Id) as Texture2D)], _laterOpen);
    }

    // The hover card over the pointed tile: the card's bottom just above the shelf, its middle over the tile, kept on the canvas.
    private void ShowCard()
    {
        if (_card is null)
        {
            return;
        }

        if (!Visible || _previewId is null || _host is not { IsRunning: true } host || !_entries.TryGetValue(_previewId, out Entry? entry) || !entry.Card.IsVisibleInTree())
        {
            _card.HideCard();
            return;
        }

        _card.Show(host.Simulation, entry.Def, "ui.build.tab." + entry.Tab, entry.FullReason, PendingRotation);
        Vector2 size = _card.GetCombinedMinimumSize();
        _card.Size = size;
        Vector2 tile = GetGlobalTransform().AffineInverse() * entry.Card.GetGlobalTransform().Origin;
        float middle = tile.X + (entry.Card.Size.X / 2);
        Vector2 canvas = GetParentAreaSize();
        float x = Math.Clamp(middle - (size.X / 2), Tok.SpaceS - OffsetLeft, canvas.X - OffsetLeft - size.X - Tok.SpaceS);
        _card.Position = new Vector2(MathF.Round(x), -size.Y - Tok.SpaceS);
    }

    private void HideCard()
    {
        _card?.HideCard();
        BuildingHovered?.Invoke(null);
    }

    // The ids of the shown category in the order of the tiles: the open row, then the locked one.
    private IEnumerable<string> OrderedIds() =>
        _openRow.GetChildren().Concat(_laterRow.GetChildren()).OfType<BuildingCard>()
            .Select(card => _entries.First(e => e.Value.Card == card).Key)
            .Where(id => _entries[id].Tab == _category);

    // Puts the tiles into the open row and the locked row in the order of the groups; moves a tile only when the order changed.
    // A tile that changes its row is made anew: a node added to the tree again would be wired twice by the click sound.
    private void Arrange()
    {
        string[] ids = [.. _tabIds.SelectMany(IdsOf)];
        string signature = string.Join('|', ids.Select(id => id + (_entries[id].Locked ? "!" : string.Empty)));
        if (signature == _arranged)
        {
            return;
        }

        _arranged = signature;
        foreach (string id in ids)
        {
            Entry entry = _entries[id];
            HBoxContainer row = entry.Locked ? _laterRow : _openRow;
            if (entry.Card.GetParent() != row)
            {
                entry.Card.GetParent()?.RemoveChild(entry.Card);
                entry.Card.QueueFree();
                entry.Card = MakeCard(id);
                entry.Card.Visible = entry.Tab == _category;
                entry.Card.SetPressedNoSignal(id == _previewId);
                entry.Filled = false;
                row.AddChild(entry.Card);
            }
        }

        int open = 0;
        int later = 0;
        foreach (string id in ids)
        {
            bool locked = _entries[id].Locked;
            (locked ? _laterRow : _openRow).MoveChild(_entries[id].Card, locked ? later++ : open++);
        }
    }

    // Decides what the building can do now: locked (with the short reason of the tile), short of materials, or open.
    private void Evaluate(Simulation sim, Entry entry)
    {
        BuildingDef def = entry.Def;
        entry.Locked = true;
        entry.Short = false;
        entry.Brief = string.Empty;
        entry.FullReason = string.Empty;
        entry.HallLevel = 0;
        bool hasCenter = Construction.FindCenter(sim) != EntityId.None;
        if (Construction.IsCenter(def))
        {
            // A center that replaces the finished one (the town hall the campfire) stays available.
            if (hasCenter && Construction.ReplacedCenter(sim, def) == EntityId.None)
            {
                entry.Brief = Tr("ui.build.card.center_exists");
                entry.FullReason = Tr("ui.build.reason.center_exists");
                return;
            }
        }
        else if (!hasCenter)
        {
            entry.Brief = Tr("ui.build.card.no_center");
            entry.FullReason = Tr("ui.build.reason.no_center");
            return;
        }

        BuildingLevelDef first = def.Levels[0];
        if (Construction.FirstUnmetRequirement(sim, first) is { } requirement)
        {
            entry.Brief = BriefOf(sim, requirement, entry);
            entry.FullReason = BuildingText.RequirementText(this, sim, requirement);
            return;
        }

        // Wave 3 (MOT-003): the era's limit, with the count and the era that raises it.
        int limit = Construction.EraLimitOf(sim, def);
        int owned = Construction.CountOwned(sim, def.Id);
        if (limit >= 0 && owned >= limit)
        {
            entry.Brief = BuildingText.Format(this, "ui.build.card.limit", owned, limit);
            entry.FullReason = Construction.EraRaisingLimit(sim.Content, def, owned) is { } next
                ? BuildingText.Format(this, "ui.build.reason.era_limit", owned, limit, Tr(BuildingText.EraKey(Construction.CurrentEra(sim).Id)), Tr(BuildingText.EraKey(next.Id)),
                    def.LimitIn(next.Order))
                : BuildingText.Format(this, "ui.build.reason.era_limit_max", owned, limit);
            return;
        }

        entry.Locked = false;
        if (Construction.CanPay(sim, first.Cost))
        {
            return;
        }

        entry.Short = true;
        _text.Clear();
        foreach (ItemAmountDef cost in first.Cost)
        {
            int missing = cost.Count - (sim.Content.TryGetId(cost.Item, out DefId item) ? Construction.CountAvailable(sim, item) : 0);
            if (missing <= 0)
            {
                continue;
            }

            if (_text.Length > 0)
            {
                _text.Append(", ");
            }

            _text.Append(BuildingText.ItemName(this, sim.Content, cost.Item)).Append(' ').Append(missing.ToString(CultureInfo.InvariantCulture));
        }

        entry.FullReason = BuildingText.Format(this, "ui.build.reason.materials", _text.ToString());
    }

    // The short line of a locked tile: the town hall level that opens the era, the residents a center needs, or the requirement.
    private string BriefOf(Simulation sim, RequirementDef requirement, Entry entry)
    {
        if (requirement.Kind == Construction.EraRequirement)
        {
            entry.HallLevel = BuildMenuRules.HallLevelFor(sim.Content, requirement.Value);
            return BuildingText.Format(this, "ui.build.card.hall_level", entry.HallLevel);
        }

        if (requirement.Kind == Construction.PopulationRequirement && sim.Content.TryGet(requirement.Value, out EraDef era))
        {
            return BuildingText.Format(this, "ui.build.card.population", era.MinPopulation);
        }

        return BuildingText.Format(this, "ui.build.card.needs", BuildingText.RequirementName(this, sim.Content, requirement));
    }

    // Writes the tile when something it shows changed (a price, a stock, the state, the count of the era, the language).
    private void Fill(Simulation sim, Entry entry)
    {
        BuildingDef def = entry.Def;
        BuildingLevelDef first = def.Levels[0];
        var hash = new HashCode();
        hash.Add(entry.Group);
        hash.Add(entry.Brief);
        hash.Add(entry.FullReason);
        hash.Add(TranslationServer.GetLocale());
        int limit = Construction.EraLimitOf(sim, def);
        int owned = Construction.CountOwned(sim, def.Id);
        hash.Add(limit);
        hash.Add(owned);
        var costs = new CardCost[first.Cost.Count];
        for (int i = 0; i < costs.Length; i++)
        {
            ItemAmountDef cost = first.Cost[i];
            long have = sim.Content.TryGetId(cost.Item, out DefId item) ? Construction.CountAvailable(sim, item) : 0;
            costs[i] = new CardCost(BuildIcons.Item(sim.Content, cost.Item), cost.Count, have);
            hash.Add(have);
        }

        int key = hash.ToHashCode();
        if (entry.Filled && entry.FillKey == key)
        {
            return;
        }

        entry.Filled = true;
        entry.FillKey = key;
        string name = Tr(BuildingText.NameKey(def.Id));
        entry.Card.SetState(entry.Locked ? CardState.Locked : entry.Short ? CardState.Short : CardState.Available, entry.Locked ? entry.Brief : null);
        entry.Card.Fill(name, BuildingArt.Frame(def.Id), costs, BuildingText.GivesShort(this, sim.Content, def), first.Work?.Slots ?? 0, BuildIcons.State("worker"), owned, limit);
        entry.Card.MouseDefaultCursorShape = entry.Locked ? CursorShape.Arrow : CursorShape.PointingHand;
    }

    private void AddEntry(BuildingDef def, string tab, int index)
    {
        BuildingCard card = MakeCard(def.Id);
        card.Visible = false;
        _openRow.AddChild(card);
        _entries[def.Id] = new Entry(def, tab, index, card);
    }

    // A tile of building type <paramref name="id"/> with its pointer and click wiring.
    private BuildingCard MakeCard(string id)
    {
        var card = new BuildingCard("Card_" + id.Replace(':', '_'));
        card.MouseEntered += () =>
        {
            Preview(id);
            BuildingHovered?.Invoke(id);
        };
        card.MouseExited += () =>
        {
            if (_previewId == id)
            {
                Preview(null);
            }

            BuildingHovered?.Invoke(null);
        };

        // The tile is a toggle only to show the pointed state; a press chooses the building.
        card.Pressed += () => Choose(id);
        return card;
    }

    /// <summary>One tile of a building type with what the shelf knows about it now.</summary>
    private sealed class Entry(BuildingDef def, string tab, int index, BuildingCard card)
    {
        public BuildingDef Def { get; } = def;

        public string Tab { get; } = tab;

        public int Index { get; } = index;

        public BuildingCard Card { get; set; } = card;

        public bool Locked { get; set; }

        public bool Short { get; set; }

        public string Brief { get; set; } = string.Empty;

        public string FullReason { get; set; } = string.Empty;

        public int HallLevel { get; set; }

        public bool Filled { get; set; }

        public int FillKey { get; set; }

        public int Group => BuildMenuRules.GroupOf(Locked, Short);
    }
}
