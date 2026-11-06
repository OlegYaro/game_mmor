using System.Globalization;
using System.Text;
using Core.Content;
using Core.Economy;
using Core.Sim;
using Game.Goals;
using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The resource strip in the middle of the <see cref="TopBar"/> (FR-UI-01, iteration 2 В7, 04_ui_design.md §B4): seven chips — food
/// (days it lasts), wood, stone, metal, weapons, gold and residents («30 жит. · мест: 34», amber with the count of the homeless in
/// the tooltip when there are more residents than houses, the next wanderer and the chance in the tooltip) — and «Склады [bar] 9/20»,
/// the storage fill in stacks (UI-006: amber from 80 %, red when full, a toast when a line is crossed). Each is an icon
/// (<see cref="ResourceIcon"/>), one number in strong type and a trend of arrow and «+40» in small type (<see cref="TrendMark"/>;
/// arrows only when the strip is too narrow, <see cref="TrendsCompact"/>). The number of slots never depends on the number of items: an item
/// is listed in its group's tooltip (<see cref="ItemDef.UiGroup"/>) and in the storage window. A slot that runs low or is
/// empty gets a coloured border and a "!" badge (thresholds in <c>data/balance/economy.json</c>); a group the settlement never
/// had in this session is drawn faded and does not warn. The slots sit in a flow container that wraps instead of growing, so
/// the strip never reaches into its neighbours. Everything shown comes from <see cref="ResourceOverview"/>; a click on a slot
/// opens the storage window (residents: the residents window). Refreshed a few times per second; texts change only when
/// their numbers or the language did.
/// </summary>
public partial class ResourceBar : PanelContainer
{
    /// <summary>Id of the residents slot (the other slots are <see cref="ItemUiGroups.All"/>).</summary>
    public const string ResidentsSlot = "residents";

    /// <summary>Id of the storage fill slot (wave 1a, UI-006): stacks in use of the main storages.</summary>
    public const string StorageSlot = "storage";

    private const int FramesPerRefresh = 6;
    private const string Minus = "−";

    private readonly StringBuilder _text = new();
    private readonly List<Slot> _slots = [];
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private SimulationHost? _host;
    private Simulation? _shownSim;
    private HFlowContainer _row = null!;
    private int _frame;
    private bool _languageDirty = true;
    private StorageAlerts? _alerts;

    /// <summary>A slot of a stock group was clicked (open the storage window).</summary>
    public event Action? StorageRequested;

    /// <summary>
    /// A slot of an item group was clicked: its id (<see cref="ItemUiGroups.All"/>), so the storage window can open on that group
    /// (raised together with <see cref="StorageRequested"/>; the storage fill slot raises only that one).
    /// </summary>
    public event Action<string>? GroupRequested;

    /// <summary>The residents slot was clicked (open the residents window).</summary>
    public event Action? ResidentsRequested;

    /// <summary>The text currently shown, every slot "id value" in one line (for the smoke test).</summary>
    public string ShownText { get; private set; } = string.Empty;

    /// <summary>The overview the slots show now (null before the first refresh).</summary>
    public ResourceOverview? Shown { get; private set; }

    /// <summary>Storage toasts shown so far (smoke tests).</summary>
    public int StorageToasts { get; private set; }

    /// <summary>The storage fill the slot shows now (null before the first refresh).</summary>
    public StorageFill? ShownFill { get; private set; }

    /// <summary>Number of slots (always eight: the seven groups and residents, and the storage fill since wave 1a).</summary>
    public int SlotCount => _slots.Count;

