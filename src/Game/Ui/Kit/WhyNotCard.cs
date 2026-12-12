using Core.Sim;
using Godot;

namespace Game.Ui.Kit;

/// <summary>
/// The card «почему не работает» of the Kit (step 4, wave 4.7, UX-40): one title and the conditions of a diagnosis in order, each with its
/// sign (✓ holds, ◆ holds in part or by itself, ✕ stops the thing) and its words, and for a line that fails the link «исправить» — a ghost
/// button that raises <see cref="FixPressed"/> with the fix's key. It lives in the right zone of the battle HUD (an engine) and in the cards of
/// a building, a campaign and the arrivals. It reads <see cref="DiagnosisItem"/> lists from Core and never asks the simulation itself.
/// </summary>
public partial class WhyNotCard : KitPanel
{
    private readonly Label _title;
    private readonly VBoxContainer _lines;
    private readonly List<DiagnosisItem> _items = [];
    private readonly List<string?> _words = [];
    private bool _onlyProblems;

    /// <summary>A card with the id <paramref name="id"/>.</summary>
    public WhyNotCard(string id, PanelKind kind = PanelKind.Inset)
        : base(id, kind)
    {
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        var column = new VBoxContainer { Name = "Column", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        AddChild(column);
        _title = UiTheme.Label(string.Empty, UiTheme.Strong);
        _title.Name = "Title";
        column.AddChild(_title);
        _lines = new VBoxContainer { Name = "Lines", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        column.AddChild(_lines);
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public WhyNotCard()
        : this("WhyNotCard")
    {
    }

    /// <summary>A fix link was pressed: the fix's key (<see cref="DiagnosisItem.Fix"/>); the owner of the card knows what to open or do.</summary>
    public event Action<string>? FixPressed;

    /// <summary>The lines as shown, with their signs («✕ Расчёт: 1 из 3»), top to bottom.</summary>
    public IReadOnlyList<string> LineTexts => [.. _lines.GetChildren().OfType<HBoxContainer>().Select(r => r.GetNodeOrNull<Label>("Text")?.Text ?? string.Empty)];

    /// <summary>The title as shown.</summary>
    public string TitleText => _title.Text;

    /// <summary>The diagnosis shown now.</summary>
    public IReadOnlyList<DiagnosisItem> Items => _items;

    /// <summary>The fix buttons shown, by the fix's key.</summary>
    public IReadOnlyList<KitButton> FixButtons => [.. _lines.GetChildren().OfType<HBoxContainer>().Select(r => r.GetNodeOrNull<KitButton>("Fix")).OfType<KitButton>()];

    /// <summary>
    /// Shows <paramref name="items"/> under <paramref name="title"/>. With <paramref name="onlyProblems"/> the ✓ lines are left out and the card
    /// hides when nothing is left (a working thing needs no card). Rebuilds only when the lines or the language changed.
    /// </summary>
    public void Show(string title, IReadOnlyList<DiagnosisItem> items, bool onlyProblems = true, IReadOnlyList<string>? words = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        // A line's own words (the advisor says who is stuck) are matched to the items by place, so they are taken before the ✓ lines go.
        List<(DiagnosisItem Item, string? Words)> pairs = [.. items.Select((item, i) => (item, words is not null && i < words.Count ? words[i] : null))
            .Where(p => !onlyProblems || p.item.Blocks)];
        List<DiagnosisItem> shown = [.. pairs.Select(p => p.Item)];
        List<string?> shownWords = [.. pairs.Select(p => p.Words)];
        Visible = shown.Count > 0;
        if (!Visible)
        {
            _items.Clear();
            _words.Clear();
            return;
        }

        if (_title.Text != title)
        {
            _title.Text = title;
        }

        if (_onlyProblems == onlyProblems && shown.SequenceEqual(_items) && shownWords.SequenceEqual(_words) && _lines.GetChildCount() == shown.Count)
        {
            return;
        }

        _onlyProblems = onlyProblems;
        _items.Clear();
        _items.AddRange(shown);
        _words.Clear();
        _words.AddRange(shownWords);
        foreach (Node child in _lines.GetChildren())
        {
            _lines.RemoveChild(child);
            child.QueueFree();
        }

        for (int i = 0; i < shown.Count; i++)
        {
            _lines.AddChild(Row(shown[i], shownWords[i]));
        }
    }

    /// <summary>Presses the fix link of the first failing line (smoke tests); false when it has none.</summary>
    public bool PressFirstFix()
    {
        if (FixButtons.FirstOrDefault() is not { } button)
        {
            return false;
        }

        button.EmitSignal(BaseButton.SignalName.Pressed);
        return true;
    }

    private HBoxContainer Row(DiagnosisItem item, string? words)
    {
        var row = new HBoxContainer { Name = "Why" + item.Key, MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        string variation = item.State switch
        {
            DiagnosisState.Ok => UiTheme.GoodText,
            DiagnosisState.Warn => UiTheme.WarnText,
            _ => UiTheme.BadText,
        };
        var text = new Label
        {
            Name = "Text",
            Text = words ?? Game.Ui.WhyText.WithSign(item, k => Tr(k)),
            ThemeTypeVariation = variation,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        row.AddChild(text);
        if (Game.Ui.WhyText.FixKey(item) is { } fixKey && item.State != DiagnosisState.Ok)
        {
            var fix = new KitButton("Fix", ButtonKind.Ghost, fixKey) { SizeFlagsVertical = SizeFlags.ShrinkBegin };
            string key = item.Fix!;
            fix.Pressed += () => FixPressed?.Invoke(key);
            row.AddChild(fix);
        }

        return row;
    }
}
