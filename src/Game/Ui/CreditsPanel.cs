using System.Globalization;
using Game.Menu;
using Game.Sim;
using Game.Sound;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The window «Титры» (UI v2 wave 7, FINAL-SPEC §5.9 screen 15; ADR 0017): a roll that scrolls on its own (the wheel or a drag takes
/// it over) — the game, then every work it ships that is not its own code from <c>data/audio/credits.json</c> by kind (sounds, the
/// engine, the fonts), each with its author and its license in a pill, then «Спасибо, что играете.» «Лицензия движка Godot» shows the
/// engine's license text as Godot reports it. A CC BY work must be named here; the check of the data file refuses one without an
/// author, a source and a license text. Raises <see cref="BackPressed"/>.
/// </summary>
public partial class CreditsPanel : MenuWindow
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

    // The sections of the roll in their order, by the kind of a credit (an unknown kind goes last, under its own name).
    private static readonly string[] _kinds = ["sounds", "music", "engine", "font"];

    // Layout pixels a second the roll moves on its own (FINAL-SPEC §7: linear).
    private const float RollSpeed = 24f;

    // Seconds the roll waits at its top and its end, and after the player scrolled.
    private const float RollPause = 3f;

    private readonly VBoxContainer _list;
    private readonly Label _license;
    private readonly MenuItemButton _licenseButton;
    private float _offset;
    private float _wait = RollPause;

    /// <summary>The window, filled from the data.</summary>
    public CreditsPanel()
        : base("CreditsWindow", Tok.Menu.Credits, Tok.Menu.SettingsHeight, "win_chronicle", TitleKey)
    {
        CloseRequested += () => BackPressed?.Invoke();
        _list = new VBoxContainer { Name = "Roll", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, ThemeTypeVariation = UiTheme.LooseColumn };
        Body.AddChild(_list);
        _license = UiTheme.Label(string.Empty, UiTheme.Small);
        _license.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _license.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _license.Visible = false;
        Body.AddChild(_license);
        Foot.AddChild(MenuKit.Fill());
        var back = new MenuItemButton("CreditsBack", ButtonKind.Secondary, "ui.menu.back", key: "Esc");
        back.Pressed += () => BackPressed?.Invoke();
        Foot.AddChild(back);
        _licenseButton = new MenuItemButton("CreditsLicense", ButtonKind.Secondary, EngineLicenseKey);
        _licenseButton.Pressed += ToggleLicense;
        Foot.AddChild(_licenseButton);
        Foot.AddChild(MenuKit.Fill());
        Scroll!.GuiInput += OnScrollInput;
    }

    /// <summary>The player pressed Back (or the cross, or Esc).</summary>
    public event Action? BackPressed;

    /// <summary>Lines shown for the credited works (smoke tests).</summary>
    public int EntryCount { get; private set; }

    /// <summary>True while the engine's license text is shown instead of the roll.</summary>
    public bool ShowsLicense => _license.Visible;

    public override void _Ready() => Refresh();

    public override void _Process(double delta)
    {
        base._Process(delta);
        if (!IsVisibleInTree() || ShowsLicense || Scroll is not { } scroll)
        {
            return;
        }

        if (_wait > 0)
        {
            _wait -= (float)delta;
            return;
        }

        float end = Math.Max(0, _list.Size.Y - scroll.Size.Y);
        _offset += RollSpeed * (float)delta;
        if (_offset >= end)
        {
            _offset = end;
            _wait = RollPause;
            scroll.ScrollVertical = (int)_offset;
            _offset = -1;
            return;
        }

        scroll.ScrollVertical = (int)Math.Max(0, _offset);
    }

    /// <summary>Fills the roll (call when the window is opened: the language may have changed) and starts it from the top.</summary>
    public void Refresh()
    {
        foreach (Node child in _list.GetChildren())
        {
            _list.RemoveChild(child);
            child.QueueFree();
        }

        EntryCount = 0;
        _offset = 0;
        _wait = RollPause;
        if (Scroll is { } scroll)
        {
            scroll.ScrollVertical = 0;
        }

        _list.AddChild(Section("ui.credits.section.game"));
        _list.AddChild(Item(Tr("ui.menu.game_title"), Tr("ui.credits.game_author"), null));
        CreditsFile? credits = AudioRoot.Instance?.Bank.Config?.Credits ?? ReadCredits();
        if (credits is null)
        {
            _list.AddChild(Centered(Tr(MissingKey), UiTheme.Muted));
        }
        else
        {
            IEnumerable<string> kinds = _kinds.Concat(credits.Entries.Select(e => e.Kind).Where(k => !_kinds.Contains(k)).Distinct());
            foreach (string kind in kinds)
            {
                CreditEntry[] entries = [.. credits.Entries.Where(e => e.Kind == kind)];
                if (entries.Length == 0)
                {
                    continue;
                }

                _list.AddChild(Section("ui.credits.section." + kind));
                foreach (CreditEntry entry in entries)
                {
                    string license = entry.License == "own" ? Tr("ui.credits.license_own") : entry.License;
                    VBoxContainer item = Item(Tr(entry.Title), Tr(entry.Author), license);
                    item.TooltipText = string.Format(CultureInfo.InvariantCulture, Tr(SourceKey), entry.Source);
                    _list.AddChild(item);
                    EntryCount++;
                }
            }
        }

        _list.AddChild(MenuKit.Gap(0, Tok.SpaceXl));
        Label thanks = Centered(Tr("ui.credits.thanks"), UiTheme.Title);
        _list.AddChild(thanks);
        _license.Text = Engine.GetLicenseText();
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

    private static HBoxContainer Section(string key)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        Label label = UiTheme.Label(key, UiTheme.CapsLabel, HorizontalAlignment.Center);
        label.Uppercase = true;
        row.AddChild(label);
        return row;
    }

    private static Label Centered(string text, string variation)
    {
        Label label = UiTheme.Label(text, variation, HorizontalAlignment.Center);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return label;
    }

    // One credited work: its title, its author and its license in a pill.
    private static VBoxContainer Item(string title, string author, string? license)
    {
        var item = new VBoxContainer { MouseFilter = MouseFilterEnum.Pass, ThemeTypeVariation = UiTheme.TightColumn };
        Label name = Centered(title, UiTheme.Strong);
        item.AddChild(name);
        item.AddChild(Centered(author, UiTheme.Muted));
        if (license is not null)
        {
            var pill = new Badge("License", BadgeKind.Count, license);
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
            row.AddChild(pill);
            item.AddChild(MenuKit.Gap(0, Tok.SpaceXs));
            item.AddChild(row);
        }

        return item;
    }

    private void ToggleLicense()
    {
        bool show = !_license.Visible;
        _license.Visible = show;
        _list.Visible = !show;
        _licenseButton.Title = show ? "ui.credits.roll" : EngineLicenseKey;
        if (Scroll is { } scroll)
        {
            scroll.ScrollVertical = 0;
        }
    }

    // The player took the roll over: it waits, then goes on from where the player left it.
    private void OnScrollInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton or InputEventPanGesture && Scroll is { } scroll)
        {
            _wait = RollPause;
            _offset = scroll.ScrollVertical;
        }
    }
}
