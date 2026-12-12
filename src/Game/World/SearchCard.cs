using System.Globalization;
using Game.Ui;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.World;

/// <summary>
/// The board of the clues (step 3b wave 3б.5, A2-04, in the window «Мир», not a window of its own): what the player knows of the camp a raid came
/// from, in one place. The title asks «Кто напал на нас 12-го дня?» (the clan and its chief once the camp is found), a strip says how much is
/// known (0 to 4) and what the next level gives; under it the clues, each with its mark, who brought it, the day, what it says and the places it
/// crossed out («Показать» takes the map's camera there); at the bottom «Послать по следу» (<see cref="Core.Raids.TrackRaidCommand"/>, with the
/// reason when it cannot go) and «Показать на карте». It decides nothing: the words are <see cref="SearchText"/>, the investigation Core's. In the
/// «Хрусталь» style (the paper is for letters). It shows when something asked for it (<see cref="Pin"/>: the letter's «Розыск», a «?» of the map, the
/// advisor) or, with an investigation open, while the dossier has no target (<see cref="MapWindow.SearchOffered"/>).
/// </summary>
public partial class SearchCard : KitPanel
{
    /// <summary>Node name under the map window.</summary>
    public const string NodeName = "SearchCard";

    private const double RefreshSeconds = 0.25;

    private readonly List<ClueRow> _rows = [];
    private Label _title = null!;
    private LevelPips _pips = null!;
    private Label _level = null!;
    private Label _left = null!;
    private Label _next = null!;
    private Label _none = null!;
    private VBoxContainer _clues = null!;
    private double _since;
    private string _signature = string.Empty;
    private SearchBoardView? _view;

    /// <summary>A card of the map window.</summary>
    public SearchCard()
        : base(NodeName, PanelKind.Inset)
    {
    }

    /// <summary>The window the card belongs to.</summary>
    public MapWindow? Window { get; set; }

    /// <summary>The investigation the card was asked to show (0: the newest open one).</summary>
    public int Id { get; private set; }

    /// <summary>True when something asked the card to show: it stays while the dossier shows other cards.</summary>
    public bool Pinned { get; private set; }

    /// <summary>The board as shown now, or null while the card is hidden.</summary>
    public SearchBoardView? View => _view;

    /// <summary>The title as shown (smoke tests and shots read it).</summary>
    public string TitleText => _title.Text;

    /// <summary>The level line as shown.</summary>
    public string LevelText => _level.Text;

    /// <summary>The strip of the level.</summary>
    public LevelPips Pips => _pips;

    /// <summary>The line of what the next level gives, as shown.</summary>
    public string NextText => _next.Text;

    /// <summary>The cards of the clues shown, in order.</summary>
    public IReadOnlyList<ClueRow> Clues => [.. _rows.Where(r => r.Visible)];

    /// <summary>«Послать по следу».</summary>
    public KitButton TrackButton { get; private set; } = null!;

    /// <summary>«Показать на карте».</summary>
    public KitButton MapButton { get; private set; } = null!;

    /// <summary>«Допросить пленного» (wave 3б.6, A2-20): shown while a captive of this raid is held.</summary>
    public KitButton AskButton { get; private set; } = null!;

    /// <summary>
    /// The row of the card's buttons: the later waves of step 3b add theirs to it («Допросить пленного», wave 3б.6) without a new place of their
    /// own on the card.
    /// </summary>
    public HFlowContainer Actions { get; private set; } = null!;

