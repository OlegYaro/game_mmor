using System.Globalization;
using Core.Sim;
using Game.Menu;
using Game.Sim;
using Game.Ui.Kit;
using Game.World;
using Godot;

namespace Game.Ui;

/// <summary>
/// The window «Новая игра» (UI v2 wave 7, FINAL-SPEC §5.9 screen 11, iteration 2 В13): three columns — the difficulty (three cards)
/// and the map size (two), the mode of the party (soft or iron, with what it means) and the scouting, the seed of the world (number or
/// text, «Случайное») with a summary of the choice; «Назад Esc» and «Начать Enter» in the foot. Every option is one the game has: the
/// data's lists, the defaults preselected (wave 5b, <see cref="PartyChoice"/>). Step 2 wave 2.5: no goal to choose — every party plays
/// the one arc «Летопись в трёх актах». The random seed is only the default in the box; the seed that starts the game is the
/// deterministic input (FR-SAVE-05).
/// </summary>
public partial class NewGamePanel : MenuWindow
{
    private static readonly string[] _difficultyIcons = ["state_home", "order_hold", "layer_raid"];

    private readonly List<ChoiceCard> _difficultyCards = [];
    private readonly List<ChoiceCard> _sizeCards = [];
    private readonly VBoxContainer _modeBox;
    private readonly LineEdit _seed;
    private readonly Label _modeDesc;
    private readonly VBoxContainer _summary;
    private readonly MenuItemButton _start;
    private readonly Segmented _scouting;
    private readonly Label _scoutingDesc;
    private CrestView _armsView = null!;
    private int _armsIndex;
    private Segmented? _mode;
    private string[] _modeIds = [];
    private Difficulty _difficulty = Difficulty.Normal;
    private int _size = NewGameOptions.DefaultMapSize;

    /// <summary>Map sizes offered in the menu (P-07); 512 stays available through <c>--size</c> only.</summary>
    public static readonly int[] MenuSizes = [1024, 2048];

