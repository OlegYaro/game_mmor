using System.Globalization;
using System.Text;
using Core.Combat;
using Core.Content;
using Game.Gameplay;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The small line of the selected fighters at the bottom centre (30.10.2026, variant B of <c>docs/research/command-ux.md</c>;
/// it replaces the 1240-pixel command panel and its first-time tip): how many are selected, of which units, which squads are
/// selected whole, a "paused" mark, and small icon buttons for the orders without a gesture — hold (H), release (R), follow the
/// hero (G) — then the hero's shelter and the alarm. It shows while fighters are selected, the alarm is on or the hero sits in
/// the shelter, and is as wide as its content (at most <see cref="MaxWidth"/>). Only shows what <see cref="CommandMode"/>
/// holds and calls its methods; no rules live here.
/// </summary>
public partial class SelectionBar : PanelContainer
{
    /// <summary>The widest the bar may grow (the text is cut beyond it).</summary>
    public const int MaxWidth = 640;

    /// <summary>Side of an icon button.</summary>
    public const int IconButton = 30;

    private readonly List<(Button Button, CommandIcon Icon)> _icons = [];
    private CommandMode? _mode;
    private SimulationHost? _host;
    private Label _text = null!;
    private Label _paused = null!;
    private Button _hold = null!;
    private Button _release = null!;
    private Button _follow = null!;
    private Button _shelter = null!;
    private Button _alarm = null!;
    private VSeparator _gap = null!;

    /// <summary>The "hold" icon button (H).</summary>
    public Button HoldButton => _hold;

    /// <summary>The "release" icon button (R).</summary>
    public Button ReleaseButton => _release;

    /// <summary>The "follow the hero" icon button (G).</summary>
    public Button FollowButton => _follow;

    /// <summary>The hero's shelter icon button.</summary>
    public Button ShelterButton => _shelter;

    /// <summary>The alarm icon button.</summary>
    public Button AlarmButton => _alarm;

    /// <summary>The line as shown (count, units, squads).</summary>
    public string Text => _text.Text;

    /// <summary>True while the bar shows.</summary>
    public bool Shown => Visible;

    public override void _Ready()
    {
        // Centred in the strip left of the minimap column: anchor at the screen's middle, shifted by half the column.
        AnchorLeft = 0.5f;
        AnchorRight = 0.5f;
        AnchorTop = 1f;
        AnchorBottom = 1f;
        float centre = (BuildMenu.EdgeLeft - MinimapLayout.ColumnClear) / 2f;
        OffsetLeft = centre;
        OffsetRight = centre;
        OffsetTop = -UiTheme.SpaceL;
        OffsetBottom = -UiTheme.SpaceL;
        GrowHorizontal = GrowDirection.Both;
        GrowVertical = GrowDirection.Begin;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.HudBg, UiTheme.Line, 1, UiTheme.Radius, UiTheme.SpaceM, 4));

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        AddChild(row);
        _text = UiTheme.Label(string.Empty);
        _text.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _text.ClipText = true;
        _text.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        row.AddChild(_text);
        _paused = UiTheme.Label("ui.command.bar_paused", UiTheme.WarnText);
        _paused.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(_paused);
        _hold = Icon(row, CommandGlyph.Hold, "ui.command.tip.hold", () => _mode?.Hold());
        _release = Icon(row, CommandGlyph.Release, "ui.command.tip.release", () => _mode?.Release());
        _follow = Icon(row, CommandGlyph.Follow, "ui.command.tip.follow", () => _mode?.Follow());
        _gap = new VSeparator();
        row.AddChild(_gap);
        _shelter = Icon(row, CommandGlyph.Shelter, "ui.command.tip.shelter", () => _mode?.ToggleHeroShelter());
        _alarm = Icon(row, CommandGlyph.Alarm, "ui.command.tip.alarm", () => _mode?.ToggleAlarm());
        _alarm.ThemeTypeVariation = UiTheme.DangerButton;
        Visible = false;
    }

    private Button Icon(Container parent, CommandGlyph glyph, string tooltip, Action pressed)
    {
        var button = new Button
        {
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(IconButton, IconButton),
            TooltipText = tooltip,
            ActionMode = BaseButton.ActionModeEnum.Press,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        button.Pressed += pressed;
        var icon = new CommandIcon(glyph) { CustomMinimumSize = new Vector2(20, 20) };
        icon.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        icon.OffsetLeft = -10;
        icon.OffsetRight = 10;
        icon.OffsetTop = -10;
        icon.OffsetBottom = 10;
        button.AddChild(icon);
        parent.AddChild(button);
        _icons.Add((button, icon));
        return button;
    }

    /// <summary>Connects the bar to the mode it shows.</summary>
    public void Bind(SimulationHost host, CommandMode mode)
    {
        _host = host;
        _mode = mode;
    }

    public override void _Process(double delta) => Refresh();

    /// <summary>Shows or hides the bar and updates its line and buttons (smoke tests call it directly).</summary>
    public void Refresh()
    {
        if (_mode is null || _host is not { IsRunning: true } || _mode.WorldInputBlocked)
        {
            Visible = false;
            return;
        }

        int selected = _mode.Selected.Count;
        bool show = selected > 0 || _mode.AlarmOn || _mode.HeroSheltered;
        Visible = show;
        if (!show)
        {
            return;
        }

        string text = selected > 0 ? Describe(_mode) : Tr("ui.command.bar_none");
        if (_text.Text != text)
        {
            _text.Text = text;
            // Collapse to the content again (the panel grows both ways from the centre).
            float centre = (OffsetLeft + OffsetRight) / 2f;
            OffsetLeft = centre;
            OffsetRight = centre;
        }

        float room = MaxWidth - (6 * (IconButton + 6)) - (2 * UiTheme.SpaceM) - 40;
        float want = _text.GetThemeFont("font").GetStringSize(text, HorizontalAlignment.Left, -1, _text.GetThemeFontSize("font_size")).X + 2;
        _text.CustomMinimumSize = new Vector2(Math.Min(want, room), 0);
        _paused.Visible = _mode.Paused && selected > 0;
        _hold.Disabled = selected == 0;
        _release.Disabled = selected == 0;
        _follow.Disabled = selected == 0;
        bool hero = _mode.Hero != Core.Entities.EntityId.None;
        _shelter.Visible = hero && (_mode.AlarmOn || _mode.HeroSheltered);
        _gap.Visible = true;
        SetTip(_shelter, _mode.HeroSheltered ? "ui.command.tip.shelter_out" : "ui.command.tip.shelter");
        SetTip(_alarm, _mode.AlarmOn ? "ui.command.tip.alarm_off" : "ui.command.tip.alarm");
        foreach ((Button button, CommandIcon icon) in _icons)
        {
            icon.Color = button.Disabled ? new Color(UiTheme.Mute, 0.6f) : UiTheme.Ink;
        }
    }

    private static void SetTip(Button button, string key)
    {
        if (button.TooltipText != key)
        {
            button.TooltipText = key;
        }
    }

    /// <summary>The line for a selection: "Выбрано 5: Стражник ×3, Лучник ×2 · отряды 1, 2".</summary>
    public static string Describe(CommandMode mode)
    {
        var units = new SortedDictionary<string, int>(StringComparer.Ordinal);
        Core.Sim.Simulation? sim = mode.Simulation;
        foreach (Core.Entities.EntityId e in mode.Selected)
        {
            if (sim is not null && mode.TryGetMember(e, out SquadMember m))
            {
                string unit = mode.Tr("unit." + sim.Content.Get<UnitDef>(m.Unit).Id + ".name");
                units[unit] = units.GetValueOrDefault(unit) + 1;
            }
        }

        var text = new StringBuilder(string.Format(CultureInfo.InvariantCulture, mode.Tr("ui.command.bar_selected"), mode.Selected.Count));
        text.Append(' ').AppendJoin(", ", units.Select(u => string.Create(CultureInfo.InvariantCulture, $"{u.Key} ×{u.Value}")));
        var whole = new List<int>();
        for (int n = 1; n <= CommandMode.GroupCount; n++)
        {
            if (mode.GroupPresence(n) == SquadPresence.Full)
            {
                whole.Add(n);
            }
        }

        if (whole.Count > 0)
        {
            text.Append("  ·  ").Append(string.Format(CultureInfo.InvariantCulture, mode.Tr(whole.Count == 1 ? "ui.command.bar_squad" : "ui.command.bar_squads"),
                string.Join(", ", whole)));
        }

        return text.ToString();
    }
}
