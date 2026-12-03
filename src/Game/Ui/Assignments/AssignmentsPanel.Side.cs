using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Core.Trade;
using Game.Ui.Card;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui.Assignments;

/// <summary>
/// The right column and the moves of «Назначения» (UI v2 wave 4, CONTROLS §4.2, FINAL-SPEC §5.6): «Лучший для: Каменотёсная» — the
/// first of Core's candidates for the chosen place (<see cref="JobBoard.Candidates"/>: who keeps its trade, then laborers, then who would
/// change trade), its reasons as chips and «Поставить», «Ещё» for the next one; for a garrison the roles with their weapons and Core's
/// recruits (<see cref="JobBoard.RecruitCandidates"/>); then the free hands, or the candidates of the place, as cards to click or drag;
/// and the caravan's masters for hire. A move of a resident who works elsewhere or would change trade, and every recruit, asks first.
/// </summary>
public partial class AssignmentsPanel
{
    private readonly List<FaceCard> _cards = [];
    private readonly List<(KitButton Button, string Profession)> _roles = [];
    private readonly List<(KitButton Button, string Profession)> _masters = [];
    private VBoxContainer _side = null!;
    private PanelContainer _best = null!;
    private Label _bestFor = null!;
    private DragFace _bestFace = null!;
    private Label _bestName = null!;
    private Label _bestSub = null!;
    private HFlowContainer _bestChips = null!;
    private HBoxContainer _roleRow = null!;
    private KitButton _place = null!;
    private KitButton _next = null!;
    private Label _bestEmpty = null!;
    private Label _freeHead = null!;
    private GridContainer _freeGrid = null!;
    private ScrollContainer _freeScroll = null!;
    private VBoxContainer _caravan = null!;
    private Label _caravanNone = null!;
    private int _bestIndex;
    private bool _caravanMode;
    private CarriedFace? _held;
    private string _role = string.Empty;
    private EntityId _rolesFor = EntityId.None;
    private EntityId _bestResident = EntityId.None;

    /// <summary>The resident the tile «Лучший для» offers now, or none.</summary>
    public EntityId BestResident => _bestResident;

    /// <summary>«Поставить …» / «Нанять …» of the best tile.</summary>
    public KitButton PlaceButton => _place;

    /// <summary>The role buttons of a garrison («Мечник», «Лучник»), in the data's order.</summary>
    public IReadOnlyList<KitButton> RoleButtons => [.. _roles.Select(r => r.Button)];

    /// <summary>The chosen role of a garrison (<c>guard</c>, <c>archer</c>); empty for a workplace.</summary>
    public string Role => _role;

    /// <summary>The cards of the right column as shown.</summary>
    public IReadOnlyList<FaceCard> Cards => [.. _cards.Where(c => c.Visible)];

    /// <summary>True while the right column lists the caravan's masters.</summary>
    public bool CaravanShown => _caravanMode;

    /// <summary>The «hire» buttons of the caravan's masters as shown.</summary>
    public IReadOnlyList<KitButton> MasterButtons => [.. _masters.Where(m => m.Button.Visible).Select(m => m.Button)];

    /// <summary>The face picked up by a click (to be placed by a click on a place), or null.</summary>
    public CarriedFace? Held => _held;

    /// <summary>Chooses the role of <paramref name="profession"/> for the chosen garrison; false when it has no such role.</summary>
    public bool ChooseRole(string profession)
    {
        if (!_roles.Any(r => r.Profession == profession))
        {
            return false;
        }

        _role = profession;
        _bestIndex = 0;
        Refresh();
        return true;
    }

    /// <summary>A click on the card of <paramref name="resident"/>: placed on the chosen place, or picked up.</summary>
    public void Pick(EntityId resident) => OnCard(resident, _cards.FirstOrDefault(c => c.Visible && c.Resident == resident) ?? (Control)_place);

    /// <summary>Presses «Поставить» / «Нанять» of the best tile.</summary>
    public void PlaceBest() => OnPlaceBest();

