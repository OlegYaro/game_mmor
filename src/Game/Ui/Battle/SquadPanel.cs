using System.Globalization;
using Core.Battle;
using Core.Combat;
using Game.Battle;
using Game.Gameplay;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Ui.Battle;

/// <summary>
/// The panel of the selected squad in the battle mode (iteration 2, Б22 part 2, 04_ui_design §B13 «Выбранное», 03_combat_design §3.3,
/// §17.6): the first squad of the selection — its number, role and «6/8», its morale as a bar and in words, its order — and the orders as
/// buttons with their keys: «Атака Q», «Держать H», «Отступить X», «Обойти E», «Занять стену T». They are the visible hint to the keys and
/// the right click (OD-D34), not the one way; each goes to every squad of the selection (<see cref="CommandMode.OrderSquads"/>), «Держать»
/// holds the selected fighters as the key H does. A button that cannot work now says why. Hidden without a selected squad.
/// </summary>
public partial class SquadPanel : KitPanel
{
    /// <summary>Node name under the battle HUD.</summary>
    public const string NodeName = "SquadPanel";

    private static readonly string[] _keys = ["Q", "H", "X", "E", "T"];
    private static readonly string[] _labels = ["ui.squad.order_button.attack", "ui.squad.order_button.hold", "ui.squad.order_button.retreat",
        "ui.squad.order_button.flank", "ui.squad.order_button.take_wall"];

    private readonly List<KitButton> _orders = [];
    private CommandMode? _mode;
    private Label _title = null!;
    private Bar _morale = null!;
    private Label _state = null!;

    /// <summary>A panel of the battle HUD.</summary>
    public SquadPanel()
        : base(NodeName, PanelKind.Hud)
    {
    }

    /// <summary>The title as shown («1 · мечи 6/8»).</summary>
    public string TitleText => _title.Text;

    /// <summary>The order buttons in panel order (<see cref="BattleOrders.PanelOrders"/>).</summary>
    public IReadOnlyList<KitButton> Orders => _orders;

    public override void _Ready()
    {
        Name = NodeName;
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        var column = new VBoxContainer { Name = "Column", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        AddChild(column);
        column.AddChild(UiTheme.Label("ui.squad.chosen", UiTheme.Muted));
        _title = UiTheme.Label(string.Empty, UiTheme.Strong);
        _title.Name = "Title";
        column.AddChild(_title);
        _morale = new Bar("SquadPanelMorale") { SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = "ui.squad.morale_tip" };
        column.AddChild(_morale);
        _state = UiTheme.Label(string.Empty, UiTheme.Muted);
        _state.Name = "State";
        column.AddChild(_state);
        var grid = new GridContainer { Name = "Orders", Columns = 2, MouseFilter = MouseFilterEnum.Ignore };
        column.AddChild(grid);
        for (int i = 0; i < BattleOrders.PanelOrders.Count; i++)
        {
            SquadOrderKind kind = BattleOrders.PanelOrders[i];
            var button = new KitButton("SquadOrder" + _keys[i], ButtonKind.Secondary, _labels[i]) { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            button.SetKey(_keys[i]);
            button.Pressed += () => Press(kind);
            _orders.Add(button);
            grid.AddChild(button);
        }
    }

    /// <summary>Connects the panel to the army control whose selection it shows and orders.</summary>
    public void Bind(CommandMode mode) => _mode = mode;

    /// <summary>Shows the first selected squad (called by the HUD a few times a second); hidden without one.</summary>
    public void Refresh(CoreSimulation sim, BattleTheatre theatre)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(theatre);
        IReadOnlyList<SquadRecord> squads = sim.World is { } world && _mode is not null ? BattleOrders.SquadsOf(world, _mode.Selected) : [];
        Visible = squads.Count > 0;
        if (!Visible)
        {
            return;
        }

        SquadRecord squad = squads[0];
        string number = squad.Number > 0 ? squad.Number.ToString(CultureInfo.InvariantCulture) + " · " : string.Empty;
        string more = squads.Count > 1 ? " " + string.Format(CultureInfo.InvariantCulture, Tr("ui.squad.more"), squads.Count - 1) : string.Empty;
        string title = number + Tr(BattleOrders.RoleKey(squad.Role)) + " " + string.Create(CultureInfo.InvariantCulture, $"{BattleOrders.Alive(sim, squad)}/{squad.StartCount}") + more;
        if (_title.Text != title)
        {
            _title.Text = title;
        }

        _morale.Kind = squad.State switch
        {
            MoraleState.Routing => BarKind.Bad,
            MoraleState.Wavering => BarKind.Warn,
            _ => BarKind.Good,
        };
        _morale.Set(squad.Morale, Core.Content.MoraleDef.Max);
        _state.Text = Tr(BattleOrders.MoraleKey(squad.State)) + " · " + Tr(BattleOrders.OrderKey(squad.Order.Kind));
        for (int i = 0; i < _orders.Count; i++)
        {
            SquadOrderKind kind = BattleOrders.PanelOrders[i];
            if (kind == SquadOrderKind.Hold)
            {
                _orders[i].Enable(); // the hold of the selected fighters works whatever their squad does
                continue;
            }

            (_, string? refusal) = BattleOrders.Order(sim, squad, kind, theatre);
            if (refusal is null)
            {
                _orders[i].Enable();
            }
            else if (_orders[i].Reason != Tr("ui.squad.refused." + refusal))
            {
                _orders[i].Disable(Tr("ui.squad.refused." + refusal));
            }
        }
    }

    /// <summary>Presses the order button of <paramref name="kind"/> (smoke tests): «Держать» holds the selection, the others go to its squads.</summary>
    public void Press(SquadOrderKind kind)
    {
        if (_mode is null)
        {
            return;
        }

        if (kind == SquadOrderKind.Hold)
        {
            _mode.Hold();
        }
        else
        {
            _mode.OrderSquads(kind, queue: false);
        }
    }
}
