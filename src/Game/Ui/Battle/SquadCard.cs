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
/// The card of the selected regiment in the right zone of the battle HUD (step 4, wave 4.7, UX-23; it took the top half of the old squad
/// panel): its number and role with «18/24» and its stars, its morale as a bar and in words, its order, and the words of the four gestures
/// as the one line that tells how to order it. The order buttons moved to the group panel at the bottom (<see cref="BattleGroupPanel"/>).
/// Hidden without a selected regiment.
/// </summary>
public partial class SquadCard : KitPanel
{
    /// <summary>Node name under the battle HUD.</summary>
    public const string NodeName = "SquadCard";

    private CommandMode? _mode;
    private Label _title = null!;
    private Bar _morale = null!;
    private Label _state = null!;

    /// <summary>A card of the battle HUD.</summary>
    public SquadCard()
        : base(NodeName, PanelKind.Hud)
    {
    }

    /// <summary>The title as shown («1 · мечи 6/8»).</summary>
    public string TitleText => _title.Text;

    /// <summary>The state line as shown («стоит · держит»).</summary>
    public string StateText => _state.Text;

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
        _morale = new Bar("SquadCardMorale") { SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = "ui.squad.morale_tip" };
        column.AddChild(_morale);
        _state = UiTheme.Label(string.Empty, UiTheme.Muted);
        _state.Name = "State";
        column.AddChild(_state);
    }

    /// <summary>Connects the card to the army control whose selection it shows.</summary>
    public void Bind(CommandMode mode) => _mode = mode;

    /// <summary>Shows the first selected regiment (called by the HUD a few times a second); hidden without one, and while an engine's card stands in its place.</summary>
    public void Refresh(CoreSimulation sim, BattleTheatre theatre, bool engineShown)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(theatre);
        IReadOnlyList<SquadRecord> squads = sim.World is { } world && _mode is not null ? BattleOrders.SquadsOf(world, _mode.Selected) : [];
        Visible = squads.Count > 0 && !engineShown;
        if (squads.Count == 0)
        {
            return;
        }

        SquadRecord squad = squads[0];
        string name = string.Format(CultureInfo.InvariantCulture, Tr("ui.command.squad_name"), squad.Number > 0 ? squad.Number : squad.Id);
        string stars = squad.Stars > 0 ? " " + SquadBanner.StarsText(squad.Stars) : string.Empty;
        string more = squads.Count > 1 ? " " + string.Format(CultureInfo.InvariantCulture, Tr("ui.squad.more"), squads.Count - 1) : string.Empty;
        string title = name + stars + " · " + Tr(BattleOrders.RoleKey(squad.Role)) + " " + string.Create(CultureInfo.InvariantCulture, $"{BattleOrders.Alive(sim, squad)}/{squad.StartCount}") + more;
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
        string state = Tr(BattleOrders.MoraleKey(squad.State)) + " · " + Tr(BattleOrders.OrderKey(squad.Order.Kind));
        if (_state.Text != state)
        {
            _state.Text = state;
        }
    }
}
