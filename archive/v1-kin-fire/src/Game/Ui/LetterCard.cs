using Game.Cinema;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// A letter (ADR 0019, <c>docs/audit/_atm_4_cinema.md</c> §2.4): a parchment card with a wax seal (its shape tells the kind of news
/// without colour: a red triangle a threat, a green circle good news, a blue square trade and neighbours), a title, the text written
/// letter by letter with a drop cap, the signature, and the buttons: «Показать» (when the news has a place), an extra action (the
/// market for a caravan), «Пойти по следу» in the letter of a raid's end and of
/// the track while the raid's camp is still to be found (concept rework step 1, Р5; disabled with Core's reason when nobody can go),
/// «Ответный поход» in the letter of a raid's end once its camp is found (iteration 2 И4) and «Понял». A click on the text finishes the
/// writing. Step 2 wave 2.6c (UX-17): the letter opens in the news column (<see cref="ToastHost.Adopt"/>), as wide as the column, under
/// the pinned messages, no longer in the middle of the screen. The director decides when it shows and whether the game pauses meanwhile.
/// </summary>
public partial class LetterCard : PanelContainer
{
    private const string OkKey = "letter.button.ok";
    private const string ShowKey = "letter.button.show";
    private const string ShowMapKey = "letter.button.show_map";

    // [на глаз] Height of the camp's sketch above the words of its letter, in design pixels.
    private const float SketchHeight = 150f;
    private const string RetaliateKey = "letter.button.retaliate";
    private const string TrackKey = "letter.button.track";
    private const string SearchKey = "letter.button.search";

    private TextureRect _seal = null!;
    private Label _title = null!;
    private RichTextLabel _body = null!;
    private Label _signature = null!;
    private Button _show = null!;
    private Button _extra = null!;
    private Button _retaliate = null!;
    private Button _track = null!;
    private Button _search = null!;
    private Button _review = null!;
    private Button _muster = null!;
    private CampSketchView _sketchView = null!;
    private int _foundCamp;
    private Button _ok = null!;
    private readonly Button[] _ways = new Button[2];
    private readonly int[] _wayArgs = new int[2];
    private Button _waySelf = null!;
    private TypeWriter _writer = null!;

    /// <summary>Step 3b, wave 3б.14 (A2-07): true while a scout waits at a fork for the player's word; the game root sets it.</summary>
    public static Func<bool>? ForkOpen { get; set; }

    /// <summary>Step 3b, wave 3б.14 (A2-07): answers the scout at the fork (<c>ScoutOrderCommand</c> with the way); the game root sets it.</summary>
    public static Action<int>? AnswerFork { get; set; }

    /// <summary>True while the letter offers the ways of a fork (smoke tests and screenshots).</summary>
    public bool ForkOffered => _waySelf.Visible;

    /// <summary>The texts of the fork's buttons as shown, in order (the two ways, then «Решай сам»), or none (smoke tests).</summary>
    public IReadOnlyList<string> ForkTexts => _waySelf.Visible ? [_ways[0].Text, _ways[1].Text, _waySelf.Text] : [];

    /// <summary>
    /// Iteration 2 И4: the camp an answer to the raid just ended would aim at (the last raid's source while it can be attacked), or 0; the
    /// army window sets it. The letter of a beaten or retreated raid offers «Ответный поход»
    /// only while it names one.
    /// </summary>
    public static Func<int>? RetaliationTarget { get; set; }

    /// <summary>Iteration 2 И4: aims the target card of the army window at a camp.</summary>
    public static Action<int>? Retaliate { get; set; }

    /// <summary>
    /// Concept rework step 1 (Р5): the camp of the last raid while it is still to be found on its track, or 0; the game root sets it. The letters of
    /// a raid's end and of the track offer «Пойти по следу» while it names one.
    /// </summary>
    public static Func<int>? TrackTarget { get; set; }

    /// <summary>Concept rework step 1: why «Пойти по следу» cannot go now (the text of Core's reason), or null; the game root sets it.</summary>
    public static Func<string?>? TrackRefusal { get; set; }

