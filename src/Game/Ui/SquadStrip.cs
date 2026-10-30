using System.Globalization;
using System.Text;
using Core.Combat;
using Game.Gameplay;
using Godot;

namespace Game.Ui;

/// <summary>
/// The squads strip right above the minimap (FR-UI-11, FR-WAR-02, 24.10.2026: «отряд — это клики, а не панель»; reworked
/// 30.10.2026 without a command mode: «выбирать несколько отрядов Ctrl без формирования нового»): one badge per squad that
/// still has fighters, its number in the squad's colour (the same as the badges over the fighters' heads) and how many are in
/// it. A left click selects the squad instead of the selection, a second one within <see cref="CommandMode.DoubleTapMs"/> (or
/// a double click) moves the camera to it; Ctrl, Cmd or Shift + click adds the squad to the selection or takes it out, without
/// forming or changing any squad (on macOS Ctrl+click arrives as a right click with Ctrl held, so that counts too). The right
/// button asks first and disbands the squad only when confirmed. The badge shows whether its squad is selected whole (white
/// frame) or in part (a white dot). Shown while squads exist, whatever the player does. Only shows what
/// <see cref="CommandMode"/> holds and calls its methods.
/// </summary>
public partial class SquadStrip : PanelContainer
{
    /// <summary>Width of a squad badge (the number and the count side by side).</summary>
    public const int BadgeWidth = 62;

    /// <summary>Height of a squad badge.</summary>
    public const int BadgeHeight = 42;

    private CommandMode? _mode;
    private HBoxContainer _row = null!;
    private ConfirmationDialog? _question;
    private string _signature = string.Empty;

    /// <summary>Number of squad badges shown.</summary>
    public int BadgeCount => _row.GetChildCount();

    /// <summary>The squad the open disband question is about (0: no question open).</summary>
    public int DisbandAsked { get; private set; }

    /// <summary>The badge of squad <paramref name="number"/>, or null when it is not shown.</summary>
    public Button? BadgeOf(int number) => _row.GetNodeOrNull<Button>("Squad" + number.ToString(CultureInfo.InvariantCulture));

