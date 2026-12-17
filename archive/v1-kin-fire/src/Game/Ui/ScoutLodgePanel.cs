using System.Globalization;
using Core.Buildings;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The scout lodge (wave 4b-4, 05_progression §3.2, ADR 0037): in the inspector of a finished lodge of the player how many scouts are out
/// of how many it may send, the scouts on the road (who, to which camp, where he is and the hours left), and the known camps nearest first,
/// each with «Разведать». The refusal is Core's (<see cref="Scouting.WhyNot"/>) and shows before the press as the button's reason; the button
/// sends <see cref="ScoutCommand"/>. The panel decides nothing.
/// </summary>
public partial class ScoutLodgePanel : VBoxContainer
{
    /// <summary>Node name under the inspector.</summary>
    public const string NodeName = "ScoutLodgePanel";

    /// <summary>How many camps the list shows (the nearest ones).</summary>
    public const int CampRows = 4;

    private Func<SimulationHost?> _host = () => null;
    private EntityId _lodge;
    private Label _out = null!;
    private Label _trips = null!;
    private Label _empty = null!;
    private readonly List<(HBoxContainer Row, Label Name, KitButton Scout)> _rows = [];
    private readonly int[] _camps = new int[CampRows];

    /// <summary>The «Разведать» buttons of the camp rows (hidden rows included), nearest camp first.</summary>
    public IReadOnlyList<KitButton> ScoutButtons => _rows.Select(r => r.Scout).ToArray();

    /// <summary>Every line of the panel as shown (smoke tests and shots read it).</summary>
    public string Text => string.Join("\n", new[] { _out.Text, _trips.Text, _empty.Visible ? _empty.Text : string.Empty }
        .Concat(_rows.Where(r => r.Row.Visible).Select(r => r.Name.Text + " " + r.Scout.Reason)));

    /// <summary>Connects the panel to the host the commands go to.</summary>
    public void Bind(Func<SimulationHost?> host) => _host = host;

    public override void _Ready()
    {
        Name = NodeName;
        MouseFilter = MouseFilterEnum.Ignore;
        ThemeTypeVariation = UiTheme.TightColumn;
        Visible = false;
        AddChild(new HSeparator());
        AddChild(UiTheme.Label("ui.scout.title", UiTheme.Muted));
        _out = Wrapped();
        _trips = Wrapped();
        _empty = Wrapped();
        _empty.Text = Tr("ui.scout.empty");
        AddChild(_out);
        AddChild(_trips);
        AddChild(_empty);
        for (int i = 0; i < CampRows; i++)
        {
            int slot = i;
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
            Label name = UiTheme.Label(string.Empty);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            var scout = new KitButton("ScoutCamp" + i.ToString(CultureInfo.InvariantCulture), ButtonKind.Secondary, "ui.scout.go");
            scout.Pressed += () => _host()?.Send(new ScoutCommand(_lodge, _camps[slot]));
            row.AddChild(name);
            row.AddChild(scout);
            AddChild(row);
            _rows.Add((row, name, scout));
        }
    }

    /// <summary>Shows the lodge <paramref name="lodge"/> now; the panel hides when the data have no scouting.</summary>
    public void Update(Simulation sim, EntityId lodge)
    {
        _lodge = lodge;
        Visible = sim.Content.Campaign.Scouting is not null;
        if (!Visible || sim.World is not { } world)
        {
            return;
        }

        Func<string, string> tr = key => Tr(key);
        _out.Text = LadderText.ScoutsLine(tr, sim, lodge);
        IReadOnlyList<ScoutTrip> trips = LadderText.TripsOf(sim, lodge);
        _trips.Visible = trips.Count > 0;
        _trips.Text = string.Join('\n', trips.Select(t => LadderText.TripLine(tr, sim, t, LadderText.ResidentName(sim, t.Scout))));
        IReadOnlyList<SettlementRecord> camps = LadderText.KnownCamps(sim, lodge);
        _empty.Visible = camps.Count == 0;
        Building b = world.Buildings.Get(lodge);
        for (int i = 0; i < _rows.Count; i++)
        {
            (HBoxContainer row, Label name, KitButton scout) = _rows[i];
            row.Visible = i < camps.Count;
            if (i >= camps.Count)
            {
                continue;
            }

            SettlementRecord camp = camps[i];
            _camps[i] = camp.Id;
            int distance = Math.Max(Math.Abs(camp.X - b.X), Math.Abs(camp.Y - b.Y));
            name.Text = string.Format(CultureInfo.InvariantCulture, tr("ui.scout.camp"), tr("faction." + FactionIds.NameOf(sim.Content, camp.Faction) + ".name"), distance);
            if (Scouting.WhyNot(sim, lodge, camp.Id) is { } why)
            {
                scout.Disable(tr(LadderText.WhyKey("scout", why)));
            }
            else
            {
                scout.Enable();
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
