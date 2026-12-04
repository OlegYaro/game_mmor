using System.Globalization;
using Core.Content;
using Core.Economy;
using Core.Sim;
using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// HUD (FR-UI-01; UI v2 wave 3, FINAL-SPEC §5, mockups 01 and 05): the <see cref="TopBar"/> across the top edge (the clock, the speed,
/// the resources, «Вести», «Письма», «?» and the menu), the <see cref="HubDock"/> of the five hubs on the left under it, and the
/// satellites over the world — on the left beside the dock the urgent column (<see cref="AlertColumn"/>: the raid block, the bell),
/// on the right the task ribbon (<see cref="TaskColumn"/>: the goals panel), which steps left of the building card while it is open
/// (<see cref="TaskShift"/>). The pointer on a resource opens its <see cref="ResourceCard"/> under the bar (over the windows). The
/// hubs' windows are routed by <see cref="Router"/>; the owner registers them. All text comes from translation keys
/// (<c>locale/strings.csv</c>); F2 switches between Russian and English. The clock is rebuilt only when a shown value changed. In
/// the battle mode (iteration 2, Б22) the HUD hides the city's bar, dock and windows and brings them back after the result
/// (<see cref="EnterBattle"/>, <see cref="LeaveBattle"/>).
/// </summary>
public partial class Hud : Control
{
    private const int FramesPerRefresh = 6;
    private const double CardDelay = 0.15;

    private static readonly string[] _seasonKeys =
        ["ui.hud.season.spring", "ui.hud.season.summer", "ui.hud.season.autumn", "ui.hud.season.winter"];

    // Concept rework step 1, wave 3 (UX-19): ×8 is the fourth speed, offered only in peace (TimeWarpDriver).
    private static readonly GameSpeed[] _speeds = [GameSpeed.X1, GameSpeed.X2, GameSpeed.X4, TimeWarp.FastSpeed];

    // The ids of the «Ждать до…» menu: the goals by their value, then the construction brake.
    private const int BrakeItem = 100;

    private static readonly WaitGoal[] _waitGoals = [WaitGoal.Morning, WaitGoal.Resident, WaitGoal.News, WaitGoal.Construction, WaitGoal.Raid];

    private PopupMenu _waitMenu = null!;

    // Iteration 2 (Б22): the city's windows and panels hidden by the battle mode, with how they were.
    private readonly List<(Node Node, bool Visible, ProcessModeEnum Mode)> _cityUi = [];
    private SimulationHost? _host;
    private string _shown = string.Empty;
    private int _frame;
    private ResourceCard? _card;
    private ResourceSlot? _hovered;
    private double _hoverFor;
    private double _cardAge;

    /// <summary>
    /// The width of the satellites over the world (FINAL-SPEC §5.3: the urgent banner, the task ribbon and the news are 400 wide):
    /// two and a half building tiles.
    /// </summary>
    public static int SatelliteWidth => Tok.CardWidth * 5 / 2;

    /// <summary>Left edge of the satellites beside the dock (8 + 56 + 8).</summary>
    public static int SatelliteLeft => Tok.SpaceS + Tok.DockWidth + Tok.SpaceS;

    /// <summary>Top edge of the dock and the satellites under the bar (40 + 8).</summary>
    public static int SatelliteTop => Tok.TopBarHeight + Tok.SpaceS;

    /// <summary>The urgent column under the bar beside the dock: the raid block and the bell (filled by the owner).</summary>
    public VBoxContainer AlertColumn { get; private set; } = null!;

    /// <summary>The task column at the top right: the advisor «Что мешает?» heads it.</summary>
    public VBoxContainer TaskColumn { get; private set; } = null!;

    /// <summary>The advisor «Что мешает?» (step 2 wave 2.5, in the place of the goals ribbon); null before <see cref="Bind"/>.</summary>
    public AdvisorPanel? Advisor { get; private set; }

    /// <summary>The top bar (clock, speed, resources, tools).</summary>
    public TopBar Bar { get; private set; } = null!;

    /// <summary>The fast time ×8 and «Ждать до…» (concept rework step 1, wave 3); the owner gives it the letters and the feed to watch.</summary>
    public TimeWarpDriver Warp { get; } = new();

    /// <summary>The menu of «Ждать до…» (smoke tests read its items).</summary>
    public PopupMenu WaitMenu => _waitMenu;

    /// <summary>The resource strip of the top bar.</summary>
    public ResourceBar Resources => Bar.Resources;

