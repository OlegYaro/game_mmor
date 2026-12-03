using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Sim;
using Game.Sim;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Ui;

/// <summary>
/// The hub «Склад и торговля» (K, T; UI v2 wave 5, CONTROLS §3, mockup 08_stock; FR-UI-04, FR-ECO-01, FR-ECO-07): one hub window, two
/// halves. Left, three tabs. «Запасы»: the baskets of the top bar's groups (what is stored, the change per day, food in days; a click
/// chooses the basket), the items of the chosen basket — in the storages, change per day (green +N, red −N, «нет данных» before the
/// first full day), «держать N» (the stock limit's stepper, <see cref="StockLimitList"/>) and «!» when the item is short; pointing at a
/// row shows where the item comes from and where it goes (<see cref="EconomyTrend"/>, <see cref="ItemRoutes"/>); «Где тонко» lists the
/// short items; at the foot the cells of the storages, the food in days and «Сдать рюкзак вождя». «Только дефицит» in the head keeps
/// only the short items. «Склады»: the storages (outposts apart) and, for the chosen one, the item categories it takes
/// (<see cref="SetStorageFilterCommand"/>). «Мастера»: poaching at a town's market (the caravan's masters are hired in «Назначения»).
/// Right, the caravan and the exchange (<see cref="TradePane"/>). The window only shows Core state and sends commands; Core decides.
/// </summary>
public partial class StorageWindow : KitWindow
{
    /// <summary>Tab «Запасы».</summary>
    public const int StockTab = 0;

    /// <summary>Tab «Склады».</summary>
    public const int StoragesTab = 1;

    /// <summary>Tab «Мастера».</summary>
    public const int MastersTab = 2;

    private const int Unset = -1;

    // A filter just sent is shown for at most this long while Core has not stepped (e.g. on pause).
    private const ulong PendingMsec = 3000;

    // Food that lasts fewer days than this is a shortage.
    private const long ShortFoodDays = 2;

    private static readonly string[] _tabKeys = ["ui.storage.tab.stock", "ui.storage.tab.storages", "ui.storage.tab.masters"];
    private static readonly Dictionary<string, AtlasTexture> _icons = new(StringComparer.Ordinal);

    private readonly List<StockRow> _itemRows = [];
    private readonly Dictionary<StockRow, string> _rowGroups = [];
    private readonly List<Control> _groupHeaders = [];
    private readonly HashSet<int> _shortItems = [];
    private readonly HashSet<int> _edibleItems = [];
    private readonly List<CheckBox> _categoryButtons = [];
    private readonly List<HBoxContainer> _categoryBoxes = [];
    private readonly List<StorageEntry> _entries = [];
    private readonly List<StorageEntry> _fresh = [];
    private readonly List<BasketTile> _baskets = [];
    private readonly List<StatusLine> _thin = [];

    private VBoxContainer _stockPage = null!;
    private HBoxContainer _storagesPage = null!;
    private VBoxContainer _mastersPage = null!;
    private ScrollContainer _stockScroll = null!;
    private HBoxContainer _basketRow = null!;
    private Label _groupTitle = null!;
    private VBoxContainer _thinBox = null!;
    private StockLimitList _limits = null!;
    private Label _cellsText = null!;
    private Bar _cellsBar = null!;
    private StatusLine _full = null!;
    private StatusLine _food = null!;
    private VBoxContainer _stockRows = null!;
    private KitList _storageList = null!;
    private VBoxContainer _detail = null!;
    private Label _detailNone = null!;
    private Label _detailTitle = null!;
    private Bar _detailBar = null!;
    private Label _detailCells = null!;
    private HFlowContainer _filterRow = null!;
    private StatusLine _accepts = null!;
    private KitButton _deposit = null!;
    private CheckButton _shortOnly = null!;
    private TradePane _trade = null!;
    private BoxContainer _halves = null!;
    private VSeparator _split = null!;
    private ContentCatalog? _rowsFor;
    private ContentCatalog? _categoriesFor;
    private bool _foodShort;
    private bool _languageDirty = true;
    private int _acceptsMask = Unset;
    private int _chosenShown = Unset;
    private EntityId _pendingStorage = EntityId.None;
    private int _pendingMask;
    private ulong _pendingUntil;
    private int _tab = StockTab;

    /// <summary>The storage whose filter is shown, or none.</summary>
    public EntityId Selected { get; private set; }

    /// <summary>Number of storages listed (outposts included; for the smoke test).</summary>
    public int ShownStorages { get; private set; }

    /// <summary>Items in the stock table: one per catalog item (for the smoke test).</summary>
    public int ShownItems => _itemRows.Count;

    /// <summary>The rows of the stock table in order (for the smoke test).</summary>
    public IReadOnlyList<StockRow> ItemRows => _itemRows;

    /// <summary>The "give the backpack" button.</summary>
    public Button DepositButton => _deposit;

    /// <summary>The category check boxes in <see cref="ItemCategories.All"/> order.</summary>
    public IReadOnlyList<CheckBox> CategoryButtons => _categoryButtons;

    /// <summary>The "accepts: …" line under the category check boxes.</summary>
    public string AcceptsText => _accepts.Text;

    /// <summary>The stock limits "hold N" (wave 1b; their controls sit in the rows of the stock table).</summary>
    public StockLimitList LimitList => _limits;

    /// <summary>The food line.</summary>
    public string FoodText => _food.Text;

    /// <summary>The cells line («Ячейки 9 из 20 · складов: 2»).</summary>
    public string CellsText => _cellsText.Text;

    /// <summary>The line that asks for a storage when the cells are full; visible only then.</summary>
    public StatusLine FullLine => _full;

    /// <summary>The cells bar.</summary>
    public Bar CellsBar => _cellsBar;

