using System.Globalization;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Travel;
using Game.Battle;
using Game.Ui;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.World;

/// <summary>
/// The card of the target on the world map (iteration 2, Б9, 03_combat_design §4.3, 04_ui_design §B6 п. 2, §B8; it replaces the HUD panel
/// «Свой набег», B6 п. 7): a click on the marker of a camp shows its name, faction and relation; what the intel knows — the garrison counted,
/// as a range with its age, or «неизвестно» with the usual range — the gate, the towers and the cauldron; the way there in game hours and real
/// minutes and the food the campaign takes; the estimate in words with «что поможет» («разведайте», «нужен таран»); the aim (грабить, сжечь,
/// подчинить) and «Выступить» (Primary), with the reason in a line under it when the march is refused (an unexplored camp: «Сначала
/// разведайте»). A march on a friendly settlement and every burning ask first (P-127). While the campaign is out on this camp the card tells its
/// phase instead. It decides nothing: the estimate is <see cref="CampaignEstimate"/>, the refusals <see cref="CampaignRules.WhyNot"/>, the march
/// <see cref="CampaignSetCommand"/> with the militia the «Войско» window asked for. Step 4, wave 4.15 (A3-04): the card is the сборы — the campaign's
/// stages and the goal of the stage now, the camp's mock-up by detail (<see cref="CampaignPlanRules.MockupOf"/>), «Что взять» ticked by what goes
/// (<see cref="CampaignPlanRules.Advise"/>), the regiments as boxes (an unticked one stays home) and the engines that go.
/// </summary>
public partial class TargetCard : KitPanel
{
    /// <summary>Node name under the map window.</summary>
    public const string NodeName = "TargetCard";

    private const double RefreshSeconds = 0.25;

    // Step 4, wave 4.13 (A3-21): two aims, «Разорить» (a plundered camp burns) and «Взять».
    private static readonly AssaultMode[] _aims = [AssaultMode.Plunder, AssaultMode.Take];

    private Label _title = null!;
    private Label _relation = null!;
    private Label _lines = null!;
    private Segmented _aim = null!;
    private Segmented _wagon = null!;
    private Label _hint = null!;
    private Label _stages = null!;
    private Label _regimentsTitle = null!;
    private HFlowContainer _regiments = null!;
    private double _since;

    // Step 4, wave 4.15 (A3-04): the regiments unticked on the card (they stay home), and the regiments its boxes were built for.
    private readonly HashSet<int> _excluded = [];
    private readonly List<(int Number, CheckBox Box)> _boxes = [];
    private string _boxesKey = string.Empty;

    /// <summary>A card of the map window.</summary>
    public TargetCard()
        : base(NodeName, PanelKind.Parchment)
    {
    }

    /// <summary>The fighters the player selected (the game root sets it): a campaign takes them, the default fighters when none are selected.</summary>
    public static Func<IReadOnlyList<EntityId>>? SelectionSource { get; set; }

    /// <summary>The villagers the «Войско» window asks to take along as militia (the game root sets it; 0 without).</summary>
    public static Func<int>? MilitiaSource { get; set; }

    /// <summary>The window the card belongs to.</summary>
    public MapWindow? Window { get; set; }

    /// <summary>The settlement shown (0: none).</summary>
    public int Settlement { get; private set; }

    /// <summary>Every line of the card as shown (smoke tests read it).</summary>
    public string StatusText => string.Join("\n", _title.Text, _relation.Text, _stages.Text, _lines.Text, _hint.Text, GoButton.Reason);

    /// <summary>
    /// Step 4, wave 4.15 (A3-04): the regiments the card offers and whether each goes (smoke tests read it): a numbered regiment by its number, the fighters
    /// of no regiment by their kind (a negative key).
    /// </summary>
    public IReadOnlyList<(int Number, bool Goes)> Regiments => [.. _boxes.Select(b => (b.Number, b.Box.ButtonPressed))];

    /// <summary>Step 4, wave 4.15: ticks or unticks regiment <paramref name="number"/> as the player would (smoke tests, screenshots).</summary>
    public void TickRegiment(int number, bool goes)
    {
        foreach ((int n, CheckBox box) in _boxes)
        {
            if (n == number)
            {
                box.ButtonPressed = goes; // its Toggled handler keeps the set and refreshes
            }
        }
    }

