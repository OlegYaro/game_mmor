using System.Globalization;
using System.Text;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Residents;
using Game.Battle;
using Game.Gameplay;
using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The group panel of the selected fighters at the bottom centre (UI v2 waves 4 and 6, CONTROLS §4.3, FINAL-SPEC §5.7, mockups 05_info and
/// 09_orders): on the left «Бойцов: 6», what they are («Стражник ×4, Лучник ×2 · отряд 1») and their faces; in the middle their health
/// (a bar and the percent), the morale of the squads they are in (a bar and the word, when they are in squads of the player: Core keeps
/// morale per squad) and their fighting strength; on the right the orders of the ring of orders as buttons of 44 with their pictures and
/// keys where they have one (<see cref="CommandMode.RingActions"/>: hold H, attack Q, onto the wall T, to the tower, fall back X, release,
/// follow the chief — in a battle go round instead of the last two), the one the fighters carry out now lit; an order that cannot be given
/// now is grey with the reason in its tooltip; then the hero's shelter and the alarm. It shows while fighters or the chief are selected
/// (step 2 wave 2.7: «Вождь» and what his right click does, without the fighters' orders), the alarm is on or the hero sits in the
/// shelter, and is as wide as its content (at most <see cref="MaxWidth"/>). Only shows what <see cref="CommandMode"/> holds and
/// calls its methods; no rules live here.
/// </summary>
public partial class SelectionBar : PanelContainer
{
    /// <summary>The widest the panel may grow (the text is cut beyond it).</summary>
    public const int MaxWidth = 920;

    // Faces shown in the panel at most.
    private const int MaxFaces = 8;

    private readonly List<(string Action, Button Button)> _orders = [];
    private readonly List<TextureRect> _faces = [];
    private CommandMode? _mode;
    private SimulationHost? _host;
    private Label _title = null!;
    private Label _text = null!;
    private Label _paused = null!;
    private HBoxContainer _faceRow = null!;
    private VBoxContainer _stats = null!;
    private Bar _health = null!;
    private Label _healthText = null!;
    private HBoxContainer _moraleRow = null!;
    private Bar _morale = null!;
    private Label _moraleText = null!;
    private Label _strength = null!;
    private HBoxContainer _orderRow = null!;
    private Button _shelter = null!;
    private Button _alarm = null!;
    private KitButton _disband = null!;
    private string _ordersShown = string.Empty;

    /// <summary>Step 4, wave 4.5 (Р1): «Уволить» — the selected soldiers leave the army (shown while a soldier of the player is selected).</summary>
    public KitButton DisbandButton => _disband;

    /// <summary>The "hold" button (H), or a hidden stand-in when the context has none.</summary>
    public Button HoldButton => OrderButton(RingOrders.Hold);

    /// <summary>The "release" button.</summary>
    public Button ReleaseButton => OrderButton(RingOrders.Release);

    /// <summary>The "follow the chief" button.</summary>
    public Button FollowButton => OrderButton(RingOrders.Follow);

    /// <summary>The hero's shelter button.</summary>
    public Button ShelterButton => _shelter;

    /// <summary>The alarm button.</summary>
    public Button AlarmButton => _alarm;

    /// <summary>The order buttons in ring order (their actions).</summary>
    public IReadOnlyList<(string Action, Button Button)> Orders => _orders;

    /// <summary>The panel's words as shown (the count, the units, the squads).</summary>
    public string Text => _title.Text + " " + _text.Text;

    /// <summary>The health line as shown («98 %»), empty without fighters.</summary>
    public string HealthText => _healthText.Text;

    /// <summary>The morale word as shown («стоит»), empty when the selection is in no squad.</summary>
    public string MoraleText => _moraleRow.Visible ? _moraleText.Text : string.Empty;

    /// <summary>The order lit (the one carried out now, or the one pointed at on the ring), or null.</summary>
    public string? LitAction { get; private set; }

    /// <summary>The order pointed at on the ring of orders (set by the game root), lit over the current one.</summary>
    public Func<string?>? Pointed { get; set; }

    /// <summary>True while the panel shows.</summary>
    public bool Shown => Visible;

    public override void _Ready()
    {
        // Centred in the strip between the news column and the minimap column (mockup 05_info).
        AnchorLeft = 0.5f;
        AnchorRight = 0.5f;
        AnchorTop = 1f;
        AnchorBottom = 1f;
        float centre = (Hud.SatelliteLeft + Tok.TooltipWidth - MinimapLayout.ColumnClear) / 2f;
        OffsetLeft = centre;
        OffsetRight = centre;
        OffsetTop = -UiTheme.SpaceM;
        OffsetBottom = -UiTheme.SpaceM;
        GrowHorizontal = GrowDirection.Both;
        GrowVertical = GrowDirection.Begin;
        MouseFilter = MouseFilterEnum.Stop;

        // A plate of the HUD (UI v2 wave 1): the HUD's theme gives it the bar's surface and light text in both styles.
        Theme = UiTheme.Hud;
        ThemeTypeVariation = UiTheme.AlertPanel;
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(row);

        // Who: the count, the units, the faces.
        var who = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _title = UiTheme.Label(string.Empty, UiTheme.Heading);
        _title.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        head.AddChild(_title);
        _paused = UiTheme.Label("ui.command.bar_paused", UiTheme.WarnText);
        _paused.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(_paused);
        who.AddChild(head);
        _text = UiTheme.Label(string.Empty, UiTheme.Muted);
        _text.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _text.ClipText = true;
        _text.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        who.AddChild(_text);
        _faceRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        who.AddChild(_faceRow);
        row.AddChild(who);

        // How they are: health, morale, strength.
        _stats = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        (HBoxContainer health, _health, _healthText) = StatRow("health", "ui.group.health", "GroupHealth");
        _stats.AddChild(health);
        (_moraleRow, _morale, _moraleText) = StatRow("shield", "ui.group.morale", "GroupMorale");
        _moraleRow.TooltipText = "ui.squad.morale_tip";
        _stats.AddChild(_moraleRow);
        var strength = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        strength.AddChild(Icon(BuildIcons.State("sword")));
        _strength = UiTheme.Label(string.Empty, UiTheme.Muted);
        _strength.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        strength.AddChild(_strength);

        // Step 4, wave 4.5 (Р1): the hire is reversible — «Уволить» at the end of the strength's line (the panel keeps its width), no key of its own.
        _disband = new KitButton("GroupDisband", ButtonKind.Danger, "ui.group.disband")
        {
            TooltipText = "ui.group.disband.tip",
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            SizeFlagsHorizontal = SizeFlags.ShrinkEnd | SizeFlags.Expand,
            Visible = false,
        };
        _disband.Pressed += () => _mode?.Disband();
        strength.AddChild(_disband);
        _stats.AddChild(strength);
        row.AddChild(new VSeparator { MouseFilter = MouseFilterEnum.Ignore });
        row.AddChild(_stats);
        row.AddChild(new VSeparator { MouseFilter = MouseFilterEnum.Ignore });

        // The orders of the ring, then the shelter and the alarm.
        _orderRow = new HBoxContainer { Name = "Orders", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        row.AddChild(_orderRow);
        row.AddChild(new VSeparator { MouseFilter = MouseFilterEnum.Ignore });
        _shelter = MakeButton(row, IconAtlas.OrderIcon("shelter"), string.Empty, "ui.command.tip.shelter", () => _mode?.ToggleHeroShelter());
        _alarm = MakeButton(row, IconAtlas.OrderIcon("alarm"), string.Empty, "ui.command.tip.alarm", () => _mode?.ToggleAlarm());
        _standIn = new Button { Name = "NoOrder", Visible = false, Disabled = true };
        AddChild(_standIn);
        Visible = false;
    }

    /// <summary>Connects the panel to the mode it shows.</summary>
    public void Bind(SimulationHost host, CommandMode mode)
    {
        _host = host;
        _mode = mode;
    }

    public override void _Process(double delta) => Refresh();

    /// <summary>Shows or hides the panel and updates its words, faces, health, morale and buttons (smoke tests call it directly).</summary>
    public void Refresh()
    {
        if (_mode is null || _host is not { IsRunning: true } || _mode.WorldInputBlocked)
        {
            Visible = false;
            return;
        }

        int selected = _mode.Selected.Count;
        bool chief = _mode.ChiefSelected;
        bool show = selected > 0 || chief || _mode.AlarmOn || _mode.HeroSheltered;
        Visible = show;
        if (!show)
        {
            return;
        }

        // Step 2 wave 2.7 (P-257): the chief selected like a squad — the panel names him and what his right click does.
        string title = selected > 0 ? string.Format(CultureInfo.InvariantCulture, Tr("ui.group.title"), selected)
            : chief ? Tr("ui.command.bar_chief") : Tr("ui.command.bar_none");
        string text = selected > 0 ? Units(_mode) : chief ? Tr("ui.command.bar_chief_hint") : string.Empty;
        if (_title.Text != title || _text.Text != text)
        {
            _title.Text = title;
            _text.Text = text;

            // UI v2 wave 8: «Бойцов: 6» (and «Вождь») is the heading; the empty bar's hint is a plain line, not a shouting caps heading.
            _title.ThemeTypeVariation = selected > 0 || chief ? UiTheme.Heading : UiTheme.Strong;

            // Collapse to the content again (the panel grows both ways from the centre).
            float centre = (OffsetLeft + OffsetRight) / 2f;
            OffsetLeft = centre;
            OffsetRight = centre;
        }

        // The fighters' units are cut at half a tooltip; the chief's one line of verbs is short and shown whole.
        _text.CustomMinimumSize = new Vector2(Math.Min(_text.GetThemeFont("font").GetStringSize(text, HorizontalAlignment.Left, -1, _text.GetThemeFontSize("font_size")).X + 2,
            selected == 0 && chief ? Tok.TooltipWidth : Tok.TooltipWidth / 2f), 0);
        _text.Visible = text.Length > 0;
        _stats.Visible = selected > 0;
        ShowFaces(selected);
        ShowHealth();
        ShowMorale();
        _paused.Visible = _mode.Paused && selected > 0;
        ShowOrders(selected);

        // The chief has no fighters' orders: the row of the ring's orders shows with fighters (or in the alarm, greyed, as a reminder).
        _orderRow.Visible = selected > 0 || !chief;
        bool hero = _mode.Hero != EntityId.None;
        _shelter.Visible = hero && (_mode.AlarmOn || _mode.HeroSheltered);
        SetTip(_shelter, _mode.HeroSheltered ? "ui.command.tip.shelter_out" : "ui.command.tip.shelter");
        SetTip(_alarm, _mode.AlarmOn ? "ui.command.tip.alarm_off" : "ui.command.tip.alarm");
        _alarm.SetPressedNoSignal(_mode.AlarmOn);
        _shelter.SetPressedNoSignal(_mode.HeroSheltered);
        ShowDisband(selected);
    }

    // «Уволить»: shown while a soldier of the player who may leave is selected; grey with the reason in the alarm.
    private void ShowDisband(int selected)
    {
        Core.Sim.Simulation sim = _host!.Simulation;
        bool any = selected > 0 && _mode!.Selected.Any(u => Core.Army.LevyRules.WhyNotDisband(sim, u) is null);
        _disband.Visible = any;
        if (!any)
        {
            return;
        }

        if (_mode!.AlarmOn)
        {
            _disband.Disable(Tr("ui.command.reason." + CommandOrders.DisbandInAlarm));
        }
        else
        {
            _disband.Enable();
        }
    }

    // The order buttons of the context (rebuilt when the context's orders change), each grey with its reason when it cannot be given
    // now, the current (or pointed) one lit.
    private void ShowOrders(int selected)
    {
        IReadOnlyList<string> actions = _mode!.RingActions;
        string shown = string.Join('|', actions);
        if (shown != _ordersShown)
        {
            _ordersShown = shown;
            foreach ((_, Button button) in _orders)
            {
                _orderRow.RemoveChild(button);
                button.QueueFree();
            }

            _orders.Clear();
            foreach (string action in actions)
            {
                string captured = action;
                Button button = MakeButton(_orderRow, IconAtlas.OrderIcon(RingOrders.IconOf(action)), _mode.KeyOf(action), RingOrders.TipKey(action),
                    () => _mode?.RunOrder(captured));
                button.Name = "Order_" + action;
                _orders.Add((action, button));
            }
        }

        LitAction = Pointed?.Invoke() ?? (selected > 0 ? _mode.CurrentAction() : null);
        foreach ((string action, Button button) in _orders)
        {
            string? why = selected > 0 ? _mode.WhyNot(action) : "ui.command.select_first";
            button.Disabled = why is not null;
            SetTip(button, why is null ? RingOrders.TipKey(action) : why);
            button.SetPressedNoSignal(action == LitAction && why is null);
        }
    }

    // The order button of `action`, or a hidden stand-in so the old smoke tests get a button that never orders.
    private Button OrderButton(string action) =>
        _orders.FirstOrDefault(o => o.Action == action).Button ?? _standIn;

    // Made in _Ready and kept as a hidden child, so it is freed with the panel.
    private Button _standIn = null!;

    // A button of 44 with the order's picture and its key in the bottom right corner.
    private static Button MakeButton(Container parent, string? iconId, string key, string tooltip, Action pressed)
    {
        var button = new Button
        {
            FocusMode = FocusModeEnum.None,
            ToggleMode = true,
            CustomMinimumSize = new Vector2(Tok.IconL - Tok.SpaceXs, Tok.IconL - Tok.SpaceXs),
            TooltipText = tooltip,
            ActionMode = BaseButton.ActionModeEnum.Press,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            ThemeTypeVariation = UiTheme.DockButton,
            Icon = IconTextures.Of(iconId),
            ExpandIcon = false,
            IconAlignment = HorizontalAlignment.Center,
            TextureFilter = TextureFilterEnum.Nearest,
        };
        button.Pressed += () =>
        {
            pressed();
            button.SetPressedNoSignal(false);
        };
        if (key.Length > 0)
        {
            var cap = new KeyCap("OrderKey", key, compact: true);
            button.AddChild(cap);
            cap.SetAnchorsPreset(LayoutPreset.BottomRight);
            cap.GrowHorizontal = GrowDirection.Begin;
            cap.GrowVertical = GrowDirection.Begin;
            cap.OffsetRight = -2;
            cap.OffsetBottom = -2;
        }

        parent.AddChild(button);
        return button;
    }

    // A line of the stats: an icon, the word, a bar and the value.
    private static (HBoxContainer Row, Bar Bar, Label Value) StatRow(string icon, string word, string id)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddChild(Icon(BuildIcons.State(icon)));
        Label label = UiTheme.Label(word, UiTheme.Muted);
        label.CustomMinimumSize = new Vector2(Tok.IconXl + Tok.SpaceL, 0);
        row.AddChild(label);
        var bar = new Bar(id, BarKind.Good) { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(Tok.IconXl + Tok.SpaceL, Tok.SpaceS), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        row.AddChild(bar);
        Label value = UiTheme.Label(string.Empty, UiTheme.Strong);
        value.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        value.CustomMinimumSize = new Vector2(Tok.IconL + Tok.SpaceS, 0);
        value.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(value);
        return (row, bar, value);
    }

    private static TextureRect Icon(Texture2D? texture) => new()
    {
        MouseFilter = MouseFilterEnum.Ignore,
        Texture = texture,
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        TextureFilter = TextureFilterEnum.Nearest,
        CustomMinimumSize = new Vector2(Tok.IconS, Tok.IconS),
        SizeFlagsVertical = SizeFlags.ShrinkCenter,
    };

    // The faces of the first selected (residents show theirs; other fighters stay out).
    private void ShowFaces(int selected)
    {
        int shown = 0;
        if (selected > 0 && _host is { IsRunning: true } host && host.Simulation.World is { } world)
        {
            foreach (EntityId entity in _mode!.Selected)
            {
                if (shown >= MaxFaces || !world.Residents.Has(entity))
                {
                    continue;
                }

                while (_faces.Count <= shown)
                {
                    var face = new TextureRect
                    {
                        MouseFilter = MouseFilterEnum.Ignore,
                        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                        TextureFilter = TextureFilterEnum.Nearest,
                        CustomMinimumSize = new Vector2(Tok.IconM - Tok.SpaceS, Tok.IconM - Tok.SpaceS),
                    };
                    _faces.Add(face);
                    _faceRow.AddChild(face);
                }

                _faces[shown].Texture = PortraitAtlas.Of(ResidentFaces.PortraitOf(host.Simulation, entity));
                _faces[shown].Visible = true;
                shown++;
            }
        }

        for (int i = shown; i < _faces.Count; i++)
        {
            _faces[i].Visible = false;
        }

        _faceRow.Visible = shown > 0;
    }

    // The group's health (the sum of hit points against the sum of their maximum) and strength (the best fighting skills).
    private void ShowHealth()
    {
        if (_mode is null || _host is not { IsRunning: true } host || host.Simulation.World is not { } world)
        {
            return;
        }

        long hp = 0;
        long max = 0;
        int strength = 0;
        foreach (EntityId entity in _mode.Selected)
        {
            if (world.Combatants.TryGet(entity, out Combatant fighter))
            {
                hp += Math.Max(0, fighter.Hp);
                max += Combatants.MaxHp(host.Simulation, entity);
            }

            if (world.Residents.TryGet(entity, out Resident resident))
            {
                strength += ResidentFaces.FightOf(resident);
            }
        }

        int percent = max > 0 ? (int)(hp * 100 / max) : 100;
        _health.Set(percent, 100);
        _health.Kind = percent < 35 ? BarKind.Bad : percent < 70 ? BarKind.Warn : BarKind.Good;
        string healthText = percent.ToString(CultureInfo.InvariantCulture) + " %";
        if (_healthText.Text != healthText)
        {
            _healthText.Text = healthText;
        }

        string strengthText = string.Format(CultureInfo.InvariantCulture, Tr("ui.group.strength"), strength);
        if (_strength.Text != strengthText)
        {
            _strength.Text = strengthText;
        }
    }

    // The morale of the squads the selection is in (Core keeps it per squad): the mean, and the word of the weakest squad's state.
    private void ShowMorale()
    {
        if (_mode is null || _host is not { IsRunning: true } host || host.Simulation.World is not { } world)
        {
            return;
        }

        IReadOnlyList<SquadRecord> squads = BattleOrders.SquadsOf(world, _mode.Selected);
        _moraleRow.Visible = squads.Count > 0;
        if (squads.Count == 0)
        {
            return;
        }

        int morale = (int)(squads.Sum(s => (long)s.Morale) / squads.Count);
        SquadRecord weakest = squads.OrderBy(s => s.Morale).First();
        _morale.Set(morale, MoraleDef.Max);
        _morale.Kind = weakest.State switch
        {
            MoraleState.Routing => BarKind.Bad,
            MoraleState.Wavering or MoraleState.Rallying => BarKind.Warn,
            _ => BarKind.Good,
        };
        string word = Tr(BattleOrders.MoraleKey(weakest.State));
        if (_moraleText.Text != word)
        {
            _moraleText.Text = word;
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
        ArgumentNullException.ThrowIfNull(mode);
        return string.Format(CultureInfo.InvariantCulture, mode.Tr("ui.command.bar_selected"), mode.Selected.Count) + " " + Units(mode);
    }

    // "Стражник ×3, Лучник ×2 · отряды 1, 2".
    private static string Units(CommandMode mode)
    {
        var units = new SortedDictionary<string, int>(StringComparer.Ordinal);
        Core.Sim.Simulation? sim = mode.Simulation;
        foreach (EntityId e in mode.Selected)
        {
            if (sim is not null && mode.TryGetMember(e, out SquadMember m))
            {
                string unit = mode.Tr("unit." + sim.Content.Get<UnitDef>(m.Unit).Id + ".name");
                units[unit] = units.GetValueOrDefault(unit) + 1;
            }
        }

        var text = new StringBuilder();
        text.AppendJoin(", ", units.Select(u => string.Create(CultureInfo.InvariantCulture, $"{u.Key} ×{u.Value}")));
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