    /// <summary>Concept rework step 1: sends somebody on the last raid's track (<c>TrackRaidCommand</c>); the game root sets it.</summary>
    public static Action? Track { get; set; }

    /// <summary>Concept rework step 1: who would go on the track now (the tooltip of an enabled «Пойти по следу»); the game root sets it.</summary>
    public static Func<string>? TrackNote { get; set; }

    /// <summary>Step 3b wave 3б.5 (A2-04): true while there is an investigation to show on the board of the clues; the game root sets it.</summary>
    public static Func<bool>? SearchAvailable { get; set; }

    /// <summary>Step 3b wave 3б.5 (A2-04): opens the window «Мир» on the board of the clues; the game root sets it.</summary>
    public static Action? Search { get; set; }

    /// <summary>Step 3b wave 3б.16 (A2-29): true while the last raid can be reviewed; the game root sets it.</summary>
    public static Func<bool>? ReviewAvailable { get; set; }

    /// <summary>Step 3b wave 3б.16 (A2-29): lays the review of the last raid over the town; the game root sets it.</summary>
    public static Action? Review { get; set; }

    /// <summary>Step 3b wave 3б.17 (VIS-31): the sketch of the camp numbered so (null: none); the game root sets it.</summary>
    public static Func<int, CampSketch?>? SketchOf { get; set; }

    /// <summary>Step 3b wave 3б.17 (VIS-31): opens the card of the camp numbered so on the map for a march; the game root sets it.</summary>
    public static Action<int>? Muster { get; set; }

    /// <summary>The sketch of the camp the letter shows now, or null.</summary>
    public CampSketch? ShownSketch => _sketchView.Sketch;

    /// <summary>True while «Собрать войско» is offered.</summary>
    public bool MusterOffered => _muster.Visible;

    /// <summary>The button «Собрать войско».</summary>
    public Button MusterButton => _muster;

    /// <summary>True while the letter offers «Разбор» (smoke tests).</summary>
    public bool ReviewOffered => _review.Visible;

    /// <summary>«Разбор» itself (smoke tests press it as the player does).</summary>
    public Button ReviewButton => _review;

    /// <summary>True while the letter offers «Розыск» (smoke tests).</summary>
    public bool SearchOffered => _search.Visible;

    /// <summary>«Розыск» itself (smoke tests press it as the player does).</summary>
    public Button SearchButton => _search;

    /// <summary>True while the letter offers «Ответный поход» (smoke tests).</summary>
    public bool RetaliationOffered => _retaliate.Visible;

    /// <summary>True while the letter offers «Пойти по следу» (smoke tests).</summary>
    public bool TrackOffered => _track.Visible;

    /// <summary>The reason «Пойти по следу» is disabled (its tooltip), or empty (smoke tests).</summary>
    public string TrackReason => _track.Disabled ? _track.TooltipText : string.Empty;

    /// <summary>The extra action offered (the market for a caravan), or empty (smoke tests).</summary>
    public string ExtraText => _extra.Visible ? _extra.Text : string.Empty;

    /// <summary>«Пойти по следу» itself (the click gauge of step 2 presses it as the player does).</summary>
    public Button TrackButton => _track;

    /// <summary>The player closed the letter.</summary>
    public event Action? Closed;

    /// <summary>The player asked to see the place.</summary>
    public event Action? ShowRequested;

    /// <summary>The player pressed the extra action.</summary>
    public event Action? ExtraRequested;

    /// <summary>The card shown, or null.</summary>
    public MomentCard? Card { get; private set; }

    /// <summary>The written text as shown (smoke tests).</summary>
    public string BodyText => _body.GetParsedText();

    /// <summary>The title as shown (smoke tests).</summary>
    public string TitleText => _title.Text;

    /// <summary>True when the letter is fully written.</summary>
    public bool IsWritten => _writer.IsDone;

