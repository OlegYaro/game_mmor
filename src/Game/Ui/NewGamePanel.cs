using System.Globalization;
using Core.Sim;
using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// New game form (iteration 2, В13): the difficulty and the map size as cards, each with one line of what it changes; the goal of the
/// party and its mode (wave 5b: the data's defaults preselected, the commands are sent on the first tick, <see cref="PartyChoice"/>);
/// the seed of the world (number or text, with a Random button) under «Дополнительно». The random seed is only the default in the text
/// box; the seed that starts the game is the deterministic input (FR-SAVE-05). One Primary: «Начать».
/// </summary>
public partial class NewGamePanel : VBoxContainer
{
    private const string TitleMeta = "title_key";
    private const string DescMeta = "desc_key";

    private readonly List<Button> _difficultyCards = [];
    private readonly List<Button> _sizeCards = [];
    private LineEdit _seed = null!;
    private VBoxContainer _advanced = null!;
    private OptionButton _goal = null!;
    private OptionButton _mode = null!;
    private string[] _goalIds = [];
    private string[] _modeIds = [];
    private Difficulty _difficulty = Difficulty.Normal;
    private int _size = NewGameOptions.DefaultMapSize;

    /// <summary>Map sizes offered in the menu (P-07); 512 stays available through <c>--size</c> only.</summary>
    public static readonly int[] MenuSizes = [1024, 2048];

    /// <summary>The player pressed Start: the options of the world and the party's choice.</summary>
    public event Action<NewGameOptions, PartyChoice>? StartRequested;

    /// <summary>The player pressed Back.</summary>
    public event Action? BackPressed;

    /// <summary>The difficulty chosen (smoke tests and review shots).</summary>
    public Difficulty ChosenDifficulty => _difficulty;

    /// <summary>The map size chosen (smoke tests and review shots).</summary>
    public int ChosenSize => _size;

    /// <summary>The cards of the difficulties, in the order of <see cref="DifficultyNames.All"/>.</summary>
    public IReadOnlyList<Button> DifficultyCards => _difficultyCards;

    /// <summary>The cards of the map sizes, in the order of <see cref="MenuSizes"/>.</summary>
    public IReadOnlyList<Button> SizeCards => _sizeCards;

    /// <summary>The block under «Дополнительно» (the seed), visible when opened.</summary>
    public Control AdvancedBlock => _advanced;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(Tok.WindowWidth(WindowClass.M), 0);
        ThemeTypeVariation = UiTheme.LooseColumn;
        AddChild(UiKit.Label("ui.newgame.title", Tok.Title.Size, HorizontalAlignment.Center));

        AddChild(new KitHeader("NewGameDifficultyHead", "ui.newgame.difficulty"));
        var difficulties = new HBoxContainer { Name = "Difficulties", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        var difficultyGroup = new ButtonGroup();
        foreach (Difficulty difficulty in DifficultyNames.All)
        {
            string name = DifficultyNames.ToName(difficulty);
            Difficulty chosen = difficulty;
            Button card = Card("Difficulty" + name, "ui.difficulty." + name, "ui.difficulty." + name + ".desc", difficultyGroup, difficulty == _difficulty);
            card.Pressed += () => _difficulty = chosen;
            _difficultyCards.Add(card);
            difficulties.AddChild(card);
        }

        AddChild(difficulties);

        AddChild(new KitHeader("NewGameSizeHead", "ui.newgame.map_size"));
        var sizes = new HBoxContainer { Name = "Sizes", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        var sizeGroup = new ButtonGroup();
        foreach (int size in MenuSizes)
        {
            int chosen = size;
            string key = "ui.newgame.size." + size.ToString(CultureInfo.InvariantCulture);
            Button card = Card("Size" + size.ToString(CultureInfo.InvariantCulture), key, key + ".desc", sizeGroup, size == _size);
            card.Pressed += () => _size = chosen;
            _sizeCards.Add(card);
            sizes.AddChild(card);
        }

        AddChild(sizes);

        // Wave 5b: the goal and the mode of the party (the content's lists; the defaults first), side by side.
        AddChild(new KitHeader("NewGamePartyHead", "ui.newgame.party"));
        var party = new HBoxContainer { Name = "Party", MouseFilter = MouseFilterEnum.Ignore };
        party.AddChild(Labeled("ui.newgame.goal", _goal = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill }));
        party.AddChild(Labeled("ui.newgame.mode", _mode = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill }));
        AddChild(party);

