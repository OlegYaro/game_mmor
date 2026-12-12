using System.Globalization;
using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Game.Sim;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;
using GestureRules = Game.Battle.GestureRules;

namespace Game.Gameplay;

/// <summary>An order marker for the command overlay (<see cref="CommandMode.CollectGhosts"/>): a line from a fighter to its goal.</summary>
/// <param name="From">The fighter's body, in world pixels.</param>
/// <param name="To">The goal, in world pixels (equals <paramref name="From"/> for a hold).</param>
/// <param name="Kind">What the order is.</param>
/// <param name="Pending">True for an order still waiting in the command queue (given while the game is paused).</param>
/// <param name="Selected">True when the fighter is selected.</param>
public readonly record struct OrderGhost(Vector2 From, Vector2 To, CombatOrderKind Kind, bool Pending, bool Selected);

/// <summary>
/// The army control of the world input (FR-WAR-02, FR-WAR-14, FR-UI-11; <c>docs/research/command-mode.md</c>, ADR 0014). Since
/// 30.10.2026 there is no command mode (variant B of <c>docs/research/command-ux.md</c>, the owner: «выбираешь человека и
/// тыкаешь, куда идти»). Since step 2 wave 2.7 (P-257, ADR 0041, UX-01) one grammar of the mouse: the left button selects, the
/// right button does; the chief is a banner the player selects like a squad. W, A, S and D walk the chief outside the battle mode while
/// he is in the player's hands and pan the camera otherwise (<see cref="PlayerInput"/>, the owner's rule of 12.12.2026, P-348).
/// <list type="bullet">
/// <item>Left click on a fighter selects it (a squad member brings its whole squad, Alt only it, Shift adds it or takes it out,
/// Ctrl or Cmd adds or takes out its whole squad); a box selects several (Shift, Ctrl, Cmd add); a double click every fighter
/// of the same unit on screen. A left click on the chief selects him (<see cref="ChiefSelected"/>; the fighters are let go —
/// the chief and the fighters are never selected together).</item>
/// <item>Left click on the ground only selects or lets go: it drops the selection (held back until the release, so a press can
/// still become a box) and goes on to the resident picker (<see cref="GroundClick"/>); it never walks anybody.</item>
/// <item>Right click with fighters selected orders them by what lies under the cursor (<see cref="CommandSelection.TargetOf"/>):
/// an enemy is attacked, the chief followed, the player's tower or wall manned (<see cref="TryPlanStation"/>), the barracks
/// sends them back to duty, the ground (or a building) is the goal of a move. Without fighters selected — the chief selected, or
/// nobody — the right click is the chief's (<see cref="ChiefAct"/>: he gathers or opens what is there, or walks there). The
/// fighters' order goes on the release; the right button held still opens the ring of orders at the cursor (<see cref="Ring"/>,
/// <see cref="RunOrder"/>; Z opens it too).</item>
/// <item>Keys by context (iteration 2, Б22, <c>data/ui/keys.json</c>): in the city (<see cref="CityCommandContext"/>) H holds, Q
/// attacks, X falls back, T takes the wall (only with fighters selected), Esc drops the selection (the chief's too); release,
/// follow and the tower are the ring's; in the battle mode (<see cref="BattleCommandContext"/>) the keys of the city do not work and
/// the chief cannot be selected.</item>
/// <item>Squads: Ctrl+digit (Cmd+digit on macOS) stores the selection as squad N (with nobody selected it only says to
/// select fighters first, wave 1a), the digit selects squad N (twice within <see cref="DoubleTapMs"/>: the camera goes there),
/// Shift+digit adds squad N to the selection. Digits mean squads only (<see cref="InputRules.Digit"/>); a digit without a squad
/// says how to make one. The squad badges by the minimap do the same with clicks (<see cref="Ui.SquadStrip"/>).</item>
/// </list>
/// The alarm calls everyone to the defence by itself (Core); while the chief sits in the shelter his right click says so and sends
/// nothing (the camera is the player's all the time, the chief is never taken out of the player's hands). The selection is interface state: only ready lists of ids go into the commands, built from the
/// snapshot <see cref="CommandOrders.CollectSquad"/> (at most <see cref="MaxUnits"/>, the rules in <see cref="CommandSelection"/>),
/// so an order given while the game is paused waits in the simulation's queue as it is. Skipped and refused orders come back
/// from Core as combat events and become toasts.
/// </summary>
/// <remarks>
/// Added to <c>GameRoot</c> after the resident picker, so its unhandled input runs first. Everything the player can do with
/// the mouse and keys is a public method too; the smoke test calls those.
/// </remarks>
public partial class CommandMode : Node
{
    /// <summary>World pixels around the line from a fighter's feet to its head in which a click picks it.</summary>
    public const float PickRadius = 10f;

    /// <summary>Smallest pick radius in screen pixels (when the camera is zoomed out).</summary>
    public const float MinScreenPickRadius = 12f;

    /// <summary>Height of a fighter's body above its feet, in world pixels (the pick line).</summary>
    public const float BodyHeight = 22f;

    /// <summary>Screen pixels the mouse has to travel before a press becomes a box.</summary>
    public const float DragThreshold = 6f;

    /// <summary>Pixels above the feet at which the body of a fighter is taken (its middle).</summary>
    public const float BodyRise = 9f;

    /// <summary>The highest group number (keys 1 to 9).</summary>
    public const int GroupCount = 9;

    /// <summary>Milliseconds within which a second press of a group key moves the camera to the group.</summary>
    public const ulong DoubleTapMs = 450;

    /// <summary>Milliseconds an order flash (the ring at the clicked point) lasts.</summary>
    public const ulong FlashMs = 650;

    private static readonly HashSet<string> _orderKinds =
    [
        UnitOrderCommand.KindName, HeroShelterCommand.KindName, CommandStationCommand.KindName, SetSquadCommand.KindName,
        CommandLadderCommand.KindName, CommandBreachCommand.KindName, BuildEngineCommand.KindName, FitCauldronCommand.KindName,
    ];

    private readonly List<SquadMember> _squad = [];
    private readonly List<EntityId> _selected = [];
    // The squads as Core holds them (25.10.2026, format v14: Squads), with the squad commands still waiting in the queue
    // applied (so Ctrl+digit on the pause shows at once); rebuilt when the tick or the queue changes.
    private readonly Dictionary<int, EntityId[]> _groups = [];
    // Iteration 2 (Б22): the keys of the city (peace and alarm, as before) and of the battle mode (data/ui/keys.json).
    private readonly CityCommandContext _cityKeys = new();
    private readonly BattleCommandContext _battleKeys = new();
    private (long Tick, int Pending, int Squads) _groupsSeen = (-1, -1, -1);
    private (long Tick, int Pending) _squadSeen = (-1, -1);
    private SimulationHost? _host;
    private WorldView? _view;
    private GameInputState _state = new();
    private CombatLayer? _combat;
    private CoreSimulation? _sim;
    private bool _dragging;
    private Vector2 _dragStart;
    private Vector2 _dragNow;
    private bool _boxing;
    private ClickModifier _dragModifier;
    private long _lastEvent;
    private int _lastGroupKey;
    private ulong _lastGroupMs;
    private Vector2 _mouse;
    private bool _mouseOverWorld;
    private object[] _hintArgs = [];

    /// <summary>The selection changed (the selection bar redraws).</summary>
    public event Action? SelectionChanged;

    /// <summary>An order was sent.</summary>
    public event Action? OrderSent;

    /// <summary>
    /// A left click on the map that selected no fighter and not the chief, released without a box: the viewport position.
    /// <c>GameRoot</c> hands it to the resident picker, which never saw the press (this mode held it back while it could still become a
    /// box). It never walks the chief (step 2 wave 2.7: the left button only selects).
    /// </summary>
    public Action<Vector2>? GroundClick { get; set; }

    /// <summary>
    /// The chief's right click at a viewport position (step 2 wave 2.7, P-257): he gathers or opens what is there, or walks there; true
    /// when the click was his (an order sent or a refusal said). Set by <c>GameRoot</c> (the hero input, never in the battle mode).
    /// </summary>
    public Func<Vector2, bool>? ChiefAct { get; set; }

    /// <summary>
    /// True while the chief is selected (step 2 wave 2.7, P-257: the chief is a banner the player selects like a squad). He is never
    /// selected together with fighters; a right click without fighters is his whether he is selected or nobody is.
    /// </summary>
    public bool ChiefSelected { get; private set; }

