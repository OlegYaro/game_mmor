using System.Globalization;
using System.Text;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Game.Sim;
using Game.Ui.Card;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Ui;

/// <summary>
/// The page «Люди» of the window «Город» (P; UI v2 wave 5, CONTROLS §3, mockups 05_info; step 2 wave 2.6b, UX-35: the hub «Люди» became
/// this page, its head carries the window's page bar; FR-UI-04, FR-NPC-05): the residents — a portrait and the name, the trade, what the
/// resident does now (a <see cref="StatusLine"/>), the home, the health and the fighting skill; filters «Все / Без дома / Стоят». The
/// head says how many live here and where, the food and the tax. Step 2 wave 2.3в
/// (CUT-01): the trades' «хочу N» strip, the presets «Сначала еда / Строить / Оборона» and the drop-down of the trade are gone — the
/// trades take laborers by themselves, the one production knob is «держать N» of a good, and a resident is pinned to a building in its
/// card or in «Назначения». The window only shows <see cref="GameWorld.Residents"/>; it sends nothing. Rows are pooled and a row's text
/// is set only when its values change.
/// </summary>
public partial class ResidentsWindow : KitWindow
{
    /// <summary>Filter «Все».</summary>
    public const int FilterAll = 0;

    /// <summary>Filter «Без дома».</summary>
    public const int FilterHomeless = 1;

    /// <summary>Filter «Стоят»: residents waiting for work.</summary>
    public const int FilterIdle = 2;

    private const int Unset = -1;
    private const string NameListId = "human_names";

    private static readonly Dictionary<string, AtlasTexture> _icons = new(StringComparer.Ordinal);

    private readonly List<Row> _rows = [];
    private readonly StringBuilder _text = new();
    private IReadOnlyList<string> _names = [];
    private VBoxContainer _list = null!;
    private ScrollContainer _scroll = null!;
    private Label _summary = null!;
    private Label _empty = null!;
    private Label _count = null!;
    private Segmented _filters = null!;
    private string _summaryShown = string.Empty;
    private HBoxContainer _stewardRow = null!;
    private Segmented? _course;
    private Label _courseTip = null!;
    private ContentCatalog? _coursesFor;
    private int _pendingCourse = Unset;
    private ulong _pendingUntil;
    private EntityId _focus = EntityId.None;
    private bool _scrollToFocus;
    private bool _languageDirty = true;
    private int _filter = FilterAll;

    /// <summary>Number of rows currently shown (for the smoke test).</summary>
    public int ShownRows { get; private set; }

    /// <summary>The summary line of the head.</summary>
    public string SummaryText => _summary.Text;

    /// <summary>The filter of the list.</summary>
    public int Filter => _filter;

    /// <summary>The steward's course switch (step 3a, wave 3а.6, UX-09), made with the content; null before the first refresh.</summary>
    public Segmented? CourseSwitch => _course;

    /// <summary>The line under the switch: what the chosen course does and which goods it holds.</summary>
    public string CourseTipText => _courseTip.Text;

    /// <inheritdoc/>
    protected override string TitleKey => "ui.hub.city";

    /// <inheritdoc/>
    protected override WindowClass Class => WindowClass.Hub;

    /// <inheritdoc/>
    protected override string? HeadKey => "K";

    /// <inheritdoc/>
    protected override Texture2D? HeadIcon => WorkshopUi.WindowIcon("stocks");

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

