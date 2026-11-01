using System.Globalization;
using System.Text;
using Core.Content;
using Core.Economy;
using Core.Sim;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The resource strip in the middle of the <see cref="TopBar"/> (FR-UI-01, docs/research/resource-bar.md variant A): seven fixed
/// slots — food (days it lasts), wood, stone, metal, weapons, gold and residents — each an icon (<see cref="ResourceIcon"/>),
/// one number and a trend arrow (<see cref="TrendMark"/>). The number of slots never depends on the number of items: an item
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

    /// <summary>A slot of a stock group was clicked (open the storage window).</summary>
    public event Action? StorageRequested;

    /// <summary>The residents slot was clicked (open the residents window).</summary>
    public event Action? ResidentsRequested;

    /// <summary>The text currently shown, every slot "id value" in one line (for the smoke test).</summary>
    public string ShownText { get; private set; } = string.Empty;

    /// <summary>The overview the slots show now (null before the first refresh).</summary>
    public ResourceOverview? Shown { get; private set; }

    /// <summary>Number of slots (always seven).</summary>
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
        _row.AddThemeConstantOverride("h_separation", UiTheme.SpaceS);
        _row.AddThemeConstantOverride("v_separation", 4);
        AddChild(_row);
        foreach (string group in ItemUiGroups.All)
        {
            AddSlot(group);
        }

        AddSlot(ResidentsSlot);
    }

    /// <summary>Connects the bar to the host; it follows simulation swaps (load) by itself.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        _shownSim = null;
        _languageDirty = true;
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
        }

        ResourceOverview overview = ResourceOverview.Capture(sim);
        Shown = overview;
        bool language = _languageDirty;
        _languageDirty = false;
        _text.Clear();
        foreach (Slot slot in _slots)
        {
            if (slot.Id == ResidentsSlot)
            {
                ShowResidents(slot, overview.Residents, language);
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
    }

    private void AddSlot(string id)
    {
        var slot = new Slot(id);
        slot.Root.GuiInput += e => OnSlotInput(id, e);
        _slots.Add(slot);
        _row.AddChild(slot.Root);
    }

    private Slot? Find(string id) => _slots.FirstOrDefault(s => s.Id == id);

    private void OnSlotInput(string id, InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            (id == ResidentsSlot ? ResidentsRequested : StorageRequested)?.Invoke();
            AcceptEvent();
        }
    }

    private void ShowResidents(Slot slot, ResidentCounts residents, bool language)
    {
        string value = string.Create(CultureInfo.InvariantCulture, $"{residents.Count}/{residents.Places}");
        string key = string.Create(CultureInfo.InvariantCulture, $"{value}|{residents.FreePlaces}|{residents.Idle}");
        if (!slot.Changed(key, language))
        {
            return;
        }

        slot.Value.Text = value;
        slot.Root.TooltipText = Tr("ui.res.group.residents") + "\n"
            + BuildingText.Format(this, "ui.res.people", residents.Count, residents.Places, residents.FreePlaces, residents.Idle) + "\n"
            + Tr("ui.res.click_residents");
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
        slot.Trend.Sign = group.Trend.Known ? (int)Math.Sign(group.Trend.NetPerDay) : 0;
        slot.Root.ThemeTypeVariation = level switch
        {
            StockLevel.None => UiTheme.ResourceSlotNone,
            StockLevel.Low => UiTheme.ResourceSlotLow,
            _ => UiTheme.ResourceSlot,
        };
        slot.Value.ThemeTypeVariation = level switch
        {
            StockLevel.None => UiTheme.BadText,
            StockLevel.Low => UiTheme.WarnText,
            _ => string.Empty,
        };
        slot.Value.AddThemeFontSizeOverride("font_size", UiTheme.FontNormal);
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
            tip.Append('\n').Append(BuildingText.Format(this, "ui.res.tax", overview.TaxPerDay));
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
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
            row.AddThemeConstantOverride("separation", 6);
            Root.AddChild(row);
            Icon = new ResourceIcon(id);
            row.AddChild(Icon);
            Value = UiTheme.Label(string.Empty);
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
