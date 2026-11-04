using System.Globalization;
using System.Text;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Game.Sim;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Ui;

/// <summary>
/// Window "Residents" (J; FR-UI-04, FR-NPC-05, FR-NPC-06): on top the "want N" of every trade and the laborers' pool (wave 1b,
/// <see cref="WantStrip"/>); then one row per resident with the name, the profession (a drop-down
/// of the ordinary professions; specialists are only shown), what the resident is doing, the home, the health (a bar from
/// <see cref="GameWorld.Combatants"/>) and the fighting skill (the better of melee and shooting), and a priority button
/// 0 to 4 for every job type (a click goes to the next value). A summary row shows residents and places, food days and the
/// daily tax. The window only shows <see cref="GameWorld.Residents"/> and sends <see cref="SetProfessionCommand"/> and
/// <see cref="SetWorkPriorityCommand"/>; Core decides. Rows are pooled and a row's text is set only when its values change.
/// </summary>
public partial class ResidentsWindow : ToggleWindow
{
    private const int NameWidth = 120;
    private const int ProfessionWidth = 170;
    private const int StateWidth = 270;
    private const int HomeWidth = 124;
    private const int HealthWidth = 110;
    private const int CombatWidth = 64;
    private const int MeleeSkill = 10;
    private const int ShootingSkill = 11;
    private const int PriorityWidth = 72;
    private const int RowHeight = 36;
    private const int Unset = -1;
    private const string OrdinaryKind = "ordinary";
    private const string NameListId = "human_names";

    // An optimistic value (a command sent, Core has not stepped yet, e.g. on pause) is shown for at most this long.
    private const ulong PendingMsec = 3000;

    private readonly List<Row> _rows = [];
    private readonly StringBuilder _text = new();
    private readonly List<string> _ordinary = [];
    private IReadOnlyList<string> _names = [];
    private VBoxContainer _list = null!;
    private ScrollContainer _scroll = null!;
    private Label _summary = null!;
    private Label _empty = null!;
    private WantStrip _wants = null!;
    private string _summaryShown = string.Empty;
    private EntityId _focus = EntityId.None;
    private bool _scrollToFocus;
    private bool _languageDirty = true;

    /// <summary>Number of rows currently shown (for the smoke test).</summary>
    public int ShownRows { get; private set; }

    /// <summary>The "want N" strip (wave 1b).</summary>
    public WantStrip WantStrip => _wants;

    /// <summary>The summary line under the table.</summary>
    public string SummaryText => _summary.Text;

    protected override string TitleKey => "ui.residents.title";

    protected override Key ToggleKey => Key.J;

    protected override Vector2 WindowSize => new(1580, 760);

