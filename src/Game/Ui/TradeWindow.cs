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
/// buys (price, what the player has), a quantity choice (×1, ×10, ×50; ×1 at first) and the total in gold
/// on every button, and its specialists for hire with their price. A press sends <see cref="TradeBuyCommand"/>,
/// <see cref="TradeSellCommand"/> or <see cref="HireSpecialistCommand"/>; Core decides, and a refusal comes back as a toast
/// (the window reads <see cref="GameWorld.TradeEvents"/> by sequence, also while closed, so "a caravan arrived" is a toast too).
/// Without a partner it says so; a town that does not trade says why. Two tabs (M5 slice C4): "Goods" (the columns) and
/// "Specialists" (the partner's specialists for hire and, at a town's market, poaching: profession, price, how many the town
/// has, and why not in grey; a press sends <see cref="PoachCommand"/>). The window only shows <see cref="TradeView"/> and
/// <see cref="PoachRules.Offers"/>.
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
    private readonly List<Button> _poach = [];
    private readonly List<Label> _poachReasons = [];
    private readonly List<string> _poachProfessions = [];
    private Button _goodsTab = null!;
    private Button _specialistsTab = null!;
    private Control _goodsPage = null!;
    private Control _specialistsPage = null!;
    private VBoxContainer _poachColumn = null!;
    private Label _poachHint = null!;
    private Label _header = null!;
    private Label _note = null!;
    private Label _none = null!;
    private Control _body = null!;
    private VBoxContainer _buyColumn = null!;
    private VBoxContainer _sellColumn = null!;
    private VBoxContainer _hireColumn = null!;
    private Label _noSpecialists = null!;
    private Label _refusal = null!;
    private CoreSimulation? _seen;
    private long _lastTrade;
    private ulong _refusalAtMsec;

    private const ulong RefusalMsec = 10_000;

    /// <summary>The chosen quantity.</summary>
    public int Quantity { get; private set; } = Quantities[0];

    /// <summary>Number of goods shown in the "buy" column (for the smoke test).</summary>
    public int ShownBuyRows { get; private set; }

    /// <summary>Number of goods shown in the "sell" column.</summary>
    public int ShownSellRows { get; private set; }

    /// <summary>Number of specialists shown.</summary>
    public int ShownSpecialists { get; private set; }

    /// <summary>True while the "Specialists" tab is shown (M5 slice C4).</summary>
    public bool ShowsSpecialistsTab { get; private set; }

    /// <summary>Number of poaching rows shown (one per specialist of the trade data while there is a partner).</summary>
    public int ShownPoachRows { get; private set; }

    /// <summary>The caravan line (empty without a caravan).</summary>
    public string HeaderText => _header.Visible ? _header.Text : string.Empty;

    /// <summary>The last refusal as shown above the header (empty when none; it fades after 10 s or at the next deal).</summary>
    public string RefusalText => _refusal.Visible ? _refusal.Text : string.Empty;

    /// <summary>The text shown instead of the window body without a partner (when the next caravan comes, or why none does).</summary>
    public string NoneText => _none.Visible ? _none.Text : string.Empty;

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

    /// <summary>The "poach" button of the specialist at <paramref name="index"/> in the trade data, or null.</summary>
    public Button? PoachButton(int index) => index >= 0 && index < ShownPoachRows ? _poach[index] : null;

    /// <summary>Why the specialist at <paramref name="index"/> cannot be poached now (empty when it can, or without the row).</summary>
    public string PoachReason(int index) => index >= 0 && index < ShownPoachRows && _poachReasons[index].Visible ? _poachReasons[index].Text : string.Empty;

    /// <summary>Shows the "Specialists" tab (<paramref name="specialists"/>) or the "Goods" tab.</summary>
    public void ShowTab(bool specialists)
    {
        ShowsSpecialistsTab = specialists;
        _goodsTab.SetPressedNoSignal(!specialists);
        _specialistsTab.SetPressedNoSignal(specialists);
        _goodsPage.Visible = !specialists;
        _specialistsPage.Visible = specialists;
        if (IsOpen)
        {
            Refresh();
        }
    }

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
        if (_refusal.Visible && Time.GetTicksMsec() - _refusalAtMsec > RefusalMsec)
        {
            _refusal.Visible = false;
        }
    }

    protected override void BuildContent(VBoxContainer column)
    {
        _refusal = UiKit.Label(string.Empty);
        _refusal.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _refusal.AddThemeColorOverride("font_color", UiTheme.Bad);
        _refusal.Visible = false;
        column.AddChild(_refusal);
        _header = UiKit.Label(string.Empty);
        _header.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_header);

        // Wave 3 (К11): how the market's prices move, in one line under the header.
        _note = UiKit.Label("ui.trade.memory");
        _note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _note.ThemeTypeVariation = UiTheme.Muted;
        column.AddChild(_note);
        _none = UiKit.Label("ui.trade.none");
        _none.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_none);

        var outer = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        outer.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        _body = outer;
        column.AddChild(outer);

        var tabs = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        tabs.AddThemeConstantOverride("separation", 6);
        var tabGroup = new ButtonGroup();
        _goodsTab = TabButton(tabs, tabGroup, "ui.trade.tab.goods", false);
        _specialistsTab = TabButton(tabs, tabGroup, "ui.trade.tab.specialists", true);
        outer.AddChild(tabs);

        var body = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        body.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        _goodsPage = body;
        outer.AddChild(body);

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

        var specialistsScroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            Visible = false,
        };
        var specialists = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        specialists.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        specialistsScroll.AddChild(specialists);
        _specialistsPage = specialistsScroll;
        outer.AddChild(specialistsScroll);

        _hireColumn = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _hireColumn.AddThemeConstantOverride("separation", 4);
        _hireColumn.AddChild(UiTheme.Label("ui.trade.specialists", UiTheme.Title));
        _noSpecialists = UiKit.Label("ui.trade.specialists.none");
        _hireColumn.AddChild(_noSpecialists);
        specialists.AddChild(_hireColumn);

        specialists.AddChild(new HSeparator());
        _poachColumn = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _poachColumn.AddThemeConstantOverride("separation", 4);
        _poachColumn.AddChild(UiTheme.Label("ui.trade.poach.title", UiTheme.Title));
        _poachHint = UiKit.Label(string.Empty);
        _poachHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _poachColumn.AddChild(_poachHint);
        specialists.AddChild(_poachColumn);
    }

    private Button TabButton(HBoxContainer parent, ButtonGroup group, string key, bool specialists)
    {
        var button = new Button
        {
            Text = Tr(key),
            ToggleMode = true,
            ButtonGroup = group,
            ButtonPressed = !specialists,
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(140, 36),
        };
        button.Pressed += () => ShowTab(specialists);
        parent.AddChild(button);
        return button;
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
        ShownPoachRows = 0;
        _seen = null;
    }

    protected override void Update(SimulationHost host)
    {
        CoreSimulation sim = host.Simulation;
        CaravanView? view = TradeView.Build(sim);
        _none.Visible = view is null;
        if (view is null)
        {
            SetLabel(_none, NoPartnerText(sim));
        }

        _header.Visible = view is not null;
        _note.Visible = view is not null;
        _body.Visible = view is not null;
        if (view is null)
        {
            ShownBuyRows = 0;
            ShownSellRows = 0;
            ShownSpecialists = 0;
            ShownPoachRows = 0;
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

        // Wave 6: a friend's town sells cheaper — say so, so the lower prices are no riddle.
        if (view.FriendDiscountPermille > 0)
        {
            header += "\n" + BuildingText.Format(this, "ui.trade.friend_discount", FactionsText.PercentOf(view.FriendDiscountPermille));
        }

        if (!string.Equals(header, _header.Text, StringComparison.Ordinal))
        {
            _header.Text = header;
        }

        int buyRows = 0;
        int sellRows = 0;
        foreach (TradeGoodView good in view.Goods)
        {
            // Wave 3 (К11): the market's price of a lot now (dearer as its stock runs low, cheaper as it fills), the town's mark and
            // what the chosen quantity really costs or brings (each unit moves the price).
            string name = ItemName(sim.Content, good.Item) + Mark(good);
            string lot = good.Lot > 1 ? BuildingText.Format(this, "ui.trade.per_lot", good.Lot) : string.Empty;
            Button buy = RowButton(_buy, _buyColumn, good.Item, true);
            buy.Visible = good.Carried || good.NotYet;
            if (good.Carried)
            {
                buyRows++;
                TradeRefusal buyRefusal = TradeRules.CheckBuy(sim, good.Item, Quantity, out int buyTotal);
                string row = BuildingText.Format(this, "ui.trade.buy_row", name, good.BuyPrice, good.Stock, Quantity, buyTotal, lot);
                if (buyRefusal == TradeRefusal.NoGold)
                {
                    row += "\n" + BuildingText.Format(this, "ui.trade.short_gold", buyTotal - view.Gold);
                }

                SetText(buy, row);
                Dim(buy, buyRefusal != TradeRefusal.None);
            }
            else if (good.NotYet)
            {
                buyRows++;
                SetText(buy, BuildingText.Format(this, "ui.trade.not_yet", name));
                Dim(buy, true);
            }

            Button sell = RowButton(_sell, _sellColumn, good.Item, false);
            sell.Visible = good.SellPrice > 0;
            if (good.SellPrice > 0)
            {
                sellRows++;
                TradeRefusal sellRefusal = TradeRules.CheckSell(sim, good.Item, Quantity, out int sellTotal);
                SetText(sell, BuildingText.Format(this, "ui.trade.sell_row", name, good.SellPrice, good.Owned, Quantity, sellTotal, lot));
                Dim(sell, sellRefusal != TradeRefusal.None);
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
                // Wave 4 (BUG-1, SIM-007): the button says why it is shut, a full house first of all.
                TradeRefusal refusal = TradeRules.CheckHire(sim, specialist.Profession, out _);
                Dim(_hire[i], refusal != TradeRefusal.None);
                _hire[i].TooltipText = refusal == TradeRefusal.None ? string.Empty : Tr("event.trade.refused." + TradeRefusals.NameOf(refusal));
            }
        }

        ShownSpecialists = view.Specialists.Count;
        _noSpecialists.Visible = view.Specialists.Count == 0;
        UpdatePoaching(sim);
    }

    // Without a partner: when the next caravan comes, or what stops it (Core's outlook), plus the hint about town markets.
    private string NoPartnerText(CoreSimulation sim)
    {
        TradeOutlook outlook = TradeView.Outlook(sim);
        CalendarDate when = sim.Calendar.At(outlook.Tick);
        string day = (when.Day + 1).ToString(CultureInfo.InvariantCulture);
        string time = string.Create(CultureInfo.InvariantCulture, $"{when.Hour:D2}:{when.Minute:D2}");
        string text = outlook.Coming
            ? BuildingText.Format(this, "ui.trade.coming", day, time)
            : outlook.Why.Length == 0
                ? BuildingText.Format(this, "ui.trade.next", day, time)
                : BuildingText.Format(this, "ui.trade.blocked", day, time, Tr("ui.trade.why." + outlook.Why));
        // Wave 4 (SIM-020): without a center no caravan comes and no town's market deals with the hero — say so, not "go to the market".
        bool center = Core.Buildings.Construction.FindCenter(sim) != Core.Entities.EntityId.None;
        return text + "\n" + Tr(center ? "ui.trade.none" : "ui.trade.none_no_center");
    }

    // The poaching rows: one per specialist of the trade data, with the price, how many the town has and why not (grey).
    private void UpdatePoaching(CoreSimulation sim)
    {
        if (sim.Content.Trade.Poaching is not { } poaching)
        {
            _poachColumn.Visible = false;
            ShownPoachRows = 0;
            return;
        }

        _poachColumn.Visible = true;
        int delta = sim.Content.TryGet(poaching.Reason, out RelationModifierDef reason) ? reason.Delta : 0;
        IReadOnlyList<PoachOffer> offers = PoachRules.Offers(sim);
        string hint = BuildingText.Format(this, "ui.trade.poach.hint", delta, poaching.RecentStepPercent, poaching.RecentDays, poaching.LimitCount,
            poaching.LimitDays, poaching.RefillDays);
        // Wave 6: a friend's town lets its specialists go cheaper — say so.
        int friend = offers.Select(o => o.FriendDiscountPermille).FirstOrDefault(d => d > 0);
        if (friend > 0)
        {
            hint += "\n" + BuildingText.Format(this, "ui.trade.poach.friend_discount", FactionsText.PercentOf(friend));
        }

        SetLabel(_poachHint, hint);
        while (_poach.Count < offers.Count)
        {
            int index = _poach.Count;
            Button button = UiKit.Button(string.Empty, () => Poach(index));
            button.Alignment = HorizontalAlignment.Left;
            Label why = UiKit.Label(string.Empty);
            why.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            why.Modulate = new Color(1, 1, 1, 0.55f);
            _poach.Add(button);
            _poachReasons.Add(why);
            _poachProfessions.Add(string.Empty);
            _poachColumn.AddChild(button);
            _poachColumn.AddChild(why);
        }

        for (int i = 0; i < _poach.Count; i++)
        {
            bool shown = i < offers.Count;
            _poach[i].Visible = shown;
            _poachReasons[i].Visible = shown && offers[i].Refusal != TradeRefusal.None;
            if (!shown)
            {
                continue;
            }

            PoachOffer offer = offers[i];
            _poachProfessions[i] = offer.Profession;
            string name = Tr("profession." + offer.Profession + ".name");
            SetText(_poach[i], offer.Refusal == TradeRefusal.NotInTown
                ? BuildingText.Format(this, "ui.trade.poach.unpriced", name)
                : BuildingText.Format(this, "ui.trade.poach.button", name, offer.Price, offer.Count));
            Dim(_poach[i], offer.Refusal != TradeRefusal.None);
            if (offer.Refusal != TradeRefusal.None)
            {
                SetLabel(_poachReasons[i], BuildingText.Format(this, "event.trade.refused." + TradeRefusals.NameOf(offer.Refusal), offer.Price));
            }
        }

        ShownPoachRows = offers.Count;
    }

    private static void SetLabel(Label label, string text)
    {
        if (!string.Equals(text, label.Text, StringComparison.Ordinal))
        {
            label.Text = text;
        }
    }

    private void Poach(int index)
    {
        if (Host is { IsRunning: true } host && index < ShownPoachRows)
        {
            host.Send(new PoachCommand(_poachProfessions[index]));
        }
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

    // "▼ cheap" or "▲ wanted" after a good the town has cheap or wants, or its price off the normal by a tenth or more.
    private string Mark(TradeGoodView good) =>
        good.Regional < 0 ? " " + Tr("ui.trade.cheap")
        : good.Regional > 0 ? " " + Tr("ui.trade.wanted")
        : good.PricePermille >= 1100 ? " " + Tr("ui.trade.dear")
        : good.PricePermille <= 900 ? " " + Tr("ui.trade.glut") : string.Empty;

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
            if (e.Sequence <= _lastTrade)
            {
                continue;
            }

            if (e.Kind == TradeEventKind.Refused)
            {
                _refusal.Text = BuildingText.Format(this, "ui.trade.refused_head", Describe(sim, e) ?? string.Empty);
                _refusal.Visible = true;
                _refusalAtMsec = Time.GetTicksMsec();
            }
            else if (e.Kind is TradeEventKind.Bought or TradeEventKind.Sold or TradeEventKind.Hired or TradeEventKind.Poached)
            {
                _refusal.Visible = false;
            }

            // Wave 1a: the director heralds a caravan on its way and writes the letter of one at the gate; no second toast then.
            bool covered = (e.Kind == TradeEventKind.CaravanSetOut && Cinema.MomentDirector.Covers(Cinema.MomentKind.CaravanSetOut))
                || (e.Kind == TradeEventKind.CaravanArrived && Cinema.MomentDirector.Covers(Cinema.MomentKind.CaravanArrived));
            if (!covered && Describe(sim, e) is { } text)
            {
                host.ShowToast(text);
            }
        }

        _lastTrade = world.LastTradeEventSequence;
    }

    /// <summary>The toast text of a trade event, or null for one without a toast.</summary>
    public string? Describe(CoreSimulation sim, TradeEvent e)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(e);
        string faction = FactionIds.IsAi(sim.Content, e.Faction) ? Tr("faction." + FactionIds.NameOf(sim.Content, e.Faction) + ".name") : string.Empty;
        return e.Kind switch
        {
            TradeEventKind.CaravanSetOut => BuildingText.Format(this, "event.trade.coming",
                Math.Max(1, e.Gold * (long)Core.Sim.Calendar.HoursPerDay * Core.Sim.Calendar.MinutesPerHour / Math.Max(1, sim.Calendar.TicksPerDay))),
            TradeEventKind.CaravanArrived => BuildingText.Format(this, "event.trade.arrived", faction),
            TradeEventKind.CaravanLeft => Tr(e.Reason == CaravanRules.LeftOnTime ? "event.trade.left" : "event.trade.left_alarm"),
            TradeEventKind.CaravanTurnedBack => Tr("event.trade.turned_back"),
            TradeEventKind.Bought => BuildingText.Format(this, "event.trade.bought", ItemName(sim.Content, e.Item), e.Count, e.Gold),
            TradeEventKind.Sold => BuildingText.Format(this, "event.trade.sold", ItemName(sim.Content, e.Item), e.Count, e.Gold),
            TradeEventKind.Hired => BuildingText.Format(this, "event.trade.hired", Tr("profession." + e.Item + ".name"), e.Gold),
            TradeEventKind.Poached => BuildingText.Format(this, "event.trade.poached", Tr("profession." + e.Item + ".name"), e.Gold, e.Count),
            TradeEventKind.Refused => BuildingText.Format(this, "event.trade.refused." + e.Reason, e.Gold),
            _ => null,
        };
    }
}
