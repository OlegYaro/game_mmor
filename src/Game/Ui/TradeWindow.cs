using System.Globalization;
using Core.Content;
using Core.Factions;
using Core.Sim;
using Core.Trade;
using Game.Sim;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Ui;

/// <summary>
/// Window "Trade" (T; M5 slices C2, C3, FR-ECO-07, FR-NPC-14, FR-UI-04): while a caravan stands at the storage or the hero
/// stands at the market of a human town on the map (the town first), two columns, what it sells (price, stock) and what it
/// buys (price, what the player has), a quantity choice (×1, ×10, ×50) and the total in gold
/// on every button, and its specialists for hire with their price. A press sends <see cref="TradeBuyCommand"/>,
/// <see cref="TradeSellCommand"/> or <see cref="HireSpecialistCommand"/>; Core decides, and a refusal comes back as a toast
/// (the window reads <see cref="GameWorld.TradeEvents"/> by sequence, also while closed, so "a caravan arrived" is a toast too).
/// Without a partner it says so; a town that does not trade says why. The window only shows <see cref="TradeView"/>.
/// </summary>
public partial class TradeWindow : ToggleWindow
{
    /// <summary>The quantities the player can choose.</summary>
    public static readonly int[] Quantities = [1, 10, 50];

    private readonly Dictionary<string, Button> _buy = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _sell = new(StringComparer.Ordinal);
    private readonly List<Button> _hire = [];
    private readonly List<string> _hireProfessions = [];
    private readonly List<Button> _quantityButtons = [];
    private Label _header = null!;
    private Label _none = null!;
    private Control _body = null!;
    private VBoxContainer _buyColumn = null!;
    private VBoxContainer _sellColumn = null!;
    private VBoxContainer _hireColumn = null!;
    private Label _noSpecialists = null!;
    private CoreSimulation? _seen;
    private long _lastTrade;

    /// <summary>The chosen quantity.</summary>
    public int Quantity { get; private set; } = Quantities[1];

    /// <summary>Number of goods shown in the "buy" column (for the smoke test).</summary>
    public int ShownBuyRows { get; private set; }

    /// <summary>Number of goods shown in the "sell" column.</summary>
    public int ShownSellRows { get; private set; }

    /// <summary>Number of specialists shown.</summary>
    public int ShownSpecialists { get; private set; }

    /// <summary>The caravan line (empty without a caravan).</summary>
    public string HeaderText => _header.Visible ? _header.Text : string.Empty;

    /// <summary>True while the window says that no caravan is there.</summary>
    public bool ShowsNoCaravan => _none.Visible;

    protected override string TitleKey => "ui.trade.title";

    protected override Key ToggleKey => Key.T;

    protected override Vector2 WindowSize => new(1100, 720);

    /// <summary>The "buy" button of <paramref name="item"/>, or null.</summary>
    public Button? BuyButton(string item) => _buy.GetValueOrDefault(item);

    /// <summary>The "sell" button of <paramref name="item"/>, or null.</summary>
    public Button? SellButton(string item) => _sell.GetValueOrDefault(item);

    /// <summary>The "hire" button of the specialist at <paramref name="index"/> in the caravan, or null.</summary>
    public Button? HireButton(int index) => index >= 0 && index < ShownSpecialists ? _hire[index] : null;

    /// <summary>Chooses the quantity (one of <see cref="Quantities"/>).</summary>
    public void ChooseQuantity(int quantity)
    {
        Quantity = Quantities.Contains(quantity) ? quantity : Quantities[0];
        for (int i = 0; i < _quantityButtons.Count; i++)
        {
            _quantityButtons[i].SetPressedNoSignal(Quantities[i] == Quantity);
        }

        if (IsOpen)
        {
            Refresh();
        }
    }

    public override void _Process(double delta)
    {
        base._Process(delta);
        CollectEvents();
    }

