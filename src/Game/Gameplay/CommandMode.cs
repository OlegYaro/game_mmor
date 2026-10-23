using Core.Combat;
using Core.Entities;
using Core.Heroes;
using Core.Raids;
using Core.Sim;
using Game.Sim;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>An order marker for the command overlay (<see cref="CommandMode.CollectGhosts"/>): a line from a fighter to its goal.</summary>
/// <param name="From">The fighter's body, in world pixels.</param>
/// <param name="To">The goal, in world pixels (equals <paramref name="From"/> for a hold).</param>
/// <param name="Kind">What the order is.</param>
/// <param name="Pending">True for an order still waiting in the command queue (given while the game is paused).</param>
/// <param name="Selected">True when the fighter is selected.</param>
public readonly record struct OrderGhost(Vector2 From, Vector2 To, CombatOrderKind Kind, bool Pending, bool Selected);

/// <summary>
/// Command mode of the world input (FR-WAR-02, FR-WAR-14, FR-UI-11; <c>docs/research/command-mode.md</c>, ADR 0014): the
/// left button picks fighters of the player's squad (a click, or a box; Shift adds), the right button sends them (the ground:
/// <see cref="CommandMoveCommand"/>, an enemy: <see cref="CommandAttackCommand"/>), H holds, R releases, G follows the hero,
/// Ctrl+digit stores a group and the digit recalls it, Tab switches between the hero and command modes. A raid alarm
/// switches to command mode and its end switches back. The selection is interface state: only ready lists of ids go into
/// the commands, built from the snapshot <see cref="CommandOrders.CollectSquad"/>, so an order given while the game is paused
/// waits in the simulation's queue as it is.
/// </summary>
/// <remarks>
/// Added to <c>GameRoot</c> after the resident picker, so its unhandled input runs first. Everything the player can do with
/// the mouse and keys is a public method too; the smoke test calls those.
/// </remarks>
public partial class CommandMode : Node
{
    /// <summary>World pixels around a fighter's body in which a click picks it.</summary>
    public const float PickRadius = 14f;

    /// <summary>Screen pixels the mouse has to travel before a press becomes a box.</summary>
    public const float DragThreshold = 6f;

    /// <summary>Pixels above the feet at which the body of a fighter is taken (its middle).</summary>
    public const float BodyRise = 9f;

    private readonly List<SquadMember> _squad = [];
    private readonly List<EntityId> _selected = [];
    private readonly Dictionary<int, EntityId[]> _groups = [];
    private SimulationHost? _host;
    private WorldView? _view;
    private GameInputState _state = new();
    private CombatLayer? _combat;
    private CoreSimulation? _sim;
    private bool _alarmSeen;
    private bool _dragging;
    private Vector2 _dragStart;
    private Vector2 _dragNow;
    private bool _boxing;

    /// <summary>The selection changed (the panel redraws).</summary>
    public event Action? SelectionChanged;

    /// <summary>The mode changed.</summary>
    public event Action? ModeChanged;

    /// <summary>The fighters the player can order now (refreshed every frame in command mode, see <see cref="Refresh"/>).</summary>
    public IReadOnlyList<SquadMember> Squad => _squad;

    /// <summary>The selected fighters, in ascending entity order (a subset of <see cref="Squad"/>).</summary>
    public IReadOnlyList<EntityId> Selected => _selected;

    /// <summary>The world view the mode picks on (null before <see cref="Bind"/>).</summary>
    public WorldView? View => _view;

    /// <summary>Current mode.</summary>
    public InputMode Mode => _state.Mode;

    /// <summary>The box being dragged in viewport pixels, or null.</summary>
    public Rect2? DragRect => _boxing ? RectOf(_dragStart, _dragNow) : null;

    /// <summary>Connects the mode to the game.</summary>
    public void Bind(SimulationHost host, WorldView view, GameInputState state, CombatLayer? combat)
    {
        _host = host;
        _view = view;
        _state = state;
        _combat = combat;
    }

    /// <summary>The highest group number (keys 1 to 9).</summary>
    public const int GroupCount = 9;

    /// <summary>Called after the mode changed (the owner moves the camera, closes the build mode).</summary>
    public Action<InputMode>? ModeApplied { get; set; }

    /// <summary>True when the simulation of the host is running.</summary>
    private bool Running => _host is { IsRunning: true };