    /// <summary>The dock of the five hubs.</summary>
    public HubDock Dock { get; private set; } = null!;

    /// <summary>Which window belongs to which hub, one big window at a time (the owner registers the pages).</summary>
    public HubRouter Router { get; } = new();

    /// <summary>The card of the resource under the pointer (null before the HUD is ready).</summary>
    public ResourceCard? Card => _card;

    /// <summary>The date line as shown («День 23 · Лето, 5-й»; smoke tests read it).</summary>
    public string DateText => Bar.Date.Text;

    /// <summary>The time as shown («14:20»).</summary>
    public string TimeText => Bar.Time.Text;

    /// <summary>
    /// How far the task ribbon steps left from the right edge beyond its margin (the building card's width and gap while it is
    /// open, else 0); the owner sets it.
    /// </summary>
    public float TaskShift
    {
        get => _taskShift;
        set
        {
            if (!Mathf.IsEqualApprox(_taskShift, value))
            {
                _taskShift = value;
                PlaceTask();
            }
        }
    }

    private float _taskShift;

    /// <summary>«Вести» was pressed.</summary>
    public event Action? NewsRequested;

    /// <summary>«Письма» was pressed.</summary>
    public event Action? LettersRequested;

    /// <summary>The menu's lines were pressed.</summary>
    public event Action? MenuRequested;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        // UI v2 wave 1: the bar and the alerts over the world carry the HUD's theme (light text on glass or leather in both styles).
        Theme = UiTheme.Hud;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        // The satellites first: the bar and its tags draw over them.
        AlertColumn = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Alerts" };
        AlertColumn.Position = new Vector2(SatelliteLeft, SatelliteTop);
        AlertColumn.CustomMinimumSize = new Vector2(SatelliteWidth, 0);
        AddChild(AlertColumn);

        TaskColumn = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Task" };
        TaskColumn.SetAnchorsPreset(LayoutPreset.TopRight);
        TaskColumn.GrowHorizontal = GrowDirection.Begin;
        TaskColumn.CustomMinimumSize = new Vector2(SatelliteWidth, 0);
        AddChild(TaskColumn);
        PlaceTask();

        Dock = new HubDock();
        AddChild(Dock);
        Dock.Position = new Vector2(Tok.SpaceS, SatelliteTop);
        Dock.Bind(Router);
        Dock.HubPressed += hub =>
        {
            Router.Press(hub);
            Dock.Refresh();
        };
        Dock.PageChosen += id =>
        {
            Router.Open(id);
            Dock.Refresh();
        };
        Router.Changed += Dock.Refresh;

        Bar = new TopBar();
        AddChild(Bar);
        Bar.Speed.Chosen += OnSpeed;
        Bar.Wait.Pressed += OnWaitPressed;
        _waitMenu = new PopupMenu { Name = "WaitMenu" };
        _waitMenu.IdPressed += id => ChooseWait((int)id);
        AddChild(_waitMenu);
        Bar.News.Pressed += () => NewsRequested?.Invoke();
        Bar.Letters.Pressed += () => LettersRequested?.Invoke();
        Bar.Menu.Pressed += () => MenuRequested?.Invoke();
        Resources.HoverChanged += OnResourceHover;

