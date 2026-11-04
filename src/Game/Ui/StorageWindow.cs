using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Sim;
using Game.Sim;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Ui;

/// <summary>
/// Window "Storage" (K; FR-UI-04, FR-ECO-01): the stock of every item of the catalog (hero's backpack | storages | trend per day),
/// grouped under the top bar's slots (<see cref="ItemDef.UiGroup"/>; items without a group last), the list of storages
/// (name, level, stacks used of capacity, state) and, for the chosen storage, a check box for every item category it takes
/// (<see cref="SetStorageFilterCommand"/>; a category that is off shows a muted label) with an "accepts: …" line under them
/// spelled out from the filter, the button that puts the hero's backpack into it (<see cref="DepositHeroItemsCommand"/>),
/// the food supply in days and the settlement's stock limits "hold N" (<see cref="StockLimitList"/>, wave 1b). The window only
/// shows Core state and sends commands; Core decides what is allowed.
/// </summary>
public partial class StorageWindow : ToggleWindow
{
    private const int ItemNameWidth = 200;
    private const int NumberWidth = 120;
    private const int Unset = -1;

    // A filter just sent is shown for at most this long while Core has not stepped (e.g. on pause).
    private const ulong PendingMsec = 3000;

    private readonly List<StorageRow> _storageRows = [];
    private static readonly Color _categoryOff = UiTheme.Mute.Darkened(0.15f);
    private static readonly Color _categoryOn = UiTheme.Ink;
    private static readonly Color _acceptsAll = UiTheme.Good;
    private static readonly Color _acceptsSome = UiTheme.Warn;

    private readonly List<CheckBox> _categoryButtons = [];
    private readonly List<ItemRow> _itemRows = [];
    private readonly List<Control> _groupHeaders = [];
    private GridContainer _totals = null!;
    private VBoxContainer _storageList = null!;
    private Label _storageHeader = null!;
    private Label _noStorages = null!;
    private Label _filterTitle = null!;
    private HFlowContainer _filterRow = null!;
    private Label _accepts = null!;
    private int _acceptsMask = Unset;
    private Label _food = null!;
    private StockLimitList _gather = null!;
    private Button _deposit = null!;
    private string _foodShown = string.Empty;
    private bool _languageDirty = true;
    private EntityId _pendingStorage = EntityId.None;
    private int _pendingMask;
    private ulong _pendingUntil;

    /// <summary>The storage whose filter is shown, or none.</summary>
    public EntityId Selected { get; private set; }

    /// <summary>Number of storages listed (for the smoke test).</summary>
    public int ShownStorages { get; private set; }

    /// <summary>Item rows in the stock table: one per catalog item (for the smoke test).</summary>
    public int ShownItems => _itemRows.Count;

    /// <summary>The "give the backpack" button.</summary>
    public Button DepositButton => _deposit;

    /// <summary>The category check boxes in <see cref="ItemCategories.All"/> order.</summary>
    public IReadOnlyList<CheckBox> CategoryButtons => _categoryButtons;

    /// <summary>The "accepts: …" line under the category check boxes.</summary>
    public string AcceptsText => _accepts.Text;

    /// <summary>The stock limits "hold N" (wave 1b; the gathering toggles of P-77 before).</summary>
    public StockLimitList LimitList => _gather;

    /// <summary>The food line.</summary>
    public string FoodText => _food.Text;

    protected override string TitleKey => "ui.storage.title";

    protected override Key ToggleKey => Key.K;

    protected override Vector2 WindowSize => new(1240, 760);

    /// <summary>Chooses the storage whose filter is shown.</summary>
    public void Select(EntityId storage)
    {
        Selected = storage;
        if (IsOpen)
        {
            Refresh();
        }
    }

