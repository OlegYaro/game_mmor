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
/// The goals panel (wave 1a, docs/audit/03_plan.md §2.A; ONB-001, ONB-003, MOT-001, MOT-005, critic K1, K2; iteration 2, В14): at the top
/// of the alert column two lines — «Сейчас» (the next step of the first minutes, then what the settlement lacks) and «Дальше» (the next
/// era, the first army) — in a panel of 320 px; why and what it opens stand in the tooltip of a line. A click on a line or on «Подробнее»
/// opens the details: the hints, the goal of the game with its milestone, the whole chain of the middle line (done, now, later) and under
/// them the hidden rules in words: when the next wanderer comes and with what chance, when the orcs come. A goal done is ticked off (a quill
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

    // The compact panel is two cards wide (320), the details the width of a tooltip (420).
    private static float CompactWidth => Tok.CardWidth * 2;

    private static float DetailWidth => Tok.TooltipWidth;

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

        var header = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        Label title = UiTheme.Label("ui.goals.title", UiTheme.Title);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        header.AddChild(title);
        _fold = new Button { Text = "−", FocusMode = FocusModeEnum.None, ThemeTypeVariation = UiTheme.FlatButton, TooltipText = "ui.goals.fold" };
        _fold.CustomMinimumSize = new Vector2(Tok.ButtonCompactHeight, Tok.ButtonCompactHeight);
        _fold.Pressed += ToggleFold;
        header.AddChild(_fold);
        column.AddChild(header);

        _body = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddChild(_body);
        string[] tags = ["ui.goals.tag.short", "ui.goals.tag.medium", "ui.goals.tag.long"];
        for (int i = 0; i < _lines.Length; i++)
        {
            _lines[i] = new Line(tags[i], inline: i != (int)GoalHorizon.Long);
            _lines[i].Title.GuiInput += OnLineInput;
        }

        _body.AddChild(_lines[(int)GoalHorizon.Short].Root);
        _body.AddChild(_lines[(int)GoalHorizon.Medium].Root);

        // The details: the goal of the game, the chain of the middle line and the hidden rules in words.
        _more = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _more.AddChild(_lines[(int)GoalHorizon.Long].Root);
        _chain = new VBoxContainer { Name = "Chain", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        _chain.AddChild(new KitHeader("GoalChainHeader", "ui.goals.chain"));
        _more.AddChild(_chain);
        _more.AddChild(new HSeparator());
        _arrival = Small();
        _threat = Small();
        _more.AddChild(_arrival);
        _more.AddChild(_threat);
        _body.AddChild(_more);

        _details = new KitButton("GoalDetails", ButtonKind.Ghost, "ui.goals.more");
        _details.Pressed += ToggleDetails;
        _body.AddChild(_details);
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

        Apply(_arrival, SettlementText.Arrival(this, sim));
        Apply(_threat, SettlementText.Threat(this, sim));
        if (Detailed)
        {
            ShowChain(board);
        }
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
            row.Text = (done ? "✓ " : now ? "> " : "· ") + Tr("goal." + step.Id + ".title");
            row.TooltipText = Tr("goal." + step.Id + ".why");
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
        private bool _detailed;

        // An inline line is "tag  title" on one row (the compact panel); the other stacks the tag over the title.
        internal Line(string tagKey, bool inline)
        {
            TagKey = tagKey;
            _inline = inline;
            Root = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
            Tag = UiTheme.Label(string.Empty, UiTheme.ListHeader);
            Title = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Stop, SizeFlagsHorizontal = SizeFlags.ExpandFill };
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
            Title.ThemeTypeVariation = string.Empty;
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

            Title.ThemeTypeVariation = string.Empty;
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
            Title.Text = title;
            Title.ThemeTypeVariation = warn ? UiTheme.WarnText : string.Empty;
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
