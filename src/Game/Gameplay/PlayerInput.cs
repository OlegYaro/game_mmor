using Core.Entities;
using Core.Fog;
using Core.Heroes;
using Core.Pathfinding;
using Core.Sim;
using Core.WorldGen;
using Game.Sim;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Turns the player's keyboard and mouse into hero commands (FR-HERO-01, FR-HERO-02): WASD steer the hero along the screen
/// directions of the isometric view (physical keys, so the Russian layout works; since wave 1a the arrows are the camera's and
/// a steered hero brings the camera back to itself), Shift sprints, a left click
/// on the ground walks there and a click on a tree, stone or berry bush gathers it; since 30.10.2026 the right click does the
/// same while no fighter is selected. It sends commands through
/// <see cref="SimulationHost.Send"/> only and shows why an order was refused or why the hero stopped as a toast.
/// </summary>
public partial class PlayerInput : Node
{
    /// <summary>Tiles ahead the keyboard steering aims at (the farthest walkable one up to this is used).</summary>
    public const int SteerLookahead = 3;

    /// <summary>Seconds between repeated steering orders while a key is held.</summary>
    public const double SteerInterval = 0.1;

    /// <summary>Seconds a clicked tree shakes at once, before the hero reaches it (wave 1a).</summary>
    public const double TreePokeSeconds = 0.6;

    /// <summary>The ring that answers a click at once (wave 1a); null without a world view.</summary>
    public OrderPulse? Pulse { get; set; }

    /// <summary>The trees' reactions: a clicked tree shakes at once (wave 1a); null without a world view.</summary>
    public TreeEffects? Trees { get; set; }

    private SimulationHost? _host;
    private WorldView? _view;
    private GameInputState _state = new();
    private bool _steering;
    private Vector2I _lastDirection;
    private bool _lastSprint;
    private Vector2I _lastTarget = new(-1, -1);
    private double _sinceOrder;
    private long _clickTick = -1;
    private long _seenTick = -1;
    private HeroStopReason _seenStop = HeroStopReason.None;
    private bool _handsOffHinted;

    /// <summary>Connects the input to the game.</summary>
    public void Bind(SimulationHost host, WorldView view, GameInputState state)
    {
        _host = host;
        _view = view;
        _state = state;
    }

    /// <summary>
    /// Tile direction for the pressed screen directions: up is (−1,−1), right (1,−1), down (1,1), left (−1,1) in tile
    /// coordinates (the isometric projection turns the tile axes 45° on screen). Opposite keys cancel; each axis is clamped to −1..1.
    /// </summary>
    public static Vector2I TileDirection(bool up, bool down, bool left, bool right)
    {
        int dx = 0;
        int dy = 0;
        if (up)
        {
            dx--;
            dy--;
        }

        if (down)
        {
            dx++;
            dy++;
        }

        if (left)
        {
            dx--;
            dy++;
        }

        if (right)
        {
            dx++;
            dy--;
        }

        return new Vector2I(Math.Clamp(dx, -1, 1), Math.Clamp(dy, -1, 1));
    }