    /// <summary>The slot controls, left to right (the smoke test measures them).</summary>
    public IEnumerable<Control> SlotControls => _slots.Select(s => (Control)s.Root);

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ThemeTypeVariation = UiTheme.ResourcePanel;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ShrinkBegin;
        _row = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = FlowContainer.AlignmentMode.Center };
        AddChild(_row);
        foreach (string group in ItemUiGroups.All)
        {
            AddSlot(group);
        }

        AddSlot(ResidentsSlot);
        AddSlot(StorageSlot);
    }

    /// <summary>Connects the bar to the host; it follows simulation swaps (load) by itself.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        _shownSim = null;
        _languageDirty = true;
        _alerts ??= Game.Ui.GoalsConfig.Shared is { } goals ? new StorageAlerts(goals.Alerts) : null;
    }

    /// <summary>Recomputes the numbers now instead of waiting for the next refresh frame.</summary>
    public void RefreshNow()
    {
        _frame = FramesPerRefresh - 1;
        _Process(0);
    }

    /// <summary>The number shown in slot <paramref name="slot"/>, as text.</summary>
    public string ValueText(string slot) => Find(slot)?.Value.Text ?? string.Empty;

    /// <summary>The tooltip of slot <paramref name="slot"/>.</summary>
    public string TooltipOf(string slot) => Find(slot)?.Root.TooltipText ?? string.Empty;

    /// <summary>The warning shown on slot <paramref name="slot"/>.</summary>
    public StockLevel LevelOf(string slot) => Find(slot)?.Icon.Level ?? StockLevel.Normal;

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged)
        {
            _languageDirty = true;
        }
    }

    public override void _Process(double delta)
    {
        if (_host is not { IsRunning: true } || ++_frame % FramesPerRefresh != 0)
        {
            return;
        }

        Simulation sim = _host.Simulation;
        if (sim.World is null)
        {
            return;
        }

        if (!ReferenceEquals(sim, _shownSim))
        {
            // A new game or a load: what the settlement "had" starts again, like the trend.
            _shownSim = sim;
            _seen.Clear();
            _languageDirty = true;
            _alerts?.Reset();
        }

        ResourceOverview overview = ResourceOverview.Capture(sim);
        _balance = DailyBalance.Of(sim);
        Shown = overview;
        StorageFill fill = StorageFill.Capture(sim);
        ShownFill = fill;
        bool language = _languageDirty;
        _languageDirty = false;
        _text.Clear();
        foreach (Slot slot in _slots)
        {
            if (slot.Id == ResidentsSlot)
            {
                ShowResidents(slot, overview.Residents, sim, language);
            }
            else if (slot.Id == StorageSlot)
            {
                ShowStorage(slot, fill, sim, language);
            }
            else if (overview.Group(slot.Id) is { } group)
            {
                ShowGroup(slot, group, overview, sim.Content, language);
            }

            if (_text.Length > 0)
            {
                _text.Append("   ");
            }

            _text.Append(slot.Id).Append(' ').Append(slot.Value.Text);
        }

        ShownText = _text.ToString();
        FitTrends();
        AlertStorage(fill);
    }

    // Wave 1a (UI-007): a toast when the fill crosses the warning or the full line — by the event, not once a day per item.
    private void AlertStorage(StorageFill fill)
    {
        if (_alerts is null || _host is null)
        {
            return;
        }

        StorageAlert alert = _alerts.Observe(fill, Time.GetTicksMsec() / 1000.0);
        if (alert == StorageAlert.None)
        {
            return;
        }

        StorageToasts++;
        _host.ShowToast(BuildingText.Format(this, alert == StorageAlert.Full ? "ui.res.storage.toast_full" : "ui.res.storage.toast_almost", fill.Used, fill.Capacity));
        Game.Sound.UiSounds.Play(Game.Sound.AudioEventKeys.StorageWarning);
    }

    // Wave 1a (UI-006): stacks in use of the main storages, amber from the warning share, red when full; the tooltip says what a
    // stack is, each storage's fill and what to do.
    private void ShowStorage(Slot slot, StorageFill fill, Simulation sim, bool language)
    {
        StockLevel level = _alerts?.LevelOf(fill) ?? StockLevel.Normal;
        string value = fill.Capacity == 0 ? "—" : string.Create(CultureInfo.InvariantCulture, $"{fill.Used}/{fill.Capacity}");
        string key = string.Create(CultureInfo.InvariantCulture, $"{value}|{(int)level}|{fill.Storages.Count}|{fill.FullStorages}");
        if (!slot.Changed(key, language))
        {
            return;
        }

        var tip = new StringBuilder();
        tip.Append(Tr("ui.res.group.storage")).Append('\n');
        if (fill.Capacity == 0)
        {
            tip.Append(Tr("ui.res.storage.none"));
        }
        else
        {
            tip.Append(BuildingText.Format(this, "ui.res.storage.total", fill.Used, fill.Capacity, fill.Permille / 10));
            int n = 0;
            foreach (StorageStacks storage in fill.Storages)
            {
                tip.Append('\n').Append(BuildingText.Format(this, "ui.res.storage.one", ++n, storage.Used, storage.Capacity));
            }

            if (level != StockLevel.Normal)
            {
                tip.Append('\n').Append(Tr(level == StockLevel.None ? "ui.res.storage.full" : "ui.res.storage.almost"));
            }
        }

        tip.Append("\n\n").Append(Tr("ui.res.storage.rule")).Append('\n').Append(Tr("ui.res.click_storage"));
        slot.Value.Text = value;
        slot.Root.TooltipText = tip.ToString();
        slot.Icon.Level = level;
        slot.Icon.Faded = fill.Capacity == 0;
        if (slot.Fill is { } bar)
        {
            bar.Set(fill.Used, fill.Capacity);
            bar.Kind = fill.Capacity == 0 ? BarKind.Neutral : level switch
            {
                StockLevel.None => BarKind.Bad,
                StockLevel.Low => BarKind.Warn,
                _ => BarKind.Good,
            };
        }

        ApplyLevel(slot, level);
    }

    // The frame says the level (amber, red), and the icon carries the «!»: the number itself stays in the one strong type.
    private static void ApplyLevel(Slot slot, StockLevel level)
    {
        slot.Root.ThemeTypeVariation = level switch
        {
            StockLevel.None => UiTheme.ResourceSlotNone,
            StockLevel.Low => UiTheme.ResourceSlotLow,
            _ => UiTheme.ResourceSlot,
        };
    }

    private void AddSlot(string id)
    {
        var slot = new Slot(id);
        slot.Root.GuiInput += e => OnSlotInput(id, e);
        _slots.Add(slot);
        _row.AddChild(slot.Root);
    }

    /// <summary>
    /// True while the trends are only arrows: the strip is too narrow for the numbers (they are in the tooltips), checked every refresh.
    /// The strip goes back to numbers once it is wide enough for them again.
    /// </summary>
    public bool TrendsCompact { get; private set; }

    // Numbers first; when the slots wrap to a second row the trends shrink to arrows, and come back when the full width fits again.
    private void FitTrends()
    {
        if (_row.Size.X <= 0)
        {
            return;
        }

        // The width every slot needs side by side with its numbers (what the numbers add is counted while they are hidden).
        float need = _slots.Sum(s => s.Root.GetCombinedMinimumSize().X + (TrendsCompact ? s.Trend.NumberWidth : 0))
            + ((_slots.Count - 1) * _row.GetThemeConstant("h_separation"));
        if (!TrendsCompact && need > _row.Size.X)
        {
            SetTrendsCompact(true);
        }
        else if (TrendsCompact && _row.Size.X >= need + UiTheme.SpaceL)
        {
            SetTrendsCompact(false);
        }
    }

    private void SetTrendsCompact(bool compact)
    {
        TrendsCompact = compact;
        foreach (Slot slot in _slots)
        {
            slot.Trend.Compact = compact;
        }
    }

    private Slot? Find(string id) => _slots.FirstOrDefault(s => s.Id == id);

    // Wave 3: the day's gold and food balance of this refresh (the money and food tooltips name it).
    private DailyBalance? _balance;

    private void OnSlotInput(string id, InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            if (id == ResidentsSlot)
            {
                ResidentsRequested?.Invoke();
            }
            else
            {
                // A click on a group opens the storage on that group (the storage fill slot: the storage as it is).
                StorageRequested?.Invoke();
                if (id != StorageSlot)
                {
                    GroupRequested?.Invoke(id);
                }
            }

            AcceptEvent();
        }
    }

    // Wave 1a (ONB-003): the slot also says when the next wanderer comes and why (the chance term by term), and warns amber when
    // nobody can come for want of a free place.
    private void ShowResidents(Slot slot, ResidentCounts residents, Simulation sim, bool language)
    {
        StateLine arrival = SettlementText.Arrival(this, sim);

        // «30 жит. · мест: 34»; more residents than places is the warning, and the tooltip names how many have no house.
        int homeless = Math.Max(0, residents.Count - (residents.Places - residents.FreePlaces));
        StockLevel level = arrival.Warn || homeless > 0 ? StockLevel.Low : StockLevel.Normal;
        string value = BuildingText.Format(this, "ui.res.people_short", residents.Count, residents.Places);
        string key = string.Create(CultureInfo.InvariantCulture, $"{value}|{residents.FreePlaces}|{residents.Idle}|{homeless}|{arrival.Text}|{arrival.Tooltip}");
        if (!slot.Changed(key, language))
        {
            return;
        }

        slot.Value.Text = value;
        slot.Root.TooltipText = Tr("ui.res.group.residents") + "\n"
            + BuildingText.Format(this, "ui.res.people", residents.Count, residents.Places, residents.FreePlaces, residents.Idle)
            + (homeless > 0 ? "\n" + BuildingText.Format(this, "ui.res.homeless", homeless) : string.Empty) + "\n\n"
            + arrival.Text + "\n" + arrival.Tooltip + "\n\n"
            + Tr("ui.res.click_residents");
        slot.Icon.Level = level;
        ApplyLevel(slot, level);
    }

    private void ShowGroup(Slot slot, ResourceGroup group, ResourceOverview overview, ContentCatalog content, bool language)
    {
        bool food = group.Id == ItemUiGroups.Food;
        if (!food && group.Value > 0)
        {
            _seen.Add(group.Id);
        }

        // Food warns as soon as somebody eats; a stock group only after the settlement had some of it.
        bool warn = food || _seen.Contains(group.Id);
        StockLevel level = warn ? group.Level : StockLevel.Normal;
        string value = food ? (group.Value < 0 ? "—" : BuildingText.Format(this, "ui.res.food_days", group.Value)) : Compact(group.Value);
        string tooltip = Tooltip(group, overview, content, level);
        if (!slot.Changed(value + "|" + tooltip + "|" + (int)level + "|" + warn, language))
        {
            return;
        }

        slot.Value.Text = value;
        slot.Root.TooltipText = tooltip;
        slot.Icon.Level = level;
        slot.Icon.Faded = !warn && group.Value == 0;
        slot.Trend.Set(group.Trend.NetPerDay, group.Trend.Known && !group.Trend.Idle);
        ApplyLevel(slot, level);
    }

    // The slot's tooltip: the headline, the warning in words, the trend (per day, spending apart), then every item of the group.
    private string Tooltip(ResourceGroup group, ResourceOverview overview, ContentCatalog content, StockLevel level)
    {
        var tip = new StringBuilder();
        bool food = group.Id == ItemUiGroups.Food;
        EconomyBalanceDef balance = content.Economy;
        if (food)
        {
            tip.Append(group.Value < 0
                ? BuildingText.Format(this, "ui.res.tip.food_nobody", overview.FoodStored)
                : BuildingText.Format(this, "ui.res.tip.food", group.Value, overview.FoodStored, overview.FoodNeed));
        }
        else
        {
            tip.Append(BuildingText.Format(this, "ui.res.tip.title", Tr("ui.res.group." + group.Id), group.Value));
        }

        if (level == StockLevel.Low)
        {
            tip.Append('\n').Append(food
                ? BuildingText.Format(this, "ui.res.low_food", balance.LowFoodDays)
                : BuildingText.Format(this, "ui.res.low", group.DaysToEmpty));
        }
        else if (level == StockLevel.None)
        {
            tip.Append('\n').Append(Tr(food ? "ui.res.none_food" : "ui.res.none"));
        }

        AppendTrend(tip, group.Trend, level == StockLevel.Normal ? group.DaysToEmpty : -1);
        if (group.Id == ItemUiGroups.Money)
        {
            // Wave 3 (К8, К13): the day's balance: tax in, wages and feasts out (trade and building come on top: the trend above).
            DailyBalance day = _balance ?? new DailyBalance(overview.TaxPerDay, 0, 0, 0, 0, 0, 0, -1);
            tip.Append('\n').Append(BuildingText.Format(this, "ui.res.tax", day.Tax));
            if (day.Places > 0)
            {
                tip.Append('\n').Append(BuildingText.Format(this, "ui.res.places", day.Places)); // wave 4: the places of power
            }

            if (day.Wages > 0)
            {
                tip.Append('\n').Append(BuildingText.Format(this, "ui.res.wages", day.Wages, day.Soldiers));

                // Wave 3 (К8, P-78): unpaid soldiers grumble; a few days ahead the tooltip says when they will.
                int unpaidIn = _host?.Simulation is { } now ? ArmyMorale.DaysUntilUnpaid(now) : -1;
                if (unpaidIn == 0)
                {
                    tip.Append('\n').Append(Tr("ui.res.grumbling"));
                }
                else if (unpaidIn > 0)
                {
                    tip.Append('\n').Append(BuildingText.Format(this, "ui.res.wages_for", unpaidIn));
                }
            }

            if (day.FeastsPerWeek > 0)
            {
                tip.Append('\n').Append(BuildingText.Format(this, "ui.res.feasts", day.FeastsPerWeek));
            }

            tip.Append('\n').Append(BuildingText.Format(this, "ui.res.balance", Signed(day.Net)));
        }

        if (food && _balance is { } fed)
        {
            // Wave 3: what the fields give, what the army eats on top, and the winter ahead.
            tip.Append('\n').Append(BuildingText.Format(this, "ui.res.harvest", fed.Harvest));
            if (fed.ArmyFood > 0)
            {
                tip.Append('\n').Append(BuildingText.Format(this, "ui.res.army_food", fed.ArmyFood, fed.Soldiers));
            }

            if (fed.DaysToWinter >= 0)
            {
                tip.Append('\n').Append(fed.DaysToWinter == 0 ? Tr("ui.res.winter_now") : BuildingText.Format(this, "ui.res.winter_in", fed.DaysToWinter));
            }
        }

        tip.Append("\n—");
        foreach (ItemStock item in group.Items)
        {
            string name = Tr(content.Get<ItemDef>(item.Item).EffectiveNameKey);
            tip.Append('\n').Append(item.Storages == 0 && item.Backpack > 0
                ? BuildingText.Format(this, "ui.res.tip.item_backpack", name, item.Total)
                : BuildingText.Format(this, "ui.res.tip.item", name, item.Total, item.Storages, item.Backpack));
            if (item.Trend.Known && !item.Trend.Idle)
            {
                tip.Append(" · ").Append(BuildingText.Format(this, "ui.res.tip.item_trend", Signed(item.Trend.NetPerDay)));
            }

            if (item.DetailOnly)
            {
                tip.Append(' ').Append(Tr("ui.res.tip.detail_only"));
            }
        }

        tip.Append("\n\n").Append(Tr("ui.res.trend.note")).Append('\n').Append(Tr("ui.res.click_storage"));
        return tip.ToString();
    }

    private void AppendTrend(StringBuilder tip, ItemTrend trend, long daysToEmpty)
    {
        tip.Append('\n');
        if (!trend.Known)
        {
            tip.Append(Tr("ui.res.trend.wait"));
            return;
        }

        if (trend.Idle)
        {
            tip.Append(Tr("ui.res.trend.idle"));
        }
        else
        {
            tip.Append(BuildingText.Format(this, "ui.res.trend.line", trend.Days, trend.InPerDay, trend.OutPerDay, Signed(trend.NetPerDay)));
        }

        if (daysToEmpty >= 0)
        {
            tip.Append('\n').Append(BuildingText.Format(this, "ui.res.trend.empty", daysToEmpty));
        }

        if (trend.SpentPerDay > 0)
        {
            tip.Append('\n').Append(BuildingText.Format(this, "ui.res.trend.spent", trend.SpentPerDay));
        }
    }

    /// <summary>"+12", "−3" or "0".</summary>
    public static string Signed(long value) => value > 0
        ? "+" + value.ToString(CultureInfo.InvariantCulture)
        : value < 0 ? Minus + (-value).ToString(CultureInfo.InvariantCulture) : "0";

    // Five digits as they are, then thousands and millions (the exact number is in the tooltip).
    private string Compact(long value) => value switch
    {
        < 100_000 => value.ToString(CultureInfo.InvariantCulture),
        < 100_000_000 => BuildingText.Format(this, "ui.res.thousands", value / 1000),
        _ => BuildingText.Format(this, "ui.res.millions", value / 1_000_000),
    };

    private sealed class Slot
    {
        private string _key = string.Empty;

        internal Slot(string id)
        {
            Id = id;
            Root = new PanelContainer
            {
                Name = id,
                MouseFilter = MouseFilterEnum.Stop,
                ThemeTypeVariation = UiTheme.ResourceSlot,
                CustomMinimumSize = new Vector2(UiTheme.SlotMinWidth, UiTheme.SlotHeight),
                MouseDefaultCursorShape = CursorShape.PointingHand,
            };
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center, ThemeTypeVariation = UiTheme.TightRow };
            Root.AddChild(row);
            Icon = new ResourceIcon(id);
            row.AddChild(Icon);
            if (id == StorageSlot)
            {
                // «Склады [бар] 9/20»: the caption, the fill and the stacks.
                Label caption = UiTheme.Label("ui.res.group.storage", UiTheme.Muted);
                caption.Name = "Caption";
                caption.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                row.AddChild(caption);
                Fill = new Bar("Fill");
                row.AddChild(Fill);
            }

            Value = UiTheme.Label(string.Empty, UiTheme.Strong);
            Value.VerticalAlignment = VerticalAlignment.Center;
            Value.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            row.AddChild(Value);
            Trend = new TrendMark();
            row.AddChild(Trend);
        }

        internal string Id { get; }

        internal PanelContainer Root { get; }

        internal ResourceIcon Icon { get; }

        internal Label Value { get; }

        internal TrendMark Trend { get; }

        // The fill bar of the storage slot; null for the others.
        internal Bar? Fill { get; }

        // True (and remembers the key) when the shown values or the language changed.
        internal bool Changed(string key, bool language)
        {
            if (!language && string.Equals(key, _key, StringComparison.Ordinal))
            {
                return false;
            }

            _key = key;
            return true;
        }
    }
}
