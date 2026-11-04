using Core.Sim;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// New game form: seed (number or text, with a Random button), difficulty and the map size (1024 or 2048, default 2048). The random seed is only
/// the default in the text box; the seed that starts the game is the deterministic input (FR-SAVE-05). Wave 5b (Q1, Q2): the goal of the
/// party and its mode, the data's defaults preselected (the commands are sent on the first tick, <see cref="PartyChoice"/>).
/// </summary>
public partial class NewGamePanel : VBoxContainer
{
    private LineEdit _seed = null!;
    private OptionButton _difficulty = null!;
    private OptionButton _size = null!;
    private OptionButton _goal = null!;
    private OptionButton _mode = null!;
    private string[] _goalIds = [];
    private string[] _modeIds = [];

    /// <summary>Map sizes offered in the menu (P-07); 512 stays available through <c>--size</c> only.</summary>
    public static readonly int[] MenuSizes = [1024, 2048];

    /// <summary>The player pressed Start: the options of the world and the party's choice.</summary>
    public event Action<NewGameOptions, PartyChoice>? StartRequested;

    /// <summary>The player pressed Back.</summary>
    public event Action? BackPressed;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(UiKit.ColumnWidth, 0);
        AddThemeConstantOverride("separation", 12);
        AddChild(UiKit.Label("ui.newgame.title", 28, HorizontalAlignment.Center));

        AddChild(UiKit.Label("ui.newgame.seed"));
        var seedRow = new HBoxContainer();
        seedRow.AddThemeConstantOverride("separation", 8);
        _seed = new LineEdit { SizeFlagsHorizontal = SizeFlags.ExpandFill, MaxLength = 40 };
        _seed.TextSubmitted += _ => Start();
        seedRow.AddChild(_seed);
        seedRow.AddChild(UiKit.Button("ui.newgame.random", Randomize));
        AddChild(seedRow);

        AddChild(UiKit.Label("ui.newgame.difficulty"));
        _difficulty = new OptionButton();
        foreach (Difficulty difficulty in DifficultyNames.All)
        {
            _difficulty.AddItem("ui.difficulty." + DifficultyNames.ToName(difficulty), (int)difficulty);
        }

        _difficulty.Selected = _difficulty.GetItemIndex((int)Difficulty.Normal);
        AddChild(_difficulty);

        AddChild(UiKit.Label("ui.newgame.map_size"));
        _size = new OptionButton();
        foreach (int size in MenuSizes)
        {
            _size.AddItem("ui.newgame.size." + size.ToString(System.Globalization.CultureInfo.InvariantCulture), size);
        }

        _size.Selected = _size.GetItemIndex(NewGameOptions.DefaultMapSize);
        AddChild(_size);

        // Wave 5b: the goal and the mode of the party (the content's lists; the defaults first).
        AddChild(UiKit.Label("ui.newgame.goal"));
        _goal = new OptionButton();
        AddChild(_goal);
        AddChild(UiKit.Label("ui.newgame.mode"));
        _mode = new OptionButton();
        AddChild(_mode);

        AddChild(UiKit.Button("ui.newgame.start", Start));
        AddChild(UiKit.Button("ui.menu.back", () => BackPressed?.Invoke()));
        Randomize();
    }

    /// <summary>Puts a fresh random seed into the box (the UI default only).</summary>
    public void Randomize() =>
        _seed.Text = (((ulong)GD.Randi() << 32) | GD.Randi()).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Focuses the seed box when the page opens.</summary>
    public void FocusSeed() => _seed.GrabFocus();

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

    private void Start()
    {
        if (!SeedText.TryParse(_seed.Text, out ulong seed))
        {
            Randomize();
            SeedText.TryParse(_seed.Text, out seed);
        }

        var difficulty = (Difficulty)_difficulty.GetItemId(_difficulty.Selected);
        string goal = _goal.Selected >= 0 && _goal.Selected < _goalIds.Length ? _goalIds[_goal.Selected] : string.Empty;
        string mode = _mode.Selected >= 0 && _mode.Selected < _modeIds.Length ? _modeIds[_mode.Selected] : PartyChoice.DefaultMode;
        StartRequested?.Invoke(new NewGameOptions(seed, _size.GetItemId(_size.Selected), difficulty), new PartyChoice(goal, mode));
    }
}