    /// <summary>«Выступить».</summary>
    public KitButton GoButton { get; private set; } = null!;

    /// <summary>«Разведать» (wave 4b-4): sends a scout of a scout lodge to this camp; disabled with Core's reason when none can go.</summary>
    public KitButton ScoutButton { get; private set; } = null!;

    /// <summary>
    /// «Оставить наблюдать» (step 3b, wave 3б.13, A2-24): a scout goes to watch the place found (<see cref="ScoutOrderCommand"/> with <see cref="ScoutOrder.Stay"/>);
    /// disabled with Core's reason (<see cref="CampWatch.WhyNot"/>).
    /// </summary>
    public KitButton WatchButton { get; private set; } = null!;

    /// <summary>The aim chosen («Разорить» or «Взять»).</summary>
    public AssaultMode Aim => _aims[Math.Max(0, _aim.Selected)];

    /// <summary>Step 4, wave 4.10 (A3-19): the wagon train chosen (small, medium, large; medium at first).</summary>
    public WagonSize Wagon => (WagonSize)(Math.Clamp(_wagon.Selected, 0, 2) + 1);

    /// <summary>Chooses train <paramref name="size"/> as the player would (smoke tests).</summary>
    public void ChooseWagon(WagonSize size) => _wagon.Press(Math.Clamp((int)size - 1, 0, 2));

    /// <summary>What taking the camp gives and costs, or why it cannot be (the tooltip of «Взять»).</summary>
    public string TakeTip { get; private set; } = string.Empty;

    /// <summary>What «Разорить» does now (plunder, or burn a camp still recovering), or why it cannot be (its tooltip).</summary>
    public string PlunderTip { get; private set; } = string.Empty;

    /// <summary>The last question asked before a march (null before any); smoke tests answer it.</summary>
    public ConfirmationDialog? LastQuestion { get; private set; }

