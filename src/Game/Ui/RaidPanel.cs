using System.Globalization;
using Core.Combat;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Cinema;
using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The raid part of the HUD (M4 slice C3, FR-WAR-16, FR-NPC-10): under the date an alarm indicator and the bell button
/// (<see cref="SetAlarmCommand"/>), and while a raid is announced the arrow of its direction with the time left; the
/// raid's warning, arrival and end and the alarm's changes become toasts. It is a HUD block in the HUD's alert column
/// (no fixed coordinates); while the alarm is on the block turns red. Faction and combat events are read by
/// <c>Sequence</c> like <see cref="ResidentMessages"/>, so a loaded game does not repeat old ones.
/// </summary>
/// <remarks>
/// Wave 2b (03_plan §2.C, §2.D п. 3; CTRL-019, ONB-014): the announced raid's line is followed by its composition and habit as the
/// messenger counted them; with the habit «weak wall» the sentinel names the stretch it looks at in the last
/// <see cref="CinemaFile.SentinelHours"/> (a hint, the marker on the wall is the army overlay's); next to the bell the militia
/// button — shown only while a raid is announced, the alarm is on or a militia stands — asks with the price of
/// <see cref="AlarmRules.QuoteMilitia"/> before the call, dismisses at once, and a line tells who stands at the posts until when.
/// Iteration 2 (Б17, 03_combat_design §8.3): «Замысел врага» — while a raid is announced and while it is on the map, a line tells what
/// it is up to as the player can see it (<see cref="EnemyIntent"/>): the camp's character, the ram it brings, then the roles of its
/// fighters shown on the map (ladders carried to a wall, the ram to the gate, climbers, the cover, the reserve, a withdrawal).
/// </remarks>
public partial class RaidPanel : PanelContainer
{
    /// <summary>Key of the militia button.</summary>
    public const string MilitiaKey = "ui.raid.militia";

    /// <summary>Key of the bell button.</summary>
    public const string BellKey = "ui.raid.bell";

    /// <summary>Key of the alarm indicator.</summary>
    public const string AlarmKey = "ui.raid.alarm";

    /// <summary>Key of "raid from the {0} in {1}" (direction, game hours:minutes).</summary>
    public const string IncomingKey = "ui.raid.incoming";

    /// <summary>Key of the banner's head "raid from the {0}" (direction; UI v2 wave 8, the time stands apart).</summary>
    public const string IncomingHeadKey = "ui.raid.incoming_head";

    /// <summary>Key of the banner's countdown "in {0}" (game hours:minutes).</summary>
    public const string CountdownKey = "ui.raid.countdown";

    private static readonly string[] _arrows = ["↑", "↗", "→", "↘", "↓", "↙", "←", "↖"];

    private static readonly string[] _directionKeys =
    [
        "direction.north", "direction.north_east", "direction.east", "direction.south_east",
        "direction.south", "direction.south_west", "direction.west", "direction.north_west",
    ];

