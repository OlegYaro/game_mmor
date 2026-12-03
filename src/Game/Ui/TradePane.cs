using System.Globalization;
using Core.Content;
using Core.Economy;
using Core.Factions;
using Core.Sim;
using Core.Trade;
using Game.Sim;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Ui;

/// <summary>
/// The caravan and the exchange of the hub «Склад и торговля» (T; UI v2 wave 5, mockup 08_stock; M5 slices C2, C3, FR-ECO-07,
/// FR-NPC-14, FR-UI-04): the right half of the hub. On top the partner's banner — a caravan at the storage or the hero at the market of a
/// human town (the town first) — with what it is and the time it stays as a big clock, then our gold and the partner's; the goods in one
/// <see cref="KitList"/> (item, what we have, the prices, what is for sale; cheap in green, dear in amber) and the deal block on the
/// chosen row: a quantity (a stepper and ×1, ×10, ×50), «Купить» and «Продать» with the total in gold on each, and «До нормы» that
/// buys what the stock limit «держать» still lacks (buying 30 wood is three clicks: the hub, the row, the button). A press sends
/// <see cref="TradeBuyCommand"/> or <see cref="TradeSellCommand"/>; Core decides, a refusal shuts the button with its reason and also
/// comes back as a line on top (the pane reads <see cref="GameWorld.TradeEvents"/> by sequence, also while closed, so «a caravan
/// arrived» is a toast too). The caravan's masters are hired in «Назначения» (wave 4); poaching at a town's market lives in
/// <see cref="Masters"/>, the hub's tab «Мастера». Without a partner the banner says when the next caravan comes or why none does.
/// </summary>
public partial class TradePane : HubPane
{
    /// <summary>The quantities of the quick buttons.</summary>
    public static readonly int[] Quantities = [1, 10, 50];

    private const ulong RefusalMsec = 10_000;

    private readonly List<GoodRow> _rows = [];
    private readonly List<KitButton> _poach = [];
    private readonly List<string> _poachProfessions = [];
    private StatusLine _refusal = null!;
    private StatusLine _header = null!;
    private Label _bannerTitle = null!;
    private Label _bannerWhen = null!;
    private Label _clock = null!;
    private Label _none = null!;
    private Label _ourGold = null!;
    private Label _theirGold = null!;
    private Label _theirGoldTitle = null!;
    private VBoxContainer _goodsPage = null!;
    private KitList _goodsList = null!;
    private Label _dealTitle = null!;
    private Stepper _amount = null!;
    private KitButton _buy = null!;
    private KitButton _sell = null!;
    private KitButton _norm = null!;
    private VBoxContainer _poachColumn = null!;
    private Label _poachHint = null!;
    private Label _mastersNote = null!;
    private CoreSimulation? _seen;
    private string _chosen = string.Empty;
    private string _rowsShown = string.Empty;
    private int _chosenShown = -1;
    private int _normCount;
    private long _lastTrade;
    private ulong _refusalAtMsec;

    /// <summary>The chosen quantity.</summary>
    public int Quantity { get; private set; } = Quantities[0];

    /// <summary>Number of goods shown in the "buy" column (for the smoke test).</summary>
    public int ShownBuyRows { get; private set; }

    /// <summary>Number of goods shown with a price in the "sell" column.</summary>
    public int ShownSellRows { get; private set; }

    /// <summary>Number of poaching rows shown (one per specialist of the trade data while there is a partner).</summary>
    public int ShownPoachRows { get; private set; }

    /// <summary>The caravan line (empty without a caravan).</summary>
    public string HeaderText => _header.Visible ? _header.Text : string.Empty;

    /// <summary>The last refusal as shown on top (empty when none; it fades after 10 s or at the next deal).</summary>
    public string RefusalText => _refusal.Visible ? _refusal.Text : string.Empty;

    /// <summary>The text shown instead of the exchange without a partner (when the next caravan comes, or why none does).</summary>
    public string NoneText => _none.Visible ? _none.Text : string.Empty;

    /// <summary>True while the pane says that no caravan is there.</summary>
    public bool ShowsNoCaravan => _none.Visible;

