using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The recruit picker of "+" on a barracks or an outpost (25.10.2026, owner's decision «найм по выбору»; ADR 0014): the
/// residents the player may recruit (<see cref="JobBoard.RecruitCandidates"/>) and the roles of the garrison
/// (<see cref="JobBoard.RolesOf"/>: «Мечник» for a sword, «Лучник» for a bow, with the weapons in the storages). «Нанять»
/// first asks again, because a soldier is never disbanded, then sends <see cref="RecruitSoldierCommand"/>; Core's refusal
/// (no sword, no bow, …) comes back as the building's message. Everything shown is read from Core.
/// </summary>
public partial class RecruitPicker : ConfirmationDialog
{
    private const string NameListId = "human_names";

    private SimulationHost? _host;
    private VBoxContainer _box = null!;
    private Label _hint = null!;
    private HBoxContainer _roles = null!;
    private ItemList _list = null!;
    private Label _warning = null!;
    private readonly List<(Button Button, string Profession)> _roleButtons = [];
    private IReadOnlyList<RecruitCandidate> _candidates = [];
    private IReadOnlyList<string> _names = [];
    private string _role = string.Empty;

    /// <summary>The garrison building the picker recruits into; <see cref="EntityId.None"/> while closed.</summary>
    public EntityId Building { get; private set; }

    /// <summary>The residents shown, in the list's order.</summary>
    public IReadOnlyList<RecruitCandidate> Candidates => _candidates;

    /// <summary>The role buttons (one per role of the garrison), in the data's order.</summary>
    public IReadOnlyList<Button> RoleButtons => _roleButtons.Select(r => r.Button).ToArray();

    /// <summary>The chosen role's profession (<c>guard</c>, <c>archer</c>); empty before a choice.</summary>
    public string Role => _role;

    /// <summary>The last "irreversible" question asked (null before any); the smoke answers it.</summary>
    public ConfirmationDialog? LastQuestion { get; private set; }

    /// <summary>
    /// True while the picker stations soldiers at a post (an outpost, a tower; 27.10.2026, «казарма держит место»): it lists
    /// soldiers of the barracks' crews and free ones, not residents, and asks no irreversible question ("−" sends them home).
    /// </summary>
    public bool IsPost { get; private set; }

    public override void _Ready()
    {
        Exclusive = false; // the second question is the exclusive one
        Title = Tr("ui.recruit.title");
        OkButtonText = Tr("ui.recruit.ok");
        CancelButtonText = Tr("ui.confirm.no");
        DialogHideOnOk = true;
        _box = new VBoxContainer { CustomMinimumSize = new Vector2(560, 0) };
        _box.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        _hint = UiTheme.Label("ui.recruit.hint", UiTheme.Muted);
        _hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hint.CustomMinimumSize = new Vector2(560, 0); // a wrapped label needs a width, or its least height is a letter per line
        _box.AddChild(_hint);
        _roles = new HBoxContainer();
        _roles.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        _box.AddChild(_roles);
        _list = new ItemList { CustomMinimumSize = new Vector2(560, 260), SizeFlagsVertical = Control.SizeFlags.ExpandFill, SelectMode = ItemList.SelectModeEnum.Single, FocusMode = Control.FocusModeEnum.None };
        _list.ItemSelected += _ => UpdateOk();
        _box.AddChild(_list);
        _warning = UiTheme.Label("ui.recruit.warning", UiTheme.Muted);
        _warning.ThemeTypeVariation = UiTheme.WarnText;
        _warning.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _warning.CustomMinimumSize = new Vector2(560, 0);
        _box.AddChild(_warning);
        AddChild(_box);
        Confirmed += AskAndRecruit;
    }

    /// <summary>Opens the picker for garrison <paramref name="building"/> of <paramref name="host"/>'s simulation.</summary>
    public void Open(SimulationHost host, EntityId building)
    {
        _host = host;
        Building = building;
        Simulation sim = host.Simulation;
        if (_names.Count == 0)
        {
            _names = sim.Content.Names.FirstOrDefault(n => string.Equals(n.Id, NameListId, StringComparison.Ordinal))?.Names ?? [];
        }

        IsPost = JobBoard.IsPostGarrison(sim, building);
        Title = Tr(IsPost ? "ui.recruit.title_post" : "ui.recruit.title");
        _warning.Text = Tr(IsPost ? "ui.recruit.post_note" : "ui.recruit.warning");
        _warning.ThemeTypeVariation = IsPost ? UiTheme.Muted : UiTheme.WarnText;
        BuildRoles(sim);
        Fill(sim);
        PopupCentered(new Vector2I(620, 520)); // a fixed size: the list scrolls, the buttons stay on screen
    }

    /// <summary>Chooses the role of <paramref name="profession"/> (as its button does); false when the garrison has no such role.</summary>
    public bool ChooseRole(string profession)
    {
        if (!_roleButtons.Any(r => r.Profession == profession))
        {
            return false;
        }

        _role = profession;
        foreach ((Button button, string role) in _roleButtons)
        {
            button.SetPressedNoSignal(role == profession);
        }

        if (_host is { IsRunning: true } host)
        {
            Fill(host.Simulation);
        }

        return true;
    }

    /// <summary>Selects the <paramref name="index"/>-th resident of the list (as a click does).</summary>
    public void ChooseResident(int index)
    {
        if (index >= 0 && index < _list.ItemCount)
        {
            _list.Select(index);
            UpdateOk();
        }
    }

    /// <summary>The «Нанять» button: asks again (irreversible), then recruits (<see cref="AskAndRecruit"/>).</summary>
    public void PressOk() => AskAndRecruit();

    private void BuildRoles(Simulation sim)
    {
        foreach ((Button button, _) in _roleButtons)
        {
            button.QueueFree();
        }

        _roleButtons.Clear();
        foreach (RecruitDef recruit in JobBoard.RolesOf(sim, Building))
        {
            string profession = recruit.Profession;
            Button button = UiKit.Button(string.Empty, () => ChooseRole(profession));
            button.ToggleMode = true;
            button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _roleButtons.Add((button, profession));
            _roles.AddChild(button);
        }

        _role = _roleButtons.Count > 0 ? _roleButtons[0].Profession : string.Empty;
        foreach ((Button button, string role) in _roleButtons)
        {
            button.SetPressedNoSignal(role == _role);
        }
    }

    // The roles with their weapons and why one is shut, then the residents who can take the chosen role.
    private void Fill(Simulation sim)
    {
        foreach ((Button button, string role) in _roleButtons)
        {
            string weapon = sim.Content.Combat.SoldierRules.WeaponFor(role) ?? string.Empty;
            BuildResult check = JobBoard.RecruitCheck(sim, Building, EntityId.None, role);
            button.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.recruit.role." + role), WeaponCount(sim, weapon));
            button.TooltipText = check == BuildResult.Ok ? Tr("ui.recruit.role_tip." + role) : Tr(BuildingText.ResultKey(check));
        }

        _list.Clear();
        _candidates = [.. JobBoard.RecruitCandidates(sim, Building).Where(c => !c.IsSoldier || sim.Content.Get(c.Profession).Id == _role)];
        foreach (RecruitCandidate candidate in _candidates)
        {
            _list.AddItem(Line(sim, candidate));
        }

        _hint.Text = _candidates.Count == 0 ? Tr(IsPost ? "ui.recruit.empty_post" : "ui.recruit.empty") : Tr(IsPost ? "ui.recruit.hint_post" : "ui.recruit.hint");
        UpdateOk();
    }

    // The resident's name ("?" when it has none on the list).
    private string NameOf(Simulation sim, EntityId entity) =>
        sim.World!.Residents.TryGet(entity, out Resident resident) && (uint)resident.Name < (uint)_names.Count ? _names[resident.Name] : "?";

    // "Name — profession · works at a field · 12 tiles away".
    private string Line(Simulation sim, RecruitCandidate candidate)
    {
        GameWorld world = sim.World!;
        string text = NameOf(sim, candidate.Resident) + " — " + Tr("profession." + sim.Content.Get(candidate.Profession).Id + ".name");
        if (candidate.IsSoldier)
        {
            text += " · " + Tr(IsPost && candidate.Workplace != EntityId.None ? "ui.recruit.from_barracks" : "ui.recruit.armed");
        }
        else if (candidate.Workplace != EntityId.None && world.Buildings.TryGet(candidate.Workplace, out Building at))
        {
            text += " · " + string.Format(CultureInfo.InvariantCulture, Tr("ui.recruit.works_at"), Tr(BuildingText.NameKey(sim.Content.Get(at.Def).Id)));
        }

        // Wave 4 (SIM-009): a resident hired straight into a post becomes a soldier of the nearest barracks with room.
        if (IsPost && !candidate.IsSoldier)
        {
            text += " · " + Tr("ui.recruit.via_barracks");
        }

        return text + " · " + string.Format(CultureInfo.InvariantCulture, Tr("ui.recruit.distance"), candidate.Distance);
    }

    // The button opens only for a resident Core would take now; otherwise the hint says why (wave 4: no place in a barracks,
    // no weapon for a resident hired into a post).
    private void UpdateOk()
    {
        int[] selected = _list.GetSelectedItems();
        BuildResult check = _role.Length > 0 && selected.Length > 0 && selected[0] < _candidates.Count && _host is { IsRunning: true } host
            ? JobBoard.RecruitCheck(host.Simulation, Building, _candidates[selected[0]].Resident, _role)
            : BuildResult.NotRecruitable;
        GetOkButton().Disabled = check != BuildResult.Ok;
        if (selected.Length > 0 && check != BuildResult.Ok && check != BuildResult.NotRecruitable)
        {
            _hint.Text = Tr(BuildingText.ResultKey(check));
        }
    }

    // The second question: a soldier is never disbanded, the weapon never comes back; yes recruits.
    private void AskAndRecruit()
    {
        int[] selected = _list.GetSelectedItems();
        if (_host is not { IsRunning: true } host || _role.Length == 0 || selected.Length == 0 || selected[0] >= _candidates.Count)
        {
            return;
        }

        Hide();
        RecruitCandidate candidate = _candidates[selected[0]];
        string role = _role;
        EntityId building = Building;
        if (IsPost && candidate.IsSoldier)
        {
            // A post is left again with "−": nothing to warn about, the soldier goes at once.
            host.Send(new RecruitSoldierCommand(building, candidate.Resident, role));
            return;
        }

        if (IsPost)
        {
            // Wave 4: a resident hired into a post becomes a soldier for good, like one of the barracks: ask once more.
            string station = string.Format(CultureInfo.InvariantCulture, Tr("ui.recruit.confirm_post_hire"), NameOf(host.Simulation, candidate.Resident),
                Tr("ui.recruit.role_name." + role));
            LastQuestion = UiKit.AskText(this.GetParent() ?? this, station, () => host.Send(new RecruitSoldierCommand(building, candidate.Resident, role)));
            return;
        }

        string text = string.Format(CultureInfo.InvariantCulture, Tr("ui.recruit.confirm"), NameOf(host.Simulation, candidate.Resident), Tr("ui.recruit.role_name." + role));
        LastQuestion = UiKit.AskText(this.GetParent() ?? this, text, () => host.Send(new RecruitSoldierCommand(building, candidate.Resident, role)));
    }

    private static int WeaponCount(Simulation sim, string item)
    {
        if (sim.World is not { } world || !sim.Content.TryGetId(item, out DefId id))
        {
            return 0;
        }

        int count = 0;
        foreach (EntityId storage in world.Buildings.Entities)
        {
            if (Storages.IsAvailableStorage(sim, storage) && world.Buildings.Get(storage).Settlement == Core.Buildings.Building.PlayerSettlement)
            {
                count += Storages.AvailableFrom(sim, storage, id);
            }
        }

        return count;
    }
}
