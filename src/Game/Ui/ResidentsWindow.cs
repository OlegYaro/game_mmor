using System.Globalization;
using System.Text;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Game.Sim;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Ui;

/// <summary>
/// Window "Residents" (J; iteration 2, В9, 04_ui_design.md §B5; FR-UI-04, FR-NPC-05, FR-NPC-06), a Kit window of the class L with two
/// tabs. «Ремёсла» holds the "want N" cards of every trade and the laborers' pool (<see cref="WantStrip"/>). «Люди» (the one it opens
/// on, so changing a profession is J, the field, the item) holds one row per resident: the profession's icon and the name, the
/// profession (a drop-down of the ordinary professions; specialists are only shown), what the resident does now (a
/// <see cref="StatusLine"/>), the home, the health (a <see cref="Bar"/> from <see cref="GameWorld.Combatants"/>) and the fighting
/// skill (the better of melee and shooting); the filters «Все / Без дома / Стоят» thin the rows. The matrix of priorities 0 to 4 for
/// every job type (a click goes to the next value) is behind the switch «Тонкая настройка» and replaces the state columns while it
/// is on. A summary line shows residents and places, the homeless, food days and the daily tax. The window only shows
/// <see cref="GameWorld.Residents"/> and sends <see cref="SetProfessionCommand"/> and <see cref="SetWorkPriorityCommand"/>; Core
/// decides. Rows are pooled and a row's text is set only when its values change.
/// </summary>
public partial class ResidentsWindow : KitWindow
{
    /// <summary>Tab «Ремёсла»: the wants.</summary>
    public const int TabTrades = 0;

    /// <summary>Tab «Люди»: the table.</summary>
    public const int TabPeople = 1;

    /// <summary>Filter «Все».</summary>
    public const int FilterAll = 0;

    /// <summary>Filter «Без дома».</summary>
    public const int FilterHomeless = 1;

    /// <summary>Filter «Стоят»: residents waiting for work.</summary>
    public const int FilterIdle = 2;

    private const int MeleeSkill = 10;
    private const int ShootingSkill = 11;
    private const int VisibleRows = 10;
    private const int Unset = -1;
    private const string OrdinaryKind = "ordinary";
    private const string NameListId = "human_names";

    // An optimistic value (a command sent, Core has not stepped yet, e.g. on pause) is shown for at most this long.
    private const ulong PendingMsec = 3000;

    private static readonly Dictionary<string, AtlasTexture> _icons = new(StringComparer.Ordinal);

    private readonly List<Row> _rows = [];
    private readonly StringBuilder _text = new();
    private readonly List<string> _ordinary = [];
    private readonly List<Label> _fineHeads = [];
    private readonly List<Label> _plainHeads = [];
    private IReadOnlyList<string> _names = [];
    private VBoxContainer _list = null!;
    private ScrollContainer _scroll = null!;
    private VBoxContainer _peoplePage = null!;
    private Label _summary = null!;
    private Label _empty = null!;
    private WantStrip _wants = null!;
    private Segmented _filters = null!;
    private KitButton _fineSwitch = null!;
    private string _summaryShown = string.Empty;
    private EntityId _focus = EntityId.None;
    private bool _scrollToFocus;
    private bool _languageDirty = true;
    private int _tab = TabPeople;
    private int _filter = FilterAll;

    /// <summary>Number of rows currently shown (for the smoke test).</summary>
    public int ShownRows { get; private set; }

    /// <summary>The "want N" cards of the tab «Ремёсла».</summary>
    public WantStrip WantStrip => _wants;

    /// <summary>The summary line under the table.</summary>
    public string SummaryText => _summary.Text;

    /// <summary>The tab shown now.</summary>
    public int Tab => _tab;

    /// <summary>The filter of the table.</summary>
    public int Filter => _filter;

    /// <summary>True while the matrix of priorities («Тонкая настройка») is shown.</summary>
    public bool FineTuning => _fineSwitch.ButtonPressed;

    /// <summary>The switch «Тонкая настройка».</summary>
    public KitButton FineSwitch => _fineSwitch;

    /// <inheritdoc/>
    protected override string TitleKey => "ui.residents.title";

    /// <inheritdoc/>
    protected override Key ToggleKey => Key.J;

    /// <inheritdoc/>
    protected override WindowClass Class => WindowClass.L;

    /// <inheritdoc/>
    protected override Texture2D? HeadIcon => WorkshopUi.WindowIcon("residents");