    /// <summary>Q28 (VIS-26): the shield of the camp a raid letter is about (the director sets its arms before presenting), hidden otherwise.</summary>
    public CrestView Crest { get; private set; } = null!;

    public override void _Ready()
    {
        Name = "LetterCard";
        Visible = false;
        // A letter is paper (ADR 0041): the sheet, its ink and its buttons are «Пергамент» in the «Хрусталь» interface.
        Theme = UiTheme.Paper;
        ThemeTypeVariation = UiTheme.LetterPanel;
        MouseFilter = MouseFilterEnum.Stop;

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.LooseColumn };
        AddChild(column);
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.LooseRow };
        _seal = new TextureRect
        {
            CustomMinimumSize = new Vector2(Tok.IconL, Tok.IconL),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
            TextureFilter = TextureFilterEnum.Nearest,
        };
        head.AddChild(_seal);
        _title = UiTheme.Label(string.Empty, UiTheme.LetterTitle);
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _title.VerticalAlignment = VerticalAlignment.Center;
        _title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _title.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        head.AddChild(_title);
        Crest = new CrestView(Tok.IconL) { Name = "Crest" };
        head.AddChild(Crest);
        column.AddChild(head);

        // Step 3b wave 3б.17 (VIS-31): the letter of a camp found carries its sketch in ink above the words.
        _sketchView = new CampSketchView { Name = "CampSketch", CustomMinimumSize = new Vector2(0, SketchHeight), Visible = false };
        column.AddChild(_sketchView);
        _body = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            ThemeTypeVariation = UiTheme.LetterRich,
            MouseFilter = MouseFilterEnum.Stop,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            // The wrap width is known before the first layout, so the card is not measured one letter wide (and screen tall): the
            // column's width less the sheet's margins.
            CustomMinimumSize = new Vector2(Hud.SatelliteWidth - (2 * (Tok.SpaceXxl + Tok.SpaceS)), 0),
        };
        _body.GuiInput += OnBodyInput;
        column.AddChild(_body);
        _writer = new TypeWriter(_body);

        _signature = UiTheme.Label(string.Empty, UiTheme.Signature, HorizontalAlignment.Right);
        _signature.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        column.AddChild(_signature);

        var buttons = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
        _show = UiKit.Button(ShowKey, () => ShowRequested?.Invoke());
        _extra = UiKit.Button(string.Empty, () => ExtraRequested?.Invoke());
        _extra.ThemeTypeVariation = UiTheme.DangerButton;
        _retaliate = UiKit.Button(RetaliateKey, PressRetaliate);
        _track = UiKit.Button(TrackKey, PressTrack);
        _search = UiKit.Button(SearchKey, PressSearch);
        _review = UiKit.Button("letter.button.review", PressReview);
        _muster = UiKit.Button("letter.button.muster", PressMuster);
        _ok = UiKit.Button(OkKey, Close);
        _ok.ThemeTypeVariation = UiTheme.AccentButton;
        _ok.CustomMinimumSize = new Vector2((2 * Tok.IconXl) + Tok.SpaceM, Tok.ButtonHeight);

        // Step 3b, wave 3б.14 (A2-07): the fork's two ways and «Решай сам», a row of their own over the usual buttons.
        var fork = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
        for (int i = 0; i < _ways.Length; i++)
        {
            int index = i;
            _ways[i] = UiKit.Button(string.Empty, () => PressFork(index));
            _ways[i].AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            _ways[i].Visible = false;
            fork.AddChild(_ways[i]);
        }

        _waySelf = UiKit.Button("letter.button.fork_self", () => PressFork(-1));
        _waySelf.Visible = false;
        fork.AddChild(_waySelf);
        column.AddChild(fork);
        buttons.AddChild(_show);
        buttons.AddChild(_extra);
        buttons.AddChild(_review);
        buttons.AddChild(_muster);
        buttons.AddChild(_search);
        buttons.AddChild(_track);
        buttons.AddChild(_retaliate);
        buttons.AddChild(_ok);
        column.AddChild(buttons);
    }

    /// <summary>
    /// Shows <paramref name="card"/>: <paramref name="extraKey"/> names the extra action (empty: none), <paramref name="instant"/>
    /// shows the text at once, <paramref name="charsPerSecond"/> is the writing speed.
    /// </summary>
    public void Present(MomentCard card, string extraKey, bool instant, float charsPerSecond)
    {
        ArgumentNullException.ThrowIfNull(card);
        Card = card;
        _seal.Texture = UiTheme.Piece(card.Seal switch
        {
            SealKind.Threat => "seal_threat",
            SealKind.Diplomacy => "seal_diplomacy",
            _ => "seal_good",
        });
        _seal.Visible = _seal.Texture is not null;
        _title.Text = LineText.Of(card.LetterTitle);
        _body.Text = DropCap(LineText.Of(card.LetterBody));
        _signature.Text = card.Signature is null ? string.Empty : "— " + LineText.Of(card.Signature);
        _show.Visible = card.Moment.HasPlace;

        // Step 3b wave 3б.17 (VIS-31): the camp found — its sketch above, «Показать на карте» and «Собрать войско» (the card of that camp on the map).
        bool found = MomentText.IsCampFound(card.Moment) && card.Moment.Numbers.Count > 0;
        _foundCamp = found ? (int)card.Moment.Numbers[0] : 0;
        _sketchView.Sketch = found ? SketchOf?.Invoke(_foundCamp) : null;
        _show.Text = found ? ShowMapKey : ShowKey;
        _muster.Visible = found && Muster is not null;
        _extra.Visible = extraKey.Length > 0;
        _extra.Text = extraKey;
        bool raidEnd = card.Moment.Kind is MomentKind.RaidDefeated or MomentKind.RaidRetreated;
        _retaliate.Visible = raidEnd && Retaliate is not null && (RetaliationTarget?.Invoke() ?? 0) != 0;

        // Step 3b wave 3б.16 (A2-29): the letter of a raid's end offers the review of that raid, the diagram over the town.
        _review.Visible = raidEnd && Review is not null && (ReviewAvailable?.Invoke() ?? false);

        // Concept rework step 1 (Р5): the camp is found on the track; the button says why it cannot go when it cannot (like the other buttons).
        _track.Visible = (raidEnd || MomentText.OffersTrack(card.Moment)) && Track is not null && (TrackTarget?.Invoke() ?? 0) != 0;
        string? refusal = _track.Visible ? TrackRefusal?.Invoke() : null;
        _track.Disabled = refusal is not null;
        _track.TooltipText = refusal ?? (_track.Visible ? TrackNote?.Invoke() ?? string.Empty : string.Empty);

        // Step 3b wave 3б.5 (A2-04): the news of a raid and of its track offers the board of the clues (the search for the camp).
        // Step 3b, wave 3б.11 (A2-19): so does the letter of a resident carried off (where they hold him is the camp the search looks for).
        bool searchable = raidEnd || card.Moment.Kind is MomentKind.RaidWarning or MomentKind.ResidentAbducted || MomentText.IsTrack(card.Moment);
        _search.Visible = searchable && Search is not null && (SearchAvailable?.Invoke() ?? false);

        // Step 3b, wave 3б.14 (A2-07): the letter of a scout at a fork offers its ways while he still waits.
        IReadOnlyList<(int Way, Core.Raids.CompassDirection Direction, int Walkers, bool Packs)> ways = MomentText.ForkWays(card.Moment);
        bool fork = MomentText.IsFork(card.Moment) && ways.Count == _ways.Length && AnswerFork is not null && (ForkOpen?.Invoke() ?? false);
        for (int i = 0; i < _ways.Length; i++)
        {
            _ways[i].Visible = fork;
            if (fork)
            {
                _wayArgs[i] = ways[i].Way;
                _ways[i].Text = string.Format(System.Globalization.CultureInfo.InvariantCulture, Tr("letter.button.fork_way"), Tr(MomentText.ToKey(ways[i].Direction)),
                    ways[i].Walkers);
            }
        }

        _waySelf.Visible = fork;
        _writer.CharsPerSecond = charsPerSecond;
        Visible = true;
        _writer.Start(instant);
    }

    /// <summary>
    /// «Ответный поход» (iteration 2 И4; smoke tests press it): the panel of the player's raid aims at the camp the raid came from, and the
    /// letter closes. The march itself is the panel's second click, or the panel says what it lacks.
    /// </summary>
    public void PressRetaliate()
    {
        if (RetaliationTarget?.Invoke() is int target and not 0)
        {
            Retaliate?.Invoke(target);
        }

        Close();
    }

    /// <summary>
    /// «Пойти по следу» (concept rework step 1, Р5; smoke tests press it): somebody goes on the last raid's track, and the letter closes. A
    /// refused press (the button is disabled then) does nothing.
    /// </summary>
    public void PressTrack()
    {
        if ((TrackTarget?.Invoke() ?? 0) != 0 && TrackRefusal?.Invoke() is null)
        {
            Track?.Invoke();
        }

        Close();
    }

    /// <summary>
    /// «Собрать войско» (step 3b wave 3б.17, VIS-31; smoke tests press it): the window «Мир» opens on the card of the camp that was found, and the letter
    /// closes.
    /// </summary>
    public void PressMuster()
    {
        if (_foundCamp != 0)
        {
            Muster?.Invoke(_foundCamp);
        }

        Close();
    }

    /// <summary>«Разбор» (step 3b wave 3б.16, A2-29; smoke tests press it): the review of the last raid is laid over the town, and the letter closes.</summary>
    public void PressReview()
    {
        if (ReviewAvailable?.Invoke() ?? false)
        {
            Review?.Invoke();
        }

        Close();
    }

    /// <summary>«Розыск» (step 3b wave 3б.5, A2-04; smoke tests press it): the window «Мир» opens on the board of the clues, and the letter closes.</summary>
    public void PressSearch()
    {
        if (SearchAvailable?.Invoke() ?? false)
        {
            Search?.Invoke();
        }

        Close();
    }

    /// <summary>
    /// Step 3b, wave 3б.14 (A2-07; smoke tests and screenshots press it): the answer at the fork — way <paramref name="index"/> of the letter (−1: «Решай сам»)
    /// — and the letter closes. Nothing while no scout waits.
    /// </summary>
    public void PressFork(int index)
    {
        if (_waySelf.Visible && (ForkOpen?.Invoke() ?? false))
        {
            AnswerFork?.Invoke(index >= 0 && index < _wayArgs.Length ? _wayArgs[index] : Core.Raids.TrackFork.Self);
        }

        Close();
    }

    /// <summary>Closes the letter.</summary>
    public void Close()
    {
        if (!Visible)
        {
            return;
        }

        Visible = false;
        Card = null;
        Closed?.Invoke();
    }

    public override void _Process(double delta)
    {
        if (Visible)
        {
            _writer.Advance(delta);
        }
    }

    // Esc closes the letter before the pause menu sees it.
    public override void _Input(InputEvent @event)
    {
        if (Visible && @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    private void OnBodyInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && !_writer.IsDone)
        {
            _writer.Finish();
            AcceptEvent();
        }
    }

    // The first letter bigger, in the title font and the ink of the letter's title (the illuminated initial of a manuscript).
    private string DropCap(string text)
    {
        string safe = text.Replace("[", "[lb]", StringComparison.Ordinal);
        if (safe.Length == 0)
        {
            return safe;
        }

        string color = GetThemeColor("font_color", UiTheme.LetterTitle).ToHtml(false);
        int size = GetThemeFontSize("normal_font_size", UiTheme.LetterRich) + 16;
        return $"[font_size={size}][color=#{color}]{safe[0]}[/color][/font_size]{safe[1..]}";
    }
}