    public override void _Ready()
    {
        AnchorLeft = 1f;
        AnchorRight = 1f;
        AnchorTop = 1f;
        AnchorBottom = 1f;
        GrowHorizontal = GrowDirection.Begin;
        GrowVertical = GrowDirection.Begin;
        OffsetRight = -MinimapLayout.Margin;
        OffsetLeft = -MinimapLayout.Margin;
        OffsetBottom = -MinimapLayout.Margin - MinimapLayout.SlotHeight - UiTheme.SpaceS;
        OffsetTop = OffsetBottom;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.HudBg, UiTheme.Line, 1, UiTheme.Radius, UiTheme.SpaceS, 6));

        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", 6);
        AddChild(line);
        Label title = UiTheme.Label("ui.command.squads", UiTheme.Muted);
        title.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        title.TooltipText = "ui.command.squads_tip";
        title.MouseFilter = MouseFilterEnum.Pass;
        line.AddChild(title);
        _row = new HBoxContainer();
        _row.AddThemeConstantOverride("separation", 4);
        line.AddChild(_row);
        Visible = false;
    }

    /// <summary>Connects the strip to the mode it shows.</summary>
    public void Bind(CommandMode mode) => _mode = mode;

    public override void _Process(double delta) => Refresh();

    /// <summary>Shows the strip while a squad exists and rebuilds the badges when the squads or their selection changed (smoke tests call it).</summary>
    public void Refresh()
    {
        if (_mode is not { Simulation: not null } mode || mode.WorldInputBlocked)
        {
            Visible = false;
            return;
        }

        var signature = new StringBuilder();
        for (int n = 1; n <= CommandMode.GroupCount; n++)
        {
            signature.Append(mode.GroupSize(n)).Append(':').Append((int)mode.GroupPresence(n)).Append(',');
        }

        string now = signature.ToString();
        if (now != _signature)
        {
            _signature = now;
            Rebuild(mode);
        }

        Visible = _row.GetChildCount() > 0;
    }

    private void Rebuild(CommandMode mode)
    {
        foreach (Node child in _row.GetChildren())
        {
            _row.RemoveChild(child);
            child.QueueFree();
        }

        for (int n = 1; n <= CommandMode.GroupCount; n++)
        {
            int size = mode.GroupSize(n);
            if (size > 0)
            {
                _row.AddChild(Badge(n, size, mode.GroupPresence(n)));
            }
        }

        // Collapse to the right edge: the panel grows left (and up) from there to fit the badges.
        OffsetLeft = OffsetRight;
        OffsetTop = OffsetBottom;
    }

    /// <summary>
    /// A click on the badge of squad <paramref name="number"/>: with <paramref name="add"/> (Ctrl, Cmd, Shift) the squad joins
    /// the selection or leaves it; without, it becomes the selection (twice in a row: the camera goes there).
    /// </summary>
    public void ClickBadge(int number, bool add)
    {
        if (add)
        {
            _mode?.ToggleGroup(number);
        }
        else
        {
            _mode?.PressGroup(number);
        }
    }

    /// <summary>The right button on a badge: asks whether to disband squad <paramref name="number"/> (nothing is sent yet).</summary>
    public void AskDisband(int number)
    {
        if (_mode is null || _mode.GroupSize(number) == 0)
        {
            return;
        }

        CloseQuestion();
        DisbandAsked = number;
        string question = string.Format(CultureInfo.InvariantCulture, Tr("ui.command.disband_question"), number, _mode.GroupSize(number));
        _question = UiKit.AskText(this, question, ConfirmDisband);
        _question.Canceled += () => DisbandAsked = 0;
    }

    private void CloseQuestion()
    {
        if (_question is not null && IsInstanceValid(_question) && !_question.IsQueuedForDeletion())
        {
            _question.Hide();
            _question.QueueFree();
        }

        _question = null;
    }

    /// <summary>"Disband" in the question: the squad asked about is disbanded (its fighters stay where they are, with their orders).</summary>
    public void ConfirmDisband()
    {
        int number = DisbandAsked;
        DisbandAsked = 0;
        CloseQuestion();
        if (number > 0)
        {
            _mode?.DisbandGroup(number);
        }
    }

    // One squad: its number big in its colour, the count small under it; the frame says how much of it is selected.
    private Button Badge(int number, int size, SquadPresence presence)
    {
        Color color = CommandOverlay.SquadColor(number);
        var button = new Button
        {
            Name = "Squad" + number.ToString(CultureInfo.InvariantCulture),
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(BadgeWidth, BadgeHeight),
            TooltipText = string.Format(CultureInfo.InvariantCulture, Tr("ui.command.squad_badge_tip"), number, size),
        };
        bool whole = presence == SquadPresence.Full;
        button.AddThemeStyleboxOverride("normal", UiTheme.Box(whole ? UiTheme.Panel2Hover : UiTheme.Panel2, whole ? Colors.White : color, whole ? 3 : 2, 6, 2, 2));
        button.AddThemeStyleboxOverride("hover", UiTheme.Box(UiTheme.Panel2Hover, whole ? Colors.White : color.Lightened(0.2f), 3, 6, 2, 2));
        button.AddThemeStyleboxOverride("pressed", UiTheme.Box(UiTheme.Panel2Hover, Colors.White, 3, 6, 2, 2));
        button.Pressed += () => ClickBadge(number, add: false);
        button.GuiInput += e => OnBadgeInput(button, number, e);

        var box = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        box.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        box.AddThemeConstantOverride("separation", 3);
        Label digit = UiTheme.Label(number.ToString(CultureInfo.InvariantCulture), UiTheme.Title, HorizontalAlignment.Center);
        digit.AddThemeColorOverride("font_color", color);
        digit.MouseFilter = MouseFilterEnum.Ignore;
        digit.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        box.AddChild(digit);
        Label count = UiTheme.Label(string.Format(CultureInfo.InvariantCulture, Tr("ui.command.squad_badge_count"), size), UiTheme.Muted);
        count.MouseFilter = MouseFilterEnum.Ignore;
        count.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        box.AddChild(count);
        button.AddChild(box);
        if (presence == SquadPresence.Partial)
        {
            // Part of the squad is selected: a small white dot in the corner.
            var dot = new ColorRect { Name = "Partial", Color = Colors.White, MouseFilter = MouseFilterEnum.Ignore, Size = new Vector2(6, 6), Position = new Vector2(BadgeWidth - 11, 5) };
            button.AddChild(dot);
        }

        return button;
    }

    // Ctrl, Cmd or Shift + left click (or the right click with Ctrl or Cmd that macOS makes of Ctrl+click) toggles the squad
    // in the selection; the plain right click asks to disband. A plain left click goes on to the button (Pressed).
    private void OnBadgeInput(Button button, int number, InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true } click)
        {
            return;
        }

        bool modifier = click.CtrlPressed || click.MetaPressed || click.ShiftPressed;
        if (click.ButtonIndex == MouseButton.Left && modifier)
        {
            ClickBadge(number, add: true);
            button.AcceptEvent();
        }
        else if (click.ButtonIndex == MouseButton.Right && (click.CtrlPressed || click.MetaPressed))
        {
            ClickBadge(number, add: true);
            button.AcceptEvent();
        }
        else if (click.ButtonIndex == MouseButton.Right)
        {
            AskDisband(number);
            button.AcceptEvent();
        }
    }
}
