using System.Globalization;
using Core.Combat;
using Core.Entities;
using Game.Gameplay;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The command mode panel at the bottom of the screen (FR-UI-11, FR-WAR-02), shown only in command mode (in hero mode the
/// tool row's "Command mode (Tab)" button stands for it). Reworked 24.10.2026 after the owner's check («ужас как непонятно»):
/// <list type="bullet">
/// <item>the head: title, what is selected and how many follow the hero, a pause chip ("orders wait in the queue"), the way
/// out (Tab);</item>
/// <item>quick selection: all fighters, guards, archers, the hero's squad (with counts), and the groups 1..9 as buttons with
/// a "save as group" button (the right button on a group disbands it; the same squads are badges by the minimap,
/// <see cref="SquadStrip"/>);</item>
/// <item>the selected fighters as cards: name, health bar, current order (a click selects only that one); an empty state that
/// says what to click;</item>
/// <item>big order buttons with a picture and their key: Move (Q), Attack (E), Hold (H), Guard (C) — Move, Attack and Guard
/// stay pressed until the next left click on the map — Follow the hero (G), Cancel the order (R), the hero to the shelter
/// and back, the alarm;</item>
/// <item>three short lines: what to click and what happens.</item>
/// </list>
/// Without any fighter it says so and offers the barracks in the build menu (<see cref="BarracksRequested"/>). It sits centred
/// in the free strip between the left edge and the minimap column, so it covers neither the minimap nor the inspector. It
/// only shows what <see cref="CommandMode"/> holds and calls its methods; no rules live here.
/// </summary>
public partial class CommandPanel : PanelContainer
{
    /// <summary>Cards of selected fighters the panel shows before "and N more".</summary>
    public const int MaxRows = 8;

    /// <summary>Width of the panel.</summary>
    public const int PanelWidth = 1240;

    private const int CardColumns = 4;
    private const int CardWidth = 178;
    private const int BigWidth = 106;
    private const int BigHeight = 62;

    private readonly List<(Button Button, CommandIcon Icon, string Tooltip)> _big = [];
    private CommandMode? _mode;
    private SimulationHost? _host;
    private Button _toggle = null!;
    private VBoxContainer _body = null!;
    private VBoxContainer _empty = null!;
    private Label _count = null!;
    private Label _paused = null!;
    private GridContainer _rows = null!;
    private Label _none = null!;
    private Label _more = null!;
    private HBoxContainer _groups = null!;
    private Button _allFighters = null!;
    private Button _allGuards = null!;
    private Button _allArchers = null!;
    private Button _heroSquad = null!;
    private Button _saveGroup = null!;
    private Button _move = null!;
    private Button _attack = null!;
    private Button _hold = null!;
    private Button _guard = null!;
    private Button _follow = null!;
    private Button _release = null!;
    private Button _shelter = null!;
    private Button _alarm = null!;
    private VBoxContainer _help = null!;
    private string _groupSignature = string.Empty;
    private bool _dirty = true;

    /// <summary>The mode switch button (smoke tests press it).</summary>
    public Button ToggleButton => _toggle;

    /// <summary>The "hold" button.</summary>
    public Button HoldButton => _hold;

    /// <summary>The "move" order button (a toggle).</summary>
    public Button MoveButton => _move;

    /// <summary>The "follow the hero" button.</summary>
    public Button FollowButton => _follow;

    /// <summary>The "cancel the order" button.</summary>
    public Button ReleaseButton => _release;

    /// <summary>The "all guards" quick selection button.</summary>
    public Button AllGuardsButton => _allGuards;

    /// <summary>The "all fighters" quick selection button.</summary>
    public Button AllFightersButton => _allFighters;

    /// <summary>The "save the selection as a group" button.</summary>
    public Button SaveGroupButton => _saveGroup;

    /// <summary>Number of cards of selected fighters shown.</summary>
    public int RowCount => _rows.GetChildCount();

    /// <summary>Number of group buttons shown (one per group with fighters left).</summary>
    public int GroupButtonCount => _groups.GetChildCount();

    /// <summary>The status line of the head (selection and the hero's squad).</summary>
    public string StatusText => _count.Text;

    /// <summary>True while the order part of the panel shows (command mode).</summary>
    public bool BodyShown => Visible && _body.Visible;

    /// <summary>True while the "no fighters" state shows.</summary>
    public bool EmptyShown => Visible && _empty.Visible;

    /// <summary>True while the "nobody selected" line shows.</summary>
    public bool NoneShown => BodyShown && _none.Visible;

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
        column.AddChild(BuildHead());
        column.AddChild(BuildEmpty());

        _body = new VBoxContainer();
        _body.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        column.AddChild(_body);
        var split = new HBoxContainer();
        split.AddThemeConstantOverride("separation", UiTheme.SpaceL);
        _body.AddChild(split);
        split.AddChild(BuildSelectionSide());
        split.AddChild(new VSeparator());
        split.AddChild(BuildOrderButtons());

        _help = new VBoxContainer();
        _help.AddThemeConstantOverride("separation", 0);
        foreach (string key in new[] { "ui.command.help1", "ui.command.help2", "ui.command.help3" })
        {
            Label line = UiTheme.Label(key, UiTheme.Small);
            line.AddThemeColorOverride("font_color", UiTheme.Mute.Lightened(0.15f));
            _help.AddChild(line);
        }

        _body.AddChild(new HSeparator());
        _body.AddChild(_help);
        Visible = false;
    }

    private Control BuildHead()
    {
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", UiTheme.SpaceM);
        Label title = UiTheme.Label("ui.command.title", UiTheme.Title);
        title.AddThemeColorOverride("font_color", UiTheme.Warn);
        head.AddChild(title);
        _count = UiTheme.Label(string.Empty);
        _count.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _count.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _count.ClipText = true;
        head.AddChild(_count);
        _paused = UiTheme.Label("ui.command.paused", UiTheme.WarnText);
        _paused.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(_paused);
        _toggle = new Button { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 36) };
        _toggle.Pressed += () => _mode?.ToggleMode();
        head.AddChild(_toggle);
        return head;
    }

    private Control BuildEmpty()
    {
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
        return _empty;
    }

    // Quick selection, the groups and the cards of the selected fighters.
    private Control BuildSelectionSide()
    {
        var side = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        side.AddThemeConstantOverride("separation", 6);

        var pick = new HBoxContainer();
        pick.AddThemeConstantOverride("separation", 6);
        pick.AddChild(RowLabel("ui.command.pick"));
        _allFighters = SmallButton(pick, () => _mode?.SelectFiltered(SquadFilter.Fighters));
        _allGuards = SmallButton(pick, () => _mode?.SelectFiltered(SquadFilter.Guards));
        _allArchers = SmallButton(pick, () => _mode?.SelectFiltered(SquadFilter.Archers));
        _heroSquad = SmallButton(pick, () => _mode?.SelectFiltered(SquadFilter.HeroSquad));
        _heroSquad.AddThemeColorOverride("font_color", UiTheme.Selection);
        side.AddChild(pick);

        var groupRow = new HBoxContainer();
        groupRow.AddThemeConstantOverride("separation", 6);
        groupRow.AddChild(RowLabel("ui.command.groups"));
        _groups = new HBoxContainer();
        _groups.AddThemeConstantOverride("separation", 4);
        groupRow.AddChild(_groups);
        _saveGroup = SmallButton(groupRow, () => _mode?.SaveAsNewGroup());
        _saveGroup.TooltipText = "ui.command.save_group_tip";
        side.AddChild(groupRow);

        _none = UiTheme.Label("ui.command.none_hint", UiTheme.WarnText);
        _none.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _none.CustomMinimumSize = new Vector2(CardColumns * CardWidth, 0);
        side.AddChild(_none);
        _rows = new GridContainer { Columns = CardColumns };
        _rows.AddThemeConstantOverride("h_separation", 6);
        _rows.AddThemeConstantOverride("v_separation", 6);
        side.AddChild(_rows);
        _more = UiTheme.Label(string.Empty, UiTheme.Muted);
        side.AddChild(_more);
        return side;
    }

    // The big order buttons: picture, word and key.
    private Control BuildOrderButtons()
    {
        var grid = new GridContainer { Columns = 4, SizeFlagsVertical = SizeFlags.ShrinkBegin };
        grid.AddThemeConstantOverride("h_separation", 6);
        grid.AddThemeConstantOverride("v_separation", 6);
        _move = Big(grid, CommandGlyph.Move, "ui.command.move", "Q", "ui.command.tip.move", () => _mode?.ToggleTool(CommandTool.Move), toggle: true);
        _attack = Big(grid, CommandGlyph.Attack, "ui.command.attack", "E", "ui.command.tip.attack", () => _mode?.ToggleTool(CommandTool.Attack), toggle: true);
        _hold = Big(grid, CommandGlyph.Hold, "ui.command.hold", "H", "ui.command.tip.hold", () => _mode?.Hold());
        _guard = Big(grid, CommandGlyph.Guard, "ui.command.guard", "C", "ui.command.tip.guard", () => _mode?.ToggleTool(CommandTool.Guard), toggle: true);
        _follow = Big(grid, CommandGlyph.Follow, "ui.command.follow_hero", "G", "ui.command.tip.follow", () => _mode?.Follow());
        _follow.ThemeTypeVariation = UiTheme.AccentButton;
        _release = Big(grid, CommandGlyph.Release, "ui.command.cancel", "R", "ui.command.tip.cancel", () => _mode?.Release());
        _shelter = Big(grid, CommandGlyph.Shelter, "ui.command.shelter_in", string.Empty, "ui.command.tip.shelter", () => _mode?.ToggleHeroShelter());
        _alarm = Big(grid, CommandGlyph.Alarm, "ui.command.alarm", string.Empty, "ui.command.tip.alarm", () => _mode?.ToggleAlarm());
        _alarm.ThemeTypeVariation = UiTheme.DangerButton;
        return grid;
    }

    private Button Big(Container parent, CommandGlyph glyph, string word, string key, string tooltip, Action pressed, bool toggle = false)
    {
        var button = new Button
        {
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(BigWidth, BigHeight),
            ToggleMode = toggle,
            ActionMode = BaseButton.ActionModeEnum.Press,
        };
        button.Pressed += pressed;
        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        box.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        box.AddThemeConstantOverride("separation", 2);
        var icon = new CommandIcon(glyph) { SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        box.AddChild(icon);
        Label label = UiTheme.Label(word, UiTheme.Small, HorizontalAlignment.Center);
        label.Name = "Word";
        label.ClipText = true;
        box.AddChild(label);
        button.AddChild(box);
        if (key.Length > 0)
        {
            Label badge = UiTheme.Label(key, UiTheme.Muted, HorizontalAlignment.Right);
            badge.SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
            badge.OffsetLeft = -22;
            badge.OffsetRight = -5;
            badge.OffsetTop = 1;
            badge.OffsetBottom = 20;
            button.AddChild(badge);
        }

        parent.AddChild(button);
        _big.Add((button, icon, tooltip));
        return button;
    }

    private static Label RowLabel(string key)
    {
        Label label = UiTheme.Label(key, UiTheme.Muted);
        label.CustomMinimumSize = new Vector2(70, 0);
        label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        return label;
    }

    private static Button SmallButton(Container parent, Action pressed)
    {
        var button = new Button { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 34) };
        button.Pressed += pressed;
        parent.AddChild(button);
        return button;
    }

    // Left edge of the free strip (the build menu's left edge).
    private const int BuildMenuLeft = BuildMenu.EdgeLeft;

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

    /// <summary>Rebuilds the panel when the selection or mode changed, else updates the cards and buttons (smoke tests call it directly).</summary>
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

        // The hero alone is no squad: without a soldier the panel says how to get one.
        int fighters = _mode.Count(SquadFilter.Fighters);
        _empty.Visible = fighters == 0;
        _body.Visible = fighters > 0;
        _toggle.Text = Tr("ui.command.mode_hero");
        _paused.Visible = _mode.Paused;
        UpdateHead(fighters);
        UpdateButtons();
        UpdateGroups();
        if (_dirty)
        {
            _dirty = false;
            Rebuild();
        }

        UpdateRows();
    }

    private void UpdateHead(int fighters)
    {
        int selected = _mode!.Selected.Count;
        string text = selected == 0
            ? Tr("ui.command.status_none")
            : string.Format(CultureInfo.InvariantCulture, Tr("ui.command.selected_of"), selected, _mode.Squad.Count);
        text += "   ·   " + string.Format(CultureInfo.InvariantCulture, Tr("ui.command.followers"), _mode.HeroSquadCount);
        if (_mode.HeroSheltered)
        {
            text += "   ·   " + Tr("ui.command.hero_in_shelter");
        }

        if (_count.Text != text)
        {
            _count.Text = text;
        }

        _allFighters.Text = Counted("ui.command.all_fighters", fighters);
        _allGuards.Text = Counted("ui.command.all_guards", _mode.Count(SquadFilter.Guards));
        _allArchers.Text = Counted("ui.command.all_archers", _mode.Count(SquadFilter.Archers));
        _heroSquad.Text = Counted("ui.command.hero_squad", _mode.HeroSquadCount);
        _saveGroup.Text = Tr("ui.command.save_group");
        _saveGroup.Disabled = selected == 0;
        _allGuards.Disabled = _mode.Count(SquadFilter.Guards) == 0;
        _allArchers.Disabled = _mode.Count(SquadFilter.Archers) == 0;
        _heroSquad.Disabled = _mode.HeroSquadCount == 0;
    }

    private string Counted(string key, int count) => string.Create(CultureInfo.InvariantCulture, $"{Tr(key)} ({count})");

    private void UpdateButtons()
    {
        bool any = _mode!.Selected.Count > 0;
        _move.Disabled = !any;
        _attack.Disabled = !any;
        _hold.Disabled = !any;
        _guard.Disabled = !any;
        _follow.Disabled = !any;
        _release.Disabled = !any;
        _move.SetPressedNoSignal(_mode.Tool == CommandTool.Move);
        _attack.SetPressedNoSignal(_mode.Tool == CommandTool.Attack);
        _guard.SetPressedNoSignal(_mode.Tool == CommandTool.Guard);
        _shelter.Disabled = _mode.Hero == EntityId.None;
        SetWord(_shelter, _mode.HeroSheltered ? "ui.command.shelter_out" : "ui.command.shelter_in");
        SetWord(_alarm, _mode.AlarmOn ? "ui.command.alarm_off" : "ui.command.alarm");
        foreach ((Button button, CommandIcon icon, string tooltip) in _big)
        {
            icon.Color = button.Disabled ? new Color(UiTheme.Mute, 0.6f) : button.ButtonPressed ? Colors.White : UiTheme.Ink;
            string tip = Tr(tooltip);
            if (button.TooltipText != tip)
            {
                button.TooltipText = tip;
            }
        }
    }

    private static void SetWord(Button button, string key)
    {
        if (button.FindChild("Word", true, false) is Label word && word.Text != key)
        {
            word.Text = key;
        }
    }

    // One button per group that still has fighters: "1 · 3"; rebuilt only when the groups changed.
    private void UpdateGroups()
    {
        var signature = new System.Text.StringBuilder();
        for (int n = 1; n <= CommandMode.GroupCount; n++)
        {
            signature.Append(_mode!.GroupSize(n)).Append(',');
        }

        string now = signature.ToString();
        if (now == _groupSignature)
        {
            return;
        }

        _groupSignature = now;
        foreach (Node child in _groups.GetChildren())
        {
            _groups.RemoveChild(child);
            child.QueueFree();
        }

        for (int n = 1; n <= CommandMode.GroupCount; n++)
        {
            int size = _mode!.GroupSize(n);
            if (size == 0)
            {
                continue;
            }

            int number = n;
            var button = new Button
            {
                FocusMode = FocusModeEnum.None,
                CustomMinimumSize = new Vector2(0, 34),
                Text = string.Create(CultureInfo.InvariantCulture, $"{n} · {size}"),
                TooltipText = string.Format(CultureInfo.InvariantCulture, Tr("ui.command.group_tip"), n),
                Name = "Group" + n,
            };
            button.Pressed += () => _mode?.PressGroup(number);
            button.GuiInput += e =>
            {
                // The right button disbands the squad, as on its badge by the minimap.
                if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
                {
                    _mode?.DisbandGroup(number);
                    button.AcceptEvent();
                }
            };
            _groups.AddChild(button);
        }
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
        _none.Visible = count == 0;
        for (int i = 0; i < Math.Min(count, MaxRows); i++)
        {
            _rows.AddChild(Card(i));
        }

        _more.Visible = count > MaxRows;
        _more.Text = count > MaxRows ? string.Format(CultureInfo.InvariantCulture, Tr("ui.command.more"), count - MaxRows) : string.Empty;
    }

    // A card of one selected fighter: name, health number, bar, order. A click selects only it.
    private Button Card(int index)
    {
        var card = new Button
        {
            Name = "Row" + index,
            FocusMode = FocusModeEnum.None,
            ThemeTypeVariation = UiTheme.CardButton,
            CustomMinimumSize = new Vector2(CardWidth, 76),
        };
        card.Pressed += () =>
        {
            if (_mode is not null && index < _mode.Selected.Count)
            {
                _mode.SetSelection([_mode.Selected[index]], add: false);
            }
        };
        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        box.OffsetLeft = 8;
        box.OffsetRight = -8;
        box.OffsetTop = 4;
        box.OffsetBottom = -4;
        box.AddThemeConstantOverride("separation", 2);
        box.AddThemeConstantOverride("separation", 0);
        Label name = UiTheme.Label(string.Empty, UiTheme.Small);
        name.Name = "Name";
        name.ClipText = true;
        box.AddChild(name);
        var health = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        health.AddThemeConstantOverride("separation", 6);
        health.AddChild(new ProgressBar
        {
            Name = "Bar",
            CustomMinimumSize = new Vector2(0, 7),
            ShowPercentage = false,
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        });
        Label hp = UiTheme.Label(string.Empty, UiTheme.Muted);
        hp.Name = "Hp";
        health.AddChild(hp);
        box.AddChild(health);
        Label order = UiTheme.Label(string.Empty, UiTheme.Muted);
        order.Name = "Order";
        order.ClipText = true;
        box.AddChild(order);
        card.AddChild(box);
        return card;
    }

    // Names, health and the order of the cards, read from the squad snapshot every frame.
    private void UpdateRows()
    {
        if (_mode is null || _host is not { IsRunning: true })
        {
            return;
        }

        for (int i = 0; i < Math.Min(_mode.Selected.Count, MaxRows) && i < _rows.GetChildCount(); i++)
        {
            if (_rows.GetChild(i) is not Button card || !_mode.TryGetMember(_mode.Selected[i], out SquadMember m))
            {
                continue;
            }

            SetText(card.FindChild("Name", true, false) as Label, _mode.NameOf(m));
            var bar = (ProgressBar)card.FindChild("Bar", true, false);
            int max = Math.Max(1, m.MaxHp);
            bar.MaxValue = max;
            bar.Value = m.Hp;
            int permille = m.Hp * 1000 / max;
            string variation = permille < 350 ? UiTheme.BadBar : permille < 700 ? UiTheme.WarnBar : string.Empty;
            if (bar.ThemeTypeVariation != variation)
            {
                bar.ThemeTypeVariation = variation;
            }

            SetText(card.FindChild("Hp", true, false) as Label, string.Create(CultureInfo.InvariantCulture, $"{m.Hp}/{m.MaxHp}"));
            SetText(card.FindChild("Order", true, false) as Label, Tr(OrderKey(m)));
            SetColor(card.FindChild("Order", true, false) as Label, m.HasOrder ? OrderColor(m.Order.Kind) : UiTheme.Mute);
        }
    }

    private static void SetColor(Label? label, Color color)
    {
        if (label is not null && label.GetThemeColor("font_color") != color)
        {
            label.AddThemeColorOverride("font_color", color);
        }
    }

    // The colours of the order markers on the map, so a card reads like the line its fighter draws.
    private static Color OrderColor(CombatOrderKind kind) => kind switch
    {
        CombatOrderKind.Attack => UiTheme.Bad,
        CombatOrderKind.Hold => UiTheme.Warn,
        CombatOrderKind.Follow => UiTheme.Selection,
        _ => UiTheme.AccentLight,
    };

    private static void SetText(Label? label, string text)
    {
        if (label is not null && label.Text != text)
        {
            label.Text = text;
        }
    }

    /// <summary>The translation key of what a fighter does now, for its card.</summary>
    public static string OrderKey(SquadMember m)
    {
        if (m.Role == SquadRole.Hero && !m.HasOrder)
        {
            return "ui.command.order.hero";
        }

        if (!m.HasOrder)
        {
            return m.Target != EntityId.None ? "ui.command.order.fighting" : "ui.command.order.none";
        }

        return m.Order.Kind switch
        {
            CombatOrderKind.Attack => "ui.command.order.attack",
            CombatOrderKind.Hold when m.Order.Stance == CombatStance.Defend => "ui.command.order.post",
            CombatOrderKind.Hold => "ui.command.order.hold",
            CombatOrderKind.Follow => "ui.command.order.follow",
            CombatOrderKind.Objective => "ui.command.order.objective",
            CombatOrderKind.Retreat => "ui.command.order.retreat",
            _ => "ui.command.order.move",
        };
    }
}
