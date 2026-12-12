using System.Globalization;
using Core.Combat;
using Core.Entities;
using Core.Sim;
using Game.Battle;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>The ring of orders at the cursor as <see cref="CommandMode"/> sees it (the game root hands it the <c>OrderRing</c>).</summary>
public interface IOrderRing
{
    /// <summary>True while the ring is open.</summary>
    bool IsOpen { get; }

    /// <summary>Opens the ring around the viewport point <paramref name="pointer"/>; <paramref name="byHold"/> when the right button is held.</summary>
    void Open(Vector2 pointer, bool byHold);

    /// <summary>Closes the ring.</summary>
    void Close();
}

/// <summary>
/// Where an order of the ring would lead, for the overlay to light on the map while the order is pointed at (UI v2 wave 6, mockup 09:
/// the wall's places as diamonds and a dashed line to them, the enemy's cross-hair, the hero).
/// </summary>
/// <param name="Kind">How the line is drawn (a move, an attack, a follow).</param>
/// <param name="To">The goal, in world pixels.</param>
/// <param name="Places">The tiles the fighters take (a wall's or a tower's places), in world pixels; empty otherwise.</param>
/// <param name="Label">The words at the goal («Стена · мест 6 из 6»), or empty.</param>
public sealed record RingTarget(CombatOrderKind Kind, Vector2 To, IReadOnlyList<Vector2> Places, string Label);

/// <summary>
/// UI v2 wave 6 (FINAL-SPEC §5.7, scheme B B03): the orders of the ring and their keys. Every order is one the simulation already has and is
/// given with the command of its key (<see cref="RunOrder"/>): hold, release and follow as the city's H, R, G; attack, go round and fall back
/// as the squads' Q, E, X (<see cref="OrderSquads"/>); onto the wall — in the city a station on the player's nearest wall (as a right click
/// on it), in a battle the squads' T; to the tower a station on the nearest tower (Y). The ring opens with Z or by holding the right button
/// with fighters selected (a short right click still orders by what lies under the cursor).
/// </summary>
public partial class CommandMode
{
    /// <summary>Milliseconds the right button is held still before the ring of orders opens (FINAL-SPEC §5.7: «удержание ПКМ»).</summary>
    public const ulong RingHoldMs = 280;

    private bool _rightHeld;
    private Vector2 _rightAt;
    private ulong _rightMs;

    /// <summary>The ring of orders (set by the game root); null without one.</summary>
    public IOrderRing? Ring { get; set; }

    /// <summary>The target of the order pointed at on the ring (the overlay lights it), or null.</summary>
    public RingTarget? RingPreview { get; private set; }

    /// <summary>The input context of the keys now: the battle's in the battle mode, else the city's.</summary>
    public KeyContext KeyContextNow => _state.BattleActive ? KeyContext.Battle : KeyContext.City;

    /// <summary>Q13 (UX-05): the context of the key sheet (F1): the map's while the world map is open, else <see cref="KeyContextNow"/>.</summary>
    public KeyContext SheetContext => _state.KeyContext;

    /// <summary>Q13 (UX-05): true while the build mode owns the mouse (the sheet shows its keys then).</summary>
    public bool BuildModeOn => _state.BuildModeActive;

    /// <summary>
    /// Q19 (UX-27): a right click on the minimap sends the selected fighters to tile (<paramref name="x"/>, <paramref name="y"/>),
    /// like a right click on the ground (Core checks the tile). Without fighters selected, or while the build mode owns the mouse,
    /// it says what to do and sends nothing.
    /// </summary>
    public bool OrderToTile(int x, int y)
    {
        if (!Running || _state.BuildModeActive)
        {
            return false;
        }

        if (_selected.Count == 0)
        {
            _host!.ShowToast("ui.command.select_first");
            return false;
        }

        _host!.Send(UnitOrderCommand.Move(new UnitSelection(_selected), (y * _host.Simulation.World!.Size) + x));
        (int px, int py) = Core.Geometry.IsoProjection.TileCenter(x, y);
        Flash(new Vector2(px, py), CombatOrderKind.Move);
        return true;
    }

