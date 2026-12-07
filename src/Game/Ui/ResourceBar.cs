using System.Globalization;
using System.Text;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Sim;
using Game.Advice;
using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The resources of the <see cref="TopBar"/> (FR-UI-01; UI v2 wave 3, FINAL-SPEC §5.1, mockups 01 and 05): one row of
/// <see cref="ResourceSlot"/>s — food («412 +18 · 9 дн.»: the food units in store, the day's change, the days it lasts), wood, stone,
/// metal, weapons, gold — a divider, then residents («30/28 2 без дома») and the storages («49/60», a mini bar, «82 %»; UI-006:
/// amber from 80 %, red when full, a toast when a line is crossed). A slot that runs low or is empty gets the amber diamond (thresholds
/// in <c>data/balance/economy.json</c>); a group the settlement never had in this session is drawn faded and does not warn. On a
/// narrow bar the changes and extras hide (<see cref="TrendsCompact"/>); they are on the slot's card. The pointer on a slot opens its
/// card (<see cref="CardOf"/>: the week's line, «Запас / Приход / Расход»), a click opens the storage on that group (residents:
/// their window). While a price is under the pointer anywhere (<see cref="CostHighlight"/>) the slots of its groups say «✓ 25» or
/// «✕ 8 из 15». Everything shown comes from <see cref="ResourceOverview"/>, <see cref="StorageFill"/> and the economy trend; the
/// week's values are sampled here once a game day (presentation only, like the trend: a load starts the week again). Refreshed a
/// few times per second; texts change only when their numbers or the language did.
/// </summary>
public partial class ResourceBar : HBoxContainer
{
    /// <summary>Id of the residents slot (the other slots are <see cref="ItemUiGroups.All"/>).</summary>
    public const string ResidentsSlot = "residents";

    /// <summary>Id of the storage fill slot (wave 1a, UI-006): stacks in use of the main storages.</summary>
    public const string StorageSlot = "storage";

    /// <summary>Id of the prosperity slot (step 3a, wave 3а.3, A1-09): «Достаток 412», its parts and what lifts it on the card.</summary>
    public const string ProsperitySlot = "prosperity";

    /// <summary>Days the card's line looks back.</summary>
    public const int WeekDays = 7;

    private const int FramesPerRefresh = 6;
    private const string Minus = "−";

    private readonly StringBuilder _text = new();
    private readonly List<ResourceSlot> _slots = [];
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _keys = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<long>> _week = new(StringComparer.Ordinal);
    private SimulationHost? _host;
    private Simulation? _shownSim;
    private int _frame;
    private bool _languageDirty = true;
    private bool _needDirty = true;
    private long _sampledDay = -1;
    private long _firstDay;
    private StorageAlerts? _alerts;
    private DailyBalance? _balance;

    /// <summary>A slot of a stock group was clicked (open the storage window).</summary>
    public event Action? StorageRequested;

    /// <summary>
    /// A slot of an item group was clicked: its id (<see cref="ItemUiGroups.All"/>), so the storage window can open on that group
    /// (raised together with <see cref="StorageRequested"/>; the storage fill slot raises only that one).
    /// </summary>
    public event Action<string>? GroupRequested;

    /// <summary>The residents slot was clicked (open the residents window).</summary>
    public event Action? ResidentsRequested;

    /// <summary>The pointer entered a slot (its control) or left the last one (null): the HUD opens or closes its card.</summary>
    public event Action<ResourceSlot?>? HoverChanged;

    /// <summary>The text currently shown, every slot "id value" in one line (for the smoke test).</summary>
    public string ShownText { get; private set; } = string.Empty;

    /// <summary>The overview the slots show now (null before the first refresh).</summary>
    public ResourceOverview? Shown { get; private set; }

    /// <summary>Storage toasts shown so far (smoke tests).</summary>
    public int StorageToasts { get; private set; }

    /// <summary>The storage fill the slot shows now (null before the first refresh).</summary>
    public StorageFill? ShownFill { get; private set; }

    /// <summary>Number of slots (always nine: the six groups, residents, prosperity and the storage fill).</summary>
    public int SlotCount => _slots.Count;

    /// <summary>The slot controls, left to right (the smoke test measures them).</summary>
    public IEnumerable<Control> SlotControls => _slots;

