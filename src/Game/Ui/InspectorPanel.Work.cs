using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Core.WorldGen;
using Game.Ui.Card;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The work of the building card (FR-NPC-06, FR-ECO-02, ADR 0009, ADR 0010; UI v2 wave 4, CONTROLS §4.1 п. 4–5): for a workshop the
/// order — a tile per recipe of its type (the chosen one glows; P-76: the sawmill makes boards or bows), the quantity ribbon 1…10 and
/// «∞», three mode glyphs («сделать N», «держать на складе N», «бесконечно»; the lit one pressed again stops the order) and what the
/// order means now; the workers (one: a big portrait, the name, the skill and «Сменить J»; more: a row of portraits and empty places),
/// the garrison (with «Нанять N бойцов J»; soldiers are never disbanded, a post sends its last soldier home with «−»), the dwellers of a
/// house; for the forge the chief's blueprints, for a mine its vein. It also chooses the scene and its state line: what the building
/// does, or why it stands with the remedy a click leads to. Everything shown is read from Core; the buttons only send commands, and
/// whom to place is chosen in «Назначения» (<see cref="AssignmentsRequested"/>).
/// </summary>
public partial class InspectorPanel
{
    private const int BigPortrait = 64;
    private const int SkillMarks = 5;

    private VBoxContainer _work = null!;
    private VBoxContainer _order = null!;
    private Label _orderHead = null!;
    private Label _speed = null!;
    private HBoxContainer _tiles = null!;
    private readonly List<(Button Tile, string Recipe)> _recipeTiles = [];
    private string _tilesFor = string.Empty;
    private OrderRibbon _amountRibbon = null!;
    private readonly ModeButton[] _modes = new ModeButton[3];
    private Label _modeText = null!;
    private Label _modeDetail = null!;
    private long _amount = WorkshopUi.DefaultAmount;
    private Label _crewHead = null!;
    private HBoxContainer _bigRow = null!;
    private PortraitSlot _bigFace = null!;
    private Label _bigName = null!;
    private Label _bigSkill = null!;
    private HFlowContainer _slotsFlow = null!;
    private readonly List<PortraitSlot> _slots = [];
    private HBoxContainer _crewActions = null!;
    private KitButton _hire = null!;
    private KitButton _changeRow = null!;
    private Label _resource = null!;
    private StatusLine _note = null!;
    private VBoxContainer _dwell = null!;
    private Label _dwellHead = null!;
    private HFlowContainer _dwellFlow = null!;
    private readonly List<PortraitSlot> _dwellSlots = [];
    private VBoxContainer _forge = null!;
    private HFlowContainer _forgeList = null!;
    private Label _forgeStatus = null!;
    private readonly List<KitButton> _forgeButtons = [];
    private string _workersText = string.Empty;
    private string? _reason;
    private string? _statusText;
    private JobKind _kind;
    private int _crewCount;
    private int _slotCount;
    private bool _garrison;
    private RecipeDef? _recipe;
    private Workshop _shop;

    /// <summary>The recipe tiles of a workshop, in <see cref="ContentCatalog.RecipesOf"/> order.</summary>
    public IReadOnlyList<Button> RecipeButtons => [.. _recipeTiles.Select(t => t.Tile)];

    /// <summary>
    /// «+»: one more resident for the building — a free laborer at once; without one, a barracks or an outpost: «Назначения» to choose
    /// whom (and as what); a tower: an archer of the barracks.
    /// </summary>
    public KitButton AddWorkerButton { get; private set; } = null!;

    /// <summary>«−»: frees the resident assigned last (a post sends its last soldier home).</summary>
    public KitButton RemoveWorkerButton { get; private set; } = null!;

    /// <summary>«Сменить J» next to the one worker: «Назначения» on this building (under the row of a place of many: <see cref="ChangeAllButton"/>).</summary>
    public KitButton ChangeButton { get; private set; } = null!;

    /// <summary>«Сменить J» under a row of several workers or the dwellers.</summary>
    public KitButton ChangeAllButton => _changeRow;

    /// <summary>«Нанять N бойцов J» of a barracks.</summary>
    public KitButton HireButton => _hire;

    /// <summary>The quantity ribbon of the order.</summary>
    public OrderRibbon AmountRibbon => _amountRibbon;

    /// <summary>The order mode shown (<see cref="WorkshopUi.ModeMake"/> … <see cref="WorkshopUi.ModeStop"/>).</summary>
    public int OrderMode { get; private set; } = WorkshopUi.ModeStop;

    /// <summary>The number of the order shown.</summary>
    public long OrderAmount => _amountRibbon.Value;

    /// <summary>The cycle time of the recipe made now, in game hours and minutes («2 ч 30 мин»); empty without an order.</summary>
    public string OrderTimeText { get; private set; } = string.Empty;

