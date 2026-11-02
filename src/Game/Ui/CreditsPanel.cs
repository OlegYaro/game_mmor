using System.Globalization;
using Game.Sim;
using Game.Sound;
using Godot;

namespace Game.Ui;

/// <summary>
/// The «Титры» page of the main menu (ADR 0017): every work the game ships that is not its own code, from
/// <c>data/audio/credits.json</c> (title, author, license, source), then the engine's license text as Godot reports it. A
/// CC BY work must be named here; the check of the data file refuses one without an author, a source and a license text.
/// Raises <see cref="BackPressed"/>.
/// </summary>
public partial class CreditsPanel : VBoxContainer
{
    /// <summary>Key of the page title.</summary>
    public const string TitleKey = "ui.credits.title";

    /// <summary>Key of "license: {0}".</summary>
    public const string LicenseKey = "ui.credits.license";

    /// <summary>Key of "source: {0}".</summary>
    public const string SourceKey = "ui.credits.source";

    /// <summary>Key of the line shown when the credits file cannot be read.</summary>
    public const string MissingKey = "ui.credits.missing";

    /// <summary>Key of the heading of the engine's license text.</summary>
    public const string EngineLicenseKey = "ui.credits.engine_license";

    private const float ListHeight = 520;

    private VBoxContainer _list = null!;

    /// <summary>The player pressed Back.</summary>
    public event Action? BackPressed;

    /// <summary>Lines shown for the credited works (smoke tests).</summary>
    public int EntryCount { get; private set; }

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(UiKit.ColumnWidth * 1.4f, 0);
        AddThemeConstantOverride("separation", 12);
        AddChild(UiKit.Label(TitleKey, 28, HorizontalAlignment.Center));
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, ListHeight), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _list = UiKit.Column(14);
        _list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(_list);
        AddChild(scroll);
        AddChild(UiKit.Button("ui.menu.back", () => BackPressed?.Invoke()));
        Refresh();
    }

    /// <summary>Fills the list (call when the page is opened: the language may have changed).</summary>
    public void Refresh()
    {
        foreach (Node child in _list.GetChildren())
        {
            _list.RemoveChild(child);
            child.QueueFree();
        }

        EntryCount = 0;
        CreditsFile? credits = AudioRoot.Instance?.Bank.Config?.Credits ?? ReadCredits();
        if (credits is null)
        {
            _list.AddChild(Wrapped(Tr(MissingKey), small: false));
        }
        else
        {
            foreach (CreditEntry entry in credits.Entries)
            {
                string text = $"{Tr(entry.Title)} — {Tr(entry.Author)}\n"
                    + string.Format(CultureInfo.InvariantCulture, Tr(LicenseKey), entry.License == "own" ? Tr("ui.credits.license_own") : entry.License) + "\n"
                    + string.Format(CultureInfo.InvariantCulture, Tr(SourceKey), entry.Source);
                _list.AddChild(Wrapped(text, small: false));
                EntryCount++;
            }
        }

        _list.AddChild(UiKit.Label(EngineLicenseKey, 22));
        _list.AddChild(Wrapped(Engine.GetLicenseText(), small: true));
    }

    // A credits file read straight from the data when the audio autoload is not running (it is in the game).
    private static CreditsFile? ReadCredits()
    {
        string path = $"{GodotContentSource.ResolveDataRoot()}/{AudioJson.Folder}/{CreditsFile.FileName}";
        string text = Godot.FileAccess.GetFileAsString(path);
        try
        {
            return text.Length > 0 ? CreditsFile.Parse(text) : null;
        }
        catch (Exception e) when (e is InvalidDataException or System.Text.Json.JsonException)
        {
            GD.PushWarning("Credits: " + e.Message);
            return null;
        }
    }

    private static Label Wrapped(string text, bool small)
    {
        var label = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
        };
        if (small)
        {
            label.ThemeTypeVariation = UiTheme.Small;
        }

        return label;
    }
}
