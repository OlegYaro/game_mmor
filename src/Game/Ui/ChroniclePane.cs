using Game.Cinema;
using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>One letter as the chief received it (UI v2 wave 5: the archive of the tab «Письма»).</summary>
/// <param name="Year">Year from 1 (the chronicle's date).</param>
/// <param name="Season">Season index.</param>
/// <param name="DayOfSeason">Day of the season from 1.</param>
/// <param name="Card">The letter's card (title, body, signature, the moment's place).</param>
public sealed record LetterRecord(long Year, int Season, int DayOfSeason, MomentCard Card);

/// <summary>
/// The chronicle inside the hub «Вождь» (key H; ADR 0019, UI v2 wave 5, CONTROLS §3 «Летопись (H) = история вестей внутри Вождь»): two
/// tabs. «Вести» — the reign newest first, the margin mark, the date in the manner of the age («Лето 1-го года, день 12»), the line in
/// the past tense and «Показать» for an entry with a place; under it the names of the fallen. «Письма» — every letter the chief received
/// since the game started (newest first): its date, title, text and signature, «Показать» for a letter with a place. «Альбом» (VIS-34) —
/// the pictures of the family album, newest first, each under its caption («Лето 1-го года, день 12. Набег отбит…»). The «Вести» and
/// «Письма» of the top bar open this pane on their tab. The entries come from the director's <see cref="Chronicle"/>, its letters and its
/// <see cref="PhotoAlbum"/>; the lists are rebuilt only when they or the language changed (the album only while its tab is shown).
/// </summary>
public partial class ChroniclePane : HubPane
{
    /// <summary>Tab «Вести».</summary>
    public const int NewsTab = 0;

    /// <summary>Tab «Письма».</summary>
    public const int LettersTab = 1;

    /// <summary>Tab «Альбом» (VIS-34).</summary>
    public const int AlbumTab = 2;

    /// <summary>Most pictures the tab shows (the newest); the rest stay in the album folder.</summary>
    public const int AlbumShown = 24;

    private const int ThumbWidth = AlbumRules.Width * 2 / 5;
    private const int ThumbHeight = AlbumRules.Height * 2 / 5;

    private VBoxContainer _albumPage = null!;
    private VBoxContainer _shots = null!;
    private Label _noShots = null!;
    private int _shownAlbum = -1;
    private int _shownShots;
    private VBoxContainer _entries = null!;
    private VBoxContainer _letters = null!;
    private VBoxContainer _newsPage = null!;
    private VBoxContainer _lettersPage = null!;
    private Label _fallen = null!;
    private Label _empty = null!;
    private Label _noLetters = null!;
    private Segmented _tabs = null!;
    private int _shownCount = -1;
    private int _shownLetters = -1;
    private string _shownLocale = string.Empty;

    /// <summary>The book shown; set by the director.</summary>
    public Chronicle? Book { get; set; }

    /// <summary>The letters received, oldest first; set by the director.</summary>
    public Func<IReadOnlyList<LetterRecord>>? Letters { get; set; }

    /// <summary>The family album (VIS-34); set by the director.</summary>
    public PhotoAlbum? Album { get; set; }

    /// <summary>Pictures shown on the tab «Альбом» (smoke tests).</summary>
    public int ShownShots => _shownShots;

    /// <summary>The player asked to see the place of an entry.</summary>
    public event Action<ChronicleEntry>? ShowRequested;

    /// <summary>The player asked to see the place of a letter (its tile).</summary>
    public event Action<int, int>? LetterShowRequested;

    /// <summary>Entries shown (smoke tests).</summary>
    public int ShownEntries => Math.Max(0, _shownCount);

    /// <summary>Letters shown (smoke tests).</summary>
    public int ShownLetters => Math.Max(0, _shownLetters);

    /// <summary>The tab shown now.</summary>
    public int Tab { get; private set; }

    /// <summary>Shows tab <paramref name="tab"/> (<see cref="NewsTab"/>, <see cref="LettersTab"/> or <see cref="AlbumTab"/>).</summary>
    public void ShowTab(int tab)
    {
        Tab = Math.Clamp(tab, NewsTab, AlbumTab);
        _tabs.Select(Tab);
        _newsPage.Visible = Tab == NewsTab;
        _lettersPage.Visible = Tab == LettersTab;
        _albumPage.Visible = Tab == AlbumTab;
        Refresh();
    }