    /// <summary>The caravan and the exchange of the right half.</summary>
    public TradePane Trade => _trade;

    /// <summary>The basket chosen (an <see cref="ItemUiGroups"/> id; its items fill the table).</summary>
    public string Basket { get; private set; } = ItemUiGroups.Food;

    /// <summary>The tab shown now.</summary>
    public int Tab => _tab;

    /// <summary>The player asked for «Назначения» on the caravan's masters.</summary>
    public event Action? MastersRequested;

    /// <inheritdoc/>
    protected override WindowClass Class => WindowClass.Hub;

    /// <inheritdoc/>
    protected override Texture2D? HeadIcon => IconAtlas.Icons is { } icons ? IconOf(IconsFile.Lookup(icons.Windows, "stocks")) : null;

    /// <inheritdoc/>
    protected override IReadOnlyList<string> TabKeys => _tabKeys;

    /// <inheritdoc/>
    protected override string? HelpKey => "ui.storage.help";

    /// <inheritdoc/>
    protected override string TitleKey => "ui.storage.hub.title";

    /// <inheritdoc/>
    protected override string? HeadKey => "K";

    /// <inheritdoc/>
    protected override Key ToggleKey => Key.K;

    /// <summary>Chooses the storage whose filter is shown.</summary>
    public void Select(EntityId storage)
    {
        Selected = storage;
        if (IsOpen)
        {
            Refresh();
        }
    }

    /// <summary>Shows tab <paramref name="index"/> (0 stock, 1 storages, 2 masters).</summary>
    public void ShowTab(int index)
    {
        _tab = Math.Clamp(index, StockTab, MastersTab);
        Tabs?.Select(_tab);
        _stockPage.Visible = _tab == StockTab;
        _storagesPage.Visible = _tab == StoragesTab;
        _mastersPage.Visible = _tab == MastersTab;
    }

    /// <summary>Chooses the basket of <paramref name="group"/> (an <see cref="ItemUiGroups"/> id): the table shows its items.</summary>
    public void ChooseBasket(string group)
    {
        Basket = group;
        foreach (BasketTile basket in _baskets)
        {
            basket.Button.SetPressedNoSignal(basket.Group == group);
        }

        ApplyRowFilter();
        if (IsOpen)
        {
            Refresh();
        }
    }

    /// <summary>Keeps only the short items in the table (the head's «Только дефицит»).</summary>
    public void SetShortOnly(bool on)
    {
        _shortOnly.SetPressedNoSignal(on);
        ApplyRowFilter();
    }

    /// <summary>
    /// Opens the hub on «Запасы» with the basket of <paramref name="group"/> (an <see cref="ItemUiGroups"/> id, as the top bar's slot names
    /// it): a click on a resource slot lands on its items. An unknown group just opens the tab.
    /// </summary>
    public void OpenOn(string group)
    {
        Open();
        ShowTab(StockTab);
        if (ItemUiGroups.All.Contains(group) || group == ItemUiGroups.Other)
        {
            ChooseBasket(group);
        }

        Refresh();
        _stockScroll.ScrollVertical = 0;
    }

    /// <summary>The "from / to" tooltip of the item <paramref name="itemId"/> as a control (screenshots and smoke tests), or null.</summary>
    public Control? PreviewTip(string itemId)
    {
        StockRow? row = _itemRows.Find(r => Host?.Simulation.Content.TryGetId(itemId, out DefId id) == true && id == r.Item);
        return row is not null && TipOf(row) is { } tip ? KitTooltip.Build(tip) : null;
    }

    /// <summary>The row of a listed storage, or null while it is out of view.</summary>
    public ListRow? ButtonOf(EntityId storage)
    {
        int index = _entries.FindIndex(e => !e.Header && e.Entity == storage);
        return index < 0 ? null : _storageList.RowOf(index);
    }

    /// <summary>
    /// True for the category of the gold (<see cref="ItemCategories.Currency"/>): wave 1b put the gold into the treasury, no
    /// storage takes it (<see cref="Storages.Accepts"/>), so the filter neither shows nor names it.
    /// </summary>
    public static bool IsTreasuryCategory(string category) => string.Equals(category, ItemCategories.Currency, StringComparison.Ordinal);

