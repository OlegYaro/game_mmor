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
/// The work of the building card (FR-NPC-06, FR-ECO-02, ADR 0009, ADR 0010; UI v2 wave 4, CONTROLS §4.1 п. 4–5): for a workshop a
/// tile per recipe of its type (the chosen one glows; P-76: the forge makes swords or bows) and the one production knob, «держать N» of
/// its product (step 2 wave 2.3в, CUT-01: the same number as in the storage window, <see cref="StockHoldCell"/>; «держать 0» switches
/// the workshop off without pulling it down) with what it means now; the workers (one: a big portrait, the name, the skill and «Сменить J»; more: a row of portraits and empty places),
/// the garrison (a barracks hires with «Нанять N», <see cref="BuildHire"/>; soldiers are never disbanded, a post sends its last soldier
/// home with «−»), the dwellers of a
/// house; for a mine its vein. It also chooses the scene and its state line: what the building
/// does, or why it stands with the remedy a click leads to. Everything shown is read from Core; the buttons only send commands, and
/// whom to place is chosen in «Назначения» (<see cref="AssignmentsRequested"/>).
/// </summary>
public partial class InspectorPanel
{
    private const int BigPortrait = 64;
    private const int SkillMarks = 5;

    // A hold just sent is shown until Core has it, at most this long (e.g. on pause).
    private const ulong PendingHoldMsec = 3000;

    private VBoxContainer _work = null!;
    private VBoxContainer _order = null!;
    private Label _orderHead = null!;
    private Label _speed = null!;
    private HBoxContainer _tiles = null!;
    private readonly List<(Button Tile, string Recipe)> _recipeTiles = [];
    private string _tilesFor = string.Empty;
    private HBoxContainer _holdRow = null!;
    private StockHoldCell? _hold;
    private string _holdLimit = string.Empty;
    private (int Hold, int From, ulong Until)? _pendingHold;
    private int _shownHold;
    private Label _modeText = null!;
    private Label _modeDetail = null!;
    private Label _crewHead = null!;
    private HBoxContainer _bigRow = null!;
    private PortraitSlot _bigFace = null!;
    private Label _bigName = null!;
    private Label _bigSkill = null!;
    private HFlowContainer _slotsFlow = null!;
    private readonly List<PortraitSlot> _slots = [];
    private HBoxContainer _crewActions = null!;
    private KitButton _changeRow = null!;
    private Label _resource = null!;
    private StatusLine _note = null!;
    private VBoxContainer _dwell = null!;
    private Label _dwellHead = null!;
    private HFlowContainer _dwellFlow = null!;
    private readonly List<PortraitSlot> _dwellSlots = [];
    private string _workersText = string.Empty;
    private string? _reason;
    private string? _statusText;
    private JobKind _kind;
    private int _crewCount;
    private int _slotCount;
    private bool _garrison;
    private bool _barracks;
    private RecipeDef? _recipe;

    /// <summary>The recipe tiles of a workshop, in <see cref="ContentCatalog.RecipesOf"/> order.</summary>
    public IReadOnlyList<Button> RecipeButtons => [.. _recipeTiles.Select(t => t.Tile)];

    /// <summary>
    /// «+»: one more resident for the building — a free laborer at once; without one, or an outpost: «Назначения» to choose whom (an
    /// outpost: a soldier of a barracks); a tower: an archer of the barracks. A barracks has none: it hires with «Нанять N».
    /// </summary>
    public KitButton AddWorkerButton { get; private set; } = null!;

    /// <summary>«−»: frees the resident assigned last (a post sends its last soldier home).</summary>
    public KitButton RemoveWorkerButton { get; private set; } = null!;

    /// <summary>«Сменить J» next to the one worker: «Назначения» on this building (under the row of a place of many: <see cref="ChangeAllButton"/>).</summary>
    public KitButton ChangeButton { get; private set; } = null!;

    /// <summary>«Сменить J» under a row of several workers or the dwellers.</summary>
    public KitButton ChangeAllButton => _changeRow;

    /// <summary>The «держать N» control of the workshop's product, or null for a building that is no workshop.</summary>
    public StockHoldCell? HoldCell => _order.Visible ? _hold : null;

