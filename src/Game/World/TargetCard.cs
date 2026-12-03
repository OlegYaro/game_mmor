using System.Globalization;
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
/// <see cref="CampaignSetCommand"/> with the militia the «Войско» window asked for.
/// </summary>
public partial class TargetCard : KitPanel
{
    /// <summary>Node name under the map window.</summary>
    public const string NodeName = "TargetCard";

    private const double RefreshSeconds = 0.25;

    private static readonly AssaultMode[] _aims = [AssaultMode.Plunder, AssaultMode.Destroy, AssaultMode.Subjugate];

    private Label _title = null!;
    private Label _relation = null!;
    private Label _lines = null!;
    private Segmented _aim = null!;
    private Label _hint = null!;
    private double _since;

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
    public string StatusText => string.Join("\n", _title.Text, _relation.Text, _lines.Text, _hint.Text, GoButton.Reason);

    /// <summary>«Выступить».</summary>
    public KitButton GoButton { get; private set; } = null!;

    /// <summary>«Разведать» (wave 4b-4): sends a scout of a scout lodge to this camp; disabled with Core's reason when none can go.</summary>
    public KitButton ScoutButton { get; private set; } = null!;

    /// <summary>The aim chosen (plunder, destroy, subjugate).</summary>
    public AssaultMode Aim => _aims[Math.Max(0, _aim.Selected)];

    /// <summary>What subjugating the camp gives and costs, or why it cannot be (the tooltip of «подчинить»).</summary>
    public string SubjugateTip { get; private set; } = string.Empty;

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
        column.AddChild(new HSeparator());
        _lines = Line(column, "Lines", UiTheme.PaperText);
        _aim = new Segmented("TargetAim", ["ui.target.aim.plunder", "ui.target.aim.destroy", "ui.target.aim.subjugate"]);
        _aim.Chosen += _ => Refresh();
        column.AddChild(_aim);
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
        _hint = Line(column, "Hint", UiTheme.PaperText);
        Visible = false;
    }

    public override void _Process(double delta)
    {
        _since += delta;
        if (Visible && _since >= RefreshSeconds)
        {
            Refresh();
        }
    }

    /// <summary>Shows settlement <paramref name="settlement"/> (0 hides the card); the aim starts at plunder, or at burning when it was just plundered.</summary>
    public void Show(int settlement)
    {
        Settlement = settlement;
        LastQuestion = null;
        if (Window?.Simulation is { World: { } world } sim && StrategicSettlements.TryGet(world, settlement, out SettlementRecord camp))
        {
            bool plundered = camp.StateUntilTick != FactionTable.Never && sim.Tick < camp.StateUntilTick;
            _aim.Select(plundered ? 1 : 0);
        }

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

        _title.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.target.title"), faction, Tr(StateKey(sim, camp)));
        int relation = RelationRules.Get(sim, FactionIds.Player, camp.Faction);
        _relation.Text = string.Format(CultureInfo.InvariantCulture, Tr(FactionRules.IsHostile(sim, FactionIds.Player, camp.Faction) ? "ui.target.hostile" : "ui.target.peaceful"),
            relation.ToString("+0;−0;0", CultureInfo.InvariantCulture));

        bool here = CampaignRules.TryGet(world, out PartyRecord party) && party.Target == camp.Id;
        List<EntityId> fighters = Fighters(sim);
        var lines = new List<string>();
        if (here)
        {
            lines.Add(CampaignText.Out(sim, world, party, camp, tr));
        }
        else if (CampaignEstimate.Of(sim, camp.Id, fighters) is { } e)
        {
            lines.Add(CampaignText.Intel(sim, e, tr));
            TravelPlan plan = TravelRules.Plan(sim, camp.X, camp.Y, fighters);
            if (plan.CanStart)
            {
                lines.Add(CampaignText.Travel(sim, plan.Ticks, tr));
            }

            lines.Add(CampaignText.Food(e, tr));
            lines.Add(Tr("ui.campaign.strength") + ": " + Tr("ui.campaign.band." + CampaignText.BandName(e.Band)));
            if (CampaignText.Hints(e, tr) is { Length: > 0 } hints)
            {
                lines.Add(hints);
            }

            lines.Add(string.Format(CultureInfo.InvariantCulture, Tr("ui.campaign.stay_home"), e.StayHome) + " "
                + Tr(e.RaidPossible ? "ui.campaign.raid_possible" : "ui.campaign.raid_unlikely"));
        }

        _lines.Text = string.Join('\n', lines);
        SubjugateTip = Why(sim, AssaultMode.Subjugate) is { Length: > 0 } shut ? shut : FactionsText.SubjugateTip(sim, camp, tr);
        for (int i = 0; i < _aims.Length; i++)
        {
            string? why = Why(sim, _aims[i]);
            _aim.SetDisabled(i, why is { Length: > 0 } && Refusal(sim, _aims[i]) is not (CampaignRules.Unexplored or PlayerRaidRules.NoFighters) ? why : null);
        }

        _aim.GetChild<Button>(2).TooltipText = SubjugateTip;
        GoButton.Visible = !here;
        RefreshScout(sim, camp);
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
        _hint.Text = refusal is null && CampaignRules.HeldAtHome(sim) is not null ? Tr("ui.campaign.held.before")
            : !FactionRules.IsHostile(sim, FactionIds.Player, camp.Faction) ? Tr("ui.player_raid.friendly") : string.Empty;
        _hint.Visible = _hint.Text.Length > 0;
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
        var command = new CampaignSetCommand(camp.Id, mode, new UnitSelection(SelectionSource?.Invoke() ?? []), Math.Max(0, MilitiaSource?.Invoke() ?? 0));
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

    // The fighters a campaign would take now: the selected ones, else the default ones (Core picks them again when it runs).
    private static List<EntityId> Fighters(CoreSimulation sim) => CampaignRules.FightersFor(sim, new UnitSelection(SelectionSource?.Invoke() ?? []));

    // Why the campaign with `aim` would be refused now, or null.
    private string? Refusal(CoreSimulation sim, AssaultMode aim) =>
        CampaignRules.WhyNot(sim, Settlement, FactionNames.AssaultModes[(int)aim], new UnitSelection(SelectionSource?.Invoke() ?? []));

    private string Why(CoreSimulation sim, AssaultMode aim) => Refusal(sim, aim) is { } why ? Tr("ui.campaign.refused." + why) : string.Empty;

    // What to ask before a march (P-127): a settlement that is not hostile (its relation and the cost), any burning; null for the rest.
    private string? Question(CoreSimulation sim, SettlementRecord camp)
    {
        bool destroy = Aim == AssaultMode.Destroy;
        string name = Tr("faction." + FactionIds.NameOf(sim.Content, camp.Faction) + ".name");
        int cost = RelationCost(sim, destroy ? sim.Content.Factions.DestroyReason : sim.Content.Factions.PlunderReason);
        string costText = cost.ToString("+0;−0;0", CultureInfo.InvariantCulture);
        if (!FactionRules.IsHostile(sim, FactionIds.Player, camp.Faction) && Aim != AssaultMode.Subjugate)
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