    /// <summary>True while fighters or the chief are selected.</summary>
    public bool HasSelection => _selected.Count > 0 || ChiefSelected;

    /// <summary>The squad whose banner is drawn at a viewport position, or 0 (set by the army overlay, wave 2b).</summary>
    public Func<Vector2, int>? BannerAt { get; set; }

    /// <summary>The fighters the player can order now, the hero left out (refreshed every tick, see <see cref="Refresh"/>).</summary>
    public IReadOnlyList<SquadMember> Squad => _squad;

    /// <summary>The selected fighters, in ascending entity order (a subset of <see cref="Squad"/>).</summary>
    public IReadOnlyList<EntityId> Selected => _selected;

    /// <summary>The world view the mode picks on (null before <see cref="Bind"/>).</summary>
    public WorldView? View => _view;

    /// <summary>The box being dragged in viewport pixels, or null.</summary>
    public Rect2? DragRect => _boxing ? RectOf(_dragStart, _dragNow) : null;

    /// <summary>The last order's point in world pixels, its kind and when it was given (<see cref="Time.GetTicksMsec"/>); kind null before the first.</summary>
    public (Vector2 World, CombatOrderKind? Kind, ulong Msec) LastOrder { get; private set; }

    /// <summary>Viewport position of the mouse while it is over the map (not over a panel); null otherwise.</summary>
    public Vector2? MouseOverWorld => _mouseOverWorld ? _mouse : null;

    /// <summary>True while the simulation is paused (orders wait in the queue).</summary>
    public bool Paused => _host is { IsRunning: true } host && host.Scheduler.IsPaused;

    /// <summary>True while the world does not take the mouse and keys (a menu, the world map, a travel).</summary>
    public bool WorldInputBlocked => _state.WorldInputBlocked || _host is { InputBlocked: true };

    /// <summary>True while a click on the map reaches this mode: a game runs, no menu or world map is open and build mode is off.</summary>
    public bool InputAllowed => Running && !WorldInputBlocked && !_state.BuildModeActive;

    /// <summary>True when the overlay shows the markers of every fighter (their rings, orders, squad numbers): something is selected or the alarm is on.</summary>
    public bool MarkersShown => _selected.Count > 0 || AlarmOn;

    /// <summary>Connects the mode to the game.</summary>
    public void Bind(SimulationHost host, WorldView view, GameInputState state, CombatLayer? combat)
    {
        _host = host;
        _view = view;
        _state = state;
        _combat = combat;
    }

    /// <summary>True when the simulation of the host is running.</summary>
    private bool Running => _host is { IsRunning: true };

    /// <summary>Reads the squad from the simulation (the hero left out) and drops selected fighters that left it (died, sheltered, were sent away).</summary>
    public void Refresh()
    {
        if (!Running)
        {
            _squad.Clear();
            ClearSelection();
            return;
        }

        CoreSimulation sim = _host!.Simulation;
        CommandOrders.CollectSquad(sim, _squad);
        _squad.RemoveAll(m => !CommandSelection.IsSelectable(m));
        _squadSeen = (sim.Tick, sim.PendingCommands.Count);
        SyncGroups();
        bool changed = false;
        for (int i = _selected.Count - 1; i >= 0; i--)
        {
            if (!InSquad(_selected[i]))
            {
                _selected.RemoveAt(i);
                changed = true;
            }
        }

        if (changed)
        {
            SelectionChanged?.Invoke();
        }
    }

    /// <summary>The snapshot of a squad member, or false when it is not in the squad.</summary>
    public bool TryGetMember(EntityId entity, out SquadMember member)
    {
        foreach (SquadMember m in _squad)
        {
            if (m.Entity == entity)
            {
                member = m;
                return true;
            }
        }

        member = default;
        return false;
    }

    private bool InSquad(EntityId entity) => TryGetMember(entity, out _);

    /// <summary>The running simulation, or null.</summary>
    public CoreSimulation? Simulation => Running ? _host!.Simulation : null;

    /// <summary>The hero entity of the running game, or None.</summary>
    public EntityId Hero => Running ? _host!.Simulation.World?.HeroEntity ?? EntityId.None : EntityId.None;

    /// <summary>True when the hero sits in the shelter or walks there.</summary>
    public bool HeroSheltered => Running && _host!.Simulation.World is { } world && world.HeroEntity != EntityId.None
        && AlarmRules.IsHeroSheltered(world, world.HeroEntity);

    /// <summary>True while the alarm is on.</summary>
    public bool AlarmOn => Running && AlarmRules.IsOn(_host!.Simulation);

    /// <summary>How many fighters follow the hero (their order is <see cref="CombatOrderKind.Follow"/>): the hero's squad.</summary>
    public int HeroSquadCount => _squad.Count(m => m.HasOrder && m.Order.Kind == CombatOrderKind.Follow);

    /// <summary>The name of a fighter for the labels over it: the resident's name and unit, or "Hero".</summary>
    public string NameOf(SquadMember member)
    {
        (string name, string unit) = NamePartsOf(member);
        return unit.Length == 0 ? name : name.Length == 0 ? unit : name + " · " + unit;
    }

    /// <summary>The resident's first name (empty for a fighter that is no resident) and the unit's name; ("Hero", "") for the hero.</summary>
    public (string Name, string Unit) NamePartsOf(SquadMember member)
    {
        if (!Running || _host!.Simulation is not { World: { } world } sim)
        {
            return (string.Empty, string.Empty);
        }

        if (member.Role == SquadRole.Hero)
        {
            return (Tr("ui.command.hero"), string.Empty);
        }

        string unit = Tr("unit." + sim.Content.Get<UnitDef>(member.Unit).Id + ".name");
        return world.Residents.TryGet(member.Entity, out Resident resident) && ResidentName(sim.Content, resident.Name) is { } name
            ? (name, unit)
            : (string.Empty, unit);
    }

    // The first name of a resident from the list Core draws it from (as the residents window does).
    private static string? ResidentName(ContentCatalog content, int index)
    {
        foreach (NameListDef list in content.Names)
        {
            if (string.Equals(list.Id, NameListId, StringComparison.Ordinal))
            {
                return (uint)index < (uint)list.Names.Count ? list.Names[index] : null;
            }
        }

        return null;
    }

    private const string NameListId = "human_names";

    /// <summary>World point of a fighter's feet (its tile's lift included).</summary>
    public Vector2 FeetOf(Position position)
    {
        Vector2 ground = EntityMotion.GroundPoint(position);
        float lift = 0;
        if (_host?.Simulation.World is { } world && _view?.Chunks.Art is { } art)
        {
            lift = EntityMotion.Lift(world, art, position.TileX, position.TileY);
        }

        return ground + new Vector2(0, -lift);
    }

    /// <summary>World point of a fighter's body (feet plus its tile's lift and half its height).</summary>
    public Vector2 BodyOf(Position position) => FeetOf(position) + new Vector2(0, -BodyRise);

    /// <summary>
    /// Where the layers draw a fighter's feet now (they glide between the tiles of the simulation), or null when it is not drawn;
    /// set by <c>GameRoot</c> from the hero, resident and combat layers. Rings, labels and clicks follow the drawing with it.
    /// </summary>
    public Func<EntityId, Vector2?>? DrawnFeet { get; set; }

    /// <summary>World point of a fighter's feet as drawn (<see cref="DrawnFeet"/>), else from its tile.</summary>
    public Vector2 FeetOf(SquadMember member) => DrawnFeet?.Invoke(member.Entity) ?? FeetOf(member.Position);

    /// <summary>World point of a fighter's body as drawn.</summary>
    public Vector2 BodyOf(SquadMember member) => FeetOf(member) + new Vector2(0, -BodyRise);

    /// <summary>Viewport position of a world point.</summary>
    public Vector2 WorldToScreen(Vector2 world) => _view!.Camera.WorldToScreen(world);

    /// <summary>Viewport position of a fighter's body.</summary>
    public Vector2 ScreenOf(SquadMember member) => _view!.Camera.WorldToScreen(BodyOf(member));

    /// <summary>The camera's zoom (screen pixels per world pixel).</summary>
    public float Zoom => _view?.Camera.Zoom.X is float z && z > 0 ? z : 1f;
    // ---------------------------------------------------------------- selection

    /// <summary>Empties the selection (the fighters and the chief).</summary>
    public void ClearSelection()
    {
        if (_selected.Count > 0 || ChiefSelected)
        {
            _selected.Clear();
            ChiefSelected = false;
            SelectionChanged?.Invoke();
        }
    }

