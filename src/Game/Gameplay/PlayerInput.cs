using Core.Entities;
using Core.Heroes;
using Core.Sim;
using Game.Sim;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// The chief's right click (FR-HERO-01, FR-HERO-02; step 2 wave 2.7, P-257, ADR 0041: the chief is a banner, not an avatar under the
/// keys). <see cref="CommandMode"/> hands it the right click when no fighter is selected (<see cref="CommandMode.ChiefAct"/>): on a tree,
/// stone or berry bush the chief gathers it, on a chest or ruins he walks up and opens them, on the ground he walks there (Shift held:
/// sprinting). W, A, S and D are the camera's, the left button only selects. While the chief sits in the shelter his click says so and
/// sends nothing. It sends commands through <see cref="SimulationHost.Send"/> only and shows why an order was refused or why the chief
/// stopped as a toast.
/// </summary>
public partial class PlayerInput : Node
{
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
        return true;
    }

    public override void _Process(double delta)
    {
        if (_host is { IsRunning: true })
        {
            ReportHero(_host.Simulation);
        }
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

    // The chief's orders reach the world only while a game runs, no menu or modal panel is open and build mode is off.
    private bool CanAct(out CoreSimulation sim, out WorldView view)
    {
        sim = null!;
        view = null!;
        if (_host is not { IsRunning: true, InputBlocked: false } || _view is null || _state.BuildModeActive || _state.WorldInputBlocked)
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