    /// <summary>The item of the chosen row (empty before a row is chosen).</summary>
    public string ChosenItem => _chosen;

    /// <summary>The "To the norm" button of the deal block (buys what the stock limit of the chosen item still lacks).</summary>
    public KitButton NormButton => _norm;

    /// <summary>The goods list (smoke tests and shots).</summary>
    public KitList GoodsList => _goodsList;

    /// <summary>The stepper of the quantity (smoke tests type into it as the player does).</summary>
    public Stepper AmountStepper => _amount;

    /// <summary>
    /// The masters part of the hub (its tab «Мастера»): poaching at a town's market, and the note that the caravan's masters are hired in
    /// «Назначения». The hub places it; the pane keeps it up to date.
    /// </summary>
    public VBoxContainer Masters { get; private set; } = null!;

    /// <summary>The player asked for «Назначения» on the caravan's masters.</summary>
    public event Action? MastersRequested;

    /// <summary>Chooses the row of <paramref name="item"/> (nothing happens for an item that is not listed) and returns its "buy" button, or null.</summary>
    public KitButton? BuyButton(string item) => Pick(item) ? _buy : null;

    /// <summary>Chooses the row of <paramref name="item"/> and returns its "sell" button, or null when the item is not listed.</summary>
    public KitButton? SellButton(string item) => Pick(item) ? _sell : null;

    /// <summary>The "poach" button of the specialist at <paramref name="index"/> in the trade data, or null.</summary>
    public KitButton? PoachButton(int index) => index >= 0 && index < ShownPoachRows ? _poach[index] : null;

    /// <summary>Why the specialist at <paramref name="index"/> cannot be poached now (empty when it can, or without the row).</summary>
    public string PoachReason(int index) => index >= 0 && index < ShownPoachRows ? _poach[index].Reason : string.Empty;

    /// <summary>Chooses the quantity of a deal (1 to <see cref="TradeRules.MaxDealCount"/>).</summary>
    public void ChooseQuantity(int quantity)
    {
        Quantity = Math.Clamp(quantity, 1, TradeRules.MaxDealCount);
        _amount.SetValueNoSignal(Quantity);
        if (IsOpen)
        {
            Refresh();
        }
    }

    /// <summary>Chooses the row of <paramref name="item"/>; false when the item is not listed.</summary>
    public bool Pick(string item)
    {
        if (!_rows.Exists(r => string.Equals(r.Good.Item, item, StringComparison.Ordinal)))
        {
            return false;
        }

        _chosen = item;
        if (IsOpen)
        {
            Refresh();
        }

        return true;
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

    /// <inheritdoc/>
    protected override void Build()
    {
        ThemeTypeVariation = UiTheme.LooseColumn;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        _refusal = new StatusLine("Refusal", wrap: true) { Visible = false };
        AddChild(_refusal);
        AddChild(BuildBanner());
        _header = new StatusLine("Header", wrap: true);
        AddChild(_header);
        _none = UiTheme.Label(string.Empty, UiTheme.Muted);
        _none.Name = "None";
        _none.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_none);
        BuildGoodsPage();
        BuildMasters();
    }

    /// <inheritdoc/>
    protected override void OnBound()
    {
        foreach (KitButton button in _poach)
        {
            button.ReasonLine.QueueFree();
            button.QueueFree();
        }

        _rows.Clear();
        _poach.Clear();
        _poachProfessions.Clear();
        _chosen = string.Empty;
        _rowsShown = string.Empty;
        _chosenShown = -1;
        ShownBuyRows = 0;
        ShownSellRows = 0;
        ShownPoachRows = 0;
        _seen = null;
    }

