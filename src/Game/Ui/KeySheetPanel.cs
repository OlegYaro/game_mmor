using Game.Gameplay;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// Q13 (UX-05): the key sheet while F1 is held — every key that works right now in the context of the input (the city, the battle,
/// the world map; the selection's orders while fighters are selected, the build keys in the build mode) as key caps with their words,
/// in columns in the middle of the screen. The rows come from <see cref="KeySheet"/> over <c>data/ui/keys.json</c>; the panel
/// is rebuilt only when the context, the selection, the build mode or the language change. Never takes the pointer.
/// </summary>
public partial class KeySheetPanel : PanelContainer
{
    /// <summary>The held key that shows the sheet.</summary>
    public const Key HoldKey = Key.F1;

    /// <summary>Rows in one column of the sheet before the next column starts.</summary>
    public const int RowsPerColumn = 14;

    private (KeyContext Context, bool Selection, bool Build, string Locale)? _built;
    private Label _title = null!;
    private HBoxContainer _columns = null!;

    /// <summary>Number of rows shown (smoke tests read it).</summary>
    public int RowCount { get; private set; }

    public override void _Ready()
    {
        Name = "KeySheet";
        Visible = false;
        MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = 110;
        Theme = UiTheme.Hud;
        ThemeTypeVariation = UiTheme.AlertPanel;
        var body = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.LooseColumn };
        _title = UiTheme.Label(string.Empty, UiTheme.Heading, HorizontalAlignment.Center);
        body.AddChild(_title);
        _columns = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.LooseRow };
        body.AddChild(_columns);
        AddChild(body);
    }

    /// <summary>Shows the sheet for the context now, centred in <paramref name="area"/>, or hides it when <paramref name="on"/> is false.</summary>
    public void Present(bool on, KeyContext context, bool selection, bool build, Vector2 area)
    {
        if (!on)
        {
            Visible = false;
            return;
        }

        string locale = TranslationServer.GetLocale();
        if (_built != (context, selection, build, locale))
        {
            _built = (context, selection, build, locale);
            Rebuild(context, selection, build);
        }

        Visible = true;
        ResetSize();
        Vector2 size = GetCombinedMinimumSize();
        Position = ((area - size) / 2).Round();
    }

    private void Rebuild(KeyContext context, bool selection, bool build)
    {
        _title.Text = Tr("ui.fx.keys.title." + context.ToString().ToLowerInvariant());
        foreach (Node child in _columns.GetChildren())
        {
            _columns.RemoveChild(child);
            child.QueueFree();
        }

        IReadOnlyList<KeySheetRow> rows = KeySheet.Rows(KeyTable.Shared, context, selection, build);
        RowCount = rows.Count;
        VBoxContainer? column = null;
        for (int i = 0; i < rows.Count; i++)
        {
            if (i % RowsPerColumn == 0)
            {
                column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.SnugColumn };
                _columns.AddChild(column);
            }

            column!.AddChild(Row(rows[i]));
        }
    }

    private HBoxContainer Row(KeySheetRow row)
    {
        var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };

        // The caps sit in a box of one width per column, so the words of the rows start in one line.
        var caps = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow, CustomMinimumSize = new Vector2(Tok.KeyCapSize * 4, 0) };
        foreach (string key in row.Keys)
        {
            string label = key == KeySheet.SpaceLabel ? Tr("ui.pause.space_key") : key;
            caps.AddChild(new KeyCap("SheetKey", label) { SizeFlagsVertical = SizeFlags.ShrinkCenter });
        }

        line.AddChild(caps);
        line.AddChild(UiTheme.Label(Tr(KeySheet.ActionPrefix + row.Action)));
        return line;
    }
}
