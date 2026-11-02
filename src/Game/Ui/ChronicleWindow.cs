using Game.Cinema;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The chronicle («Летопись», key H; ADR 0019, <c>docs/audit/_atm_4_cinema.md</c> §2.6): the reign as a book, newest first, on a
/// parchment page: the margin mark (sword, crown, cross, sack, fire), the date in the manner of the age («Лето 1-го года,
/// день 12»), the line in the past tense and «Показать» for an entry with a place; under it the names of the fallen. The entries
/// come from the director's <see cref="Chronicle"/>; the window rebuilds only when the book or the language changed.
/// </summary>
public partial class ChronicleWindow : ToggleWindow
{
    /// <summary>Key of the window title.</summary>
    public const string WindowTitleKey = "ui.chronicle.title";

    private VBoxContainer _entries = null!;
    private Label _fallen = null!;
    private Label _empty = null!;
    private int _shownCount = -1;
    private string _shownLocale = string.Empty;

    /// <summary>The book shown; set by the director.</summary>
    public Chronicle? Book { get; set; }

    /// <summary>The player asked to see the place of an entry.</summary>
    public event Action<ChronicleEntry>? ShowRequested;

    /// <summary>Entries shown (smoke tests).</summary>
    public int ShownEntries => Math.Max(0, _shownCount);

    protected override Key ToggleKey => Key.H;

    protected override Vector2 WindowSize => new(760, 820);

    protected override string TitleKey => WindowTitleKey;

    protected override void BuildContent(VBoxContainer column)
    {
        var page = new PanelContainer { ThemeTypeVariation = UiTheme.ParchmentPanel, SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill };
        var inner = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        inner.AddThemeConstantOverride("separation", UiTheme.SpaceM);
        _empty = UiTheme.Label("ui.chronicle.empty", UiTheme.LetterText);
        _empty.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        inner.AddChild(_empty);
        _entries = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        _entries.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        inner.AddChild(_entries);
        inner.AddChild(new HSeparator());
        inner.AddChild(UiTheme.Label("ui.chronicle.fallen", UiTheme.LetterTitle));
        _fallen = UiTheme.Label(string.Empty, UiTheme.LetterText);
        _fallen.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _fallen.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        inner.AddChild(_fallen);
        scroll.AddChild(inner);
        page.AddChild(scroll);
        column.AddChild(page);
    }

    protected override void Update(SimulationHost host)
    {
        string locale = TranslationServer.GetLocale();
        int count = Book?.Entries.Count ?? 0;
        if (count == _shownCount && locale == _shownLocale)
        {
            return;
        }

        _shownCount = count;
        _shownLocale = locale;
        foreach (Node child in _entries.GetChildren())
        {
            _entries.RemoveChild(child);
            child.QueueFree();
        }

        _empty.Visible = count == 0;
        if (Book is null)
        {
            _fallen.Text = string.Empty;
            return;
        }

        for (int i = count - 1; i >= 0; i--)
        {
            _entries.AddChild(Row(Book.Entries[i]));
        }

        string fallen = string.Join(", ", Book.Fallen());
        _fallen.Text = fallen.Length > 0 ? fallen : Tr("ui.chronicle.fallen_none");
    }

    // One entry: the margin mark, the date over the line, and «Показать» when it has a place.
    private Control Row(ChronicleEntry entry)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", UiTheme.SpaceM);
        var mark = new TextureRect
        {
            Texture = entry.Mark.Length > 0 ? UiTheme.Piece(entry.Mark) : null,
            CustomMinimumSize = new Vector2(24, 24),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
            TextureFilter = TextureFilterEnum.Nearest,
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
        };
        row.AddChild(mark);
        var text = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        text.AddThemeConstantOverride("separation", 0);
        Label date = UiTheme.Label(LineText.Date(entry.Year, entry.Season, entry.DayOfSeason), UiTheme.Signature);
        date.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        text.AddChild(date);
        Label line = UiTheme.Label(LineText.Of(entry.Line), UiTheme.LetterText);
        line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        line.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        text.AddChild(line);
        row.AddChild(text);
        if (entry.HasPlace)
        {
            var show = new Button { Text = "letter.button.show", FocusMode = FocusModeEnum.None, SizeFlagsVertical = SizeFlags.ShrinkBegin };
            show.Pressed += () => ShowRequested?.Invoke(entry);
            row.AddChild(show);
        }

        return row;
    }
}