    /// <inheritdoc/>
    protected override void Update(SimulationHost host)
    {
        CoreSimulation sim = host.Simulation;
        CaravanView? view = TradeView.Build(sim);
        _none.Visible = view is null;
        _header.Visible = view is not null;
        _goodsPage.Visible = view is not null;
        UpdatePoaching(sim, view is not null);
        if (view is null)
        {
            SetLabel(_none, NoPartnerText(sim));
            SetLabel(_bannerTitle, Tr("ui.trade.banner.none"));
            SetLabel(_bannerWhen, string.Empty);
            SetLabel(_clock, string.Empty);
            SetLabel(_ourGold, Treasury.GoldOf(sim).ToString(CultureInfo.InvariantCulture));
            SetLabel(_theirGold, "—");
            _rows.Clear();
            ShownBuyRows = 0;
            ShownSellRows = 0;
            return;
        }

        UpdateHeader(sim, view);
        UpdateGoods(sim, view);
        UpdateDeal(sim, view);
    }

    // The partner's banner: who and where, the time it stays as a big clock.
    private KitPanel BuildBanner()
    {
        var banner = new KitPanel("TradeBanner", PanelKind.Inset) { MouseFilter = MouseFilterEnum.Ignore };
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        row.AddChild(new TextureRect
        {
            Texture = WorkshopUi.WindowIcon("trade"),
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            CustomMinimumSize = new Vector2(Tok.IconXl, Tok.IconXl),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        });
        var who = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, ThemeTypeVariation = UiTheme.TightColumn, Alignment = BoxContainer.AlignmentMode.Center };
        _bannerTitle = UiTheme.Label(string.Empty, UiTheme.CapsLabel);
        _bannerTitle.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        who.AddChild(_bannerTitle);
        row.AddChild(who);
        var when = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, Alignment = BoxContainer.AlignmentMode.Center };
        _bannerWhen = UiTheme.Label(string.Empty, UiTheme.Muted, HorizontalAlignment.Right);
        _bannerWhen.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _clock = UiTheme.Label(string.Empty, UiTheme.Heading, HorizontalAlignment.Right);
        _clock.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        when.AddChild(_bannerWhen);
        when.AddChild(_clock);
        row.AddChild(when);
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        column.AddChild(row);
        var gold = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        gold.AddChild(GoldTile("ui.trade.gold.ours", out _ourGold, out _));
        gold.AddChild(GoldTile("ui.trade.gold.theirs", out _theirGold, out _theirGoldTitle));
        column.AddChild(gold);
        banner.AddChild(column);
        return banner;
    }

    private static KitPanel GoldTile(string key, out Label value, out Label title)
    {
        var tile = new KitPanel("Gold", PanelKind.Window) { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        row.AddChild(new TextureRect
        {
            Texture = WorkshopUi.ItemIcon(FoodSupply.TaxItem),
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            CustomMinimumSize = new Vector2(Tok.IconM, Tok.IconM),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        });
        title = UiTheme.Label(key, UiTheme.Muted);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        title.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(title);
        value = UiTheme.Label(string.Empty, UiTheme.AccentNumbers, HorizontalAlignment.Right);
        value.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        row.AddChild(value);
        tile.AddChild(row);
        return tile;
    }

    private void BuildGoodsPage()
    {
        _goodsPage = new VBoxContainer { Name = "GoodsPage", SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        AddChild(_goodsPage);
        _goodsList = new KitList(
            "Goods",
            [
                new KitColumn("ui.trade.col.item", 0, Expand: true),
                new KitColumn("ui.trade.col.have", Tok.IconXl),
                new KitColumn("ui.trade.buy", Tok.IconXl + Tok.SpaceL),
                new KitColumn("ui.trade.sell", Tok.IconXl + Tok.SpaceL),
                new KitColumn("ui.trade.col.stock", Tok.IconXl + Tok.SpaceXl),
            ],
            "ui.trade.goods.none")
        {
            CustomMinimumSize = new Vector2(0, Tok.RowHeight * 6),
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        _goodsList.RowPressed += OnRowPressed;
        _goodsPage.AddChild(_goodsList);

        var deal = new KitPanel("Deal", PanelKind.Inset);
        var column = new VBoxContainer { Name = "DealColumn", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        deal.AddChild(column);
        var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        _dealTitle = UiTheme.Label(string.Empty, UiTheme.Strong);
        _dealTitle.Name = "DealTitle";
        _dealTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _dealTitle.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        top.AddChild(_dealTitle);
        _amount = new Stepper("Amount", 1, TradeRules.MaxDealCount, 1);
        _amount.ValueChanged += value => ChooseQuantity((int)value);
        top.AddChild(_amount);
        foreach (int preset in Quantities)
        {
            int chosen = preset;
            var button = new KitButton("Quantity" + preset.ToString(CultureInfo.InvariantCulture), ButtonKind.Ghost, "×" + preset.ToString(CultureInfo.InvariantCulture));
            button.Pressed += () => ChooseQuantity(chosen);
            top.AddChild(button);
        }

        column.AddChild(top);
        var actions = new HBoxContainer { Name = "Actions", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        _buy = new KitButton("Buy", ButtonKind.Primary, "ui.trade.buy") { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _buy.Pressed += () => Deal(true);
        _sell = new KitButton("Sell", ButtonKind.Secondary, "ui.trade.sell");
        _sell.Pressed += () => Deal(false);
        _norm = new KitButton("Norm", ButtonKind.Secondary, "ui.trade.norm.idle");
        _norm.Pressed += BuyToNorm;
        actions.AddChild(_buy);
        actions.AddChild(_sell);
        actions.AddChild(_norm);
        column.AddChild(actions);
        column.AddChild(_buy.ReasonLine);
        column.AddChild(_sell.ReasonLine);
        _goodsPage.AddChild(deal);
    }

    // The hub's tab «Мастера»: the caravan's masters live in «Назначения»; poaching at a town's market stays here.
    private void BuildMasters()
    {
        Masters = new VBoxContainer { Name = "Masters", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.LooseColumn, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var caravan = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        _mastersNote = UiTheme.Label("ui.trade.masters.note", UiTheme.Muted);
        _mastersNote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _mastersNote.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        caravan.AddChild(_mastersNote);
        var assign = new KitButton("MastersAssign", ButtonKind.Secondary, "ui.trade.masters.assign");
        assign.SetKey("J");
        assign.Pressed += () => MastersRequested?.Invoke();
        caravan.AddChild(assign);
        Masters.AddChild(caravan);
        _poachColumn = new VBoxContainer { Name = "Poach", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        _poachColumn.AddChild(new KitHeader("PoachHead", "ui.trade.poach.title"));
        _poachHint = UiTheme.Label(string.Empty, UiTheme.Muted);
        _poachHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _poachColumn.AddChild(_poachHint);
        Masters.AddChild(_poachColumn);
    }

    private void UpdateHeader(CoreSimulation sim, CaravanView view)
    {
        long ticksPerHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
        long minutes = view.TicksLeft * 60 / ticksPerHour;
        string left = string.Create(CultureInfo.InvariantCulture, $"{minutes / 60}:{minutes % 60:D2}");
        string race = Tr("faction." + view.RaceId + ".name");
        bool town = view.Kind == TradePartnerKind.Town;
        string header = town
            ? BuildingText.Format(this, "ui.trade.town", race, left, view.Gold, view.Purse)
            : BuildingText.Format(this, "ui.trade.caravan", race, left, view.Gold, view.Purse);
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
            _header.Set(view.Closed != TradeRefusal.None ? StatusKind.Warn : StatusKind.Info, header);
        }

        SetLabel(_bannerTitle, BuildingText.Format(this, town ? "ui.trade.banner.town" : "ui.trade.banner.caravan", race));
        SetLabel(_bannerWhen, Tr(town ? "ui.trade.banner.refill" : "ui.trade.banner.leaves"));
        SetLabel(_clock, left);
        SetLabel(_ourGold, view.Gold.ToString(CultureInfo.InvariantCulture));
        SetLabel(_theirGold, view.Purse.ToString(CultureInfo.InvariantCulture));
        SetLabel(_theirGoldTitle, Tr(town ? "ui.trade.gold.market" : "ui.trade.gold.theirs"));
    }

    // The list of goods: one row per good the partner sells, buys or will sell later; rebuilt only when what it shows changes.
    private void UpdateGoods(CoreSimulation sim, CaravanView view)
    {
        _rows.Clear();
        int buyRows = 0;
        int sellRows = 0;
        foreach (TradeGoodView good in view.Goods)
        {
            bool sells = good.SellPrice > 0;
            if (!good.Carried && !good.NotYet && !sells)
            {
                continue;
            }

            buyRows += good.Carried || good.NotYet ? 1 : 0;
            sellRows += sells ? 1 : 0;
            string lot = good.Lot > 1 ? BuildingText.Format(this, "ui.trade.per_lot", good.Lot) : string.Empty;
            string name = ItemName(sim.Content, good.Item) + lot + Mark(good);
            string[] cells =
            [
                name,
                good.Owned.ToString(CultureInfo.InvariantCulture),
                good.Carried ? good.BuyPrice.ToString(CultureInfo.InvariantCulture) : "—",
                sells ? good.SellPrice.ToString(CultureInfo.InvariantCulture) : "—",
                good.Carried ? good.Stock.ToString(CultureInfo.InvariantCulture) : good.NotYet ? "…" : "—",
            ];
            _rows.Add(new GoodRow(good, cells, BuyVariation(good), SellVariation(good)));
        }

        ShownBuyRows = buyRows;
        ShownSellRows = sellRows;
        if (_rows.Count > 0 && !_rows.Exists(r => string.Equals(r.Good.Item, _chosen, StringComparison.Ordinal)))
        {
            _chosen = _rows[0].Good.Item;
        }

        string shown = string.Join('\u001f', _rows.Select(r => string.Join('|', r.Cells) + r.BuyVariation + r.SellVariation));
        int chosen = _rows.FindIndex(r => string.Equals(r.Good.Item, _chosen, StringComparison.Ordinal));
        if (!string.Equals(shown, _rowsShown, StringComparison.Ordinal))
        {
            _rowsShown = shown;
            _goodsList.SetItems(_rows.Count, FillRow);
            _chosenShown = -1;
        }

        if (chosen != _chosenShown)
        {
            _chosenShown = chosen;
            _goodsList.Choose(chosen);
        }
    }

    private void FillRow(ListRow row, int index)
    {
        GoodRow good = _rows[index];
        row.SetCell(0, good.Cells[0]);
        row.SetCell(1, good.Cells[1], good.Good.Owned > 0 ? null : UiTheme.Muted);
        row.SetCell(2, good.Cells[2], good.BuyVariation);
        row.SetCell(3, good.Cells[3], good.SellVariation);
        row.SetCell(4, good.Cells[4]);
    }

    // The deal block on the chosen row: buy, sell and to the norm, each with its total or the reason it is shut.
    private void UpdateDeal(CoreSimulation sim, CaravanView view)
    {
        int at = _rows.FindIndex(r => string.Equals(r.Good.Item, _chosen, StringComparison.Ordinal));
        if (at < 0)
        {
            SetLabel(_dealTitle, Tr("ui.trade.pick"));
            Shut(_buy, Tr("ui.trade.buy"), Tr("ui.trade.pick"));
            Shut(_sell, Tr("ui.trade.sell"), Tr("ui.trade.pick"));
            Shut(_norm, Tr("ui.trade.norm.idle"), Tr("ui.trade.pick"));
            _normCount = 0;
            return;
        }

        TradeGoodView good = _rows[at].Good;
        string name = ItemName(sim.Content, good.Item);
        string lot = good.Lot > 1 ? BuildingText.Format(this, "ui.trade.per_lot", good.Lot) : string.Empty;
        SetLabel(_dealTitle, name + lot + Mark(good));

        if (good.Carried)
        {
            TradeRefusal refusal = TradeRules.CheckBuy(sim, good.Item, Quantity, out int total);
            Set(_buy, BuildingText.Format(this, "ui.trade.deal.buy", Quantity, total), refusal, total, view.Gold);
        }
        else
        {
            Shut(_buy, Tr("ui.trade.buy"), good.NotYet ? BuildingText.Format(this, "ui.trade.not_yet", name) : Tr("ui.trade.buy.none"));
        }

        if (good.SellPrice > 0)
        {
            TradeRefusal refusal = TradeRules.CheckSell(sim, good.Item, Quantity, out int total);
            Set(_sell, BuildingText.Format(this, "ui.trade.deal.sell", Quantity, total), refusal, total, view.Gold);
        }
        else
        {
            Shut(_sell, Tr("ui.trade.sell"), Tr("ui.trade.sell.none"));
        }

        UpdateNorm(sim, good, view);
    }

    // "To the norm": what the stock limit of the item's storage lacks, as many as the caravan has.
    private void UpdateNorm(CoreSimulation sim, TradeGoodView good, CaravanView view)
    {
        _normCount = 0;
        string idle = Tr("ui.trade.norm.idle");
        if (!good.Carried || !sim.Content.TryGetId(good.Item, out DefId id))
        {
            Shut(_norm, idle, Tr("ui.trade.buy.none"));
            return;
        }

        int limit = StockLimits.IndexOf(sim.Content, id);
        long target = limit < 0 ? -1 : StockLimits.Target(sim, limit);
        if (target < 0)
        {
            Shut(_norm, idle, Tr("ui.trade.norm.none"));
            return;
        }

        long lacking = target - StockLimits.Stored(sim, limit);
        int food = sim.Content.Get<ItemDef>(id).FoodValue;
        long items = sim.Content.Labor.StockLimits[limit].IsFoodDays && food > 0 ? (lacking + food - 1) / food : lacking;
        if (items < 1)
        {
            Shut(_norm, idle, Tr("ui.trade.norm.ok"));
            return;
        }

        _normCount = (int)Math.Min(Math.Min(items, good.Stock), TradeRules.MaxDealCount);
        if (_normCount < 1)
        {
            Shut(_norm, idle, Tr("event.trade.refused.no_stock"));
            return;
        }

        TradeRefusal refusal = TradeRules.CheckBuy(sim, good.Item, _normCount, out int total);
        Set(_norm, BuildingText.Format(this, "ui.trade.norm", _normCount, total), refusal, total, view.Gold);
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

    // The poaching rows: one per specialist of the trade data while there is a partner, with the price, how many the town has and why not.
    private void UpdatePoaching(CoreSimulation sim, bool partner)
    {
        if (sim.Content.Trade.Poaching is not { } poaching || !partner)
        {
            _poachColumn.Visible = sim.Content.Trade.Poaching is not null;
            SetLabel(_poachHint, Tr("ui.trade.poach.no_partner"));
            for (int i = 0; i < _poach.Count; i++)
            {
                _poach[i].Visible = false;
                _poach[i].ReasonLine.Visible = false;
            }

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
            var button = new KitButton("Poach" + index.ToString(CultureInfo.InvariantCulture), ButtonKind.Secondary) { Alignment = HorizontalAlignment.Left };
            button.Pressed += () => Poach(index);
            _poach.Add(button);
            _poachProfessions.Add(string.Empty);
            _poachColumn.AddChild(button);
            _poachColumn.AddChild(button.ReasonLine);
        }

        for (int i = 0; i < _poach.Count; i++)
        {
            bool shown = i < offers.Count;
            _poach[i].Visible = shown;
            if (!shown)
            {
                _poach[i].ReasonLine.Visible = false;
                continue;
            }

            PoachOffer offer = offers[i];
            _poachProfessions[i] = offer.Profession;
            string name = Tr("profession." + offer.Profession + ".name");
            SetText(_poach[i], offer.Refusal == TradeRefusal.NotInTown
                ? BuildingText.Format(this, "ui.trade.poach.unpriced", name)
                : BuildingText.Format(this, "ui.trade.poach.button", name, offer.Price, offer.Count));
            Gate(_poach[i], offer.Refusal, offer.Price);
        }

        ShownPoachRows = offers.Count;
    }

    // A deal button with its text and total: shut with Core's reason when the deal would be refused.
    private void Set(KitButton button, string text, TradeRefusal refusal, int total, int gold)
    {
        SetText(button, text);
        if (refusal == TradeRefusal.None)
        {
            Unlock(button);
            return;
        }

        string reason = refusal == TradeRefusal.NoGold
            ? BuildingText.Format(this, "ui.trade.short_gold", total - gold)
            : BuildingText.Format(this, "event.trade.refused." + TradeRefusals.NameOf(refusal), total);
        Lock(button, reason);
    }

    // A button of a poaching: open, or shut with Core's refusal as its reason.
    private void Gate(KitButton button, TradeRefusal refusal, int price)
    {
        if (refusal == TradeRefusal.None)
        {
            Unlock(button);
        }
        else
        {
            Lock(button, BuildingText.Format(this, "event.trade.refused." + TradeRefusals.NameOf(refusal), price));
        }
    }

    private void Shut(KitButton button, string text, string reason)
    {
        SetText(button, text);
        Lock(button, reason);
    }

    private static void Unlock(KitButton button)
    {
        if (button.Disabled || button.Reason.Length > 0)
        {
            button.Enable();
        }
    }

    private static void Lock(KitButton button, string reason)
    {
        if (!button.Disabled || !string.Equals(button.Reason, reason, StringComparison.Ordinal))
        {
            button.Disable(reason);
        }
    }

    private static void SetLabel(Label label, string text)
    {
        if (!string.Equals(text, label.Text, StringComparison.Ordinal))
        {
            label.Text = text;
        }
    }

    private static void SetText(Button button, string text)
    {
        if (!string.Equals(text, button.Text, StringComparison.Ordinal))
        {
            button.Text = text;
        }
    }

    // "▼ cheap" or "▲ wanted" after a good the town has cheap or wants, or its price off the normal by a tenth or more.
    private string Mark(TradeGoodView good) =>
        good.Regional < 0 ? " " + Tr("ui.trade.cheap")
        : good.Regional > 0 ? " " + Tr("ui.trade.wanted")
        : good.PricePermille >= 1100 ? " " + Tr("ui.trade.dear")
        : good.PricePermille <= 900 ? " " + Tr("ui.trade.glut") : string.Empty;

    // The price to pay is good news when it is low, bad news when it is high; the price to get is the other way round.
    private static string? BuyVariation(TradeGoodView good) =>
        !good.Carried ? UiTheme.Muted
        : good.Regional < 0 || good.PricePermille <= 900 ? UiTheme.GoodText
        : good.Regional > 0 || good.PricePermille >= 1100 ? UiTheme.WarnText : null;

    private static string? SellVariation(TradeGoodView good) =>
        good.SellPrice <= 0 ? UiTheme.Muted
        : good.Regional > 0 || good.PricePermille >= 1100 ? UiTheme.GoodText
        : good.Regional < 0 || good.PricePermille <= 900 ? UiTheme.WarnText : null;

    private string ItemName(ContentCatalog content, string item) =>
        content.TryGet(item, out ItemDef def) ? Tr(def.EffectiveNameKey) : item;

    private void OnRowPressed(int index)
    {
        if (index >= 0 && index < _rows.Count)
        {
            _chosen = _rows[index].Good.Item;
            Refresh();
        }
    }

    private void Deal(bool buy)
    {
        if (Host is not { IsRunning: true } host || _chosen.Length == 0)
        {
            return;
        }

        host.Send(buy ? new TradeBuyCommand(_chosen, Quantity) : new TradeSellCommand(_chosen, Quantity));
    }

    private void BuyToNorm()
    {
        if (Host is { IsRunning: true } host && _chosen.Length > 0 && _normCount > 0)
        {
            host.Send(new TradeBuyCommand(_chosen, _normCount));
        }
    }

    private void Poach(int index)
    {
        if (Host is { IsRunning: true } host && index < ShownPoachRows)
        {
            host.Send(new PoachCommand(_poachProfessions[index]));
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
                _refusal.Set(StatusKind.Bad, BuildingText.Format(this, "ui.trade.refused_head", Describe(sim, e) ?? string.Empty));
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

    private sealed record GoodRow(TradeGoodView Good, string[] Cells, string? BuyVariation, string? SellVariation);
}
