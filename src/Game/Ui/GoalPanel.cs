using System.Globalization;
using System.Text;
using Core.Content;
using Core.Sim;
using Game.Cinema;
using Game.Goals;
using Game.Sim;
using Game.Sound;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The goals panel as the task ribbon (wave 1a, docs/audit/03_plan.md §2.A; ONB-001, ONB-003, MOT-001, MOT-005, critic K1, K2; iteration 2,
/// В14; UI v2 wave 3, FINAL-SPEC §5.3 «Лента задачи», mockup 01): at the top right, 400 wide, one task — a small-caps label «Сейчас ·
/// деревня» (the era), the count of the way ahead «3 из 12», the step now in the number type and twelve marks of the way, the done ones
/// lit; why and what it opens stand in its tooltip. A click on the task opens the details under it: «Дальше» (the next era, the first
/// army), the goal of the game with its milestone, the whole chain of the middle line (done, now, later) and under them the hidden rules
/// in words: when the next wanderer comes and with what chance, when the orcs come. A goal done is ticked off (a quill
/// tick, a bell for the bigger ones), stays a moment in green and fades; the next one fades in. Not a tutorial: nothing waits for the
/// player, nothing is blocked, the panel folds to its title with one click. The logic is <see cref="GoalBoard"/> (Godot-free,
/// tested); its memory is a small file next to the saves (<see cref="GoalBoard.FileName"/>), read on a load.
/// </summary>
public partial class GoalPanel : PanelContainer
{
    /// <summary>Node name of the panel.</summary>
    public const string NodeName = "GoalPanel";

    /// <summary>Real seconds a goal done stays in green before it fades.</summary>
    public const double DoneSeconds = 1.6;

    private const double RefreshSeconds = 0.25;
    private const double SaveEverySeconds = 5;
    private const float FadeSeconds = 0.35f;

    // The ribbon and its details are as wide as the satellites (400).
    private static float CompactWidth => Hud.SatelliteWidth;

    private static float DetailWidth => Hud.SatelliteWidth;

    private readonly Line[] _lines = new Line[3];
    private readonly List<Label> _chainRows = [];
    private string _chainKey = string.Empty;
    private VBoxContainer _more = null!;
    private VBoxContainer _chain = null!;
    private KitButton _details = null!;
    private SimulationHost? _host;
    private GoalBoard? _board;
    private Simulation? _seen;
    private string _path = string.Empty;
    private string _saved = string.Empty;
    private VBoxContainer _body = null!;
    private Button _fold = null!;
    private Label _arrival = null!;
    private Label _threat = null!;
    private Label _growth = null!;
    private Label _founding = null!;
    private long _foundingLeft;
    private Label _caps = null!;
    private Label _count = null!;
    private RibbonMarks _marks = null!;
    private double _sinceRefresh = RefreshSeconds;
    private double _sinceSave;
    private bool _languageDirty = true;

    /// <summary>The goals' logic, or null without the data.</summary>
    public GoalBoard? Board => _board;

    /// <summary>True while the panel is folded to its title.</summary>
    public bool Folded { get; private set; }

    /// <summary>True while the details (hints, the goal of the game, the chain, the rules) are open; false: the two compact lines.</summary>
    public bool Detailed { get; private set; }

    /// <summary>The rows of the middle line's chain as shown, in order (empty while the details are closed).</summary>
    public IReadOnlyList<string> ChainTexts => _more.Visible ? [.. _chainRows.Where(r => r.Visible).Select(r => r.Text)] : [];

    /// <summary>The «Подробнее» button.</summary>
    public KitButton DetailsButton => _details;

    /// <summary>Opens or closes the details (a click on a line does the same).</summary>
    public void ToggleDetails()
    {
        Detailed = !Detailed;
        ApplyDetail();
        _sinceRefresh = RefreshSeconds;
    }

    /// <summary>Goals ticked off so far (smoke tests).</summary>
    public int TickedOff { get; private set; }

    /// <summary>The arrival line as shown (smoke tests).</summary>
    public string ArrivalText => _arrival.Text;

    /// <summary>The orcs' line as shown (smoke tests).</summary>
    public string ThreatText => _threat.Text;

    /// <summary>The growth sheet as shown in the details (A1-34; smoke tests).</summary>
    public string GrowthText => _growth.Text;

    /// <summary>The founding's countdown under the task (PAC-37), empty once the founding is over (smoke tests).</summary>
    public string FoundingText => _founding.Visible ? _founding.Text : string.Empty;

    /// <summary>The title of line <paramref name="horizon"/> as shown (empty while hidden).</summary>
    public string TitleOf(GoalHorizon horizon) => _lines[(int)horizon].Root.Visible ? _lines[(int)horizon].Title.Text : string.Empty;

    /// <summary>The hint (why, what it opens) of line <paramref name="horizon"/> as shown.</summary>
    public string HintOf(GoalHorizon horizon) => _lines[(int)horizon].Root.Visible ? _lines[(int)horizon].Hint.Text : string.Empty;

    /// <summary>Puts the panel at the top of <paramref name="column"/> (once) and connects it to <paramref name="host"/>.</summary>
    public static GoalPanel Attach(Node column, SimulationHost host)
    {
        ArgumentNullException.ThrowIfNull(column);
        if (column.GetNodeOrNull<GoalPanel>(NodeName) is not { } panel)
        {
            panel = new GoalPanel { Name = NodeName };
            column.AddChild(panel);
            column.MoveChild(panel, 0);
        }

        panel.Bind(host);
        return panel;
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Pass;
        ThemeTypeVariation = UiTheme.AlertPanel;
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        AddChild(column);

        // The head: «СЕЙЧАС · ДЕРЕВНЯ», the count of the way ahead, the fold.
        var header = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _caps = UiTheme.Label("ui.goals.tag.short", UiTheme.CapsGold); // gold, as in the mockups (UI v2 wave 8)
        _caps.Name = "Caps";
        _caps.Uppercase = true;
        _caps.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _caps.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _caps.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        header.AddChild(_caps);
        _count = UiTheme.Label(string.Empty, UiTheme.Muted);
        _count.Name = "Count";
        _count.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _count.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        header.AddChild(_count);
        _fold = new Button { Text = "−", FocusMode = FocusModeEnum.None, ThemeTypeVariation = UiTheme.FlatButton, TooltipText = "ui.goals.fold" };
        _fold.CustomMinimumSize = new Vector2(Tok.HudButton, Tok.HudButton);
        _fold.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _fold.Pressed += ToggleFold;
        header.AddChild(_fold);
        column.AddChild(header);

        _body = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        column.AddChild(_body);
        string[] tags = ["ui.goals.tag.short", "ui.goals.tag.medium", "ui.goals.tag.long"];
        for (int i = 0; i < _lines.Length; i++)
        {
            _lines[i] = new Line(tags[i], inline: i == (int)GoalHorizon.Medium, main: i == (int)GoalHorizon.Short);
            _lines[i].Title.GuiInput += OnLineInput;
        }

        // The task now, then the marks of the way.
        _body.AddChild(_lines[(int)GoalHorizon.Short].Root);

        // PAC-37: the founding's countdown under the task while it lasts (the hero gathers five times faster).
        _founding = Small();
        _founding.Name = "Founding";
        _founding.Visible = false;
        _body.AddChild(_founding);
        _marks = new RibbonMarks { Name = "Marks" };
        _body.AddChild(_marks);

        // The details: the next step, the goal of the game, the chain of the middle line and the hidden rules in words.
        _more = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _more.AddChild(new HSeparator());
        _more.AddChild(_lines[(int)GoalHorizon.Medium].Root);
        _more.AddChild(_lines[(int)GoalHorizon.Long].Root);
        _chain = new VBoxContainer { Name = "Chain", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        _chain.AddChild(new KitHeader("GoalChainHeader", "ui.goals.chain"));
        _more.AddChild(_chain);
        _more.AddChild(new HSeparator());
        _growth = Small();
        _growth.Name = "Growth";
        _arrival = Small();
        _arrival.Name = "Arrival";
        _threat = Small();
        _threat.Name = "Threat";
        _more.AddChild(_growth);

        // UX-15: a «?» after the wanderer's chance and the orcs' line opens the guide's page about them.
        _more.AddChild(HelpButton.Row(_arrival, HelpTopic.Arrivals));
        _more.AddChild(HelpButton.Row(_threat, HelpTopic.Raids));
        _body.AddChild(_more);

        _details = new KitButton("GoalDetails", ButtonKind.Ghost, "ui.goals.more");
        _details.Pressed += ToggleDetails;
        _more.AddChild(_details);
        ApplyDetail();

        // The panel comes in softly on the first frame of a game (the slide of the other panels' fade, ADR 0019).
        Modulate = Colors.Transparent;
    }

    // A click on a goal's line opens or closes the details.
    private void OnLineInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            ToggleDetails();
            AcceptEvent();
        }
    }

    // The width, the hints and the extra block follow the state of the details.
    private void ApplyDetail()
    {
        float width = Detailed ? DetailWidth : CompactWidth;
        CustomMinimumSize = new Vector2(width, 0);
        _more.Visible = Detailed;
        _details.Text = Detailed ? "ui.goals.less" : "ui.goals.more";
        TooltipText = Detailed ? string.Empty : "ui.goals.more";
        foreach (Line line in _lines)
        {
            line.Apply(width, Detailed);
        }
    }

    /// <summary>Connects the panel to the simulation it shows.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        _seen = null;
        if (_board is null && GoalsConfig.Shared is { } data)
        {
            _board = new GoalBoard(data);
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged)
        {
            _languageDirty = true;
        }
    }

    public override void _ExitTree() => Save();

    public override void _Process(double delta) => Refresh(delta);

    /// <summary>One frame (smoke tests call it with a large delta): the board, the lines, the fades, the file now and then.</summary>
    public void Refresh(double delta)
    {
        if (_host is not { IsRunning: true } host || host.Simulation.World is null || _board is null)
        {
            Visible = false;
            return;
        }

        Simulation sim = host.Simulation;
        if (!ReferenceEquals(sim, _seen))
        {
            Adopt(sim);
        }

        Visible = true;
        foreach (Line line in _lines)
        {
            line.Step(delta);
        }

        _sinceRefresh += delta;
        _sinceSave += delta;
        if (_sinceRefresh >= RefreshSeconds || _languageDirty)
        {
            _sinceRefresh = 0;
            _board.Update(sim);
            foreach (GoalCompletion done in _board.TakeCompleted())
            {
                TickOff(done);
            }

            Show(sim);
            _languageDirty = false;
        }

        if (_sinceSave >= SaveEverySeconds)
        {
            Save();
        }
    }

    // A new game or a load: the board starts again from its file (cut at the loaded tick); the panel fades in.
    private void Adopt(Simulation sim)
    {
        Save();
        _seen = sim;
        _path = _host is { SaveDirectory.Length: > 0 } host && sim.World is { } world
            ? System.IO.Path.Combine(host.SaveDirectory, GoalBoard.FileName(sim.Seed, world.Size))
            : string.Empty;
        string? saved = null;
        if (sim.Tick > 0 && _path.Length > 0 && System.IO.File.Exists(_path))
        {
            try
            {
                saved = System.IO.File.ReadAllText(_path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                GD.PushWarning($"Goals: {_path} could not be read ({e.Message}); the goals start from the game's state.");
            }
        }

        try
        {
            _board!.Adopt(sim, saved);
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException)
        {
            GD.PushWarning($"Goals: {_path} is damaged ({e.Message}); the goals start from the game's state.");
            _board!.Adopt(sim, null);
        }

        _saved = string.Empty;
        _chainKey = string.Empty;
        _foundingLeft = FoundingClock.TicksLeft(sim); // a game loaded after the founding hears nothing of its end
        foreach (Line line in _lines)
        {
            line.Reset();
        }

        _sinceRefresh = RefreshSeconds;
        Modulate = Colors.Transparent;
        CreateTween().TweenProperty(this, "modulate:a", 1f, FadeSeconds * 2);
    }

    private void ToggleFold()
    {
        Folded = !Folded;
        _body.Visible = !Folded;
        _fold.Text = Folded ? "+" : "−";
        _fold.TooltipText = Folded ? "ui.goals.unfold" : "ui.goals.fold";
    }

    // A goal that was on the panel got done: the tick, a bell for a step of the era or the game, the line in green for a moment.
    private void TickOff(GoalCompletion done)
    {
        TickedOff++;
        Line line = _lines[(int)done.Horizon];
        line.Done(Tr("goal." + done.Id + ".title"));
        UiSounds.Play(done.Horizon == GoalHorizon.Short ? AudioEventKeys.GoalStep : AudioEventKeys.GoalDone);
    }

    private void Show(Simulation sim)
    {
        GoalBoard board = _board!;
        for (int h = 0; h < _lines.Length; h++)
        {
            GoalState? state = board.Line((GoalHorizon)h);
            if (state is null)
            {
                string? empty = (GoalHorizon)h == GoalHorizon.Long && board.PartyStep >= board.PartySteps
                    ? Tr("goal.party." + board.PartyGoalId + ".reached")
                    : null;
                _lines[h].Set(empty is null ? null : Tr("goal.party." + board.PartyGoalId + ".title"), empty, string.Empty, string.Empty, false);
                continue;
            }

            GoalDef def = state.Def;
            string title = Tr("goal." + def.Id + ".title") + Progress(sim.Content, state);
            string hint = Tr("goal." + def.Id + ".why");
            string opens = Opens(sim.Content, def);
            string tag = Tr(_lines[h].TagKey);
            if ((GoalHorizon)h == GoalHorizon.Long)
            {
                tag = BuildingText.Format(this, "ui.goals.tag.party", Tr("goal.party." + board.PartyGoalId + ".title"), board.PartyStep + 1, board.PartySteps);
            }

            _lines[h].Set(tag, title, hint, opens, def.Reactive);
        }

        ShowHead(sim, board);
        ShowFounding(sim);
        Apply(_arrival, SettlementText.Arrival(this, sim));
        Apply(_threat, SettlementText.Threat(this, sim));
        if (Detailed)
        {
            ShowChain(board);
        }
    }

    // PAC-37: «Основание: ещё 2 дн. 14 ч — вождь добывает ×5» under the task while the founding lasts; its end is said once in a toast
    // (the rule is Core's, hero.json foundingDays and gatherPermille; nothing changes here).
    private void ShowFounding(Simulation sim)
    {
        long left = FoundingClock.TicksLeft(sim);
        if (left == 0)
        {
            if (_foundingLeft > 0)
            {
                _host?.ShowToast(BuildingText.Format(this, "ui.goals.founding.over", FoundingClock.Speedup(sim)));
            }

            _foundingLeft = 0;
            _founding.Visible = false;
            return;
        }

        _foundingLeft = left;
        int ticksPerDay = sim.Calendar.TicksPerDay;
        long days = left / ticksPerDay;
        long hours = (left % ticksPerDay) * Core.Sim.Calendar.HoursPerDay / ticksPerDay;
        string text = BuildingText.Format(this, "ui.goals.founding.left", days, hours, FoundingClock.Speedup(sim));
        if (_founding.Text != text)
        {
            _founding.Text = text;
        }

        _founding.TooltipText = BuildingText.Format(this, "ui.goals.founding.tip", sim.Content.Hero.FoundingDays, FoundingClock.Speedup(sim));
        _founding.ThemeTypeVariation = left < ticksPerDay / 4 ? UiTheme.WarnText : UiTheme.Muted; // the last six hours in amber
        _founding.Visible = true;
    }

    // A1-34: the growth sheet — the next era, the center's level that opens it and every row of what it asks, with what it opens.
    // It stands in the details and in the tooltip of the head («Сейчас · деревня»).
    private string GrowthOf(Simulation sim)
    {
        if (GrowthSheet.Next(sim) is not { } outlook)
        {
            return Tr("ui.goals.growth.last");
        }

        ContentCatalog content = sim.Content;
        var text = new StringBuilder(BuildingText.Format(this, "ui.goals.growth.head", Tr(BuildingText.EraKey(outlook.Era.Id)),
            Tr(BuildingText.NameKey(outlook.Center)) + (outlook.Level > 1 ? " " + Roman(outlook.Level) : string.Empty)));
        for (int i = 0; i < outlook.Rows.Count; i++)
        {
            GrowthRow row = outlook.Rows[i];
            string name = row.Kind switch
            {
                GrowthRowKind.Residents => Tr("ui.goals.count.population"),
                GrowthRowKind.Item => BuildingText.ItemName(this, content, row.Id),
                GrowthRowKind.Building => Tr(BuildingText.NameKey(row.Id)),
                GrowthRowKind.Specialist => Tr("profession." + row.Id + ".name"),
                _ => Tr("ui.goals.count.herolevel"),
            };
            string value = row.Met
                ? string.Create(CultureInfo.InvariantCulture, $"{row.Need} ✓")
                : string.Create(CultureInfo.InvariantCulture, $"{row.Have}/{row.Need}");
            text.Append(i == 0 ? " " : " · ").Append(name).Append(' ').Append(value);
        }

        if (outlook.Paid)
        {
            text.Append(" · ").Append(BuildingText.Format(this, "ui.goals.growth.paid", Tr(BuildingText.NameKey(outlook.Center))));
        }

        (IReadOnlyList<string> buildings, IReadOnlyList<(string Building, int Level)> upgrades) = MomentWatcher.Unlocks(content, outlook.Era.Id);
        string names = buildings.Count == 0
            ? BuildingText.Format(this, "ui.goals.only_upgrades", upgrades.Count)
            : string.Join(", ", buildings.Select(b => Tr(BuildingText.NameKey(b))));
        if (upgrades.Count > 0 && buildings.Count > 0)
        {
            names += BuildingText.Format(this, "ui.goals.and_upgrades", upgrades.Count);
        }

        return text.Append('\n').Append(BuildingText.Format(this, "ui.goals.growth.opens", names)).ToString();
    }

    // The ribbon's head: «Сейчас · деревня» and the way ahead as «3 из 12» with its marks.
    private void ShowHead(Simulation sim, GoalBoard board)
    {
        string era = Tr("era." + Core.Buildings.Construction.CurrentEra(sim).Id + ".name");
        string caps = Tr("ui.goals.tag.short") + " · " + era;
        if (_caps.Text != caps)
        {
            _caps.Text = caps;
        }

        // A1-34: the way to the next era in the details and on the head's tooltip.
        string growth = GrowthOf(sim);
        if (_growth.Text != growth)
        {
            _growth.Text = growth;
        }

        _caps.MouseFilter = MouseFilterEnum.Stop;
        _caps.TooltipText = growth;

        // The plans of war (wave 1b) are no steps of the way: the count and the marks leave them out.
        GoalDef[] steps = [.. board.Data.Of(GoalHorizon.Medium).Where(g => !g.Reactive && !GoalBoard.IsPlan(g))];
        int done = steps.Count(g => board.IsDone(g.Id));
        string count = BuildingText.Format(this, "ui.res.need.lack", done, steps.Length);
        if (_count.Text != count)
        {
            _count.Text = count;
        }

        _marks.Set(done, steps.Length);
    }

    // The middle line as a chain: the steps done (✓), the one now (>) and the ones ahead (·), each with why in its tooltip.
    private void ShowChain(GoalBoard board)
    {
        string current = board.MediumGoal?.Def.Id ?? string.Empty;
        GoalDef[] steps = [.. board.Data.Of(GoalHorizon.Medium).Where(g => !g.Reactive)];
        string key = string.Concat(current, ':', steps.Count(g => board.IsDone(g.Id)), ':', TranslationServer.GetLocale());
        if (key == _chainKey)
        {
            return;
        }

        _chainKey = key;
        while (_chainRows.Count < steps.Length)
        {
            Label row = UiTheme.Label(string.Empty);
            row.MouseFilter = MouseFilterEnum.Stop;
            row.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            row.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            _chain.AddChild(row);
            _chainRows.Add(row);
        }

        for (int i = 0; i < _chainRows.Count; i++)
        {
            Label row = _chainRows[i];
            row.Visible = i < steps.Length;
            if (!row.Visible)
            {
                continue;
            }

            GoalDef step = steps[i];
            bool done = board.IsDone(step.Id);
            bool now = step.Id == current;
            bool plan = !done && !now && GoalBoard.IsPlan(step);
            row.Text = (done ? "✓ " : now ? "> " : plan ? "◇ " : "· ") + Tr("goal." + step.Id + ".title")
                + (plan ? Tr("ui.goals.plan") : string.Empty);
            row.TooltipText = Tr("goal." + step.Id + ".why") + (plan ? "\n" + Tr("ui.goals.plan_tip") : string.Empty);
            row.ThemeTypeVariation = done ? UiTheme.GoodText : now ? UiTheme.Strong : UiTheme.Muted;
        }
    }

    // The conditions in words, only when there is more than one or a count above one: " · 2/5", " (residents 2/4 · town hall —)".
    private string Progress(ContentCatalog content, GoalState state)
    {
        var shown = state.Conditions.Where(c => c.Condition.Kind != GoalConditionKind.Era).ToList();
        if (shown.Count == 1 && !state.Def.Reactive && shown[0].Target > 1)
        {
            return string.Create(CultureInfo.InvariantCulture, $"  {Math.Min(shown[0].Current, shown[0].Target)}/{shown[0].Target}");
        }

        // Several conditions fill the compact line: they are listed in the details only.
        if (shown.Count < 2 || !Detailed)
        {
            return string.Empty;
        }

        var text = new StringBuilder("  (");
        for (int i = 0; i < shown.Count; i++)
        {
            ConditionState c = shown[i];
            string name = c.Condition.Kind switch
            {
                GoalConditionKind.Building => Tr(BuildingText.NameKey(c.Condition.Id!)) + (c.Condition.Level > 1 ? " " + Roman(c.Condition.Level) : string.Empty),
                GoalConditionKind.Item => BuildingText.ItemName(this, content, c.Condition.Id!),
                GoalConditionKind.Want or GoalConditionKind.Places => Tr("profession." + c.Condition.Id + ".plural"),
                GoalConditionKind.Workers => BuildingText.Format(this, "ui.goals.count.workers_of", Tr(BuildingText.NameKey(c.Condition.Id!))),
                _ => Tr("ui.goals.count." + c.Condition.Kind.ToString().ToLowerInvariant()),
            };
            string value = c.Met ? "✓" : c.Target == 1 ? Tr("ui.goals.missing") : string.Create(CultureInfo.InvariantCulture, $"{Math.Min(c.Current, c.Target)}/{c.Target}");
            text.Append(i == 0 ? string.Empty : " · ").Append(name).Append(' ').Append(value);
        }

        return text.Append(')').ToString();
    }

    // "Opens: …": the goal's own words; for a goal of an era the buildings and upgrades that era opens, from the data.
    private string Opens(ContentCatalog content, GoalDef def)
    {
        GoalCondition? era = def.Conditions.FirstOrDefault(c => c.Kind == GoalConditionKind.Era);
        string key = "goal." + def.Id + ".opens";
        if (era is null)
        {
            return Tr(key);
        }

        // The new buildings by name and the upgrades by count: the whole list would fill the panel (the build menu has it all).
        (IReadOnlyList<string> buildings, IReadOnlyList<(string Building, int Level)> upgrades) = MomentWatcher.Unlocks(content, era.Id!);
        string names = buildings.Count == 0
            ? BuildingText.Format(this, "ui.goals.only_upgrades", upgrades.Count)
            : string.Join(", ", buildings.Select(b => Tr(BuildingText.NameKey(b))));
        if (upgrades.Count > 0 && buildings.Count > 0)
        {
            names += BuildingText.Format(this, "ui.goals.and_upgrades", upgrades.Count);
        }

        return BuildingText.Format(this, key, names);
    }

    // Building levels are written as on the cards: II, III.
    private static string Roman(int level) => level switch
    {
        2 => "II",
        3 => "III",
        4 => "IV",
        _ => level.ToString(CultureInfo.InvariantCulture),
    };

    private static void Apply(Label label, StateLine line)
    {
        if (label.Text != line.Text)
        {
            label.Text = line.Text;
        }

        label.TooltipText = line.Tooltip;
        string variation = line.Warn ? UiTheme.WarnText : UiTheme.Muted;
        if (label.ThemeTypeVariation != variation)
        {
            label.ThemeTypeVariation = variation;
        }
    }

    private static Label Small() => new()
    {
        ThemeTypeVariation = UiTheme.Muted,
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        CustomMinimumSize = new Vector2(DetailWidth - (2 * UiTheme.SpaceM), 0),
        MouseFilter = MouseFilterEnum.Stop,
    };

    // The board's memory next to the saves, when it changed.
    private void Save()
    {
        _sinceSave = 0;
        if (_board is null || _path.Length == 0 || _seen is null)
        {
            return;
        }

        string json = _board.ToJson();
        if (json == _saved)
        {
            return;
        }

        try
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_path)!);
            System.IO.File.WriteAllText(_path, json);
            _saved = json;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"Goals: {_path} could not be written ({e.Message}).");
        }
    }

    // One line of the panel: the tag ("now", "next", the goal of the game), the title with its progress and the hint.
    private sealed class Line
    {
        private double _doneLeft;
        private string? _pendingTag;
        private string? _pendingTitle;
        private string _pendingHint = string.Empty;
        private string _pendingOpens = string.Empty;
        private bool _pendingWarn;
        private bool _hasPending;

        private readonly bool _inline;
        private readonly bool _main;
        private bool _detailed;

        // The title's variation at rest: the number type for the ribbon's task, the plain text for the others.
        private static string Plain(bool main) => main ? UiTheme.Strong : string.Empty;

        // An inline line is "tag  title" on one row (the compact panel); the other stacks the tag over the title.
        internal Line(string tagKey, bool inline, bool main)
        {
            TagKey = tagKey;
            _inline = inline;
            _main = main;
            Root = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
            Tag = UiTheme.Label(string.Empty, UiTheme.ListHeader);

            // The ribbon's task: its tag is the head's, the title in the number type.
            Tag.Visible = !main;
            Title = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Stop, SizeFlagsHorizontal = SizeFlags.ExpandFill, ThemeTypeVariation = Plain(main) };
            Hint = new Label { ThemeTypeVariation = UiTheme.Muted, AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore };
            if (inline)
            {
                var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
                Tag.SizeFlagsVertical = SizeFlags.ShrinkBegin;
                row.AddChild(Tag);
                row.AddChild(Title);
                Root.AddChild(row);
            }
            else
            {
                Root.AddChild(Tag);
                Root.AddChild(Title);
            }

            Root.AddChild(Hint);
            Root.Visible = false;
        }

        internal string TagKey { get; }

        // The details open or close: the labels' widths follow the panel's, the hint shows only in the details (else in the tooltip).
        internal void Apply(float panelWidth, bool detailed)
        {
            _detailed = detailed;
            float inner = panelWidth - (2 * UiTheme.SpaceM);
            Title.CustomMinimumSize = new Vector2(_inline ? Tok.CardWidth : inner, 0);
            Hint.CustomMinimumSize = new Vector2(inner, 0);
            Hint.Visible = detailed && Hint.Text.Length > 0;
            Title.TooltipText = detailed ? string.Empty : Hint.Text;
        }

        internal VBoxContainer Root { get; }

        internal Label Tag { get; }

        internal Label Title { get; }

        internal Label Hint { get; }

        internal void Reset()
        {
            _doneLeft = 0;
            _hasPending = false;
            Root.Modulate = Colors.White;
            Title.ThemeTypeVariation = Plain(_main);
        }

        // The goal's words; while a done goal is still shown in green, they wait for it to fade.
        internal void Set(string? tag, string? title, string hint, string opens, bool warn)
        {
            if (_doneLeft > 0)
            {
                (_pendingTag, _pendingTitle, _pendingHint, _pendingOpens, _pendingWarn, _hasPending) = (tag, title, hint, opens, warn, true);
                return;
            }

            Write(tag, title, hint, opens, warn);
        }

        // Ticked off: "✓ title" in green, then a fade and the next goal fades in.
        internal void Done(string title)
        {
            _doneLeft = DoneSeconds;
            Root.Visible = true;
            Root.Modulate = Colors.White;
            Title.Text = "✓ " + title;
            Title.ThemeTypeVariation = UiTheme.GoodText;
            Title.TooltipText = string.Empty;
            Hint.Text = string.Empty;
            Hint.Visible = false;
            _hasPending = false;
        }

        internal void Step(double delta)
        {
            if (_doneLeft <= 0)
            {
                return;
            }

            _doneLeft -= delta;
            Root.Modulate = Colors.White with { A = (float)Math.Clamp(_doneLeft / FadeSeconds, 0, 1) };
            if (_doneLeft > 0)
            {
                return;
            }

            Title.ThemeTypeVariation = Plain(_main);
            Root.Modulate = Colors.Transparent;
            if (_hasPending)
            {
                Write(_pendingTag, _pendingTitle, _pendingHint, _pendingOpens, _pendingWarn);
                _hasPending = false;
            }
            else
            {
                Root.Visible = false;
            }

            Root.CreateTween().TweenProperty(Root, "modulate:a", 1f, FadeSeconds);
        }

        private void Write(string? tag, string? title, string hint, string opens, bool warn)
        {
            Root.Visible = title is not null;
            if (title is null)
            {
                return;
            }

            Tag.Text = tag ?? string.Empty;
            Tag.Visible = !_main;
            Title.Text = title;
            Title.ThemeTypeVariation = warn ? UiTheme.WarnText : Plain(_main);
            string text = opens.Length == 0 ? hint : hint.Length == 0 ? opens : hint + "\n" + opens;
            Hint.Text = text;
            Hint.Visible = _detailed && text.Length > 0;
            Title.TooltipText = _detailed ? string.Empty : text;
        }
    }
}

/// <summary>
/// The goals data of the running game (<c>data/ui/goals.json</c>, wave 1a), read once. A missing or invalid file is not fatal:
/// it is logged and the game runs without the goals panel and the storage toasts.
/// </summary>
public static class GoalsConfig
{
    private static GoalsFile? _shared;
    private static bool _loaded;

    /// <summary>The data, or null when it could not be read.</summary>
    public static GoalsFile? Shared
    {
        get
        {
            if (!_loaded)
            {
                _loaded = true;
                string path = $"{GodotContentSource.ResolveDataRoot()}/{GoalsFile.Folder}/{GoalsFile.FileName}";
                string text = Godot.FileAccess.GetFileAsString(path);
                try
                {
                    _shared = text.Length == 0 ? null : GoalsFile.Parse(text);
                }
                catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException)
                {
                    GD.PushWarning($"Goals: {path} is invalid ({e.Message}).");
                }

                if (_shared is null && text.Length == 0)
                {
                    GD.PushWarning($"Goals: cannot read {path}; the game runs without the goals panel.");
                }
            }

            return _shared;
        }
    }
}
