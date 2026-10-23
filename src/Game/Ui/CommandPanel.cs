using System.Globalization;
using Core.Combat;
using Core.Content;
using Game.Gameplay;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The command mode panel at the bottom of the screen (FR-UI-11, FR-WAR-02): the mode switch (Tab) always, and in command mode
/// the selected fighters with health bars, the order buttons (hold, release, follow me), the alarm bell and the key hints.
/// It only shows what <see cref="CommandMode"/> holds and calls its methods; no rules live here.
/// </summary>
public partial class CommandPanel : PanelContainer
{
    /// <summary>Rows of fighters the list shows before "and N more".</summary>
    public const int MaxRows = 8;

    private CommandMode? _mode;
    private SimulationHost? _host;
    private Button _toggle = null!;
    private VBoxContainer _body = null!;
    private Label _count = null!;
    private VBoxContainer _rows = null!;
    private Button _hold = null!;
    private Button _release = null!;
    private Button _follow = null!;
    private Button _alarm = null!;
    private Label _hints = null!;
    private bool _dirty = true;

    /// <summary>The mode switch button (smoke tests press it).</summary>
    public Button ToggleButton => _toggle;

    /// <summary>The "hold" button.</summary>
    public Button HoldButton => _hold;

    /// <summary>Number of children of the fighter list (rows, plus the "and N more" line).</summary>
    public int RowCount => _rows.GetChildCount();

    /// <summary>True while the order part of the panel shows.</summary>
    public bool BodyShown => _body.Visible;

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.CenterBottom);
        GrowHorizontal = GrowDirection.Both;
        GrowVertical = GrowDirection.Begin;
        OffsetBottom = -12;
        MouseFilter = MouseFilterEnum.Stop;
        var margin = new MarginContainer();
        foreach (string side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
        {
            margin.AddThemeConstantOverride(side, 8);
        }

        AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 6);
        margin.AddChild(column);

        _toggle = new Button { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(220, 32) };
        _toggle.Pressed += () => _mode?.ToggleMode();
        column.AddChild(_toggle);

        _body = new VBoxContainer();
        _body.AddThemeConstantOverride("separation", 6);
        column.AddChild(_body);
        _count = new Label();
        _body.AddChild(_count);
        _rows = new VBoxContainer();
        _rows.AddThemeConstantOverride("separation", 2);
        _body.AddChild(_rows);
        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 6);
        _body.AddChild(buttons);
        _hold = AddButton(buttons, () => _mode?.Hold());
        _release = AddButton(buttons, () => _mode?.Release());
        _follow = AddButton(buttons, () =>
        {
            if (_mode is not null && !_mode.Follow())
            {
                _host?.ShowToast("ui.command.no_follow");
            }
        });
        _alarm = AddButton(buttons, () => _mode?.ToggleAlarm());
        _hints = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(420, 0) };
        _hints.AddThemeFontSizeOverride("font_size", 13);
        _hints.Modulate = new Color(1, 1, 1, 0.7f);
        _body.AddChild(_hints);
        Visible = false;
    }

    private static Button AddButton(Container parent, Action pressed)
    {
        var button = new Button { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 32), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        button.Pressed += pressed;
        parent.AddChild(button);
        return button;
    }

    /// <summary>Connects the panel to the mode it shows.</summary>
    public void Bind(SimulationHost host, CommandMode mode)
    {
        _host = host;
        if (_mode is not null)
        {
            _mode.SelectionChanged -= MarkDirty;
            _mode.ModeChanged -= MarkDirty;
        }

        _mode = mode;
        mode.SelectionChanged += MarkDirty;
        mode.ModeChanged += MarkDirty;
        _dirty = true;
    }

    public override void _ExitTree()
    {
        if (_mode is not null)
        {
            _mode.SelectionChanged -= MarkDirty;
            _mode.ModeChanged -= MarkDirty;
        }
    }

    private void MarkDirty() => _dirty = true;

    public override void _Process(double delta) => Refresh();

    /// <summary>Rebuilds the panel when the selection or mode changed, else updates the health bars (smoke tests call it directly).</summary>
    public void Refresh()
    {
        if (_mode is null || _host is not { IsRunning: true })
        {
            Visible = false;
            return;
        }

        Visible = true;
        bool command = _mode.Mode == InputMode.Command;
        _toggle.Text = Tr(command ? "ui.command.mode_hero" : "ui.command.mode");
        _body.Visible = command;
        if (!command)
        {
            return;
        }

        _hold.Text = Tr("ui.command.hold") + " (H)";
        _release.Text = Tr("ui.command.release") + " (R)";
        _follow.Text = Tr("ui.command.follow") + " (G)";
        _alarm.Text = Tr("ui.command.alarm");
        _hints.Text = Tr("ui.command.hints");
        bool any = _mode.Selected.Count > 0;
        _hold.Disabled = !any;
        _release.Disabled = !any;
        _follow.Disabled = !any;
        if (_dirty)
        {
            _dirty = false;
            Rebuild();
        }

        UpdateRows();
    }

    private void Rebuild()
    {
        if (_mode is null)
        {
            return;
        }

        foreach (Node child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }

        int count = _mode.Selected.Count;
        _count.Text = count == 0
            ? Tr("ui.command.none")
            : string.Format(CultureInfo.InvariantCulture, Tr("ui.command.selected"), count);
        for (int i = 0; i < Math.Min(count, MaxRows); i++)
        {
            var row = new HBoxContainer { Name = "Row" + i };
            row.AddThemeConstantOverride("separation", 8);
            row.AddChild(new Label { CustomMinimumSize = new Vector2(120, 0), Name = "Name" });
            row.AddChild(new ProgressBar { CustomMinimumSize = new Vector2(150, 14), ShowPercentage = false, Name = "Bar", SizeFlagsVertical = SizeFlags.ShrinkCenter });
            row.AddChild(new Label { Name = "Order", Modulate = new Color(1, 1, 1, 0.7f) });
            _rows.AddChild(row);
        }

        if (count > MaxRows)
        {
            _rows.AddChild(new Label { Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.command.more"), count - MaxRows) });
        }
    }

    // Names, health and the order of the first rows, read from the squad snapshot every frame.
    private void UpdateRows()
    {
        if (_mode is null || _host is not { IsRunning: true })
        {
            return;
        }

        for (int i = 0; i < Math.Min(_mode.Selected.Count, MaxRows) && i < _rows.GetChildCount(); i++)
        {
            if (_rows.GetChild(i) is not HBoxContainer row || !_mode.TryGetMember(_mode.Selected[i], out SquadMember m))
            {
                continue;
            }

            string unit = _host.Simulation.Content.Get<UnitDef>(m.Unit).Id;
            row.GetNode<Label>("Name").Text = Tr("unit." + unit + ".name");
            var bar = row.GetNode<ProgressBar>("Bar");
            bar.MaxValue = Math.Max(1, m.MaxHp);
            bar.Value = m.Hp;
            row.GetNode<Label>("Order").Text = m.HasOrder ? Tr(OrderKey(m.Order.Kind)) : string.Empty;
        }
    }

    private static string OrderKey(CombatOrderKind kind) => kind switch
    {
        CombatOrderKind.Attack => "ui.command.attack",
        CombatOrderKind.Hold => "ui.command.hold",
        CombatOrderKind.Follow => "ui.command.follow",
        _ => "ui.command.move",
    };
}