        _card = new ResourceCard();
        Callable.From(AttachCard).CallDeferred();
    }

    // The card lives on the interface root, over the windows, and is lifted to the top whenever it opens.
    private void AttachCard()
    {
        if (_card is not null && _card.GetParent() is null && GetParent() is { } parent)
        {
            parent.AddChild(_card);
        }
    }

    /// <summary>Connects the HUD and its top bar to the simulation it displays.</summary>
    public void Bind(SimulationHost host)
    {
        // Iteration 2 (wave 3b, 04_ui_design §B6 п. 7): the panel «Свой набег» is gone from the column; the «Войско» window and the target
        // card of the world map took its place.
        _host = host;
        Advisor = AdvisorPanel.Attach(TaskColumn, host); // step 2 wave 2.5: the advisor heads the task column
        Resources.Bind(host);
        _shown = string.Empty;
    }

    /// <summary>True between <see cref="EnterBattle"/> and <see cref="LeaveBattle"/>.</summary>
    public bool InBattle { get; private set; }

    /// <summary>
    /// The battle mode opens (iteration 2, Б22, 04_ui_design §B13 «Убрано в бою»): the top bar, the dock and the alert and task columns hide
    /// (the battle's strip takes their place; the raid block keeps its toasts), and every one of <paramref name="cityUi"/> — the city's
    /// windows and panels — is remembered as it is, hidden and switched off, so its keys do not work either. Once only: a second call
    /// while in the battle changes nothing.
    /// </summary>
    public void EnterBattle(IEnumerable<Node> cityUi)
    {
        ArgumentNullException.ThrowIfNull(cityUi);
        if (InBattle)
        {
            return;
        }

        InBattle = true;
        SetCityHud(false);
        HideCard();
        CostHighlight.Reset();
        foreach (Node node in cityUi)
        {
            _cityUi.Add((node, node is CanvasItem item && item.Visible, node.ProcessMode));
            if (node is CanvasItem shown)
            {
                shown.Visible = false;
            }

            node.ProcessMode = ProcessModeEnum.Disabled;
        }
    }

    /// <summary>The battle mode ends: the top bar, the dock, the alerts and the remembered windows and panels come back as they were.</summary>
    public void LeaveBattle()
    {
        foreach ((Node node, bool visible, ProcessModeEnum mode) in _cityUi)
        {
            if (!IsInstanceValid(node))
            {
                continue;
            }

            node.ProcessMode = mode;
            if (node is CanvasItem item)
            {
                item.Visible = visible;
            }
        }

        _cityUi.Clear();
        InBattle = false;
        SetCityHud(true);
        _shown = string.Empty;
    }

    private void SetCityHud(bool shown)
    {
        Bar.Visible = shown;
        AlertColumn.Visible = shown;
        TaskColumn.Visible = shown;
        Dock.Visible = shown;
    }

    /// <summary>Bottom edge of the top bar and the alerts under it in the HUD's coordinates.</summary>
    public float Bottom => Math.Max(Bar.Bottom, AlertColumn.Position.Y + AlertColumn.Size.Y);

    // The ribbon keeps 16 from the right edge, or stands left of the building card with a gap of 12.
    private void PlaceTask()
    {
        if (TaskColumn is null)
        {
            return;
        }

        TaskColumn.OffsetRight = -Tok.SpaceL - _taskShift;
        TaskColumn.OffsetLeft = TaskColumn.OffsetRight - SatelliteWidth;
        TaskColumn.OffsetTop = SatelliteTop;
        TaskColumn.OffsetBottom = SatelliteTop;
    }

    public override void _Process(double delta)
    {
        StepCard(delta);
        if (_host is { IsRunning: true } running)
        {
            // Every frame: the brake of the fast time must not wait for the refresh.
            Warp.Step(running, InBattle);
        }

        if (_host is not { IsRunning: true } || ++_frame % FramesPerRefresh != 0)
        {
            return;
        }

        Dock.Refresh();
        Simulation sim = _host.Simulation;
        CalendarDate d = sim.Now;
        TickScheduler scheduler = _host.Scheduler;
        int speed = scheduler.IsPaused ? 0 : Math.Max(0, Array.IndexOf(_speeds, scheduler.Speed)) + 1;
        Bar.Speed.Selected = speed;
        RefreshWarp(sim);

        string season = d.Season < _seasonKeys.Length
            ? Tr(_seasonKeys[d.Season])
            : string.Create(CultureInfo.InvariantCulture, $"#{d.Season + 1}");
        bool cold = Seasons.IsCold(sim);
        string key = string.Create(CultureInfo.InvariantCulture, $"{d.Day}|{d.Hour}|{d.Minute}|{season}|{cold}|{TranslationServer.GetLocale()}");
        if (key == _shown)
        {
            return;
        }

        _shown = key;
        Bar.Time.Text = string.Create(CultureInfo.InvariantCulture, $"{d.Hour:D2}:{d.Minute:D2}");
        Bar.Sun.SetTime(d.Hour, d.Minute);
        Bar.Date.Text = BuildingText.Format(this, "ui.hud.date_line", d.Day + 1, season, d.DayOfSeason + 1)
            + (cold ? " · " + Tr("ui.hud.cold") : string.Empty);
        Bar.Date.ThemeTypeVariation = cold ? UiTheme.BadText : Seasons.IsWinter(sim) ? UiTheme.WarnText : UiTheme.Muted;
        string difficulty = Tr("ui.difficulty." + DifficultyNames.ToName(sim.Difficulty));
        Bar.Clock.TooltipText = SeasonTooltip(sim) + "\n\n"
            + string.Create(CultureInfo.InvariantCulture, $"{Tr("ui.hud.difficulty")}: {difficulty}\n{Tr("ui.hud.seed")}: {sim.Seed}");
    }

    // The pointer on a slot: after a short delay its card opens under it; off every slot the card closes at once.
    private void OnResourceHover(ResourceSlot? slot)
    {
        _hovered = slot;
        _hoverFor = 0;
        if (slot is null || (_card?.SlotId is { } open && open != slot.Id))
        {
            HideCard();
        }
    }

    /// <summary>Opens the card of slot <paramref name="id"/> at once (smoke tests and the review shots); false when it cannot.</summary>
    public bool OpenCard(string id)
    {
        AttachCard();
        if (Resources.SlotOf(id) is not { } slot || _card is null || Resources.CardOf(id) is not { } data)
        {
            return false;
        }

        ShowCard(slot, data);
        return true;
    }

    /// <summary>Closes the resource card.</summary>
    public void HideCard()
    {
        if (_card is { Visible: true } card)
        {
            if (card.SlotId is { } id && Resources.SlotOf(id) is { } slot)
            {
                slot.Open = false;
            }

            card.Dismiss();
        }
    }

    private void StepCard(double delta)
    {
        if (_hovered is null || _card is null || InBattle)
        {
            return;
        }

        _hoverFor += delta;
        _cardAge += delta;
        bool open = _card.Visible && _card.SlotId == _hovered.Id;
        if ((!open && _hoverFor >= CardDelay) || (open && _cardAge >= 0.25))
        {
            if (Resources.CardOf(_hovered.Id) is { } data)
            {
                ShowCard(_hovered, data);
            }
        }
    }

    // Under its slot (the card's left edge on the slot's, kept on the canvas), lifted over the windows.
    private void ShowCard(ResourceSlot slot, ResourceCardData data)
    {
        ResourceCard card = _card!;
        _cardAge = 0;
        if (card.GetParent() is { } parent)
        {
            parent.MoveChild(card, parent.GetChildCount() - 1);
        }

        bool fresh = !card.Visible || card.SlotId != data.Id;
        if (fresh && card.SlotId is { } old && Resources.SlotOf(old) is { } previous)
        {
            previous.Open = false;
        }

        card.Present(data);
        slot.Open = true;
        if (fresh)
        {
            Vector2 canvas = UiRoot.Of(this) is { } root ? root.Size : GetViewportRect().Size;
            Vector2 at = Bar.GetGlobalTransform().AffineInverse() * slot.GlobalPosition;
            float width = Math.Max(card.GetCombinedMinimumSize().X, Tok.BuildingCardWidth);
            float x = Math.Clamp(at.X - Tok.SpaceS, Tok.SpaceS, Math.Max(Tok.SpaceS, canvas.X - width - Tok.SpaceS));
            card.Position = new Vector2(x, SatelliteTop);
        }
    }

    // Wave 3 (CON-012): what the season does, in words (true to the rules), and how far the winter is.
    private string SeasonTooltip(Simulation sim)
    {
        SeasonDef now = Seasons.Current(sim);
        var tip = new System.Text.StringBuilder();
        int left = Seasons.DaysLeft(sim);
        tip.Append(BuildingText.Format(this, "ui.hud.season.left", left));
        if (now.Winter)
        {
            DailyBalance balance = DailyBalance.Of(sim);
            tip.Append('\n').Append(BuildingText.Format(this, "ui.hud.winter.rules", balance.Firewood,
                1000 * 100 / Math.Max(1, now.TravelPermille) - 100));
            if (Seasons.IsCold(sim))
            {
                tip.Append('\n').Append(Tr("ui.hud.winter.cold"));
            }
        }
        else
        {
            int toWinter = Seasons.DaysUntilWinter(sim);
            if (toWinter > 0)
            {
                DailyBalance balance = DailyBalance.Of(sim);
                tip.Append('\n').Append(BuildingText.Format(this, "ui.hud.winter.coming", toWinter, balance.Firewood * sim.Content.Time.DaysPerSeason,
                    FoodSupply.DailyNeed(sim) * sim.Content.Time.DaysPerSeason));
            }
        }

        return tip.ToString();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.F2 })
        {
            UserSettings.ToggleLanguage();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged)
        {
            _shown = string.Empty;
        }
    }

    public override void _ExitTree()
    {
        if (_card is not null && IsInstanceValid(_card) && _card.GetParent() is null)
        {
            _card.Free();
        }
    }

    private void OnSpeed(int slot)
    {
        if (_host is not { IsRunning: true })
        {
            return;
        }

        if (slot == 0)
        {
            _host.Scheduler.TogglePause();
        }
        else if (slot == SpeedSwitch.FastSegment)
        {
            // ×8 only in peace: refused with the reason in a toast, the speed stays.
            Warp.TryFast(_host);
        }
        else
        {
            _host.Scheduler.IsPaused = false;
            _host.Scheduler.TrySetSpeed(_speeds[slot - 1]);
        }

        Bar.Speed.Selected = _host.Scheduler.IsPaused ? 0 : Math.Max(0, Array.IndexOf(_speeds, _host.Scheduler.Speed)) + 1;
        _shown = string.Empty;
        _frame = FramesPerRefresh - 1;
    }

    // ×8 muted out of peace (its reason in the switch's tooltip); «Ждать до…» shows the goal on, lit.
    private void RefreshWarp(Simulation sim)
    {
        FastBlock block = TimeWarp.WhyNotFast(sim);
        Bar.Speed.FastBlocked = block != FastBlock.None || InBattle;
        Bar.Speed.TooltipText = block == FastBlock.None
            ? "ui.hud.speed_tooltip"
            : Tr("ui.hud.speed_tooltip") + "\n" + Tr("ui.warp.block." + TimeWarp.NameOf(block));
        WaitGoal goal = Warp.Goal;
        Bar.Wait.SetCaption(goal == WaitGoal.None ? "ui.warp.button" : "ui.warp.on." + TimeWarp.NameOf(goal));
        Bar.Wait.Selected = goal != WaitGoal.None;
        Bar.Wait.TooltipText = goal == WaitGoal.None ? "ui.warp.button_tip" : "ui.warp.cancel_tip";
    }

    // «Ждать до…»: while a wait is on, the press calls it off; otherwise the menu of goals opens under the button.
    private void OnWaitPressed()
    {
        if (_host is not { IsRunning: true } host)
        {
            return;
        }

        if (Warp.Goal != WaitGoal.None)
        {
            Warp.Cancel(host);
            host.ShowToast("ui.warp.cancelled");
            _frame = FramesPerRefresh - 1;
            return;
        }

        OpenWaitMenu();
    }

    /// <summary>Fills the menu of «Ждать до…» from the state now and opens it under the button (smoke tests call it too).</summary>
    public void OpenWaitMenu()
    {
        if (_host is not { IsRunning: true } host)
        {
            return;
        }

        _waitMenu.Clear();
        foreach (WaitGoal goal in _waitGoals)
        {
            _waitMenu.AddItem(Tr("ui.warp.goal." + TimeWarp.NameOf(goal)), (int)goal);
            int index = _waitMenu.GetItemIndex((int)goal);
            WaitRefusal refusal = TimeWarp.WhyNotWait(host.Simulation, goal);
            _waitMenu.SetItemDisabled(index, refusal != WaitRefusal.None);
            _waitMenu.SetItemTooltip(index, refusal == WaitRefusal.None
                ? Tr("ui.warp.goal_tip." + TimeWarp.NameOf(goal))
                : Tr("ui.warp.refused." + TimeWarp.NameOf(refusal)));
        }

        _waitMenu.AddSeparator();
        _waitMenu.AddCheckItem(Tr("ui.warp.brake_construction"), BrakeItem);
        _waitMenu.SetItemChecked(_waitMenu.GetItemIndex(BrakeItem), UserSettings.WarpBrakeOnConstruction);
        _waitMenu.SetItemTooltip(_waitMenu.GetItemIndex(BrakeItem), Tr("ui.warp.brake_construction_tip"));
        Rect2 button = Bar.Wait.GetGlobalRect();
        _waitMenu.Popup(new Rect2I(new Vector2I((int)button.Position.X, (int)button.End.Y), Vector2I.Zero));
    }

    /// <summary>A line of the menu of «Ждать до…»: a goal starts the wait, the check line turns the construction brake on or off.</summary>
    public void ChooseWait(int id)
    {
        if (_host is not { IsRunning: true } host)
        {
            return;
        }

        if (id == BrakeItem)
        {
            UserSettings.SetWarpBrakeOnConstruction(!UserSettings.WarpBrakeOnConstruction);
            return;
        }

        Warp.TryWait(host, (WaitGoal)id);
        Bar.Speed.Selected = host.Scheduler.IsPaused ? 0 : Math.Max(0, Array.IndexOf(_speeds, host.Scheduler.Speed)) + 1;
        _frame = FramesPerRefresh - 1;
    }
}
