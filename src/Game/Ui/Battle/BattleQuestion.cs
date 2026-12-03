using Game.Ui.Kit;
using Godot;

namespace Game.Ui.Battle;

/// <summary>
/// Q15 (UX-23, R4 П6): the question of the battle HUD (the price of the militia, of the retreat) as a card of the Kit over the field,
/// not the system dialog: a heading, the question in the body text, and the answers of unequal weight — the action named on a
/// filled button («Отступить», red; «Созвать», gold) and «Отмена» as a quiet link. It stands at the top of the field under the
/// battle's strip, in the style in use (Хрусталь or Пергамент), and takes the mouse only on itself; the battle goes on behind it.
/// </summary>
public partial class BattleQuestion : KitPanel
{
    private readonly Label _text;
    private readonly KitButton _yes;
    private Action? _onYes;

    /// <summary>A hidden card.</summary>
    public BattleQuestion()
        : base("BattleQuestion", PanelKind.Window)
    {
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(column);
        column.AddChild(UiTheme.Label("ui.battle2.confirm.title", UiTheme.Heading));
        _text = UiTheme.Label(string.Empty);
        _text.Name = "Question";
        _text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _text.CustomMinimumSize = new Vector2(Tok.WindowWidth(WindowClass.S), 0);
        column.AddChild(_text);
        var row = new HBoxContainer { Name = "Answers", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        column.AddChild(row);
        _yes = new KitButton("QuestionYes", ButtonKind.Primary);
        _yes.Pressed += () => Answer(true);
        row.AddChild(_yes);
        var no = new KitButton("QuestionNo", ButtonKind.Ghost, "ui.battle2.confirm.no") { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        no.Pressed += () => Answer(false);
        row.AddChild(no);
    }

    /// <summary>True while the card asks.</summary>
    public bool Asking => Visible;

    /// <summary>The question as shown.</summary>
    public string Question => _text.Text;

    /// <summary>The words of the action's button as shown.</summary>
    public string YesText => _yes.Text;

    /// <summary>
    /// Asks <paramref name="question"/> (already translated and formatted); <paramref name="yesText"/> names the action on its
    /// button of <paramref name="yesKind"/>; <paramref name="onYes"/> runs when the player agrees. A question still open is replaced.
    /// </summary>
    public void Ask(string question, string yesText, ButtonKind yesKind, Action onYes)
    {
        _onYes = onYes;
        // The price comes as one line of points joined by «·» (RaidPanel.PriceText): here each point stands on a line of its own.
        _text.Text = question.Replace(" · ", "\n• ", StringComparison.Ordinal);
        _yes.Text = yesText;
        _yes.ThemeTypeVariation = KitButton.VariationOf(yesKind);
        Visible = true;
        ResetSize();
        SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop, LayoutPresetMode.Minsize, Tok.SpaceL);
    }

    /// <summary>Answers as the player would: yes runs the action; either way the card closes.</summary>
    public void Answer(bool yes)
    {
        Action? action = _onYes;
        _onYes = null;
        Visible = false;
        if (yes)
        {
            action?.Invoke();
        }
    }

    /// <summary>Closes the card without an answer (the HUD closes).</summary>
    public void Drop()
    {
        _onYes = null;
        Visible = false;
    }
}
