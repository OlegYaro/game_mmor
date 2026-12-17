using System.Globalization;
using Core.Combat;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Game.Battle;
using Game.Sim;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Ui;

/// <summary>
/// The army of the window «Мир» (key V opens the window; UI v2 wave 5, mockup 06_world; iteration 2 Б9, Б11, Б12; 03_combat_design §4.1,
/// §4.2, §5; step 2 wave 2.6b: no tab of its own): two parts in the window's left column. <see cref="Squads"/>: the squads as banners —
/// number, role, «6/8», the squad's health, morale in words and where it stands. The pane itself under them: the strength by the one
/// formula, the soldiers, their wages a day
/// and who stays home; the campaign — before it «Собрать войско» (the map's dossier opens on the camp to go for) with the militia to take
/// along and its price, at the banner the live count with «Выступить без них», out its phase and «К войску»; the siege engines. Soldiers
/// are hired only on the barracks' card (step 2 wave 2.4a, CUT-17, CUT-33); the pane says so in one line. Everything is read from Core;
/// the buttons send commands.
/// </summary>
public partial class ArmyPane : HubPane
{
    /// <summary>Node name under the parking of the hub's parts.</summary>
    public const string NodeName = "ArmyPane";

    private readonly List<SquadCard> _cards = [];
    private readonly List<string> _squadRows = [];
    private StatusLine _summary = null!;
    private Label _levy = null!;
    private Label _noSquads = null!;
    private VBoxContainer _squadList = null!;
    private Label _squadsTitle = null!;
    private Label _campaign = null!;
    private Label _engines = null!;
    private KitButton _muster = null!;
    private KitButton _march = null!;
    private KitButton _resume = null!;
    private KitButton _callOff = null!;
    private VBoxContainer _militiaRow = null!;
    private Stepper _militia = null!;
    private Label _militiaPrice = null!;

    /// <summary>The player asked for «Собрать войско»: the dossier opens on the card of the settlement (0: no target known yet).</summary>
    public event Action<int>? MusterRequested;

    /// <summary>The player asked to go back to the battle mode of the campaign («К войску»).</summary>
    public event Action? ResumeRequested;

    /// <summary>True while the battle mode of the assault was sent back to the city (the game root sets it): «К войску» shows.</summary>
    public Func<bool>? BattleDismissed { get; set; }

    /// <summary>The squads' column of the window «Мир» (placed by the window, kept up to date by the pane).</summary>
    public VBoxContainer Squads { get; private set; } = null!;

    /// <summary>The villagers to take along as militia (the stepper; 0 without).</summary>
    public int MilitiaWanted => _militia is null ? 0 : (int)_militia.Value;

    /// <summary>The summary line as shown.</summary>
    public string SummaryText => _summary.Text;

    /// <summary>Step 4, wave 4.5: the levy's line as shown (empty without a levy in the data).</summary>
    public string LevyText => _levy.Visible ? _levy.Text : string.Empty;

    /// <summary>The campaign's lines as shown (the muster's count, the phase).</summary>
    public string CampaignLines => _campaign.Text;

    /// <summary>The squads as shown («1 · Мечи | 4/6 | стоит | дома»), in order.</summary>
    public IReadOnlyList<string> SquadRows => _squadRows;

    /// <summary>«Собрать войско».</summary>
    public KitButton MusterButton => _muster;

    /// <summary>«Выступить без них».</summary>
    public KitButton MarchButton => _march;

    /// <summary>The militia's stepper.</summary>
    public Stepper Militia => _militia;

    /// <summary>The lines of the engines section as shown (smoke tests).</summary>
    public string EngineLines => _engines.Text;

