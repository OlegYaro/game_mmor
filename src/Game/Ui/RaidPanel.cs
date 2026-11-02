using System.Globalization;
using Core.Combat;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The raid part of the HUD (M4 slice C3, FR-WAR-16, FR-NPC-10): under the date an alarm indicator and the bell button
/// (<see cref="SetAlarmCommand"/>), and while a raid is announced the arrow of its direction with the time left; the
/// raid's warning, arrival and end and the alarm's changes become toasts. It is a HUD block in the HUD's alert column
/// (no fixed coordinates); while the alarm is on the block turns red. Faction and combat events are read by
/// <c>Sequence</c> like <see cref="ResidentMessages"/>, so a loaded game does not repeat old ones.
/// </summary>
public partial class RaidPanel : PanelContainer
{
    /// <summary>Key of the bell button.</summary>
    public const string BellKey = "ui.raid.bell";

    /// <summary>Key of the alarm indicator.</summary>
    public const string AlarmKey = "ui.raid.alarm";

    /// <summary>Key of "raid from the {0} in {1}" (direction, game hours:minutes).</summary>
    public const string IncomingKey = "ui.raid.incoming";

    private static readonly string[] _arrows = ["↑", "↗", "→", "↘", "↓", "↙", "←", "↖"];

    private static readonly string[] _directionKeys =
    [
        "direction.north", "direction.north_east", "direction.east", "direction.south_east",
        "direction.south", "direction.south_west", "direction.west", "direction.north_west",
    ];