    /// <summary>What the order means now («Держать на складе 6» and «есть 4, доделать 2»).</summary>
    public string OrderText => _modeText.Text + "\n" + _modeDetail.Text;

    /// <summary>The blueprint buttons of the forge (iteration 2, И5 part 2), one per blueprint the chief knows, in order.</summary>
    public IReadOnlyList<KitButton> ForgeButtons => [.. _forgeButtons.Where(b => b.Visible)];

    /// <summary>True while the forge's blueprints are shown.</summary>
    public bool ForgeVisible => _forge.Visible;

    /// <summary>What the forge's smith does for the chief («Кузнец свободен…», «Кузнец куёт…»), empty when hidden.</summary>
    public string ForgeStatusText => _forge.Visible ? _forgeStatus.Text : string.Empty;

    /// <summary>True while the work block (order, workers, garrison) is shown.</summary>
    public bool WorkVisible => _work.Visible;

    /// <summary>True while the workshop's order is shown.</summary>
    public bool RecipeVisible => _order.Visible;

    /// <summary>The workers line: «Работники N/M» and the names, one per line after the first.</summary>
    public string WorkersText => _workersText;

    /// <summary>Why the building stands or what holds it (wave 4: the outpost's convoy rule, the forge without its smith), empty when nothing.</summary>
    public string WorkStatusText => _work.Visible ? _statusText ?? string.Empty : string.Empty;

    /// <summary>The work speed of a workshop's level (25.10.2026: an upgrade makes it faster); empty for other buildings.</summary>
    public string SpeedText => _speed.Visible ? _speed.Text : string.Empty;

    /// <summary>The vein of a mine; empty when the block has no such line.</summary>
    public string ResourceText => _resource.Visible ? _resource.Text : string.Empty;

    /// <summary>The reason the building stands idle; empty when there is none.</summary>
    public string IdleText => _work.Visible && _reason is not null ? _statusText ?? string.Empty : string.Empty;

    /// <summary>The dweller slots of a house as shown.</summary>
    public IReadOnlyList<PortraitSlot> Dwellers => [.. _dwellSlots.Where(s => s.Visible)];

    /// <summary>Presses mode <paramref name="mode"/> as its glyph does (the lit one stops the order).</summary>
    public void PressMode(int mode) => OnMode(mode);

