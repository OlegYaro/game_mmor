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
/// <remarks>
/// Step 4 wave 4.6 (A3-25, A3-28): before the cards stand four wing banners (left, center, right, reserve) with how many regiments each has;
/// a click selects the whole wing (an order then goes to the wing, each regiment keeping its place), a second click within
/// <see cref="CommandMode.DoubleTapMs"/> opens it (the strip shows that wing's regiments only) or closes it again. A card reads «Полк N ★★ ·
/// мечи 18/24».
/// </remarks>
public partial class BattleSquadBar : KitPanel
{
    /// <summary>Node name under the battle HUD.</summary>
    public const string NodeName = "BattleSquads";

    private readonly Dictionary<int, Card> _cards = [];
    private readonly Dictionary<WingKind, KitButton> _wings = [];
    private VBoxContainer _row = null!;
    private GridContainer _banners = null!;
    private CommandMode? _mode;
    private WingKind _lastWing = WingKind.None;
    private ulong _lastWingMs;

    /// <summary>The wing whose regiments alone the strip shows (a double click on its banner), or <see cref="WingKind.None"/> for all.</summary>
    public WingKind OpenWing { get; private set; } = WingKind.None;

    /// <summary>The wing banner's line as shown («Левое крыло · 3»), or empty.</summary>
    public string WingTitleOf(WingKind wing) => _wings.TryGetValue(wing, out KitButton? button) ? button.Text : string.Empty;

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
        // The wing banners stand on a row of their own over the cards: beside them they pushed five cards into the minimap.
        // Wave 4.7 (UX-23): the regiments' zone is the left column of the HUD — the banners in two columns, the cards one under another.
        var line = new VBoxContainer { Name = "Line", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        line.CustomMinimumSize = new Vector2(Tok.CardWidth, 0);
        _banners = new GridContainer { Name = "Wings", Columns = 2, MouseFilter = MouseFilterEnum.Ignore };
        foreach (WingKind wing in BattleOrders.BannerWings)
        {
            var banner = new KitButton("Wing" + CombatNames.Wings[(int)wing], ButtonKind.Secondary) { ToggleMode = true, TooltipText = "ui.wing.banner_tip", SizeFlagsHorizontal = SizeFlags.ExpandFill };
            WingKind which = wing;
            banner.Pressed += () => PressWing(which);
            _banners.AddChild(banner);
            _wings[wing] = banner;
        }

        _row = new VBoxContainer { Name = "Row", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        line.AddChild(_banners);
        line.AddChild(_row);
        AddChild(line);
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

        IReadOnlyList<SquadRecord> all = BattleOrders.SquadsIn(world, theatre);
        IReadOnlyList<Core.Entities.EntityId> selected = _mode?.Selected ?? [];
        RefreshWings(all, selected);
        IReadOnlyList<SquadRecord> squads = OpenWing == WingKind.None ? all : [.. all.Where(s => s.Wing == OpenWing)];
        int[] ids = [.. squads.Select(s => s.Id)];
        if (!ids.SequenceEqual(Shown))
        {
            Rebuild(ids);
        }

        foreach (SquadRecord squad in squads)
        {
            Card card = _cards[squad.Id];
            int alive = BattleOrders.Alive(sim, squad);
            // Step 4 wave 4.6: «Полк N ★★ · мечи 18/24» (N: its hotkey, or its id without one).
            string name = string.Format(CultureInfo.InvariantCulture, Tr("ui.command.squad_name"), squad.Number > 0 ? squad.Number : squad.Id);
            string stars = squad.Stars > 0 ? " " + SquadBanner.StarsText(squad.Stars) : string.Empty;
            string number = name + stars + " · ";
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
            var button = new KitButton("SquadCard" + id.ToString(CultureInfo.InvariantCulture), ButtonKind.Secondary) { ToggleMode = true, TooltipText = "ui.squad.card_tip", SizeFlagsHorizontal = SizeFlags.ExpandFill };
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

    // The wing banners: «Левое крыло · 3» with the regiments of each, pressed while the whole wing is the selection, hidden without any
    // regiment on a wing (an army not deployed yet); an open wing that emptied closes.
    private void RefreshWings(IReadOnlyList<SquadRecord> all, IReadOnlyList<Core.Entities.EntityId> selected)
    {
        bool any = false;
        foreach (WingKind wing in BattleOrders.BannerWings)
        {
            SquadRecord[] of = [.. all.Where(s => s.Wing == wing)];
            any |= of.Length > 0;
            KitButton banner = _wings[wing];
            string open = OpenWing == wing ? "▾ " : string.Empty;
            Put(banner, open + Tr(BattleOrders.WingKey(wing)) + " · " + of.Length.ToString(CultureInfo.InvariantCulture));
            banner.Disabled = of.Length == 0;
            banner.SetPressedNoSignal(of.Length > 0 && of.All(s => s.Members.All(selected.Contains)));
            if (OpenWing == wing && of.Length == 0)
            {
                OpenWing = WingKind.None;
            }
        }

        _banners.Visible = any;
    }

    /// <summary>
    /// A click on the banner of <paramref name="wing"/>: its regiments become the selection; a second click on it within
    /// <see cref="CommandMode.DoubleTapMs"/> opens the wing (the strip shows its regiments alone) or closes it.
    /// </summary>
    public void PressWing(WingKind wing)
    {
        if (_mode?.Simulation?.World is not { } world)
        {
            return;
        }

        ulong now = Time.GetTicksMsec();
        bool twice = _lastWing == wing && now - _lastWingMs <= (ulong)CommandMode.DoubleTapMs;
        (_lastWing, _lastWingMs) = (wing, now);
        if (twice)
        {
            OpenWing = OpenWing == wing ? WingKind.None : wing;
            _lastWing = WingKind.None;
        }

        IReadOnlyList<SquadRecord> of = BattleOrders.SquadsIn(world, _mode.Theatre?.Invoke()).Where(s => s.Wing == wing).ToList();
        if (of.Count > 0)
        {
            _mode.SetSelection([.. of.SelectMany(s => s.Members)], add: false);
        }
    }

    /// <summary>Opens <paramref name="wing"/> at once (smoke tests and the screenshots), or closes it with <see cref="WingKind.None"/>.</summary>
    public void Open(WingKind wing) => OpenWing = wing;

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