    /// <summary>
    /// Selects the chief (step 2 wave 2.7, P-257): the fighters are let go, the right click is his. False when there is no chief to select
    /// (no game, no hero, or the battle mode, where the ground belongs to the battle).
    /// </summary>
    public bool SelectChief()
    {
        if (Hero == EntityId.None || _state.BattleActive)
        {
            return false;
        }

        if (!ChiefSelected || _selected.Count > 0)
        {
            _selected.Clear();
            ChiefSelected = true;
            SelectionChanged?.Invoke();
        }

        return true;
    }

    /// <summary>Lets the chief go when he is selected (a building's or a resident's card took the selection).</summary>
    public void DeselectChief()
    {
        if (ChiefSelected)
        {
            ChiefSelected = false;
            SelectionChanged?.Invoke();
        }
    }

    /// <summary>Selects the fighters whose body is inside a viewport rectangle (added to the selection with <paramref name="add"/>).</summary>
    /// <returns>How many fighters the rectangle covers.</returns>
    public int SelectBox(Rect2 screenRect, bool add)
    {
        var hit = new List<EntityId>();
        foreach (SquadMember m in _squad)
        {
            if (screenRect.HasPoint(ScreenOf(m)))
            {
                hit.Add(m.Entity);
            }
        }

        SetSelection(hit, add);
        return hit.Count;
    }

    /// <summary>The fighter of the squad drawn at a viewport position (the one nearest to the camera), or None. The hero is never picked.</summary>
    public EntityId PickFighter(Vector2 screen)
    {
        if (_view is null)
        {
            return EntityId.None;
        }

        Vector2 world = _view.Camera.ScreenToWorld(screen);
        float radius = Math.Max(PickRadius, MinScreenPickRadius / Zoom);
        EntityId best = EntityId.None;
        float bestDistance = radius * radius;
        float bestFeet = float.MinValue;
        foreach (SquadMember m in _squad)
        {
            Vector2 feet = FeetOf(m);
            float d = DistanceToBody(world, feet);
            // Inside the radius the one standing in front (lower on screen) wins, like the drawing order.
            if (d <= radius * radius && (feet.Y > bestFeet || (Mathf.IsEqualApprox(feet.Y, bestFeet) && d < bestDistance)))
            {
                bestDistance = d;
                bestFeet = feet.Y;
                best = m.Entity;
            }
        }

        return best;
    }

    /// <summary>True when the hero is drawn at a viewport position (a right click there sends the selected fighters after it).</summary>
    public bool IsHeroAt(Vector2 screen)
    {
        EntityId hero = Hero;
        if (_view is null || hero == EntityId.None || HeroSheltered || DrawnFeet?.Invoke(hero) is not { } feet)
        {
            return false;
        }

        float radius = Math.Max(PickRadius, MinScreenPickRadius / Zoom);
        return DistanceToBody(_view.Camera.ScreenToWorld(screen), feet) <= radius * radius;
    }

    // Squared distance from a world point to the upright line of a body standing at `feet`.
    private static float DistanceToBody(Vector2 point, Vector2 feet)
    {
        float top = feet.Y - BodyHeight;
        float y = Math.Clamp(point.Y, top, feet.Y);
        return point.DistanceSquaredTo(new Vector2(feet.X, y));
    }

    /// <summary>The click modifier of the keys held with a mouse button: Alt only this one, Ctrl or Cmd the whole squad, Shift add or take out.</summary>
    public static ClickModifier ModifierOf(InputEventWithModifiers e) =>
        e.AltPressed ? ClickModifier.OnlyThis
        : e.CtrlPressed || e.MetaPressed ? ClickModifier.ToggleSquad
        : e.ShiftPressed ? ClickModifier.Toggle
        : ClickModifier.Replace;

    /// <summary>
    /// Left click at a viewport position: picks the fighter drawn there and changes the selection by
    /// <paramref name="modifier"/> (<see cref="CommandSelection.Click"/>: a squad member brings its whole squad unless Alt).
    /// </summary>
    /// <returns>True when a fighter or the chief was picked (false: nothing changed).</returns>
    public bool SelectAt(Vector2 screen, ClickModifier modifier = ClickModifier.Replace)
    {
        // Wave 2b: a click on a squad's banner selects the squad (with a modifier it joins or leaves the selection).
        if (BannerAt?.Invoke(screen) is int banner and > 0)
        {
            return modifier == ClickModifier.Replace ? RecallGroup(banner) : ToggleGroup(banner);
        }

        EntityId best = PickFighter(screen);
        if (best == EntityId.None)
        {
            // Step 2 wave 2.7 (P-257): the chief's banner is selected like a squad's (a fighter drawn in front of him wins).
            return IsHeroAt(screen) && SelectChief();
        }

        int group = GroupOf(best);
        IReadOnlyList<EntityId> squad = group > 0 ? GroupMembers(group) : [];
        Apply(CommandSelection.Click(_selected, best, squad, modifier, MaxUnits, out bool truncated), truncated);
        return true;
    }

    /// <summary>Double click: every fighter of the same unit as the one at <paramref name="screen"/> that is on screen. False without one there.</summary>
    public bool SelectSameTypeAt(Vector2 screen, bool add)
    {
        EntityId picked = PickFighter(screen);
        if (picked == EntityId.None || !TryGetMember(picked, out SquadMember first) || _view is null)
        {
            return false;
        }

        var screenRect = new Rect2(Vector2.Zero, _view.GetViewportRect().Size);
        var same = new List<EntityId>();
        foreach (SquadMember m in _squad)
        {
            if (m.Unit == first.Unit && m.Role == first.Role && screenRect.HasPoint(ScreenOf(m)))
            {
                same.Add(m.Entity);
            }
        }

        SetSelection(same, add);
        return true;
    }

    /// <summary>Selects exactly these fighters (those still in the squad); with <paramref name="add"/> they join the selection.</summary>
    public void SetSelection(IEnumerable<EntityId> fighters, bool add)
    {
        IEnumerable<EntityId> known = fighters.Where(InSquad);
        List<EntityId> next = add
            ? CommandSelection.Union(_selected, known, MaxUnits, out bool truncated)
            : CommandSelection.Normalize(known, MaxUnits, out truncated);
        Apply(next, truncated);
    }

    // Takes a selection worked out by CommandSelection; a toast says when it was cut to the most one order names.
    private void Apply(List<EntityId> next, bool truncated)
    {
        next.RemoveAll(e => !InSquad(e));
        if (truncated)
        {
            _host?.ShowToast(string.Format(CultureInfo.InvariantCulture, Tr("ui.command.selection_capped"), MaxUnits));
        }

        // The chief and the fighters are never selected together: fighters taken let the chief go.
        bool chief = ChiefSelected && next.Count > 0;
        if (chief)
        {
            ChiefSelected = false;
        }

        if (!next.SequenceEqual(_selected) || chief)
        {
            _selected.Clear();
            _selected.AddRange(next);
            SelectionChanged?.Invoke();
        }
    }

    /// <summary>Most fighters one order names (from the data, 64).</summary>
    public int MaxUnits => _host is { IsRunning: true } ? _host.Simulation.Content.Combat.MaxCommandUnits : 64;

    // ---------------------------------------------------------------- groups

    /// <summary>
    /// Ctrl+digit (Cmd+digit): remembers the selection as squad <paramref name="number"/> (1 to 9) — in Core since 25.10.2026
    /// (<see cref="SetSquadCommand"/>: kept in the save and the replay). A fighter belongs to one squad only, so the selected
    /// fighters leave the squads they were in (a squad left without anyone is gone). With nobody selected nothing changes and
    /// a toast says to select fighters first (wave 1a, CTRL-009).
    /// </summary>
    public void SaveGroup(int number)
    {
        if (number is < 1 or > GroupCount)
        {
            return;
        }

        if (_selected.Count == 0)
        {
            // Wave 1a (CTRL-009): nothing to save, and nothing is disbanded by accident.
            _host?.ShowToast(string.Format(CultureInfo.InvariantCulture, Tr("ui.command.group_select_first"), number));
            return;
        }

        _host?.Send(new SetSquadCommand(number, new UnitSelection(_selected)));
        SyncGroups(force: true);
        _host?.ShowToast(string.Format(CultureInfo.InvariantCulture, Tr("ui.command.group_saved"), number, _selected.Count));
        SelectionChanged?.Invoke();
    }