    /// <summary>Opens the window and highlights the row of <paramref name="resident"/>, scrolling to it.</summary>
    public void Focus(EntityId resident)
    {
        _focus = resident;
        _scrollToFocus = resident != EntityId.None;
        if (_scrollToFocus)
        {
            // A row the filter hides cannot be shown: the filter goes back to «Все».
            _filter = FilterAll;
            _filters.Select(FilterAll);
        }

        Open();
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
    protected override void BuildHeadExtras(HBoxContainer head)
    {
        ArgumentNullException.ThrowIfNull(head);
        _summary = UiTheme.Label(string.Empty, UiTheme.Muted);
        _summary.Name = "Summary";
        _summary.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _summary.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        head.AddChild(_summary);
    }

    /// <inheritdoc/>
    protected override void BuildBody(VBoxContainer body, HBoxContainer footer)
    {
        ArgumentNullException.ThrowIfNull(body);
        body.SizeFlagsVertical = SizeFlags.ExpandFill;
        body.AddChild(BuildPeople());
    }

    // The filters and the residents.
    private VBoxContainer BuildPeople()
    {
        var right = new VBoxContainer
        {
            Name = "People",
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            ThemeTypeVariation = UiTheme.TightColumn,
        };

        // Step 3a, wave 3а.6 (UX-09): the steward's course — four positions, the switch is made with the content (UpdateSteward).
        _stewardRow = new HBoxContainer { Name = "Steward", MouseFilter = MouseFilterEnum.Ignore };
        Label steward = Caps("ui.steward.title");
        steward.TooltipText = "ui.steward.tip";
        steward.MouseFilter = MouseFilterEnum.Pass;
        _stewardRow.AddChild(steward);
        _courseTip = UiTheme.Label(string.Empty, UiTheme.Muted);
        _courseTip.Name = "CourseTip";
        _courseTip.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _courseTip.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _courseTip.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _courseTip.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _stewardRow.AddChild(_courseTip);
        right.AddChild(_stewardRow);

        var tools = new HBoxContainer { Name = "Tools", MouseFilter = MouseFilterEnum.Ignore };
        tools.AddChild(Caps("ui.residents.people"));
        _count = UiTheme.Label(string.Empty, UiTheme.Muted);
        _count.Name = "Count";
        _count.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _count.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _count.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        tools.AddChild(_count);
        _filters = new Segmented("ResidentsFilter", ["ui.residents.filter.all", "ui.residents.filter.homeless", "ui.residents.filter.idle"]);
        _filters.Chosen += index =>
        {
            _filter = index;
            Refresh();
        };
        tools.AddChild(_filters);
        right.AddChild(tools);

        // The header sits in the same panel as a row, so its columns start where the rows' do.
        var headerPanel = new PanelContainer { Name = "HeaderPanel", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.RowPanel };
        var header = new HBoxContainer { Name = "Header", MouseFilter = MouseFilterEnum.Ignore };
        headerPanel.AddChild(header);
        header.AddChild(Cell("ui.residents.col.name", Row.NameWidth));
        header.AddChild(Cell("ui.residents.col.profession", Row.ProfessionWidth));
        Label state = Cell("ui.residents.col.state", 0);
        state.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        header.AddChild(state);
        header.AddChild(Cell("ui.residents.col.home", Row.HomeWidth));
        header.AddChild(Cell("ui.residents.col.health", Row.HealthWidth));
        Label combat = Cell("ui.residents.col.combat", Row.CombatWidth);
        combat.TooltipText = "ui.residents.col.combat.tooltip";
        combat.MouseFilter = MouseFilterEnum.Stop;
        combat.HorizontalAlignment = HorizontalAlignment.Center;
        header.AddChild(combat);
        right.AddChild(headerPanel);
        _scroll = new ScrollContainer
        {
            Name = "Scroll",
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(0, Tok.RowHeight * 4),
        };
        _list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        _scroll.AddChild(_list);
        right.AddChild(_scroll);
        _empty = UiTheme.Label("ui.residents.empty", UiTheme.Muted, HorizontalAlignment.Center);
        _empty.Name = "Empty";
        right.AddChild(_empty);
        return right;
    }

    /// <inheritdoc/>
    protected override void OnBound()
    {
        foreach (NameListDef list in Host!.Content.Names)
        {
            // The list residents draw their names from (the same id Core uses).
            if (string.Equals(list.Id, NameListId, StringComparison.Ordinal))
            {
                _names = list.Names;
            }
        }

        // The rows of an old pool may show the old content: drop them, they are rebuilt on demand.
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
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        int shown = 0;
        int housed = 0;
        for (int i = 0; i < owners.Length; i++)
        {
            housed += residents[i].Home != EntityId.None ? 1 : 0;
            if (!Passes(residents[i]))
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
            IdleReason why = JobBoard.IdleReasonOf(sim, owners[i]);
            row.Show(this, content, _names, owners[i], residents[i], world.Jobs.Get(owners[i]), why, owners[i] == _focus, _languageDirty);
            bool fights = world.Combatants.TryGet(owners[i], out Core.Combat.Combatant fighter);
            row.ShowHealth(fights ? fighter.Hp : -1, fights ? Core.Combat.Combatants.MaxHp(sim, owners[i]) : 0, ResidentFaces.FightOf(residents[i]));
            row.ShowFace(ResidentFaces.PortraitOf(sim, owners[i]));
        }

        for (int i = shown; i < _rows.Count; i++)
        {
            _rows[i].Root.Visible = false;
        }

        ShownRows = shown;
        _empty.Visible = shown == 0;
        _count.Text = BuildingText.Format(this, "ui.residents.count", shown, world.Residents.Count);
        UpdateSteward(sim);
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

    /// <summary>Picks course <paramref name="index"/> as a press of the switch does (smoke tests).</summary>
    public void ChooseCourse(int index)
    {
        if (Host is not { IsRunning: true } host || StewardText.Choose(host.Simulation, index) is not { } command)
        {
            return;
        }

        host.Send(command);
        _pendingCourse = index;
        _pendingUntil = Time.GetTicksMsec() + 3000;
        _course?.Select(index);
        UpdateSteward(host.Simulation);
    }

    // Step 3a, wave 3а.6 (UX-09): the switch shows Core's course (the one just chosen until Core has it), the line what it does and holds.
    private void UpdateSteward(CoreSimulation sim)
    {
        if (!ReferenceEquals(_coursesFor, sim.Content))
        {
            _course?.QueueFree();
            _course = new Segmented("StewardCourse", StewardText.CourseKeys(sim.Content)) { SizeFlagsVertical = SizeFlags.ShrinkCenter };
            _course.Chosen += ChooseCourse;
            _stewardRow.AddChild(_course);
            _stewardRow.MoveChild(_course, 1);
            _coursesFor = sim.Content;
            _languageDirty = true;
        }

        int course = StewardText.CourseIndex(sim);
        if (_pendingCourse != Unset && (_pendingCourse == course || Time.GetTicksMsec() >= _pendingUntil))
        {
            _pendingCourse = Unset;
        }

        int shown = _pendingCourse != Unset ? _pendingCourse : course;
        if (_course!.Selected != shown)
        {
            _course.Select(shown);
        }

        _text.Clear();
        _text.Append(Tr(StewardText.TipKey(sim.Content.Steward.Courses[shown].Id)));
        IReadOnlyList<StewardHold> holds = StewardText.Holds(sim);
        if (holds.Count > 0)
        {
            _text.Append("  ").Append(BuildingText.Format(this, "ui.steward.holds", string.Join(", ", holds.Select(h =>
                Tr("ui.storage.limit." + h.Limit) + " " + h.Hold.ToString(CultureInfo.InvariantCulture) + (h.Pinned ? " " + Tr("ui.steward.pinned_mark") : string.Empty)))));
        }

        string tip = _text.ToString();
        if (!string.Equals(tip, _courseTip.Text, StringComparison.Ordinal))
        {
            _courseTip.Text = tip;
        }
    }

    // True when the filter lets the resident through.
    private bool Passes(Resident resident) => _filter switch
    {
        FilterHomeless => resident.Home == EntityId.None,
        FilterIdle => resident.State == ResidentState.Idle,
        _ => true,
    };

    private void UpdateSummary(CoreSimulation sim, GameWorld world, int housed)
    {
        int places = housed + Housing.TotalFreePlaces(sim);
        long days = FoodSupply.DaysLeft(sim);
        // Step 4, wave 4.5: the levy's servicemen live in the barracks — no residents, no homeless.
        int homeless = Housing.CountHomeless(world);
        _text.Clear();
        _text.Append(BuildingText.Format(this, "ui.residents.summary.population", Construction.SettlementPopulation(sim), places)).Append("  ·  ");
        if (homeless > 0)
        {
            _text.Append(BuildingText.Format(this, "ui.residents.summary.homeless", homeless)).Append("  ·  ");
        }

        _text.Append(days < 0
            ? Tr("ui.residents.summary.food_none")
            : BuildingText.Format(this, "ui.residents.summary.food", days)).Append("  ·  ");
        _text.Append(BuildingText.Format(this, "ui.residents.summary.tax", FoodSupply.TaxPerDay(sim)));
        string text = _text.ToString();
        if (!string.Equals(text, _summaryShown, StringComparison.Ordinal))
        {
            _summaryShown = text;
            _summary.Text = text;
        }
    }

    private static Label Caps(string key)
    {
        Label label = UiTheme.Label(key, UiTheme.CapsLabel);
        label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        return label;
    }

    private static Label Cell(string key, int width)
    {
        Label label = UiTheme.Label(key, UiTheme.ListHeader);
        label.CustomMinimumSize = new Vector2(width, Tok.ButtonCompactHeight);
        label.VerticalAlignment = VerticalAlignment.Center;
        return label;
    }

    /// <summary>One pooled row of the list.</summary>
    public sealed class Row
    {
        internal static int NameWidth => Tok.CardWidth + Tok.IconL;

        internal static int ProfessionWidth => Tok.CardWidth + Tok.SpaceL;

        internal static int HomeWidth => Tok.IconXl + Tok.SpaceXl;

        internal static int HealthWidth => Tok.IconXl + Tok.SpaceXl;

        internal static int CombatWidth => Tok.IconXl;

        private readonly PortraitSlot _face;
        private readonly Label _name;
        private readonly StatusLine _state;
        private readonly Label _home;
        private readonly Bar _health;
        private readonly Label _combat;
        private readonly TextureRect _professionIcon;
        private readonly Label _profession;
        private int _hpShown = int.MinValue;
        private int _maxShown = Unset;
        private int _skillShown = Unset;
        private int _nameIndex = Unset;
        private int _stateKey = Unset;
        private int _homeKey = Unset;
        private bool _focused;
        private string? _professionShown;

        internal Row(ResidentsWindow window)
        {
            Root = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.RowPanel, CustomMinimumSize = new Vector2(0, Tok.IconL) };
            var cells = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            Root.AddChild(cells);

            var identity = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow, CustomMinimumSize = new Vector2(NameWidth, 0) };
            _face = new PortraitSlot(Tok.IconM + Tok.SpaceS, false) { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
            _name = Text(0, UiTheme.Strong);
            _name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            identity.AddChild(_face);
            identity.AddChild(_name);
            cells.AddChild(identity);

            // The trade is shown, not chosen (step 2 wave 2.3в): the trades take laborers by themselves; the tooltip says how to pin.
            var trade = new HBoxContainer
            {
                MouseFilter = MouseFilterEnum.Pass,
                ThemeTypeVariation = UiTheme.TightRow,
                CustomMinimumSize = new Vector2(ProfessionWidth, Tok.ButtonCompactHeight),
                TooltipText = "ui.residents.profession.tooltip",
            };
            _professionIcon = new TextureRect
            {
                MouseFilter = MouseFilterEnum.Ignore,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(Tok.IconM, Tok.IconM),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
            };
            _profession = Text(0, null);
            _profession.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            trade.AddChild(_professionIcon);
            trade.AddChild(_profession);
            cells.AddChild(trade);

            _state = new StatusLine("ResidentState" + window._rows.Count.ToString(CultureInfo.InvariantCulture), wrap: true) { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            _home = Text(HomeWidth, null);
            _health = new Bar("ResidentHealth" + window._rows.Count.ToString(CultureInfo.InvariantCulture)) { CustomMinimumSize = new Vector2(HealthWidth, Tok.SpaceM) };
            var healthSlot = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(HealthWidth, 0) };
            _health.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            healthSlot.AddChild(_health);
            _combat = Text(CombatWidth, null);
            _combat.HorizontalAlignment = HorizontalAlignment.Center;
            cells.AddChild(_state);
            cells.AddChild(_home);
            cells.AddChild(healthSlot);
            cells.AddChild(_combat);
        }

        /// <summary>The row container.</summary>
        public PanelContainer Root { get; }

        /// <summary>The resident this row shows.</summary>
        public EntityId Entity { get; private set; }

        /// <summary>The trade's name shown.</summary>
        public string ProfessionText => _profession.Text;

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

        /// <summary>True while the portrait shows a face.</summary>
        public bool HasFace => !_face.Empty;

        /// <summary>Shows the portrait <paramref name="portrait"/>.</summary>
        internal void ShowFace(string? portrait) => _face.Show(portrait, string.Empty, -1, _focused);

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

        internal void Show(ResidentsWindow window, ContentCatalog content, IReadOnlyList<string> names, EntityId entity, Resident resident, ResidentJob job, IdleReason why, bool focused, bool languageDirty)
        {
            if (entity != Entity)
            {
                Entity = entity;
                _nameIndex = Unset;
                _stateKey = Unset;
                _homeKey = Unset;
                _professionShown = null;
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
                _name.Text = (uint)resident.Name < (uint)names.Count ? names[resident.Name] : "?";
            }

            ShowProfession(window, content.Get(resident.Profession).Id);

            // One integer stands for the state, the job type and its phase: the text is rebuilt only when it changes.
            int stateKey = ((int)resident.State << 16) | ((int)job.Kind << 8) | (int)job.Phase;
            bool noRoom = IsNoRoom(why);
            if (noRoom && job.IsCarrying)
            {
                // An idle resident whose load finds no room: the reason and the item replace "waiting for work".
                stateKey = (1 << 30) | ((int)why.Cause << 24) | (job.CarryItem.Value & 0xFFFFFF);
            }
            else if (why.Cause != IdleCause.None)
            {
                // Wave 1a (UI-016): its trade has no place for it — no field, all fields taken; wave 1b: its stock is at the limit,
                // a laborer without hands work; step 2 wave 2.3г: no room in the storages for its work.
                stateKey = (1 << 28) | ((int)why.Cause << 8) | (int)why.Kind;
            }

            // Wave 4 (ECO-039): what a specialist does — the healer treats the wounded or waits for them, the smith wants a forge.
            int special = !noRoom && job.Kind == JobKind.None && window.Host is { } host
                ? SpecialistDuty(host.Simulation, content, entity, resident)
                : 0;
            if (special != 0)
            {
                stateKey = (1 << 27) | special;
            }

            if (stateKey != _stateKey || languageDirty)
            {
                _stateKey = stateKey;
                if (noRoom)
                {
                    _state.Set(StatusKind.Bad, NoRoomText(window, content, why, job));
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

        /// <summary>
        /// True when <paramref name="why"/> says the storages have no room (step 2 wave 2.3г: the storages hold their capacity in
        /// units; full, or no storage at all): the resident's state reads as trouble.
        /// </summary>
        internal static bool IsNoRoom(IdleReason why) => why.Cause is IdleCause.StoragesFull or IdleCause.OutpostFull;

        /// <summary>
        /// The words for a resident the storages have no room for (<see cref="IsNoRoom"/>): with a load in hand "nowhere to put {item}",
        /// else "no room in the storages"; on an outpost's land (step 2 wave 2.4б) "the outpost is full, waits for the cart at 06:00".
        /// </summary>
        internal static string NoRoomText(Node owner, ContentCatalog content, IdleReason why, ResidentJob job)
        {
            bool outpost = why.Cause == IdleCause.OutpostFull;
            string hour = string.Create(CultureInfo.InvariantCulture, $"{content.Economy.OutpostCart.Hour:D2}:00");
            if (!job.IsCarrying)
            {
                return outpost ? BuildingText.Format(owner, "ui.residents.state.idle_outpost_full", hour) : owner.Tr("ui.residents.state.idle_full");
            }

            string item = owner.Tr(content.Get<ItemDef>(job.CarryItem).EffectiveNameKey);
            return outpost
                ? BuildingText.Format(owner, "ui.residents.state.load_outpost_full", item, hour)
                : BuildingText.Format(owner, "ui.residents.state.load_full", item);
        }

        // "ui.residents.idle.no_workplace.farm", "ui.residents.idle.full.craft"…; wave 1b: "ui.residents.idle.limit.chop" (its stock
        // is at the limit: it rests or does hands work), "ui.residents.idle.no_hands_work".
        internal static string IdleReasonKey(IdleReason why) => why.Cause == IdleCause.NoHandsWork ? "ui.residents.idle.no_hands_work"
            : "ui.residents.idle." + why.Cause switch
            {
                IdleCause.NoWorkplace => "no_workplace",
                IdleCause.WorkplacesFull => "full",
                _ => "limit",
            } + "." + JobKinds.Names[(int)why.Kind];

        private static string DescribeState(ResidentsWindow window, ResidentState state, ResidentJob job)
        {
            if (job.Kind != JobKind.None && state is ResidentState.Walking or ResidentState.Working)
            {
                string work = window.Tr("ui.residents.work." + JobKinds.Names[(int)job.Kind]);
                // «Собирает ягоды: идёт на место» is a technical line (04_ui_design §B5): the phase is named only when it says
                // something the work does not (a load on its way to a storage, the inputs fetched).
                return job.Phase is JobPhase.None or JobPhase.ToTarget or JobPhase.Working
                    ? work
                    : BuildingText.Format(window, "ui.residents.work_format", work, window.Tr("ui.residents.phase." + JobKinds.PhaseNames[(int)job.Phase]));
            }

            return window.Tr("ui.residents.state." + state.ToString().ToLowerInvariant());
        }

        // Shows the trade's icon and name when it changed.
        private void ShowProfession(ResidentsWindow window, string professionId)
        {
            if (string.Equals(professionId, _professionShown, StringComparison.Ordinal))
            {
                return;
            }

            _professionShown = professionId;
            _profession.Text = window.Tr("profession." + professionId + ".name");
            _professionIcon.Texture = ProfessionIcon(professionId);
        }

        private static Label Text(int width, string? variation)
        {
            Label label = UiTheme.Label(string.Empty, variation);
            label.CustomMinimumSize = new Vector2(width, 0);
            label.VerticalAlignment = VerticalAlignment.Center;
            label.ClipText = true;
            return label;
        }
    }
}