    /// <summary>The stock limit the card's «держать N» sets (the product's), or empty.</summary>
    public string HoldLimit => _order.Visible ? _holdLimit : string.Empty;

    /// <summary>The cycle time of the recipe made now, in game hours and minutes («2 ч 30 мин»).</summary>
    public string OrderTimeText { get; private set; } = string.Empty;

    /// <summary>What the hold means now («Держать на складе 140: доски» and «есть 60, доделать 80 · сырьё …»).</summary>
    public string OrderText => _modeText.Text + "\n" + _modeDetail.Text;

    /// <summary>True while the work block (hold, workers, garrison) is shown.</summary>
    public bool WorkVisible => _work.Visible;

    /// <summary>True while the workshop's recipes and hold are shown.</summary>
    public bool RecipeVisible => _order.Visible;

    /// <summary>The workers line: «Работники N/M» and the names, one per line after the first.</summary>
    public string WorkersText => _workersText;

    /// <summary>Why the building stands or what holds it (wave 4: the forge without its smith), empty when nothing.</summary>
    public string WorkStatusText => _work.Visible ? _statusText ?? string.Empty : string.Empty;

    /// <summary>The work speed of a workshop's level (25.10.2026: an upgrade makes it faster); empty for other buildings.</summary>
    public string SpeedText => _speed.Visible ? _speed.Text : string.Empty;

    /// <summary>The vein of a mine; empty when the block has no such line.</summary>
    public string ResourceText => _resource.Visible ? _resource.Text : string.Empty;

    /// <summary>The reason the building stands idle; empty when there is none.</summary>
    public string IdleText => _work.Visible && _reason is not null ? _statusText ?? string.Empty : string.Empty;

    /// <summary>The dweller slots of a house as shown.</summary>
    public IReadOnlyList<PortraitSlot> Dwellers => [.. _dwellSlots.Where(s => s.Visible)];

