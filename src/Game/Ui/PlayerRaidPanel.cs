using System.Globalization;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Siege;
using Core.Sim;
using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The player's own raid (M4 slice C6, FR-WAR-09, FR-WAR-10): the nearest explored faction camp that can be raided, the
/// "march" buttons (<see cref="SetRaidModeCommand"/> with plunder or destroy), and while the raid is out its aim (switch or
/// call off), the party (the hero and its fighters by unit), the camp's garrison, gate and hall, and the plunder's time
/// left. The hero's part (A11, variant 3) is a switch of this panel: "fights" keeps the hero mode, "commands" asks for the
/// hero out of the player's hands (<see cref="HeroCommandsChanged"/>; since 30.10.2026 there is no command mode: the army
/// control frees the camera and the fighters are ordered with clicks as always, <c>CommandMode.RaidCommands</c>). Toasts for the
/// raid's events. Fighters join the party by following the hero (<c>command_follow</c>, up to 12).
/// <para>Wave 1a (ONB-007): the target is the nearest explored camp of a hostile faction only (with a friendly town the player
/// trades and poaches, from the factions window), and the panel shows once the player has a soldier or a raid is out.</para>
/// <para>30.10.2026 (correctness audit item 8, P-127): a march on a settlement that is not hostile, and every destruction,
/// asks first (the relation now and what the raid costs); a refused march (no fighters, …) shows its reason in a toast and
/// in the status line, not only in the button's tooltip. A march with no fighter is refused by Core
/// (<see cref="PlayerRaidRules.NoFighters"/>), so its button stays pressable to tell why.</para>
/// </summary>
public partial class PlayerRaidPanel : PanelContainer
{
    /// <summary>Node name of the panel (one per parent).</summary>
    public const string NodeName = "PlayerRaidPanel";

    private SimulationHost? _host;
    private Label _title = null!;
    private Label _status = null!;
    private Button _plunder = null!;
    private Button _destroy = null!;
    private Button _callOff = null!;
    private Button _heroMode = null!;
    private Simulation? _seen;
    private long _lastFaction;
    private long _lastCombat;
    private int _target;

    /// <summary>Raised when the player switches the hero's part in the raid: true for "commands", false for "fights".</summary>
    public static event Action<bool>? HeroCommandsChanged;

    /// <summary>True while the player chose that the hero commands its raid from afar.</summary>
    public bool HeroCommands { get; private set; }

    /// <summary>The settlement the panel's buttons go for now (0: none).</summary>
    public int Target => _target;

    /// <summary>The status lines as shown (smoke tests read it).</summary>
    public string StatusText => _status.Text;

    /// <summary>The last confirmation asked before a march (null before any); the smoke answers it.</summary>
    public ConfirmationDialog? LastQuestion { get; private set; }

    /// <summary>
    /// Puts the panel under <paramref name="parent"/> (once) and connects it to <paramref name="host"/>; returns the host, so
    /// a HUD can hook it in with one line (<c>_host = PlayerRaidPanel.Attach(this, host)</c>).
    /// </summary>
    public static SimulationHost Attach(Node parent, SimulationHost host)
    {
        ArgumentNullException.ThrowIfNull(parent);
        if (parent.GetNodeOrNull<PlayerRaidPanel>(NodeName) is not { } panel)
        {
            panel = new PlayerRaidPanel { Name = NodeName };
            parent.AddChild(panel);
        }

        panel.Bind(host);
        return host;
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        ThemeTypeVariation = UiTheme.AlertPanel;
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 4);
        AddChild(box);
        _title = new Label { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(380, 0), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _title.AddThemeColorOverride("font_color", UiTheme.Selection);
        box.AddChild(_title);
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 4);
        box.AddChild(row);
        _plunder = Small("ui.player_raid.go_plunder", () => Order(FactionNames.AssaultModes[(int)AssaultMode.Plunder]));
        _destroy = Small("ui.player_raid.go_destroy", () => Order(FactionNames.AssaultModes[(int)AssaultMode.Destroy]));
        _callOff = Small("ui.player_raid.call_off", () => Order(FactionNames.AssaultModes[(int)AssaultMode.None]));
        _heroMode = Small("ui.player_raid.hero_fights", ToggleHero);
        row.AddChild(_plunder);
        row.AddChild(_destroy);
        row.AddChild(_callOff);
        row.AddChild(_heroMode);
        _status = new Label { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.Muted, CustomMinimumSize = new Vector2(380, 0), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        box.AddChild(_status);
    }

    /// <summary>Connects the panel to the simulation it shows.</summary>
    public void Bind(SimulationHost host)
    {
        _host = host;
        _seen = null;
    }