    /// <inheritdoc/>
    protected override void Build()
    {
        ThemeTypeVariation = UiTheme.LooseColumn;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        _tabs = new Segmented("ChronicleTabs", ["ui.chronicle.tab.news", "ui.chronicle.tab.letters", "ui.fx.album.tab"]);
        _tabs.Chosen += ShowTab;
        AddChild(_tabs);

        _newsPage = Page("NewsPage", out VBoxContainer news);
        _empty = UiTheme.Label("ui.chronicle.empty", UiTheme.Muted);
        _empty.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        news.AddChild(_empty);
        _entries = new VBoxContainer { Name = "Entries", SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        news.AddChild(_entries);
        news.AddChild(new KitHeader("ChronicleFallen", "ui.chronicle.fallen"));
        _fallen = UiTheme.Label(string.Empty);
        _fallen.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _fallen.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        news.AddChild(_fallen);

        _lettersPage = Page("LettersPage", out VBoxContainer letters);
        _noLetters = UiTheme.Label("ui.chronicle.letters.none", UiTheme.Muted);
        _noLetters.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        letters.AddChild(_noLetters);
        _letters = new VBoxContainer { Name = "Letters", SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.LooseColumn };
        letters.AddChild(_letters);

        _albumPage = Page("AlbumPage", out VBoxContainer album);
        _noShots = UiTheme.Label("ui.fx.album.empty", UiTheme.Muted);
        _noShots.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        album.AddChild(_noShots);
        _shots = new VBoxContainer { Name = "Shots", SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.LooseColumn };
        album.AddChild(_shots);
        ShowTab(NewsTab);
    }

    /// <inheritdoc/>
    protected override void Update(SimulationHost host)
    {
        string locale = TranslationServer.GetLocale();
        bool language = !string.Equals(locale, _shownLocale, StringComparison.Ordinal);
        _shownLocale = locale;
        UpdateNews(language);
        UpdateLetters(language);
        if (Tab == AlbumTab)
        {
            UpdateAlbum(host, language);
        }
    }

    // The pictures, newest first, loaded only while the tab is shown and only when the album or the language changed.
    private void UpdateAlbum(SimulationHost host, bool language)
    {
        int version = Album?.Version ?? 0;
        if (version == _shownAlbum && !language)
        {
            return;
        }

        _shownAlbum = version;
        _shownShots = 0;
        Clear(_shots);
        IReadOnlyList<AlbumShot> shots = Album?.Shots ?? [];
        for (int i = shots.Count - 1; i >= 0 && _shownShots < AlbumShown; i--)
        {
            if (ShotRow(host, shots[i]) is { } row)
            {
                _shots.AddChild(row);
                _shownShots++;
            }
        }

        _noShots.Visible = _shownShots == 0;
    }

    // One picture: the thumbnail over its caption — the date and the chronicle's line of its tick (a photo mode's picture has none).
    private Control? ShotRow(SimulationHost host, AlbumShot shot)
    {
        if (!System.IO.File.Exists(shot.Path) || Image.LoadFromFile(shot.Path) is not { } image || image.IsEmpty())
        {
            return null;
        }

        image.Resize(ThumbWidth, ThumbHeight, Image.Interpolation.Bilinear);
        var panel = new KitPanel("AlbumShot", PanelKind.Inset) { MouseFilter = MouseFilterEnum.Ignore };
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        panel.AddChild(column);
        column.AddChild(new TextureRect
        {
            Name = "Picture",
            Texture = ImageTexture.CreateFromImage(image),
            CustomMinimumSize = new Vector2(ThumbWidth, ThumbHeight),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
        });
        Label caption = UiTheme.Label(Caption(host, shot));
        caption.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        caption.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        column.AddChild(caption);
        return panel;
    }

    private string Caption(SimulationHost host, AlbumShot shot)
    {
        string date = string.Empty;
        if (host.Simulation is { } sim)
        {
            Core.Sim.CalendarDate at = sim.Calendar.At(Math.Max(0, shot.Tick));
            date = LineText.Date(at.Year, at.Season, at.DayOfSeason);
        }

        ChronicleEntry? entry = null;
        if (Book is not null)
        {
            for (int i = Book.Entries.Count - 1; i >= 0 && entry is null; i--)
            {
                entry = Book.Entries[i].Tick == shot.Tick ? Book.Entries[i] : null;
            }
        }

        string line = entry is not null ? LineText.Of(entry.Line) : Tr("ui.fx.album.photo");
        return date.Length > 0 ? $"{date}. {line}" : line;
    }

    private void UpdateNews(bool language)
    {
        int count = Book?.Entries.Count ?? 0;
        if (count == _shownCount && !language)
        {
            return;
        }

        _shownCount = count;
        Clear(_entries);
        _empty.Visible = count == 0;
        if (Book is null)
        {
            _fallen.Text = string.Empty;
            return;
        }

        for (int i = count - 1; i >= 0; i--)
        {
            _entries.AddChild(EntryRow(Book.Entries[i]));
        }

        string fallen = string.Join(", ", Book.Fallen());
        _fallen.Text = fallen.Length > 0 ? fallen : Tr("ui.chronicle.fallen_none");
    }

    private void UpdateLetters(bool language)
    {
        IReadOnlyList<LetterRecord> letters = Letters?.Invoke() ?? [];
        if (letters.Count == _shownLetters && !language)
        {
            return;
        }

        _shownLetters = letters.Count;
        Clear(_letters);
        _noLetters.Visible = letters.Count == 0;
        for (int i = letters.Count - 1; i >= 0; i--)
        {
            _letters.AddChild(LetterRow(letters[i]));
        }
    }

    // One entry: the margin mark, the date over the line, and «Показать» when it has a place.
    private Control EntryRow(ChronicleEntry entry)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        row.AddChild(Mark(entry.Mark));
        var text = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        Label date = UiTheme.Label(LineText.Date(entry.Year, entry.Season, entry.DayOfSeason), UiTheme.Muted);
        date.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        text.AddChild(date);
        Label line = UiTheme.Label(LineText.Of(entry.Line));
        line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        line.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        text.AddChild(line);
        row.AddChild(text);
        if (entry.HasPlace)
        {
            var show = new KitButton("EntryShow", ButtonKind.Ghost, "letter.button.show") { SizeFlagsVertical = SizeFlags.ShrinkBegin };
            show.Pressed += () => ShowRequested?.Invoke(entry);
            row.AddChild(show);
        }

        return row;
    }