    private VBoxContainer BuildWork()
    {
        _work = new VBoxContainer { Name = "Work", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        _work.AddChild(BuildOrder());
        _work.AddChild(BuildCrew());
        _resource = Wrapped();
        _work.AddChild(_resource);
        _note = new StatusLine("WorkNote", wrap: true);
        _work.AddChild(_note);
        _work.AddChild(BuildForge());
        var holder = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        holder.AddChild(_work);
        holder.AddChild(BuildDwellers());
        return holder;
    }

    // «ЗАКАЗ»: the recipe tiles, the ribbon, the three modes and what the order means.
    private Control BuildOrder()
    {
        _order = new VBoxContainer { Name = "Order", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _orderHead = UiTheme.Label("ui.card.order", UiTheme.CapsLabel);
        _orderHead.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _speed = UiTheme.Label(string.Empty, UiTheme.Muted, HorizontalAlignment.Right);
        _speed.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        head.AddChild(_orderHead);
        head.AddChild(_speed);
        _order.AddChild(head);
        _tiles = new HBoxContainer { Name = "Recipes", MouseFilter = MouseFilterEnum.Ignore };
        _order.AddChild(_tiles);
        _amountRibbon = new OrderRibbon { Name = "Amount", TooltipText = "ui.card.ribbon.tip" };
        _amountRibbon.AmountChosen += OnAmount;
        _amountRibbon.UnlimitedChosen += () => Send(WorkshopUi.ModeUnlimited, _amount);
        _order.AddChild(_amountRibbon);
        var modes = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var glyphs = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        string[] tips = ["ui.card.mode.make.tip", "ui.card.mode.keep.tip", "ui.card.mode.unlimited.tip"];
        for (int i = 0; i < _modes.Length; i++)
        {
            int mode = i;
            _modes[i] = new ModeButton((ModeGlyph)i, tips[i]) { Name = "Mode" + i.ToString(CultureInfo.InvariantCulture), SizeFlagsVertical = SizeFlags.ShrinkCenter };
            _modes[i].Pressed += () => OnMode(mode);
            glyphs.AddChild(_modes[i]);
        }

        modes.AddChild(glyphs);
        var words = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _modeText = UiTheme.Label(string.Empty, UiTheme.Strong);
        _modeText.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _modeDetail = UiTheme.Label(string.Empty, UiTheme.Muted);
        _modeDetail.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _modeDetail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        words.AddChild(_modeText);
        words.AddChild(_modeDetail);
        modes.AddChild(words);
        _order.AddChild(modes);
        _order.AddChild(new Control { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, Tok.SpaceS) });
        return _order;
    }

    // The workers or the garrison: a caption with «−» and «+», one big worker or a row of portraits, «Сменить J», «Нанять».
    private Control BuildCrew()
    {
        var crew = new VBoxContainer { Name = "Crew", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _crewHead = UiTheme.Label(string.Empty, UiTheme.CapsLabel);
        _crewHead.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _crewHead.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _crewHead.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(_crewHead);
        RemoveWorkerButton = SquareButton("WorkRemove", "ui.inspector.work.remove", () => SendAssign(-1));
        AddWorkerButton = SquareButton("WorkAdd", "ui.inspector.work.add", () => SendAssign(1));
        head.AddChild(RemoveWorkerButton);
        head.AddChild(AddWorkerButton);
        crew.AddChild(head);

        _bigRow = new HBoxContainer { Name = "Worker", MouseFilter = MouseFilterEnum.Ignore };
        _bigFace = new PortraitSlot(BigPortrait, named: false) { Name = "Face", TooltipText = "ui.card.face.tip" };
        _bigFace.Pressed += () => OnSlot(_bigFace);
        _bigRow.AddChild(_bigFace);
        var names = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
        _bigName = UiTheme.Label(string.Empty, UiTheme.AccentNumbers);
        _bigName.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _bigName.ClipText = true;
        _bigSkill = UiTheme.Label(string.Empty, UiTheme.Muted);
        _bigSkill.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _bigSkill.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        names.AddChild(_bigName);
        names.AddChild(_bigSkill);
        _bigRow.AddChild(names);
        ChangeButton = new KitButton("Change", ButtonKind.Secondary, "ui.card.change") { SizeFlagsVertical = SizeFlags.ShrinkCenter, TooltipText = "ui.card.change.tip" };
        ChangeButton.SetKey("J");
        ChangeButton.Pressed += () => AssignmentsRequested?.Invoke(Selected);
        _bigRow.AddChild(ChangeButton);
        crew.AddChild(_bigRow);

        _slotsFlow = new HFlowContainer { Name = "Slots", MouseFilter = MouseFilterEnum.Ignore };
        crew.AddChild(_slotsFlow);
        _crewActions = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _hire = new KitButton("Hire", ButtonKind.Primary) { SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = "ui.card.hire.tip" };
        _hire.SetKey("J");
        _hire.Pressed += () => AssignmentsRequested?.Invoke(Selected);
        _crewActions.AddChild(_hire);
        _changeRow = new KitButton("ChangeAll", ButtonKind.Secondary, "ui.card.change") { SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = "ui.card.change.tip" };
        _changeRow.SetKey("J");
        _changeRow.Pressed += () => AssignmentsRequested?.Invoke(Selected);
        _crewActions.AddChild(_changeRow);
        crew.AddChild(_crewActions);
        crew.AddChild(new Control { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, Tok.SpaceS) });
        return crew;
    }

    // «ЖИЛЬЦЫ · 2 из 2»: the residents whose home it is, then the free places.
    private Control BuildDwellers()
    {
        _dwell = new VBoxContainer { Name = "Dwellers", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, Visible = false };
        _dwellHead = UiTheme.Label(string.Empty, UiTheme.CapsLabel);
        _dwellHead.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _dwell.AddChild(_dwellHead);
        _dwellFlow = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore };
        _dwell.AddChild(_dwellFlow);
        return _dwell;
    }