    /// <inheritdoc/>
    protected override IReadOnlyList<string> TabKeys => ["ui.residents.tab.trades", "ui.residents.tab.people"];

    /// <inheritdoc/>
    protected override string? HelpKey => "ui.residents.help";

    /// <summary>The icon of profession <paramref name="professionId"/> from the icon atlas, or null.</summary>
    public static Texture2D? ProfessionIcon(string professionId)
    {
        string? iconId = IconAtlas.Icons is { } icons ? IconsFile.Lookup(icons.Professions, professionId) : null;
        if (iconId is null || IconAtlas.Texture is not { } atlas || !IconAtlasLayout.Has(iconId))
        {
            return null;
        }

        if (!_icons.TryGetValue(iconId, out AtlasTexture? icon))
        {
            icon = new AtlasTexture { Atlas = atlas, Region = IconAtlas.Region(iconId) };
            _icons[iconId] = icon;
        }

        return icon;
    }

    /// <summary>Opens the window on the tab «Люди» and highlights the row of <paramref name="resident"/>, scrolling to it.</summary>
    public void Focus(EntityId resident)
    {
        _focus = resident;
        _scrollToFocus = resident != EntityId.None;
        if (_scrollToFocus)
        {
            // A row the filter hides cannot be shown: the filter goes back to «Все».
            _filter = FilterAll;
            _filters.Select(FilterAll);
            ShowTab(TabPeople);
        }

        Open();
        if (IsOpen)
        {
            Refresh();
        }
    }

    /// <summary>Chooses a tab as the tab bar does.</summary>
    public void ShowTab(int tab)
    {
        _tab = Math.Clamp(tab, TabTrades, TabPeople);
        Tabs?.Select(_tab);
        _wants.Visible = _tab == TabTrades;
        _peoplePage.Visible = _tab == TabPeople;
        if (IsOpen)
        {
            Refresh();
        }
    }

    /// <summary>Chooses a filter as the segmented control does.</summary>
    public void ShowFilter(int filter)
    {
        _filter = Math.Clamp(filter, FilterAll, FilterIdle);
        _filters.Select(_filter);
        Refresh();
    }

    /// <summary>Switches the matrix of priorities on or off as the player's click does.</summary>
    public void SetFineTuning(bool on)
    {
        _fineSwitch.SetPressedNoSignal(on);
        ApplyFine();
    }

