using System.Text;
using Core.Buildings;
using Core.Content;
using Core.Heroes;
using Core.Sim;
using Game.Cinema;
using Game.Sim;
using Game.Ui.Card;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;
using CultureInfo = System.Globalization.CultureInfo;

namespace Game.Ui;

/// <summary>
/// The hub «Вождь» (C; UI v2 wave 5, CONTROLS §3, mockup 07_hero; iteration 2 В12, wave 5a MOT-008…010, CON-014, CON-015, ADR 0026, wave
/// 5b ADR 0027): one page and the chronicle. The page has three zones under the road of the party's goal (its milestones as stations:
/// passed, the next with its progress, the later ones; the outcome, the ruin clock and, while it may still change, the other goals).
/// Left, the hero: the title and the level with the fame towards the next one (the tooltip names every deed and how much), the portrait
/// between the equipment slots (a click takes a piece off), the armory under it (a click puts a piece on) and the forge's blueprints (a
/// click orders, the tooltip says why not). Middle, the chief's strength as tiles (attack, defence, health, sight, step — the tooltip
/// says where each comes from), the charter of the town hall in force, and the chronicle's last lines. Right, the decrees as scrolls (the
/// price, the hours and what it does; in force or resting with the hours left, or why it cannot be proclaimed) with the militia last.
/// Below, the talents as cards: those taken, the two offered at a new level (a click takes one), those still to come. The tab «Летопись»
/// (H) holds the <see cref="ChroniclePane"/> with its «Вести» and «Письма». The window only reads Core and sends the chief's commands.
/// </summary>
public partial class HeroWindow : KitWindow
{
    /// <summary>Tab of the chief.</summary>
    public const int ChiefTab = 0;

    /// <summary>Tab of the chronicle.</summary>
    public const int ChronicleTab = 1;

    // Lines of the chronicle the chief's page shows.
    private const int RecentLines = 3;

    private static readonly string[] _tabKeys = ["ui.hero.tab.chief", "ui.hero.tab.chronicle"];

    private readonly StringBuilder _text = new();
    private readonly List<Button> _offer = [];
    private readonly List<Button> _slots = [];
    private readonly List<Button> _armory = [];
    private readonly List<Button> _forge = [];
    private readonly List<Button> _edicts = [];
    private readonly List<Button> _goals = [];
    private readonly List<Control> _taken = [];
    private readonly List<Control> _stations = [];
    private readonly Label[] _statValues = new Label[5];
    private readonly Label[] _statNames = new Label[5];
    private VBoxContainer _chiefPage = null!;
    private ChroniclePane _chronicle = null!;
    private Label _header = null!;
    private Bar _fame = null!;
    private Label _fameText = null!;
    private HFlowContainer _statRow = null!;
    private Label _charter = null!;
    private Label _offerHint = null!;
    private HBoxContainer _talentRow = null!;
    private Label _later = null!;
    private VBoxContainer _slotsLeft = null!;
    private VBoxContainer _slotsRight = null!;
    private HFlowContainer _armoryRow = null!;
    private Label _armoryEmpty = null!;
    private VBoxContainer _forgeList = null!;
    private Label _forgeStatus = null!;
    private Label _goalTitle = null!;
    private Label _goalStep = null!;
    private HBoxContainer _road = null!;
    private Label _party = null!;
    private Label _goalHint = null!;
    private HFlowContainer _goalRow = null!;
    private Label _edictRule = null!;
    private VBoxContainer _edictList = null!;
    private Label _recent = null!;
    private Button _militia = null!;
    private ConfirmationDialog? _militiaQuestion;
    private ConfirmationDialog? _goalQuestion;
    private long _shown = long.MinValue;
    private int _recentShown = -1;
    private bool _languageDirty = true;

    /// <summary>True while a talent waits to be chosen (the window and the button glow).</summary>
    public bool TalentPending { get; private set; }

    /// <summary>The ids of the talents offered now (for the smoke test).</summary>
    public IReadOnlyList<string> OfferedTalents { get; private set; } = [];

    /// <summary>The header text (title, level, fame), for the smoke test.</summary>
    public string HeaderText => _header.Text;