    // One letter: a panel with the date, the title, the text and the signature; «Показать» when it has a place.
    private Control LetterRow(LetterRecord letter)
    {
        var panel = new KitPanel("Letter", PanelKind.Inset) { MouseFilter = MouseFilterEnum.Ignore };
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        panel.AddChild(row);
        row.AddChild(Mark(letter.Card.Mark));
        var text = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        Label date = UiTheme.Label(LineText.Date(letter.Year, letter.Season, letter.DayOfSeason), UiTheme.Muted);
        date.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        text.AddChild(date);
        if (letter.Card.LetterTitle is { } title)
        {
            Label head = UiTheme.Label(LineText.Of(title), UiTheme.Strong);
            head.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            head.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            text.AddChild(head);
        }

        Label body = UiTheme.Label(LineText.Of(letter.Card.LetterBody));
        body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        text.AddChild(body);
        if (letter.Card.Signature is { } signature)
        {
            Label sign = UiTheme.Label(LineText.Of(signature), UiTheme.Muted, HorizontalAlignment.Right);
            sign.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            text.AddChild(sign);
        }

        row.AddChild(text);
        if (letter.Card.Moment.HasPlace)
        {
            int x = letter.Card.Moment.X;
            int y = letter.Card.Moment.Y;
            var show = new KitButton("LetterShow", ButtonKind.Ghost, "letter.button.show") { SizeFlagsVertical = SizeFlags.ShrinkBegin };
            show.Pressed += () => LetterShowRequested?.Invoke(x, y);
            row.AddChild(show);
        }

        return panel;
    }

    private static TextureRect Mark(string mark) => new()
    {
        Texture = mark.Length > 0 ? UiTheme.Piece(mark) : null,
        CustomMinimumSize = new Vector2(Tok.IconM, Tok.IconM),
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        MouseFilter = MouseFilterEnum.Ignore,
        TextureFilter = TextureFilterEnum.Nearest,
        SizeFlagsVertical = SizeFlags.ShrinkBegin,
    };

    // A scrolled page of the pane.
    private VBoxContainer Page(string name, out VBoxContainer inner)
    {
        var page = new VBoxContainer { Name = name, MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill };
        inner = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.LooseColumn };
        scroll.AddChild(inner);
        page.AddChild(scroll);
        AddChild(page);
        return page;
    }

    private static void Clear(Node parent)
    {
        foreach (Node child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }
}
