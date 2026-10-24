using System.Globalization;
using Game.Gameplay;
using Godot;

namespace Game.Ui;

/// <summary>
/// The squads strip right above the minimap in command mode (FR-UI-11, FR-WAR-02, 24.10.2026: «отряд — это клики, а не
/// панель»): one badge per squad that still has fighters, its number in the squad's colour (the same as the badges over the
/// fighters' heads) and how many are in it. A left click selects the squad, a second one within
/// <see cref="CommandMode.DoubleTapMs"/> (or a double click) moves the camera to it, the right button disbands it; the tooltip
/// says so. Hidden in hero mode and without squads. Only shows what <see cref="CommandMode"/> holds and calls its methods.
/// </summary>
public partial class SquadStrip : PanelContainer
{
    /// <summary>Width of a squad badge (the number and the count side by side).</summary>
    public const int BadgeWidth = 62;

    /// <summary>Height of a squad badge.</summary>
    public const int BadgeHeight = 42;

    private CommandMode? _mode;
    private HBoxContainer _row = null!;
    private string _signature = string.Empty;

    /// <summary>Number of squad badges shown.</summary>
    public int BadgeCount => _row.GetChildCount();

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

    /// <summary>Shows the strip in command mode while a squad exists and rebuilds the badges when the squads changed (smoke tests call it).</summary>
    public void Refresh()
    {
        if (_mode is not { Mode: InputMode.Command } mode)
        {
            Visible = false;
            return;
        }

        var signature = new System.Text.StringBuilder();
        for (int n = 1; n <= CommandMode.GroupCount; n++)
        {
            signature.Append(mode.GroupSize(n)).Append(',');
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
                _row.AddChild(Badge(n, size));
            }
        }

        // Collapse to the right edge: the panel grows left (and up) from there to fit the badges.
        OffsetLeft = OffsetRight;
        OffsetTop = OffsetBottom;
    }

    // One squad: its number big in its colour, the count small under it.
    private Button Badge(int number, int size)
    {
        Color color = CommandOverlay.SquadColor(number);
        var button = new Button
        {
            Name = "Squad" + number.ToString(CultureInfo.InvariantCulture),
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(BadgeWidth, BadgeHeight),
            TooltipText = string.Format(CultureInfo.InvariantCulture, Tr("ui.command.squad_badge_tip"), number, size),
        };
        button.AddThemeStyleboxOverride("normal", UiTheme.Box(UiTheme.Panel2, color, 2, 6, 2, 2));
        button.AddThemeStyleboxOverride("hover", UiTheme.Box(UiTheme.Panel2Hover, color.Lightened(0.2f), 3, 6, 2, 2));
        button.AddThemeStyleboxOverride("pressed", UiTheme.Box(UiTheme.Panel2Hover, Colors.White, 3, 6, 2, 2));
        button.Pressed += () => _mode?.PressGroup(number);
        button.GuiInput += e =>
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
            {
                _mode?.DisbandGroup(number);
                button.AcceptEvent();
            }
        };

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
        return button;
    }
}
