using System.Globalization;
using Core.Content;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The "whom?" picker of "+" at a workplace when no laborer is free (wave 1b, CTRL-002, CTRL-026; iteration 2, В9): the residents
/// who may work there (<see cref="JobBoard.Candidates"/>) in a <see cref="KitList"/> under three group headers (fits / laborers /
/// would change trade), each line with the name, the trade and the work's skill, what the resident does now and how far it is.
/// Picking an idle resident assigns it at once; picking a busy one or another trade's resident asks again and names what is lost
/// ("Farmer Eilin works a field; the field loses a hand"), the question of a trade change with a danger button, then sends
/// <see cref="AssignResidentCommand"/>. Nobody is preselected when the first resident would change trade, and the question of a
/// trade change answers "no" to Enter. "+" never takes anybody silently. Read from Core only.
/// </summary>
public partial class WorkerPicker : ConfirmationDialog
{
    private const string NameListId = "human_names";
    private const int VisibleRows = 10;

    private static readonly KitColumn[] _columns =
    [
        new("ui.residents.col.name", 160),
        new("ui.residents.col.profession", 240, Expand: true),
        new("ui.picker.col.now", 220),
        new("ui.picker.col.distance", 80),
    ];

    private SimulationHost? _host;
    private KitList _list = null!;
    private Label _hint = null!;
    private VBoxContainer _box = null!;
    private IReadOnlyList<WorkerCandidate> _candidates = [];

    // The list's rows: the index of the candidate a row shows, or -1 for a group header.
    private readonly List<int> _rows = [];
    private IReadOnlyList<string> _names = [];
    private int _selected = -1;

    /// <summary>The workplace the picker assigns to; <see cref="EntityId.None"/> while closed.</summary>
    public EntityId Building { get; private set; }

    /// <summary>The residents shown, in the list's order.</summary>
    public IReadOnlyList<WorkerCandidate> Candidates => _candidates;

    /// <summary>The group header (<c>fit</c>, <c>laborer</c>, <c>change</c>) over each candidate; for the smoke test.</summary>
    public static string GroupOf(WorkerCandidate candidate) => candidate.Fits ? "fit" : candidate.Laborer ? "laborer" : "change";

    /// <summary>The last question asked before taking a resident from its trade (null before any); the smoke answers it.</summary>
    public ConfirmationDialog? LastQuestion { get; private set; }

    /// <summary>The list of residents (smoke tests and screenshots).</summary>
    public KitList List => _list;

    /// <summary>The index in <see cref="Candidates"/> of the resident chosen now, or -1.</summary>
    public int SelectedCandidate => (uint)_selected < (uint)_rows.Count ? _rows[_selected] : -1;

    public override void _Ready()
    {
        Exclusive = false;
        WrapControls = false;
        Title = Tr("ui.picker.title");
        OkButtonText = Tr("ui.picker.ok");
        CancelButtonText = Tr("ui.confirm.no");
        DialogHideOnOk = true;
        GetOkButton().ThemeTypeVariation = UiTheme.AccentButton;
        _box = new VBoxContainer { CustomMinimumSize = new Vector2(Tok.WindowWidth(WindowClass.M), 0), ThemeTypeVariation = UiTheme.TightColumn };
        _hint = UiTheme.Label("ui.picker.hint", UiTheme.Muted);
        _hint.Name = "Hint";
        _hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _box.AddChild(_hint);
        // The list lives in a holder of its own height: a long list scrolls inside it and never stretches the dialog.
        var holder = new Control
        {
            Name = "ListHolder",
            CustomMinimumSize = new Vector2(0, Tok.RowHeight * VisibleRows),
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
            ClipContents = true,
        };
        _list = new KitList("WorkerPickerList", _columns);
        _list.RowPressed += Choose;
        holder.AddChild(_list);
        _list.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _box.AddChild(holder);
        AddChild(_box);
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
        _rows.Clear();
        string? group = null;
        for (int i = 0; i < _candidates.Count; i++)
        {
            string current = GroupOf(_candidates[i]);
            if (current != group)
            {
                group = current;
                _rows.Add(-1);
            }

            _rows.Add(i);
        }

        // A fixed box, sized before the rows exist: the list scrolls inside it, the dialog never grows to the height of all residents.
        PopupCentered(new Vector2I(Tok.WindowWidth(WindowClass.M) + (2 * Tok.SpaceXl), Tok.RowHeight * (VisibleRows + 6)));
        _list.SetItems(_rows.Count, Fill);
        _hint.Text = Tr(_candidates.Count == 0 ? "ui.picker.none" : "ui.picker.hint");
        _selected = -1;
        GetOkButton().Disabled = true;

        // The first resident is preselected only when it keeps its trade or is a laborer: one Enter never changes a trade.
        if (_candidates.Count > 0 && (_candidates[0].Fits || _candidates[0].Laborer))
        {
            Choose(_rows.IndexOf(0));
        }

        // Building the rows stretched the box to all of them for a moment; back to its own size, the list scrolls.
        _box.ResetSize();
    }

    /// <summary>Picks candidate <paramref name="index"/> (for the smoke test): an idle one at once, anybody else after the question.</summary>
    public void Pick(int index)
    {
        Choose(_rows.IndexOf(index));
        OnConfirmed();
    }

    // A click on a row: a resident is chosen, a group header is not.
    private void Choose(int row)
    {
        bool resident = (uint)row < (uint)_rows.Count && _rows[row] >= 0;
        _selected = resident ? row : -1;
        _list.Choose(_selected);
        GetOkButton().Disabled = !resident;
    }

    // Row `row` of the list: a group header or "Name | Trade (skill N) | Now: free | 12 tiles".
    private void Fill(ListRow cells, int row)
    {
        if (_host is not { } host)
        {
            return;
        }

        if (_rows[row] < 0)
        {
            cells.SetGroup(Tr("ui.picker.group." + GroupOf(_candidates[_rows[row + 1]])));
            return;
        }

        WorkerCandidate candidate = _candidates[_rows[row]];
        Simulation sim = host.Simulation;
        string trade = Tr("profession." + sim.Content.Get(candidate.Profession).Id + ".name");
        cells.SetCell(0, NameOf(sim, candidate.Resident), UiTheme.Strong);
        cells.SetCell(1, trade + string.Format(CultureInfo.InvariantCulture, Tr("ui.picker.skill"), candidate.Skill));
        cells.SetCell(2, NowOf(candidate), candidate.IsIdle || candidate.Activity == JobKind.None ? UiTheme.GoodText : null);
        cells.SetCell(3, string.Format(CultureInfo.InvariantCulture, Tr("ui.picker.tiles"), candidate.Distance), UiTheme.Muted);
    }

    // What the resident does now: its crew's or job's work, or "free".
    private string NowOf(WorkerCandidate candidate) =>
        candidate.IsIdle || candidate.Activity == JobKind.None ? Tr("ui.picker.free") : Tr("ui.residents.work." + JobKinds.NameOf(candidate.Activity));

    private string NameOf(Simulation sim, EntityId entity) =>
        sim.World!.Residents.Get(entity).Name is var name && (uint)name < (uint)_names.Count ? _names[name] : entity.ToString();

    private void OnConfirmed()
    {
        if (_host is not { IsRunning: true } host || SelectedCandidate < 0)
        {
            return;
        }

        WorkerCandidate candidate = _candidates[SelectedCandidate];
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
            // A trade is changed by a deliberate click on the red «yes»; Enter answers "no".
            LastQuestion.GetOkButton().ThemeTypeVariation = UiTheme.DangerButton;
            LastQuestion.GetCancelButton().GrabFocus();
        }
    }
}
