using System.Globalization;
using Core.Buildings;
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
/// The window «Войско» (iteration 2, Б9, Б11, Б12; 03_combat_design §4.1, §4.2, §5; 04_ui_design §B6 п. 1, п. 4; key V): the player's army
/// in one place. On top the strength by the one formula, the soldiers, their wages a day and who stays home. The squads as rows — number and
/// role, «6/8», morale in words, where they stand (at home, on posts, out on the campaign). The campaign: before it «Собрать войско» (Primary:
/// the world map opens on the card of the camp to go for — the last raid's while it can be answered, else the nearest) with the militia to take
/// along and its price («+4 ополченца: −4 работника, ≈ −180 зол.»); at the banner the live count «Собрано 5 из 6, ждём «Имя» — 12 с» with
/// «Выступить без них»; out — its phase, and «К войску» when the battle mode was sent back to the city at the approaches. «Набрать отряд»:
/// the role, the residents the window proposes (free soldiers first, then idle residents), any of them swapped for the next candidate, and one
/// confirmation «назад нельзя» for all (06_plan Б12, Р1). Everything is read from Core; the buttons send commands.
/// </summary>
public partial class ArmyWindow : KitWindow
{
    /// <summary>Node name under the interface root.</summary>
    public const string NodeName = "ArmyWindow";

    private readonly List<ListRow> _rows = [];
    private KitColumn[] _columns = [];
    private readonly List<EntityId> _recruits = [];
    private StatusLine _summary = null!;
    private Label _noSquads = null!;
    private VBoxContainer _squads = null!;
    private Label _campaign = null!;
    private Label _engines = null!;
    private KitButton _muster = null!;
    private KitButton _march = null!;
    private KitButton _resume = null!;
    private KitButton _callOff = null!;
    private HBoxContainer _militiaRow = null!;
    private Stepper _militia = null!;
    private Label _militiaPrice = null!;
    private Segmented _roles = null!;
    private VBoxContainer _recruitList = null!;
    private KitButton _hire = null!;
    private EntityId _barracks = EntityId.None;
    private IReadOnlyList<string> _professions = [];
    private string _recruitKey = string.Empty;

    /// <summary>The player asked for «Собрать войско»: the map opens on the card of the settlement (0: no target known yet).</summary>
    public event Action<int>? MusterRequested;

    /// <summary>The player asked to go back to the battle mode of the campaign («К войску»).</summary>
    public event Action? ResumeRequested;

    /// <summary>True while the battle mode of the assault was sent back to the city (the game root sets it): «К войску» shows.</summary>
    public Func<bool>? BattleDismissed { get; set; }

    /// <summary>The villagers to take along as militia (the stepper; 0 without).</summary>
    public int MilitiaWanted => _militia is null ? 0 : (int)_militia.Value;

    /// <summary>The summary line as shown.</summary>
    public string SummaryText => _summary.Text;

    /// <summary>The campaign's lines as shown (the muster's count, the phase).</summary>
    public string CampaignLines => _campaign.Text;

    /// <summary>The squads' rows as shown (their cells joined), in order.</summary>
    public IReadOnlyList<string> SquadRows => [.. _rows.Where(r => r.Visible).Select(r => string.Join(" | ", Enumerable.Range(0, _columns.Length).Select(r.CellText)))];

    /// <summary>The residents the window proposes for the squad, in order.</summary>
    public IReadOnlyList<EntityId> Recruits => _recruits;

    /// <summary>«Собрать войско».</summary>
    public KitButton MusterButton => _muster;

    /// <summary>«Выступить без них».</summary>
    public KitButton MarchButton => _march;

    /// <summary>«Нанять N».</summary>
    public KitButton HireButton => _hire;

    /// <summary>The militia's stepper.</summary>
    public Stepper Militia => _militia;

    /// <summary>The last question asked («назад нельзя»); smoke tests answer it.</summary>
    public ConfirmationDialog? LastQuestion { get; private set; }

    /// <inheritdoc/>
    protected override WindowClass Class => WindowClass.M;

    /// <inheritdoc/>
    protected override Key ToggleKey => Key.V;

