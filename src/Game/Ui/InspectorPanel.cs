using System.Globalization;
using System.Text;
using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Jobs;
using Core.Sim;
using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// Panel of the selected building, right above the minimap (FR-BUILD-09, FR-BUILD-12, FR-BUILD-13): a title bar with the
/// building's picture, name and a close cross, level, state
/// with progress, a storage's stock and the settlement's stock limits (<see cref="StockLimitList"/>, wave 1b), and the
/// orders upgrade (for a wall segment also "upgrade the line", <see cref="WallLines.Plan"/>), move, demolish (with a confirmation that shows the refund)
/// and cancel, and for a building where residents work the "Work" block (<c>InspectorPanel.Work.cs</c>). Whether an order is possible is answered by Core (<see cref="Construction.CheckUpgrade"/>,
/// <see cref="Construction.CheckDemolish"/>); this panel only shows the answer and sends the command through
/// <see cref="SimulationHost.Send"/>. Refusals of the commands themselves come back as toasts (<see cref="BuildingMessages"/>).
/// </summary>
public partial class InspectorPanel : PanelContainer
{
    private const int FramesPerRefresh = 3;
    private const int PanelWidth = MinimapLayout.SlotWidth;

    /// <summary>Gap between the panel's bottom and the screen bottom: the minimap slot and a margin stay free.</summary>
    public const int BottomClear = MinimapLayout.SlotHeight + MinimapLayout.Margin + UiTheme.SpaceM;
    private const int PermilleOfWhole = 1000;

    private readonly StringBuilder _text = new();
    private SimulationHost? _host;
    private Label _title = null!;
    private TextureRect _icon = null!;
    private Bar _bar = null!;
    private StatusLine _state = null!;
    private Label _info = null!;
    private Label _progress = null!;
    private Label _stock = null!;
    private StockLimitList _gather = null!;
    private Label _upgradeInfo = null!;
    private Label _upgradeLineInfo = null!;
    private Label _demolishInfo = null!;
    private Label _cancelInfo = null!;
    private int _frame;

    /// <summary>The player asked to move the building (the owner starts the build mode in move mode).</summary>
    public event Action<EntityId>? MoveRequested;

    /// <summary>The shown building, or <see cref="EntityId.None"/> when the panel is closed.</summary>
    public EntityId Selected { get; private set; }

    /// <summary>Raised by the Close button; the owner clears the selection, which hides the panel.</summary>
    public event Action? CloseRequested;

    /// <summary>The "Upgrade" button.</summary>
    public Button UpgradeButton { get; private set; } = null!;

    /// <summary>The "Upgrade the line" button of a wall segment (<see cref="UpgradeWallLineCommand"/>).</summary>
    public Button UpgradeLineButton { get; private set; } = null!;

    /// <summary>The line under the upgrade-the-line button: the whole line's cost and how far the materials go.</summary>
    public string UpgradeLineInfoText => _upgradeLineInfo.Text;

    /// <summary>The "Move" button.</summary>
    public Button MoveButton { get; private set; } = null!;

    /// <summary>The "Demolish" button.</summary>
    public Button DemolishButton { get; private set; } = null!;

    /// <summary>The "Cancel" button (construction, upgrade, move).</summary>
    public Button CancelButton { get; private set; } = null!;

    /// <summary>The gathering toggles shown for a storage (24.10.2026, P-77).</summary>
    public StockLimitList LimitList => _gather;

    /// <summary>The translated title (building name).</summary>
    public string TitleText => _title.Text;

    /// <summary>The level / state line (with the owner for a foreign building).</summary>
    public string InfoText => _info.Text;

    /// <summary>The line under the upgrade button: the extra cost or the reason it is grey.</summary>
    public string UpgradeInfoText => _upgradeInfo.Text;

