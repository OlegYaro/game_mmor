using System.Globalization;
using Core.Combat;
using Core.Content;
using Game.Gameplay;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The command mode panel at the bottom of the screen (FR-UI-11, FR-WAR-02), shown only in command mode (in hero mode the
/// tool row's "Command mode (Tab)" button stands for it): a title with the way out (Tab), the selected fighters with health
/// bars and their orders, the order buttons (hold, release, follow me), the alarm bell and the key hints. Without any fighter
/// it says so and offers the barracks in the build menu (<see cref="BarracksRequested"/>). It sits centred in the free strip
/// between the left edge and the minimap column, so it covers neither the minimap nor the inspector. It only shows what
/// <see cref="CommandMode"/> holds and calls its methods; no rules live here.
/// </summary>
public partial class CommandPanel : PanelContainer
{
    /// <summary>Rows of fighters the list shows before "and N more".</summary>
    public const int MaxRows = 8;

    /// <summary>Width of the panel.</summary>
    public const int PanelWidth = 620;

    private CommandMode? _mode;
    private SimulationHost? _host;
    private Button _toggle = null!;
    private VBoxContainer _body = null!;
    private VBoxContainer _empty = null!;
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

    /// <summary>True while the order part of the panel shows (command mode).</summary>
    public bool BodyShown => Visible && _body.Visible;

    /// <summary>True while the "no fighters" state shows.</summary>
    public bool EmptyShown => Visible && _empty.Visible;

    /// <summary>The "build a barracks" button of the empty state was pressed.</summary>
    public event Action? BarracksRequested;

    public override void _Ready()
    {
        // Centred in the strip left of the minimap column: anchor at the screen's middle, shifted by half the column.
        AnchorLeft = 0.5f;
        AnchorRight = 0.5f;
        AnchorTop = 1f;
        AnchorBottom = 1f;
        float centre = (BuildMenuLeft - MinimapLayout.ColumnClear) / 2f;
        OffsetLeft = centre - (PanelWidth / 2f);
        OffsetRight = centre + (PanelWidth / 2f);
        OffsetTop = -UiTheme.SpaceL;
        OffsetBottom = -UiTheme.SpaceL;
        GrowHorizontal = GrowDirection.Both;
        GrowVertical = GrowDirection.Begin;
        CustomMinimumSize = new Vector2(PanelWidth, 0);
        MouseFilter = MouseFilterEnum.Stop;

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        AddChild(column);
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", UiTheme.SpaceM);
        Label title = UiTheme.Label("ui.command.title", UiTheme.Title);
        title.AddThemeColorOverride("font_color", UiTheme.Warn);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(title);
        _toggle = new Button { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 36) };
        _toggle.Pressed += () => _mode?.ToggleMode();
        head.AddChild(_toggle);
        column.AddChild(head);

        _empty = new VBoxContainer();
        Label none = UiTheme.Label("ui.command.no_fighters");
        none.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        none.CustomMinimumSize = new Vector2(PanelWidth - (2 * UiTheme.SpaceM), 0);
        _empty.AddChild(none);
        Label how = UiTheme.Label("ui.command.no_fighters_hint", UiTheme.Muted);
        how.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        how.CustomMinimumSize = new Vector2(PanelWidth - (2 * UiTheme.SpaceM), 0);
        _empty.AddChild(how);
        Button barracks = UiKit.Button("ui.command.build_barracks", () => BarracksRequested?.Invoke());
        barracks.ThemeTypeVariation = UiTheme.AccentButton;
        barracks.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        _empty.AddChild(barracks);
        column.AddChild(_empty);

        _body = new VBoxContainer();
        _body.AddThemeConstantOverride("separation", 6);
        column.AddChild(_body);
        _count = UiTheme.Label(string.Empty, UiTheme.Muted);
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
        _alarm.ThemeTypeVariation = UiTheme.DangerButton;

        _hints = UiTheme.Label(string.Empty, UiTheme.Muted);
        _hints.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hints.CustomMinimumSize = new Vector2(PanelWidth - (2 * UiTheme.SpaceM), 0);
        column.AddChild(_hints);
        Visible = false;
    }

    // Left edge of the free strip (the build menu's left edge).
    private const int BuildMenuLeft = BuildMenu.EdgeLeft;

    private static Button AddButton(Container parent, Action pressed)
    {
        var button = new Button { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 38), SizeFlagsHorizontal = SizeFlags.ExpandFill };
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

        bool command = _mode.Mode == InputMode.Command;
        Visible = command;
        if (!command)
        {
            return;
        }

        _toggle.Text = Tr("ui.command.mode_hero");
        _hold.Text = Tr("ui.command.hold") + " (H)";
        _release.Text = Tr("ui.command.release") + " (R)";
        _follow.Text = Tr("ui.command.follow") + " (G)";
        _alarm.Text = Tr("ui.command.alarm");
        // The hero alone is no squad: without a soldier the panel says how to get one.
        Core.Entities.EntityId hero = _host.Simulation.World?.HeroEntity ?? Core.Entities.EntityId.None;
        bool fighters = false;
        foreach (SquadMember member in _mode.Squad)
        {
            fighters |= member.Entity != hero;
        }
        _empty.Visible = !fighters;
        _body.Visible = fighters;
        _hints.Visible = fighters;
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
            : string.Format(CultureInfo.InvariantCulture, Tr("ui.command.selected"), count) + "  ·  "
                + string.Format(CultureInfo.InvariantCulture, Tr("ui.command.squad"), _mode.Squad.Count);
        for (int i = 0; i < Math.Min(count, MaxRows); i++)
        {
            var row = new HBoxContainer { Name = "Row" + i };
            row.AddThemeConstantOverride("separation", UiTheme.SpaceM);
            row.AddChild(new Label { CustomMinimumSize = new Vector2(170, 0), Name = "Name", ClipText = true });
            row.AddChild(new ProgressBar { CustomMinimumSize = new Vector2(200, 16), ShowPercentage = false, Name = "Bar", SizeFlagsVertical = SizeFlags.ShrinkCenter });
            row.AddChild(new Label { Name = "Hp", CustomMinimumSize = new Vector2(70, 0), ThemeTypeVariation = UiTheme.Small });
            row.AddChild(new Label { Name = "Order", ThemeTypeVariation = UiTheme.Muted });
            _rows.AddChild(row);
        }

        if (count > MaxRows)
        {
            _rows.AddChild(new Label { Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.command.more"), count - MaxRows), ThemeTypeVariation = UiTheme.Muted });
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
            int max = Math.Max(1, m.MaxHp);
            bar.MaxValue = max;
            bar.Value = m.Hp;
            int permille = m.Hp * 1000 / max;
            string variation = permille < 350 ? UiTheme.BadBar : permille < 700 ? UiTheme.WarnBar : string.Empty;
            if (bar.ThemeTypeVariation != variation)
            {
                bar.ThemeTypeVariation = variation;
            }

            row.GetNode<Label>("Hp").Text = string.Create(CultureInfo.InvariantCulture, $"{m.Hp}/{m.MaxHp}");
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