    // The forge's part (iteration 2, И5 part 2; it was the hero window's): what the smith forges and a button per blueprint.
    private VBoxContainer BuildForge()
    {
        _forge = new VBoxContainer { Name = "Forge", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        Label heading = UiTheme.Label("ui.hero.forge", UiTheme.CapsLabel);
        heading.Name = "ForgeHeading";
        _forge.AddChild(heading);
        _forgeStatus = Wrapped(small: true);
        _forge.AddChild(_forgeStatus);
        _forgeList = new HFlowContainer { Name = "Blueprints", MouseFilter = MouseFilterEnum.Ignore };
        _forge.AddChild(_forgeList);
        return _forge;
    }

    // A button of a row height (the siege block's actions use it too).
    private static Button WorkButton(string key, Action onPressed, int minWidth)
    {
        Button button = UiKit.Button(key, onPressed);
        button.CustomMinimumSize = new Vector2(minWidth, Tok.RowHeight);
        return button;
    }

    private static KitButton SquareButton(string id, string key, Action onPressed)
    {
        var button = new KitButton(id, ButtonKind.Secondary, key) { CustomMinimumSize = new Vector2(Tok.ButtonCompactHeight, Tok.ButtonCompactHeight), ThemeTypeVariation = UiTheme.CompactButton };
        button.Pressed += onPressed;
        return button;
    }

    private void ShowWork(Simulation sim, GameWorld world, BuildingDef def, Building building)
    {
        ContentCatalog content = sim.Content;
        _kind = JobKind.None;
        _slotCount = 0;
        _garrison = false;
        _reason = null;
        _statusText = null;
        _recipe = null;
        _shop = default;
        bool active = building.State == BuildingState.Active;
        int slots = 0;
        JobKind kind = JobKind.None;
        bool garrison = false;
        _work.Visible = active && (WorkCrews.TryGetWork(content, building, out kind, out slots) || (garrison = WorkCrews.TryGetGarrison(content, building, out _, out slots)));
        ShowDwellers(sim, world, def, building);
        if (!_work.Visible)
        {
            _workersText = string.Empty;
            return;
        }

        (_kind, _slotCount, _garrison) = (kind, slots, garrison);
        IReadOnlyList<EntityId> crew = WorkCrews.Of(world, Selected);

        // A barracks counts its soldiers away on a post against its places (27.10.2026); a post (a tower, an outpost) has a
        // "−" that sends the last soldier home. A barracks has none: soldiers are never disbanded (25.10.2026).
        bool post = garrison && JobBoard.IsPostGarrison(sim, Selected);
        int count = garrison ? JobBoard.GarrisonCount(sim, Selected) : crew.Count;
        _crewCount = count;
        if (count >= slots)
        {
            AddWorkerButton.Disable("ui.inspector.work.slots_full");
        }
        else
        {
            AddWorkerButton.Enable();
            AddWorkerButton.TooltipText = garrison ? (IsTower(content, building) ? "ui.inspector.garrison.add_tower" : post ? "ui.inspector.garrison.add_post" : "ui.inspector.garrison.add")
                : "ui.card.add.tip";
        }

        RemoveWorkerButton.Disabled = crew.Count == 0;
        RemoveWorkerButton.Visible = !garrison || post;
        RemoveWorkerButton.TooltipText = post ? "ui.inspector.garrison.remove_post" : "ui.card.remove.tip";
        IReadOnlyList<EntityId> away = garrison && !post ? JobBoard.SoldiersAway(sim, Selected) : [];
        ShowCrew(sim, world, crew, away, slots, garrison, post);

        bool craft = kind == JobKind.Craft && world.Workshops.TryGet(Selected, out _);
        Workshop shop = craft ? world.Workshops.Get(Selected) : default;
        RecipeDef? recipe = craft ? content.Get<RecipeDef>(shop.Recipe) : null;
        (_recipe, _shop) = (recipe, shop);
        _order.Visible = recipe is not null;
        _speed.Visible = craft && Construction.LevelOf(content, building).Work?.CraftSpeedPercent is not null;
        if (_speed.Visible)
        {
            SetText(_speed, BuildingText.Format(this, "ui.inspector.work.speed", Construction.LevelOf(content, building).Work!.CraftSpeedPercent!.Value));
        }

        if (recipe is not null)
        {
            ShowOrder(sim, def, building, shop, recipe);
        }

        ShowForge(sim, world, def);
        ShowResource(world, content, building, kind);
        string? reason = garrison ? null : WorkshopUi.IdleReason(sim, Selected, building, kind, crew.Count, recipe, shop);

        // Wave 4: the outpost's convoy rule (SIM-009) and the forge without its smith (ECO-039) are said on the building.
        string? status = BuildingStatuses.Of(sim, Selected) switch
        {
            { Kind: BuildingStatusKind.OutpostNoEscort } => Tr("ui.inspector.status.outpost_no_escort"),
            { Kind: BuildingStatusKind.OutpostBarracksEscort } => Tr("ui.inspector.status.outpost_barracks_escort"),
            { Kind: BuildingStatusKind.NoSmith } smith => BuildingText.Format(this, "ui.inspector.status.no_smith", Tr("profession." + smith.Item + ".name"), smith.Count),
            _ => null,
        };
        _note.Visible = false;
        _reason = reason;
        if (reason is null)
        {
            _statusText = status;
            return;
        }

        // Wave 1b: a workshop names the input it waits for ("Waits: no stone"); iteration 2: a keep that is reached is no problem.
        _statusText = WorkshopUi.IdleText(this, sim, Selected, reason, shop, recipe);

        // Wave 4: a forge without its smith says so under any other reason (the state line names only the first).
        if (SmithNote(sim, content, building, def) is { } smithNote)
        {
            _note.Visible = true;
            _note.Set(StatusKind.Info, smithNote);
        }
    }

    // The workers (or soldiers) as portraits: one big worker for a workshop of one place, a row of faces otherwise.
    private void ShowCrew(Simulation sim, GameWorld world, IReadOnlyList<EntityId> crew, IReadOnlyList<EntityId> away, int slots, bool garrison, bool post)
    {
        string caption = garrison ? "ui.card.crew.garrison" : "ui.card.crew.workers";
        SetText(_crewHead, BuildingText.Format(this, caption, crew.Count + away.Count, slots));
        _workersText = BuildingText.Format(this, garrison ? "ui.inspector.garrison.soldiers" : "ui.inspector.work.workers", crew.Count + away.Count, slots)
            + string.Concat(crew.Select(c => "\n" + ResidentFaces.NameOf(sim, c)))
            + string.Concat(away.Select(c => "\n(" + ResidentFaces.NameOf(sim, c) + ")"));
        bool big = slots == 1 && !garrison;
        _bigRow.Visible = big;
        _slotsFlow.Visible = !big;
        if (big)
        {
            if (crew.Count > 0)
            {
                EntityId worker = crew[0];
                int skill = ResidentFaces.SkillAt(sim, worker, Selected);
                _bigFace.Resident = worker;
                _bigFace.Show(ResidentFaces.PortraitOf(sim, worker), string.Empty, -1);
                SetText(_bigName, ResidentFaces.NameOf(sim, worker));
                string trade = Tr("profession." + ResidentFaces.ProfessionOf(sim, worker) + ".name");
                SetText(_bigSkill, BuildingText.Format(this, "ui.card.worker.skill", trade, skill) + " " + Marks(skill));
            }
            else
            {
                _bigFace.Resident = EntityId.None;
                _bigFace.ShowEmpty(string.Empty);
                SetText(_bigName, Tr("ui.production.no_worker"));
                SetText(_bigSkill, Tr("ui.card.worker.none"));
            }

            SetText(ChangeButton, crew.Count > 0 ? "ui.card.change" : "ui.card.find");
        }
        else
        {
            int shown = 0;
            foreach (EntityId member in crew.Concat(away))
            {
                PortraitSlot slot = SlotAt(_slots, _slotsFlow, shown++);
                slot.Resident = member;
                slot.Show(ResidentFaces.PortraitOf(sim, member), ResidentFaces.NameOf(sim, member), ResidentFaces.SkillAt(sim, member, Selected));
            }

            for (int i = crew.Count + away.Count; i < slots; i++)
            {
                PortraitSlot slot = SlotAt(_slots, _slotsFlow, shown++);
                slot.Resident = EntityId.None;
                slot.ShowEmpty(Tr(garrison ? "ui.card.slot.place" : "ui.card.slot.free"));
            }

            for (int i = shown; i < _slots.Count; i++)
            {
                _slots[i].Visible = false;
            }
        }

        // A barracks hires through «Назначения»; a post and a tower take soldiers of the barracks with «+».
        bool barracks = garrison && !post && JobBoard.IsRecruitBarracks(sim, Selected);
        int free = Math.Max(0, slots - (crew.Count + away.Count));
        _crewActions.Visible = barracks || !big;
        _hire.Visible = barracks;
        if (barracks)
        {
            SetText(_hire, free > 0 ? BuildingText.Format(this, "ui.card.hire", free) : Tr("ui.card.hire_full"));
        }

        // Many places: «Сменить» stands under the row; one place: next to the worker.
        _changeRow.Visible = !barracks && !big;
        SetText(_changeRow, "ui.card.change");
        ChangeButton.Visible = big;
    }

    // The residents whose home the house is, and its free places.
    private void ShowDwellers(Simulation sim, GameWorld world, BuildingDef def, Building building)
    {
        int capacity = building.State == BuildingState.Constructing ? 0 : Construction.LevelOf(sim.Content, building).Capacity;
        _dwell.Visible = capacity > 0 && building.Settlement == Building.PlayerSettlement;
        if (!_dwell.Visible)
        {
            return;
        }

        int shown = 0;
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (residents[i].Home != Selected)
            {
                continue;
            }

            PortraitSlot slot = SlotAt(_dwellSlots, _dwellFlow, shown++);
            slot.Resident = owners[i];
            slot.Show(ResidentFaces.PortraitOf(sim, owners[i]), ResidentFaces.NameOf(sim, owners[i]), -1);
        }

        int dwellers = shown;
        for (int i = dwellers; i < capacity; i++)
        {
            PortraitSlot slot = SlotAt(_dwellSlots, _dwellFlow, shown++);
            slot.Resident = EntityId.None;
            slot.ShowEmpty(Tr("ui.card.slot.free"));
        }

        for (int i = shown; i < _dwellSlots.Count; i++)
        {
            _dwellSlots[i].Visible = false;
        }

        SetText(_dwellHead, BuildingText.Format(this, "ui.card.crew.dwellers", dwellers, capacity));
    }