    /// <summary>The orders the ring offers now, in ring order (<see cref="RingOrders.For"/>; a key shows where the key table gives one).</summary>
    public IReadOnlyList<string> RingActions => RingOrders.For(KeyContextNow);

    /// <summary>The key of <paramref name="action"/> now («H»), or empty.</summary>
    public string KeyOf(string action) => RingOrders.KeyOf(KeyTable.Shared, KeyContextNow, action) ?? string.Empty;

    /// <summary>Why <paramref name="action"/> cannot be given now (a translation key), or null when it can.</summary>
    public string? WhyNot(string action)
    {
        if (!Running || _selected.Count == 0)
        {
            return "ui.command.select_first";
        }

        return RingOrders.WhyNot(_host!.Simulation, _selected, action, _state.BattleActive, Theatre?.Invoke()) is { } why ? RingOrders.RefusalKey(why) : null;
    }

    /// <summary>Opens the ring of orders at the mouse, or closes it when open; true when there was a selection to order.</summary>
    public bool ToggleRing()
    {
        if (Ring is null || _selected.Count == 0)
        {
            return false;
        }

        if (Ring.IsOpen)
        {
            Ring.Close();
        }
        else
        {
            Ring.Open(_mouse, byHold: false);
        }

        return true;
    }

    /// <summary>Gives the selection order <paramref name="action"/> of the ring with the command of its key; true when there was a selection.</summary>
    public bool RunOrder(string action)
    {
        if (!Running || _selected.Count == 0)
        {
            _host?.ShowToast("ui.command.select_first");
            return false;
        }

        bool battle = _state.BattleActive;
        switch (action)
        {
            case RingOrders.Hold:
                return Hold();
            case RingOrders.Release:
                return Release();
            case RingOrders.Follow:
                return Follow();
            case RingOrders.Attack:
                return OrderSquads(SquadOrderKind.Attack, false);
            case RingOrders.Flank:
                return OrderSquads(SquadOrderKind.Flank, false);
            case RingOrders.Retreat:
                return OrderSquads(SquadOrderKind.Retreat, false);
            case RingOrders.Wall when battle:
                return OrderSquads(SquadOrderKind.TakeWall, false);
            case RingOrders.Wall:
                return StationOn(RingOrders.WallKind);
            case RingOrders.Tower:
                return StationOn(RingOrders.TowerKind);
            case RingOrders.Await:
                return AwaitSign();
            default:
                return false;
        }
    }

    private readonly List<EntityId> _awaiting = [];

    /// <summary>The regiments the player told to wait for the sign (wave 4.7, A3-24): how many are still standing held.</summary>
    public int AwaitingCount => Running && _host!.Simulation.World is { } world && _awaiting.Count > 0 ? BattleOrders.SquadsOf(world, _awaiting).Count : 0;

    /// <summary>
    /// «Ждать моего знака» of the ring (wave 4.7, A3-24): the selected fighters hold, and stay noted as waiting until <see cref="GiveSign"/> sends
    /// their regiments at the enemy together. True when there was a selection.
    /// </summary>
    public bool AwaitSign()
    {
        if (!Running || _selected.Count == 0)
        {
            return false;
        }

        foreach (EntityId fighter in _selected)
        {
            if (!_awaiting.Contains(fighter))
            {
                _awaiting.Add(fighter);
            }
        }

        _host!.ShowToast(Tr("ui.sign.await_toast"));
        return Hold();
    }