    /// <summary>The row of <paramref name="resident"/> among the shown ones, or null.</summary>
    public Row? RowOf(EntityId resident)
    {
        for (int i = 0; i < ShownRows; i++)
        {
            if (_rows[i].Entity == resident)
            {
                return _rows[i];
            }
        }

        return null;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged)
        {
            _languageDirty = true;
        }
    }

    /// <inheritdoc/>
    protected override void BuildBody(VBoxContainer body, HBoxContainer footer)
    {
        ArgumentNullException.ThrowIfNull(body);
        body.ThemeTypeVariation = UiTheme.LooseColumn;
        _wants = WantStrip.Create(() => Host);
        body.AddChild(_wants);
        _peoplePage = new VBoxContainer { Name = "People", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        body.AddChild(_peoplePage);

        var tools = new HBoxContainer { Name = "Tools", MouseFilter = MouseFilterEnum.Ignore };
        _filters = new Segmented("ResidentsFilter", ["ui.residents.filter.all", "ui.residents.filter.homeless", "ui.residents.filter.idle"]);
        _filters.Chosen += index =>
        {
            _filter = index;
            Refresh();
        };
        tools.AddChild(_filters);
        var spacer = new Control { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        tools.AddChild(spacer);
        _fineSwitch = new KitButton("ResidentsFine", ButtonKind.Secondary, "ui.residents.fine") { ToggleMode = true, TooltipText = "ui.residents.fine.tooltip" };
        _fineSwitch.Toggled += _ => ApplyFine();
        tools.AddChild(_fineSwitch);
        _peoplePage.AddChild(tools);

        // The header sits in the same panel as a row, so its columns start where the rows' do.
        var headerPanel = new PanelContainer { Name = "HeaderPanel", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.RowPanel };
        var header = new HBoxContainer { Name = "Header", MouseFilter = MouseFilterEnum.Ignore };
        headerPanel.AddChild(header);
        header.AddChild(Cell("ui.residents.col.name", Row.NameWidth, null));
        header.AddChild(Cell("ui.residents.col.profession", Row.ProfessionWidth, null));
        Label state = Cell("ui.residents.col.state", 0, _plainHeads);
        state.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        header.AddChild(state);
        header.AddChild(Cell("ui.residents.col.home", Row.HomeWidth, _plainHeads));
        header.AddChild(Cell("ui.residents.col.health", Row.HealthWidth, _plainHeads));
        Label combat = Cell("ui.residents.col.combat", Row.CombatWidth, _plainHeads);
        combat.TooltipText = "ui.residents.col.combat.tooltip";
        combat.MouseFilter = MouseFilterEnum.Stop;
        header.AddChild(combat);
        // One column per board job type; delivering the own load is not a priority.
        foreach (JobKind kind in JobKinds.WorkTypes)
        {
            Label job = Cell("ui.residents.job." + JobKinds.NameOf(kind), Row.PriorityWidth, _fineHeads);
            job.TooltipText = "ui.residents.priority.tooltip";
            job.MouseFilter = MouseFilterEnum.Stop;
            job.HorizontalAlignment = HorizontalAlignment.Center;
            job.Visible = false;
            header.AddChild(job);
        }

        _peoplePage.AddChild(headerPanel);
        _peoplePage.AddChild(new HSeparator { MouseFilter = MouseFilterEnum.Ignore });
        _scroll = new ScrollContainer
        {
            Name = "Scroll",
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(0, Tok.RowHeight * VisibleRows),
        };
        _list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        _scroll.AddChild(_list);
        _peoplePage.AddChild(_scroll);
        _empty = UiTheme.Label("ui.residents.empty", UiTheme.Muted, HorizontalAlignment.Center);
        _empty.Name = "Empty";
        _peoplePage.AddChild(_empty);

        _summary = UiTheme.Label(string.Empty);
        _summary.Name = "Summary";
        body.AddChild(new HSeparator { MouseFilter = MouseFilterEnum.Ignore });
        body.AddChild(_summary);
        TabChosen += ShowTab;
        ShowTab(TabPeople);
    }

    /// <inheritdoc/>
    protected override void OnBound()
    {
        _ordinary.Clear();
        foreach (NameListDef list in Host!.Content.Names)
        {
            // The list residents draw their names from (the same id Core uses).
            if (string.Equals(list.Id, NameListId, StringComparison.Ordinal))
            {
                _names = list.Names;
            }
        }

        foreach (ProfessionDef profession in Host!.Content.Professions)
        {
            // Soldiers are recruited in a garrison (25.10.2026), never chosen here.
            // Wave 4: a profession cut from the game (the hunter) is offered nowhere.
            if (string.Equals(profession.Kind, OrdinaryKind, StringComparison.Ordinal) && !WorkPriorities.IsSoldier(profession) && !profession.Hidden)
            {
                _ordinary.Add(profession.Id);
            }
        }

        // The professions of an old pool no longer match the new content: drop the rows, they are rebuilt on demand.
        foreach (Row row in _rows)
        {
            row.Root.QueueFree();
        }

        _rows.Clear();
        ShownRows = 0;
        _languageDirty = true;
    }

    /// <inheritdoc/>
    protected override void Update(SimulationHost host)
    {
        CoreSimulation sim = host.Simulation;
        if (sim.World is not { } world)
        {
            return;
        }

        ContentCatalog content = sim.Content;
        if (_tab == TabTrades)
        {
            _wants.Update(sim);
        }

        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        int shown = 0;
        int housed = 0;
        for (int i = 0; i < owners.Length; i++)
        {
            housed += residents[i].Home != EntityId.None ? 1 : 0;
            if (_tab != TabPeople || !Passes(residents[i]))
            {
                continue;
            }

            if (shown == _rows.Count)
            {
                Row made = new(this);
                _rows.Add(made);
                _list.AddChild(made.Root);
            }

            Row row = _rows[shown++];
            row.Root.Visible = true;
            StorageRefusal load = JobBoard.LoadRefusal(sim, owners[i]);
            StorageRefusal idle = load == StorageRefusal.None ? JobBoard.IdleRefusal(sim, owners[i]) : StorageRefusal.None;
            IdleReason why = load == StorageRefusal.None && idle == StorageRefusal.None ? JobBoard.IdleReasonOf(sim, owners[i]) : default;
            row.Show(this, content, _names, owners[i], residents[i], world.Jobs.Get(owners[i]), load, idle, why, owners[i] == _focus, _languageDirty);
            bool fights = world.Combatants.TryGet(owners[i], out Core.Combat.Combatant fighter);
            int skill = Math.Max(residents[i].Skills.Get(MeleeSkill), residents[i].Skills.Get(ShootingSkill));
            row.ShowHealth(fights ? fighter.Hp : -1, fights ? Core.Combat.Combatants.MaxHp(sim, owners[i]) : 0, skill);
        }

        for (int i = shown; i < _rows.Count; i++)
        {
            _rows[i].Root.Visible = false;
        }

        ShownRows = shown;
        _empty.Visible = _tab == TabPeople && shown == 0;
        _languageDirty = false;
        UpdateSummary(sim, world, housed);
        if (_scrollToFocus)
        {
            _scrollToFocus = false;
            Row? focused = RowOf(_focus);
            if (focused is not null)
            {
                Callable.From(() =>
                {
                    if (IsInstanceValid(_scroll) && IsInstanceValid(focused.Root))
                    {
                        _scroll.EnsureControlVisible(focused.Root);
                    }
                }).CallDeferred();
            }
        }
    }

    // True when the filter lets the resident through.
    private bool Passes(Resident resident) => _filter switch
    {
        FilterHomeless => resident.Home == EntityId.None,
        FilterIdle => resident.State == ResidentState.Idle,
        _ => true,
    };

    // The matrix of priorities replaces the state columns, or the other way round.
    private void ApplyFine()
    {
        bool fine = _fineSwitch.ButtonPressed;
        foreach (Label head in _fineHeads)
        {
            head.Visible = fine;
        }

        foreach (Label head in _plainHeads)
        {
            head.Visible = !fine;
        }

        foreach (Row row in _rows)
        {
            row.SetFine(fine);
        }
    }

    private void UpdateSummary(CoreSimulation sim, GameWorld world, int housed)
    {
        int places = housed + Housing.TotalFreePlaces(sim);
        long days = FoodSupply.DaysLeft(sim);
        int homeless = world.Residents.Count - housed;
        _text.Clear();
        _text.Append(BuildingText.Format(this, "ui.residents.summary.population", world.Residents.Count, places)).Append("     ");
        if (homeless > 0)
        {
            _text.Append(BuildingText.Format(this, "ui.residents.summary.homeless", homeless)).Append("     ");
        }

        _text.Append(days < 0
            ? Tr("ui.residents.summary.food_none")
            : BuildingText.Format(this, "ui.residents.summary.food", days)).Append("     ");
        _text.Append(BuildingText.Format(this, "ui.residents.summary.tax", FoodSupply.TaxPerDay(sim)));
        string text = _text.ToString();
        if (!string.Equals(text, _summaryShown, StringComparison.Ordinal))
        {
            _summaryShown = text;
            _summary.Text = text;
        }
    }

    private static Label Cell(string key, int width, List<Label>? group)
    {
        Label label = UiTheme.Label(key, UiTheme.ListHeader);
        label.CustomMinimumSize = new Vector2(width, Tok.ButtonCompactHeight);
        label.VerticalAlignment = VerticalAlignment.Center;
        label.HorizontalAlignment = width == Row.CombatWidth ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        group?.Add(label);
        return label;
    }

    /// <summary>One pooled row of the table.</summary>
    public sealed class Row
    {
        internal static int NameWidth => Tok.CardWidth - Tok.SpaceL;

        internal static int ProfessionWidth => Tok.CardWidth + Tok.SpaceL;

        internal static int HomeWidth => Tok.IconXl + Tok.SpaceXl;

        internal static int HealthWidth => Tok.IconXl + Tok.SpaceXl;

        internal static int CombatWidth => Tok.IconXl;

        internal static int PriorityWidth => Tok.IconXl + Tok.SpaceL;

        private readonly ResidentsWindow _window;
        private readonly TextureRect _icon;
        private readonly Label _name;
        private readonly StatusLine _state;
        private readonly Label _home;
        private readonly Control[] _plain;
        private readonly Bar _health;
        private readonly Label _combat;
        private int _hpShown = int.MinValue;
        private int _maxShown = Unset;
        private int _skillShown = Unset;
        private int _nameIndex = Unset;
        private int _stateKey = Unset;
        private int _homeKey = Unset;
        private bool _focused;
        // Priorities sent and not yet seen in Core (Unset when none), with the time (msec) after which they are dropped.
        private readonly int[] _pending;
        private readonly ulong[] _pendingUntil;
        private string? _professionShown;
        private string? _pendingProfession;
        private ulong _pendingProfessionUntil;
        private EntityId _popupEntity = EntityId.None;

        internal Row(ResidentsWindow window)
        {
            _window = window;
            Root = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.RowPanel, CustomMinimumSize = new Vector2(0, Tok.RowHeight) };
            var cells = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            Root.AddChild(cells);

            var identity = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow, CustomMinimumSize = new Vector2(NameWidth, 0) };
            _icon = new TextureRect
            {
                Name = "Icon",
                MouseFilter = MouseFilterEnum.Ignore,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(Tok.IconM, Tok.IconM),
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            };
            _name = Text(0, UiTheme.Strong);
            _name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            identity.AddChild(_icon);
            identity.AddChild(_name);
            cells.AddChild(identity);

            Profession = new MenuButton
            {
                CustomMinimumSize = new Vector2(ProfessionWidth, Tok.ButtonCompactHeight),
                FocusMode = Control.FocusModeEnum.None,
                Flat = false,
                ThemeTypeVariation = UiTheme.CompactButton,
                TooltipText = "ui.residents.profession.tooltip",
            };
            Profession.AboutToPopup += () => _popupEntity = Entity;
            Profession.GetPopup().IdPressed += OnProfessionChosen;
            cells.AddChild(Profession);

            _state = new StatusLine("ResidentState" + window._rows.Count.ToString(CultureInfo.InvariantCulture)) { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            _home = Text(HomeWidth, null);
            _health = new Bar("ResidentHealth" + window._rows.Count.ToString(CultureInfo.InvariantCulture)) { CustomMinimumSize = new Vector2(HealthWidth, Tok.SpaceM) };
            var healthSlot = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(HealthWidth, 0) };
            healthSlot.AddChild(_health);
            _combat = Text(CombatWidth, null);
            _combat.HorizontalAlignment = HorizontalAlignment.Center;
            _plain = [_state, _home, healthSlot, _combat];
            foreach (Control cell in _plain)
            {
                cells.AddChild(cell);
            }

            Priorities = new Button[JobKinds.WorkTypes.Count];
            for (int i = 0; i < Priorities.Length; i++)
            {
                int slot = i;
                var button = new Button
                {
                    CustomMinimumSize = new Vector2(PriorityWidth, Tok.ButtonCompactHeight),
                    FocusMode = Control.FocusModeEnum.None,
                    ThemeTypeVariation = UiTheme.CompactButton,
                    Visible = false,
                };
                button.Pressed += () => OnPriorityPressed(slot);
                Priorities[i] = button;
                cells.AddChild(button);
            }

            Shown = new int[Priorities.Length];
            Array.Fill(Shown, Unset);
            _pending = new int[Priorities.Length];
            _pendingUntil = new ulong[Priorities.Length];
            Array.Fill(_pending, Unset);
            SetFine(window.FineTuning);
        }

        /// <summary>The row container.</summary>
        public PanelContainer Root { get; }

        /// <summary>The resident this row shows.</summary>
        public EntityId Entity { get; private set; }

        /// <summary>The profession drop-down.</summary>
        public MenuButton Profession { get; }

        /// <summary>The priority buttons in <see cref="JobKinds.WorkTypes"/> order.</summary>
        public Button[] Priorities { get; }

        /// <summary>The state text.</summary>
        public string StateText => _state.Text;

        /// <summary>The kind of the state line (good: at work, bad: stuck, warn: has no place, muted: other).</summary>
        public StatusKind StateKind => _state.Kind;

        /// <summary>The name text.</summary>
        public string NameText => _name.Text;

        /// <summary>The home text.</summary>
        public string HomeText => _home.Text;

        /// <summary>The health shown (-1 when the resident is no fighter).</summary>
        public int HealthShown => _hpShown;

        /// <summary>The fighting skill shown.</summary>
        public string CombatText => _combat.Text;

        /// <summary>True while the row is the one the window was asked to focus.</summary>
        public bool IsFocused => _focused;

        /// <summary>Shows the matrix of priorities (<paramref name="fine"/>) or the state columns.</summary>
        internal void SetFine(bool fine)
        {
            foreach (Control cell in _plain)
            {
                cell.Visible = !fine;
            }

            foreach (Button button in Priorities)
            {
                button.Visible = fine;
            }
        }

        /// <summary>Shows health <paramref name="hp"/> of <paramref name="max"/> (-1: no combat record) and the fighting skill.</summary>
        internal void ShowHealth(int hp, int max, int skill)
        {
            if (hp != _hpShown || max != _maxShown)
            {
                _hpShown = hp;
                _maxShown = max;
                _health.Visible = hp >= 0;
                _health.Set(hp, max);
                _health.TooltipText = string.Create(CultureInfo.InvariantCulture, $"{Math.Max(0, hp)} / {max}");
                int permille = max > 0 ? hp * 1000 / max : 1000;
                _health.Kind = permille < 350 ? BarKind.Bad : permille < 700 ? BarKind.Warn : BarKind.Good;
            }

            if (skill != _skillShown)
            {
                _skillShown = skill;
                _combat.Text = skill.ToString(CultureInfo.InvariantCulture);
            }
        }

        // Displayed priorities: Core's value, or the value just sent while Core has not confirmed it.
        private int[] Shown { get; }

        internal void Show(ResidentsWindow window, ContentCatalog content, IReadOnlyList<string> names, EntityId entity, Resident resident, ResidentJob job, StorageRefusal refusal, StorageRefusal idle, IdleReason why, bool focused, bool languageDirty)
        {
            if (entity != Entity)
            {
                Entity = entity;
                _nameIndex = Unset;
                _stateKey = Unset;
                _homeKey = Unset;
                _professionShown = null;
                _pendingProfession = null;
                Array.Fill(Shown, Unset);
                Array.Fill(_pending, Unset);
            }

            if (languageDirty)
            {
                _professionShown = null;
                _stateKey = Unset;
                _homeKey = Unset;
            }

            if (resident.Name != _nameIndex)
            {
                _nameIndex = resident.Name;
                _name.Text = names[resident.Name];
            }

            ShowProfession(window, content, resident);

            // One integer stands for the state, the job type and its phase: the text is rebuilt only when it changes.
            int stateKey = ((int)resident.State << 16) | ((int)job.Kind << 8) | (int)job.Phase;
            if (refusal != StorageRefusal.None)
            {
                // An idle resident whose load no storage takes: the reason and the item replace "waiting for work".
                stateKey = (1 << 30) | ((int)refusal << 24) | (job.CarryItem.Value & 0xFFFFFF);
            }
            else if (idle != StorageRefusal.None)
            {
                // An idle resident with empty hands whose own work no storage has room for: "no room in the storages".
                stateKey = (1 << 29) | (int)idle;
            }
            else if (why.Cause != IdleCause.None)
            {
                // Wave 1a (UI-016): its trade has no place for it — no field, all fields taken, no order in the workshop; wave 1b:
                // its stock is at the limit, a laborer without hands work.
                stateKey = (1 << 28) | ((int)why.Cause << 8) | (int)why.Kind;
            }

            // Wave 4 (ECO-039): what a specialist does — the healer treats the wounded or waits for them, the smith wants a forge.
            int special = refusal == StorageRefusal.None && idle == StorageRefusal.None && job.Kind == JobKind.None && window.Host is { } host
                ? SpecialistDuty(host.Simulation, content, entity, resident)
                : 0;
            if (special != 0)
            {
                stateKey = (1 << 27) | special;
            }

            if (stateKey != _stateKey || languageDirty)
            {
                _stateKey = stateKey;
                if (refusal != StorageRefusal.None)
                {
                    _state.Set(StatusKind.Bad, DescribeRefusal(window, content, refusal, job));
                }
                else if (idle != StorageRefusal.None)
                {
                    _state.Set(StatusKind.Bad, window.Tr(IdleRefusalKey(idle)));
                }
                else if (special != 0)
                {
                    _state.Set(special == 1 ? StatusKind.Good : special == 2 ? StatusKind.Muted : StatusKind.Warn, window.Tr(SpecialistKeys[special]));
                }
                else if (why.Cause != IdleCause.None)
                {
                    // A rest by choice (the stock is at its limit, nothing to do) is no trouble; a trade without a place is.
                    _state.Set(why.Cause is IdleCause.LimitReached or IdleCause.NoHandsWork ? StatusKind.Muted : StatusKind.Warn, window.Tr(IdleReasonKey(why)));
                }
                else
                {
                    _state.Set(job.Kind != JobKind.None && resident.State is ResidentState.Walking or ResidentState.Working ? StatusKind.Good : StatusKind.Muted,
                        DescribeState(window, resident.State, job));
                }
            }

            int homeKey = resident.Home != EntityId.None ? 1 : 0;
            if (homeKey != _homeKey)
            {
                _homeKey = homeKey;
                _home.Text = window.Tr(homeKey == 1 ? "ui.residents.home.yes" : "ui.residents.home.no");
                _home.ThemeTypeVariation = homeKey == 1 ? UiTheme.Muted : UiTheme.BadText;
            }

            // A job type the profession may not take is shut (soldiers train only; 25.10.2026: craftsmen craft only); Core
            // refuses a priority for it anyway.
            var profession = content.Get<ProfessionDef>(resident.Profession);
            for (int i = 0; i < Priorities.Length; i++)
            {
                bool allowed = WorkPriorities.Allows(profession, JobKinds.WorkTypes[i]);
                if (Priorities[i].Disabled == allowed)
                {
                    Priorities[i].Disabled = !allowed;
                    Priorities[i].TooltipText = allowed ? string.Empty
                        : WorkPriorities.IsSoldier(profession) ? "ui.residents.priority.soldier_only"
                        : WorkPriorities.IsCraftsman(profession) ? "ui.residents.priority.craftsman_only"
                        : JobKinds.WorkTypes[i] == JobKind.Farm ? "ui.residents.priority.farmer_only"
                        : "ui.residents.priority.no_training";
                }
            }

            for (int i = 0; i < Priorities.Length; i++)
            {
                int priority = resident.Priorities.Get(JobKinds.WorkTypes[i]);
                if (_pending[i] != Unset)
                {
                    // Drop the sent value once Core shows it, or when Core did not take it in time.
                    if (priority == _pending[i] || Time.GetTicksMsec() >= _pendingUntil[i])
                    {
                        _pending[i] = Unset;
                    }
                    else
                    {
                        priority = _pending[i];
                    }
                }

                if (priority != Shown[i])
                {
                    Shown[i] = priority;
                    Priorities[i].Text = priority == 0 ? "-" : priority.ToString(CultureInfo.InvariantCulture);
                }
            }

            if (focused != _focused)
            {
                _focused = focused;
                Root.ThemeTypeVariation = focused ? UiTheme.RowChosenPanel : UiTheme.RowPanel;
            }
        }

        // Wave 4: the status keys of a specialist's duty (SpecialistDuty), by its number.
        private static readonly string[] SpecialistKeys =
            [string.Empty, "ui.residents.state.healer_treats", "ui.residents.state.healer_waits", "ui.residents.state.smith_no_forge"];

        // 1 a healer by the wounded, 2 a healer with nobody to treat, 3 a smith at no forge; 0 for anyone else.
        private static int SpecialistDuty(CoreSimulation sim, ContentCatalog content, EntityId entity, Resident resident)
        {
            if (content.Combat.Specialists is not { } work)
            {
                return 0;
            }

            string id = content.Get(resident.Profession).Id;
            if (string.Equals(id, work.Healer, StringComparison.Ordinal))
            {
                return Core.Combat.Healing.PatientOf(sim, entity) != EntityId.None ? 1 : 2;
            }

            return string.Equals(id, work.Smith, StringComparison.Ordinal) && WorkCrews.WorkplaceOf(sim.World!, entity) == EntityId.None ? 3 : 0;
        }

        internal static string IdleRefusalKey(StorageRefusal idle) => idle switch
        {
            StorageRefusal.Full => "ui.residents.state.idle_full",
            StorageRefusal.OutpostFull => "ui.residents.state.idle_outpost_full",
            StorageRefusal.Filtered => "ui.residents.state.idle_filtered",
            StorageRefusal.LimitReached => "ui.residents.state.idle_limit",
            _ => "ui.residents.state.idle_no_storage",
        };

        // "ui.residents.idle.no_workplace.farm", "ui.residents.idle.full.craft", "ui.residents.idle.no_order.craft"…; wave 1b:
        // "ui.residents.idle.limit.chop" (its stock is at the limit: it rests or does hands work), "ui.residents.idle.no_hands_work".
        internal static string IdleReasonKey(IdleReason why) => why.Cause == IdleCause.NoHandsWork ? "ui.residents.idle.no_hands_work"
            : "ui.residents.idle." + why.Cause switch
            {
                IdleCause.NoWorkplace => "no_workplace",
                IdleCause.WorkplacesFull => "full",
                IdleCause.LimitReached => "limit",
                _ => "no_order",
            } + "." + JobKinds.Names[(int)why.Kind];

        private static string DescribeRefusal(ResidentsWindow window, ContentCatalog content, StorageRefusal refusal, ResidentJob job)
        {
            string key = refusal switch
            {
                StorageRefusal.Filtered => "ui.residents.state.load_filtered",
                StorageRefusal.Full => "ui.residents.state.load_full",
                StorageRefusal.OutpostFull => "ui.residents.state.load_outpost_full",
                StorageRefusal.Unreachable => "ui.residents.state.load_unreachable",
                _ => "ui.residents.state.load_no_storage",
            };
            return BuildingText.Format(window, key, window.Tr(content.Get<ItemDef>(job.CarryItem).EffectiveNameKey));
        }

        private static string DescribeState(ResidentsWindow window, ResidentState state, ResidentJob job)
        {
            if (job.Kind != JobKind.None && state is ResidentState.Walking or ResidentState.Working)
            {
                string work = window.Tr("ui.residents.work." + JobKinds.Names[(int)job.Kind]);
                // «Собирает ягоды: идёт на место» is a technical line (04_ui_design §B5): the phase is named only when it says
                // something the work does not (a load on its way to a storage, the inputs fetched, a convoy waiting).
                return job.Phase is JobPhase.None or JobPhase.ToTarget or JobPhase.Working
                    ? work
                    : BuildingText.Format(window, "ui.residents.work_format", work, window.Tr("ui.residents.phase." + JobKinds.PhaseNames[(int)job.Phase]));
            }

            return window.Tr("ui.residents.state." + state.ToString().ToLowerInvariant());
        }

        // Shows the profession (the one just chosen while Core has not confirmed it) and rebuilds the drop-down on change.
        private void ShowProfession(ResidentsWindow window, ContentCatalog content, Resident resident)
        {
            var def = content.Get<ProfessionDef>(resident.Profession);
            if (_pendingProfession is not null
                && (string.Equals(def.Id, _pendingProfession, StringComparison.Ordinal) || Time.GetTicksMsec() >= _pendingProfessionUntil))
            {
                _pendingProfession = null;
            }

            string shownId = _pendingProfession ?? def.Id;
            PopupMenu popup = Profession.GetPopup();
            if (string.Equals(shownId, _professionShown, StringComparison.Ordinal) || popup.Visible)
            {
                // Unchanged, or the list is open: clearing it now would drop the item under the cursor (retried next refresh).
                return;
            }

            _professionShown = shownId;
            Profession.Text = window.Tr("profession." + shownId + ".name");
            _icon.Texture = ProfessionIcon(shownId);
            // A soldier keeps its profession for good (25.10.2026: no disbanding): its drop-down is shut, the tooltip says why.
            bool soldier = WorkPriorities.IsSoldier(def);
            bool ordinary = string.Equals(def.Kind, OrdinaryKind, StringComparison.Ordinal) && !soldier;
            Profession.Disabled = !ordinary;
            Profession.TooltipText = soldier ? "ui.residents.soldier_for_good" : "ui.residents.profession.tooltip";
            popup.Clear();
            if (!ordinary)
            {
                return;
            }

            for (int i = 0; i < window._ordinary.Count; i++)
            {
                popup.AddRadioCheckItem(window.Tr("profession." + window._ordinary[i] + ".name"), i);
                popup.SetItemChecked(i, string.Equals(window._ordinary[i], shownId, StringComparison.Ordinal));
            }
        }

        private static Label Text(int width, string? variation)
        {
            Label label = UiTheme.Label(string.Empty, variation);
            label.CustomMinimumSize = new Vector2(width, 0);
            label.VerticalAlignment = VerticalAlignment.Center;
            label.ClipText = true;
            return label;
        }

        private void OnProfessionChosen(long index)
        {
            // The resident remembered when the list opened: rows are pooled and may show someone else by now.
            if (index >= 0 && index < _window._ordinary.Count && _popupEntity != EntityId.None && _window.Host is { } host)
            {
                string id = _window._ordinary[(int)index];
                host.Send(new SetProfessionCommand(_popupEntity, id));
                if (_popupEntity == Entity)
                {
                    _pendingProfession = id;
                    _pendingProfessionUntil = Time.GetTicksMsec() + PendingMsec;
                    _professionShown = null;
                    _window.Refresh();
                }
            }
        }

        private void OnPriorityPressed(int slot)
        {
            if (_window.Host is not { } host)
            {
                return;
            }

            // Step from the displayed value, so two quick clicks give 0 to 1 to 2 even before Core has ticked.
            int next = (Math.Max(Shown[slot], 0) + 1) % (WorkPriorities.Max + 1);
            host.Send(new SetWorkPriorityCommand(Entity, JobKinds.NameOf(JobKinds.WorkTypes[slot]), next));
            _pending[slot] = next;
            _pendingUntil[slot] = Time.GetTicksMsec() + PendingMsec;
            Shown[slot] = next;
            Priorities[slot].Text = next == 0 ? "-" : next.ToString(CultureInfo.InvariantCulture);
        }
    }
}
