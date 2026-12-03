using System.Globalization;
using System.Text;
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
/// The hub «Люди» (P; UI v2 wave 5, CONTROLS §3, mockups 05_info; FR-UI-04, FR-NPC-05, FR-NPC-06): one hub window, two halves. Left,
/// the trades as gauges — every trade of <see cref="LaborBalanceDef.Wants"/> with «3 / хочу 3 (авто)», a stepper, the flag «Авто» and
/// its stock limit (<see cref="WantStrip"/>) — and under them the order of work: three presets «Сначала еда», «Строить», «Оборона»
/// (<see cref="WorkPresets"/>; the matrix of priorities RES-03 is gone by the owner's decision of 28.11.2026), the one lit that all
/// residents follow, a press on it again back to «как по ремеслу». Right, the residents: a portrait and the name, the one-line choice of
/// the trade (a drop-down of the ordinary professions; specialists and soldiers are only shown), what the resident does now (a
/// <see cref="StatusLine"/>), the home, the health and the fighting skill; filters «Все / Без дома / Стоят». The head says how many live
/// here and where, the food and the tax, and leads to «Назначения» (J). The window only shows <see cref="GameWorld.Residents"/> and sends
/// <see cref="SetProfessionCommand"/>, <see cref="SetWantCommand"/> and the presets' <see cref="SetWorkPriorityCommand"/>; Core decides.
/// Rows are pooled and a row's text is set only when its values change.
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
    private const string OrdinaryKind = "ordinary";
    private const string NameListId = "human_names";

    // An optimistic value (a command sent, Core has not stepped yet, e.g. on pause) is shown for at most this long.
    private const ulong PendingMsec = 3000;

    private static readonly Dictionary<string, AtlasTexture> _icons = new(StringComparer.Ordinal);

    private readonly List<Row> _rows = [];
    private readonly StringBuilder _text = new();
    private readonly List<string> _ordinary = [];
    private readonly Dictionary<WorkPreset, KitButton> _presets = [];
    private IReadOnlyList<string> _names = [];
    private VBoxContainer _list = null!;
    private ScrollContainer _scroll = null!;
    private Label _summary = null!;
    private Label _empty = null!;
    private Label _count = null!;
    private Label _presetNote = null!;
    private WantStrip _wants = null!;
    private Segmented _filters = null!;
    private string _summaryShown = string.Empty;
    private EntityId _focus = EntityId.None;
    private bool _scrollToFocus;
    private bool _languageDirty = true;
    private int _filter = FilterAll;
    private WorkPreset? _presetShown;
    private WorkPreset? _pendingPreset;
    private ulong _pendingPresetUntil;

    /// <summary>Number of rows currently shown (for the smoke test).</summary>
    public int ShownRows { get; private set; }

    /// <summary>The trades' gauges of the left half.</summary>
    public WantStrip WantStrip => _wants;

    /// <summary>The summary line of the head.</summary>
    public string SummaryText => _summary.Text;

    /// <summary>The filter of the list.</summary>
    public int Filter => _filter;

    /// <summary>The preset every resident follows now (<see cref="WorkPreset.Trade"/>: their trades), or null for priorities of no preset.</summary>
    public WorkPreset? CurrentPreset => _presetShown;

    /// <summary>The player asked for «Назначения» from the head.</summary>
    public event Action? AssignmentsRequested;

    /// <inheritdoc/>
    protected override string TitleKey => "ui.residents.title";

    /// <inheritdoc/>
    protected override Key ToggleKey => Key.P;

    /// <inheritdoc/>
    protected override WindowClass Class => WindowClass.Hub;

    /// <inheritdoc/>
    protected override string? HeadKey => "P";

    /// <inheritdoc/>
    protected override Texture2D? HeadIcon => WorkshopUi.WindowIcon("residents");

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

    /// <summary>The button of <paramref name="preset"/> (for the smoke test).</summary>
    public KitButton PresetButton(WorkPreset preset) => _presets[preset];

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

    /// <summary>
    /// A press on the button of <paramref name="preset"/>: everybody goes to it (the presets' commands), or back to their trades when it is
    /// the one lit now.
    /// </summary>
    public void PressPreset(WorkPreset preset)
    {
        if (Host is not { IsRunning: true } host)
        {
            return;
        }

        WorkPreset target = _presetShown == preset ? WorkPreset.Trade : preset;
        foreach (SetWorkPriorityCommand command in WorkPresets.Commands(host.Simulation, target))
        {
            host.Send(command);
        }

        _pendingPreset = target;
        _pendingPresetUntil = Time.GetTicksMsec() + PendingMsec;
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
        var assign = new KitButton("ResidentsAssign", ButtonKind.Secondary, "ui.residents.assign") { TooltipText = "ui.residents.assign.tip" };
        assign.SetKey("J");
        assign.Pressed += () => AssignmentsRequested?.Invoke();
        head.AddChild(assign);
    }

    /// <inheritdoc/>
    protected override void BuildBody(VBoxContainer body, HBoxContainer footer)
    {
        ArgumentNullException.ThrowIfNull(body);
        body.SizeFlagsVertical = SizeFlags.ExpandFill;
        var halves = new HBoxContainer { Name = "Halves", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill, ThemeTypeVariation = UiTheme.LooseColumn };
        body.AddChild(halves);
        halves.AddChild(BuildTrades());
        halves.AddChild(new VSeparator { MouseFilter = MouseFilterEnum.Ignore });
        halves.AddChild(BuildPeople());
    }

    // Left: the trades' gauges, then the three presets.
    private VBoxContainer BuildTrades()
    {
        var left = new VBoxContainer
        {
            Name = "Trades",
            MouseFilter = MouseFilterEnum.Ignore,
            ThemeTypeVariation = UiTheme.LooseColumn,
            CustomMinimumSize = new Vector2(Tok.BuildingCardWidth, 0),
        };
        left.AddChild(Caps("ui.residents.trades"));
        var scroll = new ScrollContainer
        {
            Name = "TradesScroll",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        _wants = WantStrip.Create(() => Host);
        _wants.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(_wants);
        left.AddChild(scroll);

        left.AddChild(Caps("ui.residents.order"));
        var presets = new HBoxContainer { Name = "Presets", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        foreach (WorkPreset preset in WorkPresets.Offered)
        {
            WorkPreset chosen = preset;
            string id = WorkPresets.IdOf(preset);
            var button = new KitButton("Preset_" + id, ButtonKind.Secondary, "ui.residents.preset." + id)
            {
                ToggleMode = true,
                ThemeTypeVariation = UiTheme.TabButton,
                TooltipText = "ui.residents.preset." + id + ".tip",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            button.Pressed += () => PressPreset(chosen);
            _presets[preset] = button;
            presets.AddChild(button);
        }

        left.AddChild(presets);
        _presetNote = UiTheme.Label(string.Empty, UiTheme.Muted);
        _presetNote.Name = "PresetNote";
        _presetNote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        left.AddChild(_presetNote);
        return left;
    }

    // Right: the filters and the residents.
    private VBoxContainer BuildPeople()
    {
        var right = new VBoxContainer
        {
            Name = "People",
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ThemeTypeVariation = UiTheme.TightColumn,
        };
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
        _presetShown = null;
        _pendingPreset = null;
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
        _wants.Update(sim);
        UpdatePresets(sim);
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
            StorageRefusal load = JobBoard.LoadRefusal(sim, owners[i]);
            StorageRefusal idle = load == StorageRefusal.None ? JobBoard.IdleRefusal(sim, owners[i]) : StorageRefusal.None;
            IdleReason why = load == StorageRefusal.None && idle == StorageRefusal.None ? JobBoard.IdleReasonOf(sim, owners[i]) : default;
            row.Show(this, content, _names, owners[i], residents[i], world.Jobs.Get(owners[i]), load, idle, why, owners[i] == _focus, _languageDirty);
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

    // The preset lit: the one everybody follows (the one just pressed while Core has not taken it), none for priorities of no preset.
    private void UpdatePresets(CoreSimulation sim)
    {
        WorkPreset? current = WorkPresets.Current(sim);
        if (_pendingPreset is { } pending)
        {
            if (current == pending || Time.GetTicksMsec() >= _pendingPresetUntil)
            {
                _pendingPreset = null;
            }
            else
            {
                current = pending;
            }
        }

        if (current == _presetShown && !_languageDirty)
        {
            return;
        }

        _presetShown = current;
        foreach ((WorkPreset preset, KitButton button) in _presets)
        {
            button.SetPressedNoSignal(preset == current);
        }

        _presetNote.Text = current switch
        {
            null => Tr("ui.residents.preset.custom"),
            WorkPreset.Trade => Tr("ui.residents.preset.trade"),
            { } lit => Tr("ui.residents.preset." + WorkPresets.IdOf(lit) + ".note"),
        };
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
        int homeless = world.Residents.Count - housed;
        _text.Clear();
        _text.Append(BuildingText.Format(this, "ui.residents.summary.population", world.Residents.Count, places)).Append("  ·  ");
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

        private readonly ResidentsWindow _window;
        private readonly PortraitSlot _face;
        private readonly Label _name;
        private readonly StatusLine _state;
        private readonly Label _home;
        private readonly Bar _health;
        private readonly Label _combat;
        private int _hpShown = int.MinValue;
        private int _maxShown = Unset;
        private int _skillShown = Unset;
        private int _nameIndex = Unset;
        private int _stateKey = Unset;
        private int _homeKey = Unset;
        private bool _focused;
        private string? _professionShown;
        private string? _pendingProfession;
        private ulong _pendingProfessionUntil;
        private EntityId _popupEntity = EntityId.None;

        internal Row(ResidentsWindow window)
        {
            _window = window;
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

            Profession = new MenuButton
            {
                CustomMinimumSize = new Vector2(ProfessionWidth, Tok.ButtonCompactHeight),
                FocusMode = FocusModeEnum.None,
                Flat = false,
                ThemeTypeVariation = UiTheme.CompactButton,
                TooltipText = "ui.residents.profession.tooltip",
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                ExpandIcon = true,
            };
            Profession.AboutToPopup += () => _popupEntity = Entity;
            Profession.GetPopup().IdPressed += OnProfessionChosen;
            cells.AddChild(Profession);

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

        /// <summary>The one-line choice of the trade.</summary>
        public MenuButton Profession { get; }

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
            Profession.Icon = ProfessionIcon(shownId);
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
    }
}