    /// <summary>The line under the demolish button: the refund or the reason it is grey.</summary>
    public string DemolishInfoText => _demolishInfo.Text;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        SetAnchorsPreset(LayoutPreset.BottomRight);
        OffsetLeft = -MinimapLayout.Margin - PanelWidth;
        OffsetRight = -MinimapLayout.Margin;
        OffsetBottom = -BottomClear;
        OffsetTop = -BottomClear;
        GrowHorizontal = GrowDirection.Begin;
        GrowVertical = GrowDirection.Begin;
        CustomMinimumSize = new Vector2(PanelWidth, 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        // The head (iteration 2, В14): the art of the building at the Kit's xl size, its name and level, the close cross; under it
        // the state as one status line.
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _icon = BuildingArt.Icon(new Vector2(Tok.IconXl + Tok.SpaceXl, Tok.IconXl));
        head.AddChild(_icon);
        var titles = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, ThemeTypeVariation = UiTheme.TightColumn };
        _title = UiTheme.Label(string.Empty, UiTheme.Title);
        _info = UiTheme.Label(string.Empty, UiTheme.Muted);
        _info.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        titles.AddChild(_title);
        titles.AddChild(_info);
        head.AddChild(titles);
        var close = new KitButton("InspectorClose", ButtonKind.Icon, "×") { TooltipText = "ui.inspector.close", SizeFlagsVertical = SizeFlags.ShrinkBegin };
        close.Pressed += () => CloseRequested?.Invoke();
        head.AddChild(close);
        column.AddChild(head);
        _state = new StatusLine("InspectorState", wrap: true);
        column.AddChild(_state);
        _bar = new Bar("InspectorProgress", BarKind.Neutral) { MouseFilter = MouseFilterEnum.Ignore };
        column.AddChild(_bar);
        _progress = Wrapped(small: true);
        _stock = Wrapped();
        column.AddChild(_progress);
        column.AddChild(_stock);
        _gather = StockLimitList.Create(() => _host);
        column.AddChild(_gather);
        column.AddChild(BuildWork());
        column.AddChild(BuildSiege());
        column.AddChild(BuildLadder());
        column.AddChild(new HSeparator());