    /// <summary>
    /// Reads the squads from Core (<see cref="Squads.Of"/>) and applies the squad commands still waiting in the queue, as Core
    /// will (<paramref name="force"/>: even when neither the tick nor the queue changed).
    /// </summary>
    public void SyncGroups(bool force = false)
    {
        if (!Running)
        {
            _groups.Clear();
            return;
        }

        CoreSimulation sim = _host!.Simulation;
        IReadOnlyList<SquadRecord> squads = Squads.Of(sim);
        (long, int, int) seen = (sim.Tick, sim.PendingCommands.Count, squads.Count);
        if (!force && seen == _groupsSeen)
        {
            return;
        }

        _groupsSeen = seen;
        _groups.Clear();
        foreach (SquadRecord squad in squads)
        {
            _groups[squad.Number] = [.. squad.Members];
        }

        foreach (PendingCommand pending in sim.PendingCommands)
        {
            // An empty selection forgets the squad (step 4 wave 4.1: the clearing is a set_squad of nobody).
            if (pending.Command is SetSquadCommand set && set.Number is >= 1 and <= GroupCount)
            {
                foreach (int other in _groups.Keys.ToList())
                {
                    EntityId[] left = [.. _groups[other].Where(e => !set.Units.Contains(e))];
                    if (left.Length == 0 || other == set.Number)
                    {
                        _groups.Remove(other);
                    }
                    else
                    {
                        _groups[other] = left;
                    }
                }

                if (set.Units.Count > 0)
                {
                    _groups[set.Number] = [.. set.Units.Distinct()];
                }
            }
        }
    }

    /// <summary>The squad (1 to 9) a fighter belongs to, or 0 when it is in none.</summary>
    public int GroupOf(EntityId entity)
    {
        foreach ((int number, EntityId[] group) in _groups)
        {
            if (Array.IndexOf(group, entity) >= 0)
            {
                return number;
            }
        }

        return 0;
    }

    /// <summary>The fighters of squad <paramref name="number"/> still in the squad (empty when none).</summary>
    public IReadOnlyList<EntityId> GroupMembers(int number) =>
        _groups.TryGetValue(number, out EntityId[]? group) ? [.. group.Where(InSquad)] : [];

    /// <summary>How much of squad <paramref name="number"/> is selected (its badge shows it).</summary>
    public SquadPresence GroupPresence(int number)
    {
        IReadOnlyList<EntityId> members = GroupMembers(number);
        return members.Count == 0 ? SquadPresence.None : CommandSelection.PresenceOf(_selected, members);
    }

    /// <summary>
    /// Disbands squad <paramref name="number"/> (the confirmed right click on its badge): the
    /// squad is forgotten, its fighters keep their orders and stay where they are. A toast says so. False when there was no such squad.
    /// </summary>
    public bool DisbandGroup(int number)
    {
        bool had = GroupSize(number) > 0;
        ForgetGroup(number);
        _host?.ShowToast(string.Format(CultureInfo.InvariantCulture, Tr(had ? "ui.command.group_disbanded" : "ui.command.group_empty"), number));
        return had;
    }

    /// <summary>How many fighters of group <paramref name="number"/> are still in the squad (0 for an empty group).</summary>
    public int GroupSize(int number)
    {
        if (!_groups.TryGetValue(number, out EntityId[]? group))
        {
            return 0;
        }

        int n = 0;
        foreach (EntityId e in group)
        {
            n += InSquad(e) ? 1 : 0;
        }

        return n;
    }

    /// <summary>Forgets group <paramref name="number"/> without a word (<see cref="SetSquadCommand"/> of nobody; the fighters keep their orders).</summary>
    public void ForgetGroup(int number)
    {
        if (_groups.ContainsKey(number))
        {
            _host?.Send(new SetSquadCommand(number, new UnitSelection([])));
            SyncGroups(force: true);
            SelectionChanged?.Invoke();
        }
    }

    /// <summary>A digit: selects group <paramref name="number"/> instead of the selection. Returns false when the group is empty or all its fighters are gone.</summary>
    public bool RecallGroup(int number)
    {
        if (!_groups.TryGetValue(number, out EntityId[]? group))
        {
            return false;
        }

        SetSelection(group, add: false);
        return _selected.Count > 0;
    }

    /// <summary>
    /// Shift+digit: squad <paramref name="number"/> joins the selection (30.10.2026: several squads take one order without
    /// a new squad being formed). A toast says when the squad is empty. False then.
    /// </summary>
    public bool AddGroup(int number)
    {
        IReadOnlyList<EntityId> members = GroupMembers(number);
        if (members.Count == 0)
        {
            _host?.ShowToast(string.Format(CultureInfo.InvariantCulture, Tr("ui.command.group_empty"), number));
            return false;
        }

        SetSelection(members, add: true);
        return true;
    }

    /// <summary>
    /// Ctrl, Cmd or Shift + click on a squad badge: squad <paramref name="number"/> joins the selection, or leaves it when it is
    /// all selected already (<see cref="CommandSelection.ToggleGroup"/>). No squad is formed or changed. False for an empty squad.
    /// </summary>
    public bool ToggleGroup(int number)
    {
        IReadOnlyList<EntityId> members = GroupMembers(number);
        if (members.Count == 0)
        {
            return false;
        }

        Apply(CommandSelection.ToggleGroup(_selected, members, MaxUnits, out bool truncated), truncated);
        return true;
    }

    /// <summary>Moves the camera to the middle of the selected fighters. False without a selection.</summary>
    public bool CenterOnSelection()
    {
        if (_view is null || _selected.Count == 0)
        {
            return false;
        }

        Vector2 sum = Vector2.Zero;
        int n = 0;
        foreach (EntityId e in _selected)
        {
            if (TryGetMember(e, out SquadMember m))
            {
                sum += BodyOf(m);
                n++;
            }
        }

        if (n == 0)
        {
            return false;
        }

        _view.Camera.Release();
        _view.Camera.CenterOnWorld(sum / n);
        return true;
    }

    // ---------------------------------------------------------------- orders

    /// <summary>
    /// What a right click at a viewport position would order the selected fighters (<see cref="CommandSelection.TargetOf"/>),
    /// with the enemy and the station plan found on the way. <see cref="CommandTarget.None"/> without a selection.
    /// </summary>
    public CommandTarget TargetAt(Vector2 screen, out EntityId enemy, out StationPlan? plan)
    {
        enemy = EntityId.None;
        plan = null;
        if (!Running || _view is null || _selected.Count == 0)
        {
            return CommandTarget.None;
        }

        enemy = PickEnemy(screen);
        bool hero = enemy == EntityId.None && IsHeroAt(screen);
        bool gate = enemy == EntityId.None && !hero && TryEnemyGateAt(screen, out _);
        bool wall = enemy == EntityId.None && !hero && !gate && TryEnemyWallAt(screen, out _);
        bool station = enemy == EntityId.None && !hero && TryPlanStation(screen, out plan);
        bool garrison = enemy == EntityId.None && !hero && !station && TryGarrisonAt(screen, out _);
        bool ground = WorldPicker.TryPickStandTile(_view, screen, out _, out _);
        return CommandSelection.TargetOf(true, enemy != EntityId.None, hero, station, garrison, ground, gate, wall);
    }

    /// <summary>Wave 5b-1: the gate of an enemy settlement drawn at a viewport position (a right click there storms it).</summary>
    public bool TryEnemyGateAt(Vector2 screen, out EntityId gate)
    {
        gate = EntityId.None;
        if (_view is null || !Running || _host!.Simulation is not { World: { } world } || !WorldPicker.TryPickStandTile(_view, screen, out int tx, out int ty))
        {
            return false;
        }

        Core.Siege.WallTile tile = world.Walls.Layer.At((ty * world.Size) + tx);
        gate = tile.Kind == Core.Siege.WallTileKind.Gate && tile.Side == Core.Pathfinding.PathSide.Ai ? tile.Owner : EntityId.None;
        return gate != EntityId.None;
    }

    /// <summary>Wave 5b-1: the wall or tower tile of an enemy settlement drawn at a viewport position (a right click there sets a ladder).</summary>
    public bool TryEnemyWallAt(Vector2 screen, out int wallTile)
    {
        wallTile = -1;
        if (_view is null || !Running || _host!.Simulation is not { World: { } world } || !WorldPicker.TryPickStandTile(_view, screen, out int tx, out int ty))
        {
            return false;
        }

        Core.Siege.WallTile tile = world.Walls.Layer.At((ty * world.Size) + tx);
        wallTile = tile.Kind is Core.Siege.WallTileKind.Wall or Core.Siege.WallTileKind.Tower && tile.Raise >= 2 && tile.Side == Core.Pathfinding.PathSide.Ai
            ? (ty * world.Size) + tx : -1;
        return wallTile >= 0;
    }