    /// <summary>
    /// «Знак!» (wave 4.7, A3-24): every regiment that waited for the sign attacks the nearest enemy regiment, with one <c>squad_order</c> each, and
    /// the waiting ends. False (with a toast) when nobody waits.
    /// </summary>
    public bool GiveSign()
    {
        if (!Running || _host!.Simulation.World is not { } world)
        {
            return false;
        }

        IReadOnlyList<SquadRecord> squads = BattleOrders.SquadsOf(world, _awaiting);
        int sent = 0;
        foreach (SquadRecord squad in squads)
        {
            (SquadOrderCommand? command, _) = BattleOrders.Order(_host.Simulation, squad, SquadOrderKind.Attack, Theatre?.Invoke(), false);
            if (command is not null)
            {
                _host.Send(command);
                sent++;
            }
        }

        _awaiting.Clear();
        if (sent == 0)
        {
            _host.ShowToast(Tr("ui.sign.nobody"));
            return false;
        }

        OrderSent?.Invoke();
        return true;
    }

    /// <summary>The right button pressed and dragged (start, now) in screen pixels, or null while it is not a drag; the overlay draws the line's arrow on it.</summary>
    public (Vector2 From, Vector2 To)? FaceDrag =>
        _rightHeld && _mouse.DistanceTo(_rightAt) >= DragThreshold * 2 ? (_rightAt, _mouse) : null;

    // Wave 4.7 (A3-24): the right button dragged — the selected fighters stand in ranks at the tile pressed, the front facing the tile
    // released on (GestureRules). False when the drag gave no line (a bigger selection, no facing, a pick that failed): the plain order follows.
    private bool FaceAt(Vector2 from, Vector2 to)
    {
        int x = 0;
        int y = 0;
        int tx = 0;
        int ty = 0;
        if (_view is null || _selected.Count == 0 || _selected.Count > GestureRules.MaxLine || _host!.Simulation.World is not { } world
            || !WorldPicker.TryPickStandTile(_view, from, out x, out y) || !WorldPicker.TryPickTile(_view, to, out tx, out ty))
        {
            return false;
        }

        (int X, int Y) face = GestureRules.Step(tx - x, ty - y);
        if (face == (0, 0))
        {
            return false;
        }

        CoreSimulation sim = _host.Simulation;
        EntityId[] units = [.. _selected.Where(e => sim.Positions.Has(e))];
        if (units.Length == 0)
        {
            return false;
        }

        IReadOnlyList<(int X, int Y)> slots = GestureRules.LineSlots(x, y, face, units.Length);
        (int X, int Y)[] at = [.. units.Select(e => sim.Positions.TryGet(e, out Position p) ? (p.TileX, p.TileY) : (x, y))];
        int[] slotOf = GestureRules.Assign(at, slots, face);
        for (int i = 0; i < units.Length; i++)
        {
            (int sx, int sy) = slots[slotOf[i]];
            sx = Math.Clamp(sx, 0, world.Size - 1);
            sy = Math.Clamp(sy, 0, world.Size - 1);
            _host.Send(UnitOrderCommand.Move(new UnitSelection([units[i]]), (sy * world.Size) + sx));
        }

        Flash(_view.Camera.ScreenToWorld(from), CombatOrderKind.Move);
        return true;
    }

    /// <summary>
    /// The words of what the selection does now (the ring's centre «сейчас: держат»): the order most of the selected squads carry, else the
    /// order most of the selected fighters carry, else «без приказа».
    /// </summary>
    public string NowText() => Tr(Dominant().TextKey);

    /// <summary>The order of the ring the selection carries out now (the group panel lights it), or null.</summary>
    public string? CurrentAction() => Dominant().Action;