    // Slot `index` of `pool` (made on first use, a click on it goes to OnSlot).
    private PortraitSlot SlotAt(List<PortraitSlot> pool, Container parent, int index)
    {
        while (pool.Count <= index)
        {
            var slot = new PortraitSlot(Tok.IconXl, named: true) { Name = "Slot" + pool.Count.ToString(CultureInfo.InvariantCulture) };
            slot.Pressed += () => OnSlot(slot);
            pool.Add(slot);
            parent.AddChild(slot);
        }

        pool[index].Visible = true;
        return pool[index];
    }

    // A click on a face or an empty place: an empty place of a workplace is «+», any other opens «Назначения» on the building.
    private void OnSlot(PortraitSlot slot)
    {
        if (slot.Empty && _work.Visible && !AddWorkerButton.Disabled)
        {
            SendAssign(1);
            return;
        }

        AssignmentsRequested?.Invoke(Selected);
    }

    // The order of a workshop: the tiles, the ribbon and the mode.
    private void ShowOrder(Simulation sim, BuildingDef def, Building building, Workshop shop, RecipeDef recipe)
    {
        ContentCatalog content = sim.Content;
        IReadOnlyList<RecipeDef> recipes = content.RecipesOf(def.Id);
        if (!string.Equals(_tilesFor, def.Id, StringComparison.Ordinal) || _recipeTiles.Count != recipes.Count)
        {
            foreach ((Button tile, _) in _recipeTiles)
            {
                tile.QueueFree();
            }

            _recipeTiles.Clear();
            _tilesFor = def.Id;
            foreach (RecipeDef r in recipes)
            {
                string id = r.Id;
                Button tile = RecipeTile(sim, building, r);
                tile.Pressed += () => SendRecipe(id);
                _recipeTiles.Add((tile, id));
                _tiles.AddChild(tile);
            }
        }

        foreach ((Button tile, string id) in _recipeTiles)
        {
            tile.SetPressedNoSignal(string.Equals(id, recipe.Id, StringComparison.Ordinal));
        }

        int mode = WorkshopUi.ModeOf(shop);
        OrderMode = mode;
        OrderTimeText = WorkshopUi.Duration(this, sim, WorkshopUi.CycleTicks(content, building, recipe));
        long stocked = content.TryGetId(recipe.Output.Item, out DefId output) ? WorkshopKeepState.Stocked(sim, output) : 0;
        long value = mode switch
        {
            WorkshopUi.ModeMake => shop.Ordered,
            WorkshopUi.ModeKeep => shop.Keep,
            _ => 0,
        };
        if (value > 0)
        {
            _amount = value;
        }

        _amountRibbon.Set(value, mode == WorkshopUi.ModeUnlimited, true);
        for (int i = 0; i < _modes.Length; i++)
        {
            _modes[i].SetPressedNoSignal(i == mode);
            _modes[i].QueueRedraw();
        }

        (StatusKind rawKind, string raw) = WorkshopUi.Raw(this, sim, shop, recipe);
        string item = BuildingText.ItemName(this, content, recipe.Output.Item);
        (string text, string detail) = mode switch
        {
            WorkshopUi.ModeMake => (BuildingText.Format(this, "ui.card.mode.make", shop.Ordered),
                BuildingText.Format(this, "ui.card.mode.make.detail", shop.Ordered - shop.Remaining, shop.Ordered)),
            WorkshopUi.ModeKeep => (BuildingText.Format(this, "ui.card.mode.keep", shop.Keep),
                BuildingText.Format(this, "ui.card.mode.keep.detail", stocked, Math.Max(0, shop.Keep - stocked))),
            WorkshopUi.ModeUnlimited => (Tr("ui.card.mode.unlimited"), Tr("ui.production.unlimited_note")),
            _ => (Tr("ui.card.mode.stop"), BuildingText.Format(this, "ui.card.mode.stop.detail", item)),
        };
        SetText(_modeText, text);
        SetText(_modeDetail, detail + " · " + raw);
        _modeDetail.ThemeTypeVariation = rawKind switch
        {
            StatusKind.Bad => UiTheme.BadText,
            StatusKind.Warn => UiTheme.WarnText,
            _ => UiTheme.Muted,
        };
    }