    public override void _Process(double delta) => Refresh();

    /// <summary>Presses a march button (smoke tests): <c>plunder</c>, <c>destroy</c> or <c>none</c>.</summary>
    public void Press(string mode) => Order(mode);

    /// <summary>Updates the target, the buttons, the status and the toasts (every frame; smoke tests call it directly).</summary>
    public void Refresh()
    {
        if (_host is not { IsRunning: true } || _host.Simulation.World is not { } world)
        {
            Visible = false;
            return;
        }

        Simulation sim = _host.Simulation;
        bool raiding = PlayerRaidRules.TryGetParty(world, out PartyRecord party);
        _target = raiding ? party.Target : NearestCamp(sim, world);
        Collect(sim, world);
        // Wave 1a (ONB-007): only a hostile camp is a target, and the panel waits until the player has somebody to march with
        // (the goals panel says what the army is for before that).
        Visible = _target != 0 && (raiding || HasArmy(sim, world));
        if (!Visible || !StrategicSettlements.TryGet(world, _target, out SettlementRecord camp))
        {
            return;
        }

        string faction = Tr("faction." + FactionIds.NameOf(sim.Content, camp.Faction) + ".name");
        _title.Text = Tr("ui.player_raid.title") + ": " + string.Format(CultureInfo.InvariantCulture, Tr("ui.player_raid.target"), faction,
            Tr(StateKey(sim, camp)), DistanceFromHero(sim, world, camp));
        _plunder.Text = Tr("ui.player_raid.go_plunder");
        _destroy.Text = Tr("ui.player_raid.go_destroy");
        _callOff.Text = Tr("ui.player_raid.call_off");
        _plunder.Visible = !raiding || camp.AssaultMode != AssaultMode.Plunder;
        _destroy.Visible = !raiding || camp.AssaultMode != AssaultMode.Destroy;
        _callOff.Visible = raiding;
        _plunder.Disabled = IsShut(sim, AssaultMode.Plunder);
        _destroy.Disabled = IsShut(sim, AssaultMode.Destroy);
        _plunder.TooltipText = Why(sim, AssaultMode.Plunder);
        _destroy.TooltipText = Why(sim, AssaultMode.Destroy);
        _heroMode.Text = Tr(HeroCommands ? "ui.player_raid.hero_commands" : "ui.player_raid.hero_fights");
        // M5 slice C3: a raid on a settlement that is not hostile (a human town) is possible, but costs the relation.
        string hint = FactionRules.IsHostile(sim, FactionIds.Player, camp.Faction) ? Tr("ui.player_raid.hint")
            : Tr("ui.player_raid.hint") + "\n" + Tr("ui.player_raid.friendly");
        if (!raiding && Why(sim, AssaultMode.Plunder) is { Length: > 0 } why && why == Why(sim, AssaultMode.Destroy))
        {
            hint += "\n" + why; // the reason both buttons are shut, not only in their tooltips
        }

        _status.Text = raiding ? PartyLines(sim, world, party, camp) : hint;
    }

