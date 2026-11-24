using System.Globalization;
using Core.Buildings;
using Core.Entities;
using Core.Sim;
using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The stable (wave 4b-4, 05_progression §3.2, ADR 0037): in the inspector of a finished stable of the player the riders held of its
/// places, what a rider costs (once, and a day) and the swordsmen nearest to the stable, each with «Всадник». The refusal is Core's
/// (<see cref="Stables.WhyNot"/>) and shows before the press as the button's reason; the button sends <see cref="TrainRiderCommand"/>.
/// The panel decides nothing.
/// </summary>
public partial class StablePanel : VBoxContainer
{
    /// <summary>Node name under the inspector.</summary>
    public const string NodeName = "StablePanel";

    /// <summary>How many swordsmen the list shows (the nearest ones).</summary>
    public const int Rows = 3;

    private Func<SimulationHost?> _host = () => null;
    private EntityId _stable;
    private Label _line = null!;
    private Label _empty = null!;
    private readonly List<(HBoxContainer Row, Label Name, KitButton Train)> _rows = [];
    private readonly EntityId[] _swordsmen = new EntityId[Rows];

    /// <summary>The «Всадник» buttons of the rows (hidden rows included), nearest swordsman first.</summary>
    public IReadOnlyList<KitButton> TrainButtons => _rows.Select(r => r.Train).ToArray();

    /// <summary>Every line of the panel as shown (smoke tests and shots read it).</summary>
    public string Text => string.Join("\n", new[] { _line.Text, _empty.Visible ? _empty.Text : string.Empty }
        .Concat(_rows.Where(r => r.Row.Visible).Select(r => r.Name.Text + " " + r.Train.Reason)));

    /// <summary>Connects the panel to the host the commands go to.</summary>
    public void Bind(Func<SimulationHost?> host) => _host = host;

    public override void _Ready()
    {
        Name = NodeName;
        MouseFilter = MouseFilterEnum.Ignore;
        ThemeTypeVariation = UiTheme.TightColumn;
        Visible = false;
        AddChild(new HSeparator());
        AddChild(UiTheme.Label("ui.stable.title", UiTheme.Muted));
        _line = Wrapped();
        _empty = Wrapped();
        _empty.Text = Tr("ui.stable.empty");
        AddChild(_line);
        AddChild(_empty);
        for (int i = 0; i < Rows; i++)
        {
            int slot = i;
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
            Label name = UiTheme.Label(string.Empty);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            var train = new KitButton("StableTrain" + i.ToString(CultureInfo.InvariantCulture), ButtonKind.Primary, "ui.stable.train");
            train.Pressed += () => _host()?.Send(new TrainRiderCommand(_stable, _swordsmen[slot]));
            row.AddChild(name);
            row.AddChild(train);
            AddChild(row);
            _rows.Add((row, name, train));
        }
    }

    /// <summary>Shows the stable <paramref name="stable"/> now; the panel hides for a building that is no finished stable of the player.</summary>
    public void Update(Simulation sim, EntityId stable)
    {
        _stable = stable;
        // Nobody is asked about: only a finished stable of the player answers anything but «not a stable» (or «no riders» in the data).
        string? building = Stables.WhyNot(sim, stable, EntityId.None);
        Visible = building is not (Stables.NotAStable or Stables.NoRiders);
        if (!Visible)
        {
            return;
        }

        Func<string, string> tr = key => Tr(key);
        _line.Text = LadderText.StableLine(tr, sim);
        IReadOnlyList<EntityId> candidates = Stables.Candidates(sim, stable);
        _empty.Visible = candidates.Count == 0;
        _empty.Text = Tr(building == Stables.StableFull ? "ui.stable.full" : "ui.stable.empty");
        for (int i = 0; i < _rows.Count; i++)
        {
            (HBoxContainer row, Label name, KitButton train) = _rows[i];
            row.Visible = i < candidates.Count;
            if (i >= candidates.Count)
            {
                continue;
            }

            _swordsmen[i] = candidates[i];
            name.Text = LadderText.ResidentName(sim, candidates[i]);
            if (Stables.WhyNot(sim, stable, candidates[i]) is { } why)
            {
                train.Disable(tr(LadderText.WhyKey("stable", why)));
            }
            else
            {
                train.Enable();
            }
        }
    }

    private static Label Wrapped()
    {
        Label label = UiTheme.Label(string.Empty, UiTheme.Muted);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return label;
    }
}
