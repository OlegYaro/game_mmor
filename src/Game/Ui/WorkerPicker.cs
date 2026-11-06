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
/// there (<see cref="JobBoard.Candidates"/>) in three groups (fits / laborers / would change trade), each line with the trade,
/// the work's skill, what the resident does now and how far it is. Picking an idle resident assigns it at once; picking a busy
/// one or another trade's resident asks again and names what is lost ("Farmer Eilin works a field; the field loses a hand"),
/// then sends <see cref="AssignResidentCommand"/>. Nobody is preselected when the first resident would change trade, and the
/// question of a trade change answers "no" to Enter. "+" never takes anybody silently. Read from Core only.
/// </summary>
public partial class WorkerPicker : ConfirmationDialog
{
    private const string NameListId = "human_names";

    private SimulationHost? _host;
    private ItemList _list = null!;
    private Label _hint = null!;
    private IReadOnlyList<WorkerCandidate> _candidates = [];

    // The list's rows: the index of the candidate a row shows, or -1 for a group header.
    private readonly List<int> _rows = [];
    private IReadOnlyList<string> _names = [];

    /// <summary>The workplace the picker assigns to; <see cref="EntityId.None"/> while closed.</summary>
    public EntityId Building { get; private set; }

    /// <summary>The residents shown, in the list's order.</summary>
    public IReadOnlyList<WorkerCandidate> Candidates => _candidates;

    /// <summary>The group header (<c>fit</c>, <c>laborer</c>, <c>change</c>) over each candidate; for the smoke test.</summary>
    public static string GroupOf(WorkerCandidate candidate) => candidate.Fits ? "fit" : candidate.Laborer ? "laborer" : "change";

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
        _list.ItemSelected += row => GetOkButton().Disabled = (uint)row >= (uint)_rows.Count || _rows[(int)row] < 0;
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
        _rows.Clear();
        string? group = null;
        for (int i = 0; i < _candidates.Count; i++)
        {
            string current = GroupOf(_candidates[i]);
            if (current != group)
            {
                group = current;
                _list.AddItem(Tr("ui.picker.group." + current), null, false);
                _rows.Add(-1);
            }

            _list.AddItem(Line(sim, _candidates[i]));
            _rows.Add(i);
        }

        _hint.Text = Tr(_candidates.Count == 0 ? "ui.picker.none" : "ui.picker.hint");
        GetOkButton().Disabled = true;

        // The first resident is preselected only when it keeps its trade or is a laborer: one Enter never changes a trade.
        if (_candidates.Count > 0 && (_candidates[0].Fits || _candidates[0].Laborer))
        {
            _list.Select(_rows.IndexOf(0));
            GetOkButton().Disabled = false;
        }

        PopupCentered();
    }

    /// <summary>Picks candidate <paramref name="index"/> (for the smoke test): an idle one at once, anybody else after the question.</summary>
    public void Pick(int index)
    {
        _list.Select(_rows.IndexOf(index));
        OnConfirmed();
    }

    // "Name · Trade (skill N) · Now: free · 12 tiles".
    private string Line(Simulation sim, WorkerCandidate candidate)
    {
        string trade = Tr("profession." + sim.Content.Get(candidate.Profession).Id + ".name");
        string level = string.Format(CultureInfo.InvariantCulture, Tr("ui.picker.skill"), candidate.Skill);
        return string.Format(CultureInfo.InvariantCulture, Tr("ui.picker.line"), NameOf(sim, candidate.Resident), trade + level, NowOf(candidate), candidate.Distance);
    }

    // What the resident does now: its crew's or job's work, or "free".
    private string NowOf(WorkerCandidate candidate) =>
        candidate.IsIdle || candidate.Activity == JobKind.None ? Tr("ui.picker.free") : Tr("ui.residents.work." + JobKinds.NameOf(candidate.Activity));

    private string NameOf(Simulation sim, EntityId entity) =>
        sim.World!.Residents.Get(entity).Name is var name && (uint)name < (uint)_names.Count ? _names[name] : entity.ToString();

    private void OnConfirmed()
    {
        int[] selected = _list.GetSelectedItems();
        if (_host is not { IsRunning: true } host || selected.Length == 0 || (uint)selected[0] >= (uint)_rows.Count || _rows[selected[0]] < 0)
        {
            return;
        }

        WorkerCandidate candidate = _candidates[_rows[selected[0]]];
        Simulation sim = host.Simulation;
        Hide();
        EntityId building = Building;
        bool change = !candidate.Fits && !candidate.Laborer;
        if (candidate.IsIdle && !change)
        {
            host.Send(new AssignResidentCommand(building, candidate.Resident));
            return;
        }

        // The question names what the move costs: the work left behind, and the trade when it changes.
        string trade = Tr("profession." + sim.Content.Get(candidate.Profession).Id + ".name");
        string question = string.Format(CultureInfo.InvariantCulture, Tr(change ? "ui.picker.ask_change" : "ui.picker.ask_move"), trade, NameOf(sim, candidate.Resident), NowOf(candidate));
        if (candidate.Workplace != EntityId.None && sim.World!.Buildings.TryGet(candidate.Workplace, out Core.Buildings.Building at))
        {
            question += " " + string.Format(CultureInfo.InvariantCulture, Tr("ui.picker.ask_crew"), Tr(BuildingText.NameKey(sim.Content.Get(at.Def).Id)));
        }

        LastQuestion = UiKit.AskText(this.GetParent() ?? this, question, () => host.Send(new AssignResidentCommand(building, candidate.Resident)));
        if (change)
        {
            // Enter answers "no": a trade is changed by a deliberate click on the yes button.
            LastQuestion.GetCancelButton().GrabFocus();
        }
    }
}