    protected override void BuildContent(VBoxContainer column)
    {
        _header = UiKit.Label(string.Empty);
        _header.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_header);
        _none = UiKit.Label("ui.trade.none");
        _none.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_none);

        var body = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        body.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        _body = body;
        column.AddChild(body);

        var quantities = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        quantities.AddThemeConstantOverride("separation", 6);
        quantities.AddChild(UiKit.Label("ui.trade.quantity"));
        var group = new ButtonGroup();
        foreach (int quantity in Quantities)
        {
            int chosen = quantity;
            var button = new Button
            {
                Text = "×" + quantity.ToString(CultureInfo.InvariantCulture),
                ToggleMode = true,
                ButtonGroup = group,
                ButtonPressed = quantity == Quantity,
                FocusMode = FocusModeEnum.None,
                CustomMinimumSize = new Vector2(64, 36),
            };
            button.Pressed += () => ChooseQuantity(chosen);
            _quantityButtons.Add(button);
            quantities.AddChild(button);
        }

        body.AddChild(quantities);

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var columns = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        columns.AddThemeConstantOverride("separation", UiTheme.SpaceL);
        _buyColumn = Column(columns, "ui.trade.buy");
        _sellColumn = Column(columns, "ui.trade.sell");
        scroll.AddChild(columns);
        body.AddChild(scroll);

        body.AddChild(new HSeparator());
        _hireColumn = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _hireColumn.AddThemeConstantOverride("separation", 4);
        _hireColumn.AddChild(UiTheme.Label("ui.trade.specialists", UiTheme.Title));
        _noSpecialists = UiKit.Label("ui.trade.specialists.none");
        _hireColumn.AddChild(_noSpecialists);
        body.AddChild(_hireColumn);
    }

    protected override void OnBound()
    {
        foreach (Button button in _buy.Values.Concat(_sell.Values).Concat(_hire))
        {
            button.QueueFree();
        }

        _buy.Clear();
        _sell.Clear();
        _hire.Clear();
        _hireProfessions.Clear();
        ShownBuyRows = 0;
        ShownSellRows = 0;
        ShownSpecialists = 0;
        _seen = null;
    }

    protected override void Update(SimulationHost host)
    {
        CoreSimulation sim = host.Simulation;
        CaravanView? view = TradeView.Build(sim);
        _none.Visible = view is null;
        _header.Visible = view is not null;
        _body.Visible = view is not null;
        if (view is null)
        {
            ShownBuyRows = 0;
            ShownSellRows = 0;
            ShownSpecialists = 0;
            return;
        }

        long ticksPerHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
        long minutes = view.TicksLeft * 60 / ticksPerHour;
        string left = string.Create(CultureInfo.InvariantCulture, $"{minutes / 60}:{minutes % 60:D2}");
        string header = view.Kind == TradePartnerKind.Town
            ? BuildingText.Format(this, "ui.trade.town", Tr("faction." + view.RaceId + ".name"), left, view.Gold, view.Purse)
            : BuildingText.Format(this, "ui.trade.caravan", Tr("faction." + view.RaceId + ".name"), left, view.Gold, view.Purse);
        if (view.Closed != TradeRefusal.None)
        {
            header += "\n" + BuildingText.Format(this, "event.trade.refused." + TradeRefusals.NameOf(view.Closed), 0);
        }
        if (!string.Equals(header, _header.Text, StringComparison.Ordinal))
        {
            _header.Text = header;
        }

        int buyRows = 0;
        int sellRows = 0;
        foreach (TradeGoodView good in view.Goods)
        {
            string name = ItemName(sim.Content, good.Item);
            Button buy = RowButton(_buy, _buyColumn, good.Item, true);
            buy.Visible = good.Carried;
            if (good.Carried)
            {
                buyRows++;
                SetText(buy, BuildingText.Format(this, "ui.trade.buy_row", name, good.BuyPrice, good.Stock, Quantity, (long)good.BuyPrice * Quantity));
                Dim(buy, TradeRules.CheckBuy(sim, good.Item, Quantity, out _) != TradeRefusal.None);
            }

            Button sell = RowButton(_sell, _sellColumn, good.Item, false);
            sell.Visible = good.SellPrice > 0;
            if (good.SellPrice > 0)
            {
                sellRows++;
                SetText(sell, BuildingText.Format(this, "ui.trade.sell_row", name, good.SellPrice, good.Owned, Quantity, (long)good.SellPrice * Quantity));
                Dim(sell, TradeRules.CheckSell(sim, good.Item, Quantity, out _) != TradeRefusal.None);
            }
        }

        ShownBuyRows = buyRows;
        ShownSellRows = sellRows;

        while (_hire.Count < view.Specialists.Count)
        {
            int index = _hire.Count;
            Button button = UiKit.Button(string.Empty, () => Hire(index));
            button.Alignment = HorizontalAlignment.Left;
            _hire.Add(button);
            _hireProfessions.Add(string.Empty);
            _hireColumn.AddChild(button);
        }

        for (int i = 0; i < _hire.Count; i++)
        {
            _hire[i].Visible = i < view.Specialists.Count;
            if (i < view.Specialists.Count)
            {
                TradeSpecialistView specialist = view.Specialists[i];
                _hireProfessions[i] = specialist.Profession;
                SetText(_hire[i], BuildingText.Format(this, "ui.trade.hire_button", Tr("profession." + specialist.Profession + ".name"), specialist.Price));
                Dim(_hire[i], TradeRules.CheckHire(sim, specialist.Profession, out _) != TradeRefusal.None);
            }
        }

        ShownSpecialists = view.Specialists.Count;
        _noSpecialists.Visible = view.Specialists.Count == 0;
    }

    private static VBoxContainer Column(HBoxContainer parent, string titleKey)
    {
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 4);
        column.AddChild(UiTheme.Label(titleKey, UiTheme.Title));
        parent.AddChild(column);
        return column;
    }

    private static void SetText(Button button, string text)
    {
        if (!string.Equals(text, button.Text, StringComparison.Ordinal))
        {
            button.Text = text;
        }
    }

    // A deal Core would refuse now stays pressable (the toast says why), but looks faded.
    private static void Dim(Button button, bool refused) => button.Modulate = refused ? new Color(1, 1, 1, 0.55f) : Colors.White;

    private string ItemName(ContentCatalog content, string item) =>
        content.TryGet(item, out ItemDef def) ? Tr(def.EffectiveNameKey) : item;

    private Button RowButton(Dictionary<string, Button> rows, VBoxContainer column, string item, bool buy)
    {
        if (!rows.TryGetValue(item, out Button? button))
        {
            button = UiKit.Button(string.Empty, () => Deal(item, buy));
            button.Alignment = HorizontalAlignment.Left;
            button.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            rows[item] = button;
            column.AddChild(button);
        }

        return button;
    }

    private void Deal(string item, bool buy)
    {
        if (Host is not { IsRunning: true } host)
        {
            return;
        }

        host.Send(buy ? new TradeBuyCommand(item, Quantity) : new TradeSellCommand(item, Quantity));
    }

    private void Hire(int index)
    {
        if (Host is { IsRunning: true } host && index < ShownSpecialists)
        {
            host.Send(new HireSpecialistCommand(_hireProfessions[index]));
        }
    }

    // Toasts for the new trade events (by sequence, so a loaded game does not repeat old ones).
    private void CollectEvents()
    {
        if (Host is not { IsRunning: true } host || host.Simulation.World is not { } world)
        {
            return;
        }

        CoreSimulation sim = host.Simulation;
        if (!ReferenceEquals(sim, _seen))
        {
            _seen = sim;
            _lastTrade = world.LastTradeEventSequence;
            return;
        }

        if (world.LastTradeEventSequence == _lastTrade)
        {
            return;
        }

        foreach (TradeEvent e in world.TradeEvents)
        {
            if (e.Sequence > _lastTrade && Describe(sim, e) is { } text)
            {
                host.ShowToast(text);
            }
        }

        _lastTrade = world.LastTradeEventSequence;
    }

    /// <summary>The toast text of a trade event, or null for one without a toast (a caravan setting out far away).</summary>
    public string? Describe(CoreSimulation sim, TradeEvent e)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(e);
        string faction = FactionIds.IsAi(sim.Content, e.Faction) ? Tr("faction." + FactionIds.NameOf(sim.Content, e.Faction) + ".name") : string.Empty;
        return e.Kind switch
        {
            TradeEventKind.CaravanArrived => BuildingText.Format(this, "event.trade.arrived", faction),
            TradeEventKind.CaravanLeft => Tr(e.Reason == CaravanRules.LeftOnTime ? "event.trade.left" : "event.trade.left_alarm"),
            TradeEventKind.CaravanTurnedBack => Tr("event.trade.turned_back"),
            TradeEventKind.Bought => BuildingText.Format(this, "event.trade.bought", ItemName(sim.Content, e.Item), e.Count, e.Gold),
            TradeEventKind.Sold => BuildingText.Format(this, "event.trade.sold", ItemName(sim.Content, e.Item), e.Count, e.Gold),
            TradeEventKind.Hired => BuildingText.Format(this, "event.trade.hired", Tr("profession." + e.Item + ".name"), e.Gold),
            TradeEventKind.Refused => BuildingText.Format(this, "event.trade.refused." + e.Reason, e.Gold),
            _ => null,
        };
    }
}