        var more = new KitButton("NewGameAdvanced", ButtonKind.Ghost, "ui.newgame.advanced");
        more.Pressed += () => _advanced.Visible = !_advanced.Visible;
        AddChild(more);
        _advanced = new VBoxContainer { Name = "Advanced", Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        _advanced.AddChild(UiKit.Label("ui.newgame.seed"));
        var seedRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        _seed = new LineEdit { SizeFlagsHorizontal = SizeFlags.ExpandFill, MaxLength = 40 };
        _seed.TextSubmitted += _ => Start();
        seedRow.AddChild(_seed);
        var random = new KitButton("NewGameRandom", ButtonKind.Secondary, "ui.newgame.random");
        random.Pressed += Randomize;
        seedRow.AddChild(random);
        _advanced.AddChild(seedRow);
        AddChild(_advanced);

        var start = new KitButton("NewGameStart", ButtonKind.Primary, "ui.newgame.start");
        start.Pressed += Start;
        AddChild(start);
        var back = new KitButton("NewGameBack", ButtonKind.Secondary, "ui.menu.back");
        back.Pressed += () => BackPressed?.Invoke();
        AddChild(back);
        Randomize();
    }

    /// <summary>Puts a fresh random seed into the box (the UI default only).</summary>
    public void Randomize() =>
        _seed.Text = (((ulong)GD.Randi() << 32) | GD.Randi()).ToString(CultureInfo.InvariantCulture);

    /// <summary>Focuses the seed box when the page opens (only while the block under «Дополнительно» is open).</summary>
    public void FocusSeed()
    {
        if (_advanced.Visible)
        {
            _seed.GrabFocus();
        }
    }

    /// <summary>Fills the goal and mode lists from the content (the menu calls it once the content is loaded).</summary>
    public void SetParty(Core.Content.ChiefBalanceDef chief)
    {
        ArgumentNullException.ThrowIfNull(chief);
        _goalIds = [.. chief.Goals.Select(g => g.Id).OrderBy(id => id == chief.DefaultGoal ? 0 : 1)];
        _modeIds = [.. chief.Modes.Select(m => m.Id).OrderBy(id => id == PartyChoice.DefaultMode ? 0 : 1)];
        _goal.Clear();
        for (int i = 0; i < _goalIds.Length; i++)
        {
            _goal.AddItem("goal.party." + _goalIds[i] + ".title", i);
            _goal.SetItemTooltip(i, Tr("goal.party." + _goalIds[i] + ".desc"));
        }

        _mode.Clear();
        for (int i = 0; i < _modeIds.Length; i++)
        {
            _mode.AddItem("party.mode." + _modeIds[i] + ".name", i);
            _mode.SetItemTooltip(i, Tr("party.mode." + _modeIds[i] + ".desc"));
        }

        _goal.Selected = 0;
        _mode.Selected = 0;
        _goal.TooltipText = _goalIds.Length > 0 ? "goal.party." + _goalIds[0] + ".desc" : string.Empty;
        _mode.TooltipText = _modeIds.Length > 0 ? "party.mode." + _modeIds[0] + ".desc" : string.Empty;
        _goal.ItemSelected += index => _goal.TooltipText = "goal.party." + _goalIds[index] + ".desc";
        _mode.ItemSelected += index => _mode.TooltipText = "party.mode." + _modeIds[index] + ".desc";
    }

    // A choice card: the name in the strong line, what it changes under it; one of a group is chosen.
    private Button Card(string id, string titleKey, string descKey, ButtonGroup group, bool chosen)
    {
        var card = new Button
        {
            Name = id,
            ThemeTypeVariation = UiTheme.CardButton,
            ToggleMode = true,
            ButtonGroup = group,
            FocusMode = FocusModeEnum.None,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, Tok.ButtonHeight * 2),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            ClipText = false,
            Alignment = HorizontalAlignment.Left,
            Text = Tr(titleKey) + "\n" + Tr(descKey),
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
        };
        card.SetMeta(TitleMeta, titleKey);
        card.SetMeta(DescMeta, descKey);
        card.SetPressedNoSignal(chosen);
        return card;
    }

    public override void _Notification(int what)
    {
        // A card's text is made of two lines, translated here (a control translates a whole text only).
        if (what == NotificationTranslationChanged)
        {
            foreach (Button card in _difficultyCards.Concat(_sizeCards))
            {
                card.Text = Tr(card.GetMeta(TitleMeta).AsString()) + "\n" + Tr(card.GetMeta(DescMeta).AsString());
            }
        }
    }

    private static VBoxContainer Labeled(string key, Control control)
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        box.AddChild(UiTheme.Label(key, UiTheme.Muted));
        box.AddChild(control);
        return box;
    }

    private void Start()
    {
        if (!SeedText.TryParse(_seed.Text, out ulong seed))
        {
            Randomize();
            SeedText.TryParse(_seed.Text, out seed);
        }

        string goal = _goal.Selected >= 0 && _goal.Selected < _goalIds.Length ? _goalIds[_goal.Selected] : string.Empty;
        string mode = _mode.Selected >= 0 && _mode.Selected < _modeIds.Length ? _modeIds[_mode.Selected] : PartyChoice.DefaultMode;
        StartRequested?.Invoke(new NewGameOptions(seed, _size, _difficulty), new PartyChoice(goal, mode));
    }
}
