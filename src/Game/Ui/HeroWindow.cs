using System.Text;
using Core.Content;
using Core.Heroes;
using Core.Sim;
using Game.Sim;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Ui;

/// <summary>
/// Window "Chief" (C; wave 5a, MOT-008…010, CON-014, CON-015, ADR 0026): the hero as chief — the title (the era), the level and the
/// fame towards the next one (the tooltip names every deed that brings fame and how much), the hero's numbers with where they come
/// from (the levels, the talents, the gear), the talent offered at a new level (one of two cards, each saying what it changes), the
/// talents taken, the nine gear slots (a click takes a piece off), the armory (a click puts a piece on) and the forge's blueprints
/// (a click orders the piece, the tooltip says why it cannot be ordered). Wave 5b (ADR 0027): the party's goal with its milestones
/// (the next one with its progress; the other goals to choose while the first milestone is not reached; the outcome, the ruin clock),
/// and the chief's decrees — each a card with its price, hours and effect, in force or resting with the hours left, or why it cannot
/// be proclaimed; the militia stands among them (its own price in people, asked before the call). The window only reads Core and
/// sends the chief's commands.
/// </summary>
public partial class HeroWindow : ToggleWindow
{
    private readonly StringBuilder _text = new();
    private readonly List<Button> _offer = [];
    private readonly List<Button> _slots = [];
    private readonly List<Button> _armory = [];
    private readonly List<Button> _forge = [];
    private readonly List<Button> _edicts = [];
    private readonly List<Button> _goals = [];
    private Label _header = null!;
    private ProgressBar _fame = null!;
    private Label _fameText = null!;
    private Label _stats = null!;
    private Label _offerHint = null!;
    private HBoxContainer _offerRow = null!;
    private Label _talents = null!;
    private GridContainer _slotGrid = null!;
    private HFlowContainer _armoryRow = null!;
    private Label _armoryEmpty = null!;
    private VBoxContainer _forgeList = null!;
    private Label _forgeStatus = null!;
    private ScrollContainer _scroll = null!;
    private Label _party = null!;
    private HFlowContainer _goalRow = null!;
    private Label _edictRule = null!;
    private VBoxContainer _edictList = null!;
    private Button _militia = null!;
    private ConfirmationDialog? _militiaQuestion;
    private long _shown = long.MinValue;
    private bool _languageDirty = true;

    /// <summary>True while a talent waits to be chosen (the window and the button glow).</summary>
    public bool TalentPending { get; private set; }

    /// <summary>The ids of the talents offered now (for the smoke test).</summary>
    public IReadOnlyList<string> OfferedTalents { get; private set; } = [];

    /// <summary>The header text (title, level, fame), for the smoke test.</summary>
    public string HeaderText => _header.Text;

    /// <summary>The text of the hero's numbers, for the smoke test.</summary>
    public string StatsText => _stats.Text;

    /// <summary>The button of the offered talent <paramref name="index"/> (for the smoke test).</summary>
    public Button OfferButton(int index) => _offer[index];

    /// <summary>The button of equipment slot <paramref name="index"/> (for the smoke test).</summary>
    public Button SlotButton(int index) => _slots[index];

    /// <summary>The text of the party's goal (goal, mode, milestones, outcome), for the smoke test.</summary>
    public string PartyText => _party.Text;

    /// <summary>The card of the decree <paramref name="index"/> of the data (for the smoke test).</summary>
    public Button EdictButton(int index) => _edicts[index];

    /// <summary>The militia's card among the decrees (for the smoke test).</summary>
    public Button MilitiaButton => _militia;

    /// <summary>The buttons of the other goals to choose (visible while the goal may change), for the smoke test.</summary>
    public IReadOnlyList<Button> GoalButtons => _goals;

    protected override string TitleKey => "ui.hero.title";

    protected override Key ToggleKey => Key.C;

