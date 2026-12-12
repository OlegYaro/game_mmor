using System.Globalization;
using System.Text;
using Core.Content;
using Core.Entities;
using Core.Sim;
using Game.Advice;
using Game.Cinema;
using Game.Sim;
using Game.Sound;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The advisor «Что мешает?» (step 2 wave 2.5, STEP2-PLAN row 24, UX-13; in the place of the goals ribbon of wave 1a and UI v2 wave 3,
/// FINAL-SPEC §5.3): at the top right, 400 wide. The head says «ЧТО МЕШАЕТ? · ДЕРЕВНЯ» (the era), the way's count «3 из 12» and folds the
/// panel. Line 1 is the main problem in the warning colour with its «Исправить» (<see cref="AdvisorFixes"/>: a command for the
/// simulation, the build mode with the building, the hero with a hint where to gather, or a building's card), or a muted «Ничего не
/// мешает» without a button; under it the founding's countdown while it lasts. Line 2 is «Дальше: …», the step of the way (the former
/// ribbon's lines); line 3, small and muted, the arc «Летопись · акт: веха» (or «Летопись завершена»); then the marks of the way.
/// A click on a line opens the details: the other problems (at most two), those whose fix is under way, the chain of the way
/// (✓ done, &gt; now, ◇ a plan, · later), the growth sheet and the hidden rules in words (when the next wanderer comes, when the orcs
/// come). What gets done is ticked off (a quill tick, a bell for a step of the way or the arc), stays a moment in green and fades. Not a
/// tutorial: nothing waits for the player, nothing is blocked. The logic is <see cref="Advisor"/> (Godot-free, tested); its memory is a
/// small file next to the saves (<see cref="Advisor.FileName"/>), read on a load.
/// </summary>
public partial class AdvisorPanel : PanelContainer
{
    /// <summary>Node name of the panel.</summary>
    public const string NodeName = "AdvisorPanel";

    /// <summary>Real seconds something done stays in green before it fades.</summary>
    public const double DoneSeconds = 1.6;

    private const double RefreshSeconds = 0.25;

    // Step 3b wave 3б.5: the step of the way whose line offers the board of the clues while a search is open (data/ui/advisor.json).
    private const string ScoutStepId = "scout_camp";
    private const double SaveEverySeconds = 5;
    private const float FadeSeconds = 0.35f;

    // The panel and its details are as wide as the satellites (400).
    private static float Width => Hud.SatelliteWidth;

    private readonly List<Label> _chainRows = [];
    private readonly List<Label> _otherRows = [];
    private string _chainKey = string.Empty;
    private Line _problem = null!;
    private Line _next = null!;
    private Line _arc = null!;
    private KitButton _fix = null!;
    private KitButton _search = null!;
    private VBoxContainer _more = null!;
    private VBoxContainer _others = null!;
    private Label _waiting = null!;
    private VBoxContainer _chain = null!;
    private KitButton _details = null!;
    private SimulationHost? _host;
    private Advisor? _advisor;
    private Simulation? _seen;
    private string _path = string.Empty;
    private string _saved = string.Empty;
    private VBoxContainer _body = null!;
    private Button _fold = null!;
    private Label _arrival = null!;
    private Label _threat = null!;
    private Label _growth = null!;
    private Label _founding = null!;
    private Label _requests = null!;
    private Label _prosperity = null!;
    private Label _lesson = null!;
    private long _foundingLeft;
    private Label _caps = null!;
    private Label _count = null!;
    private RibbonMarks _marks = null!;
    private double _sinceRefresh = RefreshSeconds;
    private double _sinceSave;
    private bool _languageDirty = true;

    /// <summary>The build mode should open with this building (the fix of a problem that asks for one).</summary>
    public event Action<string>? PlaceRequested;

    /// <summary>This building's card should open (the fix needs the player's pick or shows what is missing).</summary>
    public event Action<EntityId>? SelectRequested;

    /// <summary>The hero should be the one the orders go to and the camera should follow him (the fix of a problem that asks to gather).</summary>
    public event Action? HeroRequested;

    /// <summary>Step 3b wave 3б.5 (A2-04): the window «Мир» should open on the board of the clues (the step «Разведайте лагерь орков» while a search is open).</summary>
    public event Action? SearchRequested;

    /// <summary>The «Розыск» button under the way's line (smoke tests).</summary>
    public KitButton SearchButton => _search;

    /// <summary>The advisor's logic, or null without the data.</summary>
    public Advisor? Advisor => _advisor;

    /// <summary>True while the panel is folded to its head.</summary>
    public bool Folded { get; private set; }

    /// <summary>True while the details are open; false: the compact lines.</summary>
    public bool Detailed { get; private set; }

    /// <summary>The rows of the way's chain as shown, in order (empty while the details are closed).</summary>
    public IReadOnlyList<string> ChainTexts => _more.Visible ? [.. _chainRows.Where(r => r.Visible).Select(r => r.Text)] : [];

    /// <summary>The other problems as shown in the details (empty while they are closed).</summary>
    public IReadOnlyList<string> OthersTexts => _more.Visible ? [.. _otherRows.Where(r => r.Visible).Select(r => r.Text)] : [];

    /// <summary>The «Подробнее» button.</summary>
    public KitButton DetailsButton => _details;

    /// <summary>The «Исправить» button of the main problem.</summary>
    public KitButton FixButton => _fix;

    /// <summary>What the last press of «Исправить» did (smoke tests), or null before one.</summary>
    public FixAction? LastFix { get; private set; }

    /// <summary>Things ticked off so far (smoke tests).</summary>
    public int TickedOff { get; private set; }

    /// <summary>The main problem's line as shown («Ничего не мешает» without one).</summary>
    public string ProblemText => _problem.Text;

    /// <summary>The way's line «Дальше: …» as shown (empty while hidden).</summary>
    public string NextText => _next.Text;

    /// <summary>The arc's line as shown (empty while hidden).</summary>
    public string ArcText => _arc.Text;

    /// <summary>The hint (why, what to do) of the main problem's line as shown.</summary>
    public string ProblemHint => _problem.Title.TooltipText;

    /// <summary>The arrival line as shown (smoke tests).</summary>
    public string ArrivalText => _arrival.Text;

    /// <summary>The orcs' line as shown (smoke tests).</summary>
    public string ThreatText => _threat.Text;

    /// <summary>The growth sheet as shown in the details (A1-34; smoke tests).</summary>
    public string GrowthText => _growth.Text;

    /// <summary>The founding's countdown under the problem (PAC-37), empty once the founding is over (smoke tests).</summary>
    public string FoundingText => _founding.Visible ? _founding.Text : string.Empty;

    /// <summary>The townsfolk's requests as shown (step 3a, wave 3а.3, A1-10; empty while none is open; smoke tests).</summary>
    public string RequestsText => _requests.Visible ? _requests.Text : string.Empty;

    /// <summary>The prosperity line as shown (step 3a, wave 3а.3, A1-09; smoke tests).</summary>
    public string ProsperityText => _prosperity.Text;

    /// <summary>The prosperity line's tooltip: its parts and what lifts it (smoke tests).</summary>
    public string ProsperityHint => _prosperity.TooltipText;

    /// <summary>Opens or closes the details (a click on a line does the same).</summary>
    public void ToggleDetails()
    {
        Detailed = !Detailed;
        ApplyDetail();
        _sinceRefresh = RefreshSeconds;
    }

    /// <summary>Puts the panel at the top of <paramref name="column"/> (once) and connects it to <paramref name="host"/>.</summary>
    public static AdvisorPanel Attach(Node column, SimulationHost host)
    {
        ArgumentNullException.ThrowIfNull(column);
        if (column.GetNodeOrNull<AdvisorPanel>(NodeName) is not { } panel)
        {
            panel = new AdvisorPanel { Name = NodeName };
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
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        AddChild(column);

        // The head: «ЧТО МЕШАЕТ? · ДЕРЕВНЯ», the way's count, the fold.
        var header = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _caps = UiTheme.Label("ui.advisor.title", UiTheme.CapsGold);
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
        _fold = new Button { Text = "−", FocusMode = FocusModeEnum.None, ThemeTypeVariation = UiTheme.FlatButton, TooltipText = "ui.advisor.fold" };
        _fold.CustomMinimumSize = new Vector2(Tok.HudButton, Tok.HudButton);
        _fold.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _fold.Pressed += ToggleFold;
        header.AddChild(_fold);
        column.AddChild(header);

        _body = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        column.AddChild(_body);
        float inner = Width - (2 * UiTheme.SpaceM);

        // Line 1: the main problem and its «Исправить».
        var problemRow = new HBoxContainer { Name = "Problem", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        Label problemTitle = LineLabel(UiTheme.Strong);
        problemTitle.CustomMinimumSize = new Vector2(inner - (Tok.CardWidth * 3 / 4), 0); // a wrapping label needs its width; the rest is the button's
        problemRow.AddChild(problemTitle);
        _fix = new KitButton("AdvisorFix", ButtonKind.Primary, "ui.advisor.fix") { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _fix.Pressed += PressFix;
        problemRow.AddChild(_fix);
        _problem = new Line(problemRow, problemTitle, UiTheme.Strong);
        _body.AddChild(problemRow);

        // PAC-37: the founding's countdown under the problem while it lasts (the hero gathers five times faster).
        _founding = Small(inner);
        _founding.Name = "Founding";
        _founding.Visible = false;
        _body.AddChild(_founding);

        // Line 2: «Дальше: …», the step of the way; line 3: the arc, small.
        Label nextTitle = LineLabel(string.Empty);
        nextTitle.CustomMinimumSize = new Vector2(inner, 0);
        _next = new Line(nextTitle, nextTitle, string.Empty);
        _body.AddChild(nextTitle);

        // Step 4, wave 4.3 (A2-28): the ticks of the first raid's lesson, from the hunter's rumour until the raid is over.
        _lesson = Small(inner);
        _lesson.Name = "Lesson";
        _lesson.Visible = false;
        _body.AddChild(_lesson);

        // Step 3b wave 3б.5 (A2-04): the step of scouting a camp, while a search is open, opens the board of the clues.
        _search = new KitButton("AdvisorSearch", ButtonKind.Ghost, "ui.advisor.search") { TooltipText = "ui.advisor.search.tip", Visible = false, SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        _search.Pressed += PressSearch;
        _body.AddChild(_search);
        Label arcTitle = LineLabel(UiTheme.Muted);
        arcTitle.CustomMinimumSize = new Vector2(inner, 0);
        _arc = new Line(arcTitle, arcTitle, UiTheme.Muted);
        _body.AddChild(arcTitle);
        _marks = new RibbonMarks { Name = "Marks" };
        _body.AddChild(_marks);

        // Step 3a, wave 3а.3 (A1-10, A1-09): the townsfolk's requests — what the town needs next — and the town's prosperity, small.
        _requests = Small(inner);
        _requests.Name = "Requests";
        _requests.Visible = false;
        _body.AddChild(_requests);
        _prosperity = Small(inner);
        _prosperity.Name = "Prosperity";
        _body.AddChild(_prosperity);

        // The details: the other problems, those under way, the chain of the way, the growth sheet and the hidden rules in words.
        _more = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _more.AddChild(new HSeparator());
        _others = new VBoxContainer { Name = "Others", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        _others.AddChild(new KitHeader("AdvisorOthersHeader", "ui.advisor.others"));
        for (int i = 0; i < Advisor.MaxOthers; i++)
        {
            Label row = LineLabel(UiTheme.WarnText);
            row.CustomMinimumSize = new Vector2(inner, 0);
            _others.AddChild(row);
            _otherRows.Add(row);
        }

        _more.AddChild(_others);
        _waiting = Small(inner);
        _waiting.Name = "UnderWay";
        _more.AddChild(_waiting);
        _chain = new VBoxContainer { Name = "Chain", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        _chain.AddChild(new KitHeader("AdvisorChainHeader", "ui.advisor.chain"));
        _more.AddChild(_chain);
        _more.AddChild(new HSeparator());
        _growth = Small(inner);
        _growth.Name = "Growth";
        _arrival = Small(inner);
        _threat = Small(inner);
        _more.AddChild(_growth);
        _more.AddChild(_arrival);
        _more.AddChild(_threat);
        _body.AddChild(_more);

        _details = new KitButton("AdvisorDetails", ButtonKind.Ghost, "ui.advisor.more");
        _details.Pressed += ToggleDetails;
        _more.AddChild(_details);
        foreach (Label title in new[] { problemTitle, nextTitle, arcTitle })
        {
            title.GuiInput += OnLineInput;
        }

        ApplyDetail();

        // The panel comes in softly on the first frame of a game (the slide of the other panels' fade, ADR 0019).
        Modulate = Colors.Transparent;
    }

    /// <summary>Connects the panel to the simulation it shows.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        _seen = null;
        if (_advisor is null && AdvisorConfig.Shared is { } data)
        {
            _advisor = new Advisor(data);
        }
    }

    /// <summary>
    /// «Исправить»: does what the main problem's fix does now — the command goes to the simulation through the host, the build mode
    /// opens with the building, the hero is chosen with a hint where to gather, or a building's card opens.
    /// </summary>
    public void PressFix()
    {
        if (_host is not { IsRunning: true } host || _advisor?.Problem is not { } problem)
        {
            return;
        }

        FixAction action = AdvisorFixes.Resolve(host.Simulation, problem);
        LastFix = action;
        switch (action.Intent)
        {
            case FixIntent.Command when action.Command is { } command:
                host.Send(command);
                break;
            case FixIntent.Place:
                PlaceRequested?.Invoke(action.Id!);
                break;
            case FixIntent.Gather:
                HeroRequested?.Invoke();
                host.ShowToast(BuildingText.Format(this, "ui.advisor.gather_hint", BuildingText.ItemName(this, host.Simulation.Content, action.Id!)));
                break;
            case FixIntent.Select:
                SelectRequested?.Invoke(action.Target);
                break;
            case FixIntent.Search:
                SearchRequested?.Invoke(); // step 3b, wave 3б.11 (A2-19): where they hold the resident is what the board looks for
                break;
        }

        _sinceRefresh = RefreshSeconds;
    }

    /// <summary>«Розыск»: asks for the board of the clues in the window «Мир» (step 3b wave 3б.5; smoke tests press it).</summary>
    public void PressSearch()
    {
        if (_search.Visible)
        {
            SearchRequested?.Invoke();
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

    /// <summary>One frame (smoke tests call it with a large delta): the advisor, the lines, the fades, the file now and then.</summary>
    public void Refresh(double delta)
    {
        if (_host is not { IsRunning: true } host || host.Simulation.World is null || _advisor is null)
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
        _problem.Step(delta);
        _next.Step(delta);
        _arc.Step(delta);
        _sinceRefresh += delta;
        _sinceSave += delta;
        if (_sinceRefresh >= RefreshSeconds || _languageDirty)
        {
            _sinceRefresh = 0;
            _advisor.Update(sim);
            foreach (AdviceCompletion done in _advisor.TakeCompleted())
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

    // A click on a line opens or closes the details.
    private void OnLineInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            ToggleDetails();
            AcceptEvent();
        }
    }

    private void ApplyDetail()
    {
        _more.Visible = Detailed;
        _details.Text = Detailed ? "ui.advisor.less" : "ui.advisor.more";
        TooltipText = Detailed ? string.Empty : "ui.advisor.more";
    }

    // A new game or a load: the advisor starts again from its file (cut at the loaded tick); the panel fades in.
    private void Adopt(Simulation sim)
    {
        Save();
        _seen = sim;
        _path = _host is { SaveDirectory.Length: > 0 } host && sim.World is { } world
            ? System.IO.Path.Combine(host.SaveDirectory, Advisor.FileName(sim.Seed, world.Size))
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
                GD.PushWarning($"Advisor: {_path} could not be read ({e.Message}); the advisor starts from the game's state.");
            }
        }

        try
        {
            _advisor!.Adopt(sim, saved);
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException)
        {
            GD.PushWarning($"Advisor: {_path} is damaged ({e.Message}); the advisor starts from the game's state.");
            _advisor!.Adopt(sim, null);
        }

        _saved = string.Empty;
        _chainKey = string.Empty;
        _foundingLeft = FoundingClock.TicksLeft(sim); // a game loaded after the founding hears nothing of its end
        _problem.Reset();
        _next.Reset();
        _arc.Reset();
        _sinceRefresh = RefreshSeconds;
        Modulate = Colors.Transparent;
        CreateTween().TweenProperty(this, "modulate:a", 1f, FadeSeconds * 2);
    }

    private void ToggleFold()
    {
        Folded = !Folded;
        _body.Visible = !Folded;
        _fold.Text = Folded ? "+" : "−";
        _fold.TooltipText = Folded ? "ui.advisor.unfold" : "ui.advisor.fold";
    }

    // Something shown got done: the tick, a bell for a step of the way or the arc, the line in green for a moment.
    private void TickOff(AdviceCompletion done)
    {
        TickedOff++;
        Line line = done.Kind switch
        {
            AdviceKind.Problem => _problem,
            AdviceKind.Step => _next,
            _ => _arc,
        };
        line.Done(Tr("goal." + done.Id + ".title"));
        UiSounds.Play(done.Kind == AdviceKind.Problem ? AudioEventKeys.GoalStep : AudioEventKeys.GoalDone);
    }

    private void Show(Simulation sim)
    {
        Advisor advisor = _advisor!;
        ContentCatalog content = sim.Content;
        if (advisor.Problem is { } problem)
        {
            _problem.Set(Tr("goal." + problem.Def.Id + ".title") + Progress(content, problem.Conditions, single: false), Hint(content, problem.Def.Id, null), UiTheme.WarnText);
            ShowFix(sim, problem);
        }
        else
        {
            _problem.Set(Tr("ui.advisor.none"), string.Empty, UiTheme.Muted);
        }

        _fix.Visible = advisor.Problem is not null && !_problem.Busy;
        if (advisor.Next is { } step)
        {
            AdviceCondition? era = step.Def.Conditions.FirstOrDefault(c => c.Kind == AdviceConditionKind.Era);
            string title = Tr("goal." + step.Def.Id + ".title") + Progress(content, step.Conditions, single: true);
            _next.Set(BuildingText.Format(this, "ui.advisor.next", title), Hint(content, step.Def.Id, era?.Id), string.Empty);
        }
        else
        {
            _next.Set(null, string.Empty, string.Empty);
        }

        _search.Visible = advisor.Next?.Def.Id == ScoutStepId && SearchText.HasOpen(sim);
        string? lesson = LessonText(this, sim, advisor.Data.FirstRaid);
        _lesson.Visible = lesson is not null;
        if (lesson is not null && _lesson.Text != lesson)
        {
            _lesson.Text = lesson;
            _lesson.ThemeTypeVariation = UiTheme.WarnText;
        }
        ShowArc(advisor);
        ShowHead(sim, advisor);
        ShowFounding(sim);
        ShowRequests(advisor);
        Apply(_prosperity, SettlementText.Prosperity(this, sim));
        Apply(_arrival, SettlementText.Arrival(this, sim));
        Apply(_threat, SettlementText.Threat(this, sim));
        if (Detailed)
        {
            ShowOthers(advisor);
            ShowChain(advisor);
        }
    }

    // The button says what it will do; a fix that no button can do now is greyed out with the reason.
    private void ShowFix(Simulation sim, ProblemState problem)
    {
        FixAction action = AdvisorFixes.Resolve(sim, problem);
        if (action.Intent == FixIntent.None)
        {
            if (!_fix.Disabled)
            {
                _fix.Disable(Tr("ui.advisor.fix_none"));
            }

            return;
        }

        if (_fix.Disabled)
        {
            _fix.Enable();
        }

        _fix.TooltipText = Tr("goal." + problem.Def.Id + ".opens");
    }

    // Line 3: «Летопись · Акт II · Набеги: Отбейте набег орков», or «Летопись завершена» after the victory.
    private void ShowArc(Advisor advisor)
    {
        if (advisor.Arc is { } arc)
        {
            string text = BuildingText.Format(this, "ui.advisor.arc", Tr("arc.act." + arc.Act.Id + ".title"), Tr("goal." + arc.Milestone.Id + ".title"));
            string tip = Tr("goal." + arc.Milestone.Id + ".why") + string.Create(CultureInfo.InvariantCulture,
                $"\n{Tr("arc.title")}: {advisor.ArcReached + 1}/{advisor.ArcCount}");
            _arc.Set(text, tip, UiTheme.Muted);
        }
        else
        {
            _arc.Set(advisor.ArcComplete ? Tr("ui.advisor.arc_done") : null, advisor.ArcComplete ? Tr("arc.reached") : string.Empty, UiTheme.Muted);
        }
    }

    // The details: the other problems (one per fix) and what waits for its fix.
    private void ShowOthers(Advisor advisor)
    {
        for (int i = 0; i < _otherRows.Count; i++)
        {
            Label row = _otherRows[i];
            row.Visible = i < advisor.Others.Count;
            if (row.Visible)
            {
                string id = advisor.Others[i].Def.Id;
                row.Text = "! " + Tr("goal." + id + ".title");
                row.TooltipText = Tr("goal." + id + ".why") + "\n" + Tr("goal." + id + ".opens");
            }
        }

        _others.Visible = advisor.Others.Count > 0;
        string waiting = string.Join("\n", advisor.UnderWay.Select(p => BuildingText.Format(this, "ui.advisor.under_way", Tr("goal." + p.Def.Id + ".title"))));
        if (_waiting.Text != waiting)
        {
            _waiting.Text = waiting;
        }

        _waiting.Visible = waiting.Length > 0;
    }

    // Step 3a, wave 3а.3 (A1-10): «Горожане просят: колодец · дорогу к складу» — the open requests as hints of what the town needs next;
    // the tooltip has each one's why, how far it is and its reward. Hidden while none is open.
    private void ShowRequests(Advisor advisor)
    {
        IReadOnlyList<Core.Economy.RequestState> requests = advisor.Requests;
        _requests.Visible = requests.Count > 0;
        if (requests.Count == 0)
        {
            return;
        }

        string text = BuildingText.Format(this, "ui.advisor.requests", string.Join(" · ", requests.Select(r => (r.Met ? "✓ " : string.Empty) + Tr("request." + r.Def.Id + ".title"))));
        if (_requests.Text != text)
        {
            _requests.Text = text;
        }

        _requests.TooltipText = Tr("ui.advisor.requests_rule") + string.Concat(requests.Select(r => "\n\n" + Tr("request." + r.Def.Id + ".title") + "\n"
            + Tr("request." + r.Def.Id + ".why") + "\n" + BuildingText.Format(this, "ui.advisor.request_reward", Math.Min(r.Current, r.Target), r.Target, r.Def.Gold, r.Def.Fame)));
    }

    // PAC-37: «Основание: ещё 2 дн. 14 ч — вождь добывает ×5» under the problem while the founding lasts; its end is said once in a
    // toast (the rule is Core's, hero.json foundingDays and gatherPermille; nothing changes here).
    private void ShowFounding(Simulation sim)
    {
        long left = FoundingClock.TicksLeft(sim);
        if (left == 0)
        {
            if (_foundingLeft > 0)
            {
                _host?.ShowToast(BuildingText.Format(this, "ui.advisor.founding.over", FoundingClock.Speedup(sim)));
            }

            _foundingLeft = 0;
            _founding.Visible = false;
            return;
        }

        _foundingLeft = left;
        int ticksPerDay = sim.Calendar.TicksPerDay;
        long days = left / ticksPerDay;
        long hours = (left % ticksPerDay) * Core.Sim.Calendar.HoursPerDay / ticksPerDay;
        string text = BuildingText.Format(this, "ui.advisor.founding.left", days, hours, FoundingClock.Speedup(sim));
        if (_founding.Text != text)
        {
            _founding.Text = text;
        }

        _founding.TooltipText = BuildingText.Format(this, "ui.advisor.founding.tip", sim.Content.Hero.FoundingDays, FoundingClock.Speedup(sim));
        _founding.ThemeTypeVariation = left < ticksPerDay / 4 ? UiTheme.WarnText : UiTheme.Muted; // the last six hours in amber
        _founding.Visible = true;
    }

    // A1-34: the growth sheet — the next era, the center's level that opens it and every row of what it asks, with what it opens.
    // It stands in the details and in the tooltip of the head.
    private string GrowthOf(Simulation sim)
    {
        if (GrowthSheet.Next(sim) is not { } outlook)
        {
            return Tr("ui.advisor.growth.last");
        }

        ContentCatalog content = sim.Content;
        var text = new StringBuilder(BuildingText.Format(this, "ui.advisor.growth.head", Tr(BuildingText.EraKey(outlook.Era.Id)),
            Tr(BuildingText.NameKey(outlook.Center)) + (outlook.Level > 1 ? " " + Roman(outlook.Level) : string.Empty)));
        for (int i = 0; i < outlook.Rows.Count; i++)
        {
            GrowthRow row = outlook.Rows[i];
            string name = row.Kind switch
            {
                GrowthRowKind.Residents => Tr("ui.advisor.count.population"),
                GrowthRowKind.Item => BuildingText.ItemName(this, content, row.Id),
                GrowthRowKind.Building => Tr(BuildingText.NameKey(row.Id)),
                GrowthRowKind.Specialist => Tr("profession." + row.Id + ".name"),
                GrowthRowKind.Prosperity => Tr("ui.advisor.count.prosperity"),
                _ => Tr("ui.advisor.count.herolevel"),
            };
            string value = row.Met
                ? string.Create(CultureInfo.InvariantCulture, $"{row.Need} ✓")
                : string.Create(CultureInfo.InvariantCulture, $"{row.Have}/{row.Need}");
            text.Append(i == 0 ? " " : " · ").Append(name).Append(' ').Append(value);
        }

        if (outlook.Paid)
        {
            text.Append(" · ").Append(BuildingText.Format(this, "ui.advisor.growth.paid", Tr(BuildingText.NameKey(outlook.Center))));
        }

        return text.Append('\n').Append(BuildingText.Format(this, "ui.advisor.growth.opens", Unlocks(content, outlook.Era.Id))).ToString();
    }

    // The head: «ЧТО МЕШАЕТ? · ДЕРЕВНЯ» and the way ahead as «3 из 12» with its marks.
    private void ShowHead(Simulation sim, Advisor advisor)
    {
        string era = Tr("era." + Core.Buildings.Construction.CurrentEra(sim).Id + ".name");
        string caps = Tr("ui.advisor.title") + " · " + era;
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
        int total = advisor.WaySteps.Count();
        int done = advisor.WayDone;
        string count = BuildingText.Format(this, "ui.res.need.lack", done, total);
        if (_count.Text != count)
        {
            _count.Text = count;
        }

        _marks.Set(done, total);
    }

    // The way as a chain: the steps done (✓), the one now (>), a plan (◇) and the ones ahead (·), each with why in its tooltip.
    private void ShowChain(Advisor advisor)
    {
        string current = advisor.Next?.Def.Id ?? string.Empty;
        IReadOnlyList<StepDef> steps = advisor.Data.Steps;
        string key = string.Concat(current, ':', steps.Count(s => advisor.IsDone(s.Id)), ':', TranslationServer.GetLocale());
        if (key == _chainKey)
        {
            return;
        }

        _chainKey = key;
        while (_chainRows.Count < steps.Count)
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
            row.Visible = i < steps.Count;
            if (!row.Visible)
            {
                continue;
            }

            StepDef step = steps[i];
            bool done = advisor.IsDone(step.Id);
            bool now = step.Id == current;
            bool plan = !done && !now && Advisor.IsPlan(step);
            row.Text = (done ? "✓ " : now ? "> " : plan ? "◇ " : "· ") + Tr("goal." + step.Id + ".title") + (plan ? Tr("ui.advisor.plan") : string.Empty);
            row.TooltipText = Tr("goal." + step.Id + ".why") + (plan ? "\n" + Tr("ui.advisor.plan_tip") : string.Empty);
            row.ThemeTypeVariation = done ? UiTheme.GoodText : now ? UiTheme.Strong : UiTheme.Muted;
        }
    }

    // The conditions in words: one condition counting more than one as « 2/5» (a step only: a problem says its own numbers in the
    // hint); several of them in the details only, as «  (residents 2/4 · town hall —)».
    private string Progress(ContentCatalog content, IReadOnlyList<ConditionState> conditions, bool single)
    {
        var shown = conditions.Where(c => c.Condition.Kind != AdviceConditionKind.Era).ToList();
        if (shown.Count == 1 && single && shown[0].Target > 1)
        {
            return string.Create(CultureInfo.InvariantCulture, $"  {Math.Min(shown[0].Current, shown[0].Target)}/{shown[0].Target}");
        }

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
                AdviceConditionKind.Building => Tr(BuildingText.NameKey(c.Condition.Id!)) + (c.Condition.Level > 1 ? " " + Roman(c.Condition.Level) : string.Empty),
                AdviceConditionKind.Item => BuildingText.ItemName(this, content, c.Condition.Id!),
                AdviceConditionKind.Places => Tr("profession." + c.Condition.Id + ".plural"),
                AdviceConditionKind.Workers => BuildingText.Format(this, "ui.advisor.count.workers_of", Tr(BuildingText.NameKey(c.Condition.Id!))),
                _ => Tr("ui.advisor.count." + c.Condition.Kind.ToString().ToLowerInvariant()),
            };
            string value = c.Met ? "✓" : c.Target == 1 ? Tr("ui.advisor.missing") : string.Create(CultureInfo.InvariantCulture, $"{Math.Min(c.Current, c.Target)}/{c.Target}");
            text.Append(i == 0 ? string.Empty : " · ").Append(name).Append(' ').Append(value);
        }

        return text.Append(')').ToString();
    }

    // Why and what to do (or what it opens); for a step of an era the buildings and upgrades that era opens, from the data.
    private string Hint(ContentCatalog content, string id, string? era)
    {
        string why = Tr("goal." + id + ".why");
        string key = "goal." + id + ".opens";
        string opens = era is null ? Tr(key) : BuildingText.Format(this, key, Unlocks(content, era));
        return why + "\n" + opens;
    }

    // The new buildings by name and the upgrades by count: the whole list would fill the panel (the build menu has it all).
    private string Unlocks(ContentCatalog content, string era)
    {
        (IReadOnlyList<string> buildings, IReadOnlyList<(string Building, int Level)> upgrades) = MomentWatcher.Unlocks(content, era);
        string names = buildings.Count == 0
            ? BuildingText.Format(this, "ui.advisor.only_upgrades", upgrades.Count)
            : string.Join(", ", buildings.Select(b => Tr(BuildingText.NameKey(b))));
        if (upgrades.Count > 0 && buildings.Count > 0)
        {
            names += BuildingText.Format(this, "ui.advisor.and_upgrades", upgrades.Count);
        }

        return names;
    }

    // Building levels are written as on the cards: II, III.
    private static string Roman(int level) => level switch
    {
        2 => "II",
        3 => "III",
        4 => "IV",
        _ => level.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>The lesson's line as shown, or empty (smoke tests and the review shots read it).</summary>
    public string LessonLine => _lesson.Visible ? _lesson.Text : string.Empty;

    /// <summary>
    /// Step 4, wave 4.3 (A2-28): «Урок первого набега: ✓ стража или ополчение · ✗ колокол при вести дозорного · ✗ частокол у склада» while the first
    /// raid's lesson is pending (<see cref="Advisor.Lesson"/>), or null; the raid's banner shows the same line.
    /// </summary>
    public static string? LessonText(Node node, Simulation sim, FirstRaidLessonDef? lesson)
    {
        ArgumentNullException.ThrowIfNull(node);
        IReadOnlyList<LessonTickState> ticks = Advisor.Lesson(sim, lesson);
        if (ticks.Count == 0)
        {
            return null;
        }

        string parts = string.Join("  ·  ", ticks.Select(t => (t.State.Met ? "✓ " : "✗ ") + node.Tr("goal.first_raid." + t.Id)));
        return string.Format(CultureInfo.InvariantCulture, node.Tr("goal.first_raid.title"), parts);
    }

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

    // A line's label: wraps, takes the click (it opens the details), its text is translated by the panel.
    private static Label LineLabel(string variation) => new()
    {
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        MouseFilter = MouseFilterEnum.Stop,
        SizeFlagsHorizontal = SizeFlags.ExpandFill,
        SizeFlagsVertical = SizeFlags.ShrinkCenter,
        ThemeTypeVariation = variation,
        AutoTranslateMode = AutoTranslateModeEnum.Disabled,
    };

    private static Label Small(float width) => new()
    {
        ThemeTypeVariation = UiTheme.Muted,
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        CustomMinimumSize = new Vector2(width, 0),
        MouseFilter = MouseFilterEnum.Stop,
    };

    // The advisor's memory next to the saves, when it changed.
    private void Save()
    {
        _sinceSave = 0;
        if (_advisor is null || _path.Length == 0 || _seen is null)
        {
            return;
        }

        string json = _advisor.ToJson();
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
            GD.PushWarning($"Advisor: {_path} could not be written ({e.Message}).");
        }
    }

    // One line of the panel: its text with the hint in the tooltip; something done shows «✓ title» in green, fades, and the next
    // text fades in.
    private sealed class Line
    {
        private readonly string _plain;
        private double _doneLeft;
        private string? _pendingText;
        private string _pendingTip = string.Empty;
        private string _pendingVariation = string.Empty;
        private bool _hasPending;

        internal Line(Control root, Label title, string plain)
        {
            Root = root;
            Title = title;
            _plain = plain;
            Root.Visible = false;
        }

        internal Control Root { get; }

        internal Label Title { get; }

        // True while something done is shown in green.
        internal bool Busy => _doneLeft > 0;

        internal string Text => Root.Visible ? Title.Text : string.Empty;

        internal void Reset()
        {
            _doneLeft = 0;
            _hasPending = false;
            Root.Modulate = Colors.White;
            Title.ThemeTypeVariation = _plain;
        }

        // The line's words (null hides it); while something done is still shown in green, they wait for it to fade.
        internal void Set(string? text, string tip, string variation)
        {
            if (_doneLeft > 0)
            {
                (_pendingText, _pendingTip, _pendingVariation, _hasPending) = (text, tip, variation, true);
                return;
            }

            Write(text, tip, variation);
        }

        internal void Done(string title)
        {
            _doneLeft = DoneSeconds;
            Root.Visible = true;
            Root.Modulate = Colors.White;
            Title.Text = "✓ " + title;
            Title.ThemeTypeVariation = UiTheme.GoodText;
            Title.TooltipText = string.Empty;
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

            Title.ThemeTypeVariation = _plain;
            Root.Modulate = Colors.Transparent;
            if (_hasPending)
            {
                Write(_pendingText, _pendingTip, _pendingVariation);
                _hasPending = false;
            }
            else
            {
                Root.Visible = false;
            }

            Root.CreateTween().TweenProperty(Root, "modulate:a", 1f, FadeSeconds);
        }

        private void Write(string? text, string tip, string variation)
        {
            Root.Visible = text is not null;
            if (text is null)
            {
                return;
            }

            if (Title.Text != text)
            {
                Title.Text = text;
            }

            Title.ThemeTypeVariation = variation;
            Title.TooltipText = tip;
        }
    }
}

/// <summary>
/// The advisor's data of the running game (<c>data/ui/advisor.json</c>, step 2 wave 2.5), read once. A missing or invalid file is not
/// fatal: it is logged and the game runs without the advisor and the storage toasts.
/// </summary>
public static class AdvisorConfig
{
    private static AdvisorFile? _shared;
    private static bool _loaded;

    /// <summary>The data, or null when it could not be read.</summary>
    public static AdvisorFile? Shared
    {
        get
        {
            if (!_loaded)
            {
                _loaded = true;
                string path = $"{GodotContentSource.ResolveDataRoot()}/{AdvisorFile.Folder}/{AdvisorFile.FileName}";
                string text = Godot.FileAccess.GetFileAsString(path);
                try
                {
                    _shared = text.Length == 0 ? null : AdvisorFile.Parse(text);
                }
                catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException)
                {
                    GD.PushWarning($"Advisor: {path} is invalid ({e.Message}).");
                }

                if (_shared is null && text.Length == 0)
                {
                    GD.PushWarning($"Advisor: cannot read {path}; the game runs without the advisor.");
                }
            }

            return _shared;
        }
    }
}