    private SimulationHost? _host;
    private Label _alarm = null!;
    private Label _incoming = null!;
    private Label _countdown = null!;
    private Label _force = null!;
    private Label _intent = null!;
    private Label _sentinel = null!;
    private Label _militiaLine = null!;
    private Button _bell = null!;
    private Button _militia = null!;
    private Control _banner = null!;
    private Button _look = null!;
    private int _lookTile = -1;
    private ConfirmationDialog? _question;
    private Simulation? _seen;
    private long _lastFaction;
    private long _lastCombat;
    private long _intentTick = -1;
    private string? _intentText;
    private double _blink;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        ThemeTypeVariation = UiTheme.AlertPanel;
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.SnugColumn };
        AddChild(box);

        // UI v2 wave 3 (FINAL-SPEC §5.3 «Набег (срочное)»): while a raid is announced the block opens with the urgent banner — the raid's
        // icon, where from and in how long, what comes and «Взглянуть», which shows the camera where it enters.
        var banner = new HBoxContainer { Name = "Banner", MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        banner.AddChild(new TextureRect
        {
            Texture = IconTextures.Of("layer_raid"),
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            CustomMinimumSize = new Vector2(Tok.IconM, Tok.IconM),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        });
        var words = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        banner.AddChild(words);

        // UI v2 wave 8: the time left stands apart in the accent size and the bad colour (FINAL-SPEC §5.3 «через 2:56»).
        _countdown = new Label { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.CountdownText, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        banner.AddChild(_countdown);
        _look = new Button { Text = "ui.raid.look", FocusMode = FocusModeEnum.None, ThemeTypeVariation = UiTheme.CompactButton, SizeFlagsVertical = SizeFlags.ShrinkCenter, TooltipText = "ui.raid.look_tip" };
        _look.Pressed += () =>
        {
            if (_lookTile >= 0 && _host?.Simulation.World is { } map)
            {
                LookRequested?.Invoke(_lookTile % map.Size, _lookTile / map.Size);
            }
        };
        banner.AddChild(_look);
        _banner = banner;
        box.AddChild(banner);
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddChild(row);
        _bell = new Button { Text = Tr(BellKey), FocusMode = FocusModeEnum.None, TooltipText = "ui.raid.bell_tooltip" };
        _bell.Pressed += OnBell;
        row.AddChild(_bell);
        _militia = new Button { Text = Tr(MilitiaKey), FocusMode = FocusModeEnum.None, TooltipText = "ui.raid.militia_tooltip", Visible = false };
        _militia.Pressed += PressMilitia;
        row.AddChild(_militia);
        row.AddChild(new Battle.RaidBattleButton { HostSource = () => _host }); // iteration 2 (Б22): «К обороне» in the threat
        _alarm = new Label { Visible = false, MouseFilter = MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center, ThemeTypeVariation = UiTheme.AlarmText };
        row.AddChild(_alarm);
        _incoming = new Label { Visible = false, MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.Strong };
        words.AddChild(_incoming);
        _force = SmallLine(words, UiTheme.WarnText);
        _force.CustomMinimumSize = Vector2.Zero;
        _intent = SmallLine(box, UiTheme.WarnText);
        _sentinel = SmallLine(box, UiTheme.WarnText);
        _militiaLine = SmallLine(box, UiTheme.Small);
    }

    // A wrapped line of small text (the caption size of its variation) under the raid's line, at most the HUD column's width.
    private static Label SmallLine(Container box, string variation)
    {
        var label = new Label
        {
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(Hud.SatelliteWidth - (2 * Tok.SpaceL), 0),
            ThemeTypeVariation = variation,
        };
        box.AddChild(label);
        return label;
    }

    /// <summary>«Взглянуть» on the urgent banner: the tile the announced raid enters at (the owner moves the camera there).</summary>
    public event Action<int, int>? LookRequested;

    /// <summary>Connects the panel to the simulation it shows.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        _seen = null;
    }

    /// <summary>The text of the announced raid's line with its countdown, or empty without one (smoke tests read it).</summary>
    public string IncomingText => _incoming.Visible ? _incoming.Text + " " + _countdown.Text : string.Empty;

    /// <summary>True while the alarm indicator shows.</summary>
    public bool AlarmShown => _alarm.Visible;

    /// <summary>The militia button (smoke tests press it).</summary>
    public Button MilitiaButton => _militia;

    /// <summary>The bell button (the click gauge of step 2 presses it as the player does).</summary>
    public Button BellButton => _bell;

    /// <summary>The announced raid's composition and habit as shown, or empty (smoke tests read it).</summary>
    public string ForceText => _force.Visible ? _force.Text : string.Empty;

    /// <summary>The «Замысел врага» line as shown, or empty (smoke tests and the review shots read it).</summary>
    public string IntentText => _intent.Visible ? _intent.Text : string.Empty;

    /// <summary>The sentinel's hint as shown, or empty.</summary>
    public string SentinelText => _sentinel.Visible ? _sentinel.Text : string.Empty;

    /// <summary>The militia's line as shown, or empty.</summary>
    public string MilitiaText => _militiaLine.Visible ? _militiaLine.Text : string.Empty;

    /// <summary>The open question before a militia call (its text has the price), or null.</summary>
    public ConfirmationDialog? MilitiaQuestion => _question is not null && IsInstanceValid(_question) ? _question : null;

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
            _alarm.Modulate = Colors.White with { A = (_blink % 1.0) < 0.6 ? 1f : 0.45f };
        }

        PartyRecord? next = Announced(sim, world);
        _incoming.Visible = next is not null;
        _banner.Visible = next is not null;
        _lookTile = next?.EntryTile ?? -1;

        // The banner stands 400 wide; the bell alone keeps to its size.
        CustomMinimumSize = new Vector2(next is null ? 0 : Hud.SatelliteWidth, 0);
        if (next is not null)
        {
            CompassDirection direction = RaidParty.DirectionFromCenter(sim, world, next.EntryTile);
            long ticks = Math.Max(0, next.ArriveTick - sim.Tick);
            long ticksPerHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
            long minutes = ticks * 60 / ticksPerHour;
            string left = string.Create(CultureInfo.InvariantCulture, $"{minutes / 60}:{minutes % 60:D2}");
            _incoming.Text = _arrows[(int)direction] + " " + string.Format(CultureInfo.InvariantCulture, Tr(IncomingHeadKey), Tr(_directionKeys[(int)direction]));
            _countdown.Text = string.Format(CultureInfo.InvariantCulture, Tr(CountdownKey), left);
        }

        SetLine(_force, next is null ? null : ForceOf(sim, next));
        if (sim.Tick != _intentTick)
        {
            // Once a tick: the roles change with the commander's looks, not every frame.
            _intentTick = sim.Tick;
            _intentText = (next ?? OnTheMap(world)) is { } party ? IntentOf(sim, party) : null;
        }

        SetLine(_intent, _intentText);
        SetLine(_sentinel, SentinelOf(sim));
        RefreshMilitia(sim, world, next is not null);
        Collect(sim, world);
    }

    /// <summary>
    /// Presses the militia button: with a militia at the posts it is dismissed at once (no price to ask); otherwise the question
    /// with the price opens (smoke tests read <see cref="MilitiaQuestion"/> and confirm it).
    /// </summary>
    public void PressMilitia()
    {
        if (_host is not { IsRunning: true } || _host.Simulation.World is not { } world)
        {
            return;
        }

        if (world.Combat.Militia is not null)
        {
            _host.Send(new CallMilitiaCommand(false));
            return;
        }

        MilitiaQuote quote = AlarmRules.QuoteMilitia(_host.Simulation);
        if (quote.Refusal is not null)
        {
            _host.ShowToast(Tr("ui.raid.militia_too_few"));
            return;
        }

        if (MilitiaQuestion is { } open)
        {
            open.QueueFree();
        }

        _question = UiKit.AskText(this, PriceText(_host.Simulation, quote, k => Tr(k)), () => _host?.Send(new CallMilitiaCommand(true)));
    }

    /// <summary>
    /// The question before a militia call with its price (wave 2b, 03_plan §D п. 3: «−N работников на время, ≈X часов, риск
    /// гибели»): how many leave their work, out of how many, about how many hours until they are back, that they are weaker than
    /// the guards and leave wounded at the given health, and what comes against them.
    /// </summary>
    public static string PriceText(Simulation sim, MilitiaQuote quote, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        long perHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
        long hours = Math.Max(1, (quote.ReturnTicks + perHour - 1) / perHour);
        string text = string.Format(CultureInfo.InvariantCulture, tr("ui.raid.militia_question"), quote.Count, quote.Residents, quote.Cap, hours,
            quote.WithdrawHpPermille / 10);
        if (quote.Raiders > 0)
        {
            text += string.Format(CultureInfo.InvariantCulture, tr("ui.raid.militia_question_raid"), quote.Raiders);
        }

        return text;
    }

    // The militia button and line: shown while a raid is announced, the alarm is on or a militia stands.
    private void RefreshMilitia(Simulation sim, GameWorld world, bool announced)
    {
        MilitiaState? militia = world.Combat.Militia;
        _militia.Visible = militia is not null || announced || world.Combat.Alarm.On;
        if (!_militia.Visible)
        {
            SetLine(_militiaLine, null);
            return;
        }

        if (militia is null)
        {
            _militia.Text = Tr(MilitiaKey);
            _militia.TooltipText = AlarmRules.QuoteMilitia(sim).Refusal is null ? "ui.raid.militia_tooltip" : "ui.raid.militia_too_few";
            SetLine(_militiaLine, null);
            return;
        }

        _militia.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.raid.militia_dismiss"), militia.Members.Count);
        _militia.TooltipText = "ui.raid.militia_dismiss_tooltip";
        Core.Sim.CalendarDate until = sim.Calendar.At(militia.UntilTick);
        SetLine(_militiaLine, string.Format(CultureInfo.InvariantCulture, Tr("ui.raid.militia_line"), militia.Members.Count, militia.Called,
            string.Create(CultureInfo.InvariantCulture, $"{until.Hour:D2}:{until.Minute:D2}")));
    }

    // «4 × Орк-воин, 2 × Орк-лучник · идут на ворота»: the composition and the habit of the announced raid.
    private string ForceOf(Simulation sim, PartyRecord party)
    {
        string force = string.Join(", ", party.Composition.Select(c => string.Create(CultureInfo.InvariantCulture,
            $"{c.Count} × {Tr("unit." + sim.Content.Get(c.Unit).Id + ".name")}")));
        string habit = RaidHabits.NameOf(party.Habit);
        string how = habit is "direct" or "weak_wall" ? "  ·  " + Tr("ui.raid.habit." + habit) : string.Empty;
        return string.Format(CultureInfo.InvariantCulture, Tr("ui.raid.force"), force) + how;
    }

    // «Замысел врага: вождь хитрый — ищет слабое место · лестницы ×2 несут к северной стене · прикрывают стрелки: 2», or null.
    private string? IntentOf(Simulation sim, PartyRecord party)
    {
        EnemyIntent.Line line = EnemyIntent.Of(sim, party);
        var parts = new List<string>(line.Parts.Count + 1);
        string characterKey = "ui.raid.intent.character." + line.Character;
        string character = Tr(characterKey);
        if (character != characterKey)
        {
            parts.Add(character);
        }

        foreach (EnemyIntent.Part part in line.Parts)
        {
            parts.Add(part.What switch
            {
                EnemyIntent.Kind.RamComing => string.Format(CultureInfo.InvariantCulture, Tr("ui.raid.intent.ram_coming"), part.Count),
                EnemyIntent.Kind.Ram => string.Format(CultureInfo.InvariantCulture, Tr("ui.raid.intent.ram"), part.Count),
                EnemyIntent.Kind.Gate => string.Format(CultureInfo.InvariantCulture, Tr("ui.raid.intent.gate"), part.Count),
                EnemyIntent.Kind.Ladders => string.Format(CultureInfo.InvariantCulture, Tr("ui.raid.intent.ladders"), part.Count,
                    Tr(Cinema.MomentText.RoadKey(part.Direction))),
                EnemyIntent.Kind.Breach => string.Format(CultureInfo.InvariantCulture, Tr("ui.raid.intent.breach"), part.Count),
                EnemyIntent.Kind.Climbers => string.Format(CultureInfo.InvariantCulture, Tr("ui.raid.intent.climbers"), part.Count),
                EnemyIntent.Kind.Cover => string.Format(CultureInfo.InvariantCulture, Tr("ui.raid.intent.cover"), part.Count),
                EnemyIntent.Kind.Reserve => string.Format(CultureInfo.InvariantCulture, Tr("ui.raid.intent.reserve"), part.Count),
                EnemyIntent.Kind.Center => string.Format(CultureInfo.InvariantCulture, Tr("ui.raid.intent.center"), part.Count),
                _ => Tr("ui.raid.intent.retreat"),
            });
        }

        return parts.Count == 0 ? null : string.Format(CultureInfo.InvariantCulture, Tr("ui.raid.intent"), string.Join("  ·  ", parts));
    }

    // The first raid on the player's town that is on the map (fighting or withdrawing), or null.
    private static PartyRecord? OnTheMap(GameWorld world)
    {
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target == Core.Buildings.Building.PlayerSettlement && party.Kind != PartyKind.Player
                && party.State is PartyState.Engaged or PartyState.Retreating)
            {
                return party;
            }
        }

        return null;
    }

    // The sentinel's words in the last hours before a «weak wall» raid arrives, or null.
    private string? SentinelOf(Simulation sim) =>
        SentinelSpot(sim) is { } spot
            ? string.Format(CultureInfo.InvariantCulture, Tr("ui.raid.sentinel"), Tr(Cinema.MomentText.RoadKey(spot.Direction)))
            : null;

    /// <summary>
    /// The stretch the sentinel names (wave 2b): the weak spot of an announced «weak wall» raid in the last
    /// <see cref="CinemaFile.SentinelHours"/> before it arrives; null otherwise or without the cinema data. The army overlay marks it.
    /// </summary>
    public static RaidWeakSpot? SentinelSpot(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (Cinema.CinemaConfig.Shared is not { } data || RaidForecast.WeakSpotOf(sim) is not { } spot)
        {
            return null;
        }

        long perHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
        return spot.ArriveTick - sim.Tick <= data.SentinelHours * perHour ? spot : null;
    }

    private static void SetLine(Label label, string? text)
    {
        label.Visible = text is not null;
        if (text is not null && label.Text != text)
        {
            label.Text = text;
        }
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

    // The faction events whose moment the director shows itself.
    private static bool Covered(FactionEventKind kind) => kind switch
    {
        FactionEventKind.RaidWarning or FactionEventKind.RetaliationWarning => Cinema.MomentDirector.Covers(Cinema.MomentKind.RaidWarning),
        FactionEventKind.RaidArrived => Cinema.MomentDirector.Covers(Cinema.MomentKind.RaidArrived),
        FactionEventKind.RaidRetreated => Cinema.MomentDirector.Covers(Cinema.MomentKind.RaidRetreated),
        FactionEventKind.RaidDefeated => Cinema.MomentDirector.Covers(Cinema.MomentKind.RaidDefeated),
        _ => false,
    };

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

            // Wave 1a: what the director tells (the messenger's letter, the horde, the victory) is not toasted a second time.
            if (Covered(e.Kind))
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
            if (e.Sequence > _lastCombat && e.Kind == CombatEventKind.AlarmChanged && !(e.Name == "on" && e.Reason == "raid")
                && !(e.Name == "on" && Cinema.MomentDirector.Covers(Cinema.MomentKind.AlarmOn)))
            {
                _host?.ShowToast(e.Name == "on" ? "event.combat.alarm_on" : "event.combat.alarm_off");
            }

            // Wave 2b: the militia's call and dismissal, unless the herald tells them.
            if (e.Sequence > _lastCombat && e.Kind == CombatEventKind.MilitiaChanged && e.Name is "on" or "off"
                && !Cinema.MomentDirector.Covers(e.Name == "on" ? Cinema.MomentKind.MilitiaCalled : Cinema.MomentKind.MilitiaDismissed))
            {
                _host?.ShowToast(e.Name == "on"
                    ? string.Format(CultureInfo.InvariantCulture, Tr("event.combat.militia_on"), e.X)
                    : string.Format(CultureInfo.InvariantCulture, Tr("event.combat.militia_off"), e.X, e.Y));
            }
        }

        _lastFaction = world.LastFactionEventSequence;
        _lastCombat = world.LastCombatEventSequence;
    }
}