    /// <summary>The window and its three columns (the modes come with <see cref="SetParty"/>).</summary>
    public NewGamePanel()
        : base("NewGameWindow", Tok.Menu.NewGameWidth, Tok.Menu.NewGameHeight, "order_follow", "ui.newgame.title")
    {
        SubLabel.Text = "ui.newgame.sub";
        CloseRequested += () => BackPressed?.Invoke();
        var columns = new HBoxContainer { Name = "Columns", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        columns.AddChild(MenuKit.Gap(0, 0));
        Body.AddChild(columns);

        // Column 1: the difficulty and the map size.
        VBoxContainer first = Column(Tok.Menu.NewGameColumn);
        first.AddChild(MenuKit.Section("ui.newgame.difficulty"));
        for (int i = 0; i < DifficultyNames.All.Count; i++)
        {
            Difficulty difficulty = DifficultyNames.All[i];
            string name = DifficultyNames.ToName(difficulty);
            var card = new ChoiceCard("Difficulty" + name, _difficultyIcons[Math.Min(i, _difficultyIcons.Length - 1)], "ui.difficulty." + name, "ui.difficulty." + name + ".desc");
            card.Pressed += () => ChooseDifficulty(difficulty);
            _difficultyCards.Add(card);
            first.AddChild(card);
        }

        first.AddChild(MenuKit.Gap(0, Tok.SpaceS));
        first.AddChild(MenuKit.Section("ui.newgame.map_size"));
        var sizes = new HBoxContainer { Name = "Sizes", MouseFilter = MouseFilterEnum.Ignore };
        foreach (int size in MenuSizes)
        {
            int chosen = size;
            string key = "ui.newgame.size." + size.ToString(CultureInfo.InvariantCulture);
            var card = new ChoiceCard("Size" + size.ToString(CultureInfo.InvariantCulture), null, key, key + ".desc") { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            card.Pressed += () => ChooseSize(chosen);
            _sizeCards.Add(card);
            sizes.AddChild(card);
        }

        first.AddChild(sizes);
        columns.AddChild(first);

        // Column 2: the mode of the party and the scouting.
        VBoxContainer second = Column(Tok.Menu.NewGameColumn);
        second.AddChild(MenuKit.Section("ui.newgame.mode"));
        _modeBox = new VBoxContainer { Name = "Mode", MouseFilter = MouseFilterEnum.Ignore };
        second.AddChild(_modeBox);
        _modeDesc = UiTheme.Label(string.Empty, UiTheme.Muted);
        _modeDesc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        second.AddChild(_modeDesc);

        // Concept rework step 1 (A2-38): how a raid's camp is found — on its track (by default) or at once («лёгкая разведка»).
        second.AddChild(MenuKit.Gap(0, Tok.SpaceS));
        second.AddChild(MenuKit.Section("ui.newgame.scouting"));
        _scouting = new Segmented("Scouting", ["ui.newgame.scouting.track", "ui.newgame.scouting.easy"]);
        _scouting.Chosen += _ => ShowScouting();
        second.AddChild(_scouting);
        _scoutingDesc = UiTheme.Label(string.Empty, UiTheme.Muted);
        _scoutingDesc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        second.AddChild(_scoutingDesc);
        columns.AddChild(second);

        // Column 3: the seed and the summary.
        VBoxContainer third = Column(0);
        third.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        third.AddChild(MenuKit.Section("ui.newgame.advanced"));
        var seedRow = new HBoxContainer { Name = "SeedRow", MouseFilter = MouseFilterEnum.Ignore };
        _seed = new LineEdit { Name = "Seed", SizeFlagsHorizontal = SizeFlags.ExpandFill, MaxLength = 40, CustomMinimumSize = new Vector2(0, Tok.FieldHeight) };
        _seed.TextSubmitted += _ => Start();
        _seed.TextChanged += _ =>
        {
            _armsIndex = 0;
            ShowSummary();
            ShowArms();
        };
        seedRow.AddChild(_seed);
        var random = new MenuItemButton("NewGameRandom", ButtonKind.Secondary, "ui.newgame.random", "state_rise");
        random.Pressed += Randomize;
        seedRow.AddChild(random);
        third.AddChild(seedRow);
        Label seedHint = UiTheme.Label("ui.newgame.seed_hint", UiTheme.Muted);
        seedHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        third.AddChild(seedHint);

        // Step 4 wave 4.8 (VIS-15): the arms of the family — by the seed unless the player picks others.
        third.AddChild(MenuKit.Gap(0, Tok.SpaceS));
        third.AddChild(MenuKit.Section("ui.newgame.arms"));
        var armsRow = new HBoxContainer { Name = "ArmsRow", MouseFilter = MouseFilterEnum.Ignore };
        _armsView = new CrestView(Tok.IconL * 2) { Name = "ArmsView", SizeFlagsVertical = SizeFlags.ShrinkCenter };
        armsRow.AddChild(_armsView);
        var armsWords = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        Label armsHint = UiTheme.Label("ui.newgame.arms_hint", UiTheme.Muted);
        armsHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        armsWords.AddChild(armsHint);
        var another = new MenuItemButton("NewGameArms", ButtonKind.Secondary, "ui.newgame.arms_other", "state_rise");
        another.Pressed += () =>
        {
            _armsIndex++;
            ShowArms();
        };
        armsWords.AddChild(another);
        armsRow.AddChild(armsWords);
        third.AddChild(armsRow);
        third.AddChild(MenuKit.Gap(0, Tok.SpaceS));
        third.AddChild(MenuKit.Section("ui.newgame.summary"));
        _summary = new VBoxContainer { Name = "Summary", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        third.AddChild(_summary);
        columns.AddChild(third);
        columns.AddChild(MenuKit.Gap(0, 0));

        var back = new MenuItemButton("NewGameBack", ButtonKind.Secondary, "ui.menu.back", key: "Esc");
        back.Pressed += () => BackPressed?.Invoke();
        Foot.AddChild(back);
        Foot.AddChild(MenuKit.Fill());
        Label wait = UiTheme.Label("ui.newgame.wait", UiTheme.Muted);
        wait.VerticalAlignment = VerticalAlignment.Center;
        Foot.AddChild(wait);
        _start = new MenuItemButton("NewGameStart", ButtonKind.Primary, "ui.newgame.start", key: "Enter");
        _start.Pressed += Start;
        Foot.AddChild(_start);
        ChooseDifficulty(_difficulty);
        ChooseSize(_size);
        _scouting.Select(0);
        ShowScouting();
        Randomize();
    }

    /// <summary>True when «Лёгкая разведка» is chosen (concept rework step 1, A2-38).</summary>
    public bool EasyScouting => _scouting.Selected == 1;

    /// <summary>Chooses «Лёгкая разведка» or the track, as the player would (smoke tests).</summary>
    public void ChooseScouting(bool easy) => _scouting.Select(easy ? 1 : 0);

    /// <summary>The player pressed Start: the options of the world and the party's choice.</summary>
    public event Action<NewGameOptions, PartyChoice>? StartRequested;

    /// <summary>The player pressed Back (or the cross, or Esc).</summary>
    public event Action? BackPressed;

    /// <summary>The difficulty chosen (smoke tests and review shots).</summary>
    public Difficulty ChosenDifficulty => _difficulty;

    /// <summary>The map size chosen (smoke tests and review shots).</summary>
    public int ChosenSize => _size;

    /// <summary>The mode chosen (the default before the content's modes are in).</summary>
    public string ChosenMode => _mode is { Selected: >= 0 } m && m.Selected < _modeIds.Length ? _modeIds[m.Selected] : PartyChoice.DefaultMode;

    /// <summary>The cards of the difficulties, in the order of <see cref="DifficultyNames.All"/>.</summary>
    public IReadOnlyList<ChoiceCard> DifficultyCards => _difficultyCards;

    /// <summary>The cards of the map sizes, in the order of <see cref="MenuSizes"/>.</summary>
    public IReadOnlyList<ChoiceCard> SizeCards => _sizeCards;

    /// <summary>The seed box.</summary>
    public LineEdit SeedBox => _seed;

    /// <summary>Puts a fresh random seed into the box (the UI default only).</summary>
    public void Randomize()
    {
        _seed.Text = (((ulong)GD.Randi() << 32) | GD.Randi()).ToString(CultureInfo.InvariantCulture);
        _armsIndex = 0;
        ShowArms();
    }

    /// <summary>The arms of the family the start would make: the seed's (variant 0) or the one the player cycled to (VIS-15).</summary>
    public FamilyArms ChosenArms => SeedText.TryParse(_seed.Text, out ulong seed) ? FamilyCrest.Variant(seed, _armsIndex) : FamilyCrest.Variant(0, _armsIndex);

    /// <summary>The shield shown in the panel (smoke tests and review shots).</summary>
    public CrestView ArmsView => _armsView;

    /// <summary>Cycles to the next arms, as the button does (smoke tests).</summary>
    public void NextArms()
    {
        _armsIndex++;
        ShowArms();
    }

    private void ShowArms()
    {
        if (_armsView is not null)
        {
            _armsView.Family = ChosenArms;
        }
    }

    /// <summary>Nothing to focus on open: the seed box takes the keys only when clicked (N, Enter and Esc stay the menu's).</summary>
    public void FocusSeed() => _seed.ReleaseFocus();

    /// <summary>Starts with the choice shown (Enter, «Начать»).</summary>
    public void Start()
    {
        if (!SeedText.TryParse(_seed.Text, out ulong seed))
        {
            Randomize();
            SeedText.TryParse(_seed.Text, out seed);
        }

        // Step 4 wave 4.8 (VIS-15): a chosen coat of arms is written next to the save when the host starts the game; the seed's needs no file.
        FamilyArmsStore.Pending = _armsIndex > 0 ? FamilyCrest.Variant(seed, _armsIndex) : null;
        StartRequested?.Invoke(new NewGameOptions(seed, _size, _difficulty), new PartyChoice(ChosenMode, EasyScouting));
    }

    /// <summary>Fills the modes from the content (the menu calls it once the content is loaded).</summary>
    public void SetParty(Core.Content.ChiefBalanceDef chief)
    {
        ArgumentNullException.ThrowIfNull(chief);
        _modeIds = [.. chief.Modes.Select(m => m.Id).OrderBy(id => id == PartyChoice.DefaultMode ? 0 : 1)];
        _mode?.QueueFree();
        _mode = new Segmented("PartyMode", [.. _modeIds.Select(id => "party.mode." + id + ".name")]);
        _mode.Chosen += _ => ShowMode();
        _modeBox.AddChild(_mode);
        ShowMode();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && _summary is not null)
        {
            ShowSummary();
        }
    }

    private static VBoxContainer Column(int width) =>
        new() { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(width, 0) };

    private void ChooseDifficulty(Difficulty difficulty)
    {
        _difficulty = difficulty;
        for (int i = 0; i < _difficultyCards.Count; i++)
        {
            _difficultyCards[i].Chosen = DifficultyNames.All[i] == difficulty;
        }

        ShowSummary();
    }

    private void ChooseSize(int size)
    {
        _size = size;
        for (int i = 0; i < _sizeCards.Count; i++)
        {
            _sizeCards[i].Chosen = MenuSizes[i] == size;
        }

        ShowSummary();
    }

    private void ShowScouting()
    {
        _scoutingDesc.Text = EasyScouting ? "ui.newgame.scouting.easy.desc" : "ui.newgame.scouting.track.desc";
        ShowSummary();
    }

    private void ShowMode()
    {
        if (_mode is { Selected: >= 0 } mode && mode.Selected < _modeIds.Length)
        {
            _modeDesc.Text = "party.mode." + _modeIds[mode.Selected] + ".desc";
        }

        ShowSummary();
    }

    // «✓ Обычная · 1024 × 1024 · Мягкий · зерно …»: what «Начать» will make.
    private void ShowSummary()
    {
        if (_summary is null)
        {
            return;
        }

        var parts = new List<string>
        {
            Tr("ui.difficulty." + DifficultyNames.ToName(_difficulty)),
            Tr("ui.newgame.size." + _size.ToString(CultureInfo.InvariantCulture)),
        };
        if (_mode is { Selected: >= 0 } mode && mode.Selected < _modeIds.Length)
        {
            parts.Add(Tr("party.mode." + _modeIds[mode.Selected] + ".name"));
        }

        if (_scouting is not null && EasyScouting)
        {
            parts.Add(Tr("ui.newgame.scouting.easy"));
        }

        string seed = SeedText.TryParse(_seed.Text, out ulong value) ? value.ToString(CultureInfo.InvariantCulture) : Tr("ui.newgame.seed_random");
        parts.Add(string.Format(CultureInfo.InvariantCulture, Tr("ui.newgame.summary_seed"), seed));
        foreach (Node child in _summary.GetChildren())
        {
            _summary.RemoveChild(child);
            child.QueueFree();
        }

        foreach (string part in parts)
        {
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, Tok.ButtonCompactHeight) };
            row.AddChild(new MenuIcon("state_check", Tok.IconS));
            Label text = UiTheme.Label(part);
            text.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            text.VerticalAlignment = VerticalAlignment.Center;
            row.AddChild(text);
            _summary.AddChild(row);
        }
    }

    /// <summary>The lines of the summary, as shown (smoke tests).</summary>
    public IReadOnlyList<string> SummaryLines =>
        [.. _summary.GetChildren().OfType<HBoxContainer>().Select(r => r.GetChildren().OfType<Label>().FirstOrDefault()?.Text ?? string.Empty)];
}