    private Control BuildSide()
    {
        _side = new VBoxContainer
        {
            Name = "Side",
            MouseFilter = MouseFilterEnum.Ignore,
            ThemeTypeVariation = UiTheme.TightColumn,
            CustomMinimumSize = new Vector2(Tok.BuildingCardWidth - Tok.SpaceXl - Tok.SpaceS, 0),
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        _side.AddChild(UiTheme.Label("ui.assign.side", UiTheme.CapsLabel));

        _best = new PanelContainer { Name = "Best", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TilePanel };
        var best = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        _bestFor = UiTheme.Label(string.Empty, UiTheme.Strong);
        _bestFor.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        best.AddChild(_bestFor);
        var who = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _bestFace = new DragFace(Tok.IconL + Tok.SpaceS, named: false) { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _bestFace.Pressed += () => OnCard(_bestResident, _bestFace);
        who.AddChild(_bestFace);
        var names = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
        _bestName = UiTheme.Label(string.Empty, UiTheme.AccentNumbers);
        _bestName.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _bestSub = UiTheme.Label(string.Empty, UiTheme.Muted);
        _bestSub.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _bestSub.ClipText = true;
        names.AddChild(_bestName);
        names.AddChild(_bestSub);
        who.AddChild(names);
        best.AddChild(who);
        _bestChips = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore };
        best.AddChild(_bestChips);
        _roleRow = new HBoxContainer { Name = "Roles", MouseFilter = MouseFilterEnum.Ignore };
        best.AddChild(_roleRow);
        var actions = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _place = new KitButton("AssignPlace", ButtonKind.Primary) { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _place.Pressed += OnPlaceBest;
        _next = new KitButton("AssignNext", ButtonKind.Secondary, "ui.assign.next") { TooltipText = "ui.assign.next.tip" };
        _next.Pressed += () =>
        {
            _bestIndex++;
            Refresh();
        };
        actions.AddChild(_place);
        actions.AddChild(_next);
        best.AddChild(actions);
        _best.AddChild(best);
        _side.AddChild(_best);
        _bestEmpty = UiTheme.Label("ui.assign.choose_place", UiTheme.Muted);
        _bestEmpty.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _side.AddChild(_bestEmpty);

        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _freeHead = UiTheme.Label(string.Empty, UiTheme.CapsLabel);
        _freeHead.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _freeHead.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(_freeHead);
        _side.AddChild(head);
        _freeScroll = new ScrollContainer { Name = "Free", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill };
        _freeGrid = new GridContainer { Columns = 2, MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _freeScroll.AddChild(_freeGrid);
        _side.AddChild(_freeScroll);

        _caravan = new VBoxContainer { Name = "Caravan", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, Visible = false, SizeFlagsVertical = SizeFlags.ExpandFill };
        _caravan.AddChild(UiTheme.Label("ui.assign.caravan.head", UiTheme.CapsLabel));
        _caravanNone = UiTheme.Label("ui.assign.caravan.none", UiTheme.Muted);
        _caravanNone.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _caravan.AddChild(_caravanNone);
        _side.AddChild(_caravan);
        return _side;
    }

    // The right column: the best for the chosen place (or the hint to choose one), the cards, or the caravan's masters.
    private void UpdateSide(Simulation sim, GameWorld world)
    {
        _caravan.Visible = _caravanMode;
        _freeScroll.Visible = !_caravanMode;
        _freeHead.Visible = !_caravanMode;
        if (_caravanMode)
        {
            _best.Visible = false;
            _bestEmpty.Visible = false;
            UpdateCaravan(sim);
            return;
        }

        Workplace? place = _places.FirstOrDefault(p => p.Building == Chosen);
        _best.Visible = place is not null;
        _bestEmpty.Visible = place is null;
        _bestResident = EntityId.None;
        if (place is null)
        {
            _roleRow.Visible = false;
            List<EntityId> free = FreeHands(sim, world);
            SetText(_freeHead, BuildingText.Format(this, "ui.assign.free_head", free.Count));
            ShowCards(sim, free.Select(r => (r, Sub(sim, world, r, -1))).ToList());
            return;
        }

        string placeName = Tr(BuildingText.NameKey(place.Def.Id));
        SetText(_bestFor, BuildingText.Format(this, "ui.assign.best_for", placeName));
        if (place.Garrison)
        {
            UpdateRecruit(sim, world, place);
            return;
        }

        _roleRow.Visible = false;
        _rolesFor = EntityId.None;
        _role = string.Empty;
        IReadOnlyList<WorkerCandidate> candidates = JobBoard.Candidates(sim, place.Building);
        SetText(_freeHead, BuildingText.Format(this, "ui.assign.candidates_head", candidates.Count));
        ShowCards(sim, candidates.Select(c => (c.Resident, Sub(sim, world, c.Resident, c.Distance))).ToList());
        if (candidates.Count == 0)
        {
            ShowBest(sim, EntityId.None, Tr("ui.picker.none"), []);
            _place.Disable("ui.picker.none");
            _next.Visible = false;
            return;
        }

        WorkerCandidate best = candidates[_bestIndex % candidates.Count];
        string trade = Tr("profession." + sim.Content.Get(best.Profession).Id + ".name");
        string now = Free(best) ? Tr("ui.picker.free") : Tr("ui.residents.work." + JobKinds.NameOf(best.Activity));
        var chips = new List<(string, StatusKind)>
        {
            (Free(best) ? Tr("ui.picker.free") : BuildingText.Format(this, "ui.assign.chip.busy", now), Free(best) ? StatusKind.Good : StatusKind.Warn),
            (BuildingText.Format(this, "ui.picker.tiles", best.Distance), StatusKind.Info),
            (BuildingText.Format(this, "ui.assign.chip.skill", best.Skill), StatusKind.Info),
        };
        if (!best.Fits && !best.Laborer)
        {
            chips.Add((Tr("ui.assign.chip.change"), StatusKind.Bad));
        }

        ShowBest(sim, best.Resident, trade + " · " + now, chips);
        SetText(_place, BuildingText.Format(this, "ui.assign.place", ResidentFaces.NameOf(sim, best.Resident)));
        if (place.Crew.Count >= place.Slots)
        {
            _place.Disable("ui.inspector.work.slots_full");
        }
        else
        {
            _place.Enable();
        }

        _next.Visible = candidates.Count > 1;
    }

    private static bool Free(WorkerCandidate candidate) => candidate.IsIdle || candidate.Activity == JobKind.None;

    // A garrison: the roles with their weapons, Core's recruits of the chosen role, «Нанять» (or «Поставить» at a post).
    private void UpdateRecruit(Simulation sim, GameWorld world, Workplace place)
    {
        _roleRow.Visible = true;
        IReadOnlyList<RecruitDef> roles = JobBoard.RolesOf(sim, place.Building);
        if (_rolesFor != place.Building || _roles.Count != roles.Count)
        {
            foreach ((KitButton button, _) in _roles)
            {
                button.QueueFree();
            }

            _roles.Clear();
            _rolesFor = place.Building;
            foreach (RecruitDef recruit in roles)
            {
                string profession = recruit.Profession;
                var button = new KitButton("Role_" + profession, ButtonKind.Secondary) { ToggleMode = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, ThemeTypeVariation = UiTheme.CompactButton };
                button.Pressed += () => ChooseRole(profession);
                _roles.Add((button, profession));
                _roleRow.AddChild(button);
            }

            _role = _roles.Count > 0 ? _roles[0].Profession : string.Empty;
        }

        foreach ((KitButton button, string role) in _roles)
        {
            string weapon = sim.Content.Combat.SoldierRules.WeaponFor(role) ?? string.Empty;
            SetText(button, BuildingText.Format(this, "ui.recruit.role." + role, WeaponCount(sim, world, weapon)));
            button.SetPressedNoSignal(role == _role);
            BuildResult roleCheck = JobBoard.RecruitCheck(sim, place.Building, EntityId.None, role);
            button.TooltipText = roleCheck == BuildResult.Ok ? Tr("ui.recruit.role_tip." + role) : Tr(BuildingText.ResultKey(roleCheck));
        }

        var candidates = JobBoard.RecruitCandidates(sim, place.Building).Where(c => !c.IsSoldier || sim.Content.Get(c.Profession).Id == _role).ToList();
        SetText(_freeHead, BuildingText.Format(this, "ui.assign.recruits_head", candidates.Count));
        ShowCards(sim, candidates.Select(c => (c.Resident, Sub(sim, world, c.Resident, c.Distance))).ToList());
        if (candidates.Count == 0)
        {
            ShowBest(sim, EntityId.None, Tr(place.Post ? "ui.recruit.empty_post" : "ui.recruit.empty"), []);
            _place.Disable(place.Post ? "ui.recruit.empty_post" : "ui.recruit.empty");
            _next.Visible = false;
            return;
        }

        RecruitCandidate best = candidates[_bestIndex % candidates.Count];
        string trade = Tr("profession." + sim.Content.Get(best.Profession).Id + ".name");
        var chips = new List<(string, StatusKind)>
        {
            (BuildingText.Format(this, "ui.picker.tiles", best.Distance), StatusKind.Info),
            (BuildingText.Format(this, "ui.assign.chip.fight", world.Residents.TryGet(best.Resident, out Resident r) ? ResidentFaces.FightOf(r) : 0), StatusKind.Info),
        };
        if (!place.Post || !best.IsSoldier)
        {
            chips.Add((Tr("ui.assign.chip.forever"), StatusKind.Bad));
        }

        ShowBest(sim, best.Resident, trade, chips);
        SetText(_place, BuildingText.Format(this, place.Post ? "ui.assign.station" : "ui.assign.hire", ResidentFaces.NameOf(sim, best.Resident)));
        BuildResult check = _role.Length > 0 ? JobBoard.RecruitCheck(sim, place.Building, best.Resident, _role) : BuildResult.NotRecruitable;
        if (check == BuildResult.Ok)
        {
            _place.Enable();
        }
        else
        {
            _place.Disable(Tr(BuildingText.ResultKey(check)));
        }

        _next.Visible = candidates.Count > 1;
    }

    // The best tile: the face, the name, a line and the reasons as chips.
    private void ShowBest(Simulation sim, EntityId resident, string sub, IReadOnlyList<(string Text, StatusKind Kind)> chips)
    {
        _bestResident = resident;
        _bestFace.Resident = resident;
        _bestFace.Workplace = EntityId.None;
        _bestFace.PortraitId = resident == EntityId.None ? null : ResidentFaces.PortraitOf(sim, resident);
        if (resident == EntityId.None)
        {
            _bestFace.ShowEmpty(string.Empty);
        }
        else
        {
            _bestFace.Show(_bestFace.PortraitId, string.Empty, -1, _held?.Resident == resident);
        }

        SetText(_bestName, resident == EntityId.None ? string.Empty : ResidentFaces.NameOf(sim, resident));
        SetText(_bestSub, sub);
        foreach (Node child in _bestChips.GetChildren())
        {
            _bestChips.RemoveChild(child);
            child.QueueFree();
        }

        foreach ((string text, StatusKind kind) in chips)
        {
            var chip = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.InsetPanel };
            Label label = UiTheme.Label(text, kind switch
            {
                StatusKind.Good => UiTheme.GoodText,
                StatusKind.Warn => UiTheme.WarnText,
                StatusKind.Bad => UiTheme.BadText,
                _ => UiTheme.Small,
            });
            label.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            chip.AddChild(label);
            _bestChips.AddChild(chip);
        }
    }

    // The cards of the right column.
    private void ShowCards(Simulation sim, List<(EntityId Resident, (string Text, bool Hurt) Sub)> list)
    {
        for (int i = 0; i < list.Count; i++)
        {
            while (_cards.Count <= i)
            {
                var card = new FaceCard { Name = "Card" + _cards.Count.ToString(CultureInfo.InvariantCulture) };
                card.Pressed += () => OnCard(card.Resident, card);
                _cards.Add(card);
                _freeGrid.AddChild(card);
            }

            FaceCard shown = _cards[i];
            shown.Visible = true;
            (EntityId resident, (string text, bool hurt)) = list[i];
            shown.Show(resident, ResidentFaces.PortraitOf(sim, resident), ResidentFaces.NameOf(sim, resident), text, _held?.Resident == resident, hurt);
        }

        for (int i = list.Count; i < _cards.Count; i++)
        {
            _cards[i].Visible = false;
        }
    }

    // A card's line: «Разнорабочий · 4 кл.» or «ранена 45 %».
    private (string Text, bool Hurt) Sub(Simulation sim, GameWorld world, EntityId resident, int distance)
    {
        if (world.Combatants.TryGet(resident, out Core.Combat.Combatant fighter) && Core.Combat.Combatants.MaxHp(sim, resident) is int max and > 0 && fighter.Hp < max)
        {
            return (BuildingText.Format(this, "ui.assign.hurt", fighter.Hp * 100 / max), true);
        }

        string trade = Tr("profession." + ResidentFaces.ProfessionOf(sim, resident) + ".name");
        return (distance >= 0 ? trade + " · " + BuildingText.Format(this, "ui.picker.tiles", distance) : trade, false);
    }

    // The foot: how many masters the caravan brings, how many places the barracks have.
    private void UpdateFoot(Simulation sim, GameWorld world)
    {
        CaravanView? view = TradeView.Build(sim);
        int masters = view?.Specialists.Count ?? 0;
        SetText(_caravanButton, BuildingText.Format(this, "ui.assign.caravan", masters));
        if (masters == 0)
        {
            _caravanButton.Disable("ui.assign.caravan.none");
        }
        else
        {
            _caravanButton.Enable();
        }

        int places = _places.Where(p => p.Garrison && !p.Post && JobBoard.IsRecruitBarracks(sim, p.Building)).Sum(p => Math.Max(0, p.Slots - p.Crew.Count));
        SetText(_barracksButton, BuildingText.Format(this, "ui.assign.barracks", places));
        if (places == 0)
        {
            _barracksButton.Disable("ui.assign.barracks.none");
        }
        else
        {
            _barracksButton.Enable();
        }
    }

    // The caravan's masters, one button each with the price and Core's reason when shut.
    private void UpdateCaravan(Simulation sim)
    {
        CaravanView? view = TradeView.Build(sim);
        IReadOnlyList<TradeSpecialistView> specialists = view?.Specialists ?? [];
        _caravanNone.Visible = specialists.Count == 0;
        while (_masters.Count < specialists.Count)
        {
            int index = _masters.Count;
            var button = new KitButton("Master" + index.ToString(CultureInfo.InvariantCulture), ButtonKind.Secondary) { Alignment = HorizontalAlignment.Left };
            button.Pressed += () => HireMaster(index);
            _masters.Add((button, string.Empty));
            _caravan.AddChild(button);
            _caravan.AddChild(button.ReasonLine);
        }

        for (int i = 0; i < _masters.Count; i++)
        {
            KitButton button = _masters[i].Button;
            button.Visible = i < specialists.Count;
            if (!button.Visible)
            {
                button.ReasonLine.Visible = false;
                continue;
            }

            TradeSpecialistView master = specialists[i];
            _masters[i] = (button, master.Profession);
            SetText(button, BuildingText.Format(this, "ui.trade.hire_button", Tr("profession." + master.Profession + ".name"), master.Price));
            TradeRefusal refusal = TradeRules.CheckHire(sim, master.Profession, out _);
            if (refusal == TradeRefusal.None)
            {
                button.Enable();
            }
            else
            {
                button.Disable(BuildingText.Format(this, "event.trade.refused." + TradeRefusals.NameOf(refusal), master.Price));
            }
        }
    }

    private void HireMaster(int index)
    {
        if (Host is { IsRunning: true } host && index < _masters.Count && _masters[index].Profession.Length > 0)
        {
            host.Send(new HireSpecialistCommand(_masters[index].Profession));
        }
    }

    private void ToggleCaravan()
    {
        _caravanMode = !_caravanMode;
        Refresh();
    }

    // «Найм в казарму»: the first barracks with a free place is chosen.
    private void ChooseBarracks()
    {
        if (Host is not { IsRunning: true } host)
        {
            return;
        }

        Workplace? barracks = _places.FirstOrDefault(p => p.Garrison && !p.Post && JobBoard.IsRecruitBarracks(host.Simulation, p.Building) && p.Crew.Count < p.Slots);
        if (barracks is not null)
        {
            _caravanMode = false;
            Focus(barracks.Building);
        }
    }

    // A click on a column (or its free place): with a face in hand it goes there, else the place is chosen.
    private void OnColumn(WorkColumn column)
    {
        if (_held is { } held)
        {
            Move(held.Resident, column.Building, column);
            return;
        }

        if (Chosen == column.Building)
        {
            // A second click on the chosen place shows its card.
            BuildingRequested?.Invoke(column.Building);
            return;
        }

        Chosen = column.Building;
        _bestIndex = 0;
        _caravanMode = false;
        Refresh();
    }

    // A click on a face in a column: it is picked up (a second click puts it back); the place is chosen too.
    private void OnFace(DragFace face)
    {
        _held = _held?.Resident == face.Resident ? null : new CarriedFace(face.Resident, face.Workplace);
        SetHint(_held is null ? Tr("ui.assign.hint") : BuildingText.Format(this, "ui.assign.holding", ResidentFaces.NameOf(Host!.Simulation, face.Resident)), false);
        Refresh();
    }

    // A click on a card or the best face: placed at the chosen place, or picked up.
    private void OnCard(EntityId resident, Control anchor)
    {
        if (resident == EntityId.None)
        {
            return;
        }

        if (Chosen != EntityId.None)
        {
            Move(resident, Chosen, anchor);
            return;
        }

        _held = _held?.Resident == resident ? null : new CarriedFace(resident, EntityId.None);
        SetHint(_held is null ? Tr("ui.assign.hint") : BuildingText.Format(this, "ui.assign.holding", ResidentFaces.NameOf(Host!.Simulation, resident)), false);
        Refresh();
    }

    private void OnPlaceBest()
    {
        if (_bestResident != EntityId.None && Chosen != EntityId.None)
        {
            Move(_bestResident, Chosen, _place);
        }
    }

    // Puts `resident` at `building`: a garrison recruits (always after a question), a workplace takes it at once when it is free
    // and keeps its trade, else after a question that names what is lost.
    private void Move(EntityId resident, EntityId building, Control anchor)
    {
        if (Host is not { IsRunning: true } host || host.Simulation.World is not { } world || resident == EntityId.None)
        {
            return;
        }

        _held = null;
        Simulation sim = host.Simulation;
        Workplace? place = _places.FirstOrDefault(p => p.Building == building);
        if (place is null)
        {
            return;
        }

        if (place.Crew.Contains(resident))
        {
            SetHint(Tr("ui.assign.hint"), false);
            Refresh();
            return;
        }

        string name = ResidentFaces.NameOf(sim, resident);
        if (place.Garrison)
        {
            Recruit(sim, world, place, resident, name, anchor);
            return;
        }

        WorkerCandidate? candidate = JobBoard.Candidates(sim, building).Select(c => (WorkerCandidate?)c).FirstOrDefault(c => c!.Value.Resident == resident);
        if (candidate is not { } c)
        {
            SetHint(BuildingText.Format(this, "ui.assign.cannot", name, Tr(BuildingText.NameKey(place.Def.Id))), true);
            Refresh();
            return;
        }

        if (place.Crew.Count >= place.Slots)
        {
            SetHint(Tr("ui.inspector.work.slots_full"), true);
            Refresh();
            return;
        }

        bool change = !c.Fits && !c.Laborer;
        if (c.IsIdle && !change)
        {
            host.Send(new AssignResidentCommand(building, resident));
            SetHint(BuildingText.Format(this, "ui.assign.done", name, Tr(BuildingText.NameKey(place.Def.Id))), false);
            Refresh();
            return;
        }

        string trade = Tr("profession." + sim.Content.Get(c.Profession).Id + ".name");
        string now = c.IsIdle || c.Activity == JobKind.None ? Tr("ui.picker.free") : Tr("ui.residents.work." + JobKinds.NameOf(c.Activity));
        string question = BuildingText.Format(this, change ? "ui.picker.ask_change" : "ui.picker.ask_move", trade, name, now);
        var chips = new List<string>();
        if (c.Workplace != EntityId.None && world.Buildings.TryGet(c.Workplace, out Building at))
        {
            chips.Add(BuildingText.Format(this, "ui.assign.chip.loses", Tr(BuildingText.NameKey(sim.Content.Get(at.Def).Id))));
        }

        if (change)
        {
            chips.Add(Tr("ui.assign.chip.change"));
        }

        _ask.Ask(anchor, question, chips, "ui.picker.ok", change, () =>
        {
            host.Send(new AssignResidentCommand(building, resident));
            Refresh();
        });
    }

    // A recruit into a garrison: never without a question (a soldier is never disbanded; at a post a soldier of a barracks just goes).
    private void Recruit(Simulation sim, GameWorld world, Workplace place, EntityId resident, string name, Control anchor)
    {
        string role = _role.Length > 0 ? _role : JobBoard.RolesOf(sim, place.Building).FirstOrDefault()?.Profession ?? string.Empty;
        BuildResult check = role.Length > 0 ? JobBoard.RecruitCheck(sim, place.Building, resident, role) : BuildResult.NotRecruitable;
        if (check != BuildResult.Ok)
        {
            SetHint(Tr(BuildingText.ResultKey(check)), true);
            Refresh();
            return;
        }

        bool soldier = world.Residents.TryGet(resident, out Resident r) && ResidentFaces.IsSoldier(sim, r);
        Action send = () => Host?.Send(new RecruitSoldierCommand(place.Building, resident, role));
        if (place.Post && soldier)
        {
            _ask.Ask(anchor, BuildingText.Format(this, "ui.recruit.confirm_post", name, Tr("ui.recruit.role_name." + role)), [], "ui.assign.station_ok", false, send);
            return;
        }

        string weapon = sim.Content.Combat.SoldierRules.WeaponFor(role) ?? string.Empty;
        var chips = new List<string> { Tr("ui.assign.chip.forever") };
        if (weapon.Length > 0)
        {
            chips.Add(BuildingText.Format(this, "ui.assign.chip.weapon", BuildingText.ItemName(this, sim.Content, weapon)));
        }

        string key = place.Post ? "ui.recruit.confirm_post_hire" : "ui.recruit.confirm";
        _ask.Ask(anchor, BuildingText.Format(this, key, name, Tr("ui.recruit.role_name." + role)), chips, "ui.recruit.ok", true, send);
    }

    private void SetHint(string text, bool bad)
    {
        SetText(_hint, text);
        _hint.ThemeTypeVariation = bad ? UiTheme.BadText : UiTheme.Muted;
    }

    // The weapons of `item` in the player's storages (the role buttons name them).
    private static int WeaponCount(Simulation sim, GameWorld world, string item)
    {
        if (!sim.Content.TryGetId(item, out DefId id))
        {
            return 0;
        }

        int count = 0;
        foreach (EntityId storage in world.Buildings.Entities)
        {
            if (Core.Economy.Storages.IsAvailableStorage(sim, storage) && world.Buildings.Get(storage).Settlement == Building.PlayerSettlement)
            {
                count += Core.Economy.Storages.AvailableFrom(sim, storage, id);
            }
        }

        return count;
    }
}
