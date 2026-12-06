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
/// The caravan and the exchange of the page «Склад» in the window «Город» (K; UI v2 wave 5, mockup 08_stock; M5 slice C2, FR-ECO-07,
/// FR-UI-04): the right half of the page. On top the caravan's banner — who it is and the time it stays as a big clock, then our gold (step 2
/// wave 2.6c, CUT-33: the one caravan line; a friend's discount stands under it); the goods in
/// one <see cref="KitList"/> (item, what we have, the constant prices per ten to buy and to sell; step 2 wave 2.4б, CUT-12) and the deal
/// block on the chosen row: a quantity (a stepper and ×1, ×10, ×50), «Купить» and «Продать» with the total in gold on each, and «До
/// нормы» that buys what the stock limit «держать» still lacks (buying 30 wood is three clicks: the hub, the stepper, the button). Every
/// press sends the one <see cref="TradeCommand"/> (+n buys, −n sells); Core decides, a refusal shuts the button with its reason and also
/// comes back as a line on top (the pane reads <see cref="GameWorld.TradeEvents"/> by sequence, also while closed, so «a caravan
/// arrived» is a toast too). Without a caravan the banner says when the next one comes or why none does.
/// </summary>
public partial class TradePane : HubPane
{
    /// <summary>The quantities of the quick buttons.</summary>
    public static readonly int[] Quantities = [1, 10, 50];

    private const ulong RefusalMsec = 10_000;

    private readonly List<GoodRow> _rows = [];
    private StatusLine _refusal = null!;
    private StatusLine _discount = null!;
    private Label _bannerTitle = null!;
    private Label _bannerWhen = null!;
    private Label _clock = null!;
    private Label _none = null!;
    private Label _ourGold = null!;
    private VBoxContainer _goodsPage = null!;
    private KitList _goodsList = null!;
    private Label _dealTitle = null!;
    private Stepper _amount = null!;
    private KitButton _buy = null!;
    private KitButton _sell = null!;
    private KitButton _norm = null!;
    private CoreSimulation? _seen;
    private string _chosen = string.Empty;
    private string _rowsShown = string.Empty;
    private int _chosenShown = -1;
    private int _normCount;
    private long _lastTrade;
    private ulong _refusalAtMsec;

    /// <summary>The chosen quantity.</summary>
    public int Quantity { get; private set; } = Quantities[0];

    /// <summary>Number of goods shown with a price in the "buy" column (for the smoke test).</summary>
    public int ShownBuyRows { get; private set; }

    /// <summary>Number of goods shown with a price in the "sell" column.</summary>
    public int ShownSellRows { get; private set; }

    /// <summary>The caravan line, the banner's title (empty without a caravan).</summary>
    public string HeaderText => _none.Visible ? string.Empty : _bannerTitle.Text;

    /// <summary>The last refusal as shown on top (empty when none; it fades after 10 s or at the next deal).</summary>
    public string RefusalText => _refusal.Visible ? _refusal.Text : string.Empty;

    /// <summary>The text shown instead of the exchange without a caravan (when the next one comes, or why none does).</summary>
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

    /// <summary>Chooses the row of <paramref name="item"/> (nothing happens for an item that is not listed) and returns its "buy" button, or null.</summary>
    public KitButton? BuyButton(string item) => Pick(item) ? _buy : null;