    /// <inheritdoc/>
    protected override string TitleKey => "ui.army.title";

    /// <inheritdoc/>
    protected override Texture2D? HeadIcon => WorkshopUi.WindowIcon("hero");

    /// <inheritdoc/>
    protected override string? HelpKey => "ui.army.help";

    /// <inheritdoc/>
    protected override void BuildBody(VBoxContainer body, HBoxContainer footer)
    {
        ArgumentNullException.ThrowIfNull(body);
        body.ThemeTypeVariation = UiTheme.LooseColumn;
        _columns =
        [
            new("ui.army.col.squad", Tok.CardWidth / 2, Expand: true), new("ui.army.col.count", Tok.IconXl * 2), new("ui.army.col.morale", Tok.CardWidth / 2),
            new("ui.army.col.where", Tok.CardWidth / 2, Expand: true),
        ];
        _summary = new StatusLine("ArmySummary", wrap: true);
        body.AddChild(_summary);

        body.AddChild(new KitHeader("ArmySquadsHead", "ui.army.squads"));
        _squads = new VBoxContainer { Name = "Squads", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        body.AddChild(_squads);
        _noSquads = UiTheme.Label("ui.army.no_squads", UiTheme.Muted);
        _noSquads.Name = "NoSquads";
        _noSquads.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddChild(_noSquads);

        // Wave 4a: the siege engines the player owns, one line each, and how many of them are set up for battle.
        body.AddChild(new KitHeader("ArmyEnginesHead", "ui.army.engines"));
        _engines = UiTheme.Label(string.Empty);
        _engines.Name = "Engines";
        _engines.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _engines.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        body.AddChild(_engines);

        body.AddChild(new KitHeader("ArmyCampaignHead", "ui.army.campaign"));
        _campaign = UiTheme.Label(string.Empty);
        _campaign.Name = "Campaign";
        _campaign.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _campaign.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        body.AddChild(_campaign);
        _militiaRow = new HBoxContainer { Name = "MilitiaRow", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        body.AddChild(_militiaRow);
        _militiaRow.AddChild(UiTheme.Label("ui.army.militia", UiTheme.Strong));
        _militia = new Stepper("ArmyMilitia", 0, 64, 1) { TooltipText = "ui.army.militia_tip" };
        _militiaRow.AddChild(_militia);
        _militiaPrice = UiTheme.Label(string.Empty, UiTheme.Muted);
        _militiaPrice.Name = "MilitiaPrice";
        _militiaPrice.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _militiaPrice.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _militiaPrice.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _militiaRow.AddChild(_militiaPrice);
        var buttons = new HBoxContainer { Name = "CampaignButtons", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        body.AddChild(buttons);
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
        body.AddChild(_muster.ReasonLine);

        body.AddChild(new KitHeader("ArmyRecruitHead", "ui.army.recruit"));
        _roles = new Segmented("ArmyRoles", []);
        body.AddChild(_roles);
        _recruitList = new VBoxContainer { Name = "Recruits", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        body.AddChild(_recruitList);
        _hire = new KitButton("ArmyHire", ButtonKind.Primary, "ui.army.hire");
        _hire.Pressed += PressHire;
        footer.AddChild(_hire);
        body.AddChild(_hire.ReasonLine);
        Opened += () => _recruitKey = string.Empty;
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
        UpdateSquads(sim, world);
        UpdateEngines(sim);
        UpdateCampaign(sim, world, going);
        UpdateRecruit(sim, world);
    }

    // One row per squad of the player: number and role, «6/8», morale in words, where it stands.
    private void UpdateSquads(CoreSimulation sim, GameWorld world)
    {
        IReadOnlyList<SquadRecord> squads = BattleOrders.SquadsIn(world, null);
        for (int i = 0; i < squads.Count; i++)
        {
            if (i == _rows.Count)
            {
                var row = new ListRow("ArmySquad" + i.ToString(CultureInfo.InvariantCulture), _columns);
                _rows.Add(row);
                _squads.AddChild(row);
            }

            SquadRecord squad = squads[i];
            ListRow shown = _rows[i];
            shown.Visible = true;
            string number = squad.Number > 0 ? squad.Number.ToString(CultureInfo.InvariantCulture) + " · " : string.Empty;
            shown.SetCell(0, number + Tr(BattleOrders.RoleKey(squad.Role)));
            shown.SetCell(1, string.Create(CultureInfo.InvariantCulture, $"{BattleOrders.Alive(sim, squad)}/{squad.StartCount}"));
            shown.SetCell(2, Tr(BattleOrders.MoraleKey(squad.State)), squad.State switch
            {
                MoraleState.Routing => UiTheme.BadText,
                MoraleState.Wavering => UiTheme.WarnText,
                _ => null,
            });
            shown.SetCell(3, Tr(squad.Party != SquadRecord.NoParty ? "ui.army.where.campaign" : Squads.OnPosts(sim, world, squad) ? "ui.army.where.posts" : "ui.army.where.home"));
        }

        for (int i = squads.Count; i < _rows.Count; i++)
        {
            _rows[i].Visible = false;
        }

        _noSquads.Visible = squads.Count == 0;
    }

    /// <summary>The lines of the engines section as shown (smoke tests).</summary>
    public string EngineLines => _engines.Text;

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

    // «Набрать отряд»: the first barracks of the player with free places, its roles, the residents proposed for the chosen one.
    private void UpdateRecruit(CoreSimulation sim, GameWorld world)
    {
        EntityId barracks = FreeBarracks(sim, world);
        IReadOnlyList<string> professions = barracks != EntityId.None && Construction.LevelOf(sim.Content, world.Buildings.Get(barracks)).Garrison is { } garrison
            ? garrison.Professions : [];
        if (barracks != _barracks || !professions.SequenceEqual(_professions))
        {
            _barracks = barracks;
            _professions = professions;
            RebuildRoles();
            _recruitKey = string.Empty;
        }

        string profession = _professions.Count > 0 ? _professions[Math.Max(0, _roles.Selected)] : string.Empty;
        int free = SquadRecruit.FreePlaces(sim, _barracks);
        string key = string.Create(CultureInfo.InvariantCulture, $"{_barracks}|{profession}|{free}|{sim.Tick / 30}");
        if (key != _recruitKey)
        {
            _recruitKey = key;
            Propose(sim, world, profession, free);
        }

        if (_barracks == EntityId.None)
        {
            _hire.Text = Tr("ui.army.hire_none");
            _hire.Disable(Tr("ui.army.no_barracks"));
        }
        else if (_recruits.Count == 0)
        {
            _hire.Text = Tr("ui.army.hire_none");
            _hire.Disable(Tr("ui.army.no_recruits"));
        }
        else
        {
            _hire.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.army.hire"), _recruits.Count);
            _hire.Enable();
        }
    }

    // The residents proposed for `profession`: kept as the player swapped them while they may still be recruited, filled from Core's list.
    private void Propose(CoreSimulation sim, GameWorld world, string profession, int free)
    {
        List<EntityId> kept = [.. _recruits.Where(r => SquadRecruit.Alternatives(sim, _barracks, profession, []).Contains(r)).Take(free)];
        if (kept.Count < free)
        {
            foreach (EntityId suggested in SquadRecruit.Suggest(sim, _barracks, profession, free + kept.Count))
            {
                if (kept.Count >= free)
                {
                    break;
                }

                if (!kept.Contains(suggested))
                {
                    kept.Add(suggested);
                }
            }
        }

        _recruits.Clear();
        _recruits.AddRange(kept);
        foreach (Node child in _recruitList.GetChildren())
        {
            _recruitList.RemoveChild(child);
            child.QueueFree();
        }

        for (int i = 0; i < _recruits.Count; i++)
        {
            int slot = i;
            var row = new HBoxContainer { Name = "Recruit" + i.ToString(CultureInfo.InvariantCulture), MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
            Label name = UiTheme.Label(NameOf(sim, world, _recruits[i]) + " — " + ProfessionOf(sim, world, _recruits[i]));
            name.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(name);
            var swap = new KitButton("RecruitSwap" + i.ToString(CultureInfo.InvariantCulture), ButtonKind.Ghost, "ui.army.swap") { TooltipText = "ui.army.swap_tip" };
            swap.Pressed += () => Swap(slot);
            row.AddChild(swap);
            _recruitList.AddChild(row);
        }
    }

    /// <summary>«Заменить»: the resident at <paramref name="slot"/> gives way to the next candidate not proposed yet (nothing without one).</summary>
    public void Swap(int slot)
    {
        if (Host is not { IsRunning: true } host || host.Simulation.World is not { } world || slot < 0 || slot >= _recruits.Count || _professions.Count == 0)
        {
            return;
        }

        string profession = _professions[Math.Max(0, _roles.Selected)];
        IReadOnlyList<EntityId> others = SquadRecruit.Alternatives(host.Simulation, _barracks, profession, _recruits);
        if (others.Count == 0)
        {
            host.ShowToast("ui.army.no_other");
            return;
        }

        _recruits[slot] = others[0];
        Propose(host.Simulation, world, profession, _recruits.Count);
    }

    /// <summary>«Нанять N»: asks once («назад нельзя»), then one <see cref="RecruitSoldierCommand"/> per proposed resident.</summary>
    public void PressHire()
    {
        if (Host is not { IsRunning: true } host || _recruits.Count == 0 || _professions.Count == 0)
        {
            return;
        }

        string profession = _professions[Math.Max(0, _roles.Selected)];
        EntityId barracks = _barracks;
        List<EntityId> recruits = [.. _recruits];
        string question = string.Format(CultureInfo.InvariantCulture, Tr("ui.army.hire_question"), recruits.Count, Tr("profession." + profession + ".name"));
        LastQuestion = UiKit.AskText(this, question, () =>
        {
            foreach (EntityId resident in recruits)
            {
                host.Send(new RecruitSoldierCommand(barracks, resident, profession));
            }

            _recruits.Clear();
            _recruitKey = string.Empty;
        });
    }

    /// <summary>«Собрать войско»: the map opens on the card of the camp to go for (the campaign musters from its «Выступить»).</summary>
    public void PressMuster()
    {
        if (Host is not { IsRunning: true } host)
        {
            return;
        }

        MusterRequested?.Invoke(CampaignTargets.DefaultTarget(host.Simulation));
        Close();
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

    private void RebuildRoles()
    {
        Node parent = _roles.GetParent();
        int index = _roles.GetIndex();
        parent.RemoveChild(_roles);
        _roles.QueueFree();
        _roles = new Segmented("ArmyRoles", [.. _professions.Select(p => "profession." + p + ".name")]) { Visible = _professions.Count > 1 };
        _roles.Chosen += _ => _recruitKey = string.Empty;
        parent.AddChild(_roles);
        parent.MoveChild(_roles, index);
    }

    // The player's barracks with free places first (a garrison that is no tower), else the first barracks; none without one.
    private static EntityId FreeBarracks(CoreSimulation sim, GameWorld world)
    {
        EntityId first = EntityId.None;
        foreach (EntityId entity in world.Buildings.Entities)
        {
            Building b = world.Buildings.Get(entity);
            BuildingLevelDef level = Construction.LevelOf(sim.Content, b);
            if (b.Settlement != Building.PlayerSettlement || b.State != BuildingState.Active || level.Garrison is null || level.Defense is not null)
            {
                continue;
            }

            if (SquadRecruit.FreePlaces(sim, entity) > 0)
            {
                return entity;
            }

            first = first == EntityId.None ? entity : first;
        }

        return first;
    }

    private string TargetName(CoreSimulation sim, GameWorld world, int settlement) =>
        StrategicSettlements.TryGet(world, settlement, out SettlementRecord s) ? Tr("faction." + FactionIds.NameOf(sim.Content, s.Faction) + ".name") : "?";

    private string ProfessionOf(CoreSimulation sim, GameWorld world, EntityId resident) =>
        world.Residents.TryGet(resident, out Resident r) ? Tr("profession." + sim.Content.Get(r.Profession).Id + ".name") : string.Empty;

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
}
