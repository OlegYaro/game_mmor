using Core.Entities;
using Core.Heroes;
using Core.Sim;
using Game.Sim;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// The chief's keys and right click (FR-HERO-01, FR-HERO-02). The owner's rule of 12.12.2026 (P-348, ADR 0041; refines step 2 wave 2.7,
/// P-257): outside the battle mode W, A, S and D walk the chief along the screen directions of the isometric view (physical keys, so the
/// Russian layout works), Shift sprints, and a steered chief brings the camera back to himself; while he is out of the player's hands
/// (the shelter, downed, travelling; <see cref="InputRules.WasdSteersChief"/>) and in the battle mode the keys pan the camera instead
/// (<see cref="WorldCamera.WasdPanEnabled"/>, set here every frame outside the battle, by the battle mode inside it). The arrows, the screen
/// edge and the middle button always pan, F returns to the chief. <see cref="CommandMode"/> hands it the right click when no fighter is
/// selected (<see cref="CommandMode.ChiefAct"/>): on a tree, stone or berry bush the chief gathers it, on a chest or ruins he walks up and
/// opens them, on the ground he walks there (Shift held: sprinting); the left button only selects. While the chief sits in the shelter his
/// click says so and sends nothing. It sends commands through <see cref="SimulationHost.Send"/> only and shows why an order was refused or
/// why the chief stopped as a toast.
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
    private long _clickTick = -1;
    private long _seenTick = -1;
    private HeroStopReason _seenStop = HeroStopReason.None;
    private bool _steering;
    private Vector2I _lastDirection;
    private bool _lastSprint;
    private Vector2I _lastTarget = new(-1, -1);
    private double _sinceOrder;

    /// <summary>
    /// True when W, A, S and D walk the chief now (outside the battle mode, the chief in the player's hands); false when they pan the
    /// camera. Refreshed every frame by <see cref="RefreshWasd"/>.
    /// </summary>
    public bool WasdSteersChief { get; private set; }

    /// <summary>Connects the input to the game.</summary>
    public void Bind(SimulationHost host, WorldView view, GameInputState state)
    {
        _host = host;
        _view = view;
        _state = state;
    }

    /// <summary>
    /// The chief's right click at a viewport position: he gathers the resource, opens the chest or ruins there, or walks to the ground
    /// tile (Shift held: sprinting). While he sits in the shelter a toast says so and nothing is sent (true: the click was his). False when
    /// the chief cannot act now (build mode, a menu, no hero) or nothing is there.
    /// </summary>
    public bool ClickAt(Vector2 position)
    {
        if (!CanAct(out CoreSimulation? sim, out WorldView? view))
        {
            return false;
        }

        if (Core.Raids.AlarmRules.IsHeroSheltered(sim.World!, sim.World!.HeroEntity))
        {
            _host!.ShowToast("ui.hint.chief_sheltered");
            return true;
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

        _clickTick = sim.Tick;
        _steering = false;
        return true;
    }

    /// <summary>
    /// Decides who owns W, A, S and D now (<see cref="InputRules.WasdSteersChief"/>) and tells the camera: it pans with them only while the
    /// chief is out of the player's hands. The battle mode owns the camera's switch itself (this node is switched off there), so nothing is
    /// changed while it lasts. A menu, the world map or a text field do not change the owner: the keys then do nothing at all.
    /// </summary>
    public bool RefreshWasd()
    {
        if (_host is not { IsRunning: true } host || _view is null || _state.BattleActive)
        {
            WasdSteersChief = false;
            return false;
        }

        HeroActivity? activity = host.Simulation.World is { } world && world.Heroes.TryGet(world.HeroEntity, out Hero hero) ? hero.Activity : null;
        WasdSteersChief = InputRules.WasdSteersChief(_state.BattleActive, activity);
        _view.Camera.WasdPanEnabled = !WasdSteersChief;
        return WasdSteersChief;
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
        if (!RefreshWasd() || typing || !CanAct(out _, out _, buildMode: true))
        {
            ReleaseSteering();
            return;
        }

        (int dx, int dy) = InputRules.TileDirection(
            Input.IsPhysicalKeyPressed(Key.W),
            Input.IsPhysicalKeyPressed(Key.S),
            Input.IsPhysicalKeyPressed(Key.A),
            Input.IsPhysicalKeyPressed(Key.D));
        Vector2I direction = new(dx, dy);
        if (direction == Vector2I.Zero)
        {
            ReleaseSteering();
            return;
        }

        // The camera looked elsewhere (the edge, the middle button, the arrows): it glides back, so the chief never walks off the screen.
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

    // The keys let go (or the chief left the player's hands): a chief walked by the keys stops where he is.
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

    // The farthest walkable explored tile in the steering direction (up to the lookahead); a blocked diagonal slides along one axis.
    private static bool TryFindSteerTarget(CoreSimulation sim, Vector2I direction, out Vector2I target)
    {
        target = default;
        GameWorld world = sim.World!;
        if (!sim.Positions.TryGet(world.HeroEntity, out Position position))
        {
            return false;
        }

        Core.Pathfinding.PassabilityGrid grid = world.Pathfinder.Grid;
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

    // The chief's orders reach the world only while a game runs and no menu, modal panel or the world map is open. The build mode owns the
    // mouse, so it stops his click; his keys go on walking him (buildMode: the build mode is allowed).
    private bool CanAct(out CoreSimulation sim, out WorldView view, bool buildMode = false)
    {
        sim = null!;
        view = null!;
        if (_host is not { IsRunning: true, InputBlocked: false } || _view is null || (_state.BuildModeActive && !buildMode) || _state.WorldInputBlocked)
        {
            return false;
        }

        sim = _host.Simulation;
        view = _view;
        return sim.World is not null && view.IsBound && sim.World.HeroEntity != EntityId.None;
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