    public override void _Ready()
    {
        Name = NodeName;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(TravelPanel.Width, 0);
        var column = new VBoxContainer { Name = "Column", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        AddChild(column);
        column.AddChild(new KitHeader("SearchHeader", "ui.search.header"));
        _title = Line(column, "Title", UiTheme.Strong);
        _pips = new LevelPips { Name = "Pips" };
        column.AddChild(_pips);
        _level = Line(column, "Level", UiTheme.Muted);
        _left = Line(column, "Left", UiTheme.Muted);
        _next = Line(column, "Next", UiTheme.InfoText);
        column.AddChild(new KitHeader("SearchClues", "ui.search.clues"));
        _clues = new VBoxContainer { Name = "Clues", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        column.AddChild(_clues);
        _none = Line(column, "None", UiTheme.Muted);
        _none.Text = Tr("ui.search.no_clues");
        Actions = new HFlowContainer { Name = "Actions", MouseFilter = MouseFilterEnum.Ignore };
        Actions.AddThemeConstantOverride("h_separation", UiTheme.SpaceS);
        column.AddChild(Actions);
        TrackButton = new KitButton("SearchTrack", ButtonKind.Primary, "ui.search.track");
        TrackButton.Pressed += SendTrack;
        Actions.AddChild(TrackButton);
        MapButton = new KitButton("SearchMap", ButtonKind.Secondary, "ui.search.map") { TooltipText = "ui.search.map.tip" };
        MapButton.Pressed += ShowOnMap;
        Actions.AddChild(MapButton);
        AskButton = new KitButton("SearchAsk", ButtonKind.Secondary, "ui.search.ask") { TooltipText = "ui.search.ask.tip" };
        AskButton.Pressed += AskCaptive;
        Actions.AddChild(AskButton);
        TrackButton.ReasonLine.ThemeTypeVariation = UiTheme.Muted;
        TrackButton.ReasonLine.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        column.AddChild(TrackButton.ReasonLine);
        Visible = false;
    }

    public override void _Process(double delta)
    {
        _since += delta;
        if (_since >= RefreshSeconds)
        {
            Refresh();
        }
    }

    /// <summary>Asks the card to show investigation <paramref name="id"/> (0: the newest open one, else the newest kept) and to stay while it is looked at.</summary>
    public void Pin(int id = 0)
    {
        Id = id;
        Pinned = true;
        Refresh();
    }

    /// <summary>Lets the card go back to showing itself only while the dossier has no target (the player picked a camp's card).</summary>
    public void Unpin()
    {
        Pinned = false;
        Refresh();
    }

    /// <summary>Reads the investigation now and shows or hides the card.</summary>
    public void Refresh()
    {
        _since = 0;
        if (Window?.Simulation is not { World: not null } sim)
        {
            Hide(null);
            return;
        }

        bool wanted = Pinned ? SearchText.HasAny(sim) : Window.SearchOffered && SearchText.HasOpen(sim);
        SearchBoardView? view = wanted ? SearchText.Of(sim, Pinned ? Id : 0, key => Tr(key)) : null;
        if (view is null)
        {
            Hide(null);
            return;
        }

        Visible = true;
        _view = view;
        string signature = string.Join('\n', view.Id.ToString(CultureInfo.InvariantCulture), view.Level.ToString(CultureInfo.InvariantCulture), view.Title, view.LeftText, view.Next,
            string.Join('\n', view.Clues.Select(c => c.Text + c.Crossed)), TranslationServer.GetLocale());
        if (signature != _signature)
        {
            _signature = signature;
            Fill(view);
        }

        RefreshButtons(sim, view);
    }

    /// <summary>«Послать по следу»: somebody goes on the last raid's track (the command the letter's button sends); nothing while it is refused.</summary>
    public void SendTrack()
    {
        if (Window is null || _view is not { TrackShown: true, TrackRefusal: null })
        {
            return;
        }

        Window.Send(new Core.Raids.TrackRaidCommand());
    }

    /// <summary>«Допросить пленного»: the embassies show the raid's faction with the ways of asking its captive open; nothing while it is refused.</summary>
    public void AskCaptive()
    {
        if (_view is { AskCaptive: >= 0, AskRefusal: null } view)
        {
            Window?.AskCaptive(view.AskFaction, view.AskCaptive);
        }
    }

    /// <summary>«Показать на карте»: the map's camera goes to the places not crossed out yet (the camp, once it is found).</summary>
    public void ShowOnMap()
    {
        if (_view is { Places.Count: > 0 } view)
        {
            Window?.FocusOn(view.Places);
        }
    }

    private void Hide(SearchBoardView? view)
    {
        _view = view;
        _signature = string.Empty;
        Visible = false;
    }

    // Rebuilds the texts and the cards of the clues.
    private void Fill(SearchBoardView view)
    {
        _title.Text = view.Title;
        _pips.Set(view.Level);
        _level.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.search.level_of"), view.Level, view.LevelName);
        _left.Text = view.LeftText;
        _left.Visible = view.LeftText.Length > 0;
        _next.Text = view.Next;
        _none.Visible = view.Clues.Count == 0;
        while (_rows.Count < view.Clues.Count)
        {
            var row = new ClueRow(this);
            _clues.AddChild(row);
            _rows.Add(row);
        }

        for (int i = 0; i < _rows.Count; i++)
        {
            if (i < view.Clues.Count)
            {
                _rows[i].Set(view.Clues[i]);
            }

            _rows[i].Visible = i < view.Clues.Count;
        }
    }

    private void RefreshButtons(CoreSimulation sim, SearchBoardView view)
    {
        TrackButton.Visible = view.TrackShown;
        TrackButton.ReasonLine.Visible = view.TrackShown && view.TrackRefusal is not null;
        if (view.TrackShown)
        {
            if (view.TrackRefusal is { } why)
            {
                TrackButton.Disable(why);
            }
            else
            {
                TrackButton.Enable();
                TrackButton.TooltipText = TrackText.Who(sim, key => Tr(key));
            }
        }

        AskButton.Visible = view.AskCaptive >= 0;
        if (view.AskRefusal is { } refused)
        {
            AskButton.Disable(refused);
        }
        else
        {
            AskButton.Enable();
            AskButton.TooltipText = "ui.search.ask.tip";
        }

        if (view.Places.Count == 0)
        {
            MapButton.Disable(Tr("ui.search.map.none"));
        }
        else
        {
            MapButton.Enable();
            MapButton.TooltipText = view.Level >= Core.Raids.Investigation.Found ? "ui.search.map.found" : "ui.search.map.tip";
        }
    }

    private static Label Line(VBoxContainer column, string name, string variation)
    {
        Label label = UiTheme.Label(string.Empty, variation);
        label.Name = name;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        column.AddChild(label);
        return label;
    }

    /// <summary>One clue of the board: its mark, what it says, the places it crossed out, and «Показать».</summary>
    public partial class ClueRow : HBoxContainer
    {
        private readonly SearchCard _card;
        private ClueGlyph _glyph = null!;
        private Label _text = null!;
        private Label _crossed = null!;
        private KitButton _show = null!;
        private IReadOnlyList<(int X, int Y)> _places = [];

        /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
        public ClueRow()
            : this(null!)
        {
        }

        /// <summary>A row of <paramref name="card"/>.</summary>
        public ClueRow(SearchCard card)
        {
            _card = card;
        }

        /// <summary>The clue as shown, or null before the first.</summary>
        public SearchClueView? Clue { get; private set; }

        /// <summary>The mark of the row.</summary>
        public ClueGlyph Glyph => _glyph;

        /// <summary>What the row says (who, the day, what).</summary>
        public string Text => _text.Text;

        /// <summary>The places the clue crossed out in words, or empty.</summary>
        public string CrossedText => _crossed.Text;

        /// <summary>«Показать» of the row.</summary>
        public KitButton ShowButton => _show;

        public override void _Ready()
        {
            Name = "ClueRow";
            MouseFilter = MouseFilterEnum.Ignore;
            ThemeTypeVariation = UiTheme.TightRow;
            _glyph = new ClueGlyph();
            AddChild(_glyph);
            var text = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, ThemeTypeVariation = UiTheme.SnugColumn };
            AddChild(text);
            _text = Line(text, "Text", string.Empty);
            _crossed = Line(text, "Crossed", UiTheme.Muted);
            _show = new KitButton("SearchClueShow", ButtonKind.Ghost, "ui.search.show") { SizeFlagsVertical = SizeFlags.ShrinkBegin };
            _show.Pressed += PressShow;
            AddChild(_show);
        }

        /// <summary>Shows <paramref name="clue"/>.</summary>
        public void Set(SearchClueView clue)
        {
            Clue = clue;
            _places = clue.Places;
            _glyph.Set(clue.Glyph, clue.ArrowX, clue.ArrowY);
            _text.Text = clue.Text;
            _crossed.Text = clue.Crossed;
            _crossed.Visible = clue.Crossed.Length > 0;
            if (clue.Places.Count > 0)
            {
                _show.Enable();
                _show.TooltipText = "ui.search.show.tip";
            }
            else
            {
                _show.Disable(Tr("ui.search.show.none"));
            }
        }

        /// <summary>«Показать»: the map's camera goes to the places of the clue.</summary>
        public void PressShow()
        {
            if (_places.Count > 0)
            {
                _card?.Window?.FocusOn(_places);
            }
        }
    }
}