    /// <inheritdoc/>
    protected override void Build()
    {
        ThemeTypeVariation = UiTheme.LooseColumn;
        BuildSquads();
        var left = new VBoxContainer { Name = "Campaign", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, ThemeTypeVariation = UiTheme.TightColumn };
        AddChild(left);

        _summary = new StatusLine("ArmySummary", wrap: true);
        left.AddChild(_summary);

        // Step 4, wave 4.5 (A3-22): the levy — the pool, the servicemen, the recruits in training.
        _levy = UiTheme.Label(string.Empty, UiTheme.Muted);
        _levy.Name = "ArmyLevy";
        _levy.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _levy.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _levy.Visible = false;
        left.AddChild(_levy);
        left.AddChild(new KitHeader("ArmyCampaignHead", "ui.army.campaign"));
        _campaign = UiTheme.Label(string.Empty);
        _campaign.Name = "Campaign";
        _campaign.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _campaign.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        left.AddChild(_campaign);
        // The militia: the name and the stepper on one line, its price under them (the pane stands in the narrow left column of «Мир»).
        _militiaRow = new VBoxContainer { Name = "MilitiaRow", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        left.AddChild(_militiaRow);
        var pick = new HBoxContainer { Name = "MilitiaPick", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        _militiaRow.AddChild(pick);
        pick.AddChild(UiTheme.Label("ui.army.militia", UiTheme.Strong));
        _militia = new Stepper("ArmyMilitia", 0, 64, 1) { TooltipText = "ui.army.militia_tip" };
        pick.AddChild(_militia);
        _militiaPrice = UiTheme.Label(string.Empty, UiTheme.Muted);
        _militiaPrice.Name = "MilitiaPrice";
        _militiaPrice.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _militiaPrice.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _militiaPrice.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _militiaRow.AddChild(_militiaPrice);
        var buttons = new HBoxContainer { Name = "CampaignButtons", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        left.AddChild(buttons);
        _muster = new KitButton("ArmyMuster", ButtonKind.Primary, "ui.army.muster") { TooltipText = "ui.army.muster_tip" };
        _muster.Pressed += PressMuster;
        buttons.AddChild(_muster);
        _march = new KitButton("ArmyMarch", ButtonKind.Secondary, "ui.army.march") { TooltipText = "ui.army.march_tip" };
        _march.Pressed += PressMarch;
        buttons.AddChild(_march);
        _callOff = new KitButton("ArmyCallOff", ButtonKind.Ghost, "ui.army.call_off") { TooltipText = "ui.army.call_off_tip" };
        _callOff.Pressed += PressCallOff;
        buttons.AddChild(_callOff);
        _resume = new KitButton("ArmyResume", ButtonKind.Secondary, "ui.army.resume");
        _resume.Pressed += () =>
        {
            ResumeRequested?.Invoke();
            Close();
        };
        buttons.AddChild(_resume);
        left.AddChild(_muster.ReasonLine);

        // Wave 4a: the siege engines the player owns, one line each, and how many of them are set up for battle.
        left.AddChild(new KitHeader("ArmyEnginesHead", "ui.army.engines"));
        _engines = UiTheme.Label(string.Empty);
        _engines.Name = "Engines";
        _engines.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _engines.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        left.AddChild(_engines);
    }

    // The window's left column: «Отряды · N», a banner per squad, where soldiers are hired.
    private void BuildSquads()
    {
        Squads = new VBoxContainer { Name = "Squads", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        _squadsTitle = UiTheme.Label(string.Empty, UiTheme.CapsLabel);
        _squadsTitle.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        Squads.AddChild(_squadsTitle);
        _squadList = new VBoxContainer { Name = "List", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        Squads.AddChild(_squadList);
        _noSquads = UiTheme.Label("ui.army.no_squads", UiTheme.Muted);
        _noSquads.Name = "NoSquads";
        _noSquads.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Squads.AddChild(_noSquads);
        Label hire = UiTheme.Label("ui.army.hire_hint", UiTheme.Muted);
        hire.Name = "HireHint";
        hire.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Squads.AddChild(hire);
    }

    /// <inheritdoc/>
    protected override void Update(SimulationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        CoreSimulation sim = host.Simulation;
        if (sim.World is not { } world)
        {
            return;
        }

        List<EntityId> going = CampaignRules.DefaultFighters(sim);
        long power = going.Sum(f => (long)CampaignEstimate.FighterPower(sim, f, onWalls: false));
        _summary.Set(FoodSupply.Soldiers(sim) > 0 ? StatusKind.Info : StatusKind.Warn, string.Format(CultureInfo.InvariantCulture, Tr("ui.army.summary"),
            FoodSupply.Soldiers(sim), FoodSupply.WagesPerDay(sim), power, CampaignRules.StayHome(sim, going)));
        _levy.Visible = sim.Content.Combat.Levy is not null;
        if (_levy.Visible)
        {
            _levy.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.army.levy"), Core.Army.LevyRules.Pool(sim), Core.Army.LevyRules.PoolMax(sim),
                Core.Army.LevyRules.WeeklyGain(sim).Total, Core.Army.LevyRules.Servicemen(sim), world.Levy.Trainees.Count);
        }

        UpdateSquads(sim, world);
        if (!IsVisibleInTree())
        {
            return;
        }

        UpdateEngines(sim);
        UpdateCampaign(sim, world, going);
    }

    // One banner per squad of the player: number and role, «6/8», its health, morale in words, where it stands.
    private void UpdateSquads(CoreSimulation sim, GameWorld world)
    {
        IReadOnlyList<SquadRecord> squads = BattleOrders.SquadsIn(world, null);
        _squadRows.Clear();
        for (int i = 0; i < squads.Count; i++)
        {
            SquadRecord squad = squads[i];
            int alive = BattleOrders.Alive(sim, squad);
            (long hp, long max) = Health(sim, world, squad);
            string role = Tr(BattleOrders.RoleKey(squad.Role));
            string morale = Tr(BattleOrders.MoraleKey(squad.State));
            string where = Tr(squad.Party != SquadRecord.NoParty ? "ui.army.where.campaign" : IsOnPosts(sim, world, squad) ? "ui.army.where.posts" : "ui.army.where.home");
            string number = squad.Number > 0 ? squad.Number.ToString(CultureInfo.InvariantCulture) + " · " : string.Empty;
            string count = string.Create(CultureInfo.InvariantCulture, $"{alive}/{squad.StartCount}");
            _squadRows.Add(string.Join(" | ", number + role, count, morale, where));
            if (i == _cards.Count)
            {
                var card = new SquadCard(i);
                _cards.Add(card);
                _squadList.AddChild(card.Root);
            }

            _cards[i].Root.Visible = true;
            _cards[i].Show(squad.Number > 0 ? squad.Number : i + 1, alive, max > 0 ? (float)hp / max : 0,
                BuildingText.Format(this, "ui.army.squad.line", role, count, morale, where),
                squad.State switch
                {
                    MoraleState.Routing => UiTheme.BadText,
                    MoraleState.Wavering => UiTheme.WarnText,
                    _ => UiTheme.Muted,
                });
        }

        for (int i = squads.Count; i < _cards.Count; i++)
        {
            _cards[i].Root.Visible = false;
        }

        _noSquads.Visible = squads.Count == 0;
        _squadsTitle.Text = BuildingText.Format(this, "ui.army.squads.title", squads.Count);
    }

    private static bool IsOnPosts(CoreSimulation sim, GameWorld world, SquadRecord squad) => Core.Combat.Squads.OnPosts(sim, world, squad);

    // The squad's health: the hit points of its living members over their most.
    private static (long Hp, long Max) Health(CoreSimulation sim, GameWorld world, SquadRecord squad)
    {
        long hp = 0;
        long max = 0;
        foreach (EntityId member in squad.Members)
        {
            if (world.Combatants.TryGet(member, out Combatant fighter) && fighter.Hp > 0)
            {
                hp += fighter.Hp;
                max += Combatants.MaxHp(sim, member);
            }
        }

        return (hp, max);
    }

    // The engines of the player: name, strength in percent and what each is doing; below them how many are set up for battle.
    private void UpdateEngines(CoreSimulation sim)
    {
        IReadOnlyList<EngineReadout> engines = EngineReadouts.OfPlayer(sim);
        if (engines.Count == 0)
        {
            _engines.Text = Tr("ui.army.engines.none");
            return;
        }

        List<string> lines = [];
        foreach (EngineReadout e in engines)
        {
            int percent = e.ProgressPermille / 10;
            string state = e.State switch
            {
                EngineState.Packed => Tr("ui.engine.state.packed"),
                EngineState.SettingUp => string.Format(CultureInfo.InvariantCulture, Tr("ui.engine.state.setting_up"), percent),
                EngineState.Reloading => string.Format(CultureInfo.InvariantCulture, Tr("ui.engine.state.reloading"), percent),
                _ => Tr(e.Shoots ? "ui.engine.state.ready" : "ui.engine.state.ready_melee"),
            };
            lines.Add(string.Format(CultureInfo.InvariantCulture, Tr("ui.army.engines.row"), Tr("unit." + e.Unit.Id + ".name"), e.Hp * 100 / e.MaxHp, state));
        }

        EngineAssembly assembly = EngineReadouts.AssemblyOf(engines);
        if (assembly.Total > 0)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, Tr("ui.army.engines.assembly"), assembly.Ready, assembly.Total));
        }

        _engines.Text = string.Join("\n", lines);
    }

    // The campaign: «Собрать войско» with the militia before it, the muster's count and «Выступить без них» at the banner, the phase out.
    private void UpdateCampaign(CoreSimulation sim, GameWorld world, List<EntityId> going)
    {
        bool called = CampaignRules.TryGet(world, out PartyRecord party);
        _muster.Visible = !called;
        _militiaRow.Visible = !called;
        _march.Visible = called && party.Phase == CampaignPhase.Muster;
        _callOff.Visible = _march.Visible;
        _resume.Visible = called && BattleDismissed?.Invoke() == true;
        if (!called)
        {
            int target = CampaignTargets.DefaultTarget(sim);
            _campaign.Text = target == 0 ? Tr("ui.army.no_target") : string.Format(CultureInfo.InvariantCulture, Tr("ui.army.target"), TargetName(sim, world, target));
            CampaignMilitia militia = CampaignRules.MilitiaFor(sim, going, MilitiaWanted);
            if (_militia.Value > militia.Room && !_militia.IsEditing)
            {
                _militia.SetValueNoSignal(militia.Room);
                militia = CampaignRules.MilitiaFor(sim, going, MilitiaWanted);
            }

            _militiaPrice.Text = CampaignText.Militia(militia, key => Tr(key));
            string? why = target == 0 ? null : CampaignRules.WhyNot(sim, target, FactionNames.AssaultModes[(int)AssaultMode.Plunder], default);
            if (why is CampaignRules.NoArmy)
            {
                _muster.Disable(Tr("ui.campaign.refused." + why));
            }
            else
            {
                _muster.Enable();
            }

            return;
        }

        string text = StrategicSettlements.TryGet(world, party.Target, out SettlementRecord camp)
            ? string.Format(CultureInfo.InvariantCulture, Tr("ui.army.target"), TargetName(sim, world, party.Target)) + "\n"
                + CampaignText.Out(sim, world, party, camp, key => Tr(key))
                + (party.Plan is null ? string.Empty // step 4, wave 4.15 (A3-04): the stages
                    : "\n" + Tr("ui.stage.title") + ": " + CampaignText.StageStrip(sim, party.Target, party.Plan, key => Tr(key)))
            : string.Empty;
        if (CampaignRules.MusterOf(sim) is { } muster)
        {
            text += "\n" + CampaignText.Muster(sim, muster, e => NameOf(sim, world, e), key => Tr(key));
            if (CampaignRules.WhyNotOrder(sim, CampaignRules.MarchOrder, -1) is { } refused)
            {
                _march.Disable(Tr("ui.campaign.refused." + refused));
            }
            else
            {
                _march.Enable();
            }
        }

        _campaign.Text = text;
    }

    /// <summary>«Собрать войско»: the dossier opens on the card of the camp to go for (the campaign musters from its «Выступить»).</summary>
    public void PressMuster()
    {
        if (Host is not { IsRunning: true } host)
        {
            return;
        }

        MusterRequested?.Invoke(CampaignTargets.DefaultTarget(host.Simulation));
    }

    /// <summary>«Выступить без них»: the muster sets out now with those at the banner.</summary>
    public void PressMarch()
    {
        if (Host is { IsRunning: true } host && CampaignRules.WhyNotOrder(host.Simulation, CampaignRules.MarchOrder, -1) is null)
        {
            host.Send(new CampaignOrderCommand(CampaignRules.MarchOrder));
        }
    }

    /// <summary>«Распустить сбор»: the horn calls the muster off (the fighters go back, nothing was taken yet).</summary>
    public void PressCallOff()
    {
        if (Host is { IsRunning: true } host && CampaignRules.WhyNotOrder(host.Simulation, CampaignRules.WithdrawOrder, -1) is null)
        {
            host.Send(new CampaignOrderCommand(CampaignRules.WithdrawOrder));
        }
    }

    private string TargetName(CoreSimulation sim, GameWorld world, int settlement) =>
        StrategicSettlements.TryGet(world, settlement, out SettlementRecord s) ? Tr("faction." + FactionIds.NameOf(sim.Content, s.Faction) + ".name") : "?";

    // A resident's name from the list residents draw it from; a fighter that is no resident by its unit.
    private string NameOf(CoreSimulation sim, GameWorld world, EntityId entity)
    {
        if (world.Residents.TryGet(entity, out Resident resident))
        {
            foreach (NameListDef list in sim.Content.Names)
            {
                if (string.Equals(list.Id, "human_names", StringComparison.Ordinal) && (uint)resident.Name < (uint)list.Names.Count)
                {
                    return list.Names[resident.Name];
                }
            }
        }

        return world.Combatants.TryGet(entity, out Combatant c) ? Tr("unit." + sim.Content.Get(c.Unit).Id + ".name") : "?";
    }

    // One squad of the column: its banner (made again when its number, size or health changes) and its line under it.
    private sealed class SquadCard
    {
        private readonly Label _line;
        private SquadBanner? _banner;
        private (int Number, int Size, int Health) _shown = (-1, -1, -1);

        internal SquadCard(int index)
        {
            Root = new KitPanel("SquadCard" + index.ToString(CultureInfo.InvariantCulture), PanelKind.Inset) { MouseFilter = MouseFilterEnum.Ignore };
            Column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
            _line = UiTheme.Label(string.Empty, UiTheme.Muted);
            _line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _line.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            Column.AddChild(_line);
            Root.AddChild(Column);
        }

        internal KitPanel Root { get; }

        private VBoxContainer Column { get; }

        internal void Show(int number, int size, float health, string line, string variation)
        {
            int percent = (int)(health * 100);
            if (_shown != (number, size, percent))
            {
                _shown = (number, size, percent);
                _banner?.QueueFree();
                _banner = new SquadBanner(number, size, SquadPresence.None, health) { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                Column.AddChild(_banner);
                Column.MoveChild(_banner, 0);
            }

            _line.Text = line;
            _line.ThemeTypeVariation = variation;
        }
    }
}
