using Core.Content;
using Core.Sim;
using Game.Cinema;
using Game.Sim;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Menu;

/// <summary>
/// The living world behind the main menu (ADR 0019, <c>docs/audit/_atm_4_cinema.md</c> §2.7): a small map made from a fixed seed
/// (<c>data/ui/cinema.json</c>, <c>menu</c>), all of it revealed, shown by the ordinary <see cref="WorldView"/> with its
/// atmosphere, and the camera drifting slowly across it, turning back at the edges. It is made a frame after the menu shows, so
/// the menu never waits on it; without data or content it stays empty and the menu's dark backdrop shows. A view only: its
/// simulation never ticks.
/// </summary>
public partial class MenuBackdrop : Node2D
{
    private ContentCatalog? _content;
    private WorldView? _view;
    private Vector2 _drift = new(1f, 0.45f);
    private float _speed;

    /// <summary>The world shown, or null before it is made (smoke tests and review shots).</summary>
    public WorldView? View => _view;

    /// <summary>Remembers the content to make the world from; returns itself, to be added to the scene.</summary>
    public MenuBackdrop Attach(ContentCatalog content)
    {
        _content = content;
        Name = nameof(MenuBackdrop);
        return this;
    }

    public override void _Ready() => Callable.From(Build).CallDeferred();

    public override void _ExitTree() => _view?.Unbind();

    public override void _Process(double delta)
    {
        if (_view is null)
        {
            return;
        }

        WorldCamera camera = _view.Camera;
        Vector2 before = camera.Position;
        Vector2 step = _drift.Normalized() * _speed * (float)delta;
        camera.CenterOnWorld(before + step);
        // The camera stops at the map's diamond: turn back, a little aside, when it no longer moves.
        if ((camera.Position - before).Length() < step.Length() * 0.5f)
        {
            _drift = -_drift.Rotated(0.6f);
        }
    }

    // The world: a new game of the menu's seed, revealed, at the start tile.
    private void Build()
    {
        if (_content is null || CinemaConfig.Shared?.Menu is not { } menu || !ResourceLoader.Exists(WorldView.ScenePath))
        {
            return;
        }

        CoreSimulation sim;
        try
        {
            sim = CoreSimulation.CreateNewGame(_content, new NewGameOptions((ulong)menu.Seed, menu.MapSize, Difficulty.Normal));
        }
        catch (ArgumentException e)
        {
            GD.PushWarning("Menu backdrop: " + e.Message);
            return;
        }

        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        _view = GD.Load<PackedScene>(WorldView.ScenePath).Instantiate<WorldView>();
        AddChild(_view);
        _view.Bind(sim);
        // The menu's own look, unless the player chose a colour preset in the settings.
        if (menu.Preset.Length > 0 && UserSettings.ColorPreset.Length == 0)
        {
            _view.Atmosphere.PresetId = menu.Preset;
        }

        WorldCamera camera = _view.Camera;
        camera.InputEnabled = false;
        camera.EdgePanEnabled = false;
        camera.SetZoom(menu.Zoom);
        if (sim.World?.Map.Start is { } start)
        {
            camera.CenterOnTile(start.X, start.Y);
        }

        camera.MakeCurrent();
        _speed = menu.DriftPixelsPerSecond;
    }
}