    // True when the settlement has at least one soldier (a guard or an archer): before that a march has nobody to go with.
    private static bool HasArmy(Simulation sim, GameWorld world)
    {
        foreach (Core.Residents.Resident resident in world.Residents.Values)
        {
            if (Core.Jobs.WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession)))
            {
                return true;
            }
        }

        return false;
    }

    // The nearest camp (to the hero) whose center the player has explored, that can be raided and whose faction is hostile
    // (wave 1a, ONB-007: a peaceful human town is a partner to trade with and to poach from, not a target); 0 for none.
    private static int NearestCamp(Simulation sim, GameWorld world)
    {
        EntityId hero = world.HeroEntity;
        if (hero == EntityId.None || !sim.Positions.TryGet(hero, out Position at))
        {
            return 0;
        }

        int best = 0;
        long bestDistance = long.MaxValue;
        foreach (SettlementRecord s in world.Factions.Settlements)
        {
            if (s.State == SettlementState.Destroyed || SettlementMaterializer.TemplateOf(sim.Content, s) is null
                || world.Fog.GetState(s.X, s.Y) == Core.Fog.FogState.Unknown || !FactionRules.IsHostile(sim, FactionIds.Player, s.Faction))
            {
                continue;
            }

            long dx = s.X - at.TileX;
            long dy = s.Y - at.TileY;
            if ((dx * dx) + (dy * dy) < bestDistance)
            {
                (best, bestDistance) = (s.Id, (dx * dx) + (dy * dy));
            }
        }

        return best;
    }

    private static string StateKey(Simulation sim, SettlementRecord camp) => camp.State switch
    {
        SettlementState.Destroyed => "ui.player_raid.state.destroyed",
        _ when camp.StateUntilTick != FactionTable.Never && sim.Tick < camp.StateUntilTick => "ui.player_raid.state.plundered",
        SettlementState.Active => "ui.player_raid.state.active",
        _ => "ui.player_raid.state.strategic",
    };

    private static int DistanceFromHero(Simulation sim, GameWorld world, SettlementRecord camp)
    {
        if (world.HeroEntity == EntityId.None || !sim.Positions.TryGet(world.HeroEntity, out Position at))
        {
            return 0;
        }

        long dx = camp.X - at.TileX;
        long dy = camp.Y - at.TileY;
        return (int)RaidParty.ISqrt((dx * dx) + (dy * dy));
    }

    // The party, the camp's defence and the plunder's time left.
    private string PartyLines(Simulation sim, GameWorld world, PartyRecord party, SettlementRecord camp)
    {
        var lines = new List<string>
        {
            Tr(party.State == PartyState.Engaged ? "ui.player_raid.engaged" : "ui.player_raid.marching")
                + " — " + Tr("ui.player_raid.mode." + FactionNames.AssaultModes[(int)camp.AssaultMode]),
        };
        var units = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (EntityId member in PlayerRaidRules.Members(world))
        {
            if (member != world.HeroEntity && world.Combatants.TryGet(member, out Combatant c))
            {
                string name = Tr("unit." + sim.Content.Get(c.Unit).Id + ".name");
                units[name] = units.GetValueOrDefault(name) + 1;
            }
        }

        string fighters = units.Count == 0 ? "—" : string.Join(", ", units.Select(u => string.Create(CultureInfo.InvariantCulture, $"{u.Key} ×{u.Value}")));
        lines.Add(string.Format(CultureInfo.InvariantCulture, Tr("ui.player_raid.party"), units.Values.Sum(), fighters));
        if (camp.State == SettlementState.Active)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, Tr("ui.player_raid.garrison"), SettlementMaterializer.GarrisonOf(sim, world, camp).Count));
            foreach (EntityId building in SettlementMaterializer.BuildingsOf(world, camp.Id))
            {
                if (world.Durabilities.TryGet(building, out Durability d))
                {
                    string id = sim.Content.Get(world.Buildings.Get(building).Def).Id;
                    lines.Add(string.Format(CultureInfo.InvariantCulture, Tr("ui.player_raid.durability"), Tr("building." + id + ".name"), d.Hp,
                        Fortifications.MaxHp(sim, building)));
                }
            }
        }

        if (camp.PlunderEndTick != FactionTable.Never)
        {
            long ticksPerHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
            long minutes = Math.Max(0, camp.PlunderEndTick - sim.Tick) * 60 / ticksPerHour;
            lines.Add(string.Format(CultureInfo.InvariantCulture, Tr("ui.player_raid.plunder_left"),
                string.Create(CultureInfo.InvariantCulture, $"{minutes / 60}:{minutes % 60:D2}")));
        }

        return string.Join('\n', lines);
    }

    private string Why(Simulation sim, AssaultMode mode) =>
        PlayerRaidRules.WhyNot(sim, _target, mode) is { } why ? Tr("ui.player_raid.refused." + why) : string.Empty;

    // A shut button; a march without fighters stays pressable, Core refuses it and the toast says why.
    private bool IsShut(Simulation sim, AssaultMode mode) =>
        PlayerRaidRules.WhyNot(sim, _target, mode) is { } why && why != PlayerRaidRules.NoFighters;

    private void Order(string mode)
    {
        if (_host is not { IsRunning: true } host || _target == 0 || host.Simulation.World is not { } world
            || !StrategicSettlements.TryGet(world, _target, out SettlementRecord camp))
        {
            return;
        }

        int target = _target;
        if (Question(host.Simulation, world, camp, mode) is { } question)
        {
            LastQuestion = UiKit.AskText(this, question, () => host.Send(new SetRaidModeCommand(target, mode)));
            return;
        }

        host.Send(new SetRaidModeCommand(target, mode));
    }

    // What to ask before a march (P-127): a settlement that is not hostile (its relation and the cost), any destruction;
    // null for the rest (calling off, a plunder of a hostile camp, the same aim again, a march Core will refuse).
    private string? Question(Simulation sim, GameWorld world, SettlementRecord camp, string mode)
    {
        bool destroy = mode == FactionNames.AssaultModes[(int)AssaultMode.Destroy];
        bool plunder = mode == FactionNames.AssaultModes[(int)AssaultMode.Plunder];
        if ((!destroy && !plunder) || PlayerRaidRules.WhyNot(sim, camp.Id, destroy ? AssaultMode.Destroy : AssaultMode.Plunder) is not null)
        {
            return null;
        }

        string name = Tr("faction." + FactionIds.NameOf(sim.Content, camp.Faction) + ".name");
        int cost = RelationCost(sim, destroy ? sim.Content.Factions.DestroyReason : sim.Content.Factions.PlunderReason);
        string costText = cost.ToString("+0;−0;0", CultureInfo.InvariantCulture);
        if (!FactionRules.IsHostile(sim, FactionIds.Player, camp.Faction))
        {
            int relation = RelationRules.Get(sim, FactionIds.Player, camp.Faction);
            return string.Format(CultureInfo.InvariantCulture, Tr(destroy ? "ui.player_raid.confirm.friendly_destroy" : "ui.player_raid.confirm.friendly_plunder"),
                name, relation.ToString("+0;−0;0", CultureInfo.InvariantCulture), costText);
        }

        bool sameAim = PlayerRaidRules.TryGetParty(world, out PartyRecord party) && party.Target == camp.Id && camp.AssaultMode == AssaultMode.Destroy;
        return destroy && !sameAim ? string.Format(CultureInfo.InvariantCulture, Tr("ui.player_raid.confirm.destroy"), name, costText) : null;
    }

    private static int RelationCost(Simulation sim, string reason)
    {
        foreach (RelationModifierDef def in sim.Content.RelationModifiers)
        {
            if (def.Id == reason)
            {
                return def.Delta;
            }
        }

        return 0;
    }

    private void ToggleHero()
    {
        HeroCommands = !HeroCommands;
        HeroCommandsChanged?.Invoke(HeroCommands);
    }

    // Toasts for the raid's own faction events and for the refusals of its command.
    private void Collect(Simulation sim, GameWorld world)
    {
        if (!ReferenceEquals(sim, _seen))
        {
            _seen = sim;
            _lastFaction = world.LastFactionEventSequence;
            _lastCombat = world.LastCombatEventSequence;
            return;
        }

        foreach (CombatEvent e in world.CombatEvents)
        {
            if (e.Sequence > _lastCombat && e.Kind == CombatEventKind.CommandRejected && e.Name == SetRaidModeCommand.KindName)
            {
                _host?.ShowToast(Tr("ui.player_raid.refused." + e.Reason));
            }
        }

        _lastCombat = world.LastCombatEventSequence;

        foreach (FactionEvent e in world.FactionEvents)
        {
            if (e.Sequence <= _lastFaction)
            {
                continue;
            }

            // Wave 1a: the director heralds the march and writes its outcome; no second toast then.
            if ((e.Kind == FactionEventKind.PlayerRaidStarted && Cinema.MomentDirector.Covers(Cinema.MomentKind.PlayerRaidStarted))
                || (e.Kind == FactionEventKind.PlayerRaidEnded && Cinema.MomentDirector.Covers(Cinema.MomentKind.PlayerRaidEnded)))
            {
                continue;
            }

            string faction = Tr("faction." + FactionIds.NameOf(sim.Content, e.Faction) + ".name");
            string? text = e.Kind switch
            {
                FactionEventKind.PlayerRaidStarted => string.Format(CultureInfo.InvariantCulture, Tr("event.faction.player_raid_started"), faction,
                    Tr("ui.player_raid.mode." + e.Reason), e.Total),
                FactionEventKind.PlunderStarted => string.Format(CultureInfo.InvariantCulture, Tr("event.faction.plunder_started"), faction),
                FactionEventKind.PlayerRaidEnded => Tr("event.faction.player_raid_ended." + e.Reason),
                FactionEventKind.SettlementPlundered => string.Format(CultureInfo.InvariantCulture, Tr("event.faction.settlement_plundered"), faction),
                FactionEventKind.SettlementDestroyed => string.Format(CultureInfo.InvariantCulture, Tr("event.faction.settlement_destroyed"), faction),
                _ => null,
            };
            if (text is not null)
            {
                _host?.ShowToast(text);
            }
        }

        _lastFaction = world.LastFactionEventSequence;
    }

    private Button Small(string key, Action onPressed)
    {
        var button = new Button { Text = Tr(key), FocusMode = FocusModeEnum.None };
        button.AddThemeFontSizeOverride("font_size", UiTheme.FontSmall);
        button.Pressed += onPressed;
        return button;
    }
}