    private VBoxContainer BuildWork()
    {
        _work = new VBoxContainer { Name = "Work", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        _work.AddChild(BuildOrder());
        _work.AddChild(BuildCrew());
        _resource = Wrapped();
        _work.AddChild(_resource);
        _note = new StatusLine("WorkNote", wrap: true);
        _work.AddChild(_note);
        var holder = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        holder.AddChild(_work);
        holder.AddChild(BuildDwellers());
        return holder;
    }

    // «ДЕРЖАТЬ НА СКЛАДЕ»: the recipe tiles, the product's «держать N» and what it means now.
    private Control BuildOrder()
    {
        _order = new VBoxContainer { Name = "Order", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _orderHead = UiTheme.Label("ui.card.hold", UiTheme.CapsLabel);
        _orderHead.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _orderHead.TooltipText = "ui.card.hold.tip";
        _orderHead.MouseFilter = MouseFilterEnum.Pass;
        _speed = UiTheme.Label(string.Empty, UiTheme.Muted, HorizontalAlignment.Right);
        _speed.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        head.AddChild(_orderHead);
        head.AddChild(_speed);
        _order.AddChild(head);
        _tiles = new HBoxContainer { Name = "Recipes", MouseFilter = MouseFilterEnum.Ignore };
        _order.AddChild(_tiles);
        _holdRow = new HBoxContainer { Name = "Hold", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        _order.AddChild(_holdRow);
        _modeText = UiTheme.Label(string.Empty, UiTheme.Strong);
        _modeText.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _modeDetail = UiTheme.Label(string.Empty, UiTheme.Muted);
        _modeDetail.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _modeDetail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _order.AddChild(_modeText);
        _order.AddChild(_modeDetail);
        _order.AddChild(new Control { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, Tok.SpaceS) });
        return _order;
    }

    // The workers or the garrison: a caption with «−» and «+», one big worker or a row of portraits, «Сменить J», a barracks' hire.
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

        // Step 4, wave 4.5: a barracks' hire right under its caption — with 24 places and more the portraits would push it out of the card.
        crew.AddChild(BuildHire());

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
        _barracks = false;
        _reason = null;
        _statusText = null;
        _recipe = null;
        bool active = building.State == BuildingState.Active;
        int slots = 0;
        JobKind kind = JobKind.None;
        bool garrison = false;
        _work.Visible = active && (WorkCrews.TryGetWork(content, building, out kind, out slots) || (garrison = WorkCrews.TryGetGarrison(content, building, out _, out slots)));
        ShowDwellers(sim, world, def, building);
        if (!_work.Visible)
        {
            _workersText = string.Empty;
            ShowHire(sim, world, false);
            return;
        }

        (_kind, _slotCount, _garrison) = (kind, slots, garrison);
        IReadOnlyList<EntityId> crew = WorkCrews.Of(world, Selected);

        // A barracks counts its soldiers away on a post against its places (27.10.2026); a post (a tower, an outpost) has a
        // "−" that sends the last soldier home. A barracks has none: soldiers are never disbanded (25.10.2026); it hires with
        // «Нанять N» instead of «+» (step 2 wave 2.4a).
        bool post = garrison && JobBoard.IsPostGarrison(sim, Selected);
        _barracks = garrison && !post && JobBoard.IsRecruitBarracks(sim, Selected);
        int count = garrison ? JobBoard.GarrisonCount(sim, Selected) : crew.Count;
        _crewCount = count;
        AddWorkerButton.Visible = !_barracks;
        if (count >= slots)
        {
            AddWorkerButton.Disable("ui.inspector.work.slots_full");
        }
        else
        {
            AddWorkerButton.Enable();
            AddWorkerButton.TooltipText = garrison ? (IsTower(content, building) ? "ui.inspector.garrison.add_tower" : "ui.inspector.garrison.add_post") : "ui.card.add.tip";
        }

        RemoveWorkerButton.Disabled = crew.Count == 0;
        RemoveWorkerButton.Visible = !garrison || post;
        RemoveWorkerButton.TooltipText = post ? "ui.inspector.garrison.remove_post" : "ui.card.remove.tip";
        IReadOnlyList<EntityId> away = garrison && !post ? JobBoard.SoldiersAway(sim, Selected) : [];
        ShowCrew(sim, world, crew, away, slots, garrison, post);

        bool craft = kind == JobKind.Craft && world.Workshops.TryGet(Selected, out _);
        Workshop shop = craft ? world.Workshops.Get(Selected) : default;
        RecipeDef? recipe = craft ? content.Get<RecipeDef>(shop.Recipe) : null;
        _recipe = recipe;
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

        ShowResource(world, content, building, kind);
        string? reason = garrison ? null : WorkshopUi.IdleReason(sim, Selected, building, kind, crew.Count, recipe, shop);

        // Wave 4: the forge without its smith (ECO-039) is said on the building.
        string? status = BuildingStatuses.Of(sim, Selected) switch
        {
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

        // Wave 1b: a workshop names the input it waits for ("Waits: no stone"); a product at its hold is no problem.
        _statusText = WorkshopUi.IdleText(this, sim, Selected, reason);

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

        // A barracks hires on the card («Нанять N»); a post and a tower take soldiers of the barracks with «+». Many places:
        // «Сменить» stands under the row; one place: next to the worker.
        _crewActions.Visible = !_barracks && !big;
        _changeRow.Visible = _crewActions.Visible;
        SetText(_changeRow, "ui.card.change");
        ChangeButton.Visible = big;
        ShowHire(sim, world, _barracks);
    }

    // The residents whose home the house is, and its free places. Step 4, wave 4.17 (A3-29): the wounded of the house keep their places
    // («ранен · 30 ч»); an infirmary shows its beds the same way.
    private void ShowDwellers(Simulation sim, GameWorld world, BuildingDef def, Building building)
    {
        int capacity = building.State == BuildingState.Constructing ? 0 : Construction.LevelOf(sim.Content, building).Capacity;
        int beds = Core.Army.WoundedRules.BedsOf(sim, Selected);
        _dwell.Visible = (capacity > 0 || beds > 0) && building.Settlement == Building.PlayerSettlement;
        if (!_dwell.Visible)
        {
            return;
        }

        int shown = 0;
        foreach (Core.Army.WoundedRecord wounded in world.Wounded.Records)
        {
            if (beds > 0 ? wounded.Place == Core.Army.WoundedPlace.Infirmary && wounded.Bed == Selected : wounded.Home == Selected)
            {
                // Its face with the alert ring and the hours it still lies («ранен 34ч»); no entity to select while it lies.
                PortraitSlot slot = SlotAt(_dwellSlots, _dwellFlow, shown++);
                slot.Resident = EntityId.None;
                slot.Show(PortraitAtlasLayout.For(wounded.Name, sim.Content.Get(wounded.Profession).Id),
                    BuildingText.Format(this, "ui.card.slot.wounded", Core.Army.WoundedRules.HoursLeft(sim, wounded)), -1, alert: true);
            }
        }

        if (beds > 0)
        {
            int taken = shown;
            for (int i = taken; i < beds; i++)
            {
                PortraitSlot free = SlotAt(_dwellSlots, _dwellFlow, shown++);
                free.Resident = EntityId.None;
                free.ShowEmpty(Tr("ui.card.slot.free"));
            }

            for (int i = shown; i < _dwellSlots.Count; i++)
            {
                _dwellSlots[i].Visible = false;
            }

            bool healer = Core.Combat.Healing.Healers(sim).Count > 0;
            SetText(_dwellHead, BuildingText.Format(this, healer ? "ui.card.beds.healer" : "ui.card.beds", taken, beds));
            return;
        }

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

    // A click on a face or an empty place: an empty place of a workplace is «+», any other opens «Назначения» on the building. A
    // barracks is no place of «Назначения» and hires only with «Нанять N»: its faces and places do nothing.
    private void OnSlot(PortraitSlot slot)
    {
        if (_barracks)
        {
            return;
        }

        if (slot.Empty && _work.Visible && !AddWorkerButton.Disabled)
        {
            SendAssign(1);
            return;
        }

        AssignmentsRequested?.Invoke(Selected);
    }

    // A workshop: the recipe tiles and the «держать N» of its product.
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

        OrderTimeText = WorkshopUi.Duration(this, sim, WorkshopUi.CycleTicks(content, building, recipe));
        StockLimitView view = StockLimits.Capture(sim)[StockLimits.IndexOf(content, content.TryGetId(recipe.Output.Item, out DefId output) ? output : default)];
        if (_hold is null || !string.Equals(_holdLimit, view.Def.Id, StringComparison.Ordinal))
        {
            _hold?.QueueFree();
            _hold = new StockHoldCell(view.Def);
            _hold.HoldChosen += SendHold;
            _holdRow.AddChild(_hold);
            _holdLimit = view.Def.Id;
            _pendingHold = null;
        }

        int hold = view.Hold;
        _shownHold = view.Hold;
        if (_pendingHold is { } pending)
        {
            // The pressed number shows until the simulation takes it; a hold changed meanwhile from elsewhere (the storage window, a
            // command) wins at once.
            if (pending.Hold == view.Hold || pending.From != view.Hold || Time.GetTicksMsec() >= pending.Until)
            {
                _pendingHold = null;
            }
            else
            {
                hold = pending.Hold;
            }
        }

        _hold.Show(view, hold);
        (StatusKind rawKind, string raw) = WorkshopUi.Raw(this, sim, shop, recipe);
        (string text, string detail) = WorkshopUi.HoldWords(this, sim, view, hold, recipe);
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

    // The card's «держать N»: the same command as the storage window's (one number per good); shown at once, until Core has it.
    private void SendHold(int hold)
    {
        if (_host is not { IsRunning: true } host || _holdLimit.Length == 0)
        {
            return;
        }

        host.Send(new SetStockLimitCommand(_holdLimit, hold));
        _pendingHold = (hold, _shownHold, Time.GetTicksMsec() + PendingHoldMsec);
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

        // An outpost: the player picks which soldier of a barracks to station in «Назначения»; a tower takes up an archer. A barracks
        // has no «+» (it hires with «Нанять N»).
        if (delta > 0 && host.IsRunning && host.Simulation.World is { } world && world.Buildings.TryGet(Selected, out Building building)
            && Construction.LevelOf(host.Simulation.Content, building).Garrison is not null && !IsTower(host.Simulation.Content, building)
            && JobBoard.IsPostGarrison(host.Simulation, Selected))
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