    protected override Vector2 WindowSize => new(1000, 720);

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged)
        {
            _languageDirty = true;
        }
    }

    protected override void BuildContent(VBoxContainer column)
    {
        _scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var body = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        body.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        _scroll.AddChild(body);
        column.AddChild(_scroll);

        _header = UiKit.Label(string.Empty, 24);
        _header.ThemeTypeVariation = UiTheme.Heading;
        body.AddChild(_header);
        _fame = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new Vector2(0, 14), MouseFilter = MouseFilterEnum.Stop };
        body.AddChild(_fame);
        _fameText = UiKit.Label(string.Empty);
        _fameText.ThemeTypeVariation = UiTheme.Muted;
        _fameText.MouseFilter = MouseFilterEnum.Stop;
        body.AddChild(_fameText);
        _stats = UiKit.Label(string.Empty);
        _stats.MouseFilter = MouseFilterEnum.Stop;
        _stats.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddChild(_stats);
        body.AddChild(new HSeparator());

        // Wave 5b: the party's goal and the decrees, right under the chief's numbers (the levers of the ruler come first).
        body.AddChild(Heading("ui.hero.party"));
        _party = UiKit.Label(string.Empty);
        _party.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _party.MouseFilter = MouseFilterEnum.Stop;
        body.AddChild(_party);
        _goalRow = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore };
        body.AddChild(_goalRow);
        body.AddChild(new HSeparator());
        body.AddChild(Heading("ui.hero.edicts"));
        _edictRule = UiKit.Label(string.Empty);
        _edictRule.ThemeTypeVariation = UiTheme.Muted;
        _edictRule.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddChild(_edictRule);
        _edictList = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _edictList.AddThemeConstantOverride("separation", 4);
        body.AddChild(_edictList);
        _militia = EdictCard();
        _militia.Pressed += PressMilitia;
        _edictList.AddChild(_militia);
        body.AddChild(new HSeparator());

        body.AddChild(Heading("ui.hero.talents"));
        _offerHint = UiKit.Label(string.Empty);
        _offerHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddChild(_offerHint);
        _offerRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _offerRow.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        for (int i = 0; i < 2; i++)
        {
            int index = i;
            var card = new Button
            {
                ThemeTypeVariation = UiTheme.CardButton,
                FocusMode = FocusModeEnum.None,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 110),
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                ClipText = false,
            };
            card.Pressed += () => ChooseOffered(index);
            _offer.Add(card);
            _offerRow.AddChild(card);
        }

        body.AddChild(_offerRow);
        _talents = UiKit.Label(string.Empty);
        _talents.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddChild(_talents);
        body.AddChild(new HSeparator());

        body.AddChild(Heading("ui.hero.gear"));
        _slotGrid = new GridContainer { Columns = 3, MouseFilter = MouseFilterEnum.Ignore };
        _slotGrid.AddThemeConstantOverride("h_separation", UiTheme.SpaceS);
        _slotGrid.AddThemeConstantOverride("v_separation", 4);
        body.AddChild(_slotGrid);
        body.AddChild(Heading("ui.hero.armory"));
        _armoryEmpty = UiKit.Label("ui.hero.armory_empty");
        _armoryEmpty.ThemeTypeVariation = UiTheme.Muted;
        body.AddChild(_armoryEmpty);
        _armoryRow = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore };
        body.AddChild(_armoryRow);
        body.AddChild(new HSeparator());

        body.AddChild(Heading("ui.hero.forge"));
        _forgeStatus = UiKit.Label(string.Empty);
        _forgeStatus.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddChild(_forgeStatus);
        _forgeList = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        body.AddChild(_forgeList);
    }

    protected override void OnBound()
    {
        foreach (Button b in _slots.Concat(_armory).Concat(_forge).Concat(_edicts).Concat(_goals))
        {
            b.QueueFree();
        }

        _slots.Clear();
        _armory.Clear();
        _forge.Clear();
        _edicts.Clear();
        _goals.Clear();
        _shown = long.MinValue;
        _languageDirty = true;
    }

    protected override void Update(SimulationHost host)
    {
        CoreSimulation sim = host.Simulation;
        if (sim.World is not { } world)
        {
            return;
        }

        // Rebuild only when something the window shows changed (a cheap signature of the chief, the gear and the forge).
        long signature = Signature(sim, world);
        if (!_languageDirty && signature == _shown)
        {
            return;
        }

        _shown = signature;
        _languageDirty = false;
        FillHeader(sim);
        FillParty(sim, world);
        FillEdicts(sim, world);
        FillTalents(sim, world);
        FillGear(sim, world);
        FillForge(sim, world);
    }

    // ------------------------------------------------------------ header and numbers

    private void FillHeader(CoreSimulation sim)
    {
        ChiefBalanceDef chief = sim.Content.Chief;
        int level = ChiefRules.Level(sim);
        int fame = ChiefRules.Fame(sim);
        int next = ChiefRules.FameForNext(sim);
        string title = Tr("title.ruler." + ChiefRules.Title(sim).Id);
        _header.Text = BuildingText.Format(this, "ui.hero.header", title, level, chief.MaxLevel);
        int from = chief.LevelFame[level - 1];
        _fame.MinValue = from;
        _fame.MaxValue = next < 0 ? Math.Max(from + 1, fame) : next;
        _fame.Value = next < 0 ? _fame.MaxValue : fame;
        _fameText.Text = next < 0 ? BuildingText.Format(this, "ui.hero.fame_top", fame) : BuildingText.Format(this, "ui.hero.fame", fame, next);
        string deeds = FameTip(chief.Fame);
        _fame.TooltipText = deeds;
        _fameText.TooltipText = deeds;

        HeroBonus bonus = ChiefRules.Bonus(sim);
        Hero hero = sim.World!.Heroes.Get(sim.World.HeroEntity);
        _stats.Text = BuildingText.Format(this, "ui.hero.stats", hero.Attack + bonus.Attack, hero.Defense + bonus.Defense,
            ChiefRules.HeroMaxHealth(sim, hero), sim.Content.Fog.HeroDay + bonus.Sight, 100 + (bonus.SpeedPermille / 10));
        _stats.TooltipText = StatsTip(sim, hero, bonus, level);
    }

    // Every deed of the data and its fame (the tooltip of the bar).
    private string FameTip(FameDef fame)
    {
        _text.Clear();
        _text.Append(Tr("ui.hero.fame_rule")).Append('\n');
        foreach ((string key, int amount) in new[]
                 {
                     ("raid", fame.RaidRepelled), ("place", fame.PlaceTaken), ("place_defended", fame.PlaceDefended), ("point", fame.PointOpened),
                     ("resident", fame.ResidentArrived), ("camp_plundered", fame.CampPlundered), ("camp_destroyed", fame.CampDestroyed),
                 })
        {
            _text.Append(BuildingText.Format(this, "ui.hero.deed." + key, amount)).Append('\n');
        }

        _text.Append(BuildingText.Format(this, "ui.hero.deed.deal", fame.BigDeal, fame.BigDealGold, fame.BigDealsPerDay));
        return _text.ToString();
    }

    // Where the numbers come from: the hero's own, the levels, the talents, the gear.
    private string StatsTip(CoreSimulation sim, Hero hero, HeroBonus bonus, int level)
    {
        LevelGainDef gain = sim.Content.Chief.PerLevel;
        int gearAttack = 0;
        int gearDefense = 0;
        int gearHealth = 0;
        foreach (GearDef g in GearRules.Worn(sim))
        {
            gearAttack += g.Attack;
            gearDefense += g.Defense;
            gearHealth += g.Health;
        }

        int levels = level - 1;
        _text.Clear();
        _text.Append(BuildingText.Format(this, "ui.hero.tip.base", hero.Attack, hero.Defense, hero.Health)).Append('\n');
        _text.Append(BuildingText.Format(this, "ui.hero.tip.levels", levels, gain.Attack * levels, gain.Defense * levels, gain.Health * levels)).Append('\n');
        _text.Append(BuildingText.Format(this, "ui.hero.tip.talents", bonus.Attack - (gain.Attack * levels) - gearAttack, bonus.Defense - (gain.Defense * levels) - gearDefense,
            bonus.Health - (gain.Health * levels) - gearHealth)).Append('\n');
        _text.Append(BuildingText.Format(this, "ui.hero.tip.gear", gearAttack, gearDefense, gearHealth));
        return _text.ToString();
    }

    // ------------------------------------------------------------ the party's goal (wave 5b)

    private void FillParty(CoreSimulation sim, GameWorld world)
    {
        PartyGoalDef goal = PartyRules.Goal(sim);
        PartyModeDef mode = PartyRules.Mode(sim);
        ChiefState chief = world.Chief;
        _text.Clear();
        _text.Append(BuildingText.Format(this, "ui.hero.party_line", Tr("goal.party." + goal.Id + ".title"), Tr("party.mode." + mode.Id + ".name"))).Append('\n');
        for (int i = 0; i < goal.Milestones.Count; i++)
        {
            MilestoneDef m = goal.Milestones[i];
            string title = Tr("goal." + m.Id + ".title");
            if (i < chief.Milestone)
            {
                _text.Append(BuildingText.Format(this, "ui.hero.milestone_done", title));
            }
            else if (i == chief.Milestone && chief.Outcome == PartyRules.None)
            {
                MilestoneProgress progress = PartyRules.Progress(sim, m);
                string count = progress.Target > 1 ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"  {Math.Min(progress.Current, progress.Target)}/{progress.Target}") : string.Empty;
                _text.Append(BuildingText.Format(this, "ui.hero.milestone_next", title, count)).Append(" — ").Append(Tr("goal." + m.Id + ".why"));
            }
            else
            {
                _text.Append(BuildingText.Format(this, "ui.hero.milestone_later", title));
            }

            _text.Append('\n');
        }

        long day = chief.OutcomeTick < 0 ? 0 : (chief.OutcomeTick / sim.Calendar.TicksPerDay) + 1;
        if (chief.Outcome == PartyRules.Victory)
        {
            _text.Append(BuildingText.Format(this, "ui.hero.party_won", day)).Append('\n');
        }
        else if (chief.Outcome == PartyRules.Defeat)
        {
            _text.Append(BuildingText.Format(this, "ui.hero.party_lost", day)).Append('\n');
        }
        else if (PartyRules.RuinDaysLeft(sim) is var left and >= 0)
        {
            _text.Append(BuildingText.Format(this, "ui.hero.ruin", Math.Max(1, left))).Append('\n');
        }

        if (chief.Setbacks > 0)
        {
            _text.Append(BuildingText.Format(this, "ui.hero.setbacks", chief.Setbacks));
        }

        _party.Text = _text.ToString().TrimEnd('\n');
        _party.TooltipText = Tr("goal.party." + goal.Id + ".desc") + "\n\n" + Tr("party.mode." + mode.Id + ".desc");
        _party.ThemeTypeVariation = chief.Outcome == PartyRules.Defeat || PartyRules.RuinDaysLeft(sim) >= 0 ? UiTheme.WarnText : string.Empty;

        // The other goals, while the goal may still change.
        PartyGoalDef[] others = [.. sim.Content.Chief.Goals.Where(g => g.Id != goal.Id)];
        while (_goals.Count < others.Length)
        {
            var b = new Button { FocusMode = FocusModeEnum.None, TooltipText = "ui.hero.goal_choose_tip" };
            int index = _goals.Count;
            b.Pressed += () => ChooseGoal(index);
            _goals.Add(b);
            _goalRow.AddChild(b);
        }

        bool canChoose = PartyRules.CanChooseGoal(sim);
        for (int i = 0; i < _goals.Count; i++)
        {
            _goals[i].Visible = canChoose && i < others.Length;
            if (i < others.Length)
            {
                _goals[i].Text = BuildingText.Format(this, "ui.hero.goal_choose", Tr("goal.party." + others[i].Id + ".title"));
                _goals[i].TooltipText = Tr("goal.party." + others[i].Id + ".desc") + "\n" + Tr("ui.hero.goal_choose_tip");
            }
        }
    }

    private void ChooseGoal(int index)
    {
        if (Host is not { IsRunning: true } host)
        {
            return;
        }

        CoreSimulation sim = host.Simulation;
        PartyGoalDef goal = PartyRules.Goal(sim);
        PartyGoalDef[] others = [.. sim.Content.Chief.Goals.Where(g => g.Id != goal.Id)];
        if (index < others.Length)
        {
            Send(new ChooseGoalCommand(others[index].Id));
        }
    }

    // ------------------------------------------------------------ decrees (wave 5b)

    private void FillEdicts(CoreSimulation sim, GameWorld world)
    {
        ChiefBalanceDef rules = sim.Content.Chief;
        _edictRule.Text = BuildingText.Format(this, "ui.hero.edicts_rule", rules.EdictsInForce);
        while (_edicts.Count < rules.Edicts.Count)
        {
            Button b = EdictCard();
            int index = _edicts.Count;
            b.Pressed += () => Issue(index);
            _edicts.Add(b);
            _edictList.AddChild(b);
        }

        long perHour = EdictRules.TicksPerHour(sim);
        for (int i = 0; i < rules.Edicts.Count; i++)
        {
            EdictDef edict = rules.Edicts[i];
            Button b = _edicts[i];
            EdictRefusal refusal = EdictRules.Check(sim, edict.Id);
            string state = string.Empty;
            if (EdictRules.RecordOf(sim, edict.Id) is { } record)
            {
                state = EdictRules.InForce(sim, record)
                    ? BuildingText.Format(this, "ui.hero.edict_in_force", Math.Max(1, (record.UntilTick - sim.Tick + perHour - 1) / perHour))
                    : BuildingText.Format(this, "ui.hero.edict_resting", Math.Max(1, (EdictRules.RestUntil(sim, record) - sim.Tick + perHour - 1) / perHour));
            }

            b.Text = BuildingText.Format(this, "ui.hero.edict_card", Tr("edict." + edict.Id + ".name"), edict.Gold, edict.Hours, Tr("edict." + edict.Id + ".desc"))
                + (state.Length > 0 ? "\n" + state : string.Empty);
            b.Disabled = refusal is not (EdictRefusal.None or EdictRefusal.InForce); // a decree in force stays lit, not greyed
            b.ButtonPressed = refusal == EdictRefusal.InForce;
            b.TooltipText = refusal == EdictRefusal.None ? Tr("ui.hero.edict_ready") : Tr("ui.hero.edict_refusal." + EdictRules.RefusalNames[(int)refusal]);
        }

        // The militia (wave 2b, ADR 0023): its own command, shown among the decrees (К33); its price is in people, asked before the call.
        Core.Combat.MilitiaState? militia = world.Combat.Militia;
        _edictList.MoveChild(_militia, _edictList.GetChildCount() - 1);
        _militia.Text = militia is null ? Tr("ui.hero.edict_militia") : BuildingText.Format(this, "ui.hero.edict_militia_dismiss", militia.Members.Count);
        _militia.ButtonPressed = militia is not null;
        _militia.Disabled = militia is null && Core.Raids.AlarmRules.QuoteMilitia(sim).Refusal is not null;
        _militia.TooltipText = militia is null ? (_militia.Disabled ? "ui.raid.militia_too_few" : "ui.raid.militia_tooltip") : "ui.raid.militia_dismiss_tooltip";
    }

    private void Issue(int index)
    {
        if (Host is { IsRunning: true } host && index < host.Simulation.Content.Chief.Edicts.Count)
        {
            string id = host.Simulation.Content.Chief.Edicts[index].Id;
            if (EdictRules.Check(host.Simulation, id) == EdictRefusal.None)
            {
                Send(new IssueEdictCommand(id));
            }
            else
            {
                _shown = long.MinValue; // a lit card pressed again: back to its state at the next update
            }
        }
    }

    /// <summary>Scrolls the window to the decrees (the screenshots).</summary>
    public void ShowEdicts() => _scroll.EnsureControlVisible(_edictList);

    // The militia's card: dismissed at once while it stands; otherwise the question with its price, as at the raid's bell.
    private void PressMilitia()
    {
        if (Host is not { IsRunning: true } host || host.Simulation.World is not { } world)
        {
            return;
        }

        if (world.Combat.Militia is not null)
        {
            host.Send(new CallMilitiaCommand(false));
            return;
        }

        Core.Raids.MilitiaQuote quote = Core.Raids.AlarmRules.QuoteMilitia(host.Simulation);
        if (quote.Refusal is not null)
        {
            host.ShowToast(Tr("ui.raid.militia_too_few"));
            return;
        }

        if (_militiaQuestion is not null && IsInstanceValid(_militiaQuestion))
        {
            _militiaQuestion.QueueFree();
        }

        _militiaQuestion = UiKit.AskText(this, RaidPanel.PriceText(host.Simulation, quote, k => Tr(k)), () => Host?.Send(new CallMilitiaCommand(true)));
    }

    private static Button EdictCard()
    {
        var b = new Button
        {
            FocusMode = FocusModeEnum.None,
            ToggleMode = true,
            Alignment = HorizontalAlignment.Left,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            ClipText = false,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 52),
        };
        return b;
    }

    // ------------------------------------------------------------ talents

    private void FillTalents(CoreSimulation sim, GameWorld world)
    {
        IReadOnlyList<TalentDef> offer = ChiefRules.Offer(sim);
        OfferedTalents = [.. offer.Select(t => t.Id)];
        TalentPending = offer.Count > 0;
        for (int i = 0; i < _offer.Count; i++)
        {
            Button card = _offer[i];
            card.Visible = i < offer.Count;
            if (i < offer.Count)
            {
                TalentDef t = offer[i];
                card.Text = Tr("ui.hero.branch." + t.Branch) + " · " + Tr("talent." + t.Id + ".name") + "\n" + Tr("talent." + t.Id + ".desc");
                card.TooltipText = Tr("talent." + t.Id + ".style");
            }
        }

        int next = ChiefRules.FameForNext(sim);
        _offerHint.Text = offer.Count > 0
            ? BuildingText.Format(this, "ui.hero.offer", ChiefRules.PendingChoices(sim))
            : next < 0 ? Tr("ui.hero.offer_none") : BuildingText.Format(this, "ui.hero.offer_next", ChiefRules.Level(sim) + 1, next - ChiefRules.Fame(sim));
        _offerHint.ThemeTypeVariation = offer.Count > 0 ? UiTheme.GoodText : UiTheme.Muted;

        _text.Clear();
        if (world.Chief.Talents.Count == 0)
        {
            _text.Append(Tr("ui.hero.talents_none"));
        }

        foreach (DefId id in world.Chief.Talents)
        {
            TalentDef t = sim.Content.Get<TalentDef>(id);
            _text.Append("• ").Append(Tr("talent." + t.Id + ".name")).Append(" — ").Append(Tr("talent." + t.Id + ".desc")).Append('\n');
        }

        _talents.Text = _text.ToString().TrimEnd('\n');
    }

    private void ChooseOffered(int index)
    {
        if (Host is not { IsRunning: true } host || index >= OfferedTalents.Count)
        {
            return;
        }

        host.Send(new ChooseTalentCommand(OfferedTalents[index]));
    }

    // ------------------------------------------------------------ gear

    private void FillGear(CoreSimulation sim, GameWorld world)
    {
        IReadOnlyList<string> names = sim.Content.Hero.EquipmentSlots;
        while (_slots.Count < names.Count)
        {
            int slot = _slots.Count;
            Button b = GearButton();
            b.Pressed += () => Send(new UnequipGearCommand(slot));
            _slots.Add(b);
            _slotGrid.AddChild(b);
        }

        for (int i = 0; i < names.Count; i++)
        {
            GearDef? worn = GearRules.WornIn(sim, i);
            Button b = _slots[i];
            string slotName = Tr("ui.hero.slot." + names[i]);
            b.Text = worn is null ? slotName + ": " + Tr("ui.hero.slot_empty") : slotName + ": " + Tr("gear." + worn.Id + ".name");
            b.Icon = worn is null ? null : UiTheme.Piece(UiAtlasLayout.GearIconId(worn.Id));
            b.Disabled = worn is null;
            b.TooltipText = worn is null ? Tr("ui.hero.slot_empty_tip") : GearTip(worn) + "\n" + Tr("ui.hero.slot_take_off");
        }

        IReadOnlyList<DefId> armory = world.Chief.Armory;
        _armoryEmpty.Visible = armory.Count == 0;
        while (_armory.Count < armory.Count)
        {
            int index = _armory.Count;
            Button b = GearButton();
            b.Pressed += () => PutOn(index);
            _armory.Add(b);
            _armoryRow.AddChild(b);
        }

        for (int i = 0; i < _armory.Count; i++)
        {
            Button b = _armory[i];
            b.Visible = i < armory.Count;
            if (i < armory.Count)
            {
                GearDef gear = sim.Content.Get<GearDef>(armory[i]);
                b.Text = Tr("gear." + gear.Id + ".name");
                b.Icon = UiTheme.Piece(UiAtlasLayout.GearIconId(gear.Id));
                b.TooltipText = GearTip(gear) + "\n" + Tr("ui.hero.armory_put_on");
            }
        }
    }

    private Button GearButton()
    {
        var b = new Button { FocusMode = FocusModeEnum.None, Alignment = HorizontalAlignment.Left, ExpandIcon = false, CustomMinimumSize = new Vector2(300, 40) };
        b.AddThemeConstantOverride("icon_max_width", 32);
        return b;
    }

    // What a piece adds: Attack, Defense, health, sight, speed (only what it has).
    private string GearTip(GearDef gear)
    {
        var parts = new List<string>(5);
        if (gear.Attack != 0)
        {
            parts.Add(BuildingText.Format(this, "ui.hero.gear.attack", gear.Attack));
        }

        if (gear.Defense != 0)
        {
            parts.Add(BuildingText.Format(this, "ui.hero.gear.defense", gear.Defense));
        }

        if (gear.Health != 0)
        {
            parts.Add(BuildingText.Format(this, "ui.hero.gear.health", gear.Health));
        }

        if (gear.Sight != 0)
        {
            parts.Add(BuildingText.Format(this, "ui.hero.gear.sight", gear.Sight));
        }

        if (gear.SpeedPermille != 0)
        {
            parts.Add(BuildingText.Format(this, "ui.hero.gear.speed", gear.SpeedPermille / 10));
        }

        return Tr("gear." + gear.Id + ".name") + ": " + string.Join(", ", parts);
    }

    // The armory's piece goes into its first empty fitting slot, else in place of the fitting slot's worst piece.
    private void PutOn(int index)
    {
        if (Host is not { IsRunning: true } host || host.Simulation.World is not { } world || index >= world.Chief.Armory.Count)
        {
            return;
        }

        CoreSimulation sim = host.Simulation;
        GearDef gear = sim.Content.Get<GearDef>(world.Chief.Armory[index]);
        IReadOnlyList<string> names = sim.Content.Hero.EquipmentSlots;
        int target = -1;
        long worst = long.MaxValue;
        for (int i = 0; i < names.Count; i++)
        {
            if (!GearSlots.Fits(gear.Slot, names[i]))
            {
                continue;
            }

            GearDef? worn = GearRules.WornIn(sim, i);
            long score = worn?.ScoreBy(sim.Content.Chief.GearScore) ?? long.MinValue;
            if (score < worst)
            {
                (target, worst) = (i, score);
            }
        }

        if (target >= 0)
        {
            Send(new EquipGearCommand(gear.Id, target));
        }
    }

    // ------------------------------------------------------------ forge

    private void FillForge(CoreSimulation sim, GameWorld world)
    {
        long ticksPerHour = Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        _forgeStatus.Text = world.Chief.ForgeOrders.Count > 0
            ? BuildingText.Format(this, "ui.hero.forge_working", Tr("gear." + sim.Content.Get(world.Chief.ForgeOrders[0].Gear).Id + ".name"),
                Math.Max(1, (world.Chief.ForgeOrders[0].ReadyTick - sim.Tick + ticksPerHour - 1) / ticksPerHour))
            : world.Chief.Blueprints.Count == 0 ? Tr("ui.hero.forge_none") : Tr("ui.hero.forge_idle");

        IReadOnlyList<DefId> blueprints = world.Chief.Blueprints;
        while (_forge.Count < blueprints.Count)
        {
            int index = _forge.Count;
            Button b = GearButton();
            b.Pressed += () => OrderForge(index);
            _forge.Add(b);
            _forgeList.AddChild(b);
        }

        for (int i = 0; i < _forge.Count; i++)
        {
            Button b = _forge[i];
            b.Visible = i < blueprints.Count;
            if (i >= blueprints.Count)
            {
                continue;
            }

            GearDef gear = sim.Content.Get<GearDef>(blueprints[i]);
            ForgeRefusal refusal = GearRules.CheckForge(sim, gear.Id);
            b.Text = BuildingText.Format(this, "ui.hero.forge_order", Tr("gear." + gear.Id + ".name"), BuildingText.FormatItems(this, sim.Content, gear.Forge!.Cost), gear.Forge.Hours);
            b.Icon = UiTheme.Piece(UiAtlasLayout.GearIconId(gear.Id));
            b.Disabled = refusal != ForgeRefusal.None;
            b.TooltipText = GearTip(gear) + "\n" + (refusal == ForgeRefusal.None
                ? Tr("ui.hero.forge_ready")
                : Tr("ui.hero.forge_refusal." + ForgeGearCommand.RefusalNames[(int)refusal]));
        }
    }

    private void OrderForge(int index)
    {
        if (Host is { IsRunning: true } host && host.Simulation.World is { } world && index < world.Chief.Blueprints.Count)
        {
            Send(new ForgeGearCommand(host.Simulation.Content.Get(world.Chief.Blueprints[index]).Id));
        }
    }

    // ------------------------------------------------------------ helpers

    private void Send(ISimCommand command)
    {
        if (Host is { IsRunning: true } host)
        {
            host.Send(command);
        }
    }

    private static Label Heading(string key)
    {
        Label label = UiKit.Label(key);
        label.ThemeTypeVariation = UiTheme.Heading;
        return label;
    }

    // A hash of what the window shows (no allocation).
    private static long Signature(CoreSimulation sim, GameWorld world)
    {
        ChiefState chief = world.Chief;
        long gear = 0;
        if (world.Inventories.TryGet(world.HeroEntity, out Inventory inventory))
        {
            foreach (ItemSlot slot in inventory.Equipment)
            {
                gear = (gear * 31) + slot.Item.Value;
            }
        }

        long forge = chief.ForgeOrders.Count == 0 ? -1 : chief.ForgeOrders[0].ReadyTick - sim.Tick;
        long hours = forge < 0 ? -1 : forge / Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        // The storages' ingots decide the forge's buttons too: the tick in steps of 100 refreshes those now and then.
        long hash = chief.Fame;
        hash = (hash * 1_000_003) ^ chief.Talents.Count;
        hash = (hash * 1_000_003) ^ gear;
        hash = (hash * 1_000_003) ^ chief.Armory.Count;
        hash = (hash * 1_000_003) ^ chief.Blueprints.Count;
        hash = (hash * 1_000_003) ^ hours;
        hash = (hash * 1_000_003) ^ world.ReachedEra.Value;
        hash = (hash * 1_000_003) ^ world.Treasury;
        // Wave 5b: the decrees (count, and their hours through the tick below), the goal, the milestones, the outcome, the militia.
        hash = (hash * 1_000_003) ^ chief.Edicts.Count;
        hash = (hash * 1_000_003) ^ chief.Milestone;
        hash = (hash * 1_000_003) ^ chief.Goal.Length;
        hash = (hash * 1_000_003) ^ chief.Outcome.Length;
        hash = (hash * 1_000_003) ^ (world.Combat.Militia?.Members.Count ?? -1);
        return (hash * 1_000_003) ^ (sim.Tick / 100);
    }
}