    /// <summary>
    /// Right click at a viewport position with fighters selected: an enemy there is attacked; the hero is followed; the player's
    /// tower or wall takes the fighters up onto it, each to its own tile (<see cref="StationAt"/>); the player's barracks (or
    /// another garrison building without a wall top) sends them back to duty (<see cref="Release"/>); otherwise the ground tile
    /// (or the building standing there) is the goal of a move. Returns false when nothing is selected or nothing can be picked there.
    /// </summary>
    public bool OrderAt(Vector2 screen)
    {
        switch (TargetAt(screen, out EntityId enemy, out StationPlan? plan))
        {
            case CommandTarget.Attack:
                return Attack(enemy);
            case CommandTarget.Follow:
                return Follow();
            case CommandTarget.Station:
                return StationAt(plan!, screen);
            case CommandTarget.Release:
                bool done = Release();
                if (done)
                {
                    Flash(_view!.Camera.ScreenToWorld(screen), CombatOrderKind.Move);
                    _host!.ShowToast("ui.command.back_to_duty");
                }

                return done;
            case CommandTarget.Move:
                return MoveTo(screen);
            case CommandTarget.Breach:
                return Breach(screen);
            case CommandTarget.Ladder:
                return Ladder(screen);
            default:
                return false;
        }
    }

    // Wave 5b-1: the selection storms the enemy gate under the cursor.
    private bool Breach(Vector2 screen)
    {
        if (!TryEnemyGateAt(screen, out EntityId gate))
        {
            return false;
        }

        _host!.Send(new CommandBreachCommand(new UnitSelection(_selected), gate));
        Flash(_view!.Camera.ScreenToWorld(screen), CombatOrderKind.Attack);
        OrderSent?.Invoke();
        return true;
    }

    // Wave 5b-1: the selection carries a ladder to the enemy wall under the cursor; a refusal is said at once (the reason from Core).
    private bool Ladder(Vector2 screen)
    {
        if (!TryEnemyWallAt(screen, out int wall) || _host!.Simulation is not { } sim)
        {
            return false;
        }

        if (CommandOrders.WhyNotLadder(sim, new UnitSelection(_selected), wall) is { } why)
        {
            _host.ShowToast(Tr("ui.command.rejected") + ": " + Tr("ui.command.reason." + why));
            return true;
        }

        _host.Send(new CommandLadderCommand(new UnitSelection(_selected), wall));
        Flash(_view!.Camera.ScreenToWorld(screen), CombatOrderKind.Move);
        OrderSent?.Invoke();
        return true;
    }

    private bool Attack(EntityId enemy)
    {
        _host!.Send(UnitOrderCommand.Attack(new UnitSelection(_selected), enemy));
        Vector2 at = _combat?.NodeOf(enemy) is { } node ? node.Position : Vector2.Zero;
        Flash(at, CombatOrderKind.Attack);
        return true;
    }

    private bool MoveTo(Vector2 screen)
    {
        if (!WorldPicker.TryPickStandTile(_view!, screen, out int x, out int y))
        {
            return false;
        }

        _host!.Send(UnitOrderCommand.Move(new UnitSelection(_selected), (y * _host.Simulation.World!.Size) + x));
        Flash(_view!.Camera.ScreenToWorld(screen), CombatOrderKind.Move);
        return true;
    }

    private void Flash(Vector2 world, CombatOrderKind kind)
    {
        LastOrder = (world, kind, Time.GetTicksMsec());
        OrderSent?.Invoke();
    }

    /// <summary>H (or the ring): the selected fighters stand and fight where they are.</summary>
    public bool Hold() => SendToSelected(UnitOrderCommand.Hold);

    /// <summary>«Вернуть к делам» of the ring and the group panel: the selected fighters drop their orders (they go back to their post or work).</summary>
    public bool Release() => SendToSelected(UnitOrderCommand.Release);

    /// <summary>
    /// Step 4, wave 4.5 (Р1): «Уволить» of the group panel — the selected soldiers leave the army: a serviceman of the levy goes home into the pool,
    /// a resident back to its trade, the weapons to the storage (Core turns it down in the alarm and skips the hero and the campaign's fighters).
    /// </summary>
    public bool Disband() => SendToSelected(UnitOrderCommand.Disband);

    /// <summary>
    /// A right click on the chief or «За вождём» of the ring: the selected fighters follow the hero and join its squad. Works whatever the hero does:
    /// in the shelter the fighters gather by it there, when it is down at the settlement center (Core reports both, see
    /// <see cref="CommandOrders.HeroSheltered"/>). Without a fighter selected it says what to do instead.
    /// </summary>
    public bool Follow()
    {
        if (!Running)
        {
            return false;
        }

        if (_selected.Count == 0)
        {
            _host!.ShowToast("ui.command.select_first");
            return false;
        }

        _host!.Send(UnitOrderCommand.Follow(new UnitSelection(_selected)));
        EntityId hero = Hero;
        if (hero != EntityId.None && _host.Simulation.Positions.TryGet(hero, out Position p))
        {
            Flash(DrawnFeet?.Invoke(hero) ?? FeetOf(p), CombatOrderKind.Follow);
        }
        else
        {
            OrderSent?.Invoke();
        }

        return true;
    }

    /// <summary>The selection bar's shelter button: the hero goes to the shelter, or comes out of it.</summary>
    public void ToggleHeroShelter()
    {
        if (Running && Hero != EntityId.None)
        {
            _host!.Send(new HeroShelterCommand(!HeroSheltered));
        }
    }

    /// <summary>The bell: the alarm goes on, or off when it is on.</summary>
    public void ToggleAlarm()
    {
        if (Running)
        {
            _host!.Send(new SetAlarmCommand(!AlarmRules.IsOn(_host.Simulation)));
        }
    }

    private bool SendToSelected(Func<UnitSelection, ISimCommand> make)
    {
        if (!Running)
        {
            return false;
        }

        if (_selected.Count == 0)
        {
            _host!.ShowToast("ui.command.select_first");
            return false;
        }

        _host!.Send(make(new UnitSelection(_selected)));
        OrderSent?.Invoke();
        return true;
    }

    /// <summary>The enemy whose body is drawn at a viewport position, or None.</summary>
    public EntityId PickEnemy(Vector2 screen)
    {
        if (_combat is null || _view is null)
        {
            return EntityId.None;
        }

        Vector2 world = _view.Camera.ScreenToWorld(screen);
        float radius = Math.Max(PickRadius + 2, MinScreenPickRadius / Zoom);
        EntityId best = EntityId.None;
        float bestDistance = radius * radius;
        foreach (EntityId enemy in _combat.Enemies)
        {
            if (_combat.NodeOf(enemy) is not { } node || !node.Visible)
            {
                continue;
            }

            Vector2 feet = node.Position + (_combat.SpriteOf(enemy)?.Position ?? Vector2.Zero);
            float d = DistanceToBody(world, feet);
            if (d <= bestDistance)
            {
                bestDistance = d;
                best = enemy;
            }
        }

        return best;
    }

    /// <summary>Feet of an enemy in world pixels (for the hover ring), or false when it is not drawn.</summary>
    public bool TryEnemyFeet(EntityId enemy, out Vector2 feet)
    {
        feet = default;
        if (_combat?.NodeOf(enemy) is not { Visible: true } node)
        {
            return false;
        }

        feet = node.Position + (_combat.SpriteOf(enemy)?.Position ?? Vector2.Zero);
        return true;
    }