    // The order most of the selected squads carry, else most of the selected fighters: the ring's order and the words of it.
    private (string? Action, string TextKey) Dominant()
    {
        if (!Running || _host!.Simulation.World is not { } world || _selected.Count == 0)
        {
            return (null, "ui.ring.now.none");
        }

        IReadOnlyList<SquadRecord> squads = BattleOrders.SquadsOf(world, _selected);
        if (squads.Count > 0 && squads.GroupBy(s => s.Order.Kind).OrderByDescending(g => g.Count()).First().Key is var squadOrder && squadOrder != SquadOrderKind.None)
        {
            string? action = squadOrder switch
            {
                SquadOrderKind.Attack => RingOrders.Attack,
                SquadOrderKind.Hold => RingOrders.Hold,
                SquadOrderKind.Retreat => RingOrders.Retreat,
                SquadOrderKind.Flank => RingOrders.Flank,
                SquadOrderKind.TakeWall => RingOrders.Wall,
                _ => null,
            };
            return (action, BattleOrders.OrderKey(squadOrder));
        }

        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (SquadMember m in _squad)
        {
            if (_selected.Contains(m.Entity))
            {
                string key = !m.HasOrder ? "none" : m.Order.Kind switch
                {
                    CombatOrderKind.Hold => "hold",
                    CombatOrderKind.Attack => "attack",
                    CombatOrderKind.Follow => "follow",
                    CombatOrderKind.Retreat => "retreat",
                    _ => "move",
                };
                counts[key] = counts.GetValueOrDefault(key) + 1;
            }
        }

        string most = counts.Count == 0 ? "none" : counts.OrderByDescending(c => c.Value).ThenBy(c => c.Key, StringComparer.Ordinal).First().Key;
        string? ring = most switch
        {
            "hold" => RingOrders.Hold,
            "attack" => RingOrders.Attack,
            "follow" => RingOrders.Follow,
            "retreat" => RingOrders.Retreat,
            _ => null,
        };
        return (ring, "ui.ring.now." + most);
    }

    /// <summary>Lights on the map where <paramref name="action"/> would lead (null clears it); returns the target.</summary>
    public RingTarget? PreviewOrder(string? action)
    {
        RingPreview = action is null ? null : TargetOf(action);
        return RingPreview;
    }

    /// <summary>The middle of the selected fighters' bodies on the screen (the ring's lines start there), or null without a selection.</summary>
    public Vector2? SelectionMiddle()
    {
        if (_view is null || _selected.Count == 0)
        {
            return null;
        }

        Vector2 sum = Vector2.Zero;
        int n = 0;
        foreach (SquadMember m in _squad)
        {
            if (_selected.Contains(m.Entity))
            {
                sum += ScreenOf(m);
                n++;
            }
        }

        return n > 0 ? sum / n : null;
    }

    // Where an order leads: the places of the nearest wall or tower, the nearest enemy squad's leader, the hero.
    private RingTarget? TargetOf(string action)
    {
        if (!Running || _host!.Simulation is not { World: { } world } sim || _selected.Count == 0 || WhyNot(action) is not null)
        {
            return null;
        }

        switch (action)
        {
            case RingOrders.Wall or RingOrders.Tower:
                bool tower = action == RingOrders.Tower;
                EntityId building = RingOrders.NearestDefense(sim, RingOrders.Middle(sim, _selected), tower ? RingOrders.TowerKind : RingOrders.WallKind);
                if (_state.BattleActive && !tower)
                {
                    IReadOnlyList<SquadRecord> squads = BattleOrders.SquadsOf(world, _selected);
                    building = squads.Select(s => BattleOrders.NearestWall(sim, world, s, Theatre?.Invoke())).FirstOrDefault(b => b != EntityId.None);
                }

                if (building == EntityId.None || !world.Buildings.TryGet(building, out Core.Buildings.Building b))
                {
                    return null;
                }

                CommandOrders.PlanStation(sim, new UnitSelection(_selected), building, out List<(EntityId Unit, int Tile)> places, out _);
                List<Vector2> points = [.. places.Select(p => TileFeet(p.Tile % world.Size, p.Tile / world.Size))];
                string label = string.Format(CultureInfo.InvariantCulture, Tr(tower ? "ui.ring.target.tower" : "ui.ring.target.wall"), places.Count, _selected.Count);
                return new RingTarget(CombatOrderKind.Move, points.Count > 0 ? points[points.Count / 2] : TileFeet(b.X, b.Y), points, label);
            case RingOrders.Attack or RingOrders.Flank:
                foreach (SquadRecord own in BattleOrders.SquadsOf(world, _selected))
                {
                    int enemy = BattleOrders.NearestEnemySquad(sim, world, own);
                    SquadRecord? foe = world.Combat.Squads.FirstOrDefault(s => s.Id == enemy);
                    if (foe is not null && sim.Positions.TryGet(foe.Leader, out Position at))
                    {
                        return new RingTarget(CombatOrderKind.Attack, FeetOf(at), [], string.Empty);
                    }
                }

                return null;
            case RingOrders.Follow:
                EntityId hero = Hero;
                return hero != EntityId.None && sim.Positions.TryGet(hero, out Position heroAt)
                    ? new RingTarget(CombatOrderKind.Follow, DrawnFeet?.Invoke(hero) ?? FeetOf(heroAt), [], Tr("ui.ring.target.hero"))
                    : null;
            default:
                return null;
        }
    }