    /// <summary>Switches the mode. Entering command mode during an alarm sends the hero to the shelter, leaving it brings it out.</summary>
    public void SetMode(InputMode mode)
    {
        if (_state.Mode == mode)
        {
            return;
        }

        _state.Mode = mode;
        _dragging = false;
        _boxing = false;
        if (Running && _host!.Simulation.World is { } world && world.HeroEntity != EntityId.None && AlarmRules.IsOn(_host.Simulation))
        {
            bool sheltered = AlarmRules.IsHeroSheltered(world, world.HeroEntity);
            if (mode == InputMode.Command && !sheltered)
            {
                _host.Send(new HeroShelterCommand(true));
            }
            else if (mode == InputMode.Hero && sheltered)
            {
                _host.Send(new HeroShelterCommand(false));
            }
        }

        if (mode == InputMode.Hero)
        {
            ClearSelection();
        }
        else
        {
            Refresh();
        }

        ModeApplied?.Invoke(mode);
        ModeChanged?.Invoke();
    }

    /// <summary>Tab: hero mode to command mode and back.</summary>
    public void ToggleMode() => SetMode(Mode == InputMode.Command ? InputMode.Hero : InputMode.Command);

    /// <summary>Reads the squad from the simulation and drops selected fighters that left it (died, sheltered, were sent away).</summary>
    public void Refresh()
    {
        if (!Running)
        {
            _squad.Clear();
            ClearSelection();
            return;
        }

        CommandOrders.CollectSquad(_host!.Simulation, _squad);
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

    /// <summary>World point of a fighter's body (feet plus its tile's lift and half its height).</summary>
    public Vector2 BodyOf(Position position)
    {
        Vector2 ground = EntityMotion.GroundPoint(position);
        float lift = 0;
        if (_host?.Simulation.World is { } world && _view?.Chunks.Art is { } art)
        {
            lift = EntityMotion.Lift(world, art, position.TileX, position.TileY);
        }

        return ground + new Vector2(0, -lift - BodyRise);
    }

    /// <summary>Viewport position of a world point.</summary>
    public Vector2 WorldToScreen(Vector2 world) => _view!.Camera.WorldToScreen(world);

    /// <summary>Viewport position of a fighter's body.</summary>
    public Vector2 ScreenOf(SquadMember member) => _view!.Camera.WorldToScreen(BodyOf(member.Position));

    // ---------------------------------------------------------------- selection

    /// <summary>Empties the selection.</summary>
    public void ClearSelection()
    {
        if (_selected.Count > 0)
        {
            _selected.Clear();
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

    /// <summary>Selects the fighter drawn at a viewport position; an empty click clears the selection unless <paramref name="add"/>.</summary>
    /// <returns>True when a fighter was picked.</returns>
    public bool SelectAt(Vector2 screen, bool add)
    {
        EntityId best = EntityId.None;
        float bestDistance = PickRadius * PickRadius;
        Vector2 world = _view!.Camera.ScreenToWorld(screen);
        foreach (SquadMember m in _squad)
        {
            float d = BodyOf(m.Position).DistanceSquaredTo(world);
            if (d <= bestDistance)
            {
                bestDistance = d;
                best = m.Entity;
            }
        }

        if (best == EntityId.None)
        {
            if (!add)
            {
                ClearSelection();
            }

            return false;
        }

        SetSelection([best], add);
        return true;
    }

    /// <summary>Selects exactly these fighters (those still in the squad); with <paramref name="add"/> they join the selection.</summary>
    public void SetSelection(IEnumerable<EntityId> fighters, bool add)
    {
        int cap = MaxUnits;
        var next = new List<EntityId>();
        if (add)
        {
            next.AddRange(_selected);
        }

        foreach (EntityId e in fighters)
        {
            if (InSquad(e) && !next.Contains(e))
            {
                next.Add(e);
            }
        }

        // The squad is in ascending entity order, so sorting by index keeps the selection in that order as well.
        next.Sort((a, b) => a.Index != b.Index ? a.Index.CompareTo(b.Index) : a.Generation.CompareTo(b.Generation));
        if (next.Count > cap)
        {
            next.RemoveRange(cap, next.Count - cap);
        }

        if (!next.SequenceEqual(_selected))
        {
            _selected.Clear();
            _selected.AddRange(next);
            SelectionChanged?.Invoke();
        }
    }

    /// <summary>Most fighters one order names (from the data, 64).</summary>
    public int MaxUnits => _host is { IsRunning: true } ? _host.Simulation.Content.Combat.MaxCommandUnits : 64;

    /// <summary>Ctrl+digit: remembers the selection as group <paramref name="number"/> (1 to 9).</summary>
    public void SaveGroup(int number)
    {
        if (number is >= 1 and <= GroupCount && _selected.Count > 0)
        {
            _groups[number] = [.. _selected];
        }
    }

    /// <summary>A digit: selects group <paramref name="number"/>. Returns false when the group is empty or all its fighters are gone.</summary>
    public bool RecallGroup(int number)
    {
        if (!_groups.TryGetValue(number, out EntityId[]? group))
        {
            return false;
        }

        SetSelection(group, add: false);
        return _selected.Count > 0;
    }

    // ---------------------------------------------------------------- orders

    /// <summary>
    /// Right click at a viewport position: an enemy there is attacked, otherwise the ground tile is the goal of a move.
    /// Returns false when nothing is selected or nothing can be picked there.
    /// </summary>
    public bool OrderAt(Vector2 screen)
    {
        if (!Running || _view is null || _selected.Count == 0)
        {
            return false;
        }

        EntityId enemy = PickEnemy(screen);
        if (enemy != EntityId.None)
        {
            _host!.Send(new CommandAttackCommand(new UnitSelection(_selected), enemy));
            return true;
        }

        if (WorldPicker.TryPickTile(_view, screen, out int x, out int y))
        {
            _host!.Send(new CommandMoveCommand(new UnitSelection(_selected), x, y));
            return true;
        }

        return false;
    }

    /// <summary>H: the selected fighters stand and fight where they are.</summary>
    public bool Hold() => SendToSelected(units => new CommandHoldCommand(units));

    /// <summary>R: the selected fighters drop their orders.</summary>
    public bool Release() => SendToSelected(units => new CommandReleaseCommand(units));

    /// <summary>G: the selected fighters follow the hero (not while the hero sits in the shelter).</summary>
    public bool Follow()
    {
        if (_host?.Simulation.World is not { } world || world.HeroEntity == EntityId.None || AlarmRules.IsHeroSheltered(world, world.HeroEntity))
        {
            return false;
        }

        return SendToSelected(units => new CommandFollowCommand(units));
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
        if (!Running || _selected.Count == 0)
        {
            return false;
        }

        _host!.Send(make(new UnitSelection(_selected)));
        return true;
    }

    // The enemy whose body is nearest to a viewport position, within the pick radius; None without one.
    private EntityId PickEnemy(Vector2 screen)
    {
        if (_combat is null || _view is null)
        {
            return EntityId.None;
        }

        Vector2 world = _view.Camera.ScreenToWorld(screen);
        EntityId best = EntityId.None;
        float bestDistance = PickRadius * PickRadius;
        foreach (EntityId enemy in _combat.Enemies)
        {
            if (_combat.NodeOf(enemy) is not { } node || !node.Visible)
            {
                continue;
            }

            Vector2 body = node.Position + (_combat.SpriteOf(enemy)?.Position ?? Vector2.Zero) + new Vector2(0, -BodyRise);
            float d = body.DistanceSquaredTo(world);
            if (d <= bestDistance)
            {
                bestDistance = d;
                best = enemy;
            }
        }

        return best;
    }

    // ---------------------------------------------------------------- order markers

    /// <summary>
    /// Fills <paramref name="into"/> with the markers of the orders: those the fighters carry (<see cref="SquadMember.Order"/>)
    /// and those still waiting in the queue (given while the game is paused).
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
                Vector2 from = BodyOf(m.Position);
                into.Add(new OrderGhost(from, m.Order.Kind == CombatOrderKind.Hold ? from : to, m.Order.Kind, false, _selected.Contains(m.Entity)));
            }
        }

        foreach (PendingCommand pending in sim.PendingCommands)
        {
            switch (pending.Command)
            {
                case CommandMoveCommand move:
                    AddPending(into, sim, move.Units, CombatOrderKind.Move, move.Y * world.Size + move.X, EntityId.None, world.Size);
                    break;
                case CommandAttackCommand attack:
                    AddPending(into, sim, attack.Units, CombatOrderKind.Attack, -1, attack.Target, world.Size);
                    break;
                case CommandHoldCommand hold:
                    AddPending(into, sim, hold.Units, CombatOrderKind.Hold, -1, EntityId.None, world.Size);
                    break;
            }
        }
    }

