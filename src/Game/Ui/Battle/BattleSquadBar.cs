using System.Globalization;
using Core.Battle;
using Core.Combat;
using Core.Sim;
using Game.Battle;
using Game.Gameplay;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Ui.Battle;

/// <summary>
/// The squads strip at the bottom of the battle mode (iteration 2, Б22 part 2, 04_ui_design §B13 «Полоса отрядов», 03_combat_design §2.6,
/// §17.6), in place of the city's badges by the minimap: one card per squad of the player in the shown theatre — its number and role with
/// «6/8» on the card's button, its morale as a bar (green standing, amber wavering, red fleeing), the state and the order in words. A click
/// selects the squad (twice quickly: the camera goes to it, <see cref="CommandMode.PressGroup"/>); the card of a selected squad stays pressed.
/// It only shows Core's squads and calls the army control.
/// </summary>
public partial class BattleSquadBar : KitPanel
{
    /// <summary>Node name under the battle HUD.</summary>
    public const string NodeName = "BattleSquads";

    private readonly Dictionary<int, Card> _cards = [];
    private HBoxContainer _row = null!;
    private CommandMode? _mode;

    /// <summary>A strip of the battle HUD.</summary>
    public BattleSquadBar()
        : base(NodeName, PanelKind.Hud)
    {
    }

    /// <summary>The squads shown, by id in strip order (smoke tests).</summary>
    public IReadOnlyList<int> Shown { get; private set; } = [];

    /// <summary>The card's line of squad <paramref name="id"/> as shown («1 · мечи 6/8»), or empty.</summary>
    public string TitleOf(int id) => _cards.TryGetValue(id, out Card? card) ? card.Button.Text : string.Empty;

    /// <summary>The state line of squad <paramref name="id"/> as shown («стоит · держит»), or empty.</summary>
    public string StateOf(int id) => _cards.TryGetValue(id, out Card? card) ? card.State.Text : string.Empty;

    public override void _Ready()
    {
        Name = NodeName;
        MouseFilter = MouseFilterEnum.Stop;
        _row = new HBoxContainer { Name = "Row", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        AddChild(_row);
    }

    /// <summary>Connects the strip to the army control whose selection it shows and changes.</summary>
    public void Bind(CommandMode mode) => _mode = mode;

    /// <summary>Shows the squads of <paramref name="theatre"/> now (called by the HUD a few times a second).</summary>
    public void Refresh(CoreSimulation sim, BattleTheatre theatre)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(theatre);
        if (sim.World is not { } world)
        {
            return;
        }

        IReadOnlyList<SquadRecord> squads = BattleOrders.SquadsIn(world, theatre);
        int[] ids = [.. squads.Select(s => s.Id)];
        if (!ids.SequenceEqual(Shown))
        {
            Rebuild(ids);
        }

        IReadOnlyList<Core.Entities.EntityId> selected = _mode?.Selected ?? [];
        foreach (SquadRecord squad in squads)
        {
            Card card = _cards[squad.Id];
            int alive = BattleOrders.Alive(sim, squad);
            string number = squad.Number > 0 ? squad.Number.ToString(CultureInfo.InvariantCulture) + " · " : string.Empty;
            Put(card.Button, number + Tr(BattleOrders.RoleKey(squad.Role)) + " " + string.Create(CultureInfo.InvariantCulture, $"{alive}/{squad.StartCount}"));
            card.Morale.Kind = squad.State switch
            {
                MoraleState.Routing => BarKind.Bad,
                MoraleState.Wavering => BarKind.Warn,
                _ => BarKind.Good,
            };
            card.Morale.Set(squad.Morale, Core.Content.MoraleDef.Max);
            string state = Tr(BattleOrders.MoraleKey(squad.State)) + " · " + Tr(BattleOrders.OrderKey(squad.Order.Kind));
            if (squad.Role == SquadType.Engine && EngineReadouts.Among(sim, squad.Members).Where(e => e.Hp > 0).ToList() is { Count: > 0 } engines)
            {
                // Wave 4a: an engine's card names the engine and shows how far its set-up or reload has come in place of the morale.
                EngineReadout first = engines[0];
                Put(card.Button, number + Tr("unit." + first.Unit.Id + ".name") + " " + string.Create(CultureInfo.InvariantCulture, $"{engines.Count}/{squad.StartCount}"));
                int percent = first.ProgressPermille / 10;
                state = first.State switch
                {
                    EngineState.Packed => Tr("ui.engine.state.packed"),
                    EngineState.SettingUp => string.Format(CultureInfo.InvariantCulture, Tr("ui.engine.state.setting_up"), percent),
                    EngineState.Reloading => string.Format(CultureInfo.InvariantCulture, Tr("ui.engine.state.reloading"), percent),
                    _ => Tr(first.Shoots ? "ui.engine.state.ready" : "ui.engine.state.ready_melee"),
                } + " · " + Tr(BattleOrders.OrderKey(squad.Order.Kind));
                card.Morale.Kind = first.State == EngineState.Ready ? BarKind.Good : BarKind.Warn;
                card.Morale.Set(first.ProgressPermille, 1000);
            }

            if (card.State.Text != state)
            {
                card.State.Text = state;
            }

            card.Button.SetPressedNoSignal(squad.Members.Any(selected.Contains));
        }
    }

    // The cards anew for the squads `ids` (a squad formed, broke up or left the theatre).
    private void Rebuild(int[] ids)
    {
        foreach (Card card in _cards.Values)
        {
            card.Box.QueueFree();
        }

        _cards.Clear();
        foreach (int id in ids)
        {
            var box = new VBoxContainer { Name = "Squad" + id.ToString(CultureInfo.InvariantCulture), MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
            var button = new KitButton("SquadCard" + id.ToString(CultureInfo.InvariantCulture), ButtonKind.Secondary) { ToggleMode = true, TooltipText = "ui.squad.card_tip" };
            int squad = id;
            button.Pressed += () => Press(squad);
            var morale = new Bar("SquadMorale" + id.ToString(CultureInfo.InvariantCulture)) { SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = "ui.squad.morale_tip" };
            Label state = UiTheme.Label(string.Empty, UiTheme.Muted);
            state.Name = "State";
            box.AddChild(button);
            box.AddChild(morale);
            box.AddChild(state);
            _row.AddChild(box);
            _cards[id] = new Card(box, button, morale, state);
        }

        Shown = ids;
    }

    /// <summary>A click on the card of squad <paramref name="id"/>: the squad becomes the selection (twice quickly: the camera goes there).</summary>
    public void Press(int id)
    {
        if (_mode?.Simulation?.World is not { } world || !Core.Combat.Squads.TryGetById(world, id, out SquadRecord squad))
        {
            return;
        }

        if (squad.Number > 0)
        {
            _mode.PressGroup(squad.Number);
        }
        else
        {
            _mode.SetSelection(squad.Members, add: false);
        }
    }

    private static void Put(Button button, string text)
    {
        if (button.Text != text)
        {
            button.Text = text;
        }
    }

    private sealed record Card(VBoxContainer Box, KitButton Button, Bar Morale, Label State);
}