    /// <summary>The text of the hero's numbers (the tiles' numbers and names), for the smoke test.</summary>
    public string StatsText => string.Join(", ", _statValues.Zip(_statNames, (v, n) => Tr(n.Text) + " " + v.Text));

    /// <summary>The text of the charter in force (or why there is none), for the smoke test.</summary>
    public string CharterText => _charter.Text;

    /// <summary>The button of the offered talent <paramref name="index"/> (for the smoke test).</summary>
    public Button OfferButton(int index) => _offer[index];

    /// <summary>The button of equipment slot <paramref name="index"/> (for the smoke test).</summary>
    public Button SlotButton(int index) => _slots[index];

    /// <summary>The text of the party's goal (goal, mode, milestones, outcome), for the smoke test.</summary>
    public string PartyText => _party.TooltipText + (_party.Text.Length > 0 ? "\n" + _party.Text : string.Empty);

    /// <summary>The card of the decree <paramref name="index"/> of the data (for the smoke test).</summary>
    public Button EdictButton(int index) => _edicts[index];

    /// <summary>The militia's card among the decrees (for the smoke test).</summary>
    public Button MilitiaButton => _militia;

    /// <summary>The buttons of the other goals to choose (visible while the goal may change), for the smoke test.</summary>
    public IReadOnlyList<Button> GoalButtons => _goals;

    /// <summary>The chronicle of the tab «Летопись».</summary>
    public ChroniclePane Chronicle => _chronicle;

    /// <summary>The tab shown now (0 the chief, 1 the chronicle).</summary>
    public int CurrentTab { get; private set; }

    /// <summary>Raised when the player chose a tab in the head (the hub's router follows it).</summary>
    public event Action<int>? TabShown;

    /// <inheritdoc/>
    protected override WindowClass Class => WindowClass.Hub;

    /// <inheritdoc/>
    protected override string TitleKey => "ui.hero.title";

    /// <inheritdoc/>
    protected override string? HeadKey => "C";

    /// <inheritdoc/>
    protected override Key ToggleKey => Key.C;

    /// <inheritdoc/>
    protected override Texture2D? HeadIcon => WorkshopUi.WindowIcon("hero");