    /// <summary>Opens the window and highlights the row of <paramref name="resident"/>, scrolling to it.</summary>
    public void Focus(EntityId resident)
    {
        _focus = resident;
        _scrollToFocus = resident != EntityId.None;
        Open();
        if (IsOpen)
        {
            Refresh();
        }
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

    protected override void BuildContent(VBoxContainer column)
    {
        _wants = WantStrip.Create(() => Host);
        column.AddChild(_wants);
        column.AddChild(new HSeparator());
        var header = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        header.AddThemeConstantOverride("separation", 8);
        header.AddChild(Cell("ui.residents.col.name", NameWidth));
        header.AddChild(Cell("ui.residents.col.profession", ProfessionWidth));
        header.AddChild(Cell("ui.residents.col.state", StateWidth));
        header.AddChild(Cell("ui.residents.col.home", HomeWidth));
        header.AddChild(Cell("ui.residents.col.health", HealthWidth));
        Label combat = Cell("ui.residents.col.combat", CombatWidth);
        combat.TooltipText = "ui.residents.col.combat.tooltip";
        combat.MouseFilter = MouseFilterEnum.Stop;
        header.AddChild(combat);
        // One column per board job type; delivering the own load is not a priority.
        foreach (JobKind kind in JobKinds.WorkTypes)
        {
            Label job = Cell("ui.residents.job." + JobKinds.NameOf(kind), PriorityWidth);
            job.TooltipText = "ui.residents.priority.tooltip";
            job.MouseFilter = MouseFilterEnum.Stop;
            header.AddChild(job);
        }

        column.AddChild(header);

        _scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _list.AddThemeConstantOverride("separation", 2);
        _scroll.AddChild(_list);
        column.AddChild(_scroll);
        _empty = UiKit.Label("ui.residents.empty");
        column.AddChild(_empty);
        column.AddChild(new HSeparator());
        _summary = UiKit.Label(string.Empty, 18);
        column.AddChild(_summary);
    }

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

    protected override void Update(SimulationHost host)
    {
        CoreSimulation sim = host.Simulation;
        if (sim.World is not { } world)
        {
            return;
        }

        ContentCatalog content = sim.Content;
        _wants.Update(sim);
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        while (_rows.Count < owners.Length)
        {
            Row row = new(this);
            _rows.Add(row);
            _list.AddChild(row.Root);
        }

        int housed = 0;
        for (int i = 0; i < owners.Length; i++)
        {
            Row row = _rows[i];
            row.Root.Visible = true;
            housed += residents[i].Home != EntityId.None ? 1 : 0;
            StorageRefusal load = JobBoard.LoadRefusal(sim, owners[i]);
            StorageRefusal idle = load == StorageRefusal.None ? JobBoard.IdleRefusal(sim, owners[i]) : StorageRefusal.None;
            IdleReason why = load == StorageRefusal.None && idle == StorageRefusal.None ? JobBoard.IdleReasonOf(sim, owners[i]) : default;
            row.Show(this, content, _names, owners[i], residents[i], world.Jobs.Get(owners[i]), load, idle, why, owners[i] == _focus, _languageDirty);
            bool fights = world.Combatants.TryGet(owners[i], out Core.Combat.Combatant fighter);
            int skill = Math.Max(residents[i].Skills.Get(MeleeSkill), residents[i].Skills.Get(ShootingSkill));
            row.ShowHealth(fights ? fighter.Hp : -1, fights ? Core.Combat.Combatants.MaxHp(sim, owners[i]) : 0, skill);
        }

        for (int i = owners.Length; i < _rows.Count; i++)
        {
            _rows[i].Root.Visible = false;
        }

        ShownRows = owners.Length;
        _empty.Visible = owners.Length == 0;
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

    private void UpdateSummary(CoreSimulation sim, GameWorld world, int housed)
    {
        int places = housed + Housing.TotalFreePlaces(sim);
        long days = FoodSupply.DaysLeft(sim);
        _text.Clear();
        _text.Append(BuildingText.Format(this, "ui.residents.summary.population", world.Residents.Count, places)).Append("     ");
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

    private static Label Cell(string key, int width)
    {
        Label label = UiTheme.Label(key, UiTheme.Muted);
        label.CustomMinimumSize = new Vector2(width, 0);
        label.HorizontalAlignment = width is PriorityWidth or CombatWidth ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        return label;
    }

    /// <summary>One pooled row of the table.</summary>
    public sealed class Row
    {
        private readonly ResidentsWindow _window;
        private readonly Label _name;
        private readonly Label _state;
        private readonly Label _home;
        private readonly ProgressBar _health;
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
            Root = new HBoxContainer { CustomMinimumSize = new Vector2(0, RowHeight), MouseFilter = MouseFilterEnum.Ignore };
            Root.AddThemeConstantOverride("separation", 8);
            _name = Text(NameWidth);
            Profession = new MenuButton
            {
                CustomMinimumSize = new Vector2(ProfessionWidth, 0),
                FocusMode = Control.FocusModeEnum.None,
                Flat = false,
                TooltipText = "ui.residents.profession.tooltip",
            };
            Profession.AboutToPopup += () => _popupEntity = Entity;
            Profession.GetPopup().IdPressed += OnProfessionChosen;
            _state = Text(StateWidth);
            _home = Text(HomeWidth);
            Root.AddChild(_name);
            Root.AddChild(Profession);
            Root.AddChild(_state);
            Root.AddChild(_home);
            _health = new ProgressBar
            {
                CustomMinimumSize = new Vector2(HealthWidth, 18),
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                ShowPercentage = false,
                MouseFilter = MouseFilterEnum.Stop,
            };
            Root.AddChild(_health);
            _combat = Text(CombatWidth);
            _combat.HorizontalAlignment = HorizontalAlignment.Center;
            Root.AddChild(_combat);
            Priorities = new Button[JobKinds.WorkTypes.Count];
            for (int i = 0; i < Priorities.Length; i++)
            {
                int slot = i;
                var button = new Button { CustomMinimumSize = new Vector2(PriorityWidth, 0), FocusMode = Control.FocusModeEnum.None };
                button.Pressed += () => OnPriorityPressed(slot);
                Priorities[i] = button;
                Root.AddChild(button);
            }

            Shown = new int[Priorities.Length];
            Array.Fill(Shown, Unset);
            _pending = new int[Priorities.Length];
            _pendingUntil = new ulong[Priorities.Length];
            Array.Fill(_pending, Unset);
        }

        /// <summary>The row container.</summary>
        public HBoxContainer Root { get; }

        /// <summary>The resident this row shows.</summary>
        public EntityId Entity { get; private set; }

        /// <summary>The profession drop-down.</summary>
        public MenuButton Profession { get; }

        /// <summary>The priority buttons in <see cref="JobKinds.WorkTypes"/> order.</summary>
        public Button[] Priorities { get; }

        /// <summary>The state text.</summary>
        public string StateText => _state.Text;

        /// <summary>The name text.</summary>
        public string NameText => _name.Text;

        /// <summary>The home text.</summary>
        public string HomeText => _home.Text;

        /// <summary>The health shown (-1 when the resident is no fighter).</summary>
        public int HealthShown => _hpShown;

        /// <summary>The fighting skill shown.</summary>
        public string CombatText => _combat.Text;

        /// <summary>Shows health <paramref name="hp"/> of <paramref name="max"/> (-1: no combat record) and the fighting skill.</summary>
        internal void ShowHealth(int hp, int max, int skill)
        {
            if (hp != _hpShown || max != _maxShown)
            {
                _hpShown = hp;
                _maxShown = max;
                _health.Visible = hp >= 0;
                _health.MaxValue = Math.Max(1, max);
                _health.Value = Math.Max(0, hp);
                _health.TooltipText = string.Create(CultureInfo.InvariantCulture, $"{Math.Max(0, hp)} / {max}");
                int permille = max > 0 ? hp * 1000 / max : 1000;
                _health.ThemeTypeVariation = permille < 350 ? UiTheme.BadBar : permille < 700 ? UiTheme.WarnBar : string.Empty;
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
                _state.Text = refusal != StorageRefusal.None ? DescribeRefusal(window, content, refusal, job)
                    : idle != StorageRefusal.None ? window.Tr(IdleRefusalKey(idle))
                    : special != 0 ? window.Tr(SpecialistKeys[special])
                    : why.Cause != IdleCause.None ? window.Tr(IdleReasonKey(why))
                    : DescribeState(window, resident.State, job);
            }

            int homeKey = resident.Home != EntityId.None ? 1 : 0;
            if (homeKey != _homeKey)
            {
                _homeKey = homeKey;
                _home.Text = window.Tr(homeKey == 1 ? "ui.residents.home.yes" : "ui.residents.home.no");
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
                Root.Modulate = focused ? UiTheme.Selection.Lightened(0.3f) : Colors.White;
            }
        }

        // Wave 4: the status keys of a specialist's duty (SpecialistDuty), by its number.
        private static readonly string[] SpecialistKeys =
            [string.Empty, "ui.residents.state.healer_treats", "ui.residents.state.healer_waits", "ui.residents.state.smith_no_forge"];

        // 1 a healer by the wounded, 2 a healer with nobody to treat, 3 a smith at no forge; 0 for anyone else.
        private static int SpecialistDuty(Simulation sim, ContentCatalog content, EntityId entity, Resident resident)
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
                return BuildingText.Format(window, "ui.residents.work_format",
                    window.Tr("ui.residents.work." + JobKinds.Names[(int)job.Kind]),
                    window.Tr("ui.residents.phase." + JobKinds.PhaseNames[(int)job.Phase]));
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
            // A soldier keeps its profession for good (25.10.2026: no disbanding): its drop-down is shut, the tooltip says why.
            bool soldier = WorkPriorities.IsSoldier(def);
            bool ordinary = string.Equals(def.Kind, OrdinaryKind, StringComparison.Ordinal) && !soldier;
            Profession.Disabled = !ordinary;
            Profession.TooltipText = soldier ? "ui.residents.soldier_for_good" : string.Empty;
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

        private Label Text(int width)
        {
            var label = new Label { CustomMinimumSize = new Vector2(width, 0), VerticalAlignment = VerticalAlignment.Center, ClipText = true };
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