    /// <summary>Chooses the row of <paramref name="item"/> and returns its "sell" button, or null when the item is not listed.</summary>
    public KitButton? SellButton(string item) => Pick(item) ? _sell : null;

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
        _discount = new StatusLine("Discount", wrap: true) { Visible = false };
        AddChild(_discount);
        _none = UiTheme.Label(string.Empty, UiTheme.Muted);
        _none.Name = "None";
        _none.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_none);
        BuildGoodsPage();
    }

    /// <inheritdoc/>
    protected override void OnBound()
    {
        _rows.Clear();
        _chosen = string.Empty;
        _rowsShown = string.Empty;
        _chosenShown = -1;
        ShownBuyRows = 0;
        ShownSellRows = 0;
        _seen = null;
    }

    /// <inheritdoc/>
    protected override void Update(SimulationHost host)
    {
        CoreSimulation sim = host.Simulation;
        CaravanView? view = TradeView.Build(sim);
        _none.Visible = view is null;
        _goodsPage.Visible = view is not null;
        if (view is null)
        {
            SetLabel(_none, NoPartnerText(sim));
            SetLabel(_bannerTitle, Tr("ui.trade.banner.none"));
            SetLabel(_bannerWhen, string.Empty);
            SetLabel(_clock, string.Empty);
            SetLabel(_ourGold, Treasury.GoldOf(sim).ToString(CultureInfo.InvariantCulture));
            _discount.Visible = false;
            _rows.Clear();
            ShownBuyRows = 0;
            ShownSellRows = 0;
            return;
        }

        UpdateHeader(sim, view);
        UpdateGoods(sim, view);
        UpdateDeal(sim, view);
    }

    // The caravan's banner: who and where, the time it stays as a big clock, our gold.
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
        column.AddChild(GoldTile("ui.trade.gold.ours", out _ourGold));
        banner.AddChild(column);
        return banner;
    }

    private static KitPanel GoldTile(string key, out Label value)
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
        Label title = UiTheme.Label(key, UiTheme.Muted);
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
                new KitColumn("ui.trade.col.buy", Tok.IconXl + Tok.SpaceXl),
                new KitColumn("ui.trade.col.sell", Tok.IconXl + Tok.SpaceXl),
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
        _buy.Pressed += () => Deal(Quantity);
        _sell = new KitButton("Sell", ButtonKind.Secondary, "ui.trade.sell");
        _sell.Pressed += () => Deal(-Quantity);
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

    private void UpdateHeader(CoreSimulation sim, CaravanView view)
    {
        long ticksPerHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
        long minutes = view.TicksLeft * 60 / ticksPerHour;
        string left = string.Create(CultureInfo.InvariantCulture, $"{minutes / 60}:{minutes % 60:D2}");
        string race = Tr("faction." + view.RaceId + ".name");

        // Wave 6: a friend's caravan sells cheaper — say so, so the lower prices are no riddle (the banner says the rest).
        _discount.Visible = view.FriendDiscountPermille > 0;
        string discount = _discount.Visible ? BuildingText.Format(this, "ui.trade.friend_discount", FactionsText.PercentOf(view.FriendDiscountPermille)) : string.Empty;
        if (_discount.Visible && !string.Equals(discount, _discount.Text, StringComparison.Ordinal))
        {
            _discount.Set(StatusKind.Info, discount);
        }

        SetLabel(_bannerTitle, BuildingText.Format(this, "ui.trade.banner.caravan", race));
        SetLabel(_bannerWhen, Tr("ui.trade.banner.leaves"));
        SetLabel(_clock, left);
        SetLabel(_ourGold, view.Gold.ToString(CultureInfo.InvariantCulture));
    }

    // The list of goods: one row per good of the trade data, with the constant prices per ten; rebuilt only when what it shows changes.
    private void UpdateGoods(CoreSimulation sim, CaravanView view)
    {
        _rows.Clear();
        int buyRows = 0;
        int sellRows = 0;
        foreach (TradeGoodView good in view.Goods)
        {
            bool sells = good.SellPrice > 0;
            buyRows += good.NotYet ? 0 : 1;
            sellRows += sells ? 1 : 0;
            string[] cells =
            [
                ItemName(sim.Content, good.Item),
                good.Owned.ToString(CultureInfo.InvariantCulture),
                good.NotYet ? "…" : good.BuyPrice.ToString(CultureInfo.InvariantCulture),
                sells ? good.SellPrice.ToString(CultureInfo.InvariantCulture) : "—",
            ];
            _rows.Add(new GoodRow(good, cells));
        }

        ShownBuyRows = buyRows;
        ShownSellRows = sellRows;
        if (_rows.Count > 0 && !_rows.Exists(r => string.Equals(r.Good.Item, _chosen, StringComparison.Ordinal)))
        {
            _chosen = _rows[0].Good.Item;
        }

        string shown = string.Join('\u001f', _rows.Select(r => string.Join('|', r.Cells)));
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
        row.SetCell(2, good.Cells[2], good.Good.NotYet ? UiTheme.Muted : null);
        row.SetCell(3, good.Cells[3], good.Good.SellPrice > 0 ? null : UiTheme.Muted);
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
        SetLabel(_dealTitle, name);
        if (good.NotYet)
        {
            Shut(_buy, Tr("ui.trade.buy"), BuildingText.Format(this, "ui.trade.not_yet", name));
        }
        else
        {
            TradeRefusal refusal = TradeRules.Check(sim, good.Item, Quantity, out int total);
            Set(_buy, BuildingText.Format(this, "ui.trade.deal.buy", Quantity, total), refusal, total, view.Gold);
        }

        if (good.SellPrice > 0)
        {
            TradeRefusal refusal = TradeRules.Check(sim, good.Item, -Quantity, out int total);
            Set(_sell, BuildingText.Format(this, "ui.trade.deal.sell", Quantity, total), refusal, total, view.Gold);
        }
        else
        {
            Shut(_sell, Tr("ui.trade.sell"), Tr("ui.trade.sell.none"));
        }

        UpdateNorm(sim, good, view, name);
    }

    // "To the norm": what the stock limit of the item's storage lacks.
    private void UpdateNorm(CoreSimulation sim, TradeGoodView good, CaravanView view, string name)
    {
        _normCount = 0;
        string idle = Tr("ui.trade.norm.idle");
        if (good.NotYet || !sim.Content.TryGetId(good.Item, out DefId id))
        {
            Shut(_norm, idle, BuildingText.Format(this, "ui.trade.not_yet", name));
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

        _normCount = (int)Math.Min(items, TradeRules.MaxDealCount);
        TradeRefusal refusal = TradeRules.Check(sim, good.Item, _normCount, out int total);
        Set(_norm, BuildingText.Format(this, "ui.trade.norm", _normCount, total), refusal, total, view.Gold);
    }

    // Without a caravan: when the next one comes, or what stops it (Core's outlook).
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
        // Wave 4 (SIM-020): without a center no caravan comes — say so.
        bool center = Core.Buildings.Construction.FindCenter(sim) != Core.Entities.EntityId.None;
        return text + "\n" + Tr(center ? "ui.trade.none" : "ui.trade.none_no_center");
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

    // One command both ways (step 2 wave 2.4б, CUT-12): +n buys, −n sells.
    private void Deal(int count)
    {
        if (Host is not { IsRunning: true } host || _chosen.Length == 0)
        {
            return;
        }

        host.Send(new TradeCommand(_chosen, count));
    }

    private void BuyToNorm()
    {
        if (Host is { IsRunning: true } host && _chosen.Length > 0 && _normCount > 0)
        {
            host.Send(new TradeCommand(_chosen, _normCount));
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
            else if (e.Kind is TradeEventKind.Bought or TradeEventKind.Sold)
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
            TradeEventKind.Refused => BuildingText.Format(this, "event.trade.refused." + e.Reason, e.Gold),
            _ => null,
        };
    }

    private sealed record GoodRow(TradeGoodView Good, string[] Cells);
}