    /// <summary>The row of a listed storage, or null.</summary>
    public Button? ButtonOf(EntityId storage)
    {
        for (int i = 0; i < ShownStorages; i++)
        {
            if (_storageRows[i].Entity == storage)
            {
                return _storageRows[i].Button;
            }
        }

        return null;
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

    protected override void BuildContent(VBoxContainer window)
    {
        // Two columns: the stock table on the left, the storages and the chosen one's filter on the right.
        var columns = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        columns.AddThemeConstantOverride("separation", UiTheme.SpaceL);
        window.AddChild(columns);
        var left = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        columns.AddChild(left);
        columns.AddChild(new VSeparator());
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        columns.AddChild(column);

        left.AddChild(UiTheme.Label("ui.storage.totals", UiTheme.Muted));
        var totalsScroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _totals = new GridContainer { Columns = 4 };
        _totals.AddThemeConstantOverride("h_separation", 12);
        _totals.AddThemeConstantOverride("v_separation", 2);
        AddCell(_totals, "ui.storage.col.item", ItemNameWidth, HorizontalAlignment.Left);
        AddCell(_totals, "ui.storage.col.backpack", NumberWidth, HorizontalAlignment.Right);
        AddCell(_totals, "ui.storage.col.storages", NumberWidth, HorizontalAlignment.Right);
        AddCell(_totals, "ui.storage.col.trend", NumberWidth, HorizontalAlignment.Right);
        totalsScroll.AddChild(_totals);
        left.AddChild(totalsScroll);

        _storageHeader = UiTheme.Label("ui.storage.list", UiTheme.Muted);
        column.AddChild(_storageHeader);
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _storageList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _storageList.AddThemeConstantOverride("separation", 2);
        scroll.AddChild(_storageList);
        column.AddChild(scroll);
        _noStorages = UiKit.Label("ui.storage.none");
        column.AddChild(_noStorages);

        _filterTitle = UiTheme.Label("ui.storage.filter", UiTheme.Muted);
        column.AddChild(_filterTitle);
        _filterRow = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore };
        _filterRow.AddThemeConstantOverride("h_separation", 8);
        for (int i = 0; i < ItemCategories.All.Count; i++)
        {
            int bit = ItemCategories.BitOf(ItemCategories.All[i]);
            var button = new CheckBox
            {
                Text = "ui.storage.category." + ItemCategories.All[i],
                CustomMinimumSize = new Vector2(150, 40),
                FocusMode = Control.FocusModeEnum.None,
                TooltipText = "ui.storage.filter.tooltip",
            };

            // Unchecked (category off) labels are muted, checked ones bright, so an excluded category stands out.
            button.AddThemeColorOverride("font_color", _categoryOff);
            button.AddThemeColorOverride("font_hover_color", _categoryOff);
            button.AddThemeColorOverride("font_pressed_color", _categoryOn);
            button.AddThemeColorOverride("font_hover_pressed_color", _categoryOn);
            button.Pressed += () => OnCategoryPressed(bit);
            button.Visible = !IsTreasuryCategory(ItemCategories.All[i]);
            _categoryButtons.Add(button);
            _filterRow.AddChild(button);
        }

        column.AddChild(_filterRow);
        _accepts = UiKit.Label(string.Empty, 16);
        _accepts.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_accepts);
        _deposit = UiKit.Button("ui.storage.deposit", OnDepositPressed);
        _deposit.TooltipText = "ui.storage.deposit.tooltip";
        column.AddChild(_deposit);
        _food = UiKit.Label(string.Empty, 18);
        _food.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_food);
        column.AddChild(new HSeparator());
        _gather = StockLimitList.Create(() => Host);
        column.AddChild(_gather);
    }

    protected override void OnBound()
    {
        foreach (ItemRow row in _itemRows)
        {
            row.Name.QueueFree();
            row.Backpack.QueueFree();
            row.Storages.QueueFree();
            row.Trend.QueueFree();
        }

        _itemRows.Clear();
        foreach (Control header in _groupHeaders)
        {
            header.QueueFree();
        }

        _groupHeaders.Clear();
        foreach (StorageRow row in _storageRows)
        {
            row.Button.QueueFree();
        }

        _storageRows.Clear();
        ShownStorages = 0;
        Selected = EntityId.None;
        _acceptsMask = Unset;
        _languageDirty = true;
    }

    protected override void Update(SimulationHost host)
    {
        CoreSimulation sim = host.Simulation;
        if (sim.World is not { } world)
        {
            return;
        }

        UpdateTotals(sim, world);
        UpdateStorages(sim, world);
        UpdateFilter(sim, world);
        UpdateFood(sim);
        _gather.Update(sim);
        _languageDirty = false;
    }

    private void UpdateTotals(CoreSimulation sim, GameWorld world)
    {
        ContentCatalog content = sim.Content;
        if (_itemRows.Count == 0)
        {
            BuildItemRows(content);
        }

        EntityId hero = world.HeroEntity;
        Inventory backpack = default;
        bool hasBackpack = hero != EntityId.None && world.Inventories.TryGet(hero, out backpack);
        foreach (ItemRow row in _itemRows)
        {
            // The gold is in the treasury (wave 1b): its row shows the treasury in the storages' column.
            bool gold = Treasury.IsGold(content, row.Item);
            int inBackpack = hasBackpack && !gold ? backpack.Count(row.Item) : 0;
            int inStorages = gold ? Treasury.GoldOf(sim) : Construction.CountAvailable(sim, row.Item) - inBackpack;
            ItemTrend trend = ResourceOverview.TrendOf(sim, row.Item);
            row.Set(inBackpack, inStorages, trend.Known ? ResourceBar.Signed(trend.NetPerDay) : "\u2026");
            if (_languageDirty)
            {
                row.Name.Text = Tr(row.NameKey);
            }
        }
    }

    // Every item of the catalog, grouped as in the top bar (group order, content order inside a group), each group under its
    // name; the group header is an accent row with empty cells.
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
        int shownGroup = -1;
        foreach ((int group, _, ItemDef item, DefId id) in ordered)
        {
            if (group != shownGroup)
            {
                shownGroup = group;
                string key = "ui.res.group." + (group < ItemUiGroups.All.Count ? ItemUiGroups.All[group] : ItemUiGroups.Other);
                Label header = UiKit.Label(key, 16); // the key is translated by the label itself
                header.AddThemeColorOverride("font_color", UiTheme.AccentLight);
                _totals.AddChild(header);
                _groupHeaders.Add(header);
                for (int cell = 1; cell < _totals.Columns; cell++)
                {
                    var empty = new Control { MouseFilter = MouseFilterEnum.Ignore };
                    _totals.AddChild(empty);
                    _groupHeaders.Add(empty);
                }
            }

            var row = new ItemRow(id, Treasury.IsGold(content, id) ? "ui.storage.treasury" : item.EffectiveNameKey);
            _totals.AddChild(row.Name);
            _totals.AddChild(row.Backpack);
            _totals.AddChild(row.Storages);
            _totals.AddChild(row.Trend);
            _itemRows.Add(row);
        }
    }

    private void UpdateStorages(CoreSimulation sim, GameWorld world)
    {
        ContentCatalog content = sim.Content;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        int shown = 0;
        bool selectedFound = false;
        for (int i = 0; i < owners.Length; i++)
        {
            BuildingDef def = Construction.DefOf(content, buildings[i]);
            if (!Construction.IsStorage(def) || buildings[i].Settlement != Building.PlayerSettlement || !world.Inventories.Has(owners[i]))
            {
                continue;
            }

            if (shown == _storageRows.Count)
            {
                var row = new StorageRow(this);
                _storageRows.Add(row);
                _storageList.AddChild(row.Button);
            }

            StorageRow storageRow = _storageRows[shown];
            storageRow.Button.Visible = true;
            int used = world.Inventories.Get(owners[i]).UsedStacks;
            int capacity = Construction.LevelOf(content, buildings[i]).Storage;
            storageRow.Set(this, owners[i], def.Id, buildings[i].Level, used, capacity, buildings[i].State, _languageDirty);
            selectedFound |= owners[i] == Selected;
            shown++;
        }

        for (int i = shown; i < _storageRows.Count; i++)
        {
            _storageRows[i].Button.Visible = false;
        }

        ShownStorages = shown;
        if (!selectedFound)
        {
            Selected = shown > 0 ? _storageRows[0].Entity : EntityId.None;
        }

        for (int i = 0; i < shown; i++)
        {
            _storageRows[i].Button.SetPressedNoSignal(_storageRows[i].Entity == Selected);
        }

        _noStorages.Visible = shown == 0;
    }

    private void UpdateFilter(CoreSimulation sim, GameWorld world)
    {
        bool any = Selected != EntityId.None;
        _filterTitle.Visible = any;
        _filterRow.Visible = any;
        _accepts.Visible = any;
        _deposit.Visible = any;
        if (!any)
        {
            return;
        }

        int mask = EffectiveMask(world, Selected);
        for (int i = 0; i < _categoryButtons.Count; i++)
        {
            _categoryButtons[i].SetPressedNoSignal((mask & ItemCategories.BitOf(ItemCategories.All[i])) != 0);
        }

        if (mask != _acceptsMask || _languageDirty)
        {
            _acceptsMask = mask;
            _accepts.Text = FormatAccepts(this, mask);
            _accepts.AddThemeColorOverride("font_color", (mask & ItemCategories.AllMask) == ItemCategories.AllMask ? _acceptsAll : _acceptsSome);
        }
    }

    private void UpdateFood(CoreSimulation sim)
    {
        long days = FoodSupply.DaysLeft(sim);
        string text = days < 0
            ? Tr("ui.storage.food_none")
            : BuildingText.Format(this, "ui.storage.food", days, FoodSupply.Stored(sim), FoodSupply.DailyNeed(sim));
        if (!string.Equals(text, _foodShown, StringComparison.Ordinal))
        {
            _foodShown = text;
            _food.Text = text;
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

    private static void AddCell(GridContainer grid, string key, int width, HorizontalAlignment align)
    {
        Label label = UiKit.Label(key, 16, align);
        label.CustomMinimumSize = new Vector2(width, 0);
        grid.AddChild(label);
    }

    private sealed class ItemRow
    {
        private int _backpack = Unset;
        private int _storages = Unset;
        private string _trend = string.Empty;

        public ItemRow(DefId item, string nameKey)
        {
            Item = item;
            NameKey = nameKey;
            Name = new Label { Text = nameKey, CustomMinimumSize = new Vector2(ItemNameWidth, 0) };
            Backpack = new Label { HorizontalAlignment = HorizontalAlignment.Right, CustomMinimumSize = new Vector2(NumberWidth, 0) };
            Storages = new Label { HorizontalAlignment = HorizontalAlignment.Right, CustomMinimumSize = new Vector2(NumberWidth, 0) };
            Trend = new Label { HorizontalAlignment = HorizontalAlignment.Right, CustomMinimumSize = new Vector2(NumberWidth, 0), TooltipText = "ui.res.trend.note", MouseFilter = Control.MouseFilterEnum.Stop };
        }

        public DefId Item { get; }

        public string NameKey { get; }

        public Label Name { get; }

        public Label Backpack { get; }

        public Label Storages { get; }

        public Label Trend { get; }

        public void Set(int backpack, int storages, string trend)
        {
            if (!string.Equals(trend, _trend, StringComparison.Ordinal))
            {
                _trend = trend;
                Trend.Text = trend;
            }

            if (backpack != _backpack)
            {
                _backpack = backpack;
                Backpack.Text = backpack.ToString(CultureInfo.InvariantCulture);
            }

            if (storages != _storages)
            {
                _storages = storages;
                Storages.Text = storages.ToString(CultureInfo.InvariantCulture);
            }
        }
    }

    private sealed class StorageRow
    {
        private int _level = Unset;
        private int _used = Unset;
        private int _capacity = Unset;
        private int _state = Unset;
        private EntityId _entity = EntityId.None;

        public StorageRow(StorageWindow window)
        {
            Button = new Button
            {
                ToggleMode = true,
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new Vector2(0, 36),
                FocusMode = Control.FocusModeEnum.None,
            };
            Button.Pressed += () => window.Select(Entity);
        }

        public Button Button { get; }

        public EntityId Entity { get; private set; }

        public void Set(StorageWindow window, EntityId entity, string defId, int level, int used, int capacity, BuildingState state, bool languageDirty)
        {
            Entity = entity;
            if (!languageDirty && entity == _entity && level == _level && used == _used && capacity == _capacity && (int)state == _state)
            {
                return;
            }

            _entity = entity;
            _level = level;
            _used = used;
            _capacity = capacity;
            _state = (int)state;
            Button.Text = BuildingText.Format(window, "ui.storage.row", window.Tr(BuildingText.NameKey(defId)), level, used, capacity, window.Tr(BuildingText.StateKey(state)));
        }
    }
}
