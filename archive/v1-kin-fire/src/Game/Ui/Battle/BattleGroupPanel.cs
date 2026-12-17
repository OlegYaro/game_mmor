using Core.Battle;
using Core.Combat;
using Game.Battle;
using Game.Gameplay;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Ui.Battle;

/// <summary>
/// The group panel at the bottom of the battle HUD (step 4, wave 4.7, UX-23; the orders of the old squad panel moved here): the orders of the
/// selected regiments as buttons with their keys — «Атака Q», «Держать H», «Отступить X», «Обойти E», «Занять стену T» — the visible hint to
/// the right click and the keys, not the one way; each goes to every regiment of the selection (<see cref="CommandMode.OrderSquads"/>),
/// «Держать» holds the selected fighters as H does. Beside them «Знак!» (A3-24: the regiments that were told to wait for the sign go
/// together), and a second row the HUD fills (the militia, the retreat, the commander). A button that cannot work now says why; the orders are
/// off without a selection.
/// </summary>
public partial class BattleGroupPanel : KitPanel
{
    /// <summary>Node name under the battle HUD.</summary>
    public const string NodeName = "BattleGroup";

    private static readonly string[] _keys = ["Q", "H", "X", "E", "T"];
    private static readonly string[] _labels = ["ui.squad.order_button.attack", "ui.squad.order_button.hold", "ui.squad.order_button.retreat",
        "ui.squad.order_button.flank", "ui.squad.order_button.take_wall"];

    private readonly List<KitButton> _orders = [];
    private CommandMode? _mode;

    /// <summary>A panel of the battle HUD.</summary>
    public BattleGroupPanel()
        : base(NodeName, PanelKind.Hud)
    {
        Build();
    }

    /// <summary>The order buttons in panel order (<see cref="BattleOrders.PanelOrders"/>).</summary>
    public IReadOnlyList<KitButton> Orders => _orders;

    /// <summary>«Знак!»: sends the regiments that waited for the sign; shown while some wait.</summary>
    public KitButton SignButton { get; private set; } = null!;

    /// <summary>The row under the orders the HUD puts its other buttons in.</summary>
    public HBoxContainer Extra { get; private set; } = null!;

    /// <summary>The hint line that says which of the four gestures does what (<c>ui.gesture.line</c>).</summary>
    public Label GestureLine { get; private set; } = null!;

    // Built in the constructor, so the HUD can put its buttons into <see cref="Extra"/> at once.
    private void Build()
    {
        MouseFilter = MouseFilterEnum.Stop;
        var column = new VBoxContainer { Name = "Column", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        AddChild(column);
        var row = new HBoxContainer { Name = "Orders", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        column.AddChild(row);
        for (int i = 0; i < BattleOrders.PanelOrders.Count; i++)
        {
            SquadOrderKind kind = BattleOrders.PanelOrders[i];
            var button = new KitButton("SquadOrder" + _keys[i], ButtonKind.Secondary, _labels[i]);
            button.SetKey(_keys[i]);
            button.Pressed += () => Press(kind);
            _orders.Add(button);
            row.AddChild(button);
        }

        SignButton = new KitButton("BattleSign", ButtonKind.Primary, "ui.sign.button") { TooltipText = "ui.sign.tip", Visible = false };
        SignButton.Pressed += () => _mode?.GiveSign();
        row.AddChild(SignButton);
        Extra = new HBoxContainer { Name = "Extra", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        column.AddChild(Extra);
        GestureLine = UiTheme.Label("ui.gesture.line", UiTheme.Muted);
        GestureLine.Name = "Gestures";
        // The line wraps to the width of the buttons above it: on 1280x720 the panel must not run under the minimap.
        GestureLine.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        GestureLine.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        column.AddChild(GestureLine);
    }

    /// <summary>Connects the panel to the army control whose selection it orders.</summary>
    public void Bind(CommandMode mode) => _mode = mode;

    /// <summary>Enables the orders the selection can take now and says why the others cannot (called by the HUD a few times a second).</summary>
    public void Refresh(CoreSimulation sim, BattleTheatre theatre)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(theatre);
        IReadOnlyList<SquadRecord> squads = sim.World is { } world && _mode is not null ? BattleOrders.SquadsOf(world, _mode.Selected) : [];
        SignButton.Visible = _mode is { AwaitingCount: > 0 };
        for (int i = 0; i < _orders.Count; i++)
        {
            SquadOrderKind kind = BattleOrders.PanelOrders[i];
            if (squads.Count == 0)
            {
                if (_orders[i].Reason != Tr("ui.squad.refused.no_squad"))
                {
                    _orders[i].Disable(Tr("ui.squad.refused.no_squad"));
                }

                continue;
            }

            if (kind == SquadOrderKind.Hold)
            {
                _orders[i].Enable(); // the hold of the selected fighters works whatever their squad does
                continue;
            }

            (_, string? refusal) = BattleOrders.Order(sim, squads[0], kind, theatre);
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
