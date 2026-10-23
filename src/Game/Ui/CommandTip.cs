using Game.Gameplay;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The first-time tip of command mode (24.10.2026): a box right above the command panel with three numbered steps — select
/// the fighters, right click where they go, G to follow the hero — and a "Got it" button. It shows each time the player enters
/// command mode until the button is pressed once (<see cref="UserSettings.CommandTipSeen"/>); the first order of a session
/// hides it for that session only. No rules here.
/// </summary>
public partial class CommandTip : PanelContainer
{
    /// <summary>Width of the box.</summary>
    public const int TipWidth = 640;

    private CommandMode? _mode;
    private Control? _panel;
    private bool _hiddenThisSession;

    /// <summary>True while the tip shows.</summary>
    public bool Shown => Visible;

    /// <summary>Shows the tip even after it was dismissed (the review screenshots).</summary>
    public bool Forced { get; set; }

    public override void _Ready()
    {
        AnchorLeft = 0.5f;
        AnchorRight = 0.5f;
        AnchorTop = 1f;
        AnchorBottom = 1f;
        GrowHorizontal = GrowDirection.Both;
        GrowVertical = GrowDirection.Begin;
        float centre = (BuildMenu.EdgeLeft - MinimapLayout.ColumnClear) / 2f;
        OffsetLeft = centre - (TipWidth / 2f);
        OffsetRight = centre + (TipWidth / 2f);
        CustomMinimumSize = new Vector2(TipWidth, 0);
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", UiTheme.Box(new Color(0.06f, 0.1f, 0.16f, 0.96f), UiTheme.AccentLight, 2, UiTheme.Radius, UiTheme.SpaceL, UiTheme.SpaceM));

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 6);
        AddChild(column);
        Label title = UiTheme.Label("ui.command.tip_title", UiTheme.Title);
        title.AddThemeColorOverride("font_color", UiTheme.AccentLight);
        column.AddChild(title);
        foreach (string key in new[] { "ui.command.tip_step1", "ui.command.tip_step2", "ui.command.tip_step3" })
        {
            Label step = UiTheme.Label(key);
            step.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            step.CustomMinimumSize = new Vector2(TipWidth - (2 * UiTheme.SpaceL), 0);
            column.AddChild(step);
        }

        Button ok = UiKit.Button("ui.command.tip_ok", Dismiss);
        ok.ThemeTypeVariation = UiTheme.AccentButton;
        ok.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        column.AddChild(ok);
        Visible = false;
    }

    /// <summary>Connects the tip to the mode and the panel it sits above.</summary>
    public void Bind(CommandMode mode, Control panel)
    {
        if (_mode is not null)
        {
            _mode.OrderSent -= HideForSession;
        }

        _mode = mode;
        _panel = panel;
        mode.OrderSent += HideForSession;
    }

    public override void _ExitTree()
    {
        if (_mode is not null)
        {
            _mode.OrderSent -= HideForSession;
        }
    }

    /// <summary>"Got it": the tip is not shown again (saved in the settings).</summary>
    public void Dismiss()
    {
        Forced = false;
        _hiddenThisSession = true;
        UserSettings.MarkCommandTipSeen();
        Visible = false;
    }

    /// <summary>Hides the tip until the game is started again (the first order does this); not saved.</summary>
    public void HideForSession()
    {
        if (!Forced)
        {
            _hiddenThisSession = true;
        }
    }

    public override void _Process(double delta)
    {
        bool show = _mode is { Mode: InputMode.Command } && _panel is { Visible: true }
            && (Forced || (!UserSettings.CommandTipSeen && !_hiddenThisSession));
        Visible = show;
        if (show && _panel is not null)
        {
            // Right above the command panel (its height changes with the selection).
            float bottom = _panel.OffsetBottom - _panel.Size.Y - UiTheme.SpaceM;
            OffsetBottom = bottom;
            OffsetTop = bottom;
        }
    }
}