    // A recipe tile: the product's icon, its name, «2 [ingot] → 1 · 40 с».
    private Button RecipeTile(Simulation sim, Building building, RecipeDef recipe)
    {
        ContentCatalog content = sim.Content;
        var tile = new Button
        {
            Name = "Recipe_" + recipe.Id,
            ToggleMode = true,
            FocusMode = FocusModeEnum.None,
            ThemeTypeVariation = UiTheme.CardButton,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, Tok.IconXl + Tok.SpaceS),
            TooltipText = "ui.inspector.work.recipe.tooltip",
        };
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        tile.AddChild(row);
        row.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        row.OffsetLeft = Tok.SpaceS;
        row.OffsetRight = -Tok.SpaceS;
        row.AddChild(Icon(WorkshopUi.ItemIcon(recipe.Output.Item), Tok.IconL));
        var words = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, Alignment = BoxContainer.AlignmentMode.Center, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        // UI v2 wave 8: the cycle time stands on the name's line (a long time such as «4 ч 48 мин» pushed the formula out of the
        // half-width tile); a long name is cut with an ellipsis, and nothing is drawn outside the tile.
        tile.ClipContents = true;
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        Label name = UiTheme.Label(BuildingText.ItemName(this, content, recipe.Output.Item), UiTheme.Strong);
        name.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        name.ClipText = true;
        name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        head.AddChild(name);
        head.AddChild(Small(WorkshopUi.Duration(this, sim, WorkshopUi.CycleTicks(content, building, recipe))));
        words.AddChild(head);
        var formula = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        foreach (ItemAmountDef input in recipe.Inputs)
        {
            formula.AddChild(Small(input.Count.ToString(CultureInfo.InvariantCulture)));
            formula.AddChild(Icon(WorkshopUi.ItemIcon(input.Item), Tok.IconS));
        }