    private SimulationHost? _host;
    private Label _alarm = null!;
    private Label _incoming = null!;
    private Button _bell = null!;
    private Simulation? _seen;
    private long _lastFaction;
    private long _lastCombat;
    private double _blink;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        ThemeTypeVariation = UiTheme.AlertPanel;
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 4);
        AddChild(box);
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddChild(row);
        _bell = new Button { Text = Tr(BellKey), FocusMode = FocusModeEnum.None, TooltipText = "ui.raid.bell_tooltip" };
        _bell.Pressed += OnBell;
        row.AddChild(_bell);
        _alarm = new Label { Visible = false, MouseFilter = MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
        _alarm.AddThemeColorOverride("font_color", Colors.White);
        _alarm.AddThemeFontSizeOverride("font_size", UiTheme.FontTitle);
        row.AddChild(_alarm);
        _incoming = new Label { Visible = false, MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.WarnText };
        _incoming.AddThemeFontSizeOverride("font_size", UiTheme.FontNormal);
        box.AddChild(_incoming);
    }

    /// <summary>Connects the panel to the simulation it shows.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        _seen = null;
    }

    /// <summary>The text of the announced raid's line, or empty without one (smoke tests read it).</summary>
    public string IncomingText => _incoming.Visible ? _incoming.Text : string.Empty;

    /// <summary>True while the alarm indicator shows.</summary>
    public bool AlarmShown => _alarm.Visible;

    public override void _Process(double delta) => Refresh(delta);

    /// <summary>Presses the bell (smoke tests): the alarm goes on, or off when it is on.</summary>
    public void RingBell() => OnBell();

    /// <summary>Updates the indicator, the announced raid and the toasts (every frame; smoke tests call it directly).</summary>
    public void Refresh(double delta)
    {
        if (_host is not { IsRunning: true } || _host.Simulation.World is not { } world)
        {
            Visible = false;
            return;
        }

        Visible = true;
        Simulation sim = _host.Simulation;
        _bell.Text = Tr(BellKey);
        bool on = world.Combat.Alarm.On;
        _blink += delta;
        _alarm.Visible = on;
        string variation = on ? UiTheme.AlarmPanel : UiTheme.AlertPanel;
        if (ThemeTypeVariation != variation)
        {
            ThemeTypeVariation = variation;
        }

        if (on)
        {
            _alarm.Text = Tr(AlarmKey);
            _alarm.Modulate = new Color(1, 1, 1, (_blink % 1.0) < 0.6 ? 1f : 0.45f);
        }

        PartyRecord? next = Announced(sim, world);
        _incoming.Visible = next is not null;
        if (next is not null)
        {
            CompassDirection direction = RaidParty.DirectionFromCenter(sim, world, next.EntryTile);
            long ticks = Math.Max(0, next.ArriveTick - sim.Tick);
            long ticksPerHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
            long minutes = ticks * 60 / ticksPerHour;
            string left = string.Create(CultureInfo.InvariantCulture, $"{minutes / 60}:{minutes % 60:D2}");
            _incoming.Text = _arrows[(int)direction] + " " + string.Format(CultureInfo.InvariantCulture, Tr(IncomingKey), Tr(_directionKeys[(int)direction]), left);
        }

        Collect(sim, world);
    }

    /// <summary>The arrow of a direction (north is up on the map's rows; the view is isometric, so the arrow names the map side).</summary>
    public static string ArrowOf(CompassDirection direction) => _arrows[(int)direction];

    // The first announced party against the player that has not arrived yet, or null.
    private static PartyRecord? Announced(Simulation sim, GameWorld world)
    {
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target == Core.Buildings.Building.PlayerSettlement && party.State is PartyState.Gathering or PartyState.Marching
                && sim.Tick >= party.WarnTick)
            {
                return party;
            }
        }

        return null;
    }

    private void OnBell()
    {
        if (_host is { IsRunning: true } && _host.Simulation.World is { } world)
        {
            _host.Send(new SetAlarmCommand(!world.Combat.Alarm.On));
        }
    }

    // Toasts for the new faction and combat events of the raid.
    private void Collect(Simulation sim, GameWorld world)
    {
        if (!ReferenceEquals(sim, _seen))
        {
            _seen = sim;
            _lastFaction = world.LastFactionEventSequence;
            _lastCombat = world.LastCombatEventSequence;
            return;
        }

        foreach (FactionEvent e in world.FactionEvents)
        {
            if (e.Sequence <= _lastFaction)
            {
                continue;
            }

            string faction = Tr("faction." + FactionIds.NameOf(sim.Content, e.Faction) + ".name");
            string? text = e.Kind switch
            {
                FactionEventKind.RaidWarning => _arrows[(int)e.Direction] + " "
                    + string.Format(CultureInfo.InvariantCulture, Tr("event.faction.raid_warning"), faction, Tr(_directionKeys[(int)e.Direction])),
                FactionEventKind.RetaliationWarning => _arrows[(int)e.Direction] + " "
                    + string.Format(CultureInfo.InvariantCulture, Tr("event.faction.retaliation_warning"), faction, Tr(_directionKeys[(int)e.Direction])),
                FactionEventKind.RaidArrived => string.Format(CultureInfo.InvariantCulture, Tr("event.faction.raid_arrived"), faction),
                FactionEventKind.RaidRetreated => string.Format(CultureInfo.InvariantCulture, Tr("event.faction.raid_retreated"), faction, e.Total),
                FactionEventKind.RaidDefeated => string.Format(CultureInfo.InvariantCulture, Tr("event.faction.raid_defeated"), faction),
                _ => null,
            };
            if (text is not null)
            {
                _host?.ShowToast(text);
            }
        }

        foreach (CombatEvent e in world.CombatEvents)
        {
            // A raid's alarm comes with its warning, which is the toast that matters.
            if (e.Sequence > _lastCombat && e.Kind == CombatEventKind.AlarmChanged && !(e.Name == "on" && e.Reason == "raid"))
            {
                _host?.ShowToast(e.Name == "on" ? "event.combat.alarm_on" : "event.combat.alarm_off");
            }
        }

        _lastFaction = world.LastFactionEventSequence;
        _lastCombat = world.LastCombatEventSequence;
    }
}