    public override void _Ready()
    {
        Name = NodeName;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(TravelPanel.Width, 0);
        var column = new VBoxContainer { Name = "Column", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        AddChild(column);
        _title = Line(column, "Title", UiTheme.PaperTitleText);
        _relation = Line(column, "Relation", UiTheme.PaperText);

        // Step 4, wave 4.15 (A3-04): the campaign's stages and the goal of the stage now.
        _stages = Line(column, "Stages", UiTheme.PaperText);
        _stages.TooltipText = "ui.stage.tip";
        _stages.MouseFilter = MouseFilterEnum.Pass;
        column.AddChild(new HSeparator());
        _lines = Line(column, "Lines", UiTheme.PaperText);
        _lines.MouseFilter = MouseFilterEnum.Pass; // step 4, wave 4.15: its tooltip says how «Что взять» is read

        // Step 4, wave 4.15: the regiments that go, as boxes (all ticked; an unticked one stays home).
        _regimentsTitle = Line(column, "RegimentsTitle", UiTheme.PaperText);
        _regimentsTitle.TooltipText = "ui.target.regiments.tip";
        _regimentsTitle.MouseFilter = MouseFilterEnum.Pass;
        _regiments = new HFlowContainer { Name = "Regiments", MouseFilter = MouseFilterEnum.Ignore };
        column.AddChild(_regiments);
        _aim = new Segmented("TargetAim", ["ui.target.aim.plunder", "ui.target.aim.take"]);
        _aim.Chosen += _ => Refresh();
        column.AddChild(_aim);

        // Step 4, wave 4.10 (A3-19): the wagon train's size; medium unless the player picks another (the march stays three clicks).
        _wagon = new Segmented("TargetWagon", ["ui.target.wagon.small", "ui.target.wagon.medium", "ui.target.wagon.large"]) { TooltipText = "ui.target.wagon.tip" };
        _wagon.Select(1);
        _wagon.Chosen += _ => Refresh();
        column.AddChild(_wagon);
        var buttons = new HBoxContainer { Name = "Buttons", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        column.AddChild(buttons);
        GoButton = new KitButton("TargetGo", ButtonKind.Primary, "ui.target.go");
        GoButton.Pressed += Go;
        buttons.AddChild(GoButton);
        ScoutButton = new KitButton("TargetScout", ButtonKind.Secondary, "ui.target.scout");
        ScoutButton.Pressed += Scout;
        buttons.AddChild(ScoutButton);
        var camera = new KitButton("TargetCamera", ButtonKind.Secondary, "ui.map.travel.camera");
        camera.Pressed += CameraHere;
        buttons.AddChild(camera);
        column.AddChild(GoButton.ReasonLine);
        ScoutButton.ReasonLine.ThemeTypeVariation = UiTheme.PaperText; // the card is parchment: the muted grey would not read on it
        column.AddChild(ScoutButton.ReasonLine);
        WatchButton = new KitButton("TargetWatch", ButtonKind.Secondary, "ui.target.watch") { TooltipText = "ui.target.watch.tip" };
        WatchButton.Pressed += Watch;
        column.AddChild(WatchButton);
        WatchButton.ReasonLine.ThemeTypeVariation = UiTheme.PaperText;
        column.AddChild(WatchButton.ReasonLine);
        _hint = Line(column, "Hint", UiTheme.PaperText);
        // Step 4, wave 4.7 (UX-40): why the march does not set out, stage by stage (CampaignRules.Diagnose), with a link for each.
        WhyCard = new WhyNotCard("CampaignWhy") { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        WhyCard.FixPressed += OnWhyFix;
        column.AddChild(WhyCard);
        Visible = false;
    }

    /// <summary>The «почему не работает» card of the march (wave 4.7, UX-40; smoke tests read it).</summary>
    public WhyNotCard WhyCard { get; private set; } = null!;

    // «Разведать» opens the scouting as its button does; the other links say what to do.
    private void OnWhyFix(string fix)
    {
        if (fix == "scout" && ScoutButton.Visible && !ScoutButton.Disabled)
        {
            Scout();
            return;
        }

        _fixNote = Tr("ui.why.hint." + fix);
        Refresh();
    }

    private string _fixNote = string.Empty;

    public override void _Process(double delta)
    {
        _since += delta;
        if (Visible && _since >= RefreshSeconds)
        {
            Refresh();
        }
    }

    /// <summary>Shows settlement <paramref name="settlement"/> (0 hides the card); the aim starts at «Разорить».</summary>
    public void Show(int settlement)
    {
        if (settlement != Settlement)
        {
            _excluded.Clear(); // another camp: every regiment goes again
        }

        Settlement = settlement;
        LastQuestion = null;
        _fixNote = string.Empty;
        _aim.Select(0); // step 4, wave 4.13: «Разорить» first; on a plundered camp it burns (its tooltip says so)
        Refresh();
    }

    /// <summary>Chooses aim <paramref name="aim"/> as the player would.</summary>
    public void Choose(AssaultMode aim) => _aim.Press(Math.Max(0, Array.IndexOf(_aims, aim)));

    /// <summary>Recomputes what the card shows.</summary>
    public void Refresh()
    {
        _since = 0;
        if (Window?.Simulation is not { World: { } world } sim || !StrategicSettlements.TryGet(world, Settlement, out SettlementRecord camp))
        {
            Visible = false;
            return;
        }

        Visible = true;
        Func<string, string> tr = key => Tr(key);
        string faction = Tr("faction." + FactionIds.NameOf(sim.Content, camp.Faction) + ".name");
        if (CampNames.Of(sim, camp.Id) is { } name)
        {
            // Concept rework step 1 (A2-15): «Орки клана «Чёрный Брод» (вождь Гхаш Одноухий)».
            faction = string.Format(CultureInfo.InvariantCulture, Tr("ui.target.clan"), faction, Tr(Cinema.MomentText.ClanKey(name.Clan)),
                Tr(Cinema.MomentText.ChiefKey(name.Chief)));
        }

        // Step 3b, wave 3б.10 (A2-17): a raid's stand is «Стоянка клана …», never a camp: its name says what it is, its card what it is for.
        bool stand = camp.IsStand;
        bool ashes = stand && camp.State == SettlementState.Destroyed;
        if (stand)
        {
            faction = CampNames.Of(sim, camp.Id) is { } clan
                ? string.Format(CultureInfo.InvariantCulture, Tr("ui.target.stand_of"), Tr(Cinema.MomentText.ClanKey(clan.Clan)), Tr(Cinema.MomentText.ChiefKey(clan.Chief)))
                : string.Format(CultureInfo.InvariantCulture, Tr("ui.target.stand_of_plain"), faction);
        }

        _title.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.target.title"), faction, Tr(StateKey(sim, camp)));
        int relation = RelationRules.Get(sim, FactionIds.Player, camp.Faction);
        _relation.Text = string.Format(CultureInfo.InvariantCulture, Tr(FactionRules.IsHostile(sim, FactionIds.Player, camp.Faction) ? "ui.target.hostile" : "ui.target.peaceful"),
            relation.ToString("+0;−0;0", CultureInfo.InvariantCulture));

        _aim.Visible = !ashes;
        if (ashes)
        {
            _wagon.Visible = false;
            // Left by its clan, or plundered or burnt by the player: nothing to march on, only the place to look at.
            _lines.Text = Tr(StandRules.IsTaken(camp) ? "ui.target.stand_ashes_taken" : "ui.target.stand_ashes_left");
            TakeTip = string.Empty;
            PlunderTip = string.Empty;
            GoButton.Enable();
            GoButton.Visible = false;
            ScoutButton.Visible = false;
            ScoutButton.ReasonLine.Visible = false;
            WatchButton.Visible = false;
            WatchButton.ReasonLine.Visible = false;
            _hint.Text = string.Empty;
            _hint.Visible = false;
            _stages.Visible = false;
            ShowRegiments(sim, []);
            WhyCard.Show(string.Empty, []);
            return;
        }

        bool here = CampaignRules.TryGet(world, out PartyRecord party) && party.Target == camp.Id;
        _wagon.Visible = !here && sim.Content.Campaign.Wagon is not null;
        List<EntityId> fighters = Fighters(sim);

        // Step 4, wave 4.15 (A3-04): the stages of the campaign — of the one out, or the one this card would call — and the regiments' boxes.
        bool stages = sim.Content.Campaign.Stages is not null && !stand && FactionIds.IsAi(sim.Content, camp.Faction);
        _stages.Visible = stages;
        _lines.TooltipText = stages && !here ? "ui.take.tip" : string.Empty;
        if (stages)
        {
            CampaignPlan? plan = here ? party.Plan : null;
            _stages.Text = Tr("ui.stage.title") + ": " + CampaignText.StageStrip(sim, camp.Id, plan, tr) + "\n" + CampaignText.StageGoal(sim, camp.Id, plan, tr);
        }

        ShowRegiments(sim, here || !stages ? [] : CampaignRules.FightersFor(sim, new UnitSelection(SelectionSource?.Invoke() ?? []), Settlement));
        var lines = new List<string>();
        if (stand && !here && sim.Content.Raids.Stands is { } rules)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, Tr("ui.target.stand_what"), rules.StandPeaceDays));
        }

        // Step 3b, wave 3б.11 (A2-19): the residents they hold here, by name; taking the place brings them home.
        string[] held = [.. AbductionRules.HeldAt(world, camp.Id).Where(c => world.Residents.Has(c.Resident))
            .Select(c => Ui.LadderText.ResidentName(sim, c.Resident))];
        if (held.Length > 0)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, Tr("ui.target.abducted"), string.Join(", ", held)));
        }

        // Step 3b, wave 3б.13 (A2-18): the loads its raids carried off lie here until they are eaten; taking the place brings them back with more.
        int loads = LootRules.HeldAt(world, camp.Id).Count;
        if (loads > 0)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, Tr("ui.target.loot"), loads, LadderText.DaysUntil(sim, LootRules.FirstEatenTick(sim, camp.Id))));
        }

        // Step 3b, wave 3б.13 (A2-24): who watches the place and how long he stays.
        if (CampWatch.WatchOf(world, camp.Id) is { } watch)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, Tr("ui.target.watching"), LadderText.ResidentName(sim, watch.Scout), TrackText.HoursLeft(sim, watch)));
        }

        // Step 4, wave 4.4 (A3-01): the camps of a raiding race grow by the player's readiness for war; the card says how ready and what comes next.
        if (!stand && FactionIds.RaceOf(sim.Content, camp.Faction).Raids && FactionsText.ReadinessLine(sim, tr) is { Length: > 0 } ready)
        {
            lines.Add(ready);
        }

        if (here)
        {
            lines.Add(CampaignText.Out(sim, world, party, camp, tr));
        }
        else if (CampaignEstimate.Of(sim, camp.Id, fighters) is { } e)
        {
            // Step 4, wave 4.15 (A3-04): with the stages the intel is the camp's mock-up, by detail.
            lines.Add(stages ? CampaignText.Mockup(CampaignPlanRules.MockupOf(sim, camp.Id), tr) : CampaignText.Intel(sim, e, tr));
            TravelPlan plan = TravelRules.Plan(sim, camp.X, camp.Y, fighters);
            if (plan.CanStart)
            {
                lines.Add(CampaignText.Travel(sim, plan.Ticks, tr));
            }

            lines.Add(sim.Content.Campaign.Wagon is null ? CampaignText.Food(e, tr) : CampaignText.Wagon(sim, Wagon, fighters.Count, tr));
            lines.Add(Tr("ui.campaign.strength") + ": " + Tr("ui.campaign.band." + CampaignText.BandName(e.Band)));

            // Step 3b, wave 3б.10 (AX54); step 4 wave 4.1: shooters do not burn a hall; the strength above says nothing of that, so the
            // card does, counting the militia that would go as Core does (AX56 (б); the chief is a banner and burns nothing, AX64).
            if (Burns(sim, camp)
                && CampaignText.NoBurners(sim, fighters, CampaignRules.MilitiaFor(sim, fighters, Math.Max(0, MilitiaSource?.Invoke() ?? 0), camp.Id).Villagers.Count))
            {
                lines.Add(Tr("ui.target.no_burners"));
            }

            if (stages)
            {
                // Step 4, wave 4.15: the engines that go and «что взять», read off the mock-up, ticked by what goes.
                lines.Add(EnginesLine(sim, fighters));
                if (CampaignText.Advice(sim, CampaignPlanRules.Advise(sim, camp.Id, fighters), _wagon.Visible ? Wagon : WagonSize.None, tr) is { Length: > 0 } advice)
                {
                    lines.Add(advice);
                }
            }
            else if (CampaignText.Hints(e, tr) is { Length: > 0 } hints)
            {
                lines.Add(hints);
            }

            lines.Add(string.Format(CultureInfo.InvariantCulture, Tr("ui.campaign.stay_home"), e.StayHome) + " "
                + Tr(e.RaidPossible ? "ui.campaign.raid_possible" : "ui.campaign.raid_unlikely"));
        }

        _lines.Text = string.Join('\n', lines);
        TakeTip = Why(sim, AssaultMode.Take) is { Length: > 0 } shut ? shut : FactionsText.TakeTip(sim, camp, tr);
        PlunderTip = Why(sim, AssaultMode.Plunder) is { Length: > 0 } no ? no
            : Tr(PlunderRules.Recovering(sim, camp) ? "ui.target.aim.plunder.burn_tip" : "ui.target.aim.plunder.tip");
        for (int i = 0; i < _aims.Length; i++)
        {
            string? why = Why(sim, _aims[i]);
            _aim.SetDisabled(i, why is { Length: > 0 } && Refusal(sim, _aims[i]) is not (CampaignRules.Unexplored or PlayerRaidRules.NoFighters) ? why : null);
        }

        _aim.GetChild<Button>(0).TooltipText = PlunderTip;
        _aim.GetChild<Button>(1).TooltipText = TakeTip;
        GoButton.Visible = !here;
        RefreshScout(sim, camp);
        RefreshWatch(sim, camp);
        string? refusal = Refusal(sim, Aim);
        if (refusal is null)
        {
            GoButton.Enable();
        }
        else
        {
            // Concept rework step 1 (Р5): the last raid's camp, still unfound, is found on its track.
            bool raidCamp = world.Factions.LastRaid is { } last && last.Source == camp.Id;
            GoButton.Disable(refusal != CampaignRules.Unexplored ? Tr("ui.campaign.refused." + refusal)
                : Tr(raidCamp ? "ui.target.track_first" : "ui.target.scout_first"));
        }

        // Iteration 2 И4: a threat at home does not shut the march, it holds the setting out; the card says so.
        // Step 3b, wave 3б.9 (A2-17): a stand standing is only plundered or burnt, by a small army without engines.
        _hint.Text = refusal is null && CampaignRules.HeldAtHome(sim) is not null ? Tr("ui.campaign.held.before")
            : !FactionRules.IsHostile(sim, FactionIds.Player, camp.Faction) ? Tr("ui.player_raid.friendly")
            : camp.IsStand && camp.State != SettlementState.Destroyed && sim.Content.Raids.Stands is { } stands
                ? string.Format(CultureInfo.InvariantCulture, Tr("ui.target.stand_only_burn"), stands.StandCampaignCap, stands.StandPeaceDays)
            : string.Empty;
        if (_fixNote.Length > 0)
        {
            _hint.Text = _hint.Text.Length > 0 ? _hint.Text + "\n" + _fixNote : _fixNote;
        }

        _hint.Visible = _hint.Text.Length > 0;
        bool hostile = FactionRules.IsHostile(sim, FactionIds.Player, camp.Faction);
        WhyCard.Show(Tr("ui.why.campaign.title"), here || !hostile ? [] : CampaignRules.Diagnose(sim, camp.Id, Selection(sim)));
    }

    // «Разведать» (wave 4b-4): shown for a camp of an AI faction when the data have scouting; the lodge Core would use is the first that can go.
    private void RefreshScout(CoreSimulation sim, SettlementRecord camp)
    {
        ScoutButton.Visible = sim.Content.Campaign.Scouting is not null && FactionIds.IsAi(sim.Content, camp.Faction);
        if (!ScoutButton.Visible)
        {
            ScoutButton.ReasonLine.Visible = false;
            return;
        }

        LadderText.LodgeFor(sim, camp.Id, out string? why);
        if (why is null)
        {
            ScoutButton.Enable();
        }
        else
        {
            ScoutButton.Disable(Tr(LadderText.WhyKey("scout", why)));
        }
    }

    // «Оставить наблюдать» (step 3b, wave 3б.13): shown for a found place of an AI faction when the data have the watch; Core's refusal in words.
    private void RefreshWatch(CoreSimulation sim, SettlementRecord camp)
    {
        WatchButton.Visible = sim.Content.Raids.SearchRewards is not null && sim.Content.Campaign.Scouting is not null && FactionIds.IsAi(sim.Content, camp.Faction)
            && sim.World is { } world && Scouting.IsFound(world, camp);
        if (!WatchButton.Visible)
        {
            WatchButton.ReasonLine.Visible = false;
            return;
        }

        if (CampWatch.WhyNot(sim, EntityId.None, camp.Id) is { } why)
        {
            WatchButton.Disable(Tr(LadderText.WhyKey("watch", why)));
        }
        else
        {
            WatchButton.Enable();
            WatchButton.TooltipText = "ui.target.watch.tip";
        }
    }

    /// <summary>«Оставить наблюдать»: a scout goes to watch the place shown (smoke tests press it too); nothing while it is refused.</summary>
    public void Watch()
    {
        if (Window?.Simulation is { } sim && Settlement != 0 && CampWatch.WhyNot(sim, EntityId.None, Settlement) is null)
        {
            Window.Send(new ScoutOrderCommand(EntityId.None, ScoutOrder.Stay, Settlement));
        }
    }

    /// <summary>«Разведать»: sends a scout of the first lodge that can go to the camp shown (smoke tests press it too).</summary>
    public void Scout()
    {
        if (Window?.Simulation is not { } sim || Settlement == 0)
        {
            return;
        }

        EntityId lodge = LadderText.LodgeFor(sim, Settlement, out string? why);
        if (why is null)
        {
            Window.Send(new ScoutCommand(lodge, Settlement));
        }
    }

    /// <summary>«Выступить» with aim <paramref name="aim"/> (smoke tests): chooses it and presses the button.</summary>
    public void Press(AssaultMode aim)
    {
        Choose(aim);
        Go();
    }

    /// <summary>
    /// «Выступить»: the campaign musters for the aim chosen with the selected fighters (or the default ones) and the militia the «Войско» window
    /// asked for; a march on a friendly settlement and a burning ask first. Closes the map once sent.
    /// </summary>
    public void Go()
    {
        if (Window?.Simulation is not { World: { } world } sim || !StrategicSettlements.TryGet(world, Settlement, out SettlementRecord camp) || Refusal(sim, Aim) is not null)
        {
            return;
        }

        string mode = FactionNames.AssaultModes[(int)Aim];
        var command = new CampaignSetCommand(camp.Id, mode, Selection(sim), Math.Max(0, MilitiaSource?.Invoke() ?? 0),
            sim.Content.Campaign.Wagon is null ? WagonSize.None : Wagon); // step 4, wave 4.10 (A3-19): with the train chosen
        if (Question(sim, camp) is { } question)
        {
            LastQuestion = UiKit.AskText(this, question, () => Send(command));
            return;
        }

        Send(command);
    }

    private void Send(ISimCommand command)
    {
        if (Window is null)
        {
            return;
        }

        Window.Send(command);
        Window.Close();
    }

    private void CameraHere()
    {
        if (Window?.Simulation is { World: { } world } && StrategicSettlements.TryGet(world, Settlement, out SettlementRecord camp))
        {
            Window.PickTarget(camp.X, camp.Y);
            Window.CenterCameraOnTarget();
        }
    }

    // The fighters a campaign would take now: the selected ones, else the default ones (Core picks them again when it runs); step 3b, wave 3б.9: on a
    // stand no engine and at most standCampaignCap.
    private List<EntityId> Fighters(CoreSimulation sim) => CampaignRules.FightersFor(sim, Selection(sim), Settlement);

    // The selection the campaign is called with: the player's (Core's default fighters when none); step 4, wave 4.15 (A3-04): without the unticked
    // regiments, then named one by one. Every regiment unticked: nobody goes (Core refuses a march without fighters).
    private UnitSelection Selection(CoreSimulation sim)
    {
        var chosen = new UnitSelection(SelectionSource?.Invoke() ?? []);
        if (_excluded.Count == 0)
        {
            return chosen;
        }

        List<EntityId> going = [.. CampaignRules.FightersFor(sim, chosen, Settlement).Where(f => !_excluded.Contains(RegimentOf(sim, f)))];
        return new UnitSelection(going.Count > 0 ? going : [EntityId.None]);
    }

    // Step 4, wave 4.15: the regiment of a fighter on the card — its squad's id, as «Войско» lists the squads; a fighter of no squad by its kind (a
    // negative key).
    private static int RegimentOf(CoreSimulation sim, EntityId fighter) =>
        sim.World is not { } world ? 0
            : Squads.TryGet(world, fighter, out SquadRecord squad) ? squad.Id
            : world.Combatants.TryGet(fighter, out Combatant c) ? -(c.Unit.Value + 1)
            : 0;

    // The regiment's number as «Войско» shows it: its own number, else its place in the list of the player's squads.
    private static int ShownNumber(CoreSimulation sim, int id)
    {
        IReadOnlyList<SquadRecord> squads = BattleOrders.SquadsIn(sim.World!, null);
        for (int i = 0; i < squads.Count; i++)
        {
            if (squads[i].Id == id)
            {
                return squads[i].Number > 0 ? squads[i].Number : i + 1;
            }
        }

        return id;
    }

    // Step 4, wave 4.15: a box for each regiment of `fighters` (rebuilt only when the regiments change); none hides the row.
    private void ShowRegiments(CoreSimulation sim, IReadOnlyList<EntityId> fighters)
    {
        var counts = new SortedDictionary<int, int>();
        foreach (EntityId fighter in fighters)
        {
            int regiment = RegimentOf(sim, fighter);
            if (regiment != 0)
            {
                counts[regiment] = counts.GetValueOrDefault(regiment) + 1;
            }
        }

        string key = string.Join(',', counts.Select(c => c.Key.ToString(CultureInfo.InvariantCulture) + ":" + c.Value.ToString(CultureInfo.InvariantCulture)));
        _regimentsTitle.Visible = counts.Count > 0;
        _regiments.Visible = counts.Count > 0;
        if (key == _boxesKey)
        {
            return;
        }

        _boxesKey = key;
        _boxes.Clear();
        foreach (Node child in _regiments.GetChildren())
        {
            child.QueueFree();
        }

        _excluded.IntersectWith(counts.Keys);
        _regimentsTitle.Text = Tr("ui.target.regiments");
        Color ink = _lines.GetThemeColor("font_color", UiTheme.PaperText);
        foreach ((int number, int count) in counts)
        {
            var box = new CheckBox
            {
                Name = "Regiment" + number.ToString(CultureInfo.InvariantCulture),
                Text = number > 0 ? string.Format(CultureInfo.InvariantCulture, Tr("ui.target.regiment"), ShownNumber(sim, number), count)
                    : string.Format(CultureInfo.InvariantCulture, Tr("ui.target.regiment_kind"), Tr("unit." + sim.Content.Get(new DefId(-number - 1)).Id + ".name"), count),
                FocusMode = FocusModeEnum.None,
                ButtonPressed = !_excluded.Contains(number),
                TooltipText = "ui.target.regiments.tip",
            };
            box.AddThemeColorOverride("font_color", ink);
            box.AddThemeColorOverride("font_pressed_color", ink);
            box.Toggled += on =>
            {
                if (on)
                {
                    _excluded.Remove(number);
                }
                else
                {
                    _excluded.Add(number);
                }

                Refresh();
            };
            _regiments.AddChild(box);
            _boxes.Add((number, box));
        }
    }

    // Step 4, wave 4.15: the engines that go («Машины: таран ×1»), or «Машин нет».
    private string EnginesLine(CoreSimulation sim, IReadOnlyList<EntityId> fighters)
    {
        var engines = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (EntityId fighter in fighters)
        {
            if (Core.Siege.SiegeWorks.IsEngine(sim, fighter) && sim.World!.Combatants.TryGet(fighter, out Core.Combat.Combatant c))
            {
                string id = sim.Content.Get(c.Unit).Id;
                engines[id] = engines.GetValueOrDefault(id) + 1;
            }
        }

        return engines.Count == 0 ? Tr("ui.target.engines.none")
            : string.Format(CultureInfo.InvariantCulture, Tr("ui.target.engines"), string.Join(", ", engines.Select(e => Tr("unit." + e.Key + ".name") + " ×" + e.Value.ToString(CultureInfo.InvariantCulture))));
    }

    // Step 4, wave 4.13 (A3-21): «Разорить» a camp still recovering from the last plunder burns it.
    private bool Burns(CoreSimulation sim, SettlementRecord camp) => Aim == AssaultMode.Plunder && PlunderRules.Recovering(sim, camp);

    // Why the campaign with `aim` would be refused now, or null.
    private string? Refusal(CoreSimulation sim, AssaultMode aim) =>
        CampaignRules.WhyNot(sim, Settlement, FactionNames.AssaultModes[(int)aim], Selection(sim));

    private string Why(CoreSimulation sim, AssaultMode aim) => Refusal(sim, aim) is { } why ? Tr("ui.campaign.refused." + why) : string.Empty;

    // What to ask before a march (P-127): a settlement that is not hostile (its relation and the cost), any burning; null for the rest.
    private string? Question(CoreSimulation sim, SettlementRecord camp)
    {
        bool destroy = Burns(sim, camp);
        string name = Tr("faction." + FactionIds.NameOf(sim.Content, camp.Faction) + ".name");
        int cost = RelationCost(sim, destroy ? sim.Content.Factions.DestroyReason : sim.Content.Factions.PlunderReason);
        string costText = cost.ToString("+0;−0;0", CultureInfo.InvariantCulture);
        if (!FactionRules.IsHostile(sim, FactionIds.Player, camp.Faction) && Aim != AssaultMode.Take)
        {
            int relation = RelationRules.Get(sim, FactionIds.Player, camp.Faction);
            return string.Format(CultureInfo.InvariantCulture, Tr(destroy ? "ui.player_raid.confirm.friendly_destroy" : "ui.player_raid.confirm.friendly_plunder"),
                name, relation.ToString("+0;−0;0", CultureInfo.InvariantCulture), costText);
        }

        return destroy ? string.Format(CultureInfo.InvariantCulture, Tr("ui.player_raid.confirm.destroy"), name, costText) : null;
    }

    private static int RelationCost(CoreSimulation sim, string reason)
    {
        foreach (RelationModifierDef def in sim.Content.RelationModifiers)
        {
            if (def.Id == reason)
            {
                return def.Delta;
            }
        }

        return 0;
    }

    private static string StateKey(CoreSimulation sim, SettlementRecord camp) => camp.State switch
    {
        SettlementState.Destroyed when camp.IsStand => "ui.target.state.ashes", // step 3b, wave 3б.10: a stand left or taken is ashes
        SettlementState.Destroyed => "ui.player_raid.state.destroyed",
        _ when camp.IsSubjugated => "ui.player_raid.state.subjugated",
        _ when camp.StateUntilTick != FactionTable.Never && sim.Tick < camp.StateUntilTick => "ui.player_raid.state.plundered",
        SettlementState.Active => "ui.player_raid.state.active",
        _ => "ui.player_raid.state.strategic",
    };

    private static Label Line(VBoxContainer column, string name, string variation)
    {
        Label label = UiTheme.Label(string.Empty, variation);
        label.Name = name;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        column.AddChild(label);
        return label;
    }
}