    // 30.10.2026 (no command mode): the right button steers the hero too, as long as no fighter is selected (with a selection
    // CommandMode takes the right click for its order first and this handler never sees it).
    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right } click && ClickAt(click.Position))
        {
            GetViewport().SetInputAsHandled();
        }
    }

    /// <summary>
    /// A click on the map at a viewport position: the hero gathers the resource, opens the chest or ruins there, or walks to the
    /// ground tile (Shift held: sprinting). False when the hero cannot act now (build mode, a menu, the hero out of the
    /// player's hands) or nothing is there; <see cref="CommandMode"/> calls it for a ground click it held back for a box.
    /// </summary>
    public bool ClickAt(Vector2 position)
    {
        if (!CanAct(out CoreSimulation? sim, out WorldView? view))
        {
            return false;
        }

        // A resource sprite rises above its tile, so its crown can lie over the map edge or over a ground tile further back:
        // ask for the resource, chest or ruins under the point first (the hero gathers or walks up and opens, K1), then for
        // the ground tile.
        bool sprint = Input.IsPhysicalKeyPressed(Key.Shift);
        if (WorldPicker.TryPickTarget(view, position, out int rx, out int ry, out bool point))
        {
            _host!.Send(point ? new OpenPointOfInterestCommand(rx, ry) : new GatherCommand(rx, ry));
            Answer(sim, rx, ry, target: true);

            // Wave 4: a place of power says what guards it, what the fight looks like and what it pays, as the hero sets out.
            if (point && sim.World is { } world && world.Pois.TryFind(rx, ry, out int index) && Core.Loot.LairSites.IsLair(sim, index))
            {
                _host.ShowToast(Game.Ui.LairText.Card(this, sim, index));
            }
        }
        else if (WorldPicker.TryPickTile(view, position, out int x, out int y))
        {
            _host!.Send(new MoveHeroCommand(x, y, sprint));
            Answer(sim, x, y, target: false);
        }
        else
        {
            return false;
        }

        _steering = false;
        _clickTick = sim.Tick;
        return true;
    }

    public override void _Process(double delta)
    {
        if (_host is not { IsRunning: true })
        {
            return;
        }

        CoreSimulation sim = _host.Simulation;
        ReportHero(sim);
        bool typing = GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit;
        // Wave 1a (CTRL-011): W, A, S and D steer the hero and nothing else; the arrows are the camera's.
        Vector2I direction = typing ? Vector2I.Zero : TileDirection(
            Input.IsPhysicalKeyPressed(Key.W),
            Input.IsPhysicalKeyPressed(Key.S),
            Input.IsPhysicalKeyPressed(Key.A),
            Input.IsPhysicalKeyPressed(Key.D));
        if (!CanAct(out _, out _) || typing)
        {
            HintHandsOff(direction != Vector2I.Zero);
            ReleaseSteering();
            return;
        }

        _handsOffHinted = false;
        if (direction == Vector2I.Zero)
        {
            ReleaseSteering();
            return;
        }

        // The camera looked elsewhere (the edge, the middle button, the arrows): it glides back, so the hero never walks off the screen.
        _view!.Camera.ResumeFollow();

        bool sprint = Input.IsPhysicalKeyPressed(Key.Shift);
        _sinceOrder += delta;
        bool changed = direction != _lastDirection || sprint != _lastSprint || !_steering;
        if (!changed && _sinceOrder < SteerInterval)
        {
            return;
        }

        _lastDirection = direction;
        _lastSprint = sprint;
        _sinceOrder = 0;
        if (!TryFindSteerTarget(sim, direction, out Vector2I target))
        {
            return;
        }

        bool idle = sim.World!.Heroes.TryGet(sim.World.HeroEntity, out Hero hero) && hero.Activity == HeroActivity.Idle;
        if (changed || target != _lastTarget || idle)
        {
            _host.Send(new MoveHeroCommand(target.X, target.Y, sprint));
            _lastTarget = target;
        }

        _steering = true;
    }

    // Wave 1a (plan §2.J item 6): the click is answered at once, before the next tick and on the pause too — a spreading ring
    // (with a cross-hair on a target), the knock of the order, and a clicked tree shakes; the hero's marker follows from Core.
    private void Answer(CoreSimulation sim, int x, int y, bool target)
    {
        int height = WorldArt.TryGetShared(out WorldArt art, out _) ? EntityMotion.HeightAt(sim.World!, art, x, y) : 0;
        Pulse?.Show(x, y, height, target);
        if (target)
        {
            Trees?.Poke(x, y, TreePokeSeconds);
        }

        Game.Sound.UiSounds.Play(Game.Sound.AudioEventKeys.OrderTarget);
    }

    // WASD while the hero sits in the shelter or commands its raid from afar: a toast once per such spell says what moves the
    // camera now (WASD wait for the hero; they never pan).
    private void HintHandsOff(bool pressed)
    {
        if (!pressed || _handsOffHinted || !_state.HeroHandsOff || _host is not { IsRunning: true, InputBlocked: false } || _state.WorldInputBlocked)
        {
            return;
        }

        _handsOffHinted = true;
        _host.ShowToast("ui.hint.hero_hands_off");
    }

    // The player's orders reach the world only while a game runs, no menu or modal panel is open, build mode is off and the
    // hero is in the player's hands (not in the shelter, not commanding its raid from afar).
    private bool CanAct(out CoreSimulation sim, out WorldView view)
    {
        sim = null!;
        view = null!;
        if (_host is not { IsRunning: true, InputBlocked: false } || _view is null || _state.BuildModeActive || _state.WorldInputBlocked || _state.HeroHandsOff)
        {
            return false;
        }

        sim = _host.Simulation;
        view = _view;
        return sim.World is not null && view.IsBound && sim.World.HeroEntity != EntityId.None;
    }

    private void ReleaseSteering()
    {
        if (_steering && _host is { IsRunning: true })
        {
            _host.Send(new StopHeroCommand());
        }

        _steering = false;
        _lastDirection = Vector2I.Zero;
        _lastTarget = new Vector2I(-1, -1);
    }

    // Farthest walkable explored tile in the steering direction (up to the lookahead); a diagonal that is blocked
    // slides along one axis.
    private static bool TryFindSteerTarget(CoreSimulation sim, Vector2I direction, out Vector2I target)
    {
        target = default;
        GameWorld world = sim.World!;
        if (!sim.Positions.TryGet(world.HeroEntity, out Position position))
        {
            return false;
        }

        PassabilityGrid grid = world.Pathfinder.Grid;
        Span<Vector2I> candidates = stackalloc Vector2I[3];
        int count = 0;
        candidates[count++] = direction;
        if (direction.X != 0 && direction.Y != 0)
        {
            candidates[count++] = new Vector2I(direction.X, 0);
            candidates[count++] = new Vector2I(0, direction.Y);
        }

        for (int c = 0; c < count; c++)
        {
            for (int k = SteerLookahead; k >= 1; k--)
            {
                int x = position.TileX + (candidates[c].X * k);
                int y = position.TileY + (candidates[c].Y * k);
                if (grid.IsPassable(x, y) && world.Fog.GetState(x, y) != Core.Fog.FogState.Unknown)
                {
                    target = new Vector2I(x, y);
                    return true;
                }
            }
        }

        return false;
    }

    // Toasts for refused clicks and for stops the player should know about; looks at the hero once per tick.
    private void ReportHero(CoreSimulation sim)
    {
        if (sim.Tick == _seenTick || sim.World is not { } world || !world.Heroes.TryGet(world.HeroEntity, out Hero hero))
        {
            return;
        }

        if (_seenTick < 0 || sim.Tick < _seenTick)
        {
            _seenStop = hero.LastStop;
            _clickTick = -1;
        }

        _seenTick = sim.Tick;
        if (_clickTick >= 0 && sim.Tick > _clickTick)
        {
            _clickTick = -1;
            string? key = hero.LastOrder switch
            {
                HeroOrderResult.OutsideMap => "hero.order.outside_map",
                HeroOrderResult.Unexplored => "hero.order.unexplored",
                HeroOrderResult.Impassable => "hero.order.impassable",
                HeroOrderResult.Unreachable => "hero.order.unreachable",
                // Wave 3 (К15): a bush in a season without berries says why.
                HeroOrderResult.NoResource when !Core.Economy.Seasons.CanForage(sim) => "hero.order.no_berries_season",
                HeroOrderResult.NoResource => "hero.order.no_resource",
                HeroOrderResult.NoPointOfInterest => "hero.order.no_poi",
                HeroOrderResult.AlreadyOpened => "hero.order.already_opened",
                _ => null,
            };
            if (key is not null)
            {
                _host!.ShowToast(key);
            }
        }

        if (hero.LastStop != _seenStop)
        {
            _seenStop = hero.LastStop;
            string? key = hero.LastStop switch
            {
                HeroStopReason.PathBlocked => "hero.stop.path_blocked",
                HeroStopReason.BackpackFull => "hero.stop.backpack_full",
                HeroStopReason.NoResource => "hero.stop.no_resource",
                _ => null,
            };
            if (key is not null)
            {
                _host!.ShowToast(key);
            }
        }
    }
}