    private void AddPending(List<OrderGhost> into, CoreSimulation sim, UnitSelection units, CombatOrderKind kind, int tile, EntityId target, int size)
    {
        if (!TryGoalOf(sim, size, kind, tile, target, out Vector2 to))
        {
            if (kind != CombatOrderKind.Hold)
            {
                return;
            }
        }

        foreach (EntityId unit in units.Units)
        {
            if (TryGetMember(unit, out SquadMember m))
            {
                Vector2 from = BodyOf(m.Position);
                into.Add(new OrderGhost(from, kind == CombatOrderKind.Hold ? from : to, kind, true, _selected.Contains(unit)));
            }
        }
    }

    // World point an order leads to; false for orders without a place (follow, a vanished target).
    private bool TryGoalOf(CoreSimulation sim, int size, CombatOrderKind kind, int tile, EntityId target, out Vector2 to)
    {
        to = default;
        switch (kind)
        {
            case CombatOrderKind.Move when tile >= 0:
                (int px, int py) = Core.Geometry.IsoProjection.TileCenter(tile % size, tile / size);
                to = new Vector2(px, py);
                return true;
            case CombatOrderKind.Attack when sim.Positions.TryGet(target, out Position position):
                to = BodyOf(position);
                return true;
            case CombatOrderKind.Hold:
                return true;
            default:
                return false;
        }
    }

