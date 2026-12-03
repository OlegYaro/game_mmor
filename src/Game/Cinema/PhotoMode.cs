using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Game.World;
using Godot;

namespace Game.Cinema;

/// <summary>
/// The photo mode (VIS-34, key F12): the game pauses, every interface layer hides, the camera lets go of the hero and pans and zooms
/// freely (the world takes no clicks), and a small bar at the bottom offers «Снимок» — a picture of the world without the bar into
/// the family album (<see cref="PhotoAlbum"/>) — and «Выйти». F12 or Esc leaves: the interface, the pause and the camera's follow
/// come back as they were. It does not open over a scene, a letter, a menu or anything else that holds the input.
/// </summary>
public partial class PhotoMode : Node
{
    /// <summary>The key of the photo mode (data/ui/keys.json, action <c>photo_mode</c>).</summary>
    public const Key ToggleKey = Key.F12;

    private const int BarLayer = 120;
    private const double SavedSeconds = 2.5;

    private SimulationHost? _host;
    private MomentDirector? _director;
    private Func<WorldCamera?> _camera = () => null;
    private PhotoAlbum? _album;
    private CanvasLayer _layer = null!;
    private Label _status = null!;
    private List<CanvasLayer> _hidden = [];
    private bool _wasPaused;
    private bool _wasFollowing;
    private int _seenSaved;
    private double _statusLeft;

    /// <summary>True while the photo mode is on.</summary>
    public bool IsOn { get; private set; }

    /// <summary>The «Снимок» button (smoke tests).</summary>
    public KitButton ShotButton { get; private set; } = null!;

    /// <summary>The «Выйти» button (smoke tests).</summary>
    public KitButton ExitButton { get; private set; } = null!;

    /// <summary>The bar's layer (smoke tests: shown only in the photo mode, hidden in its own pictures).</summary>
    public CanvasLayer Bar => _layer;

    /// <summary>Remembers the game; returns itself, to be added under the director.</summary>
    public PhotoMode Attach(SimulationHost? host, MomentDirector director, Func<WorldCamera?> camera, PhotoAlbum album)
    {
        _host = host;
        _director = director;
        _camera = camera;
        _album = album;
        Name = nameof(PhotoMode);
        return this;
    }

    public override void _Ready()
    {
        _layer = new CanvasLayer { Name = "PhotoBar", Layer = BarLayer, Visible = false };
        AddChild(_layer);
        UiRoot root = UiRoot.Attach(_layer);
        var panel = new KitPanel("PhotoBar", PanelKind.Window)
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            GrowHorizontal = Control.GrowDirection.Both,
            GrowVertical = Control.GrowDirection.Begin,
            OffsetBottom = -UiTheme.SpaceM,
        };
        root.AddChild(panel);
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.LooseRow };
        panel.AddChild(row);
        var text = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        row.AddChild(text);
        text.AddChild(UiTheme.Label("ui.fx.photo.hint"));
        _status = UiTheme.Label("ui.fx.photo.saved", UiTheme.Muted);
        _status.Modulate = new Color(1, 1, 1, 0);
        text.AddChild(_status);
        ShotButton = new KitButton("PhotoShot", ButtonKind.Primary, "ui.fx.photo.shot") { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        ShotButton.Pressed += Shoot;
        row.AddChild(ShotButton);
        ExitButton = new KitButton("PhotoExit", ButtonKind.Secondary, "ui.fx.photo.exit") { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        ExitButton.Pressed += () => Leave();
        row.AddChild(ExitButton);
    }

    public override void _ExitTree() => Leave();

    public override void _Process(double delta)
    {
        // A picture taken just as the mode was left shows its hidden bar again when the frame is read: keep it to the mode.
        if (!IsOn && _layer.Visible && _album is not { IsCapturing: true })
        {
            _layer.Visible = false;
        }

        if (_album is not null && _album.Saved != _seenSaved)
        {
            _seenSaved = _album.Saved;
            _statusLeft = SavedSeconds;
        }

        if (_statusLeft > 0)
        {
            _statusLeft -= delta;
            _status.Modulate = new Color(1, 1, 1, _statusLeft > 0 ? 1 : 0);
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        bool handled = key.Keycode switch
        {
            ToggleKey => IsOn ? Leave() : Enter(),
            Key.Escape when IsOn => Leave(),
            _ => false,
        };
        if (handled)
        {
            GetViewport().SetInputAsHandled();
        }
    }

    /// <summary>Turns the photo mode on; false when it cannot be now (no game, a scene, something holds the input).</summary>
    public bool Enter()
    {
        if (IsOn || _host is not { IsRunning: true } host || host.InputBlocked || _director is { IsPlaying: true } || _album is { IsCapturing: true })
        {
            return false;
        }

        IsOn = true;
        _wasPaused = host.Scheduler.IsPaused;
        host.Scheduler.IsPaused = true;
        host.InputBlocked = true;
        if (_camera() is { } camera)
        {
            _wasFollowing = camera.IsFollowing;
            camera.Release();
        }

        _hidden = PhotoAlbum.HideInterface(GetTree().Root);
        _layer.Visible = true;
        _statusLeft = 0;
        _status.Modulate = new Color(1, 1, 1, 0);
        return true;
    }

    /// <summary>Turns the photo mode off: the interface, the pause, the input and the camera's follow as before. False when it was off.</summary>
    public bool Leave()
    {
        if (!IsOn)
        {
            return false;
        }

        IsOn = false;
        _layer.Visible = false;
        PhotoAlbum.ShowInterface(_hidden);
        if (_host is not null)
        {
            _host.InputBlocked = false;
            _host.Scheduler.IsPaused = _wasPaused;
        }

        if (_wasFollowing && _camera() is { } camera)
        {
            camera.ResumeFollow();
        }

        return true;
    }

    /// <summary>«Снимок»: a picture of the world as the camera shows it now, without the bar.</summary>
    public void Shoot()
    {
        if (IsOn && _host?.Simulation is { } sim)
        {
            _album?.Request(sim.Tick);
        }
    }
}