    private Vector2 TileFeet(int x, int y)
    {
        int half = Position.UnitsPerTile / 2;
        return FeetOf(new Position((x * Position.UnitsPerTile) + half, (y * Position.UnitsPerTile) + half));
    }

    // A station on the player's nearest wall or tower (the command of a right click on it); a toast when nobody gets a place up there.
    private bool StationOn(string kind)
    {
        CoreSimulation sim = _host!.Simulation;
        EntityId building = RingOrders.NearestDefense(sim, RingOrders.Middle(sim, _selected), kind);
        if (building == EntityId.None || sim.World is not { } world || !world.Buildings.TryGet(building, out Core.Buildings.Building b))
        {
            _host.ShowToast(Tr(kind == RingOrders.TowerKind ? "ui.ring.refused.no_tower" : "ui.squad.refused.no_wall"));
            return true;
        }

        CommandOrders.PlanStation(sim, new UnitSelection(_selected), building, out List<(EntityId Unit, int Tile)> places, out List<EntityId> rest);
        _host.Send(new CommandStationCommand(new UnitSelection(_selected), building));
        if (rest.Count > 0)
        {
            _host.ShowToast(places.Count == 0
                ? (kind == RingOrders.TowerKind ? "ui.command.tower_full" : "ui.command.wall_full")
                : string.Format(CultureInfo.InvariantCulture, Tr("ui.command.station_full"), rest.Count));
        }

        Flash(TileFeet(b.X, b.Y), CombatOrderKind.Move);
        return true;
    }

    // The right button pressed with a selection: held still for RingHoldMs it opens the ring; released sooner it orders as before.
    private bool OnRightPress(InputEventMouseButton button)
    {
        if (Ring is null)
        {
            if (!OrderAt(button.Position))
            {
                _host!.ShowToast("hero.order.unreachable");
            }

            return true;
        }

        _rightHeld = true;
        _rightAt = button.Position;
        _rightMs = Time.GetTicksMsec();
        return true;
    }

    private bool OnRightRelease(InputEventMouseButton button)
    {
        if (!_rightHeld)
        {
            return false;
        }

        _rightHeld = false;
        Vector2 pull = button.Position - _rightAt;
        if (GestureRules.IsDrag((int)pull.X, (int)pull.Y, (int)(DragThreshold * 2)) && FaceAt(_rightAt, button.Position))
        {
            return true;
        }

        if (!OrderAt(_rightAt))
        {
            _host!.ShowToast("hero.order.unreachable");
        }

        return true;
    }

    // Called every frame: a right button held still long enough opens the ring where it was pressed.
    private void WatchRightHold()
    {
        if (!_rightHeld)
        {
            return;
        }

        if (_selected.Count == 0 || Ring is null)
        {
            _rightHeld = false;
            return;
        }

        if (_mouse.DistanceTo(_rightAt) > DragThreshold * 2)
        {
            return;
        }

        if (Time.GetTicksMsec() - _rightMs >= RingHoldMs && Input.IsMouseButtonPressed(MouseButton.Right))
        {
            _rightHeld = false;
            Ring.Open(_rightAt, byHold: true);
        }
    }
}