    /// <summary>
    /// The "accepts: …" line for filter <paramref name="mask"/>: the names of the accepted categories (the gold's left out) in
    /// <see cref="ItemCategories.All"/> order, or the "accepts nothing" warning.
    /// </summary>
    public static string FormatAccepts(Node owner, int mask)
    {
        ArgumentNullException.ThrowIfNull(owner);
        var names = new List<string>(ItemCategories.All.Count);
        foreach (string category in ItemCategories.All)
        {
            if ((mask & ItemCategories.BitOf(category)) != 0 && !IsTreasuryCategory(category))
            {
                names.Add(owner.Tr("ui.storage.category." + category).ToLowerInvariant());
            }
        }

        return names.Count == 0 ? owner.Tr("ui.storage.accepts.none") : BuildingText.Format(owner, "ui.storage.accepts", string.Join(", ", names));
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged)
        {
            _languageDirty = true;
        }
    }

    /// <inheritdoc/>
    protected override void BuildHeadExtras(HBoxContainer head)
    {
        ArgumentNullException.ThrowIfNull(head);
        _shortOnly = new CheckButton
        {
            Name = "ShortOnly",
            Text = "ui.storage.short_only",
            FocusMode = FocusModeEnum.None,
            TooltipText = "ui.storage.short_only.tip",
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        _shortOnly.Toggled += _ => ApplyRowFilter();
        head.AddChild(_shortOnly);
    }

    /// <inheritdoc/>
    protected override void BuildBody(VBoxContainer body, HBoxContainer footer)
    {
        body.SizeFlagsVertical = SizeFlags.ExpandFill;
        // The halves stand side by side; on a canvas too narrow for both the exchange goes under the stock (the body scrolls).
        var halves = new BoxContainer { Name = "Halves", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill, ThemeTypeVariation = UiTheme.LooseColumn };
        body.AddChild(halves);
        _halves = halves;
        var left = new VBoxContainer { Name = "Left", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        halves.AddChild(left);
        BuildStockPage(left);
        BuildStoragesPage(left);
        _mastersPage = new VBoxContainer { Name = "MastersPage", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        left.AddChild(_mastersPage);
        _split = new VSeparator { MouseFilter = MouseFilterEnum.Ignore };
        halves.AddChild(_split);
        _trade = new TradePane
        {
            Name = "Trade",
            CustomMinimumSize = new Vector2(Tok.BuildingCardWidth + Tok.CardWidth, 0),
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        _trade.OpenHub = Open;
        _trade.CloseHub = Close;
        halves.AddChild(_trade);
        _mastersPage.AddChild(_trade.Masters);
        _trade.MastersRequested += () => MastersRequested?.Invoke();
        TabChosen += ShowTab;
        ShowTab(StockTab);
        Resized += Fold;
    }

    // Side by side while both halves fit the window's inside (the size FitToScreen gives it), else one under the other.
    private void Fold()
    {
        float width = CustomMinimumSize.X - (GetThemeStylebox("panel")?.GetMinimumSize().X ?? 0);
        float both = _halves.GetChild<Control>(0).GetCombinedMinimumSize().X + _trade.GetCombinedMinimumSize().X + Tok.SpaceXl;
        bool vertical = width < both;
        if (_halves.Vertical != vertical)
        {
            _halves.Vertical = vertical;
            _split.Visible = !vertical;
        }
    }

    protected override void OnBound()
    {
        ClearItemRows();
        _entries.Clear();
        ShownStorages = 0;
        Selected = EntityId.None;
        _acceptsMask = Unset;
        _chosenShown = Unset;
        _categoriesFor = null;
        _languageDirty = true;
        if (Host is { } host)
        {
            _trade.Bind(host);
        }
    }

    protected override void Update(SimulationHost host)
    {
        CoreSimulation sim = host.Simulation;
        if (sim.World is not { } world)
        {
            return;
        }

        if (!ReferenceEquals(_rowsFor, sim.Content))
        {
            // New content: the limits make their controls again below, so the rows that held the old ones go.
            ClearItemRows();
        }

        Fold();
        _limits.Update(sim);
        UpdateSummary(sim);
        UpdateTotals(sim, world);
        UpdateBaskets(sim);
        UpdateThin(sim);
        UpdateStorages(sim, world);
        UpdateFilter(sim, world);
        UpdateDeposit();
        Tabs?.Tabs[StoragesTab].SetCount(ShownStorages);
        _languageDirty = false;
    }

    private void BuildStockPage(VBoxContainer left)
    {
        _stockPage = new VBoxContainer { Name = "StockPage", SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        left.AddChild(_stockPage);

        // The baskets: one per group of the top bar, made with the content.
        _basketRow = new HBoxContainer { Name = "Baskets", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        _stockPage.AddChild(_basketRow);
        _groupTitle = UiTheme.Label(string.Empty, UiTheme.CapsLabel);
        _groupTitle.Name = "GroupTitle";
        _groupTitle.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _stockPage.AddChild(_groupTitle);

        var header = new HBoxContainer { Name = "Header", MouseFilter = MouseFilterEnum.Ignore };
        header.AddChild(new Control { Name = "IconGap", CustomMinimumSize = new Vector2(StockColumns.Icon, 0), MouseFilter = MouseFilterEnum.Ignore });
        header.AddChild(Head("HeadName", "ui.storage.col.item", StockColumns.Name, HorizontalAlignment.Left, expand: true));
        header.AddChild(Head("HeadStored", "ui.storage.col.stored", StockColumns.Stored, HorizontalAlignment.Right));
        header.AddChild(Head("HeadPerDay", "ui.storage.col.perday", StockColumns.PerDay, HorizontalAlignment.Right));
        header.AddChild(Head("HeadHold", "ui.storage.col.hold", StockColumns.Hold, HorizontalAlignment.Left));
        header.AddChild(Head("HeadAlert", "!", StockColumns.Alert, HorizontalAlignment.Center));
        _stockPage.AddChild(header);
        _stockPage.AddChild(new HSeparator { Name = "HeaderRule", MouseFilter = MouseFilterEnum.Ignore });

        var scroll = _stockScroll = new ScrollContainer
        {
            Name = "StockScroll",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, Tok.RowHeight * 5),
        };
        _stockRows = new VBoxContainer { Name = "StockRows", SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        scroll.AddChild(_stockRows);
        _stockPage.AddChild(scroll);

        // The controls of the limits live here until a row of the table adopts them.
        _limits = StockLimitList.CreateTable(() => Host);
        _stockPage.AddChild(_limits);

        // «Где тонко»: the short items with why.
        _thinBox = new VBoxContainer { Name = "Thin", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        _thinBox.AddChild(UiTheme.Label("ui.storage.thin", UiTheme.CapsLabel));
        _stockPage.AddChild(_thinBox);

        // The cells and the food: the two things that stop the settlement before an item does; the backpack at the right.
        _stockPage.AddChild(new HSeparator { MouseFilter = MouseFilterEnum.Ignore });
        var summary = new HBoxContainer { Name = "Summary", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        _cellsText = UiTheme.Label(string.Empty, UiTheme.Strong);
        _cellsText.Name = "CellsText";
        _cellsText.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _cellsBar = new Bar("Cells") { CustomMinimumSize = new Vector2(Tok.IconXl * 3, Tok.SpaceM), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _food = new StatusLine("Food") { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _deposit = new KitButton("Deposit", ButtonKind.Secondary, "ui.storage.deposit");
        _deposit.Pressed += OnDepositPressed;
        summary.AddChild(_cellsText);
        summary.AddChild(_cellsBar);
        summary.AddChild(_food);
        summary.AddChild(_deposit);
        summary.AddChild(HelpButton.For(HelpTopic.Storage)); // UX-15: how the storages fill
        _stockPage.AddChild(summary);
        _full = new StatusLine("Full") { Visible = false };
        _stockPage.AddChild(_full);
    }

    private void BuildStoragesPage(VBoxContainer left)
    {
        _storagesPage = new HBoxContainer { Name = "StoragesPage", SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        left.AddChild(_storagesPage);
        _storageList = new KitList(
            "Storages",
            [
                new KitColumn("ui.storage.col.storage", Tok.IconXl * 2, Expand: true),
                new KitColumn("ui.storage.col.level", Tok.IconXl),
                new KitColumn("ui.storage.col.cells", Tok.IconXl * 2),
                new KitColumn("ui.storage.col.state", Tok.IconXl * 2),
            ],
            "ui.storage.none")
        {
            CustomMinimumSize = new Vector2(Tok.IconXl * 6, Tok.RowHeight * 6),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _storageList.RowPressed += OnStorageRowPressed;
        _storagesPage.AddChild(_storageList);

        var panel = new KitPanel("Detail", PanelKind.Inset) { CustomMinimumSize = new Vector2(Tok.IconXl * 6, 0) };
        _detail = new VBoxContainer { Name = "DetailColumn", MouseFilter = MouseFilterEnum.Ignore };
        panel.AddChild(_detail);
        _storagesPage.AddChild(panel);

        _detailNone = UiTheme.Label("ui.storage.detail.none", UiTheme.Muted);
        _detailNone.Name = "DetailNone";
        _detail.AddChild(_detailNone);
        _detailTitle = UiTheme.Label(string.Empty, UiTheme.Title);
        _detailTitle.Name = "DetailTitle";
        _detail.AddChild(_detailTitle);
        var cells = new HBoxContainer { Name = "DetailCells", MouseFilter = MouseFilterEnum.Ignore };
        _detailBar = new Bar("DetailBar") { CustomMinimumSize = new Vector2(Tok.IconXl * 2, Tok.SpaceM) };
        _detailCells = UiTheme.Label(string.Empty, UiTheme.Strong);
        _detailCells.Name = "DetailCellsText";
        cells.AddChild(_detailBar);
        cells.AddChild(_detailCells);
        _detail.AddChild(cells);
        Label filterTitle = UiTheme.Label("ui.storage.filter", UiTheme.Muted);
        filterTitle.Name = "FilterTitle";
        _detail.AddChild(filterTitle);
        _filterRow = new HFlowContainer { Name = "Filter", MouseFilter = MouseFilterEnum.Ignore };
        for (int i = 0; i < ItemCategories.All.Count; i++)
        {
            string category = ItemCategories.All[i];
            int bit = ItemCategories.BitOf(category);
            var button = new CheckBox
            {
                Name = "Category_" + category,
                Text = "ui.storage.category." + category,
                FocusMode = FocusModeEnum.None,
                TooltipText = "ui.storage.filter.tooltip",
            };
            button.Pressed += () => OnCategoryPressed(bit);
            var box = new HBoxContainer { Name = "Box_" + category, MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow, Visible = !IsTreasuryCategory(category) };
            box.AddChild(button);
            _categoryButtons.Add(button);
            _categoryBoxes.Add(box);
            _filterRow.AddChild(box);
        }

        _detail.AddChild(_filterRow);
        _accepts = new StatusLine("Accepts");
        _detail.AddChild(_accepts);
    }

    private static Label Head(string name, string text, int width, HorizontalAlignment align, bool expand = false)
    {
        Label label = UiTheme.Label(text, UiTheme.ListHeader, align);
        label.Name = name;
        label.CustomMinimumSize = new Vector2(width, Tok.ButtonCompactHeight);
        label.VerticalAlignment = VerticalAlignment.Center;
        if (expand)
        {
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        }

        return label;
    }

    private void ClearItemRows()
    {
        foreach (StockRow row in _itemRows)
        {
            row.QueueFree();
        }

        _itemRows.Clear();
        _rowGroups.Clear();
        foreach (Control header in _groupHeaders)
        {
            header.QueueFree();
        }

        _groupHeaders.Clear();
        _edibleItems.Clear();
        foreach (BasketTile basket in _baskets)
        {
            basket.Button.QueueFree();
        }

        _baskets.Clear();
        _rowsFor = null;
    }

    private void UpdateSummary(CoreSimulation sim)
    {
        StorageFill fill = StorageFill.Capture(sim);
        _cellsBar.Set(fill.Used, fill.Capacity);
        BarKind kind = fill.Capacity == 0 ? BarKind.Neutral : Bar.KindFor(fill.Permille);
        if (_cellsBar.Kind != kind)
        {
            _cellsBar.Kind = kind;
        }

        _cellsText.Text = fill.Capacity == 0
            ? Tr("ui.storage.none")
            : BuildingText.Format(this, "ui.storage.cells", fill.Used, fill.Capacity, fill.Storages.Count);
        bool full = fill.Capacity > 0 && kind == BarKind.Bad;
        _full.Visible = full;
        if (full)
        {
            _full.Set(StatusKind.Bad, Tr("ui.storage.full"));
        }

        long days = FoodSupply.DaysLeft(sim);
        _foodShort = days >= 0 && days < ShortFoodDays;
        if (days < 0)
        {
            _food.Set(StatusKind.Muted, Tr("ui.storage.food_none"));
        }
        else
        {
            StatusKind foodKind = days == 0 ? StatusKind.Bad : days < sim.Content.Economy.LowFoodDays ? StatusKind.Warn : StatusKind.Good;
            _food.Set(foodKind, BuildingText.Format(this, "ui.storage.food", days, FoodSupply.Stored(sim), FoodSupply.DailyNeed(sim)));
        }
    }

    private void UpdateTotals(CoreSimulation sim, GameWorld world)
    {
        ContentCatalog content = sim.Content;
        if (_itemRows.Count == 0)
        {
            BuildItemRows(content);
            _rowsFor = content;
            ApplyRowFilter();
        }

        CollectShortages(sim, world);
        EntityId hero = world.HeroEntity;
        Inventory backpack = default;
        bool hasBackpack = hero != EntityId.None && world.Inventories.TryGet(hero, out backpack);
        bool shortChanged = false;
        foreach (StockRow row in _itemRows)
        {
            // The gold is in the treasury (wave 1b): its row shows the treasury in the storages' column.
            bool gold = Treasury.IsGold(content, row.Item);
            int inBackpack = hasBackpack && !gold ? backpack.Count(row.Item) : 0;
            int inStorages = gold ? Treasury.GoldOf(sim) : Construction.CountAvailable(sim, row.Item) - inBackpack;
            ItemTrend trend = ResourceOverview.TrendOf(sim, row.Item);
            long net = trend.NetPerDay;
            string perDay = trend.Known ? ResourceBar.Signed(net) : Tr("ui.storage.nodata");
            string variation = !trend.Known ? UiTheme.Muted : net > 0 ? UiTheme.GoodText : net < 0 ? UiTheme.BadText : UiTheme.Muted;
            bool wasShort = row.IsShort;
            row.Set(inStorages, perDay, variation, IsShort(row.Item));
            shortChanged |= wasShort != row.IsShort;
            if (_languageDirty)
            {
                row.SetItemName(Tr(row.NameKey));
            }
        }

        if (shortChanged && _shortOnly.ButtonPressed)
        {
            ApplyRowFilter();
        }
    }

    // A workshop order waits for it, or it is food and the food lasts fewer than two days.
    private bool IsShort(DefId item) => _shortItems.Contains(item.Value) || (_foodShort && _edibleItems.Contains(item.Value));

    // The inputs the player's workshops with an order lack in the storages.
    private void CollectShortages(CoreSimulation sim, GameWorld world)
    {
        _shortItems.Clear();
        ContentCatalog content = sim.Content;
        ReadOnlySpan<EntityId> owners = world.Workshops.Entities;
        Span<Workshop> shops = world.Workshops.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (shops[i].Ordered == 0 || shops[i].Remaining == 0 || !world.Buildings.TryGet(owners[i], out Building building) || building.Settlement != Building.PlayerSettlement)
            {
                continue;
            }

            foreach (ItemAmountDef input in content.Get<RecipeDef>(shops[i].Recipe).Inputs)
            {
                if (content.TryGetId(input.Item, out DefId id) && Construction.CountAvailable(sim, id) < input.Count)
                {
                    _shortItems.Add(id.Value);
                }
            }
        }
    }

    // Every item of the catalog, grouped as in the top bar (group order, content order inside a group), each group under its
    // name; the hold control of a limit sits in the first row of its items, the others point at it. One basket per group.
    private void BuildItemRows(ContentCatalog content)
    {
        var ordered = new List<(int Group, int Order, ItemDef Item, DefId Id)>();
        int order = 0;
        foreach (ItemDef item in content.Items)
        {
            if (content.TryGetId(item.Id, out DefId id))
            {
                ordered.Add((ItemUiGroups.IndexOf(item.UiGroup), order++, item, id));
            }
        }

        ordered.Sort((a, b) => a.Group != b.Group ? a.Group.CompareTo(b.Group) : a.Order.CompareTo(b.Order));
        var limitsShown = new HashSet<int>();
        int shownGroup = -1;
        string groupId = ItemUiGroups.Other;
        foreach ((int group, _, ItemDef item, DefId id) in ordered)
        {
            if (group != shownGroup)
            {
                shownGroup = group;
                groupId = group < ItemUiGroups.All.Count ? ItemUiGroups.All[group] : ItemUiGroups.Other;
                var header = new HBoxContainer { Name = "Group_" + groupId, MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
                Label title = UiTheme.Label("ui.res.group." + groupId, UiTheme.ListHeader);
                title.Name = "Title";
                header.AddChild(title);
                _stockRows.AddChild(header);
                _groupHeaders.Add(header);
                AddBasket(groupId);
            }

            string iconId = IconAtlas.Icons is { } map ? IconsFile.Lookup(map.Items, item.Id) ?? string.Empty : string.Empty;
            var row = new StockRow("Stock_" + item.Id, id, Treasury.IsGold(content, id) ? "ui.storage.treasury" : item.EffectiveNameKey, IconOf(iconId));
            StockRow captured = row;
            row.TipSource = () => TipOf(captured);
            row.SetItemName(Tr(row.NameKey));
            int limit = StockLimits.IndexOf(content, id);
            if (limit >= 0)
            {
                if (limitsShown.Add(limit))
                {
                    row.SetHold(_limits.CellOf(limit));
                }
                else
                {
                    row.SetHoldNote(BuildingText.Format(this, "ui.storage.limit.shared", Tr("ui.storage.limit." + content.Labor.StockLimits[limit].Id)));
                }
            }

            if (item.FoodValue > 0)
            {
                _edibleItems.Add(id.Value);
            }

            _stockRows.AddChild(row);
            _itemRows.Add(row);
            _rowGroups[row] = groupId;
        }

        if (!_baskets.Exists(b => b.Group == Basket) && _baskets.Count > 0)
        {
            Basket = _baskets[0].Group;
        }

        foreach (BasketTile basket in _baskets)
        {
            basket.Button.SetPressedNoSignal(basket.Group == Basket);
        }
    }

    // A basket of the top bar's group: its icon, name, what is stored and the change per day; a click chooses it.
    private void AddBasket(string group)
    {
        var button = new Button
        {
            Name = "Basket_" + group,
            ToggleMode = true,
            FocusMode = FocusModeEnum.None,
            ThemeTypeVariation = UiTheme.CardButton,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(Tok.IconXl * 2, Tok.CardWidth - Tok.SpaceL),
            TooltipText = "ui.storage.basket.tip",
        };
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, Alignment = BoxContainer.AlignmentMode.Center };
        column.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, Tok.SpaceS);
        column.AddChild(new TextureRect
        {
            Texture = IconOf(IconAtlas.GroupIcon(group)),
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            CustomMinimumSize = new Vector2(Tok.IconL, Tok.IconL),
        });
        Label name = UiTheme.Label("ui.res.group." + group, UiTheme.Muted, HorizontalAlignment.Center);
        Label value = UiTheme.Label(string.Empty, UiTheme.AccentNumbers, HorizontalAlignment.Center);
        value.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        Label trend = UiTheme.Label(string.Empty, UiTheme.Muted, HorizontalAlignment.Center);
        trend.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        column.AddChild(name);
        column.AddChild(value);
        column.AddChild(trend);
        button.AddChild(column);
        button.Pressed += () => ChooseBasket(group);
        _basketRow.AddChild(button);
        _baskets.Add(new BasketTile(group, button, value, trend));
    }

    // The baskets' numbers: the group's stock (food in units, with its days), the change per day; amber when a group runs low.
    private void UpdateBaskets(CoreSimulation sim)
    {
        ResourceOverview overview = ResourceOverview.Capture(sim);
        foreach (BasketTile basket in _baskets)
        {
            if (overview.Group(basket.Group) is not { } group)
            {
                continue;
            }

            bool food = basket.Group == ItemUiGroups.Food;
            long value = food ? overview.FoodStored : group.Value;
            basket.Value.Text = value.ToString(CultureInfo.InvariantCulture);
            long net = group.Trend.NetPerDay;
            string trend = group.Trend.Known ? ResourceBar.Signed(net) : Tr("ui.storage.nodata");
            if (food && group.Value >= 0)
            {
                trend += " · " + BuildingText.Format(this, "ui.storage.basket.days", group.Value);
            }

            basket.Trend.Text = trend;
            basket.Trend.ThemeTypeVariation = group.Level != StockLevel.Normal ? UiTheme.WarnText
                : !group.Trend.Known || net == 0 ? UiTheme.Muted : net > 0 ? UiTheme.GoodText : UiTheme.BadText;
        }

        int count = _itemRows.Count(r => _rowGroups.GetValueOrDefault(r) == Basket);
        _groupTitle.Text = BuildingText.Format(this, "ui.storage.basket.title", Tr("ui.res.group." + Basket), count);
    }

    // «Где тонко»: one line per short item, with why (a workshop waits for it, or the food runs out).
    private void UpdateThin(CoreSimulation sim)
    {
        int shown = 0;
        foreach (StockRow row in _itemRows)
        {
            if (!row.IsShort)
            {
                continue;
            }

            if (shown == _thin.Count)
            {
                var line = new StatusLine("Thin" + shown.ToString(CultureInfo.InvariantCulture), wrap: true);
                _thin.Add(line);
                _thinBox.AddChild(line);
            }

            string why = _shortItems.Contains(row.Item.Value) ? Tr("ui.storage.tip.short") : Tr("ui.storage.tip.short_food");
            _thin[shown].Visible = true;
            _thin[shown].Set(StatusKind.Warn, BuildingText.Format(this, "ui.storage.thin.line", Tr(row.NameKey), Math.Max(0, row.StoredValue), why));
            shown++;
        }

        for (int i = shown; i < _thin.Count; i++)
        {
            _thin[i].Visible = false;
        }

        _thinBox.Visible = shown > 0;
    }

    // The rows of the chosen basket (or every short item with «Только дефицит»); the groups' headers only in the short view.
    private void ApplyRowFilter()
    {
        bool shortOnly = _shortOnly is not null && _shortOnly.ButtonPressed;
        foreach (StockRow row in _itemRows)
        {
            row.Visible = shortOnly ? row.IsShort : _rowGroups.GetValueOrDefault(row) == Basket;
        }

        foreach (Control header in _groupHeaders)
        {
            string group = header.Name.ToString()["Group_".Length..];
            header.Visible = shortOnly && _itemRows.Exists(r => r.Visible && _rowGroups.GetValueOrDefault(r) == group);
        }
    }

    // "From / to" of an item, live from the trend's buckets and fixed from the content (04_ui_design.md B3).
    private TipContent? TipOf(StockRow row)
    {
        if (Host is not { IsRunning: true } host || host.Simulation.World is not { } world)
        {
            return null;
        }

        CoreSimulation sim = host.Simulation;
        ContentCatalog content = sim.Content;
        int window = content.Economy.TrendWindowDays;
        ItemTrend trend = world.Trend.Get(row.Item, window);
        IReadOnlyList<FlowBucket> buckets = world.Trend.Buckets(row.Item, window);
        ItemRoutes routes = ItemRoutes.Of(content, row.Item);

        var chips = new List<TipChip> { new(row.Icon, BuildingText.Format(this, "ui.storage.tip.stock", Math.Max(0, row.StoredValue))) };
        if (trend.Known)
        {
            chips.Add(new TipChip(null, BuildingText.Format(this, "ui.storage.tip.per_day", ResourceBar.Signed(trend.NetPerDay))));
        }

        string from = Tr("ui.storage.tip.from") + " " + (trend.Known ? FlowsText(buckets.Where(b => b.IsInflow), trend.Days, 1) : Tr("ui.res.trend.wait"));
        if (routes.MadeBy.Count > 0)
        {
            from += "\n" + BuildingText.Format(this, "ui.storage.tip.made_by", string.Join(", ", routes.MadeBy.Select(id => Tr(BuildingText.NameKey(id)))));
        }

        string to = Tr("ui.storage.tip.to") + " " + (trend.Known ? FlowsText(buckets.Where(b => !b.IsInflow), trend.Days, -1) : Tr("ui.res.trend.wait"));
        var users = new List<string>();
        users.AddRange(routes.UsedBy.Select(id => Tr(BuildingText.NameKey(id))));
        if (routes.Built)
        {
            users.Add(Tr("ui.storage.tip.build"));
        }

        if (routes.Edible)
        {
            users.Add(Tr("ui.storage.tip.food"));
        }

        if (routes.ShotBy.Count > 0)
        {
            users.Add(Tr("ui.storage.tip.arrows"));
        }

        if (users.Count > 0)
        {
            to += "\n" + BuildingText.Format(this, "ui.storage.tip.used_by", string.Join(", ", users));
        }

        string? note = _shortItems.Contains(row.Item.Value) ? Tr("ui.storage.tip.short")
            : _foodShort && _edibleItems.Contains(row.Item.Value) ? Tr("ui.storage.tip.short_food")
            : null;
        return new TipContent(Tr(row.NameKey), note, [chips], from, to);
    }

    // «добыча +30, находки +10»: the buckets, biggest first, in items per day (under one a day reads «<1»).
    private string FlowsText(IEnumerable<FlowBucket> buckets, int days, int sign)
    {
        string[] parts = buckets
            .OrderByDescending(b => b.Amount)
            .Select(b =>
            {
                long perDay = b.PerDay(days);
                string amount = perDay == 0 ? "<1" : perDay.ToString(CultureInfo.InvariantCulture);
                return Tr("ui.storage.flow." + b.Flow.ToString().ToLowerInvariant()) + " " + (sign > 0 ? "+" : "−") + amount;
            })
            .ToArray();
        return parts.Length == 0 ? Tr("ui.storage.tip.nothing") : string.Join(", ", parts);
    }

    private void UpdateStorages(CoreSimulation sim, GameWorld world)
    {
        ContentCatalog content = sim.Content;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        _fresh.Clear();
        bool anyOutpost = false;
        for (int pass = 0; pass < 2; pass++)
        {
            bool outposts = pass == 1;
            for (int i = 0; i < owners.Length; i++)
            {
                BuildingDef def = Construction.DefOf(content, buildings[i]);
                if (!Construction.IsStorage(def) || buildings[i].Settlement != Building.PlayerSettlement || !world.Inventories.Has(owners[i])
                    || Outposts.IsOutpost(def) != outposts)
                {
                    continue;
                }

                if (outposts && !anyOutpost)
                {
                    anyOutpost = true;
                    _fresh.Add(new StorageEntry(EntityId.None, string.Empty, 0, 0, 0, BuildingState.Active, Header: true));
                }

                _fresh.Add(new StorageEntry(
                    owners[i],
                    def.Id,
                    buildings[i].Level,
                    world.Inventories.Get(owners[i]).UsedStacks,
                    Construction.LevelOf(content, buildings[i]).Storage,
                    buildings[i].State,
                    Header: false));
            }
        }

        if (_languageDirty || !_fresh.SequenceEqual(_entries))
        {
            _entries.Clear();
            _entries.AddRange(_fresh);
            _storageList.SetItems(_entries.Count, FillStorageRow);
            _chosenShown = Unset;
        }

        ShownStorages = _entries.Count(e => !e.Header);
        if (!_entries.Any(e => !e.Header && e.Entity == Selected))
        {
            int first = _entries.FindIndex(e => !e.Header);
            Selected = first < 0 ? EntityId.None : _entries[first].Entity;
        }

        int chosen = _entries.FindIndex(e => !e.Header && e.Entity == Selected);
        if (chosen != _chosenShown)
        {
            _chosenShown = chosen;
            _storageList.Choose(chosen);
        }
    }

    private void FillStorageRow(ListRow row, int index)
    {
        StorageEntry entry = _entries[index];
        if (entry.Header)
        {
            row.SetGroup(Tr("ui.storage.outposts"));
            return;
        }

        row.SetCell(0, Tr(BuildingText.NameKey(entry.DefId)));
        row.SetCell(1, entry.Level.ToString(CultureInfo.InvariantCulture));
        row.SetCell(2, string.Format(CultureInfo.InvariantCulture, "{0} / {1}", entry.Used, entry.Capacity));
        row.SetCell(3, Tr(BuildingText.StateKey(entry.State)));
    }

    private void OnStorageRowPressed(int index)
    {
        if (index >= 0 && index < _entries.Count && !_entries[index].Header)
        {
            Select(_entries[index].Entity);
        }
    }

    private void UpdateFilter(CoreSimulation sim, GameWorld world)
    {
        ContentCatalog content = sim.Content;
        if (!ReferenceEquals(_categoriesFor, content))
        {
            _categoriesFor = content;
            FillCategoryIcons(content);
        }

        bool any = Selected != EntityId.None;
        _detailNone.Visible = !any;
        foreach (Node child in _detail.GetChildren())
        {
            if (child != _detailNone)
            {
                ((CanvasItem)child).Visible = any;
            }
        }

        if (!any)
        {
            return;
        }

        int at = _entries.FindIndex(e => !e.Header && e.Entity == Selected);
        if (at < 0)
        {
            return;
        }

        StorageEntry entry = _entries[at];
        _detailTitle.Text = BuildingText.Format(this, "ui.storage.row.title", Tr(BuildingText.NameKey(entry.DefId)), entry.Level);
        _detailBar.Set(entry.Used, entry.Capacity);
        BarKind kind = entry.Capacity == 0 ? BarKind.Neutral : Bar.KindFor((int)((long)entry.Used * 1000 / entry.Capacity));
        if (_detailBar.Kind != kind)
        {
            _detailBar.Kind = kind;
        }

        _detailCells.Text = string.Format(CultureInfo.InvariantCulture, "{0} / {1}", entry.Used, entry.Capacity);

        int mask = EffectiveMask(world, Selected);
        for (int i = 0; i < _categoryButtons.Count; i++)
        {
            _categoryButtons[i].SetPressedNoSignal((mask & ItemCategories.BitOf(ItemCategories.All[i])) != 0);
        }

        if (mask != _acceptsMask || _languageDirty)
        {
            _acceptsMask = mask;
            StatusKind acceptsKind = (mask & ItemCategories.AllMask) == ItemCategories.AllMask ? StatusKind.Good
                : (mask & ItemCategories.AllMask) == 0 ? StatusKind.Bad
                : StatusKind.Warn;
            _accepts.Set(acceptsKind, FormatAccepts(this, mask));
        }
    }

    // Each category with the icons of the top bar groups its items belong to (UI-013): the filter in the player's words.
    private void FillCategoryIcons(ContentCatalog content)
    {
        for (int i = 0; i < ItemCategories.All.Count; i++)
        {
            HBoxContainer box = _categoryBoxes[i];
            foreach (Node child in box.GetChildren())
            {
                if (child is TextureRect)
                {
                    box.RemoveChild(child);
                    child.QueueFree();
                }
            }

            var groups = content.Items
                .Where(item => string.Equals(item.Category, ItemCategories.All[i], StringComparison.Ordinal))
                .Select(item => ItemUiGroups.IndexOf(item.UiGroup))
                .Distinct()
                .Order();
            foreach (int group in groups)
            {
                string groupId = group < ItemUiGroups.All.Count ? ItemUiGroups.All[group] : ItemUiGroups.Other;
                box.AddChild(new TextureRect
                {
                    Name = "Group_" + groupId,
                    Texture = IconOf(IconAtlas.GroupIcon(groupId)),
                    TooltipText = "ui.res.group." + groupId,
                    MouseFilter = MouseFilterEnum.Pass,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    CustomMinimumSize = new Vector2(Tok.IconS, Tok.IconS),
                    SizeFlagsVertical = SizeFlags.ShrinkCenter,
                });
            }
        }
    }

    // The backpack goes to the storage chosen on «Склады», else to the first storage.
    private void UpdateDeposit()
    {
        if (_languageDirty)
        {
            _deposit.Tip = new TipContent(Tr("ui.storage.deposit"), Tr("ui.storage.deposit.tooltip"));
        }

        bool any = Selected != EntityId.None;
        if (!any)
        {
            _deposit.Disable(Tr("ui.storage.deposit.none"));
        }
        else if (_deposit.Disabled)
        {
            _deposit.Enable();
        }
    }

    // Core's filter of the storage, or the filter just sent for it until Core shows it (or the time is up).
    private int EffectiveMask(GameWorld world, EntityId storage)
    {
        int mask = Storages.FilterOf(world, storage);
        if (_pendingStorage != EntityId.None)
        {
            if (_pendingStorage != storage || mask == _pendingMask || Time.GetTicksMsec() >= _pendingUntil)
            {
                _pendingStorage = EntityId.None;
            }
            else
            {
                mask = _pendingMask;
            }
        }

        return mask;
    }

    private void OnCategoryPressed(int bit)
    {
        if (Host is not { IsRunning: true } host || Selected == EntityId.None || host.Simulation.World is not { } world)
        {
            return;
        }

        // Toggle from the displayed filter, so quick clicks on several categories add up before Core has ticked.
        int mask = EffectiveMask(world, Selected) ^ bit;
        host.Send(new SetStorageFilterCommand(Selected, mask));
        _pendingStorage = Selected;
        _pendingMask = mask;
        _pendingUntil = Time.GetTicksMsec() + PendingMsec;
        Refresh();
    }

    private void OnDepositPressed()
    {
        if (Host is { IsRunning: true } host && Selected != EntityId.None)
        {
            host.Send(new DepositHeroItemsCommand(Selected));
        }
    }

    // The icon of the atlas as a texture (cached), or null while the atlas or the icon is missing.
    private static AtlasTexture? IconOf(string? iconId)
    {
        if (iconId is null || iconId.Length == 0 || IconAtlas.Texture is not { } atlas || !IconAtlasLayout.Has(iconId))
        {
            return null;
        }

        if (!_icons.TryGetValue(iconId, out AtlasTexture? texture))
        {
            texture = new AtlasTexture { Atlas = atlas, Region = IconAtlas.Region(iconId) };
            _icons[iconId] = texture;
        }

        return texture;
    }

    private readonly record struct StorageEntry(EntityId Entity, string DefId, int Level, int Used, int Capacity, BuildingState State, bool Header);

    private sealed record BasketTile(string Group, Button Button, Label Value, Label Trend);
}
