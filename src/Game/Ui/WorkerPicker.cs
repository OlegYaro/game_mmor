using System.Globalization;
using Core.Content;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The "whom?" picker of "+" at a workplace when no laborer is free (wave 1b, CTRL-002, CTRL-026): the residents who may work
/// there (<see cref="JobBoard.Candidates"/>), residents without a workplace first, the best at the work's skill first among them,
/// each with its trade and skill. Picking a
/// laborer assigns it at once; picking another trade's resident first asks again ("Farmer Eilin becomes a stonemason: her
/// trade will be short"), then sends <see cref="AssignResidentCommand"/>. "+" never takes anybody silently. Read from Core only.
/// </summary>
public partial class WorkerPicker : ConfirmationDialog
{
    private const string NameListId = "human_names";

    private SimulationHost? _host;
    private ItemList _list = null!;
    private Label _hint = null!;
    private IReadOnlyList<EntityId> _candidates = [];
    private IReadOnlyList<string> _names = [];

    /// <summary>The workplace the picker assigns to; <see cref="EntityId.None"/> while closed.</summary>
    public EntityId Building { get; private set; }

    /// <summary>The residents shown, in the list's order.</summary>
    public IReadOnlyList<EntityId> Candidates => _candidates;

    /// <summary>The last question asked before taking a resident from its trade (null before any); the smoke answers it.</summary>
    public ConfirmationDialog? LastQuestion { get; private set; }

    public override void _Ready()
    {
        Exclusive = false;
        Title = Tr("ui.picker.title");
        OkButtonText = Tr("ui.picker.ok");
        CancelButtonText = Tr("ui.confirm.no");
        DialogHideOnOk = true;
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(560, 0) };
        box.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        _hint = UiTheme.Label("ui.picker.hint", UiTheme.Muted);
        _hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hint.CustomMinimumSize = new Vector2(560, 0);
        box.AddChild(_hint);
        _list = new ItemList { CustomMinimumSize = new Vector2(560, 260), SizeFlagsVertical = Control.SizeFlags.ExpandFill, SelectMode = ItemList.SelectModeEnum.Single, FocusMode = Control.FocusModeEnum.None };
        _list.ItemSelected += _ => GetOkButton().Disabled = false;
        _list.ItemActivated += _ => OnConfirmed();
        box.AddChild(_list);
        AddChild(box);
        Confirmed += OnConfirmed;
    }

    /// <summary>Opens the picker for <paramref name="building"/> with the candidates Core lists now.</summary>
    public void Open(SimulationHost host, EntityId building)
    {
        ArgumentNullException.ThrowIfNull(host);
        _host = host;
        Building = building;
        Simulation sim = host.Simulation;
        _names = sim.Content.TryGet(NameListId, out NameListDef names) ? names.Names : [];
        _candidates = JobBoard.Candidates(sim, building);
        _list.Clear();
        int skill = SkillOfWork(sim, building);
        foreach (EntityId candidate in _candidates)
        {
            Resident resident = sim.World!.Residents.Get(candidate);
            string name = resident.Name < _names.Count ? _names[resident.Name] : candidate.ToString();
            string trade = Tr("profession." + sim.Content.Get(resident.Profession).Id + ".name");
            string level = skill < 0 ? string.Empty : string.Format(CultureInfo.InvariantCulture, Tr("ui.picker.skill"), resident.Skills.Get(skill));
            _list.AddItem(string.Create(CultureInfo.InvariantCulture, $"{name} — {trade}{level}"));
        }

        _hint.Text = Tr(_candidates.Count == 0 ? "ui.picker.none" : "ui.picker.hint");
        GetOkButton().Disabled = true;
        if (_candidates.Count > 0)
        {
            _list.Select(0);
            GetOkButton().Disabled = false;
        }

        PopupCentered();
    }

    /// <summary>Picks candidate <paramref name="index"/> (for the smoke test): a laborer at once, anybody else after the question.</summary>
    public void Pick(int index)
    {
        _list.Select(index);
        OnConfirmed();
    }

    private void OnConfirmed()
    {
        int[] selected = _list.GetSelectedItems();
        if (_host is not { IsRunning: true } host || selected.Length == 0 || selected[0] >= _candidates.Count)
        {
            return;
        }

        EntityId candidate = _candidates[selected[0]];
        Simulation sim = host.Simulation;
        Resident resident = sim.World!.Residents.Get(candidate);
        Hide();
        if (Wants.IsLaborer(sim.Content, resident.Profession))
        {
            host.Send(new AssignResidentCommand(Building, candidate));
            return;
        }

        string name = resident.Name < _names.Count ? _names[resident.Name] : candidate.ToString();
        string question = string.Format(CultureInfo.InvariantCulture, Tr("ui.picker.ask"), Tr("profession." + sim.Content.Get(resident.Profession).Id + ".name"), name);
        EntityId building = Building;
        LastQuestion = UiKit.AskText(this.GetParent() ?? this, question, () => host.Send(new AssignResidentCommand(building, candidate)));
    }

    // The skill the building's work goes by, -1 when none.
    private static int SkillOfWork(Simulation sim, EntityId building) =>
        sim.World is { } world && world.Buildings.TryGet(building, out Core.Buildings.Building b) && WorkCrews.TryGetWork(sim.Content, b, out JobKind kind, out _)
            ? JobKinds.SkillOf(sim.Content, kind)
            : -1;
}