    // ---------------------------------------------------------------- frame and input

    public override void _Process(double delta)
    {
        CoreSimulation? sim = Running ? _host!.Simulation : null;
        if (!ReferenceEquals(sim, _sim))
        {
            // A new game or a load: back to the hero without touching the new simulation.
            _sim = sim;
            _alarmSeen = false;
            _state.Mode = InputMode.Hero;
            _dragging = false;
            _boxing = false;
            _selected.Clear();
            _squad.Clear();
            _groups.Clear();
            ModeApplied?.Invoke(InputMode.Hero);
            SelectionChanged?.Invoke();
            ModeChanged?.Invoke();
        }

        if (sim is null)
        {
            return;
        }

        SyncWithAlarm(AlarmRules.IsOn(sim));
        if (Mode == InputMode.Command)
        {
            Refresh();
        }
    }

    /// <summary>The alarm going on opens command mode, its end closes it (the hero leaves the shelter by itself then).</summary>
    public void SyncWithAlarm(bool alarmOn)
    {
        if (alarmOn == _alarmSeen)
        {
            return;
        }

        _alarmSeen = alarmOn;
        SetMode(alarmOn ? InputMode.Command : InputMode.Hero);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Running || _view is null || _host!.InputBlocked || _state.WorldInputBlocked || _state.BuildModeActive
            || GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit)
        {
            return;
        }

        bool handled = @event switch
        {
            InputEventKey { Pressed: true, Echo: false } key => OnKey(key),
            InputEventMouseButton button when Mode == InputMode.Command => OnMouseButton(button),
            InputEventMouseMotion motion when Mode == InputMode.Command => OnMotion(motion),
            _ => false,
        };
        if (handled)
        {
            GetViewport().SetInputAsHandled();
        }
    }

    private bool OnKey(InputEventKey key)
    {
        if (key.PhysicalKeycode == Key.Tab)
        {
            ToggleMode();
            return true;
        }

        if (Mode != InputMode.Command)
        {
            return false;
        }

        switch (key.PhysicalKeycode)
        {
            case Key.H:
                Hold();
                return true;
            case Key.R:
                Release();
                return true;
            case Key.G:
                if (!Follow())
                {
                    _host!.ShowToast("ui.command.no_follow");
                }

                return true;
        }

        int digit = DigitOf(key.PhysicalKeycode);
        if (digit == 0)
        {
            return false;
        }

        // The digits are speed keys in hero mode; here they are groups (the speed stays on the HUD and +/-).
        if (key.CtrlPressed || key.MetaPressed)
        {
            SaveGroup(digit);
        }
        else
        {
            RecallGroup(digit);
        }

        return true;
    }

    private static int DigitOf(Key key) => key >= Key.Key1 && key <= Key.Key9 ? (int)key - (int)Key.Key0 : 0;

    private bool OnMouseButton(InputEventMouseButton button)
    {
        if (button.ButtonIndex == MouseButton.Left)
        {
            if (button.Pressed)
            {
                _dragging = true;
                _boxing = false;
                _dragStart = _dragNow = button.Position;
                return true;
            }

            if (!_dragging)
            {
                return false;
            }

            _dragging = false;
            _dragNow = button.Position;
            bool add = button.ShiftPressed;
            if (_boxing)
            {
                _boxing = false;
                if (SelectBox(RectOf(_dragStart, _dragNow), add) == 0 && !add)
                {
                    ClearSelection();
                }
            }
            else
            {
                SelectAt(button.Position, add);
            }

            return true;
        }

        if (button.ButtonIndex == MouseButton.Right && button.Pressed)
        {
            if (_selected.Count > 0 && !OrderAt(button.Position))
            {
                _host!.ShowToast("hero.order.unreachable");
            }

            return true;
        }

        return false;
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