        UpgradeButton = UiKit.Button("ui.inspector.upgrade", OnUpgrade);
        UpgradeButton.ThemeTypeVariation = UiTheme.AccentButton;
        _upgradeInfo = Wrapped(small: true);
        UpgradeLineButton = UiKit.Button("ui.inspector.upgrade_line", OnUpgradeLine);
        _upgradeLineInfo = Wrapped(small: true);
        MoveButton = UiKit.Button("ui.inspector.move", () => MoveRequested?.Invoke(Selected));
        MoveButton.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        DemolishButton = UiKit.Button("ui.inspector.demolish", OnDemolish);
        DemolishButton.ThemeTypeVariation = UiTheme.DangerButton;
        DemolishButton.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _demolishInfo = Wrapped(small: true);
        CancelButton = UiKit.Button("ui.inspector.cancel", OnCancel);
        CancelButton.ThemeTypeVariation = UiTheme.DangerButton;
        _cancelInfo = Wrapped(small: true);
        column.AddChild(UpgradeButton);
        column.AddChild(_upgradeInfo);
        column.AddChild(UpgradeLineButton);
        column.AddChild(_upgradeLineInfo);
        var orders = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        orders.AddChild(MoveButton);
        orders.AddChild(DemolishButton);
        column.AddChild(orders);
        column.AddChild(_demolishInfo);
        column.AddChild(CancelButton);
        column.AddChild(_cancelInfo);
        AddChild(column);
    }

    /// <summary>Connects the panel to the host. The panel closes when the simulation is replaced.</summary>
    public void Bind(SimulationHost host)
    {
        if (_host is not null)
        {
            _host.SimulationChanged -= OnSimulationChanged;
        }

        _host = host;
        host.SimulationChanged += OnSimulationChanged;
        Hide();
    }

    public override void _ExitTree()
    {
        if (_host is not null)
        {
            _host.SimulationChanged -= OnSimulationChanged;
        }
    }

    private void OnSimulationChanged() => Hide();

    /// <summary>Opens the panel for <paramref name="building"/>. Does nothing for an entity that is not a building.</summary>
    public void Show(EntityId building)
    {
        if (_host is not { IsRunning: true } || _host.Simulation.World is not { } world || !world.Buildings.Has(building))
        {
            Hide();
            return;
        }

        Selected = building;
        Visible = true;
        Refresh();
    }

    /// <summary>Closes the panel and forgets the building.</summary>
    public new void Hide()
    {
        Selected = EntityId.None;
        Visible = false;
    }

    public override void _Process(double delta)
    {
        if (Visible && ++_frame % FramesPerRefresh == 0)
        {
            Refresh();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && Visible)
        {
            Refresh();
        }
    }

    /// <summary>Recomputes the whole panel from the simulation now.</summary>
    public void Refresh()
    {
        if (_host is not { IsRunning: true } || _host.Simulation.World is not { } world || !world.Buildings.TryGet(Selected, out Building building))
        {
            Hide();
            return;
        }

        Simulation sim = _host.Simulation;
        ContentCatalog content = sim.Content;
        BuildingDef def = Construction.DefOf(content, building);
        // Wave 3 (CON-010): a level may have its own name (the town hall III is the castle of the fortress).
        string levelKey = BuildingText.NameKey(def.Id) + ".l" + building.Level.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string levelName = Tr(levelKey);
        SetText(_title, levelName != levelKey ? levelName : Tr(BuildingText.NameKey(def.Id)));
        // A building of another settlement is shown for information only: no order of the player reaches it (Core refuses them all).
        bool own = building.Settlement == Building.PlayerSettlement;
        string status = BuildingText.Format(this, "ui.inspector.level", building.Level, def.Levels.Count);
        _state.Set(building.State == BuildingState.Active ? StatusKind.Good : StatusKind.Info, Tr(BuildingText.StateKey(building.State)));
        if (!own)
        {
            string owner = StrategicSettlements.TryGet(world, building.Settlement, out SettlementRecord record)
                ? Tr("faction." + FactionIds.NameOf(content, record.Faction) + ".name")
                : "?";
            status += "\n" + BuildingText.Format(this, "ui.inspector.foreign", owner);
            if (def.RaceVariantOf is { } variantOf)
            {
                status += "\n" + BuildingText.Format(this, "ui.inspector.variant", Tr(BuildingText.NameKey(variantOf)));
            }

            if (string.Equals(def.Id, content.Trade.MarketBuilding, StringComparison.Ordinal))
            {
                status += "\n" + Tr("ui.inspector.market");
            }
        }
        else if (building.State != BuildingState.Constructing && def.Levels[Math.Max(0, building.Level - 1)].Luxury is { } luxury)
        {
            // Wave 3 (К13): when the next feast is, what it costs at today's population and whether the treasury has it.
            int cost = Core.Economy.Luxury.FeastCost(sim, luxury);
            int days = Core.Economy.Luxury.DaysToFeast(sim, luxury);
            status += "\n" + BuildingText.Format(this, days == 0 ? "ui.inspector.feast_today" : "ui.inspector.feast", days, cost, world.Treasury)
                + (world.Treasury < cost ? "\n" + Tr("ui.inspector.feast_short") : string.Empty);
        }

        SetText(_info, status);
        BuildingArt.SetIcon(_icon, def.Id, building.Level);
        _icon.FlipH = (building.Rotation & 1) == 1;
        ShowProgress(content, building);
        ShowStock(world, content, def, building);
        ShowWork(sim, world, def, building);
        ShowSiege(sim, world, def, building, own);
        ShowLadder(sim, def, building, own);

        bool constructing = building.State == BuildingState.Constructing;
        bool active = building.State == BuildingState.Active;
        ShowUpgrade(sim, def, building, constructing);
        ShowUpgradeLine(sim, def);
        MoveButton.Visible = own && !constructing;
        MoveButton.Disabled = !active;
        ShowDemolish(sim, def, building, constructing);
        ShowCancel(content, def, building, active);
        if (!own)
        {
            _work.Visible = false;
            UpgradeButton.Visible = false;
            _upgradeInfo.Visible = false;
            UpgradeLineButton.Visible = false;
            _upgradeLineInfo.Visible = false;
            DemolishButton.Visible = false;
            _demolishInfo.Visible = false;
            CancelButton.Visible = false;
            _cancelInfo.Visible = false;
        }
    }

    private static Label Wrapped(bool small = false)
    {
        var label = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore };
        label.CustomMinimumSize = new Vector2(PanelWidth - (2 * UiTheme.SpaceM), 0);
        if (small)
        {
            label.ThemeTypeVariation = UiTheme.Muted;
        }

        return label;
    }

    private static void SetText(Label label, string text)
    {
        if (label.Text != text)
        {
            label.Text = text;
        }
    }

    private void ShowProgress(ContentCatalog content, Building building)
    {
        bool busy = building.State != BuildingState.Active;
        _progress.Visible = busy;
        _bar.Visible = busy;
        if (!busy)
        {
            return;
        }

        _bar.Set(Construction.ProgressPermille(content, building), PermilleOfWhole);
        int percent = Construction.ProgressPermille(content, building) / (PermilleOfWhole / 100);
        string text = BuildingText.Format(this, "ui.inspector.progress", percent, BuildingText.Seconds(content, building.TicksLeft));

        // Wave 1b (К12): how many laborers help at the site.
        if (_host is { IsRunning: true } host && BuildingStatuses.Of(host.Simulation, Selected) is { Kind: BuildingStatusKind.Building } site)
        {
            text += "  ·  " + (site.Count == 0 ? Tr("ui.inspector.status.no_helpers") : BuildingText.Format(this, "ui.inspector.status.helpers", site.Count));
        }

        SetText(_progress, text);
    }

    private void ShowStock(GameWorld world, ContentCatalog content, BuildingDef def, Building building)
    {
        bool isStorage = Construction.IsStorage(def) && world.Inventories.Has(Selected);
        _stock.Visible = isStorage;
        _gather.Visible = isStorage && building.Settlement == Building.PlayerSettlement;
        if (!isStorage)
        {
            return;
        }

        if (_gather.Visible && _host is { IsRunning: true } host)
        {
            _gather.Update(host.Simulation);
        }

        Inventory stock = world.Inventories.Get(Selected);
        _text.Clear();
        _text.Append(Tr("ui.inspector.stock")).Append(": ");
        bool any = false;
        foreach (ItemDef item in content.Items)
        {
            if (content.TryGetId(item.Id, out DefId id) && stock.Count(id) is int count and > 0)
            {
                _text.Append(any ? ", " : string.Empty).Append(Tr(item.EffectiveNameKey)).Append(' ').Append(count.ToString(CultureInfo.InvariantCulture));
                any = true;
            }
        }

        if (!any)
        {
            _text.Append(Tr("ui.inspector.stock_empty"));
        }

        _text.Append('\n').Append(BuildingText.Format(this, "ui.inspector.stacks", stock.UsedStacks, def.Levels[building.Level - 1].Storage));

        // Wave 1b (ECO-053): goods waiting in the yard for a free stack.
        int waiting = 0;
        foreach (YardEntry entry in world.Yard)
        {
            waiting += entry.Storage == Selected ? entry.Count : 0;
        }

        if (waiting > 0)
        {
            _text.Append('\n').Append(BuildingText.Format(this, "ui.inspector.status.yard", waiting));
        }

        SetText(_stock, _text.ToString());
    }

    private void ShowUpgrade(Simulation sim, BuildingDef def, Building building, bool constructing)
    {
        bool hasNext = building.Level < def.Levels.Count;
        UpgradeButton.Visible = hasNext && !constructing;
        _upgradeInfo.Visible = UpgradeButton.Visible;
        if (!UpgradeButton.Visible)
        {
            return;
        }

        BuildingLevelDef next = def.Levels[building.Level];
        BuildResult check = Construction.CheckUpgrade(sim, Selected);
        UpgradeButton.Disabled = check != BuildResult.Ok;
        string cost = BuildingText.Format(this, "ui.inspector.upgrade_cost", BuildingText.FormatItems(this, sim.Content, next.Cost), BuildingText.Seconds(sim.Content, next.BuildTicks));
        if (next.Work?.CraftSpeedPercent is int speed && def.Levels[building.Level - 1].Work?.CraftSpeedPercent != speed)
        {
            // A workshop's upgrade makes the same recipes faster (25.10.2026): say how fast it will work.
            cost += "\n" + BuildingText.Format(this, "ui.inspector.upgrade_speed", speed);
        }

        string reason = check == BuildResult.RequirementNotMet && Construction.FirstUnmetRequirement(sim, next) is { } requirement
            ? BuildingText.RequirementText(this, sim, requirement)
            : ReasonText(sim, check, next.Cost);
        SetText(_upgradeInfo, check == BuildResult.Ok ? cost : cost + "\n" + reason);
    }

    // A wall segment that has a line of two or more segments to upgrade (Core's plan): the button names the number of
    // segments, the line below the whole line's cost and, when the materials do not reach, how many they pay for.
    private void ShowUpgradeLine(Simulation sim, BuildingDef def)
    {
        WallLinePlan? plan = WallLines.IsWall(def) ? WallLines.Plan(sim, Selected) : null;
        bool shown = plan is { Count: >= 2 };
        UpgradeLineButton.Visible = shown;
        _upgradeLineInfo.Visible = shown;
        if (!shown)
        {
            return;
        }

        UpgradeLineButton.Disabled = plan!.Upgradable == 0;
        string text = BuildingText.Format(this, "ui.inspector.upgrade_line", plan.Count);
        if (UpgradeLineButton.Text != text)
        {
            UpgradeLineButton.Text = text;
        }

        string info = BuildingText.Format(this, "ui.inspector.upgrade_line_cost", BuildingText.FormatItems(this, sim.Content, plan.TotalCost),
            BuildingText.Seconds(sim.Content, plan.SegmentTicks));
        if (plan.Result is not (BuildResult.Ok or BuildResult.NotEnoughMaterials))
        {
            info += "\n" + Tr(BuildingText.ResultKey(plan.Result));
        }
        else if (plan.Missing > 0)
        {
            info += "\n" + BuildingText.Format(this, "ui.inspector.upgrade_line_short", plan.Upgradable, plan.Count);
        }

        SetText(_upgradeLineInfo, info);
    }

    private void ShowDemolish(Simulation sim, BuildingDef def, Building building, bool constructing)
    {
        DemolishButton.Visible = !constructing;
        _demolishInfo.Visible = DemolishButton.Visible;
        if (constructing)
        {
            return;
        }

        BuildResult check = Construction.CheckDemolish(sim, Selected);
        DemolishButton.Disabled = check != BuildResult.Ok;
        if (check == BuildResult.Ok)
        {
            SetText(_demolishInfo, BuildingText.Format(this, "ui.inspector.refund", BuildingText.FormatItems(this, sim.Content, DemolishRefund(sim.Content, def, building))));
        }
        else
        {
            SetText(_demolishInfo, ReasonText(sim, check, []));
        }
    }

    private void ShowCancel(ContentCatalog content, BuildingDef def, Building building, bool active)
    {
        CancelButton.Visible = !active;
        _cancelInfo.Visible = CancelButton.Visible;
        if (active)
        {
            return;
        }

        IReadOnlyList<ItemAmountDef> refund = building.State == BuildingState.Moving
            ? []
            : Construction.Refund(def, building.Level, building.Level, content.Construction.CancelRefundPermille);
        SetText(_cancelInfo, BuildingText.Format(this, "ui.inspector.refund", BuildingText.FormatItems(this, content, refund)));
    }

    private static IReadOnlyList<ItemAmountDef> DemolishRefund(ContentCatalog content, BuildingDef def, Building building) =>
        Construction.Refund(def, 1, building.Level, content.Construction.DemolishRefundPermille);

    // The localized reason for a refused check; for missing materials the missing amounts are listed.
    private string ReasonText(Simulation sim, BuildResult result, IReadOnlyList<ItemAmountDef> cost)
    {
        if (result != BuildResult.NotEnoughMaterials)
        {
            return Tr(BuildingText.ResultKey(result));
        }

        _text.Clear();
        foreach (ItemAmountDef entry in cost)
        {
            int have = sim.Content.TryGetId(entry.Item, out DefId item) ? Construction.CountAvailable(sim, item) : 0;
            if (have < entry.Count)
            {
                _text.Append(_text.Length > 0 ? ", " : string.Empty).Append(BuildingText.ItemName(this, sim.Content, entry.Item))
                    .Append(' ').Append((entry.Count - have).ToString(CultureInfo.InvariantCulture));
            }
        }

        return BuildingText.Format(this, "ui.build.reason.materials", _text.ToString());
    }

    private void OnUpgrade()
    {
        if (Selected != EntityId.None)
        {
            _host?.Send(new UpgradeBuildingCommand(Selected));
        }
    }

    private void OnUpgradeLine()
    {
        if (Selected != EntityId.None)
        {
            _host?.Send(new UpgradeWallLineCommand(Selected));
        }
    }

    private void OnCancel()
    {
        if (Selected != EntityId.None)
        {
            _host?.Send(new CancelBuildingCommand(Selected));
        }
    }

    private void OnDemolish()
    {
        if (_host is not { IsRunning: true } || Selected == EntityId.None || _host.Simulation.World is not { } world
            || !world.Buildings.TryGet(Selected, out Building building))
        {
            return;
        }

        ContentCatalog content = _host.Simulation.Content;
        BuildingDef def = Construction.DefOf(content, building);
        EntityId target = Selected;
        var dialog = new ConfirmationDialog
        {
            Exclusive = true,
            DialogText = BuildingText.Format(
                this,
                "ui.inspector.demolish_confirm",
                Tr(BuildingText.NameKey(def.Id)),
                BuildingText.FormatItems(this, content, DemolishRefund(content, def, building))),
            OkButtonText = Tr("ui.confirm.yes"),
            CancelButtonText = Tr("ui.confirm.no"),
        };
        dialog.Confirmed += () => _host?.Send(new DemolishBuildingCommand(target));
        dialog.Confirmed += dialog.QueueFree;
        dialog.Canceled += dialog.QueueFree;
        AddChild(dialog);
        dialog.PopupCentered();
    }
}