        formula.AddChild(Small("→ " + recipe.Output.Count.ToString(CultureInfo.InvariantCulture)));
        words.AddChild(formula);
        row.AddChild(words);
        return tile;

        static Label Small(string text)
        {
            Label label = UiTheme.Label(text, UiTheme.Muted);
            label.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            return label;
        }
    }

    private static TextureRect Icon(Texture2D? texture, int size) => new()
    {
        Texture = texture,
        MouseFilter = MouseFilterEnum.Ignore,
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        TextureFilter = TextureFilterEnum.Nearest,
        CustomMinimumSize = new Vector2(size, size),
        SizeFlagsVertical = SizeFlags.ShrinkCenter,
    };

    // A number of the ribbon: the mode stays (make or keep), a stopped or endless order becomes «сделать N».
    private void OnAmount(long amount)
    {
        _amount = Math.Clamp(amount, 1, WorkshopUi.MaxAmount);
        int mode = OrderMode is WorkshopUi.ModeMake or WorkshopUi.ModeKeep ? OrderMode : WorkshopUi.ModeMake;
        Send(mode, _amount);
    }

    // A mode glyph: the lit one stops the order, another takes the ribbon's number.
    private void OnMode(int mode)
    {
        Send(mode == OrderMode ? WorkshopUi.ModeStop : mode, _amount);
    }

    private void Send(int mode, long amount)
    {
        WorkshopUi.Send(_host, Selected, mode, amount);
        OrderMode = mode;
        if (_host is { IsRunning: true } host && host.Scheduler.IsPaused)
        {
            // On pause Core steps only when asked: show the choice at once.
            _amountRibbon.Set(mode is WorkshopUi.ModeMake or WorkshopUi.ModeKeep ? amount : 0, mode == WorkshopUi.ModeUnlimited, true);
        }
    }

    // ◆◆◆◇◇ for a skill.
    private static string Marks(int skill) => new string('◆', Math.Clamp(skill, 0, SkillMarks)) + new string('◇', SkillMarks - Math.Clamp(skill, 0, SkillMarks));

    private static void SetText(Button button, string text)
    {
        if (button.Text != text)
        {
            button.Text = text;
        }
    }

    // Wave 4 (ECO-039): the note of a forge above the base tier without the smith at it, or null.
    private string? SmithNote(Simulation sim, ContentCatalog content, Building building, BuildingDef def) =>
        content.Combat.Specialists is { } work && string.Equals(def.Id, content.Combat.ForgeBuilding, StringComparison.Ordinal) && building.Level > work.BaseTier
        && !Core.Combat.WeaponTiers.HasSmith(sim, sim.World!, Selected, work)
            ? BuildingText.Format(this, "ui.inspector.status.no_smith", Tr("profession." + work.Smith + ".name"), work.BaseTier)
            : null;

    // The forge (iteration 2, И5 part 2): the chief's blueprints, one button each («Выковать …»), disabled with Core's reason,
    // and what the smith forges now. Hidden for every other building.
    private void ShowForge(Simulation sim, GameWorld world, BuildingDef def)
    {
        // The chief's blueprints show at the forge once there are any (a forge without them says nothing about them).
        _forge.Visible = string.Equals(def.Id, sim.Content.Combat.ForgeBuilding, StringComparison.Ordinal)
            && (world.Chief.Blueprints.Count > 0 || world.Chief.ForgeOrders.Count > 0);
        if (!_forge.Visible)
        {
            return;
        }

        long ticksPerHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
        ChiefState chief = world.Chief;
        SetText(_forgeStatus, chief.ForgeOrders.Count > 0
            ? BuildingText.Format(this, "ui.hero.forge_working", Tr("gear." + sim.Content.Get(chief.ForgeOrders[0].Gear).Id + ".name"),
                Math.Max(1, (chief.ForgeOrders[0].ReadyTick - sim.Tick + ticksPerHour - 1) / ticksPerHour))
            : chief.Blueprints.Count == 0 ? Tr("ui.hero.forge_none") : Tr("ui.hero.forge_idle"));

        IReadOnlyList<DefId> blueprints = chief.Blueprints;
        while (_forgeButtons.Count < blueprints.Count)
        {
            int index = _forgeButtons.Count;
            var button = new KitButton("ForgeBlueprint" + index.ToString(CultureInfo.InvariantCulture), ButtonKind.Secondary)
            {
                ThemeTypeVariation = UiTheme.CompactButton,
                CustomMinimumSize = new Vector2(0, Tok.ButtonCompactHeight),
            };
            button.Pressed += () => OrderForge(index);
            _forgeButtons.Add(button);
            _forgeList.AddChild(button);
        }

        for (int i = 0; i < _forgeButtons.Count; i++)
        {
            KitButton button = _forgeButtons[i];
            button.Visible = i < blueprints.Count;
            if (!button.Visible)
            {
                continue;
            }

            // The button names the piece; its tooltip the whole order (the cost, the hours) and whether the smith takes it.
            GearDef gear = sim.Content.Get<GearDef>(blueprints[i]);
            SetText(button, Tr("gear." + gear.Id + ".name"));
            button.Icon = UiTheme.Piece(UiAtlasLayout.GearIconId(gear.Id));
            string order = BuildingText.Format(this, "ui.hero.forge_order", Tr("gear." + gear.Id + ".name"), BuildingText.FormatItems(this, sim.Content, gear.Forge!.Cost), gear.Forge.Hours);
            ForgeRefusal refusal = GearRules.CheckForge(sim, gear.Id);
            if (refusal == ForgeRefusal.None)
            {
                button.Enable();
                button.TooltipText = order + "\n" + Tr("ui.hero.forge_ready");
            }
            else
            {
                button.Disable(order + "\n" + Tr("ui.hero.forge_refusal." + ForgeGearCommand.RefusalNames[(int)refusal]));
            }
        }
    }

    private void OrderForge(int index)
    {
        if (_host is { IsRunning: true } host && host.Simulation.World is { } world && index < world.Chief.Blueprints.Count)
        {
            host.Send(new ForgeGearCommand(host.Simulation.Content.Get(world.Chief.Blueprints[index]).Id));
        }
    }

    private void SendRecipe(string recipe)
    {
        if (_host is { IsRunning: true } host && Selected != EntityId.None)
        {
            host.Send(new SetWorkshopRecipeCommand(Selected, recipe));
        }
    }

    // A mine's vein (kind and stock under the footprint); hidden for the other work.
    private void ShowResource(GameWorld world, ContentCatalog content, Building building, JobKind kind)
    {
        _resource.Visible = false;
        if (kind == JobKind.Mine)
        {
            (ResourceKind vein, int stock) = Mines.VeinUnder(content, world, building);
            _resource.Visible = vein != ResourceKind.None;
            if (_resource.Visible)
            {
                SetText(_resource, BuildingText.Format(this, "ui.inspector.work.vein", BuildingText.ItemName(this, content, WorldNames.VeinName(vein)), stock));
            }
        }
    }

    private void SendAssign(int delta)
    {
        if (Selected == EntityId.None || _host is not { } host)
        {
            return;
        }

        // A barracks or an outpost: the player picks whom to recruit and as what in «Назначения» (25.10.2026); a tower takes up an
        // archer. The riders' stable is neither: its riders are trained from swordsmen, never recruited.
        if (delta > 0 && host.IsRunning && host.Simulation.World is { } world && world.Buildings.TryGet(Selected, out Building building)
            && Construction.LevelOf(host.Simulation.Content, building).Garrison is not null && !IsTower(host.Simulation.Content, building)
            && (JobBoard.IsPostGarrison(host.Simulation, Selected) || JobBoard.IsRecruitBarracks(host.Simulation, Selected)))
        {
            AssignmentsRequested?.Invoke(Selected);
            return;
        }

        // Wave 1b (CTRL-002): "+" takes a free laborer (or a free resident of the building's own trade); without one the player
        // chooses whom in «Назначения» instead of taking anybody silently.
        if (delta > 0 && host.IsRunning && JobBoard.FreeWorkerFor(host.Simulation, Selected) == EntityId.None
            && JobBoard.Candidates(host.Simulation, Selected).Count > 0)
        {
            AssignmentsRequested?.Invoke(Selected);
            return;
        }

        host.Send(new AssignWorkerCommand(Selected, delta));
    }

    // A garrison on a fortification (a tower): its soldiers stand on top, "+" takes them out of a barracks.
    private static bool IsTower(ContentCatalog content, Building building) => Construction.LevelOf(content, building).Defense is not null;
}
