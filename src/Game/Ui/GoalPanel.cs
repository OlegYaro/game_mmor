using System.Globalization;
using System.Text;
using Core.Content;
using Core.Sim;
using Game.Cinema;
using Game.Goals;
using Game.Sim;
using Game.Sound;
using Godot;

namespace Game.Ui;

/// <summary>
/// The goals panel (wave 1a, docs/audit/03_plan.md §2.A; ONB-001, ONB-003, MOT-001, MOT-005, critic K1, K2): at the top of the
/// alert column three lines — "now" (the next step of the first minutes, then what the settlement lacks), "next" (the next era,
/// the first army) and the goal of the game with its milestone — each with why and what it opens; under them the hidden rules in
/// words: when the next wanderer comes and with what chance, when the orcs come. A goal done is ticked off (a quill tick, a
/// bell for the bigger ones), stays a moment in green and fades; the next one fades in. Not a tutorial: nothing waits for the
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
    private const float Width = 400;

    private readonly Line[] _lines = new Line[3];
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
        CustomMinimumSize = new Vector2(Width, 0);
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 4);
        AddChild(column);

        var header = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        Label title = UiTheme.Label("ui.goals.title", UiTheme.Title);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        header.AddChild(title);
        _fold = new Button { Text = "−", FocusMode = FocusModeEnum.None, ThemeTypeVariation = UiTheme.FlatButton, TooltipText = "ui.goals.fold" };
        _fold.CustomMinimumSize = new Vector2(32, 28);
        _fold.Pressed += ToggleFold;
        header.AddChild(_fold);
        column.AddChild(header);

        _body = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _body.AddThemeConstantOverride("separation", 6);
        column.AddChild(_body);
        string[] tags = ["ui.goals.tag.short", "ui.goals.tag.medium", "ui.goals.tag.long"];
        for (int i = 0; i < _lines.Length; i++)
        {
            _lines[i] = new Line(tags[i], Width);
            _body.AddChild(_lines[i].Root);
        }

        _body.AddChild(new HSeparator());
        _arrival = Small();
        _threat = Small();
        _body.AddChild(_arrival);
        _body.AddChild(_threat);

        // The panel comes in softly on the first frame of a game (the slide of the other panels' fade, ADR 0019).
        Modulate = new Color(1, 1, 1, 0);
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
        foreach (Line line in _lines)
        {
            line.Reset();
        }

        _sinceRefresh = RefreshSeconds;
        Modulate = new Color(1, 1, 1, 0);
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
    }

    // The conditions in words, only when there is more than one or a count above one: " · 2/5", " (residents 2/4 · town hall —)".
    private string Progress(ContentCatalog content, GoalState state)
    {
        var shown = state.Conditions.Where(c => c.Condition.Kind != GoalConditionKind.Era).ToList();
        if (shown.Count == 1 && !state.Def.Reactive && shown[0].Target > 1)
        {
            return string.Create(CultureInfo.InvariantCulture, $"  {Math.Min(shown[0].Current, shown[0].Target)}/{shown[0].Target}");
        }

        if (shown.Count < 2)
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
        CustomMinimumSize = new Vector2(Width - (2 * UiTheme.SpaceM), 0),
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

        internal Line(string tagKey, float width)
        {
            TagKey = tagKey;
            Root = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            Root.AddThemeConstantOverride("separation", 0);
            Tag = UiTheme.Label(string.Empty, UiTheme.Small);
            Tag.AddThemeColorOverride("font_color", UiTheme.AccentLight);
            Title = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(width - (2 * UiTheme.SpaceM), 0), MouseFilter = MouseFilterEnum.Stop };
            Hint = new Label { ThemeTypeVariation = UiTheme.Muted, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(width - (2 * UiTheme.SpaceM), 0), MouseFilter = MouseFilterEnum.Ignore };
            Root.AddChild(Tag);
            Root.AddChild(Title);
            Root.AddChild(Hint);
            Root.Visible = false;
        }

        internal string TagKey { get; }

        internal VBoxContainer Root { get; }

        internal Label Tag { get; }

        internal Label Title { get; }

        internal Label Hint { get; }

        internal void Reset()
        {
            _doneLeft = 0;
            _hasPending = false;
            Root.Modulate = Colors.White;
            Title.RemoveThemeColorOverride("font_color");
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
            Title.AddThemeColorOverride("font_color", UiTheme.Good);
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
            Root.Modulate = new Color(1, 1, 1, (float)Math.Clamp(_doneLeft / FadeSeconds, 0, 1));
            if (_doneLeft > 0)
            {
                return;
            }

            Title.RemoveThemeColorOverride("font_color");
            Root.Modulate = new Color(1, 1, 1, 0);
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
            if (warn)
            {
                Title.AddThemeColorOverride("font_color", UiTheme.Warn);
            }
            else
            {
                Title.RemoveThemeColorOverride("font_color");
            }

            string text = opens.Length == 0 ? hint : hint.Length == 0 ? opens : hint + "\n" + opens;
            Hint.Text = text;
            Hint.Visible = text.Length > 0;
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