    /// <summary>The slot <paramref name="id"/>, or null.</summary>
    public ResourceSlot? SlotOf(string id) => _slots.FirstOrDefault(s => s.Id == id);

    /// <summary>
    /// True while the changes and extras are hidden: the bar is too narrow for them (they are on the cards), checked every refresh.
    /// The bar shows them again once it is wide enough.
    /// </summary>
    public bool TrendsCompact { get; private set; }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ThemeTypeVariation = UiTheme.TightRow;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        foreach (string group in ItemUiGroups.All)
        {
            AddSlot(group);
        }

        AddChild(new HudSeparator(vertical: true) { Name = "Divider" });
        AddSlot(ResidentsSlot);
        AddSlot(ProsperitySlot);
        AddSlot(StorageSlot);
        CostHighlight.Changed += OnCostChanged;
    }

    public override void _ExitTree() => CostHighlight.Changed -= OnCostChanged;

    /// <summary>Connects the bar to the host; it follows simulation swaps (load) by itself.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        _shownSim = null;
        _languageDirty = true;
        _alerts ??= AdvisorConfig.Shared is { } advisor ? new StorageAlerts(advisor.Alerts) : null;
    }

    /// <summary>Recomputes the numbers now instead of waiting for the next refresh frame.</summary>
    public void RefreshNow()
    {
        _frame = FramesPerRefresh - 1;
        _Process(0);
    }

    /// <summary>The number shown in slot <paramref name="slot"/>, as text («412», «30/28»).</summary>
    public string ValueText(string slot) => SlotOf(slot)?.ValueText ?? string.Empty;

    /// <summary>The extra shown in slot <paramref name="slot"/> («· 9 дн.», «2 без дома», «82 %»).</summary>
    public string ExtraText(string slot) => SlotOf(slot)?.ExtraText ?? string.Empty;

    /// <summary>The full explanation of slot <paramref name="slot"/> (its card's body and the smoke tests' source).</summary>
    public string TooltipOf(string slot) => SlotOf(slot)?.Tip ?? string.Empty;

    /// <summary>The warning shown on slot <paramref name="slot"/>.</summary>
    public StockLevel LevelOf(string slot) => _levels.GetValueOrDefault(slot, StockLevel.Normal);

    private readonly Dictionary<string, StockLevel> _levels = new(StringComparer.Ordinal);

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
            // A new game or a load: what the settlement "had" starts again, like the trend and the week.
            _shownSim = sim;
            _seen.Clear();
            _week.Clear();
            _sampledDay = -1;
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
        foreach (ResourceSlot slot in _slots)
        {
            if (slot.Id == ResidentsSlot)
            {
                ShowResidents(slot, overview.Residents, sim, language);
            }
            else if (slot.Id == StorageSlot)
            {
                ShowStorage(slot, fill, language);
            }
            else if (slot.Id == ProsperitySlot)
            {
                ShowProsperity(slot, sim, language);
            }
            else if (overview.Group(slot.Id) is { } group)
            {
                ShowGroup(slot, group, overview, sim.Content, language);
            }

            if (_text.Length > 0)
            {
                _text.Append("   ");
            }

            _text.Append(slot.Id).Append(' ').Append(slot.ValueText);
        }

        ShownText = _text.ToString();
        Sample(sim, overview, fill);
        ShowNeed(sim);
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

    // The value of each slot once a game day (the last point of a card's line is always the value now).
    private void Sample(Simulation sim, ResourceOverview overview, StorageFill fill)
    {
        long day = sim.Tick / Math.Max(1, sim.Calendar.TicksPerDay);
        if (day == _sampledDay)
        {
            return;
        }

        if (_sampledDay < 0)
        {
            _firstDay = day;
        }

        _sampledDay = day;
        foreach (ResourceSlot slot in _slots)
        {
            if (!_week.TryGetValue(slot.Id, out List<long>? values))
            {
                values = [];
                _week[slot.Id] = values;
            }

            values.Add(SlotValue(slot.Id, overview, fill));
            if (values.Count > WeekDays)
            {
                values.RemoveAt(0);
            }
        }

        _firstDay = Math.Max(_firstDay, day - WeekDays + 1);
    }

    // The number a slot's line follows: food units, a group's sum, residents, items in the storages.
    private long SlotValue(string id, ResourceOverview overview, StorageFill fill) => id switch
    {
        ResidentsSlot => overview.Residents.Count,
        StorageSlot => fill.Used,
        ProsperitySlot => _prosperity?.Total ?? 0,
        ItemUiGroups.Food => overview.FoodStored,
        _ => overview.Group(id)?.Value ?? 0,
    };

    // Wave 1a (UI-006; step 2 wave 2.3г: in units): "storage N of M" of the main storages, amber from the warning share (90 %), red
    // when full; the card says how the room is counted, each storage's fill and what to do.
    private void ShowStorage(ResourceSlot slot, StorageFill fill, bool language)
    {
        StockLevel level = _alerts?.LevelOf(fill) ?? StockLevel.Normal;
        string key = string.Create(CultureInfo.InvariantCulture, $"{fill.Used}|{fill.Capacity}|{(int)level}|{fill.Storages.Count}|{fill.FullStorages}");
        _levels[slot.Id] = level;
        if (!Changed(slot.Id, key, language))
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
            foreach (StorageUnits storage in fill.Storages)
            {
                tip.Append('\n').Append(BuildingText.Format(this, "ui.res.storage.one", ++n, storage.Used, storage.Capacity));
            }

            if (level != StockLevel.Normal)
            {
                tip.Append('\n').Append(Tr(level == StockLevel.None ? "ui.res.storage.full" : "ui.res.storage.almost"));
            }
        }

        tip.Append("\n\n").Append(Tr("ui.res.storage.rule")).Append('\n').Append(Tr("ui.res.click_storage"));
        bool none = fill.Capacity == 0;
        slot.SetTexts(none ? "—" : fill.Used.ToString(CultureInfo.InvariantCulture), none ? string.Empty : "/" + fill.Capacity.ToString(CultureInfo.InvariantCulture),
            string.Empty, level == StockLevel.None ? SlotTrend.Down : SlotTrend.Muted,
            none ? string.Empty : BuildingText.Format(this, "ui.res.percent", fill.Permille / 10));
        slot.Fill = none ? -1 : fill.Used / (float)fill.Capacity;
        slot.Tip = tip.ToString();
        slot.Attentive = level != StockLevel.Normal;
        slot.Faded = none;
    }

    // Step 3a, wave 3а.3 (A1-09): «Достаток 412» (or «412/450» while the next center level waits for it); the card has every part, what the
    // town hall asks for and what lifts it. Amber while prosperity alone keeps the town hall back.
    private void ShowProsperity(ResourceSlot slot, Simulation sim, bool language)
    {
        StateLine line = SettlementText.Prosperity(this, sim);
        _prosperity = Core.Economy.Prosperity.Compute(sim);
        (long _, long need, bool _) = Advisor.ProsperityFor(sim);
        StockLevel level = line.Warn ? StockLevel.Low : StockLevel.Normal;
        _levels[slot.Id] = level;
        string key = string.Create(CultureInfo.InvariantCulture, $"{_prosperity.Total}|{need}|{line.Warn}|{line.Tooltip}");
        if (!Changed(slot.Id, key, language))
        {
            return;
        }

        bool lacking = need > 0 && _prosperity.Total < need;
        slot.SetTexts(_prosperity.Total.ToString(CultureInfo.InvariantCulture), lacking ? "/" + need.ToString(CultureInfo.InvariantCulture) : string.Empty,
            string.Empty, SlotTrend.Muted, string.Empty);
        slot.Tip = Tr("ui.res.group.prosperity") + "\n" + line.Tooltip;
        slot.Attentive = line.Warn;
    }

    private Core.Economy.ProsperityScore? _prosperity;

    private void AddSlot(string id)
    {
        var slot = new ResourceSlot(id) { Icon = IconAtlas.GroupIcon(id) ?? IconAtlas.GroupIcon(ResidentsSlot) };
        slot.GuiInput += e => OnSlotInput(id, e);
        slot.HoverChanged += hover => HoverChanged?.Invoke(hover ? slot : _slots.FirstOrDefault(s => s.Hovered));
        _slots.Add(slot);
        AddChild(slot);
    }

    // Numbers first; when the slots do not fit the bar the changes and extras hide, and come back when the full width fits again.
    private void FitTrends()
    {
        if (Size.X <= 0)
        {
            return;
        }

        float need = 0;
        foreach (Node child in GetChildren())
        {
            if (child is Control { Visible: true } control)
            {
                need += control.GetCombinedMinimumSize().X;
            }
        }

        need += (GetChildCount() - 1) * GetThemeConstant("separation");
        if (TrendsCompact)
        {
            need += _slots.Sum(s => s.TrendWidth);
        }

        if (!TrendsCompact && need > Size.X)
        {
            SetTrendsCompact(true);
        }
        else if (TrendsCompact && Size.X >= need + UiTheme.SpaceL)
        {
            SetTrendsCompact(false);
        }
    }

    private void SetTrendsCompact(bool compact)
    {
        TrendsCompact = compact;
        foreach (ResourceSlot slot in _slots)
        {
            slot.Compact = compact;
        }
    }

    private void OnSlotInput(string id, InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            if (id == ResidentsSlot)
            {
                ResidentsRequested?.Invoke();
            }
            else if (id == ProsperitySlot)
            {
                // Step 3a, wave 3а.3: prosperity has no window; its card says everything (the advisor shows what lifts it).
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

    // Wave 1a (ONB-003): the residents' card also says when the next wanderer comes and why (the chance term by term); the slot
    // warns when somebody has no house or nobody can come for want of a free place.
    private void ShowResidents(ResourceSlot slot, ResidentCounts residents, Simulation sim, bool language)
    {
        StateLine arrival = SettlementText.Arrival(this, sim);
        int homeless = Math.Max(0, residents.Count - (residents.Places - residents.FreePlaces));
        StockLevel level = arrival.Warn || homeless > 0 ? StockLevel.Low : StockLevel.Normal;
        _levels[slot.Id] = level;
        string key = string.Create(CultureInfo.InvariantCulture, $"{residents.Count}|{residents.Places}|{residents.FreePlaces}|{residents.Idle}|{homeless}|{arrival.Text}|{arrival.Tooltip}");
        if (!Changed(slot.Id, key, language))
        {
            return;
        }

        string extra = homeless > 0 ? BuildingText.Format(this, "ui.res.homeless_short", homeless)
            : residents.Idle > 0 ? BuildingText.Format(this, "ui.res.idle_short", residents.Idle) : string.Empty;
        slot.SetTexts(residents.Count.ToString(CultureInfo.InvariantCulture), "/" + residents.Places.ToString(CultureInfo.InvariantCulture), extra, SlotTrend.Muted, string.Empty);
        slot.Tip = Tr("ui.res.group.residents") + "\n"
            + BuildingText.Format(this, "ui.res.people", residents.Count, residents.Places, residents.FreePlaces, residents.Idle)
            + (homeless > 0 ? "\n" + BuildingText.Format(this, "ui.res.homeless", homeless) : string.Empty) + "\n\n"
            + arrival.Text + "\n" + arrival.Tooltip + "\n\n"
            + Tr("ui.res.click_residents");
        slot.Attentive = level != StockLevel.Normal;
    }

    private void ShowGroup(ResourceSlot slot, ResourceGroup group, ResourceOverview overview, ContentCatalog content, bool language)
    {
        bool food = group.Id == ItemUiGroups.Food;
        if (!food && group.Value > 0)
        {
            _seen.Add(group.Id);
        }

        // Food warns as soon as somebody eats; a stock group only after the settlement had some of it.
        bool warn = food || _seen.Contains(group.Id);
        StockLevel level = warn ? group.Level : StockLevel.Normal;
        _levels[slot.Id] = level;
        long shownValue = food ? overview.FoodStored : group.Value;
        bool moving = group.Trend.Known && !group.Trend.Idle;
        string key = string.Create(CultureInfo.InvariantCulture, $"{shownValue}|{group.Value}|{group.Trend.NetPerDay}|{moving}|{(int)level}|{warn}|{group.DaysToEmpty}|{overview.TrendDays}|{_balance?.Net}|{Fingerprint(group)}");
        if (!Changed(slot.Id, key, language))
        {
            return;
        }

        string delta = moving ? Signed(group.Trend.NetPerDay) : string.Empty;
        SlotTrend trend = group.Trend.NetPerDay < 0 ? SlotTrend.Down : group.Trend.NetPerDay > 0 ? SlotTrend.Up : SlotTrend.Muted;
        string extra = food && group.Value >= 0 ? "· " + BuildingText.Format(this, "ui.res.food_days", group.Value) : string.Empty;
        slot.SetTexts(Compact(shownValue), string.Empty, delta, trend, extra);
        slot.Tip = Tooltip(group, overview, content, level);
        slot.Attentive = level != StockLevel.Normal;
        slot.Faded = !warn && group.Value == 0;
    }

    // The items' totals of a group in one string (a tooltip changes when one of them does).
    private static string Fingerprint(ResourceGroup group)
    {
        var text = new StringBuilder();
        foreach (ItemStock item in group.Items)
        {
            text.Append(item.Total).Append(',').Append(item.Backpack).Append(',').Append(item.Trend.NetPerDay).Append(';');
        }

        return text.ToString();
    }

    // True (and remembers the key) when the shown values or the language changed.
    private bool Changed(string id, string key, bool language)
    {
        if (!language && _keys.TryGetValue(id, out string? old) && string.Equals(old, key, StringComparison.Ordinal))
        {
            return false;
        }

        _keys[id] = key;
        return true;
    }

    // The slot's explanation: the headline, the warning in words, the trend (per day, spending apart), then every item of the group.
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
            // Wave 3 (К8): the day's balance: tax in, wages out (trade and building come on top: the trend above).
            DailyBalance day = _balance ?? new DailyBalance(overview.TaxPerDay, 0, 0, 0, 0, 0, -1);
            tip.Append('\n').Append(BuildingText.Format(this, "ui.res.tax", day.Tax));
            if (day.Wages > 0)
            {
                tip.Append('\n').Append(BuildingText.Format(this, "ui.res.wages", day.Wages, day.Soldiers));

                // Wave 3 (К8, P-78), step 2 wave 2.4a: unpaid wages are a debt to the army (its squads start a fight with lower
                // morale); a few days ahead the tooltip says when it comes.
                int unpaidIn = _host?.Simulation is { } now ? ArmyMorale.DaysUntilUnpaid(now) : -1;
                if (unpaidIn == 0)
                {
                    tip.Append('\n').Append(Tr("ui.res.army_debt"));
                }
                else if (unpaidIn > 0)
                {
                    tip.Append('\n').Append(BuildingText.Format(this, "ui.res.wages_for", unpaidIn));
                }
            }

            if (day.Edicts > 0)
            {
                tip.Append('\n').Append(BuildingText.Format(this, "ui.res.edicts", day.Edicts)); // step 2 wave 2.4b: the decrees that are on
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

    private void OnCostChanged()
    {
        _needDirty = true;
        if (_host is { IsRunning: true } host && host.Simulation.World is not null)
        {
            ShowNeed(host.Simulation);
        }
    }

    // «Чего не хватает»: the price's items by their groups; a group lacks when one of its items does. The tag says the sum asked
    // («✓ 25») or what there is of it («✕ 8 из 15»).
    private void ShowNeed(Simulation sim)
    {
        IReadOnlyList<CostLine> lines = CostHighlight.Lines;
        if (lines.Count == 0)
        {
            if (_needDirty)
            {
                foreach (ResourceSlot slot in _slots)
                {
                    slot.SetNeed(SlotNeed.None, string.Empty);
                }
            }

            _needDirty = false;
            return;
        }

        _needDirty = false;
        var asked = new Dictionary<string, (long Need, long Have, bool Lack)>(StringComparer.Ordinal);
        foreach (CostLine line in lines)
        {
            if (!sim.Content.TryGet(line.Item, out ItemDef def) || !sim.Content.TryGetId(line.Item, out DefId id))
            {
                continue;
            }

            long have = Treasury.IsGold(sim.Content, id) ? sim.World!.Treasury : Construction.CountAvailable(sim, id);
            if (def.UiGroup is not { } group || !ItemUiGroups.All.Contains(group))
            {
                continue;
            }

            (long need, long had, bool lack) = asked.GetValueOrDefault(group);
            asked[group] = (need + line.Count, had + Math.Min(have, line.Count), lack || have < line.Count);
        }

        foreach (ResourceSlot slot in _slots)
        {
            if (asked.TryGetValue(slot.Id, out (long Need, long Have, bool Lack) a))
            {
                string tag = a.Lack ? BuildingText.Format(this, "ui.res.need.lack", a.Have, a.Need) : a.Need.ToString(CultureInfo.InvariantCulture);
                slot.SetNeed(a.Lack ? SlotNeed.Lack : SlotNeed.Enough, tag);
            }
            else
            {
                slot.SetNeed(SlotNeed.None, string.Empty);
            }
        }
    }

    /// <summary>
    /// The card of slot <paramref name="id"/> now (null before the first refresh): the week's values, and for a group what it holds,
    /// what brings it in and what takes it out per day (by the ledger's flows over the trend's days); for residents and storages
    /// the explanation.
    /// </summary>
    public ResourceCardData? CardOf(string id)
    {
        if (_host is not { IsRunning: true } host || host.Simulation.World is not { } world || Shown is not { } overview || ShownFill is not { } fill)
        {
            return null;
        }

        Simulation sim = host.Simulation;
        long now = SlotValue(id, overview, fill);
        List<long> week = [.. _week.GetValueOrDefault(id) ?? []];
        if (week.Count == 0 || week[^1] != now)
        {
            week.Add(now);
            if (week.Count > WeekDays + 1)
            {
                week.RemoveAt(0);
            }
        }

        long today = (sim.Tick / Math.Max(1, sim.Calendar.TicksPerDay)) + 1;
        long firstDay = today - week.Count + 1;
        string icon = IconAtlas.GroupIcon(id) ?? IconAtlas.GroupIcon(ResidentsSlot) ?? string.Empty;
        string hint = id == ResidentsSlot ? Tr("ui.res.card.click_residents") : BuildingText.Format(this, "ui.res.card.click_storage", Tr(TitleKey(id)));
        string key = id == ResidentsSlot ? "J" : "K";
        if (id == ResidentsSlot)
        {
            ResidentCounts r = overview.Residents;
            string sub = BuildingText.Format(this, "ui.res.card.people", r.Count, r.Places);
            return new ResourceCardData(id, Tr(TitleKey(id)), sub, icon, week, firstDay, [], string.Empty, SlotTrend.Muted, BodyOf(TooltipOf(id)), hint, key);
        }

        if (id == StorageSlot)
        {
            string sub = fill.Capacity == 0 ? Tr("ui.res.storage.none") : BuildingText.Format(this, "ui.res.card.storage", fill.Used, fill.Capacity);
            return new ResourceCardData(id, Tr(TitleKey(id)), sub, icon, week, firstDay, [], string.Empty, SlotTrend.Muted, BodyOf(TooltipOf(id)), hint, key);
        }

        if (id == ProsperitySlot)
        {
            // Step 3a, wave 3а.3 (A1-09): the parts and what lifts prosperity; no window to open.
            string sub = BuildingText.Format(this, "ui.prosperity.total", now, Core.Economy.Prosperity.Max);
            return new ResourceCardData(id, Tr(TitleKey(id)), sub, icon, week, firstDay, [], string.Empty, SlotTrend.Muted, BodyOf(BodyOf(TooltipOf(id))),
                Tr("ui.res.card.prosperity_hint"), string.Empty);
        }

        if (overview.Group(id) is not { } group)
        {
            return null;
        }

        bool food = id == ItemUiGroups.Food;
        ItemTrend trend = group.Trend;
        string perDay = trend.Known && !trend.Idle ? BuildingText.Format(this, "ui.res.card.per_day", Signed(trend.NetPerDay)) : Tr("ui.res.card.no_trend");
        string subtitle = food && group.Value >= 0 ? BuildingText.Format(this, "ui.res.card.lasts", group.Value) + " · " + perDay
            : group.DaysToEmpty >= 0 ? perDay + " · " + BuildingText.Format(this, "ui.res.card.runs_out", group.DaysToEmpty) : perDay;
        int window = sim.Content.Economy.TrendWindowDays;
        var stock = new List<CardRow>();
        var inflow = new Dictionary<LedgerFlow, long>();
        var outflow = new Dictionary<LedgerFlow, long>();
        foreach (ItemStock item in group.Items.Where(i => !i.DetailOnly).OrderByDescending(i => i.Total))
        {
            if (stock.Count < 5 && (item.Total > 0 || stock.Count < 2))
            {
                stock.Add(new CardRow(IconAtlas.Icons is { } icons ? IconsFile.Lookup(icons.Items, item.Id) : null,Tr(sim.Content.Get<ItemDef>(item.Item).EffectiveNameKey), Compact(item.Total), SlotTrend.Muted));
            }

            long factor = food ? Math.Max(1, sim.Content.Get<ItemDef>(item.Item).FoodValue) : 1;
            foreach (FlowBucket bucket in world.Trend.Buckets(item.Item, window))
            {
                long amount = bucket.PerDay(trend.Days) * factor;
                Dictionary<LedgerFlow, long>? into = bucket.IsInflow ? inflow : bucket.Flow == LedgerFlow.Spent || bucket.IsOutflow ? outflow : null;
                if (into is not null && amount != 0)
                {
                    into[bucket.Flow] = into.GetValueOrDefault(bucket.Flow) + amount;
                }
            }
        }

        long totalIn = inflow.Values.Sum();
        long totalOut = outflow.Values.Sum();
        CardColumn[] columns =
        [
            new(Tr("ui.res.card.stock"), Compact(food ? overview.FoodStored : group.Value), SlotTrend.Muted, stock),
            new(Tr("ui.res.card.in"), totalIn > 0 ? "+" + totalIn.ToString(CultureInfo.InvariantCulture) : string.Empty, SlotTrend.Up, Flows(inflow, SlotTrend.Up)),
            new(Tr("ui.res.card.out"), totalOut > 0 ? Minus + totalOut.ToString(CultureInfo.InvariantCulture) : string.Empty, SlotTrend.Down, Flows(outflow, SlotTrend.Down)),
        ];
        string total = trend.Known && !trend.Idle ? perDay + (food && group.Value >= 0 ? " · " + BuildingText.Format(this, "ui.res.food_days", group.Value) : string.Empty) : Tr("ui.res.card.no_trend");
        SlotTrend tint = trend.NetPerDay > 0 ? SlotTrend.Up : trend.NetPerDay < 0 ? SlotTrend.Down : SlotTrend.Muted;
        return new ResourceCardData(id, Tr(TitleKey(id)), subtitle, icon, week, firstDay, columns, total, tint, string.Empty, hint, key);
    }

    private List<CardRow> Flows(Dictionary<LedgerFlow, long> flows, SlotTrend tint) =>
        [.. flows.OrderByDescending(f => f.Value).Select(f => new CardRow(null, Capital(Tr("ui.storage.flow." + f.Key.ToString().ToLowerInvariant())),
            (tint == SlotTrend.Up ? "+" : Minus) + f.Value.ToString(CultureInfo.InvariantCulture), tint))];

    // A source's name as a row's head: its first letter capital («урожай» → «Урожай»).
    private static string Capital(string text) =>
        text.Length == 0 ? text : char.ToUpper(text[0], CultureInfo.CurrentCulture) + text[1..];

    // The card's paragraph: the explanation without its first line (the card's title says it).
    private static string BodyOf(string tip)
    {
        int line = tip.IndexOf('\n', StringComparison.Ordinal);
        return line < 0 ? tip : tip[(line + 1)..].Trim();
    }

    private static string TitleKey(string id) => id == ResidentsSlot ? "ui.res.group.residents" : "ui.res.group." + id;

    /// <summary>"+12", "−3" or "0".</summary>
    public static string Signed(long value) => value > 0
        ? "+" + value.ToString(CultureInfo.InvariantCulture)
        : value < 0 ? Minus + (-value).ToString(CultureInfo.InvariantCulture) : "0";

    // Five digits as they are, then thousands and millions (the exact number is on the card).
    private string Compact(long value) => value switch
    {
        < 100_000 => value.ToString(CultureInfo.InvariantCulture),
        < 100_000_000 => BuildingText.Format(this, "ui.res.thousands", value / 1000),
        _ => BuildingText.Format(this, "ui.res.millions", value / 1_000_000),
    };
}