    /// <inheritdoc/>
    protected override IReadOnlyList<string> TabKeys => _tabKeys;

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged)
        {
            _languageDirty = true;
        }
    }

    /// <summary>Shows the tab <paramref name="index"/> (0 the chief, 1 the chronicle).</summary>
    public void ShowTab(int index)
    {
        if (index < ChiefTab || index > ChronicleTab)
        {
            return;
        }

        CurrentTab = index;
        Tabs?.Select(index);
        _chiefPage.Visible = index == ChiefTab;
        _chronicle.Visible = index == ChronicleTab;
        if (IsOpen)
        {
            Refresh();
            _chronicle.Refresh();
        }
    }

    /// <summary>Shows the decrees (the screenshots): they are on the chief's page.</summary>
    public void ShowEdicts() => ShowTab(ChiefTab);

    /// <summary>Opens the hub on the chronicle's tab <paramref name="tab"/> («Вести» or «Письма»).</summary>
    public void OpenChronicle(int tab)
    {
        Open();
        ShowTab(ChronicleTab);
        _chronicle.ShowTab(tab);
    }

    /// <inheritdoc/>
    protected override void BuildBody(VBoxContainer body, HBoxContainer footer)
    {
        ArgumentNullException.ThrowIfNull(body);
        body.SizeFlagsVertical = SizeFlags.ExpandFill;
        _chiefPage = new VBoxContainer { Name = "ChiefPage", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.LooseColumn };
        body.AddChild(_chiefPage);
        BuildRoad(_chiefPage);
        _chiefPage.AddChild(new HSeparator { MouseFilter = MouseFilterEnum.Ignore });
        var zones = new HBoxContainer { Name = "Zones", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.LooseColumn };
        _chiefPage.AddChild(zones);
        zones.AddChild(BuildDoll());
        zones.AddChild(new VSeparator { MouseFilter = MouseFilterEnum.Ignore });
        zones.AddChild(BuildStrength());
        zones.AddChild(new VSeparator { MouseFilter = MouseFilterEnum.Ignore });
        zones.AddChild(BuildEdicts());
        _chiefPage.AddChild(new HSeparator { MouseFilter = MouseFilterEnum.Ignore });
        BuildTalents(_chiefPage);

        _chronicle = new ChroniclePane { Name = "Chronicle", SizeFlagsVertical = SizeFlags.ExpandFill };
        _chronicle.OpenHub = () => OpenChronicle(_chronicle.Tab);
        _chronicle.CloseHub = Close;
        body.AddChild(_chronicle);
        TabChosen += index =>
        {
            ShowTab(index);
            TabShown?.Invoke(index);
        };
        ShowTab(ChiefTab);
    }

    // The road of the party's goal: its title and the milestone reached, the stations, then the outcome lines and the other goals.
    private void BuildRoad(VBoxContainer page)
    {
        var head = new HBoxContainer { Name = "GoalHead", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        head.AddChild(Caps("ui.hero.goal"));
        _goalTitle = UiTheme.Label(string.Empty, UiTheme.Heading);
        _goalTitle.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _goalTitle.MouseFilter = MouseFilterEnum.Stop;
        head.AddChild(_goalTitle);
        _goalStep = UiTheme.Label(string.Empty, UiTheme.Muted);
        _goalStep.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _goalStep.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(_goalStep);
        page.AddChild(head);
        _road = new HBoxContainer { Name = "Road", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.LooseColumn };
        page.AddChild(_road);
        _party = UiTheme.Label(string.Empty, UiTheme.Muted);
        _party.Name = "PartyLine";
        _party.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _party.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _party.MouseFilter = MouseFilterEnum.Stop;
        page.AddChild(_party);
        _goalHint = UiTheme.Label("ui.hero.goal_hint", UiTheme.Muted);
        _goalHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        page.AddChild(_goalHint);
        _goalRow = new HFlowContainer { Name = "Goals", MouseFilter = MouseFilterEnum.Ignore };
        page.AddChild(_goalRow);
    }

    // The hero: title, level and fame; the portrait between the slots; the armory and the forge.
    private VBoxContainer BuildDoll()
    {
        var doll = new VBoxContainer { Name = "Doll", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, CustomMinimumSize = new Vector2(Tok.BuildingCardWidth, 0) };
        _header = UiTheme.Label(string.Empty, UiTheme.Heading);
        _header.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        doll.AddChild(_header);
        var fame = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        _fame = new Bar("HeroFame", BarKind.Neutral) { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Stop };
        fame.AddChild(_fame);
        _fameText = UiTheme.Label(string.Empty, UiTheme.Muted);
        _fameText.MouseFilter = MouseFilterEnum.Stop;
        _fameText.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        fame.AddChild(_fameText);
        doll.AddChild(fame);

        var body = new HBoxContainer { Name = "Body", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        _slotsLeft = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _slotsRight = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var portrait = new TextureRect
        {
            Name = "Portrait",
            Texture = PortraitAtlas.Hero(),
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            CustomMinimumSize = new Vector2(Tok.IconXl * 2, Tok.IconXl * 2),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        body.AddChild(_slotsLeft);
        body.AddChild(portrait);
        body.AddChild(_slotsRight);
        doll.AddChild(body);

        doll.AddChild(Caps("ui.hero.armory"));
        _armoryEmpty = UiTheme.Label("ui.hero.armory_empty", UiTheme.Muted);
        doll.AddChild(_armoryEmpty);
        _armoryRow = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore };
        doll.AddChild(_armoryRow);
        doll.AddChild(Caps("ui.hero.forge"));
        _forgeStatus = UiTheme.Label(string.Empty, UiTheme.Muted);
        _forgeStatus.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        doll.AddChild(_forgeStatus);
        _forgeList = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        doll.AddChild(_forgeList);
        return doll;
    }

    // The middle: the strength as tiles, the charter, the chronicle's last lines.
    private VBoxContainer BuildStrength()
    {
        var middle = new VBoxContainer { Name = "Strength", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        middle.AddChild(Caps("ui.hero.strength"));
        _statRow = new HFlowContainer { Name = "Stats", MouseFilter = MouseFilterEnum.Stop }; // the tiles wrap on a narrow canvas (Inter, 1280×720)
        Texture2D?[] icons =
        [
            IconTextures.State("sword"), IconTextures.State("shield"), IconTextures.State("health"),
            IconTextures.Of(IconAtlas.Icons is { } map ? IconsFile.Lookup(map.Layers, "view") : null), IconTextures.Of(IconAtlas.OrderIcon("march")),
        ];
        string[] names = ["ui.hero.stat.attack", "ui.hero.stat.defense", "ui.hero.stat.health", "ui.hero.stat.sight", "ui.hero.stat.step"];
        for (int i = 0; i < names.Length; i++)
        {
            var tile = new KitPanel("Stat" + i.ToString(CultureInfo.InvariantCulture), PanelKind.Inset) { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
            column.AddChild(new TextureRect
            {
                Texture = icons[i],
                MouseFilter = MouseFilterEnum.Ignore,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                TextureFilter = TextureFilterEnum.Nearest,
                CustomMinimumSize = new Vector2(Tok.IconM, Tok.IconM),
            });
            _statValues[i] = UiTheme.Label(string.Empty, UiTheme.AccentNumbers, HorizontalAlignment.Center);
            _statValues[i].AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            _statNames[i] = UiTheme.Label(names[i], UiTheme.Muted, HorizontalAlignment.Center);
            column.AddChild(_statValues[i]);
            column.AddChild(_statNames[i]);
            tile.AddChild(column);
            _statRow.AddChild(tile);
        }

        middle.AddChild(_statRow);
        middle.AddChild(Caps("ui.hero.charter"));
        _charter = UiTheme.Label(string.Empty);
        _charter.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _charter.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        middle.AddChild(_charter);
        var recentHead = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        Label recentTitle = Caps("ui.hero.recent");
        recentTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        recentHead.AddChild(recentTitle);
        var all = new KitButton("HeroChronicle", ButtonKind.Ghost, "ui.hero.recent.all");
        all.SetKey("H");
        all.Pressed += () => ShowTab(ChronicleTab);
        recentHead.AddChild(all);
        middle.AddChild(recentHead);
        _recent = UiTheme.Label(string.Empty);
        _recent.Name = "Recent";
        _recent.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _recent.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        middle.AddChild(_recent);
        return middle;
    }

    // The right: the decrees as scrolls, the militia last.
    private VBoxContainer BuildEdicts()
    {
        var right = new VBoxContainer { Name = "Edicts", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, CustomMinimumSize = new Vector2(Tok.BuildingCardWidth, 0) };
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        Label title = Caps("ui.hero.tab.edicts");
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(title);
        _edictRule = UiTheme.Label(string.Empty, UiTheme.Muted);
        _edictRule.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        head.AddChild(_edictRule);
        right.AddChild(head);
        _edictList = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        right.AddChild(_edictList);
        _militia = EdictCard();
        _militia.Pressed += PressMilitia;
        _edictList.AddChild(_militia);
        return right;
    }

    // The talents as cards: taken, offered, the ones to come.
    private void BuildTalents(VBoxContainer page)
    {
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        Label title = Caps("ui.hero.talents");
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(title);
        _offerHint = UiTheme.Label(string.Empty);
        _offerHint.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        head.AddChild(_offerHint);
        page.AddChild(head);
        _talentRow = new HBoxContainer { Name = "Talents", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        page.AddChild(_talentRow);
        for (int i = 0; i < 2; i++)
        {
            int index = i;
            Button card = TalentCard();
            card.Pressed += () => ChooseOffered(index);
            _offer.Add(card);
            _talentRow.AddChild(card);
        }

        var later = new KitPanel("TalentsLater", PanelKind.Inset) { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _later = UiTheme.Label(string.Empty, UiTheme.Muted, HorizontalAlignment.Center);
        _later.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _later.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _later.VerticalAlignment = VerticalAlignment.Center;
        later.AddChild(_later);
        _talentRow.AddChild(later);
    }

    /// <inheritdoc/>
    protected override void OnBound()
    {
        foreach (Button b in _slots.Concat(_armory).Concat(_forge).Concat(_edicts).Concat(_goals))
        {
            b.QueueFree();
        }

        foreach (Control c in _taken.Concat(_stations))
        {
            c.QueueFree();
        }

        _slots.Clear();
        _armory.Clear();
        _forge.Clear();
        _edicts.Clear();
        _goals.Clear();
        _taken.Clear();
        _stations.Clear();
        _shown = long.MinValue;
        _recentShown = -1;
        _languageDirty = true;
        if (Host is { } host)
        {
            _chronicle.Bind(host);
        }
    }

    /// <inheritdoc/>
    protected override void Update(SimulationHost host)
    {
        CoreSimulation sim = host.Simulation;
        if (sim.World is not { } world)
        {
            return;
        }

        UpdateRecent();

        // Rebuild only when something the window shows changed (a cheap signature of the chief, the gear and the forge).
        long signature = Signature(sim, world);
        if (!_languageDirty && signature == _shown)
        {
            return;
        }

        _shown = signature;
        _languageDirty = false;
        FillHeader(sim);
        FillCharter(sim);
        FillParty(sim, world);
        FillEdicts(sim, world);
        FillTalents(sim, world);
        FillGear(sim, world);
        FillForge(sim, world);
        if (Tabs is { } tabs)
        {
            tabs.Tabs[ChiefTab].SetCount(ChiefRules.PendingChoices(sim));
        }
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
        if (next < 0)
        {
            _fame.Set(1, 1);
        }
        else
        {
            _fame.Set(fame - from, next - from);
        }

        _fameText.Text = next < 0 ? BuildingText.Format(this, "ui.hero.fame_top", fame) : BuildingText.Format(this, "ui.hero.fame", fame, next);
        string deeds = FameTip(chief.Fame);
        _fame.TooltipText = deeds;
        _fameText.TooltipText = deeds;

        HeroBonus bonus = ChiefRules.Bonus(sim);
        Hero hero = sim.World!.Heroes.Get(sim.World.HeroEntity);
        int[] values = [hero.Attack + bonus.Attack, hero.Defense + bonus.Defense, ChiefRules.HeroMaxHealth(sim, hero), sim.Content.Fog.HeroDay + bonus.Sight, 100 + (bonus.SpeedPermille / 10)];
        for (int i = 0; i < values.Length; i++)
        {
            _statValues[i].Text = i == values.Length - 1
                ? values[i].ToString(CultureInfo.InvariantCulture) + "%"
                : values[i].ToString(CultureInfo.InvariantCulture);
        }

        _statRow.TooltipText = BuildingText.Format(this, "ui.hero.stats", values[0], values[1], values[2], values[3], values[4]) + "\n\n" + StatsTip(sim, hero, bonus, level);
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

    // The chronicle's last lines, newest first (rebuilt when the book grows).
    private void UpdateRecent()
    {
        Chronicle? book = _chronicle.Book;
        int count = book?.Entries.Count ?? 0;
        if (count == _recentShown && !_languageDirty)
        {
            return;
        }

        _recentShown = count;
        _text.Clear();
        for (int i = count - 1; i >= Math.Max(0, count - RecentLines); i--)
        {
            ChronicleEntry entry = book!.Entries[i];
            _text.Append(LineText.Date(entry.Year, entry.Season, entry.DayOfSeason)).Append(" — ").Append(LineText.Of(entry.Line)).Append('\n');
        }

        _recent.Text = count == 0 ? Tr("ui.chronicle.empty") : _text.ToString().TrimEnd('\n');
    }

    // ------------------------------------------------------------ the town hall's charter (wave 4b-4, ADR 0037)

    // The charter in force or waiting with its lasting effects; without one, why not (the era, or the choice still to make).
    private void FillCharter(CoreSimulation sim)
    {
        IReadOnlyList<CharterCard> cards = LadderText.Charters(sim);
        CharterCard? chosen = cards.FirstOrDefault(c => c.State is CharterStanding.InForce or CharterStanding.Waiting);
        _text.Clear();
        if (chosen is null)
        {
            _text.Append(Tr(cards.Count > 0 && cards[0].State == CharterStanding.Locked ? "ui.charter.state.locked" : "ui.hero.charter_none"));
        }
        else
        {
            _text.Append(Tr(LadderText.NameKey(chosen.Id))).Append(" — ")
                .Append(chosen.State == CharterStanding.InForce ? Tr("ui.charter.state.in_force") : BuildingText.Format(this, "ui.charter.state.waiting", chosen.DaysLeft));
            foreach (CharterEffectDef effect in chosen.Effects)
            {
                _text.Append('\n').Append(LadderText.EffectLine(k => Tr(k), effect));
            }
        }

        _charter.Text = _text.ToString();
    }

    // ------------------------------------------------------------ the party's goal (wave 5b)

    private void FillParty(CoreSimulation sim, GameWorld world)
    {
        PartyGoalDef goal = PartyRules.Goal(sim);
        PartyModeDef mode = PartyRules.Mode(sim);
        ChiefState chief = world.Chief;
        _goalTitle.Text = Tr("goal.party." + goal.Id + ".title");
        _goalTitle.TooltipText = Tr("goal.party." + goal.Id + ".desc") + "\n\n" + Tr("party.mode." + mode.Id + ".desc");
        _goalStep.Text = BuildingText.Format(this, "ui.hero.goal_step", Math.Min(chief.Milestone, goal.Milestones.Count), goal.Milestones.Count,
            Tr("party.mode." + mode.Id + ".name"));
        FillRoad(sim, goal, chief);

        _text.Clear();
        _text.Append(BuildingText.Format(this, "ui.hero.party_line", Tr("goal.party." + goal.Id + ".title"), Tr("party.mode." + mode.Id + ".name"))).Append('\n');
        for (int i = 0; i < goal.Milestones.Count; i++)
        {
            MilestoneDef m = goal.Milestones[i];
            string title = Tr("goal." + m.Id + ".title");
            _text.Append(i < chief.Milestone ? BuildingText.Format(this, "ui.hero.milestone_done", title)
                : i == chief.Milestone && chief.Outcome == PartyRules.None ? BuildingText.Format(this, "ui.hero.milestone_next", title, string.Empty)
                : BuildingText.Format(this, "ui.hero.milestone_later", title)).Append('\n');
        }

        long day = chief.OutcomeTick < 0 ? 0 : (chief.OutcomeTick / sim.Calendar.TicksPerDay) + 1;
        var outcome = new StringBuilder();
        if (chief.Outcome == PartyRules.Victory)
        {
            outcome.Append(BuildingText.Format(this, "ui.hero.party_won", day)).Append('\n');
        }
        else if (chief.Outcome == PartyRules.Defeat)
        {
            outcome.Append(BuildingText.Format(this, "ui.hero.party_lost", day)).Append('\n');
        }
        else if (PartyRules.RuinDaysLeft(sim) is var left and >= 0)
        {
            outcome.Append(BuildingText.Format(this, "ui.hero.ruin", Math.Max(1, left))).Append('\n');
        }

        if (chief.Setbacks > 0)
        {
            outcome.Append(BuildingText.Format(this, "ui.hero.setbacks", chief.Setbacks));
        }

        // The road shows the milestones; the line under it carries the outcome and the setbacks (the full text in its tooltip and API).
        _party.Text = outcome.ToString().TrimEnd('\n');
        _party.Visible = outcome.Length > 0;
        _party.TooltipText = _text.ToString().TrimEnd('\n');
        _party.ThemeTypeVariation = chief.Outcome == PartyRules.Defeat || PartyRules.RuinDaysLeft(sim) >= 0 ? UiTheme.WarnText : UiTheme.Muted;

        // The other goals, while the goal may still change.
        PartyGoalDef[] others = [.. sim.Content.Chief.Goals.Where(g => g.Id != goal.Id)];
        while (_goals.Count < others.Length)
        {
            var b = new KitButton("HeroGoal" + _goals.Count.ToString(CultureInfo.InvariantCulture), ButtonKind.Danger);
            int index = _goals.Count;
            b.Pressed += () => AskGoal(index);
            _goals.Add(b);
            _goalRow.AddChild(b);
        }

        bool canChoose = PartyRules.CanChooseGoal(sim);
        _goalHint.Visible = canChoose;
        _goalRow.Visible = canChoose;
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

    // One station per milestone: a tick when passed, the goal's icon on the next one, a muted ring later; its title and what it needs.
    private void FillRoad(CoreSimulation sim, PartyGoalDef goal, ChiefState chief)
    {
        while (_stations.Count < goal.Milestones.Count)
        {
            var station = new VBoxContainer { MouseFilter = MouseFilterEnum.Stop, ThemeTypeVariation = UiTheme.TightColumn, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            station.AddChild(new StateMark { SizeFlagsHorizontal = SizeFlags.ShrinkCenter });
            station.AddChild(UiTheme.Label(string.Empty, UiTheme.Strong, HorizontalAlignment.Center));
            station.AddChild(UiTheme.Label(string.Empty, UiTheme.Muted, HorizontalAlignment.Center));
            foreach (Label label in station.GetChildren().OfType<Label>())
            {
                label.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
                label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            }

            _stations.Add(station);
            _road.AddChild(station);
        }

        for (int i = 0; i < _stations.Count; i++)
        {
            Control station = _stations[i];
            station.Visible = i < goal.Milestones.Count;
            if (!station.Visible)
            {
                continue;
            }

            MilestoneDef m = goal.Milestones[i];
            var mark = station.GetChild<StateMark>(0);
            var title = station.GetChild<Label>(1);
            var sub = station.GetChild<Label>(2);
            title.Text = Tr("goal." + m.Id + ".title");
            station.TooltipText = Tr("goal." + m.Id + ".why");
            if (i < chief.Milestone)
            {
                mark.Set(StatusKind.Good, MarkGlyph.Check, null);
                sub.Text = Tr("ui.hero.station.done");
                title.ThemeTypeVariation = UiTheme.Strong;
            }
            else if (i == chief.Milestone && chief.Outcome == PartyRules.None)
            {
                MilestoneProgress progress = PartyRules.Progress(sim, m);
                mark.Set(StatusKind.Info, MarkGlyph.Icon, WorkshopUi.WindowIcon("hero"));
                sub.Text = progress.Target > 1
                    ? BuildingText.Format(this, "ui.hero.station.progress", Math.Min(progress.Current, progress.Target), progress.Target)
                    : Tr("ui.hero.station.now");
                title.ThemeTypeVariation = UiTheme.WarnText;
            }
            else
            {
                mark.Set(StatusKind.Muted, MarkGlyph.Icon, null);
                sub.Text = Tr("ui.hero.station.later");
                title.ThemeTypeVariation = UiTheme.Muted;
            }
        }
    }

    // A change of the goal changes the party's strategy: ask first, then send.
    private void AskGoal(int index)
    {
        if (Host is not { IsRunning: true } host)
        {
            return;
        }

        PartyGoalDef[] others = [.. host.Simulation.Content.Chief.Goals.Where(g => g.Id != PartyRules.Goal(host.Simulation).Id)];
        if (index >= others.Length)
        {
            return;
        }

        if (_goalQuestion is not null && IsInstanceValid(_goalQuestion))
        {
            _goalQuestion.QueueFree();
        }

        string id = others[index].Id;
        _goalQuestion = UiKit.AskText(this, BuildingText.Format(this, "ui.hero.goal_confirm", Tr("goal.party." + id + ".title")), () => ChooseGoal(id));
    }

    private void ChooseGoal(string goal)
    {
        if (Host is { IsRunning: true } host && PartyRules.CanChooseGoal(host.Simulation))
        {
            host.Send(new ChooseGoalCommand(goal));
        }
    }

    // ------------------------------------------------------------ decrees (wave 5b)

    private void FillEdicts(CoreSimulation sim, GameWorld world)
    {
        ChiefBalanceDef rules = sim.Content.Chief;
        _edictRule.Text = BuildingText.Format(this, "ui.hero.edicts_count", EdictRules.InForceCount(sim), rules.EdictsInForce);
        _edictRule.TooltipText = BuildingText.Format(this, "ui.hero.edicts_rule", rules.EdictsInForce);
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

    // A scroll of a decree: a toggle that stays lit while the decree is in force.
    private static Button EdictCard()
    {
        Button b = Card();
        b.ToggleMode = true;
        return b;
    }

    // A card button: the text wraps, nothing is cut, the width is the share of its row.
    private static Button Card() => new()
    {
        ThemeTypeVariation = UiTheme.CardButton,
        FocusMode = FocusModeEnum.None,
        SizeFlagsHorizontal = SizeFlags.ExpandFill,
        CustomMinimumSize = new Vector2(0, Tok.ButtonHeight * 2),
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        ClipText = false,
        Alignment = HorizontalAlignment.Left,
    };

    // A talent's card: the text centred over the card, as tall as the row.
    private static Button TalentCard()
    {
        Button b = Card();
        b.Alignment = HorizontalAlignment.Center;
        b.CustomMinimumSize = new Vector2(Tok.CardWidth + Tok.IconXl, Tok.ButtonHeight * 3);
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
                card.Text = Tr("ui.hero.branch." + t.Branch) + " · " + Tr("talent." + t.Id + ".name") + "\n" + Tr("talent." + t.Id + ".desc") + "\n" + Tr("ui.hero.talent.take");
                card.TooltipText = Tr("talent." + t.Id + ".style");
            }
        }

        int next = ChiefRules.FameForNext(sim);
        _offerHint.Text = offer.Count > 0
            ? BuildingText.Format(this, "ui.hero.offer", ChiefRules.PendingChoices(sim))
            : next < 0 ? Tr("ui.hero.offer_none") : BuildingText.Format(this, "ui.hero.offer_next", ChiefRules.Level(sim) + 1, next - ChiefRules.Fame(sim));
        _offerHint.ThemeTypeVariation = offer.Count > 0 ? UiTheme.WarnText : UiTheme.Muted;

        // The taken talents as cards before the offer, rebuilt when their number changed.
        if (_taken.Count != world.Chief.Talents.Count)
        {
            foreach (Control c in _taken)
            {
                c.QueueFree();
            }

            _taken.Clear();
            foreach (DefId id in world.Chief.Talents)
            {
                TalentDef t = sim.Content.Get<TalentDef>(id);
                var card = new KitPanel("Taken_" + t.Id, PanelKind.Inset) { MouseFilter = MouseFilterEnum.Stop, SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = Tr("talent." + t.Id + ".style") };
                var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, Alignment = BoxContainer.AlignmentMode.Center };
                Label name = UiTheme.Label("talent." + t.Id + ".name", UiTheme.Strong, HorizontalAlignment.Center);
                Label desc = UiTheme.Label("talent." + t.Id + ".desc", UiTheme.Muted, HorizontalAlignment.Center);
                desc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                Label taken = UiTheme.Label("ui.hero.talent.taken", UiTheme.GoodText, HorizontalAlignment.Center);
                column.AddChild(name);
                column.AddChild(desc);
                column.AddChild(taken);
                card.AddChild(column);
                _talentRow.AddChild(card);
                _talentRow.MoveChild(card, _taken.Count);
                _taken.Add(card);
            }
        }

        _later.Text = next < 0 ? Tr("ui.hero.offer_none") : BuildingText.Format(this, "ui.hero.talents_later", ChiefRules.Level(sim) + 1, next);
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

            // The slots stand round the portrait: the first half at its left, the rest at its right.
            (slot < (names.Count + 1) / 2 ? _slotsLeft : _slotsRight).AddChild(b);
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

    // A piece of gear: the icon scales to the button's height, the text stays on one line.
    private static Button GearButton() => new()
    {
        FocusMode = FocusModeEnum.None,
        Alignment = HorizontalAlignment.Left,
        ExpandIcon = true,
        ClipText = true,
        SizeFlagsHorizontal = SizeFlags.ExpandFill,
        CustomMinimumSize = new Vector2(0, Tok.ButtonHeight),
    };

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

    private static Label Caps(string key)
    {
        Label label = UiTheme.Label(key, UiTheme.CapsLabel);
        label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        return label;
    }

    private void Send(ISimCommand command)
    {
        if (Host is { IsRunning: true } host)
        {
            host.Send(command);
        }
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
        // Wave 5-C: the town hall's charter (its choice and the day it starts).
        hash = (hash * 1_000_003) ^ world.Charter.Charter.Length;
        hash = (hash * 1_000_003) ^ world.Charter.ActiveFromTick;
        return (hash * 1_000_003) ^ (sim.Tick / 100);
    }
}