    // The middle tile of the player's building drawn at a viewport position.
    private bool TryBuildingAt(Vector2 screen, out int x, out int y)
    {
        x = y = -1;
        if (_view is null || !Running || _host!.Simulation is not { World: { } world } sim || !WorldPicker.TryPickStandTile(_view, screen, out int tx, out int ty))
        {
            return false;
        }

        EntityId occupant = world.Tiles.GetOccupant(tx, ty);
        if (occupant == EntityId.None || !world.Buildings.TryGet(occupant, out Building building))
        {
            return false;
        }

        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, building), building.Rotation);
        x = building.X + (width / 2);
        y = building.Y + (height / 2);
        return true;
    }

    /// <summary>
    /// The player's finished building with a garrison and no wall top (a barracks, an outpost) drawn at a viewport position: a
    /// right click there sends the selected fighters back to duty. False elsewhere.
    /// </summary>
    public bool TryGarrisonAt(Vector2 screen, out EntityId building)
    {
        building = EntityId.None;
        if (_view is null || !Running || _host!.Simulation is not { World: { } world } sim || !WorldPicker.TryPickStandTile(_view, screen, out int tx, out int ty))
        {
            return false;
        }

        EntityId occupant = world.Tiles.GetOccupant(tx, ty);
        if (occupant == EntityId.None || !world.Buildings.TryGet(occupant, out Building b) || b.Settlement != Building.PlayerSettlement
            || b.State is not (BuildingState.Active or BuildingState.Upgrading))
        {
            return false;
        }

        IReadOnlyList<BuildingLevelDef> levels = Construction.DefOf(sim.Content, b).Levels;
        BuildingLevelDef level = levels[Math.Clamp(b.Level - 1, 0, levels.Count - 1)];
        if (level.Garrison is null || level.Defense is not null)
        {
            return false;
        }

        building = occupant;
        return true;
    }

    // ---------------------------------------------------------------- onto a tower or a wall

    /// <summary>
    /// What a right click on the player's tower or wall does (24.10.2026, «поставить лучников на башню»; planned by Core since
    /// 25.10.2026, <see cref="CommandOrders.PlanStation"/>): which selected fighter takes which raised tile — the tower's
    /// footprint first, then the wall tops joined to it, nearest first — and who finds no free tile (the tower is full).
    /// </summary>
    /// <param name="Tower">True for a tower, false for a wall.</param>
    /// <param name="X">The clicked tile.</param>
    /// <param name="Y">The clicked tile.</param>
    /// <param name="Places">Each fighter with its own tile on the tower or wall.</param>
    /// <param name="Rest">The fighters without one: Core sends them to the foot and they stand as near as they can.</param>
    /// <param name="Building">The tower or wall the order names.</param>
    public sealed record StationPlan(bool Tower, int X, int Y, IReadOnlyList<(EntityId Unit, int X, int Y)> Places, IReadOnlyList<EntityId> Rest, EntityId Building);

    /// <summary>Most raised tiles a station plan looks at along the walls (Core's bound).</summary>
    public const int MaxStationTiles = CommandOrders.MaxStationTiles;

    /// <summary>
    /// Plans a right click on the player's tower or wall at a viewport position for the selected fighters (see
    /// <see cref="StationPlan"/>), read-only from Core: tiles where another fighter of the player stands or is sent are left
    /// to it; a fighter that cannot walk up there is put up from the foot (no stairs needed, 25.10.2026). False when nothing
    /// is selected or no tower or wall of the player is drawn there.
    /// </summary>
    public bool TryPlanStation(Vector2 screen, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out StationPlan? plan)
    {
        plan = null;
        if (_view is null || !Running || _selected.Count == 0 || _host!.Simulation is not { World: { } world } sim
            || !WorldPicker.TryPickStandTile(_view, screen, out int tx, out int ty))
        {
            return false;
        }

        int size = world.Size;
        Core.Siege.WallTile clicked = world.Walls.Layer.At((ty * size) + tx);
        if (!IsPlayerTop(clicked)
            || !CommandOrders.PlanStation(sim, new UnitSelection(_selected), clicked.Owner, out List<(EntityId Unit, int Tile)> places, out List<EntityId> rest))
        {
            return false;
        }

        plan = new StationPlan(clicked.Kind == Core.Siege.WallTileKind.Tower, tx, ty, [.. places.Select(p => (p.Unit, p.Tile % size, p.Tile / size))], rest,
            clicked.Owner);
        return true;
    }

    // A wall top or a tower deck of the player (the tiles fighters stand on up there).
    private static bool IsPlayerTop(Core.Siege.WallTile tile) =>
        tile.Kind is Core.Siege.WallTileKind.Tower or Core.Siege.WallTileKind.Wall && tile.Side == Core.Pathfinding.PathSide.Player;

    /// <summary>
    /// Gives the order of a station plan: one <see cref="CommandStationCommand"/> for the selection (25.10.2026: Core puts each
    /// on its tile, up from the foot when there are no stairs, and keeps them there as posts). A toast says when not everyone
    /// gets a tile up there.
    /// </summary>
    public bool StationAt(StationPlan plan, Vector2 screen)
    {
        if (!Running || _view is null)
        {
            return false;
        }

        _host!.Send(new CommandStationCommand(new UnitSelection(_selected), plan.Building));
        if (plan.Rest.Count > 0)
        {
            _host.ShowToast(plan.Places.Count == 0
                ? (plan.Tower ? "ui.command.tower_full" : "ui.command.wall_full")
                : string.Format(CultureInfo.InvariantCulture, Tr("ui.command.station_full"), plan.Rest.Count));
        }

        Flash(_view.Camera.ScreenToWorld(screen), CombatOrderKind.Move);
        return true;
    }
    // ---------------------------------------------------------------- the hint at the cursor

    /// <summary>
    /// The translation key of the hint at the cursor (what a click there does) for a viewport position, or null for none: over
    /// a fighter or the chief how a click selects him; with fighters selected what a right click orders; with the chief selected what
    /// his right click does. The overlay shows it next to the mouse.
    /// </summary>
    public string? HintAt(Vector2 screen)
    {
        _hintArgs = [];
        if (!Running || _view is null)
        {
            return null;
        }

        EntityId fighter = PickFighter(screen);
        if (fighter != EntityId.None)
        {
            int group = GroupOf(fighter);
            if (group > 0)
            {
                _hintArgs = [group];
                return "ui.command.hint.fighter_squad";
            }

            return _selected.Contains(fighter) ? "ui.command.hint.fighter_selected" : "ui.command.hint.fighter";
        }

        if (_selected.Count == 0)
        {
            return ChiefHintAt(screen);
        }

        // Wave 4.7 (A3-24): what the right button means over what is GestureRules'; the numbers of a line are filled in here.
        CommandTarget target = TargetAt(screen, out EntityId enemy, out StationPlan? plan);
        switch (target)
        {
            case CommandTarget.Attack:
                // Wave 5b-1: an enemy engine at the walls is the target of a sortie.
                return GestureRules.RightClickHint(target, enemyEngine: _host!.Simulation is { } attacked && Core.Siege.SiegeWorks.IsEngine(attacked, enemy));
            case CommandTarget.Ladder:
                if (_host!.Simulation is { } sim && TryEnemyWallAt(screen, out int wall)
                    && CommandOrders.WhyNotLadder(sim, new UnitSelection(_selected), wall) is { } why)
                {
                    _hintArgs = [Tr("ui.command.reason." + why)];
                    return GestureRules.RightClickHint(target, ladderRefused: true);
                }

                _hintArgs = [LadderCostText()];
                return GestureRules.RightClickHint(target);
            case CommandTarget.Station:
                _hintArgs = [plan!.Places.Count, _selected.Count];
                return GestureRules.RightClickHint(target, tower: plan.Tower, full: plan.Places.Count == 0);
            case CommandTarget.Move:
                return GestureRules.RightClickHint(target, onBuilding: TryBuildingAt(screen, out _, out _));
            default:
                return GestureRules.RightClickHint(target);
        }
    }

    // Step 2 wave 2.7 (P-257): without fighters selected. Over the chief: a left click selects him. With the chief selected, what his right
    // click does there — open a chest or ruins, gather a resource, walk to the ground — or that he sits in the shelter. Without any
    // selection the ground says nothing (the right click is still the chief's, but a line at every tree would only be noise).
    private string? ChiefHintAt(Vector2 screen)
    {
        if (_state.BattleActive || Hero == EntityId.None || _view is null)
        {
            return null;
        }

        if (IsHeroAt(screen))
        {
            return "ui.command.hint.chief";
        }

        if (!ChiefSelected)
        {
            return null;
        }

        if (HeroSheltered)
        {
            return "ui.command.hint.chief_sheltered";
        }

        if (WorldPicker.TryPickTarget(_view, screen, out _, out _, out bool point))
        {
            return point ? "ui.command.hint.chief_open" : "ui.command.hint.chief_gather";
        }

        return WorldPicker.TryPickTile(_view, screen, out _, out _) ? "ui.command.hint.chief_move" : null;
    }

    // Wave 5b-1: what one ladder costs, in words of the item names (for the hint).
    private string LadderCostText()
    {
        IReadOnlyList<Core.Content.ItemAmountDef> cost = _host?.Simulation?.Content.Siege.LadderCost ?? [];
        return string.Join(", ", cost.Select(c => $"{Tr("item." + c.Item + ".name")} {c.Count}"));
    }

    /// <summary>The words of a hint key from <see cref="HintAt"/>, with the numbers of the last call filled in (the tower's free places, the squad).</summary>
    public string HintText(string key)
    {
        string text = Tr(key);
        return _hintArgs.Length > 0 && text.Contains('{', StringComparison.Ordinal) ? string.Format(CultureInfo.InvariantCulture, text, _hintArgs) : text;
    }

    // ---------------------------------------------------------------- order markers

    /// <summary>
    /// Fills <paramref name="into"/> with the markers of the orders: those the fighters carry (<see cref="SquadMember.Order"/>)
    /// and those still waiting in the queue (given while the game is paused). A follower's marker leads to the hero.
    /// </summary>
    public void CollectGhosts(List<OrderGhost> into)
    {
        into.Clear();
        if (!Running || _host!.Simulation is not { World: { } world } sim)
        {
            return;
        }

        foreach (SquadMember m in _squad)
        {
            if (m.HasOrder && TryGoalOf(sim, world.Size, m.Order.Kind, m.Order.Tile, m.Order.Target, out Vector2 to))
            {
                Vector2 from = BodyOf(m);
                into.Add(new OrderGhost(from, m.Order.Kind == CombatOrderKind.Hold ? from : to, m.Order.Kind, false, _selected.Contains(m.Entity)));
            }
        }

        foreach (PendingCommand pending in sim.PendingCommands)
        {
            switch (pending.Command)
            {
                case UnitOrderCommand { Order: UnitOrder.Move } move:
                    AddPending(into, sim, move.Units, CombatOrderKind.Move, move.Tile, EntityId.None, world.Size);
                    break;
                case UnitOrderCommand { Order: UnitOrder.Attack } attack:
                    AddPending(into, sim, attack.Units, CombatOrderKind.Attack, -1, attack.Target, world.Size);
                    break;
                case UnitOrderCommand { Order: UnitOrder.Hold } hold:
                    AddPending(into, sim, hold.Units, CombatOrderKind.Hold, -1, EntityId.None, world.Size);
                    break;
                case UnitOrderCommand { Order: UnitOrder.Follow } follow:
                    AddPending(into, sim, follow.Units, CombatOrderKind.Follow, -1, EntityId.None, world.Size);
                    break;
            }
        }
    }

    private void AddPending(List<OrderGhost> into, CoreSimulation sim, UnitSelection units, CombatOrderKind kind, int tile, EntityId target, int size)
    {
        if (!TryGoalOf(sim, size, kind, tile, target, out Vector2 to) && kind != CombatOrderKind.Hold)
        {
            return;
        }

        foreach (EntityId unit in units.Units)
        {
            if (TryGetMember(unit, out SquadMember m))
            {
                Vector2 from = BodyOf(m);
                into.Add(new OrderGhost(from, kind == CombatOrderKind.Hold ? from : to, kind, true, _selected.Contains(unit)));
            }
        }
    }

    // World point an order leads to; false for orders without a place (a vanished target, a follow without a hero).
    private bool TryGoalOf(CoreSimulation sim, int size, CombatOrderKind kind, int tile, EntityId target, out Vector2 to)
    {
        to = default;
        switch (kind)
        {
            case CombatOrderKind.Move or CombatOrderKind.Objective or CombatOrderKind.Retreat when tile >= 0:
                (int px, int py) = Core.Geometry.IsoProjection.TileCenter(tile % size, tile / size);
                to = new Vector2(px, py);
                return true;
            case CombatOrderKind.Attack when sim.Positions.TryGet(target, out Position position):
                to = FeetOf(position);
                return true;
            case CombatOrderKind.Follow when sim.World is { } world && world.HeroEntity != EntityId.None && sim.Positions.TryGet(world.HeroEntity, out Position hero):
                to = (DrawnFeet?.Invoke(world.HeroEntity) ?? FeetOf(hero)) + new Vector2(0, -BodyRise);
                return true;
            case CombatOrderKind.Hold:
                return true;
            default:
                return false;
        }
    }

    // ---------------------------------------------------------------- events: skipped and refused orders

    /// <summary>
    /// Turns the order events of Core (<see cref="CombatEventKind.OrderSkipped"/>, <see cref="CombatEventKind.CommandRejected"/>
    /// of the command kinds) that came since the last call into toasts with the reason. Called every frame; a new simulation
    /// starts from its latest event, so a loaded game does not repeat old ones.
    /// </summary>
    public void ReportOrderEvents()
    {
        if (!Running || _host!.Simulation.World is not { } world)
        {
            return;
        }

        if (world.LastCombatEventSequence < _lastEvent)
        {
            _lastEvent = world.LastCombatEventSequence;
        }

        if (world.LastCombatEventSequence == _lastEvent)
        {
            return;
        }

        // Skips of one order (same tick and kind) are counted per reason, so ten fighters in the shelter make one message.
        var skipped = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (CombatEvent e in world.CombatEvents)
        {
            if (e.Sequence <= _lastEvent || !_orderKinds.Contains(e.Name))
            {
                continue;
            }

            if (e.Kind == CombatEventKind.CommandRejected)
            {
                _host.ShowToast(RejectedText(e.Name, e.Reason));
            }
            else if (e.Kind == CombatEventKind.OrderSkipped && e.Reason is CommandOrders.HeroSheltered or CommandOrders.HeroDown)
            {
                _host.ShowToast("ui.command.note." + e.Reason);
            }
            else if (e.Kind == CombatEventKind.OrderSkipped && e.Reason != CommandOrders.IsHero)
            {
                skipped[e.Reason] = skipped.GetValueOrDefault(e.Reason) + 1;
            }
        }

        foreach ((string reason, int count) in skipped)
        {
            _host.ShowToast(string.Format(CultureInfo.InvariantCulture, Tr("ui.command.skipped"), count, ReasonText(reason)));
        }

        _lastEvent = world.LastCombatEventSequence;
    }

    /// <summary>The message of a refused order or shelter command.</summary>
    public string RejectedText(string kind, string reason) =>
        kind == HeroShelterCommand.KindName ? Tr("ui.command.shelter_refused") : Tr("ui.command.rejected") + ": " + ReasonText(reason);

    /// <summary>The words for a skip or rejection reason of <see cref="CommandOrders"/> (the raw reason when there is no translation).</summary>
    public string ReasonText(string reason)
    {
        string key = "ui.command.reason." + reason;
        string text = Tr(key);
        return text == key ? reason : text;
    }
    // ---------------------------------------------------------------- frame and input

    public override void _Process(double delta)
    {
        CoreSimulation? sim = Running ? _host!.Simulation : null;
        if (!ReferenceEquals(sim, _sim))
        {
            // A new game or a load: nothing selected (the chief neither), without touching the new simulation.
            _sim = sim;
            _dragging = false;
            _boxing = false;
            _selected.Clear();
            ChiefSelected = false;
            _squad.Clear();
            _groups.Clear();
            _groupsSeen = (-1, -1, -1);
            _squadSeen = (-1, -1);
            _lastEvent = sim?.World?.LastCombatEventSequence ?? 0;
            SelectionChanged?.Invoke();
        }

        if (sim is null)
        {
            return;
        }

        // The chief gone (no hero) or the battle mode on: his banner is no selection any more.
        if (ChiefSelected && (Hero == EntityId.None || _state.BattleActive))
        {
            DeselectChief();
        }

        if (_squadSeen != (sim.Tick, sim.PendingCommands.Count))
        {
            Refresh();
        }

        WatchRightHold();
        if (_selected.Count == 0 && Ring is { IsOpen: true } ring)
        {
            ring.Close();
        }

        ReportOrderEvents();
    }

    // Every mouse motion first lands here, so a mouse over a panel (whose motion never becomes unhandled) has no world hint.
    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion)
        {
            _mouse = motion.Position;
            _mouseOverWorld = false;
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion seen)
        {
            _mouse = seen.Position;
            _mouseOverWorld = true;
        }

        if (!Running || _view is null || _host!.InputBlocked || _state.WorldInputBlocked || _state.BuildModeActive
            || GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit)
        {
            _dragging = false;
            _boxing = false;
            return;
        }

        bool handled = @event switch
        {
            InputEventKey { Pressed: true, Echo: false } key => OnKey(key),
            InputEventMouseButton button => OnMouseButton(button),
            InputEventMouseMotion motion => OnMotion(motion),
            _ => false,
        };
        if (handled)
        {
            GetViewport().SetInputAsHandled();
        }
    }

    // Iteration 2 (Б22): the keys go to the context of the input mode — the city's (as before the battle mode) or the battle's.
    private bool OnKey(InputEventKey key) => _state.BattleActive ? _battleKeys.OnKey(this, key) : _cityKeys.OnKey(this, key);

    /// <summary>The host the mode sends through (the command contexts change the speed and show hints through it); null before <see cref="Bind"/>.</summary>
    internal SimulationHost? Host => _host;

    /// <summary>Iteration 2 (Б22 part 2): the theatre the battle mode shows, or null (the game root sets it; the squad orders read their bounds).</summary>
    public Func<Core.Battle.BattleTheatre?>? Theatre { get; set; }

    /// <summary>Iteration 2 (Б22 part 2): the player chose the battle's pace by a key (the slow start ends; the HUD shows it).</summary>
    public event Action? PaceSet;

    /// <summary>Raises <see cref="PaceSet"/>.</summary>
    internal void PaceChanged() => PaceSet?.Invoke();

    /// <summary>
    /// Iteration 2 (Б22 part 2, 03_combat_design §3.3): gives every squad of the player the selection is in the order <paramref name="kind"/>
    /// of the squad panel (<see cref="Battle.BattleOrders.Order"/>: the nearest enemy squad for an attack or a flank, the nearest wall or tower
    /// for «Занять стену»; <paramref name="queue"/> puts it behind the current one). A squad that cannot take it is left out; when none
    /// could, a toast says why. True when there was a selection to order.
    /// </summary>
    public bool OrderSquads(SquadOrderKind kind, bool queue)
    {
        if (!Running || _host!.Simulation.World is not { } world || _selected.Count == 0)
        {
            return false;
        }

        CoreSimulation sim = _host.Simulation;
        IReadOnlyList<SquadRecord> squads = Battle.BattleOrders.SquadsOf(world, _selected);
        string? refusal = squads.Count == 0 ? "no_squad" : null;
        int sent = 0;

        // Step 4 wave 4.6 (A3-25): a whole wing selected (its banner) takes the order as one command, each regiment keeping its place.
        WingKind wing = Battle.BattleOrders.WholeWing(world, squads);
        if (wing != WingKind.None && squads.FirstOrDefault(s => !s.IsRouting) is { } anchor)
        {
            (SquadOrderCommand? command, string? why) = Battle.BattleOrders.WingOrder(sim, anchor, wing, kind, Theatre?.Invoke(), queue);
            if (command is not null)
            {
                _host.Send(command);
                OrderSent?.Invoke();
                return true;
            }

            refusal = why;
            squads = [];
        }

        foreach (SquadRecord squad in squads)
        {
            (SquadOrderCommand? command, string? why) = Battle.BattleOrders.Order(sim, squad, kind, Theatre?.Invoke(), queue);
            if (command is null)
            {
                refusal ??= why;
                continue;
            }

            _host.Send(command);
            sent++;
        }

        if (sent > 0)
        {
            OrderSent?.Invoke();
        }
        else
        {
            _host.ShowToast(Tr("ui.squad.refused." + refusal));
        }

        return true;
    }

    /// <summary>Shows a hint toast.</summary>
    internal void Toast(string text) => _host?.ShowToast(text);

    /// <summary>
    /// A digit key, the same in every context (wave 1a, CTRL-009): digits are squads only; the game speed has its own keys ([ ] and
    /// Space), and Ctrl+digit with nobody selected only says what to do (a squad is disbanded by the confirmed right click on its badge).
    /// </summary>
    internal bool OnDigit(InputEventKey key)
    {
        int digit = DigitOf(key.PhysicalKeycode);
        switch (InputRules.Digit(digit, key.CtrlPressed || key.MetaPressed, key.ShiftPressed, _selected.Count, digit == 0 ? 0 : GroupSize(digit)))
        {
            case DigitAction.Save:
                SaveGroup(digit);
                return true;
            case DigitAction.Add:
                AddGroup(digit);
                return true;
            case DigitAction.Select:
                PressGroup(digit);
                return true;
            case DigitAction.EmptyHint:
                _host?.ShowToast(string.Format(CultureInfo.InvariantCulture, Tr("ui.command.group_empty"), digit));
                return true;
            case DigitAction.SelectFirstHint:
                _host?.ShowToast(string.Format(CultureInfo.InvariantCulture, Tr("ui.command.group_select_first"), digit));
                return true;
            default:
                return false;
        }
    }

    /// <summary>A group key or button: selects the group; the same group twice in a row moves the camera to it.</summary>
    public bool PressGroup(int number)
    {
        ulong now = Time.GetTicksMsec();
        bool twice = _lastGroupKey == number && now - _lastGroupMs <= DoubleTapMs;
        _lastGroupKey = number;
        _lastGroupMs = now;
        if (!RecallGroup(number))
        {
            _host?.ShowToast(string.Format(CultureInfo.InvariantCulture, Tr("ui.command.group_empty"), number));
            return false;
        }

        if (twice)
        {
            CenterOnSelection();
        }

        return true;
    }

    private static int DigitOf(Key key) => key >= Key.Key1 && key <= Key.Key9 ? (int)key - (int)Key.Key0 : 0;

    private bool OnMouseButton(InputEventMouseButton button)
    {
        if (button.ButtonIndex == MouseButton.Left)
        {
            return button.Pressed ? OnLeftPress(button) : OnLeftRelease(button);
        }

        if (button.ButtonIndex != MouseButton.Right)
        {
            return false;
        }

        if (!button.Pressed)
        {
            return OnRightRelease(button);
        }

        // On macOS Ctrl+left click comes as a right click with Ctrl held: on a fighter it is the Ctrl+click that toggles its squad.
        if ((button.CtrlPressed || button.MetaPressed) && PickFighter(button.Position) != EntityId.None)
        {
            return SelectAt(button.Position, ClickModifier.ToggleSquad);
        }

        if (_selected.Count == 0)
        {
            // No fighters selected (the chief selected, or nobody): the right click is the chief's (step 2 wave 2.7, P-257).
            return ChiefAct?.Invoke(button.Position) == true;
        }

        // UI v2 wave 6: the order waits for the release; held still, the button opens the ring of orders instead.
        return OnRightPress(button);
    }

    // A press on a fighter or the chief, or anywhere while the player has fighters or a selection, may become a box: it is held back
    // until the release. Otherwise the press goes on to the resident picker at once.
    private bool OnLeftPress(InputEventMouseButton button)
    {
        bool onFighter = PickFighter(button.Position) != EntityId.None;
        if (button.DoubleClick && onFighter && SelectSameTypeAt(button.Position, button.ShiftPressed || button.CtrlPressed || button.MetaPressed))
        {
            _dragging = false;
            return true;
        }

        if (!onFighter && _squad.Count == 0 && !HasSelection && !IsHeroAt(button.Position))
        {
            _dragging = false;
            return false;
        }

        _dragging = true;
        _boxing = false;
        _dragModifier = ModifierOf(button);
        _dragStart = _dragNow = button.Position;
        return true;
    }

    private bool OnLeftRelease(InputEventMouseButton button)
    {
        if (!_dragging)
        {
            return false;
        }

        _dragging = false;
        _dragNow = button.Position;
        ClickModifier modifier = _dragModifier;
        if (_boxing)
        {
            _boxing = false;
            bool add = modifier is ClickModifier.Toggle or ClickModifier.ToggleSquad;
            if (SelectBox(RectOf(_dragStart, _dragNow), add) == 0 && !add)
            {
                ClearSelection();
            }

            return true;
        }

        if (SelectAt(button.Position, modifier))
        {
            return true;
        }

        // The ground (or a resident, a resource): the left button only selects — it drops the selection (Shift, Ctrl, Cmd keep it) and
        // the resident picker gets the click; nobody walks (step 2 wave 2.7, P-257).
        if (modifier == ClickModifier.Replace)
        {
            ClearSelection();
        }

        GroundClick?.Invoke(button.Position);
        return true;
    }

    private bool OnMotion(InputEventMouseMotion motion)
    {
        if (!_dragging)
        {
            return false;
        }

        _dragNow = motion.Position;
        if (!_boxing && _dragStart.DistanceTo(_dragNow) >= DragThreshold)
        {
            _boxing = true;
        }

        return false;
    }

    private static Rect2 RectOf(Vector2 a, Vector2 b) => new(new Vector2(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)), (a - b).Abs());
}
