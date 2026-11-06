using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// Small helpers that build the menu controls (the older helpers; new panels use the components of <c>Ui/Kit</c>). Texts are
/// translation keys: controls translate them on their own. Sizes come from the tokens (<see cref="Tok"/>).
/// </summary>
public static class UiKit
{
    /// <summary>Width of menu columns in pixels: the small window (window.s).</summary>
    public static float ColumnWidth => Tok.WindowWidth(WindowClass.S);

    /// <summary>A button whose text is the translation key <paramref name="key"/>.</summary>
    public static Button Button(string key, Action onPressed)
    {
        // No keyboard focus: a focused button would take Space (pause) as ui_accept and press itself again.
        var button = new Button { Text = key, CustomMinimumSize = new Vector2(0, Tok.ButtonHeight), FocusMode = Control.FocusModeEnum.None };
        button.Pressed += onPressed;
        return button;
    }

    /// <summary>
    /// A label whose text is the translation key <paramref name="key"/>. <paramref name="fontSize"/> picks the nearest step of the
    /// type scale (<see cref="Tok"/>): up to caption small, up to body normal, up to subtitle title, above that heading; 0 is
    /// normal.
    /// </summary>
    public static Label Label(string key, int fontSize = 0, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var label = new Label { Text = key, HorizontalAlignment = align };
        string? variation = fontSize <= 0 ? null
            : fontSize <= Tok.Caption.Size ? UiTheme.Small
            : fontSize <= Tok.Body.Size ? null
            : fontSize <= Tok.Title.Size ? UiTheme.Title
            : UiTheme.Heading;
        if (variation is not null)
        {
            label.ThemeTypeVariation = variation;
        }

        return label;
    }

    /// <summary>
    /// A vertical column of the standard menu width. <paramref name="separation"/> picks the nearest step of the spacing scale
    /// (as <see cref="Label"/> does for font sizes): up to space.s the default, above it space.m (<see cref="UiTheme.LooseColumn"/>).
    /// </summary>
    public static VBoxContainer Column(int separation = 0)
    {
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(ColumnWidth, 0) };
        if (separation > Tok.SpaceS)
        {
            column.ThemeTypeVariation = UiTheme.LooseColumn;
        }

        return column;
    }

    /// <summary>A panel with margins that holds <paramref name="content"/>, centred on screen inside a full-rect container.</summary>
    public static CenterContainer CenteredPanel(Control content)
    {
        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var panel = new PanelContainer();
        panel.AddChild(content);
        center.AddChild(panel);
        return center;
    }

    /// <summary>Shows a one-shot confirmation dialog with the translated question; runs <paramref name="onYes"/> when confirmed.</summary>
    public static void Ask(Node owner, string questionKey, Action onYes) => AskText(owner, owner.Tr(questionKey), onYes);

    /// <summary>
    /// Shows a one-shot confirmation dialog with <paramref name="question"/> (already translated and formatted); runs
    /// <paramref name="onYes"/> when confirmed. Returns the dialog (it frees itself when answered).
    /// </summary>
    public static ConfirmationDialog AskText(Node owner, string question, Action onYes)
    {
        var dialog = new ConfirmationDialog
        {
            Exclusive = true,
            Title = owner.Tr("ui.confirm.title"),
            DialogText = question,
            DialogAutowrap = true,
            OkButtonText = owner.Tr("ui.confirm.yes"),
            CancelButtonText = owner.Tr("ui.confirm.no"),
        };
        dialog.Confirmed += onYes;
        dialog.Confirmed += dialog.QueueFree;
        dialog.Canceled += dialog.QueueFree;
        owner.AddChild(dialog);
        dialog.PopupCentered(new Vector2I(Tok.WindowWidth(WindowClass.S), 0));
        return dialog;
    }
}
